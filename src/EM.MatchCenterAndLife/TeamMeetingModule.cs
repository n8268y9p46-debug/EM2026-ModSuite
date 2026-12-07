using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using UnityEngine;

namespace EM.MatchCenterAndLife
{
    internal sealed class TeamMeetingLine
    {
        public string Speaker;
        public string Text;
        public bool IsPlayer;
        public bool IsAi;
    }

    /// <summary>
    /// FM-style closed-door team meeting: the AI (or local simulation when AI is disabled)
    /// role-plays a selected player asking a question, the manager answers, and the player reacts in character.
    /// </summary>
    internal static class TeamMeetingModule
    {
        private static long _session;

        public static bool IsBusy { get; private set; }
        public static string LastStatus { get; private set; } = "";
        public static DataPlayer SelectedPlayer { get; private set; }
        public static string CurrentQuestion { get; private set; } = "";
        public static List<string> CurrentOptions { get; private set; } = new();
        public static List<TeamMeetingLine> History { get; } = new();

        public static void ResetSessionState()
        {
            _session++;
            IsBusy = false;
            LastStatus = "";
            SelectedPlayer = null;
            CurrentQuestion = "";
            CurrentOptions = new List<string>();
            History.Clear();
        }

        public static void SelectPlayer(DataPlayer player)
        {
            _session++;
            IsBusy = false;
            SelectedPlayer = player;
            CurrentQuestion = "";
            CurrentOptions = new List<string>();
            History.Clear();
            if (player != null)
            {
                History.Add(new TeamMeetingLine { Speaker = "会议主持", Text = $"与 {player.Nick} 的闭门一对一谈话开始。", IsAi = false });
                bool aiOn = AiEcosystemEngine.CanUseAi(AiRole.PlayerVoice, isAutoTrigger: false);
                LastStatus = aiOn
                    ? $"已选择 {player.Nick}，点击「让球员提出疑问」开始 AI 谈心。"
                    : $"已选择 {player.Nick}（当前为本地球员模拟模式）。";
            }
        }

        public static void RequestPlayerQuestion(Action onReady)
        {
            if (IsBusy || SelectedPlayer == null) return;

            var targetPlayer = SelectedPlayer;
            string targetId = targetPlayer.Id ?? "";
            string nick = targetPlayer.Nick ?? "球员";

            if (!AiEcosystemEngine.CanUseAi(AiRole.PlayerVoice, isAutoTrigger: false))
            {
                BuildFallbackQuestion(targetPlayer, null, onReady);
                return;
            }

            long session = ++_session;
            var career = LifeStateStore.GetCurrentCareerIdentity();
            IsBusy = true;
            LastStatus = $"AI 球员 {nick} 正在整理想对你说的话...";

            string context = AiEcosystemEngine.BuildLiveClubContextSnapshot(targetPlayer);
            string system = "你是《Esports Manager 2026》闭门一对一谈心会议的对话编剧，需要同时生成【球员提问】和【玩家（俱乐部经理）的4条备选回复】。" +
                "【严格角色与视角铁律（最高优先级）】：\n" +
                $"1) mood 和 question 必须完全站在【会议对象】球员（{nick}）本人的第一人称视角（“我”=球员{nick}，“你/经理”=玩家俱乐部经理）：严格遵守【会议对象】中写明的真实身份（一线队主力首发、一线队替补席/坐板凳周数、或青训队/青年队成员、身体与心理状态、位置、年龄、薪资、合同到期日、是否即将退役、有无离队意愿或加薪诉求）；主力首发不得抱怨坐冷板凳，替补不得声称场场首发；若为青训队球员，则应站在青年队成员身份围绕争取提拔上一线队、刚被下放青训队的心态或成长规划展开对话。\n" +
                $"2) 【伤病/休养/外出活动铁律】：若【会议对象】的特殊状态标明其当前处于“受伤休养中”“生病休养中”“休假中”或“参加外部活动中”等无法出战状态，球员本人非常清楚自己目前暂列替补席是因为伤病/休养/活动而非被雪藏！绝对禁止抱怨“无故被下放替补”或强行要求带伤出战；此时谈话应自然围绕康复进度、医生治疗、休养期心态、伤愈归队后的位置竞争与磨合、或队内近况展开。\n" +
                $"3) options 必须是【玩家（俱乐部经理/主教练）】的第一人称视角，是给玩家点击用来当面回复球员 {nick} 的台词（“我”=俱乐部经理/管理层，“你”=球员{nick}）！每条选项都必须体现经理在阵容规划、康复关怀、续约沟通、纪律要求、安抚激励或幽默化解上的表态。\n" +
                $"4) 严禁视角错乱：options 绝对禁止站在球员 {nick} 的口吻说话！严禁在 options 中出现“场上交给我”“卖人/管预算都是你的活儿”“别让我从新闻里知道”“你怎么布置我都配合”等队员对经理说的话。\n" +
                "5) 【自然人话铁律】：球员和经理都必须像现实中在俱乐部办公室面对面聊天的真人一样自然口语化，绝对禁止像机器人一样念游戏内部量化面板数值（严禁出现“评分16.5”“状态97”“Form 97”“士气/体能XX”等非人类说法；请用“手感在线”“核心水平”“最近状态很好”等真实职业圈表达；真实世界概念如比分、年龄、薪资、身价、合同年份、休养天数可自然提及）。\n" +
                "6) 若提及近期转会/合同事件，必须严格区分是我方引进新援还是对方报价我方队员，不得把发件方邮件里的“我们”当成我方俱乐部。\n" +
                @"只输出合法JSON，不要Markdown，不要多余解释。结构：{""mood"":""球员当前情绪"",""question"":""球员向经理提出的疑问或诉求"",""options"":[""坦诚：经理以第一人称回复球员的话"",""强硬：经理以第一人称回复球员的话"",""安抚：经理以第一人称回复球员的话"",""幽默：经理以第一人称回复球员的话""]}。" +
                "options必须恰好4条，依次对应坦诚、强硬、安抚、幽默四种经理回应语气，每条都直接回应question中的具体事实。";
            string user = context + "\n\n【会议对象】\n" + PlayerLine(targetPlayer) +
                "\n\n【近期转会/合同事件】\n" + PressConferenceModule.GetPendingTransferContext();

            AiEcosystemEngine.RequestRawChat(system, user, 4096, (raw, error) =>
            {
                if (session != _session) return;
                if (!NativeShellIntegration.IsInCareerScene() ||
                    !career.Equals(LifeStateStore.GetCurrentCareerIdentity()) ||
                    SelectedPlayer == null ||
                    !string.Equals(SelectedPlayer.Id ?? "", targetId, StringComparison.OrdinalIgnoreCase))
                {
                    ResetSessionState();
                    return;
                }

                IsBusy = false;
                if (string.IsNullOrWhiteSpace(raw) || !ParseQuestion(raw, nick))
                {
                    BuildFallbackQuestion(SelectedPlayer, error, onReady);
                }
                else
                {
                    LastStatus = $"AI 球员 {nick} 已提出问题。";
                    onReady?.Invoke();
                }
            }, temperature: 0.85);
        }

