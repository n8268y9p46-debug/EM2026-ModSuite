using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.SceneManagement;

namespace EM.AiBridgeProbe
{
    public sealed class ProbeEvent
    {
        public string TimestampUtc { get; set; }
        public string Category { get; set; }
        public string Message { get; set; }
        public Dictionary<string, object> Data { get; set; }
    }

    public sealed class UntranslatedRecord
    {
        public string Text { get; set; }
        public string UiPath { get; set; }
        public string Scene { get; set; }
        public string Source { get; set; }
        public int Count { get; set; }
        public string FirstSeenUtc { get; set; }
    }

    public static class BridgeBus
    {
        public static event Action OnReloadLocalizationRequested;
        public static event Func<object> OnExtraHealthRequested;

        public static void RaiseReloadLocalization()
        {
            var handlers = OnReloadLocalizationRequested;
            if (handlers == null) return;
            foreach (Action d in handlers.GetInvocationList())
            {
                try { d(); } catch { }
            }
        }

        public static List<object> CollectExtraHealth()
        {
            var res = new List<object>();
            var handlers = OnExtraHealthRequested;
            if (handlers == null) return res;
            foreach (Func<object> d in handlers.GetInvocationList())
            {
                try { var v = d(); if (v != null) res.Add(v); } catch { }
            }
            return res;
        }
    }

    public static class ProbeStore
    {
        private const int MaxEvents = 500;
        private const int MaxLogs = 300;
        private static readonly ConcurrentQueue<ProbeEvent> _events = new();
        private static readonly ConcurrentQueue<string> _logs = new();
        private static readonly ConcurrentDictionary<string, UntranslatedRecord> _untranslated = new(StringComparer.Ordinal);
        private static readonly Regex LatinWordRegex = new(@"[A-Za-z]{3,}", RegexOptions.Compiled);
        private static readonly Regex CjkRegex = new(@"[\u4e00-\u9fff]", RegexOptions.Compiled);
        private static readonly object _fileLock = new();
        public static string ProbeDir { get; set; }
        public static bool WriteEventsToDisk { get; set; } = true;

        public static void RecordEvent(string category, string message, Dictionary<string, object> data = null)
        {
            var ev = new ProbeEvent
            {
                TimestampUtc = DateTime.UtcNow.ToString("O"),
                Category = category ?? "general",
                Message = message ?? "",
                Data = data
            };
            _events.Enqueue(ev);
            while (_events.Count > MaxEvents && _events.TryDequeue(out _)) { }

            if (WriteEventsToDisk && !string.IsNullOrEmpty(ProbeDir))
            {
                try
                {
                    lock (_fileLock)
                    {
                        Directory.CreateDirectory(ProbeDir);
                        var line = JsonSerializer.Serialize(ev) + Environment.NewLine;
                        File.AppendAllText(Path.Combine(ProbeDir, "probe-events.jsonl"), line, Encoding.UTF8);
                    }
                }
                catch { }
            }
        }

        public static void RecordLog(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            _logs.Enqueue($"[{DateTime.UtcNow:HH:mm:ss}] {line}");
            while (_logs.Count > MaxLogs && _logs.TryDequeue(out _)) { }
        }

        public static void ObservePossibleUntranslated(string text, string uiPath, string scene, string source)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            string trimmed = text.Trim();
            if (trimmed.Length < 3 || trimmed.Length > 240) return;
            if (CjkRegex.IsMatch(trimmed)) return;
            if (!LatinWordRegex.IsMatch(trimmed)) return;
            // Ignore obvious numeric/time/player-nick/version patterns
            if (trimmed.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;

            string key = $"{source}|{trimmed}";
            _untranslated.AddOrUpdate(
                key,
                _ => new UntranslatedRecord
                {
                    Text = trimmed,
                    UiPath = uiPath ?? "",
                    Scene = scene ?? "",
                    Source = source ?? "ui",
                    Count = 1,
                    FirstSeenUtc = DateTime.UtcNow.ToString("O")
                },
                (_, existing) =>
                {
                    existing.Count++;
                    if (string.IsNullOrEmpty(existing.UiPath) && !string.IsNullOrEmpty(uiPath))
                        existing.UiPath = uiPath;
                    return existing;
                });
        }

        public static List<ProbeEvent> GetEvents(int limit = 100)
        {
            var arr = _events.ToArray();
            if (limit <= 0 || arr.Length <= limit) return arr.ToList();
            return arr.Skip(arr.Length - limit).ToList();
        }

        public static List<string> GetLogs(int limit = 100)
        {
            var arr = _logs.ToArray();
            if (limit <= 0 || arr.Length <= limit) return arr.ToList();
            return arr.Skip(arr.Length - limit).ToList();
        }

        public static List<UntranslatedRecord> GetUntranslated(int limit = 500)
        {
            return _untranslated.Values
                .OrderByDescending(x => x.Count)
                .ThenBy(x => x.Text, StringComparer.OrdinalIgnoreCase)
                .Take(limit > 0 ? limit : 500)
                .ToList();
        }
    }

    public sealed class MainThreadDispatcher : MonoBehaviour
    {
        public MainThreadDispatcher(IntPtr ptr) : base(ptr) { }

        private static readonly ConcurrentQueue<Action> _queue = new();
        private float _scanTimer;
        private string _lastScene = "";
        // Disabled by default during normal gameplay to avoid periodic Resources.FindObjectsOfTypeAll<TMP_Text>() stalls.
        // Still available on demand via the HTTP debug bridge.
        public static bool EnableAutoUiScan = false;
        public static float AutoUiScanIntervalSeconds = 15f;

        public static Task<T> RunOnMainThread<T>(Func<T> func, int timeoutMs = 8000)
        {
            var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            // Atomic gate: 0=Queued, 1=Running, 2=TimedOut (prevents late execution after caller timed out).
            int state = 0;

            _queue.Enqueue(() =>
            {
                if (Interlocked.CompareExchange(ref state, 1, 0) != 0)
                    return;
                try
                {
                    tcs.TrySetResult(func());
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            });

            if (timeoutMs > 0)
            {
                Task.Delay(timeoutMs).ContinueWith(_ =>
                {
                    if (Interlocked.CompareExchange(ref state, 2, 0) == 0)
                        tcs.TrySetException(new TimeoutException($"Main-thread dispatch timed out after {timeoutMs}ms"));
                });
            }
            return tcs.Task;
        }

        private void Update()
        {
            int processed = 0;
            while (processed < 16 && _queue.TryDequeue(out var act))
            {
                processed++;
                try { act(); } catch (Exception ex) { ProbeStore.RecordLog($"Dispatcher error: {ex.Message}"); }
            }

            try
            {
                string curScene = SceneManager.GetActiveScene().name ?? "";
                if (!string.Equals(curScene, _lastScene, StringComparison.Ordinal))
                {
                    string prev = _lastScene;
                    _lastScene = curScene;
                    ProbeStore.RecordEvent("scene", $"Scene changed: {prev} -> {curScene}",
                        new Dictionary<string, object> { ["from"] = prev, ["to"] = curScene });
                }
            }
            catch { }

            if (EnableAutoUiScan)
            {
                _scanTimer += Time.unscaledDeltaTime;
                if (_scanTimer >= AutoUiScanIntervalSeconds)
                {
                    _scanTimer = 0f;
                    try { GameInspector.ScanVisibleUntranslatedUi(250); } catch { }
                }
            }
        }
    }

    public static class Il2CppListUtil
    {
        public static List<T> ToManaged<T>(Il2CppSystem.Collections.Generic.List<T> list) where T : class
        {
            var res = new List<T>();
            if (list == null) return res;
            int n = list.Count;
            for (int i = 0; i < n; i++) res.Add(list.get_Item(i));
            return res;
        }

