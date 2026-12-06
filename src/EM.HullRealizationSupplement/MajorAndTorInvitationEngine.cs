using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;

namespace EM.HullRealizationSupplement
{
    public enum TorScope
    {
        Global = 0,
        Europe = 1,
        Americas = 2,
        Asia = 3
    }

    public readonly struct TournamentTorProfile
    {
        public bool IsMajor { get; }
        public bool IsTier1 { get; }
        public bool ForbidsGlobalTop12 { get; }
        public TorScope Scope { get; }
        public string SubFilterLabel { get; }
        public HashSet<string> AllowedCountries { get; }

        public TournamentTorProfile(
            bool isMajor,
            bool isTier1,
            bool forbidsGlobalTop12,
            TorScope scope,
            string subFilterLabel = null,
            HashSet<string> allowedCountries = null)
        {
            IsMajor = isMajor;
            IsTier1 = isTier1;
            ForbidsGlobalTop12 = forbidsGlobalTop12;
            Scope = scope;
            SubFilterLabel = subFilterLabel;
            AllowedCountries = allowedCountries;
        }
    }

    public sealed class TeamRegionalStanding
    {
        public DataTeam Team { get; set; }
        public string TeamId { get; set; }
        public int GlobalRank { get; set; }
        public int RegionalRank { get; set; }
        public int ErsPoints { get; set; }
        public RosterRegionResult Classification { get; set; }
        public List<string> StarterIds { get; set; } = new();
        public bool InRegionCooldown { get; set; }
        public VrsRegion? CooldownFromRegion { get; set; }
        public DateTime? CooldownExpiresOn { get; set; }
        public StageType? ProjectedMajorStage { get; set; }
    }

    public sealed class RegionalStandingsSnapshot
    {
        public DateTime Date { get; set; }
        public List<TeamRegionalStanding> Global { get; } = new();
        public Dictionary<VrsRegion, List<TeamRegionalStanding>> ByRegion { get; } = new()
        {
            [VrsRegion.Europe] = new List<TeamRegionalStanding>(),
            [VrsRegion.Americas] = new List<TeamRegionalStanding>(),
            [VrsRegion.Asia] = new List<TeamRegionalStanding>()
        };
        public Dictionary<string, TeamRegionalStanding> ByTeamId { get; } = new(StringComparer.Ordinal);
        public MajorAllocationPlan ProjectedMajor { get; set; }
    }

    public sealed class MajorAllocationPlan
    {
        public MajorRegionQuota Quota { get; set; }
        public List<DataTeam> Stage3 { get; } = new();
        public List<DataTeam> Stage2 { get; } = new();
        public List<DataTeam> Stage1 { get; } = new();
        public Dictionary<string, StageType> StageByTeamId { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, VrsRegion> RegionByTeamId { get; } = new(StringComparer.Ordinal);

        public bool ContainsTeam(string teamId) => !string.IsNullOrEmpty(teamId) && StageByTeamId.ContainsKey(teamId);

        public IEnumerable<DataTeam> AllTeams()
        {
            for (int i = 0; i < Stage3.Count; i++) yield return Stage3[i];
            for (int i = 0; i < Stage2.Count; i++) yield return Stage2[i];
            for (int i = 0; i < Stage1.Count; i++) yield return Stage1[i];
        }
    }

    /// <summary>
    /// Implements Valve's 2025/06 + 2026/10 CS2 Major Regional Quotas, Stage 1/2/3 Direct Invites,
    /// Global VRS Seeding, Previous-Major Dynamic Slot Carryover, and Third-Party TOR Rules.
    /// </summary>
    public static class MajorAndTorInvitationEngine
    {
        private static ManualLogSource _log;

        // Active Major regional stage plans and starting team regions.
        private static readonly Dictionary<string, MajorAllocationPlan> ActiveMajorPlans = new(StringComparer.Ordinal);
        private static readonly Dictionary<string, Dictionary<string, VrsRegion>> MajorStartRegions = new(StringComparer.Ordinal);

        // Cached regional snapshot keyed by (date, standingsVersion).
        private static RegionalStandingsSnapshot _cachedSnapshot;
        private static DateTime _cachedSnapshotDate;
        private static int _cachedSnapshotVersion = -1;
        private static int _standingsVersion;
        private static readonly Dictionary<string, int> _torRegionalEligibleCountCache = new(StringComparer.Ordinal);

        public static void InvalidateRegionalSnapshotCache()
        {
            _standingsVersion++;
            _cachedSnapshot = null;
            _torRegionalEligibleCountCache.Clear();
        }

        public static RegionalStandingsSnapshot GetCachedRegionalSnapshot()
        {
            DateTime today = GetCurrentDateSafe();
            if (_cachedSnapshot != null &&
                _cachedSnapshotVersion == _standingsVersion &&
                _cachedSnapshotDate == today)
            {
                return _cachedSnapshot;
            }

            string openMajorId = FindOpenMajorRegistrationId();
            var snap = BuildRegionalSnapshot(overrideDate: today, tournamentIdForDeclines: openMajorId, requireAutoFillEligible: true);
            _cachedSnapshot = snap;
            _cachedSnapshotDate = today;
            _cachedSnapshotVersion = _standingsVersion;
            return snap;
        }

        private static string FindOpenMajorRegistrationId()
        {
            try
            {
                var list = Il2CppListHelper.ToManaged(DataTournaments.ActiveTournaments);
                for (int i = 0; i < list.Count; i++)
                {
                    var t = list[i];
                    if (t != null && t.Tier == TournamentType.Major && t.State == TournamentState.Registration && !string.IsNullOrEmpty(t.Id))
                        return t.Id;
                }
            }
            catch { }
            return null;
        }

        private static readonly HashSet<string> NordicCountries = new(StringComparer.OrdinalIgnoreCase)
        {
            "Denmark", "Sweden", "Norway", "Finland", "Iceland", "Faroe Islands", "Greenland"
        };

        private static readonly HashSet<string> CisCountries = new(StringComparer.OrdinalIgnoreCase)
        {
            "Russia", "Russian Federation", "Ukraine", "Belarus", "Kazakhstan",
            "Armenia", "Azerbaijan", "Georgia", "Moldova", "Kyrgyzstan", "Tajikistan", "Turkmenistan", "Uzbekistan"
        };

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _log = log;

            // Standings updates -> keep 3-month region appearance history accurate & reload state on career switch
            PatchSafe(harmony, typeof(DataStandings), nameof(DataStandings.Load), postfix: nameof(OnStandingsLoadedPostfix));
            PatchSafe(harmony, typeof(DataStandings), nameof(DataStandings.StartCareer), postfix: nameof(OnStandingsStartCareerPostfix));
            PatchSafe(harmony, typeof(DataStandings), nameof(DataStandings.RecomputeAll), postfix: nameof(OnStandingsRecomputePostfix));

