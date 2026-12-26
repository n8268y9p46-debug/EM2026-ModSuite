using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

namespace EM.ClubAndTourneySuite
{
    /// <summary>
    /// Injects custom free-agent player Andrea Kimi Antonelli ("Kimi") and syncs
    /// PlayerOverview Age and Biography birth dates with DataUser.BirthDate.
    /// </summary>
    public static class CustomPlayersAndBioSyncModule
    {
        public const string AntonelliId = "custom_player_kimi_antonelli";
        public const string TaiwanMarekId = "custom_player_tw_marek";
        public const string TaiwanFlykingId = "custom_player_tw_flykingjve";
        public const string TaiwanCrazyFaceId = "custom_player_tw_crazyface";
        public const string TaiwanCedrikId = "custom_player_tw_cedrik";
        public const string MacauHyperId = "custom_player_mo_hyper";
        public const string MacauRimziId = "custom_player_mo_rimzi";
        public const string MacauAd9nId = "custom_player_mo_ad9n";
        public const string MacauAk1noameId = "custom_player_mo_ak1noame";

        private static ManualLogSource _log;
        private static PlayerOverview _activeOverview;
        private static string _trackedPlayerId;
        private static DateTime _trackedBirthDate;
        private static readonly Dictionary<string, Sprite> _portraitCache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, (RectTransform rect, string playerId)> _homeMemberClickTargets = new();
        private static readonly Dictionary<string, string> _workshopPlayerIndex = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _workshopStaffIndex = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, List<string>> _workshopTeamIndex = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _reportedTeamLogos = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _badTeamLogoFiles = new(StringComparer.OrdinalIgnoreCase);
        private static bool _workshopIndexed;
        private static bool _teamLogosAudited;

        private static readonly string[] EnglishMonths =
        {
            "", "January", "February", "March", "April", "May", "June",
            "July", "August", "September", "October", "November", "December"
        };

