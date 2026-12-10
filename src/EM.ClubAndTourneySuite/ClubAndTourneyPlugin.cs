using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using EM.ZhAndVrsPatch;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EM.ClubAndTourneySuite
{
    internal static class SafeSuiteBridge
    {
        public const string BridgeGuid = "com.esportsmanager.modkit.aibridgeprobe";

        public static bool IsBridgeLoaded()
        {
            try
            {
                var plugins = IL2CPPChainloader.Instance?.Plugins;
                return plugins != null && plugins.ContainsKey(BridgeGuid);
            }
            catch { return false; }
        }

        public static void RecordEvent(string category, string summary, Dictionary<string, object> data = null)
        {
            if (!IsBridgeLoaded()) return;
            try { RecordEventImpl(category, summary, data); } catch { }
        }

        public static void RegisterBridgeHooks(Action onReload, Func<object> onHealth)
        {
            if (!IsBridgeLoaded()) return;
            try { RegisterHooksImpl(onReload, onHealth); } catch { }
        }

        public static void TriggerReloadAll()
        {
            if (IsBridgeLoaded())
            {
                try { RaiseReloadImpl(); return; } catch { }
            }
            ClubAndTourneyPlugin.ReloadAllLocalModules();
            try { ZhAndVrsPlugin.ReloadNow(); } catch { }
        }

        public static int GetUntranslatedCount()
        {
            if (!IsBridgeLoaded()) return 0;
            try { return GetUntranslatedCountImpl(); } catch { return 0; }
        }

        public static string ExportUntranslatedJson()
        {
            if (!IsBridgeLoaded()) return "未启用 EM.AiBridgeProbe 插件，无法导出探针缓存。";
            return ExportUntranslatedImpl();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RecordEventImpl(string category, string summary, Dictionary<string, object> data) =>
            EM.AiBridgeProbe.ProbeStore.RecordEvent(category, summary, data);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RegisterHooksImpl(Action onReload, Func<object> onHealth)
        {
            EM.AiBridgeProbe.BridgeBus.OnReloadLocalizationRequested += onReload;
            EM.AiBridgeProbe.BridgeBus.OnExtraHealthRequested += onHealth;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RaiseReloadImpl() => EM.AiBridgeProbe.BridgeBus.RaiseReloadLocalization();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetUntranslatedCountImpl() => EM.AiBridgeProbe.ProbeStore.GetUntranslated(10000).Count;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ExportUntranslatedImpl()
        {
            Directory.CreateDirectory(EM.AiBridgeProbe.ProbeStore.ProbeDir);
            string json = JsonSerializer.Serialize(EM.AiBridgeProbe.ProbeStore.GetUntranslated(2000), new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string stampedPath = Path.Combine(EM.AiBridgeProbe.ProbeStore.ProbeDir, $"untranslated_ui_{stamp}.json");
            File.WriteAllText(stampedPath, json, Encoding.UTF8);
            File.WriteAllText(Path.Combine(EM.AiBridgeProbe.ProbeStore.ProbeDir, "untranslated_ui.json"), json, Encoding.UTF8);
            return $"已导出未汉化 UI 文本清单（{DateTime.Now:yyyy-MM-dd HH:mm:ss}）：{stampedPath}";
        }
    }

    internal static class Il2CppListUtil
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

    public static class SuiteConfig
    {
        public static ConfigEntry<KeyCode> PanelHotkey;
        public static ConfigEntry<bool> EnableDynamicTournaments;
        public static ConfigEntry<bool> EnableT1Rotation;
        public static ConfigEntry<int> T1FlagshipSlotCount;
        public static ConfigEntry<bool> EnableTrophyCustomization;
        public static ConfigEntry<bool> MajorSplitEuNonEu;
        public static ConfigEntry<bool> IncludeLasVegasEasterEgg;
        public static ConfigEntry<int> T2RatioWeight;
        public static ConfigEntry<int> T3RatioWeight;
        public static ConfigEntry<int> T4RatioWeight;
        public static ConfigEntry<int> ExtraT3Count;
        public static ConfigEntry<int> ExtraT4Count;
        public static ConfigEntry<bool> RelaxT3T4Overlap;
        public static ConfigEntry<bool> EnableAutoAlpha;
        public static ConfigEntry<bool> AutoAlphaIncludePortraits;
        public static ConfigEntry<bool> AutoAlphaPadToSquare;
        public static ConfigEntry<int> AutoAlphaColorTolerance;
        public static ConfigEntry<int> AutoAlphaFeatherRange;
        public static ConfigEntry<bool> EnableSponsorRealism;
        public static ConfigEntry<bool> EnableCustomSponsors;
        public static ConfigEntry<bool> EnableKitSponsorSlotPatch;
        public static ConfigEntry<bool> AutoAlignKitCenterline;
        public static ConfigEntry<float> AutoAlignKitCenterlineThreshold;
        public static ConfigEntry<KeyCode> KitEditorCenterlineHoldKey;
        public static ConfigEntry<bool> EnableLogTimestamps;

        public static string ModSuiteDir => Path.Combine(Paths.ConfigPath, "EM.ModSuite");
        public static string CustomTourneyLogosDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "AppData", "LocalLow", "NeuronaGames", "EsportsManager", "CustomAssets", "Tournaments");
    }

    // =========================================================================
    // MODULE 1: BANKRUPT / KILL TEAM (with full recovery snapshots + bulk undo)
    // =========================================================================
    public sealed class DisbandedPlayerSnapshot
    {
        public string PlayerId { get; set; }
        public string TeamId { get; set; }
        public bool Retired { get; set; }
        public bool WillRetire { get; set; }
    }

    public sealed class DisbandedRecord
    {
        public int SchemaVersion { get; set; } = 2;
        public string TeamId { get; set; }
        public string TeamName { get; set; }
        public bool PlayersRetired { get; set; }
        public string DisbandedAtUtc { get; set; }

        // Legacy v1 field kept for old records and migration.
        public List<string> AffectedPlayerIds { get; set; } = new();

        // Recovery snapshot (v2). Empty on records created by older builds.
        public List<DisbandedPlayerSnapshot> Players { get; set; } = new();
        public List<string> MainSquad { get; set; } = new();
        public List<string> FullSquad { get; set; } = new();
        public List<string> FullStaff { get; set; } = new();
        public List<string> SponsorList { get; set; } = new();
        public List<string> RemovedTournamentIds { get; set; } = new();
        public bool HasBudgetSnapshot { get; set; }
        public int TransferBudget { get; set; }
        public int OperationalBudget { get; set; }
        public int WageBudget { get; set; }
        public int MarketingBudget { get; set; }
        public int StartBudget { get; set; }
    }

    public static class BankruptTeamModule
    {
        private static ManualLogSource _log;
        private static Dictionary<string, DisbandedRecord> _records = new(StringComparer.Ordinal);
        public static DataTeam CurrentViewedOrgTeam;
        public static OrganizationWindow CurrentOrgWindow;

        private static string _recordPath;

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _log = log;

            // 1. Remove disbanded teams from VRS/ERS rankings (with versioned fast-path cache)
            PatchSafe(harmony, typeof(DataTeams), nameof(DataTeams.ERSTable), postfix: nameof(OnErsTablePostfix));
            PatchSafe(harmony, typeof(DataTeams), nameof(DataTeams.ERSPlaces), postfix: nameof(OnErsPlacesPostfix));
            PatchSafe(harmony, typeof(DataTeams), nameof(DataTeams.GetERSPlace), postfix: nameof(OnGetErsPlacePostfix));
            PatchSafe(harmony, typeof(DataStandings), nameof(DataStandings.RecomputeAll), postfix: nameof(OnStandingsInvalidatedPostfix));
            PatchSafe(harmony, typeof(DataStandings), nameof(DataStandings.Load), postfix: nameof(OnStandingsInvalidatedPostfix));
            PatchSafe(harmony, typeof(DataStandings), nameof(DataStandings.StartCareer), postfix: nameof(OnStandingsInvalidatedPostfix));

            // 2. Block disbanded teams from tournament invites, auto-fill, and eligibility
            PatchSafe(harmony, typeof(TournamentEngine), nameof(TournamentEngine.GetAvailableTeams), postfix: nameof(OnAvailableTeamsPostfix));
            PatchSafe(harmony, typeof(TournamentEngine), nameof(TournamentEngine.IsTeamInviteEligible), prefix: nameof(OnTeamEligiblePrefix));
            PatchSafe(harmony, typeof(TournamentEngine), nameof(TournamentEngine.CanParticipateInTournament), prefix: nameof(OnTeamEligiblePrefix));
            PatchSafe(harmony, typeof(TournamentEngine), nameof(TournamentEngine.IsAutoFillEligible), prefix: nameof(OnAutoFillEligiblePrefix));

            // 3. Track OrganizationWindow to display static "已破产解散" banner & disable roster buyout on dead clubs
            // Note: OrganizationWindow.Init(T) is inherited generic; hook Renew & OnEnable & OnDisable cleanly!
            PatchSafe(harmony, typeof(OrganizationWindow), nameof(OrganizationWindow.Renew), postfix: nameof(OnOrgWindowRefresh));
            PatchSafe(harmony, typeof(OrganizationWindow), nameof(OrganizationWindow.OnEnable), postfix: nameof(OnOrgWindowRefresh));
            PatchSafe(harmony, typeof(OrganizationWindow), nameof(OrganizationWindow.OnDisable), postfix: nameof(OnOrgWindowDisable));
        }

        private static void PatchSafe(Harmony harmony, Type t, string method, string prefix = null, string postfix = null)
        {
            try
            {
                var m = AccessTools.Method(t, method);
                if (m == null) { _log.LogWarning($"[BankruptTeam] Missing {t.Name}.{method}"); return; }
                harmony.Patch(m,
                    prefix != null ? new HarmonyMethod(typeof(BankruptTeamModule), prefix) : null,
                    postfix != null ? new HarmonyMethod(typeof(BankruptTeamModule), postfix) : null);
            }
            catch (Exception ex) { _log.LogWarning($"[BankruptTeam] Patch error {t.Name}.{method}: {ex.Message}"); }
        }

        public static bool IsDisbandedSafe(DataTeam team)
        {
            return team != null && team.IsDisbanded;
        }

        public static int RecoveryRecordCount => TryLoadRecords(out _) ? _records.Count : 0;

        public static bool HasRecoveryRecord(string teamId) =>
            !string.IsNullOrEmpty(teamId) && TryLoadRecords(out _) && _records.ContainsKey(teamId);

        /// <summary>
        /// Disbands a club while retaining history and trophies.
        /// Persists a recovery snapshot (squad, staff, sponsors, budget, tournaments) before mutation.
        /// retirePlayers=true retires squad players; false releases them to free agency.
        /// </summary>
        public static string KillTeam(DataTeam team, bool retirePlayers)
        {
            if (team == null) return "队伍为空";
            if (DataTeam.IsOwnedByUser(team)) return "不能解散玩家自己执教的俱乐部";

            if (!TryLoadRecords(out string error)) return error;
            if (team.IsDisbanded) return "队伍已经解散。";
            if (_records.ContainsKey(team.Id) && (team.FullSquad == null || team.FullSquad.Count == 0))
                return "本生涯已有该队的恢复记录，当前阵容为空，请先核对。";
            // A crash before the native save can leave a journal for a still-active club.
            // File.Replace retains the previous journal when taking a fresh recovery point.
            var rec = CaptureSnapshot(team, retirePlayers);
            if (rec.FullSquad.Concat(rec.MainSquad).Except(rec.Players.Select(p => p.PlayerId)).Any())
                return "阵容快照不完整，已取消解散。";

            try
            {
            // Persist recovery snapshot before mutating team state.
                _records[team.Id] = rec;
                try { SaveRecords(); }
                catch (Exception ex)
                {
                    _records.Remove(team.Id);
                    return $"保存恢复记录失败，已取消解散：{ex.Message}";
                }

                // 1. Mark native disbanded flag (persisted in save!)
                team.IsDisbanded = true;
                InvalidateDisbandedRankCache();

                // 2. Process all players in full squad & main squad
                var playersToHandle = new List<DataPlayer>();
                for (int i = 0; i < rec.Players.Count; i++)
                {
                    try
                    {
                        var p = DataPlayers.Get(rec.Players[i].PlayerId);
                        if (p != null) playersToHandle.Add(p);
                    }
                    catch { }
                }

                foreach (var p in playersToHandle)
                {
                    try
                    {
                        try { team.RemoveUser(p); } catch { }
                        if (retirePlayers)
                        {
                            p.Retired = true;
                            p.WillRetire = false;
                        }
                    }
                    catch { }
                }

                team.MainSquad?.Clear();
                team.FullSquad?.Clear();
                try { team.SponsorList?.Clear(); } catch { }
                try { team.RaiseMainSquadChanged(); } catch { }
                try { team.RaiseFullSquadChanged(); } catch { }

                // 3. Remove from upcoming/unstarted tournaments without touching finished history!
                try
                {
                    var activeT = Il2CppListUtil.ToManaged(DataTournaments.ActiveTournaments);
                    for (int i = 0; i < activeT.Count; i++)
                    {
                        var tour = activeT[i];
                        if (tour == null) continue;
                        if (tour.State == TournamentState.Upcoming || tour.State == TournamentState.Registration)
                        {
                            try
                            {
                                if (tour.Participants != null && tour.Participants.ContainsKey(team.Id))
                                {
                                    if (!rec.RemovedTournamentIds.Contains(tour.Id)) rec.RemovedTournamentIds.Add(tour.Id);
                                    tour.RemoveParticipant(team.Id);
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }

                // 4. Refresh ERS/VRS ranking caches
                try
                {
                    DataTeams.InvalidateMaxErsCache();
                }
                catch { }

                // Persist the final state as well (player snapshots / removed tournaments).
                SaveRecords();

                string modeStr = retirePlayers ? "破产解散 + 全队选手退役" : "破产解散（选手已转为自由人）";
                string msg = $"已执行【{team.Name}】{modeStr}（处理 {playersToHandle.Count} 名选手，已写入可完整回退的快照：阵容/职员/赞助/预算/赛事报名）。";
                _log.LogInfo($"[BankruptTeam] {msg}");
                SafeSuiteBridge.RecordEvent("bankrupt_team", msg, new Dictionary<string, object>
                {
                    ["teamId"] = team.Id,
                    ["teamName"] = team.Name,
                    ["retirePlayers"] = retirePlayers,
                    ["playerCount"] = playersToHandle.Count,
                    ["snapshotVersion"] = rec.SchemaVersion
                });
                return msg;
            }
            catch (Exception ex)
            {
                _log.LogError($"[BankruptTeam] KillTeam failed for {team.Name}: {ex}");
                return $"执行失败（已保留回退快照，可点击恢复）: {ex.Message}";
            }
        }

        /// <summary>
        /// Full undo for one club. Restores squad/staff/sponsor/budget/tournament state
        /// when a v2 snapshot exists, and reconstructs a usable roster from legacy
        /// AffectedPlayerIds records created by older versions of this mod.
        /// </summary>
        public static string RestoreTeam(DataTeam team)
        {
            if (team == null) return "队伍为空";
            if (!TryLoadRecords(out string error)) return error;
            if (!team.IsDisbanded) return "队伍当前正常存续。";
            if (!_records.ContainsKey(team.Id)) return "当前生涯缺少该队解散快照，无法撤销解散。";
            var outcome = RestoreTeamInternal(team, removeRecord: true);
            if (outcome.Error != null) return outcome.Error;
            if (!outcome.Found) return "恢复失败：未找到该队伍。";
            if (outcome.SkippedOwned) return "不能恢复玩家自己执教的俱乐部。";

            string extra = outcome.HadRecord
                ? $"已回退 {outcome.PlayersRestored} 名选手、{outcome.TournamentsRestored} 项赛事报名"
                : "原记录缺失，仅清除了破产/解散标记";
            if (outcome.PlayersSkipped > 0)
                extra += $"，{outcome.PlayersSkipped} 名选手已加盟其他俱乐部故未强制拉回";
            return $"已恢复【{team.Name}】为正常存续状态（{extra}）。";
        }

        /// <summary>
        /// One-click rescue for accidental mass disbanding. Restores every recorded
        /// club still marked as disbanded in the current career.
        /// </summary>
        public static string RestoreAllDisbanded()
        {
            if (!TryLoadRecords(out string error)) return error;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                var all = Il2CppListUtil.ToManaged(DataTeams.List);
                for (int i = 0; i < all.Count; i++)
                {
                    var t = all[i];
                    if (t != null && t.IsDisbanded && !string.IsNullOrEmpty(t.Id) && _records.ContainsKey(t.Id)) ids.Add(t.Id);
                }
            }
            catch { }

            int teamsRestored = 0, players = 0, tournaments = 0, skippedOwned = 0, missing = 0;
            foreach (var id in ids.ToList())
            {
                DataTeam team = null;
                try { team = DataTeams.Get(id); } catch { }
                if (team == null) { missing++; continue; }
                if (DataTeam.IsOwnedByUser(team)) { skippedOwned++; continue; }

                var outcome = RestoreTeamInternal(team, removeRecord: true);
                if (outcome.Error != null) return $"已处理 {teamsRestored} 队。{outcome.Error}";
                if (outcome.Found && !outcome.SkippedOwned) teamsRestored++;
                players += outcome.PlayersRestored;
                tournaments += outcome.TournamentsRestored;
            }

            try { RepairErsRankings(); } catch { }
            string msg = $"一键恢复完成：已恢复 {teamsRestored} 支战队、{players} 名选手、{tournaments} 项赛事报名；VRS 排名已重排。";
            if (skippedOwned > 0) msg += $" 跳过玩家执教俱乐部 {skippedOwned} 支。";
            if (missing > 0) msg += $" 有 {missing} 条记录对应的队伍不在当前存档。";
            _log?.LogInfo($"[BankruptTeam] {msg}");
            SafeSuiteBridge.RecordEvent("restore_all_teams", msg, new Dictionary<string, object>
            {
                ["teams"] = teamsRestored,
                ["players"] = players,
                ["tournaments"] = tournaments
            });
            return msg;
        }

        /// <summary>
        /// Recompute compact VRS positions and write them into DataTeam.PrevRank.
        /// This fixes UI rows that still show old ordinal numbers after a top team
        /// was disbanded/removed (e.g. #1 gone but old #2 still displayed as #2).
        /// </summary>
        public static string RepairErsRankings()
        {
            int count = 0;
            try
            {
                var table = Il2CppListUtil.ToManaged(DataTeams.ERSTable());
                for (int i = 0; i < table.Count; i++)
                {
                    var t = table[i];
                    if (t == null) continue;
                    try { t.PrevRank = i + 1; count++; } catch { }
                }
                try { DataTeams.InvalidateMaxErsCache(); } catch { }
                _log?.LogInfo($"[BankruptTeam] VRS ranking repaired: {count} teams re-numbered 1..{count}.");
                return $"VRS 排名修复完成：已按当前积分重新压缩为连续排名（{count} 支队伍）。";
            }
            catch (Exception ex)
            {
                return $"VRS 排名修复失败: {ex.Message}";
            }
        }

        private sealed class RestoreOutcome
        {
            public string Error;
            public bool Found;
            public bool HadRecord;
            public bool SkippedOwned;
            public int PlayersRestored;
            public int PlayersSkipped;
            public int TournamentsRestored;
        }

        private static RestoreOutcome RestoreTeamInternal(DataTeam team, bool removeRecord)
        {
            var outcome = new RestoreOutcome();
            if (team == null || string.IsNullOrEmpty(team.Id)) return outcome;
            outcome.Found = true;
            if (DataTeam.IsOwnedByUser(team)) { outcome.SkippedOwned = true; return outcome; }

            _records.TryGetValue(team.Id, out var rec);
            outcome.HadRecord = rec != null;

            if (rec != null)
            {
                var playerSnaps = rec.Players;
                if (playerSnaps == null || playerSnaps.Count == 0)
                {
                    playerSnaps = new List<DisbandedPlayerSnapshot>();
                    if (rec.AffectedPlayerIds != null)
                        foreach (var pid in rec.AffectedPlayerIds)
                            if (!string.IsNullOrEmpty(pid))
                                playerSnaps.Add(new DisbandedPlayerSnapshot { PlayerId = pid, TeamId = rec.TeamId });
                }

                var restoredIds = new List<string>();
                foreach (var snap in playerSnaps)
                {
                    if (snap == null || string.IsNullOrEmpty(snap.PlayerId)) continue;
                    DataPlayer p = null;
                    try { p = DataPlayers.Get(snap.PlayerId); } catch { }
                    if (p == null) continue;

                    // Do not steal a player who has legitimately joined another club after
                    // the accidental disband. Free agents / still-owned players are restored.
                    if ((!string.IsNullOrEmpty(p.TeamId) && p.TeamId != team.Id) || (p.Retired && !rec.PlayersRetired && !snap.Retired))
                    {
                        outcome.PlayersSkipped++;
                        continue;
                    }

                    try
                    {
                        p.Retired = snap.Retired;
                        p.WillRetire = snap.WillRetire;
                        p.TeamId = team.Id;
                        try { team.AddUser(p); } catch { }
                        restoredIds.Add(p.Id);
                        outcome.PlayersRestored++;
                    }
                    catch (Exception ex)
                    {
                        outcome.Error = $"恢复 {p.Id} 失败，已保留记录供重试：{ex.Message}";
                        return outcome;
                    }
                }

                var main = CleanIdList(rec.MainSquad);
                var full = CleanIdList(rec.FullSquad).Where(restoredIds.Contains).ToList();
                foreach (var id in SnapshotStringList(team.FullSquad))
                    if (DataPlayers.Get(id)?.TeamId == team.Id && !full.Contains(id)) full.Add(id);
                if (full.Count == 0) full = new List<string>(restoredIds);
                foreach (var pid in restoredIds)
                    if (!full.Contains(pid)) full.Add(pid);
                if (main.Count == 0) main = full.Take(5).ToList();
                full = full.Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
                main = main.Where(id => full.Contains(id)).Distinct().ToList();
                if (main.Count == 0) main = full.Take(5).ToList();

                ReplaceStringList(team.FullSquad, full);
                ReplaceStringList(team.MainSquad, main);
                // Disbanding does not remove staff. Their current contracts remain authoritative.
                if (rec.SponsorList != null && rec.SponsorList.Count > 0 && team.SponsorList != null)
                    ReplaceStringList(team.SponsorList, CleanIdList(rec.SponsorList));
                else
                    try { team.InitSponsors(); } catch { }

                if (rec.HasBudgetSnapshot)
                {
                    try { team.TransferBudget = rec.TransferBudget; } catch { }
                    try { team.OperationalBudget = rec.OperationalBudget; } catch { }
                    try { team.WageBudget = rec.WageBudget; } catch { }
                    try { team.MarketingBudget = rec.MarketingBudget; } catch { }
                    try { team.StartBudget = rec.StartBudget; } catch { }
                }

                if (rec.RemovedTournamentIds != null)
                {
                    foreach (var tid in rec.RemovedTournamentIds)
                    {
                        if (string.IsNullOrEmpty(tid)) continue;
                        try
                        {
                            var tour = DataTournaments.Get(tid);
                            if (tour != null && (tour.State == TournamentState.Upcoming || tour.State == TournamentState.Registration) &&
                                tour.Participants != null && !tour.Participants.ContainsKey(team.Id))
                            {
                                tour.AddParticipant(team.Id);
                                outcome.TournamentsRestored++;
                            }
                        }
                        catch { }
                    }
                }

                team.IsDisbanded = false;
                InvalidateDisbandedRankCache();
                if (removeRecord)
                {
                    _records.Remove(team.Id);
                    try { SaveRecords(); }
                    catch (Exception ex) { outcome.Error = $"已恢复球队，但恢复记录未能更新：{ex.Message}"; }
                }
            }

            try { team.RaiseMainSquadChanged(); } catch { }
            try { team.RaiseFullSquadChanged(); } catch { }
            try { DataTeams.InvalidateMaxErsCache(); } catch { }
            return outcome;
        }

        private static DisbandedRecord CaptureSnapshot(DataTeam team, bool retirePlayers)
        {
            var rec = new DisbandedRecord
            {
                SchemaVersion = 2,
                TeamId = team.Id,
                TeamName = team.Name,
                PlayersRetired = retirePlayers,
                DisbandedAtUtc = DateTime.UtcNow.ToString("O"),
                MainSquad = SnapshotStringList(team.MainSquad),
                FullSquad = SnapshotStringList(team.FullSquad),
                FullStaff = SnapshotStringList(team.FullStaff),
                SponsorList = SnapshotStringList(team.SponsorList),
                HasBudgetSnapshot = true,
                TransferBudget = team.TransferBudget,
                OperationalBudget = team.OperationalBudget,
                WageBudget = team.WageBudget,
                MarketingBudget = team.MarketingBudget,
                StartBudget = team.StartBudget
            };

            try
            {
                var players = Il2CppListUtil.ToManaged(team.GetAllPlayers());
                for (int i = 0; i < players.Count; i++)
                {
                    var p = players[i];
                    if (p == null || string.IsNullOrEmpty(p.Id)) continue;
                    rec.Players.Add(new DisbandedPlayerSnapshot
                    {
                        PlayerId = p.Id,
                        TeamId = p.TeamId,
                        Retired = p.Retired,
                        WillRetire = p.WillRetire
                    });
                    if (!rec.AffectedPlayerIds.Contains(p.Id)) rec.AffectedPlayerIds.Add(p.Id);
                }
            }
            catch { }

            try
            {
                var active = Il2CppListUtil.ToManaged(DataTournaments.ActiveTournaments);
                for (int i = 0; i < active.Count; i++)
                {
                    var tour = active[i];
                    if (tour == null) continue;
                    if (tour.State != TournamentState.Upcoming && tour.State != TournamentState.Registration) continue;
                    if (tour.Participants != null && tour.Participants.ContainsKey(team.Id))
                        rec.RemovedTournamentIds.Add(tour.Id);
                }
            }
            catch { }

            return rec;
        }

        private static List<string> SnapshotStringList(Il2CppSystem.Collections.Generic.List<string> list)
        {
            var result = new List<string>();
            if (list == null) return result;
            try
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var value = list.get_Item(i);
                    if (!string.IsNullOrEmpty(value)) result.Add(value);
                }
            }
            catch { }
            return result;
        }

        private static List<string> CleanIdList(List<string> list) =>
            list == null ? new List<string>() : list.Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();

        private static void ReplaceStringList(Il2CppSystem.Collections.Generic.List<string> target, List<string> values)
        {
            if (target == null) throw new InvalidOperationException("存档名单尚未初始化");
            target.Clear();
            foreach (var value in values)
                if (!string.IsNullOrEmpty(value)) target.Add(value);
        }

        private static void MigrateLegacyRecord(DisbandedRecord rec)
        {
            if (rec == null) return;
            if (rec.Players == null) rec.Players = new List<DisbandedPlayerSnapshot>();
            if (rec.AffectedPlayerIds == null) rec.AffectedPlayerIds = new List<string>();
            if (rec.MainSquad == null) rec.MainSquad = new List<string>();
            if (rec.FullSquad == null) rec.FullSquad = new List<string>();
            if (rec.FullStaff == null) rec.FullStaff = new List<string>();
            if (rec.SponsorList == null) rec.SponsorList = new List<string>();
            if (rec.RemovedTournamentIds == null) rec.RemovedTournamentIds = new List<string>();

            if (rec.Players.Count == 0 && rec.AffectedPlayerIds.Count > 0)
            {
                foreach (var pid in rec.AffectedPlayerIds)
                    if (!string.IsNullOrEmpty(pid))
                        rec.Players.Add(new DisbandedPlayerSnapshot { PlayerId = pid, TeamId = rec.TeamId });
            }

            if (rec.FullSquad.Count == 0 && rec.Players.Count > 0)
                rec.FullSquad = rec.Players.Select(p => p.PlayerId).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            if (rec.MainSquad.Count == 0 && rec.FullSquad.Count > 0)
                rec.MainSquad = rec.FullSquad.Take(5).ToList();
            if (rec.SchemaVersion < 2) rec.SchemaVersion = 2;
        }

        // Keep the public bridge entry point as a read-only preview.
        public static string DeepRecoverAllFromOtherSlots() => ReviewDeepRecovery(false, false);

        private static string _reviewedRecovery;
        public static string ReviewDeepRecovery(bool confirm) => ReviewDeepRecovery(confirm, true);

        public static string ReviewDeepRecoveryPreview(out List<string> previewRows)
        {
            return ReviewDeepRecoveryInternal(confirm: false, fromPanel: true, out previewRows);
        }

        private static string ReviewDeepRecovery(bool confirm, bool fromPanel)
        {
            return ReviewDeepRecoveryInternal(confirm, fromPanel, out _);
        }

        private sealed class RecoveryPlanEntry
        {
            public string TeamId;
            public string TeamName;
            public bool FromDisbandSnapshot;
            public List<string> PlayerIds = new();
            public List<string> PlayerLabels = new();
            public int SkippedCount;
        }

        private static string FormatPlayerLabel(DataPlayer p, DisbandedRecord record, DisbandedPlayerSnapshot snap)
        {
            string nick = string.IsNullOrWhiteSpace(p.Nick) ? p.Id : p.Nick;
            string label = string.Equals(nick, p.Id, StringComparison.OrdinalIgnoreCase)
                ? nick
                : $"{nick}({p.Id})";
            if (record != null && snap != null && p.Retired && record.PlayersRetired && !snap.Retired)
                label += "[恢复现役]";
            return label;
        }

        private static string ReviewDeepRecoveryInternal(bool confirm, bool fromPanel, out List<string> previewRows)
        {
            previewRows = new List<string>();
            if (!TryLoadRecords(out string error)) return error;
            var teams = Il2CppListUtil.ToManaged(DataTeams.List);
            var members = Il2CppListUtil.ToManaged(DataPlayers.List)
                .Where(p => p != null && !p.Retired && !string.IsNullOrEmpty(p.TeamId))
                .ToLookup(p => p.TeamId, p => p.Id);

            var plan = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            var entries = new List<RecoveryPlanEntry>();
            foreach (var team in teams)
            {
                if (team == null || DataTeam.IsOwnedByUser(team) || team.MainSquad == null ||
                    team.FullSquad == null || team.MainSquad.Count != 0 || team.FullSquad.Count != 0) continue;

                var entry = new RecoveryPlanEntry
                {
                    TeamId = team.Id,
                    TeamName = string.IsNullOrWhiteSpace(team.Name) ? team.Id : team.Name
                };

                if (_records.TryGetValue(team.Id, out var record))
                {
                    entry.FromDisbandSnapshot = true;
                    var seenIds = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var snap in record.Players)
                    {
                        if (snap == null || string.IsNullOrEmpty(snap.PlayerId) || !seenIds.Add(snap.PlayerId)) continue;
                        DataPlayer p = null;
                        try { p = DataPlayers.Get(snap.PlayerId); } catch { }
                        if (p == null) continue;
                        bool eligible = (string.IsNullOrEmpty(p.TeamId) || p.TeamId == team.Id) &&
                            (!p.Retired || record.PlayersRetired || snap.Retired);
                        if (!eligible)
                        {
                            entry.SkippedCount++;
                            continue;
                        }
                        entry.PlayerIds.Add(p.Id);
                        entry.PlayerLabels.Add(FormatPlayerLabel(p, record, snap));
                    }
                }
                else
                {
                    if (team.IsDisbanded) continue;
                    entry.FromDisbandSnapshot = false;
                    foreach (var pid in members[team.Id].Distinct().OrderBy(id => id, StringComparer.Ordinal))
                    {
                        DataPlayer p = null;
                        try { p = DataPlayers.Get(pid); } catch { }
                        entry.PlayerIds.Add(pid);
                        entry.PlayerLabels.Add(p != null ? FormatPlayerLabel(p, null, null) : pid);
                    }
                }

                if (entry.PlayerIds.Count > 0)
                {
                    plan.Add(team.Id, entry.PlayerIds);
                    entries.Add(entry);
                }
            }

            entries.Sort((a, b) => string.Compare(a.TeamId, b.TeamId, StringComparison.Ordinal));

            if (plan.Count == 0)
            {
                _reviewedRecovery = null;
                return "当前生涯没有可凭解散快照或现有合同重建的空阵容。";
            }

            string key = _recordPath + JsonSerializer.Serialize(plan) + JsonSerializer.Serialize(_records);
            foreach (var e in entries)
            {
                string srcTag = e.FromDisbandSnapshot ? "[本生涯解散快照]" : "[现有合同重建]";
                string teamLabel = string.Equals(e.TeamName, e.TeamId, StringComparison.OrdinalIgnoreCase)
                    ? e.TeamName
                    : $"{e.TeamName} ({e.TeamId})";
                string skipNote = e.SkippedCount > 0 ? $"（跳过 {e.SkippedCount} 名已离队/退役选手）" : "";
                previewRows.Add($"{srcTag} {teamLabel} → {string.Join("、", e.PlayerLabels)}{skipNote}");
            }
            string details = string.Join("；", previewRows);

            if (confirm && _reviewedRecovery != key) return "请先预览当前生涯的最新人员名单。";
            if (!confirm)
            {
                if (fromPanel) _reviewedRecovery = key;
                _log?.LogInfo("[BankruptTeam] Recovery preview: " + details);
                return $"预览 {plan.Count} 队：{details}。核对后再点确认恢复。";
            }

            _reviewedRecovery = null;
            int restoredTeams = 0;
            try
            {
                foreach (var row in plan)
                {
                    var team = DataTeams.Get(row.Key);
                    if (team == null) continue;
                    if (_records.ContainsKey(row.Key))
                    {
                        var outcome = RestoreTeamInternal(team, removeRecord: true);
                        if (outcome.Error != null) return $"已处理 {restoredTeams} 队，中止于 {row.Key}：{outcome.Error}";
                    }
                    else
                    {
                        ReplaceStringList(team.FullSquad, row.Value);
                        ReplaceStringList(team.MainSquad, row.Value.Take(5).ToList());
                        team.RaiseFullSquadChanged();
                        team.RaiseMainSquadChanged();
                    }
                    restoredTeams++;
                }
            }
            finally
            {
                if (restoredTeams > 0)
                {
                    try { RepairErsRankings(); } catch { }
                }
            }
            return $"已按预览恢复 {restoredTeams} 支球队的阵容，VRS 排名已重排。";
        }

        private static int _disbandedRankVersion = 1;
        private static string _disbandedCheckSlot;
        private static bool? _hasAnyDisbandedCached;
        private static int _cachedActiveRanksVer = -1;
        private static readonly List<string> _cachedActiveTeamIds = new();
        private static IntPtr _lastPatchedPlacesPtr;
        private static int _lastPatchedPlacesVer = -1;
        private static int _lastPatchedPlacesCount = -1;

        internal static void InvalidateDisbandedRankCache()
        {
            _disbandedRankVersion++;
            _hasAnyDisbandedCached = null;
            _cachedActiveRanksVer = -1;
            _lastPatchedPlacesPtr = IntPtr.Zero;
            _lastPatchedPlacesVer = -1;
        }

        private static void OnStandingsInvalidatedPostfix()
        {
            InvalidateDisbandedRankCache();
        }

        private static bool HasAnyDisbandedTeamsFast()
        {
            string curSlot = "";
            try { curSlot = SlotController.CurrentSlot ?? ""; } catch { }
            if (!string.Equals(curSlot, _disbandedCheckSlot, StringComparison.Ordinal))
            {
                _disbandedCheckSlot = curSlot;
                _hasAnyDisbandedCached = null;
                _cachedActiveRanksVer = -1;
            }

            if (_hasAnyDisbandedCached.HasValue)
                return _hasAnyDisbandedCached.Value;

            try
            {
                var list = Il2CppListUtil.ToManaged(DataTeams.List);
                if (list == null || list.Count == 0) return false;
                for (int i = 0; i < list.Count; i++)
                {
                    var t = list[i];
                    if (t != null && t.IsDisbanded)
                    {
                        _hasAnyDisbandedCached = true;
                        return true;
                    }
                }
                _hasAnyDisbandedCached = false;
                return false;
            }
            catch
            {
                return false;
            }
        }

        private static void OnErsTablePostfix(ref Il2CppSystem.Collections.Generic.List<DataTeam> __result)
        {
            if (__result == null || !HasAnyDisbandedTeamsFast()) return;
            try
            {
                for (int i = __result.Count - 1; i >= 0; i--)
                {
                    if (IsDisbandedSafe(__result.get_Item(i)))
                        __result.RemoveAt(i);
                }
            }
            catch { }
        }

        private static void OnErsPlacesPostfix(ref Il2CppSystem.Collections.Generic.Dictionary<string, int> __result)
        {
            if (__result == null || !HasAnyDisbandedTeamsFast()) return;
            try
            {
                IntPtr ptr = __result.Pointer;
                if (ptr == _lastPatchedPlacesPtr &&
                    _lastPatchedPlacesVer == _disbandedRankVersion &&
                    __result.Count == _lastPatchedPlacesCount)
                {
                    return;
                }

                if (_cachedActiveRanksVer != _disbandedRankVersion || _cachedActiveTeamIds.Count == 0)
                {
                    _cachedActiveTeamIds.Clear();
                    var table = DataTeams.ERSTable();
                    if (table != null)
                    {
                        int n = table.Count;
                        for (int i = 0; i < n; i++)
                        {
                            var t = table.get_Item(i);
                            if (t != null && !t.IsDisbanded && !string.IsNullOrEmpty(t.Id))
                                _cachedActiveTeamIds.Add(t.Id);
                        }
                    }
                    _cachedActiveRanksVer = _disbandedRankVersion;
                }

                __result.Clear();
                for (int i = 0; i < _cachedActiveTeamIds.Count; i++)
                    __result.set_Item(_cachedActiveTeamIds[i], i + 1);

                _lastPatchedPlacesPtr = ptr;
                _lastPatchedPlacesVer = _disbandedRankVersion;
                _lastPatchedPlacesCount = __result.Count;
            }
            catch { }
        }

        private static void OnGetErsPlacePostfix(DataTeam teamInput, ref int __result)
        {
            // Vanilla DataTeams.GetERSPlace / GetFullSquadERSPlace return int.MaxValue (not -1) for unranked teams;
            // returning -1 breaks every `place <= N` rank check (treating disbanded teams as ranked above #1!).
            if (IsDisbandedSafe(teamInput))
                __result = int.MaxValue;
        }

        private static void OnAvailableTeamsPostfix(ref Il2CppSystem.Collections.Generic.List<DataTeam> __result)
        {
            if (__result == null || !HasAnyDisbandedTeamsFast()) return;
            try
            {
                for (int i = __result.Count - 1; i >= 0; i--)
                {
                    if (IsDisbandedSafe(__result.get_Item(i)))
                        __result.RemoveAt(i);
                }
            }
            catch { }
        }

        private static bool OnTeamEligiblePrefix(DataTeam team, ref bool __result)
        {
            if (IsDisbandedSafe(team))
            {
                __result = false;
                return false;
            }
            return true;
        }

        private static bool OnAutoFillEligiblePrefix(DataTeam team, ref bool __result)
        {
            if (IsDisbandedSafe(team))
            {
                __result = false;
                return false;
            }
            return true;
        }

        private static void OnOrgWindowRefresh(OrganizationWindow __instance)
        {
            try
            {
                CurrentOrgWindow = __instance;
                CurrentViewedOrgTeam = __instance?._team;
                if (__instance != null && CurrentViewedOrgTeam != null && IsDisbandedSafe(CurrentViewedOrgTeam))
                {
                    if (__instance._nameText != null && !string.IsNullOrEmpty(__instance._nameText.text) &&
                        !__instance._nameText.text.Contains("已破产解散"))
                    {
                        __instance._nameText.text += " <color=#FF5555>[已破产解散]</color>";
                    }
                    if (__instance._buyoutBtn != null)
                        __instance._buyoutBtn.gameObject.SetActive(false);
                }
            }
            catch { }
        }

        private static void OnOrgWindowDisable(OrganizationWindow __instance)
        {
            if (CurrentOrgWindow == __instance)
            {
                CurrentOrgWindow = null;
                CurrentViewedOrgTeam = null;
            }
        }

        private static string CurrentRecordPath()
        {
            string slot = SlotController.CurrentSlot;
            if (string.IsNullOrWhiteSpace(slot) || slot != Path.GetFileName(slot) || slot.EndsWith(".") ||
                slot.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new IOException("未载入有效槽位");
            string root = Path.Combine(Application.persistentDataPath, "Save", slot);
            if (!File.Exists(Path.Combine(root, "SlotData.mpack"))) throw new IOException("未找到当前生涯存档");

            // Read CloudId from cached SlotMeta or persisted SlotMeta.mpack.
            var meta = SlotController.GetSlotMeta(slot);
            if (meta == null || meta.SlotId != slot || string.IsNullOrEmpty(meta.CloudId))
                meta = SlotController.ReadSlotMeta(slot);
            if (meta == null || meta.SlotId != slot) throw new IOException("当前生涯元数据尚未就绪");

            string career = string.IsNullOrEmpty(meta.CloudId)
                ? "local_" + meta.StartGameDate.Ticks
                : meta.CloudId;
            if (career.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new IOException("无效的生涯标识");
            return Path.Combine(root, "EM.ModSuite", "disbanded_" + career + ".json");
        }

        private static bool TryLoadRecords(out string error)
        {
            _recordPath = null;
            _records.Clear();
            try
            {
                string path = CurrentRecordPath();
                if (File.Exists(path))
                {
                    var rows = JsonSerializer.Deserialize<List<DisbandedRecord>>(File.ReadAllText(path));
                    if (rows == null) throw new InvalidDataException("解散记录为空");
                    foreach (var row in rows)
                    {
                        MigrateLegacyRecord(row);
                        _records.Add(row.TeamId, row);
                    }
                }
                _recordPath = path;
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = $"读取本生涯解散记录失败：{ex.Message}";
                _records.Clear();
                return false;
            }
        }

        private static void SaveRecords()
        {
            if (_recordPath == null || _recordPath != CurrentRecordPath()) throw new IOException("生涯已切换");
            Directory.CreateDirectory(Path.GetDirectoryName(_recordPath));
            string temp = _recordPath + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, _records.Values, new JsonSerializerOptions { WriteIndented = true });
                stream.Flush(true);
            }
            if (File.Exists(_recordPath)) File.Replace(temp, _recordPath, _recordPath + ".bak");
            else File.Move(temp, _recordPath);
        }
    }

    // =========================================================================
    // MODULE 2: DYNAMIC TOURNAMENTS (T1 locked, Major 20 cities, T2-T4 weighted pool)
    // =========================================================================
    public sealed class MajorCityEntry
    {
        public string Id { get; set; }
        public string City { get; set; }
        public string Country { get; set; }
        public string ZhCity { get; set; }
        public string Region { get; set; } // "EU" or "NON_EU"
        public string DefaultOrganizer { get; set; }
        public string LogoKey { get; set; }
        public bool IsEasterEgg { get; set; }
    }

    public sealed class PoolTournamentEntry
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string ZhName { get; set; }
        public string Tier { get; set; } // "T2", "T3", "T4"
        public bool IsLan { get; set; }
        public string Country { get; set; }
        public string City { get; set; }
        public string PoolCategory { get; set; } // active_core, regional_base, classic_revival, chaos_meme
        public int Weight { get; set; } = 5;
        public int CooldownYears { get; set; } = 1;
        public double PrizeScale { get; set; } = 1.0;
        public string LogoKey { get; set; }
        public string Description { get; set; }
    }

    public sealed class T1PoolEntry
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string ZhName { get; set; }
        public string SubTier { get; set; } // "T1_Flagship" or "T1_Tour"
        public string Country { get; set; }
        public string City { get; set; }
        public int Weight { get; set; } = 8;
        public int CooldownYears { get; set; } = 1;
        public double PrizeScale { get; set; } = 1.0;
        public string LogoKey { get; set; }
        public string CupId { get; set; }
        public string TrophyStyle { get; set; }
        public string Description { get; set; }
    }

    public sealed class TourneyHistoryState
    {
        public Dictionary<string, int> LastPickedYear { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> MajorCityLastYear { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class CycleSlotPlan
    {
        public string SlotKind { get; set; } // "Major", "T1", "T2", "T3", "T4"
        public string EntryId { get; set; }
        public string DisplayName { get; set; }
        public string Location { get; set; }
        public bool IsLan { get; set; }
        public bool IsExtra { get; set; }
    }

    public sealed class CycleYearPlan
    {
        public int TargetYear { get; set; }
        public int T2Weight { get; set; } = 45;
        public int T3Weight { get; set; } = 30;
        public int T4Weight { get; set; } = 25;
        public int ExtraT3 { get; set; } = 4;
        public int ExtraT4 { get; set; } = 6;
        public bool RelaxT3T4Overlap { get; set; } = true;
        public List<CycleSlotPlan> Slots { get; set; } = new();
        public string SavedAtUtc { get; set; }
    }

    public static class DynamicTournamentModule
    {
        private static ManualLogSource _log;
        private static List<MajorCityEntry> _majorCities = new();
        private static List<T1PoolEntry> _t1Pool = new();
        private static List<PoolTournamentEntry> _pool = new();
        private static TourneyHistoryState _history = new();
        private static CycleYearPlan _savedNextPlan;
        private static List<CycleSlotPlan> _pendingExtraSlots = new();
        private static int _pendingExtraYear;
        private static bool _consumedSavedPlanThisRoll;
        private static readonly Dictionary<string, Sprite> _tourneyLogoCache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _missingTourneyLogos = new(StringComparer.OrdinalIgnoreCase);

        public static List<string> LastSeasonRollSummary { get; } = new();
        public static int LastRolledYear { get; private set; }
        public static bool HasSavedNextPlan => _savedNextPlan != null && _savedNextPlan.Slots != null && _savedNextPlan.Slots.Count > 0;
        public static CycleYearPlan SavedNextPlan => _savedNextPlan;

        private static string MajorCitiesPath => Path.Combine(SuiteConfig.ModSuiteDir, "major_cities.json");
        private static string T1PoolPath => Path.Combine(SuiteConfig.ModSuiteDir, "t1_pool.json");
        private static string PoolPath => Path.Combine(SuiteConfig.ModSuiteDir, "tournaments_pool.json");
        private static string HistoryPath => Path.Combine(SuiteConfig.ModSuiteDir, "tourney_history.json");
        private static string NextPlanPath => Path.Combine(SuiteConfig.ModSuiteDir, "next_cycle_plan.json");

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _log = log;
            ReloadConfigs();

            try
            {
                var schedYear = AccessTools.Method(typeof(TournamentYearScheduler), nameof(TournamentYearScheduler.ScheduleYear));
                if (schedYear != null)
                {
                    harmony.Patch(schedYear,
                        prefix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnScheduleYearPrefix)),
                        postfix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnScheduleYearPostfix)));
                    _log.LogInfo($"[DynamicTourney] Hooked TournamentYearScheduler.ScheduleYear (MajorCities={_majorCities.Count}, T1Pool={_t1Pool.Count}, T2-4Pool={_pool.Count}, SavedNextPlan={HasSavedNextPlan}).");
                }
                else
                {
                    _log.LogWarning("[DynamicTourney] Could not find TournamentYearScheduler.ScheduleYear");
                }

                // Refresh ActiveTournaments after CreateSchedule finishes adding all base and extra tournaments.
                var createSched = AccessTools.Method(typeof(TournamentEngine), nameof(TournamentEngine.CreateSchedule));
                if (createSched != null)
                {
                    harmony.Patch(createSched, postfix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnCreateSchedulePostfix)));
                }

                // Keep the native click link and apply the current LogoKey even when Init used an ID-cached sprite.
                var imgInit = AccessTools.Method(typeof(ImageLoader), nameof(ImageLoader.Init),
                    new[] { typeof(string), typeof(ImageLoaderType), typeof(bool) });
                if (imgInit != null)
                    harmony.Patch(imgInit, postfix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnTourneyImageLoaderInitPostfix)));

                var imgByKey = AccessTools.Method(typeof(ImageLoader), nameof(ImageLoader.InitTournamentByLogoKey));
                if (imgByKey != null)
                    harmony.Patch(imgByKey, postfix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnTourneyInitByLogoKeyPostfix)));

                var loadTourney = AccessTools.Method(typeof(ImageLoader), nameof(ImageLoader.LoadTournamentLogo));
                if (loadTourney != null)
                    harmony.Patch(loadTourney, prefix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnLoadTournamentLogoPrefix)));

                // Trophy Room: resolve per-year Major logo keys on collected entries and serve custom sprites to the 3D wall decal.
                var trophyCollect = AccessTools.Method(typeof(TrophyRoomData), nameof(TrophyRoomData.Collect), new[] { typeof(string) });
                if (trophyCollect != null)
                    harmony.Patch(trophyCollect, postfix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnTrophyRoomCollectPostfix)));

                var stageLogo = AccessTools.Method(typeof(TrophyRoomStage), nameof(TrophyRoomStage.TournamentLogo), new[] { typeof(string) });
                if (stageLogo != null)
                    harmony.Patch(stageLogo, prefix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnTrophyStageTournamentLogoPrefix)));

                var rowInit = AccessTools.Method(typeof(TournamentsRow), nameof(TournamentsRow.Init));
                if (rowInit != null)
                    harmony.Patch(rowInit, postfix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnTournamentsRowInit)));

                var homeSetup = new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnHomeTourneysSetup));
                foreach (var setup in typeof(HomeTourneyIcon).GetMethods().Where(method => method.Name == nameof(HomeTourneyIcon.Setup)))
                    harmony.Patch(setup, postfix: homeSetup);

                var matchSetup = AccessTools.Method(typeof(HomeMatchObj), nameof(HomeMatchObj.Setup), new[]
                {
                    typeof(string), typeof(string), typeof(string), typeof(string), typeof(string),
                    typeof(string), typeof(string), typeof(int), typeof(bool), typeof(Color), typeof(int)
                });
                if (matchSetup != null)
                    harmony.Patch(matchSetup, postfix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnHomeMatchSetup)));

                // TournamentGroupSwissMatch is shared by Swiss stage and DE/SE Playoff views.
                var swissInit = AccessTools.Method(typeof(TournamentGroupSwissMatch), nameof(TournamentGroupSwissMatch.Init));
                if (swissInit != null)
                    harmony.Patch(swissInit, postfix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnSwissMatchInit)));

                // Additional UI click bindings.
                var matchDetailsInit = AccessTools.Method(typeof(PopupMatchDetails), nameof(PopupMatchDetails.Init), new[] { typeof(string) });
                if (matchDetailsInit != null)
                    harmony.Patch(matchDetailsInit, postfix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnPopupMatchDetailsInit)));

                var startMatchInit = AccessTools.Method(typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.Init), Type.EmptyTypes);
                if (startMatchInit != null)
                    harmony.Patch(startMatchInit, postfix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnPopupStartDebugMatchInit)));

                var squadLoadLogo = AccessTools.Method(typeof(SquadWindow), nameof(SquadWindow.LoadLogo), new[] { typeof(string), typeof(string) });
                if (squadLoadLogo != null)
                    harmony.Patch(squadLoadLogo, postfix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnSquadLoadLogo)));

                var staffInit = AccessTools.Method(typeof(StaffOverview), nameof(StaffOverview.Init), new[] { typeof(DataUser) });
                if (staffInit != null)
                    harmony.Patch(staffInit, postfix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnStaffOverviewInit)));

                var poyMatchInit = AccessTools.Method(typeof(EmailPoyMatchRow), nameof(EmailPoyMatchRow.Init), new[] { typeof(PlayerOfYearMatchRecord) });
                if (poyMatchInit != null)
                    harmony.Patch(poyMatchInit, postfix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnEmailPoyMatchRowInit)));

                // Bind sort headers on Finances_rd/rightSide/Recent/FormTitle in TransactionsScroll.Awake.
                var txAwake = AccessTools.Method(typeof(TransactionsScroll), nameof(TransactionsScroll.Awake), Type.EmptyTypes);
                if (txAwake != null)
                    harmony.Patch(txAwake, postfix: new HarmonyMethod(typeof(DynamicTournamentModule), nameof(OnTransactionsScrollAwake)));
            }
            catch (Exception ex)
            {
                _log.LogWarning($"[DynamicTourney] Hook failed: {ex.Message}");
            }
        }

        private static void OnTournamentsRowInit(TournamentsRow __instance)
        {
            if (__instance == null) return;
            BindTournamentLogoClick(__instance._logo, () =>
            {
                if (__instance != null && __instance._tournament != null) __instance.ClickDetails();
            });
        }

        private static void OnHomeTourneysSetup(HomeTourneyIcon __instance, string id)
        {
            if (__instance != null) BindTournamentLogoById(__instance.logo, id);
        }

        private static void OnHomeMatchSetup(HomeMatchObj __instance, string tourneyId, string team1Id, string team2Id)
        {
            if (__instance == null) return;
            BindTournamentLogoById(__instance.tourneyLogo, tourneyId);
            BindTeamLogoById(__instance.team1?._logo, team1Id);
            BindTeamLogoById(__instance.team2?._logo, team2Id);
        }

        private static void OnSwissMatchInit(TournamentGroupSwissMatch __instance, BucketPair pair)
        {
            if (__instance == null) return;
            BindTeamLogoById(__instance._team1?._logo, pair?.Team1Id);
            BindTeamLogoById(__instance._team2?._logo, pair?.Team2Id);
        }

        private static void OnPopupMatchDetailsInit(PopupMatchDetails __instance, string matchId)
        {
            if (__instance == null || __instance._tournamentLogo == null) return;
            string tourneyId = null;
            try
            {
                if (!string.IsNullOrEmpty(matchId))
                    tourneyId = MatchStorage.Get(matchId)?.TournamentId;
            }
            catch { }
            if (string.IsNullOrEmpty(tourneyId))
                tourneyId = __instance._tournamentLogo._link;
            BindTournamentLogoById(__instance._tournamentLogo, tourneyId);
        }

        private static void OnPopupStartDebugMatchInit(PopupStartDebugMatch __instance)
        {
            if (__instance == null || __instance._tournamentLogo == null) return;
            string tourneyId = __instance._currentMatch?.TournamentId;
            BindTournamentLogoClick(__instance._tournamentLogo, string.IsNullOrEmpty(tourneyId) ? null : () =>
            {
                if (__instance != null) __instance.GoToTournament();
            });
        }

        private static void OnSquadLoadLogo(SquadWindow __instance, string teamId)
        {
            if (__instance == null) return;
            var img = __instance._logoLoader?._logo ?? __instance._logo;
            BindTeamLogoById(img, teamId);
        }

        private static void OnStaffOverviewInit(StaffOverview __instance, DataUser user)
        {
            if (__instance == null || __instance._team == null) return;
            string teamId = (__instance._staff ?? user)?.TeamId;
            BindRectClick(__instance._team.rectTransform, "EM.ModSuite.StaffTeamClick", string.IsNullOrEmpty(teamId) ? null : () =>
            {
                var team = DataTeams.Get(teamId);
                var windows = MainWindows.Instance;
                // Matches vanilla Player.ClickTeam(), fixing StaffOverview's broken NULL(Player).ClickTeam inspector reference.
                if (team != null && windows != null) windows.SwitchWindows("squad", team.Id, false);
            });
        }

        private static void OnEmailPoyMatchRowInit(EmailPoyMatchRow __instance, PlayerOfYearMatchRecord record)
        {
            if (__instance == null) return;
            BindTeamLogoById(__instance._opponentLogo?._logo ?? __instance._opponentLogo?.GetComponent<Image>(), record?.OpponentTeamId);
            BindTournamentLogoById(__instance._tournamentLogo, record?.TournamentId);
        }

        private static void OnTransactionsScrollAwake(TransactionsScroll __instance)
        {
            if (__instance == null) return;
            try
            {
                var formTitle = __instance.transform?.Find("FormTitle");
                if (formTitle == null) return;
                BindTxSortColumn(__instance, formTitle, "date", TransactionSort.DateDesc, TransactionSort.DateAsc);
                BindTxSortColumn(__instance, formTitle, "type budget", TransactionSort.BudgetAsc, TransactionSort.BudgetDesc);
                BindTxSortColumn(__instance, formTitle, "type_transaction", TransactionSort.TypeAsc, TransactionSort.TypeDesc);
                BindTxSortColumn(__instance, formTitle, "amount", TransactionSort.AmountDesc, TransactionSort.AmountAsc);
                BindTxSortColumn(__instance, formTitle, "description", TransactionSort.DescriptionAsc, TransactionSort.DescriptionDesc);
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[FinancesSortFix] Could not bind TransactionsScroll sort headers: {ex.Message}");
            }
        }

        private static void BindTxSortColumn(TransactionsScroll scroll, Transform formTitle, string childName, TransactionSort primary, TransactionSort alternate)
        {
            var col = formTitle.Find(childName);
            if (col == null) return;
            var btn = col.GetComponent<Button>();
            if (btn == null) return;
            // Register once per scene object (Awake runs once on the persistent FinancesWindow instance).
            btn.onClick.AddListener((UnityAction)(() =>
            {
                if (scroll == null) return;
                try
                {
                    var next = scroll._sortType == primary ? alternate : primary;
                    scroll._sortType = next;
                    scroll.SortOffers(next);
                    scroll.Refresh();
                }
                catch { }
            }));
        }

        private static void CloseEnclosingMatchPopup(Transform t)
        {
            if (t == null) return;
            try
            {
                var details = t.GetComponentInParent<PopupMatchDetails>();
                if (details != null && details.gameObject.activeInHierarchy) details.Close();
            }
            catch { }
            try
            {
                var start = t.GetComponentInParent<PopupStartDebugMatch>();
                if (start != null && start.gameObject.activeInHierarchy) start.Close();
            }
            catch { }
        }

        private static void BindTeamLogoById(Image targetImage, string teamId)
        {
            BindImageClick(targetImage, "EM.ModSuite.TeamLogoClick", string.IsNullOrEmpty(teamId) ? null : () =>
            {
                var team = DataTeams.Get(teamId);
                var windows = MainWindows.Instance;
                // OrganizationWindow.Init<T> expects teamId (string), NOT DataTeam! Passing DataTeam leaves _team == null and shows the uninitialized NaVi prefab placeholder.
                if (team != null && windows != null)
                {
                    windows.SwitchWindows("Organization", team.Id, false);
                    CloseEnclosingMatchPopup(targetImage?.transform);
                }
            });
        }

        private static void BindTournamentLogoById(ImageLoader loader, string id)
        {
            BindTournamentLogoClick(loader, string.IsNullOrEmpty(id) ? null : () =>
            {
                var tournament = DataTournaments.Get(id);
                var windows = MainWindows.Instance;
                if (tournament != null && windows != null)
                {
                    windows.SwitchWindows("Tournament", tournament, false);
                    CloseEnclosingMatchPopup(loader?.transform);
                }
            });
        }

        private static readonly Dictionary<int, (RectTransform rect, Action handler)> _tourneyLogoClickHandlers = new();

        private static void BindTournamentLogoClick(ImageLoader loader, Action onClick)
        {
            if (loader == null) return;
            var img = loader._logo ?? loader.GetComponent<Image>();
            if (img != null) BindImageClick(img, "EM.ModSuite.TournamentLogoClick", onClick);
        }

        private static void BindImageClick(Image targetImage, string clickName, Action onClick)
        {
            if (targetImage == null) return;
            BindRectClick(targetImage.rectTransform, clickName, onClick);
        }

        private static void BindRectClick(RectTransform parent, string clickName, Action onClick)
        {
            try
            {
                if (parent == null) return;
                var hitArea = parent.Find(clickName);
                if (hitArea == null)
                {
                    if (onClick == null) return;
                    var go = new GameObject(clickName);
                    var rect = go.AddComponent<RectTransform>();
                    rect.SetParent(parent, false);
                    rect.anchorMin = Vector2.zero;
                    rect.anchorMax = Vector2.one;
                    rect.offsetMin = rect.offsetMax = Vector2.zero;
                    var graphic = go.AddComponent<Image>();
                    graphic.color = Color.clear;
                    graphic.raycastTarget = true;
                    var button = go.AddComponent<Button>();
                    button.transition = Selectable.Transition.None;
                    button.navigation = new Navigation { mode = Navigation.Mode.None };
                    int key = rect.GetInstanceID();
                    // Register UnityAction once per button instance.
                    button.onClick.AddListener((UnityAction)(() =>
                    {
                        try
                        {
                            if (_tourneyLogoClickHandlers.TryGetValue(key, out var entry) && entry.handler != null)
                                entry.handler();
                        }
                        catch (Exception ex) { _log?.LogWarning($"[DynamicTourney] Could not open clicked icon target: {ex.Message}"); }
                    }));
                    hitArea = rect;
                }

                // Prune destroyed UI objects.
                if (_tourneyLogoClickHandlers.Count > 128)
                {
                    var deadKeys = _tourneyLogoClickHandlers.Where(kv => kv.Value.rect == null).Select(kv => kv.Key).ToList();
                    foreach (var dk in deadKeys) _tourneyLogoClickHandlers.Remove(dk);
                }

                // Reused icons may point to a different tournament or team after refreshing the date or bracket.
                int hitKey = hitArea.GetInstanceID();
                if (onClick != null) _tourneyLogoClickHandlers[hitKey] = (hitArea.GetComponent<RectTransform>(), onClick);
                else _tourneyLogoClickHandlers.Remove(hitKey);

                hitArea.SetAsLastSibling();
                var click = hitArea.GetComponent<Button>();
                if (click != null) click.interactable = onClick != null;
                hitArea.gameObject.SetActive(onClick != null);
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[DynamicTourney] Could not bind icon click ({clickName}): {ex.Message}");
            }
        }

        private static bool TryGetCustomTourneySprite(string logoKey, out Sprite sprite)
        {
            sprite = null;
            if (string.IsNullOrWhiteSpace(logoKey)) return false;
            string key = logoKey.Trim();
            if (_tourneyLogoCache.TryGetValue(key, out var cached) && cached != null)
            {
                sprite = cached;
                return true;
            }
            if (_missingTourneyLogos.Contains(key))
                return false;
            try
            {
                string pngPath = Path.Combine(SuiteConfig.CustomTourneyLogosDir, key + ".png");
                if (!File.Exists(pngPath))
                {
                    _missingTourneyLogos.Add(key);
                    return false;
                }
                var bytes = File.ReadAllBytes(pngPath);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, bytes, false))
                {
                    UnityEngine.Object.Destroy(tex);
                    _missingTourneyLogos.Add(key);
                    return false;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                tex.name = key + "_tourney";
                var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                sp.name = key;
                _tourneyLogoCache[key] = sp;
                sprite = sp;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string ResolveMajorCityLogoKey(string city, string tourneyName)
        {
            if (_majorCities == null || _majorCities.Count == 0) return null;
            string cTrim = (city ?? "").Trim();
            string nTrim = (tourneyName ?? "").Trim();

            for (int i = 0; i < _majorCities.Count; i++)
            {
                var mc = _majorCities[i];
                if (mc == null) continue;
                bool matched = false;
                if (!string.IsNullOrEmpty(cTrim))
                {
                    if (string.Equals(cTrim, mc.City, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(cTrim, mc.ZhCity, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(cTrim, mc.Id, StringComparison.OrdinalIgnoreCase) ||
                        cTrim.IndexOf(mc.City ?? "", StringComparison.OrdinalIgnoreCase) >= 0)
                        matched = true;
                }
                if (!matched && !string.IsNullOrEmpty(nTrim) && !string.IsNullOrEmpty(mc.City))
                {
                    if (nTrim.IndexOf(mc.City, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (!string.IsNullOrEmpty(mc.ZhCity) && nTrim.IndexOf(mc.ZhCity, StringComparison.OrdinalIgnoreCase) >= 0))
                        matched = true;
                }
                if (matched)
                {
                    string lk = !string.IsNullOrWhiteSpace(mc.LogoKey) ? mc.LogoKey.Trim() : $"major_{mc.Id}";
                    if (TryGetCustomTourneySprite(lk, out _))
                        return lk;
                }
            }
            return null;
        }

        private static int ExtractTournamentYear(DataTournament t)
        {
            if (t == null) return 0;
            try
            {
                var de = t.DateEnd;
                if (de.Year >= 2000 && de.Year <= 2100) return de.Year;
            }
            catch { }
            try
            {
                var ds = t.DateStart;
                if (ds.Year >= 2000 && ds.Year <= 2100) return ds.Year;
            }
            catch { }
            if (!string.IsNullOrEmpty(t.Name))
            {
                var m = System.Text.RegularExpressions.Regex.Match(t.Name, @"\b(20\d{2})\b");
                if (m.Success && int.TryParse(m.Groups[1].Value, out int parsed))
                    return parsed;
            }
            return 0;
        }

        private static string StripTrailingYearSuffix(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return key;
            string k = key.Trim();
            if (k.Length > 5 && k[k.Length - 5] == '_')
            {
                string tail = k.Substring(k.Length - 4);
                if (int.TryParse(tail, out int yr) && yr >= 2000 && yr <= 2100)
                    return k.Substring(0, k.Length - 5);
            }
            return k;
        }

        private static string ResolveYearlyCustomKey(string baseKey, int yr)
        {
            if (string.IsNullOrWhiteSpace(baseKey)) return null;
            string cleanBase = StripTrailingYearSuffix(baseKey);
            if (yr >= 2000 && yr <= 2100)
            {
                string yearKey = $"{cleanBase}_{yr}";
                if (TryGetCustomTourneySprite(yearKey, out _))
                    return yearKey;
            }
            if (TryGetCustomTourneySprite(cleanBase, out _))
                return cleanBase;
            return null;
        }

        private static string ResolveBestLogoKeyForTournament(string idOrKey, string fallbackKey = null)
        {
            try
            {
                if (!string.IsNullOrEmpty(idOrKey))
                {
                    var t = DataTournaments.Get(idOrKey);
                    if (t != null)
                    {
                        int yr = ExtractTournamentYear(t);

                        // 1) Majors: resolve per-city + per-year (2020..2036 exact match, else yearless major_<city>).
                        if (t.Tier == TournamentType.Major ||
                            (!string.IsNullOrEmpty(t.LogoKey) && t.LogoKey.StartsWith("major_", StringComparison.OrdinalIgnoreCase)))
                        {
                            string baseKey = (!string.IsNullOrEmpty(t.LogoKey) && t.LogoKey.StartsWith("major_", StringComparison.OrdinalIgnoreCase))
                                ? StripTrailingYearSuffix(t.LogoKey)
                                : ResolveMajorCityLogoKey(t.City, t.Name);

                            string resolvedMajor = ResolveYearlyCustomKey(baseKey, yr);
                            if (!string.IsNullOrEmpty(resolvedMajor))
                                return resolvedMajor;
                        }

                        // 2) Non-Major (T1/T2/T3/T4): resolve per-year custom logo (e.g. "PGL Bucharest_2024", "IEM Dallas_2030")
                        //    falling back to yearless base key if outside 2020..2036 or no yearly set exists.
                        string rawKey = !string.IsNullOrEmpty(t.LogoKey) ? t.LogoKey.Trim() : (t.Name ?? "").Trim();
                        if (t.Tier != TournamentType.Major &&
                            string.Equals(rawKey, "IEM Cologne Major", StringComparison.OrdinalIgnoreCase))
                        {
                            rawKey = "IEM Cologne";
                        }

                        string resolved = ResolveYearlyCustomKey(rawKey, yr);
                        if (!string.IsNullOrEmpty(resolved))
                            return resolved;

                        if (!string.IsNullOrEmpty(t.Name) && !string.Equals(t.Name.Trim(), rawKey, StringComparison.OrdinalIgnoreCase))
                        {
                            string byName = ResolveYearlyCustomKey(t.Name.Trim(), yr);
                            if (!string.IsNullOrEmpty(byName))
                                return byName;
                        }

                        if (!string.IsNullOrEmpty(t.LogoKey))
                            return t.LogoKey;
                    }
                }
            }
            catch { }
            if (!string.IsNullOrEmpty(fallbackKey)) return fallbackKey;
            return idOrKey;
        }

        private static void OnTourneyImageLoaderInitPostfix(ImageLoader __instance, string id, ImageLoaderType type)
        {
            if (__instance != null && type == ImageLoaderType.TOURNAMENT && !string.IsNullOrEmpty(id))
                ApplyTourneySprite(__instance, ResolveBestLogoKeyForTournament(id));
        }

        private static void OnTourneyInitByLogoKeyPostfix(ImageLoader __instance, string logoKey)
        {
            if (__instance != null) ApplyTourneySprite(__instance, logoKey);
        }

        private static void ApplyTourneySprite(ImageLoader loader, string logoKey)
        {
            try
            {
                if (TryGetCustomTourneySprite(logoKey, out var sp))
                {
                    // ApplySprite preserves _link, _lastId, and _lastLogoKey for ImageLoader.OnClick.
                    loader.ApplySprite(sp);
                    loader.loadedDefault = false;
                }
            }
            catch { }
        }

        private static bool OnTrophyStageTournamentLogoPrefix(string logoKey, ref Sprite __result)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(logoKey) && TryGetCustomTourneySprite(logoKey, out var sp))
                {
                    __result = sp;
                    return false;
                }
            }
            catch { }
            return true;
        }

        private static void OnTrophyRoomCollectPostfix(TrophyRoomShelves __result)
        {
            if (__result == null) return;
            try
            {
                PatchTrophyEntryList(__result.Featured);
                PatchTrophyEntryList(__result.Minor);
            }
            catch { }
        }

        private static void PatchTrophyEntryList(Il2CppSystem.Collections.Generic.List<TrophyRoomEntry> list)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                var entry = list.get_Item(i);
                if (entry == null) continue;
                string best = ResolveBestLogoKeyForTrophyEntry(entry);
                if (!string.IsNullOrEmpty(best) && !string.Equals(entry.LogoKey, best, StringComparison.Ordinal))
                    entry.LogoKey = best;
            }
        }

        private static string ResolveBestLogoKeyForTrophyEntry(TrophyRoomEntry entry)
        {
            if (entry == null) return null;
            try
            {
                int yr = 0;
                try
                {
                    if (entry.DateEnd.Year >= 2000 && entry.DateEnd.Year <= 2100)
                        yr = entry.DateEnd.Year;
                }
                catch { }
                if (yr == 0 && !string.IsNullOrEmpty(entry.TournamentId))
                    yr = ExtractTournamentYear(DataTournaments.Get(entry.TournamentId));
                if (yr == 0 && !string.IsNullOrEmpty(entry.TournamentName))
                {
                    var m = System.Text.RegularExpressions.Regex.Match(entry.TournamentName, @"\b(20\d{2})\b");
                    if (m.Success && int.TryParse(m.Groups[1].Value, out int parsed))
                        yr = parsed;
                }

                bool isMajor = entry.Tier == TournamentType.Major ||
                               (!string.IsNullOrEmpty(entry.LogoKey) && entry.LogoKey.StartsWith("major_", StringComparison.OrdinalIgnoreCase));
                if (isMajor)
                {
                    string baseKey = (!string.IsNullOrEmpty(entry.LogoKey) && entry.LogoKey.StartsWith("major_", StringComparison.OrdinalIgnoreCase))
                        ? StripTrailingYearSuffix(entry.LogoKey)
                        : ResolveMajorCityLogoKey(entry.City, entry.TournamentName);

                    if (string.IsNullOrEmpty(baseKey) && !string.IsNullOrEmpty(entry.TournamentId))
                    {
                        var t = DataTournaments.Get(entry.TournamentId);
                        if (t != null)
                            baseKey = (!string.IsNullOrEmpty(t.LogoKey) && t.LogoKey.StartsWith("major_", StringComparison.OrdinalIgnoreCase))
                                ? StripTrailingYearSuffix(t.LogoKey)
                                : ResolveMajorCityLogoKey(t.City, t.Name);
                    }

                    string resolvedMajor = ResolveYearlyCustomKey(baseKey, yr);
                    if (!string.IsNullOrEmpty(resolvedMajor))
                        return resolvedMajor;
                }

                // T1/T2/other tournaments: resolve exact year match (e.g. "PGL Bucharest_2024") or yearless fallback
                string rawKey = !string.IsNullOrEmpty(entry.LogoKey) ? entry.LogoKey.Trim() : (entry.TournamentName ?? "").Trim();
                if (!isMajor && string.Equals(rawKey, "IEM Cologne Major", StringComparison.OrdinalIgnoreCase))
                    rawKey = "IEM Cologne";

                string resolved = ResolveYearlyCustomKey(rawKey, yr);
                if (!string.IsNullOrEmpty(resolved))
                    return resolved;

                if (!string.IsNullOrEmpty(entry.TournamentName))
                {
                    string byName = ResolveYearlyCustomKey(entry.TournamentName.Trim(), yr);
                    if (!string.IsNullOrEmpty(byName))
                        return byName;
                }

                if (!string.IsNullOrEmpty(entry.TournamentId))
                {
                    string byId = ResolveBestLogoKeyForTournament(entry.TournamentId, entry.LogoKey);
                    if (!string.IsNullOrEmpty(byId))
                        return byId;
                }
            }
            catch { }
            return entry.LogoKey;
        }

        private static bool OnLoadTournamentLogoPrefix(ImageLoader __instance, string overrideKey, string resourceKey)
        {
            if (__instance == null) return true;
            try
            {
                string best = ResolveBestLogoKeyForTournament(overrideKey, resourceKey);
                if (TryGetCustomTourneySprite(best, out var sp) ||
                    (!string.IsNullOrEmpty(resourceKey) && TryGetCustomTourneySprite(resourceKey, out sp)))
                {
                    __instance._lastLogoKey = best;
                    __instance.loadedDefault = false;
                    // ApplySprite preserves _link, _lastId, and _lastLogoKey for ImageLoader.OnClick.
                    __instance.ApplySprite(sp);
                    return false;
                }
            }
            catch { }
            return true;
        }

        public static void RefreshVisibleTournamentLogos()
        {
            try
            {
                // Purge stale tournament entries from vanilla ImageLoader.RecordedSprites cache (keyed by old t.Id!)
                var dict = ImageLoader.RecordedSprites;
                if (dict != null)
                {
                    var toRemove = new List<string>();
                    foreach (var kv in dict)
                    {
                        if (kv.Key != null && kv.Key.IndexOf("Tournament", StringComparison.OrdinalIgnoreCase) >= 0)
                            toRemove.Add(kv.Key);
                    }
                    foreach (var k in toRemove) dict.Remove(k);
                }

                // Force active ImageLoader components currently visible on the Tournament Calendar to reload immediately!
                var loaders = UnityEngine.Object.FindObjectsOfType<ImageLoader>(true);
                if (loaders != null)
                {
                    for (int i = 0; i < loaders.Length; i++)
                    {
                        var il = loaders[i];
                        if (il == null) continue;
                        if (il._type != ImageLoaderType.TOURNAMENT && il._lastType != ImageLoaderType.TOURNAMENT) continue;
                        string id = il._lastId;
                        if (!string.IsNullOrEmpty(id))
                        {
                            il._lastId = "";
                            il._lastLogoKey = "";
                            il.Init(id, ImageLoaderType.TOURNAMENT, true);
                        }
                        else if (!string.IsNullOrEmpty(il._lastLogoKey))
                        {
                            string lk = il._lastLogoKey;
                            il._lastLogoKey = "";
                            il.InitTournamentByLogoKey(lk);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[DynamicTourney] RefreshVisibleTournamentLogos error: {ex.Message}");
            }
        }

        public static void ReloadConfigs()
        {
            Directory.CreateDirectory(SuiteConfig.ModSuiteDir);
            try
            {
                if (File.Exists(MajorCitiesPath))
                    _majorCities = JsonSerializer.Deserialize<List<MajorCityEntry>>(File.ReadAllText(MajorCitiesPath, Encoding.UTF8)) ?? new();
            }
            catch (Exception ex) { _log?.LogWarning($"[DynamicTourney] Failed reading major_cities.json: {ex.Message}"); }

            try
            {
                if (File.Exists(T1PoolPath))
                    _t1Pool = JsonSerializer.Deserialize<List<T1PoolEntry>>(File.ReadAllText(T1PoolPath, Encoding.UTF8)) ?? new();
            }
            catch (Exception ex) { _log?.LogWarning($"[DynamicTourney] Failed reading t1_pool.json: {ex.Message}"); }

            try
            {
                if (File.Exists(PoolPath))
                    _pool = JsonSerializer.Deserialize<List<PoolTournamentEntry>>(File.ReadAllText(PoolPath, Encoding.UTF8)) ?? new();
            }
            catch (Exception ex) { _log?.LogWarning($"[DynamicTourney] Failed reading tournaments_pool.json: {ex.Message}"); }

            try
            {
                if (File.Exists(HistoryPath))
                    _history = JsonSerializer.Deserialize<TourneyHistoryState>(File.ReadAllText(HistoryPath, Encoding.UTF8)) ?? new();
            }
            catch { _history = new TourneyHistoryState(); }

            try
            {
                if (File.Exists(NextPlanPath))
                    _savedNextPlan = JsonSerializer.Deserialize<CycleYearPlan>(File.ReadAllText(NextPlanPath, Encoding.UTF8));
                else
                    _savedNextPlan = null;
            }
            catch { _savedNextPlan = null; }
        }

        public static DateTime GetCurrentDateSafe()
        {
            try
            {
                var d = GlobalValues.CurrentDate;
                if (d.Year >= 1900 && d.Year <= 2200)
                    return new DateTime(d.Year, d.Month, d.Day);
            }
            catch { }
            return new DateTime(2023, 1, 1);
        }

        private static DateTime ToManagedDate(Il2CppSystem.DateTime d) =>
            (d.Year >= 1900 && d.Year <= 2200) ? new DateTime(d.Year, d.Month, d.Day) : DateTime.MinValue;

        private static Il2CppSystem.DateTime ToIl2CppDate(DateTime d) =>
            new Il2CppSystem.DateTime(d.Year, d.Month, d.Day);

        public static List<DataTournament> GetYearTournaments(int year)
        {
            var res = new List<DataTournament>();
            try
            {
                var active = Il2CppListUtil.ToManaged(DataTournaments.ActiveTournaments);
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < active.Count; i++)
                {
                    var t = active[i];
                    if (t == null || string.IsNullOrEmpty(t.Id) || !seen.Add(t.Id)) continue;
                    var ds = ToManagedDate(t.DateStart);
                    var de = ToManagedDate(t.DateEnd);
                    var dr = ToManagedDate(t.DateRegistration);
                    if (ds.Year == year || de.Year == year || dr.Year == year)
                        res.Add(t);
                }
            }
            catch { }
            return res;
        }

        /// <summary>
        /// Strict guard: current year may only be manually rotated when ZERO tournaments in this year
        /// (including AI-only tournaments) have started registration, qualification, or matches.
        /// </summary>
        public static bool CanEditCurrentYear(out int curYear, out string reason)
        {
            var today = GetCurrentDateSafe();
            curYear = today.Year;
            var yearTours = GetYearTournaments(curYear);
            if (yearTours.Count == 0)
            {
                reason = $"尚未检测到 {curYear} 年活跃赛历（请先加载生涯存档进入主界面）。";
                return false;
            }

            foreach (var t in yearTours)
            {
                if (t.State != TournamentState.Upcoming)
                {
                    reason = $"已锁定：本年已有赛事开始报名或开打（【{t.Name}】状态={t.State}），仅可编辑「明年预载名单」。";
                    return false;
                }
                if (t.Participants != null && t.Participants.Count > 0)
                {
                    reason = $"已锁定：本年已有赛事产生参赛/报名队伍（【{t.Name}】已报名 {t.Participants.Count} 队），仅可编辑「明年预载名单」。";
                    return false;
                }
                if (t.MatchIdList != null && t.MatchIdList.Count > 0)
                {
                    reason = $"已锁定：本年已有赛事生成对阵表（【{t.Name}】），仅可编辑「明年预载名单」。";
                    return false;
                }
                if (t.HasSchedule)
                {
                    var reg = ToManagedDate(t.DateRegistration);
                    if (reg.Year >= 1900 && today >= reg)
                    {
                        reason = $"已锁定：本年已有赛事到达报名开放日（【{t.Name}】报名日 {reg:yyyy-MM-dd} ≤ 当前 {today:yyyy-MM-dd}），仅可编辑「明年预载名单」。";
                        return false;
                    }
                }
            }

            reason = $"已解锁：{curYear} 年尚无任何赛事开始报名（共 {yearTours.Count} 场待开赛），可安全手动轮换本年赛历！";
            return true;
        }

        public static void GetNormalizedRatios(out int t2Pct, out int t3Pct, out int t4Pct)
        {
            int w2 = Math.Clamp(SuiteConfig.T2RatioWeight.Value, 5, 90);
            int w3 = Math.Clamp(SuiteConfig.T3RatioWeight.Value, 5, 90);
            int w4 = Math.Clamp(SuiteConfig.T4RatioWeight.Value, 5, 90);
            int sum = Math.Max(1, w2 + w3 + w4);
            t2Pct = (int)Math.Round(w2 * 100.0 / sum);
            t3Pct = (int)Math.Round(w3 * 100.0 / sum);
            t4Pct = Math.Max(0, 100 - t2Pct - t3Pct);
        }

        private static (int nT2, int nT3, int nT4) ComputeTierCounts(int totalBaseT234, int w2, int w3, int w4)
        {
            if (totalBaseT234 <= 0) return (0, 0, 0);
            int sum = Math.Max(1, w2 + w3 + w4);
            int nT2 = Math.Max(1, (int)Math.Round(totalBaseT234 * (double)w2 / sum));
            int nT3 = Math.Max(1, (int)Math.Round(totalBaseT234 * (double)w3 / sum));
            int nT4 = totalBaseT234 - nT2 - nT3;
            while (nT4 < 1 && totalBaseT234 >= 3)
            {
                if (nT2 >= nT3 && nT2 > 1) nT2--;
                else if (nT3 > 1) nT3--;
                else break;
                nT4++;
            }
            if (nT4 < 0) nT4 = 0;
            return (nT2, nT3, nT4);
        }

        /// <summary>
        /// Build an editable draft plan for targetYear using current T2/T3/T4 weights and Extra T3/T4 counts.
        /// </summary>
        public static CycleYearPlan BuildRandomDraft(int targetYear)
        {
            ReloadConfigs();
            var rng = new System.Random(targetYear * 7919 + Environment.TickCount);
            var usedMajor = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            int curYear = GetCurrentDateSafe().Year;
            var refList = GetYearTournaments(curYear);
            int majorSlots = refList.Count(t => t.Tier == TournamentType.Major);
            int t1Slots = refList.Count(t => t.Tier == TournamentType.T1);
            int baseT234Slots = refList.Count(t => !IsModExtra(t) && (t.Tier == TournamentType.T2 || t.Tier == TournamentType.T3 || t.Tier == TournamentType.T4));
            if (majorSlots <= 0) majorSlots = 2;
            if (t1Slots <= 0) t1Slots = 10;
            if (baseT234Slots <= 0) baseT234Slots = 37;

            int w2 = Math.Clamp(SuiteConfig.T2RatioWeight.Value, 5, 90);
            int w3 = Math.Clamp(SuiteConfig.T3RatioWeight.Value, 5, 90);
            int w4 = Math.Clamp(SuiteConfig.T4RatioWeight.Value, 5, 90);
            int extra3 = Math.Clamp(SuiteConfig.ExtraT3Count.Value, 0, 16);
            int extra4 = Math.Clamp(SuiteConfig.ExtraT4Count.Value, 0, 16);

            var plan = new CycleYearPlan
            {
                TargetYear = targetYear,
                T2Weight = w2,
                T3Weight = w3,
                T4Weight = w4,
                ExtraT3 = extra3,
                ExtraT4 = extra4,
                RelaxT3T4Overlap = SuiteConfig.RelaxT3T4Overlap.Value,
                SavedAtUtc = DateTime.UtcNow.ToString("O")
            };

            // 1. Major slots
            for (int i = 0; i < majorSlots; i++)
            {
                var c = PickMajorCity(targetYear, i, usedMajor, rng);
                if (c != null)
                {
                    usedMajor.Add(c.Id);
                    string org = !string.IsNullOrEmpty(c.DefaultOrganizer) ? c.DefaultOrganizer : "PGL";
                    plan.Slots.Add(new CycleSlotPlan
                    {
                        SlotKind = "Major",
                        EntryId = c.Id,
                        DisplayName = $"{org} Major {c.City} {targetYear}",
                        Location = $"{c.Country}/{c.City}",
                        IsLan = true
                    });
                }
            }

            // 2. T1 slots
            int flagshipTarget = Math.Clamp(SuiteConfig.T1FlagshipSlotCount.Value, 0, 5);
            for (int i = 0; i < t1Slots; i++)
            {
                string wantSub = (i < flagshipTarget) ? "T1_Flagship" : "T1_Tour";
                var p1 = PickT1Tournament(wantSub, targetYear, usedIds, rng);
                if (p1 != null)
                {
                    usedIds.Add(p1.Id);
                    plan.Slots.Add(new CycleSlotPlan
                    {
                        SlotKind = "T1",
                        EntryId = p1.Id,
                        DisplayName = p1.Name,
                        Location = $"{p1.Country}/{p1.City}",
                        IsLan = true
                    });
                }
            }

            // 3. Base T2/T3/T4 slots distributed by player ratio
            var (nT2, nT3, nT4) = ComputeTierCounts(baseT234Slots, w2, w3, w4);
            int t2LanQuota = Math.Min(nT2, Math.Max(4, nT2 / 2));
            for (int i = 0; i < nT2; i++)
            {
                bool wantLan = i < t2LanQuota;
                var p = PickPoolTournament("T2", wantLan, targetYear, usedIds, rng, allowReuseIfExhausted: true);
                if (p != null)
                {
                    usedIds.Add(p.Id);
                    plan.Slots.Add(new CycleSlotPlan
                    {
                        SlotKind = "T2",
                        EntryId = p.Id,
                        DisplayName = p.Name,
                        Location = p.IsLan ? $"{p.Country}/{p.City}" : "线上",
                        IsLan = wantLan
                    });
                }
            }
            for (int i = 0; i < nT3; i++)
            {
                var p = PickPoolTournament("T3", false, targetYear, usedIds, rng, allowReuseIfExhausted: true);
                if (p != null)
                {
                    usedIds.Add(p.Id);
                    plan.Slots.Add(new CycleSlotPlan
                    {
                        SlotKind = "T3",
                        EntryId = p.Id,
                        DisplayName = p.Name,
                        Location = "线上",
                        IsLan = false
                    });
                }
            }
            for (int i = 0; i < nT4; i++)
            {
                var p = PickPoolTournament("T4", false, targetYear, usedIds, rng, allowReuseIfExhausted: true);
                if (p != null)
                {
                    usedIds.Add(p.Id);
                    plan.Slots.Add(new CycleSlotPlan
                    {
                        SlotKind = "T4",
                        EntryId = p.Id,
                        DisplayName = p.Name,
                        Location = "线上",
                        IsLan = false
                    });
                }
            }

            // 4. Extra T3 / T4 slots
            for (int i = 0; i < extra3; i++)
            {
                var p = PickPoolTournament("T3", false, targetYear, usedIds, rng, allowReuseIfExhausted: true);
                if (p != null)
                {
                    usedIds.Add(p.Id);
                    plan.Slots.Add(new CycleSlotPlan
                    {
                        SlotKind = "T3",
                        EntryId = p.Id,
                        DisplayName = p.Name,
                        Location = "线上(加场)",
                        IsLan = false,
                        IsExtra = true
                    });
                }
            }
            for (int i = 0; i < extra4; i++)
            {
                var p = PickPoolTournament("T4", false, targetYear, usedIds, rng, allowReuseIfExhausted: true);
                if (p != null)
                {
                    usedIds.Add(p.Id);
                    plan.Slots.Add(new CycleSlotPlan
                    {
                        SlotKind = "T4",
                        EntryId = p.Id,
                        DisplayName = p.Name,
                        Location = "线上(加场)",
                        IsLan = false,
                        IsExtra = true
                    });
                }
            }

            return plan;
        }

        public static CycleYearPlan BuildPlanFromCurrentLiveYear()
        {
            ReloadConfigs();
            int curYear = GetCurrentDateSafe().Year;
            var list = GetYearTournaments(curYear);
            var plan = new CycleYearPlan
            {
                TargetYear = curYear,
                T2Weight = SuiteConfig.T2RatioWeight.Value,
                T3Weight = SuiteConfig.T3RatioWeight.Value,
                T4Weight = SuiteConfig.T4RatioWeight.Value,
                ExtraT3 = SuiteConfig.ExtraT3Count.Value,
                ExtraT4 = SuiteConfig.ExtraT4Count.Value,
                RelaxT3T4Overlap = SuiteConfig.RelaxT3T4Overlap.Value,
                SavedAtUtc = DateTime.UtcNow.ToString("O")
            };

            var ordered = list
                .OrderBy(t => t.Tier == TournamentType.Major ? 0 : t.Tier == TournamentType.T1 ? 1 : t.Tier == TournamentType.T2 ? 2 : t.Tier == TournamentType.T3 ? 3 : 4)
                .ThenBy(t => ToManagedDate(t.DateStart))
                .ToList();

            foreach (var t in ordered)
            {
                string kind = t.Tier.ToString();
                string entryId = "";
                if (t.Tier == TournamentType.Major)
                    entryId = _majorCities.FirstOrDefault(c => string.Equals(c.City, t.City, StringComparison.OrdinalIgnoreCase))?.Id ?? "";
                else if (t.Tier == TournamentType.T1)
                    entryId = _t1Pool.FirstOrDefault(x => string.Equals(x.Name, t.Name, StringComparison.OrdinalIgnoreCase))?.Id ?? "";
                else
                    entryId = _pool.FirstOrDefault(x => string.Equals(x.Name, t.Name, StringComparison.OrdinalIgnoreCase))?.Id ?? "";

                plan.Slots.Add(new CycleSlotPlan
                {
                    SlotKind = kind,
                    EntryId = entryId,
                    DisplayName = t.Name ?? "(未命名)",
                    Location = t.IsLan ? $"{t.Country}/{t.City}" : (IsModExtra(t) ? "线上(加场)" : "线上"),
                    IsLan = t.IsLan,
                    IsExtra = IsModExtra(t)
                });
            }
            return plan;
        }

        public static void CycleSlotAlternative(CycleYearPlan plan, int index)
        {
            if (plan == null || plan.Slots == null || index < 0 || index >= plan.Slots.Count) return;
            var slot = plan.Slots[index];
            if (slot.SlotKind == "Major" && _majorCities.Count > 0)
            {
                var pool = _majorCities.Where(c => !c.IsEasterEgg || SuiteConfig.IncludeLasVegasEasterEgg.Value).ToList();
                int idx = pool.FindIndex(c => string.Equals(c.Id, slot.EntryId, StringComparison.OrdinalIgnoreCase));
                var next = pool[(idx + 1) % pool.Count];
                string org = !string.IsNullOrEmpty(next.DefaultOrganizer) ? next.DefaultOrganizer : "PGL";
                slot.EntryId = next.Id;
                slot.DisplayName = $"{org} Major {next.City} {plan.TargetYear}";
                slot.Location = $"{next.Country}/{next.City}";
            }
            else if (slot.SlotKind == "T1" && _t1Pool.Count > 0)
            {
                int idx = _t1Pool.FindIndex(x => string.Equals(x.Id, slot.EntryId, StringComparison.OrdinalIgnoreCase));
                var next = _t1Pool[(idx + 1) % _t1Pool.Count];
                slot.EntryId = next.Id;
                slot.DisplayName = next.Name;
                slot.Location = $"{next.Country}/{next.City}";
            }
            else if ((slot.SlotKind == "T2" || slot.SlotKind == "T3" || slot.SlotKind == "T4") && _pool.Count > 0)
            {
                var cands = _pool.Where(x => string.Equals(x.Tier, slot.SlotKind, StringComparison.OrdinalIgnoreCase)).ToList();
                if (cands.Count == 0) return;
                int idx = cands.FindIndex(x => string.Equals(x.Id, slot.EntryId, StringComparison.OrdinalIgnoreCase));
                var next = cands[(idx + 1) % cands.Count];
                slot.EntryId = next.Id;
                slot.DisplayName = next.Name;
                slot.Location = slot.IsExtra ? "线上(加场)" : (next.IsLan ? $"{next.Country}/{next.City}" : "线上");
            }
        }

        public static void CycleSlotTier(CycleYearPlan plan, int index)
        {
            if (plan == null || plan.Slots == null || index < 0 || index >= plan.Slots.Count) return;
            var slot = plan.Slots[index];
            if (slot.SlotKind != "T2" && slot.SlotKind != "T3" && slot.SlotKind != "T4") return;
            slot.SlotKind = slot.SlotKind == "T2" ? "T3" : (slot.SlotKind == "T3" ? "T4" : "T2");
            slot.EntryId = "";
            CycleSlotAlternative(plan, index);
        }

        public static string SaveNextYearPlan(CycleYearPlan plan)
        {
            if (plan == null || plan.Slots == null || plan.Slots.Count == 0)
                return "草稿为空，请先点击「随机生成草稿」。";
            try
            {
                plan.SavedAtUtc = DateTime.UtcNow.ToString("O");
                Directory.CreateDirectory(SuiteConfig.ModSuiteDir);
                string json = JsonSerializer.Serialize(plan, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                });
                WriteJsonAtomic(NextPlanPath, json);
                _savedNextPlan = plan;
                return $"已保存 {plan.TargetYear} 年预载名单（共 {plan.Slots.Count} 场，含加场 T3/T4），跨年刷新赛历时将自动加载！";
            }
            catch (Exception ex)
            {
                return $"保存预载名单失败：{ex.Message}";
            }
        }

        private static void WriteJsonAtomic(string path, string content)
        {
            string temp = path + ".tmp";
            using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var sw = new StreamWriter(fs, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                sw.Write(content);
                sw.Flush();
                fs.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
            else File.Move(temp, path);
        }

        public static string ClearNextYearPlan()
        {
            try
            {
                _savedNextPlan = null;
                if (File.Exists(NextPlanPath)) File.Delete(NextPlanPath);
                return "已清除明年预载名单，跨年时将恢复自动动态随机轮换。";
            }
            catch (Exception ex) { return $"清除失败：{ex.Message}"; }
        }

        /// <summary>
        /// Safely applies a drafted plan to the CURRENT year ONLY if CanEditCurrentYear() passes!
        /// </summary>
        public static string ApplyPlanToCurrentYear(CycleYearPlan plan)
        {
            if (!CanEditCurrentYear(out int curYear, out string lockReason))
                return lockReason;
            if (plan == null || plan.Slots == null || plan.Slots.Count == 0)
                return "草稿为空，请先生成草稿名单。";

            try
            {
                ReloadConfigs();
                var allYear = GetYearTournaments(curYear);

                // Remove any previously injected mod extra tournaments for curYear cleanly
                var oldExtras = allYear.Where(IsModExtra).ToList();
                foreach (var ex in oldExtras)
                {
                    try { DataTournaments.Remove(ex.Id); } catch { }
                }

                var baseList = allYear.Where(t => !IsModExtra(t)).ToList();
                var appliedExtras = ApplyPlanToTournamentList(baseList, curYear, plan);
                int injected = InjectAndScheduleExtras(baseList, curYear, appliedExtras, GetCurrentDateSafe().AddDays(22));

                try { DataTournaments.RefreshActiveTournamentsCache(true); } catch { }
                RefreshVisibleTournamentLogos();
                SaveHistory();

                string msg = $"已安全轮换 {curYear} 年赛历（更新 {baseList.Count} 场基准赛 + 追加 {injected} 场 T3/T4，总计 {baseList.Count + injected} 场）！";
                _log?.LogInfo($"[DynamicTourney] {msg}");
                SafeSuiteBridge.RecordEvent("dynamic_tourney_manual", msg);
                return msg;
            }
            catch (Exception ex)
            {
                _log?.LogError($"[DynamicTourney] ApplyPlanToCurrentYear failed: {ex}");
                return $"应用本年赛历失败：{ex.Message}";
            }
        }

        private static bool IsModExtra(DataTournament t) =>
            t != null && !string.IsNullOrEmpty(t.Id) && t.Id.StartsWith("mod_extra_", StringComparison.OrdinalIgnoreCase);

        private static void OnScheduleYearPrefix(Il2CppSystem.Collections.Generic.IReadOnlyList<DataTournament> tournaments, int year)
        {
            _pendingExtraSlots.Clear();
            _pendingExtraYear = 0;
            _consumedSavedPlanThisRoll = false;
            if (!SuiteConfig.EnableDynamicTournaments.Value || tournaments == null) return;

            try
            {
                ReloadConfigs();
                if (_majorCities.Count == 0 && _pool.Count == 0 && _t1Pool.Count == 0) return;

                var list = Il2CppListUtil.ToManaged(tournaments);
                CycleYearPlan activePlan = null;

                // Check if player preloaded a saved plan for this incoming year!
                if (HasSavedNextPlan && (_savedNextPlan.TargetYear == year || _savedNextPlan.TargetYear == 0))
                {
                    activePlan = _savedNextPlan;
                    _consumedSavedPlanThisRoll = true;
                    _log?.LogInfo($"[DynamicTourney] Season {year}: applying player-preloaded next_cycle_plan.json ({activePlan.Slots.Count} slots)!");
                }
                else
                {
                    activePlan = BuildDynamicPlanForVanillaList(list, year);
                }

                var extras = ApplyPlanToTournamentList(list, year, activePlan);
                _pendingExtraSlots = extras;
                _pendingExtraYear = year;

                SaveHistory();
                _log?.LogInfo($"[DynamicTourney] Season {year}: rotated {list.Count} base tournaments (preloaded={_consumedSavedPlanThisRoll}, pendingExtras={extras.Count}).");
                SafeSuiteBridge.RecordEvent("dynamic_tourney", $"Season {year}: rotated {list.Count} base + {extras.Count} extra",
                    new Dictionary<string, object> { ["year"] = year, ["base"] = list.Count, ["extra"] = extras.Count, ["preloaded"] = _consumedSavedPlanThisRoll });
            }
            catch (Exception ex)
            {
                _log?.LogError($"[DynamicTourney] ScheduleYear Prefix error: {ex}");
            }
        }

        private static void OnScheduleYearPostfix(Il2CppSystem.Collections.Generic.IReadOnlyList<DataTournament> tournaments, int year)
        {
            if (!SuiteConfig.EnableDynamicTournaments.Value || tournaments == null) return;
            try
            {
                var list = Il2CppListUtil.ToManaged(tournaments);

                // 1. If RelaxT3T4Overlap is enabled, rescue any T3/T4 vanilla failed to schedule due to T1/T2 clashes
                if (SuiteConfig.RelaxT3T4Overlap.Value)
                {
                    int rescued = RescueUnscheduledLowTier(list, year);
                    if (rescued > 0)
                        _log?.LogInfo($"[DynamicTourney] Season {year}: rescued {rescued} unscheduled T3/T4 tournaments via relaxed overlap scheduler.");
                }

                // 2. Inject Extra T3/T4 tournaments using relaxed T3/T4-only anti-bunching scheduler
                if (_pendingExtraYear == year && _pendingExtraSlots.Count > 0)
                {
                    int injected = InjectAndScheduleExtras(list, year, _pendingExtraSlots, new DateTime(year, 1, 12));
                    _log?.LogInfo($"[DynamicTourney] Season {year}: injected {injected} extra T3/T4 tournaments.");
                    _pendingExtraSlots.Clear();
                    _pendingExtraYear = 0;
                    // Deferred to OnCreateSchedulePostfix after base tournaments are added.
                }

                RefreshVisibleTournamentLogos();

                // 3. Consume saved next-year plan so year+1 does not repeat it accidentally
                if (_consumedSavedPlanThisRoll)
                {
                    _consumedSavedPlanThisRoll = false;
                    ClearNextYearPlan();
                }
            }
            catch (Exception ex)
            {
                _log?.LogError($"[DynamicTourney] ScheduleYear Postfix error: {ex}");
            }
        }

        private static void OnCreateSchedulePostfix()
        {
            try
            {
                DataTournaments.RefreshActiveTournamentsCache(true);
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[DynamicTourney] OnCreateSchedulePostfix cache refresh error: {ex.Message}");
            }
        }

        private static CycleYearPlan BuildDynamicPlanForVanillaList(List<DataTournament> list, int year)
        {
            var rng = new System.Random(year * 7919 + Environment.TickCount);
            var usedMajor = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            int majorCount = list.Count(t => t != null && t.Tier == TournamentType.Major);
            int t1Count = list.Count(t => t != null && t.Tier == TournamentType.T1);
            int baseT234 = list.Count(t => t != null && (t.Tier == TournamentType.T2 || t.Tier == TournamentType.T3 || t.Tier == TournamentType.T4));

            int w2 = Math.Clamp(SuiteConfig.T2RatioWeight.Value, 5, 90);
            int w3 = Math.Clamp(SuiteConfig.T3RatioWeight.Value, 5, 90);
            int w4 = Math.Clamp(SuiteConfig.T4RatioWeight.Value, 5, 90);
            int extra3 = Math.Clamp(SuiteConfig.ExtraT3Count.Value, 0, 16);
            int extra4 = Math.Clamp(SuiteConfig.ExtraT4Count.Value, 0, 16);

            var plan = new CycleYearPlan
            {
                TargetYear = year,
                T2Weight = w2,
                T3Weight = w3,
                T4Weight = w4,
                ExtraT3 = extra3,
                ExtraT4 = extra4,
                RelaxT3T4Overlap = SuiteConfig.RelaxT3T4Overlap.Value
            };

            for (int i = 0; i < majorCount; i++)
            {
                var c = PickMajorCity(year, i, usedMajor, rng);
                if (c != null)
                {
                    usedMajor.Add(c.Id);
                    string org = !string.IsNullOrEmpty(c.DefaultOrganizer) ? c.DefaultOrganizer : "PGL";
                    plan.Slots.Add(new CycleSlotPlan { SlotKind = "Major", EntryId = c.Id, DisplayName = $"{org} Major {c.City} {year}", Location = $"{c.Country}/{c.City}", IsLan = true });
                }
            }

            int flagshipTarget = Math.Clamp(SuiteConfig.T1FlagshipSlotCount.Value, 0, 5);
            for (int i = 0; i < t1Count; i++)
            {
                string wantSub = (i < flagshipTarget) ? "T1_Flagship" : "T1_Tour";
                var p1 = PickT1Tournament(wantSub, year, usedIds, rng);
                if (p1 != null)
                {
                    usedIds.Add(p1.Id);
                    plan.Slots.Add(new CycleSlotPlan { SlotKind = "T1", EntryId = p1.Id, DisplayName = p1.Name, Location = $"{p1.Country}/{p1.City}", IsLan = true });
                }
            }

            var (nT2, nT3, nT4) = ComputeTierCounts(baseT234, w2, w3, w4);
            int t2LanQuota = Math.Min(nT2, list.Count(t => t != null && t.Tier == TournamentType.T2 && t.IsLan));
            for (int i = 0; i < nT2; i++)
            {
                bool lan = i < t2LanQuota;
                var p = PickPoolTournament("T2", lan, year, usedIds, rng, true);
                if (p != null) { usedIds.Add(p.Id); plan.Slots.Add(new CycleSlotPlan { SlotKind = "T2", EntryId = p.Id, DisplayName = p.Name, IsLan = lan }); }
            }
            for (int i = 0; i < nT3; i++)
            {
                var p = PickPoolTournament("T3", false, year, usedIds, rng, true);
                if (p != null) { usedIds.Add(p.Id); plan.Slots.Add(new CycleSlotPlan { SlotKind = "T3", EntryId = p.Id, DisplayName = p.Name, IsLan = false }); }
            }
            for (int i = 0; i < nT4; i++)
            {
                var p = PickPoolTournament("T4", false, year, usedIds, rng, true);
                if (p != null) { usedIds.Add(p.Id); plan.Slots.Add(new CycleSlotPlan { SlotKind = "T4", EntryId = p.Id, DisplayName = p.Name, IsLan = false }); }
            }
            for (int i = 0; i < extra3; i++)
            {
                var p = PickPoolTournament("T3", false, year, usedIds, rng, true);
                if (p != null) { usedIds.Add(p.Id); plan.Slots.Add(new CycleSlotPlan { SlotKind = "T3", EntryId = p.Id, DisplayName = p.Name, IsLan = false, IsExtra = true }); }
            }
            for (int i = 0; i < extra4; i++)
            {
                var p = PickPoolTournament("T4", false, year, usedIds, rng, true);
                if (p != null) { usedIds.Add(p.Id); plan.Slots.Add(new CycleSlotPlan { SlotKind = "T4", EntryId = p.Id, DisplayName = p.Name, IsLan = false, IsExtra = true }); }
            }
            return plan;
        }

        private static List<CycleSlotPlan> ApplyPlanToTournamentList(List<DataTournament> list, int year, CycleYearPlan plan)
        {
            LastSeasonRollSummary.Clear();
            LastRolledYear = year;
            if (_consumedSavedPlanThisRoll)
                LastSeasonRollSummary.Add($"★ 已自动加载玩家预保存的 {year} 年预载赛历名单（T2:T3:T4 = {plan.T2Weight}:{plan.T3Weight}:{plan.T4Weight}）");

            // Reference baseline prize/ERS per tier for tier-reallocated slots.
            var refPrize = new Dictionary<TournamentType, int>
            {
                [TournamentType.T2] = 250000,
                [TournamentType.T3] = 22000,
                [TournamentType.T4] = 9000
            };
            var refErs = new Dictionary<TournamentType, int>
            {
                [TournamentType.T2] = 0,
                [TournamentType.T3] = 0,
                [TournamentType.T4] = 0
            };
            foreach (var tr in new[] { TournamentType.T2, TournamentType.T3, TournamentType.T4 })
            {
                var sample = list.FirstOrDefault(x => x != null && x.Tier == tr && x.PrizeFund > 0);
                if (sample != null) { refPrize[tr] = sample.PrizeFund; refErs[tr] = sample.ERSFund; }
            }

            var majorQueue = new Queue<CycleSlotPlan>(plan.Slots.Where(s => s.SlotKind == "Major"));
            var t1Queue = new Queue<CycleSlotPlan>(plan.Slots.Where(s => s.SlotKind == "T1"));
            var baseT234Queue = new Queue<CycleSlotPlan>(plan.Slots.Where(s => !s.IsExtra && (s.SlotKind == "T2" || s.SlotKind == "T3" || s.SlotKind == "T4")));
            var extraList = plan.Slots.Where(s => s.IsExtra && (s.SlotKind == "T3" || s.SlotKind == "T4")).ToList();

            // Put LAN T2 slots first in iteration.
            var orderedList = list
                .Where(t => t != null)
                .OrderBy(t => t.Tier == TournamentType.Major ? 0 : t.Tier == TournamentType.T1 ? 1 : (t.Tier == TournamentType.T2 && t.IsLan) ? 2 : 3)
                .ToList();

            foreach (var t in orderedList)
            {
                if (t.Tier == TournamentType.Major && majorQueue.Count > 0)
                {
                    var sp = majorQueue.Dequeue();
                    var city = _majorCities.FirstOrDefault(c => string.Equals(c.Id, sp.EntryId, StringComparison.OrdinalIgnoreCase));
                    if (city != null)
                    {
                        _history.MajorCityLastYear[city.Id] = year;
                        string org = !string.IsNullOrEmpty(city.DefaultOrganizer) ? city.DefaultOrganizer : "PGL";
                        string oldName = t.Name;
                        t.Name = $"{org} Major {city.City} {year}";
                        t.Country = city.Country;
                        t.City = city.City;
                        // Assign per-city + per-year Major LogoKey (falling back to yearless major_<city> outside 2020..2036)
                        // without touching CupId (preserves 3D trophy) and without modifying historical Major instances.
                        string baseMajorKey = !string.IsNullOrWhiteSpace(city.LogoKey) ? city.LogoKey.Trim() : $"major_{city.Id}";
                        if (!string.IsNullOrEmpty(baseMajorKey))
                        {
                            string yearMajorKey = $"{baseMajorKey}_{year}";
                            t.LogoKey = TryGetCustomTourneySprite(yearMajorKey, out _) ? yearMajorKey : baseMajorKey;
                        }
                        LastSeasonRollSummary.Add($"[Major] {oldName} -> {t.Name} ({city.Country}/{city.City})");
                    }
                    continue;
                }

                if (t.Tier == TournamentType.T1 && SuiteConfig.EnableT1Rotation.Value && t1Queue.Count > 0)
                {
                    var sp = t1Queue.Dequeue();
                    var p1 = _t1Pool.FirstOrDefault(x => string.Equals(x.Id, sp.EntryId, StringComparison.OrdinalIgnoreCase));
                    if (p1 != null)
                    {
                        _history.LastPickedYear[p1.Id] = year;
                        string oldName = t.Name;
                        t.Name = p1.Name;
                        if (!string.IsNullOrEmpty(p1.Description)) t.Description = p1.Description;
                        if (!string.IsNullOrEmpty(p1.Country)) t.Country = p1.Country;
                        if (!string.IsNullOrEmpty(p1.City)) t.City = p1.City;
                        if (!string.IsNullOrEmpty(p1.LogoKey))
                        {
                            string resolved = ResolveYearlyCustomKey(p1.LogoKey, year);
                            t.LogoKey = !string.IsNullOrEmpty(resolved) ? resolved : p1.LogoKey;
                        }
                        if (!string.IsNullOrEmpty(p1.CupId)) t.CupId = p1.CupId;
                        if (t.PrizeFund > 0 && p1.PrizeScale > 0.5 && p1.PrizeScale < 2.5)
                        {
                            int scaled = (int)(Math.Round((t.PrizeFund * p1.PrizeScale) / 5000.0) * 5000.0);
                            t.PrizeFund = Math.Max(250000, scaled);
                        }
                        LastSeasonRollSummary.Add($"[{p1.SubTier}] {oldName} -> {p1.Name} ({p1.City}, ${t.PrizeFund:N0})");
                    }
                    continue;
                }

                if ((t.Tier == TournamentType.T2 || t.Tier == TournamentType.T3 || t.Tier == TournamentType.T4) && baseT234Queue.Count > 0)
                {
                    var sp = baseT234Queue.Dequeue();
                    var p = _pool.FirstOrDefault(x => string.Equals(x.Id, sp.EntryId, StringComparison.OrdinalIgnoreCase));
                    if (p != null)
                    {
                        _history.LastPickedYear[p.Id] = year;
                        var targetTier = sp.SlotKind == "T2" ? TournamentType.T2 : (sp.SlotKind == "T3" ? TournamentType.T3 : TournamentType.T4);
                        string oldName = t.Name;
                        bool tierChanged = t.Tier != targetTier;
                        t.Tier = targetTier;
                        if (targetTier != TournamentType.T2) t.IsLan = false;
                        t.Name = p.Name;
                        if (!string.IsNullOrEmpty(p.Description)) t.Description = p.Description;
                        if (t.IsLan && !string.IsNullOrEmpty(p.City) && p.City != "-")
                        {
                            t.Country = p.Country;
                            t.City = p.City;
                        }
                        else if (!t.IsLan)
                        {
                            t.Country = (!string.IsNullOrEmpty(p.Country) && p.Country != "-") ? p.Country : "";
                            t.City = (!string.IsNullOrEmpty(p.City) && p.City != "-") ? p.City : "";
                        }
                        if (!string.IsNullOrEmpty(p.LogoKey))
                        {
                            string resolved = ResolveYearlyCustomKey(p.LogoKey, year);
                            t.LogoKey = !string.IsNullOrEmpty(resolved) ? resolved : p.LogoKey;
                        }

                        int basePrize = tierChanged ? refPrize[targetTier] : (t.PrizeFund > 0 ? t.PrizeFund : refPrize[targetTier]);
                        if (p.PrizeScale > 0.2 && p.PrizeScale < 3.0)
                        {
                            int scaled = (int)(Math.Round((basePrize * p.PrizeScale) / 500.0) * 500.0);
                            t.PrizeFund = Math.Max(1000, scaled);
                        }
                        if (tierChanged && refErs[targetTier] > 0)
                            t.ERSFund = refErs[targetTier];

                        LastSeasonRollSummary.Add($"[{sp.SlotKind}{(t.IsLan ? "-LAN" : "-线上")}] {oldName} -> {p.Name} (${t.PrizeFund:N0})");
                    }
                }
            }

            return extraList;
        }

        private static int RescueUnscheduledLowTier(List<DataTournament> list, int year)
        {
            var lowIntervals = CollectLowTierIntervals(list, year);
            var rng = new System.Random(year * 31337 + 17);
            int rescued = 0;
            foreach (var t in list)
            {
                if (t == null || (t.Tier != TournamentType.T3 && t.Tier != TournamentType.T4)) continue;
                var de = ToManagedDate(t.DateEnd);
                if (t.HasSchedule && de.Year == year) continue;

                int dayLen = Math.Max(3, t.DayLength > 0 ? t.DayLength : 5);
                var endDt = FindRelaxedLowTierEndDate(year, new DateTime(year, 1, 14), dayLen, lowIntervals, rng);
                t.DateEnd = ToIl2CppDate(endDt);
                t.HasSchedule = true;
                lowIntervals.Add((endDt.AddDays(-dayLen), endDt));
                rescued++;
            }
            return rescued;
        }

        private static int InjectAndScheduleExtras(List<DataTournament> baseList, int year, List<CycleSlotPlan> extras, DateTime earliestStart)
        {
            if (extras == null || extras.Count == 0) return 0;
            var lowIntervals = CollectLowTierIntervals(baseList, year);
            var rng = new System.Random(year * 9973 + Environment.TickCount);

            var refT3 = baseList.FirstOrDefault(t => t != null && t.Tier == TournamentType.T3) ?? baseList.FirstOrDefault(t => t != null && !t.IsLan);
            var refT4 = baseList.FirstOrDefault(t => t != null && t.Tier == TournamentType.T4) ?? refT3;
            int injected = 0;
            var nameDup = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var bt in baseList)
                if (bt != null && !string.IsNullOrEmpty(bt.Name))
                    nameDup[bt.Name] = nameDup.GetValueOrDefault(bt.Name) + 1;

            for (int i = 0; i < extras.Count; i++)
            {
                var sp = extras[i];
                var p = _pool.FirstOrDefault(x => string.Equals(x.Id, sp.EntryId, StringComparison.OrdinalIgnoreCase));
                var tier = sp.SlotKind == "T3" ? TournamentType.T3 : TournamentType.T4;
                var refT = tier == TournamentType.T3 ? refT3 : refT4;
                if (refT == null) continue;

                try
                {
                    var nt = new DataTournament();
                    nt.Id = $"mod_extra_{year}_{sp.SlotKind}_{i + 1}_{rng.Next(1000, 9999)}";
                    string baseName = p?.Name ?? sp.DisplayName ?? $"{sp.SlotKind} Open";
                    int cnt = nameDup.GetValueOrDefault(baseName) + 1;
                    nameDup[baseName] = cnt;
                    nt.Name = cnt > 1 ? $"{baseName} #{cnt}" : baseName;
                    nt.Description = p?.Description ?? refT.Description ?? nt.Name;
                    nt.IsLan = false;
                    nt.Tier = tier;
                    nt.Rating = refT.Rating;
                    nt.Country = (p != null && !string.IsNullOrEmpty(p.Country) && p.Country != "-") ? p.Country : "";
                    nt.City = (p != null && !string.IsNullOrEmpty(p.City) && p.City != "-") ? p.City : "";
                    nt.LogoKey = (p != null && !string.IsNullOrEmpty(p.LogoKey)) ? p.LogoKey : refT.LogoKey;
                    nt.CupId = "";
                    nt.State = TournamentState.Upcoming;

                    int basePrize = refT.PrizeFund > 0 ? refT.PrizeFund : (tier == TournamentType.T3 ? 20000 : 8000);
                    double scale = (p != null && p.PrizeScale > 0.2 && p.PrizeScale < 3.0) ? p.PrizeScale : 1.0;
                    int prize = Math.Max(1500, (int)(Math.Round((basePrize * scale) / 500.0) * 500.0));
                    int ers = refT.ERSFund;

                    // Set DateEnd and HasSchedule before CreateStages() / Setup() (Setup calls DateEnd.AddDays).
                    int estDayLen = Math.Max(3, refT.DayLength > 0 ? refT.DayLength : 6);
                    var endDt = FindRelaxedLowTierEndDate(year, earliestStart, estDayLen, lowIntervals, rng);
                    nt.DateEnd = ToIl2CppDate(endDt);
                    nt.HasSchedule = true;

                    try { nt.CreateStages(); } catch { }
                    nt.Setup(prize, ers);
                    if (nt.Stages == null || nt.Stages.Count == 0)
                    {
                        try { nt.CreateStages(); } catch { }
                    }

                    int dayLen = Math.Max(3, nt.DayLength > 0 ? nt.DayLength : estDayLen);
                    if (dayLen != estDayLen)
                    {
                        endDt = FindRelaxedLowTierEndDate(year, earliestStart, dayLen, lowIntervals, rng);
                        nt.DateEnd = ToIl2CppDate(endDt);
                    }
                    nt.HasSchedule = true;
                    try { nt.Initialize(); } catch { }

                    DataTournaments.Add(nt);
                    lowIntervals.Add((endDt.AddDays(-dayLen), endDt));
                    injected++;
                    LastSeasonRollSummary.Add($"[+{sp.SlotKind}加场] {nt.Name} ({endDt.AddDays(-dayLen):MM-dd}~{endDt:MM-dd}, ${prize:N0})");
                }
                catch (Exception ex)
                {
                    _log?.LogWarning($"[DynamicTourney] Extra {sp.SlotKind} inject error: {ex.Message}");
                }
            }
            return injected;
        }

        private static List<(DateTime start, DateTime end)> CollectLowTierIntervals(List<DataTournament> list, int year)
        {
            var res = new List<(DateTime, DateTime)>();
            foreach (var t in list)
            {
                if (t == null || (t.Tier != TournamentType.T3 && t.Tier != TournamentType.T4)) continue;
                var de = ToManagedDate(t.DateEnd);
                if (!t.HasSchedule || de.Year != year) continue;
                int len = Math.Max(3, t.DayLength > 0 ? t.DayLength : 5);
                res.Add((de.AddDays(-len), de));
            }
            return res;
        }

        /// <summary>
        /// Places a T3/T4 tournament ignoring T1/T2 clashes completely, spreading evenly among other T3/T4 events
        /// so they don't bunch up heavily while allowing realistic mild overlap.
        /// </summary>
        private static DateTime FindRelaxedLowTierEndDate(int year, DateTime earliestStart, int dayLen, List<(DateTime start, DateTime end)> lowIntervals, System.Random rng)
        {
            var startMin = earliestStart.Year == year ? earliestStart : new DateTime(year, 1, 14);
            var endMax = new DateTime(year, 12, 22);
            if (startMin.AddDays(dayLen) > endMax) startMin = endMax.AddDays(-dayLen);

            int bestScore = int.MaxValue;
            var bestEnds = new List<DateTime>();

            for (var s = startMin; s.AddDays(dayLen) <= endMax; s = s.AddDays(3))
            {
                var e = s.AddDays(dayLen);
                int score = 0;
                for (int i = 0; i < lowIntervals.Count; i++)
                {
                    var iv = lowIntervals[i];
                    if (s <= iv.end && e >= iv.start) score += 10;
                    else if (Math.Abs((s - iv.start).TotalDays) <= 4) score += 3;
                }
                if (score < bestScore)
                {
                    bestScore = score;
                    bestEnds.Clear();
                    bestEnds.Add(e);
                }
                else if (score == bestScore)
                {
                    bestEnds.Add(e);
                }
            }
            return bestEnds.Count > 0 ? bestEnds[rng.Next(bestEnds.Count)] : new DateTime(year, 6, 15);
        }

        private static MajorCityEntry PickMajorCity(int year, int slotIdx, HashSet<string> used, System.Random rng)
        {
            var candidates = _majorCities.Where(c =>
                !used.Contains(c.Id) &&
                (!c.IsEasterEgg || SuiteConfig.IncludeLasVegasEasterEgg.Value)).ToList();

            if (SuiteConfig.MajorSplitEuNonEu.Value)
            {
                string wantRegion = (slotIdx % 2 == 0) ? "EU" : "NON_EU";
                var regMatch = candidates.Where(c => string.Equals(c.Region, wantRegion, StringComparison.OrdinalIgnoreCase)).ToList();
                if (regMatch.Count > 0) candidates = regMatch;
            }

            var fresh = candidates.Where(c => !_history.MajorCityLastYear.TryGetValue(c.Id, out int ly) || (year - ly) >= 3).ToList();
            var pool = fresh.Count > 0 ? fresh : candidates;
            if (pool.Count == 0) return null;
            return pool[rng.Next(pool.Count)];
        }

        private static T1PoolEntry PickT1Tournament(string subTier, int year, HashSet<string> used, System.Random rng)
        {
            var candidates = _t1Pool.Where(p =>
                string.Equals(p.SubTier, subTier, StringComparison.OrdinalIgnoreCase) &&
                !used.Contains(p.Id)).ToList();
            if (candidates.Count == 0)
                candidates = _t1Pool.Where(p => !used.Contains(p.Id)).ToList();
            if (candidates.Count == 0) return null;

            var cooled = candidates.Where(p =>
                !_history.LastPickedYear.TryGetValue(p.Id, out int ly) ||
                (year - ly) >= Math.Max(1, p.CooldownYears)).ToList();
            var working = cooled.Count > 0 ? cooled : candidates;

            int totalWeight = working.Sum(p => Math.Max(1, p.Weight));
            int roll = rng.Next(totalWeight);
            int acc = 0;
            foreach (var p in working)
            {
                acc += Math.Max(1, p.Weight);
                if (roll < acc) return p;
            }
            return working[working.Count - 1];
        }

        private static PoolTournamentEntry PickPoolTournament(string tier, bool isLan, int year, HashSet<string> used, System.Random rng, bool allowReuseIfExhausted = false)
        {
            var tierCandidates = _pool.Where(p =>
                string.Equals(p.Tier, tier, StringComparison.OrdinalIgnoreCase) &&
                !used.Contains(p.Id)).ToList();
            if (tierCandidates.Count == 0 && allowReuseIfExhausted)
                tierCandidates = _pool.Where(p => string.Equals(p.Tier, tier, StringComparison.OrdinalIgnoreCase)).ToList();
            if (tierCandidates.Count == 0) return null;

            var lanMatch = tierCandidates.Where(p => p.IsLan == isLan).ToList();
            var working = lanMatch.Count > 0 ? lanMatch : tierCandidates;

            var cooled = working.Where(p =>
                !_history.LastPickedYear.TryGetValue(p.Id, out int ly) ||
                (year - ly) >= Math.Max(1, p.CooldownYears)).ToList();
            if (cooled.Count > 0) working = cooled;

            int totalWeight = working.Sum(p => Math.Max(1, p.Weight));
            int roll = rng.Next(totalWeight);
            int acc = 0;
            foreach (var p in working)
            {
                acc += Math.Max(1, p.Weight);
                if (roll < acc) return p;
            }
            return working[working.Count - 1];
        }

        private static void SaveHistory()
        {
            try
            {
                Directory.CreateDirectory(SuiteConfig.ModSuiteDir);
                WriteJsonAtomic(HistoryPath, JsonSerializer.Serialize(_history, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }
    }

    // =========================================================================
    // MODULE 3: AUTO IMAGE BACKGROUND TO TRANSPARENT ALPHA (Border Flood-Fill)
    // =========================================================================
    public static class AutoAlphaModule
    {
        private static ManualLogSource _log;
        private static readonly Dictionary<int, Sprite> _processedCache = new();
        private static readonly HashSet<int> _skippedCache = new();
        public static int ProcessedCount { get; private set; }
        public static int SkippedTransparentCount { get; private set; }

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _log = log;
            try
            {
                var setSprite = AccessTools.Method(typeof(ImageLoader), nameof(ImageLoader.SetSprite));
                if (setSprite != null)
                    harmony.Patch(setSprite, prefix: new HarmonyMethod(typeof(AutoAlphaModule), nameof(OnSetSpritePrefix)));

                var applySprite = AccessTools.Method(typeof(ImageLoader), nameof(ImageLoader.ApplySprite));
                if (applySprite != null)
                    harmony.Patch(applySprite, prefix: new HarmonyMethod(typeof(AutoAlphaModule), nameof(OnSetSpritePrefix)));

                _log.LogInfo("[AutoAlpha] Hooked ImageLoader.SetSprite / ApplySprite for automatic solid-background alpha keying.");
            }
            catch (Exception ex)
            {
                _log.LogWarning($"[AutoAlpha] Hook error: {ex.Message}");
            }
        }

        public static void ClearCache()
        {
            // Never Destroy() textures/sprites that may still be bound to active UI Image components!
            _processedCache.Clear();
            _skippedCache.Clear();
        }

        private static bool IsExcludedAutoAlphaType(ImageLoaderType t) =>
            t == ImageLoaderType.FLAG ||
            t == ImageLoaderType.MAP ||
            t == ImageLoaderType.NEWSLOGO ||
            t == ImageLoaderType.LAWSUIT ||
            t == ImageLoaderType.KEYEVENTS;

        private static bool IsPortraitAutoAlphaType(ImageLoaderType t) =>
            t == ImageLoaderType.PLAYER ||
            t == ImageLoaderType.STAFF;

        private static void OnSetSpritePrefix(ImageLoader __instance, ref Sprite sprite)
        {
            if (!SuiteConfig.EnableAutoAlpha.Value || sprite == null || __instance == null) return;
            try
            {
                // Pure integer enum comparison (zero ToString / IndexOf allocations!)
                if (IsExcludedAutoAlphaType(__instance._type) || IsExcludedAutoAlphaType(__instance._lastType))
                    return;

                bool isPortrait = IsPortraitAutoAlphaType(__instance._type) || IsPortraitAutoAlphaType(__instance._lastType);
                if (isPortrait && !SuiteConfig.AutoAlphaIncludePortraits.Value) return;

                var tex = sprite.texture;
                if (tex == null || tex.width < 8 || tex.height < 8 || tex.width > 2048 || tex.height > 2048) return;

                int texId = tex.GetInstanceID();
                if (_processedCache.TryGetValue(texId, out var cached) && cached != null)
                {
                    sprite = cached;
                    return;
                }
                if (_skippedCache.Contains(texId)) return;

                // Built-in vanilla AssetBundle textures (!tex.isReadable) ALREADY have proper alpha channels!
                // Only external / Workshop PNGs loaded via ImageConversion.LoadImage(..., false) are CPU-readable
                // and may contain solid white/black backgrounds. Skipping non-readable textures eliminates 100%
                // of GPU RenderTexture + ReadPixels pipeline stalls when opening Squad / Scouting / Inbox / Sponsors!
                if (!tex.isReadable)
                {
                    _skippedCache.Add(texId);
                    return;
                }

                bool needSquare = SuiteConfig.AutoAlphaPadToSquare.Value && !isPortrait &&
                                  Math.Abs(tex.width - tex.height) > Math.Max(tex.width, tex.height) * 0.12f;

                var converted = TryStripSolidBackgroundOrSquare(tex, sprite, needSquare);
                if (converted != null)
                {
                    _processedCache[texId] = converted;
                    // Also mark the newly generated texture ID in _skippedCache so ApplySprite does NOT run a second ReadPixels pass!
                    if (converted.texture != null)
                        _skippedCache.Add(converted.texture.GetInstanceID());
                    sprite = converted;
                    ProcessedCount++;
                }
                else
                {
                    _skippedCache.Add(texId);
                    SkippedTransparentCount++;
                }
            }
            catch { }
        }

        private static Sprite TryStripSolidBackgroundOrSquare(Texture2D src, Sprite origSprite, bool padToSquare)
        {
            Texture2D ownedCopy = null;
            int w = src.width;
            int h = src.height;
            Color32[] pixels = null;

            // Fast zero-GPU-stall path when texture is already CPU-readable (e.g. Workshop / custom PNGs)
            if (src.isReadable)
            {
                try { pixels = src.GetPixels32(); } catch { pixels = null; }
            }

            if (pixels == null)
            {
                // Skip giant non-readable atlases (>1024) to avoid multi-hundred-ms GPU ReadPixels pipeline stalls
                if (w > 1024 || h > 1024) return null;
                ownedCopy = MakeReadableCopy(src);
                if (ownedCopy == null) return null;
                w = ownedCopy.width;
                h = ownedCopy.height;
                pixels = ownedCopy.GetPixels32();
            }

            if (pixels == null || pixels.Length != w * h)
            {
                if (ownedCopy != null) UnityEngine.Object.Destroy(ownedCopy);
                return null;
            }

            // Inspect 4 corners
            Color32 c0 = pixels[0];
            Color32 c1 = pixels[w - 1];
            Color32 c2 = pixels[(h - 1) * w];
            Color32 c3 = pixels[h * w - 1];

            int minAlpha = Math.Min(Math.Min(c0.a, c1.a), Math.Min(c2.a, c3.a));
            bool hasOpaqueCorners = minAlpha >= 245;

            int tol = Math.Clamp(SuiteConfig.AutoAlphaColorTolerance.Value, 8, 90);
            int feather = Math.Clamp(SuiteConfig.AutoAlphaFeatherRange.Value, 0, 40);
            bool didKey = false;

            if (hasOpaqueCorners)
            {
                // Determine if corners share a solid background (white, black, or uniform solid color)
                var corners = new[] { c0, c1, c2, c3 };
                Color32 bg = c0;
                int matchingCorners = 0;
                for (int i = 0; i < 4; i++)
                    if (ColorDist(corners[i], bg) <= tol) matchingCorners++;

                if (matchingCorners >= 3)
                {
                    // Border BFS Flood-Fill: ONLY edge-connected pixels matching bg are keyed out!
                    var visited = new bool[w * h];
                    var queue = new Queue<int>(w * 2 + h * 2);

                    void TryEnqueue(int idx)
                    {
                        if (visited[idx]) return;
                        if (ColorDist(pixels[idx], bg) <= tol)
                        {
                            visited[idx] = true;
                            queue.Enqueue(idx);
                        }
                    }

                    for (int x = 0; x < w; x++) { TryEnqueue(x); TryEnqueue((h - 1) * w + x); }
                    for (int y = 0; y < h; y++) { TryEnqueue(y * w); TryEnqueue(y * w + (w - 1)); }

                    int keyedPixels = 0;
                    while (queue.Count > 0)
                    {
                        int idx = queue.Dequeue();
                        var p = pixels[idx];
                        p.a = 0;
                        pixels[idx] = p;
                        keyedPixels++;

                        int x = idx % w;
                        int y = idx / w;
                        if (x > 0) TryEnqueue(idx - 1);
                        if (x + 1 < w) TryEnqueue(idx + 1);
                        if (y > 0) TryEnqueue(idx - w);
                        if (y + 1 < h) TryEnqueue(idx + w);
                    }

                    // Soft anti-alias feathering for 1px neighbors bordering keyed area
                    if (keyedPixels > 0 && feather > 0)
                    {
                        for (int y = 1; y < h - 1; y++)
                        {
                            for (int x = 1; x < w - 1; x++)
                            {
                                int idx = y * w + x;
                                if (visited[idx]) continue;
                                if (visited[idx - 1] || visited[idx + 1] || visited[idx - w] || visited[idx + w])
                                {
                                    int d = ColorDist(pixels[idx], bg);
                                    if (d < tol + feather)
                                    {
                                        float ratio = Math.Clamp((d - tol) / (float)feather, 0f, 1f);
                                        var p = pixels[idx];
                                        p.a = (byte)(p.a * ratio);
                                        pixels[idx] = p;
                                    }
                                }
                            }
                        }
                    }

                    if (keyedPixels > (w * h) * 0.01)
                        didKey = true;
                }
            }

            if (!didKey && !padToSquare)
            {
                if (ownedCopy != null) UnityEngine.Object.Destroy(ownedCopy);
                return null;
            }

            Texture2D finalTex;
            if (padToSquare && w != h)
            {
                int side = Math.Max(w, h);
                int pad = (int)(side * 0.04f);
                int outSize = side + pad * 2;
                var sqPixels = new Color32[outSize * outSize]; // default all (0,0,0,0) transparent
                int ox = (outSize - w) / 2;
                int oy = (outSize - h) / 2;
                for (int y = 0; y < h; y++)
                {
                    int srcRow = y * w;
                    int dstRow = (y + oy) * outSize + ox;
                    for (int x = 0; x < w; x++)
                        sqPixels[dstRow + x] = pixels[srcRow + x];
                }
                if (ownedCopy != null) UnityEngine.Object.Destroy(ownedCopy);
                finalTex = new Texture2D(outSize, outSize, TextureFormat.RGBA32, false);
                finalTex.SetPixels32(sqPixels);
                finalTex.Apply(false, false);
            }
            else
            {
                finalTex = ownedCopy ?? new Texture2D(w, h, TextureFormat.RGBA32, false);
                finalTex.SetPixels32(pixels);
                finalTex.Apply(false, false);
            }

            finalTex.wrapMode = TextureWrapMode.Clamp;
            finalTex.filterMode = FilterMode.Bilinear;
            var newSprite = Sprite.Create(
                finalTex,
                new Rect(0, 0, finalTex.width, finalTex.height),
                new Vector2(0.5f, 0.5f),
                origSprite != null ? origSprite.pixelsPerUnit : 100f);
            newSprite.name = (origSprite?.name ?? "icon") + "_alpha";
            return newSprite;
        }

        private static Texture2D MakeReadableCopy(Texture2D src)
        {
            RenderTexture rt = null;
            RenderTexture prev = null;
            try
            {
                rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                prev = RenderTexture.active;
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                var copy = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
                copy.Apply(false, false);
                return copy;
            }
            catch { return null; }
            finally
            {
                if (rt != null)
                {
                    RenderTexture.active = prev;
                    RenderTexture.ReleaseTemporary(rt);
                }
            }
        }

        private static int ColorDist(Color32 a, Color32 b)
        {
            int dr = Math.Abs(a.r - b.r);
            int dg = Math.Abs(a.g - b.g);
            int db = Math.Abs(a.b - b.b);
            return Math.Max(dr, Math.Max(dg, db));
        }
    }

    // =========================================================================
    // MODULE 4: UNIFIED F9 CONTROL PANEL DRIVER (Native UGUI, Zero GUILayout)
    // =========================================================================
    public sealed class SuiteUiBehaviour : MonoBehaviour
    {
        public SuiteUiBehaviour(IntPtr ptr) : base(ptr) { }

        private SuiteUguiPanel _ui;
        private float _gpRetryTimer;
        private int _gpRetryCount;
        private float _overlayTickTimer;
        private float _deferredInitTimer = 0.25f;
        private int _framesSinceStart;

        private static bool IsAnyInputFieldFocused()
        {
            try
            {
                var es = EventSystem.current;
                if (es == null) return false;
                var sel = es.currentSelectedGameObject;
                if (sel == null) return false;
                var tmp = sel.GetComponent<TMP_InputField>();
                if (tmp != null && tmp.isFocused) return true;
                var legacy = sel.GetComponent<InputField>();
                if (legacy != null && legacy.isFocused) return true;
            }
            catch { }
            return false;
        }

        private static bool IsInMatchSimulation()
        {
            try
            {
                if (UnityEngine.Object.FindObjectOfType<SimulationMod>() != null)
                    return true;
                string sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ?? "";
                if (sc.IndexOf("Simulation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sc.IndexOf("Match", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            catch { }
            return false;
        }

        private int _cachedSceneHandle = -1;
        private bool _isMatchSceneCached;

        private bool IsInMatchSceneCached()
        {
            try
            {
                var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                if (sc.handle != _cachedSceneHandle)
                {
                    _cachedSceneHandle = sc.handle;
                    string name = sc.name ?? "";
                    if (name.IndexOf("Main", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Intro", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Menu", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _isMatchSceneCached = false;
                    }
                    else
                    {
                        _isMatchSceneCached =
                            name.IndexOf("Simulation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("Match", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            UnityEngine.Object.FindObjectOfType<SimulationMod>() != null;
                    }
                }
                return _isMatchSceneCached;
            }
            catch { return false; }
        }

        private void Update()
        {
            try
            {
                _framesSinceStart++;
                if (_framesSinceStart >= 3 && ClubAndTourneyPlugin.HasDeferredModules)
                {
                    // If career data is already loading or scene changed, flush synchronously immediately;
                    // otherwise stagger 1 deferred module every ~0.2s during Intro/MainMenu so the window opens fast.
                    bool urgent = false;
                    try
                    {
                        var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ?? "";
                        if (sc.IndexOf("Career", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            sc.IndexOf("Game", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            GlobalValues.DataTeam != null)
                            urgent = true;
                    }
                    catch { }

                    if (urgent)
                    {
                        ClubAndTourneyPlugin.FlushAllDeferredModules();
                    }
                    else
                    {
                        _deferredInitTimer -= Time.unscaledDeltaTime;
                        if (_deferredInitTimer <= 0f)
                        {
                            _deferredInitTimer = 0.20f;
                            ClubAndTourneyPlugin.PumpOneDeferredModule();
                        }
                    }
                }

                // Zero-cost fast-path during 3D live match simulation: skip all Career overlays, bio/flag sync & F9/GodPanel polling!
                if (IsInMatchSceneCached())
                    return;

                LoadingCreditsModule.Tick(Time.unscaledDeltaTime);
                if (_ui == null) _ui = new SuiteUguiPanel();

                // Auto-retry GodPanel connection at most 5 times after startup (avoid infinite polling when not installed)
                if (!GodPanelBridgeModule.IsGodPanelPresent && _gpRetryCount < 5)
                {
                    _gpRetryTimer += Time.unscaledDeltaTime;
                    if (_gpRetryTimer >= 1.5f)
                    {
                        _gpRetryTimer = 0f;
                        _gpRetryCount++;
                        GodPanelBridgeModule.TryConnect(quietIfMissing: true);
                    }
                }

                if (GodPanelBridgeModule.CheckKeyDownBypassingGodPanel(SuiteConfig.PanelHotkey.Value) &&
                    !IsAnyInputFieldFocused() &&
                    !IsInMatchSimulation())
                {
                    _ui.ToggleMainPanel();
                }
                _ui.TickReturnPillInputBypass();

                _overlayTickTimer += Time.unscaledDeltaTime;
                if (_overlayTickTimer >= 0.6f)
                {
                    float dt = _overlayTickTimer;
                    _overlayTickTimer = 0f;
                    _ui.TickOverlays();
                    CustomPlayersAndBioSyncModule.TickLiveSync();
                    RegionalFlagOverrideModule.Tick(dt);
                }
            }
            catch { }
        }
    }

    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInDependency(EM.Framework.FrameworkInfo.Guid)]
    [BepInDependency(SafeSuiteBridge.BridgeGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ZhAndVrsPlugin.PluginGuid)]
    [BepInDependency("ua.esm26.godpanel", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class ClubAndTourneyPlugin : BasePlugin
    {
        public const string PluginGuid = "com.esportsmanager.modkit.clubtourneysuite";
        public const string PluginName = "EM Club Bankrupt, Dynamic Tourney & AutoAlpha";
        public const string PluginVersion = "1.0.0";

        private Harmony _harmony;

        private static readonly Queue<(string Name, Action Run)> _deferredModules = new();
        internal static bool HasDeferredModules => _deferredModules.Count > 0;

        internal static void PumpOneDeferredModule()
        {
            if (_deferredModules.Count == 0) return;
            var step = _deferredModules.Dequeue();
            try { step.Run(); }
            catch (Exception ex) { LogInstance?.LogWarning($"[{PluginName}] Deferred init '{step.Name}' failed: {ex.Message}"); }
        }

        internal static void FlushAllDeferredModules()
        {
            while (_deferredModules.Count > 0)
                PumpOneDeferredModule();
        }

        private static ManualLogSource LogInstance;

        internal static void ReloadAllLocalModules()
        {
            FlushAllDeferredModules();
            GodPanelBridgeModule.ReloadDictionary();
            TrophyCustomizationModule.Reload();
            DynamicTournamentModule.ReloadConfigs();
            SponsorRealismModule.ReloadConfigs();
            SponsorRealismModule.ApplyToLiveDatabase();
            CustomPlayersAndBioSyncModule.EnsureCustomPlayersInjected();
            RegionalFlagOverrideModule.Reload();
        }

        public override void Load()
        {
            SuiteConfig.PanelHotkey = Config.Bind("UI", "ControlPanelHotkey", KeyCode.F9, "打开/关闭增强套件统一控制面板的快捷键");
            SuiteConfig.EnableDynamicTournaments = Config.Bind("DynamicTournaments", "Enabled", true, "启用每年换季 Major 20 城轮换 + T2-T4 权重/冷却随机替换");
            SuiteConfig.EnableT1Rotation = Config.Bind("DynamicTournaments", "EnableT1Rotation", true, "启用 T1 分档轻量轮换（3 席 Flagship + 7 席 T1_Tour）");
            SuiteConfig.T1FlagshipSlotCount = Config.Bind("DynamicTournaments", "T1FlagshipSlotCount", 3, "每年固定抽取的 T1 超级旗舰席位数 (0-5)");
            SuiteConfig.EnableTrophyCustomization = Config.Bind("TrophyRoom", "EnableCustomization", true, "启用荣誉室奖杯 CupId 映射、材质配色变体与外部 .obj 3D 奖杯替换");
            SuiteConfig.MajorSplitEuNonEu = Config.Bind("DynamicTournaments", "MajorSplitEuNonEu", true, "每年两届 Major 优先一欧一非欧");
            SuiteConfig.IncludeLasVegasEasterEgg = Config.Bind("DynamicTournaments", "IncludeLasVegasEasterEgg", true, "启用拉斯维加斯 Major 彩蛋城市");
            SuiteConfig.T2RatioWeight = Config.Bind("DynamicTournaments", "T2RatioWeight", 45, "T2-T4 赛历中 T2 级别占比权重 (5-90)");
            SuiteConfig.T3RatioWeight = Config.Bind("DynamicTournaments", "T3RatioWeight", 30, "T2-T4 赛历中 T3 级别占比权重 (5-90)");
            SuiteConfig.T4RatioWeight = Config.Bind("DynamicTournaments", "T4RatioWeight", 25, "T2-T4 赛历中 T4 级别占比权重 (5-90)");
            SuiteConfig.ExtraT3Count = Config.Bind("DynamicTournaments", "ExtraT3Count", 4, "每周期额外追加的 T3 赛事场次 (0-16，缓解前期无赛可打)");
            SuiteConfig.ExtraT4Count = Config.Bind("DynamicTournaments", "ExtraT4Count", 6, "每周期额外追加的 T4 赛事场次 (0-16，缓解前期无赛可打)");
            SuiteConfig.RelaxT3T4Overlap = Config.Bind("DynamicTournaments", "RelaxT3T4Overlap", true, "T3/T4 排期忽略与 T1/T2 撞车，仅按同级均匀分散避免过度扎堆");

            SuiteConfig.EnableAutoAlpha = Config.Bind("AutoAlpha", "Enabled", true, "自动将纯白/纯黑/纯色背景图片边缘洪泛替换为透明空通道");
            SuiteConfig.AutoAlphaIncludePortraits = Config.Bind("AutoAlpha", "IncludePortraits", false, "是否对选手/职员照片也尝试纯色去背");
            SuiteConfig.AutoAlphaPadToSquare = Config.Bind("AutoAlpha", "PadToSquare", true, "非正方形队徽/赛事图标自动居中补透明像素成 1:1 防止拉伸");
            SuiteConfig.AutoAlphaColorTolerance = Config.Bind("AutoAlpha", "ColorTolerance", 26, "背景色判定容差 (8-90)");
            SuiteConfig.AutoAlphaFeatherRange = Config.Bind("AutoAlpha", "FeatherRange", 18, "边缘抗锯齿柔边过渡范围 (0-40)");
            SuiteConfig.EnableSponsorRealism = Config.Bind("Sponsors", "EnableSponsorRealism", true, "将原版 400 家赞助商假名真实化为现实品牌名（保留原版真实图标）");
            SuiteConfig.EnableCustomSponsors = Config.Bind("Sponsors", "EnableCustomSponsors", true, "注入自定义新增真实赞助商（AI / 支付 / 加密 / 视频 / 快餐，按 S/A/B/C/D 评级）");
            SuiteConfig.EnableKitSponsorSlotPatch = Config.Bind("KitEditor", "EnableExtraSponsorSlots", true, "球衣编辑器/3D 球衣支持最多 9 个赞助位（已修复原生崩溃，勿在 Draft 构造期间改 SponsorList）。");
            SuiteConfig.AutoAlignKitCenterline = Config.Bind("KitEditor", "AutoAlignCenterline", true, "拖动球衣图案/赞助商时靠近中线自动吸附到 U=0.5");
            SuiteConfig.AutoAlignKitCenterlineThreshold = Config.Bind("KitEditor", "AutoAlignCenterlineThreshold", 0.035f, "中线吸附触发阈值（0.005-0.12）");
            SuiteConfig.KitEditorCenterlineHoldKey = Config.Bind("KitEditor", "CenterlineHoldKey", KeyCode.LeftShift, "按住该键在球衣编辑器中拖动图案/赞助商时强制保持中线 U=0.5（默认左 Shift）");
            SuiteConfig.EnableLogTimestamps = Config.Bind("Logging", "EnableLogTimestamps", true, "在 BepInEx 控制台与 LogOutput.log 每行日志前自动附加本地时间戳 [yyyy-MM-dd HH:mm:ss]");

            LogInstance = Log;
            _harmony = new Harmony(PluginGuid);
            LogTimestampModule.Initialize(_harmony);

            var gate = EM.Sdk.CompatibilityGate.Check(Log, PluginName);
            Log.LogInfo($"[{PluginName}] CompatibilityGate Passed={gate.Passed} Unity={gate.ReportedUnityVersion}");

            // Phase 0 (Immediate during Chainloader): lightweight & pre-menu modules only
            LoadingCreditsModule.Initialize(_harmony, Log);
            GodPanelBridgeModule.Initialize(_harmony, Log);
            BankruptTeamModule.Initialize(_harmony, Log);
            AutoAlphaModule.Initialize(_harmony, Log);

            // Phase 1 (Deferred & staggered during Intro/MainMenu; flushed immediately before Career starts)
            _deferredModules.Enqueue(("SponsorRealism.Core", () => SponsorRealismModule.InitializeCore(_harmony, Log)));
            _deferredModules.Enqueue(("CustomPlayers", () => CustomPlayersAndBioSyncModule.Initialize(_harmony, Log)));
            _deferredModules.Enqueue(("DynamicTournament", () => DynamicTournamentModule.Initialize(_harmony, Log)));
            _deferredModules.Enqueue(("RegionalFlags", () => RegionalFlagOverrideModule.Initialize(_harmony, Log)));
            _deferredModules.Enqueue(("SponsorRealism.UI", () => SponsorRealismModule.InitializeUi(_harmony, Log)));
            _deferredModules.Enqueue(("TrophyCustom", () => TrophyCustomizationModule.Initialize(_harmony, Log)));

            try
            {
                UnityEngine.SceneManagement.SceneManager.add_sceneLoaded(
                    (UnityEngine.Events.UnityAction<UnityEngine.SceneManagement.Scene, UnityEngine.SceneManagement.LoadSceneMode>)((scene, _) =>
                    {
                        string sn = scene.name ?? "";
                        if (sn.IndexOf("Intro", StringComparison.OrdinalIgnoreCase) < 0 &&
                            sn.IndexOf("Main", StringComparison.OrdinalIgnoreCase) < 0 &&
                            sn.IndexOf("Menu", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            FlushAllDeferredModules();
                        }
                    }));
            }
            catch { }

            ClassInjector.RegisterTypeInIl2Cpp<SuiteUiBehaviour>();
            AddComponent<SuiteUiBehaviour>();

            SafeSuiteBridge.RegisterBridgeHooks(
                ReloadAllLocalModules,
                () => new
                {
                    module = PluginName,
                    dynamicTournaments = SuiteConfig.EnableDynamicTournaments.Value,
                    t1Rotation = SuiteConfig.EnableT1Rotation.Value,
                    trophyCustom = SuiteConfig.EnableTrophyCustomization.Value,
                    sponsorRealism = SuiteConfig.EnableSponsorRealism.Value,
                    sponsorsRenamed = SponsorRealismModule.LastRenamedCount,
                    sponsorsInjected = SponsorRealismModule.LastInjectedCount,
                    godPanelIntegrated = GodPanelBridgeModule.IsGodPanelPresent,
                    autoAlpha = SuiteConfig.EnableAutoAlpha.Value,
                    alphaProcessed = AutoAlphaModule.ProcessedCount,
                    lastRolledSeason = DynamicTournamentModule.LastRolledYear
                });

            Log.LogInfo($"[{PluginName}] Ready. Press {SuiteConfig.PanelHotkey.Value} in-game to open the control panel.");
        }

        public override bool Unload()
        {
            _harmony?.UnpatchSelf();
            return base.Unload();
        }
    }

    /// <summary>
    /// Prepends local timestamp [yyyy-MM-dd HH:mm:ss] to every BepInEx console and LogOutput.log line.
    /// </summary>
    internal static class LogTimestampModule
    {
        public static void Initialize(Harmony harmony)
        {
            if (harmony == null || SuiteConfig.EnableLogTimestamps?.Value == false) return;
            try
            {
                var logArgsType = typeof(LogEventArgs);
                var toStr = AccessTools.Method(logArgsType, nameof(LogEventArgs.ToString), Type.EmptyTypes);
                var toStrLine = AccessTools.Method(logArgsType, nameof(LogEventArgs.ToStringLine), Type.EmptyTypes);
                var postfix = new HarmonyMethod(typeof(LogTimestampModule), nameof(OnLogFormatPostfix));
                if (toStr != null) harmony.Patch(toStr, postfix: postfix);
                if (toStrLine != null) harmony.Patch(toStrLine, postfix: postfix);
            }
            catch { }
        }

        private static void OnLogFormatPostfix(ref string __result)
        {
            if (string.IsNullOrEmpty(__result)) return;
            if (SuiteConfig.EnableLogTimestamps != null && !SuiteConfig.EnableLogTimestamps.Value) return;
            // Guard against double-prefixing when ToStringLine() calls ToString()
            if (__result.Length >= 21 && __result[0] == '[' && __result[5] == '-' && __result[8] == '-' && __result[11] == ' ' && __result[14] == ':' && __result[17] == ':' && __result[20] == ']')
                return;
            __result = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] " + __result;
        }
    }
}
