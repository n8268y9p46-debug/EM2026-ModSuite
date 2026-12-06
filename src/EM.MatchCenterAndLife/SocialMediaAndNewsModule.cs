using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// FM / EA FC style off-pitch Social Media Feed & Native Inbox AI News Delivery system.
    /// - Publishes structured media reports, club statements, player highlights, and netizen comment threads
    ///   into the persistent Social Feed (LifeSaveState.SocialPosts).
    /// - Delivers AI-written news & netizen reaction digests into the game's native Inbox (DataEmails)
    ///   ONLY when AI is connected and actually generated the content (never sends emails when AI is off).
    /// </summary>
    internal static class SocialMediaAndNewsModule
    {
        private const int MaxStoredPosts = 45;
        private static readonly System.Random _rng = new();
        private static long _session;

        public static bool IsBusy { get; private set; }
        public static string LastStatus { get; private set; } = "";

        private static readonly (string Name, string Badge)[] NetizenPool =
        {
            ("荒漠迷城老六", "CSGO吧老哥"),
            ("HLTV数据显微镜", "数据党"),
            ("只看Major的云观众", "路人粉"),
            ("沙二B洞守望者", "死忠粉"),
            ("理性看球不带节奏", "冷静分析"),
            ("完美S段指挥官", "战术党"),
            ("电竞吃瓜第一线", "热评常客"),
            ("开箱必出蓝精灵", "乐子人"),
            ("更衣室听床师", "圈内瓜农"),
            ("白给型突破手", "整活大师")
        };

        public static void ResetSessionState()
        {
            _session++;
            IsBusy = false;
            LastStatus = "";
        }

        public static bool IsAiInboxEmailActive()
        {
            return MatchCenterConfig.EnableAiSocialInboxEmails != null &&
                   MatchCenterConfig.EnableAiSocialInboxEmails.Value &&
                   AiEcosystemEngine.IsEndpointConfigured &&
                   (MatchCenterConfig.AiImmersionLevel?.Value ?? 0) > 0;
        }

        public static IReadOnlyList<SocialFeedPost> GetPosts()
        {
            var st = LifeStateStore.Current;
            st.SocialPosts ??= new List<SocialFeedPost>();
            return st.SocialPosts;
        }

        public static void PublishFromPressConference(
            string phaseLabel,
            string outlet,
            string headline,
            string body,
            string followUp,
            string deltaSummary,
            string verdict,
            IReadOnlyList<string> comments,
            IReadOnlyList<string> tags,
            bool isAiGenerated)
        {
            try
            {
                string club = GlobalValues.DataTeam?.Name ?? "本队";
                string safeOutlet = string.IsNullOrWhiteSpace(outlet) ? "HLTV 中文特约" : outlet.Trim();
                string tag = tags != null && tags.Count > 0 && !string.IsNullOrWhiteSpace(tags[0])
                    ? "#" + tags[0].Trim().TrimStart('#')
                    : $"#{club}{phaseLabel}";

                var builtComments = BuildNetizenComments(comments, verdict);
                bool sentEmail = false;
                if (isAiGenerated && IsAiInboxEmailActive())
                {
                    string subject = $"[CSTV 快讯] {AiEcosystemEngine.Truncate(headline, 48)}";
                    sentEmail = TryDeliverNativeEmail(
                        isBoard: false,
                        senderName: safeOutlet,
                        newsTag: phaseLabel,
                        subject: subject,
                        headline: headline,
                        body: body,
                        followUp: followUp,
                        deltaSummary: deltaSummary,
                        comments: builtComments);
                }

                AddPost(new SocialFeedPost
                {
                    Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                    Date = LifeStateStore.GetGameDate().ToString("yyyy-MM-dd"),
                    Category = "news",
                    AuthorName = safeOutlet,
                    Handle = BuildHandle(safeOutlet, "news"),
                    Badge = phaseLabel,
                    Hashtag = tag,
                    Headline = headline ?? $"{club} {phaseLabel}",
                    Body = string.IsNullOrWhiteSpace(followUp) ? (body ?? "") : $"{body}\n记者追问：{followUp}",
                    Likes = ComputeLikes(verdict, isAiGenerated, 620, 4800),
                    Reposts = ComputeLikes(verdict, isAiGenerated, 120, 1400),
                    Verdict = verdict ?? "mixed",
                    DeltaSummary = deltaSummary ?? "",
                    IsAi = isAiGenerated,
                    SentToInbox = sentEmail,
                    Comments = builtComments
                });
            }
            catch { }
        }

        public static void PublishFromSpecialPress(
            string outlet,
            string headline,
            string body,
            string followUp,
            string transactionInfo,
            string deltaSummary,
            string verdict,
            IReadOnlyList<string> comments,
            bool isAiGenerated)
        {
            try
            {
                string club = GlobalValues.DataTeam?.Name ?? "本队";
                string safeOutlet = string.IsNullOrWhiteSpace(outlet) ? "转会市场前线" : outlet.Trim();
                string fullBody = body ?? "";
                if (!string.IsNullOrWhiteSpace(transactionInfo))
                    fullBody += $"\n【官方动态】{transactionInfo}";
                if (!string.IsNullOrWhiteSpace(followUp))
                    fullBody += $"\n【记者追问】{followUp}";

                var builtComments = BuildNetizenComments(comments, verdict);
                bool sentEmail = false;
                if (isAiGenerated && IsAiInboxEmailActive())
                {
                    string subject = $"[发布会头条] {AiEcosystemEngine.Truncate(headline, 48)}";
                    sentEmail = TryDeliverNativeEmail(
                        isBoard: false,
                        senderName: safeOutlet,
                        newsTag: "特别发布会",
                        subject: subject,
                        headline: headline,
                        body: fullBody,
                        followUp: "",
                        deltaSummary: deltaSummary,
                        comments: builtComments);
                }

                AddPost(new SocialFeedPost
                {
                    Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                    Date = LifeStateStore.GetGameDate().ToString("yyyy-MM-dd"),
                    Category = "news",
                    AuthorName = safeOutlet,
                    Handle = BuildHandle(safeOutlet, "news"),
                    Badge = "特别发布会",
                    Hashtag = $"#{club}转会动向",
                    Headline = headline ?? $"{club} 特别发布会直击",
                    Body = fullBody,
                    Likes = ComputeLikes(verdict, isAiGenerated, 950, 7200),
                    Reposts = ComputeLikes(verdict, isAiGenerated, 240, 2100),
                    Verdict = verdict ?? "mixed",
                    DeltaSummary = deltaSummary ?? "",
                    IsAi = isAiGenerated,
                    SentToInbox = sentEmail,
                    Comments = builtComments
                });
            }
            catch { }
        }

        public static void PublishFromBoardMeeting(
            string agenda,
            string headline,
            string minutes,
            string newDirective,
            string deltaSummary,
            string verdict,
            bool isAiGenerated)
        {
            try
            {
                string club = GlobalValues.DataTeam?.Name ?? "本队";
                string body = string.IsNullOrWhiteSpace(newDirective)
                    ? (minutes ?? "")
                    : $"{minutes}\n【下阶段董事会指令】{newDirective}";

                var boardComments = BuildNetizenComments(new[]
                {
                    verdict == "negative" ? "管理层这波被董事会敲打了，下场必须出成绩！" : "俱乐部高层态度很明确，支持管理层按计划推进！",
                    $"围绕「{agenda}」这波内部会议信息量挺大，看后续执行吧。",
                    "只要预算花在刀刃上，粉丝永远支持！"
                }, verdict);

                bool sentEmail = false;
                if (isAiGenerated && IsAiInboxEmailActive())
                {
                    string subject = $"[董事会纪要] {AiEcosystemEngine.Truncate(headline, 46)}";
                    sentEmail = TryDeliverNativeEmail(
                        isBoard: true,
                        senderName: $"{club} 董事会",
                        newsTag: "董事会决议",
                        subject: subject,
                        headline: headline,
                        body: body,
                        followUp: "",
                        deltaSummary: deltaSummary,
                        comments: null);
                }

                AddPost(new SocialFeedPost
                {
                    Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                    Date = LifeStateStore.GetGameDate().ToString("yyyy-MM-dd"),
                    Category = "club",
                    AuthorName = $"{club} 官方公告",
                    Handle = BuildHandle(club, "club"),
                    Badge = "俱乐部官微",
                    Hashtag = $"#{club}董事会决议",
                    Headline = headline ?? $"董事会决议：{agenda}",
                    Body = body,
                    Likes = ComputeLikes(verdict, isAiGenerated, 420, 3200),
                    Reposts = ComputeLikes(verdict, isAiGenerated, 85, 760),
                    Verdict = verdict ?? "mixed",
                    DeltaSummary = deltaSummary ?? "",
                    IsAi = isAiGenerated,
                    SentToInbox = sentEmail,
                    Comments = boardComments
                });
            }
            catch { }
        }

        public static void PublishFromLiveTalkShow(
            string hostNick,
            string userPrompt,
            string replyBody,
            string deltaSummary,
            string verdict,
            int prDelta,
            int viewerDelta,
            IReadOnlyList<string> danmaku,
            bool isAiGenerated)
        {
            try
            {
                string club = GlobalValues.DataTeam?.Name ?? "本队";
                string headline = $"{hostNick} 直播间热议回应：「{AiEcosystemEngine.Truncate(replyBody, 28)}」";
                string body = $"水友提问：「{AiEcosystemEngine.Truncate(userPrompt, 70)}」\n{hostNick} 现场回应：{replyBody}";
                var builtComments = BuildNetizenComments(danmaku, verdict);

                bool isNotable = Math.Abs(prDelta) >= 4 || viewerDelta >= 8000 ||
                                 string.Equals(verdict, "viral", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(verdict, "controversial", StringComparison.OrdinalIgnoreCase);

                bool sentEmail = false;
                if (isAiGenerated && isNotable && IsAiInboxEmailActive())
                {
                    string subject = $"[热搜切片] {hostNick} 直播发言冲上社区热榜";
                    sentEmail = TryDeliverNativeEmail(
                        isBoard: false,
                        senderName: "电竞社媒观察",
                        newsTag: "热搜切片",
                        subject: subject,
                        headline: headline,
                        body: body,
                        followUp: "",
                        deltaSummary: deltaSummary,
                        comments: builtComments);
                }

                AddPost(new SocialFeedPost
                {
                    Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                    Date = LifeStateStore.GetGameDate().ToString("yyyy-MM-dd"),
                    Category = "player",
                    AuthorName = $"{hostNick} ({club})",
                    Handle = BuildHandle(hostNick, "player"),
                    Badge = "选手认证",
                    Hashtag = $"#{hostNick}直播金句",
                    Headline = headline,
                    Body = body,
                    Likes = ComputeLikes(verdict, isAiGenerated, 540, 6400),
                    Reposts = ComputeLikes(verdict, isAiGenerated, 90, 1800),
                    Verdict = verdict ?? "mixed",
                    DeltaSummary = deltaSummary ?? "",
                    IsAi = isAiGenerated,
                    SentToInbox = sentEmail,
                    Comments = builtComments
                });
            }
            catch { }
        }

        /// <summary>
        /// Manually triggered FM / EA FC Social Digest generator.
        /// Requires AI to be connected; NEVER sends inbox emails when AI is disabled.
        /// Generates 3 multi-perspective posts (authoritative media + community forum + player/insider)
        /// with 3-4 netizen comments each, and delivers the lead AI article to the game's native Inbox.
        /// </summary>
        public static void GenerateAiSocialDigest(Action onReady)
        {
            if (IsBusy) return;

            if (!AiEcosystemEngine.IsEndpointConfigured || (MatchCenterConfig.AiImmersionLevel?.Value ?? 0) <= 0)
            {
                LastStatus = "当前未接入 AI（或 AI 等级为 0），不会生成 AI 社媒报道，也不会发送原生新闻邮件。";
                onReady?.Invoke();
                return;
            }

            if (!AiEcosystemEngine.CanUseAi(AiRole.PressConference, isAutoTrigger: false) &&
                !AiEcosystemEngine.CanUseAi(AiRole.Audience, isAutoTrigger: false))
            {
                LastStatus = "请先在「AI 生态配置」中开启「AI 当记者」或「AI 当观众」角色。";
                onReady?.Invoke();
                return;
            }

            long session = ++_session;
            var career = LifeStateStore.GetCurrentCareerIdentity();
            IsBusy = true;
            LastStatus = "AI 正在结合最新战绩、阵容与转会动态撰写多视角社媒热议与头条邮件...";

            string clubCtx = AiEcosystemEngine.BuildLiveClubContextSnapshot();
            string transferCtx = PressConferenceModule.GetPendingTransferContext();

            const string systemPrompt =
                "你是《Esports Manager 2026》的【FM / EA FC 风格场外社媒与电竞新闻编辑部】。\n" +
                "请基于玩家俱乐部的真实最新档案（战绩、排名、主力/替补状态、合同、转会/租借动态、近期发布会与董事会记录），生成一组 3 条风格鲜明、视角互补的中文社媒动态：\n" +
                "- 第 1 条 category=\"news\"（权威电竞媒体专栏/快讯，例如 HLTV 中文特约、完美电竞前线）\n" +
                "- 第 2 条 category=\"forum\"（贴吧/社区热帖，接地气、有梗、有争议或狂喜）\n" +
                "- 第 3 条 category=\"player\" 或 \"club\"（圈内爆料人、本队选手动态或俱乐部官微）\n\n" +
                "【视角与事实防混淆铁律（必须严格遵守）】：\n" +
                "1. 严格区分玩家俱乐部（我方/本队）与对手俱乐部，区分我方队员 MVP 与对手队员 MVP，区分主力首发与替补席。\n" +
                "2. 若涉及转会/租借事件，严格分清是【对方求购/求租我方队员】还是【我方报价引进对方队员】，邮件正文中的“我们”指代发件方，不是玩家俱乐部。\n" +
                "3. 所有排名、比分、金额与人名必须来自输入档案，严禁编造不存在的比赛或球员，不要使用 Emoji。\n\n" +
                "【严格只输出一个合法 JSON 对象，不要 Markdown 代码块】：\n" +
                "{\n" +
                "  \"posts\": [\n" +
                "    {\n" +
                "      \"category\": \"news|forum|player|club\",\n" +
                "      \"author\": \"账号或媒体名\",\n" +
                "      \"handle\": \"@英文或拼音短ID\",\n" +
                "      \"badge\": \"认证标签(4-6字)\",\n" +
                "      \"hashtag\": \"#热搜话题\",\n" +
                "      \"headline\": \"抓眼球的标题(12-28字)\",\n" +
                "      \"body\": \"2-4句内容充实的报道或帖子正文\",\n" +
                "      \"verdict\": \"positive|mixed|negative|viral|controversial\",\n" +
                "      \"likes\": 1850,\n" +
                "      \"reposts\": 320,\n" +
                "      \"comments\": [\n" +
                "        {\"author\": \"网友昵称\", \"badge\": \"老粉|数据党|毒舌|路人\", \"text\": \"评论内容(10-45字)\", \"likes\": 260, \"sentiment\": \"pos|neg|neu\"}\n" +
                "      ]\n" +
                "    }\n" +
                "  ]\n" +
                "}\n" +
                "每条 post 必须带 3 到 4 条观点各异的网友高赞评论（comments）。";

            string userPrompt = "【俱乐部实况档案】\n" + clubCtx +
                (string.IsNullOrWhiteSpace(transferCtx) ? "" : "\n\n【近期转会/合同动态】\n" + transferCtx);

            AiEcosystemEngine.RequestRawChat(systemPrompt, userPrompt, 4096, (raw, error) =>
            {
                if (session != _session) return;
                if (!NativeShellIntegration.IsInCareerScene() || !career.Equals(LifeStateStore.GetCurrentCareerIdentity()))
                {
                    ResetSessionState();
                    return;
                }

                IsBusy = false;
                var parsed = ParseDigestPosts(raw);
                if (parsed.Count == 0)
                {
                    LastStatus = "AI 社媒热议生成失败（" + AiEcosystemEngine.Truncate(error ?? "未解析到有效 JSON", 52) + "），未发送邮件。";
                    onReady?.Invoke();
                    return;
                }

                bool inboxEnabled = IsAiInboxEmailActive();
                bool deliveredLead = false;
                // Deliver the lead news post (index 0) + netizen comments to native Inbox when AI inbox emails are enabled
                if (inboxEnabled)
                {
                    var lead = parsed[0];
                    string subject = $"[CSTV 头条] {AiEcosystemEngine.Truncate(lead.Headline, 48)}";
                    deliveredLead = TryDeliverNativeEmail(
                        isBoard: false,
                        senderName: string.IsNullOrWhiteSpace(lead.AuthorName) ? "CSTV 电竞新闻社" : lead.AuthorName,
                        newsTag: string.IsNullOrWhiteSpace(lead.Badge) ? "社媒头条" : lead.Badge,
                        subject: subject,
                        headline: lead.Headline,
                        body: lead.Body,
                        followUp: parsed.Count > 1 ? $"社区同步热帖：{parsed[1].Hashtag} — {parsed[1].Headline}" : "",
                        deltaSummary: lead.Hashtag,
                        comments: lead.Comments);
                    lead.SentToInbox = deliveredLead;
                }

                // Insert in reverse so parsed[0] (lead news) appears at the very top of the feed
                for (int i = parsed.Count - 1; i >= 0; i--)
                    AddPost(parsed[i], saveNow: i == 0);

                LastStatus = deliveredLead
                    ? $"已由 AI 生成 {parsed.Count} 条社媒热议与网友评论，并将头条新闻投递至游戏收件箱！"
                    : $"已由 AI 生成 {parsed.Count} 条社媒热议与网友评论（邮件投递开关已关闭，仅展示于社媒广场）。";
                onReady?.Invoke();
            }, temperature: 0.85, requireCareerScene: true);
        }

        private static bool TryDeliverNativeEmail(
            bool isBoard,
            string senderName,
            string newsTag,
            string subject,
            string headline,
            string body,
            string followUp,
            string deltaSummary,
            IReadOnlyList<SocialFeedComment> comments)
        {
            if (!NativeShellIntegration.IsInCareerScene()) return false;
            if (!IsAiInboxEmailActive()) return false;

            try
            {
                var team = GlobalValues.DataTeam;
                string clubName = team?.Name ?? "经理";

                EmailAuthor author = null;
                if (isBoard && team != null)
                {
                    try { author = EmailAuthorFactory.CreateBoardOfDirectorsAuthor(team); } catch { }
                }
                if (author == null)
                {
                    try { author = EmailAuthorFactory.CreateNews(); } catch { }
                }
                if (author == null) return false;

                if (!string.IsNullOrWhiteSpace(senderName))
                    author.Name = AiEcosystemEngine.StripUnsupportedSymbols(senderName);
                if (!string.IsNullOrWhiteSpace(newsTag))
                    author.NewsTag = AiEcosystemEngine.StripUnsupportedSymbols(newsTag);

                var email = new DataEmail(author, true, null);
                email.Date = GlobalValues.CurrentDate;
                email.Subject = AiEcosystemEngine.StripUnsupportedSymbols(subject);
                email.Greetings = isBoard ? $"致 {clubName} 管理层：" : $"【{AiEcosystemEngine.StripUnsupportedSymbols(headline)}】";

                var beforeSb = new StringBuilder();
                if (!string.IsNullOrWhiteSpace(body))
                    beforeSb.AppendLine(AiEcosystemEngine.StripUnsupportedSymbols(body).Trim());
                if (!string.IsNullOrWhiteSpace(followUp))
                {
                    beforeSb.AppendLine();
                    beforeSb.AppendLine(AiEcosystemEngine.StripUnsupportedSymbols(followUp).Trim());
                }
                if (!string.IsNullOrWhiteSpace(deltaSummary))
                {
                    beforeSb.AppendLine();
                    beforeSb.AppendLine($"舆论与影响摘要：{AiEcosystemEngine.StripUnsupportedSymbols(deltaSummary)}");
                }
                email.BodyBeforeContent = beforeSb.ToString().Trim();

                var afterSb = new StringBuilder();
                if (comments != null && comments.Count > 0)
                {
                    afterSb.AppendLine("—— 社区网友高赞热评 ——");
                    for (int i = 0; i < Math.Min(4, comments.Count); i++)
                    {
                        var c = comments[i];
                        if (c == null || string.IsNullOrWhiteSpace(c.Text)) continue;
                        string badgeStr = string.IsNullOrWhiteSpace(c.Badge) ? "" : $"[{c.Badge}]";
                        afterSb.AppendLine($"· {c.Author}{badgeStr}（{c.Likes}赞）：{c.Text}");
                    }
                }
                email.BodyAfterContent = afterSb.ToString().Trim();
                email.Closing = "—— 可前往左侧栏「CSTV -> 发布会 & 董事会 -> 社媒广场」浏览完整网友互动与热搜榜";
                DataEmailBuilder.WithActiveState(email, false);
                email.IsActive = false;
                email.IsRead = false;

                try { email.Initialize(); } catch { }
                // Re-assert non-blocking state after Initialize() so it behaves like vanilla news (never blocks Continue)
                email.IsActive = false;
                DataEmails.Add(email);

                try
                {
                    var mw = MainWindows.Instance;
                    var inbox = mw != null && mw._currentWindow != null ? mw._currentWindow.TryCast<InboxWindow>() : null;
                    if (inbox != null && inbox._emailView != null)
                        inbox._emailView.Refresh();
                }
                catch { }

                return true;
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] Deliver AI news email failed: {ex.Message}");
                return false;
            }
        }

        private static void AddPost(SocialFeedPost post, bool saveNow = true)
        {
            if (post == null) return;
            var st = LifeStateStore.Current;
            st.SocialPosts ??= new List<SocialFeedPost>();
            st.SocialPosts.Insert(0, post);
            while (st.SocialPosts.Count > MaxStoredPosts)
                st.SocialPosts.RemoveAt(st.SocialPosts.Count - 1);
            if (saveNow)
                LifeStateStore.Save();
        }

        private static List<SocialFeedComment> BuildNetizenComments(IReadOnlyList<string> rawComments, string verdict)
        {
            var list = new List<SocialFeedComment>();
            if (rawComments == null) return list;
            int offset = _rng.Next(NetizenPool.Length);
            for (int i = 0; i < rawComments.Count && list.Count < 5; i++)
            {
                string txt = AiEcosystemEngine.StripUnsupportedSymbols(rawComments[i]);
                if (string.IsNullOrWhiteSpace(txt)) continue;
                var persona = NetizenPool[(offset + i) % NetizenPool.Length];
                string sent = InferSentiment(txt, verdict);
                list.Add(new SocialFeedComment
                {
                    Author = persona.Name,
                    Badge = persona.Badge,
                    Text = txt,
                    Likes = _rng.Next(38, 680),
                    Sentiment = sent
                });
            }
            return list;
        }

        private static string InferSentiment(string text, string verdict)
        {
            if (text.Contains("垃圾") || text.Contains("菜") || text.Contains("下课") || text.Contains("绷不住") || text.Contains("离谱") || text.Contains("甩锅"))
                return "neg";
            if (text.Contains("牛") || text.Contains("支持") || text.Contains("霸气") || text.Contains("666") || text.Contains("加油") || text.Contains("顶") || text.Contains("尊重"))
                return "pos";
            if (string.Equals(verdict, "negative", StringComparison.OrdinalIgnoreCase)) return "neg";
            if (string.Equals(verdict, "positive", StringComparison.OrdinalIgnoreCase) || string.Equals(verdict, "viral", StringComparison.OrdinalIgnoreCase)) return "pos";
            return "neu";
        }

        private static int ComputeLikes(string verdict, bool isAi, int minBase, int maxBase)
        {
            int val = _rng.Next(minBase, maxBase);
            if (string.Equals(verdict, "viral", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(verdict, "controversial", StringComparison.OrdinalIgnoreCase))
                val = (int)(val * 1.65f);
            return isAi ? val + _rng.Next(120, 650) : val;
        }

        private static string BuildHandle(string name, string category)
        {
            if (string.IsNullOrWhiteSpace(name)) return "@cstv_feed";
            var sb = new StringBuilder("@");
            foreach (char c in name)
            {
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_')
                    sb.Append(char.ToLowerInvariant(c));
                if (sb.Length >= 16) break;
            }
            if (sb.Length <= 2)
            {
                return category switch
                {
                    "forum" => "@csgo_community",
                    "player" => "@pro_player_live",
                    "club" => "@club_official",
                    _ => "@cstv_esports"
                };
            }
            return sb.ToString();
        }

        private static List<SocialFeedPost> ParseDigestPosts(string raw)
        {
            var results = new List<SocialFeedPost>();
            if (string.IsNullOrWhiteSpace(raw)) return results;

            try
            {
                string cleaned = AiEcosystemEngine.StripReasoningBlocks(raw);
                int first = cleaned.IndexOf('{');
                int last = cleaned.LastIndexOf('}');
                if (first < 0 || last <= first) return results;

                using var doc = JsonDocument.Parse(cleaned.Substring(first, last - first + 1));
                if (!doc.RootElement.TryGetProperty("posts", out var postsEl) || postsEl.ValueKind != JsonValueKind.Array)
                    return results;

                string todayStr = LifeStateStore.GetGameDate().ToString("yyyy-MM-dd");
                foreach (var item in postsEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object || results.Count >= 4) continue;
                    string headline = AiEcosystemEngine.StripUnsupportedSymbols(GetStr(item, "headline", "")).Trim();
                    string body = AiEcosystemEngine.StripUnsupportedSymbols(GetStr(item, "body", "")).Trim();
                    if (string.IsNullOrWhiteSpace(headline) && string.IsNullOrWhiteSpace(body)) continue;

                    string cat = GetStr(item, "category", "news").Trim().ToLowerInvariant();
                    if (cat != "news" && cat != "forum" && cat != "player" && cat != "club")
                        cat = "news";

                    string author = AiEcosystemEngine.StripUnsupportedSymbols(GetStr(item, "author", cat == "forum" ? "CSGO吧热帖" : "CSTV 电竞媒评")).Trim();
                    string handle = AiEcosystemEngine.StripUnsupportedSymbols(GetStr(item, "handle", BuildHandle(author, cat))).Trim();
                    if (!handle.StartsWith("@")) handle = "@" + handle;

                    string hashtag = AiEcosystemEngine.StripUnsupportedSymbols(GetStr(item, "hashtag", "")).Trim();
                    if (!string.IsNullOrEmpty(hashtag) && !hashtag.StartsWith("#")) hashtag = "#" + hashtag;

                    var post = new SocialFeedPost
                    {
                        Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                        Date = todayStr,
                        Category = cat,
                        AuthorName = author,
                        Handle = handle,
                        Badge = AiEcosystemEngine.StripUnsupportedSymbols(GetStr(item, "badge", cat == "forum" ? "社区热帖" : "权威媒体")).Trim(),
                        Hashtag = hashtag,
                        Headline = string.IsNullOrWhiteSpace(headline) ? AiEcosystemEngine.Truncate(body, 26) : headline,
                        Body = body,
                        Verdict = GetStr(item, "verdict", "mixed"),
                        Likes = Math.Clamp(GetInt(item, "likes", _rng.Next(450, 4200)), 10, 999999),
                        Reposts = Math.Clamp(GetInt(item, "reposts", _rng.Next(60, 1100)), 0, 999999),
                        IsAi = true
                    };

                    if (item.TryGetProperty("comments", out var cArr) && cArr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var cEl in cArr.EnumerateArray())
                        {
                            if (cEl.ValueKind != JsonValueKind.Object || post.Comments.Count >= 5) continue;
                            string cText = AiEcosystemEngine.StripUnsupportedSymbols(GetStr(cEl, "text", "")).Trim();
                            if (string.IsNullOrWhiteSpace(cText)) continue;
                            string sent = GetStr(cEl, "sentiment", "neu").Trim().ToLowerInvariant();
                            if (sent != "pos" && sent != "neg" && sent != "neu") sent = "neu";
                            post.Comments.Add(new SocialFeedComment
                            {
                                Author = AiEcosystemEngine.StripUnsupportedSymbols(GetStr(cEl, "author", "热心水友")).Trim(),
                                Badge = AiEcosystemEngine.StripUnsupportedSymbols(GetStr(cEl, "badge", "路人")).Trim(),
                                Text = cText,
                                Likes = Math.Clamp(GetInt(cEl, "likes", _rng.Next(20, 520)), 0, 99999),
                                Sentiment = sent
                            });
                        }
                    }

                    results.Add(post);
                }
            }
            catch { }

            return results;
        }

        private static string GetStr(JsonElement el, string name, string fallback)
        {
            if (el.ValueKind == JsonValueKind.Object)
                foreach (var p in el.EnumerateObject())
                    if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
                        return p.Value.GetString() ?? fallback;
            return fallback;
        }

        private static int GetInt(JsonElement el, string name, int fallback)
        {
            if (el.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in el.EnumerateObject())
                {
                    if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                    if (p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out int v)) return v;
                }
            }
            return fallback;
        }
    }
}