        // Matches: "born January 30, 2008" / "born 30 January 2008" / "born in 2008" / "born 2008-01-30"
        private static readonly Regex RxEnBornMonthDayYear = new(
            @"(?<prefix>\bborn(?:\s+on)?\s+)(?:January|February|March|April|May|June|July|August|September|October|November|December)\s+\d{1,2},?\s+\d{4}",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RxEnBornDayMonthYear = new(
            @"(?<prefix>\bborn(?:\s+on)?\s+)\d{1,2}\s+(?:January|February|March|April|May|June|July|August|September|October|November|December),?\s+\d{4}",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RxEnBornIso = new(
            @"(?<prefix>\bborn(?:\s+on)?\s+)\d{4}-\d{1,2}-\d{1,2}",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RxEnBornYear = new(
            @"(?<prefix>\bborn\s+in\s+)\d{4}\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Matches Chinese: "生于 2006年8月25日" / "出生于2006年8月25日" / "2006年8月25日出生" / "生于2006年"
        private static readonly Regex RxZhBornPrefixFull = new(
            @"(?<prefix>(?:出)?生于\s*)\d{4}\s*年\s*\d{1,2}\s*月\s*\d{1,2}\s*日",
            RegexOptions.Compiled);

        private static readonly Regex RxZhBornSuffixFull = new(
            @"\d{4}\s*年\s*\d{1,2}\s*月\s*\d{1,2}\s*日(?<suffix>\s*出生)",
            RegexOptions.Compiled);

        private static readonly Regex RxZhBornPrefixYear = new(
            @"(?<prefix>(?:出)?生于\s*)\d{4}\s*年(?!\s*\d)",
            RegexOptions.Compiled);

        private static readonly Regex RxZhBornSuffixYear = new(
            @"\d{4}\s*年(?<suffix>\s*出生)",
            RegexOptions.Compiled);

        private static string CustomPlayersDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "AppData", "LocalLow", "NeuronaGames", "EsportsManager", "CustomAssets", "Players");

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _log = log;
            try
            {
                // Hook DataPlayers.InitializeInternal(IEnumerable<DataPlayer>).
                PatchSafe(harmony, typeof(DataPlayers), nameof(DataPlayers.InitializeInternal),
                    postfix: nameof(OnPlayersInitializedPostfix),
                    paramTypes: new[] { typeof(Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer>) });
                PatchSafe(harmony, typeof(DataSponsors), nameof(DataSponsors.InitializeInternal),
                    postfix: nameof(OnPlayersInitializedPostfix),
                    paramTypes: new[] { typeof(Il2CppSystem.Collections.Generic.IEnumerable<DataSponsor>) });

                // Player profile and live BirthDate sync hooks (TickLiveSync polls DataUser.BirthDate).
                PatchSafe(harmony, typeof(PlayerOverview), nameof(PlayerOverview.Init), postfix: nameof(OnPlayerOverviewInitPostfix));
                PatchSafe(harmony, typeof(PlayerOverview), nameof(PlayerOverview.Renew), postfix: nameof(OnPlayerOverviewRenewPostfix));

                // Guarantee custom player transparent PNG portrait loads cleanly everywhere
                PatchSafe(harmony, typeof(ImageLoader), nameof(ImageLoader.Init), postfix: nameof(OnImageLoaderInitPostfix),
                    paramTypes: new[] { typeof(string), typeof(ImageLoaderType), typeof(bool) });
                PatchSafe(harmony, typeof(ImageLoader), nameof(ImageLoader.OnClick), prefix: nameof(OnImageLoaderClickPrefix));
                PatchSafe(harmony, typeof(MainWindows), nameof(MainWindows.ClickPlayer), prefix: nameof(OnMainWindowsClickPlayerPrefix),
                    paramTypes: new[] { typeof(string) });
                PatchSafe(harmony, typeof(HomeTeamMember), nameof(HomeTeamMember.Setup), postfix: nameof(OnHomeTeamMemberSetupEmptyPostfix),
                    paramTypes: Type.EmptyTypes);
                PatchSafe(harmony, typeof(HomeTeamMember), nameof(HomeTeamMember.Setup), postfix: nameof(OnHomeTeamMemberSetupPostfix),
                    paramTypes: new[] { typeof(string), typeof(MessageTone) });
                PatchSafe(harmony, typeof(HomeMvp), nameof(HomeMvp.Setup), postfix: nameof(OnHomeMvpSetupPostfix),
                    paramTypes: new[] { typeof(DataMatch) });
                PatchSafe(harmony, typeof(EmailPlayerOfYearAwardView), nameof(EmailPlayerOfYearAwardView.Fill), postfix: nameof(OnPoyAwardFillPostfix),
                    paramTypes: new[] { typeof(PlayerOfYearAwardContent), typeof(DataPlayer) });
                // DataTeams declares both concrete overrides directly (not inherited generic DataBase<,>)
                PatchSafe(harmony, typeof(DataTeams), nameof(DataTeams.InitializeInternal), postfix: nameof(OnTeamsInitializedPostfix),
                    paramTypes: new[] { typeof(Il2CppSystem.Collections.Generic.IEnumerable<DataTeam>) });
                PatchSafe(harmony, typeof(DataTeams), nameof(DataTeams.InitializeInternal), postfix: nameof(OnTeamsInitializedPostfix),
                    paramTypes: new[] { typeof(Il2CppSystem.Collections.Generic.IReadOnlyDictionary<string, DataTeam>) });

                _log.LogInfo("[CustomPlayers] Hooked DataPlayers injection (Andrea Kimi Antonelli) + PlayerOverview BirthDate/Age live bio sync.");
            }
            catch (Exception ex)
            {
                _log.LogWarning($"[CustomPlayers] Initialize error: {ex.Message}");
            }
        }

        private static void PatchSafe(Harmony harmony, Type t, string method, string prefix = null, string postfix = null, Type[] paramTypes = null)
        {
            try
            {
                var m = paramTypes != null ? AccessTools.Method(t, method, paramTypes) : AccessTools.Method(t, method);
                if (m == null) { _log?.LogWarning($"[CustomPlayers] Missing {t.Name}.{method}"); return; }
                harmony.Patch(m,
                    prefix != null ? new HarmonyMethod(typeof(CustomPlayersAndBioSyncModule), prefix) : null,
                    postfix != null ? new HarmonyMethod(typeof(CustomPlayersAndBioSyncModule), postfix) : null);
            }
            catch (Exception ex) { _log?.LogWarning($"[CustomPlayers] Patch {t.Name}.{method} failed: {ex.Message}"); }
        }

        private static bool IsZhLocale() =>
            (LocalizationSettings.SelectedLocale?.Identifier.Code ?? "zh").StartsWith("zh", StringComparison.OrdinalIgnoreCase);

        // =====================================================================
        // 1. INJECT ANDREA KIMI ANTONELLI AS FREE AGENT
        // =====================================================================
        private static void OnPlayersInitializedPostfix() => EnsureCustomPlayersInjected();

        public static void EnsureCustomPlayersInjected()
        {
            try
            {
                var existing = DataPlayers.Get(AntonelliId);
                if (existing != null)
                {
                    // Heal any incomplete sub-objects from earlier save injections without overwriting career/age edits!
                    if (existing.TeamId == null) existing.TeamId = "";
                    if (string.IsNullOrEmpty(existing.PhotoKey)) existing.PhotoKey = AntonelliId;
                    existing.IsCustomPhoto = true;
                    EnsurePlayerSubObjects(existing);
                    try
                    {
                        if (existing._potential != null && existing._potential.HasValue && existing._potential.Value > 1.01f)
                            existing.SetAuthoredPotential(0.94f);
                    }
                    catch { }
                    EnsureTaiwanAndMacauPlayersInjected();
                    return;
                }

                // Make sure database is loaded before injecting
                var all = Il2CppListUtil.ToManaged(DataPlayers.List);
                if (all == null || all.Count == 0) return;

                var p = new DataPlayer(true);
                p.Id = AntonelliId;
                p.Nick = "Kimi";
                p.Name = "Andrea Kimi";
                p.Surname = "Antonelli";
                p.Country = "Italy";
                p.TeamId = ""; // Vanilla Free Agents ALWAYS use empty string "", NEVER null!
                p.IsMale = true;
                p.BirthDate = new Il2CppSystem.DateTime(2006, 8, 25);
                p.PhotoKey = AntonelliId;
                p.IsCustomPhoto = true;
                p.MainRole = PlayerMainRole.Rifler;
                p.SecondaryRole = PlayerSecondaryRole.None;
                p.IsIGL = false;
                p.Form = 94;
                p.DaysAsFreeAgent = 1;
                p.Retired = false;
                p.WillRetire = false;
                p.FromFaceIt = false;
                p._prRating = 75; // High F1 crossover star PR recognition

                p.Biography = IsZhLocale()
                    ? "安德烈亚·基米·安东内利（Andrea Kimi Antonelli，2006年8月25日出生）是来自意大利博洛尼亚的 F1 天才车手，效力梅赛德斯-AMG 马石油车队。凭借顶级的瞬间反应速度、果敢凌厉的进攻风格、极强抗压素质与职业赛车手级体能储备，如今以自由球员身份跨界登陆 CS2 职业赛场。"
                    : "Andrea Kimi Antonelli (born August 25, 2006) is an Italian Formula 1 prodigy from Bologna racing for Mercedes-AMG Petronas. Renowned for blistering reflexes, fearless pace, elite stress resistance, and world-class athletic conditioning, he enters the Counter-Strike 2 pro scene as a free agent.";

                // Guarantee non-null MemberContract, MentalStatus, PhysicalStatus, and Attributes BEFORE DataPlayers.Add!
                EnsurePlayerSubObjects(p);
                try { p.SetAuthoredPotential(0.94f); } catch { }

                // Calibrate attributes to F1 generational prodigy level (1-20 scale)
                var attrs = p.Attributes;
                if (attrs != null)
                {
                    SetAttr(attrs, AttributeType.Reaction, 20.0f);         // F1 300km/h start-light reflexes
                    SetAttr(attrs, AttributeType.Eyesight, 19.0f);         // Apex vision & tracking
                    SetAttr(attrs, AttributeType.Endurance, 19.0f);        // 2-hour Grand Prix stamina
                    SetAttr(attrs, AttributeType.Strength, 18.0f);         // F1 G-force physical conditioning
                    SetAttr(attrs, AttributeType.Immunity, 18.0f);         // Peak athlete health
                    SetAttr(attrs, AttributeType.StressResistance, 17.0f); // Stepping into Hamilton's seat at 18
                    SetAttr(attrs, AttributeType.Rifle, 17.5f);            // Raw mechanical speed
                    SetAttr(attrs, AttributeType.Skill, 17.5f);            // Generational mechanical ceiling
                    SetAttr(attrs, AttributeType.Productivity, 17.0f);     // Relentless sim-racing grind ethic
                    SetAttr(attrs, AttributeType.Morale, 17.0f);           // High confidence
                    SetAttr(attrs, AttributeType.Pistol, 16.5f);
                    SetAttr(attrs, AttributeType.Creativity, 16.5f);       // Bold overtaking instincts
                    SetAttr(attrs, AttributeType.Clutch, 16.0f);           // Fearless under pressure
                    SetAttr(attrs, AttributeType.Loyalty, 16.0f);
                    SetAttr(attrs, AttributeType.Awp, 15.0f);
                    SetAttr(attrs, AttributeType.Teamwork, 15.0f);
                    SetAttr(attrs, AttributeType.Grenades, 14.0f);         // Still polishing CS utility
                    SetAttr(attrs, AttributeType.Tactic, 13.5f);           // Young prodigy still building macro
                    SetAttr(attrs, AttributeType.Leader, 10.0f);           // Not an IGL
                    SetAttr(attrs, AttributeType.Conflict, 4.0f);          // Humble & coachable
                }

                try { p.Initialize(); } catch { }
                DataPlayers.Add(p);
                _log?.LogInfo($"[CustomPlayers] Injected Free Agent: Andrea Kimi Antonelli (Nick=Kimi, Country=Italy, Born=2006-08-25, Rating={p.Rating:F1}, Pot={p.Potential:F2}, HasContractObj={p.Contract != null}).");
                SafeSuiteBridge.RecordEvent("custom_player", $"Injected free agent Kimi (Andrea Kimi Antonelli), Rating={p.Rating:F1}");
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[CustomPlayers] Failed injecting Andrea Kimi Antonelli: {ex.Message}");
            }

            EnsureTaiwanAndMacauPlayersInjected();
        }

        private static void EnsureTaiwanAndMacauPlayersInjected()
        {
            try
            {
                var all = Il2CppListUtil.ToManaged(DataPlayers.List);
                if (all == null || all.Count == 0) return;

                bool zh = IsZhLocale();

                // Heal Marek's Chinese name ("黄子齐" -> "黄梓旂") and PhotoKey on existing saves
                var existingMarek = DataPlayers.Get(TaiwanMarekId);
                if (existingMarek != null)
                {
                    if (existingMarek.TeamId == null) existingMarek.TeamId = "";
                    if (string.IsNullOrEmpty(existingMarek.PhotoKey)) existingMarek.PhotoKey = TaiwanMarekId;
                    existingMarek.IsCustomPhoto = true;
                    if (!string.IsNullOrEmpty(existingMarek.Biography) && existingMarek.Biography.Contains("黄子齐"))
                        existingMarek.Biography = existingMarek.Biography.Replace("黄子齐", "黄梓旂");
                    EnsurePlayerSubObjects(existingMarek);
                }

                // === TAIWAN (4 real players) ===
                // 1. Marek (黄梓旂, Tzu-Chi Huang, 1993-08-22) — TYLOO / IG / Wings Up / FengDa veteran IGL/Rifler (~11.8)
                InjectCustomRegionalPlayer(all, TaiwanMarekId, "Marek", "Tzu-Chi", "Huang", "Taiwan",
                    new Il2CppSystem.DateTime(1993, 8, 22), PlayerMainRole.Rifler, isIgl: true,
                    form: 74, pr: 28, potential: 0.62f, useCustomPhotoKey: true,
                    bio: zh
                        ? "黄梓旂（Marek，1993年8月22日出生）是来自中国台湾的资深 CS 职业步枪手兼指挥，曾效力 TYLOO、Invictus Gaming、Wings Up 与 FengDa Gaming 等亚洲一线及次级劲旅，以稳健的残局阅读、丰富的国际大赛履历与战术指挥能力著称。"
                        : "Huang \"Marek\" Tzu-Chi (born August 22, 1993) is a veteran Taiwanese Counter-Strike rifler and in-game leader who has competed across Asian Tier-1 and Tier-2 circuits for TYLOO, Invictus Gaming, Wings Up, and FengDa Gaming.",
                    attrsSetter: a =>
                    {
                        SetAttr(a, AttributeType.Leader, 14.5f);
                        SetAttr(a, AttributeType.Tactic, 14.0f);
                        SetAttr(a, AttributeType.Teamwork, 14.0f);
                        SetAttr(a, AttributeType.Grenades, 13.5f);
                        SetAttr(a, AttributeType.StressResistance, 13.5f);
                        SetAttr(a, AttributeType.Clutch, 12.5f);
                        SetAttr(a, AttributeType.Rifle, 12.0f);
                        SetAttr(a, AttributeType.Skill, 12.0f);
                        SetAttr(a, AttributeType.Productivity, 12.5f);
                        SetAttr(a, AttributeType.Loyalty, 13.0f);
                        SetAttr(a, AttributeType.Morale, 12.5f);
                        SetAttr(a, AttributeType.Pistol, 11.5f);
                        SetAttr(a, AttributeType.Creativity, 11.5f);
                        SetAttr(a, AttributeType.Eyesight, 11.5f);
                        SetAttr(a, AttributeType.Reaction, 11.0f);
                        SetAttr(a, AttributeType.Endurance, 11.0f);
                        SetAttr(a, AttributeType.Strength, 10.5f);
                        SetAttr(a, AttributeType.Immunity, 11.5f);
                        SetAttr(a, AttributeType.Awp, 9.5f);
                        SetAttr(a, AttributeType.Conflict, 5.0f);
                    });

                // 2. FlykingJVE (卓子翔, Tzu-Hsiang Cho, 2002-11-18) — Taiwan CS2 player/analyst, WESG Greater China / OS E-sports (~10.5)
                InjectCustomRegionalPlayer(all, TaiwanFlykingId, "FlykingJVE", "Tzu-Hsiang", "Cho", "Taiwan",
                    new Il2CppSystem.DateTime(2002, 11, 18), PlayerMainRole.Rifler, isIgl: true,
                    form: 72, pr: 18, potential: 0.68f, useCustomPhotoKey: true,
                    bio: zh
                        ? "卓子翔（FlykingJVE，2002年11月18日出生）是来自中国台湾的年轻 CS 职业选手兼战术分析师，曾代表 ahq、OS E-sports、Deep Cross Gaming 等战队出战 WESG 大中华区总决赛及多项亚太赛事，擅长战术复盘、道具配合与团队指挥。"
                        : "Cho \"FlykingJVE\" Tzu-Hsiang (born November 18, 2002) is a Taiwanese Counter-Strike player and tactical analyst who has competed in WESG Greater China Finals and Asia-Pacific circuits with ahq, OS E-sports, and Deep Cross Gaming.",
                    attrsSetter: a =>
                    {
                        SetAttr(a, AttributeType.Tactic, 12.5f);
                        SetAttr(a, AttributeType.Teamwork, 12.0f);
                        SetAttr(a, AttributeType.Grenades, 12.0f);
                        SetAttr(a, AttributeType.Leader, 11.5f);
                        SetAttr(a, AttributeType.Productivity, 12.0f);
                        SetAttr(a, AttributeType.Creativity, 11.0f);
                        SetAttr(a, AttributeType.Rifle, 10.6f);
                        SetAttr(a, AttributeType.Skill, 10.5f);
                        SetAttr(a, AttributeType.Reaction, 10.8f);
                        SetAttr(a, AttributeType.Eyesight, 10.8f);
                        SetAttr(a, AttributeType.Clutch, 10.5f);
                        SetAttr(a, AttributeType.Pistol, 10.2f);
                        SetAttr(a, AttributeType.StressResistance, 10.8f);
                        SetAttr(a, AttributeType.Morale, 11.5f);
                        SetAttr(a, AttributeType.Endurance, 11.0f);
                        SetAttr(a, AttributeType.Strength, 10.0f);
                        SetAttr(a, AttributeType.Immunity, 11.5f);
                        SetAttr(a, AttributeType.Loyalty, 11.5f);
                        SetAttr(a, AttributeType.Awp, 8.5f);
                        SetAttr(a, AttributeType.Conflict, 4.5f);
                    });

                // 3. Crazyface (张圣仑, Sheng-Lun Zhang, 1999-11-26) — Taiwan AWPer, GEX / eXTREMESLAND 2018 (~10.6)
                InjectCustomRegionalPlayer(all, TaiwanCrazyFaceId, "Crazyface", "Sheng-Lun", "Zhang", "Taiwan",
                    new Il2CppSystem.DateTime(1999, 11, 26), PlayerMainRole.AWPer, isIgl: false,
                    form: 70, pr: 20, potential: 0.64f, useCustomPhotoKey: true,
                    bio: zh
                        ? "张圣仑（Crazyface，1999年11月26日出生）是来自中国台湾的职业狙击手，曾效力 GEX 等亚洲战队并出战 eXTREMESLAND 极限之地等亚太线下大赛，以凌厉的狙击对枪与瞬间爆发力著称。"
                        : "Sheng-Lun \"Crazyface\" Zhang (born November 26, 1999) is a Taiwanese AWPer known for competing in Asia-Pacific LAN events such as eXTREMESLAND with GEX.",
                    attrsSetter: a =>
                    {
                        SetAttr(a, AttributeType.Awp, 12.5f);
                        SetAttr(a, AttributeType.Reaction, 12.0f);
                        SetAttr(a, AttributeType.Eyesight, 11.5f);
                        SetAttr(a, AttributeType.Skill, 11.0f);
                        SetAttr(a, AttributeType.Pistol, 11.0f);
                        SetAttr(a, AttributeType.Clutch, 11.0f);
                        SetAttr(a, AttributeType.Rifle, 10.0f);
                        SetAttr(a, AttributeType.Creativity, 10.5f);
                        SetAttr(a, AttributeType.Teamwork, 10.5f);
                        SetAttr(a, AttributeType.Grenades, 10.0f);
                        SetAttr(a, AttributeType.Tactic, 10.0f);
                        SetAttr(a, AttributeType.StressResistance, 10.5f);
                        SetAttr(a, AttributeType.Productivity, 10.5f);
                        SetAttr(a, AttributeType.Morale, 11.0f);
                        SetAttr(a, AttributeType.Endurance, 10.5f);
                        SetAttr(a, AttributeType.Strength, 10.0f);
                        SetAttr(a, AttributeType.Immunity, 11.0f);
                        SetAttr(a, AttributeType.Loyalty, 11.0f);
                        SetAttr(a, AttributeType.Leader, 8.0f);
                        SetAttr(a, AttributeType.Conflict, 6.0f);
                    });

                // 4. Cedrik (陈子岸, Tzu-An Chen, 1989-07-29) — Taiwan veteran Rifler/IGL, Sad Story / WESG Greater China 2019 (~10.0)
                InjectCustomRegionalPlayer(all, TaiwanCedrikId, "Cedrik", "Tzu-An", "Chen", "Taiwan",
                    new Il2CppSystem.DateTime(1989, 7, 29), PlayerMainRole.Rifler, isIgl: true,
                    form: 68, pr: 15, potential: 0.52f, useCustomPhotoKey: true,
                    bio: zh
                        ? "陈子岸（Cedrik，1989年7月29日出生）是来自中国台湾的资深 CS 老将步枪手兼指挥，曾随 Sad Story 等队伍征战 WESG 大中华区总决赛及多项亚太区域赛事，比赛经验极为老道。"
                        : "Tzu-An \"Cedrik\" Chen (born July 29, 1989) is a veteran Taiwanese Counter-Strike rifler and in-game leader who competed in the WESG Greater China Finals and regional Asia-Pacific tournaments.",
                    attrsSetter: a =>
                    {
                        SetAttr(a, AttributeType.Leader, 12.2f);
                        SetAttr(a, AttributeType.Tactic, 12.0f);
                        SetAttr(a, AttributeType.Teamwork, 11.8f);
                        SetAttr(a, AttributeType.StressResistance, 11.8f);
                        SetAttr(a, AttributeType.Grenades, 11.2f);
                        SetAttr(a, AttributeType.Clutch, 11.0f);
                        SetAttr(a, AttributeType.Rifle, 10.0f);
                        SetAttr(a, AttributeType.Skill, 9.8f);
                        SetAttr(a, AttributeType.Pistol, 9.8f);
                        SetAttr(a, AttributeType.Creativity, 10.0f);
                        SetAttr(a, AttributeType.Productivity, 10.5f);
                        SetAttr(a, AttributeType.Morale, 11.0f);
                        SetAttr(a, AttributeType.Eyesight, 9.5f);
                        SetAttr(a, AttributeType.Reaction, 9.2f);
                        SetAttr(a, AttributeType.Endurance, 9.5f);
                        SetAttr(a, AttributeType.Strength, 9.5f);
                        SetAttr(a, AttributeType.Immunity, 10.5f);
                        SetAttr(a, AttributeType.Loyalty, 12.5f);
                        SetAttr(a, AttributeType.Awp, 8.2f);
                        SetAttr(a, AttributeType.Conflict, 4.5f);
                    });

                // === MACAU (4 real players) ===
                // 5. hyper (洪俊华, Chon-Wa Hong, HLTV #18184) — Macau Legend core, WESG 2019 Macau Station champion & Greater China Finals (~9.8)
                InjectCustomRegionalPlayer(all, MacauHyperId, "hyper", "Chon-Wa", "Hong", "Macau",
                    new Il2CppSystem.DateTime(1997, 4, 12), PlayerMainRole.AWPer, isIgl: false,
                    form: 71, pr: 14, potential: 0.60f, useCustomPhotoKey: true,
                    bio: zh
                        ? "洪俊华（hyper，1997年4月12日出生）是来自中国澳门的 CS 职业选手，HLTV 登记为 Macau Legend 核心成员，曾随队蝉联 WESG 2019 澳门站冠军并出战 WESG 大中华区总决赛及南通丝绸之路邀请赛。"
                        : "Chon-Wa \"hyper\" Hong (born April 12, 1997) is a Macanese Counter-Strike player who starred for Macau Legend, winning the WESG 2019 Macau Station and competing in the WESG Greater China Regional Finals.",
                    attrsSetter: a =>
                    {
                        SetAttr(a, AttributeType.Awp, 11.0f);
                        SetAttr(a, AttributeType.Rifle, 10.4f);
                        SetAttr(a, AttributeType.Reaction, 10.8f);
                        SetAttr(a, AttributeType.Eyesight, 10.5f);
                        SetAttr(a, AttributeType.Skill, 10.3f);
                        SetAttr(a, AttributeType.Clutch, 10.2f);
                        SetAttr(a, AttributeType.Pistol, 10.0f);
                        SetAttr(a, AttributeType.Teamwork, 10.0f);
                        SetAttr(a, AttributeType.Grenades, 9.6f);
                        SetAttr(a, AttributeType.Tactic, 9.5f);
                        SetAttr(a, AttributeType.Creativity, 9.8f);
                        SetAttr(a, AttributeType.StressResistance, 10.0f);
                        SetAttr(a, AttributeType.Productivity, 10.2f);
                        SetAttr(a, AttributeType.Morale, 11.0f);
                        SetAttr(a, AttributeType.Endurance, 10.2f);
                        SetAttr(a, AttributeType.Strength, 9.8f);
                        SetAttr(a, AttributeType.Immunity, 10.5f);
                        SetAttr(a, AttributeType.Loyalty, 11.5f);
                        SetAttr(a, AttributeType.Leader, 8.2f);
                        SetAttr(a, AttributeType.Conflict, 5.2f);
                    });

                // 6. riMZI (李志达, Chi-Tat Lei) — HLTV Macau Legend rifler (~9.4)
                InjectCustomRegionalPlayer(all, MacauRimziId, "riMZI", "Chi-Tat", "Lei", "Macau",
                    new Il2CppSystem.DateTime(1998, 6, 15), PlayerMainRole.Rifler, isIgl: false,
                    form: 68, pr: 12, potential: 0.58f, useCustomPhotoKey: true,
                    bio: zh
                        ? "李志达（riMZI，1998年6月15日出生）是来自中国澳门的 CS 职业步枪手，曾代表 Macau Legend 征战 WESG 港澳区预选赛及多项港澳地区线下赛事，是澳门本土极具代表性的职业选手之一。"
                        : "Chi-Tat \"riMZI\" Lei (born June 15, 1998) is a Macanese Counter-Strike rifler who represented Macau Legend in WESG Hong Kong & Macau qualifiers and regional LAN events.",
                    attrsSetter: a =>
                    {
                        SetAttr(a, AttributeType.Rifle, 10.2f);
                        SetAttr(a, AttributeType.Skill, 9.8f);
                        SetAttr(a, AttributeType.Reaction, 10.0f);
                        SetAttr(a, AttributeType.Eyesight, 9.8f);
                        SetAttr(a, AttributeType.Pistol, 9.6f);
                        SetAttr(a, AttributeType.Teamwork, 10.0f);
                        SetAttr(a, AttributeType.Grenades, 9.4f);
                        SetAttr(a, AttributeType.Clutch, 9.5f);
                        SetAttr(a, AttributeType.Creativity, 9.2f);
                        SetAttr(a, AttributeType.Tactic, 9.0f);
                        SetAttr(a, AttributeType.StressResistance, 9.5f);
                        SetAttr(a, AttributeType.Productivity, 10.0f);
                        SetAttr(a, AttributeType.Morale, 10.5f);
                        SetAttr(a, AttributeType.Endurance, 10.0f);
                        SetAttr(a, AttributeType.Strength, 9.5f);
                        SetAttr(a, AttributeType.Immunity, 10.5f);
                        SetAttr(a, AttributeType.Loyalty, 11.5f);
                        SetAttr(a, AttributeType.Awp, 8.0f);
                        SetAttr(a, AttributeType.Leader, 7.8f);
                        SetAttr(a, AttributeType.Conflict, 5.5f);
                    });

                // 7. ad9N (何文谦, Man-Him Ho) — HLTV Macau Legend support/rifler, WESG 2019 Greater China Finals (~9.1)
                InjectCustomRegionalPlayer(all, MacauAd9nId, "ad9N", "Man-Him", "Ho", "Macau",
                    new Il2CppSystem.DateTime(1998, 9, 20), PlayerMainRole.Rifler, isIgl: false,
                    form: 67, pr: 10, potential: 0.56f, useCustomPhotoKey: true,
                    bio: zh
                        ? "何文谦（ad9N，1998年9月20日出生）是来自中国澳门的 CS 职业辅助步枪手，曾代表 Macau Legend 出战 WESG 2019 大中华区总决赛及港澳区域赛事，以扎实道具协同与团队补枪见长。"
                        : "Man-Him \"ad9N\" Ho (born September 20, 1998) is a Macanese Counter-Strike support rifler who competed for Macau Legend in the WESG 2019 Greater China Finals.",
                    attrsSetter: a =>
                    {
                        SetAttr(a, AttributeType.Teamwork, 10.4f);
                        SetAttr(a, AttributeType.Grenades, 10.2f);
                        SetAttr(a, AttributeType.Rifle, 9.5f);
                        SetAttr(a, AttributeType.Skill, 9.3f);
                        SetAttr(a, AttributeType.Tactic, 9.4f);
                        SetAttr(a, AttributeType.Clutch, 9.4f);
                        SetAttr(a, AttributeType.Reaction, 9.4f);
                        SetAttr(a, AttributeType.Eyesight, 9.4f);
                        SetAttr(a, AttributeType.Pistol, 9.2f);
                        SetAttr(a, AttributeType.Creativity, 9.0f);
                        SetAttr(a, AttributeType.StressResistance, 9.6f);
                        SetAttr(a, AttributeType.Productivity, 9.8f);
                        SetAttr(a, AttributeType.Morale, 10.5f);
                        SetAttr(a, AttributeType.Endurance, 9.8f);
                        SetAttr(a, AttributeType.Strength, 9.2f);
                        SetAttr(a, AttributeType.Immunity, 10.2f);
                        SetAttr(a, AttributeType.Loyalty, 11.8f);
                        SetAttr(a, AttributeType.Awp, 7.6f);
                        SetAttr(a, AttributeType.Leader, 8.0f);
                        SetAttr(a, AttributeType.Conflict, 4.8f);
                    });

                // 8. Ak1noame — First documented Macau-based CS2 LAN player (Vulpini Gaming, ZOWIE Prodigy Series, TomorrowLAN) (~8.8, higher youth potential 0.66)
                InjectCustomRegionalPlayer(all, MacauAk1noameId, "Ak1noame", "Ka-Hou", "Chan", "Macau",
                    new Il2CppSystem.DateTime(2004, 5, 14), PlayerMainRole.Rifler, isIgl: false,
                    form: 72, pr: 10, potential: 0.66f, useCustomPhotoKey: true,
                    bio: zh
                        ? "Ak1noame（2004年5月14日出生）是来自中国澳门的新生代 CS2 职业步枪手，曾效力 Vulpini Gaming 征战 ZOWIE Prodigy Series 等港澳区赛事，被港澳 CS 媒体 TomorrowLAN 记录为首位登上 CS2 线下赛舞台的澳门本土选手。"
                        : "Ak1noame (born May 14, 2004) is a rising Macanese Counter-Strike 2 rifler who competed with Vulpini Gaming in the ZOWIE Prodigy Series and was highlighted by TomorrowLAN as the first Macau-based CS2 player to reach a LAN stage.",
                    attrsSetter: a =>
                    {
                        SetAttr(a, AttributeType.Reaction, 10.4f);
                        SetAttr(a, AttributeType.Skill, 9.8f);
                        SetAttr(a, AttributeType.Rifle, 9.8f);
                        SetAttr(a, AttributeType.Eyesight, 9.8f);
                        SetAttr(a, AttributeType.Pistol, 9.4f);
                        SetAttr(a, AttributeType.Creativity, 9.4f);
                        SetAttr(a, AttributeType.Clutch, 9.0f);
                        SetAttr(a, AttributeType.Teamwork, 9.0f);
                        SetAttr(a, AttributeType.Grenades, 8.8f);
                        SetAttr(a, AttributeType.Tactic, 8.5f);
                        SetAttr(a, AttributeType.StressResistance, 9.0f);
                        SetAttr(a, AttributeType.Productivity, 10.2f);
                        SetAttr(a, AttributeType.Morale, 11.0f);
                        SetAttr(a, AttributeType.Endurance, 10.5f);
                        SetAttr(a, AttributeType.Strength, 9.5f);
                        SetAttr(a, AttributeType.Immunity, 11.0f);
                        SetAttr(a, AttributeType.Loyalty, 10.5f);
                        SetAttr(a, AttributeType.Awp, 8.0f);
                        SetAttr(a, AttributeType.Leader, 7.2f);
                        SetAttr(a, AttributeType.Conflict, 5.5f);
                    });
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[CustomPlayers] Failed injecting Taiwan/Macau players: {ex.Message}");
            }
        }

        private static void InjectCustomRegionalPlayer(
            List<DataPlayer> all,
            string id,
            string nick,
            string firstName,
            string surname,
            string country,
            Il2CppSystem.DateTime birthDate,
            PlayerMainRole role,
            bool isIgl,
            int form,
            int pr,
            float potential,
            bool useCustomPhotoKey,
            string bio,
            Action<Attributes> attrsSetter)
        {
            var existing = DataPlayers.Get(id);
            if (existing != null)
            {
                if (existing.TeamId == null) existing.TeamId = "";
                if (useCustomPhotoKey && string.IsNullOrEmpty(existing.PhotoKey))
                {
                    existing.PhotoKey = id;
                    existing.IsCustomPhoto = true;
                }
                EnsurePlayerSubObjects(existing);
                return;
            }

            // Skip if vanilla/Workshop already has a player with the exact same Nick in the same country (or globally for unique nicks)
            bool dup = all.Any(x => x != null &&
                                    string.Equals(x.Nick, nick, StringComparison.OrdinalIgnoreCase) &&
                                    (string.Equals(x.Country, country, StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(x.Surname, surname, StringComparison.OrdinalIgnoreCase)));
            if (dup) return;

            var p = new DataPlayer(true);
            p.Id = id;
            p.Nick = nick;
            p.Name = firstName;
            p.Surname = surname;
            p.Country = country;
            p.TeamId = "";
            p.IsMale = true;
            p.BirthDate = birthDate;
            p.PhotoKey = useCustomPhotoKey ? id : "";
            p.IsCustomPhoto = useCustomPhotoKey;
            p.MainRole = role;
            p.SecondaryRole = PlayerSecondaryRole.None;
            p.IsIGL = isIgl;
            p.Form = form;
            p.DaysAsFreeAgent = 7;
            p.Retired = false;
            p.WillRetire = false;
            p.FromFaceIt = false;
            p._prRating = pr;
            p.Biography = bio;

            EnsurePlayerSubObjects(p);
            try { p.SetAuthoredPotential(potential); } catch { }
            if (p.Attributes != null && attrsSetter != null)
                attrsSetter(p.Attributes);

            try { p.Initialize(); } catch { }
            DataPlayers.Add(p);
            all.Add(p);
            _log?.LogInfo($"[CustomPlayers] Injected {country} Free Agent: {nick} ({firstName} {surname}, Rating={p.Rating:F1}, Pot={p.Potential:F2}).");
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

        private static void SetAttr(Attributes attrs, AttributeType type, float val)
        {
            try { attrs.SetValue(type, val, true, true); } catch { }
        }

        private static bool IsCustomPlayerId(string id) =>
            !string.IsNullOrEmpty(id) &&
            (id.Equals(AntonelliId, StringComparison.OrdinalIgnoreCase) ||
             id.StartsWith("custom_player_", StringComparison.OrdinalIgnoreCase));

        private static bool TryOpenPlayerProfile(string playerId)
        {
            if (string.IsNullOrEmpty(playerId)) return false;
            try
            {
                var player = DataPlayers.Get(playerId);
                var windows = MainWindows.Instance;
                if (player != null && windows != null)
                {
                    windows.SwitchWindows("Player", player, false);
                    return true;
                }
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[CustomPlayers] Could not open player profile '{playerId}': {ex.Message}");
            }
            return false;
        }

        private static bool OnImageLoaderClickPrefix(ImageLoader __instance)
        {
            if (__instance == null) return true;
            try
            {
                if (__instance._type != ImageLoaderType.PLAYER && __instance._lastType != ImageLoaderType.PLAYER)
                    return true;
                string id = !string.IsNullOrEmpty(__instance._lastId) ? __instance._lastId : __instance._link;
                if (IsCustomPlayerId(id) && TryOpenPlayerProfile(id))
                    return false;
            }
            catch { }
            return true;
        }

        private static bool OnMainWindowsClickPlayerPrefix(string nick)
        {
            if (string.IsNullOrEmpty(nick)) return true;
            try
            {
                if (IsCustomPlayerId(nick) && TryOpenPlayerProfile(nick))
                    return false;
                if (string.Equals(nick, "Kimi", StringComparison.OrdinalIgnoreCase) &&
                    DataPlayers.Get(nick) == null &&
                    TryOpenPlayerProfile(AntonelliId))
                    return false;
            }
            catch { }
            return true;
        }

        private static void OnHomeTeamMemberSetupEmptyPostfix(HomeTeamMember __instance)
        {
            if (__instance != null) BindPlayerClick(__instance.transform, "EM.ModSuite.HomeMemberClick", null);
        }

        private static void OnHomeTeamMemberSetupPostfix(HomeTeamMember __instance, string playerId)
        {
            if (__instance != null) BindPlayerClick(__instance.transform, "EM.ModSuite.HomeMemberClick", playerId);
        }

        private static void OnHomeMvpSetupPostfix(HomeMvp __instance, DataMatch match)
        {
            if (__instance == null) return;
            string mvpId = !string.IsNullOrEmpty(__instance.imgLoader?._lastId)
                ? __instance.imgLoader._lastId
                : (!string.IsNullOrEmpty(__instance.imgLoader?._link) ? __instance.imgLoader._link : match?.MVPId);
            Transform target = __instance.imgLoader?._logo != null
                ? __instance.imgLoader._logo.rectTransform
                : __instance.imgLoader?.transform;
            if (target != null) BindPlayerClick(target, "EM.ModSuite.HomeMvpClick", mvpId);
        }

        private static void OnPoyAwardFillPostfix(EmailPlayerOfYearAwardView __instance, PlayerOfYearAwardContent content, DataPlayer player)
        {
            if (__instance == null || __instance._photo == null) return;
            string playerId = !string.IsNullOrEmpty(player?.Id) ? player.Id : content?.PlayerId;
            Transform target = __instance._photo._logo != null
                ? __instance._photo._logo.rectTransform
                : __instance._photo.transform;
            if (target != null) BindPlayerClick(target, "EM.ModSuite.PoyPlayerClick", playerId);
        }

        private static void BindPlayerClick(Transform parent, string clickName, string playerId)
        {
            try
            {
                if (parent == null) return;

                bool active = !string.IsNullOrEmpty(playerId);
                var hitArea = parent.Find(clickName);
                if (hitArea == null)
                {
                    if (!active) return;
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
                        if (_homeMemberClickTargets.TryGetValue(key, out var entry) && !string.IsNullOrEmpty(entry.playerId))
                            TryOpenPlayerProfile(entry.playerId);
                    }));
                    hitArea = rect;
                }

                if (_homeMemberClickTargets.Count > 64)
                {
                    var deadKeys = _homeMemberClickTargets.Where(kv => kv.Value.rect == null).Select(kv => kv.Key).ToList();
                    foreach (var dk in deadKeys) _homeMemberClickTargets.Remove(dk);
                }

                int hitKey = hitArea.GetInstanceID();
                if (active) _homeMemberClickTargets[hitKey] = (hitArea.GetComponent<RectTransform>(), playerId);
                else _homeMemberClickTargets.Remove(hitKey);

                hitArea.SetAsLastSibling();
                var click = hitArea.GetComponent<Button>();
                if (click != null) click.interactable = active;
                hitArea.gameObject.SetActive(active);
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[CustomPlayers] Could not bind player click ({clickName}): {ex.Message}");
            }
        }

        // Fallback portrait loader for:
        // 1) Custom players stored in CustomAssets/Players/{id}.png (e.g. Kimi Antonelli)
        // 2) Steam Workshop portraits/staff/teams when Steam Workshop failed to mount (e.g. SteamNotRunning / VersionMismatch)
        private static void OnImageLoaderInitPostfix(ImageLoader __instance, string id, ImageLoaderType type)
        {
            if (__instance == null || string.IsNullOrEmpty(id)) return;
            try
            {
                if (IsCustomPlayerId(id))
                {
                    var sprite = LoadCustomPlayerSprite(id);
                    if (sprite != null)
                    {
                        // ApplySprite preserves _link and _lastId for ImageLoader.OnClick.
                        __instance.ApplySprite(sprite);
                        __instance.loadedDefault = false;
                        return;
                    }
                    // No custom PNG file on disk -> allow WorkshopFallback to match by Nick/Surname (e.g. Marek.png)
                }

                if (type == ImageLoaderType.TEAM)
                {
                    CheckTeamLogo(__instance, id);
                    return;
                }

                // Only intervene if vanilla + active Workshop failed and fell back to the black silhouette!
                if (!__instance.loadedDefault) return;
                if (type != ImageLoaderType.PLAYER && type != ImageLoaderType.STAFF) return;

                EnsureWorkshopIndex();
                string filePath = ResolveWorkshopFallbackFile(id, type);
                if (string.IsNullOrEmpty(filePath)) return;

                var wsSprite = LoadSpriteFromFile(filePath);
                if (wsSprite != null)
                {
                    // ApplySprite preserves _link and _lastId for ImageLoader.OnClick.
                    __instance.ApplySprite(wsSprite);
                    __instance.loadedDefault = false;
                }
            }
            catch { }
        }

        private static void EnsureWorkshopIndex()
        {
            if (_workshopIndexed) return;
            _workshopIndexed = true;
            try
            {
                // Derive steamapps/workshop/content/2749950 from Application.dataPath.
                // Application.dataPath = <steamapps>/common/Esports Manager 2026/EsportsManager_Data
                string dataDir = Application.dataPath;
                if (string.IsNullOrEmpty(dataDir)) return;
                var gameDir = Directory.GetParent(dataDir);
                var commonDir = gameDir?.Parent;
                var steamAppsDir = commonDir?.Parent;
                if (steamAppsDir == null) return;

                string wsDir = Path.Combine(steamAppsDir.FullName, "workshop", "content", "2749950");
                if (!Directory.Exists(wsDir)) return;

                var modDirs = Directory.GetDirectories(wsDir);
                foreach (var modDir in modDirs)
                {
                    IndexSubfolder(Path.Combine(modDir, "Players"), _workshopPlayerIndex);
                    IndexSubfolder(Path.Combine(modDir, "Staffs"), _workshopStaffIndex);
                }
                foreach (var modDir in modDirs.OrderBy(dir => TeamPackPriority(Path.GetFileName(dir)))
                             .ThenBy(dir => dir, StringComparer.OrdinalIgnoreCase))
                    IndexTeamLogos(Path.Combine(modDir, "Teams"));
                _log?.LogInfo($"[WorkshopFallback] Indexed offline Steam Workshop assets: Players={_workshopPlayerIndex.Count}, Staffs={_workshopStaffIndex.Count}, Teams={_workshopTeamIndex.Count}.");
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[WorkshopFallback] Index error: {ex.Message}");
            }
        }

        private static void IndexSubfolder(string dir, Dictionary<string, string> target)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var f in Directory.GetFiles(dir))
            {
                string ext = Path.GetExtension(f);
                if (!ext.Equals(".png", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase))
                    continue;
                string stem = Path.GetFileNameWithoutExtension(f);
                if (!string.IsNullOrEmpty(stem) && !target.ContainsKey(stem))
                    target[stem] = f;
            }
        }

