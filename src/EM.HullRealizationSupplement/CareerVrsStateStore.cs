using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using BepInEx.Logging;
using UnityEngine;

namespace EM.HullRealizationSupplement
{
    public sealed class MajorRegionQuota
    {
        // Stage 1 fixed quotas: 6 EU, 6 AM, 4 AS (16 total).
        public const int FixedStage1Europe = 6;
        public const int FixedStage1Americas = 6;
        public const int FixedStage1Asia = 4;

        public int Stage3Europe { get; set; } = 6;
        public int Stage3Americas { get; set; } = 2;
        public int Stage3Asia { get; set; } = 0;

        public int Stage2Europe { get; set; } = 6;
        public int Stage2Americas { get; set; } = 1;
        public int Stage2Asia { get; set; } = 1;

        public string SourceMajorName { get; set; } = "默认基准 (模拟2026科隆→新加坡配额)";

        public int GetStage1(VrsRegion r) => r switch
        {
            VrsRegion.Europe => FixedStage1Europe,
            VrsRegion.Americas => FixedStage1Americas,
            VrsRegion.Asia => FixedStage1Asia,
            _ => 0
        };

        public int GetStage2(VrsRegion r) => r switch
        {
            VrsRegion.Europe => Stage2Europe,
            VrsRegion.Americas => Stage2Americas,
            VrsRegion.Asia => Stage2Asia,
            _ => 0
        };

        public int GetStage3(VrsRegion r) => r switch
        {
            VrsRegion.Europe => Stage3Europe,
            VrsRegion.Americas => Stage3Americas,
            VrsRegion.Asia => Stage3Asia,
            _ => 0
        };

        public int GetTotal(VrsRegion r) => GetStage1(r) + GetStage2(r) + GetStage3(r);

        public MajorRegionQuota Clone() => new()
        {
            Stage3Europe = Stage3Europe,
            Stage3Americas = Stage3Americas,
            Stage3Asia = Stage3Asia,
            Stage2Europe = Stage2Europe,
            Stage2Americas = Stage2Americas,
            Stage2Asia = Stage2Asia,
            SourceMajorName = SourceMajorName
        };

        public static MajorRegionQuota CreateFromPreviousMajor(
            string majorName,
            int top8Eu, int top8Am, int top8As,
            int r9To16Eu, int r9To16Am, int r9To16As)
        {
            // Normalize to 8 Stage 3 + 8 Stage 2 slots (32 total with 16 Stage 1).
            NormalizeToSum(ref top8Eu, ref top8Am, ref top8As, 8);
            NormalizeToSum(ref r9To16Eu, ref r9To16Am, ref r9To16As, 8);

            return new MajorRegionQuota
            {
                Stage3Europe = top8Eu,
                Stage3Americas = top8Am,
                Stage3Asia = top8As,
                Stage2Europe = r9To16Eu,
                Stage2Americas = r9To16Am,
                Stage2Asia = r9To16As,
                SourceMajorName = string.IsNullOrWhiteSpace(majorName) ? "上届 Major" : majorName
            };
        }

        private static void NormalizeToSum(ref int eu, ref int am, ref int asia, int target)
        {
            eu = Math.Max(0, eu);
            am = Math.Max(0, am);
            asia = Math.Max(0, asia);
            int sum = eu + am + asia;
            while (sum < target)
            {
                // Award shortfall in Valve priority order (EU > AM > AS)
                eu++;
                sum++;
            }
            while (sum > target)
            {
                if (eu > 0) eu--;
                else if (am > 0) am--;
                else if (asia > 0) asia--;
                sum--;
            }
        }
    }

    public sealed class CompletedMajorSummary
    {
        public string TournamentId { get; set; }
        public string TournamentName { get; set; }
        public long EndDateTicks { get; set; }
        public MajorRegionQuota EarnedNextQuota { get; set; }
    }

    public sealed class RegionAppearanceEntry
    {
        public long DateTicks { get; set; }
        public string TeamId { get; set; }
        public VrsRegion Region { get; set; }
        public List<string> LineupIds { get; set; } = new();
    }

    public sealed class CareerSupplementState
    {
        public int SchemaVersion { get; set; } = 1;
        public MajorRegionQuota ActiveMajorQuota { get; set; } = new();
        public List<CompletedMajorSummary> CompletedMajors { get; set; } = new();
        public List<RegionAppearanceEntry> RegionHistory { get; set; } = new();
        public Dictionary<string, List<string>> DeclinedTournaments { get; set; } = new(StringComparer.Ordinal);
        public Dictionary<string, Dictionary<string, VrsRegion>> ActiveMajorStartRegions { get; set; } = new(StringComparer.Ordinal);
    }