        public static List<T> ToManaged<T>(Il2CppSystem.Collections.Generic.IReadOnlyList<T> ro) where T : class
        {
            var res = new List<T>();
            if (ro == null) return res;
            var concrete = ro.TryCast<Il2CppSystem.Collections.Generic.List<T>>();
            if (concrete != null) return ToManaged(concrete);
            var col = ro.TryCast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<T>>();
            if (col != null)
            {
                int n = col.Count;
                for (int i = 0; i < n; i++) res.Add(ro.get_Item(i));
            }
            return res;
        }

        public static List<T> ToManaged<T>(Il2CppSystem.Collections.Generic.IList<T> il) where T : class
        {
            var res = new List<T>();
            if (il == null) return res;
            var concrete = il.TryCast<Il2CppSystem.Collections.Generic.List<T>>();
            if (concrete != null) return ToManaged(concrete);
            var col = il.TryCast<Il2CppSystem.Collections.Generic.ICollection<T>>();
            if (col != null)
            {
                int n = col.Count;
                for (int i = 0; i < n; i++) res.Add(il.get_Item(i));
            }
            return res;
        }
    }

    public static class GameInspector
    {
        public static Dictionary<string, object> BuildHealthReport()
        {
            var plugins = new List<object>();
            try
            {
                foreach (var kv in IL2CPPChainloader.Instance.Plugins)
                {
                    plugins.Add(new
                    {
                        guid = kv.Key,
                        name = kv.Value?.Metadata?.Name,
                        version = kv.Value?.Metadata?.Version?.ToString()
                    });
                }
            }
            catch { }

            string locale = "";
            try { locale = LocalizationSettings.SelectedLocale?.Identifier.Code ?? ""; } catch { }

            string scene = "";
            try { scene = SceneManager.GetActiveScene().name ?? ""; } catch { }

            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["utc"] = DateTime.UtcNow.ToString("O"),
                ["unityVersion"] = Application.unityVersion,
                ["productName"] = Application.productName,
                ["gameVersion"] = Application.version,
                ["scene"] = scene,
                ["locale"] = locale,
                ["pluginCount"] = plugins.Count,
                ["plugins"] = plugins,
                ["untranslatedCaptured"] = ProbeStore.GetUntranslated(10000).Count,
                ["extra"] = BridgeBus.CollectExtraHealth()
            };
        }

        public static Dictionary<string, object> BuildGameSnapshot()
        {
            var snap = new Dictionary<string, object>();
            try { snap["scene"] = SceneManager.GetActiveScene().name ?? ""; } catch { }
            try { snap["locale"] = LocalizationSettings.SelectedLocale?.Identifier.Code ?? ""; } catch { }
            try { snap["currentDate"] = GlobalValues.CurrentDate.ToString("yyyy-MM-dd"); } catch { }
            try { snap["isTutorial"] = GlobalValues.IsTutorial; } catch { }

            // Teams & Top 30 VRS/ERS rankings
            try
            {
                var teams = Il2CppListUtil.ToManaged(DataTeams.List);
                snap["teamCount"] = teams.Count;
                int disbanded = 0, female = 0;
                for (int i = 0; i < teams.Count; i++)
                {
                    var t = teams[i];
                    if (t == null) continue;
                    if (t.IsDisbanded) disbanded++;
                    if (t.IsFemale) female++;
                }
                snap["disbandedTeamCount"] = disbanded;
                snap["femaleTeamCount"] = female;

                var ersTable = Il2CppListUtil.ToManaged(DataTeams.ERSTable());
                var topRankings = new List<object>();
                int lim = Math.Min(35, ersTable.Count);
                for (int i = 0; i < lim; i++)
                {
                    var t = ersTable[i];
                    if (t == null) continue;
                    topRankings.Add(new
                    {
                        rank = i + 1,
                        id = t.Id,
                        name = t.Name,
                        nick = t.Nick,
                        country = t.Country,
                        vrsPoints = t.ERS,
                    prevRank = t.PrevRank,
                    startErs = t.StartERS,
                        rating = Math.Round(t.Rating, 2),
                        isFemale = t.IsFemale,
                        isDisbanded = t.IsDisbanded,
                        trophies = t.TrophyCount,
                        squadCount = t.MainSquad != null ? t.MainSquad.Count : 0
                    });
                }
                snap["topRankings"] = topRankings;
            }
            catch (Exception ex) { snap["teamsError"] = ex.Message; }

            // VrsModel live constants
            try
            {
                snap["vrsModel"] = new
                {
                    windowDays = VrsModel.WindowDays,
                    graceDays = VrsModel.GraceDays,
                    bucketSize = VrsModel.BucketSize,
                    outlierCount = VrsModel.OutlierCount,
                    minSeededRank = VrsModel.MinSeededRank,
                    maxSeededRank = VrsModel.MaxSeededRank,
                    fixedRd = VrsModel.FixedRd,
                    prizePoolCap = VrsModel.PrizePoolCap,
                    minMatchesToRank = VrsModel.MinMatchesToRank,
                    coreSize = StandingsCore.CoreSize,
                    topPlaces = StandingsCore.TopPlaces
                };
            }
            catch (Exception ex) { snap["vrsModelError"] = ex.Message; }

            // Players count
            try
            {
                var players = Il2CppListUtil.ToManaged(DataPlayers.List);
                snap["playerCount"] = players.Count;
            }
            catch { }

            // Templates count
            try
            {
                var tmpls = DataTournamnetTemplates.List;
                snap["tournamentTemplateCount"] = tmpls != null ? tmpls.Count : 0;
            }
            catch { }

            // Active match / SimManager
            try
            {
                var sim = UnityEngine.Object.FindObjectOfType<SimManager>();
                snap["inLiveSimulation"] = sim != null;
            }
            catch { }

            return snap;
        }