        private static string ResolveWorkshopFallbackFile(string id, ImageLoaderType type)
        {
            var dict = type == ImageLoaderType.PLAYER ? _workshopPlayerIndex : _workshopStaffIndex;
            if (dict.Count == 0) return null;

            if (dict.TryGetValue(id, out var exact)) return exact;

            if (type == ImageLoaderType.PLAYER)
            {
                try
                {
                    var p = DataPlayers.Get(id);
                    if (p != null)
                    {
                        if (!string.IsNullOrEmpty(p.Nick) && dict.TryGetValue(p.Nick.Trim(), out var byNick)) return byNick;
                        if (!string.IsNullOrEmpty(p.Surname) && dict.TryGetValue(p.Surname.Trim(), out var bySur)) return bySur;
                        string full = $"{p.Name} {p.Surname}".Trim();
                        if (!string.IsNullOrEmpty(full) && dict.TryGetValue(full, out var byFull)) return byFull;
                    }
                }
                catch { }
            }
            return null;
        }

        private static int TeamPackPriority(string itemId) => itemId switch
        {
            "3793862236" => 0, // More Women's Team Logos
            "3790790555" => 1, // EM26 Logo Megapack
            _ => 2,
        };

        private static void IndexTeamLogos(string directory)
        {
            if (!Directory.Exists(directory)) return;
            foreach (string file in Directory.EnumerateFiles(directory).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                string extension = Path.GetExtension(file);
                if (!extension.Equals(".png", StringComparison.OrdinalIgnoreCase) &&
                    !extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) &&
                    !extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)) continue;

