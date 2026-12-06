using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using UnityEngine;

namespace EM.MatchCenterAndLife
{
    public enum PreMatchStanceKind
    {
        None = 0,
        TrashTalk = 1,
        Humble = 2,
        Meme = 3
    }

    public readonly struct CareerIdentity : IEquatable<CareerIdentity>
    {
        public readonly string Slot;
        public readonly string CareerId;
        public readonly string TeamId;

        public CareerIdentity(string slot, string careerId, string teamId)
        {
            Slot = slot ?? "";
            CareerId = careerId ?? "";
            TeamId = teamId ?? "";
        }

        public bool IsValid => !string.IsNullOrEmpty(Slot) || !string.IsNullOrEmpty(TeamId);
        public bool HasStableCareerId => !string.IsNullOrEmpty(Slot) && !string.IsNullOrEmpty(CareerId);

        public bool Equals(CareerIdentity other) =>
            string.Equals(Slot, other.Slot, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(CareerId, other.CareerId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(TeamId, other.TeamId, StringComparison.OrdinalIgnoreCase);

        public override bool Equals(object obj) => obj is CareerIdentity other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(
            StringComparer.OrdinalIgnoreCase.GetHashCode(Slot),
            StringComparer.OrdinalIgnoreCase.GetHashCode(CareerId),
            StringComparer.OrdinalIgnoreCase.GetHashCode(TeamId));

        public override string ToString() => $"{Slot}/{CareerId}/{TeamId}";
    }

    public sealed class PlayerStreamRecord
    {
        public string LastStreamDate { get; set; } = "";
        public int ConsecutiveDays { get; set; }
        public int HoursLast7Days { get; set; }
        public Dictionary<string, int> DailyStreamHours { get; set; } = new(StringComparer.Ordinal);
        public int TotalSessions { get; set; }
        public int TotalGiftIncome { get; set; }
        public int CasesOpened { get; set; }
        public int GoldDrops { get; set; }
    }

    public sealed class PendingStanceRecord
    {
        public string MatchId { get; set; } = "";
        public string OpponentName { get; set; } = "";
        public string TournamentName { get; set; } = "";
        public PreMatchStanceKind Kind { get; set; }
        public string DeclaredDate { get; set; } = "";
    }

    public sealed class ReplacementOfferRecord
    {
        public string TournamentId { get; set; } = "";
        public string TournamentName { get; set; } = "";
        public string TierLabel { get; set; } = "";
        public string WithdrawnTeamName { get; set; } = "";
        public string Reason { get; set; } = "";
        public string ExpiresDate { get; set; } = "";
        public bool IsLan { get; set; }
    }

    public sealed class ClosedQualifierRecord
    {
        public string TournamentId { get; set; } = "";
        public string TournamentName { get; set; } = "";
        public string TierLabel { get; set; } = "";
        public string CreatedDate { get; set; } = "";
        public List<string> TeamIds { get; set; } = new();
        public string Semi1MatchId { get; set; } = "";
        public string Semi2MatchId { get; set; } = "";
        public string FinalMatchId { get; set; } = "";
        public string WinnerTeamId { get; set; } = "";
        public bool Completed { get; set; }
    }

    public sealed class LifeLogEntry
    {
        public string Date { get; set; } = "";
        public string Category { get; set; } = "";
        public string Summary { get; set; } = "";
    }

    public sealed class BoardMeetingRecord
    {
        public string Date { get; set; } = "";
        public string Agenda { get; set; } = "";
        public string Headline { get; set; } = "";
        public string Minutes { get; set; } = "";
        public string DeltaSummary { get; set; } = "";
        public bool IsAi { get; set; }
    }

    public sealed class PressConferenceRecord
    {
        public string Date { get; set; } = "";
        public string MatchId { get; set; } = "";
        public string Phase { get; set; } = ""; // PreMatch / PostMatch
        public string Outlet { get; set; } = "";
        public string Headline { get; set; } = "";
        public string Summary { get; set; } = "";
        public string DeltaSummary { get; set; } = "";
        public bool IsAi { get; set; }
    }

    public sealed class BannedReporterRecord
    {
        public string ReporterName { get; set; } = "";
        public string Outlet { get; set; } = "";
        public string BannedDate { get; set; } = "";
        public string Reason { get; set; } = "";
        public int RemainingPresses { get; set; } = 6;
    }

    public sealed class SocialFeedComment
    {
        public string Author { get; set; } = "";
        public string Badge { get; set; } = "";
        public string Text { get; set; } = "";
        public int Likes { get; set; }
        public string Sentiment { get; set; } = "neu"; // pos / neg / neu
    }

    public sealed class SocialFeedPost
    {
        public string Id { get; set; } = "";
        public string Date { get; set; } = "";
        public string Category { get; set; } = "news"; // news / forum / player / club
        public string AuthorName { get; set; } = "";
        public string Handle { get; set; } = "";
        public string Badge { get; set; } = "";
        public string Hashtag { get; set; } = "";
        public string Headline { get; set; } = "";
        public string Body { get; set; } = "";
        public int Likes { get; set; }
        public int Reposts { get; set; }
        public string Verdict { get; set; } = "mixed";
        public string DeltaSummary { get; set; } = "";
        public bool IsAi { get; set; }
        public bool SentToInbox { get; set; }
        public List<SocialFeedComment> Comments { get; set; } = new();
    }

    public sealed class LifeSaveState
    {
        public Dictionary<string, PlayerStreamRecord> Players { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public string LastCharityDate { get; set; } = "";
        public string LastShowmatchDate { get; set; } = "";
        public string LastOneVOneDate { get; set; } = "";
        public string LastDocumentaryDate { get; set; } = "";
        public PendingStanceRecord PendingStance { get; set; }
        public List<LifeLogEntry> Logs { get; set; } = new();
        public int TotalStreamRevenue { get; set; }
        public int TotalShowmatchRevenue { get; set; }
        public int TotalCasesOpened { get; set; }
        public int TotalGoldDrops { get; set; }

        // Club Board & Press Conference state
        public int BoardTrust { get; set; } = 68;
        public string ActiveBoardDirective { get; set; } = "稳固 VRS 排名并保持俱乐部商业曝光与运营预算健康";
        public string LastBoardMeetingDate { get; set; } = "";
        public List<BoardMeetingRecord> BoardHistory { get; set; } = new();
        public HashSet<string> CompletedPrePressMatchIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> CompletedPostPressMatchIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> AnsweredPressQuestionKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public List<PressConferenceRecord> PressHistory { get; set; } = new();
        public List<BannedReporterRecord> BannedReporters { get; set; } = new();
        public string MediaClimate { get; set; } = "normal"; // normal | cautious | hostile
        public int MediaClimateRemainingPresses { get; set; } = 0;
        public string LastDecayedPressMatchKey { get; set; } = "";
        public List<SocialFeedPost> SocialPosts { get; set; } = new();

        // Daily automatic AI call budget tracking (real-world date string yyyy-MM-dd)
        public string AiAutoCallRealDate { get; set; } = "";
        public int AiAutoCallsToday { get; set; }

        // Crash-safe backup of user MainSquad & IGL state during temporary ladder stream matches (bound to originating team)
        public string PendingRestoreMainSquadTeamId { get; set; } = "";
        public List<string> PendingRestoreMainSquadIds { get; set; } = new();
        public List<string> PendingRestoreIglPlayerIds { get; set; } = new();
        public string PendingRevertTempIglPlayerId { get; set; } = "";

        // Dense calendar, qualifiers, and withdrawal persistence
        public HashSet<string> ProcessedWithdrawalTourneyIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> ProcessedQualifierTourneyIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> UserWithdrawnTourneyIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public List<ReplacementOfferRecord> PendingReplacementOffers { get; set; } = new();
        public List<ClosedQualifierRecord> ActiveClosedQualifiers { get; set; } = new();
    }

    /// <summary>
    /// Per-career JSON state persistence stored inside Save/&lt;slot&gt;/HullMatchCenterLife/
    /// (co-located with SlotData.mpack so F7/F8 SlotSnapshotStore snapshots and rolls back atomically).
    /// Uses temp-file + Flush(true) + File.Replace(.bak) atomic writes with .bak fallback recovery.
    /// </summary>
    public static class LifeStateStore
    {
        private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };
        private static string _loadedPath = "";
        private static CareerIdentity _loadedIdentity;
        private static string _cachedSlotName = "";
        private static string _cachedCareerIdForSlot = "";
        private static string _cachedPersistentDataPath = "";
        private static LifeSaveState _state = new();
        private static readonly object WriteGate = new();
        private static byte[] _pendingWriteBytes;
        private static string _pendingWritePath;
        private static bool _writerRunning;

        public static event Action OnCareerContextChanged;

        private static string LegacyStoreDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "AppData", "LocalLow", "NeuronaGames", "EsportsManager", "HullMatchCenterLife");

        public static CareerIdentity GetCurrentCareerIdentity()
        {
            string slot = "";
            string career = "";
            string teamId = "";

            try
            {
                string rawSlot = SlotController.CurrentSlot;
                if (IsValidSlotName(rawSlot))
                    slot = rawSlot.Trim();
            }
            catch { }

            if (!string.IsNullOrEmpty(slot))
            {
                if (string.Equals(slot, _cachedSlotName, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(_cachedCareerIdForSlot))
                {
                    career = _cachedCareerIdForSlot;
                }
                else
                {
                    try
                    {
                        var meta = SlotController.GetSlotMeta(slot) ?? SlotController.ReadSlotMeta(slot);
                        if (meta != null && meta.SlotId == slot)
                        {
                            string rawCareer = string.IsNullOrEmpty(meta.CloudId)
                                ? "local_" + meta.StartGameDate.Ticks
                                : meta.CloudId;
                            if (rawCareer.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
                            {
                                career = rawCareer;
                                _cachedSlotName = slot;
                                _cachedCareerIdForSlot = rawCareer;
                            }
                        }
                    }
                    catch { }
                }
            }

            try
            {
                string tid = GlobalValues.TeamId;
                if (!string.IsNullOrWhiteSpace(tid))
                    teamId = tid.Trim();
            }
            catch { }

            return new CareerIdentity(slot, career, teamId);
        }

        public static string GetCurrentSlotKey()
        {
            var id = GetCurrentCareerIdentity();
            if (!string.IsNullOrEmpty(id.Slot)) return id.Slot;
            if (!string.IsNullOrEmpty(id.TeamId)) return "team_" + id.TeamId;
            return "default";
        }

        public static DateTime GetGameDate()
        {
            try
            {
                var d = GlobalValues.CurrentDate;
                if (d.Year >= 2000) return new DateTime(d.Year, d.Month, d.Day);
            }
            catch { }
            return new DateTime(2026, 1, 1);
        }

        public static LifeSaveState Current
        {
            get
            {
                EnsureLoadedForCurrentCareer();
                return _state;
            }
        }

        public static void EnsureLoadedForCurrentCareer()
        {
            var identity = GetCurrentCareerIdentity();
            // O(1) memory fast-path: skip ResolveStatePath / Directory.Exists when identity is unchanged!
            if (!string.IsNullOrEmpty(_loadedPath) && identity.Equals(_loadedIdentity))
                return;

            string path = ResolveStatePath(identity);
            if (!string.Equals(path, _loadedPath, StringComparison.OrdinalIgnoreCase) || !identity.Equals(_loadedIdentity))
            {
                bool hadLoaded = !string.IsNullOrEmpty(_loadedPath);
                LoadForPath(path, identity);
                if (hadLoaded)
                {
                    try { OnCareerContextChanged?.Invoke(); } catch { }
                }
            }
        }

        public static void ResetLoadedContext()
        {
            _loadedPath = "";
            _loadedIdentity = default;
            _cachedSlotName = "";
            _cachedCareerIdForSlot = "";
            _state = new LifeSaveState();
            EnsureCollections(_state);
        }

        public static void LoadForSlot(string slotKey)
        {
            var id = new CareerIdentity(slotKey ?? "default", "", "");
            string path = ResolveStatePath(id);
            LoadForPath(path, id);
        }

        private static void LoadForPath(string path, CareerIdentity identity)
        {
            _loadedPath = path;
            _loadedIdentity = identity;

            TryMigrateLegacyFile(path, identity);

            if (TryReadStateFile(path, out var loaded, out var primaryErr))
            {
                _state = loaded;
                EnsureCollections(_state);
                return;
            }

            if (primaryErr != null)
            {
                MatchCenterPlugin.LogSource?.LogWarning(
                    $"[HullMatchCenter] LifeStateStore primary file corrupt or unreadable ({path}): {primaryErr.Message}");
            }

            // Always try .bak fallback both when primary is corrupt AND when primary is missing after a prior recovery/crash.
            string bakPath = path + ".bak";
            if (TryReadStateFile(bakPath, out var fromBak, out var bakErr))
            {
                if (primaryErr != null)
                    PreserveCorruptFile(path);

                _state = fromBak;
                EnsureCollections(_state);
                RebuildPrimaryFromBackup(path);
                MatchCenterPlugin.LogSource?.LogWarning(
                    $"[HullMatchCenter] LifeStateStore recovered slot state from backup and rebuilt primary: {bakPath} -> {path}");
                return;
            }

            if (bakErr != null)
            {
                MatchCenterPlugin.LogSource?.LogWarning(
                    $"[HullMatchCenter] LifeStateStore backup also unreadable ({bakPath}): {bakErr.Message}");
            }

            if (primaryErr != null)
                PreserveCorruptFile(path);

            _state = new LifeSaveState();
            EnsureCollections(_state);
        }

        private static void RebuildPrimaryFromBackup(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                string temp = path + ".tmp";
                using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(fs, _state, JsonOpts);
                    fs.Flush(true);
                }

                if (File.Exists(path))
                    File.Replace(temp, path, path + ".bak");
                else
                    File.Move(temp, path);
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning(
                    $"[HullMatchCenter] Failed rebuilding primary LifeStateStore file ({path}) from backup: {ex.Message}");
            }
        }

        private static bool TryReadStateFile(string filePath, out LifeSaveState state, out Exception error)
        {
            state = null;
            error = null;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;

            try
            {
                string json = File.ReadAllText(filePath, Encoding.UTF8);
                var parsed = JsonSerializer.Deserialize<LifeSaveState>(json, JsonOpts);
                if (parsed == null)
                {
                    error = new InvalidDataException("Deserialized null LifeSaveState.");
                    return false;
                }
                state = parsed;
                return true;
            }
            catch (Exception ex)
            {
                error = ex;
                return false;
            }
        }

        private static void PreserveCorruptFile(string filePath)
        {
            try
            {
                if (!File.Exists(filePath)) return;
                string quarantine = $"{filePath}.corrupt_{DateTime.UtcNow:yyyyMMdd_HHmmss}";
                File.Move(filePath, quarantine);
                MatchCenterPlugin.LogSource?.LogWarning(
                    $"[HullMatchCenter] Preserved corrupt LifeStateStore file at: {quarantine}");
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning(
                    $"[HullMatchCenter] Could not quarantine corrupt LifeStateStore file ({filePath}): {ex.Message}");
            }
        }

        private static bool IsTemporaryLifeFileName(string fileName, bool targetIsCloudCareer = false)
        {
            if (string.IsNullOrEmpty(fileName)) return false;
            if (fileName.Equals("life_slot.json", StringComparison.OrdinalIgnoreCase) ||
                fileName.StartsWith("life_team_", StringComparison.OrdinalIgnoreCase))
                return true;
            // When an offline career later receives a Steam/CloudId, promote its life_local_<ticks>.json smoothly!
            return targetIsCloudCareer && fileName.StartsWith("life_local_", StringComparison.OrdinalIgnoreCase);
        }

        private static void TryMigrateLegacyFile(string targetPath, CareerIdentity identity)
        {
            try
            {
                // Wait until the real slot CareerId is resolved so legacy data is never migrated into a temporary fallback filename.
                if (!identity.HasStableCareerId || string.IsNullOrEmpty(targetPath)) return;
                if (File.Exists(targetPath) || File.Exists(targetPath + ".bak")) return;

                string targetDir = Path.GetDirectoryName(targetPath);
                if (string.IsNullOrEmpty(targetDir)) return;

                bool targetIsCloud = !identity.CareerId.StartsWith("local_", StringComparison.OrdinalIgnoreCase);

                if (Directory.Exists(targetDir))
                {
                    var existingLifeFiles = Directory.GetFiles(targetDir, "life_*.json");
                    bool hasRealCareerFile = false;
                    string misplacedTempFile = null;

                    for (int i = 0; i < existingLifeFiles.Length; i++)
                    {
                        string f = existingLifeFiles[i];
                        string fname = Path.GetFileName(f);
                        if (IsTemporaryLifeFileName(fname, targetIsCloud))
                        {
                            if (misplacedTempFile == null) misplacedTempFile = f;
                        }
                        else
                        {
                            hasRealCareerFile = true;
                        }
                    }

                    // If another real career state already exists in this slot, do not copy legacy or temporary data into the new career.
                    if (hasRealCareerFile)
                        return;

                    // Promote a previously misplaced temporary file (life_slot.json / life_team_*.json) into the real career file.
                    if (!string.IsNullOrEmpty(misplacedTempFile) &&
                        !string.Equals(misplacedTempFile, targetPath, StringComparison.OrdinalIgnoreCase) &&
                        TryReadStateFile(misplacedTempFile, out _, out _))
                    {
                        string promoteTmp = targetPath + ".tmp";
                        File.Copy(misplacedTempFile, promoteTmp, overwrite: true);
                        File.Move(promoteTmp, targetPath);
                        try { File.Delete(misplacedTempFile); } catch { }
                        try { if (File.Exists(misplacedTempFile + ".bak")) File.Delete(misplacedTempFile + ".bak"); } catch { }
                        MatchCenterPlugin.LogSource?.LogInfo(
                            $"[HullMatchCenter] Promoted misplaced temporary LifeStateStore from {misplacedTempFile} -> {targetPath}");
                        return;
                    }
                }

                string legacyPath = GetLegacyFilePath(identity.Slot);
                if (string.Equals(legacyPath, targetPath, StringComparison.OrdinalIgnoreCase)) return;
                if (!File.Exists(legacyPath)) return;

                if (!TryReadStateFile(legacyPath, out _, out var legacyErr))
                {
                    MatchCenterPlugin.LogSource?.LogWarning(
                        $"[HullMatchCenter] Skipped migrating unreadable legacy state ({legacyPath}): {legacyErr?.Message}");
                    return;
                }

                Directory.CreateDirectory(targetDir);
                string temp = targetPath + ".tmp";
                File.Copy(legacyPath, temp, overwrite: true);
                File.Move(temp, targetPath);

                string migratedMark = legacyPath + ".migrated";
                try
                {
                    if (File.Exists(migratedMark)) File.Delete(migratedMark);
                    File.Move(legacyPath, migratedMark);
                }
                catch { }

                MatchCenterPlugin.LogSource?.LogInfo(
                    $"[HullMatchCenter] Migrated legacy LifeStateStore from {legacyPath} -> {targetPath}");
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] Legacy LifeStateStore migration warning: {ex.Message}");
            }
        }

        private static void EnsureCollections(LifeSaveState st)
        {
            st.Players ??= new Dictionary<string, PlayerStreamRecord>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in st.Players)
            {
                if (kv.Value != null)
                    kv.Value.DailyStreamHours ??= new Dictionary<string, int>(StringComparer.Ordinal);
            }
            st.Logs ??= new List<LifeLogEntry>();
            st.BoardHistory ??= new List<BoardMeetingRecord>();
            st.PressHistory ??= new List<PressConferenceRecord>();
            st.CompletedPrePressMatchIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            st.CompletedPostPressMatchIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            st.AnsweredPressQuestionKeys ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            st.ProcessedWithdrawalTourneyIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            st.ProcessedQualifierTourneyIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            st.UserWithdrawnTourneyIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            st.PendingReplacementOffers ??= new List<ReplacementOfferRecord>();
            st.ActiveClosedQualifiers ??= new List<ClosedQualifierRecord>();
            st.PendingRestoreMainSquadIds ??= new List<string>();
            st.PendingRestoreIglPlayerIds ??= new List<string>();
            st.PendingRevertTempIglPlayerId ??= "";
            if (st.BoardTrust <= 0 && st.BoardHistory.Count == 0)
                st.BoardTrust = 68;
            st.BoardTrust = Math.Clamp(st.BoardTrust, 0, 100);
            if (string.IsNullOrWhiteSpace(st.ActiveBoardDirective))
                st.ActiveBoardDirective = "稳固 VRS 排名并保持俱乐部商业曝光与运营预算健康";
        }