    /// <summary>
    /// Career-slot isolated persistent store for:
    /// 1. Next-Major dynamic Stage 2 & Stage 3 regional quotas (persisted across seasons & restarts).
    /// 2. 3-calendar-month cross-region VRS cooldown history per 3-man core (Oct 2026 Major Supplemental Rulebook).
    /// 3. Valve TOR declined-invite memory (once a club declines a tournament, it cannot re-accept via cascade).
    /// </summary>
    public static class CareerVrsStateStore
    {
        private static ManualLogSource _log;
        private static string _loadedPath;
        private static string _cachedSlot;
        private static string _cachedResolvedPath;
        private static string _cachedPersistentDataPath;
        private static CareerSupplementState _state = new();
        private static DateTime _lastHistoryRecordDate = DateTime.MinValue;
        private static DateTime _lastObservedSnapshotDay = DateTime.MinValue;
        private static bool _dirty;
        private static Dictionary<string, List<RegionAppearanceEntry>> _historyByPlayerId;
        private static readonly JsonSerializerOptions CompactJsonOptions = new() { WriteIndented = false };
        private static readonly object WriteGate = new();
        private static readonly Dictionary<string, byte[]> PendingWrites = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> ActiveWriters = new(StringComparer.OrdinalIgnoreCase);

        private static void InvalidateHistoryIndex() => _historyByPlayerId = null;

        private static Dictionary<string, List<RegionAppearanceEntry>> GetOrBuildHistoryIndex()
        {
            if (_historyByPlayerId != null) return _historyByPlayerId;
            var idx = new Dictionary<string, List<RegionAppearanceEntry>>(StringComparer.Ordinal);
            var hist = _state?.RegionHistory;
            if (hist != null)
            {
                for (int i = 0; i < hist.Count; i++)
                {
                    var e = hist[i];
                    if (e?.LineupIds == null) continue;
                    for (int j = 0; j < e.LineupIds.Count; j++)
                    {
                        string pid = e.LineupIds[j];
                        if (string.IsNullOrEmpty(pid)) continue;
                        if (!idx.TryGetValue(pid, out var list))
                        {
                            list = new List<RegionAppearanceEntry>(8);
                            idx[pid] = list;
                        }
                        list.Add(e);
                    }
                }
            }
            _historyByPlayerId = idx;
            return idx;
        }

        public static void Initialize(ManualLogSource log)
        {
            _log = log;
            try { _cachedPersistentDataPath = Application.persistentDataPath; } catch { }
        }

        public static CareerSupplementState State
        {
            get
            {
                EnsureLoaded();
                return _state;
            }
        }

        public static MajorRegionQuota GetActiveMajorQuota()
        {
            EnsureLoaded();
            return _state.ActiveMajorQuota ?? (_state.ActiveMajorQuota = new MajorRegionQuota());
        }

        public static void ReloadForCurrentCareer()
        {
            _loadedPath = null;
            _cachedSlot = null;
            _cachedResolvedPath = null;
            _lastHistoryRecordDate = DateTime.MinValue;
            _lastObservedSnapshotDay = DateTime.MinValue;
            _dirty = false;
            _state = new CareerSupplementState();
            InvalidateHistoryIndex();
            EnsureLoaded();
        }