                string key = Path.GetFileNameWithoutExtension(file);
                if (!_workshopTeamIndex.TryGetValue(key, out var candidates))
                    _workshopTeamIndex[key] = candidates = new List<string>();
                candidates.Add(file);
            }
        }

        private static void OnTeamsInitializedPostfix()
        {
            _teamLogosAudited = false;
            _reportedTeamLogos.Clear();
        }

        private static string TeamLogoKey(DataTeam team, string id) =>
            string.IsNullOrWhiteSpace(team?.LogoKey) ? id : team.LogoKey.Trim();

        private static void AuditTeamLogoKeys()
        {
            if (_teamLogosAudited) return;
            try
            {
                var teams = Il2CppListUtil.ToManaged(DataTeams.List);
                if (teams == null || teams.Count == 0) return;

                EnsureWorkshopIndex();
                int matches = teams.Count(team => team != null && _workshopTeamIndex.ContainsKey(TeamLogoKey(team, team.Id) ?? ""));
                _teamLogosAudited = true;
                _log?.LogInfo($"[TeamLogoFallback] Checked {teams.Count} teams; {matches} LogoKeys have offline Workshop candidates. Replacement runs only for placeholders.");
            }
            catch (Exception ex)
            {
                _teamLogosAudited = true;
                _log?.LogWarning($"[TeamLogoFallback] Could not audit team LogoKeys: {ex.Message}");
            }
        }

        private static void CheckTeamLogo(ImageLoader loader, string id)
        {
            try
            {
                AuditTeamLogoKeys();
                var image = loader._logo;
                if (image == null) return;
                var displayed = image.overrideSprite ?? image.sprite;
                if (displayed != null &&
                    !string.Equals(displayed.name, "defaultTeam", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(displayed.name, "defaultTeam_alpha", StringComparison.OrdinalIgnoreCase)) return;

                EnsureWorkshopIndex();
                var team = DataTeams.Get(id);
                string key = TeamLogoKey(team, id);
                if (string.IsNullOrWhiteSpace(key) ||
                    string.Equals(key, "defaultTeam", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(id, "defaultTeam", StringComparison.OrdinalIgnoreCase))
                    return;
                if (!_workshopTeamIndex.TryGetValue(key, out var candidates))
                {
                    if (_reportedTeamLogos.Add(key))
                        _log?.LogWarning($"[TeamLogoFallback] No offline image for {team?.Name ?? id} (LogoKey={key}).");
                    return;
                }

                foreach (string file in candidates)
                {
                    if (_badTeamLogoFiles.Contains(file)) continue;
                    var sprite = LoadSpriteFromFile(file);
                    if (sprite == null)
                    {
                        _badTeamLogoFiles.Add(file);
                        _log?.LogWarning($"[TeamLogoFallback] Could not read or decode {file} (LogoKey={key}).");
                        continue;
                    }

                    // ApplySprite preserves _link and _lastId for ImageLoader.OnClick.
                    loader.ApplySprite(sprite);
                    loader.loadedDefault = false;
                    if (_reportedTeamLogos.Add(key))
                        _log?.LogInfo($"[TeamLogoFallback] Replaced placeholder for {team?.Name ?? id} (LogoKey={key}) from {file}.");
                    return;
                }
            }
            catch (Exception ex)
            {
                if (_reportedTeamLogos.Add(id))
                    _log?.LogWarning($"[TeamLogoFallback] Could not check team image {id}: {ex.Message}");
            }
        }

        private static Sprite LoadSpriteFromFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (_portraitCache.TryGetValue(path, out var cached) && cached != null)
                return cached;
            if (!File.Exists(path)) return null;
            try
            {
                var bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, bytes, false))
                {
                    UnityEngine.Object.Destroy(tex);
                    return null;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                tex.name = Path.GetFileNameWithoutExtension(path) + "_ws";
                var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                _portraitCache[path] = sp;
                return sp;
            }
            catch { return null; }
        }

        private static Sprite LoadCustomPlayerSprite(string id)
        {
            string pngPath = Path.Combine(CustomPlayersDir, id + ".png");
            return LoadSpriteFromFile(pngPath);
        }

        // =====================================================================
        // 2. LIVE SYNC OF PLAYER PROFILE BIRTHDATE & AGE WITH GODPANEL / MODIFIER
        // =====================================================================
        private static void OnPlayerOverviewInitPostfix(PlayerOverview __instance, DataUser player)
        {
            if (__instance == null) return;
            var p = player?.TryCast<DataPlayer>() ?? __instance._player;
            if (p == null) return;
            _activeOverview = __instance;
            _trackedPlayerId = p.Id;
            _trackedBirthDate = ToManagedDate(p.BirthDate);
            SyncOverviewAndBio(__instance, p);
        }

        private static void OnPlayerOverviewRenewPostfix(PlayerOverview __instance, DataUser user)
        {
            if (__instance == null) return;
            var player = user?.TryCast<DataPlayer>() ?? __instance._player;
            if (player == null) return;
            _activeOverview = __instance;
            _trackedPlayerId = player.Id;
            _trackedBirthDate = ToManagedDate(player.BirthDate);
            SyncOverviewAndBio(__instance, player);
        }

        /// <summary>
        /// Polled every 0.25s from SuiteUiBehaviour.Update() to catch even direct field/memory edits
        /// by external modifiers (e.g. GodPanel / LiveEditor) while a PlayerOverview page is open.
        /// </summary>
        public static void TickLiveSync()
        {
            try
            {
                if (_activeOverview == null || _activeOverview.gameObject == null || !_activeOverview.gameObject.activeInHierarchy)
                    return;

                var p = _activeOverview._player;
                if (p == null) return;

                var curBd = ToManagedDate(p.BirthDate);
                if (curBd.Year < 1900) return;

                if (!string.Equals(_trackedPlayerId, p.Id, StringComparison.Ordinal) || curBd != _trackedBirthDate)
                {
                    _trackedPlayerId = p.Id;
                    _trackedBirthDate = curBd;
                    RefreshActiveOverviewLive(_activeOverview, p);
                }
            }
            catch { }
        }

        private static void RefreshActiveOverviewLive(PlayerOverview overview, DataPlayer player)
        {
            try
            {
                SyncOverviewAndBio(overview, player);
                // Re-run vanilla Renew so _age (and localized age/birthday format) updates immediately on screen!
                overview.Renew(player);
                SyncOverviewAndBio(overview, player);
            }
            catch { }
        }

        private static void SyncOverviewAndBio(PlayerOverview overview, DataPlayer player)
        {
            if (overview == null || player == null) return;
            try
            {
                var bd = ToManagedDate(player.BirthDate);
                if (bd.Year < 1900) return;

                if (!string.IsNullOrEmpty(player.Biography))
                {
                    string syncedBio = SyncBirthDateInBio(player.Biography, bd);
                    if (!string.Equals(syncedBio, player.Biography, StringComparison.Ordinal))
                        player.Biography = syncedBio;
                }

                if (overview._biography != null && !string.IsNullOrEmpty(overview._biography.text))
                {
                    string syncedUi = SyncBirthDateInBio(overview._biography.text, bd);
                    if (!string.Equals(syncedUi, overview._biography.text, StringComparison.Ordinal))
                        overview._biography.text = syncedUi;
                }
            }
            catch { }
        }

        /// <summary>
        /// Updates any embedded birth date / birth year inside a player's biography text to match DataUser.BirthDate.
        /// If the modifier has NOT changed BirthDate, the output is identical to the original bio.
        /// </summary>
        public static string SyncBirthDateInBio(string bio, DateTime bd)
        {
            if (string.IsNullOrEmpty(bio) || bd.Year < 1900 || bd.Year > 2200) return bio;
            string monthEn = (bd.Month >= 1 && bd.Month <= 12) ? EnglishMonths[bd.Month] : bd.ToString("MMMM", CultureInfo.InvariantCulture);
            string s = bio;

            // English formats
            s = RxEnBornMonthDayYear.Replace(s, m => $"{m.Groups["prefix"].Value}{monthEn} {bd.Day}, {bd.Year}");
            s = RxEnBornDayMonthYear.Replace(s, m => $"{m.Groups["prefix"].Value}{bd.Day} {monthEn} {bd.Year}");
            s = RxEnBornIso.Replace(s, m => $"{m.Groups["prefix"].Value}{bd:yyyy-MM-dd}");
            s = RxEnBornYear.Replace(s, m => $"{m.Groups["prefix"].Value}{bd.Year}");

            // Chinese formats
            s = RxZhBornPrefixFull.Replace(s, m => $"{m.Groups["prefix"].Value}{bd.Year}年{bd.Month}月{bd.Day}日");
            s = RxZhBornSuffixFull.Replace(s, m => $"{bd.Year}年{bd.Month}月{bd.Day}日{m.Groups["suffix"].Value}");
            s = RxZhBornPrefixYear.Replace(s, m => $"{m.Groups["prefix"].Value}{bd.Year}年");
            s = RxZhBornSuffixYear.Replace(s, m => $"{bd.Year}年{m.Groups["suffix"].Value}");

            return s;
        }

        private static DateTime ToManagedDate(Il2CppSystem.DateTime d) =>
            (d.Year >= 1900 && d.Year <= 2200) ? new DateTime(d.Year, d.Month, d.Day) : DateTime.MinValue;
    }
}