        public static List<object> DumpTeams(string filter = null, bool femaleOnly = false, bool includeDisbanded = true, int limit = 150)
        {
            var result = new List<object>();
            var teams = Il2CppListUtil.ToManaged(DataTeams.List);
            var ersPlaces = DataTeams.ERSPlaces();

            for (int i = 0; i < teams.Count; i++)
            {
                var t = teams[i];
                if (t == null) continue;
                if (femaleOnly && !t.IsFemale) continue;
                if (!includeDisbanded && t.IsDisbanded) continue;
                if (!string.IsNullOrEmpty(filter))
                {
                    bool hit = (t.Name?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                               (t.Nick?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                               (t.Id?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!hit) continue;
                }
                int place = -1;
                if (ersPlaces != null && t.Id != null && ersPlaces.ContainsKey(t.Id))
                    place = ersPlaces.get_Item(t.Id);

                result.Add(new
                {
                    id = t.Id,
                    name = t.Name,
                    nick = t.Nick,
                    country = t.Country,
                    rank = place,
                    vrsPoints = t.ERS,
                    prevRank = t.PrevRank,
                    startErs = t.StartERS,
                    rating = Math.Round(t.Rating, 2),
                    isFemale = t.IsFemale,
                    isAcademy = t.IsAcademy,
                    isDisbanded = t.IsDisbanded,
                    trophies = t.TrophyCount,
                    mainSquad = t.MainSquad != null ? t.MainSquad.Count : 0,
                    fullSquad = t.FullSquad != null ? t.FullSquad.Count : 0
                });
            }

            return result
                .OrderBy(x => { dynamic d = x; return d.rank > 0 ? d.rank : 99999; })
                .Take(limit > 0 ? limit : 150)
                .ToList();
        }

        public static Dictionary<string, object> DumpTournaments()
        {
            var templates = new List<object>();
            var active = new List<object>();

            try
            {
                var list = Il2CppListUtil.ToManaged(DataTournamnetTemplates.List);
                for (int i = 0; i < list.Count; i++)
                {
                    var t = list[i];
                    if (t == null) continue;
                    templates.Add(FormatTournament(t));
                }
            }
            catch { }

            try
            {
                var act = Il2CppListUtil.ToManaged(DataTournaments.ActiveTournaments);
                for (int i = 0; i < act.Count; i++)
                {
                    var t = act[i];
                    if (t == null) continue;
                    active.Add(FormatTournament(t));
                }
            }
            catch { }

            return new Dictionary<string, object>
            {
                ["templateCount"] = templates.Count,
                ["templates"] = templates,
                ["activeCount"] = active.Count,
                ["active"] = active
            };
        }

        private static object FormatTournament(DataTournament t) => new
        {
            id = t.Id,
            name = t.Name,
            tier = t.Tier.ToString(),
            isLan = t.IsLan,
            country = t.Country,
            city = t.City,
            prizeFund = t.PrizeFund,
            ersFund = t.ERSFund,
            rating = Math.Round(t.Rating, 2),
            logoKey = t.LogoKey,
            cupId = t.CupId,
            state = t.State.ToString(),
            dateEnd = t.DateEnd.ToString("yyyy-MM-dd"),
            isHaveTickets = t.IsHaveTickets,
            isHaveReservation = t.IsHaveReservation
        };

        public static Dictionary<string, object> DumpTacticsAndStrategies()
        {
            var tacticsList = new List<object>();
            var strategiesList = new List<object>();

            try
            {
                var mgr = StrategyPersistance.GetStrategyManager();
                if (mgr != null)
                {
                    var tactics = Il2CppListUtil.ToManaged(mgr.GetAllTactics());
                    for (int i = 0; i < tactics.Count; i++)
                    {
                        var td = tactics[i];
                        if (td == null) continue;
                        string locDesc = "";
                        try { locDesc = TacticsLocalization.GetDesc(td) ?? ""; } catch { }
                        tacticsList.Add(new
                        {
                            id = td.id,
                            name = td.name,
                            caption = td.caption,
                            desc = td.desc,
                            localizedDesc = locDesc,
                            map = td.map,
                            teamSide = td.teamSide.ToString(),
                            isCustom = td.isCustom
                        });
                    }

                    // Dump strategies across known maps & both sides
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    var mapIds = new[] { "", "mirage", "inferno", "dust2", "nuke", "overpass", "ancient", "anubis", "vertigo", "train" };
                    foreach (var mid in mapIds)
                    {
                        foreach (TeamSide side in new[] { TeamSide.Attack, TeamSide.Defend })
                        {
                            try
                            {
                                var strats = Il2CppListUtil.ToManaged(mgr.GetStrategies(mid, side));
                                for (int i = 0; i < strats.Count; i++)
                                {
                                    var sd = strats[i];
                                    if (sd == null || string.IsNullOrEmpty(sd.id) || !seen.Add(sd.id)) continue;
                                    strategiesList.Add(new
                                    {
                                        id = sd.id,
                                        name = sd.name,
                                        desc = sd.desc,
                                        mapId = sd.mapId,
                                        teamSide = sd.teamSide.ToString(),
                                        isCustom = sd.isCustom
                                    });
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                return new Dictionary<string, object> { ["error"] = ex.Message };
            }

            return new Dictionary<string, object>
            {
                ["tacticCount"] = tacticsList.Count,
                ["tactics"] = tacticsList,
                ["strategyCount"] = strategiesList.Count,
                ["strategies"] = strategiesList
            };
        }

        public static Dictionary<string, object> DumpLocalizationTables(bool onlyMissingOrSame = false)
        {
            var result = new Dictionary<string, object>();
            try
            {
                var locales = Il2CppListUtil.ToManaged(LocalizationSettings.AvailableLocales?.Locales);
                UnityEngine.Localization.Locale enLocale = null;
                UnityEngine.Localization.Locale zhLocale = null;
                for (int i = 0; i < locales.Count; i++)
                {
                    var l = locales[i];
                    var code = l?.Identifier.Code ?? "";
                    if (code.Equals("en", StringComparison.OrdinalIgnoreCase) || code.StartsWith("en-", StringComparison.OrdinalIgnoreCase))
                        if (enLocale == null) enLocale = l;
                    if (code.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                        if (zhLocale == null) zhLocale = l;
                }

                var db = LocalizationSettings.StringDatabase;
                var zhTables = zhLocale != null ? Il2CppListUtil.ToManaged(db.GetAllTables(zhLocale).WaitForCompletion()) : new List<StringTable>();
                var enTables = enLocale != null ? Il2CppListUtil.ToManaged(db.GetAllTables(enLocale).WaitForCompletion()) : new List<StringTable>();

                var enMap = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
                for (int i = 0; i < enTables.Count; i++)
                {
                    var tbl = enTables[i];
                    if (tbl == null) continue;
                    var tName = tbl.TableCollectionName ?? $"table_{i}";
                    var dict = new Dictionary<string, string>(StringComparer.Ordinal);
                    var shared = tbl.SharedData;
                    var entries = shared != null ? Il2CppListUtil.ToManaged(shared.Entries) : null;
                    if (entries != null)
                    {
                        for (int j = 0; j < entries.Count; j++)
                        {
                            var se = entries[j];
                            var entry = tbl.GetEntry(se.Id);
                            if (entry != null) dict[se.Key] = entry.Value ?? "";
                        }
                    }
                    enMap[tName] = dict;
                }

                var tablesOut = new Dictionary<string, object>();
                int totalKeys = 0, missingKeys = 0, ersHits = 0;
                for (int i = 0; i < zhTables.Count; i++)
                {
                    var tbl = zhTables[i];
                    if (tbl == null) continue;
                    var tName = tbl.TableCollectionName ?? $"table_{i}";
                    var rows = new Dictionary<string, object>();
                    var shared = tbl.SharedData;
                    enMap.TryGetValue(tName, out var enDict);
                    var entries = shared != null ? Il2CppListUtil.ToManaged(shared.Entries) : null;
                    if (entries != null)
                    {
                        for (int j = 0; j < entries.Count; j++)
                        {
                            var se = entries[j];
                            totalKeys++;
                            var zhVal = tbl.GetEntry(se.Id)?.Value ?? "";
                            string enVal = "";
                            if (enDict != null) enDict.TryGetValue(se.Key, out enVal);

                            if (zhVal.Contains("ERS") || (enVal != null && enVal.Contains("ERS"))) ersHits++;

                            bool isMissing = string.IsNullOrWhiteSpace(zhVal) ||
                                             (!string.IsNullOrWhiteSpace(enVal) && string.Equals(zhVal.Trim(), enVal.Trim(), StringComparison.Ordinal) && enVal.Length > 3);
                            if (isMissing) missingKeys++;
                            if (!onlyMissingOrSame || isMissing)
                            {
                                rows[se.Key] = new { en = enVal, zh = zhVal };
                            }
                        }
                    }
                    tablesOut[tName] = rows;
                }

                result["selectedLocale"] = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "";
                result["totalKeys"] = totalKeys;
                result["missingOrSameAsEn"] = missingKeys;
                result["ersKeywordHits"] = ersHits;
                result["tables"] = tablesOut;
            }
            catch (Exception ex)
            {
                result["error"] = ex.Message;
            }
            return result;
        }

        public static List<object> ScanVisibleUntranslatedUi(int maxItems = 200, bool returnAll = false)
        {
            var items = new List<object>();
            if (maxItems <= 0) return items;
            var scene = SceneManager.GetActiveScene().name ?? "";
            var texts = Resources.FindObjectsOfTypeAll<TMP_Text>();
            if (texts == null) return items;

            int inspected = 0;
            for (int i = 0; i < texts.Length && inspected < maxItems; i++)
            {
                var tmp = texts[i];
                if (tmp == null || !tmp.gameObject.activeInHierarchy) continue;
                var val = tmp.text;
                if (string.IsNullOrWhiteSpace(val)) continue;
                inspected++;
                string path = GetTransformPath(tmp.transform);
                ProbeStore.ObservePossibleUntranslated(val, path, scene, "TMP_Text");
                if (returnAll)
                {
                    items.Add(new { path, text = val });
                }
            }
            return items;
        }

        public static Dictionary<string, object> InspectType(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName))
                return new Dictionary<string, object> { ["error"] = "typeName is required" };

            var t = SdkHookCompatModule.FindTypeNoScan(typeName);
            if (t == null)
                return new Dictionary<string, object> { ["error"] = $"Type not found: {typeName}" };

            var props = t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(p =>
                {
                    object staticVal = null;
                    if (p.GetMethod != null && p.GetMethod.IsStatic && p.GetIndexParameters().Length == 0)
                    {
                        try
                        {
                            var v = p.GetValue(null);
                            if (v is string || v is ValueType) staticVal = v.ToString();
                            else if (v != null) staticVal = $"<{v.GetType().Name}>";
                        }
                        catch { }
                    }
                    return (object)new { name = p.Name, type = p.PropertyType.Name, isStatic = p.GetMethod?.IsStatic ?? false, staticValue = staticVal };
                }).Take(80).ToList();

            var methods = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName)
                .Select(m => (object)$"{(m.IsStatic ? "static " : "")}{m.ReturnType.Name} {m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name))})")
                .Take(100).ToList();

            return new Dictionary<string, object>
            {
                ["fullName"] = t.FullName,
                ["assembly"] = t.Assembly.GetName().Name,
                ["baseType"] = t.BaseType?.FullName,
                ["properties"] = props,
                ["methods"] = methods
            };
        }

        public static string GetTransformPath(Transform tr)
        {
            if (tr == null) return "";
            var stack = new Stack<string>();
            var cur = tr;
            int depth = 0;
            while (cur != null && depth < 12)
            {
                stack.Push(cur.name);
                cur = cur.parent;
                depth++;
            }
            return string.Join("/", stack);
        }
    }

    internal sealed class AiBridgeServer : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly ManualLogSource _log;
        private readonly string _token;
        private readonly int _port;
        private CancellationTokenSource _cts;
        private Thread _thread;
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public AiBridgeServer(int port, string token, ManualLogSource log)
        {
            _port = port;
            _token = token ?? "";
            _log = log;
        }

        public void Start()
        {
            _cts = new CancellationTokenSource();
            _listener.Prefixes.Add($"http://127.0.0.1:{_port}/");
            _listener.Start();
            _thread = new Thread(ListenLoop) { IsBackground = true, Name = "EM.AiBridgeServer" };
            _thread.Start();
            _log.LogInfo($"[AiBridge] Listening on http://127.0.0.1:{_port}/ (token={(string.IsNullOrEmpty(_token) ? "off" : "required")})");
        }

        private void ListenLoop()
        {
            while (!_cts.IsCancellationRequested && _listener.IsListening)
            {
                try
                {
                    var ctx = _listener.GetContext();
                    ThreadPool.QueueUserWorkItem(_ => HandleContext(ctx));
                }
                catch (HttpListenerException) { break; }
                catch (ObjectDisposedException) { break; }
                catch (Exception ex) { ProbeStore.RecordLog($"Bridge accept error: {ex.Message}"); }
            }
        }

        private static readonly HashSet<string> MutatingRoutes = new(StringComparer.OrdinalIgnoreCase)
        {
            "/i18n/reload",
            "/load/last",
            "/save/auto",
            "/openorg",
            "/kitselect",
            "/kitsetpos",
            "/openkitdirect",
            "/openkit",
            "/repair/rankings",
            "/recover/teams",
            "/probe/flush",
            "/rpc"
        };

        private static bool IsAllowedLoopbackOrigin(string origin)
        {
            if (string.IsNullOrEmpty(origin)) return true;
            return origin.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                   origin.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase);
        }

        private void HandleContext(HttpListenerContext ctx)
        {
            try
            {
                // Block cross-origin browser CSRF (both GET and simple form POST) before touching any game state.
                string origin = ctx.Request.Headers["Origin"];
                string secFetchSite = ctx.Request.Headers["Sec-Fetch-Site"];
                if (!IsAllowedLoopbackOrigin(origin) ||
                    string.Equals(secFetchSite, "cross-site", StringComparison.OrdinalIgnoreCase))
                {
                    WriteJson(ctx.Response, 403, new { error = "Forbidden: cross-origin browser requests are blocked" });
                    return;
                }

                if (!string.IsNullOrEmpty(_token))
                {
                    var hdr = ctx.Request.Headers["X-EM-Token"] ?? ctx.Request.QueryString["token"] ?? "";
                    if (!string.Equals(hdr, _token, StringComparison.Ordinal))
                    {
                        WriteJson(ctx.Response, 401, new { error = "Unauthorized: provide X-EM-Token header or ?token=" });
                        return;
                    }
                }

                string path = (ctx.Request.Url?.AbsolutePath ?? "/").TrimEnd('/').ToLowerInvariant();
                if (string.IsNullOrEmpty(path)) path = "/";

                if (MutatingRoutes.Contains(path) &&
                    !string.Equals(ctx.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
                {
                    WriteJson(ctx.Response, 405, new { error = $"Method Not Allowed: use POST for mutating route {path}" });
                    return;
                }

                if (path == "/rpc")
                {
                    HandleJsonRpc(ctx);
                    return;
                }

                var result = DispatchRoute(path, ctx.Request.QueryString);
                WriteJson(ctx.Response, 200, result);
            }
            catch (Exception ex)
            {
                try { WriteJson(ctx.Response, 500, new { error = ex.Message, type = ex.GetType().Name }); } catch { }
            }
        }

        private void HandleJsonRpc(HttpListenerContext ctx)
        {
            if (ctx.Request.ContentLength64 > 262144)
            {
                WriteJson(ctx.Response, 413, new { error = "RPC payload too large" });
                return;
            }
            using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
            var body = reader.ReadToEnd();
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            string method = root.TryGetProperty("method", out var mEl) ? (mEl.GetString() ?? "") : "";
            object id = root.TryGetProperty("id", out var idEl) ? idEl.ToString() : null;
            if (string.IsNullOrWhiteSpace(method))
            {
                WriteJson(ctx.Response, 400, new { jsonrpc = "2.0", id, error = new { code = -32600, message = "Missing method" } });
                return;
            }

            var qs = new System.Collections.Specialized.NameValueCollection();
            if (root.TryGetProperty("params", out var pEl) && pEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in pEl.EnumerateObject())
                    qs[prop.Name] = prop.Value.ToString();
            }

            string route = method.StartsWith("/") ? method.ToLowerInvariant() : "/" + method.Replace('.', '/').ToLowerInvariant();
            var res = DispatchRoute(route, qs);
            WriteJson(ctx.Response, 200, new { jsonrpc = "2.0", id, result = res });
        }

        private object DispatchRoute(string path, System.Collections.Specialized.NameValueCollection qs)
        {
            switch (path)
            {
                case "/":
                case "/health":
                    return MainThreadDispatcher.RunOnMainThread(GameInspector.BuildHealthReport).GetAwaiter().GetResult();

                case "/snapshot":
                    return MainThreadDispatcher.RunOnMainThread(GameInspector.BuildGameSnapshot).GetAwaiter().GetResult();

                case "/findplayer":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        string pid = qs["id"] ?? "";
                        string currentSlot = null;
                        try { currentSlot = SlotController.CurrentSlot; } catch { }
                        var saveRoot = Path.Combine(Application.persistentDataPath, "Save");
                        var rows = new List<object>();
                        foreach (var dir in Directory.GetDirectories(saveRoot))
                        {
                            if (!File.Exists(Path.Combine(dir, "SlotData.mpack"))) continue;
                            try
                            {
                                var data = SlotController.LoadSlot(Path.GetFileName(dir));
                                if (data?.Players == null) continue;
                                for (int i = 0; i < data.Players.Count; i++)
                                {
                                    var p = data.Players.get_Item(i);
                                    if (p == null || !string.Equals(p.Id, pid, StringComparison.OrdinalIgnoreCase)) continue;
                                    rows.Add(new { slot = Path.GetFileName(dir), isCurrent = string.Equals(Path.GetFileName(dir), currentSlot), teamId = p.TeamId, retired = p.Retired, age = p.Age, rating = p.Rating });
                                }
                            }
                            catch { }
                        }
                        return (object)new { ok = true, id = pid, rows };
                    }).GetAwaiter().GetResult();

                case "/players":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        string filter = (qs["filter"] ?? "").Trim();
                        int limit = int.TryParse(qs["limit"], out var pl) ? pl : 80;
                        var list = Il2CppListUtil.ToManaged(DataPlayers.List);
                        var rows = new List<object>();
                        for (int i = 0; i < list.Count && rows.Count < limit; i++)
                        {
                            var p = list[i];
                            if (p == null) continue;
                            bool hit = string.IsNullOrEmpty(filter) ||
                                (p.Id?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                (p.Nick?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                (p.Name?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                (p.Surname?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);
                            if (!hit) continue;
                            rows.Add(new { id = p.Id, nick = p.Nick, name = p.Name, surname = p.Surname, teamId = p.TeamId, retired = p.Retired, willRetire = p.WillRetire, age = p.Age, salary = p.Salary, rating = p.Rating });
                        }
                        return (object)new { ok = true, count = rows.Count, players = rows };
                    }).GetAwaiter().GetResult();

                case "/team":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        string id = qs["id"] ?? "";
                        var team = DataTeams.Get(id);
                        if (team == null) return (object)new { ok = false, error = "team not found", id };
                        var main = Il2CppListUtil.ToManaged(team.MainSquad);
                        var full = Il2CppListUtil.ToManaged(team.FullSquad);
                        var mainRows = new List<object>();
                        foreach (var pid in main)
                        {
                            var p = DataPlayers.Get(pid);
                            if (p != null) mainRows.Add(new { id = p.Id, nick = p.Nick, name = p.Name, teamId = p.TeamId, retired = p.Retired, rating = p.Rating });
                        }
                        var fullRows = new List<object>();
                        foreach (var pid in full)
                        {
                            var p = DataPlayers.Get(pid);
                            if (p != null) fullRows.Add(new { id = p.Id, nick = p.Nick, name = p.Name, teamId = p.TeamId, retired = p.Retired, rating = p.Rating });
                        }
                        return (object)new { ok = true, id = team.Id, name = team.Name, isUser = DataTeam.IsOwnedByUser(team), isDisbanded = team.IsDisbanded, mainSquad = mainRows, fullSquad = fullRows };
                    }).GetAwaiter().GetResult();

                case "/teams":
                {
                    string filter = qs["filter"];
                    bool femaleOnly = string.Equals(qs["femaleOnly"], "true", StringComparison.OrdinalIgnoreCase);
                    bool includeDisbanded = !string.Equals(qs["includeDisbanded"], "false", StringComparison.OrdinalIgnoreCase);
                    int limit = int.TryParse(qs["limit"], out var l) ? l : 150;
                    return MainThreadDispatcher.RunOnMainThread(() => GameInspector.DumpTeams(filter, femaleOnly, includeDisbanded, limit)).GetAwaiter().GetResult();
                }

                case "/tournaments":
                    return MainThreadDispatcher.RunOnMainThread(GameInspector.DumpTournaments).GetAwaiter().GetResult();

                case "/tactics":
                    return MainThreadDispatcher.RunOnMainThread(GameInspector.DumpTacticsAndStrategies).GetAwaiter().GetResult();

                case "/i18n/dump":
                {
                    bool onlyMissing = string.Equals(qs["onlyMissing"], "true", StringComparison.OrdinalIgnoreCase);
                    return MainThreadDispatcher.RunOnMainThread(() => GameInspector.DumpLocalizationTables(onlyMissing)).GetAwaiter().GetResult();
                }

                case "/i18n/untranslated":
                {
                    int limit = int.TryParse(qs["limit"], out var l) ? l : 500;
                    return ProbeStore.GetUntranslated(limit);
                }

                case "/i18n/reload":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        BridgeBus.RaiseReloadLocalization();
                        ProbeStore.RecordEvent("i18n", "Hot reload triggered via AI Bridge");
                        return (object)new { ok = true, message = "Reload signal dispatched" };
                    }).GetAwaiter().GetResult();

                case "/inspect/type":
                    return MainThreadDispatcher.RunOnMainThread(() => GameInspector.InspectType(qs["name"])).GetAwaiter().GetResult();

                case "/inspect/ui":
                {
                    int max = int.TryParse(qs["max"], out var m) ? m : 250;
                    return MainThreadDispatcher.RunOnMainThread(() => GameInspector.ScanVisibleUntranslatedUi(max, returnAll: true)).GetAwaiter().GetResult();
                }

                case "/probe/events":
                {
                    int limit = int.TryParse(qs["limit"], out var l) ? l : 150;
                    return ProbeStore.GetEvents(limit);
                }

                case "/logs":
                {
                    int limit = int.TryParse(qs["limit"], out var l) ? l : 150;
                    return ProbeStore.GetLogs(limit);
                }

                case "/load/last":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        var mm = UnityEngine.Object.FindObjectOfType<MainMenuInitializer>();
                        if (mm == null) return (object)new { ok = false, error = "MainMenuInitializer not found (not on main menu)" };
                        mm.LoadLastPlayedSave();
                        return (object)new { ok = true, message = "LoadLastPlayedSave dispatched" };
                    }).GetAwaiter().GetResult();

