using System;
using System.Collections.Generic;
using UnityEngine;

namespace EM.MatchCenterAndLife
{
    internal sealed class TalkChatLine
    {
        public string Speaker;
        public string Text;
        public bool IsPlayer;
        public bool IsSystem;
        public bool IsAiGenerated;
        public string DeltaBadges;
    }

    internal sealed class TalkSessionResult
    {
        public string HostNick;
        public string Topic;
        public int Viewers;
        public int GiftRevenue;
        public int PrGain;
        public string ViralSummary;
        public List<TalkChatLine> Transcript = new();
        public List<(string Text, Color Color)> Danmaku = new();
    }

    /// <summary>
    /// Live Talk Show engine supporting:
    /// 1. Built-in zero-config automatic multi-turn interactive talk show simulation with viewer metrics.
    /// 2. Unified Consequence-First AI Player Voice free-chat via AiEcosystemEngine (decides PR/gift/
    ///    morale/viewer consequences first, then generates in-character reply and live audience danmaku).
    /// </summary>
    internal static class LiveTalkShowModule
    {
        public static readonly string[] Topics =
        {
            "复盘近期比赛 & 队内语音趣事",
            "水友弹幕 Q&A 自由提问",
            "锐评 CS2 新版本 & 地图池改动",
            "聊聊转会期瓜与圈内老友",
            "深夜谈心 & 备战心态",
            "点评 Major 与顶级对手状态"
        };

        private static readonly System.Random _rng = new();
        private static readonly List<TalkChatLine> _history = new();
        private static long _activeRequestToken;

        public static bool IsAiBusy { get; private set; }
        public static string LastAiStatus { get; private set; } = "";
        public static int LiveViewers { get; private set; } = 9800;
        public static int SessionGifts { get; private set; }
        public static int SessionHype { get; private set; } = 55;
        public static IReadOnlyList<TalkChatLine> Transcript => _history;

        public static bool IsAiConfigured => AiEcosystemEngine.IsEndpointConfigured;

        public static void ClearTranscript()
        {
            _history.Clear();
            LastAiStatus = "";
        }

        public static void ResetSessionState()
        {
            _activeRequestToken++;
            _history.Clear();
            IsAiBusy = false;
            LastAiStatus = "";
            LiveViewers = 9800;
            SessionGifts = 0;
            SessionHype = 55;
        }