            // Major & Third-Party TOR invite eligibility + sequential fill + Major regional stage seeding
            PatchSafe(harmony, typeof(TournamentEngine), nameof(TournamentEngine.IsTeamInviteEligible), postfix: nameof(OnIsTeamInviteEligiblePostfix));
            PatchSafe(harmony, typeof(TournamentEngine), nameof(TournamentEngine.CanParticipateInTournament), postfix: nameof(OnCanParticipatePostfix));
            PatchSafe(harmony, typeof(TournamentEngine), nameof(TournamentEngine.FillRegisteredList), prefix: nameof(OnFillRegisteredListPrefix));
            PatchSafe(harmony, typeof(TournamentEngine), nameof(TournamentEngine.TryRegisterPlayer), prefix: nameof(OnTryRegisterPlayerPrefix));
            PatchSafe(harmony, typeof(DataTournament), nameof(DataTournament.RemoveParticipant), postfix: nameof(OnRemoveParticipantPostfix));
            PatchSafe(harmony, typeof(DataTournament), nameof(DataTournament.MajorSeed), prefix: nameof(OnMajorSeedPrefix));
            PatchSafe(harmony, typeof(DataTournament), nameof(DataTournament.Finish), postfix: nameof(OnTournamentFinishPostfix));

            _log.LogInfo("[HullRealization] Hooked DataStandings, TournamentEngine, and DataTournament for VRS Regional Major & TOR rules.");
        }

        private static void PatchSafe(Harmony harmony, Type t, string method, string prefix = null, string postfix = null)
        {
            try
            {
                var m = AccessTools.Method(t, method);
                if (m == null) { _log.LogWarning($"[HullRealization] Missing method {t.Name}.{method}"); return; }
                harmony.Patch(m,
                    prefix != null ? new HarmonyMethod(typeof(MajorAndTorInvitationEngine), prefix) : null,
                    postfix != null ? new HarmonyMethod(typeof(MajorAndTorInvitationEngine), postfix) : null);
            }
            catch (Exception ex)
            {
                _log.LogWarning($"[HullRealization] Patch error {t.Name}.{method}: {ex.Message}");
            }
        }

        private static DateTime GetCurrentDateSafe()
        {
            try
            {
                var dt = Il2CppListHelper.ToManagedDate(GlobalValues.CurrentDate);
                if (dt != DateTime.MinValue) return dt;
            }
            catch { }
            return DateTime.UtcNow.Date;
        }

        // =====================================================================
        // LIVE REGIONAL VRS STANDINGS SNAPSHOT
        // =====================================================================
        public static RegionalStandingsSnapshot BuildRegionalSnapshot(
            DateTime? overrideDate = null,
            string tournamentIdForDeclines = null,
            bool requireAutoFillEligible = false)
        {
            DateTime today = overrideDate ?? GetCurrentDateSafe();
            var snap = new RegionalStandingsSnapshot { Date = today };

            List<DataTeam> ordered;
            try
            {
                ordered = Il2CppListHelper.ToManaged(DataTeams.ERSTable());
            }
            catch
            {
                return snap;
            }

            bool enforceCooldown = SupplementConfig.EnableCrossRegionCooldown?.Value ?? true;
            int globalRank = 0;

            for (int i = 0; i < ordered.Count; i++)
            {
                var team = ordered[i];
                if (team == null || team.IsDisbanded || string.IsNullOrEmpty(team.Id)) continue;

                globalRank++;
                var countries = VrsRegionClassifier.ExtractStarterCountries(team, out var starterIds);
                var cls = VrsRegionClassifier.ClassifyCountries(countries, team.Country);

                bool inCooldown = false;
                VrsRegion? conflictRegion = null;
                DateTime? expiresOn = null;
                if (enforceCooldown && starterIds.Count >= 3)
                {
                    inCooldown = !CareerVrsStateStore.IsCoreEligibleForMajorRegion(
                        starterIds, cls.Region, today, out conflictRegion, out expiresOn);
                }

                var regList = snap.ByRegion[cls.Region];
                var row = new TeamRegionalStanding
                {
                    Team = team,
                    TeamId = team.Id,
                    GlobalRank = globalRank,
                    RegionalRank = regList.Count + 1,
                    ErsPoints = team.ERS,
                    Classification = cls,
                    StarterIds = starterIds,
                    InRegionCooldown = inCooldown,
                    CooldownFromRegion = conflictRegion,
                    CooldownExpiresOn = expiresOn
                };

                snap.Global.Add(row);
                regList.Add(row);
                snap.ByTeamId[team.Id] = row;
            }

            snap.ProjectedMajor = ComputeMajorAllocation(
                snap,
                CareerVrsStateStore.GetActiveMajorQuota(),
                tournamentIdForDeclines,
                requireAutoFillEligible,
                preRegisteredTeams: null);

            foreach (var kv in snap.ProjectedMajor.StageByTeamId)
            {
                if (snap.ByTeamId.TryGetValue(kv.Key, out var row))
                    row.ProjectedMajorStage = kv.Value;
            }

            return snap;
        }