                case "/emdb/tables":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        var path = Path.Combine(Application.streamingAssetsPath, "default.emdb");
                        var dict = EmdbExtractor.ExtractEmdbToMemory(path);
                        var rows = new List<object>();
                        if (dict != null)
                            foreach (var kv in dict)
                                rows.Add(new { name = kv.Key, chars = kv.Value?.Length ?? 0 });
                        return (object)new { ok = true, path, tables = rows };
                    }).GetAwaiter().GetResult();

                case "/emdb/table":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        var path = Path.Combine(Application.streamingAssetsPath, "default.emdb");
                        var dict = EmdbExtractor.ExtractEmdbToMemory(path);
                        string name = qs["name"] ?? "";
                        if (dict == null || !dict.ContainsKey(name)) return (object)new { ok = false, error = "table not found", name };
                        return (object)new { ok = true, name, csv = dict.get_Item(name) };
                    }).GetAwaiter().GetResult();

                case "/save/auto":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        try { SlotController.AutoSave(); return (object)new { ok = true, message = "AutoSave dispatched" }; }
                        catch (Exception ex) { return (object)new { ok = false, error = ex.Message }; }
                    }).GetAwaiter().GetResult();

                case "/myteam":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        var teams = Il2CppListUtil.ToManaged(DataTeams.List);
                        for (int i = 0; i < teams.Count; i++)
                        {
                            var t = teams[i];
                            if (t != null && DataTeam.IsOwnedByUser(t))
                                return (object)new { ok = true, id = t.Id, name = t.Name, vrsPoints = t.ERS, mainSquad = t.MainSquad?.Count ?? 0, fullSquad = t.FullSquad?.Count ?? 0 };
                        }
                        return (object)new { ok = false, error = "user team not found" };
                    }).GetAwaiter().GetResult();

                case "/openorg":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        var team = DataTeams.Get(qs["team"] ?? "Spirit");
                        if (team == null) return (object)new { ok = false, error = "team not found" };
                        var mw = MainWindows.Instance;
                        if (mw == null) return (object)new { ok = false, error = "MainWindows not found" };
                        try
                        {
                            mw.SwitchWindows("Organization", team.Id, false);
                            return (object)new { ok = true, teamId = team.Id, message = "SwitchWindows Organization dispatched" };
                        }
                        catch (Exception ex)
                        {
                            return (object)new { ok = false, error = ex.InnerException?.Message ?? ex.Message };
                        }
                    }).GetAwaiter().GetResult();

                case "/kitdecals":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        var team = DataTeams.Get(qs["team"] ?? "Solstice");
                        if (team?.Kit?.Decals == null) return (object)new { ok = false, error = "team kit/decals not found" };
                        var rows = new List<object>();
                        for (int i = 0; i < team.Kit.Decals.Count; i++)
                        {
                            var d = team.Kit.Decals.get_Item(i);
                            if (d == null) continue;
                            rows.Add(new { kind = d.Kind, refId = d.RefId, island = d.Island, u = d.U, v = d.V, size = d.Size, rotation = d.RotationDeg, hidden = d.Hidden });
                        }
                        return (object)new { ok = true, teamId = team.Id, decals = rows };
                    }).GetAwaiter().GetResult();

                case "/kitselect":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        var win = UnityEngine.Object.FindObjectOfType<KitEditorWindow>();
                        if (win == null) return (object)new { ok = false, error = "KitEditorWindow not active" };
                        int kind = int.TryParse(qs["kind"], out var k) ? k : 0;
                        string id = qs["id"] ?? "";
                        win.OnSelectDecal(kind, id);
                        return (object)new { ok = true, kind, id };
                    }).GetAwaiter().GetResult();

                case "/kitsetpos":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        var win = UnityEngine.Object.FindObjectOfType<KitEditorWindow>();
                        if (win == null) return (object)new { ok = false, error = "KitEditorWindow not active" };
                        var decal = win.SelectedDrawn();
                        if (decal == null && win._draft != null) decal = win._draft.Find(win._selectedKind, win._selectedRef);
                        if (decal == null) return (object)new { ok = false, error = "no selected decal" };
                        float beforeU = decal.U;
                        float u = float.TryParse(qs["u"], NumberStyles.Float, CultureInfo.InvariantCulture, out var uv) ? uv : decal.U;
                        float v = float.TryParse(qs["v"], NumberStyles.Float, CultureInfo.InvariantCulture, out var vv) ? vv : decal.V;
                        win._draft.MoveDecal(decal, decal.Island, u, v, 0f);
                        win.Changed();
                        return (object)new { ok = true, beforeU, island = decal.Island, u, v };
                    }).GetAwaiter().GetResult();

                case "/kitdecalinfo":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        var win = UnityEngine.Object.FindObjectOfType<KitEditorWindow>();
                        if (win == null) return (object)new { ok = false, error = "KitEditorWindow not active" };
                        var decal = win.SelectedDrawn();
                        var layout = win._shirt?.Layout;
                        var islands = new List<object>();
                        if (layout?.Islands != null)
                        {
                            for (int i = 0; i < layout.Islands.Length; i++)
                            {
                                var isl = layout.Islands[i];
                                islands.Add(new { index = isl.Index, zone = isl.Zone, side = isl.Side, x = isl.Uv.x, y = isl.Uv.y, w = isl.Uv.width, h = isl.Uv.height, up = isl.UpAngleDeg });
                            }
                        }
                        return (object)new
                        {
                            ok = true,
                            selectedKind = win._selectedKind,
                            selectedRef = win._selectedRef,
                            dragging = win._dragging,
                            decal = decal == null ? null : new { kind = decal.Kind, refId = decal.RefId, island = decal.Island, u = decal.U, v = decal.V, size = decal.Size, rotation = decal.RotationDeg },
                            islands
                        };
                    }).GetAwaiter().GetResult();

                case "/kitstate":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        var win = UnityEngine.Object.FindObjectOfType<KitEditorWindow>();
                        if (win == null) return (object)new { ok = false, error = "KitEditorWindow not active" };
                        var draftIds = win._draft?._sponsorIds != null ? Il2CppListUtil.ToManaged(win._draft._sponsorIds) : new List<string>();
                        var teamIds = win._team?.SponsorList != null ? Il2CppListUtil.ToManaged(win._team.SponsorList) : new List<string>();
                        var entries = win.DecalEntries();
                        var summary = new List<object>();
                        if (entries != null)
                            for (int i = 0; i < entries.Count; i++)
                            {
                                var e = entries.get_Item(i);
                                summary.Add(new { kind = e.Item1, id = e.Item2, label = e.Item3 });
                            }
                        return (object)new { ok = true, draftSponsors = draftIds, teamSponsors = teamIds, decalRows = win._decalRows?.Count ?? 0, entries = summary };
                    }).GetAwaiter().GetResult();

                case "/openkitdirect":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        var team = DataTeams.Get(qs["team"] ?? "Solstice");
                        if (team == null) return (object)new { ok = false, error = "team not found" };
                        var wins = UnityEngine.Resources.FindObjectsOfTypeAll<OrganizationWindow>();
                        var win = wins != null && wins.Length > 0 ? wins[0] : null;
                        if (win == null) return (object)new { ok = false, error = "OrganizationWindow object not found" };
                        try
                        {
                            win.Init(team);
                            win._team = team;
                            win.OpenKitEditor();
                            return (object)new { ok = true, teamId = team.Id, message = "Init + OpenKitEditor called" };
                        }
                        catch (Exception ex)
                        {
                            return (object)new { ok = false, error = ex.InnerException?.Message ?? ex.Message };
                        }
                    }).GetAwaiter().GetResult();

                case "/openkit":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        var team = DataTeams.Get(qs["team"] ?? "Spirit");
                        if (team == null) return (object)new { ok = false, error = "team not found" };
                        var win = UnityEngine.Object.FindObjectOfType<OrganizationWindow>();
                        if (win == null) return (object)new { ok = false, error = "OrganizationWindow not active" };
                        win._team = team;
                        win.OpenKitEditor();
                        return (object)new { ok = true, teamId = team.Id, message = "OpenKitEditor called" };
                    }).GetAwaiter().GetResult();

                case "/repair/rankings":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        var t = Type.GetType("EM.ClubAndTourneySuite.BankruptTeamModule, EM.ClubAndTourneySuite");
                        var m = t?.GetMethod("RepairErsRankings", BindingFlags.Public | BindingFlags.Static);
                        if (m == null) return (object)new { ok = false, error = "BankruptTeamModule not loaded" };
                        try { return (object)new { ok = true, message = (string)m.Invoke(null, null) }; }
                        catch (Exception ex) { return (object)new { ok = false, error = ex.InnerException?.Message ?? ex.Message }; }
                    }).GetAwaiter().GetResult();

                case "/recover/teams":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        var t = Type.GetType("EM.ClubAndTourneySuite.BankruptTeamModule, EM.ClubAndTourneySuite");
                        var m = t?.GetMethod("DeepRecoverAllFromOtherSlots", BindingFlags.Public | BindingFlags.Static);
                        if (m == null) return (object)new { ok = false, error = "EM.ClubAndTourneySuite BankruptTeamModule not loaded" };
                        try { return (object)new { ok = true, message = (string)m.Invoke(null, null) }; }
                        catch (Exception ex) { return (object)new { ok = false, error = ex.InnerException?.Message ?? ex.Message }; }
                    }).GetAwaiter().GetResult();

                case "/probe/flush":
                    return MainThreadDispatcher.RunOnMainThread(() =>
                    {
                        Directory.CreateDirectory(ProbeStore.ProbeDir);
                        var snap = GameInspector.BuildGameSnapshot();
                        var tactics = GameInspector.DumpTacticsAndStrategies();
                        var tourneys = GameInspector.DumpTournaments();
                        var untrans = ProbeStore.GetUntranslated(2000);
                        File.WriteAllText(Path.Combine(ProbeStore.ProbeDir, "snapshot.json"), JsonSerializer.Serialize(snap, JsonOpts), Encoding.UTF8);
                        File.WriteAllText(Path.Combine(ProbeStore.ProbeDir, "tactics_dump.json"), JsonSerializer.Serialize(tactics, JsonOpts), Encoding.UTF8);
                        File.WriteAllText(Path.Combine(ProbeStore.ProbeDir, "tournaments_dump.json"), JsonSerializer.Serialize(tourneys, JsonOpts), Encoding.UTF8);
                        File.WriteAllText(Path.Combine(ProbeStore.ProbeDir, "untranslated_ui.json"), JsonSerializer.Serialize(untrans, JsonOpts), Encoding.UTF8);
                        return (object)new { ok = true, probeDir = ProbeStore.ProbeDir };
                    }).GetAwaiter().GetResult();

                default:
                    return new
                    {
                        error = $"Unknown route: {path}",
                        routes = new[]
                        {
                            "GET /health", "GET /snapshot", "GET /teams?filter=&femaleOnly=true", "GET /players?filter=donk", "GET /findplayer?id=donk", "GET /team?id=Spirit",
                            "GET /tournaments", "GET /tactics", "GET /i18n/dump?onlyMissing=true",
                            "GET /i18n/untranslated", "POST /i18n/reload", "GET /inspect/type?name=VrsModel",
                            "GET /inspect/ui?max=200", "GET /probe/events", "GET /logs", "POST /load/last", "POST /save/auto", "POST /repair/rankings", "POST /recover/teams", "GET /emdb/tables", "GET /emdb/table?name=teams.csv", "POST /probe/flush", "POST /rpc"
                        }
                    };
            }
        }

        private static void WriteJson(HttpListenerResponse resp, int status, object payload)
        {
            var json = JsonSerializer.Serialize(payload, JsonOpts);
            var bytes = Encoding.UTF8.GetBytes(json);
            resp.StatusCode = status;
            resp.ContentType = "application/json; charset=utf-8";
            resp.Headers.Add("Access-Control-Allow-Origin", "http://127.0.0.1");
            resp.ContentLength64 = bytes.Length;
            resp.OutputStream.Write(bytes, 0, bytes.Length);
            resp.OutputStream.Close();
        }

        public void Dispose()
        {
            try { _cts?.Cancel(); } catch { }
            try { _listener?.Stop(); } catch { }
            try { _listener?.Close(); } catch { }
        }
    }

    internal static class ProbeHooks
    {
        public static void Install(Harmony harmony, ManualLogSource log)
        {
            TryPatch(harmony, log, typeof(RoundTacticsUi), nameof(RoundTacticsUi.SetupNextRound), postfix: nameof(OnRoundTacticsOpen));
            TryPatch(harmony, log, typeof(TalkEventEngine), nameof(TalkEventEngine.CreateDialogBySubject), postfix: nameof(OnTalkDialogCreated));
            TryPatch(harmony, log, typeof(TournamentEngine), nameof(TournamentEngine.CreateSchedule), postfix: nameof(OnScheduleCreated));
            TryPatch(harmony, log, typeof(DataTournament), nameof(DataTournament.Finish), postfix: nameof(OnTournamentFinished));
        }

        private static void TryPatch(Harmony harmony, ManualLogSource log, Type targetType, string methodName, string prefix = null, string postfix = null)
        {
            try
            {
                var m = AccessTools.Method(targetType, methodName);
                if (m == null) { log.LogWarning($"[ProbeHooks] Missing {targetType.Name}.{methodName}"); return; }
                harmony.Patch(m,
                    prefix != null ? new HarmonyMethod(typeof(ProbeHooks), prefix) : null,
                    postfix != null ? new HarmonyMethod(typeof(ProbeHooks), postfix) : null);
            }
            catch (Exception ex)
            {
                log.LogWarning($"[ProbeHooks] Failed patching {targetType.Name}.{methodName}: {ex.Message}");
            }
        }

        private static void OnRoundTacticsOpen(RoundTacticsUi __instance)
        {
            try
            {
                string tName = __instance?.selectedTacticsNameTxt?.text ?? "";
                string tDesc = __instance?.selectedTacticsDescTxt?.text ?? "";
                ProbeStore.RecordEvent("tactics_ui", "RoundTacticsUi.SetupNextRound",
                    new Dictionary<string, object> { ["name"] = tName, ["desc"] = tDesc });
                ProbeStore.ObservePossibleUntranslated(tName, "RoundTacticsUi/selectedTacticsNameTxt", "Sim", "RoundTacticsUi");
                ProbeStore.ObservePossibleUntranslated(tDesc, "RoundTacticsUi/selectedTacticsDescTxt", "Sim", "RoundTacticsUi");
            }
            catch { }
        }

        private static void OnTalkDialogCreated(DialogSubject subject, string dynamicValue)
        {
            try
            {
                ProbeStore.RecordEvent("talk", $"TalkDialog created: {subject}",
                    new Dictionary<string, object> { ["subject"] = subject.ToString(), ["dynamicValue"] = dynamicValue ?? "" });
            }
            catch { }
        }

        private static void OnScheduleCreated()
        {
            try
            {
                ProbeStore.RecordEvent("calendar", $"TournamentEngine.CreateSchedule ({GlobalValues.CurrentDate:yyyy-MM-dd})");
            }
            catch { }
        }

        private static void OnTournamentFinished(DataTournament __instance)
        {
            try
            {
                if (__instance == null) return;
                ProbeStore.RecordEvent("tournament", $"Finished: {__instance.Name} ({__instance.Tier})",
                    new Dictionary<string, object> { ["id"] = __instance.Id, ["tier"] = __instance.Tier.ToString(), ["city"] = __instance.City ?? "" });
            }
            catch { }
        }
    }

    /// <summary>
    /// Game-update shim for EM.Sdk hooks whose original signatures were renamed/overloaded.
    /// Keeps third-party subscribers (winrate tuning / BetterMvp) working without touching EM.Sdk.dll.
    /// </summary>
    public static class SdkHookCompatModule
    {
        private static bool _installed;
        private static readonly HashSet<string> _recentMatchDispatch = new(StringComparer.Ordinal);
        private static readonly Queue<string> _recentMatchOrder = new();

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            if (_installed || harmony == null) return;
            _installed = true;
            try
            {
                // CompatibilityGate probes by name-only and returns null for overloads
                // such as MatchesEngine.EndMatch. Teach it the updated names/overloads.
                var probe = AccessTools.Method(typeof(EM.Sdk.CompatibilityGate), "ProbeSignature");
                if (probe != null)
                    harmony.Patch(probe, prefix: new HarmonyMethod(typeof(SdkHookCompatModule), nameof(ProbeSignaturePrefix)));

                // Hook MatchOddsCalculator.SeriesChance ([OK], 496B) instead of MatchesEngine.GetTeamOneSeriesChance
                // (48B wrapper with early call at +09). SeriesPlan.Team1SeriesChance is computed directly by SeriesChance.
                var winrateTarget = AccessTools.Method(typeof(MatchOddsCalculator), nameof(MatchOddsCalculator.SeriesChance),
                    new[] { typeof(Il2CppSystem.Collections.Generic.IReadOnlyList<float>), typeof(int) });
                var winratePostfix = AccessTools.Method(typeof(EM.Sdk.Hooks.WinrateHooks), "Postfix");
                if (winrateTarget != null && winratePostfix != null)
                    harmony.Patch(winrateTarget, postfix: new HarmonyMethod(winratePostfix));

                // EndMatch has 1/2/3-arg overloads. Patch the two event-carrying paths
                // with a dedup wrapper so nested overloads don't fire MVP twice.
                var end2 = AccessTools.Method(typeof(MatchesEngine), "EndMatch", new[] { typeof(DataMatch), typeof(SeriesResult) });
                var end3 = AccessTools.Method(typeof(MatchesEngine), "EndMatch", new[] { typeof(DataMatch), typeof(SeriesResult), typeof(bool) });
                var endPostfix = new HarmonyMethod(typeof(SdkHookCompatModule), nameof(EndMatchPostfix));
                if (end2 != null) harmony.Patch(end2, postfix: endPostfix);
                if (end3 != null) harmony.Patch(end3, postfix: endPostfix);

                var auto = AccessTools.Method(typeof(MatchesEngine), "AutoGenerateMatch", new[] { typeof(DataMatch), typeof(SeriesResult) });
                var autoPostfix = AccessTools.Method(typeof(EM.Sdk.Hooks.MatchHooks), "PostfixAutoGenerate");
                if (auto != null && autoPostfix != null)
                    harmony.Patch(auto, postfix: new HarmonyMethod(autoPostfix));

                // If another plugin calls EM.Sdk TryInstall after us, route it to this shim
                // instead of letting the stale SDK code fail on the renamed target.
                var winrateInstall = AccessTools.Method(typeof(EM.Sdk.Hooks.WinrateHooks), "TryInstall");
                if (winrateInstall != null)
                    harmony.Patch(winrateInstall, prefix: new HarmonyMethod(typeof(SdkHookCompatModule), nameof(WinrateTryInstallPrefix)));
                var matchInstall = AccessTools.Method(typeof(EM.Sdk.Hooks.MatchHooks), "TryInstall");
                if (matchInstall != null)
                    harmony.Patch(matchInstall, prefix: new HarmonyMethod(typeof(SdkHookCompatModule), nameof(MatchTryInstallPrefix)));

                log?.LogInfo("[SdkHookCompat] Updated match hooks installed: MatchOddsCalculator.SeriesChance + EndMatch(2/3) + AutoGenerateMatch.");
            }
            catch (Exception ex)
            {
                log?.LogWarning($"[SdkHookCompat] Install failed: {ex}");
            }
        }

        /// <summary>
        /// Resolves a type by full or simple name via Assembly.GetType.
        /// </summary>
        public static Type FindTypeNoScan(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName)) return null;
            var direct = Type.GetType(typeName, throwOnError: false);
            if (direct != null) return direct;

            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            // Check EsportsManager assembly first, then other loaded assemblies via GetType.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < assemblies.Length; i++)
                {
                    var asm = assemblies[i];
                    if (asm == null) continue;
                    string asmName = asm.GetName().Name ?? "";
                    bool isPrimary = asmName.Equals("EsportsManager", StringComparison.OrdinalIgnoreCase) ||
                                     asmName.StartsWith("EM.", StringComparison.OrdinalIgnoreCase) ||
                                     asmName.StartsWith("ESM26.", StringComparison.OrdinalIgnoreCase);
                    if ((pass == 0) != isPrimary) continue;
                    try
                    {
                        var found = asm.GetType(typeName, throwOnError: false, ignoreCase: false);
                        if (found != null) return found;
                    }
                    catch { }
                }
            }
            return null;
        }

        private static bool ProbeSignaturePrefix(EM.Core.HookSignatureExpectation exp, ref bool __result)
        {
            try
            {
                var type = FindTypeNoScan(exp.TypeName);
                if (type == null) { __result = false; return false; }
                var methodName = exp.MethodName;
                if (type == typeof(MatchesEngine) && methodName == "GetTeamOneWinPercentage")
                    methodName = "GetTeamOneSeriesChance";
                __result = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)
                    .Any(m => string.Equals(m.Name, methodName, StringComparison.Ordinal));
            }
            catch { __result = false; }
            return false;
        }

        private static void EndMatchPostfix(DataMatch __0)
        {
            try
            {
                var id = __0?.Id;
                if (!string.IsNullOrEmpty(id))
                {
                    if (!_recentMatchDispatch.Add(id)) return;
                    _recentMatchOrder.Enqueue(id);
                    while (_recentMatchOrder.Count > 256)
                    {
                        string oldest = _recentMatchOrder.Dequeue();
                        _recentMatchDispatch.Remove(oldest);
                    }
                }
                typeof(EM.Sdk.Hooks.MatchHooks).GetMethod("PostfixEndMatch", BindingFlags.NonPublic | BindingFlags.Static)?.Invoke(null, new object[] { __0 });
            }
            catch { }
        }

        private static bool WinrateTryInstallPrefix(Harmony harmony, ManualLogSource log, ref bool __result)
        {
            Initialize(harmony, log);
            __result = true;
            return false;
        }

        private static bool MatchTryInstallPrefix(Harmony harmony, ManualLogSource log, ref bool __result)
        {
            Initialize(harmony, log);
            __result = true;
            return false;
        }
    }

    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInDependency(EM.Framework.FrameworkInfo.Guid)]
    public sealed class AiBridgeProbePlugin : BasePlugin
    {
        public const string PluginGuid = "com.esportsmanager.modkit.aibridgeprobe";
        public const string PluginName = "EM AI Bridge & Probe";
        public const string PluginVersion = "1.0.0";

        private ConfigEntry<bool> _enabled;
        private ConfigEntry<int> _port;
        private ConfigEntry<string> _token;
        private ConfigEntry<bool> _autoUiScan;
        private ConfigEntry<bool> _writeEvents;
        private AiBridgeServer _server;
        private Harmony _harmony;

        public override void Load()
        {
            _enabled = Config.Bind("Bridge", "Enabled", true, "Enable local 127.0.0.1 HTTP/JSON-RPC AI Bridge");
            _port = Config.Bind("Bridge", "Port", 27499, "Localhost HTTP port for AI Bridge");
            _token = Config.Bind("Bridge", "AuthToken", "", "Local X-EM-Token auth secret (auto-generated on first launch if empty)");
            if (string.IsNullOrWhiteSpace(_token.Value))
            {
                _token.Value = Guid.NewGuid().ToString("N");
                try { Config.Save(); } catch { }
            }
            _autoUiScan = Config.Bind("Probe", "AutoScanUntranslatedUi", false, "Passively scan visible TMP_Text for untranslated English strings");
            _writeEvents = Config.Bind("Probe", "WriteEventsToDisk", true, "Append lifecycle probe events to BepInEx/config/EM.ModSuite/probe/probe-events.jsonl");

            ProbeStore.ProbeDir = Path.Combine(Paths.ConfigPath, "EM.ModSuite", "probe");
            ProbeStore.WriteEventsToDisk = _writeEvents.Value;
            MainThreadDispatcher.EnableAutoUiScan = _autoUiScan.Value;

            _harmony = new Harmony(PluginGuid);
            SdkHookCompatModule.Initialize(_harmony, Log);

            var gate = EM.Sdk.CompatibilityGate.Check(Log, PluginName);
            Log.LogInfo($"[{PluginName}] CompatibilityGate Passed={gate.Passed} Unity={gate.ReportedUnityVersion}");

            ClassInjector.RegisterTypeInIl2Cpp<MainThreadDispatcher>();
            AddComponent<MainThreadDispatcher>();

            ProbeHooks.Install(_harmony, Log);

            if (_enabled.Value)
            {
                try
                {
                    _server = new AiBridgeServer(_port.Value, _token.Value, Log);
                    _server.Start();
                }
                catch (Exception ex)
                {
                    Log.LogError($"[{PluginName}] Failed to start HTTP bridge on port {_port.Value}: {ex}");
                }
            }

            ProbeStore.RecordEvent("startup", $"{PluginName} v{PluginVersion} ready on port {_port.Value}");
            Log.LogInfo($"[{PluginName}] Ready.");
        }

        public override bool Unload()
        {
            _server?.Dispose();
            _harmony?.UnpatchSelf();
            return base.Unload();
        }
    }
}