        public static TalkSessionResult RunAutoTalkShow(DataPlayer host, int topicIndex)
        {
            var team = GlobalValues.DataTeam;
            string nick = host?.Nick ?? "队长";
            string club = team?.Name ?? "战队";
            string topic = Topics[Math.Clamp(topicIndex, 0, Topics.Length - 1)];

            int prGain = _rng.Next(4, 11);
            int viewers = 9500 + (host?._prRating ?? 30) * 180 + _rng.Next(1800, 9500);
            int gifts = _rng.Next(650, 2600) + (host?._prRating ?? 20) * 15;

            var lines = new List<TalkChatLine>();
            var danmaku = new List<(string, Color)>();

            lines.Add(new TalkChatLine
            {
                Speaker = "系统",
                Text = $"直播间已开播 · 主播：{nick}（{club}）· 话题：【{topic}】",
                IsSystem = true
            });

            switch (Math.Clamp(topicIndex, 0, Topics.Length - 1))
            {
                case 0:
                    lines.Add(new TalkChatLine { Speaker = "水友·老油条", Text = "昨天那把残局语音里是谁在喊别急别急，最后自己先拉出去了哈哈？" });
                    lines.Add(new TalkChatLine { Speaker = nick, Text = "别问，问就是战术性帮队友拉枪线！其实当时队麦都笑炸了，教练暂停差点把耳机摔了。", IsPlayer = true });
                    lines.Add(new TalkChatLine { Speaker = "水友·战术板", Text = "感觉你们最近中期转点果断多了，是新练的套路吗？" });
                    lines.Add(new TalkChatLine { Speaker = nick, Text = "确实复盘改了挺多默认站位，细节就不剧透了，省得对手切片拿去研究哈哈。", IsPlayer = true });
                    danmaku.Add(("哈哈哈教练血压拉满了", UiTheme.Gold));
                    danmaku.Add(("战术性送头说是", Color.white));
                    danmaku.Add(("加油加油，下场稳拿！", UiTheme.WinGreen));
                    break;

                case 1:
                    lines.Add(new TalkChatLine { Speaker = "水友·准星党", Text = "哥，你现在灵敏度和分辨率是多少？我想抄个作业打到 25000 分！" });
                    lines.Add(new TalkChatLine { Speaker = nick, Text = "1280x960 拉伸，400 DPI 搭 2.0，不过真别迷信参数，每天先打 500 个 Bot 比换十次准星管用。", IsPlayer = true });
                    lines.Add(new TalkChatLine { Speaker = "水友·夜宵侠", Text = "训练完你们一般几点睡？" });
                    lines.Add(new TalkChatLine { Speaker = nick, Text = "打完训练赛一般复盘到十点，今天偷摸开会儿杂谈陪大家聊两句就去睡觉。", IsPlayer = true });
                    danmaku.Add(("已抄作业，明天进军 Major", UiTheme.AccentCyan));
                    danmaku.Add(("主播别熬夜，状态要紧！", UiTheme.WinGreen));
                    danmaku.Add(("这回答太实在了 666", Color.white));
                    break;

                case 2:
                    lines.Add(new TalkChatLine { Speaker = "水友·古堡遗老", Text = "哥你觉得现在图池里最该换掉哪张图？想不想 Cache 和 Train 回来？" });
                    lines.Add(new TalkChatLine { Speaker = nick, Text = "说实话我个人超爱 Train 和 Cache，如果下赛季 V 社真轮换回来，我们队肯定第一个通宵练道具。", IsPlayer = true });
                    lines.Add(new TalkChatLine { Speaker = "水友·经济学家", Text = "MR12 经济容错太低了，手枪局一输直接 0-3 起步。" });
                    lines.Add(new TalkChatLine { Speaker = nick, Text = "确实，现在手枪局和强起局比重太大了，所以我们最近每天前两小时全在练手枪和刚枪配合。", IsPlayer = true });
                    danmaku.Add(("V社快把古堡和死城之谜吐出来！", UiTheme.Gold));
                    danmaku.Add(("MR12 输手枪局真的难受", Color.white));
                    danmaku.Add(("懂球哥上线！", UiTheme.AccentCyan));
                    break;

                case 3:
                    lines.Add(new TalkChatLine { Speaker = "水友·吃瓜群众", Text = "听说隔壁豪门休赛期要大换血，哥你圈内有没有一手小道消息？" });
                    lines.Add(new TalkChatLine { Speaker = nick, Text = "哈哈这可不能乱说，合同没官宣前啥都有可能反转，不过听说确实有几个大牌在谈买断。", IsPlayer = true });
                    lines.Add(new TalkChatLine { Speaker = "水友·舰长", Text = $"那咱们 {club} 阵容稳不稳？别突然散伙啊！" });
                    lines.Add(new TalkChatLine { Speaker = nick, Text = "放心，大家现在磨合得很好，目标就是一起捧杯！", IsPlayer = true });
                    danmaku.Add(("懂了，大的要来了！", UiTheme.Gold));
                    danmaku.Add(("别卖关子了快爆料！", UiTheme.LossRed));
                    danmaku.Add(($"{club} 冲冲冲！", UiTheme.WinGreen));
                    break;

                case 4:
                    lines.Add(new TalkChatLine { Speaker = "水友·老粉", Text = "赛程这么密，连轴转打比赛顶得住吗？" });
                    lines.Add(new TalkChatLine { Speaker = nick, Text = "确实挺累的，有时刚打完线上赛第二天就要飞线下，但一想到台下还有支持我们的观众就觉得值。", IsPlayer = true });
                    lines.Add(new TalkChatLine { Speaker = "水友·守护者", Text = "输赢我们都看！注意身体和心态！" });
                    lines.Add(new TalkChatLine { Speaker = nick, Text = "谢了兄弟们，刷完这波火箭我明天训练赛肯定加倍卖力。", IsPlayer = true });
                    danmaku.Add(("泪目了，永远支持！", UiTheme.WinGreen));
                    danmaku.Add(("老板大气！超级火箭送上！", UiTheme.Gold));
                    danmaku.Add(("心态稳住一定能出成绩", Color.white));
                    break;

                default:
                    lines.Add(new TalkChatLine { Speaker = "水友·Major预测", Text = "马上又要大赛了，现在哪支队伍给你们压力最大？" });
                    lines.Add(new TalkChatLine { Speaker = nick, Text = "前五的队每个都不好打，但 BO3 真拼起来谁状态好谁赢，我们不会怂任何人。", IsPlayer = true });
                    lines.Add(new TalkChatLine { Speaker = "水友·毒奶", Text = "这波自信发言我先录屏了！" });
                    lines.Add(new TalkChatLine { Speaker = nick, Text = "随便录，赢了记得给我剪帅气集锦！", IsPlayer = true });
                    danmaku.Add(("霸气！！这才是职业哥！", UiTheme.Gold));
                    danmaku.Add(("已录屏，赢了封神输了开会哈哈", Color.white));
                    danmaku.Add(("期待大赛正面对决！", UiTheme.AccentCyan));
                    break;
            }

            double evRoll = _rng.NextDouble();
            string viral;
            if (evRoll < 0.35)
            {
                prGain += 5;
                gifts += 900;
                SessionHype = Math.Clamp(SessionHype + 22, 20, 100);
                viral = "[爆火切片] 金句出圈登上热搜！额外 PR +5、礼物 +$900";
                danmaku.Add(("哈哈哈这段肯定上今晚电竞热搜！", UiTheme.Gold));
            }
            else if (evRoll < 0.85)
            {
                SessionHype = Math.Clamp(SessionHype + 10, 20, 100);
                viral = "[氛围融洽] 粉丝黏性显著提升（零 VRS 变动）";
            }
            else
            {
                prGain = Math.Max(2, prGain - 2);
                SessionHype = Math.Clamp(SessionHype - 6, 20, 100);
                viral = "[小风波] 发言被断章取义引发小争议，好在及时圆回来了";
                danmaku.Add(("别带节奏了，听完整段话好吧", UiTheme.LossRed));
            }

            LiveViewers = viewers;
            SessionGifts += gifts;

            lines.Add(new TalkChatLine
            {
                Speaker = "结算",
                Text = $"{viral} · 峰值观众 {viewers:N0} · 礼物 +${gifts:N0} · PR +{prGain}",
                IsSystem = true
            });

            _history.Clear();
            _history.AddRange(lines);

            try
            {
                if (team != null) team.OperationalBudget += gifts;
                host?.AddPrWithinCeiling(prGain);
                LifeStateStore.Current.TotalStreamRevenue += gifts;
                LifeStateStore.AppendLog("直播杂谈", $"{nick} 杂谈【{topic}】· 观众 {viewers:N0} · 礼物 +${gifts:N0} · PR +{prGain}");
            }
            catch { }

            return new TalkSessionResult
            {
                HostNick = nick,
                Topic = topic,
                Viewers = viewers,
                GiftRevenue = gifts,
                PrGain = prGain,
                ViralSummary = viral,
                Transcript = lines,
                Danmaku = danmaku
            };
        }