        public static void SubmitAnswer(string answer, Action onReady)
        {
            if (IsBusy || SelectedPlayer == null || string.IsNullOrWhiteSpace(answer)) return;

            var targetPlayer = SelectedPlayer;
            string targetId = targetPlayer.Id ?? "";
            string nick = targetPlayer.Nick ?? "球员";
            string cleanAnswer = answer.Trim();

            History.Add(new TeamMeetingLine { Speaker = "你 / 经理", Text = cleanAnswer, IsPlayer = true });

            if (!AiEcosystemEngine.CanUseAi(AiRole.PlayerVoice, isAutoTrigger: false))
            {
                string localReply = BuildLocalPlayerReply(targetPlayer, cleanAnswer);
                History.Add(new TeamMeetingLine { Speaker = nick, Text = localReply, IsAi = false });
                CurrentQuestion = "";
                CurrentOptions = new List<string>();
                LastStatus = $"[本地模拟] {nick} 已回应你的表态。";
                onReady?.Invoke();
                return;
            }

            long session = ++_session;
            var career = LifeStateStore.GetCurrentCareerIdentity();
            IsBusy = true;
            LastStatus = $"AI 球员 {nick} 正在回应你的答复...";

            string context = AiEcosystemEngine.BuildLiveClubContextSnapshot(targetPlayer);
            var log = new StringBuilder();
            for (int i = Math.Max(0, History.Count - 10); i < History.Count; i++)
                log.AppendLine($"{History[i].Speaker}: {History[i].Text}");

            string system = "你是《Esports Manager 2026》中的CS2职业选手 " + nick +
                "。玩家俱乐部经理刚刚在闭门会议里回答了你。请严格遵循你的真实首发/替补身份、身体与伤病休养状态（若正在受伤/生病/休假/参加外部活动，清楚自己目前无法出战、不会强行要求带伤上场）、合同状态与俱乐部事实，以球员本人身份用自然、真实、有情绪的中文回应2到4句话；严禁像机器人一样口播“评分XX/状态XX/Form XX”等游戏内部数值，不要Emoji，不要旁白，不要编造档案里没有的数字。";
            string user = context + "\n\n【会议记录】\n" + log + "\n请直接输出你的回应正文。";

            AiEcosystemEngine.RequestRawChat(system, user, 4096, (raw, error) =>
            {
                if (session != _session) return;
                if (!NativeShellIntegration.IsInCareerScene() ||
                    !career.Equals(LifeStateStore.GetCurrentCareerIdentity()) ||
                    SelectedPlayer == null ||
                    !string.Equals(SelectedPlayer.Id ?? "", targetId, StringComparison.OrdinalIgnoreCase))
                {
                    ResetSessionState();
                    return;
                }

                IsBusy = false;
                string cleaned = AiEcosystemEngine.StripUnsupportedSymbols(AiEcosystemEngine.StripReasoningBlocks(raw));
                bool usedAi = !string.IsNullOrWhiteSpace(cleaned);
                string reply = usedAi ? cleaned : BuildLocalPlayerReply(SelectedPlayer, cleanAnswer);
                History.Add(new TeamMeetingLine { Speaker = nick, Text = reply, IsAi = usedAi });
                CurrentQuestion = "";
                CurrentOptions = new List<string>();
                LastStatus = usedAi
                    ? $"[AI] {nick} 已回应你的表态。"
                    : $"AI 未返回（{AiEcosystemEngine.Truncate(error ?? "空响应", 40)}），已使用本地球员回应。";
                onReady?.Invoke();
            }, temperature: 0.85);
        }