        // =====================================================================
        // MAJOR 32-SLOT REGIONAL QUOTA ALLOCATION (STAGE 3 -> STAGE 2 -> STAGE 1)
        // =====================================================================
        public static MajorAllocationPlan ComputeMajorAllocation(
            RegionalStandingsSnapshot snap,
            MajorRegionQuota quota,
            string tournamentId,
            bool requireAutoFillEligible,
            HashSet<string> preRegisteredTeams,
            HashSet<string> availableTeamIds = null)
        {
            quota ??= new MajorRegionQuota();
            var plan = new MajorAllocationPlan { Quota = quota.Clone() };
            var takenOrgs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var takenTeams = new HashSet<string>(StringComparer.Ordinal);

            bool IsCandidateAllowed(TeamRegionalStanding row, bool allowCooldownBypass)
            {
                if (row?.Team == null || string.IsNullOrEmpty(row.TeamId)) return false;
                if (row.Team.IsDisbanded) return false;
                if (takenTeams.Contains(row.TeamId)) return false;

                bool isPreReg = preRegisteredTeams != null && preRegisteredTeams.Contains(row.TeamId);
                if (!isPreReg)
                {
                    if (!string.IsNullOrEmpty(tournamentId) && CareerVrsStateStore.HasDeclinedTournament(tournamentId, row.TeamId))
                        return false;
                    if (availableTeamIds != null && !availableTeamIds.Contains(row.TeamId))
                        return false;
                    if (requireAutoFillEligible && !IsAutoFillSafe(row.Team))
                        return false;
                }

                if (!allowCooldownBypass && row.InRegionCooldown)
                    return false;

                string orgKey = GetOrgKeySafe(row.Team);
                if (!string.IsNullOrEmpty(orgKey) && takenOrgs.Contains(orgKey))
                    return false;

                return true;
            }

            void Claim(TeamRegionalStanding row, StageType stage)
            {
                takenTeams.Add(row.TeamId);
                string orgKey = GetOrgKeySafe(row.Team);
                if (!string.IsNullOrEmpty(orgKey)) takenOrgs.Add(orgKey);

                plan.StageByTeamId[row.TeamId] = stage;
                plan.RegionByTeamId[row.TeamId] = row.Classification.Region;
                switch (stage)
                {
                    case StageType.Stage3: plan.Stage3.Add(row.Team); break;
                    case StageType.Stage2: plan.Stage2.Add(row.Team); break;
                    default: plan.Stage1.Add(row.Team); break;
                }
            }

            // Allocate strictly top-down inside each region: Stage 3 -> Stage 2 -> Stage 1
            foreach (VrsRegion region in new[] { VrsRegion.Europe, VrsRegion.Americas, VrsRegion.Asia })
            {
                int needS3 = quota.GetStage3(region);
                int needS2 = quota.GetStage2(region);
                int needS1 = quota.GetStage1(region);

                var regList = snap.ByRegion[region];
                int gotS3 = 0, gotS2 = 0, gotS1 = 0;

                // Pass 1: Strict (enforces 3-month cross-region cooldown)
                for (int i = 0; i < regList.Count && (gotS3 < needS3 || gotS2 < needS2 || gotS1 < needS1); i++)
                {
                    var row = regList[i];
                    if (!IsCandidateAllowed(row, allowCooldownBypass: false)) continue;

                    if (gotS3 < needS3) { Claim(row, StageType.Stage3); gotS3++; }
                    else if (gotS2 < needS2) { Claim(row, StageType.Stage2); gotS2++; }
                    else if (gotS1 < needS1) { Claim(row, StageType.Stage1); gotS1++; }
                }

                // Pass 2: Emergency fallback within same region (if region lacks enough non-cooldown teams)
                for (int i = 0; i < regList.Count && (gotS3 < needS3 || gotS2 < needS2 || gotS1 < needS1); i++)
                {
                    var row = regList[i];
                    if (!IsCandidateAllowed(row, allowCooldownBypass: true)) continue;

                    if (gotS3 < needS3) { Claim(row, StageType.Stage3); gotS3++; }
                    else if (gotS2 < needS2) { Claim(row, StageType.Stage2); gotS2++; }
                    else if (gotS1 < needS1) { Claim(row, StageType.Stage1); gotS1++; }
                }
            }

            // Pass 3: Emergency global cascade if any region literally ran out of live teams (guarantees 8 + 8 + 16 = 32)
            for (int i = 0; i < snap.Global.Count && (plan.Stage3.Count < 8 || plan.Stage2.Count < 8 || plan.Stage1.Count < 16); i++)
            {
                var row = snap.Global[i];
                if (!IsCandidateAllowed(row, allowCooldownBypass: true)) continue;

                if (plan.Stage3.Count < 8) Claim(row, StageType.Stage3);
                else if (plan.Stage2.Count < 8) Claim(row, StageType.Stage2);
                else if (plan.Stage1.Count < 16) Claim(row, StageType.Stage1);
            }

            // Valve Rule: "区域榜定资格，全球榜定种子" -> sort each stage strictly by Global VRS Rank!
            int CompareGlobal(DataTeam a, DataTeam b)
            {
                int ra = snap.ByTeamId.TryGetValue(a?.Id ?? "", out var sa) ? sa.GlobalRank : int.MaxValue;
                int rb = snap.ByTeamId.TryGetValue(b?.Id ?? "", out var sb) ? sb.GlobalRank : int.MaxValue;
                return ra.CompareTo(rb);
            }

            plan.Stage3.Sort(CompareGlobal);
            plan.Stage2.Sort(CompareGlobal);
            plan.Stage1.Sort(CompareGlobal);

            return plan;
        }

        // =====================================================================
        // VALVE TOR THIRD-PARTY TOURNAMENT CLASSIFICATION
        // =====================================================================
        public static TournamentTorProfile DetectTorProfile(DataTournament tournament)
        {
            if (tournament == null)
                return new TournamentTorProfile(false, false, false, TorScope.Global);

            if (tournament.Tier == TournamentType.Major)
                return new TournamentTorProfile(true, false, false, TorScope.Global);

            // Tier 1: Valve TOR requires Global or EU/AM/AS VRS starting from Rank #1; no sub-region/country filtering!
            if (tournament.Tier == TournamentType.T1)
                return new TournamentTorProfile(false, true, forbidsGlobalTop12: false, TorScope.Global);

            // Tier 2 / Tier 3 / Tier 4 -> Mapped under Valve TOR Tier 2 rules:
            // Strictly forbidden from inviting Global VRS Top 12; allowed regional/sub-regional filters!
            bool banTop12 = SupplementConfig.EnforceTop12BanInTier2Plus?.Value ?? true;
            string name = (tournament.Name ?? string.Empty).Trim();
            string country = (tournament.Country ?? string.Empty).Trim();
            string city = (tournament.City ?? string.Empty).Trim();

            // Explicit sub-regional filters (compliant with Valve TOR Tier 2 sub-region rules)
            if (ContainsAny(name, "Nordic", "Elisa"))
                return new TournamentTorProfile(false, false, banTop12, TorScope.Europe, "北欧子赛区", NordicCountries);

            if (ContainsAny(name, "CIS ", "CIS LAN", "BetBoom RUSH"))
                return new TournamentTorProfile(false, false, banTop12, TorScope.Europe, "CIS 独联体子赛区", CisCountries);

            // Asia-Pacific Regional Tier 2+ events
            if (ContainsAny(name, "Asia", "XSE", "MESA", "Nomadic", "Melbourne", "GangKui", "Shanghai", "Beijing", "China", "Pacific", "Oceania", "ECL Asia", "APAC", "Zhi-Tech"))
                return new TournamentTorProfile(false, false, banTop12, TorScope.Asia, "亚洲 VRS 区域赛");

            // Americas Regional Tier 2+ events (use word-bounded NA check so "Arena" is never misclassified as North America!)
            if (ContainsAny(name, "FERJEE", "FiReLEAGUE", "iBUYPOWER", "Aorus", "Americas", "North America", "South America", "LatAm", "Copa", "Brasil", "Brazil", "CBCS", "Fragadelphia", "Mythic") ||
                ContainsWordToken(name, "NA"))
                return new TournamentTorProfile(false, false, banTop12, TorScope.Americas, "美洲 VRS 区域赛");

            // Europe Regional Tier 2+ events
            if (ContainsAny(name, "Prague", "Parken", "Roman Imperium", "DraculaN", "Europe", "Balkan", "Iberia", "DACH", "Polska", "Polish", "French", "UKIC", "ESL Meisterschaft") ||
                ContainsWordToken(name, "EU"))
                return new TournamentTorProfile(false, false, banTop12, TorScope.Europe, "欧洲 VRS 区域赛");

            // Regional LAN fallback for T3/T4 localized LANs.
            if (tournament.IsLan && tournament.Tier >= TournamentType.T3 && !string.IsNullOrEmpty(country) && country != "-")
            {
                var pool = VrsRegionClassifier.GetCountryPool(country);
                if (pool == CountryPool.Asia)
                    return new TournamentTorProfile(false, false, banTop12, TorScope.Asia, $"亚洲区域线下 ({country})");
                if (pool == CountryPool.Americas)
                    return new TournamentTorProfile(false, false, banTop12, TorScope.Americas, $"美洲区域线下 ({country})");
                if (pool == CountryPool.Europe)
                    return new TournamentTorProfile(false, false, banTop12, TorScope.Europe, $"欧洲区域线下 ({country})");
            }

            // Global Tier 2+ (e.g. FISSURE Playground, ESL Challenger League, Stake Ranked, NODWIN Clutch, BetBoom Storm, Roobet Cup)
            return new TournamentTorProfile(false, false, banTop12, TorScope.Global, "全球次级赛 (限 Top 12 以外)");
        }