        public static void Save()
        {
            try
            {
                if (string.IsNullOrEmpty(_loadedPath))
                {
                    var identity = GetCurrentCareerIdentity();
                    string resolved = ResolveStatePath(identity);
                    if (string.IsNullOrEmpty(resolved)) return;
                    _loadedPath = resolved;
                    _loadedIdentity = identity;
                }

                string path = _loadedPath;
                byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(_state, JsonOpts);

                lock (WriteGate)
                {
                    _pendingWriteBytes = bytes;
                    _pendingWritePath = path;
                    if (!_writerRunning)
                    {
                        _writerRunning = true;
                        Task.Run(FlushPendingWritesWorker);
                    }
                }
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] LifeStateStore.Save failed: {ex.Message}");
            }
        }

        private static void FlushPendingWritesWorker()
        {
            while (true)
            {
                byte[] bytes;
                string path;
                lock (WriteGate)
                {
                    if (_pendingWriteBytes == null || string.IsNullOrEmpty(_pendingWritePath))
                    {
                        _writerRunning = false;
                        return;
                    }
                    bytes = _pendingWriteBytes;
                    path = _pendingWritePath;
                    _pendingWriteBytes = null;
                    _pendingWritePath = null;
                }

                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        Directory.CreateDirectory(dir);

                    string temp = path + ".tmp";
                    using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        fs.Write(bytes, 0, bytes.Length);
                        fs.Flush(true);
                    }

                    if (File.Exists(path))
                        File.Replace(temp, path, path + ".bak");
                    else
                        File.Move(temp, path);
                }
                catch (Exception ex)
                {
                    MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] LifeStateStore async save error: {ex.Message}");
                }
            }
        }

        public static PlayerStreamRecord GetOrCreatePlayer(string playerId)
        {
            var st = Current;
            if (string.IsNullOrEmpty(playerId)) return new PlayerStreamRecord();
            if (!st.Players.TryGetValue(playerId, out var rec) || rec == null)
            {
                rec = new PlayerStreamRecord();
                st.Players[playerId] = rec;
            }
            rec.DailyStreamHours ??= new Dictionary<string, int>(StringComparer.Ordinal);
            return rec;
        }

        public static int DaysSince(string isoDate, DateTime today)
        {
            if (string.IsNullOrWhiteSpace(isoDate)) return 9999;
            if (DateTime.TryParse(isoDate, out var parsed))
            {
                int diff = (int)(today.Date - parsed.Date).TotalDays;
                // Guard against date rollbacks from snapshot/save reloads locking cooldowns in the future.
                return diff < 0 ? 9999 : diff;
            }
            return 9999;
        }

        public static void AppendLog(string category, string summary)
        {
            var st = Current;
            var today = GetGameDate();
            st.Logs.Insert(0, new LifeLogEntry
            {
                Date = today.ToString("yyyy-MM-dd"),
                Category = category,
                Summary = summary
            });
            while (st.Logs.Count > 50)
                st.Logs.RemoveAt(st.Logs.Count - 1);
            Save();
        }

        private static bool IsValidSlotName(string slot)
        {
            if (string.IsNullOrWhiteSpace(slot)) return false;
            string s = slot.Trim();
            return s == Path.GetFileName(s) && !s.EndsWith(".", StringComparison.Ordinal) &&
                   s.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        private static string ResolveStatePath(CareerIdentity identity)
        {
            try
            {
                if (!string.IsNullOrEmpty(identity.Slot))
                {
                    if (string.IsNullOrEmpty(_cachedPersistentDataPath))
                        _cachedPersistentDataPath = Application.persistentDataPath;
                    string slotDir = Path.Combine(_cachedPersistentDataPath, "Save", identity.Slot);
                    if (Directory.Exists(slotDir))
                    {
                        string fileTag = !string.IsNullOrEmpty(identity.CareerId)
                            ? SanitizeToken(identity.CareerId)
                            : (!string.IsNullOrEmpty(identity.TeamId) ? "team_" + SanitizeToken(identity.TeamId) : "slot");
                        return Path.Combine(slotDir, "HullMatchCenterLife", $"life_{fileTag}.json");
                    }
                }
            }
            catch { }

            string fallbackKey = !string.IsNullOrEmpty(identity.Slot)
                ? identity.Slot
                : (!string.IsNullOrEmpty(identity.TeamId) ? "team_" + identity.TeamId : "default");
            return GetLegacyFilePath(fallbackKey);
        }

        private static string GetLegacyFilePath(string slotKey)
        {
            return Path.Combine(LegacyStoreDir, $"slot_{SanitizeToken(slotKey)}.json");
        }

        private static string SanitizeToken(string token)
        {
            var sb = new StringBuilder();
            foreach (char c in token ?? "default")
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            return sb.Length > 0 ? sb.ToString() : "default";
        }
    }
}
