using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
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
        private static CareerSupplementState _state = new();
        private static DateTime _lastHistoryRecordDate = DateTime.MinValue;
        private static bool _dirty;

        public static void Initialize(ManualLogSource log)
        {
            _log = log;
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
            _lastHistoryRecordDate = DateTime.MinValue;
            EnsureLoaded();
        }

        private static string ResolveCareerStatePath()
        {
            try
            {
                string slot = SlotController.CurrentSlot;
                if (string.IsNullOrWhiteSpace(slot) || slot != Path.GetFileName(slot) || slot.EndsWith(".") ||
                    slot.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    return null;

                string root = Path.Combine(Application.persistentDataPath, "Save", slot);
                if (!Directory.Exists(root))
                    return null;

                var meta = SlotController.GetSlotMeta(slot);
                if (meta == null || meta.SlotId != slot || string.IsNullOrEmpty(meta.CloudId))
                    meta = SlotController.ReadSlotMeta(slot);
                if (meta == null || meta.SlotId != slot)
                    return null;

                string career = string.IsNullOrEmpty(meta.CloudId)
                    ? "local_" + meta.StartGameDate.Ticks
                    : meta.CloudId;
                if (career.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    return null;

                return Path.Combine(root, "HullRealizationSupplement", "vrs_state_" + career + ".json");
            }
            catch
            {
                return null;
            }
        }

        public static void EnsureLoaded()
        {
            string path = ResolveCareerStatePath();
            if (string.IsNullOrEmpty(path)) return;
            if (string.Equals(path, _loadedPath, StringComparison.OrdinalIgnoreCase)) return;

            _loadedPath = path;
            _lastHistoryRecordDate = DateTime.MinValue;
            _dirty = false;

            if (File.Exists(path))
            {
                try
                {
                    var loaded = JsonSerializer.Deserialize<CareerSupplementState>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        _state = loaded;
                        _state.ActiveMajorQuota ??= new MajorRegionQuota();
                        _state.CompletedMajors ??= new List<CompletedMajorSummary>();
                        _state.RegionHistory ??= new List<RegionAppearanceEntry>();
                        _state.DeclinedTournaments ??= new Dictionary<string, List<string>>(StringComparer.Ordinal);
                        _log?.LogInfo($"[HullRealization] Loaded career VRS state: Majors={_state.CompletedMajors.Count}, RegionHistory={_state.RegionHistory.Count}, Quota(EU={_state.ActiveMajorQuota.GetTotal(VrsRegion.Europe)}, AM={_state.ActiveMajorQuota.GetTotal(VrsRegion.Americas)}, AS={_state.ActiveMajorQuota.GetTotal(VrsRegion.Asia)})");
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _log?.LogWarning($"[HullRealization] Failed loading career VRS state ({path}), starting fresh: {ex.Message}");
                }
            }

            _state = new CareerSupplementState();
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
                _loadedPath = path;

                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                string temp = path + ".tmp";
                using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(fs, _state, new JsonSerializerOptions { WriteIndented = true });
                    fs.Flush(true);
                }

                if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
                else File.Move(temp, path);
                _dirty = false;
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[HullRealization] Failed saving career VRS state: {ex.Message}");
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
        public static void ObserveStandingsSnapshot(IReadOnlyList<DataTeam> teams, DateTime today)
        {
            if (teams == null || teams.Count == 0) return;
            EnsureLoaded();

            DateTime day = today.Date;
            if (day < new DateTime(1990, 1, 1)) return;

            bool periodicTick = _lastHistoryRecordDate == DateTime.MinValue || (day - _lastHistoryRecordDate).TotalDays >= 7.0 || day < _lastHistoryRecordDate;

            // Prune entries older than 4 months.
            long cutoffTicks = day.AddMonths(-4).Ticks;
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

                bool shouldWrite = periodicTick;
                if (!latestByTeam.TryGetValue(t.Id, out var prev))
                {
                    shouldWrite = true;
                }
                else
                {
                    if (prev.Region != region)
                        shouldWrite = true; // Always record an immediate region switch!
                    else if ((day - new DateTime(prev.DateTicks)).TotalDays < 7.0 && CountCoreOverlap(prev.LineupIds, starterIds) >= 3)
                        shouldWrite = false; // Deduplicate identical weekly entries
                }

                if (shouldWrite)
                {
                    // Update existing same-day entry or append
                    if (prev != null && prev.DateTicks == day.Ticks && prev.Region == region)
                    {
                        prev.LineupIds = starterIds;
                    }
                    else
                    {
                        _state.RegionHistory.Add(new RegionAppearanceEntry
                        {
                            DateTicks = day.Ticks,
                            TeamId = t.Id,
                            Region = region,
                            LineupIds = starterIds
                        });
                    }
                    addedAny = true;
                }
            }

            if (periodicTick)
                _lastHistoryRecordDate = day;

            if (addedAny)
            {
                _dirty = true;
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

            var hist = _state.RegionHistory;
            for (int i = 0; i < hist.Count; i++)
            {
                var entry = hist[i];
                if (entry == null || entry.Region == currentRegion) continue;
                if (entry.DateTicks <= windowStartTicks || entry.DateTicks > todayTicks) continue;
                if (CountCoreOverlap(entry.LineupIds, starterIds) >= 3)
                {
                    if (entry.DateTicks > latestConflictTicks)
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
