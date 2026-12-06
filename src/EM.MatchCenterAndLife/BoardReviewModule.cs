using System;
using System.Collections.Generic;

namespace EM.MatchCenterAndLife
{
    internal sealed class BoardMeetingOutcome
    {
        public string Agenda;
        public string ProposalText;
        public string Headline;
        public string Minutes;
        public string NewDirective;
        public string DeltaSummary;
        public string Verdict;
        public bool IsAiGenerated;
        public List<string> Tags = new();
    }

    /// <summary>
    /// Club Board of Directors module powered by the Consequence-First AI Ecosystem.
    /// Tracks persistent BoardTrust (0-100) and ActiveBoardDirective, evaluates real VRS rank,
    /// budget, trophy count, and recent official results, and lets AI (or local simulation) act as
    /// the Club Chairman deciding budget approvals, trust changes, and new strategic directives.
    /// </summary>
    internal static class BoardReviewModule
    {
        public static readonly (string Title, string Hint, string DefaultPitch)[] Agendas =
        {
            (
                "申请额外运营补贴预算",
                "结合当前 VRS 排名与商业表现，向董事会申请 $8,000 - $30,000 运营拨款",
                "尊敬的董事会，目前战队在赛事曝光与高强度集训上投入显著，希望董事会批复一笔额外运营补贴，用于保障选手状态、后勤与赛训冲刺！"
            ),
            (
                "汇报近期战绩与 Major 战略",
                "展示近期胜率与排名趋势，争取董事会对冲刺 Major 冠军计划的全面支持",
                "向各位董事汇报：全队近期保持高强度战术磨合与 VRS 抢分节奏，核心目标直指下一届 Major 淘汰赛乃至冠军，请董事会继续给予信任与资源支持。"
            ),
            (
                "危机公关：解释起伏争取耐心",
                "近期出现连败或舆论波折时，稳定董事会信任并保护现役五人阵容",
                "近期密集赛程带来了状态波动，但我们已定位到地图池和中期沟通问题。恳请董事会给现役五人组更多磨合耐心，我们很快会在下一站赛事交出答卷。"
            ),
            (
                "汇报直播与商业化生态收益",
                "展示队内直播、开箱、娱乐赛与高 PR 带来的粉丝增长，申请商业奖金",
                "本阶段我们通过天梯直播、杂谈互动与俱乐部内容运营大幅拉升了全队 PR 与品牌曝光，希望董事会认可商业化成果并配套激励预算！"
            )
        };

        private static readonly System.Random _rng = new();
        private static long _activeRequestToken;

        public static bool IsBusy { get; private set; }
        public static string LastStatus { get; private set; } = "";
        public static BoardMeetingOutcome LatestOutcome { get; private set; }

        public static void ResetSessionState()
        {
            _activeRequestToken++;
            IsBusy = false;
            LastStatus = "";
            LatestOutcome = null;
        }

        public static int GetCooldownDaysRemaining()
        {
            var st = LifeStateStore.Current;
            int since = LifeStateStore.DaysSince(st.LastBoardMeetingDate, LifeStateStore.GetGameDate());
            return Math.Max(0, 7 - since);
        }

        public static string BuildBoardBriefingSummary()
        {
            var team = GlobalValues.DataTeam;
            var st = LifeStateStore.Current;
            int rank = team != null ? AiEcosystemEngine.GetUserVrsRank(team.Id, out float ers) : 99;
            float ersVal = 0f;
            if (team != null) AiEcosystemEngine.GetUserVrsRank(team.Id, out ersVal);
            var (w, l, _) = ProLifeEngine.SummarizeRecentOfficialForm();

            string trustCol = st.BoardTrust >= 75 ? "#2FD07C" : (st.BoardTrust >= 45 ? "#F5B841" : "#F43F5E");
            string trustLabel = st.BoardTrust >= 80 ? "高度信赖" : (st.BoardTrust >= 60 ? "稳健支持" : (st.BoardTrust >= 40 ? "审慎观望" : "信任危机"));

            return
                $"董事会信任度：<b><color={trustCol}>{st.BoardTrust} / 100（{trustLabel}）</color></b>   ·   " +
                $"VRS 世界第 <b>#{rank}</b> ({ersVal:0}分)   ·   运营预算 <b>${(team?.OperationalBudget ?? 0):N0}</b>   ·   近期战绩 {w}胜{l}负\n" +
                $"<color=#B4B2D8>当前董事会指令：{st.ActiveBoardDirective}</color>";
        }