        private static bool ParseQuestion(string raw, string speakerNick)
        {
            try
            {
                string cleaned = AiEcosystemEngine.StripReasoningBlocks(raw);
                int first = cleaned.IndexOf('{');
                int last = cleaned.LastIndexOf('}');
                if (first < 0 || last <= first) return false;
                using var doc = JsonDocument.Parse(cleaned.Substring(first, last - first + 1));
                var root = doc.RootElement;
                string q = AiEcosystemEngine.StripUnsupportedSymbols(GetStr(root, "question", ""));
                if (string.IsNullOrWhiteSpace(q)) return false;

                var opts = new List<string>();
                if (root.TryGetProperty("options", out var optArr) && optArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in optArr.EnumerateArray())
                    {
                        if (el.ValueKind == JsonValueKind.String && opts.Count < 4)
                        {
                            string s = AiEcosystemEngine.StripUnsupportedSymbols(el.GetString());
                            if (!string.IsNullOrWhiteSpace(s))
                                opts.Add(s);
                        }
                    }
                }
                if (opts.Count < 4)
                    opts = BuildFallbackOptions(q);

                CurrentQuestion = q;
                CurrentOptions = opts;
                History.Add(new TeamMeetingLine { Speaker = speakerNick, Text = CurrentQuestion, IsAi = true });
                return true;
            }
            catch { return false; }
        }

        private static string GetStr(JsonElement el, string name, string fallback)
        {
            if (el.ValueKind == JsonValueKind.Object)
                foreach (var p in el.EnumerateObject())
                    if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
                        return p.Value.GetString() ?? fallback;
            return fallback;
        }

        private static string PlayerLine(DataPlayer p)
        {
            if (p == null) return "";
            return AiEcosystemEngine.FormatPlayerFactLine(p);
        }

        private static void BuildFallbackQuestion(DataPlayer p, string aiError, Action onReady)
        {
            if (p == null) return;
            if (p.WantsTransfer)
                CurrentQuestion = "经理，最近外面一直有关于我的转会传闻。俱乐部到底怎么规划我的未来？我还能不能得到稳定的首发位置？";
            else if (p.Form < 55)
                CurrentQuestion = "我最近状态不太好，是不是战术安排不适合我？我希望知道自己该怎么做才能重新找回比赛感觉。";
            else if (p.WageDemandPending)
                CurrentQuestion = "我的表现和贡献配得上一份新合同，俱乐部什么时候愿意坐下来认真谈谈续约和待遇？";
            else
                CurrentQuestion = "经理，球队最近的比赛和人员运作我都在看。你对这套阵容和我个人的定位到底是怎么想的？";

            CurrentOptions = BuildFallbackOptions(CurrentQuestion);
            History.Add(new TeamMeetingLine { Speaker = p.Nick ?? "球员", Text = CurrentQuestion, IsAi = false });
            LastStatus = string.IsNullOrWhiteSpace(aiError)
                ? $"[本地模拟] {p.Nick ?? "球员"} 提出了自己的想法。"
                : $"AI 提问失败（{AiEcosystemEngine.Truncate(aiError, 44)}），已回退本地球员提问。";
            onReady?.Invoke();
        }

        private static string BuildLocalPlayerReply(DataPlayer p, string managerAnswer)
        {
            if (managerAnswer.Contains("竞争") || managerAnswer.Contains("不会向任何人承诺") || managerAnswer.Contains("训练"))
                return "话虽然直接，但道理我认。接下来的训练赛我会用枪法和执行力说话，不会让你有换掉我的理由。";
            if (managerAnswer.Contains("重视") || managerAnswer.Contains("合同") || managerAnswer.Contains("理解"))
                return "听到你这么说我心里踏实多了。只要俱乐部把话摊开讲清楚，我就会把全部精力放回比赛上。";
            return "我明白你的意思了，眼下先把下一场硬仗打好，其他事情我们用赛场结果说话。";
        }

        private static List<string> BuildFallbackOptions(string q)
        {
            return new List<string>
            {
                "我理解你的担心，先说说你具体希望教练组怎么配合你调整。",
                "你的位置靠训练和比赛表现来争取，我不会向任何人开特权承诺。",
                "俱乐部非常重视你，等这一阶段赛程打完我们会认真评估合同与规划。",
                "别被外面的流言带节奏，先把下一场关键比赛拿下来。"
            };
        }
    }
}
