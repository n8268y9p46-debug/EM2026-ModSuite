using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace EM.MatchCenterAndLife
{
    public enum StreamPlatform
    {
        FaceitFpl = 0,
        PerfectWorld = 1,
        FiveEpl = 2
    }

    public sealed class StreamSessionResult
    {
        public string PlatformName;
        public string MapName;
        public int DurationHours;
        public List<string> PlayerNicks = new();
        public List<string> PlayerIds = new();
        public int OurScore;
        public int EnemyScore;
        public bool Won => OurScore > EnemyScore;
        public int PeakViewers;
        public int TotalGiftIncome;
        public int PrDeltaPerPlayer;
        public int FormDelta;
        public bool TriggeredFatigue;
        public string SpecialEventTitle;
        public string SpecialEventDesc;
        public List<(string text, Color color)> DanmakuScript = new();
        public List<string> TickerLines = new();
    }

    public sealed class CaseOpenResult
    {
        public int Count;
        public int Cost;
        public int Blues;
        public int Purples;
        public int Pinks;
        public int Reds;
        public int Golds;
        public string BestItemName;
        public string BestRarityTag;
        public int BonusGiftIncome;
        public int BonusPr;
        public int FormDelta;
        public string Headline;
        public List<(string text, Color color)> BurstDanmaku = new();
    }

    public sealed class ActivityOutcome
    {
        public bool Success;
        public string Title;
        public string Body;
        public int MoneyDelta;
        public int PrDelta;
        public int FormDelta;
    }

    /// <summary>
    /// Core simulation and state engine for off-match CS2 pro-life activities:
    /// ladder streaming with danmaku and fatigue, live case opening, charity/celebrity showmatches,
    /// 1v1 aim duels, pre-match media stances, and club documentaries.
    /// All activities strictly produce zero VRS impact.
    /// </summary>
    internal static class ProLifeEngine
    {
        private static readonly System.Random Rng = new();
        private static readonly string[] StreamMaps = { "Mirage", "Inferno", "Dust2", "Nuke", "Ancient", "Anubis", "Train", "Overpass" };

        private static readonly string[] GoldSkins =
        {
            "★ 蝴蝶刀 | 多普勒 (红宝石)",
            "★ 爪子刀 | 渐变大理石",
            "★ M9 刺刀 | 伽马多普勒 (绿宝石)",
            "★ 骷髅匕首 | 渐变之色",
            "★ 运动手套 | 潘多拉之盒 (崭新出厂)",
            "AWP | 巨龙传说 (纪念品)"
        };

        private static readonly string[] RedSkins =
        {
            "AK-47 | 野荷",
            "M4A1-S | 印花集",
            "AWP | 永恒之枪",
            "AK-47 | 血腥运动",
            "USP-S | 印花集"
        };

        private static readonly string[] PinkSkins =
        {
            "AK-47 | 红线",
            "AWP | 二西莫夫",
            "M4A4 | 皇帝",
            "沙漠之鹰 | 印花集"
        };

        public static DataTeam GetUserTeam()
        {
            try
            {
                if (GlobalValues.DataTeam != null) return GlobalValues.DataTeam;
                if (!string.IsNullOrEmpty(GlobalValues.TeamId)) return DataTeams.Get(GlobalValues.TeamId);
            }
            catch { }
            return null;
        }

        public static List<DataPlayer> GetUserPlayers()
        {
            var res = new List<DataPlayer>();
            var team = GetUserTeam();
            if (team == null) return res;
            try
            {
                var all = team.GetAllPlayers();
                if (all != null)
                {
                    for (int i = 0; i < all.Count; i++)
                    {
                        var p = all.get_Item(i);
                        if (p != null && !p.Retired) res.Add(p);
                    }
                }
            }
            catch { }
            if (res.Count == 0)
            {
                try
                {
                    var mains = team.GetMainSquadPlayers();
                    if (mains != null)
                        for (int i = 0; i < mains.Count; i++)
                            if (mains.get_Item(i) != null) res.Add(mains.get_Item(i));
                }
                catch { }
            }
            return res;
        }

        public static DataSponsor FindSignedCharitySponsor()
        {
            var team = GetUserTeam();
            if (team?.SponsorList == null) return null;
            for (int i = 0; i < team.SponsorList.Count; i++)
            {
                string sid = team.SponsorList.get_Item(i);
                if (!string.IsNullOrEmpty(sid) && sid.StartsWith("custom_charity_", StringComparison.OrdinalIgnoreCase))
                {
                    try { return DataSponsors.Get(sid); } catch { }
                }
            }
            return null;
        }

        internal static List<DataTournament> GetActiveTournamentsSafe()
        {
            var res = new List<DataTournament>();
            try
            {
                var ro = DataTournaments.ActiveTournaments;
                if (ro == null) return res;
                var list = ro.TryCast<Il2CppSystem.Collections.Generic.List<DataTournament>>();
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var t = list.get_Item(i);
                        if (t != null) res.Add(t);
                    }
                    return res;
                }
                var col = ro.TryCast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTournament>>();
                int cnt = col != null ? col.Count : 0;
                for (int i = 0; i < cnt; i++)
                {
                    var t = ro.get_Item(i);
                    if (t != null) res.Add(t);
                }
            }
            catch { }
            return res;
        }

        public static DataMatch FindNextUpcomingUserMatch()
        {
            string myId = null;
            try { myId = GlobalValues.TeamId; } catch { }
            if (string.IsNullOrEmpty(myId)) return null;

            DataMatch best = null;
            try
            {
                var today = GlobalValues.TodayMatches;
                if (today != null)
                {
                    for (int i = 0; i < today.Count; i++)
                    {
                        var m = today.get_Item(i);
                        if (m == null || m.IsMatchOver || m.Type == TypeMatch.TRAINING) continue;
                        if (m.Team1Id == myId || m.Team2Id == myId)
                            return m;
                    }
                }
            }
            catch { }

            try
            {
                var active = GetActiveTournamentsSafe();
                for (int i = 0; i < active.Count; i++)
                {
                    var t = active[i];
                    if (t == null || t.State == TournamentState.Finished || t.MatchIdList == null) continue;
                    foreach (var mid in t.MatchIdList)
                    {
                        var m = MatchStorage.Get(mid);
                        if (m == null || m.IsMatchOver || m.Type == TypeMatch.TRAINING) continue;
                        if (m.Team1Id != myId && m.Team2Id != myId) continue;
                        if (best == null || m.Date.Ticks < best.Date.Ticks)
                            best = m;
                    }
                }
            }
            catch { }
            return best;
        }

        public static List<DataMatch> GetTodayAndActiveMatches()
        {
            var map = new Dictionary<string, DataMatch>(StringComparer.OrdinalIgnoreCase);
            var todayDate = LifeStateStore.GetGameDate();

            try
            {
                var today = GlobalValues.TodayMatches;
                if (today != null)
                {
                    for (int i = 0; i < today.Count; i++)
                    {
                        var m = today.get_Item(i);
                        if (m != null && !string.IsNullOrEmpty(m.Id))
                            map[m.Id] = m;
                    }
                }
            }
            catch { }

            try
            {
                var active = GetActiveTournamentsSafe();
                for (int i = 0; i < active.Count; i++)
                {
                    var t = active[i];
                    if (t == null || t.MatchIdList == null) continue;
                    foreach (var mid in t.MatchIdList)
                    {
                        if (string.IsNullOrEmpty(mid) || map.ContainsKey(mid)) continue;
                        var m = MatchStorage.Get(mid);
                        if (m == null) continue;
                        if (m.Date.Year == todayDate.Year && m.Date.Month == todayDate.Month && m.Date.Day == todayDate.Day)
                            map[m.Id] = m;
                    }
                }
            }
            catch { }

            return map.Values
                .OrderBy(m => m.IsMatchOver ? 1 : 0)
                .ThenBy(m => TierOrder(m.TournamentId))
                .ThenBy(m => m.Date.Ticks)
                .ToList();
        }

        private static int TierOrder(string tourneyId)
        {
            try
            {
                var t = DataTournaments.Get(tourneyId);
                if (t == null) return 9;
                return t.Tier switch
                {
                    TournamentType.Major => 0,
                    TournamentType.T1 => 1,
                    TournamentType.T2 => 2,
                    TournamentType.T3 => 3,
                    _ => 4
                };
            }
            catch { return 9; }
        }

        public static int UpdateAndGetRolling7DayHours(PlayerStreamRecord rec, DateTime today, int addHours)
        {
            if (rec == null) return 0;
            rec.DailyStreamHours ??= new Dictionary<string, int>(StringComparer.Ordinal);

            string todayIso = today.Date.ToString("yyyy-MM-dd");
            if (addHours > 0)
            {
                rec.DailyStreamHours.TryGetValue(todayIso, out int existing);
                rec.DailyStreamHours[todayIso] = existing + addHours;
            }

            var staleKeys = new List<string>();
            int total = 0;
            DateTime minDay = today.Date.AddDays(-6);
            foreach (var kv in rec.DailyStreamHours)
            {
                if (!DateTime.TryParse(kv.Key, out var d) || d.Date < minDay || d.Date > today.Date || kv.Value <= 0)
                    staleKeys.Add(kv.Key);
                else
                    total += kv.Value;
            }
            for (int i = 0; i < staleKeys.Count; i++)
                rec.DailyStreamHours.Remove(staleKeys[i]);

            rec.HoursLast7Days = total;
            return total;
        }

        public static bool HasStreamedToday(string playerId)
        {
            var today = LifeStateStore.GetGameDate();
            var rec = LifeStateStore.GetOrCreatePlayer(playerId);
            return LifeStateStore.DaysSince(rec.LastStreamDate, today) == 0;
        }

        public static StreamSessionResult RunLadderStream(List<DataPlayer> players, StreamPlatform platform, int hours)
        {
            var today = LifeStateStore.GetGameDate();
            var team = GetUserTeam();
            string teamName = team?.Name ?? "战队";

            string platformName = platform switch
            {
                StreamPlatform.PerfectWorld => "完美平台",
                StreamPlatform.FiveEpl => "5EPL",
                _ => "FACEIT FPL"
            };

            string mapName = StreamMaps[Rng.Next(StreamMaps.Length)];
            bool fiveStack = players.Count >= 4;

            // Weighted score simulation based on average player rating & form
            float avgForm = players.Average(p => (float)p.Form);
            float avgPr = players.Average(p => (float)Math.Max(10, p._prRating));
            double winProb = Math.Clamp(0.46 + (avgForm - 70.0) * 0.004 + (fiveStack ? 0.12 : 0.0), 0.25, 0.85);
            bool won = Rng.NextDouble() < winProb;

            int ourScore, enemyScore;
            if (won)
            {
                ourScore = 13;
                enemyScore = Rng.Next(4, 12);
                if (Rng.NextDouble() < 0.14) { ourScore = 16; enemyScore = Rng.Next(12, 15); }
            }
            else
            {
                enemyScore = 13;
                ourScore = Rng.Next(4, 12);
                if (Rng.NextDouble() < 0.14) { enemyScore = 16; ourScore = Rng.Next(12, 15); }
            }

            // Compute viewer count & gift income
            double teamBoost = Math.Max(1.0, (team?.ERS ?? 800) / 850.0);
            double hourMult = hours >= 6 ? 2.15 : (hours >= 4 ? 1.50 : 1.0);
            double groupMult = fiveStack ? 1.85 : (players.Count == 2 ? 1.35 : 1.0);
            int peakViewers = (int)((1800 + avgPr * 210 + Rng.Next(400, 3200)) * teamBoost * groupMult * (0.85 + Rng.NextDouble() * 0.4));
            int baseGift = (int)((320 + peakViewers * 0.14) * hourMult * (0.8 + Rng.NextDouble() * 0.45));

            // Fatigue & consecutive day tracking
            int maxStreakAfter = 1;
            int totalPrBase = hours >= 6 ? 3 : (hours >= 4 ? 2 : 1);
            if (fiveStack) totalPrBase += 1;

            bool triggeredFatigue = false;
            int formDelta = 0;

            foreach (var p in players)
            {
                var rec = LifeStateStore.GetOrCreatePlayer(p.Id);
                int daysSince = LifeStateStore.DaysSince(rec.LastStreamDate, today);
                if (daysSince == 1) rec.ConsecutiveDays++;
                else if (daysSince > 1) rec.ConsecutiveDays = 1;
                else if (daysSince == 0) rec.ConsecutiveDays = Math.Max(1, rec.ConsecutiveDays);

                UpdateAndGetRolling7DayHours(rec, today, hours);
                rec.LastStreamDate = today.ToString("yyyy-MM-dd");
                rec.TotalSessions++;

                if (rec.ConsecutiveDays > maxStreakAfter)
                    maxStreakAfter = rec.ConsecutiveDays;
            }

            if (hours >= 6 || maxStreakAfter >= 3 || players.Any(p => UpdateAndGetRolling7DayHours(LifeStateStore.GetOrCreatePlayer(p.Id), today, 0) >= 14))
            {
                triggeredFatigue = true;
                formDelta = hours >= 6 ? -Rng.Next(4, 8) : -Rng.Next(2, 5);
                if (maxStreakAfter >= 4) formDelta -= 2;
            }
            else if (hours >= 4)
            {
                formDelta = Rng.NextDouble() < 0.5 ? -1 : 0;
            }
            else if (won && Rng.NextDouble() < 0.35)
            {
                formDelta = 1; // Light warm-up win boosts手感 slightly
            }

            // Random spicy live event
            string eventTitle = null;
            string eventDesc = null;
            int extraPr = 0;
            double giftMult = 1.0;
            int moodShift = 0;
            string leadNick = players[0].Nick ?? players[0].Name ?? "选手";

            double evRoll = Rng.NextDouble();
            if (evRoll < 0.24)
            {
                eventTitle = "神级 1v4 残局切片登顶热搜！";
                eventDesc = $"{leadNick} 在 {mapName} 残血完成 1v4 绝境翻盘，B 站/HLTV 切片播放量破百万，打赏直接翻倍！";
                extraPr = 3;
                giftMult = 1.85;
                moodShift = 1;
            }
            else if (evRoll < 0.42)
            {
                eventTitle = "天梯撞车职业车队激烈互喷";
                eventDesc = $"对面撞车顶级职业哥开麦整活，弹幕密度爆炸，节目效果拉满但心态略有波动。";
                extraPr = 2;
                giftMult = 1.35;
                if (!won) { formDelta -= 1; moodShift = -1; }
            }
            else if (evRoll < 0.54 && triggeredFatigue)
            {
                eventTitle = "通宵打到凌晨五点被教练抓包";
                eventDesc = $"弹幕狂刷“明天还有正赛别播了”，过度熬夜导致状态明显下滑。";
                formDelta -= 2;
                moodShift = -1;
            }
            else if (evRoll < 0.66)
            {
                eventTitle = "神秘土豪连刷 20 发超级火箭";
                eventDesc = $"直播间榜一大哥现场点歌要求全员起沙鹰，直接打赏一大笔礼金！";
                extraPr = 1;
                giftMult = 2.10;
            }

            int finalGift = Math.Max(150, (int)Math.Round(baseGift * giftMult));
            int prGain = Math.Clamp(totalPrBase + extraPr, 1, 7);

            // Apply actual game-state mutations (STRICTLY ZERO VRS CHANGES!)
            foreach (var p in players)
            {
                try { p._prRating = Math.Clamp(p._prRating + prGain, 0, 100); } catch { }
                if (formDelta != 0)
                {
                    try { p.Form = Math.Clamp(p.Form + formDelta, 15, 100); } catch { }
                }
                if (moodShift != 0)
                {
                    try { p.MentalStatus?.ShiftStatus(moodShift); } catch { }
                }
                var rec = LifeStateStore.GetOrCreatePlayer(p.Id);
                rec.TotalGiftIncome += finalGift / Math.Max(1, players.Count);
            }

            CreditOrDebitClub(finalGift, FinanceType.ATTEND, $"直播打天梯打赏分成 ({platformName} · {leadNick})");

            var st = LifeStateStore.Current;
            st.TotalStreamRevenue += finalGift;
            LifeStateStore.AppendLog("直播天梯",
                $"{string.Join("/", players.Select(x => x.Nick))} 在 {platformName} 直播 {hours}h（{mapName} {ourScore}:{enemyScore}），PR +{prGain}，礼物 +${finalGift:N0}，状态 {(formDelta >= 0 ? "+" : "")}{formDelta}（无 VRS）");

            var res = new StreamSessionResult
            {
                PlatformName = platformName,
                MapName = mapName,
                DurationHours = hours,
                PlayerNicks = players.Select(p => p.Nick ?? p.Name ?? p.Id).ToList(),
                PlayerIds = players.Select(p => p.Id).ToList(),
                OurScore = ourScore,
                EnemyScore = enemyScore,
                PeakViewers = peakViewers,
                TotalGiftIncome = finalGift,
                PrDeltaPerPlayer = prGain,
                FormDelta = formDelta,
                TriggeredFatigue = triggeredFatigue,
                SpecialEventTitle = eventTitle,
                SpecialEventDesc = eventDesc
            };

            BuildStreamDanmakuAndTicker(res, players, teamName);
            return res;
        }

        private static void BuildStreamDanmakuAndTicker(StreamSessionResult res, List<DataPlayer> players, string teamName)
        {
            string lead = res.PlayerNicks[0];
            bool hasKimi = players.Any(p => (p.Nick ?? "").Equals("Kimi", StringComparison.OrdinalIgnoreCase) ||
                                            (p.Id ?? "").Contains("antonelli", StringComparison.OrdinalIgnoreCase));
            bool hasUpcoming = FindNextUpcomingUserMatch() != null;

            var pool = new List<(string, Color)>
            {
                ($"666666 {lead} 这波拉枪太帅了！", UiTheme.TextPrimary),
                ($"欢迎来到 {teamName} 直播间，今晚冲 {res.PlatformName} 第一！", UiTheme.AccentCyan),
                ($"这波空枪把我看笑了哈哈哈哈", UiTheme.TextPrimary),
                ($"【礼物】榜一大哥 送出 超级火箭 ×1！", UiTheme.Gold),
                ($"{lead} 起大狙！起大狙！", UiTheme.TextPrimary),
                ($"对面路人被打得怀疑人生了", UiTheme.WinGreen),
                ($"主播别逛街了快回防 B 点！！", UiTheme.AccentCrimson),
                ($"这道具配合职业哥就是不一样", UiTheme.TextPrimary),
                ($"【SC】老板大气：打赏 $100 问下下个 Major 目标是什么？", UiTheme.Gold),
                ($"马枪了马枪了，经典直播下饭操作", UiTheme.TextSecondary),
                ($"太离谱了这都能 1v3 翻盘？？", UiTheme.WinGreen),
                ($"快点切刀装杯哈哈哈哈", UiTheme.TextPrimary),
                ($"刚进直播间，今天打的 {res.MapName} 啊", UiTheme.TextSecondary),
                ($"【礼物】热心粉丝 送出 战队徽章灯牌 ×10", UiTheme.Gold),
                ($"职业哥打天梯跟炸鱼一样哈哈哈", UiTheme.AccentCyan),
                ($"这波决策太果断了，学到了！", UiTheme.TextPrimary),
                ($"队友麦太吵了哈哈哈哈队内压力怪上线", UiTheme.TextSecondary),
                ($"{teamName} 冲冲冲！这赛季必拿冠军！", UiTheme.WinGreen)
            };

            if (res.PlayerNicks.Count >= 4)
            {
                pool.Add(($"全队五排整活车队，今晚对面坐大牢了", UiTheme.Gold));
                pool.Add(($"哈哈哈哈五个人全起内格夫冲中路！", UiTheme.AccentCyan));
                pool.Add(($"教练看到你们五排在天梯整活要血压飙升了", UiTheme.AccentCrimson));
            }
            if (hasKimi)
            {
                pool.Add(($"Kimi 怎么不开 F1 跑来打 CS 了哈哈哈", UiTheme.Gold));
                pool.Add(($"梅赛德斯车手这反应速度开狙跟外挂一样！", UiTheme.AccentCyan));
                pool.Add(($"Toto 沃尔夫正在赶往直播间抓人", UiTheme.TextPrimary));
            }
            if (hasUpcoming)
            {
                pool.Add(($"喂！近期还有正式大赛啊别播太晚掉状态！", UiTheme.AccentCrimson));
                pool.Add(($"赛前直播攒攒手感可以，千万别通宵啊", UiTheme.Gold));
            }
            if (res.TriggeredFatigue)
            {
                pool.Add(($"主播黑眼圈都出来了快去睡觉吧！！", UiTheme.AccentCrimson));
                pool.Add(($"连播这么多天手感明显发飘了，明天状态要掉啊", UiTheme.AccentCrimson));
            }
            if (!string.IsNullOrEmpty(res.SpecialEventTitle))
            {
                pool.Add(($"卧槽！！{res.SpecialEventTitle}", UiTheme.Gold));
                pool.Add(($"切片员快上班！这波绝对年度名场面！", UiTheme.WinGreen));
            }

            // Shuffle ~26 bullets for smooth multi-lane animation
            for (int i = 0; i < 26; i++)
                res.DanmakuScript.Add(pool[Rng.Next(pool.Count)]);

            res.TickerLines.Add($"[开播] {string.Join(" / ", res.PlayerNicks)} 登录 {res.PlatformName}，匹配地图 {res.MapName}（零 VRS 变动）");
            res.TickerLines.Add($"[热度] 直播间峰值在线人数达到 {res.PeakViewers:N0} 人！");
            res.TickerLines.Add($"[比分] 激战结束：{res.OurScore} : {res.EnemyScore}（{(res.Won ? "天梯告捷" : "遗憾落败")}）");
            if (!string.IsNullOrEmpty(res.SpecialEventTitle))
                res.TickerLines.Add($"[突发] {res.SpecialEventTitle} — {res.SpecialEventDesc}");
            if (res.TriggeredFatigue)
                res.TickerLines.Add($"[熬夜警告] 直播时长过长或连续开播，状态 Form {res.FormDelta}！");
            res.TickerLines.Add($"[结算] PR +{res.PrDeltaPerPlayer}  ·  粉丝礼物分成 +${res.TotalGiftIncome:N0}  ·  VRS +0");
        }

        public static CaseOpenResult RunCaseOpening(DataPlayer hostPlayer, int count)
        {
            int cost = count >= 50 ? 2000 : 500;
            int blues = 0, purples = 0, pinks = 0, reds = 0, golds = 0;

            for (int i = 0; i < count; i++)
            {
                double r = Rng.NextDouble();
                if (r < 0.008) golds++;         // ~0.8% entertainment rate so 50-pull has real excitement
                else if (r < 0.030) reds++;     // 2.2%
                else if (r < 0.110) pinks++;    // 8%
                else if (r < 0.300) purples++;  // 19%
                else blues++;
            }

            string bestItem;
            string bestTag;
            int bonusGift;
            int bonusPr;
            int formDelta;
            string headline;
            var burst = new List<(string, Color)>();

            if (golds > 0)
            {
                bestItem = GoldSkins[Rng.Next(GoldSkins.Length)];
                bestTag = "★ 罕见特殊物品（金）";
                bonusGift = count >= 50 ? Rng.Next(2600, 5200) : Rng.Next(1200, 2600);
                bonusPr = golds >= 2 ? 4 : 3;
                formDelta = 2;
                headline = $"逆天出金！开出 {bestItem}，弹幕刷爆狗托，观众狂刷火箭！";
                burst.Add(($"卧槽卧槽卧槽！！出金了！！{bestItem}！！", UiTheme.Gold));
                burst.Add(($"狗托！！吸一口欧气！！", UiTheme.Gold));
                burst.Add(($"【礼物】观众狂刷火箭庆祝出金 +${bonusGift:N0}！", UiTheme.WinGreen));
                burst.Add(($"今晚不打比赛了全员看开箱！", UiTheme.AccentCyan));
                burst.Add(($"这波视频切片稳上热门第一！！", UiTheme.Gold));
            }
            else if (reds > 0)
            {
                bestItem = RedSkins[Rng.Next(RedSkins.Length)];
                bestTag = "隐秘级（红）";
                bonusGift = count >= 50 ? Rng.Next(1100, 2000) : Rng.Next(450, 950);
                bonusPr = 2;
                formDelta = 1;
                headline = $"出红回血！开出 {bestItem}，直播间气氛火热！";
                burst.Add(($"红了红了！{bestItem}！！", UiTheme.AccentCrimson));
                burst.Add(($"虽然没出金但这把红的血赚！", UiTheme.Gold));
                burst.Add(($"666666 节目效果拉满！", UiTheme.TextPrimary));
            }
            else if (pinks > 0)
            {
                bestItem = PinkSkins[Rng.Next(PinkSkins.Length)];
                bestTag = "保密级（粉）";
                bonusGift = Rng.Next(250, 600);
                bonusPr = 1;
                formDelta = count >= 50 ? -1 : 0;
                headline = $"最好出了个粉（{bestItem}），弹幕调侃“小亏当赢”。";
                burst.Add(($"就出个粉？继续抽别停啊主播！", UiTheme.TextPrimary));
                burst.Add(($"经典开箱回本梦碎哈哈哈哈", UiTheme.TextSecondary));
            }
            else
            {
                bestItem = "蓝精灵批发大礼包";
                bestTag = "军规级（纯蓝）";
                bonusGift = Rng.Next(180, 420);
                bonusPr = 1;
                formDelta = count >= 50 ? -3 : -1;
                headline = $"史诗级连黑！{count} 连抽颗粒无收，选手红温破防但弹幕笑疯！";
                burst.Add(($"哈哈哈哈哈哈全蓝！！大冤种批发商！！", UiTheme.AccentCyan));
                burst.Add(($"选手血压已经 180 了快别开了哈哈哈", UiTheme.AccentCrimson));
                burst.Add(($"心疼主播送个小礼物安慰一下", UiTheme.Gold));
                burst.Add(($"G 胖连夜发来感谢信！", UiTheme.TextPrimary));
            }

            CreditOrDebitClub(-cost, FinanceType.SHOP, $"直播间开箱整活经费 ({count}连抽)");
            if (bonusGift > 0)
                CreditOrDebitClub(bonusGift, FinanceType.ATTEND, $"直播开箱整活观众打赏 ({hostPlayer?.Nick ?? "战队"})");

            if (hostPlayer != null)
            {
                try { hostPlayer._prRating = Math.Clamp(hostPlayer._prRating + bonusPr, 0, 100); } catch { }
                if (formDelta != 0)
                {
                    try { hostPlayer.Form = Math.Clamp(hostPlayer.Form + formDelta, 15, 100); } catch { }
                }
                if (golds > 0) try { hostPlayer.MentalStatus?.ShiftStatus(1); } catch { }
                else if (formDelta <= -3) try { hostPlayer.MentalStatus?.ShiftStatus(-1); } catch { }

                var rec = LifeStateStore.GetOrCreatePlayer(hostPlayer.Id);
                rec.CasesOpened += count;
                rec.GoldDrops += golds;
            }

            var st = LifeStateStore.Current;
            st.TotalCasesOpened += count;
            st.TotalGoldDrops += golds;
            st.TotalStreamRevenue += bonusGift;
            LifeStateStore.AppendLog("直播开箱",
                $"{hostPlayer?.Nick ?? "战队"} {count}连开箱（花费 ${cost:N0}）：最佳 {bestItem}，PR +{bonusPr}，观众打赏 +${bonusGift:N0}");

            return new CaseOpenResult
            {
                Count = count,
                Cost = cost,
                Blues = blues,
                Purples = purples,
                Pinks = pinks,
                Reds = reds,
                Golds = golds,
                BestItemName = bestItem,
                BestRarityTag = bestTag,
                BonusGiftIncome = bonusGift,
                BonusPr = bonusPr,
                FormDelta = formDelta,
                Headline = headline,
                BurstDanmaku = burst
            };
        }

        public static ActivityOutcome RunCharityShowmatch()
        {
            var today = LifeStateStore.GetGameDate();
            var st = LifeStateStore.Current;
            int since = LifeStateStore.DaysSince(st.LastCharityDate, today);
            if (since < 14)
                return new ActivityOutcome { Success = false, Title = "冷却中", Body = $"公益慈善赛每 14 天可举办一次，还需等待 {14 - since} 天。" };

            var players = GetUserPlayers();
            if (players.Count == 0)
                return new ActivityOutcome { Success = false, Title = "无队员", Body = "当前俱乐部没有可参赛的选手。" };

            var charitySponsor = FindSignedCharitySponsor();
            bool hasSynergy = charitySponsor != null;
            int prGain = hasSynergy ? 6 : 4;
            int formGain = 1;

            foreach (var p in players)
            {
                try { p._prRating = Math.Clamp(p._prRating + prGain, 0, 100); } catch { }
                try { p.Form = Math.Clamp(p.Form + formGain, 15, 100); } catch { }
                try { p.MentalStatus?.ShiftStatus(1); } catch { }
            }

            int raisedForCharity = Rng.Next(25000, 85000);
            st.LastCharityDate = today.ToString("yyyy-MM-dd");

            string sponsorLine = hasSynergy
                ? $"与已签约公益伙伴【{charitySponsor.Name}】强强联动，PR 收益额外 +50%！"
                : "（提示：若已签约任意公益类赞助商，举办慈善赛可获得 +50% PR 联动加成）";
            string body = $"俱乐部成功举办公益慈善表演赛，为公益项目筹款 ${raisedForCharity:N0}！\n{sponsorLine}\n全队 PR +{prGain} · 心态回暖 · 零 VRS 变动。";

            LifeStateStore.AppendLog("公益慈善赛", $"筹款 ${raisedForCharity:N0}，全队 PR +{prGain}" + (hasSynergy ? $"（{charitySponsor.Name} 联动）" : ""));
            TrySendClubEmail("公益慈善表演赛圆满落幕", body);

            return new ActivityOutcome { Success = true, Title = "公益慈善赛圆满成功！", Body = body, MoneyDelta = 0, PrDelta = prGain, FormDelta = formGain };
        }

        public static ActivityOutcome RunCelebrityShowmatch()
        {
            var today = LifeStateStore.GetGameDate();
            var st = LifeStateStore.Current;
            int since = LifeStateStore.DaysSince(st.LastShowmatchDate, today);
            if (since < 10)
                return new ActivityOutcome { Success = false, Title = "冷却中", Body = $"主播/名宿跨界娱乐赛每 10 天可参加一次，还需等待 {10 - since} 天。" };

            var players = GetUserPlayers();
            if (players.Count == 0)
                return new ActivityOutcome { Success = false, Title = "无队员", Body = "当前俱乐部没有可参赛的选手。" };

            string[] themes =
            {
                "全员大狙 + 刀战加赛表演赛",
                "退役传奇名宿混编全明星赛",
                "高人气 CS 主播车队让枪娱乐赛",
                "线下嘉年华趣味盲选地图表演赛"
            };
            string theme = themes[Rng.Next(themes.Length)];
            var team = GetUserTeam();
            int fee = (int)((7500 + (team?.ERS ?? 800) * 6.5) * (0.85 + Rng.NextDouble() * 0.35));
            int prGain = Rng.Next(2, 5);
            int formDelta = -1;

            foreach (var p in players)
            {
                try { p._prRating = Math.Clamp(p._prRating + prGain, 0, 100); } catch { }
                try { p.Form = Math.Clamp(p.Form + formDelta, 15, 100); } catch { }
            }

            CreditOrDebitClub(fee, FinanceType.ATTEND, $"跨界娱乐表演赛出场费 ({theme})");
            st.LastShowmatchDate = today.ToString("yyyy-MM-dd");
            st.TotalShowmatchRevenue += fee;

            string body = $"受邀参加【{theme}】，全场高能整活观众反响热烈！\n出场费 +${fee:N0} · 全队 PR +{prGain} · 轻度体能消耗（Form -1）· 零 VRS 变动。";
            LifeStateStore.AppendLog("娱乐表演赛", $"{theme}，出场费 +${fee:N0}，全队 PR +{prGain}");

            return new ActivityOutcome { Success = true, Title = $"完成：{theme}", Body = body, MoneyDelta = fee, PrDelta = prGain, FormDelta = formDelta };
        }

        public static ActivityOutcome RunOneVOneDuel(DataPlayer player)
        {
            if (player == null)
                return new ActivityOutcome { Success = false, Title = "未选选手", Body = "请先选择一名出战 1v1 擂台的选手。" };

            var today = LifeStateStore.GetGameDate();
            var st = LifeStateStore.Current;
            int since = LifeStateStore.DaysSince(st.LastOneVOneDate, today);
            if (since < 5)
                return new ActivityOutcome { Success = false, Title = "冷却中", Body = $"1v1 Aim 擂台赛每 5 天可打一次，还需等待 {5 - since} 天。" };

            string[] rivals = { "donk", "ZywOo", "m0NESY", "NiKo", "s1mple", "ropz", "sh1ro", "Twistzz", "b1t", "XANTARES" };
            string rival = rivals[Rng.Next(rivals.Length)];

            double winChance = Math.Clamp(0.45 + (player.Form - 75.0) * 0.006 + (player._rating - 3.5) * 0.08, 0.25, 0.80);
            int ourMaps = 0, rivalMaps = 0;
            var mapLogs = new List<string>();
            for (int m = 1; m <= 3 && ourMaps < 2 && rivalMaps < 2; m++)
            {
                bool w = Rng.NextDouble() < winChance;
                int s1 = w ? 16 : Rng.Next(7, 15);
                int s2 = w ? Rng.Next(7, 15) : 16;
                if (w) ourMaps++; else rivalMaps++;
                mapLogs.Add($"图{m} aim_redline {s1}:{s2}");
            }

            bool won = ourMaps > rivalMaps;
            int formDelta = won ? Rng.Next(2, 5) : -1;
            int prGain = won ? 3 : 1;
            int prize = won ? Rng.Next(2000, 4800) : Rng.Next(400, 900);

            try { player._prRating = Math.Clamp(player._prRating + prGain, 0, 100); } catch { }
            try { player.Form = Math.Clamp(player.Form + formDelta, 15, 100); } catch { }
            if (won) try { player.MentalStatus?.ShiftStatus(1); } catch { }

            CreditOrDebitClub(prize, FinanceType.ATTEND, $"1v1 Aim 擂台赛奖金 ({player.Nick} vs {rival})");
            st.LastOneVOneDate = today.ToString("yyyy-MM-dd");

            string body = $"{player.Nick} vs {rival}（BO3）：大比分 {ourMaps}:{rivalMaps}（{string.Join(" / ", mapLogs)}）\n" +
                          (won ? $"强势守擂夺冠！个人手感大热 Form +{formDelta}，PR +{prGain}，粉丝打赏 +${prize:N0}（零 VRS）。"
                               : $"惜败对手但节目效果拉满！PR +{prGain}，出场费 +${prize:N0}，Form {formDelta}（零 VRS）。");

            LifeStateStore.AppendLog("1v1 擂台", $"{player.Nick} {ourMaps}:{rivalMaps} {rival}，Form {(formDelta >= 0 ? "+" : "")}{formDelta}，+${prize:N0}");
            return new ActivityOutcome { Success = true, Title = won ? $"1v1 夺冠！({ourMaps}:{rivalMaps})" : $"1v1 惜败 ({ourMaps}:{rivalMaps})", Body = body, MoneyDelta = prize, PrDelta = prGain, FormDelta = formDelta };
        }

        public static void DeclarePreMatchStance(string matchId, string opponentName, string tourneyName, PreMatchStanceKind kind)
        {
            var st = LifeStateStore.Current;
            st.PendingStance = new PendingStanceRecord
            {
                MatchId = matchId,
                OpponentName = opponentName,
                TournamentName = tourneyName,
                Kind = kind,
                DeclaredDate = LifeStateStore.GetGameDate().ToString("yyyy-MM-dd")
            };
            string kindZh = kind switch
            {
                PreMatchStanceKind.TrashTalk => "赛前放狠话",
                PreMatchStanceKind.Humble => "谦虚攒人品",
                PreMatchStanceKind.Meme => "发整活梗图",
                _ => "无"
            };
            LifeStateStore.AppendLog("赛前表态", $"对阵 {opponentName}（{tourneyName}）前发布：{kindZh}");
        }

        public static void TrySettlePreMatchStance(DataMatch match)
        {
            if (match == null || !MatchCenterConfig.EnablePreMatchStance.Value) return;
            var st = LifeStateStore.Current;
            var pending = st.PendingStance;
            if (pending == null || string.IsNullOrEmpty(pending.MatchId)) return;
            if (!string.Equals(pending.MatchId, match.Id, StringComparison.OrdinalIgnoreCase)) return;

            string myId = null;
            try { myId = GlobalValues.TeamId; } catch { }
            if (string.IsNullOrEmpty(myId)) return;

            bool isT1 = string.Equals(match.Team1Id, myId, StringComparison.OrdinalIgnoreCase);
            bool isT2 = string.Equals(match.Team2Id, myId, StringComparison.OrdinalIgnoreCase);
            if (!isT1 && !isT2) return;

            bool won = isT1 ? match.Team1Score > match.Team2Score : match.Team2Score > match.Team1Score;
            var players = GetUserPlayers();
            int prDelta = 0, formDelta = 0, moodShift = 0;
            string subject, body;

            switch (pending.Kind)
            {
                case PreMatchStanceKind.TrashTalk:
                    if (won)
                    {
                        prDelta = 5; formDelta = 3; moodShift = 1;
                        subject = $"【热议】赛前狠话兑现！俱乐部强势击败 {pending.OpponentName}";
                        body = $"赛前放出的狠话全部兑现，社区弹幕疯狂刷屏“说到做到，真硬气！”\n全队 PR +{prDelta} · 状态 Form +{formDelta} · 士气高涨！";
                    }
                    else
                    {
                        prDelta = 2; formDelta = -3; moodShift = -1;
                        subject = $"【回旋镖】赛前狠话惨遭 {pending.OpponentName} 打脸！";
                        body = $"赛前放狠话却输掉对决，HLTV 论坛与贴吧全网疯传回旋镖剪辑，虽然黑红热度涨了 PR +{prDelta}，但全队心态与状态下滑（Form {formDelta}）。";
                    }
                    break;

                case PreMatchStanceKind.Humble:
                    if (won)
                    {
                        prDelta = 2; formDelta = 1; moodShift = 0;
                        subject = $"【口碑好评】谦逊赢球，击败 {pending.OpponentName} 赢得尊重";
                        body = $"赛前低调攒人品、赛场凭实力说话，粉丝赞誉有加。\n全队 PR +{prDelta} · 状态 Form +{formDelta}。";
                    }
                    else
                    {
                        prDelta = 1; formDelta = 1; moodShift = 0;
                        subject = $"【理性复盘】虽不敌 {pending.OpponentName}，赛前低调表态稳住舆论";
                        body = $"赛前姿态放低避免了舆论反噬，队内氛围保持稳定，减轻了失利带来的状态下滑（补偿 Form +{formDelta}，PR +{prDelta}）。";
                    }
                    break;

                default: // Meme
                    prDelta = won ? 3 : 2;
                    formDelta = won ? 1 : 0;
                    subject = won
                        ? $"【整活大捷】赛前梗图火出圈，顺手拿下 {pending.OpponentName}！"
                        : $"【欢乐喜剧人】虽负于 {pending.OpponentName}，赛前梗图依然霸榜评论区";
                    body = $"俱乐部官号发布的赛前整活梗图收获大量转发，轻松圈粉。\n全队 PR +{prDelta}" + (formDelta > 0 ? $" · Form +{formDelta}" : "") + "。";
                    break;
            }

            foreach (var p in players)
            {
                if (prDelta != 0) try { p._prRating = Math.Clamp(p._prRating + prDelta, 0, 100); } catch { }
                if (formDelta != 0) try { p.Form = Math.Clamp(p.Form + formDelta, 15, 100); } catch { }
                if (moodShift != 0) try { p.MentalStatus?.ShiftStatus(moodShift); } catch { }
            }

            st.PendingStance = null;
            LifeStateStore.AppendLog("舆论结算", $"{subject}（PR +{prDelta}, Form {(formDelta >= 0 ? "+" : "")}{formDelta}）");
            TrySendClubEmail(subject, body);
        }

        public static (int wins, int losses, string summary) SummarizeRecentOfficialForm()
        {
            string myId = null;
            try { myId = GlobalValues.TeamId; } catch { }
            if (string.IsNullOrEmpty(myId)) return (0, 0, "暂无近期战绩");

            var recent = new List<DataMatch>();
            try
            {
                var active = GetActiveTournamentsSafe();
                for (int i = 0; i < active.Count; i++)
                {
                    var t = active[i];
                    if (t?.MatchIdList == null) continue;
                    foreach (var mid in t.MatchIdList)
                    {
                        var m = MatchStorage.Get(mid);
                        if (m == null || !m.IsMatchOver) continue;
                        if (m.Team1Id == myId || m.Team2Id == myId)
                            recent.Add(m);
                    }
                }
            }
            catch { }

            var last5 = recent.OrderByDescending(m => m.Date.Ticks).Take(5).ToList();
            if (last5.Count == 0) return (0, 0, "近期暂无已完赛正式比赛");

            int wins = 0, losses = 0;
            var glyphs = new StringBuilder();
            foreach (var m in last5)
            {
                bool w = m.Team1Id == myId ? m.Team1Score > m.Team2Score : m.Team2Score > m.Team1Score;
                if (w) { wins++; glyphs.Append("胜 "); }
                else { losses++; glyphs.Append("负 "); }
            }
            return (wins, losses, $"近 {last5.Count} 场正式赛：{wins} 胜 {losses} 负（{glyphs.ToString().Trim()}）");
        }

        public static ActivityOutcome PublishClubDocumentary(bool isVoiceComms)
        {
            var today = LifeStateStore.GetGameDate();
            var st = LifeStateStore.Current;
            int since = LifeStateStore.DaysSince(st.LastDocumentaryDate, today);
            if (since < 14)
                return new ActivityOutcome { Success = false, Title = "制作排期中", Body = $"战队纪录片 / 队内语音每 14 天可发布一期，还需等待 {14 - since} 天。" };

            var players = GetUserPlayers();
            if (players.Count == 0)
                return new ActivityOutcome { Success = false, Title = "无队员", Body = "当前俱乐部没有选手。" };

            int cost = isVoiceComms ? 1800 : 3500;
            var (wins, losses, formSummary) = SummarizeRecentOfficialForm();
            string kindName = isVoiceComms ? "《队内语音麦克风 Voice Comms》" : "《俱乐部赛事纪录片》";

            int views, adRevenue, prGain;
            string topComment;
            if (wins >= 4)
            {
                views = Rng.Next(650000, 1850000);
                adRevenue = isVoiceComms ? Rng.Next(3200, 6200) : Rng.Next(6000, 12500);
                prGain = isVoiceComms ? 4 : 6;
                topComment = "热评第一：“这就是冠军之师的队内沟通！听得鸡皮疙瘩起来了！”";
            }
            else if (wins >= losses && wins > 0)
            {
                views = Rng.Next(240000, 620000);
                adRevenue = isVoiceComms ? Rng.Next(1800, 3500) : Rng.Next(3200, 6500);
                prGain = isVoiceComms ? 2 : 3;
                topComment = "热评第一：“剪辑很用心，希望下一站赛事能走得更远！”";
            }
            else
            {
                views = Rng.Next(400000, 1100000); // Comedy disaster goes viral!
                adRevenue = isVoiceComms ? Rng.Next(2200, 4200) : Rng.Next(3800, 7200);
                prGain = 2;
                topComment = "热评第一：“战绩这么惨还敢发纪录片哈哈哈哈，已经当喜剧片看了三遍！”";
            }

            CreditOrDebitClub(-cost, FinanceType.SHOP, $"{kindName}制作经费");
            CreditOrDebitClub(adRevenue, FinanceType.ATTEND, $"{kindName}流量与广告分成");

            foreach (var p in players)
                try { p._prRating = Math.Clamp(p._prRating + prGain, 0, 100); } catch { }

            st.LastDocumentaryDate = today.ToString("yyyy-MM-dd");
            st.TotalStreamRevenue += (adRevenue - cost);

            int net = adRevenue - cost;
            string body = $"成功发布 {kindName}！\n依据 {formSummary}：\n播放量：{views:N0} 次 · 制作费 -${cost:N0} · 流量分成 +${adRevenue:N0}（净收益 {(net >= 0 ? "+" : "")}${net:N0}）\n全队 PR +{prGain} · 零 VRS 变动。\n{topComment}";

            LifeStateStore.AppendLog("内容发布", $"{kindName} 播放 {views:N0}，净收益 {(net >= 0 ? "+" : "")}${net:N0}，PR +{prGain}");
            TrySendClubEmail($"内容发布反响：{kindName}", body);

            return new ActivityOutcome { Success = true, Title = $"{kindName} 发布成功！", Body = body, MoneyDelta = net, PrDelta = prGain, FormDelta = 0 };
        }

        private static void CreditOrDebitClub(int amount, FinanceType type, string description)
        {
            if (amount == 0) return;
            try
            {
                if (FinancesEventEngine.Instance != null)
                {
                    FinancesEventEngine.Instance.FinanceOperation(amount, type, description, null);
                    return;
                }
            }
            catch { }

            // Fallback direct budget adjustment if FinancesEventEngine.Instance is unavailable.
            try
            {
                var team = GetUserTeam();
                if (team != null)
                    team.OperationalBudget += amount;
            }
            catch { }
        }

        private static void TrySendClubEmail(string subject, string body)
        {
            try
            {
                var team = GetUserTeam();
                if (team == null) return;
                var author = EmailAuthorFactory.Create(team);
                var mail = new DataEmail(author, true, null);
                mail = DataEmailBuilder.WithSubject(mail, subject);
                mail = DataEmailBuilder.WithBodyBeforeContent(mail, body);
                mail = DataEmailBuilder.WithActiveState(mail, false);
                DataEmails.Add(mail);
            }
            catch { }
        }
    }
}