        public static bool ConveneBoardMeeting(int agendaIndex, string customProposal, Action onCompleted)
        {
            if (IsBusy) return false;

            int cd = GetCooldownDaysRemaining();
            if (cd > 0)
            {
                LastStatus = $"董事会例会冷却中（还剩 {cd} 天可再次正式汇报提案）。";
                onCompleted?.Invoke();
                return false;
            }

            int idx = Math.Clamp(agendaIndex, 0, Agendas.Length - 1);
            string agendaTitle = Agendas[idx].Title;
            string proposal = string.IsNullOrWhiteSpace(customProposal) ? Agendas[idx].DefaultPitch : customProposal.Trim();

            bool useAi = AiEcosystemEngine.CanUseAi(AiRole.Board, isAutoTrigger: false);
            long reqToken = ++_activeRequestToken;
            IsBusy = useAi;
            LastStatus = useAi
                ? "AI 俱乐部董事会正在审核财报与 VRS 战绩，先裁决预算/信任后果再出具会议纪要..."
                : "本地董事会已完成提案审核与裁决。";

            string ctx = AiEcosystemEngine.BuildLiveClubContextSnapshot();
            string scenario =
                $"【董事会正式议题】：{agendaTitle}\n" +
                $"【经理提交的正式提案/汇报】：{proposal}\n" +
                $"【本档累计直播与活动营收参考】：直播营收 ${LifeStateStore.Current.TotalStreamRevenue:N0}，开箱总计 {LifeStateStore.Current.TotalCasesOpened} 发\n\n" +
                "请你以俱乐部董事会主席的身份，严格结合俱乐部真实的 VRS 排名、战绩、当前预算与董事会信任度：\n" +
                "1. 先在 consequences 中做出客观裁决（是否批复 budget_delta 预算、board_trust_delta 信任增减、morale_delta 士气影响、pr_delta）；\n" +
                "2. 再在 narrative 中写出正式、有压迫感又合情合理的董事会决议纪要，并在 follow_up 中下达下一阶段清晰具体的董事会新指令！";

            AiEcosystemEngine.RequestDecision(
                AiRole.Board,
                isAutoTrigger: false,
                ctx,
                scenario,
                localFallbackFactory: () => BuildLocalBoardDecision(idx, agendaTitle, proposal),
                onMainThreadResult: decision =>
                {
                    if (reqToken != _activeRequestToken) return;
                    IsBusy = false;
                    string deltaSummary = AiEcosystemEngine.ApplyConsequences(decision, null, applyToWholeSquad: true);

                    var st = LifeStateStore.Current;
                    st.LastBoardMeetingDate = LifeStateStore.GetGameDate().ToString("yyyy-MM-dd");
                    if (!string.IsNullOrWhiteSpace(decision.Narrative.FollowUp))
                        st.ActiveBoardDirective = decision.Narrative.FollowUp;

                    LatestOutcome = new BoardMeetingOutcome
                    {
                        Agenda = agendaTitle,
                        ProposalText = proposal,
                        Headline = !string.IsNullOrWhiteSpace(decision.Narrative.Headline) ? decision.Narrative.Headline : $"董事会决议：{agendaTitle}",
                        Minutes = decision.Narrative.Body,
                        NewDirective = st.ActiveBoardDirective,
                        DeltaSummary = deltaSummary,
                        Verdict = decision.Consequences.Verdict,
                        IsAiGenerated = decision.IsAiGenerated,
                        Tags = new List<string>(decision.Consequences.Tags)
                    };

                    st.BoardHistory.Insert(0, new BoardMeetingRecord
                    {
                        Date = st.LastBoardMeetingDate,
                        Agenda = agendaTitle,
                        Headline = LatestOutcome.Headline,
                        Minutes = AiEcosystemEngine.Truncate(LatestOutcome.Minutes, 120),
                        DeltaSummary = deltaSummary,
                        IsAi = decision.IsAiGenerated
                    });
                    while (st.BoardHistory.Count > 16)
                        st.BoardHistory.RemoveAt(st.BoardHistory.Count - 1);

                    LifeStateStore.AppendLog("董事会", $"[{agendaTitle}] {LatestOutcome.Headline} · {deltaSummary}");
                    SocialMediaAndNewsModule.PublishFromBoardMeeting(
                        agendaTitle,
                        LatestOutcome.Headline,
                        LatestOutcome.Minutes,
                        LatestOutcome.NewDirective,
                        deltaSummary,
                        LatestOutcome.Verdict,
                        decision.IsAiGenerated);
                    LastStatus = decision.IsAiGenerated
                        ? $"[AI 董事会决议通过] {deltaSummary}"
                        : (!string.IsNullOrEmpty(decision.ErrorMessage)
                            ? $"AI 失败已回退本地董事会（{AiEcosystemEngine.Truncate(decision.ErrorMessage, 50)}）· {deltaSummary}"
                            : $"[本地董事会决议完成] {deltaSummary}");

                    onCompleted?.Invoke();
                },
                onStaleCancelled: () =>
                {
                    if (reqToken == _activeRequestToken) IsBusy = false;
                });

            return true;
        }