        /// <summary>
        /// Sends a manual free-chat prompt through the unified Consequence-First AiEcosystemEngine
        /// (Role = PlayerVoice). First decides PR/gift/morale/viewer consequences, then generates
        /// the player's reply and reacting audience danmaku.
        /// </summary>
        public static bool SendFreeChat(DataPlayer host, string userMessage, Action<List<(string Text, Color Color)>> onCompleted)
        {
            if (IsAiBusy || string.IsNullOrWhiteSpace(userMessage)) return false;

            string nick = host?.Nick ?? "队长";
            string club = GlobalValues.DataTeam?.Name ?? "战队";
            string cleanPrompt = userMessage.Trim();

            _history.Add(new TalkChatLine { Speaker = "你 / 水友弹幕", Text = cleanPrompt });

            bool canAi = AiEcosystemEngine.CanUseAi(AiRole.PlayerVoice, isAutoTrigger: false);
            long reqToken = ++_activeRequestToken;
            IsAiBusy = canAi;
            LastAiStatus = canAi
                ? $"正在调用 AI 选手({nick}) 先判断后果再生成直播间回复..."
                : "本地模拟模式：已触发后果评估与直播间互动回复（可在「AI 生态接入」配置 API 解锁无限自由对话）";

            string ctx = AiEcosystemEngine.BuildLiveClubContextSnapshot(host);
            string customPersona = (MatchCenterConfig.TalkAiSystemPrompt?.Value ?? "").Trim();
            string hostFact = host != null ? AiEcosystemEngine.FormatPlayerFactLine(host) : nick;
            string scenario =
                $"场景：我方俱乐部 {club} 的职业选手 {nick} 正在直播间和观众杂谈互动。\n" +
                $"【主播本人真实身份】：{hostFact}\n" +
                "【视角说明】：你是正在直播的选手本人，下方提问来自直播间观众/水友弹幕（不是俱乐部经理）；回答必须符合你的真实主力/替补身份、近期战绩与俱乐部事件，不要颠倒买卖方或编造战绩。\n" +
                (!string.IsNullOrEmpty(customPersona) ? $"选手补充风格：{customPersona}\n" : "") +
                $"水友刚刚发来弹幕/提问：「{cleanPrompt}」\n" +
                $"请你作为 {nick} 先判断这番回应会触发什么直播后果（PR、观众礼物打赏、心情士气、人气热度），然后写出自然接地气的回复和 4 条实时水友弹幕！";

            AiEcosystemEngine.RequestDecision(
                AiRole.PlayerVoice,
                isAutoTrigger: false,
                ctx,
                scenario,
                localFallbackFactory: () => BuildLocalConsequenceFirstReply(nick, club, cleanPrompt),
                onMainThreadResult: decision =>
                {
                    if (reqToken != _activeRequestToken) return;
                    IsAiBusy = false;
                    string deltaStr = AiEcosystemEngine.ApplyConsequences(decision, host, applyToWholeSquad: false);

                    LiveViewers = Math.Clamp(LiveViewers + decision.Consequences.ViewerDelta + _rng.Next(200, 1200), 3200, 180000);
                    SessionGifts += Math.Max(0, decision.Consequences.BudgetDelta);
                    SessionHype = Math.Clamp(SessionHype + (decision.Consequences.PrDelta >= 0 ? 8 : -5), 20, 100);

                    string replyBody = !string.IsNullOrWhiteSpace(decision.Narrative.Body)
                        ? decision.Narrative.Body
                        : $"哈哈看到这条弹幕了，{nick} 会用下一场比赛说话！";

                    _history.Add(new TalkChatLine
                    {
                        Speaker = nick,
                        Text = replyBody,
                        IsPlayer = true,
                        IsAiGenerated = decision.IsAiGenerated,
                        DeltaBadges = deltaStr
                    });

                    var bullets = new List<(string, Color)>();
                    for (int i = 0; i < decision.Narrative.Danmaku.Count; i++)
                    {
                        Color col = (i % 3) switch
                        {
                            0 => UiTheme.Gold,
                            1 => UiTheme.AccentCyan,
                            _ => Color.white
                        };
                        bullets.Add((decision.Narrative.Danmaku[i], col));
                    }
                    if (bullets.Count == 0)
                    {
                        bullets.Add(("主播回复了！666666", UiTheme.Gold));
                        bullets.Add(("这波回答太真实了哈哈哈", Color.white));
                    }

                    if (decision.Consequences.BudgetDelta >= 400)
                        _history.Add(new TalkChatLine { Speaker = "礼物播报", Text = $"水友刷出火箭连击！本轮打赏 +${decision.Consequences.BudgetDelta:N0} · {deltaStr}", IsSystem = true });

                    SocialMediaAndNewsModule.PublishFromLiveTalkShow(
                        nick,
                        cleanPrompt,
                        replyBody,
                        deltaStr,
                        decision.Consequences.Verdict,
                        decision.Consequences.PrDelta,
                        decision.Consequences.ViewerDelta,
                        decision.Narrative.Danmaku,
                        decision.IsAiGenerated);

                    LastAiStatus = decision.IsAiGenerated
                        ? $"[AI 裁决完成] 判定：{decision.Consequences.Verdict} · {deltaStr}"
                        : (!string.IsNullOrEmpty(decision.ErrorMessage)
                            ? $"AI 请求失败已回退模拟（{AiEcosystemEngine.Truncate(decision.ErrorMessage, 60)}）· {deltaStr}"
                            : $"[本地模拟裁决] {deltaStr}");

                    while (_history.Count > 24)
                        _history.RemoveAt(0);

                    onCompleted?.Invoke(bullets);
                },
                onStaleCancelled: () =>
                {
                    if (reqToken == _activeRequestToken) IsAiBusy = false;
                });

            return true;
        }

