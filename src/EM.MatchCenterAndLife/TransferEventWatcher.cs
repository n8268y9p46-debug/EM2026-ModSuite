using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// Watches accepted transfer/loan/contract events from both the game's email stream and
    /// live squad changes, records them into the club activity log on the main thread, and feeds
    /// them to the AI press-conference question generator as high-priority material.
    /// </summary>
    internal static class TransferEventWatcher
    {
        private const int MaxSeenEmailKeys = 400;

        private static bool _subscribed;
        private static Il2CppSystem.Action<DataEmail> _emailHandler;
        private static float _pollTimer;
        private static CareerIdentity _lastPolledCareer;
        private static string _lastSquadSig = "";
        private static int _lastSquadQuickHash;
        private static string _lastAcademyTeamId = "";
        private static readonly HashSet<string> _lastAcademyIds = new(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> _recentAcademyEvents = new();
        private static int _lastBudget;
        private static int _lastScannedEmailCount = -1;
        private static IntPtr _lastNewestEmailPtr;
        private static readonly HashSet<string> _seenEmailKeys = new(StringComparer.Ordinal);
        private static readonly Queue<string> _seenEmailOrder = new();
        private static bool _emailPrimed;

        public static void Tick(float dt)
        {
            EnsureEmailSubscription();
            _pollTimer -= dt;
            if (_pollTimer > 0f) return;
            _pollTimer = 2f;

            if (!NativeShellIntegration.IsInCareerScene()) return;
            ScanRecentEmails();
            if (LadderPugMatchModule.HasActivePugMatch) return;
            try { PollSquadAndBudget(); } catch { }
        }

        private static void EnsureEmailSubscription()
        {
            if (_subscribed) return;
            try
            {
                _emailHandler = (Il2CppSystem.Action<DataEmail>)OnNewEmailReceived;
                DataEmails.add_OnNewEmailReceived(_emailHandler);
                _subscribed = true;
            }
            catch { }
        }

        /// <summary>
        /// NOTE: ContractEngine.NextDay() runs on a UniTask ThreadPool worker thread!
        /// Never touch Unity APIs or LifeStateStore directly here — marshal onto the main thread.
        /// </summary>
        private static void OnNewEmailReceived(DataEmail email)
        {
            if (email == null) return;
            AiEcosystemEngine.QueueMainThread(() =>
            {
                try
                {
                    if (email == null || !NativeShellIntegration.IsInCareerScene()) return;
                    string key = BuildEmailKey(email);
                    if (!TrackSeenEmailKey(key)) return;
                    if (!IsTransferRelatedEmail(email)) return;

                    string summary = SummarizeEmail(email);
                    if (string.IsNullOrWhiteSpace(summary)) return;
                    PressConferenceModule.NotifyTransferEvent(summary);
                    RecordEvent("邮件", summary);
                }
                catch { }
            });
        }

        private static string BuildEmailKey(DataEmail email)
        {
            string subject = email.Subject ?? "";
            string body = email.Body ?? "";
            long ticks = 0;
            try { ticks = email.Date.Ticks; } catch { }
            string prefix = body.Length > 48 ? body.Substring(0, 48) : body;
            return $"{subject}|{ticks}|{prefix}";
        }

        private static bool TrackSeenEmailKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            if (!_seenEmailKeys.Add(key)) return false;
            _seenEmailOrder.Enqueue(key);
            while (_seenEmailOrder.Count > MaxSeenEmailKeys)
            {
                string oldest = _seenEmailOrder.Dequeue();
                _seenEmailKeys.Remove(oldest);
            }
            return true;
        }

        private static void ScanRecentEmails()
        {
            try
            {
                var list = DataEmails.Emails;
                if (list == null || list.Count == 0) return;

                int total = list.Count;
                var newest = list.get_Item(total - 1) ?? list.get_Item(0);
                IntPtr newestPtr = newest != null ? newest.Pointer : IntPtr.Zero;

                // O(1) zero-allocation skip when inbox count and newest email pointer are unchanged!
                if (_emailPrimed && total == _lastScannedEmailCount && newestPtr == _lastNewestEmailPtr)
                    return;

                _lastScannedEmailCount = total;
                _lastNewestEmailPtr = newestPtr;

                bool firstScan = !_emailPrimed;
                string bestSummary = null;
                long bestTicks = long.MinValue;

                // On first prime, only inspect up to the latest 40 emails (not all 500!); on subsequent changes, latest 16
                int maxCheck = firstScan ? 40 : 16;
                int startIdx = Math.Max(0, total - maxCheck);
                for (int i = startIdx; i < total; i++)
                {
                    var email = list.get_Item(i);
                    if (email == null) continue;
                    string key = BuildEmailKey(email);
                    if (!TrackSeenEmailKey(key)) continue;
                    if (!IsTransferRelatedEmail(email)) continue;

                    string summary = SummarizeEmail(email);
                    if (string.IsNullOrWhiteSpace(summary)) continue;

                    if (firstScan)
                    {
                        long ticks = 0;
                        try { ticks = email.Date.Ticks; } catch { }
                        if (ticks >= bestTicks)
                        {
                            bestTicks = ticks;
                            bestSummary = summary;
                        }
                    }
                    else
                    {
                        PressConferenceModule.NotifyTransferEvent(summary);
                        RecordEvent("邮件", summary);
                    }
                }

                // Also check head slice (0..8) in case DataEmails prepends newest at index 0
                int headEnd = Math.Min(startIdx, 8);
                for (int i = 0; i < headEnd; i++)
                {
                    var email = list.get_Item(i);
                    if (email == null) continue;
                    string key = BuildEmailKey(email);
                    if (!TrackSeenEmailKey(key)) continue;
                    if (!IsTransferRelatedEmail(email)) continue;
                    string summary = SummarizeEmail(email);
                    if (string.IsNullOrWhiteSpace(summary)) continue;
                    if (!firstScan)
                    {
                        PressConferenceModule.NotifyTransferEvent(summary);
                        RecordEvent("邮件", summary);
                    }
                }

                if (firstScan && !string.IsNullOrEmpty(bestSummary))
                {
                    PressConferenceModule.NotifyTransferEvent(bestSummary);
                    RecordEvent("邮件", bestSummary);
                }
                _emailPrimed = true;
            }
            catch { }
        }

        private static bool LooksLikeTransferOrContract(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string[] keys =
            {
                "租借", "转会", "求购", "转会报价", "租借报价", "续约", "解约", "买断", "违约金", "加盟", "离队", "挂牌",
                "transfer offer", "loan offer", "contract offer", "contract renewal", "buyout", "free agent", "loan deal"
            };
            for (int i = 0; i < keys.Length; i++)
                if (text.IndexOf(keys[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static void PollSquadAndBudget()
        {
            var team = GlobalValues.DataTeam;
            if (team == null) return;

            var curCareer = LifeStateStore.GetCurrentCareerIdentity();
            int budget = team.OperationalBudget + team.TransferBudget;

            // Fast rolling integer hash check: zero HashSet / StringBuilder / Split allocations when squad is unchanged!
            int quickHash = 17;
            try
            {
                var ms = team.MainSquad;
                if (ms != null)
                {
                    int mc = ms.Count;
                    quickHash = quickHash * 31 + mc;
                    for (int i = 0; i < mc; i++)
                    {
                        string pid = ms.get_Item(i);
                        if (!string.IsNullOrEmpty(pid) && !pid.StartsWith("hull_pug", StringComparison.OrdinalIgnoreCase))
                            quickHash = quickHash * 31 + StringComparer.OrdinalIgnoreCase.GetHashCode(pid);
                    }
                }
                var fs = team.FullSquad;
                if (fs != null)
                {
                    int fc = fs.Count;
                    quickHash = quickHash * 31 + fc;
                    for (int i = 0; i < fc; i++)
                    {
                        string pid = fs.get_Item(i);
                        if (!string.IsNullOrEmpty(pid) && !pid.StartsWith("hull_pug", StringComparison.OrdinalIgnoreCase))
                            quickHash = quickHash * 31 + StringComparer.OrdinalIgnoreCase.GetHashCode(pid);
                    }
                }
                var acadQuick = AiEcosystemEngine.FindUserAcademyTeam();
                if (acadQuick != null)
                {
                    quickHash = quickHash * 31 + StringComparer.OrdinalIgnoreCase.GetHashCode(acadQuick.Id ?? "");
                    var afs = acadQuick.FullSquad;
                    if (afs != null)
                    {
                        int afc = afs.Count;
                        quickHash = quickHash * 31 + afc;
                        for (int i = 0; i < afc; i++)
                        {
                            string pid = afs.get_Item(i);
                            if (!string.IsNullOrEmpty(pid))
                                quickHash = quickHash * 31 + StringComparer.OrdinalIgnoreCase.GetHashCode(pid);
                        }
                    }
                }
            }
            catch { }

            if (!string.IsNullOrEmpty(_lastSquadSig) && curCareer.Equals(_lastPolledCareer) && quickHash == _lastSquadQuickHash)
            {
                _lastBudget = budget;
                return;
            }

            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sig = new StringBuilder();
            var acadTeam = AiEcosystemEngine.FindUserAcademyTeam();
            string acadId = acadTeam?.Id ?? "";
            string acadName = acadTeam?.Name ?? "青训队";
            var curAcadIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (team.MainSquad != null)
                    for (int i = 0; i < team.MainSquad.Count; i++)
                        AddPlayerId(ids, sig, team.MainSquad.get_Item(i));
                if (team.FullSquad != null)
                    for (int i = 0; i < team.FullSquad.Count; i++)
                        AddPlayerId(ids, sig, team.FullSquad.get_Item(i));
                if (acadTeam?.FullSquad != null)
                    for (int i = 0; i < acadTeam.FullSquad.Count; i++)
                    {
                        string apid = acadTeam.FullSquad.get_Item(i);
                        if (!string.IsNullOrEmpty(apid)) curAcadIds.Add(apid);
                    }
            }
            catch { }

            string signature = sig.ToString();

            // Re-prime whenever first entering a career or switching between saves/teams.
            if (string.IsNullOrEmpty(_lastSquadSig) || !curCareer.Equals(_lastPolledCareer))
            {
                _lastPolledCareer = curCareer;
                _lastSquadSig = signature;
                _lastSquadQuickHash = quickHash;
                _lastAcademyTeamId = acadId;
                _lastAcademyIds.Clear();
                foreach (var aid in curAcadIds) _lastAcademyIds.Add(aid);
                _lastBudget = budget;
                return;
            }

            string myClub = team.Name ?? "本队";
            if (string.IsNullOrEmpty(_lastAcademyTeamId) && !string.IsNullOrEmpty(acadId))
            {
                string msg = $"【青训建队】俱乐部 {myClub} 正式组建青训队（青年队）{acadName}！";
                RecordAcademyEvent(msg);
                PressConferenceModule.NotifyTransferEvent(msg);
                RecordEvent("青训", msg);
            }

            var oldIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] oldParts = _lastSquadSig.Split('|');
            for (int i = 0; i < oldParts.Length; i++)
                if (!string.IsNullOrEmpty(oldParts[i])) oldIds.Add(oldParts[i]);

            var added = new List<string>();
            var removed = new List<string>();
            foreach (var id in ids) if (!oldIds.Contains(id)) added.Add(id);
            foreach (var id in oldIds) if (!ids.Contains(id)) removed.Add(id);

            if (added.Count > 0 || removed.Count > 0)
            {
                long delta = (long)budget - _lastBudget;
                string budgetNote = delta > 0
                    ? $"当日俱乐部总预算净变动 +${delta:N0}"
                    : (delta < 0 ? $"当日俱乐部总预算净变动 -${Math.Abs(delta):N0}" : "当日总预算净变动 $0");
                for (int i = 0; i < added.Count; i++)
                {
                    string pid = added[i];
                    if (_lastAcademyIds.Contains(pid))
                    {
                        string msg = $"【青训提拔】{PlayerName(pid)} 从青训队（青年队）{acadName} 提拔升入一线队 {myClub}！";
                        RecordAcademyEvent(msg);
                        PressConferenceModule.NotifyTransferEvent(msg);
                        RecordEvent("青训", msg);
                    }
                    else
                    {
                        string msg = $"【我方引援/入队】{PlayerName(pid)} 加入本队 {myClub}（{budgetNote}；当前总预算 ${budget:N0}）";
                        PressConferenceModule.NotifyTransferEvent(msg);
                        RecordEvent("阵容", msg);
                    }
                }
                for (int i = 0; i < removed.Count; i++)
                {
                    string pid = removed[i];
                    bool movedToAcademy = !string.IsNullOrEmpty(acadId) &&
                        (curAcadIds.Contains(pid) || string.Equals(DataPlayers.Get(pid)?.TeamId ?? "", acadId, StringComparison.OrdinalIgnoreCase));
                    if (movedToAcademy)
                    {
                        string msg = $"【下放青训队】{PlayerName(pid)} 从一线队 {myClub} 下放至青训队（青年队）{acadName} 锻炼！";
                        RecordAcademyEvent(msg);
                        PressConferenceModule.NotifyTransferEvent(msg);
                        RecordEvent("青训", msg);
                    }
                    else
                    {
                        string dest = ResolvePlayerCurrentClubName(pid, team.Id);
                        string destNote = string.IsNullOrEmpty(dest) ? "成为自由人" : $"转投 {dest}";
                        string msg = $"【我方离队/转出】{PlayerName(pid)} 离开本队 {myClub}（{destNote}；{budgetNote}；当前总预算 ${budget:N0}）";
                        PressConferenceModule.NotifyTransferEvent(msg);
                        RecordEvent("阵容", msg);
                    }
                }
            }

            _lastSquadSig = signature;
            _lastSquadQuickHash = quickHash;
            _lastAcademyTeamId = acadId;
            _lastAcademyIds.Clear();
            foreach (var aid in curAcadIds) _lastAcademyIds.Add(aid);
            _lastBudget = budget;
        }

        private static void AddPlayerId(HashSet<string> ids, StringBuilder sig, string id)
        {
            if (string.IsNullOrEmpty(id) || id.StartsWith("hull_pug", StringComparison.OrdinalIgnoreCase) || !ids.Add(id))
                return;
            if (sig.Length > 0) sig.Append('|');
            sig.Append(id);
        }

        public static bool IsTransferRelatedEmail(DataEmail email)
        {
            if (email == null) return false;
            if (IsSupportedOffer(email)) return true;
            // Never loop our own AI-delivered news/social inbox emails back into transfer event logs.
            try
            {
                string subj = email.Subject ?? "";
                if (email.Author != null && email.Author.Type == EmailAuthorType.News &&
                    (subj.StartsWith("[CSTV", StringComparison.Ordinal) ||
                     subj.StartsWith("[热搜", StringComparison.Ordinal) ||
                     subj.StartsWith("[社媒", StringComparison.Ordinal) ||
                     subj.StartsWith("[发布会", StringComparison.Ordinal)))
                    return false;
            }
            catch { }
            return LooksLikeTransferOrContract((email.Subject ?? "") + "\n" + (email.Body ?? ""));
        }

        public sealed class StructuredOfferContext
        {
            public bool HasStructuredOffer;
            public string DirectionTag = "";
            public string PlayerClubName = "";
            public string CounterpartyClubName = "";
            public string EmailSender = "";
            public string DealType = "";
            public string TargetPerson = "";
            public string TargetOwnership = "";
            public string MoneyTerms = "";
            public string ActionMeaning = "";
            public string RawEmailSummary = "";

            public string ToPromptBlock()
            {
                var sb = new StringBuilder();
                if (!string.IsNullOrEmpty(DirectionTag))
                    sb.AppendLine($"交易方向（严格以本字段为准）: {DirectionTag}");
                if (!string.IsNullOrEmpty(PlayerClubName))
                    sb.AppendLine($"玩家俱乐部（我方）: {PlayerClubName}");
                if (!string.IsNullOrEmpty(CounterpartyClubName))
                    sb.AppendLine($"交易对方俱乐部: {CounterpartyClubName}");
                if (!string.IsNullOrEmpty(EmailSender))
                    sb.AppendLine($"邮件发件方（邮件正文中的“我们/我方”指代此发件方，不是玩家俱乐部）: {EmailSender}");
                if (!string.IsNullOrEmpty(DealType))
                    sb.AppendLine($"交易性质: {DealType}");
                if (!string.IsNullOrEmpty(TargetPerson))
                    sb.AppendLine($"涉及人员: {TargetPerson}");
                if (!string.IsNullOrEmpty(TargetOwnership))
                    sb.AppendLine($"人员当前归属: {TargetOwnership}");
                if (!string.IsNullOrEmpty(MoneyTerms))
                    sb.AppendLine($"报价与轮次详情: {MoneyTerms}");
                if (!string.IsNullOrEmpty(ActionMeaning))
                    sb.AppendLine($"当前可执行操作含义: {ActionMeaning}");
                if (!string.IsNullOrEmpty(RawEmailSummary))
                    sb.AppendLine($"原始邮件正文（仅作对方语气参考，注意发件人第一人称视角）: {RawEmailSummary}");
                return sb.ToString().Trim();
            }
        }

        private static bool _sellOnBridgeResolved;
        private static System.Reflection.MethodInfo _sellOnIsEnabledMethod;
        private static System.Reflection.MethodInfo _sellOnFormatOfferMethod;

        private static void EnsureSellOnBridgeResolved()
        {
            if (_sellOnBridgeResolved) return;
            _sellOnBridgeResolved = true;
            try
            {
                var apiType = Type.GetType("EM.SellOnClauses.SellOnBridgeApi, HullSellOnClauses", throwOnError: false);
                if (apiType != null)
                {
                    _sellOnIsEnabledMethod = apiType.GetMethod("IsEnabled", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    _sellOnFormatOfferMethod = apiType.GetMethod("FormatOfferSellOnBrief", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                }
            }
            catch { }
        }

        public static bool IsSellOnModActive()
        {
            EnsureSellOnBridgeResolved();
            if (_sellOnIsEnabledMethod == null) return false;
            try { return _sellOnIsEnabledMethod.Invoke(null, null) is bool b && b; }
            catch { return false; }
        }

        public static string TryGetSellOnOfferBrief(string offerId, string playerId, string buyerTeamId, string sellerTeamId)
        {
            EnsureSellOnBridgeResolved();
            if (_sellOnFormatOfferMethod == null) return "";
            try
            {
                return _sellOnFormatOfferMethod.Invoke(null, new object[] { offerId ?? "", playerId ?? "", buyerTeamId ?? "", sellerTeamId ?? "" }) as string ?? "";
            }
            catch { return ""; }
        }

        public static string BuildCounterOfferBodyNote(DataEmail email)
        {
            if (email == null || email.Content == null) return null;
            try
            {
                var toc = email.Content.TryCast<TransferOfferContent>();
                var offer = toc?.ContractData;
                if (offer == null || offer.CounterOffer <= 0) return null;

                string myTeamId = GlobalValues.TeamId ?? "";
                if (string.IsNullOrEmpty(myTeamId)) return null;

                bool weAreBuyer = string.Equals(offer.TeamInput ?? "", myTeamId, StringComparison.OrdinalIgnoreCase);
                bool weAreSeller = string.Equals(offer.TeamOutput ?? "", myTeamId, StringComparison.OrdinalIgnoreCase);

                string rejectedPart = offer.TransferPrice > 0
                    ? (weAreSeller ? $"（我方上一轮被拒要价：${offer.TransferPrice:N0}；点击下方「修改」可查看或调整）" : $"（我方上一轮被拒出价：${offer.TransferPrice:N0}；点击下方「修改」可查看或调整）")
                    : "（点击下方「修改」可查看或调整）";

                if (weAreSeller && !weAreBuyer)
                    return $"<color=#F5B841>【对方最新还价】对方目前可接受的报价为 ${offer.CounterOffer:N0}</color>{rejectedPart}";
                if (weAreBuyer && !weAreSeller)
                    return $"<color=#F5B841>【对方最新还价】对方目前开出的要价为 ${offer.CounterOffer:N0}</color>{rejectedPart}";
            }
            catch { }
            return null;
        }

        public static StructuredOfferContext ExtractOfferContext(DataEmail email)
        {
            var ctx = new StructuredOfferContext();
            if (email == null) return ctx;

            string myTeamId = GlobalValues.TeamId ?? "";
            string myClubName = GlobalValues.DataTeam?.Name ?? "本队";
            ctx.PlayerClubName = myClubName;

            string rawBody = (email.Body ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            string rawSubject = (email.Subject ?? "").Trim();
            ctx.RawEmailSummary = AiEcosystemEngine.Truncate(
                string.IsNullOrEmpty(rawSubject) ? rawBody : (rawSubject + "：" + rawBody), 260);

            // Sender info
            try
            {
                var author = email.Author;
                if (author != null)
                {
                    string authorName = author.Name ?? "";
                    if (string.IsNullOrWhiteSpace(authorName) && author.Type == EmailAuthorType.Team && !string.IsNullOrEmpty(author.AuthorId))
                        authorName = SafeTeamName(author.AuthorId);
                    ctx.EmailSender = string.IsNullOrWhiteSpace(authorName)
                        ? author.Type.ToString()
                        : $"{authorName} ({author.Type})";
                }
            }
            catch { }

            // Extract strongly-typed ContractOffer from TransferOfferContent if present
            ContractOffer offer = null;
            try
            {
                var toc = email.Content != null ? email.Content.TryCast<TransferOfferContent>() : null;
                offer = toc?.ContractData;
            }
            catch { }

            if (offer != null)
            {
                ctx.HasStructuredOffer = true;
                string buyerId = offer.TeamInput ?? "";
                string sellerId = offer.TeamOutput ?? "";
                string buyerName = SafeTeamName(buyerId);
                string sellerName = string.IsNullOrEmpty(sellerId) ? "自由球员市场" : SafeTeamName(sellerId);

                bool weAreBuyer = !string.IsNullOrEmpty(myTeamId) && string.Equals(buyerId, myTeamId, StringComparison.OrdinalIgnoreCase);
                bool weAreSeller = !string.IsNullOrEmpty(myTeamId) && string.Equals(sellerId, myTeamId, StringComparison.OrdinalIgnoreCase);
                bool isLoan = offer.TypeContract == TypeContract.LOAN;
                bool isStaff = offer.IsStaffDeal;
                string personKind = isStaff ? "职员" : "选手";

                string dealVerb = isLoan ? "租借" : "永久转会";
                string loanMonths = "";
                if (isLoan)
                {
                    int m = offer.LoanDuration;
                    try { int cm = offer.GetLoanDurationMonths(); if (cm > 0) m = cm; } catch { }
                    if (m > 0) loanMonths = $"（租期 {m} 个月）";
                }
                string destTag = offer.ToAcademy ? " -> 青训队" : "";
                ctx.DealType = $"{(isStaff ? "职员" : "选手")}{dealVerb}{loanMonths}{destTag}";

                if (weAreBuyer && weAreSeller)
                {
                    ctx.DirectionTag = $"【队内续约】玩家俱乐部 {myClubName} 与队内{personKind}协商续约";
                    ctx.CounterpartyClubName = "无（队内续约）";
                }
                else if (weAreSeller && !weAreBuyer)
                {
                    ctx.DirectionTag = isLoan
                        ? $"【对方求租我方{personKind}】买方/租入方是 {buyerName}，我方 {myClubName} 是卖方/出借方！（不要把对方当卖方，也不要说我方出价/超出我方预算）"
                        : $"【对方求购我方{personKind}】买方是 {buyerName}，我方 {myClubName} 是卖方！（我方决定卖不卖或要价多少，不是我方去买人）";
                    ctx.CounterpartyClubName = buyerName;
                }
                else if (weAreBuyer && !weAreSeller)
                {
                    if (string.IsNullOrEmpty(sellerId))
                    {
                        ctx.DirectionTag = $"【我方签约自由人】我方 {myClubName} 正在尝试签下自由{personKind}";
                        ctx.CounterpartyClubName = "自由球员/经纪人";
                    }
                    else
                    {
                        ctx.DirectionTag = isLoan
                            ? $"【我方求租对方{personKind}】我方 {myClubName} 是租入方，对方 {sellerName} 是出借方！"
                            : $"【我方求购对方{personKind}】我方 {myClubName} 是买方，对方 {sellerName} 是卖方！";
                        ctx.CounterpartyClubName = sellerName;
                    }
                }
                else
                {
                    ctx.DirectionTag = $"第三方转会动态：{sellerName} -> {buyerName}（{dealVerb}）";
                    ctx.CounterpartyClubName = $"{sellerName} / {buyerName}";
                }

                // Target person details
                try
                {
                    var u = offer.User;
                    string nick = u?.Nick ?? PlayerName(offer.UserId);
                    var dp = !string.IsNullOrEmpty(offer.UserId) ? DataPlayers.Get(offer.UserId) : null;
                    string ownerClubId = dp?.TeamId ?? u?.TeamId ?? "";
                    bool belongsToUs = !string.IsNullOrEmpty(myTeamId) && string.Equals(ownerClubId, myTeamId, StringComparison.OrdinalIgnoreCase);

                    var personSb = new StringBuilder();
                    personSb.Append(nick);
                    if (u != null)
                    {
                        personSb.Append($"（{personKind}");
                        if (u.Age > 0) personSb.Append($", {u.Age}岁");
                        if (u.Rating > 0) personSb.Append($", 评分 {u.Rating:0.0}");
                        if (dp != null)
                        {
                            string roleStr = !string.IsNullOrWhiteSpace(dp.RawRole) ? dp.RawRole : dp.MainRole.ToString();
                            if (!string.IsNullOrWhiteSpace(roleStr)) personSb.Append($", 位置 {roleStr}");
                            if (dp.IsIGL) personSb.Append(", IGL指挥");
                        }
                        if (u.TransferCost > 0) personSb.Append($", 参考身价 ${u.TransferCost:N0}");
                        if (u.Salary > 0) personSb.Append($", 当前薪资 ${u.Salary:N0}");
                        personSb.Append("）");
                    }
                    ctx.TargetPerson = personSb.ToString();

                    if (belongsToUs)
                    {
                        bool onBench = false;
                        try { onBench = dp != null && GlobalValues.DataTeam != null && DataPlayer.IsOnBench(GlobalValues.DataTeam, dp); } catch { }
                        ctx.TargetOwnership = $"目前属于玩家俱乐部 {myClubName}（{(onBench ? "替补席" : "主力阵容")}）";
                    }
                    else if (!string.IsNullOrEmpty(ownerClubId))
                    {
                        ctx.TargetOwnership = $"目前属于对方俱乐部 {SafeTeamName(ownerClubId)}（非我方队员）";
                    }
                    else
                    {
                        ctx.TargetOwnership = "目前为自由球员（无所属俱乐部）";
                    }
                }
                catch { }

                // Money & negotiation round
                // Vanilla game quirk: when CounterOffer > 0, TransferPrice holds the previous REJECTED price
                // proposed by the player, whereas CounterOffer holds the counterparty's ACTUAL new counter-offer!
                var terms = new List<string>();
                if (offer.CounterOffer > 0)
                {
                    if (weAreSeller && !weAreBuyer)
                    {
                        terms.Add($"对方最新还价（当前实际报价） ${offer.CounterOffer:N0}");
                        if (offer.TransferPrice > 0)
                            terms.Add($"我方被拒的上一轮要价 ${offer.TransferPrice:N0}");
                    }
                    else if (weAreBuyer && !weAreSeller)
                    {
                        terms.Add($"对方最新还价（当前对方要价） ${offer.CounterOffer:N0}");
                        if (offer.TransferPrice > 0)
                            terms.Add($"我方被拒的上一轮出价 ${offer.TransferPrice:N0}");
                    }
                    else
                    {
                        terms.Add($"当前还价金额 ${offer.CounterOffer:N0}");
                        if (offer.TransferPrice > 0)
                            terms.Add($"上一轮被拒价格 ${offer.TransferPrice:N0}");
                    }
                    if (offer.PrevTransferPrice > 0 && offer.PrevTransferPrice != offer.TransferPrice && offer.PrevTransferPrice != offer.CounterOffer)
                        terms.Add($"更早轮次报价 ${offer.PrevTransferPrice:N0}");
                }
                else
                {
                    if (offer.TransferPrice > 0) terms.Add($"当前报价/转会费 ${offer.TransferPrice:N0}");
                    if (offer.PrevTransferPrice > 0 && offer.PrevTransferPrice != offer.TransferPrice)
                        terms.Add($"上一轮报价 ${offer.PrevTransferPrice:N0}");
                }
                if (offer.ListedPriceAtOffer > 0) terms.Add($"挂牌参考价 ${offer.ListedPriceAtOffer:N0}");
                if (offer.Salary > 0) terms.Add($"合同薪资报价 ${offer.Salary:N0}");
                if (offer.RoundNumber > 0) terms.Add($"第 {offer.RoundNumber} 轮谈判");
                string sellOnBrief = TryGetSellOnOfferBrief(offer.Id, offer.UserId, offer.TeamInput, offer.TeamOutput);
                if (!string.IsNullOrWhiteSpace(sellOnBrief)) terms.Add(sellOnBrief);
                ctx.MoneyTerms = terms.Count > 0 ? string.Join(" | ", terms) : "未列明具体金额";

                // Action meanings
                var actions = GetTransferActions(email);
                if (actions != null)
                {
                    var cs = actions.GetConfirmState();
                    var xs = actions.GetCancelState();
                    string confirmDesc = IsAvailable(cs)
                        ? $"ACCEPT = 执行【{(string.IsNullOrWhiteSpace(cs.Text) ? "同意/确认" : cs.Text)}】"
                        : "ACCEPT = 当前不可执行";
                    string cancelDesc = IsAvailable(xs)
                        ? $"REJECT = 执行【{(string.IsNullOrWhiteSpace(xs.Text) ? "拒绝/取消" : xs.Text)}】"
                        : "REJECT = 当前不可执行";
                    ctx.ActionMeaning = $"{confirmDesc}；{cancelDesc}";
                }
                return ctx;
            }

            // Fallback heuristic when email has no TransferOfferContent (e.g. narrative transfer email / news)
            var matchedOwn = FindMentionedUserPlayers(rawSubject + " " + rawBody);
            if (matchedOwn.Count > 0)
            {
                ctx.TargetPerson = string.Join("、", matchedOwn);
                ctx.TargetOwnership = $"邮件中提到的 {ctx.TargetPerson} 属于玩家俱乐部 {myClubName}（我方队员）";
                ctx.DirectionTag = $"涉及我方队员（{ctx.TargetPerson}）的转会/合约邮件（发件方：{ctx.EmailSender}，请注意对方视角）";
            }
            else
            {
                ctx.DirectionTag = $"俱乐部转会/合约邮件（发件方：{ctx.EmailSender}，邮件中未命中本队现役球员，可能为外部引援或圈内动态）";
            }
            return ctx;
        }

        private static List<string> FindMentionedUserPlayers(string text)
        {
            var hits = new List<string>();
            if (string.IsNullOrWhiteSpace(text)) return hits;
            try
            {
                var mine = ProLifeEngine.GetUserPlayers();
                for (int i = 0; i < mine.Count; i++)
                {
                    var p = mine[i];
                    if (p == null || string.IsNullOrWhiteSpace(p.Nick) || p.Nick.Length < 2) continue;
                    if (text.IndexOf(p.Nick, StringComparison.OrdinalIgnoreCase) >= 0)
                        hits.Add(p.Nick);
                }
            }
            catch { }
            return hits;
        }

        private static string SafeTeamName(string teamId)
        {
            if (string.IsNullOrWhiteSpace(teamId)) return "未知俱乐部";
            try
            {
                var t = DataTeams.Get(teamId);
                if (t != null && !string.IsNullOrWhiteSpace(t.Name)) return t.Name;
            }
            catch { }
            return teamId;
        }

        private static string ResolvePlayerCurrentClubName(string playerId, string excludeTeamId)
        {
            try
            {
                var p = DataPlayers.Get(playerId);
                if (p == null || string.IsNullOrWhiteSpace(p.TeamId)) return "";
                if (string.Equals(p.TeamId, excludeTeamId, StringComparison.OrdinalIgnoreCase)) return "";
                return SafeTeamName(p.TeamId);
            }
            catch { return ""; }
        }

        public static string SummarizeEmail(DataEmail email)
        {
            if (email == null) return "";
            var ctx = ExtractOfferContext(email);
            if (ctx.HasStructuredOffer)
            {
                string shortDir = ctx.DirectionTag;
                int sep = shortDir.IndexOf('！');
                if (sep > 0) shortDir = shortDir.Substring(0, sep);
                string core = $"{shortDir} | {ctx.TargetPerson} | {ctx.MoneyTerms}";
                return AiEcosystemEngine.Truncate(core, 220);
            }
            string prefix = !string.IsNullOrEmpty(ctx.EmailSender) ? $"[发件:{ctx.EmailSender}] " : "";
            return AiEcosystemEngine.Truncate(
                prefix + (email.Subject ?? "") + "：" + (email.Body ?? "").Replace("\r", " ").Replace("\n", " ").Trim(), 200);
        }

        public static string GetLatestTransferEmailSummary()
        {
            try
            {
                var list = DataEmails.Emails;
                if (list == null) return "";
                string bestSummary = "";
                long bestTicks = long.MinValue;
                for (int i = 0; i < list.Count; i++)
                {
                    var email = list.get_Item(i);
                    if (email == null || !IsTransferRelatedEmail(email)) continue;
                    long ticks = 0;
                    try { ticks = email.Date.Ticks; } catch { }
                    if (ticks >= bestTicks)
                    {
                        bestTicks = ticks;
                        bestSummary = SummarizeEmail(email);
                    }
                }
                return bestSummary;
            }
            catch { return ""; }
        }

        public static bool TryGetLatestPendingOfferEmail(out DataEmail bestEmail)
        {
            bestEmail = null;
            try
            {
                var list = DataEmails.Emails;
                if (list == null) return false;
                long bestTicks = long.MinValue;
                for (int i = 0; i < list.Count; i++)
                {
                    var email = list.get_Item(i);
                    if (email == null || !HasPendingTransferAction(email)) continue;
                    long ticks = 0;
                    try { ticks = email.Date.Ticks; } catch { }
                    if (bestEmail == null || ticks >= bestTicks)
                    {
                        bestTicks = ticks;
                        bestEmail = email;
                    }
                }
                return bestEmail != null;
            }
            catch
            {
                bestEmail = null;
                return false;
            }
        }

        private static TransferEmailActions GetTransferActions(DataEmail email)
        {
            try
            {
                if (email == null || email.Content == null || email.Content.Actions == null) return null;
                return email.Content.Actions.TryCast<TransferEmailActions>();
            }
            catch
            {
                return null;
            }
        }

        public static bool IsSupportedOffer(DataEmail email) => GetTransferActions(email) != null;

        public static bool HasPendingTransferAction(DataEmail email)
        {
            try
            {
                var actions = GetTransferActions(email);
                return actions != null &&
                       (IsAvailable(actions.GetConfirmState()) || IsAvailable(actions.GetCancelState()));
            }
            catch
            {
                return false;
            }
        }

        private static bool IsAvailable(EmailActionState state) =>
            state != null && state.Visible && state.Interactable;

        public static bool TryApplyBoundDecision(DataEmail email, IntPtr contentPointer, bool accept, out string result, out string blockedReason)
        {
            result = "";
            blockedReason = "";
            try
            {
                if (!NativeShellIntegration.IsInCareerScene())
                {
                    blockedReason = "当前不在生涯界面，未执行报价操作。";
                    return false;
                }

                var list = DataEmails.Emails;
                if (list == null || email == null || contentPointer == IntPtr.Zero) return false;
                for (int i = 0; i < list.Count; i++)
                {
                    var current = list.get_Item(i);
                    if (current == null || current.Pointer != email.Pointer) continue;
                    var actions = GetTransferActions(current);
                    if (actions == null || current.Content == null || current.Content.Pointer != contentPointer)
                    {
                        blockedReason = "该报价邮件内容已变更或失效。";
                        return false;
                    }

                    var state = accept ? actions.GetConfirmState() : actions.GetCancelState();
                    if (!IsAvailable(state))
                    {
                        var otherState = accept ? actions.GetCancelState() : actions.GetConfirmState();
                        blockedReason = IsAvailable(otherState)
                            ? (accept ? "原版条件不满足（如转会/薪资预算不足或大名单已满），无法执行同意操作。" : "当前报价状态不允许直接拒绝。")
                            : "该报价已处理完毕或已过期。";
                        return false;
                    }

                    if (accept) actions.Confirm();
                    else actions.Cancel();

                    RefreshOpenInboxViewIfAny();
                    result = (accept ? "已提交同意操作：" : "已提交拒绝操作：") + (current.Subject ?? "转会/租借报价");
                    return true;
                }
                blockedReason = "未在收件箱中找到该封报价邮件（可能已被删除）。";
            }
            catch (Exception ex)
            {
                blockedReason = "执行报价操作异常：" + ex.Message;
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] Bound offer action failed: {ex.Message}");
            }
            return false;
        }

        private static void RefreshOpenInboxViewIfAny()
        {
            try
            {
                var mw = MainWindows.Instance;
                var inbox = mw != null && mw._currentWindow != null ? mw._currentWindow.TryCast<InboxWindow>() : null;
                if (inbox != null && inbox._emailView != null)
                    inbox._emailView.Refresh();
            }
            catch { }
        }

        private static void RecordAcademyEvent(string summary)
        {
            if (string.IsNullOrWhiteSpace(summary)) return;
            _recentAcademyEvents.Insert(0, summary.Trim());
            while (_recentAcademyEvents.Count > 8)
                _recentAcademyEvents.RemoveAt(_recentAcademyEvents.Count - 1);
        }

        public static bool HasRecentAcademyEvent()
        {
            if (_recentAcademyEvents.Count > 0) return true;
            try
            {
                var logs = LifeStateStore.Current?.Logs;
                if (logs != null)
                {
                    for (int i = 0; i < Math.Min(logs.Count, 25); i++)
                    {
                        if (string.Equals(logs[i]?.Category, "青训", StringComparison.Ordinal))
                            return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static string GetRecentAcademyEventsSummary()
        {
            var lines = new List<string>();
            for (int i = 0; i < _recentAcademyEvents.Count; i++)
                lines.Add(_recentAcademyEvents[i]);

            if (lines.Count == 0)
            {
                try
                {
                    var logs = LifeStateStore.Current?.Logs;
                    if (logs != null)
                    {
                        for (int i = 0; i < logs.Count && lines.Count < 5; i++)
                        {
                            var entry = logs[i];
                            if (entry != null && string.Equals(entry.Category, "青训", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(entry.Summary))
                                lines.Add($"[{entry.Date}] {entry.Summary}");
                        }
                    }
                }
                catch { }
            }
            return string.Join("\n", lines);
        }

        public static void ResetSessionState()
        {
            _pollTimer = 0f;
            _lastPolledCareer = default;
            _lastSquadSig = "";
            _lastSquadQuickHash = 0;
            _lastAcademyTeamId = "";
            _lastAcademyIds.Clear();
            _recentAcademyEvents.Clear();
            _lastBudget = 0;
            _seenEmailKeys.Clear();
            _seenEmailOrder.Clear();
            _emailPrimed = false;
        }

        private static void RecordEvent(string category, string summary)
        {
            LifeStateStore.AppendLog(category, summary);
        }

        private static string PlayerName(string id)
        {
            try { return DataPlayers.Get(id)?.Nick ?? id; }
            catch { return id; }
        }
    }
}