        private static AiDecisionResult BuildLocalBoardDecision(int agendaIdx, string agendaTitle, string proposal)
        {
            var team = GlobalValues.DataTeam;
            var st = LifeStateStore.Current;
            int rank = team != null ? AiEcosystemEngine.GetUserVrsRank(team.Id, out _) : 30;
            var (wins, losses, _) = ProLifeEngine.SummarizeRecentOfficialForm();
            bool strongForm = rank <= 10 || wins >= losses;

            var res = new AiDecisionResult { Role = AiRole.Board };

            switch (agendaIdx)
            {
                case 0: // Budget pitch
                    if (st.BoardTrust >= 65 && strongForm)
                    {
                        int grant = rank <= 5 ? _rng.Next(16000, 28000) : _rng.Next(8000, 16000);
                        res.Consequences = new AiConsequences
                        {
                            Verdict = "positive",
                            BudgetDelta = grant,
                            BoardTrustDelta = 3,
                            MoraleDelta = 2,
                            PrDelta = 1,
                            Tags = new List<string> { "预算获批", "强力支持" }
                        };
                        res.Narrative = new AiNarrative
                        {
                            Headline = $"董事会全票批准 ${grant:N0} 专项运营补贴",
                            Speaker = "俱乐部董事长",
                            Body = $"考虑到目前 VRS 世界第 #{rank} 的竞争力与良好的信任基础，董事会同意立刻划拨 ${grant:N0} 至运营账户，希望管理层把每一分钱都花在刀刃上。",
                            FollowUp = rank <= 8 ? "保持世界前八排名并在下一站 T1/Major 赛事打进四强" : "利用新增预算冲进 VRS 世界前十"
                        };
                    }
                    else if (st.BoardTrust >= 45)
                    {
                        int grant = _rng.Next(3500, 7500);
                        res.Consequences = new AiConsequences
                        {
                            Verdict = "mixed",
                            BudgetDelta = grant,
                            BoardTrustDelta = -2,
                            MoraleDelta = 1,
                            Tags = new List<string> { "部分批复", "控费提醒" }
                        };
                        res.Narrative = new AiNarrative
                        {
                            Headline = $"董事会审慎批准部分补贴 (${grant:N0})",
                            Speaker = "财务董事",
                            Body = $"投资人对近期战绩波动仍有保留，因此未批复全额申请，仅先发放 ${grant:N0} 应急资金。请用下一阶段的正式比赛成绩赢回全面支持。",
                            FollowUp = "提升正赛胜率并控制非必要支出，稳住 VRS 排名"
                        };
                    }
                    else
                    {
                        res.Consequences = new AiConsequences
                        {
                            Verdict = "negative",
                            BudgetDelta = 0,
                            BoardTrustDelta = -5,
                            MoraleDelta = -2,
                            Tags = new List<string> { "预算驳回", "信任警告" }
                        };
                        res.Narrative = new AiNarrative
                        {
                            Headline = "董事会驳回额外拨款申请并要求先出成绩",
                            Speaker = "俱乐部董事长",
                            Body = "在当前董事会信任度偏低的背景下再次伸手要钱难以服众。董事会决定冻结本次额外预算，管理层必须先靠硬实力战绩与商业营收扭转局面。",
                            FollowUp = "未来两周必须在正式赛事拿分并修复董事会信任度至 55 以上"
                        };
                    }
                    break;

                case 1: // Performance & Major roadmap
                    int trustDelta = strongForm ? _rng.Next(5, 9) : _rng.Next(1, 4);
                    int bonus = strongForm ? _rng.Next(4000, 9000) : 0;
                    res.Consequences = new AiConsequences
                    {
                        Verdict = strongForm ? "positive" : "mixed",
                        BudgetDelta = bonus,
                        BoardTrustDelta = trustDelta,
                        MoraleDelta = strongForm ? 3 : 1,
                        PrDelta = 2,
                        Tags = new List<string> { strongForm ? "战略认可" : "勉励冲刺" }
                    };
                    res.Narrative = new AiNarrative
                    {
                        Headline = strongForm ? "董事会高度肯定 Major 冲冠路线图" : "董事会听取战绩汇报并明确冲刺底线",
                        Speaker = "俱乐部董事长",
                        Body = strongForm
                            ? $"以目前 VRS #{rank} 的势头，董事会完全认可你的长期规划，额外发放 ${bonus:N0} 激励奖金犒劳团队！"
                            : "汇报思路清晰，但董事会更看重高含金量正赛的硬仗表现，希望队伍尽快把训练成果转化为胜场。",
                        FollowUp = rank <= 5 ? "全力剑指 Major 冠军奖杯，巩固王朝地位" : "全力锁定 Major 直邀名额，稳步提升 VRS 积分"
                    };
                    break;

                case 2: // Crisis management / patience
                    res.Consequences = new AiConsequences
                    {
                        Verdict = "mixed",
                        BudgetDelta = 0,
                        BoardTrustDelta = _rng.Next(3, 7),
                        MoraleDelta = 3,
                        PrDelta = 1,
                        Tags = new List<string> { "暂获耐心", "稳定军心" }
                    };
                    res.Narrative = new AiNarrative
                    {
                        Headline = "董事会表态给予磨合窗口期，更衣室重获安定",
                        Speaker = "俱乐部董事长",
                        Body = "你坦诚直面问题、主动给出复盘方案的态度缓和了投资人的焦虑。董事会同意本阶段不强行干涉阵容，让你专心带领五人组度过阵痛期。",
                        FollowUp = "抓紧修复核心地图胜率，在下个赛事阶段证明阵容上限"
                    };
                    break;

                default: // Commercialization & Live Stream report
                    int commBonus = Math.Clamp(3000 + LifeStateStore.Current.TotalStreamRevenue / 6, 3500, 18000);
                    res.Consequences = new AiConsequences
                    {
                        Verdict = "positive",
                        BudgetDelta = commBonus,
                        BoardTrustDelta = _rng.Next(4, 8),
                        MoraleDelta = 2,
                        PrDelta = 3,
                        Tags = new List<string> { "商业分红", "品牌增值" }
                    };
                    res.Narrative = new AiNarrative
                    {
                        Headline = $"商业化成绩亮眼！董事会兑现 ${commBonus:N0} 品牌激励",
                        Speaker = "商业副总裁",
                        Body = $"战队在直播互动、粉丝留存和 PR 热度上的数据远超赞助商预期！董事会决定发放 ${commBonus:N0} 商业分红，同时提醒注意控制选手熬夜直播以免影响正赛手感。",
                        FollowUp = "保持高 PR 商业热度，同时严防直播疲劳影响主力 Form"
                    };
                    break;
            }

            return res;
        }
    }
}
