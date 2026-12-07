using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace EM.MatchCenterAndLife
{
    internal enum AiRole
    {
        Audience = 0,
        PlayerVoice = 1,
        PressConference = 2,
        Board = 3
    }

    internal sealed class AiConsequences
    {
        public string Verdict = "mixed";
        public int PrDelta;
        public int BudgetDelta;
        public int MoraleDelta;
        public int FormDelta;
        public int BoardTrustDelta;
        public int ViewerDelta;
        public List<string> Tags = new();
        // Press media-relation state transitions (judged automatically by AI from dialogue)
        public bool BanReporter;
        public string BannedReporterName = "";
        public string BanReason = "";
        public string MediaClimateShift = ""; // "", "cautious", "hostile", "normal"
    }

    internal sealed class AiNarrative
    {
        public string Headline = "";
        public string Speaker = "";
        public string Body = "";
        public string FollowUp = "";
        public List<string> Danmaku = new();
    }

    internal sealed class AiDecisionResult
    {
        public AiRole Role;
        public bool IsAiGenerated;
        public string ErrorMessage = "";
        public AiConsequences Consequences = new();
        public AiNarrative Narrative = new();
        public string AppliedDeltaSummary = "";
    }

    internal static class AiEcosystemEngine
    {
        private sealed class LocalAiQuotaState
        {
            public string RealDate { get; set; } = "";
            public int AutoCallsToday { get; set; }
        }

        private static readonly HttpClient _http = new()
        {
            Timeout = TimeSpan.FromSeconds(30.0)
        };

        private static readonly ConcurrentQueue<Action> _mainThreadQueue = new();
        private static int _activeRequests;
        private static bool _quotaLoaded;
        private static LocalAiQuotaState _localQuota = new();

        private static string LocalQuotaPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "AppData", "LocalLow", "NeuronaGames", "EsportsManager", "HullMatchCenterLife", "local_ai_quota.json");

        public static bool IsBusy => _activeRequests > 0;
        public static string LastGlobalStatus { get; private set; } = "就绪";

        public static bool IsEndpointConfigured =>
            !string.IsNullOrWhiteSpace(MatchCenterConfig.TalkAiBaseUrl?.Value) &&
            !string.IsNullOrWhiteSpace(MatchCenterConfig.TalkAiModel?.Value);

        private static void EnsureLocalQuotaLoaded()
        {
            if (_quotaLoaded) return;
            _quotaLoaded = true;

            string primaryPath = LocalQuotaPath;
            try
            {
                if (File.Exists(primaryPath))
                {
                    var fromPrimary = JsonSerializer.Deserialize<LocalAiQuotaState>(File.ReadAllText(primaryPath, Encoding.UTF8));
                    if (fromPrimary != null)
                    {
                        _localQuota = fromPrimary;
                        return;
                    }
                }
            }
            catch { }

            try
            {
                string bakPath = primaryPath + ".bak";
                if (File.Exists(bakPath))
                {
                    var fromBak = JsonSerializer.Deserialize<LocalAiQuotaState>(File.ReadAllText(bakPath, Encoding.UTF8));
                    if (fromBak != null)
                    {
                        _localQuota = fromBak;
                        SaveLocalQuota();
                        return;
                    }
                }
            }
            catch { }

            _localQuota = new LocalAiQuotaState();
        }

        private static void SaveLocalQuota()
        {
            try
            {
                string localQuotaPath = LocalQuotaPath;
                string dir = Path.GetDirectoryName(localQuotaPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                string tmp = localQuotaPath + ".tmp";
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(fs, _localQuota, new JsonSerializerOptions { WriteIndented = true });
                    fs.Flush(flushToDisk: true);
                }

                if (File.Exists(localQuotaPath))
                    File.Replace(tmp, localQuotaPath, localQuotaPath + ".bak");
                else
                    File.Move(tmp, localQuotaPath);
            }
            catch { }
        }

        public static string GetImmersionLabel(int level) => Math.Clamp(level, 0, 3) switch
        {
            0 => "0 级 · 关闭 AI（纯本地模拟）",
            1 => "1 级 · 手动核心（点选时调用）",
            2 => "2 级 · 半自动（+比赛/开箱高光弹幕）",
            _ => "3 级 · 全生态 AI 导演（全角色接入）"
        };

        public static string GetRoleDisplayName(AiRole role) => role switch
        {
            AiRole.Audience => "AI 观众与弹幕",
            AiRole.PlayerVoice => "AI 选手发言",
            AiRole.PressConference => "AI 记者与发布会",
            AiRole.Board => "AI 俱乐部董事会",
            _ => "AI"
        };

        public static bool IsRoleToggleEnabled(AiRole role) => role switch
        {
            AiRole.Audience => MatchCenterConfig.AiRoleAudience?.Value ?? true,
            AiRole.PlayerVoice => MatchCenterConfig.AiRolePlayerVoice?.Value ?? true,
            AiRole.PressConference => MatchCenterConfig.AiRolePressConference?.Value ?? true,
            AiRole.Board => MatchCenterConfig.AiRoleBoard?.Value ?? true,
            _ => false
        };

        public static int GetAutoCallsRemainingToday()
        {
            EnsureLocalQuotaLoaded();
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (!string.Equals(_localQuota.RealDate, today, StringComparison.Ordinal))
            {
                _localQuota.RealDate = today;
                _localQuota.AutoCallsToday = 0;
            }
            int cap = Math.Clamp(MatchCenterConfig.AiMaxAutoCallsPerDay?.Value ?? 16, 0, 200);
            return Math.Max(0, cap - _localQuota.AutoCallsToday);
        }

        public static bool CanUseAi(AiRole role, bool isAutoTrigger)
        {
            if (!IsEndpointConfigured) return false;
            if (!MatchCenterConfig.TryGetPlainTalkAiApiKey(out _, out bool needsReentry) && needsReentry)
                return false;

            int level = Math.Clamp(MatchCenterConfig.AiImmersionLevel?.Value ?? 1, 0, 3);
            if (level <= 0) return false;
            if (!IsRoleToggleEnabled(role)) return false;

            if (isAutoTrigger)
            {
                if (level < 2) return false;
                if (GetAutoCallsRemainingToday() <= 0) return false;
            }
            return true;
        }

        private static void ConsumeAutoCallQuota()
        {
            EnsureLocalQuotaLoaded();
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (!string.Equals(_localQuota.RealDate, today, StringComparison.Ordinal))
            {
                _localQuota.RealDate = today;
                _localQuota.AutoCallsToday = 0;
            }
            _localQuota.AutoCallsToday++;
            SaveLocalQuota();
        }

        public static void QueueMainThread(Action action)
        {
            if (action != null) _mainThreadQueue.Enqueue(action);
        }

        public static void PumpCallbacks()
        {
            int count = 0;
            while (count < 8 && _mainThreadQueue.TryDequeue(out var callback))
            {
                count++;
                try
                {
                    callback?.Invoke();
                }
                catch (Exception ex)
                {
                    MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] AI callback error: {ex.Message}");
                }
            }
        }

        private static string FormatPhysicalStatus(DataPlayer p, out bool isUnavailable, out string benchReason)
        {
            isUnavailable = false;
            benchReason = "";
            if (p == null) return "";
            try
            {
                var ps = p.PhysicalStatus;
                if (ps == null) return "";
                var st = ps.CurrentStatus;
                if (st == PhysicalStatusType.Active)
                    return p.IsPhysicallyDown ? "身体偏疲惫" : "";

                string label = st switch
                {
                    PhysicalStatusType.Injured => "受伤休养中(无法出战)",
                    PhysicalStatusType.Sick => "生病休养中(无法出战)",
                    PhysicalStatusType.Vacation => "休假中(暂离阵容)",
                    PhysicalStatusType.OnEvent => "参加外部活动中(暂离阵容)",
                    _ => ""
                };
                if (string.IsNullOrEmpty(label)) return "";

                isUnavailable = true;
                benchReason = st switch
                {
                    PhysicalStatusType.Injured => "因受伤休养无法出战",
                    PhysicalStatusType.Sick => "因生病休养无法出战",
                    PhysicalStatusType.Vacation => "因休假暂离",
                    PhysicalStatusType.OnEvent => "因参加外部活动暂离",
                    _ => ""
                };

                string extra = "";
                try
                {
                    var cur = ps.Current;
                    if (cur != null)
                    {
                        var extras = new List<string>();
                        if (cur.Duration > 0 && cur.Date.Year >= 2000)
                        {
                            var today = LifeStateStore.GetGameDate();
                            int elapsed = Math.Max(0, (today.Date - new DateTime(cur.Date.Year, cur.Date.Month, cur.Date.Day)).Days);
                            int rem = Math.Max(1, cur.Duration - elapsed);
                            extras.Add($"预计还需约{rem}天恢复");
                        }
                        else if (cur.Duration > 0)
                        {
                            extras.Add($"周期约{cur.Duration}天");
                        }
                        string reasonStr = cur.Reason.ToString();
                        if (!string.IsNullOrWhiteSpace(reasonStr) &&
                            (reasonStr.IndexOf("Doctor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             reasonStr.IndexOf("Treat", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            extras.Add("正在接受医生治疗");
                        }
                        if (extras.Count > 0)
                            extra = "，" + string.Join("，", extras);
                    }
                }
                catch { }

                return label + extra;
            }
            catch { return ""; }
        }

        private static string FormatMentalStatus(DataPlayer p)
        {
            if (p == null) return "";
            try
            {
                var ms = p.MentalStatus;
                if (ms == null) return "";
                return ms.CurrentStatus switch
                {
                    MentalStatusType.Crushed => "心态崩溃",
                    MentalStatusType.Burnout => "职业倦怠/精疲力竭",
                    MentalStatusType.Irritated => "烦躁不满",
                    MentalStatusType.Depressed => "情绪低落",
                    MentalStatusType.Nervous => "紧张焦虑",
                    MentalStatusType.Focused => "高度专注",
                    MentalStatusType.Happy => "心情愉快",
                    MentalStatusType.Motivated => "斗志昂扬",
                    MentalStatusType.Charged => "极度亢奋",
                    _ => ""
                };
            }
            catch { return ""; }
        }

        private static string DescribeSkillTier(float rating)
        {
            if (rating >= 17.5f) return "世界顶级巨星级";
            if (rating >= 15.5f) return "一线明星核心级";
            if (rating >= 13.5f) return "成熟职业主力级";
            if (rating >= 11.0f) return "轮换/成长型选手";
            return "青训/潜力新人级";
        }

        private static string DescribeFormTier(int form)
        {
            if (form >= 85) return "近期手感火热";
            if (form >= 68) return "近期状态良好";
            if (form >= 50) return "近期状态平稳";
            return "近期状态低迷";
        }

        private static string DescribeMoraleTier(float morale)
        {
            if (morale >= 14f) return "士气高涨";
            if (morale >= 8f) return "士气平稳";
            return "士气低落";
        }

        private static string DescribeFitnessTier(float fitness)
        {
            if (fitness >= 14f) return "体能充沛";
            if (fitness >= 8f) return "体能正常";
            return "体能偏疲惫";
        }

        public static string FormatTeamChampionships(string teamId)
        {
            if (string.IsNullOrWhiteSpace(teamId)) return "";
            try
            {
                var shelves = TrophyRoomData.Collect(teamId);
                if (shelves == null || shelves.IsEmpty) return "";

                var titles = new List<(DateTime date, string label)>();
                void CollectFrom(Il2CppSystem.Collections.Generic.List<TrophyRoomEntry> list)
                {
                    if (list == null) return;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var e = list.get_Item(i);
                        if (e == null || e.Place != 1) continue;
                        string name = !string.IsNullOrWhiteSpace(e.TournamentName) ? e.TournamentName.Trim() : "职业赛事";
                        int yr = e.DateEnd.Year >= 2000 ? e.DateEnd.Year : 0;
                        var dt = yr >= 2000
                            ? new DateTime(yr, Math.Clamp(e.DateEnd.Month, 1, 12), Math.Clamp(e.DateEnd.Day, 1, 28))
                            : DateTime.MinValue;
                        string tierStr = "";
                        try
                        {
                            string t = e.Tier.ToString();
                            if (!string.IsNullOrWhiteSpace(t)) tierStr = $"[{t}]";
                        }
                        catch { }
                        string lbl = yr >= 2000 ? $"{yr} {name}{tierStr}" : $"{name}{tierStr}";
                        titles.Add((dt, lbl));
                    }
                }

                CollectFrom(shelves.Featured);
                CollectFrom(shelves.Minor);
                if (titles.Count == 0) return "";

                titles.Sort((a, b) => b.date.CompareTo(a.date));
                var labels = new List<string>(titles.Count);
                for (int i = 0; i < titles.Count; i++)
                    labels.Add(titles[i].label);

                return $"共 {titles.Count} 冠（{string.Join("、", labels)}）";
            }
            catch { return ""; }
        }

        public static string FormatPlayerHonours(DataPlayer p, bool fullForFocus = false)
        {
            if (p == null) return "";
            try
            {
                if (string.IsNullOrEmpty(p.Id)) return "";
                var entries = PlayerHonoursBuilder.Build(p.Id);
                if (entries == null || entries.Count == 0) return "";

                int curYear = LifeStateStore.GetGameDate().Year;
                var topList = new List<string>();
                var majorList = new List<string>();
                var recentMvps = new List<string>();
                var recentTitles = new List<string>();
                int totalMvpCount = 0;
                int totalOtherTitles = 0;

                for (int i = 0; i < entries.Count; i++)
                {
                    var e = entries.get_Item(i);
                    if (e == null) continue;
                    switch (e.Kind)
                    {
                        case PlayerHonourKind.TopOfYear:
                            if (e.Place > 0)
                                topList.Add(e.Year >= 2000 ? $"{e.Year}年度TOP{e.Place}" : $"年度TOP{e.Place}");
                            break;

                        case PlayerHonourKind.MajorTitle:
                            {
                                string mName = !string.IsNullOrWhiteSpace(e.TournamentName) ? e.TournamentName : "Major";
                                majorList.Add(e.Year >= 2000 ? $"{e.Year} {mName}" : mName);
                            }
                            break;

                        case PlayerHonourKind.TournamentMvp:
                            totalMvpCount++;
                            bool isRecentMvp = e.Year <= 0 || e.Year >= curYear - 2;
                            if (isRecentMvp && recentMvps.Count < (fullForFocus ? 5 : 3))
                            {
                                var mvpNames = e.MvpTournamentNames?.TryCast<Il2CppSystem.Collections.Generic.List<string>>();
                                if (mvpNames != null && mvpNames.Count > 0)
                                {
                                    for (int j = 0; j < mvpNames.Count && recentMvps.Count < (fullForFocus ? 5 : 3); j++)
                                    {
                                        string mn = mvpNames.get_Item(j);
                                        if (!string.IsNullOrWhiteSpace(mn))
                                            recentMvps.Add(e.Year >= 2000 ? $"{e.Year} {mn}" : mn);
                                    }
                                }
                                else if (!string.IsNullOrWhiteSpace(e.TournamentName))
                                {
                                    recentMvps.Add(e.Year >= 2000 ? $"{e.Year} {e.TournamentName}" : e.TournamentName);
                                }
                            }
                            break;

                        case PlayerHonourKind.Title:
                            totalOtherTitles++;
                            bool isRecentTitle = e.Year <= 0 || e.Year >= curYear - 1;
                            if (isRecentTitle && recentTitles.Count < (fullForFocus ? 4 : 2) && !string.IsNullOrWhiteSpace(e.TournamentName))
                                recentTitles.Add(e.Year >= 2000 ? $"{e.Year} {e.TournamentName}" : e.TournamentName);
                            break;
                    }
                }

                var parts = new List<string>();
                if (majorList.Count > 0)
                    parts.Add("Major冠军:" + string.Join("/", majorList));
                if (topList.Count > 0)
                    parts.Add(string.Join("/", topList));
                if (recentMvps.Count > 0)
                {
                    string mvpSuffix = totalMvpCount > recentMvps.Count ? $"(生涯共{totalMvpCount}次MVP)" : "";
                    parts.Add("近期赛事MVP:" + string.Join("/", recentMvps) + mvpSuffix);
                }
                else if (totalMvpCount > 0)
                    parts.Add($"生涯赛事MVP×{totalMvpCount}");
                if (recentTitles.Count > 0)
                    parts.Add("近期夺冠:" + string.Join("/", recentTitles));
                else if (fullForFocus && totalOtherTitles > 0)
                    parts.Add($"生涯其他冠军×{totalOtherTitles}");

                return parts.Count > 0 ? string.Join(" | ", parts) : "";
            }
            catch { return ""; }
        }

        public static string FormatPlayerFactLine(DataPlayer p, bool? isStarterOverride = null, bool includeHonours = true)
        {
            if (p == null) return "";
            float morale = 10f, fitness = 10f;
            try { morale = p.Attributes.GetValue(AttributeType.Morale); } catch { }
            try { fitness = p.Attributes.GetValue(AttributeType.Fitness); } catch { }

            string physStr = FormatPhysicalStatus(p, out bool isUnavailable, out string benchReason);
            string mentalStr = FormatMentalStatus(p);

            bool isAcademyPlayer = false;
            string academyTeamName = "";
            bool onBench = false;
            try
            {
                var mainTeam = GlobalValues.DataTeam;
                var acadTeam = FindUserAcademyTeam();
                if (acadTeam != null && !string.IsNullOrEmpty(p.TeamId) &&
                    string.Equals(p.TeamId, acadTeam.Id, StringComparison.OrdinalIgnoreCase))
                {
                    isAcademyPlayer = true;
                    academyTeamName = acadTeam.Name ?? "青训队";
                    onBench = isStarterOverride.HasValue ? !isStarterOverride.Value : DataPlayer.IsOnBench(acadTeam, p);
                }
                else
                {
                    onBench = isStarterOverride.HasValue ? !isStarterOverride.Value : (mainTeam != null && DataPlayer.IsOnBench(mainTeam, p));
                }
            }
            catch { }
            string rosterPos;
            if (isAcademyPlayer)
            {
                if (onBench)
                {
                    rosterPos = isUnavailable && !string.IsNullOrEmpty(benchReason)
                        ? $"青训队({academyTeamName})暂列替补({benchReason})"
                        : $"青训队({academyTeamName})替补席";
                }
                else
                {
                    rosterPos = isUnavailable && !string.IsNullOrEmpty(benchReason)
                        ? $"青训队({academyTeamName})主力({benchReason})"
                        : $"青训队({academyTeamName})主力";
                }
            }
            else if (onBench)
            {
                if (isUnavailable && !string.IsNullOrEmpty(benchReason))
                    rosterPos = $"暂列替补席({benchReason})";
                else
                    rosterPos = p.BenchRestlessnessWeeks > 0 ? $"替补席(已坐板凳{p.BenchRestlessnessWeeks}周)" : "替补席";
            }
            else
            {
                rosterPos = isUnavailable && !string.IsNullOrEmpty(benchReason)
                    ? $"主力名单({benchReason})"
                    : "主力首发";
            }

            string roleStr = "";
            try { roleStr = !string.IsNullOrWhiteSpace(p.RawRole) ? p.RawRole : p.MainRole.ToString(); } catch { }
            string rolePart = string.IsNullOrWhiteSpace(roleStr) ? "" : $", 位置={roleStr}";

            string contractPart = "";
            try
            {
                if (p.Contract != null)
                {
                    var exp = p.Contract.EndDate;
                    if (exp.Year >= 2000)
                    {
                        var today = LifeStateStore.GetGameDate();
                        int daysLeft = (new DateTime(exp.Year, exp.Month, exp.Day) - today.Date).Days;
                        contractPart = $", 合同至{exp.Year}-{exp.Month:D2}-{exp.Day:D2}" + (daysLeft <= 90 ? "(即将到期)" : "");
                    }
                    if (!string.IsNullOrWhiteSpace(p.Contract.LoanParentTeamId))
                    {
                        string parentClub = DataTeams.Get(p.Contract.LoanParentTeamId)?.Name ?? p.Contract.LoanParentTeamId;
                        contractPart += $", 租借自{parentClub}";
                        if (p.Contract.LoanParentMonthsRemaining > 0)
                            contractPart += $"(剩{p.Contract.LoanParentMonthsRemaining}个月)";
                    }
                }
            }
            catch { }

            var flags = new List<string>();
            if (!string.IsNullOrEmpty(physStr)) flags.Add($"身体:{physStr}");
            if (!string.IsNullOrEmpty(mentalStr)) flags.Add($"心理:{mentalStr}");
            if (p.IsIGL) flags.Add("IGL指挥");
            if (p.WantsTransfer)
            {
                string r = "";
                try { r = p.WantsTransferReason.ToString(); } catch { }
                flags.Add(string.IsNullOrWhiteSpace(r) ? "有离队意愿" : $"有离队意愿({r})");
            }
            if (p.WageDemandPending) flags.Add("有加薪诉求");
            if (p.WillRetire) flags.Add("已宣布将退役");
            string flagPart = flags.Count > 0 ? ", 特殊状态=[" + string.Join(" | ", flags) + "]" : "";

            int age = 0, salary = 0, cost = 0;
            try { age = p.Age; } catch { }
            try { salary = p.Salary; } catch { }
            try { cost = p.TransferCost; } catch { }

            string skillTier = DescribeSkillTier(p.Rating);
            string formTier = DescribeFormTier(p.Form);
            string moraleTier = DescribeMoraleTier(morale);
            string fitnessTier = DescribeFitnessTier(fitness);

            string honourPart = "";
            if (includeHonours)
            {
                string h = FormatPlayerHonours(p, fullForFocus: false);
                if (!string.IsNullOrEmpty(h))
                    honourPart = $", 个人荣誉=[{h}]";
            }

            return $"{p.Nick}[{rosterPos}{rolePart}, {age}岁]: 实力定位={skillTier}, {formTier}, {moraleTier}, {fitnessTier}, 薪资 ${salary:N0}, 参考身价 ${cost:N0}{contractPart}{honourPart}{flagPart}";
        }

        internal sealed class MatchRoundAnalysis
        {
            public bool HasMapScores;
            public bool IsBo1;
            public bool Won;
            public int SeriesUs;
            public int SeriesThem;
            public int MapCount;
            public int TotalOurRounds;
            public int TotalOppRounds;
            public int NetRounds => TotalOurRounds - TotalOppRounds;
            public int OurShutoutMaps;   // 13:0
            public int OppShutoutMaps;   // 0:13
            public int OurBlowoutMaps;   // margin >= 9 (13:0..13:4)
            public int OppBlowoutMaps;   // margin <= -9 (0:13..4:13)
            public int CloseOrOtMaps;    // |margin| <= 4 or OT
            public int OtMaps;
            public int DeciderDiff;
            public bool DeciderIsOt;
            public bool IsTrueShutout;    // BO1 13:0
            public bool IsDominantSweep;  // true crushing win (BO1 13:0..13:4, or BO3/BO5 2:0/3:0 without close grind)
            public bool IsDominantLoss;   // symmetric crushing loss
            public bool IsNailBiter;      // close grind / OT / 2:0 where every map was close / 2:1 or 3:2 tight decider
            public string MapsCompact = "";   // e.g. "Mirage 13:10" or "Mirage 13:10, Inferno 13:2"
            public string VerdictLabel = "";  // e.g. "13:0 剃光头零封血洗" / "胶着苦战险胜" / "大比分虽为2:0，但图图鏖战极度胶着"
        }

        private static List<MapOverallRecord> CollectMatchMapRecords(DataMatch match)
        {
            var list = new List<MapOverallRecord>();
            if (match == null) return list;
            try
            {
                var direct = match.MapStats;
                if (direct != null && direct.Count > 0)
                {
                    for (int i = 0; i < direct.Count; i++)
                    {
                        var r = direct.get_Item(i);
                        if (r != null) list.Add(r);
                    }
                    return list;
                }
            }
            catch { }
            try
            {
                var ids = match.MapStatsIds;
                if (ids != null && ids.Count > 0)
                {
                    for (int i = 0; i < ids.Count; i++)
                    {
                        var r = MapStatsStorage.Get(ids.get_Item(i));
                        if (r != null) list.Add(r);
                    }
                }
            }
            catch { }
            return list;
        }

        public static MatchRoundAnalysis AnalyzeMatchRounds(DataMatch match, string myTeamId)
        {
            var a = new MatchRoundAnalysis();
            if (match == null) return a;
            try
            {
                string myId = !string.IsNullOrEmpty(myTeamId) ? myTeamId : (GlobalValues.TeamId ?? "");
                bool weT1 = string.Equals(match.Team1Id, myId, StringComparison.OrdinalIgnoreCase);
                string oppId = weT1 ? match.Team2Id : match.Team1Id;
                a.SeriesUs = weT1 ? match.Team1Score : match.Team2Score;
                a.SeriesThem = weT1 ? match.Team2Score : match.Team1Score;
                a.Won = a.SeriesUs >= a.SeriesThem;

                string seriesStr = "";
                try { seriesStr = match.SeriesType.ToString(); } catch { }
                bool seriesIsBo1 = seriesStr.IndexOf("1", StringComparison.Ordinal) >= 0 &&
                                   seriesStr.IndexOf("3", StringComparison.Ordinal) < 0 &&
                                   seriesStr.IndexOf("5", StringComparison.Ordinal) < 0;

                var recs = CollectMatchMapRecords(match);
                var mapTokens = new List<string>();
                int played = 0;

                for (int i = 0; i < recs.Count; i++)
                {
                    var rec = recs[i];
                    if (rec == null) continue;
                    int ourR = 0, oppR = 0;
                    try
                    {
                        ourR = rec.GetTeamScore(myId);
                        oppR = rec.GetTeamScore(oppId);
                    }
                    catch { continue; }
                    if (ourR <= 0 && oppR <= 0) continue;

                    played++;
                    int diff = ourR - oppR;
                    int absDiff = Math.Abs(diff);
                    int maxR = Math.Max(ourR, oppR);
                    int minR = Math.Min(ourR, oppR);
                    bool isOt = maxR > 13;

                    a.TotalOurRounds += ourR;
                    a.TotalOppRounds += oppR;
                    if (isOt) a.OtMaps++;
                    if (isOt || absDiff <= 4) a.CloseOrOtMaps++;
                    if (diff > 0 && minR == 0 && maxR >= 13) a.OurShutoutMaps++;
                    if (diff < 0 && minR == 0 && maxR >= 13) a.OppShutoutMaps++;
                    if (!isOt && diff >= 9) a.OurBlowoutMaps++;
                    if (!isOt && diff <= -9) a.OppBlowoutMaps++;

                    a.DeciderDiff = diff;
                    a.DeciderIsOt = isOt;

                    string mapName = "Map" + played;
                    try { mapName = UiTheme.FormatMapName(rec.Map); } catch { }
                    string otTag = isOt ? "(加时)" : "";
                    mapTokens.Add($"{mapName} {ourR}:{oppR}{otTag}");
                }

                a.MapCount = played;
                a.HasMapScores = played > 0;
                a.IsBo1 = seriesIsBo1 || (played == 1 && (a.SeriesUs + a.SeriesThem == 1));
                a.MapsCompact = string.Join(", ", mapTokens);

                if (!a.HasMapScores)
                    return a;

                float avgSigned = (float)a.NetRounds / Math.Max(1, played);
                string netStr = a.NetRounds > 0 ? $"+{a.NetRounds}" : a.NetRounds.ToString();

                if (a.IsBo1)
                {
                    // BO1: 100% weight on the single map's round score!
                    if (a.Won)
                    {
                        if (a.OurShutoutMaps > 0)
                        {
                            a.IsTrueShutout = true;
                            a.IsDominantSweep = true;
                            a.VerdictLabel = "13:0 剃光头零封血洗";
                        }
                        else if (a.OurBlowoutMaps > 0)
                        {
                            a.IsDominantSweep = true;
                            a.VerdictLabel = $"单边碾压大胜（净胜 {netStr} 回合）";
                        }
                        else if (a.OtMaps > 0)
                        {
                            a.IsNailBiter = true;
                            a.VerdictLabel = "加时鏖战惊险拿下";
                        }
                        else if (a.CloseOrOtMaps > 0)
                        {
                            a.IsNailBiter = true;
                            a.VerdictLabel = $"胶着苦战险胜（仅赢 {a.NetRounds} 回合，绝非轻松碾压）";
                        }
                        else
                        {
                            a.VerdictLabel = $"稳健掌控取胜（净胜 {netStr} 回合）";
                        }
                    }
                    else
                    {
                        if (a.OppShutoutMaps > 0)
                        {
                            a.IsDominantLoss = true;
                            a.VerdictLabel = "0:13 遭剃光头零封惨败";
                        }
                        else if (a.OppBlowoutMaps > 0)
                        {
                            a.IsDominantLoss = true;
                            a.VerdictLabel = $"遭单边碾压惨败（净负 {a.NetRounds} 回合）";
                        }
                        else if (a.OtMaps > 0)
                        {
                            a.IsNailBiter = true;
                            a.VerdictLabel = "加时苦战惜败";
                        }
                        else if (a.CloseOrOtMaps > 0)
                        {
                            a.IsNailBiter = true;
                            a.VerdictLabel = $"胶着鏖战惜败（仅差 {Math.Abs(a.NetRounds)} 回合）";
                        }
                        else
                        {
                            a.VerdictLabel = $"节奏受制完败（净负 {a.NetRounds} 回合）";
                        }
                    }
                }
                else if (a.Won && a.SeriesThem == 0)
                {
                    // BO3/BO5 clean series sweep (2:0 / 3:0): balance series sweep + per-map round margins
                    if (a.CloseOrOtMaps == played)
                    {
                        a.IsNailBiter = true;
                        a.VerdictLabel = $"大比分虽为 {a.SeriesUs}:0，但图图鏖战极度胶着（总回合 {a.TotalOurRounds}:{a.TotalOppRounds}，净胜 {netStr}，绝非轻松碾压）";
                    }
                    else if (a.OurShutoutMaps > 0 && a.CloseOrOtMaps > 0)
                    {
                        a.IsDominantSweep = true;
                        a.VerdictLabel = $"{a.SeriesUs}:0 零封但进程冷热不均（含一图 13:0 血洗，另有图打得极胶着，总回合 {a.TotalOurRounds}:{a.TotalOppRounds}）";
                    }
                    else if (avgSigned >= 7.0f || (a.OurShutoutMaps > 0 && a.CloseOrOtMaps == 0))
                    {
                        a.IsDominantSweep = true;
                        a.VerdictLabel = $"全程碾压式 {a.SeriesUs}:0 零封横扫（总回合 {a.TotalOurRounds}:{a.TotalOppRounds}，净胜 {netStr}）";
                    }
                    else
                    {
                        a.IsDominantSweep = avgSigned >= 5.5f && a.CloseOrOtMaps == 0;
                        a.VerdictLabel = $"稳健 {a.SeriesUs}:0 拿下（总回合 {a.TotalOurRounds}:{a.TotalOppRounds}，净胜 {netStr}）";
                    }
                }
                else if (!a.Won && a.SeriesUs == 0)
                {
                    // BO3/BO5 swept loss (0:2 / 0:3)
                    if (a.CloseOrOtMaps == played)
                    {
                        a.IsNailBiter = true;
                        a.VerdictLabel = $"大比分虽为 0:{a.SeriesThem}，但图图紧咬惜败（总回合 {a.TotalOurRounds}:{a.TotalOppRounds}，并非溃败）";
                    }
                    else if (avgSigned <= -7.0f || (a.OppShutoutMaps > 0 && a.CloseOrOtMaps == 0))
                    {
                        a.IsDominantLoss = true;
                        a.VerdictLabel = $"遭 0:{a.SeriesThem} 全程碾压零封（总回合 {a.TotalOurRounds}:{a.TotalOppRounds}）";
                    }
                    else
                    {
                        a.IsDominantLoss = avgSigned <= -5.5f && a.CloseOrOtMaps == 0;
                        a.VerdictLabel = $"0:{a.SeriesThem} 完败（总回合 {a.TotalOurRounds}:{a.TotalOppRounds}）";
                    }
                }
                else
                {
                    // BO3/BO5 split series (2:1, 3:1, 3:2, 1:2, 1:3, 2:3): balance series, decider weight, and total rounds
                    bool wentFull = (a.SeriesUs == 2 && a.SeriesThem == 1) || (a.SeriesUs == 1 && a.SeriesThem == 2) ||
                                    (a.SeriesUs == 3 && a.SeriesThem == 2) || (a.SeriesUs == 2 && a.SeriesThem == 3);
                    if (a.Won)
                    {
                        if (wentFull && (a.DeciderIsOt || Math.Abs(a.DeciderDiff) <= 4))
                        {
                            a.IsNailBiter = true;
                            a.VerdictLabel = $"打满惊险绝杀（决胜图拉满，总回合 {a.TotalOurRounds}:{a.TotalOppRounds}，净胜 {netStr}）";
                        }
                        else if (wentFull && a.DeciderDiff >= 8)
                        {
                            a.VerdictLabel = $"拉满后决胜图强势碾压终结（决胜图净胜 +{a.DeciderDiff} 回合，总回合 {a.TotalOurRounds}:{a.TotalOppRounds}）";
                        }
                        else if (a.OppBlowoutMaps > 0)
                        {
                            a.IsNailBiter = true;
                            a.VerdictLabel = $"顶住单图大比分溃败压力韧性翻盘（总回合 {a.TotalOurRounds}:{a.TotalOppRounds}，净胜 {netStr}）";
                        }
                        else
                        {
                            a.VerdictLabel = $"有来有回拿下系列赛（总回合 {a.TotalOurRounds}:{a.TotalOppRounds}，净胜 {netStr}）";
                        }
                    }
                    else
                    {
                        if (wentFull && (a.DeciderIsOt || Math.Abs(a.DeciderDiff) <= 4))
                        {
                            a.IsNailBiter = true;
                            a.VerdictLabel = $"打满决胜图毫厘惜败（总回合 {a.TotalOurRounds}:{a.TotalOppRounds}，净胜 {netStr}）";
                        }
                        else if (wentFull && a.DeciderDiff <= -8)
                        {
                            a.VerdictLabel = $"拖入决胜图后体能/节奏崩盘落败（决胜图净负 {a.DeciderDiff} 回合，总回合 {a.TotalOurRounds}:{a.TotalOppRounds}）";
                        }
                        else
                        {
                            a.VerdictLabel = $"苦战不敌落败（总回合 {a.TotalOurRounds}:{a.TotalOppRounds}，净胜 {netStr}）";
                        }
                    }
                }
            }
            catch { }
            return a;
        }

        public static string FormatMatchScoreWithRounds(DataMatch match, string myTeamId, bool includeVerdict = true)
        {
            if (match == null) return "";
            var a = AnalyzeMatchRounds(match, myTeamId);
            if (!a.HasMapScores) return "";
            return includeVerdict && !string.IsNullOrEmpty(a.VerdictLabel)
                ? $"，小分[{a.MapsCompact}]，局势定性:{a.VerdictLabel}"
                : $"，小分[{a.MapsCompact}]";
        }

        public static string FormatMvpWithSide(DataMatch match, string myTeamId)
        {
            if (match == null || string.IsNullOrEmpty(match.MVPId)) return "";
            try
            {
                var mvp = DataPlayers.Get(match.MVPId);
                if (mvp == null || string.IsNullOrWhiteSpace(mvp.Nick)) return "";
                bool isOurs = !string.IsNullOrEmpty(myTeamId) &&
                              string.Equals(mvp.TeamId, myTeamId, StringComparison.OrdinalIgnoreCase);
                return $"{mvp.Nick}({(isOurs ? "我方队员" : "对手队员")})";
            }
            catch { return ""; }
        }

        public static string BuildOpponentBrief(string oppTeamId)
        {
            if (string.IsNullOrWhiteSpace(oppTeamId)) return "";
            try
            {
                var opp = DataTeams.Get(oppTeamId);
                if (opp == null) return "";
                int rank = GetUserVrsRank(oppTeamId, out float ers);
                var starNicks = new List<string>();
                if (opp.MainSquad != null)
                {
                    var starters = new List<DataPlayer>();
                    for (int i = 0; i < opp.MainSquad.Count; i++)
                    {
                        var p = DataPlayers.Get(opp.MainSquad.get_Item(i));
                        if (p != null) starters.Add(p);
                    }
                    starters.Sort((a, b) => b.Rating.CompareTo(a.Rating));
                    for (int i = 0; i < Math.Min(3, starters.Count); i++)
                        starNicks.Add(starters[i].Nick);
                }
                string roster = starNicks.Count > 0 ? $"，主力核心: {string.Join("/", starNicks)}" : "";
                return $"{opp.Name}（对手，VRS 世界 #{rank} / {ers:0}分{roster}）";
            }
            catch { return ""; }
        }

        public static DataTeam FindUserAcademyTeam()
        {
            try
            {
                string myId = GlobalValues.TeamId ?? GlobalValues.DataTeam?.Id ?? "";
                if (string.IsNullOrEmpty(myId)) return null;
                var list = DataTeams.List?.TryCast<Il2CppSystem.Collections.Generic.List<DataTeam>>();
                if (list == null) return null;
                for (int i = 0; i < list.Count; i++)
                {
                    var t = list.get_Item(i);
                    if (t != null && t.IsAcademy &&
                        string.Equals(t.OriginTeamId, myId, StringComparison.OrdinalIgnoreCase))
                    {
                        return t;
                    }
                }
            }
            catch { }
            return null;
        }

        public static string BuildMediaClimateContext()
        {
            try
            {
                var st = LifeStateStore.Current;
                if (st == null) return "";
                bool hasBans = st.BannedReporters != null && st.BannedReporters.Count > 0;
                bool hasClimate = !string.IsNullOrEmpty(st.MediaClimate) &&
                                  !string.Equals(st.MediaClimate, "normal", StringComparison.OrdinalIgnoreCase) &&
                                  st.MediaClimateRemainingPresses > 0;
                if (!hasBans && !hasClimate) return "";

                var sb = new StringBuilder();
                if (hasBans)
                {
                    var parts = new List<string>();
                    for (int i = 0; i < st.BannedReporters.Count; i++)
                    {
                        var b = st.BannedReporters[i];
                        if (b == null || string.IsNullOrWhiteSpace(b.ReporterName)) continue;
                        string r = string.IsNullOrWhiteSpace(b.Reason) ? "被经理拉黑/收证" : b.Reason;
                        parts.Add($"{b.ReporterName}({b.Outlet}，{r}，尚余{b.RemainingPresses}场禁入)");
                    }
                    if (parts.Count > 0)
                        sb.AppendLine("已被经理收证/禁入发布会的记者名单（绝对禁止再使用这些记者名出场，请换用新替补记者名）: " + string.Join("；", parts));
                }

                if (hasClimate)
                {
                    if (string.Equals(st.MediaClimate, "cautious", StringComparison.OrdinalIgnoreCase))
                        sb.AppendLine($"当前媒体采访氛围: 【谨慎斟酌】（尚余{st.MediaClimateRemainingPresses}场）——因前任同行刚被经理收证/封杀，新派来的记者提问明显更注意分寸、措辞更委婉谨慎，会在保持专业的同时避免肆无忌惮越界挑衅。");
                    else if (string.Equals(st.MediaClimate, "hostile", StringComparison.OrdinalIgnoreCase))
                        sb.AppendLine($"当前媒体采访氛围: 【舆论紧绷】（尚余{st.MediaClimateRemainingPresses}场）——媒体对俱乐部此前的强硬态度仍有议论，提问更关注公关边界与管理层回应。");
                }
                return sb.ToString().Trim();
            }
            catch { return ""; }
        }

        private static string GetTourneyTag(DataMatch m)
        {
            if (m == null) return "职业赛事";
            try
            {
                var tour = DataTournaments.Get(m.TournamentId);
                if (tour != null)
                    return $"{tour.Name}[{tour.Tier}/{(tour.IsLan ? "线下LAN" : "线上")}]";
            }
            catch { }
            return GetTourneyName(m);
        }

        public static string BuildLiveClubContextSnapshot(DataPlayer focusPlayer = null)
        {
            var sb = new StringBuilder();
            try
            {
                var team = GlobalValues.DataTeam;
                var st = LifeStateStore.Current;
                var gameDate = LifeStateStore.GetGameDate();
                string myId = team?.Id ?? GlobalValues.TeamId ?? "";
                string myClub = team?.Name ?? "本队";
                sb.AppendLine($"当前日期: {gameDate:yyyy-MM-dd}");

                if (team != null)
                {
                    int rank = GetUserVrsRank(team.Id, out float ers);
                    sb.AppendLine($"玩家俱乐部（我方/本队）: {myClub} (VRS 世界排名 #{rank}, VRS 积分 {ers:0})");
                    sb.AppendLine($"我方运营预算: ${team.OperationalBudget:N0} | 我方转会预算: ${team.TransferBudget:N0} | 我方奖杯数: {team.TrophyCount}");
                }

                sb.AppendLine($"董事会信任度: {st.BoardTrust}/100 | 当前董事会要求: {st.ActiveBoardDirective}");

                var starterSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    if (team?.MainSquad != null)
                        for (int i = 0; i < team.MainSquad.Count; i++)
                            starterSet.Add(team.MainSquad.get_Item(i) ?? "");
                }
                catch { }

                var userPlayers = ProLifeEngine.GetUserPlayers();
                if (userPlayers.Count > 0)
                {
                    sb.AppendLine($"我方 {myClub} 现役球员名单（严格区分主力首发与替补席）:");
                    for (int i = 0; i < userPlayers.Count; i++)
                    {
                        var p = userPlayers[i];
                        if (p == null) continue;
                        bool isStarter = starterSet.Count > 0 && starterSet.Contains(p.Id ?? "");
                        sb.AppendLine("- " + FormatPlayerFactLine(p, starterSet.Count > 0 ? isStarter : (bool?)null));
                    }
                }

                if (focusPlayer != null)
                {
                    bool isStarter = starterSet.Count > 0 && starterSet.Contains(focusPlayer.Id ?? "");
                    string focusHonours = FormatPlayerHonours(focusPlayer, fullForFocus: true);
                    string focusHonourSuffix = string.IsNullOrEmpty(focusHonours) ? "" : $" | 个人荣誉档案=[{focusHonours}]";
                    sb.AppendLine("当前焦点选手（我方队员）: " + FormatPlayerFactLine(focusPlayer, starterSet.Count > 0 ? isStarter : (bool?)null, includeHonours: false) + focusHonourSuffix);
                }

                string mainChamps = FormatTeamChampionships(myId);
                if (!string.IsNullOrEmpty(mainChamps))
                    sb.AppendLine($"我方一线队历史冠军荣誉: {mainChamps}");

                var acadTeam = FindUserAcademyTeam();
                if (acadTeam != null)
                {
                    int acadRank = GetUserVrsRank(acadTeam.Id, out float acadErs);
                    var acadNicks = new List<string>();
                    try
                    {
                        if (acadTeam.FullSquad != null)
                        {
                            for (int i = 0; i < acadTeam.FullSquad.Count; i++)
                            {
                                var ap = DataPlayers.Get(acadTeam.FullSquad.get_Item(i));
                                if (ap != null && !string.IsNullOrWhiteSpace(ap.Nick))
                                {
                                    string apHon = FormatPlayerHonours(ap, fullForFocus: false);
                                    acadNicks.Add(string.IsNullOrEmpty(apHon) ? $"{ap.Nick}({ap.Age}岁)" : $"{ap.Nick}({ap.Age}岁,{apHon})");
                                }
                            }
                        }
                    }
                    catch { }
                    string rosterStr = acadNicks.Count > 0 ? string.Join("、", acadNicks) : "暂无登记队员";
                    sb.AppendLine($"我方青训队（青年队）: {acadTeam.Name} | VRS 世界排名 #{acadRank} ({acadErs:0}分)（共 {acadNicks.Count} 人：{rosterStr}；符合年龄的成年队选手可下放至青训队，青训队员也可提拔上一线队）");

                    string acadChamps = FormatTeamChampionships(acadTeam.Id);
                    if (!string.IsNullOrEmpty(acadChamps))
                        sb.AppendLine($"青训队历史冠军荣誉: {acadChamps}");

                    var acadLastMatch = FindLastFinishedTeamMatch(acadTeam.Id, maxDaysAgo: 7);
                    if (acadLastMatch != null)
                    {
                        bool acadT1 = string.Equals(acadLastMatch.Team1Id, acadTeam.Id, StringComparison.OrdinalIgnoreCase);
                        int aUs = acadT1 ? acadLastMatch.Team1Score : acadLastMatch.Team2Score;
                        int aThem = acadT1 ? acadLastMatch.Team2Score : acadLastMatch.Team1Score;
                        string oppId = acadT1 ? acadLastMatch.Team2Id : acadLastMatch.Team1Id;
                        string oppName = !string.IsNullOrEmpty(oppId) ? (DataTeams.Get(oppId)?.Name ?? "对手") : "对手";
                        string aTour = GetTourneyTag(acadLastMatch);
                        string aRounds = FormatMatchScoreWithRounds(acadLastMatch, acadTeam.Id, includeVerdict: true);
                        string aMvp = FormatMvpWithSide(acadLastMatch, acadTeam.Id);
                        string aMvpPart = string.IsNullOrEmpty(aMvp) ? "" : $"，本场MVP: {aMvp}";
                        sb.AppendLine($"青训队最近完赛正赛: {aTour} ({acadLastMatch.SeriesType}) | 我方青训队 {acadTeam.Name} {aUs}:{aThem} 对手 {oppName}（{(aUs >= aThem ? "青训队获胜" : "青训队落败")}{aRounds}{aMvpPart}）");
                    }
                }
                else
                {
                    sb.AppendLine("我方青训队（青年队）: 暂未组建（游戏支持后续创建青训队并进行上下调动）");
                }

                string mediaCtx = BuildMediaClimateContext();
                if (!string.IsNullOrEmpty(mediaCtx))
                    sb.AppendLine(mediaCtx);

                var (wins, losses, summary) = ProLifeEngine.SummarizeRecentOfficialForm();
                sb.AppendLine($"我方近期正赛战绩: {wins}胜 {losses}负 ({summary})");

                var lastMatch = FindLastFinishedUserMatch();
                if (lastMatch != null)
                {
                    string opp = GetOpponentName(lastMatch);
                    string tour = GetTourneyTag(lastMatch);
                    bool weT1 = lastMatch.Team1Id == myId;
                    int us = weT1 ? lastMatch.Team1Score : lastMatch.Team2Score;
                    int them = weT1 ? lastMatch.Team2Score : lastMatch.Team1Score;
                    string mvpInfo = FormatMvpWithSide(lastMatch, myId);
                    string mvpPart = string.IsNullOrEmpty(mvpInfo) ? "" : $"，本场MVP: {mvpInfo}";
                    string roundPart = FormatMatchScoreWithRounds(lastMatch, myId, includeVerdict: true);
                    sb.AppendLine($"最近完赛正赛: {tour} ({lastMatch.SeriesType}) | 我方 {myClub} {us}:{them} 对手 {opp}（{(us >= them ? "我方获胜" : "我方落败")}{roundPart}{mvpPart}）");
                }

                var nextMatch = ProLifeEngine.FindNextUpcomingUserMatch();
                if (nextMatch != null)
                {
                    string oppId = nextMatch.Team1Id == myId ? nextMatch.Team2Id : nextMatch.Team1Id;
                    string oppBrief = BuildOpponentBrief(oppId);
                    if (string.IsNullOrEmpty(oppBrief)) oppBrief = GetOpponentName(nextMatch);
                    string tour = GetTourneyTag(nextMatch);
                    sb.AppendLine($"下一场正赛: {tour} ({nextMatch.SeriesType}) | 我方 {myClub} 对阵 {oppBrief}（日期 {nextMatch.Date.Year}-{nextMatch.Date.Month:D2}-{nextMatch.Date.Day:D2}）");
                }

                AppendRecentMatchContext(sb);
                AppendActivityContext(sb, st);

                string customLore = (MatchCenterConfig.AiCustomClubLore?.Value ?? "").Trim();
                if (!string.IsNullOrEmpty(customLore))
                    sb.AppendLine($"玩家自定义俱乐部人设补充: {customLore}");
            }
            catch { }
            return sb.ToString().Trim();
        }

        private static List<DataMatch> CollectRecentUserMatches(int daysBack, int maxCount)
        {
            var result = new List<DataMatch>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string myId = GlobalValues.TeamId ?? "";
            if (string.IsNullOrEmpty(myId)) return result;

            try
            {
                DateTime today = LifeStateStore.GetGameDate();
                DateTime startDay = today.AddDays(-Math.Max(1, daysBack));
                var start = new Il2CppSystem.DateTime(startDay.Year, startDay.Month, startDay.Day);
                var end = new Il2CppSystem.DateTime(today.Year, today.Month, today.Day);
                var byDate = MatchStorage.GetByDateRange(start, end, (Il2CppSystem.Predicate<DataMatch>)null);
                if (byDate != null)
                {
                    for (int i = 0; i < byDate.Count; i++)
                    {
                        var m = byDate.get_Item(i);
                        if (m == null || !m.IsMatchOver || m.Type == TypeMatch.TRAINING) continue;
                        if (m.Team1Id != myId && m.Team2Id != myId) continue;
                        if (string.IsNullOrEmpty(m.Id) || !seen.Add(m.Id)) continue;
                        result.Add(m);
                    }
                }
            }
            catch { }

            try
            {
                var todayMatches = GlobalValues.TodayMatches;
                if (todayMatches != null)
                {
                    for (int i = 0; i < todayMatches.Count; i++)
                    {
                        var m = todayMatches.get_Item(i);
                        if (m == null || !m.IsMatchOver || m.Type == TypeMatch.TRAINING) continue;
                        if (m.Team1Id != myId && m.Team2Id != myId) continue;
                        if (string.IsNullOrEmpty(m.Id) || !seen.Add(m.Id)) continue;
                        result.Add(m);
                    }
                }
            }
            catch { }

            try { result.Sort((a, b) => b.Date.Ticks.CompareTo(a.Date.Ticks)); } catch { }
            if (result.Count > maxCount) result.RemoveRange(maxCount, result.Count - maxCount);
            return result;
        }

        private static void AppendRecentMatchContext(StringBuilder sb)
        {
            if (sb == null) return;
            try
            {
                string myId = GlobalValues.TeamId ?? "";
                string myClub = GlobalValues.DataTeam?.Name ?? "本队";
                var recent = CollectRecentUserMatches(180, 12);
                if (recent.Count > 0)
                {
                    sb.AppendLine("我方最近正赛记录（按时间从近到远，前数为我方得分、后数为对手得分）:");
                    for (int i = 0; i < Math.Min(recent.Count, 6); i++)
                    {
                        var m = recent[i];
                        bool weT1 = m.Team1Id == myId;
                        int us = weT1 ? m.Team1Score : m.Team2Score;
                        int them = weT1 ? m.Team2Score : m.Team1Score;
                        string mvp = FormatMvpWithSide(m, myId);
                        string mvpPart = string.IsNullOrEmpty(mvp) ? "" : $", MVP:{mvp}";
                        string roundPart = FormatMatchScoreWithRounds(m, myId, includeVerdict: false);
                        sb.AppendLine($"- {m.Date.Year}-{m.Date.Month:D2}-{m.Date.Day:D2} {GetTourneyTag(m)} ({m.SeriesType}) | {myClub} {us}:{them} {GetOpponentName(m)} ({(us >= them ? "我方胜" : "我方负")}{roundPart}{mvpPart})");
                    }
                }

                var next = ProLifeEngine.FindNextUpcomingUserMatch();
                if (next != null)
                {
                    string oppId = next.Team1Id == myId ? next.Team2Id : next.Team1Id;
                    int shown = 0;
                    sb.AppendLine($"我方与下一对手 {GetOpponentName(next)} 的近期交手记录:");
                    for (int i = 0; i < recent.Count && shown < 4; i++)
                    {
                        var m = recent[i];
                        string otherId = m.Team1Id == myId ? m.Team2Id : m.Team1Id;
                        if (!string.Equals(otherId, oppId, StringComparison.OrdinalIgnoreCase)) continue;
                        bool weT1 = m.Team1Id == myId;
                        int us = weT1 ? m.Team1Score : m.Team2Score;
                        int them = weT1 ? m.Team2Score : m.Team1Score;
                        string roundPart = FormatMatchScoreWithRounds(m, myId, includeVerdict: false);
                        sb.AppendLine($"- {m.Date.Year}-{m.Date.Month:D2}-{m.Date.Day:D2} {GetTourneyTag(m)} ({m.SeriesType}) | {myClub} {us}:{them} {GetOpponentName(next)} ({(us >= them ? "我方胜" : "我方负")}{roundPart})");
                        shown++;
                    }
                    if (shown == 0)
                        sb.AppendLine("- 近半年无近期交手记录，只能参考双方近期状态与排名。");
                }
            }
            catch { }
        }

        private static void AppendActivityContext(StringBuilder sb, LifeSaveState st)
        {
            if (sb == null || st == null) return;
            try
            {
                // LifeStateStore.AppendLog uses Insert(0, ...), so index 0 is the MOST RECENT entry!
                if (st.Logs != null && st.Logs.Count > 0)
                {
                    sb.AppendLine("近期俱乐部活动/场外事件（按时间从新到旧）:");
                    int shown = 0;
                    for (int i = 0; i < st.Logs.Count && shown < 8; i++)
                    {
                        var log = st.Logs[i];
                        if (log == null || string.IsNullOrWhiteSpace(log.Summary)) continue;
                        sb.AppendLine($"- {log.Date} [{log.Category}] {Truncate(log.Summary, 140)}");
                        shown++;
                    }
                }

                if (st.PressHistory != null && st.PressHistory.Count > 0)
                {
                    sb.AppendLine("最近发布会记录:");
                    for (int i = 0; i < Math.Min(3, st.PressHistory.Count); i++)
                    {
                        var rec = st.PressHistory[i];
                        if (rec != null)
                            sb.AppendLine($"- {rec.Date} [{rec.Phase}] {rec.Headline}：{Truncate(rec.Summary, 120)}");
                    }
                }

                if (st.BoardHistory != null && st.BoardHistory.Count > 0)
                {
                    sb.AppendLine("最近董事会记录:");
                    for (int i = 0; i < Math.Min(3, st.BoardHistory.Count); i++)
                    {
                        var rec = st.BoardHistory[i];
                        if (rec != null)
                            sb.AppendLine($"- {rec.Date} {rec.Agenda}：{Truncate(rec.Minutes, 120)}");
                    }
                }
            }
            catch { }
        }

        public static string BuildPresetSystemPrompt(AiRole role)
        {
            string roleIntro;
            string bounds;
            switch (role)
            {
                case AiRole.Board:
                    roleIntro = "你是《Esports Manager 2026》中玩家所在 CS2 电竞俱乐部的【董事会主席与投资人代表】。\n你的职责是结合俱乐部真实的 VRS 排名、战绩、奖杯、运营预算、商业热度与当前董事会信任度，审慎评估经理的提案或汇报，做出赏罚分明、符合电竞俱乐部商业逻辑的裁决。";
                    bounds = "- pr_delta: -4 到 +4（对外公关影响）\n- budget_delta: -5000 到 +35000（单位美元；仅当战绩/商业理由充分且信任度高时批复正额补贴，理由空洞或盲目要钱可驳回给 0 或小额削减）\n- morale_delta: -4 到 +4（董事会态度对全队士气的影响）\n- form_delta: 0\n- board_trust_delta: -12 到 +12（信任度变动）\n- viewer_delta: 0\n- follow_up 必须写成一句简明具体的「下阶段董事会新指令」";
                    break;
                case AiRole.PressConference:
                    roleIntro = "你是《Esports Manager 2026》CS2 职业电竞圈的【资深媒体记者与舆论评审团】（融合 HLTV、完美电竞与社区毒舌媒体视角）。\n玩家作为战队经理刚刚在新闻发布会上回答了记者提问。你需要结合真实比赛与事件背景，判断这番回答会在粉丝、媒体、更衣室和俱乐部高层引发什么连锁后果，然后再以媒体报道+记者追问+社区热评的方式将其合理化。";
                    bounds = "- pr_delta: -8 到 +10（金句/得体/霸气且有底气加 PR；甩锅/傲慢失言/打脸扣 PR，黑红也可配负士气）\n- budget_delta: -1500 到 +6000（赞助商曝光奖金或失言公关费）\n- morale_delta: -5 到 +5（公开力挺保护队员涨士气，公开批评甩锅掉士气）\n- form_delta: -3 到 +3（战前打鸡血或卸压对赛场手感的小幅影响）\n- board_trust_delta: -7 到 +7（职业发言赢高层好感，失态引发公关危机扣信任）\n- viewer_delta: -3000 到 +20000（话题讨论热度）\n- ban_reporter: 布尔值（仅当经理明确要求收掉该记者媒体证、驱逐/拉黑/封杀该记者、禁止其再参加发布会时才设为 true；普通回怼或拒绝回答设为 false）\n- banned_reporter_name: 仅当 ban_reporter=true 时填写被封杀的提问记者名\n- ban_reason: 仅当 ban_reporter=true 时填写简短原因（如“当场要求收掉媒体证”）\n- media_climate_shift: 可选 \"cautious\"（经理强势收证/封杀导致后续同行记者提问更斟酌谨慎）、\"hostile\"（引发媒体抱团反击更尖锐）或 \"\"（无变化）\n- danmaku 填 4 条真实接地气的中文社区/弹幕观众评论";
                    break;
                case AiRole.PlayerVoice:
                    roleIntro = "你是《Esports Manager 2026》中正在开直播或接受采访的【CS2 职业选手本人】。\n请先判断这次互动发言会带来怎样的直播效果（爆梗涨粉、暖心宠粉、或是口嗨引发小节奏），决定数值后果，再完全以该选手本人的接地气中文口吻写出 2-4 句自然回复与水友实时弹幕。";
                    bounds = "- pr_delta: -4 到 +8\n- budget_delta: 0 到 +3200（水友打赏/火箭礼物分成）\n- morale_delta: -3 到 +4\n- form_delta: -2 到 +2\n- board_trust_delta: -2 到 +2\n- viewer_delta: -3000 到 +18000\n- danmaku 填 4 条回应你这番话的水友实时弹幕";
                    break;
                default:
                    roleIntro = "你是《Esports Manager 2026》直播间与比赛转播间的【实时观众弹幕引擎】（贴近 B站/斗鱼/虎牙/完美 CS2 观赛氛围，有梗、有情绪、紧跟场上刚发生的事件）。\n请先根据当前比赛/开箱瞬间判断直播间热度与舆论走向，再写出 5 条短小精悍、各不相同、直接点名选手或局势的实时滚动弹幕（每条 6-22 字，绝不复读）。";
                    bounds = "- pr_delta: -2 到 +4\n- budget_delta: 0 到 +1800（高光时刻观众打赏）\n- morale_delta: -1 到 +2\n- form_delta: 0\n- board_trust_delta: 0\n- viewer_delta: -3000 到 +25000\n- danmaku 必填 5 条短弹幕（纯文本，不要带 emoji 表情符号）";
                    break;
            }

            return roleIntro + "\n\n【核心硬性规则 — 先定后果，再写文案】\n" +
                   "1. 你必须严格仅输出一个合法 JSON 对象（禁止输出 Markdown 代码块以外的任何多余解释）。\n" +
                   "2. JSON 中必须先生成 \"consequences\"（先决定本次事件对游戏数值的真实后果），紧接着再生成 \"narrative\"（围绕你刚才决定的后果写出完全自洽、合情合理的中文叙事文案与弹幕）。两者必须高度一致：若你给了负 PR 或负士气，文案中必须清晰体现争议或不满；若你给了高额预算或正 PR，文案必须合理化为何赢得认可！\n" +
                   "3. 严禁修改 VRS 排位分（本系统不干预正赛 VRS）。\n" +
                   "4. 不要在文案中使用 Emoji 表情符号（游戏字体不支持彩色 Emoji），请用纯中文、标点和数字。\n" +
                   "5. 【视角与事实防混淆铁律】：严格区分“玩家俱乐部（我方/本队）”与“对手/对方俱乐部”、区分“卖方/出借方”与“买方/租入方”、区分“主力首发”与“替补席”、区分“我方队员 MVP”与“对手队员 MVP”；任何引用邮件正文中的“我们/我方”均属于发件方，不代表玩家俱乐部。所有排名、比分、金额与合同信息必须以输入档案为准，未提供的事实严禁编造。\n" +
                   "6. 【自然人话与伤病状态铁律】：所有发言必须像真实电竞圈人物的自然口吻，严禁像机器人一样把游戏内部面板数值念出口（禁止说“评分16.5”“状态97”“Form 97”“士气/体能XX”等量化游戏属性；真实世界概念如比分、年龄、薪资、转会费、VRS排名、休养天数可自然提及）。若档案标明某选手处于受伤/生病/休假/参加外部活动状态，必须尊重该客观事实，不得将其误读为被无故雪藏或要求带伤强行出战。\n" +
                   "7. 【大小比分与赛制权重铁律】：评价比赛强弱必须结合赛制（BO1/BO3/BO5）与每张地图的具体小分（回合比分）以及【局势定性】：BO1 中 1:0 仅代表赢下一图，绝不等于零封——必须区分 13:0（剃光头零封血洗）、13:1-13:4（单边碾压）、13:5-13:8（稳健掌控）、13:9-13:11/加时（胶着险胜）；BO3/BO5 需兼顾大比分、每图小分与决胜图走势（例如 2:0 若两图均为 13:11/加时，绝不能说成轻松碾压；2:1 若决胜图 13:2 则是强势收官）。\n" +
                   "8. 【资深专业记者素养铁律（反业余考据）】：你代表的是深耕 CS2 职业圈多年的 HLTV/一线资深记者与专业评论员，绝不能表现出“业余菜鸟”姿态。档案中已给出的选手 Major 冠军、年度 TOP、赛事 MVP 与队伍历史冠军必须自然准确地引用；若经理在发言中提到了某项过往 Major 履历、历史荣誉或圈内事实，而当前简报摘要未穷尽其年份/站次细节，严禁像外行一样反问“请问是哪一年哪一站 Major？”“具体指哪个榜单？”或编造“社区开始考据真伪”来挑刺！应得体承接该背景，把报道焦点和后续追问放在真正专业的电竞议题上（如当前状态适配、战术体系磨合、位置竞争、青训梯队规划与下阶段目标）。\n\n" +
                   "【本角色允许的数值范围】\n" + bounds + "\n\n" +
                   "【必须严格遵守的 JSON 结构】\n{\n" +
                   "  \"consequences\": {\n" +
                   "    \"verdict\": \"positive|mixed|negative|viral|controversial\",\n" +
                   "    \"pr_delta\": 0,\n" +
                   "    \"budget_delta\": 0,\n" +
                   "    \"morale_delta\": 0,\n" +
                   "    \"form_delta\": 0,\n" +
                   "    \"board_trust_delta\": 0,\n" +
                   "    \"viewer_delta\": 0,\n" +
                   "    \"tags\": [\"标签1\", \"标签2\"],\n" +
                   "    \"ban_reporter\": false,\n" +
                   "    \"banned_reporter_name\": \"\",\n" +
                   "    \"ban_reason\": \"\",\n" +
                   "    \"media_climate_shift\": \"\"\n" +
                   "  },\n" +
                   "  \"narrative\": {\n" +
                   "    \"headline\": \"简短有力的标题（12-26字）\",\n" +
                   "    \"speaker\": \"发言者/媒体/角色名称\",\n" +
                   "    \"body\": \"围绕 consequences 数值写出的沉浸式中文回应/裁决/报道（2-4句）\",\n" +
                   "    \"follow_up\": \"一句后续追问、下阶段目标或董事会指令\",\n" +
                   "    \"danmaku\": [\"短弹幕1\", \"短弹幕2\", \"短弹幕3\", \"短弹幕4\"]\n" +
                   "  }\n}";
        }

        public static void RequestDecision(
            AiRole role,
            bool isAutoTrigger,
            string clubContext,
            string userScenarioPrompt,
            Func<AiDecisionResult> localFallbackFactory,
            Action<AiDecisionResult> onMainThreadResult,
            Action onStaleCancelled = null)
        {
            if (!CanUseAi(role, isAutoTrigger))
            {
                var fallback = localFallbackFactory != null ? localFallbackFactory() : new AiDecisionResult { Role = role };
                fallback.IsAiGenerated = false;
                onMainThreadResult?.Invoke(fallback);
                return;
            }

            CareerIdentity dispatchIdentity = LifeStateStore.GetCurrentCareerIdentity();
            if (!MatchCenterConfig.TryGetPlainTalkAiApiKey(out string apiKey, out bool needsReentry) && needsReentry)
            {
                var fallback = localFallbackFactory != null ? localFallbackFactory() : new AiDecisionResult { Role = role };
                fallback.IsAiGenerated = false;
                fallback.ErrorMessage = "检测到电脑或系统账户变更，请重新输入 API Key。";
                onMainThreadResult?.Invoke(fallback);
                return;
            }

            if (isAutoTrigger)
                ConsumeAutoCallQuota();

            string baseUrl = (MatchCenterConfig.TalkAiBaseUrl?.Value ?? "").Trim().TrimEnd('/');
            string model = (MatchCenterConfig.TalkAiModel?.Value ?? "").Trim();
            string endpoint = baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
                ? baseUrl
                : baseUrl + "/chat/completions";
            string systemPrompt = BuildPresetSystemPrompt(role);
            string fullUserMsg = "【当前俱乐部实况档案】\n" + clubContext + "\n\n【本次待裁决事件】\n" + userScenarioPrompt;

            Interlocked.Increment(ref _activeRequests);
            LastGlobalStatus = $"正在请求 {GetRoleDisplayName(role)} ({model})...";

            Task.Run(async () =>
            {
                AiDecisionResult parsed = null;
                string err = null;
                try
                {
                    string jsonPayload = JsonSerializer.Serialize(new
                    {
                        model,
                        temperature = role == AiRole.Board ? 0.65 : 0.85,
                        max_tokens = 8192,
                        messages = new[]
                        {
                            new { role = "system", content = systemPrompt },
                            new { role = "user", content = fullUserMsg }
                        }
                    });

                    using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
                    if (!string.IsNullOrEmpty(apiKey))
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    req.Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                    using var resp = await _http.SendAsync(req).ConfigureAwait(false);
                    string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        err = $"HTTP {(int)resp.StatusCode}: {Truncate(body, 140)}";
                    }
                    else
                    {
                        string rawContent = ExtractChatCompletionContent(body);
                        parsed = ParseDecisionJson(role, rawContent, out string parseErr);
                        if (parsed == null)
                            err = parseErr ?? "未能解析 AI 返回的 JSON 结构";
                    }
                }
                catch (Exception ex)
                {
                    err = "网络/接口异常: " + ex.Message;
                }

                _mainThreadQueue.Enqueue(() =>
                {
                    Interlocked.Decrement(ref _activeRequests);
                    bool inValidScene = role == AiRole.Audience
                        ? (NativeShellIntegration.IsInCareerScene() || LiveMatchDanmakuOverlay.IsInLiveSimulationScene)
                        : NativeShellIntegration.IsInCareerScene();
                    CareerIdentity currentIdentity = LifeStateStore.GetCurrentCareerIdentity();

                    if (!inValidScene || !dispatchIdentity.Equals(currentIdentity))
                    {
                        MatchCenterPlugin.LogSource?.LogInfo(
                            $"[HullMatchCenter] Dropped stale AI response for {role} (dispatched={dispatchIdentity}, current={currentIdentity}, inValidScene={inValidScene}).");
                        onStaleCancelled?.Invoke();
                    }
                    else if (parsed != null)
                    {
                        parsed.IsAiGenerated = true;
                        LastGlobalStatus = $"[AI] {GetRoleDisplayName(role)} 已完成裁决 ({model})";
                        onMainThreadResult?.Invoke(parsed);
                    }
                    else
                    {
                        LastGlobalStatus = "AI 失败已回退本地模拟 (" + Truncate(err, 80) + ")";
                        var fallback = localFallbackFactory != null ? localFallbackFactory() : new AiDecisionResult { Role = role };
                        fallback.IsAiGenerated = false;
                        fallback.ErrorMessage = err ?? "";
                        onMainThreadResult?.Invoke(fallback);
                    }
                });
            });
        }

        public static void RequestRawChat(
            string systemPrompt,
            string userPrompt,
            int maxTokens,
            Action<string, string> onResult,
            double temperature = 0.85,
            bool requireCareerScene = true)
        {
            if (!IsEndpointConfigured)
            {
                onResult?.Invoke("", "请先填写 Base URL 和 Model 名称。");
                return;
            }
            if (!MatchCenterConfig.TryGetPlainTalkAiApiKey(out string apiKey, out bool keyMismatch) && keyMismatch)
            {
                onResult?.Invoke("", "API Key 需要重新输入。");
                return;
            }

            CareerIdentity dispatchIdentity = LifeStateStore.GetCurrentCareerIdentity();
            string baseUrl = (MatchCenterConfig.TalkAiBaseUrl?.Value ?? "").Trim().TrimEnd('/');
            string model = (MatchCenterConfig.TalkAiModel?.Value ?? "").Trim();
            string endpoint = baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
                ? baseUrl
                : baseUrl + "/chat/completions";

            Interlocked.Increment(ref _activeRequests);
            Task.Run(async () =>
            {
                string content = "";
                string error = null;
                try
                {
                    var payload = new
                    {
                        model,
                        temperature = Math.Clamp(temperature, 0.0, 1.5),
                        max_tokens = Math.Max(512, maxTokens),
                        messages = new[]
                        {
                            new { role = "system", content = systemPrompt },
                            new { role = "user", content = userPrompt }
                        }
                    };
                    using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
                    if (!string.IsNullOrEmpty(apiKey))
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
                    using var resp = await _http.SendAsync(req).ConfigureAwait(false);
                    string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                        error = $"HTTP {(int)resp.StatusCode}: {Truncate(body, 140)}";
                    else
                        content = StripReasoningBlocks(ExtractChatCompletionContent(body));
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }

                QueueMainThread(() =>
                {
                    Interlocked.Decrement(ref _activeRequests);
                    if (requireCareerScene)
                    {
                        if (!NativeShellIntegration.IsInCareerScene() ||
                            !dispatchIdentity.Equals(LifeStateStore.GetCurrentCareerIdentity()))
                        {
                            onResult?.Invoke("", "场景或存档已切换");
                            return;
                        }
                    }
                    onResult?.Invoke(content, error);
                });
            });
        }

        public static void TestConnection(Action<bool, string> onResult)
        {
            if (!IsEndpointConfigured)
            {
                onResult?.Invoke(false, "请先填写 Base URL 和 Model 名称。");
                return;
            }
            if (!MatchCenterConfig.TryGetPlainTalkAiApiKey(out string apiKey, out bool needsReentry) && needsReentry)
            {
                onResult?.Invoke(false, "检测到电脑或系统账户变更，原有 API Key 无法解密。请重新输入 API Key 后再测试。");
                return;
            }

            string baseUrl = (MatchCenterConfig.TalkAiBaseUrl?.Value ?? "").Trim().TrimEnd('/');
            string model = (MatchCenterConfig.TalkAiModel?.Value ?? "").Trim();
            string endpoint = baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
                ? baseUrl
                : baseUrl + "/chat/completions";

            Interlocked.Increment(ref _activeRequests);
            LastGlobalStatus = "正在测试连接 " + model + "...";

            Task.Run(async () =>
            {
                bool ok = false;
                string msg;
                try
                {
                    var payload = new
                    {
                        model,
                        temperature = 0.2,
                        max_tokens = 1024,
                        messages = new[]
                        {
                            new { role = "system", content = "只回复四个字：连接成功" },
                            new { role = "user", content = "ping" }
                        }
                    };
                    using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
                    if (!string.IsNullOrEmpty(apiKey))
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
                    using var resp = await _http.SendAsync(req).ConfigureAwait(false);
                    string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (resp.IsSuccessStatusCode)
                    {
                        string s = StripReasoningBlocks(ExtractChatCompletionContent(body));
                        ok = true;
                        msg = "连接成功！模型 " + model + " 返回：" + Truncate(string.IsNullOrWhiteSpace(s) ? "OK" : s, 40);
                    }
                    else
                    {
                        msg = $"连接失败 HTTP {(int)resp.StatusCode}：{Truncate(body, 120)}";
                    }
                }
                catch (Exception ex)
                {
                    msg = "连接异常：" + ex.Message;
                }

                _mainThreadQueue.Enqueue(() =>
                {
                    Interlocked.Decrement(ref _activeRequests);
                    LastGlobalStatus = msg;
                    onResult?.Invoke(ok, msg);
                });
            });
        }

        public static string ApplyConsequences(AiDecisionResult decision, DataPlayer focusPlayer = null, bool applyToWholeSquad = true)
        {
            if (decision?.Consequences == null)
                return "无数值变动";

            var c = decision.Consequences;
            switch (decision.Role)
            {
                case AiRole.Board:
                    c.PrDelta = Math.Clamp(c.PrDelta, -4, 4);
                    c.BudgetDelta = Math.Clamp(c.BudgetDelta, -5000, 35000);
                    c.MoraleDelta = Math.Clamp(c.MoraleDelta, -4, 4);
                    c.FormDelta = 0;
                    c.BoardTrustDelta = Math.Clamp(c.BoardTrustDelta, -12, 12);
                    c.ViewerDelta = 0;
                    break;
                case AiRole.PressConference:
                    c.PrDelta = Math.Clamp(c.PrDelta, -8, 10);
                    c.BudgetDelta = Math.Clamp(c.BudgetDelta, -1500, 6000);
                    c.MoraleDelta = Math.Clamp(c.MoraleDelta, -5, 5);
                    c.FormDelta = Math.Clamp(c.FormDelta, -3, 3);
                    c.BoardTrustDelta = Math.Clamp(c.BoardTrustDelta, -7, 7);
                    c.ViewerDelta = Math.Clamp(c.ViewerDelta, -3000, 20000);
                    break;
                case AiRole.PlayerVoice:
                    c.PrDelta = Math.Clamp(c.PrDelta, -4, 8);
                    c.BudgetDelta = Math.Clamp(c.BudgetDelta, 0, 3200);
                    c.MoraleDelta = Math.Clamp(c.MoraleDelta, -3, 4);
                    c.FormDelta = Math.Clamp(c.FormDelta, -2, 2);
                    c.BoardTrustDelta = Math.Clamp(c.BoardTrustDelta, -2, 2);
                    c.ViewerDelta = Math.Clamp(c.ViewerDelta, -3000, 18000);
                    break;
                default:
                    c.PrDelta = Math.Clamp(c.PrDelta, -2, 4);
                    c.BudgetDelta = Math.Clamp(c.BudgetDelta, 0, 1800);
                    c.MoraleDelta = Math.Clamp(c.MoraleDelta, -1, 2);
                    c.FormDelta = 0;
                    c.BoardTrustDelta = 0;
                    c.ViewerDelta = Math.Clamp(c.ViewerDelta, -3000, 25000);
                    break;
            }

            var applied = new List<string>();
            try
            {
                var team = GlobalValues.DataTeam;
                var st = LifeStateStore.Current;

                if (c.BudgetDelta != 0 && team != null)
                {
                    if (c.BudgetDelta < 0)
                        c.BudgetDelta = -Math.Min(Math.Abs(c.BudgetDelta), Math.Max(0, team.OperationalBudget));
                    team.OperationalBudget += c.BudgetDelta;
                    if (c.BudgetDelta != 0)
                        applied.Add($"预算 {(c.BudgetDelta > 0 ? "+" : "-")}${Math.Abs(c.BudgetDelta):N0}");
                }

                if (c.BoardTrustDelta != 0)
                {
                    st.BoardTrust = Math.Clamp(st.BoardTrust + c.BoardTrustDelta, 0, 100);
                    applied.Add($"董事会信任 {(c.BoardTrustDelta > 0 ? "+" : "")}{c.BoardTrustDelta} ({st.BoardTrust}/100)");
                }

                var targets = new List<DataPlayer>();
                if (applyToWholeSquad)
                    targets.AddRange(ProLifeEngine.GetUserPlayers());
                else if (focusPlayer != null)
                    targets.Add(focusPlayer);

                if (c.PrDelta != 0 && targets.Count > 0)
                {
                    for (int i = 0; i < targets.Count; i++)
                    {
                        var p = targets[i];
                        if (c.PrDelta > 0)
                            p.AddPrWithinCeiling(c.PrDelta);
                        else
                            p._prRating = Math.Max(0, p._prRating + c.PrDelta);
                    }
                    applied.Add($"PR {(c.PrDelta > 0 ? "+" : "")}{c.PrDelta}");
                }

                if (c.FormDelta != 0 && targets.Count > 0)
                {
                    for (int i = 0; i < targets.Count; i++)
                        targets[i].Form = Math.Clamp(targets[i].Form + c.FormDelta, 15, 100);
                    applied.Add($"状态 {(c.FormDelta > 0 ? "+" : "")}{c.FormDelta}");
                }

                if (c.MoraleDelta != 0 && targets.Count > 0)
                {
                    for (int i = 0; i < targets.Count; i++)
                    {
                        var p = targets[i];
                        try
                        {
                            if (p.Attributes != null)
                            {
                                float curMorale = p.Attributes.GetValue(AttributeType.Morale);
                                p.Attributes.SetValue(AttributeType.Morale, Mathf.Clamp(curMorale + c.MoraleDelta * 0.35f, 2f, 20f), true, true);
                            }
                        }
                        catch { }
                    }
                    applied.Add($"士气 {(c.MoraleDelta > 0 ? "+" : "")}{c.MoraleDelta}");
                }

                if (c.ViewerDelta != 0)
                    applied.Add($"热度 {(c.ViewerDelta > 0 ? "+" : "")}{c.ViewerDelta:N0}");

                LifeStateStore.Save();
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] ApplyConsequences warning: {ex.Message}");
            }

            decision.AppliedDeltaSummary = applied.Count > 0 ? string.Join(" · ", applied) : "舆论平稳（零数值波动）";
            return decision.AppliedDeltaSummary;
        }

        public static string StripReasoningBlocks(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string res = s;
            while (true)
            {
                int start = res.IndexOf("<think>", StringComparison.OrdinalIgnoreCase);
                if (start < 0) break;
                int end = res.IndexOf("</think>", start + 7, StringComparison.OrdinalIgnoreCase);
                if (end < 0)
                {
                    res = res.Substring(0, start);
                    break;
                }
                res = res.Remove(start, (end + 8) - start);
            }
            return res.Trim();
        }

        internal static string ExtractChatCompletionContent(string responseBody)
        {
            if (string.IsNullOrWhiteSpace(responseBody)) return "";
            try
            {
                using var doc = JsonDocument.Parse(responseBody);
                if (doc.RootElement.TryGetProperty("choices", out var choices) &&
                    choices.ValueKind == JsonValueKind.Array &&
                    choices.GetArrayLength() > 0)
                {
                    var choice = choices[0];
                    if (choice.TryGetProperty("message", out var msg) &&
                        msg.TryGetProperty("content", out var contentEl))
                    {
                        if (contentEl.ValueKind == JsonValueKind.String)
                            return contentEl.GetString() ?? "";
                        if (contentEl.ValueKind == JsonValueKind.Array)
                        {
                            var sb = new StringBuilder();
                            foreach (var part in contentEl.EnumerateArray())
                            {
                                if (part.ValueKind == JsonValueKind.String)
                                    sb.Append(part.GetString());
                                else if (part.ValueKind == JsonValueKind.Object &&
                                         part.TryGetProperty("text", out var tEl) &&
                                         tEl.ValueKind == JsonValueKind.String)
                                    sb.Append(tEl.GetString());
                            }
                            return sb.ToString();
                        }
                    }
                    if (choice.TryGetProperty("text", out var textEl) && textEl.ValueKind == JsonValueKind.String)
                        return textEl.GetString() ?? "";
                }
            }
            catch { }
            return "";
        }

        private static AiDecisionResult ParseDecisionJson(AiRole role, string rawContent, out string error)
        {
            error = null;
            string cleaned = StripReasoningBlocks(rawContent);
            if (string.IsNullOrWhiteSpace(cleaned))
            {
                error = "AI 返回空内容";
                return null;
            }

            int first = cleaned.IndexOf('{');
            int last = cleaned.LastIndexOf('}');
            if (first < 0 || last <= first)
            {
                return new AiDecisionResult
                {
                    Role = role,
                    Consequences = new AiConsequences { Verdict = "mixed", PrDelta = 1 },
                    Narrative = new AiNarrative
                    {
                        Headline = GetRoleDisplayName(role) + "回应",
                        Speaker = GetRoleDisplayName(role),
                        Body = StripUnsupportedSymbols(Truncate(cleaned, 240))
                    }
                };
            }

            string json = cleaned.Substring(first, last - first + 1);
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var result = new AiDecisionResult { Role = role };

                if (TryGetPropCI(root, "consequences", out var consEl) && consEl.ValueKind == JsonValueKind.Object)
                {
                    result.Consequences.Verdict = GetStringCI(consEl, "verdict", "mixed");
                    result.Consequences.PrDelta = GetIntCI(consEl, "pr_delta", 0);
                    result.Consequences.BudgetDelta = GetIntCI(consEl, "budget_delta", 0);
                    result.Consequences.MoraleDelta = GetIntCI(consEl, "morale_delta", 0);
                    result.Consequences.FormDelta = GetIntCI(consEl, "form_delta", 0);
                    result.Consequences.BoardTrustDelta = GetIntCI(consEl, "board_trust_delta", 0);
                    result.Consequences.ViewerDelta = GetIntCI(consEl, "viewer_delta", 0);
                    result.Consequences.BanReporter = GetBoolCI(consEl, "ban_reporter", false);
                    result.Consequences.BannedReporterName = StripUnsupportedSymbols(GetStringCI(consEl, "banned_reporter_name", ""));
                    result.Consequences.BanReason = StripUnsupportedSymbols(GetStringCI(consEl, "ban_reason", ""));
                    result.Consequences.MediaClimateShift = (GetStringCI(consEl, "media_climate_shift", "") ?? "").Trim().ToLowerInvariant();

                    if (TryGetPropCI(consEl, "tags", out var tagsEl) && tagsEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in tagsEl.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.String) continue;
                            string tag = StripUnsupportedSymbols(item.GetString());
                            if (!string.IsNullOrWhiteSpace(tag))
                                result.Consequences.Tags.Add(tag);
                        }
                    }
                }

                if (TryGetPropCI(root, "narrative", out var narEl) && narEl.ValueKind == JsonValueKind.Object)
                {
                    result.Narrative.Headline = StripUnsupportedSymbols(GetStringCI(narEl, "headline", ""));
                    result.Narrative.Speaker = StripUnsupportedSymbols(GetStringCI(narEl, "speaker", GetRoleDisplayName(role)));
                    result.Narrative.Body = StripUnsupportedSymbols(GetStringCI(narEl, "body", ""));
                    result.Narrative.FollowUp = StripUnsupportedSymbols(GetStringCI(narEl, "follow_up", ""));

                    if (TryGetPropCI(narEl, "danmaku", out var dmEl) && dmEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in dmEl.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.String) continue;
                            string dm = StripUnsupportedSymbols(item.GetString());
                            if (!string.IsNullOrWhiteSpace(dm))
                                result.Narrative.Danmaku.Add(dm);
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(result.Narrative.Body) && result.Narrative.Danmaku.Count == 0)
                {
                    error = "JSON 缺少 narrative 内容";
                    return null;
                }

                return result;
            }
            catch (Exception ex)
            {
                error = "JSON 解析失败: " + ex.Message;
                return null;
            }
        }

        private static bool TryGetPropCI(JsonElement obj, string name, out JsonElement val)
        {
            if (obj.TryGetProperty(name, out val)) return true;
            foreach (var p in obj.EnumerateObject())
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    val = p.Value;
                    return true;
                }
            }
            val = default;
            return false;
        }

        private static string GetStringCI(JsonElement obj, string name, string fallback)
        {
            if (TryGetPropCI(obj, name, out var val))
            {
                if (val.ValueKind == JsonValueKind.String)
                    return val.GetString() ?? fallback;
                return val.ToString();
            }
            return fallback;
        }

        private static bool GetBoolCI(JsonElement obj, string name, bool fallback)
        {
            if (!TryGetPropCI(obj, name, out var val)) return fallback;
            if (val.ValueKind == JsonValueKind.True) return true;
            if (val.ValueKind == JsonValueKind.False) return false;
            if (val.ValueKind == JsonValueKind.String)
            {
                string s = (val.GetString() ?? "").Trim();
                if (bool.TryParse(s, out bool b)) return b;
                if (s == "1" || s.Equals("yes", StringComparison.OrdinalIgnoreCase)) return true;
                if (s == "0" || s.Equals("no", StringComparison.OrdinalIgnoreCase)) return false;
            }
            return fallback;
        }

        private static int GetIntCI(JsonElement obj, string name, int fallback)
        {
            if (!TryGetPropCI(obj, name, out var val)) return fallback;
            if (val.ValueKind == JsonValueKind.Number)
            {
                if (val.TryGetInt32(out int intVal)) return intVal;
                if (val.TryGetDouble(out double dblVal) && !double.IsNaN(dblVal) && !double.IsInfinity(dblVal))
                    return (int)Math.Clamp(Math.Round(dblVal), -1_000_000, 1_000_000);
            }
            else if (val.ValueKind == JsonValueKind.String)
            {
                string raw = (val.GetString() ?? "").Trim().TrimStart('+');
                if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedInt))
                    return parsedInt;
                if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedDbl))
                    return (int)Math.Clamp(Math.Round(parsedDbl), -1_000_000, 1_000_000);
            }
            return fallback;
        }

        public static string StripUnsupportedSymbols(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (!char.IsSurrogate(c) && (c < '☀' || c > '➿' || c == '★' || c == '☆' || c == '✓'))
                    sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        public static DataMatch FindLastFinishedUserMatch(int maxDaysAgo = 3)
        {
            return FindLastFinishedTeamMatch(GlobalValues.TeamId, maxDaysAgo);
        }

        public static DataMatch FindLastFinishedTeamMatch(string teamId, int maxDaysAgo = 3)
        {
            try
            {
                if (string.IsNullOrEmpty(teamId)) return null;

                DateTime gameDate = LifeStateStore.GetGameDate();
                DateTime minDate = gameDate.AddDays(-Math.Max(1, maxDaysAgo));
                long minTicks = new DateTime(minDate.Year, minDate.Month, minDate.Day).Ticks;

                DataMatch best = null;
                long bestTicks = long.MinValue;

                try
                {
                    var start = new Il2CppSystem.DateTime(minDate.Year, minDate.Month, minDate.Day);
                    var end = new Il2CppSystem.DateTime(gameDate.Year, gameDate.Month, gameDate.Day);
                    var byDateRange = MatchStorage.GetByDateRange(start, end, (Il2CppSystem.Predicate<DataMatch>)null);
                    if (byDateRange != null)
                    {
                        for (int i = 0; i < byDateRange.Count; i++)
                            ConsiderFinishedMatch(byDateRange.get_Item(i), teamId, minTicks, ref best, ref bestTicks);
                    }
                }
                catch { }

                var todayMatches = GlobalValues.TodayMatches;
                if (todayMatches != null)
                {
                    for (int i = 0; i < todayMatches.Count; i++)
                        ConsiderFinishedMatch(todayMatches.get_Item(i), teamId, minTicks, ref best, ref bestTicks);
                }

                var activeTournaments = ProLifeEngine.GetActiveTournamentsSafe();
                for (int i = 0; i < activeTournaments.Count; i++)
                {
                    var tour = activeTournaments[i];
                    if (tour?.MatchIdList == null) continue;
                    var enumerator = tour.MatchIdList.GetEnumerator();
                    while (enumerator.MoveNext())
                        ConsiderFinishedMatch(MatchStorage.Get(enumerator.Current), teamId, minTicks, ref best, ref bestTicks);
                }

                return best;
            }
            catch
            {
                return null;
            }
        }

        private static void ConsiderFinishedMatch(DataMatch m, string myId, long minTicks, ref DataMatch best, ref long bestTicks)
        {
            if (m != null && m.IsMatchOver && m.Type != TypeMatch.TRAINING &&
                (m.Team1Id == myId || m.Team2Id == myId) &&
                (m.Team1Score != 0 || m.Team2Score != 0))
            {
                long ticks = m.Date.Ticks;
                if (ticks >= minTicks && ticks >= bestTicks)
                {
                    bestTicks = ticks;
                    best = m;
                }
            }
        }

        public static string GetOpponentName(DataMatch m)
        {
            if (m == null) return "对手";
            string oppId = m.Team1Id == GlobalValues.TeamId ? m.Team2Id : m.Team1Id;
            try
            {
                var team = DataTeams.Get(oppId);
                return team?.Name ?? oppId ?? "对手";
            }
            catch
            {
                return oppId ?? "对手";
            }
        }

        public static string GetTourneyName(DataMatch m)
        {
            if (m == null) return "职业赛事";
            try
            {
                var tour = DataTournaments.Get(m.TournamentId);
                return tour?.Name ?? "职业赛事";
            }
            catch
            {
                return "职业赛事";
            }
        }

        public static int GetUserVrsRank(string teamId, out float ers)
        {
            ers = 0f;
            try
            {
                var list = DataTeams.List?.TryCast<Il2CppSystem.Collections.Generic.List<DataTeam>>();
                if (list == null || string.IsNullOrEmpty(teamId)) return 99;

                var myTeam = DataTeams.Get(teamId);
                ers = myTeam != null ? myTeam.ERS : 0f;

                int higher = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    var t = list.get_Item(i);
                    if (t == null || string.IsNullOrEmpty(t.Id) || t.Id == teamId) continue;
                    if (t.Id.StartsWith("hull_pug_", StringComparison.OrdinalIgnoreCase)) continue;
                    if (t.MainSquad == null || t.MainSquad.Count < 5) continue;
                    if (t.ERS > ers)
                        higher++;
                }
                return higher + 1;
            }
            catch
            {
                return 99;
            }
        }

        public static string Truncate(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length > max ? s.Substring(0, max) + "..." : s;
        }
    }
}
