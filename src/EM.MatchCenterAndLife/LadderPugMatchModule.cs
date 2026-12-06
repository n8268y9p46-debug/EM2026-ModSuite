using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EM.MatchCenterAndLife
{
    internal enum LadderQueueType
    {
        Cs2Premier25k = 0, // CS2 优先模式 25,000+ (Team <Captain>, CS2 Premier Red/Gold Badge)
        FaceitLevel10 = 1  // FACEIT Level 10 3000 ELO (team_<captain>, FACEIT Lvl 10 Orange Ring)
    }

    internal sealed class ActivePugSession
    {
        public CareerIdentity OwnerCareer;
        public string OwnerTeamId;
        public LadderQueueType QueueType;
        public string MatchId;
        public string PugTeamId;
        public string PugTeamName;
        public int PremierRating;
        public List<string> PugPlayerIds = new();
        public List<string> PugTeammateIds = new();
        public List<string> OriginalMainSquadIds = new();
        public List<string> OriginalIglPlayerIds = new();
        public string TempAssignedIglPlayerId = "";
        public HashSet<string> StreamerIds = new(StringComparer.OrdinalIgnoreCase);
        public List<string> StreamerNicks = new();
        public List<string> ProCameoNicks = new();
        public int ObservedOurRounds;
        public int ObservedEnemyRounds;
        public bool EnteredSimScene;

        public bool ObservedAnyRounds => ObservedOurRounds > 0 || ObservedEnemyRounds > 0;

        public bool MatchFinishedNaturally
        {
            get
            {
                int high = Math.Max(ObservedOurRounds, ObservedEnemyRounds);
                int low = Math.Min(ObservedOurRounds, ObservedEnemyRounds);
                if (high < 13) return false;
                if (high == 13) return low <= 11;
                return high - low >= 2;
            }
        }
    }

    /// <summary>
    /// Launches real in-game BO1 ladder stream matches (using TypeMatch.TRAINING via the actual
    /// match engine, zero VRS points) using the EXACT club players selected on the Broadcast page
    /// (auto-filling remaining slots with temporary 1-2* PUG teammates if fewer than 5 are selected),
    /// against dynamically generated true 1-2* high-ELO PUG enemy teams calibrated to EM2026's real
    /// 1-20 attribute scale. Automatically restores original MainSquad and purges all temporary
    /// entities cleanly on return to Career (and crash-safely on next load via LifeStateStore).
    /// </summary>
    internal static class LadderPugMatchModule
    {
        public const string PugTeamPrefix = "hull_pug_";
        public const string PugPlayerPrefix = "hull_pugp_";
        public const string PugTeammatePrefix = "hull_pugt_";

        private static readonly System.Random _rng = new();

        private static readonly (string Nick, string First, string Last, string Country)[] PugPlayerPool =
        {
            ("donk_peek", "Dmitry", "Volkov", "RU"),
            ("MirageGod", "Lukas", "Lind", "SE"),
            ("27k_Demon", "Kacper", "Nowak", "PL"),
            ("s1mple_fan", "Artem", "Koval", "UA"),
            ("xantarespeek", "Emre", "Yilmaz", "TR"),
            ("b1t_aim", "Nikita", "Sokolov", "RU"),
            ("KarriganJr", "Mads", "Jensen", "DK"),
            ("zywoo_diff", "Theo", "Moreau", "FR"),
            ("aim_botz5k", "Jonas", "Weber", "DE"),
            ("WindowLurk", "Elias", "Korhonen", "FI"),
            ("DeagleOnly", "Rafael", "Silva", "BR"),
            ("FPL_Grinder", "Ethan", "Cole", "US"),
            ("ClutchOrKick", "Chen", "Wei", "CN"),
            ("OneTapKing", "Matteo", "Rossi", "IT"),
            ("SmokeCrim", "Alex", "Petrov", "BG"),
            ("EcoFragger", "Viktor", "Horvat", "HR")
        };

        private static readonly (string Nick, string First, string Last, string Country)[] PugTeammatePool =
        {
            ("SoloQ_Hero", "Lin", "Jun", "CN"),
            ("FlashForMe", "Marek", "Kral", "CZ"),
            ("AnchorB_Site", "Oskar", "Niemi", "FI"),
            ("DropMeAwp", "Ivan", "Moroz", "RU"),
            ("NiceTryBro", "Sam", "Wright", "GB"),
            ("EntryMirage", "Lucas", "Berg", "NO"),
            ("LurkMid99", "Hugo", "Martin", "FR"),
            ("EcoWarrior", "David", "Novak", "SK")
        };

        private static ActivePugSession _activeSession;
        private static readonly Dictionary<string, string> _clonePortraitRedirect = new(StringComparer.OrdinalIgnoreCase);
        private static Sprite _premierRedSprite;
        private static Sprite _premierGoldSprite;
        private static Sprite _faceit10Sprite;
        private static bool _sweptOnLoad;
        private static float _simScorePollTimer;
        private static float _careerNoIglTimer;
        private static float _careerIglCheckTimer;

        public static string LastMatchSettlementNotice { get; private set; } = "";
        public static bool HasActivePugMatch => _activeSession != null;
        public static ActivePugSession CurrentSession => _activeSession;

        public static void ResetSessionState()
        {
            LastMatchSettlementNotice = "";
            if (_activeSession != null)
            {
                var currentId = LifeStateStore.GetCurrentCareerIdentity();
                if (!currentId.Equals(_activeSession.OwnerCareer))
                    AbandonSessionOnMainMenu();
            }
            if (_activeSession == null)
                _clonePortraitRedirect.Clear();
        }

        public static void AbandonSessionOnMainMenu()
        {
            var sess = _activeSession;
            _activeSession = null;
            _simScorePollTimer = 0f;
            _clonePortraitRedirect.Clear();
            if (sess != null)
            {
                MatchCenterPlugin.LogSource?.LogInfo(
                    $"[HullMatchCenter] Abandoned in-flight PUG session ({sess.MatchId}) on exit/career switch without mutating new career.");
                PurgeSessionEntities(sess);
            }
        }

        public static void RecordLiveRoundScore(int ourRounds, int enemyRounds)
        {
            if (_activeSession == null) return;
            if (ourRounds >= _activeSession.ObservedOurRounds)
                _activeSession.ObservedOurRounds = ourRounds;
            if (enemyRounds >= _activeSession.ObservedEnemyRounds)
                _activeSession.ObservedEnemyRounds = enemyRounds;
        }

        public static void Initialize(Harmony harmony)
        {
            try
            {
                // ImageLoader.Init is verified [OK] (RVA 0xB15030, 2912B)
                var initMethod = AccessTools.Method(typeof(ImageLoader), nameof(ImageLoader.Init),
                    new[] { typeof(string), typeof(ImageLoaderType), typeof(bool) });
                if (initMethod != null)
                {
                    harmony.Patch(initMethod, prefix: new HarmonyMethod(typeof(LadderPugMatchModule), nameof(OnImageLoaderInitPrefix)));
                    MatchCenterPlugin.LogSource?.LogInfo("[HullMatchCenter] LadderPugMatchModule hooked ImageLoader.Init for CS2 Premier / FACEIT emblems and pro clone portraits.");
                }

                var startSimMethod = AccessTools.Method(typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.StartSimulation));
                if (startSimMethod != null)
                {
                    harmony.Patch(startSimMethod, prefix: new HarmonyMethod(typeof(LadderPugMatchModule), nameof(OnPopupStartSimulationPrefix)));
                    MatchCenterPlugin.LogSource?.LogInfo("[HullMatchCenter] LadderPugMatchModule hooked PopupStartDebugMatch.StartSimulation for missing-IGL guard.");
                }
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] LadderPugMatchModule hook failed: {ex.Message}");
            }
        }

        private static void OnPopupStartSimulationPrefix()
        {
            try
            {
                if (_activeSession == null)
                    EnsureUserMainSquadHasIgl(immediate: true);
            }
            catch { }
        }

        internal static float GetLeadershipScore(DataPlayer p)
        {
            if (p == null) return -1f;
            try
            {
                float eff = p.GetEffectiveAttribute(AttributeType.Leader);
                if (eff > 0.01f) return eff;
            }
            catch { }
            try
            {
                if (p.Attributes != null)
                {
                    float raw = p.Attributes.GetValue(AttributeType.Leader);
                    if (raw > 0.01f) return raw;
                }
            }
            catch { }
            return 0f;
        }

        internal static float GetTacticScore(DataPlayer p)
        {
            if (p == null) return -1f;
            try
            {
                float eff = p.GetEffectiveAttribute(AttributeType.Tactic);
                if (eff > 0.01f) return eff;
            }
            catch { }
            try
            {
                if (p.Attributes != null)
                {
                    float raw = p.Attributes.GetValue(AttributeType.Tactic);
                    if (raw > 0.01f) return raw;
                }
            }
            catch { }
            return 0f;
        }

        private static bool IsTemporaryPugPlayerId(string id) =>
            !string.IsNullOrEmpty(id) &&
            (id.StartsWith(PugTeammatePrefix, StringComparison.OrdinalIgnoreCase) ||
             id.StartsWith(PugPlayerPrefix, StringComparison.OrdinalIgnoreCase));

        internal static DataPlayer PickHighestLeadershipPlayer(IList<DataPlayer> candidates)
        {
            if (candidates == null || candidates.Count == 0) return null;
            DataPlayer best = null;
            float bestLead = -1f;
            float bestTactic = -1f;
            float bestRating = -1f;
            bool bestIsClub = false;

            for (int i = 0; i < candidates.Count; i++)
            {
                var p = candidates[i];
                if (p == null || string.IsNullOrEmpty(p.Id)) continue;
                float lead = GetLeadershipScore(p);
                float tac = GetTacticScore(p);
                float rat = p.Rating;
                bool isClub = !IsTemporaryPugPlayerId(p.Id);

                bool better = false;
                if (best == null) better = true;
                else if (lead > bestLead + 0.05f) better = true;
                else if (Math.Abs(lead - bestLead) <= 0.05f)
                {
                    if (tac > bestTactic + 0.05f) better = true;
                    else if (Math.Abs(tac - bestTactic) <= 0.05f)
                    {
                        if (rat > bestRating + 0.05f) better = true;
                        else if (Math.Abs(rat - bestRating) <= 0.05f && isClub && !bestIsClub) better = true;
                    }
                }

                if (better)
                {
                    best = p;
                    bestLead = lead;
                    bestTactic = tac;
                    bestRating = rat;
                    bestIsClub = isClub;
                }
            }
            return best;
        }

        private static void AssignIglSafe(DataPlayer p, bool isIgl)
        {
            if (p == null) return;
            try { p.SetIGL(isIgl); } catch { }
            try
            {
                if (p.IsIGL != isIgl)
                    p.IsIGL = isIgl;
            }
            catch { }
        }

        private static List<string> SnapshotTeamIglIds(DataTeam team, List<string> extraIds = null)
        {
            var result = new List<string>(2);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void CheckId(string pid)
            {
                if (string.IsNullOrEmpty(pid) || IsTemporaryPugPlayerId(pid) || !seen.Add(pid)) return;
                try
                {
                    var pl = DataPlayers.Get(pid);
                    if (pl != null && pl.IsIGL)
                        result.Add(pid);
                }
                catch { }
            }

            try
            {
                if (team?.FullSquad != null)
                {
                    for (int i = 0; i < team.FullSquad.Count; i++)
                        CheckId(team.FullSquad.get_Item(i));
                }
                if (team?.MainSquad != null)
                {
                    for (int i = 0; i < team.MainSquad.Count; i++)
                        CheckId(team.MainSquad.get_Item(i));
                }
                if (extraIds != null)
                {
                    for (int i = 0; i < extraIds.Count; i++)
                        CheckId(extraIds[i]);
                }
            }
            catch { }

            return result;
        }

        private static void EnsureUserMainSquadHasIgl(bool immediate)
        {
            if (_activeSession != null) return;
            var st = LifeStateStore.Current;
            if (st.PendingRestoreMainSquadIds.Count > 0) return;

            var myTeam = GlobalValues.DataTeam;
            if (myTeam?.MainSquad == null || myTeam.MainSquad.Count < 5)
            {
                _careerNoIglTimer = 0f;
                return;
            }

            var starters = new List<DataPlayer>(5);
            bool hasIgl = false;
            for (int i = 0; i < myTeam.MainSquad.Count; i++)
            {
                string pid = myTeam.MainSquad.get_Item(i);
                if (string.IsNullOrEmpty(pid) || IsTemporaryPugPlayerId(pid)) continue;
                DataPlayer pl = null;
                try { pl = DataPlayers.Get(pid); } catch { }
                if (pl == null) continue;
                starters.Add(pl);
                if (pl.IsIGL) hasIgl = true;
            }

            if (starters.Count < 5 || hasIgl)
            {
                _careerNoIglTimer = 0f;
                return;
            }

            if (!immediate && _careerNoIglTimer < 1.5f)
                return;

            var best = PickHighestLeadershipPlayer(starters);
            if (best != null)
            {
                AssignIglSafe(best, true);
                _careerNoIglTimer = 0f;
                MatchCenterPlugin.LogSource?.LogInfo(
                    $"[HullMatchCenter] MainSquad had no IGL; auto-assigned IGL to {best.Nick} (Leader={GetLeadershipScore(best):F1}).");
            }
        }

        private static bool OnImageLoaderInitPrefix(ImageLoader __instance, ref string id, ImageLoaderType type)
        {
            if (string.IsNullOrEmpty(id))
                return true;

            // Redirect temporary high-ELO pro cameo clone IDs to the real pro's portrait ID without mutating the real pro.
            if (type == ImageLoaderType.PLAYER && _clonePortraitRedirect.TryGetValue(id, out string realProId) && !string.IsNullOrEmpty(realProId))
            {
                id = realProId;
                return true;
            }

            if (!id.StartsWith(PugTeamPrefix, StringComparison.OrdinalIgnoreCase))
                return true;

            try
            {
                Sprite sp = id.IndexOf("faceit", StringComparison.OrdinalIgnoreCase) >= 0
                    ? GetFaceitLevel10Sprite()
                    : (id.IndexOf("gold", StringComparison.OrdinalIgnoreCase) >= 0 ? GetPremierBadgeSprite(gold: true) : GetPremierBadgeSprite(gold: false));

                if (sp != null && __instance != null)
                {
                    __instance.SetSprite(sp);
                    if (__instance._logo != null)
                        __instance._logo.color = Color.white;
                    return false;
                }
            }
            catch { }
            return true;
        }

        public static bool LaunchRealLadderMatch(LadderQueueType queueType, List<DataPlayer> streamers, out string error)
        {
            error = null;
            List<string> originalMainIds = null;
            List<string> originalIglIds = null;
            string tempAssignedIglId = "";
            List<string> tempTeammateIds = null;
            List<string> dummyIds = null;
            DataTeam pugTeam = null;
            DataMatch createdMatch = null;
            string ownerTeamId = "";
            bool mutatedMainSquad = false;
            bool mutatedIglState = false;

            try
            {
                var myTeam = GlobalValues.DataTeam;
                if (myTeam == null)
                {
                    error = "当前不在生涯模式，无法进入天梯比赛。";
                    return false;
                }
                ownerTeamId = myTeam.Id ?? "";
                var ownerCareer = LifeStateStore.GetCurrentCareerIdentity();

                // Restore any leftover state & purge stale temporary PUG entities first
                CleanupStalePugEntities();

                // Deduplicate user-selected streamers (1 to 5 club players)
                var chosenPlayers = new List<DataPlayer>(5);
                var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var excludedNicks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (streamers != null)
                {
                    for (int i = 0; i < streamers.Count && chosenPlayers.Count < 5; i++)
                    {
                        var sp = streamers[i];
                        if (sp == null || string.IsNullOrEmpty(sp.Id) || !seenIds.Add(sp.Id)) continue;
                        chosenPlayers.Add(sp);
                        if (!string.IsNullOrEmpty(sp.Nick)) excludedNicks.Add(sp.Nick);
                    }
                }

                if (chosenPlayers.Count == 0)
                {
                    error = "请至少选择 1 名选手参与天梯直播！";
                    return false;
                }

                // Snapshot original MainSquad and persist crash-safe restore backup BEFORE swapping
                originalMainIds = new List<string>(5);
                if (myTeam.MainSquad != null)
                {
                    for (int i = 0; i < myTeam.MainSquad.Count; i++)
                    {
                        string oid = myTeam.MainSquad.get_Item(i);
                        if (!string.IsNullOrEmpty(oid) &&
                            !oid.StartsWith(PugTeammatePrefix, StringComparison.OrdinalIgnoreCase) &&
                            !oid.StartsWith(PugPlayerPrefix, StringComparison.OrdinalIgnoreCase))
                            originalMainIds.Add(oid);
                    }
                }

                // Build exact 5-man match lineup: user-selected club players + temporary 1-2* PUG teammates if < 5
                string uid = Guid.NewGuid().ToString("N").Substring(0, 8);
                var matchLineupIds = new List<string>(5);
                var lineupPlayers = new List<DataPlayer>(5);
                tempTeammateIds = new List<string>(4);
                var streamerIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var streamerNicks = new List<string>(5);
                bool hasLineupIgl = false;

                for (int i = 0; i < chosenPlayers.Count; i++)
                {
                    var cp = chosenPlayers[i];
                    matchLineupIds.Add(cp.Id);
                    lineupPlayers.Add(cp);
                    streamerIds.Add(cp.Id);
                    if (cp.IsIGL) hasLineupIgl = true;
                    if (!string.IsNullOrEmpty(cp.Nick))
                        streamerNicks.Add(cp.Nick);
                }

                if (matchLineupIds.Count < 5)
                {
                    int need = 5 - matchLineupIds.Count;
                    var tmPool = new List<(string Nick, string First, string Last, string Country)>(PugTeammatePool);
                    for (int k = 0; k < need; k++)
                    {
                        int pick = _rng.Next(tmPool.Count);
                        var info = tmPool[pick];
                        tmPool.RemoveAt(pick);

                        var tm = CreateSinglePugDummyPlayer(
                            $"{PugTeammatePrefix}{uid}_{k}",
                            myTeam.Id,
                            info,
                            isAwper: false,
                            isIgl: false);
                        DataPlayers.Add(tm);
                        tempTeammateIds.Add(tm.Id);
                        matchLineupIds.Add(tm.Id);
                        lineupPlayers.Add(tm);
                    }
                }

                // If nobody in the 5-man ladder lineup is IGL, select the player with highest Leadership attribute.
                originalIglIds = SnapshotTeamIglIds(myTeam, originalMainIds);
                DataPlayer tempIglTarget = null;
                if (!hasLineupIgl)
                {
                    tempIglTarget = PickHighestLeadershipPlayer(lineupPlayers);
                    if (tempIglTarget != null && !IsTemporaryPugPlayerId(tempIglTarget.Id))
                        tempAssignedIglId = tempIglTarget.Id;
                }

                // Create enemy PUG team (with chance of 1-2 isolated real pro cameo clones) BEFORE mutating MainSquad
                pugTeam = CreateTemporaryPugTeam(queueType, uid, myTeam.Id, excludedNicks,
                    out dummyIds, out var proCameoNicks, out int premierRating, out float avgRating);
                if (pugTeam == null)
                {
                    PurgePlayerIds(tempTeammateIds);
                    _clonePortraitRedirect.Clear();
                    error = "生成临时高分路人对手失败。";
                    return false;
                }

                // Persist original squad & IGL backup bound to ownerTeamId to disk before mutating MainSquad / IsIGL
                if (originalMainIds.Count > 0 || !string.IsNullOrEmpty(tempAssignedIglId))
                {
                    LifeStateStore.Current.PendingRestoreMainSquadTeamId = ownerTeamId;
                    LifeStateStore.Current.PendingRestoreMainSquadIds = new List<string>(originalMainIds);
                    LifeStateStore.Current.PendingRestoreIglPlayerIds = new List<string>(originalIglIds);
                    LifeStateStore.Current.PendingRevertTempIglPlayerId = tempAssignedIglId;
                    LifeStateStore.Save();
                }

                // Apply temporary IGL assignment if lineup lacked an IGL
                if (tempIglTarget != null)
                {
                    mutatedIglState = true;
                    AssignIglSafe(tempIglTarget, true);
                    MatchCenterPlugin.LogSource?.LogInfo(
                        $"[HullMatchCenter] Ladder lineup had no IGL; temporarily assigned IGL to {tempIglTarget.Nick} (Leader={GetLeadershipScore(tempIglTarget):F1}).");
                }

                // Enter rollback-armed state BEFORE clearing or mutating MainSquad
                if (myTeam.MainSquad == null)
                    myTeam.MainSquad = new Il2CppSystem.Collections.Generic.List<string>();
                mutatedMainSquad = true;
                myTeam.MainSquad.Clear();
                for (int i = 0; i < matchLineupIds.Count; i++)
                    myTeam.MainSquad.Add(matchLineupIds[i]);

                createdMatch = new DataMatch(
                    myTeam,
                    pugTeam,
                    null,
                    TypeMatch.TRAINING,
                    SeriesType.Bo1,
                    GlobalValues.CurrentDate);
                createdMatch.IsMatchOver = true;
                createdMatch.ByTechicalIssue = true;

                MatchStorage.Add(createdMatch);
                GlobalValues.TodayMatches?.Add(createdMatch);
                GlobalValues.CurrentMatch = createdMatch;

                _activeSession = new ActivePugSession
                {
                    OwnerCareer = ownerCareer,
                    OwnerTeamId = ownerTeamId,
                    QueueType = queueType,
                    MatchId = createdMatch.Id,
                    PugTeamId = pugTeam.Id,
                    PugTeamName = pugTeam.Name,
                    PremierRating = premierRating,
                    PugPlayerIds = dummyIds,
                    PugTeammateIds = tempTeammateIds,
                    OriginalMainSquadIds = originalMainIds,
                    OriginalIglPlayerIds = originalIglIds,
                    TempAssignedIglPlayerId = tempAssignedIglId,
                    StreamerIds = streamerIds,
                    StreamerNicks = streamerNicks,
                    ProCameoNicks = proCameoNicks,
                    EnteredSimScene = false
                };

                NativeShellIntegration.HideCustomPagesOnly();
                string cameoLog = proCameoNicks.Count > 0 ? $", proCameos=[{string.Join(", ", proCameoNicks)}]" : "";
                MatchCenterPlugin.LogSource?.LogInfo(
                    $"[HullMatchCenter] Launching BO1 ladder match: [{string.Join(", ", streamerNicks)}] + {tempTeammateIds.Count} PUG teammates vs '{pugTeam.Name}' ({queueType}, avgRating={avgRating:F1}{cameoLog}).");
                SceneController.Instance.LoadScene(GameState.Simulating, null);
                return true;
            }
            catch (Exception ex)
            {
                if (_activeSession != null)
                {
                    CleanupActiveSessionOnly();
                }
                else
                {
                    if (mutatedMainSquad && originalMainIds != null)
                    {
                        RestoreOriginalMainSquad(originalMainIds, ownerTeamId, originalIglIds, tempAssignedIglId);
                    }
                    else
                    {
                        if (mutatedIglState)
                            RestoreOriginalIglState(ownerTeamId, originalIglIds, tempAssignedIglId);
                        if (LifeStateStore.Current.PendingRestoreMainSquadIds.Count > 0 ||
                            LifeStateStore.Current.PendingRestoreIglPlayerIds.Count > 0 ||
                            !string.IsNullOrEmpty(LifeStateStore.Current.PendingRevertTempIglPlayerId))
                        {
                            LifeStateStore.Current.PendingRestoreMainSquadTeamId = "";
                            LifeStateStore.Current.PendingRestoreMainSquadIds.Clear();
                            LifeStateStore.Current.PendingRestoreIglPlayerIds.Clear();
                            LifeStateStore.Current.PendingRevertTempIglPlayerId = "";
                            LifeStateStore.Save();
                        }
                    }

                    if (createdMatch != null)
                    {
                        try
                        {
                            if (GlobalValues.CurrentMatch != null &&
                                string.Equals(GlobalValues.CurrentMatch.Id, createdMatch.Id, StringComparison.OrdinalIgnoreCase))
                                GlobalValues.CurrentMatch = null;
                            if (GlobalValues.TodayMatches != null)
                            {
                                for (int i = GlobalValues.TodayMatches.Count - 1; i >= 0; i--)
                                {
                                    var m = GlobalValues.TodayMatches.get_Item(i);
                                    if (m != null && m.Id == createdMatch.Id)
                                        GlobalValues.TodayMatches.RemoveAt(i);
                                }
                            }
                            MatchStorage.Remove(createdMatch.Id);
                        }
                        catch { }
                    }
                    PurgePlayerIds(tempTeammateIds);
                    PurgePlayerIds(dummyIds);
                    if (pugTeam != null && !string.IsNullOrEmpty(pugTeam.Id))
                        try { DataTeams.Remove(pugTeam.Id); } catch { }
                    _clonePortraitRedirect.Clear();
                }

                error = $"启动实战天梯失败：{ex.Message}";
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] LaunchRealLadderMatch error: {ex}");
                return false;
            }
        }

        public static void Tick()
        {
            try
            {
                bool inCareer = NativeShellIntegration.IsInCareerScene();

                if (inCareer && !_sweptOnLoad && _activeSession == null)
                {
                    _sweptOnLoad = true;
                    CleanupStalePugEntities();
                }
                else if (!inCareer)
                {
                    _sweptOnLoad = false;
                    _careerNoIglTimer = 0f;
                }

                if (_activeSession == null)
                {
                    if (inCareer)
                    {
                        float dt = Time.unscaledDeltaTime;
                        _careerNoIglTimer += dt;
                        _careerIglCheckTimer -= dt;
                        if (_careerIglCheckTimer <= 0f)
                        {
                            _careerIglCheckTimer = 0.5f;
                            EnsureUserMainSquadHasIgl(immediate: false);
                        }
                    }
                    return;
                }

                if (!inCareer)
                {
                    // If user quit straight to MainMenu (DataTeam is null and no SimulationMod exists), abandon session immediately.
                    if (GlobalValues.DataTeam == null)
                    {
                        var simCheck = UnityEngine.Object.FindObjectOfType<SimulationMod>();
                        if (simCheck == null)
                        {
                            AbandonSessionOnMainMenu();
                            return;
                        }
                    }

                    _activeSession.EnteredSimScene = true;
                    // Independently poll live round score so settlement works even when 3D danmaku overlay is turned off.
                    _simScorePollTimer -= Time.unscaledDeltaTime;
                    if (_simScorePollTimer <= 0f)
                    {
                        _simScorePollTimer = 0.45f;
                        PollActivePugRoundScoreFromSim();
                    }
                    return;
                }

                if (_activeSession.EnteredSimScene)
                    SettleAndCleanupCompletedPugMatch();
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] LadderPugMatchModule Tick error: {ex.Message}");
            }
        }

        private static void PollActivePugRoundScoreFromSim()
        {
            if (_activeSession == null) return;
            try
            {
                var sim = UnityEngine.Object.FindObjectOfType<SimulationMod>();
                if (sim == null || sim.isTestMatch || sim.autoTestingMode) return;
                if (sim.replayViewer != null && sim.replayViewer.gameObject != null && sim.replayViewer.gameObject.activeInHierarchy) return;

                var teams = sim.teams;
                var rounds = sim.liveStats?.CurrentMap?.rounds;
                if (teams == null || teams.Length < 2 || rounds == null) return;

                string myTeamId = _activeSession.OwnerTeamId ?? GlobalValues.TeamId ?? "";
                int ourIdx = (!string.IsNullOrEmpty(myTeamId) && string.Equals(teams[1]?.id, myTeamId, StringComparison.OrdinalIgnoreCase)) ? 1 : 0;
                int uScore = 0, eScore = 0;
                for (int i = 0; i < rounds.Count; i++)
                {
                    var r = rounds.get_Item(i);
                    if (r == null) continue;
                    if (r.winnerTeamNo == ourIdx) uScore++;
                    else eScore++;
                }
                RecordLiveRoundScore(uScore, eScore);
            }
            catch { }
        }

        private static void SettleAndCleanupCompletedPugMatch()
        {
            var sess = _activeSession;
            _activeSession = null;
            _simScorePollTimer = 0f;
            if (sess == null) return;

            try
            {
                // Verify we returned to the EXACT same career & club that started this ladder match!
                var currentCareer = LifeStateStore.GetCurrentCareerIdentity();
                string currentTeamId = GlobalValues.TeamId ?? "";
                bool sameOwner = sess.OwnerCareer.Equals(currentCareer) &&
                                 (string.IsNullOrEmpty(sess.OwnerTeamId) || string.Equals(sess.OwnerTeamId, currentTeamId, StringComparison.OrdinalIgnoreCase));
                if (!sameOwner)
                {
                    MatchCenterPlugin.LogSource?.LogWarning(
                        $"[HullMatchCenter] Skipped PUG settlement/restore because career changed (owner={sess.OwnerCareer}, current={currentCareer}).");
                    return;
                }

                // Restore original club MainSquad and IGL state FIRST so Roster/Home UI immediately reflects real squad
                RestoreOriginalMainSquad(sess.OriginalMainSquadIds, sess.OwnerTeamId, sess.OriginalIglPlayerIds, sess.TempAssignedIglPlayerId);

                int ourScore = 0, oppScore = 0;
                bool matchHasMapScore = false;
                try
                {
                    var m = !string.IsNullOrEmpty(sess.MatchId) ? MatchStorage.Get(sess.MatchId) : GlobalValues.CurrentMatch;
                    if (m != null)
                    {
                        ourScore = m.Team1Score;
                        oppScore = m.Team2Score;
                        matchHasMapScore = ourScore > 0 || oppScore > 0;
                    }
                }
                catch { }

                bool completed = matchHasMapScore || sess.MatchFinishedNaturally;
                string queueLabel = sess.QueueType == LadderQueueType.Cs2Premier25k
                    ? $"CS2 Premier ({sess.PremierRating:N0})"
                    : "FACEIT Level 10 (3000 ELO)";
                string lineupTag = sess.StreamerNicks.Count > 0 ? $"出战：{string.Join("/", sess.StreamerNicks)} · " : "";
                string cameoNote = sess.ProCameoNicks.Count > 0 ? $"（撞车职业哥：{string.Join(" / ", sess.ProCameoNicks)}）" : "";

                if (!completed)
                {
                    string partialScore = sess.ObservedAnyRounds ? $"（中途退出 {sess.ObservedOurRounds}:{sess.ObservedEnemyRounds}）" : "（未完赛退出）";
                    LastMatchSettlementNotice =
                        $"[实战天梯未完赛] {lineupTag}{queueLabel} vs {sess.PugTeamName}{cameoNote}{partialScore}：提前退出不计入天梯礼物与 PR 奖励（阵容已还原，临时对手已清理）";
                    LifeStateStore.AppendLog("实战天梯", LastMatchSettlementNotice);
                    MatchCenterPlugin.LogSource?.LogInfo($"[HullMatchCenter] {LastMatchSettlementNotice}");
                    return;
                }

                bool won = matchHasMapScore ? (ourScore > oppScore) : (sess.ObservedOurRounds > sess.ObservedEnemyRounds);
                int prGain = won ? _rng.Next(7, 14) : _rng.Next(4, 8);
                int gifts = won ? _rng.Next(1200, 3200) : _rng.Next(700, 1800);
                int cameoViewerBoost = sess.ProCameoNicks.Count * 4500;
                int viewers = (won ? 24000 : 16500) + cameoViewerBoost + _rng.Next(2000, 12000);
                if (sess.ProCameoNicks.Count > 0)
                {
                    prGain += 2;
                    gifts += 450 * sess.ProCameoNicks.Count;
                }

                var myTeam = GlobalValues.DataTeam;
                if (myTeam != null)
                    myTeam.OperationalBudget += gifts;

                var allPlayers = ProLifeEngine.GetUserPlayers();
                int todayStreams = 0;
                for (int i = 0; i < allPlayers.Count; i++)
                {
                    var p = allPlayers[i];
                    if (p == null || string.IsNullOrEmpty(p.Id)) continue;
                    // Match strictly by participating player ID (never by mutable/duplicate Nick)
                    if (sess.StreamerIds == null || sess.StreamerIds.Count == 0 || !sess.StreamerIds.Contains(p.Id))
                        continue;

                    p.AddPrWithinCeiling(prGain);
                    if (ProLifeEngine.HasStreamedToday(p.Id))
                    {
                        todayStreams++;
                        p.Form = Math.Max(15, p.Form - 5);
                    }
                    var rec = LifeStateStore.GetOrCreatePlayer(p.Id);
                    ProLifeEngine.UpdateAndGetRolling7DayHours(rec, LifeStateStore.GetGameDate(), 1);
                    rec.LastStreamDate = LifeStateStore.GetGameDate().ToString("yyyy-MM-dd");
                    rec.TotalSessions++;
                }

                LifeStateStore.Current.TotalStreamRevenue += gifts;

                string scoreStr = sess.ObservedAnyRounds
                    ? $"{sess.ObservedOurRounds}:{sess.ObservedEnemyRounds}"
                    : $"{ourScore}:{oppScore}";
                string fatigueNote = todayStreams > 0 ? " · 连续直播触发轻微掉状态" : "";

                LastMatchSettlementNotice =
                    $"[实战天梯结算] {lineupTag}{queueLabel} vs {sess.PugTeamName}{cameoNote} ({scoreStr})：观众峰值 {viewers:N0} · 礼物 +${gifts:N0} · PR +{prGain} · VRS +0{fatigueNote}（阵容已还原，临时对手已清理）";

                LifeStateStore.AppendLog("实战天梯", LastMatchSettlementNotice);
                MatchCenterPlugin.LogSource?.LogInfo($"[HullMatchCenter] {LastMatchSettlementNotice}");
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] PUG post-match settle error: {ex.Message}");
            }
            finally
            {
                PurgeSessionEntities(sess);
            }
        }

        private static void RestoreOriginalIglState(string expectedTeamId, List<string> originalIglIds, string tempAssignedIglId)
        {
            try
            {
                var st = LifeStateStore.Current;
                var myTeam = GlobalValues.DataTeam;
                string targetTeamId = !string.IsNullOrEmpty(expectedTeamId)
                    ? expectedTeamId
                    : st.PendingRestoreMainSquadTeamId;
                if (myTeam != null && !string.IsNullOrEmpty(targetTeamId) &&
                    !string.Equals(myTeam.Id, targetTeamId, StringComparison.OrdinalIgnoreCase))
                    return;

                var origSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var srcOrig = (originalIglIds != null && originalIglIds.Count > 0) ? originalIglIds : st.PendingRestoreIglPlayerIds;
                if (srcOrig != null)
                {
                    for (int i = 0; i < srcOrig.Count; i++)
                        if (!string.IsNullOrEmpty(srcOrig[i])) origSet.Add(srcOrig[i]);
                }

                string tempId = !string.IsNullOrEmpty(tempAssignedIglId) ? tempAssignedIglId : st.PendingRevertTempIglPlayerId;
                if (!string.IsNullOrEmpty(tempId) && !origSet.Contains(tempId))
                {
                    var tempPlayer = DataPlayers.Get(tempId);
                    if (tempPlayer != null)
                        AssignIglSafe(tempPlayer, false);
                }

                foreach (var oid in origSet)
                {
                    var origPlayer = DataPlayers.Get(oid);
                    if (origPlayer != null)
                        AssignIglSafe(origPlayer, true);
                }
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] RestoreOriginalIglState warning: {ex.Message}");
            }
        }

        private static bool RestoreOriginalMainSquad(
            List<string> originalIds,
            string expectedTeamId,
            List<string> originalIglIds = null,
            string tempAssignedIglId = null)
        {
            try
            {
                var st = LifeStateStore.Current;
                bool usingPersisted = originalIds == null || originalIds.Count == 0;
                var idsToRestore = usingPersisted ? st.PendingRestoreMainSquadIds : originalIds;
                string targetTeamId = !string.IsNullOrEmpty(expectedTeamId)
                    ? expectedTeamId
                    : st.PendingRestoreMainSquadTeamId;

                var myTeam = GlobalValues.DataTeam;
                if (myTeam == null)
                    return false;

                // Never overwrite a different club's MainSquad with another career's restore record.
                if (!string.IsNullOrEmpty(targetTeamId) && !string.Equals(myTeam.Id, targetTeamId, StringComparison.OrdinalIgnoreCase))
                {
                    MatchCenterPlugin.LogSource?.LogWarning(
                        $"[HullMatchCenter] Skipped MainSquad restore: expected team '{targetTeamId}', current team '{myTeam.Id}'.");
                    return false;
                }

                if (idsToRestore == null || idsToRestore.Count == 0)
                {
                    RestoreOriginalIglState(targetTeamId, originalIglIds, tempAssignedIglId);
                    if (st.PendingRestoreIglPlayerIds.Count > 0 || !string.IsNullOrEmpty(st.PendingRevertTempIglPlayerId))
                    {
                        st.PendingRestoreMainSquadTeamId = "";
                        st.PendingRestoreIglPlayerIds.Clear();
                        st.PendingRevertTempIglPlayerId = "";
                        LifeStateStore.Save();
                    }
                    return false;
                }

                var validIds = new List<string>(idsToRestore.Count);
                for (int i = 0; i < idsToRestore.Count; i++)
                {
                    string pid = idsToRestore[i];
                    if (!string.IsNullOrEmpty(pid) && DataPlayers.Get(pid) != null)
                        validIds.Add(pid);
                }
                if (validIds.Count == 0)
                    return false;

                RestoreOriginalIglState(targetTeamId, originalIglIds, tempAssignedIglId);

                if (myTeam.MainSquad == null)
                    myTeam.MainSquad = new Il2CppSystem.Collections.Generic.List<string>();
                myTeam.MainSquad.Clear();
                for (int i = 0; i < validIds.Count; i++)
                    myTeam.MainSquad.Add(validIds[i]);
                try { myTeam.RaiseMainSquadChanged(); } catch { }

                // Only clear crash-recovery persistence when ALL expected players were resolved and restored!
                bool fullRestore = validIds.Count == idsToRestore.Count && myTeam.MainSquad.Count == idsToRestore.Count;
                if (fullRestore &&
                    (st.PendingRestoreMainSquadIds.Count > 0 || st.PendingRestoreIglPlayerIds.Count > 0 || !string.IsNullOrEmpty(st.PendingRevertTempIglPlayerId)))
                {
                    st.PendingRestoreMainSquadTeamId = "";
                    st.PendingRestoreMainSquadIds.Clear();
                    st.PendingRestoreIglPlayerIds.Clear();
                    st.PendingRevertTempIglPlayerId = "";
                    LifeStateStore.Save();
                }
                return fullRestore;
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] RestoreOriginalMainSquad warning: {ex.Message}");
                return false;
            }
        }

        private static DataTeam CreateTemporaryPugTeam(
            LadderQueueType queueType,
            string uid,
            string myTeamId,
            HashSet<string> excludedNicks,
            out List<string> playerIds,
            out List<string> proCameoNicks,
            out int premierRating,
            out float avgRating)
        {
            playerIds = new List<string>(5);
            proCameoNicks = new List<string>(2);
            avgRating = 0f;
            premierRating = queueType == LadderQueueType.Cs2Premier25k
                ? _rng.Next(25100, 31400)
                : 3000 + _rng.Next(50, 480);

            bool isGoldPremier = queueType == LadderQueueType.Cs2Premier25k && premierRating >= 30000;
            string tag = queueType == LadderQueueType.FaceitLevel10
                ? "faceit"
                : (isGoldPremier ? "premier_gold" : "premier_red");
            string teamId = $"{PugTeamPrefix}{tag}_{uid}";

            // High-ELO CS2 Premier 25k+ & FACEIT Level 10 chance of bumping into 1-2 isolated real pro clones.
            double proRoll = _rng.NextDouble();
            int targetProCount = proRoll < 0.20 ? 2 : (proRoll < 0.65 ? 1 : 0);
            var cameoSources = targetProCount > 0
                ? PickNonUserProCandidates(myTeamId, excludedNicks, targetProCount)
                : new List<DataPlayer>();

            var usedNicks = new HashSet<string>(excludedNicks ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < cameoSources.Count; i++)
                if (!string.IsNullOrEmpty(cameoSources[i].Nick)) usedNicks.Add(cameoSources[i].Nick);

            var pool = new List<(string Nick, string First, string Last, string Country)>(PugPlayerPool.Length);
            for (int i = 0; i < PugPlayerPool.Length; i++)
                if (!usedNicks.Contains(PugPlayerPool[i].Nick)) pool.Add(PugPlayerPool[i]);

            int dummyCount = Math.Max(0, 5 - cameoSources.Count);
            var chosenDummies = new List<(string Nick, string First, string Last, string Country)>(dummyCount);
            for (int i = 0; i < dummyCount && pool.Count > 0; i++)
            {
                int idx = _rng.Next(pool.Count);
                chosenDummies.Add(pool[idx]);
                pool.RemoveAt(idx);
            }

            string captainNick = cameoSources.Count > 0 ? cameoSources[0].Nick : chosenDummies[0].Nick;
            string captainCountry = cameoSources.Count > 0 ? (cameoSources[0].Country ?? "EU") : chosenDummies[0].Country;
            string teamName = queueType == LadderQueueType.Cs2Premier25k
                ? $"Team {captainNick}"
                : $"team_{captainNick.ToLowerInvariant()}";

            var team = new DataTeam();
            team.Id = teamId;
            team.Name = teamName;
            team.Nick = teamName;
            team.Country = captainCountry;
            team.HexColor = queueType == LadderQueueType.FaceitLevel10
                ? "#FF5500"
                : (isGoldPremier ? "#F5B82E" : "#E53945");
            team.AltHexColor = "#141630";
            team.LogoKey = teamId;
            team.StartERS = 260f;
            team.Rating = 6.5f;
            team.OperationalBudget = 1000;
            team.StartBudget = 1000;

            try
            {
                if (GlobalValues.DataTeam?.Kit != null)
                    team.Kit = GlobalValues.DataTeam.Kit;
                else
                    team.Kit = new DataTeamKit();
            }
            catch { }

            try
            {
                float maxObserved = 1f;
                var userMaps = GlobalValues.DataTeam?.MapTraining;
                if (userMaps != null && GlobalValues.AllMaps != null)
                {
                    for (int i = 0; i < GlobalValues.AllMaps.Length; i++)
                    {
                        var mt = GlobalValues.AllMaps[i];
                        if (userMaps.ContainsKey(mt))
                            maxObserved = Math.Max(maxObserved, userMaps.get_Item(mt));
                    }
                }
                bool isPercentScale = maxObserved > 2.5f;

                if (team.MapTraining == null)
                    team.MapTraining = new Il2CppSystem.Collections.Generic.Dictionary<MapType, float>();
                var maps = GlobalValues.AllMaps;
                if (maps != null)
                {
                    for (int i = 0; i < maps.Length; i++)
                    {
                        float val = isPercentScale
                            ? 14f + (float)_rng.NextDouble() * 14f
                            : 0.14f + (float)_rng.NextDouble() * 0.16f;
                        team.MapTraining.set_Item(maps[i], val);
                    }
                }
            }
            catch { }

            try
            {
                if (team.MainSquad == null) team.MainSquad = new Il2CppSystem.Collections.Generic.List<string>();
                if (team.FullSquad == null) team.FullSquad = new Il2CppSystem.Collections.Generic.List<string>();
            }
            catch { }

            float ratingSum = 0f;
            int slot = 0;
            bool hasAwper = false;
            var enemyPlayers = new List<DataPlayer>(5);

            // 1. Spawn temporary isolated clones of selected non-user real pros (identical nick & portrait, zero impact on real pro/team)
            for (int i = 0; i < cameoSources.Count && slot < 5; i++)
            {
                var srcPro = cameoSources[i];
                var clone = CreateProCameoClonePlayer($"{PugPlayerPrefix}{uid}_{slot}", teamId, srcPro, assignIgl: false);
                if (clone.MainRole == PlayerMainRole.AWPer) hasAwper = true;

                ratingSum += clone.Rating;
                DataPlayers.Add(clone);
                team.MainSquad.Add(clone.Id);
                team.FullSquad.Add(clone.Id);
                playerIds.Add(clone.Id);
                enemyPlayers.Add(clone);
                if (!string.IsNullOrEmpty(clone.Nick))
                    proCameoNicks.Add(clone.Nick);
                slot++;
            }

            // 2. Fill remaining enemy PUG slots with calibrated 1-2* high-ELO puggers
            for (int i = 0; i < chosenDummies.Count && slot < 5; i++)
            {
                bool makeAwp = !hasAwper && (i == 1 || (i == 0 && chosenDummies.Count == 1));
                var p = CreateSinglePugDummyPlayer(
                    $"{PugPlayerPrefix}{uid}_{slot}",
                    teamId,
                    chosenDummies[i],
                    isAwper: makeAwp,
                    isIgl: false);
                if (makeAwp) hasAwper = true;

                ratingSum += p.Rating;
                DataPlayers.Add(p);
                team.MainSquad.Add(p.Id);
                team.FullSquad.Add(p.Id);
                playerIds.Add(p.Id);
                enemyPlayers.Add(p);
                slot++;
            }

            // Ensure enemy PUG team always has an active IGL (existing pro IGL or highest Leadership).
            DataPlayer enemyIgl = null;
            for (int i = 0; i < enemyPlayers.Count; i++)
            {
                if (enemyPlayers[i].IsIGL) { enemyIgl = enemyPlayers[i]; break; }
            }
            if (enemyIgl == null)
            {
                enemyIgl = PickHighestLeadershipPlayer(enemyPlayers);
                if (enemyIgl != null) AssignIglSafe(enemyIgl, true);
            }

            avgRating = playerIds.Count > 0 ? ratingSum / playerIds.Count : 6.0f;
            team.Rating = avgRating;
            team.StartIGLId = enemyIgl != null ? enemyIgl.Id : (playerIds.Count > 0 ? playerIds[0] : "");
            DataTeams.Add(team);
            return team;
        }

        private static List<DataPlayer> PickNonUserProCandidates(string myTeamId, HashSet<string> excludedNicks, int count)
        {
            var picked = new List<DataPlayer>(count);
            try
            {
                var allPlayers = DataPlayers.List?.TryCast<Il2CppSystem.Collections.Generic.List<DataPlayer>>();
                if (allPlayers == null || allPlayers.Count == 0) return picked;

                var elitePool = new List<DataPlayer>();
                var generalPool = new List<DataPlayer>();

                for (int i = 0; i < allPlayers.Count; i++)
                {
                    var p = allPlayers.get_Item(i);
                    if (p == null || p.Retired || string.IsNullOrEmpty(p.Id) || string.IsNullOrEmpty(p.Nick)) continue;
                    if (p.Id.StartsWith(PugPlayerPrefix, StringComparison.OrdinalIgnoreCase) ||
                        p.Id.StartsWith(PugTeammatePrefix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (string.IsNullOrEmpty(p.TeamId)) continue;
                    if (!string.IsNullOrEmpty(myTeamId) && string.Equals(p.TeamId, myTeamId, StringComparison.OrdinalIgnoreCase)) continue;
                    if (DataTeam.IsOwnedByUser(p.TeamId)) continue;
                    if (excludedNicks != null && excludedNicks.Contains(p.Nick)) continue;

                    DataTeam proTeam = null;
                    try { proTeam = DataTeams.Get(p.TeamId); } catch { }
                    if (proTeam == null || proTeam.IsDisbanded) continue;

                    bool isElite = p.Rating >= 12.0f || proTeam.ERS >= 950f;
                    if (isElite) elitePool.Add(p);
                    else generalPool.Add(p);
                }

                var primaryPool = elitePool.Count > 0 ? elitePool : generalPool;
                var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                // If picking 2 pros, 40% chance they are duo-queuing from the same real club for authentic FPL/Premier flavor!
                if (count >= 2 && primaryPool.Count >= 2 && _rng.NextDouble() < 0.40)
                {
                    var first = primaryPool[_rng.Next(primaryPool.Count)];
                    picked.Add(first);
                    usedIds.Add(first.Id);
                    var sameClub = primaryPool.FindAll(x =>
                        x != null && !usedIds.Contains(x.Id) &&
                        string.Equals(x.TeamId, first.TeamId, StringComparison.OrdinalIgnoreCase));
                    if (sameClub.Count > 0)
                    {
                        var second = sameClub[_rng.Next(sameClub.Count)];
                        picked.Add(second);
                        usedIds.Add(second.Id);
                    }
                }

                int guard = 0;
                while (picked.Count < count && primaryPool.Count > picked.Count && guard++ < 40)
                {
                    var cand = primaryPool[_rng.Next(primaryPool.Count)];
                    if (cand != null && usedIds.Add(cand.Id))
                        picked.Add(cand);
                }

                // If elitePool had fewer unique pros than count, top up from generalPool cleanly.
                guard = 0;
                while (picked.Count < count && generalPool.Count > 0 && guard++ < 40)
                {
                    var cand = generalPool[_rng.Next(generalPool.Count)];
                    if (cand != null && usedIds.Add(cand.Id))
                        picked.Add(cand);
                }
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] PickNonUserProCandidates warning: {ex.Message}");
            }
            return picked;
        }

        private static readonly AttributeType[] CloneableAttributes =
        {
            AttributeType.Skill,
            AttributeType.Rifle,
            AttributeType.Awp,
            AttributeType.Pistol,
            AttributeType.Grenades,
            AttributeType.Reaction,
            AttributeType.Eyesight,
            AttributeType.Clutch,
            AttributeType.Creativity,
            AttributeType.Tactic,
            AttributeType.Leader,
            AttributeType.Teamwork,
            AttributeType.StressResistance,
            AttributeType.Productivity,
            AttributeType.Morale,
            AttributeType.Loyalty,
            AttributeType.Conflict,
            AttributeType.Strength,
            AttributeType.Endurance,
            AttributeType.Fitness,
            AttributeType.Immunity
        };

        /// <summary>
        /// Creates a completely isolated temporary DataPlayer clone matching a real non-user pro's
        /// Nick, Name, Surname, Country, portrait (via PhotoKey + ImageLoader ID redirect), role,
        /// and mechanical attributes without ever mutating the real DataPlayer or their club.
        /// </summary>
        private static DataPlayer CreateProCameoClonePlayer(string cloneId, string pugTeamId, DataPlayer src, bool assignIgl)
        {
            var p = new DataPlayer(true);
            p.Id = cloneId;
            p.Nick = src.Nick;
            p.Name = src.Name ?? "";
            p.Surname = src.Surname ?? "";
            p.Country = src.Country ?? "EU";
            p.TeamId = pugTeamId;
            p.IsMale = src.IsMale;
            p.FromFaceIt = false;
            p.BirthDate = src.BirthDate;
            p.PhotoKey = !string.IsNullOrEmpty(src.PhotoKey) ? src.PhotoKey : src.Id;
            p.IsCustomPhoto = src.IsCustomPhoto;
            p.Form = Math.Clamp(src.Form, 62, 95);
            p._prRating = src._prRating;

            p.SetMainRole(src.MainRole);
            p.SetSecondaryRole(src.SecondaryRole);
            if (assignIgl || src.IsIGL) p.SetIGL(true);

            EnsurePlayerSubObjects(p);

            if (p.Attributes != null && src.Attributes != null)
            {
                for (int i = 0; i < CloneableAttributes.Length; i++)
                {
                    var attr = CloneableAttributes[i];
                    try
                    {
                        float val = src.Attributes.GetValue(attr);
                        if (val <= 0.1f) val = 8.0f;
                        // Slightly soften team-play macro in uncoordinated PUG lobbies while preserving real aim/AWP/reaction
                        if (attr == AttributeType.Tactic || attr == AttributeType.Teamwork)
                            val *= 0.85f;
                        p.Attributes.SetValue(attr, Mathf.Clamp(val, 1.5f, 20.0f), true, true);
                    }
                    catch { }
                }
            }

            try { p.SetAuthoredPotential(Mathf.Clamp(src.Potential, 0.30f, 0.99f)); } catch { }
            try { p.Initialize(); } catch { }

            // Register portrait redirect so ImageLoader.Init(cloneId, PLAYER) transparently loads the real pro's exact face
            _clonePortraitRedirect[cloneId] = src.Id;
            return p;
        }

        private static DataPlayer CreateSinglePugDummyPlayer(
            string playerId,
            string teamId,
            (string Nick, string First, string Last, string Country) info,
            bool isAwper,
            bool isIgl)
        {
            var p = new DataPlayer(true);
            p.Id = playerId;
            p.Nick = info.Nick;
            p.Name = info.First;
            p.Surname = info.Last;
            p.Country = info.Country;
            p.TeamId = teamId;
            p.IsMale = true;
            p.FromFaceIt = true;
            p.BirthDate = new Il2CppSystem.DateTime(_rng.Next(1999, 2007), _rng.Next(1, 13), _rng.Next(1, 28));
            p.Form = _rng.Next(45, 62);
            p._prRating = _rng.Next(3, 12);

            p.SetMainRole(isAwper ? PlayerMainRole.AWPer : PlayerMainRole.Rifler);
            p.SetSecondaryRole(isIgl ? PlayerSecondaryRole.Support : PlayerSecondaryRole.None);
            if (isIgl) p.SetIGL(true);

            EnsurePlayerSubObjects(p);

            // True 1-2 star high-ELO pugger attributes on EM2026's real [1.0 .. 20.0] scale
            float rawAim = 5.6f + (float)_rng.NextDouble() * 2.4f;
            float pugMacro = 3.0f + (float)_rng.NextDouble() * 2.2f;
            float physBase = 6.5f + (float)_rng.NextDouble() * 2.5f;

            if (p.Attributes != null)
            {
                SetAttr(p, AttributeType.Skill, rawAim);
                SetAttr(p, AttributeType.Rifle, isAwper ? rawAim - 1.2f : rawAim + 0.3f);
                SetAttr(p, AttributeType.Awp, isAwper ? rawAim + 0.8f : Math.Max(2.5f, pugMacro - 0.5f));
                SetAttr(p, AttributeType.Pistol, rawAim - 0.5f);
                SetAttr(p, AttributeType.Reaction, rawAim + 0.4f);
                SetAttr(p, AttributeType.Eyesight, rawAim - 0.2f);
                SetAttr(p, AttributeType.Clutch, pugMacro + 0.8f);
                SetAttr(p, AttributeType.Creativity, pugMacro + 0.6f);
                SetAttr(p, AttributeType.Grenades, pugMacro);
                SetAttr(p, AttributeType.Tactic, pugMacro - 0.4f);
                SetAttr(p, AttributeType.Leader, isIgl ? pugMacro + 1.4f : Math.Max(2.0f, pugMacro - 1.0f));
                SetAttr(p, AttributeType.Teamwork, pugMacro);
                SetAttr(p, AttributeType.StressResistance, pugMacro + 0.8f);
                SetAttr(p, AttributeType.Productivity, 5.5f + (float)_rng.NextDouble() * 2.0f);
                SetAttr(p, AttributeType.Morale, 10.0f + (float)_rng.NextDouble() * 2.5f);
                SetAttr(p, AttributeType.Loyalty, 8.0f);
                SetAttr(p, AttributeType.Conflict, 7.5f + (float)_rng.NextDouble() * 2.5f);
                SetAttr(p, AttributeType.Strength, physBase);
                SetAttr(p, AttributeType.Endurance, physBase);
                SetAttr(p, AttributeType.Fitness, physBase + 0.5f);
                SetAttr(p, AttributeType.Immunity, physBase + 1.5f);
            }

            try { p.SetAuthoredPotential(0.32f); } catch { }
            try { p.Initialize(); } catch { }
            return p;
        }

        private static void EnsurePlayerSubObjects(DataPlayer p)
        {
            if (p == null) return;
            try
            {
                if (p.Contract == null)
                {
                    p.Contract = new MemberContract(p);
                    p.Contract.IsContract = false;
                }
                p.Contract.UserId = p.Id;
                try { p.Contract.Initialize(p); } catch { }
            }
            catch { }

            try
            {
                if (p.MentalStatus == null || p.PhysicalStatus == null)
                    p.CreateHealthStatus();
                if (p.MentalStatus == null)
                    p.MentalStatus = new MentalStatus();
                if (p.PhysicalStatus == null)
                    p.PhysicalStatus = new PhysicalStatus(p);
                try { p.PhysicalStatus.Initialize(p); } catch { }
            }
            catch { }

            try
            {
                if (p.Attributes == null)
                    p.FillAttributes();
            }
            catch { }
        }

        private static void SetAttr(DataPlayer p, AttributeType attr, float val)
        {
            try { p.Attributes.SetValue(attr, Mathf.Clamp(val, 1.5f, 11.0f), true, true); }
            catch { }
        }

        private static void CleanupActiveSessionOnly()
        {
            if (_activeSession == null) return;
            var s = _activeSession;
            _activeSession = null;
            _simScorePollTimer = 0f;
            RestoreOriginalMainSquad(s.OriginalMainSquadIds, s.OwnerTeamId, s.OriginalIglPlayerIds, s.TempAssignedIglPlayerId);
            PurgeSessionEntities(s);
        }

        private static void PurgePlayerIds(List<string> ids)
        {
            if (ids == null) return;
            for (int i = 0; i < ids.Count; i++)
                try { DataPlayers.Remove(ids[i]); } catch { }
        }

        private static void PurgeSessionEntities(ActivePugSession sess)
        {
            if (sess == null) return;
            try
            {
                if (GlobalValues.CurrentMatch != null &&
                    ((!string.IsNullOrEmpty(sess.MatchId) && string.Equals(GlobalValues.CurrentMatch.Id, sess.MatchId, StringComparison.OrdinalIgnoreCase)) ||
                     (!string.IsNullOrEmpty(sess.PugTeamId) && string.Equals(GlobalValues.CurrentMatch.Team2Id, sess.PugTeamId, StringComparison.OrdinalIgnoreCase))))
                {
                    GlobalValues.CurrentMatch = null;
                }

                if (!string.IsNullOrEmpty(sess.MatchId))
                {
                    if (GlobalValues.TodayMatches != null)
                    {
                        for (int i = GlobalValues.TodayMatches.Count - 1; i >= 0; i--)
                        {
                            var m = GlobalValues.TodayMatches.get_Item(i);
                            if (m != null && (m.Id == sess.MatchId || m.Team2Id == sess.PugTeamId))
                                GlobalValues.TodayMatches.RemoveAt(i);
                        }
                    }
                    MatchStorage.Remove(sess.MatchId);
                }

                PurgePlayerIds(sess.PugTeammateIds);
                PurgePlayerIds(sess.PugPlayerIds);

                if (!string.IsNullOrEmpty(sess.PugTeamId))
                    DataTeams.Remove(sess.PugTeamId);

                _clonePortraitRedirect.Clear();
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] PurgeSessionEntities warning: {ex.Message}");
            }
        }

        private static void CleanupStalePugEntities()
        {
            try
            {
                _clonePortraitRedirect.Clear();
                var myTeam = GlobalValues.DataTeam;

                // First restore user's original MainSquad / IGL state if a previous ladder match exited abnormally for THIS team
                var st = LifeStateStore.Current;
                if (st.PendingRestoreMainSquadIds.Count > 0 || st.PendingRestoreIglPlayerIds.Count > 0 || !string.IsNullOrEmpty(st.PendingRevertTempIglPlayerId))
                    RestoreOriginalMainSquad(null, myTeam?.Id);

                // Clear any ghost CurrentMatch or TodayMatches pointing to temporary PUG teams
                if (GlobalValues.CurrentMatch != null &&
                    !string.IsNullOrEmpty(GlobalValues.CurrentMatch.Team2Id) &&
                    GlobalValues.CurrentMatch.Team2Id.StartsWith(PugTeamPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    string staleMid = GlobalValues.CurrentMatch.Id;
                    GlobalValues.CurrentMatch = null;
                    if (!string.IsNullOrEmpty(staleMid))
                        try { MatchStorage.Remove(staleMid); } catch { }
                }

                if (GlobalValues.TodayMatches != null)
                {
                    for (int i = GlobalValues.TodayMatches.Count - 1; i >= 0; i--)
                    {
                        var m = GlobalValues.TodayMatches.get_Item(i);
                        if (m != null && !string.IsNullOrEmpty(m.Team2Id) &&
                            m.Team2Id.StartsWith(PugTeamPrefix, StringComparison.OrdinalIgnoreCase))
                        {
                            string mid = m.Id;
                            GlobalValues.TodayMatches.RemoveAt(i);
                            if (!string.IsNullOrEmpty(mid))
                                try { MatchStorage.Remove(mid); } catch { }
                        }
                    }
                }

                // Also defensively strip any temp teammate IDs from MainSquad if still present
                if (myTeam?.MainSquad != null)
                {
                    for (int i = myTeam.MainSquad.Count - 1; i >= 0; i--)
                    {
                        string id = myTeam.MainSquad.get_Item(i);
                        if (!string.IsNullOrEmpty(id) &&
                            (id.StartsWith(PugTeammatePrefix, StringComparison.OrdinalIgnoreCase) ||
                             id.StartsWith(PugPlayerPrefix, StringComparison.OrdinalIgnoreCase)))
                            myTeam.MainSquad.RemoveAt(i);
                    }
                }

                var teams = DataTeams.List?.TryCast<Il2CppSystem.Collections.Generic.List<DataTeam>>();
                if (teams != null)
                {
                    var staleTeams = new List<string>();
                    for (int i = 0; i < teams.Count; i++)
                    {
                        var t = teams.get_Item(i);
                        if (t != null && !string.IsNullOrEmpty(t.Id) && t.Id.StartsWith(PugTeamPrefix, StringComparison.OrdinalIgnoreCase))
                            staleTeams.Add(t.Id);
                    }
                    for (int i = 0; i < staleTeams.Count; i++)
                        DataTeams.Remove(staleTeams[i]);
                }

                var players = DataPlayers.List?.TryCast<Il2CppSystem.Collections.Generic.List<DataPlayer>>();
                if (players != null)
                {
                    var stalePlayers = new List<string>();
                    for (int i = 0; i < players.Count; i++)
                    {
                        var p = players.get_Item(i);
                        if (p != null && !string.IsNullOrEmpty(p.Id) &&
                            (p.Id.StartsWith(PugPlayerPrefix, StringComparison.OrdinalIgnoreCase) ||
                             p.Id.StartsWith(PugTeammatePrefix, StringComparison.OrdinalIgnoreCase)))
                            stalePlayers.Add(p.Id);
                    }
                    for (int i = 0; i < stalePlayers.Count; i++)
                        DataPlayers.Remove(stalePlayers[i]);
                }
            }
            catch { }
        }

        // =====================================================================
        // AUTHENTIC CS2 PREMIER & FACEIT LEVEL 10 PROCEDURAL EMBLEMS (128x128)
        // =====================================================================
        public static Sprite GetPremierBadgeSprite(bool gold)
        {
            if (gold && _premierGoldSprite != null) return _premierGoldSprite;
            if (!gold && _premierRedSprite != null) return _premierRedSprite;

            const int s = 128;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color32[s * s];

            Color primary = gold ? new Color(0.96f, 0.74f, 0.16f, 1f) : new Color(0.90f, 0.22f, 0.26f, 1f);
            Color deep = gold ? new Color(0.42f, 0.28f, 0.04f, 1f) : new Color(0.36f, 0.06f, 0.10f, 1f);
            Color darkCore = new Color(0.08f, 0.09f, 0.16f, 1f);

            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float nx = x / (float)(s - 1);
                    float ny = y / (float)(s - 1);

                    float skew = (ny - 0.5f) * 0.18f;
                    float sx = nx - skew;
                    bool inside = sx >= 0.10f && sx <= 0.90f && ny >= 0.24f && ny <= 0.76f;
                    if (!inside)
                    {
                        px[y * s + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    Color col = Color.Lerp(deep, darkCore, 0.55f);

                    if ((sx >= 0.12f && sx <= 0.19f) || (sx >= 0.22f && sx <= 0.27f))
                        col = primary;
                    else if (ny >= 0.71f || ny <= 0.29f || sx >= 0.86f)
                        col = primary;
                    else if (sx >= 0.34f && sx <= 0.80f && ny >= 0.43f && ny <= 0.57f)
                    {
                        bool segment = ((int)((sx - 0.34f) * 18f) % 2) == 0;
                        col = segment ? Color.Lerp(primary, Color.white, 0.65f) : Color.Lerp(deep, primary, 0.4f);
                    }

                    px[y * s + x] = col;
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;

            var sp = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
            if (gold) _premierGoldSprite = sp;
            else _premierRedSprite = sp;
            return sp;
        }

        public static Sprite GetFaceitLevel10Sprite()
        {
            if (_faceit10Sprite != null) return _faceit10Sprite;

            const int s = 128;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color32[s * s];

            Color orange = new Color(1.0f, 0.33f, 0.0f, 1f);
            Color dark = new Color(0.09f, 0.09f, 0.11f, 1f);
            Color white = Color.white;

            float half = s * 0.5f;
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);

                    if (r > 0.92f)
                    {
                        px[y * s + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    Color col = dark;
                    float angle = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                    bool inBottomGap = angle > -115f && angle < -65f;
                    if (r >= 0.72f && r <= 0.90f && !inBottomGap)
                        col = orange;

                    if (DrawDigitOne(dx + 0.25f, dy) || DrawDigitZero(dx - 0.18f, dy))
                        col = white;

                    px[y * s + x] = col;
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;

            _faceit10Sprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
            return _faceit10Sprite;
        }

        private static bool DrawDigitOne(float x, float y)
        {
            if (Mathf.Abs(x) < 0.075f && y >= -0.34f && y <= 0.34f) return true;
            if (x >= -0.18f && x <= 0f && y >= 0.18f && y <= 0.32f && Mathf.Abs((y - 0.32f) - x * 0.7f) < 0.08f) return true;
            return false;
        }

        private static bool DrawDigitZero(float x, float y)
        {
            float ex = x / 0.22f;
            float ey = y / 0.34f;
            float d = Mathf.Sqrt(ex * ex + ey * ey);
            return d <= 1.0f && d >= 0.52f;
        }
    }
}