        private static AiDecisionResult BuildLocalConsequenceFirstReply(string nick, string club, string prompt)
        {
            string p = prompt ?? "";
            var res = new AiDecisionResult { Role = AiRole.PlayerVoice };

            if (p.Contains("菜") || p.Contains("退游") || p.Contains("拉胯") || p.Contains("甩锅"))
            {
                res.Consequences = new AiConsequences
                {
                    Verdict = "controversial",
                    PrDelta = 2,
                    BudgetDelta = 180,
                    MoraleDelta = -1,
                    ViewerDelta = 3800,
                    Tags = new List<string> { "高情商化解", "热度飙升" }
                };
                res.Narrative = new AiNarrative
                {
                    Headline = "直播间回应质疑",
                    Speaker = nick,
                    Body = "哈哈兄弟喷得挺狠，打得不好确实该认，这波弹幕我截图当桌面，下场正赛打回来看你改口！",
                    Danmaku = new List<string>
                    {
                        "哈哈格局打开了，路转粉！",
                        "嘴硬哥被主播反手拿捏",
                        "下场必须暴打对手证明自己！",
                        "热度直接飙升哈哈哈"
                    }
                };
            }
            else if (p.Contains("准星") || p.Contains("灵敏") || p.Contains("设置"))
            {
                res.Consequences = new AiConsequences
                {
                    Verdict = "positive",
                    PrDelta = 2,
                    BudgetDelta = 420,
                    MoraleDelta = 1,
                    ViewerDelta = 1800,
                    Tags = new List<string> { "干货教学", "粉丝涨粉" }
                };
                res.Narrative = new AiNarrative
                {
                    Headline = "职业参数教学",
                    Speaker = nick,
                    Body = "我平时 400 DPI 搭 2.0 灵敏度，1280x960 拉伸，手感这种东西每天多练急停和预瞄自然就稳了。",
                    Danmaku = new List<string>
                    {
                        "已截图抄作业！明天上 25000 分",
                        "职业哥这波干货满满",
                        "谢谢哥，火箭奉上！",
                        "难怪拉枪那么稳"
                    }
                };
            }
            else if (p.Contains("Major") || p.Contains("冠军") || p.Contains("夺冠") || p.Contains("比赛"))
            {
                res.Consequences = new AiConsequences
                {
                    Verdict = "viral",
                    PrDelta = 4,
                    BudgetDelta = 860,
                    MoraleDelta = 2,
                    FormDelta = 1,
                    ViewerDelta = 5200,
                    Tags = new List<string> { "冠军宣言", "全场沸腾" }
                };
                res.Narrative = new AiNarrative
                {
                    Headline = "霸气立下夺冠 Flag",
                    Speaker = nick,
                    Body = $"我们 {club} 今年目标就一个：Major 奖杯！现在全队状态和默契都在往上走，淘汰赛谁来都不虚！",
                    Danmaku = new List<string>
                    {
                        $"{club} 必夺冠！！冲冲冲！！",
                        "录屏了录屏了，今年一定捧杯！",
                        "这自信味儿对了！！",
                        "舰长送上，兄弟们加油！"
                    }
                };
            }
            else
            {
                res.Consequences = new AiConsequences
                {
                    Verdict = "positive",
                    PrDelta = 2,
                    BudgetDelta = _rng.Next(220, 680),
                    MoraleDelta = 1,
                    ViewerDelta = _rng.Next(900, 2800),
                    Tags = new List<string> { "暖心互动" }
                };
                res.Narrative = new AiNarrative
                {
                    Headline = "直播间畅聊",
                    Speaker = nick,
                    Body = $"哈哈看到你这条弹幕了！关于「{AiEcosystemEngine.Truncate(p, 16)}」这事儿，我觉得还是打好下一场用成绩说话最实在！",
                    Danmaku = new List<string>
                    {
                        "主播太宠粉了每条都看！",
                        "666666 氛围真好",
                        "加油加油，保持状态！",
                        "老板大气！小礼物刷起来"
                    }
                };
            }
            return res;
        }
    }
}