        public static (int minGlobalRank, int regionalMaxGlobalRank) GetTorFillRankBand(TournamentType tier, bool forbidsGlobalTop12)
        {
            int top12Floor = forbidsGlobalTop12 ? 13 : 1;
            return tier switch
            {
                TournamentType.T1 => (1, int.MaxValue),
                TournamentType.T2 => (top12Floor, 85),
                TournamentType.T3 => (Math.Max(top12Floor, 33), 160),
                _ => (Math.Max(top12Floor, 65), int.MaxValue)
            };
        }

        private static bool TeamMatchesTorScope(TeamRegionalStanding row, TournamentTorProfile profile)
        {
            if (row == null) return false;

            if (profile.Scope != TorScope.Global)
            {
                VrsRegion want = profile.Scope switch
                {
                    TorScope.Europe => VrsRegion.Europe,
                    TorScope.Americas => VrsRegion.Americas,
                    _ => VrsRegion.Asia
                };
                if (row.Classification.Region != want)
                    return false;
            }

            if (profile.AllowedCountries != null && profile.AllowedCountries.Count > 0)
            {
                var countries = VrsRegionClassifier.ExtractStarterCountries(row.Team, out _);
                int match = 0;
                for (int i = 0; i < countries.Count; i++)
                {
                    if (!string.IsNullOrEmpty(countries[i]) && profile.AllowedCountries.Contains(countries[i].Trim()))
                        match++;
                }
                // Majority (>= 3 starters) from the sub-region
                if (match < 3)
                    return false;
            }

            return true;
        }

