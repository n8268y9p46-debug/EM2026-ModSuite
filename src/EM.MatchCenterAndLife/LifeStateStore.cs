using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace EM.MatchCenterAndLife
{
    public enum PreMatchStanceKind
    {
        None = 0,
        TrashTalk = 1,
        Humble = 2,
        Meme = 3
    }

    public sealed class PlayerStreamRecord
    {
        public string LastStreamDate { get; set; } = "";
        public int ConsecutiveDays { get; set; }
        public int HoursLast7Days { get; set; }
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

        // Dense calendar, qualifiers, and withdrawal persistence
        public HashSet<string> ProcessedWithdrawalTourneyIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> ProcessedQualifierTourneyIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> UserWithdrawnTourneyIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public List<ReplacementOfferRecord> PendingReplacementOffers { get; set; } = new();
        public List<ClosedQualifierRecord> ActiveClosedQualifiers { get; set; } = new();
    }

    /// <summary>
    /// Per-save-slot JSON state persistence for streaming fatigue, cooldowns, stances, qualifiers, and withdrawals.
    /// </summary>
    public static class LifeStateStore
    {
        private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
        private static string _loadedSlotKey = "";
        private static LifeSaveState _state = new();

        private static string StoreDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "AppData", "LocalLow", "NeuronaGames", "EsportsManager", "HullMatchCenterLife");

        public static string GetCurrentSlotKey()
        {
            try
            {
                string slot = SlotController.CurrentSlot;
                if (!string.IsNullOrWhiteSpace(slot)) return slot.Trim();
            }
            catch { }
            try
            {
                string tid = GlobalValues.TeamId;
                if (!string.IsNullOrWhiteSpace(tid)) return "team_" + tid.Trim();
            }
            catch { }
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
                string key = GetCurrentSlotKey();
                if (!string.Equals(key, _loadedSlotKey, StringComparison.OrdinalIgnoreCase))
                    LoadForSlot(key);
                return _state;
            }
        }

        public static void LoadForSlot(string slotKey)
        {
            _loadedSlotKey = slotKey ?? "default";
            try
            {
                Directory.CreateDirectory(StoreDir);
                string path = GetFilePath(_loadedSlotKey);
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    _state = JsonSerializer.Deserialize<LifeSaveState>(json, JsonOpts) ?? new LifeSaveState();
                    EnsureCollections(_state);
                    return;
                }
            }
            catch { }
            _state = new LifeSaveState();
            EnsureCollections(_state);
        }

        private static void EnsureCollections(LifeSaveState st)
        {
            st.Players ??= new Dictionary<string, PlayerStreamRecord>(StringComparer.OrdinalIgnoreCase);
            st.Logs ??= new List<LifeLogEntry>();
            st.ProcessedWithdrawalTourneyIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            st.ProcessedQualifierTourneyIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            st.UserWithdrawnTourneyIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            st.PendingReplacementOffers ??= new List<ReplacementOfferRecord>();
            st.ActiveClosedQualifiers ??= new List<ClosedQualifierRecord>();
        }

        public static void Save()
        {
            try
            {
                string key = GetCurrentSlotKey();
                if (string.IsNullOrEmpty(_loadedSlotKey)) _loadedSlotKey = key;
                Directory.CreateDirectory(StoreDir);
                string path = GetFilePath(_loadedSlotKey);
                File.WriteAllText(path, JsonSerializer.Serialize(_state, JsonOpts), Encoding.UTF8);
            }
            catch { }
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
            return rec;
        }

        public static int DaysSince(string isoDate, DateTime today)
        {
            if (string.IsNullOrWhiteSpace(isoDate)) return 9999;
            if (DateTime.TryParse(isoDate, out var parsed))
                return (int)(today.Date - parsed.Date).TotalDays;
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
            while (st.Logs.Count > 40)
                st.Logs.RemoveAt(st.Logs.Count - 1);
            Save();
        }

        private static string GetFilePath(string slotKey)
        {
            var sb = new StringBuilder();
            foreach (char c in slotKey)
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            return Path.Combine(StoreDir, $"slot_{sb}.json");
        }
    }
}
