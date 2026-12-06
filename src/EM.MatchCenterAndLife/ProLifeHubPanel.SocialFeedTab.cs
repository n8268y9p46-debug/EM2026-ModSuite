using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// FM / EA FC style Social Media Feed & Esports Trending Tab inside CSTV Tab 2 (sub-mode 1).
    /// Displays media reports, community forum threads, player/club posts, netizen comment sections,
    /// trending hashtags, and AI native-inbox email delivery status.
    /// </summary>
    internal sealed partial class ProLifeHubPanel
    {
        private string _socialFilter = "all"; // all / news / forum / player / club

        public void OpenSocialFeedTab()
        {
            _pressBoardSubMode = 1;
            NativeShellIntegration.OpenCstvHub(2);
        }

        private void RefreshSocialFeedTabIfActive()
        {
            if (NativeShellIntegration.IsInCareerScene() && IsOpen && _activeTab == 2 && _pressBoardSubMode == 1)
                SelectTab(2);
        }

        private void BuildSocialFeedSubTab(Transform body)
        {
            // Left 68%: Filter bar + scrollable FM/EA FC Social Feed with embedded netizen comments
            var left = UiTheme.CreatePanel("SocialLeft", body, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(0.68f, 1), Vector2.zero, new Vector2(-8, 0), rounded: true);
            UiTheme.AddBorderOutline(left.gameObject, UiTheme.AccentIndigo, 1.1f);

            // Top bar: title + AI digest button
            UiTheme.CreateText("SocialTitle", left.transform, "电竞社媒广场 · 权威媒评 & 网友热评", 16f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(0.56f, 1), new Vector2(16, -42), new Vector2(0, -8));

            bool aiReady = AiEcosystemEngine.IsEndpointConfigured && (MatchCenterConfig.AiImmersionLevel?.Value ?? 0) > 0;
            string genLabel = SocialMediaAndNewsModule.IsBusy
                ? "AI 正在撰写社媒热议..."
                : (aiReady ? "AI 生成今日社媒热议 & 发头条邮件" : "未接 AI（不会发新闻邮件）");
            var genBtn = UiTheme.CreateButton("SocialGenBtn", left.transform, genLabel, 12f,
                aiReady && !SocialMediaAndNewsModule.IsBusy ? UiTheme.GetPrimaryAccent() : UiTheme.BgInset,
                aiReady && !SocialMediaAndNewsModule.IsBusy ? Color.white : UiTheme.TextMuted,
                () =>
                {
                    if (SocialMediaAndNewsModule.IsBusy) return;
                    SocialMediaAndNewsModule.GenerateAiSocialDigest(RefreshSocialFeedTabIfActive);
                    RefreshSocialFeedTabIfActive();
                },
                new Vector2(0.56f, 1), new Vector2(1, 1), new Vector2(6, -42), new Vector2(-14, -8), pill: true);
            genBtn.interactable = aiReady && !SocialMediaAndNewsModule.IsBusy;

            // Category filter pills
            (string Key, string Label)[] filters =
            {
                ("all", "全部动态"),
                ("news", "权威媒评"),
                ("forum", "贴吧热议"),
                ("player", "选手动态"),
                ("club", "官微 / 董事会")
            };
            var filterBar = UiTheme.CreateRect("SocialFilterBar", left.transform,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -80), new Vector2(-14, -48));
            float fw = 1f / filters.Length;
            for (int i = 0; i < filters.Length; i++)
            {
                string key = filters[i].Key;
                bool active = string.Equals(_socialFilter, key, StringComparison.OrdinalIgnoreCase);
                UiTheme.CreateButton($"SocFilt_{i}", filterBar.transform, filters[i].Label, 12f,
                    active ? UiTheme.AccentIndigo : UiTheme.BgInset,
                    active ? Color.white : UiTheme.TextSecondary,
                    () => { _socialFilter = key; SelectTab(2); },
                    new Vector2(i * fw, 0), new Vector2((i + 1) * fw, 1),
                    new Vector2(i == 0 ? 0f : 3f, 0f), new Vector2(i == filters.Length - 1 ? 0f : -3f, 0f), pill: true);
            }

            // Status strip
            string statusText = !string.IsNullOrWhiteSpace(SocialMediaAndNewsModule.LastStatus)
                ? SocialMediaAndNewsModule.LastStatus
                : (SocialMediaAndNewsModule.IsAiInboxEmailActive()
                    ? "AI 新闻邮件同步：已开启（发布会 / 董事会 / 热搜头条由 AI 撰写后自动发至游戏原生「邮件」收件箱）。"
                    : "AI 新闻邮件同步：未启用（未接入 AI 或已关闭邮件推送时，绝不会向游戏收件箱发送此类邮件）。");
            UiTheme.CreateText("SocialStatus", left.transform, statusText, 11.5f, UiTheme.TextSecondary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -104), new Vector2(-16, -84));

            // Scrollable feed list
            var scroll = UiTheme.CreateVerticalScroll("SocialFeedScroll", left.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 12), new Vector2(-12, -108),
                out var feedContent, spacing: 10f, pad: 4);
            float cardTextWidth = Mathf.Max(260f, scroll.viewport.rect.width - 44f);

            var allPosts = SocialMediaAndNewsModule.GetPosts();
            var filtered = new List<SocialFeedPost>();
            for (int i = 0; i < allPosts.Count; i++)
            {
                var p = allPosts[i];
                if (p == null) continue;
                if (_socialFilter != "all" && !string.Equals(p.Category, _socialFilter, StringComparison.OrdinalIgnoreCase))
                    continue;
                filtered.Add(p);
            }

            if (filtered.Count == 0)
            {
                var empty = UiTheme.CreatePanel("SocialEmpty", feedContent, UiTheme.BgInset,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.CreateText("T", empty.transform,
                    "当前频道暂无场外动态。\n\n你可以：\n1. 参加一次赛前/赛后新闻发布会、转会特别发布会、董事会例会或选手直播杂谈，报道与网友评论会自动同步到这里；\n2. 接入 AI 后，点击右上角「AI 生成今日社媒热议 & 发头条邮件」，立即生成多视角社媒动态并推送头条新闻到原版收件箱。",
                    13f, UiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(16, 14), new Vector2(-16, -14));
                UiTheme.SetRowHeight(empty.gameObject, 150f);
            }
            else
            {
                for (int i = 0; i < Math.Min(25, filtered.Count); i++)
                {
                    BuildSocialPostCard(feedContent, filtered[i], i, cardTextWidth);
                }
            }
            UiTheme.ForceRebuildLayout(feedContent);
            scroll.verticalNormalizedPosition = 1f;

            // Right 32%: Trending topics + Sentiment pulse + AI Inbox status card
            var right = UiTheme.CreatePanel("SocialRight", body, UiTheme.BgPanel,
                new Vector2(0.68f, 0), new Vector2(1, 1), new Vector2(8, 0), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(right.gameObject, UiTheme.BorderSubtle);

            BuildSocialTrendingSidebar(right.transform, allPosts);
        }

        private void BuildSocialPostCard(Transform parent, SocialFeedPost post, int idx, float textWidth)
        {
            Color accent = post.Category switch
            {
                "forum" => UiTheme.Gold,
                "player" => UiTheme.WinGreen,
                "club" => UiTheme.AccentCyan,
                _ => UiTheme.GetPrimaryAccent()
            };

            var card = UiTheme.CreatePanel($"SocCard_{idx}", parent, UiTheme.BgCard,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(card.gameObject, UiTheme.BorderSubtle);

            // Left category accent stripe
            var stripe = UiTheme.CreatePanel("Stripe", card.transform, accent,
                new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 6), new Vector2(4, -6), rounded: false);
            stripe.raycastTarget = false;

            var sb = new StringBuilder();
            string catLabel = post.Category switch
            {
                "forum" => "<color=#F5B841>[贴吧热议]</color>",
                "player" => "<color=#2FD07C>[选手动态]</color>",
                "club" => "<color=#38BDF8>[官微/高层]</color>",
                _ => "<color=#F43F5E>[权威媒评]</color>"
            };
            string badgePart = string.IsNullOrWhiteSpace(post.Badge) ? "" : $" <color=#9896B8>· {post.Badge}</color>";
            string aiPart = post.IsAi ? " <color=#2FD07C>[AI]</color>" : " <color=#9896B8>[本地]</color>";
            string mailPart = post.SentToInbox ? " <color=#38BDF8>[已投递原生邮件]</color>" : "";
            string hashPart = string.IsNullOrWhiteSpace(post.Hashtag) ? "" : $"  <color=#38BDF8>{post.Hashtag}</color>";

            sb.AppendLine($"{catLabel} <b>{post.AuthorName}</b> <color=#8E8CB8>{post.Handle}</color>{badgePart}  <color=#8E8CB8>{post.Date}</color>{aiPart}{mailPart}");
            sb.AppendLine($"<b><size=14>{post.Headline}</size></b>{hashPart}");
            if (!string.IsNullOrWhiteSpace(post.Body))
                sb.AppendLine(post.Body.Trim());

            string deltaPart = string.IsNullOrWhiteSpace(post.DeltaSummary) ? "" : $"   ·   <color=#F5B841>{post.DeltaSummary}</color>";
            int cCount = post.Comments?.Count ?? 0;
            sb.AppendLine($"<color=#9896B8>赞 {post.Likes:N0}   ·   转发 {post.Reposts:N0}   ·   热评 {cCount}{deltaPart}</color>");

            if (post.Comments != null && post.Comments.Count > 0)
            {
                sb.AppendLine("<color=#7A78A8>—— 网友高赞评论 ——</color>");
                for (int c = 0; c < Math.Min(4, post.Comments.Count); c++)
                {
                    var cm = post.Comments[c];
                    if (cm == null || string.IsNullOrWhiteSpace(cm.Text)) continue;
                    string col = cm.Sentiment == "pos" ? "#2FD07C" : (cm.Sentiment == "neg" ? "#F43F5E" : "#CBD5E1");
                    string cBadge = string.IsNullOrWhiteSpace(cm.Badge) ? "" : $"[{cm.Badge}] ";
                    sb.AppendLine($"<color={col}>|</color> <b>{cm.Author}</b> <color=#8E8CB8>{cBadge}({cm.Likes}赞)</color>：{cm.Text}");
                }
            }

            string contentStr = sb.ToString().TrimEnd();
            var txt = UiTheme.CreateText("Content", card.transform, contentStr, 12.2f, UiTheme.TextPrimary,
                TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 10), new Vector2(-12, -10));
            float h = txt.GetPreferredValues(contentStr, textWidth, 0f).y;
            UiTheme.SetRowHeight(card.gameObject, Mathf.Max(84f, h + 24f));
        }

        private void BuildSocialTrendingSidebar(Transform right, IReadOnlyList<SocialFeedPost> allPosts)
        {
            UiTheme.CreateText("TrendHdr", right, "实时电竞热搜榜", 15f, UiTheme.Gold,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -40), new Vector2(-16, -10));

            // Build top hashtags from recent posts
            var tagCounts = new Dictionary<string, (int Count, int Heat)>(StringComparer.OrdinalIgnoreCase);
            int posCnt = 0, negCnt = 0, neuCnt = 0, inboxCnt = 0;
            for (int i = 0; i < allPosts.Count; i++)
            {
                var p = allPosts[i];
                if (p == null) continue;
                if (p.SentToInbox) inboxCnt++;
                if (string.Equals(p.Verdict, "positive", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.Verdict, "viral", StringComparison.OrdinalIgnoreCase))
                    posCnt++;
                else if (string.Equals(p.Verdict, "negative", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(p.Verdict, "controversial", StringComparison.OrdinalIgnoreCase))
                    negCnt++;
                else
                    neuCnt++;

                if (!string.IsNullOrWhiteSpace(p.Hashtag))
                {
                    if (!tagCounts.TryGetValue(p.Hashtag, out var cur))
                        cur = (0, 0);
                    tagCounts[p.Hashtag] = (cur.Count + 1, cur.Heat + p.Likes + p.Reposts * 2);
                }
            }

            var sortedTags = new List<(string Tag, int Heat)>();
            foreach (var kv in tagCounts)
                sortedTags.Add((kv.Key, kv.Value.Heat));
            sortedTags.Sort((a, b) => b.Heat.CompareTo(a.Heat));

            var trendBox = UiTheme.CreatePanel("TrendBox", right, UiTheme.BgInset,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -240), new Vector2(-14, -46), rounded: true);
            UiTheme.AddBorderOutline(trendBox.gameObject, UiTheme.BorderSubtle);

            var tsb = new StringBuilder();
            if (sortedTags.Count == 0)
            {
                string club = GlobalValues.DataTeam?.Name ?? "本队";
                tsb.AppendLine($"<color=#F43F5E><b>1.</b></color> #{club}新赛季征程  <color=#8E8CB8>待发酵</color>");
                tsb.AppendLine("<color=#F5B841><b>2.</b></color> #VRS世界排名争夺  <color=#8E8CB8>关注中</color>");
                tsb.AppendLine("<color=#38BDF8><b>3.</b></color> #转会期流言观察  <color=#8E8CB8>平静</color>");
                tsb.AppendLine("\n参与发布会、董事会或点击左上角生成 AI 热议后，热搜词条会实时滚动更新。");
            }
            else
            {
                for (int i = 0; i < Math.Min(6, sortedTags.Count); i++)
                {
                    string numCol = i == 0 ? "#F43F5E" : (i == 1 ? "#F5B841" : (i == 2 ? "#38BDF8" : "#9896B8"));
                    tsb.AppendLine($"<color={numCol}><b>{i + 1}.</b></color> {sortedTags[i].Tag}   <color=#8E8CB8>热度 {sortedTags[i].Heat:N0}</color>");
                }
            }
            UiTheme.CreateText("TrendTxt", trendBox.transform, tsb.ToString().TrimEnd(), 12.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 10), new Vector2(-12, -10));

            // Sentiment summary box
            var pulseBox = UiTheme.CreatePanel("PulseBox", right, UiTheme.BgInset,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -372), new Vector2(-14, -252), rounded: true);
            UiTheme.AddBorderOutline(pulseBox.gameObject, UiTheme.BorderSubtle);

            string pulseStr =
                $"<b>俱乐部舆论风向</b>\n" +
                $"累计社媒帖子：<b>{allPosts.Count}</b> 条  |  已发原生邮件：<b>{inboxCnt}</b> 封\n" +
                $"<color=#2FD07C>正面/爆火：{posCnt}</color>   ·   <color=#CBD5E1>中性：{neuCnt}</color>   ·   <color=#F43F5E>争议/负面：{negCnt}</color>";
            UiTheme.CreateText("PulseTxt", pulseBox.transform, pulseStr, 12.2f, UiTheme.TextPrimary,
                TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 10), new Vector2(-12, -10));

            // Native Inbox AI email rule & quick toggle card
            var mailBox = UiTheme.CreatePanel("MailSyncBox", right, UiTheme.BgInset,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 14), new Vector2(-14, -384), rounded: true);
            UiTheme.AddBorderOutline(mailBox.gameObject, UiTheme.BorderSubtle);

            bool mailCfgOn = MatchCenterConfig.EnableAiSocialInboxEmails.Value;
            bool aiConnected = AiEcosystemEngine.IsEndpointConfigured && (MatchCenterConfig.AiImmersionLevel?.Value ?? 0) > 0;
            string mailStateLine = !aiConnected
                ? "<color=#F5B841>当前未接 AI：默认不会发送新闻邮件</color>"
                : (mailCfgOn ? "<color=#2FD07C>已开启：AI 报道将自动送达原版收件箱</color>" : "<color=#9896B8>已手动关闭收件箱邮件投递</color>");

            UiTheme.CreateText("MailInfo", mailBox.transform,
                $"<b>原版收件箱新闻同步</b>\n{mailStateLine}\n\n" +
                "· 接了 AI 时：发布会、特别发布会、董事会决议与热搜头条会自动写入游戏原生「邮件」收件箱（含网友高赞评论）。\n" +
                "· 没接 AI 时：默认绝不发此类邮件，避免打扰收件箱。",
                12f, UiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 54), new Vector2(-12, -10));

            UiTheme.CreateButton("ToggleSocialMail", mailBox.transform,
                mailCfgOn ? "AI 新闻投递收件箱：已开启（点此关闭）" : "AI 新闻投递收件箱：已关闭（点此开启）",
                11.8f, mailCfgOn ? new Color(0.14f, 0.44f, 0.36f, 0.96f) : UiTheme.BgCard, Color.white,
                () =>
                {
                    MatchCenterConfig.EnableAiSocialInboxEmails.Value = !MatchCenterConfig.EnableAiSocialInboxEmails.Value;
                    SelectTab(2);
                },
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(12, 12), new Vector2(-12, 46), pill: true);
        }
    }
}