        private static bool ContainsAny(string haystack, params string[] needles)
        {
            if (string.IsNullOrEmpty(haystack)) return false;
            for (int i = 0; i < needles.Length; i++)
                if (haystack.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }

        private static bool ContainsWordToken(string haystack, string word)
        {
            if (string.IsNullOrEmpty(haystack) || string.IsNullOrEmpty(word)) return false;
            int idx = 0;
            while ((idx = haystack.IndexOf(word, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                bool leftOk = idx == 0 || !char.IsLetterOrDigit(haystack[idx - 1]);
                int end = idx + word.Length;
                bool rightOk = end >= haystack.Length || !char.IsLetterOrDigit(haystack[end]);
                if (leftOk && rightOk) return true;
                idx = end;
            }
            return false;
        }

        private static bool CannotFieldFiveSafe(DataTeam team)
        {
            if (team == null || team.IsDisbanded) return true;
            try { return MatchesEngine.CannotFieldFive(team); }
            catch
            {
                return team.MainSquad == null || team.MainSquad.Count < 5;
            }
        }

        private static bool HasSameOrgParticipant(DataTournament tournament, DataTeam candidate)
        {
            if (tournament?.Participants == null || candidate == null) return false;
            string myOrg = GetOrgKeySafe(candidate);
            if (string.IsNullOrEmpty(myOrg)) return false;
            foreach (var kv in tournament.Participants)
            {
                if (string.IsNullOrEmpty(kv.Key) || string.Equals(kv.Key, candidate.Id, StringComparison.Ordinal)) continue;
                var existing = DataTeams.Get(kv.Key);
                if (existing == null) continue;
                string org = GetOrgKeySafe(existing);
                if (!string.IsNullOrEmpty(org) && string.Equals(org, myOrg, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool HasScheduleOverlapForTeam(DataTournament tournament, DataTeam team)
        {
            if (tournament == null || team == null || string.IsNullOrEmpty(team.Id)) return false;
            try
            {
                var teamTours = new Il2CppSystem.Collections.Generic.List<DataTournament>();
                var activeList = Il2CppListHelper.ToManaged(DataTournaments.ActiveTournaments);
                for (int i = 0; i < activeList.Count; i++)
                {
                    var t = activeList[i];
                    if (t == null || string.Equals(t.Id, tournament.Id, StringComparison.Ordinal)) continue;
                    if (t.State == TournamentState.Finished) continue;
                    if (t.Participants != null && t.Participants.ContainsKey(team.Id))
                        teamTours.Add(t);
                }
                if (teamTours.Count == 0) return false;
                return TournamentYearScheduler.HasTournamentOverlap(tournament.DateStart, tournament.DateEnd, teamTours.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<DataTournament>>());
            }
            catch
            {
                return false;
            }
        }

        private static string GetOrgKeySafe(DataTeam team)
        {
            if (team == null) return string.Empty;
            try
            {
                string key = TournamentEngine.GetOrgRegistrationKey(team);
                if (!string.IsNullOrEmpty(key)) return key;
            }
            catch { }
            return !string.IsNullOrEmpty(team.OriginTeamId) ? team.OriginTeamId : (team.Id ?? string.Empty);
        }

        private static bool IsAutoFillSafe(DataTeam team)
        {
            if (team == null || team.IsDisbanded) return false;
            try { return TournamentEngine.IsAutoFillEligible(team); }
            catch { return true; }
        }

        // =====================================================================
        // HARMONY HOOKS
        // =====================================================================
        private static void OnStandingsLoadedPostfix(Il2CppSystem.Collections.Generic.IReadOnlyList<DataTeam> teams, Il2CppSystem.DateTime today)
        {
            try
            {
                ActiveMajorPlans.Clear();
                MajorStartRegions.Clear();
                InvalidateRegionalSnapshotCache();
                SponsorRetainerModule.ResetSessionPayoutStamp();
                DateTime managedToday = Il2CppListHelper.ToManagedDate(today);
                CareerVrsStateStore.ReloadForCurrentCareer();
                CareerVrsStateStore.ReconcileWithLiveWorld(managedToday);
                var list = Il2CppListHelper.ToManaged(teams);
                CareerVrsStateStore.ObserveStandingsSnapshot(list, managedToday);
            }
            catch { }
        }

        private static void OnStandingsStartCareerPostfix(Il2CppSystem.Collections.Generic.IReadOnlyList<DataTeam> teams, Il2CppSystem.DateTime today)
        {
            try
            {
                ActiveMajorPlans.Clear();
                MajorStartRegions.Clear();
                InvalidateRegionalSnapshotCache();
                SponsorRetainerModule.ResetSessionPayoutStamp();
                DateTime managedToday = Il2CppListHelper.ToManagedDate(today);
                CareerVrsStateStore.ReloadForCurrentCareer();
                CareerVrsStateStore.ReconcileWithLiveWorld(managedToday);
                var list = Il2CppListHelper.ToManaged(teams);
                CareerVrsStateStore.ObserveStandingsSnapshot(list, managedToday);
            }
            catch { }
        }

        private static void OnStandingsRecomputePostfix(Il2CppSystem.Collections.Generic.IReadOnlyList<DataTeam> teams, Il2CppSystem.DateTime today)
        {
            try
            {
                InvalidateRegionalSnapshotCache();
                var list = Il2CppListHelper.ToManaged(teams);
                CareerVrsStateStore.ObserveStandingsSnapshot(list, Il2CppListHelper.ToManagedDate(today));
            }
            catch { }
        }

        private static void OnIsTeamInviteEligiblePostfix(DataTournament tournament, DataTeam team, ref bool __result)
        {
            try
            {
                if (tournament == null) return;
                var target = team ?? GlobalValues.DataTeam;
                if (target == null || target.IsDisbanded || string.IsNullOrEmpty(target.Id) ||
                    CannotFieldFiveSafe(target) || HasSameOrgParticipant(tournament, target))
                {
                    __result = false;
                    return;
                }

                // Valve TOR: once a club declines a tournament, it may not re-accept via cascade
                if (SupplementConfig.EnableTorThirdPartyRules.Value &&
                    !string.IsNullOrEmpty(tournament.Id) &&
                    CareerVrsStateStore.HasDeclinedTournament(tournament.Id, target.Id))
                {
                    __result = false;
                    return;
                }

                if (tournament.Tier == TournamentType.Major)
                {
                    if (!SupplementConfig.EnableRegionalMajorQuotas.Value) return;
                    var snap = GetCachedRegionalSnapshot();
                    __result = snap.ProjectedMajor != null && snap.ProjectedMajor.ContainsTeam(target.Id);
                    return;
                }

                if (!SupplementConfig.EnableTorThirdPartyRules.Value) return;

                var torSnap = GetCachedRegionalSnapshot();
                if (!torSnap.ByTeamId.TryGetValue(target.Id, out var row)) return;

                var profile = DetectTorProfile(tournament);

                // Hard Valve TOR Red Line: Global VRS Top 12 are forbidden from Tier 2 / 3 / 4 invites
                if (profile.ForbidsGlobalTop12 && row.GlobalRank <= 12)
                {
                    __result = false;
                    return;
                }

                // Tier 1: Global VRS from #1 (up to 1.5x participant target, minimum 24)
                if (profile.IsTier1)
                {
                    int cutoff = Math.Max(24, (int)Math.Ceiling(tournament.ParticipantCountTarget * 1.5));
                    __result = row.GlobalRank <= cutoff;
                    return;
                }

                int targetSeats = Math.Max(8, tournament.ParticipantCountTarget);
                int targetFill = targetSeats + (targetSeats / 2);
                int window = (int)Math.Ceiling(targetSeats * 1.75);
                int minRank = profile.ForbidsGlobalTop12 ? 13 : 1;
                var (_, regionalMaxRank) = GetTorFillRankBand(tournament.Tier, profile.ForbidsGlobalTop12);

                if (profile.Scope == TorScope.Global)
                {
                    __result = tournament.Tier switch
                    {
                        TournamentType.T2 => row.GlobalRank >= minRank && row.GlobalRank <= Math.Max(64, minRank + window),
                        TournamentType.T3 => row.GlobalRank >= Math.Max(minRank, 25) && row.GlobalRank <= 128,
                        _ => row.GlobalRank >= Math.Max(minRank, 65)
                    };
                    return;
                }

                // Regional Tier 2/3/4 eligibility and international wildcard overflow.
                if (tournament.Tier == TournamentType.T4)
                {
                    __result = row.GlobalRank >= Math.Max(minRank, 65) && TeamMatchesTorScope(row, profile);
                    return;
                }

                if (tournament.Tier == TournamentType.T3)
                {
                    if (row.GlobalRank < Math.Max(minRank, 25))
                    {
                        __result = false;
                        return;
                    }
                    if (TeamMatchesTorScope(row, profile))
                    {
                        __result = row.GlobalRank <= regionalMaxRank;
                        return;
                    }
                    // Allow parent-region/global overflow invites only when sub-region/region lacks enough T3 clubs (cached O(1) per tournament)
                    int regT3Count = GetCachedTorRegionalCount(tournament.Id ?? tournament.Name ?? "T3", torSnap, Math.Max(minRank, 33), regionalMaxRank, profile);
                    int overflowT3 = Math.Max(0, targetFill - regT3Count);
                    __result = overflowT3 > 0 && row.GlobalRank <= Math.Max(minRank, 33) + overflowT3 + 12;
                    return;
                }

                // Regional Tier 2:
                // 1) In-region (and sub-region) clubs within T2 caliber (#13-#85)
                if (TeamMatchesTorScope(row, profile))
                {
                    int regEligibleIndex = 0;
                    var regList = torSnap.ByRegion[row.Classification.Region];
                    for (int i = 0; i < regList.Count; i++)
                    {
                        var r = regList[i];
                        if (profile.ForbidsGlobalTop12 && r.GlobalRank <= 12) continue;
                        if (!TeamMatchesTorScope(r, profile)) continue;
                        regEligibleIndex++;
                        if (string.Equals(r.TeamId, row.TeamId, StringComparison.Ordinal))
                            break;
                    }
                    __result = regEligibleIndex > 0 && regEligibleIndex <= Math.Max(window, 32) && row.GlobalRank <= regionalMaxRank;
                    return;
                }

                // 2) For smaller regions (Asia / Americas) that have fewer T2-caliber (#13-#85) clubs than
                //    targetFill, top Global T2 (#13+) clubs are eligible for international wildcard slots! (cached O(1) per tournament)
                int regionalT2Count = GetCachedTorRegionalCount(tournament.Id ?? tournament.Name ?? "T2", torSnap, minRank, regionalMaxRank, profile);
                int wildcardSlots = Math.Max(0, targetFill - regionalT2Count);
                __result = wildcardSlots > 0 && row.GlobalRank >= minRank && row.GlobalRank <= minRank + wildcardSlots + 10;
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[HullRealization] IsTeamInviteEligible postfix error: {ex.Message}");
            }
        }

        private static int GetCachedTorRegionalCount(
            string tourneyKey,
            RegionalStandingsSnapshot torSnap,
            int rankFloor,
            int rankCap,
            TournamentTorProfile profile)
        {
            string cacheKey = $"{tourneyKey}|{torSnap.Date.Ticks}|{rankFloor}|{rankCap}";
            if (_torRegionalEligibleCountCache.TryGetValue(cacheKey, out int cached))
                return cached;

            int count = 0;
            for (int i = 0; i < torSnap.Global.Count; i++)
            {
                var r = torSnap.Global[i];
                if (r.GlobalRank < rankFloor || r.GlobalRank > rankCap) continue;
                if (TeamMatchesTorScope(r, profile)) count++;
            }
            _torRegionalEligibleCountCache[cacheKey] = count;
            return count;
        }

        private static void OnCanParticipatePostfix(DataTournament tournament, DataTeam team, ref bool __result)
        {
            try
            {
                if (tournament == null) return;
                var target = team ?? GlobalValues.DataTeam;
                if (target == null || target.IsDisbanded || string.IsNullOrEmpty(target.Id))
                {
                    __result = false;
                    return;
                }
                if (tournament.State != TournamentState.Registration ||
                    (tournament.Participants != null && tournament.Participants.ContainsKey(target.Id)) ||
                    (tournament.ParticipantCountTarget > 0 && tournament.Participants != null && tournament.Participants.Count >= tournament.ParticipantCountTarget) ||
                    CannotFieldFiveSafe(target) ||
                    HasSameOrgParticipant(tournament, target) ||
                    HasScheduleOverlapForTeam(tournament, target))
                {
                    __result = false;
                    return;
                }
                OnIsTeamInviteEligiblePostfix(tournament, target, ref __result);
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[HullRealization] CanParticipate postfix error: {ex.Message}");
            }
        }

        private static bool OnTryRegisterPlayerPrefix(DataTournament tournament, DataTeam team, ref TournamentRegistration __result)
        {
            try
            {
                if (tournament == null || team == null) return true;
                // Never silently swallow the user's own explicit click on an active invitation email's "Register" button
                // (silently returning Refused makes the inbox button look completely broken with zero feedback).
                // TOR decline checks still apply to AI teams and future invitation eligibility.
                if (DataTeam.IsOwnedByUser(team)) return true;

                if (SupplementConfig.EnableTorThirdPartyRules.Value &&
                    !string.IsNullOrEmpty(tournament.Id) &&
                    CareerVrsStateStore.HasDeclinedTournament(tournament.Id, team.Id))
                {
                    _log?.LogInfo($"[HullRealization] Blocked AI re-registration for [{team.Name}] into [{tournament.Name}] (TOR: previously declined).");
                    __result = TournamentRegistration.Refused;
                    return false;
                }
            }
            catch { }
            return true;
        }

        private static void OnRemoveParticipantPostfix(DataTournament __instance, string teamId)
        {
            try
            {
                if (__instance == null || string.IsNullOrEmpty(teamId)) return;
                if (!SupplementConfig.EnableTorThirdPartyRules.Value) return;
                if (__instance.State != TournamentState.Registration) return;
                if (!DataTeam.IsOwnedByUser(teamId)) return;

                CareerVrsStateStore.RecordTournamentDecline(__instance.Id, teamId);
                InvalidateRegionalSnapshotCache();
            }
            catch { }
        }

        private static bool OnFillRegisteredListPrefix(TournamentEngine __instance, DataTournament tournament)
        {
            if (tournament == null) return true;
            try
            {
                if (tournament.Tier == TournamentType.Major)
                {
                    if (!SupplementConfig.EnableRegionalMajorQuotas.Value) return true;
                    FillMajorWithRegionalQuotas(tournament);
                    return false;
                }

                if (!SupplementConfig.EnableTorThirdPartyRules.Value) return true;
                var profile = DetectTorProfile(tournament);
                if (tournament.Tier == TournamentType.T4 && profile.Scope == TorScope.Global)
                    return true;

                FillThirdPartyWithTor(__instance, tournament);
                return false;
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[HullRealization] FillRegisteredList prefix error on [{tournament.Name}], falling back to vanilla: {ex.Message}");
                return true;
            }
        }

        private static void FillMajorWithRegionalQuotas(DataTournament major)
        {
            var preReg = new HashSet<string>(StringComparer.Ordinal);
            if (major.Participants != null)
            {
                foreach (var kv in major.Participants)
                    if (!string.IsNullOrEmpty(kv.Key)) preReg.Add(kv.Key);
            }

            var availList = Il2CppListHelper.ToManaged(TournamentEngine.Instance?.GetAvailableTeams() ?? DataTeams.ERSTable());
            var availIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < availList.Count; i++)
                if (availList[i] != null && !string.IsNullOrEmpty(availList[i].Id))
                    availIds.Add(availList[i].Id);

            var snap = BuildRegionalSnapshot(tournamentIdForDeclines: major.Id, requireAutoFillEligible: true);
            var quota = CareerVrsStateStore.GetActiveMajorQuota();
            var plan = ComputeMajorAllocation(snap, quota, major.Id, requireAutoFillEligible: true, preReg, availIds);

            ActiveMajorPlans[major.Id] = plan;
            var startMap = new Dictionary<string, VrsRegion>(plan.RegionByTeamId, StringComparer.Ordinal);
            MajorStartRegions[major.Id] = startMap;
            CareerVrsStateStore.SetMajorStartRegions(major.Id, startMap);

            int added = 0;
            foreach (var team in plan.AllTeams())
            {
                if (team == null || string.IsNullOrEmpty(team.Id)) continue;
                if (major.Participants == null || !major.Participants.ContainsKey(team.Id))
                {
                    major.AddParticipant(team.Id);
                    added++;
                }
            }

            _log?.LogInfo(
                $"[HullRealization] Major [{major.Name}] direct VRS regional invite fill complete: total={major.Participants?.Count ?? 0} (+{added}) | " +
                $"Quota EU={quota.GetTotal(VrsRegion.Europe)} (S3:{quota.Stage3Europe}/S2:{quota.Stage2Europe}/S1:6), " +
                $"AM={quota.GetTotal(VrsRegion.Americas)} (S3:{quota.Stage3Americas}/S2:{quota.Stage2Americas}/S1:6), " +
                $"AS={quota.GetTotal(VrsRegion.Asia)} (S3:{quota.Stage3Asia}/S2:{quota.Stage2Asia}/S1:4).");
        }

        private static void FillThirdPartyWithTor(TournamentEngine engine, DataTournament tournament)
        {
            var profile = DetectTorProfile(tournament);
            var availTeams = Il2CppListHelper.ToManaged(engine.GetAvailableTeams());
            int targetSeats = Math.Max(2, tournament.ParticipantCountTarget);
            int targetFill = availTeams.Count >= targetSeats + (targetSeats / 2)
                ? targetSeats + (targetSeats / 2)
                : targetSeats;

            var snap = BuildRegionalSnapshot(tournamentIdForDeclines: tournament.Id);
            var availSet = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < availTeams.Count; i++)
                if (availTeams[i] != null && !string.IsNullOrEmpty(availTeams[i].Id))
                    availSet.Add(availTeams[i].Id);

            var takenOrgs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var picked = new List<DataTeam>(targetFill);

            if (tournament.Participants != null)
            {
                foreach (var kv in tournament.Participants)
                {
                    var t = DataTeams.Get(kv.Key);
                    if (t != null)
                    {
                        string ok = GetOrgKeySafe(t);
                        if (!string.IsNullOrEmpty(ok)) takenOrgs.Add(ok);
                    }
                }
            }

            int alreadyCount = tournament.Participants?.Count ?? 0;
            int need = Math.Max(0, targetFill - alreadyCount);

            // Sequential VRS fill with tier rank floors (T1 #1+, T2 #13+ / reg <=#85, T3 #33+ / reg <=#160, T4 #65+).
            var (tierStartRank, regionalMaxRank) = GetTorFillRankBand(tournament.Tier, profile.ForbidsGlobalTop12);
            var pickedIds = new HashSet<string>(StringComparer.Ordinal);

            void TryPickPass(bool enforceScope, bool enforceSubFilter, bool enforceMinFloor, bool enforceRegionalCeiling)
            {
                for (int i = 0; i < snap.Global.Count && picked.Count < need; i++)
                {
                    var row = snap.Global[i];
                    if (row?.Team == null || !availSet.Contains(row.TeamId)) continue;
                    if (pickedIds.Contains(row.TeamId)) continue;
                    if (tournament.Participants != null && tournament.Participants.ContainsKey(row.TeamId)) continue;
                    if (CareerVrsStateStore.HasDeclinedTournament(tournament.Id, row.TeamId)) continue;
                    if (!IsAutoFillSafe(row.Team)) continue;

                    // NEVER violate Valve TOR Top-12 ban in Tier 2+
                    if (profile.ForbidsGlobalTop12 && row.GlobalRank <= 12) continue;
                    if (enforceMinFloor && row.GlobalRank < tierStartRank) continue;

                    if (enforceScope && profile.Scope != TorScope.Global)
                    {
                        VrsRegion want = profile.Scope switch
                        {
                            TorScope.Europe => VrsRegion.Europe,
                            TorScope.Americas => VrsRegion.Americas,
                            _ => VrsRegion.Asia
                        };
                        if (row.Classification.Region != want) continue;
                        if (enforceRegionalCeiling && row.GlobalRank > regionalMaxRank) continue;
                    }

                    if (enforceSubFilter && profile.AllowedCountries != null && !TeamMatchesTorScope(row, profile))
                        continue;

                    string orgKey = GetOrgKeySafe(row.Team);
                    if (!string.IsNullOrEmpty(orgKey) && takenOrgs.Contains(orgKey)) continue;

                    if (!string.IsNullOrEmpty(orgKey)) takenOrgs.Add(orgKey);
                    pickedIds.Add(row.TeamId);
                    picked.Add(row.Team);
                }
            }

            // Pass 1: Strict TOR profile (exact region + sub-filter + tier floor + regional caliber ceiling)
            TryPickPass(enforceScope: true, enforceSubFilter: true, enforceMinFloor: true, enforceRegionalCeiling: true);
            // Pass 2: Relax sub-region filter to parent VRS region if short of teams (still within tier floor & caliber ceiling)
            if (picked.Count < need && profile.AllowedCountries != null)
                TryPickPass(enforceScope: true, enforceSubFilter: false, enforceMinFloor: true, enforceRegionalCeiling: true);
            // Pass 3: International wildcard fill from Global VRS within the same tier floor (e.g. Global #13+ for Asia/Americas T2 LANs)
            if (picked.Count < need)
                TryPickPass(enforceScope: false, enforceSubFilter: false, enforceMinFloor: true, enforceRegionalCeiling: false);
            // Pass 4: Relax tier floor if pool is unusually busy (still respecting Top-12 ban & same-org exclusion)
            if (picked.Count < need)
                TryPickPass(enforceScope: false, enforceSubFilter: false, enforceMinFloor: false, enforceRegionalCeiling: false);

            try { TournamentEngine.SeatTutorialOpponent(tournament); } catch { }

            for (int i = 0; i < picked.Count; i++)
            {
                var t = picked[i];
                if (t != null && !string.IsNullOrEmpty(t.Id))
                    tournament.AddParticipant(t.Id);
            }

            _log?.LogInfo($"[HullRealization] TOR Fill [{tournament.Name}] (Tier={tournament.Tier}, Scope={profile.Scope}, Floor=#{tierStartRank}, RegCap={(regionalMaxRank == int.MaxValue ? "∞" : "#" + regionalMaxRank)}, NoTop12={profile.ForbidsGlobalTop12}): added {picked.Count} teams sequentially.");
        }

        /// <summary>
        /// Replaces vanilla DataTournament.MajorSeed with Valve's official 2025/06 Major Stage allocation:
        /// 1. Stage 3 (8 teams), Stage 2 (8 teams), Stage 1 (16 teams) determined by each VRS region's earned quota.
        /// 2. Within every stage, teams are seeded strictly by Global VRS descending!
        /// </summary>
        private static bool OnMajorSeedPrefix(DataTournament __instance, Il2CppSystem.Collections.Generic.List<TeamTournamentRecord> list)
        {
            if (!SupplementConfig.EnableRegionalMajorQuotas.Value) return true;
            if (__instance == null || list == null || __instance.Tier != TournamentType.Major) return true;
            if (__instance.Stages == null || __instance.Stages.Count < 3) return true;

            try
            {
                var managed = Il2CppListHelper.ToManaged(list);
                if (managed.Count == 0) return true;

                // Sort all entrants by Global VRS (StartSeed descending)
                managed.Sort((a, b) => (b?.StartSeed ?? 0).CompareTo(a?.StartSeed ?? 0));

                // Trim excess beyond 32 (preserving the user's own club).
                for (int i = managed.Count - 1; i >= 0 && managed.Count > 32; i--)
                {
                    var rec = managed[i];
                    if (rec == null) { managed.RemoveAt(i); continue; }
                    if (string.Equals(rec.TeamId, GlobalValues.TeamId, StringComparison.Ordinal)) continue;
                    var t = DataTeams.Get(rec.TeamId);
                    if (t != null && DataTeam.IsOwnedByUser(t)) continue;

                    __instance.Participants?.Remove(rec.TeamId);
                    managed.RemoveAt(i);
                }

                // Resolve regional classification for all 32 entrants
                var snap = BuildRegionalSnapshot();
                var quota = CareerVrsStateStore.GetActiveMajorQuota();
                ActiveMajorPlans.TryGetValue(__instance.Id ?? "", out var cachedPlan);

                var regionMap = new Dictionary<string, VrsRegion>(StringComparer.Ordinal);
                var byRegion = new Dictionary<VrsRegion, List<TeamTournamentRecord>>
                {
                    [VrsRegion.Europe] = new(),
                    [VrsRegion.Americas] = new(),
                    [VrsRegion.Asia] = new()
                };

                for (int i = 0; i < managed.Count; i++)
                {
                    var rec = managed[i];
                    if (rec == null || string.IsNullOrEmpty(rec.TeamId)) continue;
                    VrsRegion r;
                    if (cachedPlan != null && cachedPlan.RegionByTeamId.TryGetValue(rec.TeamId, out var cachedReg))
                        r = cachedReg;
                    else if (snap.ByTeamId.TryGetValue(rec.TeamId, out var row))
                        r = row.Classification.Region;
                    else
                        r = VrsRegionClassifier.ClassifyTeam(DataTeams.Get(rec.TeamId)).Region;

                    regionMap[rec.TeamId] = r;
                    byRegion[r].Add(rec);
                }

                // Persist starting regional attribution for DataTournament.Finish quota calculation across mid-Major save/reload!
                if (!string.IsNullOrEmpty(__instance.Id))
                {
                    MajorStartRegions[__instance.Id] = regionMap;
                    CareerVrsStateStore.SetMajorStartRegions(__instance.Id, regionMap);
                }

                var s3Records = new List<TeamTournamentRecord>(8);
                var s2Records = new List<TeamTournamentRecord>(8);
                var s1Records = new List<TeamTournamentRecord>(16);
                var assigned = new HashSet<string>(StringComparer.Ordinal);

                // Assign Stage 3 & Stage 2 strictly per each region's earned quota (top regional VRS teams first)
                foreach (VrsRegion r in new[] { VrsRegion.Europe, VrsRegion.Americas, VrsRegion.Asia })
                {
                    var regRecs = byRegion[r];
                    int wantS3 = quota.GetStage3(r);
                    int wantS2 = quota.GetStage2(r);

                    int idx = 0;
                    for (; idx < regRecs.Count && idx < wantS3 && s3Records.Count < 8; idx++)
                    {
                        s3Records.Add(regRecs[idx]);
                        assigned.Add(regRecs[idx].TeamId);
                    }
                    int s2End = idx + wantS2;
                    for (; idx < regRecs.Count && idx < s2End && s2Records.Count < 8; idx++)
                    {
                        s2Records.Add(regRecs[idx]);
                        assigned.Add(regRecs[idx].TeamId);
                    }
                }

                // Remaining unassigned teams fill any Stage 3 / Stage 2 shortfall first (Global VRS order), then Stage 1
                for (int i = 0; i < managed.Count; i++)
                {
                    var rec = managed[i];
                    if (rec == null || assigned.Contains(rec.TeamId)) continue;
                    assigned.Add(rec.TeamId);
                    if (s3Records.Count < 8) s3Records.Add(rec);
                    else if (s2Records.Count < 8) s2Records.Add(rec);
                    else s1Records.Add(rec);
                }

                // Valve Rule: Within each stage, seed strictly by Global VRS descending!
                int GlobalDesc(TeamTournamentRecord a, TeamTournamentRecord b) =>
                    (b?.StartSeed ?? 0).CompareTo(a?.StartSeed ?? 0);

                s3Records.Sort(GlobalDesc);
                s2Records.Sort(GlobalDesc);
                s1Records.Sort(GlobalDesc);

                var stage3List = new Il2CppSystem.Collections.Generic.List<TeamTournamentRecord>(8);
                var stage2List = new Il2CppSystem.Collections.Generic.List<TeamTournamentRecord>(8);
                var stage1List = new Il2CppSystem.Collections.Generic.List<TeamTournamentRecord>(16);

                void PopulateStage(List<TeamTournamentRecord> src, Il2CppSystem.Collections.Generic.List<TeamTournamentRecord> dst,
                    TournamentEntryState entryState, StageType stageType, bool addHighStageSeedBonus)
                {
                    for (int i = 0; i < src.Count; i++)
                    {
                        var orig = src[i];
                        var copy = orig.Copy();
                        if (addHighStageSeedBonus)
                            copy.StartSeed = orig.StartSeed + TeamTournamentRecord.InviteSeedBase; // Matches vanilla +0x5F5E100
                        dst.Add(copy);

                        if (__instance.Participants != null && __instance.Participants.TryGetValue(orig.TeamId, out var st) && st != null)
                        {
                            st.EntryState = entryState;
                        }

                        if (string.Equals(orig.TeamId, GlobalValues.TeamId, StringComparison.Ordinal))
                        {
                            try { DataTournament.OnPlayerAdvanced?.Invoke(__instance, stageType); } catch { }
                        }
                    }
                }

                PopulateStage(s3Records, stage3List, TournamentEntryState.Stage3, StageType.Stage3, addHighStageSeedBonus: true);
                PopulateStage(s2Records, stage2List, TournamentEntryState.Stage2, StageType.Stage2, addHighStageSeedBonus: true);
                PopulateStage(s1Records, stage1List, TournamentEntryState.Stage1, StageType.Stage1, addHighStageSeedBonus: false);

                __instance.Stages.get_Item(0).AddAllParticipants(stage1List);
                __instance.Stages.get_Item(1).AddStartParticipants(stage2List);
                __instance.Stages.get_Item(2).AddStartParticipants(stage3List);

                _log?.LogInfo($"[HullRealization] MajorSeed [{__instance.Name}] complete: Stage3={s3Records.Count}, Stage2={s2Records.Count}, Stage1={s1Records.Count} (Regional quota stages + Global VRS intra-stage seeding).");
                return false;
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[HullRealization] MajorSeed prefix error, falling back to vanilla: {ex.Message}");
                return true;
            }
        }

        /// <summary>
        /// After any Major finishes, tallies the VRS regions of the 8 Playoff teams (1st-8th -> earn Stage 3 slots)
        /// and 8 Stage 3 eliminated teams (9th-16th -> earn Stage 2 slots) and saves the next Major's exact 32-slot regional quota!
        /// </summary>
        private static void OnTournamentFinishPostfix(DataTournament __instance)
        {
            try
            {
                if (__instance == null || __instance.Tier != TournamentType.Major) return;
                if (!SupplementConfig.EnableRegionalMajorQuotas.Value) return;

                if (!MajorStartRegions.TryGetValue(__instance.Id ?? "", out var startRegions) || startRegions == null)
                    CareerVrsStateStore.TryGetMajorStartRegions(__instance.Id ?? "", out startRegions);

                VrsRegion ResolveRegion(string teamId)
                {
                    if (startRegions != null && startRegions.TryGetValue(teamId, out var r))
                        return r;
                    var t = DataTeams.Get(teamId);
                    return VrsRegionClassifier.ClassifyTeam(t).Region;
                }

                var top8Ids = new HashSet<string>(StringComparer.Ordinal);
                var r9To16Ids = new HashSet<string>(StringComparer.Ordinal);

                // Primary source: exact Stages[3] (Playoff = Top 8) and Stages[2] (Stage 3 = Top 16)
                if (__instance.Stages != null && __instance.Stages.Count >= 4)
                {
                    var playoffStage = __instance.Stages.get_Item(3);
                    var stage3 = __instance.Stages.get_Item(2);

                    if (playoffStage?.Participants != null)
                    {
                        for (int i = 0; i < playoffStage.Participants.Count; i++)
                        {
                            string id = playoffStage.Participants.get_Item(i)?.TeamId;
                            if (!string.IsNullOrEmpty(id)) top8Ids.Add(id);
                        }
                    }

                    if (stage3?.Participants != null)
                    {
                        for (int i = 0; i < stage3.Participants.Count; i++)
                        {
                            string id = stage3.Participants.get_Item(i)?.TeamId;
                            if (!string.IsNullOrEmpty(id) && !top8Ids.Contains(id))
                                r9To16Ids.Add(id);
                        }
                    }
                }

                // Fallback source: FinalList places (1..8 and 9..16)
                if ((top8Ids.Count < 8 || r9To16Ids.Count < 8) && __instance.FinalList != null)
                {
                    var finals = Il2CppListHelper.ToManaged(__instance.FinalList);
                    finals.Sort((a, b) => (a?.Place ?? 99).CompareTo(b?.Place ?? 99));
                    for (int i = 0; i < finals.Count; i++)
                    {
                        var f = finals[i];
                        if (f == null || string.IsNullOrEmpty(f.TeamId)) continue;
                        if (f.Place <= 8 && top8Ids.Count < 8)
                            top8Ids.Add(f.TeamId);
                        else if (f.Place >= 9 && f.Place <= 16 && !top8Ids.Contains(f.TeamId) && r9To16Ids.Count < 8)
                            r9To16Ids.Add(f.TeamId);
                    }
                }

                if (top8Ids.Count == 0 && r9To16Ids.Count == 0) return;

                int top8Eu = 0, top8Am = 0, top8As = 0;
                foreach (string id in top8Ids)
                {
                    switch (ResolveRegion(id))
                    {
                        case VrsRegion.Europe: top8Eu++; break;
                        case VrsRegion.Americas: top8Am++; break;
                        default: top8As++; break;
                    }
                }

                int midEu = 0, midAm = 0, midAs = 0;
                foreach (string id in r9To16Ids)
                {
                    switch (ResolveRegion(id))
                    {
                        case VrsRegion.Europe: midEu++; break;
                        case VrsRegion.Americas: midAm++; break;
                        default: midAs++; break;
                    }
                }

                CareerVrsStateStore.RecordCompletedMajor(
                    __instance.Id,
                    __instance.Name,
                    GetCurrentDateSafe(),
                    top8Eu, top8Am, top8As,
                    midEu, midAm, midAs);
                InvalidateRegionalSnapshotCache();

                if (!string.IsNullOrEmpty(__instance.Id))
                {
                    ActiveMajorPlans.Remove(__instance.Id);
                    MajorStartRegions.Remove(__instance.Id);
                    CareerVrsStateStore.RemoveMajorStartRegions(__instance.Id);
                    CareerVrsStateStore.SaveIfDirty();
                }
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[HullRealization] OnTournamentFinishPostfix error: {ex.Message}");
            }
        }
    }
}