        private static string ResolveCareerStatePath()
        {
            try
            {
                string slot = SlotController.CurrentSlot;
                if (string.IsNullOrWhiteSpace(slot)) return null;

                // O(1) memory fast-path: zero Directory.Exists / GetSlotMeta / ReadSlotMeta syscalls when slot is unchanged!
                if (string.Equals(slot, _cachedSlot, StringComparison.Ordinal) && !string.IsNullOrEmpty(_cachedResolvedPath))
                    return _cachedResolvedPath;

                if (slot != Path.GetFileName(slot) || slot.EndsWith(".") || slot.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    return null;

                string baseDir = _cachedPersistentDataPath;
                if (string.IsNullOrEmpty(baseDir))
                {
                    baseDir = Application.persistentDataPath;
                    _cachedPersistentDataPath = baseDir;
                }

                string root = Path.Combine(baseDir, "Save", slot);
                if (!Directory.Exists(root))
                    return null;

                var meta = SlotController.GetSlotMeta(slot) ?? SlotController.ReadSlotMeta(slot);
                if (meta == null || meta.SlotId != slot)
                    return null;

                string career = string.IsNullOrEmpty(meta.CloudId)
                    ? "local_" + meta.StartGameDate.Ticks
                    : meta.CloudId;
                if (career.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    return null;

                string resolved = Path.Combine(root, "HullRealizationSupplement", "vrs_state_" + career + ".json");
                _cachedSlot = slot;
                _cachedResolvedPath = resolved;
                return resolved;
            }
            catch
            {
                return null;
            }
        }

        private static CareerSupplementState NormalizeLoadedState(CareerSupplementState loaded)
        {
            loaded.ActiveMajorQuota ??= new MajorRegionQuota();
            loaded.CompletedMajors ??= new List<CompletedMajorSummary>();
            loaded.RegionHistory ??= new List<RegionAppearanceEntry>();
            loaded.DeclinedTournaments = loaded.DeclinedTournaments != null
                ? new Dictionary<string, List<string>>(loaded.DeclinedTournaments, StringComparer.Ordinal)
                : new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var startMap = new Dictionary<string, Dictionary<string, VrsRegion>>(StringComparer.Ordinal);
            if (loaded.ActiveMajorStartRegions != null)
            {
                foreach (var kv in loaded.ActiveMajorStartRegions)
                {
                    if (!string.IsNullOrEmpty(kv.Key) && kv.Value != null)
                        startMap[kv.Key] = new Dictionary<string, VrsRegion>(kv.Value, StringComparer.Ordinal);
                }
            }
            loaded.ActiveMajorStartRegions = startMap;

            // Compact any legacy bloated RegionHistory (e.g. 7,800+ duplicate weekly rows) down to unique (Team, Region, Core) latest timestamps
            if (loaded.RegionHistory.Count > 0)
            {
                CompactRegionHistoryInPlace(loaded.RegionHistory);
            }
            return loaded;
        }

        private static void CompactRegionHistoryInPlace(List<RegionAppearanceEntry> history)
        {
            if (history == null || history.Count <= 1) return;
            long maxTicks = 0;
            for (int i = 0; i < history.Count; i++)
            {
                var e = history[i];
                if (e != null && e.DateTicks > maxTicks) maxTicks = e.DateTicks;
            }

            long cutoffTicks = maxTicks > 0 ? new DateTime(maxTicks).AddDays(-105).Ticks : 0;
            // Sort chronologically so consecutive identical (TeamId, Region, >=3 core overlap) collapse cleanly into the latest DateTicks
            history.RemoveAll(e => e == null || string.IsNullOrEmpty(e.TeamId) || e.LineupIds == null || e.LineupIds.Count < 3 || (cutoffTicks > 0 && e.DateTicks < cutoffTicks));
            history.Sort((a, b) => a.DateTicks.CompareTo(b.DateTicks));

            var compacted = new List<RegionAppearanceEntry>(Math.Min(history.Count, 600));
            var lastByTeam = new Dictionary<string, RegionAppearanceEntry>(StringComparer.Ordinal);
            for (int i = 0; i < history.Count; i++)
            {
                var cur = history[i];
                if (lastByTeam.TryGetValue(cur.TeamId, out var prev) &&
                    prev.Region == cur.Region &&
                    CountCoreOverlap(prev.LineupIds, cur.LineupIds) >= 4)
                {
                    prev.DateTicks = Math.Max(prev.DateTicks, cur.DateTicks);
                    prev.LineupIds = cur.LineupIds;
                }
                else
                {
                    compacted.Add(cur);
                    lastByTeam[cur.TeamId] = cur;
                }
            }

            if (compacted.Count < history.Count)
            {
                history.Clear();
                history.AddRange(compacted);
            }
        }

        public static void EnsureLoaded()
        {
            string path = ResolveCareerStatePath();
            if (string.IsNullOrEmpty(path)) return;
            if (string.Equals(path, _loadedPath, StringComparison.OrdinalIgnoreCase)) return;

            _loadedPath = path;
            _lastObservedSnapshotDay = DateTime.MinValue;
            _lastHistoryRecordDate = DateTime.MinValue;
            _dirty = false;
            InvalidateHistoryIndex();

            byte[] pending;
            lock (WriteGate)
                PendingWrites.TryGetValue(path, out pending);
            if (pending != null)
            {
                _state = NormalizeLoadedState(JsonSerializer.Deserialize<CareerSupplementState>(pending));
                _dirty = true;
                SaveIfDirty();
                return;
            }

            if (File.Exists(path))
            {
                try
                {
                    var loaded = JsonSerializer.Deserialize<CareerSupplementState>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        _state = NormalizeLoadedState(loaded);
                        _log?.LogInfo($"[HullRealization] Loaded career VRS state: Majors={_state.CompletedMajors.Count}, RegionHistory={_state.RegionHistory.Count}, Quota(EU={_state.ActiveMajorQuota.GetTotal(VrsRegion.Europe)}, AM={_state.ActiveMajorQuota.GetTotal(VrsRegion.Americas)}, AS={_state.ActiveMajorQuota.GetTotal(VrsRegion.Asia)})");
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _log?.LogWarning($"[HullRealization] Failed loading primary career VRS state ({path}), trying .bak: {ex.Message}");
                    try
                    {
                        string corruptPath = path + ".corrupt_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
                        File.Move(path, corruptPath);
                    }
                    catch { }
                }
            }

            string bakPath = path + ".bak";
            if (File.Exists(bakPath))
            {
                try
                {
                    var loadedBak = JsonSerializer.Deserialize<CareerSupplementState>(File.ReadAllText(bakPath));
                    if (loadedBak != null)
                    {
                        _state = NormalizeLoadedState(loadedBak);
                        _dirty = true;
                        SaveNow();
                        _log?.LogWarning($"[HullRealization] Recovered career VRS state from backup ({bakPath}).");
                        return;
                    }
                }
                catch (Exception bakEx)
                {
                    _log?.LogWarning($"[HullRealization] Backup career VRS state ({bakPath}) also unreadable: {bakEx.Message}");
                }
            }

            _state = new CareerSupplementState();
        }

        public static void SetMajorStartRegions(string tournamentId, Dictionary<string, VrsRegion> regions)
        {
            if (string.IsNullOrEmpty(tournamentId) || regions == null) return;
            EnsureLoaded();
            _state.ActiveMajorStartRegions[tournamentId] = new Dictionary<string, VrsRegion>(regions, StringComparer.Ordinal);
            _dirty = true;
            SaveNow();
        }

        public static bool TryGetMajorStartRegions(string tournamentId, out Dictionary<string, VrsRegion> regions)
        {
            regions = null;
            if (string.IsNullOrEmpty(tournamentId)) return false;
            EnsureLoaded();
            return _state.ActiveMajorStartRegions != null && _state.ActiveMajorStartRegions.TryGetValue(tournamentId, out regions) && regions != null;
        }

        public static void RemoveMajorStartRegions(string tournamentId)
        {
            if (string.IsNullOrEmpty(tournamentId)) return;
            EnsureLoaded();
            if (_state.ActiveMajorStartRegions != null && _state.ActiveMajorStartRegions.Remove(tournamentId))
                _dirty = true;
        }

        public static void ReconcileWithLiveWorld(DateTime today)
        {
            try
            {
                EnsureLoaded();
                bool changed = false;

                // 1. Prune CompletedMajors recorded during an unsaved session if the Major is still unfinished in the loaded save.
                if (_state.CompletedMajors != null && _state.CompletedMajors.Count > 0)
                {
                    int removedMajors = _state.CompletedMajors.RemoveAll(m =>
                    {
                        if (m == null) return true;
                        if (!string.IsNullOrEmpty(m.TournamentId))
                        {
                            var live = DataTournaments.Get(m.TournamentId);
                            if (live != null && live.State != TournamentState.Finished)
                                return true;
                        }
                        if (today.Year >= 2000 && m.EndDateTicks > today.Date.AddDays(1).Ticks)
                            return true;
                        return false;
                    });
                    if (removedMajors > 0)
                    {
                        var lastCompleted = _state.CompletedMajors.Count > 0
                            ? _state.CompletedMajors[_state.CompletedMajors.Count - 1]?.EarnedNextQuota
                            : null;
                        _state.ActiveMajorQuota = lastCompleted != null ? lastCompleted.Clone() : new MajorRegionQuota();
                        changed = true;
                    }
                }

                // 2. Prune DeclinedTournaments if a save was reloaded from before the withdrawal (team is still in Participants) or finished.
                if (_state.DeclinedTournaments != null && _state.DeclinedTournaments.Count > 0)
                {
                    var staleKeys = new List<string>();
                    foreach (var kv in _state.DeclinedTournaments)
                    {
                        var tour = DataTournaments.Get(kv.Key);
                        if (tour == null || tour.State == TournamentState.Finished || kv.Value == null)
                        {
                            staleKeys.Add(kv.Key);
                            continue;
                        }
                        if (tour.Participants != null)
                        {
                            int r = kv.Value.RemoveAll(teamId => string.IsNullOrEmpty(teamId) || tour.Participants.ContainsKey(teamId));
                            if (r > 0) changed = true;
                        }
                        if (kv.Value.Count == 0)
                            staleKeys.Add(kv.Key);
                    }
                    for (int i = 0; i < staleKeys.Count; i++)
                    {
                        _state.DeclinedTournaments.Remove(staleKeys[i]);
                        changed = true;
                    }
                }

                // 3. Prune ActiveMajorStartRegions for already finished or vanished Majors.
                if (_state.ActiveMajorStartRegions != null && _state.ActiveMajorStartRegions.Count > 0)
                {
                    var doneIds = new List<string>();
                    foreach (var kv in _state.ActiveMajorStartRegions)
                    {
                        var tour = DataTournaments.Get(kv.Key);
                        if (tour == null || tour.State == TournamentState.Finished)
                            doneIds.Add(kv.Key);
                    }
                    for (int i = 0; i < doneIds.Count; i++)
                    {
                        _state.ActiveMajorStartRegions.Remove(doneIds[i]);
                        changed = true;
                    }
                }

                if (changed)
                {
                    _dirty = true;
                    SaveNow();
                }
            }
            catch { }
        }

        public static void SaveIfDirty()
        {
            if (!_dirty) return;
            SaveNow();
        }

        public static void SaveNow()
        {
            try
            {
                string path = ResolveCareerStatePath();
                if (string.IsNullOrEmpty(path)) return;
                if (!string.Equals(path, _loadedPath, StringComparison.OrdinalIgnoreCase))
                    return;

                // Serialize compact UTF-8 bytes in memory (fast, reused JsonSerializerOptions cache)
                // and flush to disk asynchronously off the Unity main thread!
                byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(_state, CompactJsonOptions);
                lock (WriteGate)
                {
                    PendingWrites[path] = bytes;
                    if (ActiveWriters.Add(path))
                        Task.Run(() => FlushPendingWritesWorker(path));
                }
                // The queue owns the serialized revision until publication succeeds.
                _dirty = false;
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[HullRealization] Failed saving career VRS state: {ex.Message}");
            }
        }

        private static async Task FlushPendingWritesWorker(string path)
        {
            int failures = 0;
            while (true)
            {
                byte[] bytes;
                lock (WriteGate)
                    bytes = PendingWrites[path];

                try
                {
                    string dir = Path.GetDirectoryName(path);
                    Directory.CreateDirectory(dir);
                    string temp = path + ".tmp";
                    using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        fs.Write(bytes, 0, bytes.Length);
                        fs.Flush(true);
                    }
                    if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
                    else File.Move(temp, path);

                    lock (WriteGate)
                    {
                        failures = 0;
                        if (!ReferenceEquals(PendingWrites[path], bytes)) continue;
                        PendingWrites.Remove(path);
                        ActiveWriters.Remove(path);
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _log?.LogWarning($"[HullRealization] Async save career VRS state error: {ex.Message}");
                    lock (WriteGate)
                    {
                        if (!ReferenceEquals(PendingWrites[path], bytes))
                        {
                            failures = 0;
                            continue;
                        }
                        if (++failures >= 4)
                        {
                            // Retain the failed revision for reload and the next save attempt.
                            ActiveWriters.Remove(path);
                            return;
                        }
                    }
                    await Task.Delay(250 * failures).ConfigureAwait(false);
                }
            }
        }

        /// <summary>
        /// Records a completed Major's regional Stage 3 (Top 8) and Stage 2 (9-16) performance
        /// to dynamically compute the next Major's 32-team regional allocation.
        /// </summary>
        public static void RecordCompletedMajor(
            string tournamentId,
            string tournamentName,
            DateTime endDate,
            int top8Eu, int top8Am, int top8As,
            int r9To16Eu, int r9To16Am, int r9To16As)
        {
            EnsureLoaded();
            if (!string.IsNullOrEmpty(tournamentId))
            {
                for (int i = 0; i < _state.CompletedMajors.Count; i++)
                {
                    if (string.Equals(_state.CompletedMajors[i].TournamentId, tournamentId, StringComparison.Ordinal))
                        return; // Already recorded this Major
                }
            }

            var nextQuota = MajorRegionQuota.CreateFromPreviousMajor(
                tournamentName, top8Eu, top8Am, top8As, r9To16Eu, r9To16Am, r9To16As);

            _state.ActiveMajorQuota = nextQuota;
            _state.CompletedMajors.Add(new CompletedMajorSummary
            {
                TournamentId = tournamentId ?? Guid.NewGuid().ToString("N"),
                TournamentName = tournamentName ?? "Major",
                EndDateTicks = endDate.Date.Ticks,
                EarnedNextQuota = nextQuota.Clone()
            });

            _dirty = true;
            SaveNow();

            _log?.LogInfo(
                $"[HullRealization] Major [{tournamentName}] finished -> Next Major 32-Slot Quotas: " +
                $"EU={nextQuota.GetTotal(VrsRegion.Europe)} (S1:6 S2:{nextQuota.Stage2Europe} S3:{nextQuota.Stage3Europe}), " +
                $"AM={nextQuota.GetTotal(VrsRegion.Americas)} (S1:6 S2:{nextQuota.Stage2Americas} S3:{nextQuota.Stage3Americas}), " +
                $"AS={nextQuota.GetTotal(VrsRegion.Asia)} (S1:4 S2:{nextQuota.Stage2Asia} S3:{nextQuota.Stage3Asia}).");
        }

        /// <summary>
        /// Snapshots all active teams' current 5-starter VRS regional appearances (throttled to once every 7 in-game days
        /// or whenever a team's region changes!) to enforce the Oct 2026 3-calendar-month cross-region cooldown.
        /// </summary>
        public static void ObserveStandingsSnapshot(Il2CppSystem.Collections.Generic.IReadOnlyList<DataTeam> source, DateTime today)
        {
            if (source == null) return;
            EnsureLoaded();

            DateTime day = today.Date;
            if (day < new DateTime(1990, 1, 1)) return;

            // Throttle full 475-team lineup scan to at most once per in-game day (RecomputeAll fires after every match!)
            if (_lastObservedSnapshotDay == day) return;
            var teams = Il2CppListHelper.ToManaged(source);
            if (teams.Count == 0) return;

            bool periodicTick = _lastHistoryRecordDate == DateTime.MinValue || (day - _lastHistoryRecordDate).TotalDays >= 7.0 || day < _lastHistoryRecordDate;

            // Prune entries older than 105 days (strictly covers Valve's 3-calendar-month window with zero unbounded growth).
            long cutoffTicks = day.AddDays(-105).Ticks;
            int removed = _state.RegionHistory.RemoveAll(e => e == null || e.DateTicks < cutoffTicks || e.DateTicks > day.AddDays(1).Ticks);
            if (removed > 0) _dirty = true;

            // Index latest recorded region per team for fast change detection
            var latestByTeam = new Dictionary<string, RegionAppearanceEntry>(StringComparer.Ordinal);
            for (int i = 0; i < _state.RegionHistory.Count; i++)
            {
                var e = _state.RegionHistory[i];
                if (e == null || string.IsNullOrEmpty(e.TeamId)) continue;
                if (!latestByTeam.TryGetValue(e.TeamId, out var cur) || e.DateTicks >= cur.DateTicks)
                    latestByTeam[e.TeamId] = e;
            }

            bool addedAny = false;
            for (int i = 0; i < teams.Count; i++)
            {
                var t = teams[i];
                if (t == null || t.IsDisbanded || string.IsNullOrEmpty(t.Id)) continue;
                if (t.ERS <= 0) continue;

                var countries = VrsRegionClassifier.ExtractStarterCountries(t, out var starterIds);
                if (starterIds.Count < 3) continue; // Not a valid core

                VrsRegion region = VrsRegionClassifier.ClassifyCountries(countries, t.Country).Region;

                if (!latestByTeam.TryGetValue(t.Id, out var prev) || prev.Region != region || CountCoreOverlap(prev.LineupIds, starterIds) < 4)
                {
                    // New team, region switch, or major roster overhaul -> append distinct history record
                    var created = new RegionAppearanceEntry
                    {
                        DateTicks = day.Ticks,
                        TeamId = t.Id,
                        Region = region,
                        LineupIds = starterIds
                    };
                    _state.RegionHistory.Add(created);
                    latestByTeam[t.Id] = created;
                    addedAny = true;
                }
                else if (periodicTick && prev.DateTicks != day.Ticks)
                {
                    // Same region & same core: update latest appearance timestamp in-place instead of duplicating 460 rows every week!
                    prev.DateTicks = day.Ticks;
                    prev.LineupIds = starterIds;
                    addedAny = true;
                }
            }

            _lastObservedSnapshotDay = day;
            if (periodicTick)
                _lastHistoryRecordDate = day;

            if (addedAny)
                _dirty = true;

            if (_dirty)
            {
                InvalidateHistoryIndex();
                SaveIfDirty();
            }
        }

        /// <summary>
        /// Checks Oct 2026 Valve Major Supplemental Rulebook 3-calendar-month cross-region cooldown:
        /// Returns false if a core lineup (>= 3 shared starters) appeared on a DIFFERENT VRS regional list
        /// within the preceding 3 calendar months (strictly after today.AddMonths(-3)).
        /// </summary>
        public static bool IsCoreEligibleForMajorRegion(
            IReadOnlyList<string> starterIds,
            VrsRegion currentRegion,
            DateTime today,
            out VrsRegion? conflictingRegion,
            out DateTime? cooldownExpiresOn)
        {
            conflictingRegion = null;
            cooldownExpiresOn = null;

            if (starterIds == null || starterIds.Count < 3)
                return true;

            EnsureLoaded();
            DateTime day = today.Date;
            DateTime windowStart = day.AddMonths(-3);
            long windowStartTicks = windowStart.Ticks;
            long todayTicks = day.Ticks;

            long latestConflictTicks = 0;
            VrsRegion latestConflictRegion = currentRegion;

            var byPlayer = GetOrBuildHistoryIndex();
            var checkedEntries = new HashSet<RegionAppearanceEntry>();
            for (int s = 0; s < starterIds.Count; s++)
            {
                string pid = starterIds[s];
                if (string.IsNullOrEmpty(pid) || !byPlayer.TryGetValue(pid, out var entries)) continue;
                for (int i = 0; i < entries.Count; i++)
                {
                    var entry = entries[i];
                    if (entry == null || entry.Region == currentRegion) continue;
                    if (entry.DateTicks <= windowStartTicks || entry.DateTicks > todayTicks) continue;
                    if (!checkedEntries.Add(entry)) continue;
                    if (CountCoreOverlap(entry.LineupIds, starterIds) >= 3 && entry.DateTicks > latestConflictTicks)
                    {
                        latestConflictTicks = entry.DateTicks;
                        latestConflictRegion = entry.Region;
                    }
                }
            }

            if (latestConflictTicks > 0)
            {
                conflictingRegion = latestConflictRegion;
                cooldownExpiresOn = new DateTime(latestConflictTicks).AddMonths(3);
                return false;
            }

            return true;
        }

        public static void RecordTournamentDecline(string tournamentId, string teamId)
        {
            if (string.IsNullOrEmpty(tournamentId) || string.IsNullOrEmpty(teamId)) return;
            EnsureLoaded();
            if (!_state.DeclinedTournaments.TryGetValue(tournamentId, out var list))
            {
                list = new List<string>();
                _state.DeclinedTournaments[tournamentId] = list;
            }
            if (!list.Contains(teamId))
            {
                list.Add(teamId);
                _dirty = true;
                SaveNow();
            }
        }

        public static bool HasDeclinedTournament(string tournamentId, string teamId)
        {
            if (string.IsNullOrEmpty(tournamentId) || string.IsNullOrEmpty(teamId)) return false;
            EnsureLoaded();
            return _state.DeclinedTournaments.TryGetValue(tournamentId, out var list) && list != null && list.Contains(teamId);
        }

        public static int CountCoreOverlap(IReadOnlyList<string> a, IReadOnlyList<string> b)
        {
            if (a == null || b == null || a.Count == 0 || b.Count == 0) return 0;
            int shared = 0;
            for (int i = 0; i < a.Count; i++)
            {
                string id = a[i];
                if (string.IsNullOrEmpty(id)) continue;
                for (int j = 0; j < b.Count; j++)
                {
                    if (string.Equals(id, b[j], StringComparison.Ordinal))
                    {
                        shared++;
                        break;
                    }
                }
            }
            return shared;
        }
    }
}
