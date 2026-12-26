using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;

namespace EM.SellOnClauses
{
    public static class SellOnHooks
    {
        // Current popup selection passed from SellOnPopupUi right before CreateOffer / SendAsSeller
        internal static int CurrentPopupSelectedPercent;

        [ThreadStatic]
        private static List<(ContractOffer Offer, int OriginalFee)> _replyFeeOverrides;

        private struct DeferredDeactivation
        {
            public string OfferId;
            public string UserId;
            public string TeamInput;
            public string TeamOutput;
            public long EnqueuedTicksUtc;
        }

        private static readonly System.Collections.Concurrent.ConcurrentQueue<DeferredDeactivation> _deferredDeactivations = new();

        internal static void DrainDeferredDeactivationsOnMainThread()
        {
            long nowTicks = DateTime.UtcNow.Ticks;
            long delayTicks = TimeSpan.FromSeconds(2.0).Ticks;
            int count = _deferredDeactivations.Count;
            for (int i = 0; i < count; i++)
            {
                if (!_deferredDeactivations.TryPeek(out var item)) break;
                if (nowTicks - item.EnqueuedTicksUtc < delayTicks) break;
                if (_deferredDeactivations.TryDequeue(out var ready))
                {
                    try
                    {
                        SellOnStateStore.RemovePendingOffer(ready.OfferId, ready.UserId, ready.TeamInput, ready.TeamOutput);
                    }
                    catch { }
                }
            }
        }

        private static void RestoreOfferFeeIfOverridden(ContractOffer offer)
        {
            var list = _replyFeeOverrides;
            if (list == null || offer == null) return;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var entry = list[i];
                if (entry.Offer == null) continue;
                bool same = ReferenceEquals(entry.Offer, offer) ||
                    (!string.IsNullOrWhiteSpace(offer.Id) && string.Equals(entry.Offer.Id, offer.Id, StringComparison.Ordinal));
                if (same)
                {
                    try { offer.TransferPrice = entry.OriginalFee; } catch { }
                    try { entry.Offer.TransferPrice = entry.OriginalFee; } catch { }
                    list.RemoveAt(i);
                }
            }
        }

        private static void RestoreOfferFeeBeforeCompletion_Prefix(ContractOffer __0)
        {
            if (__0 != null)
                RestoreOfferFeeIfOverridden(__0);
        }

        public static void Apply(Harmony harmony)
        {
            // 1. User initiates/updates buying offer
            PatchMethod(harmony, typeof(ContractEngine), "CreateTransferOffer",
                prefix: nameof(CreateTransferOffer_Prefix));
            PatchMethod(harmony, typeof(ContractEngine), "SendAgainTransferOffer",
                prefix: nameof(SendAgainTransferOffer_Prefix));

            // 2. User sends seller counter-offer
            PatchMethod(harmony, typeof(ContractEngine), "SendUserCounterTransferOfferAsSeller",
                prefix: nameof(SendUserCounterAsSeller_Prefix));

            // 3. AI reply evaluation (temporary effective-cash shift + immediate restore on acceptance & Finalizer)
            PatchMethod(harmony, typeof(ContractEngine), "TickDueTransferOfferReplies",
                prefix: nameof(TickDueTransferOfferReplies_Prefix),
                finalizer: nameof(TickDueTransferOfferReplies_Finalizer));

            // 4. Transfer completion & secondary resale settlement (Prefix restores real origFee BEFORE game deducts cash/sends mail!)
            PatchMethod(harmony, typeof(ContractEngine), "AddToTransfer",
                prefix: nameof(RestoreOfferFeeBeforeCompletion_Prefix),
                postfix: nameof(OnOfferFinalized_Postfix));
            PatchMethod(harmony, typeof(ContractEngine), "CommitSellerSideAgreement",
                prefix: nameof(RestoreOfferFeeBeforeCompletion_Prefix),
                postfix: nameof(OnOfferFinalized_Postfix));
            PatchMethod(harmony, typeof(ContractEngine), "SendPlayerTransferConfirmationEmail",
                prefix: nameof(RestoreOfferFeeBeforeCompletion_Prefix),
                postfix: nameof(OnOfferFinalized_Postfix));
            PatchMethod(harmony, typeof(ContractEngine), "CreateNewContractPlayer",
                prefix: nameof(RestoreOfferFeeBeforeCompletion_Prefix),
                postfix: nameof(OnOfferFinalized_Postfix));

            // 5. Offer deactivated / cancelled -> deferred clean of pending offer (avoids racing ahead of completion)
            PatchMethod(harmony, typeof(ContractEngine), "DeactivatedOffer",
                postfix: nameof(DeactivatedOffer_Postfix));

            // 6. Email body note for pending sell-on (strongly-typed, zero-reflection Postfix on EmailView.SetupBody)
            PatchMethod(harmony, typeof(EmailView), nameof(EmailView.SetupBody),
                postfix: nameof(EmailView_SetupBody_Postfix));
        }

        private static void PatchMethod(Harmony harmony, Type targetType, string methodName, string prefix = null, string postfix = null, string finalizer = null)
        {
            try
            {
                var m = AccessTools.Method(targetType, methodName);
                if (m == null)
                {
                    SellOnClausesPlugin.LogWarn($"Hook target not found: {targetType.Name}.{methodName}");
                    return;
                }
                harmony.Patch(
                    m,
                    prefix: prefix != null ? new HarmonyMethod(typeof(SellOnHooks), prefix) : null,
                    postfix: postfix != null ? new HarmonyMethod(typeof(SellOnHooks), postfix) : null,
                    finalizer: finalizer != null ? new HarmonyMethod(typeof(SellOnHooks), finalizer) : null);
            }
            catch (Exception ex)
            {
                SellOnClausesPlugin.LogWarn($"Failed patching {targetType.Name}.{methodName}: {ex.Message}");
            }
        }

        private static void CreateTransferOffer_Prefix(DataUser player, TypeContract typeContract, int fee, bool toAcademy)
        {
            if (SellOnConfig.Enabled == null || !SellOnConfig.Enabled.Value) return;
            try
            {
                if (typeContract != TypeContract.FULLTIME) return;
                if (player == null || player.TryCast<DataPlayer>() == null) return;

                int pct = SellOnConfig.ClampPercent(CurrentPopupSelectedPercent);
                string buyerId = ResolveUserSideTeamId(toAcademy);
                string sellerId = player.TeamId ?? "";
                RecordPendingFromUserAction(
                    offerId: "",
                    player: player,
                    buyerTeamId: buyerId,
                    sellerTeamId: sellerId,
                    cashFee: fee,
                    percent: pct,
                    isUserSeller: false);
            }
            catch (Exception ex)
            {
                SellOnClausesPlugin.LogWarn($"CreateTransferOffer_Prefix error: {ex.Message}");
            }
        }

        private static void SendAgainTransferOffer_Prefix(DataUser player, TypeContract typeContract, int fee, bool toAcademy)
        {
            if (SellOnConfig.Enabled == null || !SellOnConfig.Enabled.Value) return;
            try
            {
                if (typeContract != TypeContract.FULLTIME) return;
                if (player == null || player.TryCast<DataPlayer>() == null) return;

                int pct = SellOnConfig.ClampPercent(CurrentPopupSelectedPercent);
                string buyerId = ResolveUserSideTeamId(toAcademy);
                string sellerId = player.TeamId ?? "";
                RecordPendingFromUserAction(
                    offerId: "",
                    player: player,
                    buyerTeamId: buyerId,
                    sellerTeamId: sellerId,
                    cashFee: fee,
                    percent: pct,
                    isUserSeller: false);
            }
            catch (Exception ex)
            {
                SellOnClausesPlugin.LogWarn($"SendAgainTransferOffer_Prefix error: {ex.Message}");
            }
        }

        private static void SendUserCounterAsSeller_Prefix(ContractOffer original, int newFee, TypeContract type)
        {
            if (SellOnConfig.Enabled == null || !SellOnConfig.Enabled.Value) return;
            try
            {
                if (original == null || original.IsStaffDeal || type != TypeContract.FULLTIME) return;
                int pct = SellOnConfig.ClampPercent(CurrentPopupSelectedPercent);
                DataUser user = original.User;
                RecordPendingFromUserAction(
                    offerId: original.Id ?? "",
                    player: user,
                    playerIdFallback: original.UserId ?? "",
                    buyerTeamId: original.TeamInput ?? "",
                    sellerTeamId: original.TeamOutput ?? "",
                    cashFee: newFee,
                    percent: pct,
                    isUserSeller: true);
            }
            catch (Exception ex)
            {
                SellOnClausesPlugin.LogWarn($"SendUserCounterAsSeller_Prefix error: {ex.Message}");
            }
        }

        private static void RecordPendingFromUserAction(
            string offerId,
            DataUser player,
            string buyerTeamId,
            string sellerTeamId,
            int cashFee,
            int percent,
            bool isUserSeller,
            string playerIdFallback = "")
        {
            string pid = player != null ? (player.Id ?? playerIdFallback) : playerIdFallback;
            if (string.IsNullOrWhiteSpace(pid)) return;

            if (percent <= 0)
            {
                SellOnStateStore.RemovePendingOffer(offerId, pid, buyerTeamId, sellerTeamId);
                return;
            }

            string nick = player != null ? SafeUserNick(player) : pid;
            var entry = new PendingSellOnOffer
            {
                OfferId = offerId ?? "",
                PlayerId = pid,
                PlayerNick = nick,
                BuyerTeamId = buyerTeamId ?? "",
                BuyerTeamName = ResolveTeamName(buyerTeamId),
                SellerTeamId = sellerTeamId ?? "",
                SellerTeamName = ResolveTeamName(sellerTeamId),
                Percent = percent,
                ProposedCashFee = cashFee,
                UpdatedGameDate = SafeCurrentGameDate(),
                IsUserSeller = isUserSeller
            };
            SellOnStateStore.UpsertPendingOffer(entry);
        }

        private static void TickDueTransferOfferReplies_Prefix()
        {
            if (SellOnConfig.Enabled == null || !SellOnConfig.Enabled.Value) return;
            _replyFeeOverrides = null;

            try
            {
                var index = SellOnStateStore.GetPendingIndex();
                if (index == null) return;
                var offers = DataOffers.TransferOffers;
                if (offers == null || offers.Count == 0) return;

                var snapshot = offers.ToArray();
                for (int i = 0; i < snapshot.Length; i++)
                {
                    ContractOffer offer = snapshot[i];
                    if (offer == null || offer.IsStaffDeal || offer.TypeContract != TypeContract.FULLTIME) continue;

                    var pending = index.Find(offer.Id, offer.UserId, offer.TeamInput, offer.TeamOutput);
                    if (pending == null || pending.Percent <= 0) continue;

                    // Sync real OfferId once created
                    if (string.IsNullOrWhiteSpace(pending.OfferId) && !string.IsNullOrWhiteSpace(offer.Id))
                    {
                        pending.OfferId = offer.Id;
                        SellOnStateStore.UpsertPendingOffer(pending);
                        index = SellOnStateStore.GetPendingIndex();
                        if (index == null) break;
                    }

                    DataPlayer dp = ResolvePlayer(offer.User, offer.UserId);
                    DataTeam buyer = ResolveTeam(offer.TeamInput);
                    DataTeam seller = ResolveTeam(offer.TeamOutput);
                    bool isUserSeller = IsUserControlledTeam(offer.TeamOutput);
                    bool isUserBuyer = IsUserControlledTeam(offer.TeamInput);
                    if (!isUserSeller && !isUserBuyer) continue;

                    int origFee = offer.TransferPrice;
                    var eval = SellOnValuationEngine.Evaluate(origFee, pending.Percent, dp, buyer, seller, isUserSeller);

                    int adjustedFee = origFee;
                    if (isUserBuyer)
                    {
                        // User offers sell-on -> AI seller perceives higher total value (lets user negotiate cash discount)
                        adjustedFee = origFee + eval.SellerDiscountCredit;
                    }
                    else if (isUserSeller)
                    {
                        // User demands sell-on -> AI buyer perceives higher burden (may reject or counter lower cash)
                        int extraPenalty = eval.ExceedsBuyerCap ? Math.Max(3000, (int)Math.Round(origFee * 0.25)) : 0;
                        adjustedFee = origFee + eval.BuyerEffectiveBurden + extraPenalty;
                    }

                    if (adjustedFee != origFee)
                    {
                        _replyFeeOverrides ??= new List<(ContractOffer, int)>();
                        _replyFeeOverrides.Add((offer, origFee));
                        offer.TransferPrice = adjustedFee;
                    }
                }
            }
            catch (Exception ex)
            {
                SellOnClausesPlugin.LogWarn($"TickDueTransferOfferReplies_Prefix error: {ex.Message}");
            }
        }

        private static void TickDueTransferOfferReplies_Finalizer()
        {
            var list = _replyFeeOverrides;
            _replyFeeOverrides = null;
            if (list == null) return;

            for (int i = 0; i < list.Count; i++)
            {
                try
                {
                    var (offer, origFee) = list[i];
                    if (offer != null)
                        offer.TransferPrice = origFee;
                }
                catch { }
            }
        }

        private static void OnOfferFinalized_Postfix(ContractOffer __0)
        {
            if (SellOnConfig.Enabled == null || !SellOnConfig.Enabled.Value) return;
            try
            {
                HandleCompletedTransfer(__0);
            }
            catch (Exception ex)
            {
                SellOnClausesPlugin.LogWarn($"OnOfferFinalized_Postfix error: {ex.Message}");
            }
        }

        private static void DeactivatedOffer_Postfix(ContractOffer __0)
        {
            if (__0 == null) return;
            try
            {
                // Defer pending-offer cleanup so a synchronous transfer completion can promote it first
                _deferredDeactivations.Enqueue(new DeferredDeactivation
                {
                    OfferId = __0.Id ?? "",
                    UserId = __0.UserId ?? "",
                    TeamInput = __0.TeamInput ?? "",
                    TeamOutput = __0.TeamOutput ?? "",
                    EnqueuedTicksUtc = DateTime.UtcNow.Ticks
                });
            }
            catch { }
        }

        private static void HandleCompletedTransfer(ContractOffer offer)
        {
            if (offer == null || offer.IsStaffDeal) return;
            if (offer.TypeContract != TypeContract.FULLTIME) return;
            RestoreOfferFeeIfOverridden(offer);

            string playerId = offer.UserId ?? "";
            if (string.IsNullOrWhiteSpace(playerId) && offer.User != null)
                playerId = offer.User.Id ?? "";
            if (string.IsNullOrWhiteSpace(playerId)) return;

            string buyerId = offer.TeamInput ?? "";
            string sellerId = offer.TeamOutput ?? "";
            int fee = Math.Max(0, offer.TransferPrice);
            string today = SafeCurrentGameDate();

            // STEP 1: Check if an EXISTING active sell-on clause is triggered by this permanent transfer!
            if (!string.IsNullOrWhiteSpace(sellerId))
            {
                var settledClause = SellOnStateStore.SettleActiveClause(
                    playerId: playerId,
                    sellerTeamId: sellerId,
                    sellerTeamName: ResolveTeamName(sellerId),
                    newBuyerTeamId: buyerId,
                    newBuyerTeamName: ResolveTeamName(buyerId),
                    resaleFee: fee,
                    settledDate: today,
                    out SettledSellOnRecord record);

                if (settledClause != null && record != null)
                {
                    bool isBuyBack = string.Equals(buyerId, settledClause.BeneficiaryTeamId, StringComparison.Ordinal);
                    SellOnStateStore.PendingMainThreadActions.Enqueue(new MainThreadSettlementAction
                    {
                        BeneficiaryTeamId = settledClause.BeneficiaryTeamId,
                        BeneficiaryTeamName = settledClause.BeneficiaryTeamName,
                        SellerTeamId = sellerId,
                        SellerTeamName = record.SellerTeamName,
                        NewBuyerTeamName = record.NewBuyerTeamName,
                        PlayerNick = record.PlayerNick,
                        Percent = settledClause.Percent,
                        ResaleFee = fee,
                        PayoutAmount = record.PayoutAmount,
                        IsBuyBackCancellation = isBuyBack
                    });

                    SellOnClausesPlugin.LogInfo(
                        $"Sell-on settled: {record.PlayerNick} ({record.SellerTeamName} -> {record.NewBuyerTeamName}, fee ${fee:N0}), " +
                        $"{settledClause.Percent}% -> ${record.PayoutAmount:N0} to {settledClause.BeneficiaryTeamName}");
                }
            }

            // STEP 2: Promote any PENDING sell-on clause attached to this newly completed transfer
            var pending = SellOnStateStore.ConsumePendingOffer(offer.Id, playerId, buyerId, sellerId);
            if (pending != null && pending.Percent > 0 && !string.IsNullOrWhiteSpace(buyerId) && !string.IsNullOrWhiteSpace(sellerId))
            {
                bool involvesUser = IsUserControlledTeam(buyerId) || IsUserControlledTeam(sellerId);
                if (involvesUser && !string.Equals(buyerId, sellerId, StringComparison.Ordinal))
                {
                    var clause = new ActiveSellOnClause
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        PlayerId = playerId,
                        PlayerNick = !string.IsNullOrWhiteSpace(pending.PlayerNick) ? pending.PlayerNick : ResolvePlayerNick(offer.User, playerId),
                        BeneficiaryTeamId = sellerId,
                        BeneficiaryTeamName = ResolveTeamName(sellerId),
                        HolderTeamId = buyerId,
                        HolderTeamName = ResolveTeamName(buyerId),
                        Percent = pending.Percent,
                        OriginalFee = fee,
                        SignedDate = today
                    };
                    SellOnStateStore.AddOrReplaceActiveClause(clause);
                    SellOnClausesPlugin.LogInfo(
                        $"Sell-on activated: {clause.PlayerNick} ({clause.BeneficiaryTeamName} -> {clause.HolderTeamName}) {clause.Percent}% of future resale");
                }
            }
        }

        private static void EmailView_SetupBody_Postfix(EmailView __instance)
        {
            if (SellOnConfig.Enabled == null || !SellOnConfig.Enabled.Value || __instance == null) return;
            // Instant O(1) exit on 99% of emails when no pending sell-on offers exist!
            if (!SellOnStateStore.HasPendingOffers) return;
            try
            {
                var dataEmail = __instance._email;
                if (dataEmail == null) return;

                var content = dataEmail.Content;
                if (content == null) return;
                var toc = content.TryCast<TransferOfferContent>();
                if (toc == null || toc.ContractData == null) return;

                var offer = toc.ContractData;
                if (offer.IsStaffDeal || offer.TypeContract != TypeContract.FULLTIME) return;

                var pending = SellOnStateStore.FindPendingOffer(offer.Id, offer.UserId, offer.TeamInput, offer.TeamOutput);
                if (pending == null || pending.Percent <= 0) return;

                var tmp = __instance._bodyBeforeContent ?? __instance._bodyAfterContent;
                if (tmp == null) return;

                string cur = tmp.text ?? "";
                const string marker = "【二转分成条款】";
                if (cur.Contains(marker, StringComparison.Ordinal)) return;

                string note = $"\n\n<color=#F59E0B>{marker}</color> 本轮报价附带未来总价 <b>{pending.Percent}%</b> 二转分成。";
                tmp.text = cur + note;
            }
            catch { }
        }

        internal static void ExecuteMainThreadSettlement(MainThreadSettlementAction act)
        {
            if (act == null) return;
            try
            {
                bool userIsBeneficiary = IsUserControlledTeam(act.BeneficiaryTeamId);
                bool userIsPayer = IsUserControlledTeam(act.SellerTeamId);

                if (!act.IsBuyBackCancellation && act.PayoutAmount > 0)
                {
                    // Credit beneficiary
                    if (userIsBeneficiary)
                    {
                        try
                        {
                            if (DataTeam.IsUserAcademy(ResolveTeam(act.BeneficiaryTeamId)))
                                DataFinances.AddBudget(DataFinances.Academy, BudgetType.TRANSFER, act.PayoutAmount);
                            else
                                DataFinances.AddBudget(BudgetType.TRANSFER, act.PayoutAmount);
                        }
                        catch
                        {
                            try { DataFinances.TransferBudget += act.PayoutAmount; } catch { }
                        }
                    }
                    else
                    {
                        var benTeam = ResolveTeam(act.BeneficiaryTeamId);
                        if (benTeam != null)
                        {
                            try { benTeam.TransferBudget += act.PayoutAmount; } catch { }
                        }
                    }

                    // Debit seller (holder who just sold the player) with >= 0 floor clamp
                    if (userIsPayer)
                    {
                        try
                        {
                            var sellerTeam = ResolveTeam(act.SellerTeamId);
                            if (DataTeam.IsUserAcademy(sellerTeam))
                            {
                                int curAcad = sellerTeam != null ? Math.Max(0, sellerTeam.TransferBudget) : Math.Max(0, DataFinances.TransferBudget);
                                int debit = Math.Min(act.PayoutAmount, curAcad);
                                if (debit > 0)
                                    DataFinances.AddBudget(DataFinances.Academy, BudgetType.TRANSFER, -debit);
                                if (sellerTeam != null && sellerTeam.TransferBudget < 0)
                                    sellerTeam.TransferBudget = 0;
                            }
                            else
                            {
                                int curMain = Math.Max(0, DataFinances.TransferBudget);
                                int debit = Math.Min(act.PayoutAmount, curMain);
                                if (debit > 0)
                                    DataFinances.AddBudget(BudgetType.TRANSFER, -debit);
                                if (DataFinances.TransferBudget < 0)
                                    DataFinances.TransferBudget = 0;
                            }
                        }
                        catch
                        {
                            try { DataFinances.TransferBudget = Math.Max(0, DataFinances.TransferBudget - act.PayoutAmount); } catch { }
                        }
                    }
                    else
                    {
                        var payTeam = ResolveTeam(act.SellerTeamId);
                        if (payTeam != null)
                        {
                            try { payTeam.TransferBudget = Math.Max(0, payTeam.TransferBudget - act.PayoutAmount); } catch { }
                        }
                    }
                }

                // Send native inbox financial notice if user is involved
                if ((userIsBeneficiary || userIsPayer) &&
                    (SellOnConfig.EnableInboxNotifications == null || SellOnConfig.EnableInboxNotifications.Value))
                {
                    SendSettlementEmailOnMainThread(act, userIsBeneficiary, userIsPayer);
                }
            }
            catch (Exception ex)
            {
                SellOnClausesPlugin.LogWarn($"ExecuteMainThreadSettlement error: {ex.Message}");
            }
        }

        private static void SendSettlementEmailOnMainThread(MainThreadSettlementAction act, bool userIsBeneficiary, bool userIsPayer)
        {
            try
            {
                var author = EmailAuthorFactory.CreateNews();
                var email = new DataEmail(author, true, null);
                try { email.Date = GlobalValues.CurrentDate; } catch { }

                string subject;
                string body;
                if (act.IsBuyBackCancellation)
                {
                    subject = $"[财务通知] {act.PlayerNick} 二转条款核销";
                    body = $"俱乐部财务部确认：{act.PlayerNick} 已由 {act.SellerTeamName} 永久转回原二转受益方 {act.BeneficiaryTeamName}（转会费 ${act.ResaleFee:N0}）。原 {act.Percent}% 二转分成条款已自动核销，无额外资金结算。";
                }
                else if (userIsBeneficiary)
                {
                    subject = $"[二转分成到账] {act.PlayerNick} 转会带来 ${act.PayoutAmount:N0} 收益";
                    body = $"俱乐部财务部通知：\n\n" +
                           $"前队员 {act.PlayerNick} 已正式从 {act.SellerTeamName} 永久转会至 {act.NewBuyerTeamName}，总转会费 ${act.ResaleFee:N0}。\n" +
                           $"根据此前签署的 {act.Percent}% 总价二转分成条款，我方已收到分成款项 ${act.PayoutAmount:N0}，并已自动划入转会预算。\n\n" +
                           $"该条款已完成一次性结算并归档（按 F4 可在二转条款一览面板查看历史账单）。";
                }
                else
                {
                    subject = $"[二转分成扣除] {act.PlayerNick} 转出已结算 ${act.PayoutAmount:N0}";
                    body = $"俱乐部财务部通知：\n\n" +
                           $"队员 {act.PlayerNick} 已正式永久转会至 {act.NewBuyerTeamName}，总转会费 ${act.ResaleFee:N0}。\n" +
                           $"根据此前引进该选手时与 {act.BeneficiaryTeamName} 签署的 {act.Percent}% 总价二转分成条款，财务部已自动向对方结算 ${act.PayoutAmount:N0} 并从转会预算中扣除。\n\n" +
                           $"该条款已完成结算并归档（按 F4 可在二转条款一览面板查看历史账单）。";
                }

                email.Subject = subject;
                email.Greetings = "经理，您好：";
                email.BodyBeforeContent = body;
                email.BodyAfterContent = "";
                email.Closing = "俱乐部财务与转会事务部";
                DataEmailBuilder.WithActiveState(email, false);
                email.IsActive = false;
                email.IsRead = false;
                email.Initialize();
                email.IsActive = false;
                DataEmails.Add(email);
            }
            catch (Exception ex)
            {
                SellOnClausesPlugin.LogWarn($"SendSettlementEmailOnMainThread error: {ex.Message}");
            }
        }

        private static bool AreSameClub(string teamAId, string teamBId)
        {
            if (string.IsNullOrWhiteSpace(teamAId) || string.IsNullOrWhiteSpace(teamBId)) return false;
            if (string.Equals(teamAId, teamBId, StringComparison.Ordinal)) return true;
            try
            {
                if (IsUserControlledTeam(teamAId) && IsUserControlledTeam(teamBId)) return true;
                var teamA = ResolveTeam(teamAId);
                var teamB = ResolveTeam(teamBId);
                var acadA = teamA?.GetAcademyTeam();
                if (acadA != null && string.Equals(acadA.Id, teamBId, StringComparison.Ordinal)) return true;
                var acadB = teamB?.GetAcademyTeam();
                if (acadB != null && string.Equals(acadB.Id, teamAId, StringComparison.Ordinal)) return true;
            }
            catch { }
            return false;
        }

        internal static void PruneExpiredClausesOnMainThread()
        {
            try
            {
                SellOnStateStore.PruneStaleClauses(clause =>
                {
                    var player = ResolvePlayer(null, clause.PlayerId);
                    if (player == null) return true;
                    string curTeam = "";
                    try { curTeam = player.TeamId ?? ""; } catch { }
                    string loanParent = "";
                    try { loanParent = player.Contract?.LoanParentTeamId ?? ""; } catch { }
                    // Keep clause if player is still at same club (main/academy) or temporarily loaned out from holder club
                    if (!string.IsNullOrWhiteSpace(loanParent) && AreSameClub(loanParent, clause.HolderTeamId))
                        return false;
                    if (string.IsNullOrWhiteSpace(curTeam)) return true;
                    if (!AreSameClub(curTeam, clause.HolderTeamId)) return true;
                    return false;
                });
            }
            catch { }
        }

        internal static string ResolveUserSideTeamId(bool toAcademy)
        {
            try
            {
                string mainId = GlobalValues.TeamId ?? "";
                if (!toAcademy) return mainId;
                var mainTeam = ResolveTeam(mainId);
                var acad = mainTeam?.GetAcademyTeam();
                return acad != null && !string.IsNullOrWhiteSpace(acad.Id) ? acad.Id : mainId;
            }
            catch
            {
                return "";
            }
        }

        internal static bool IsUserControlledTeam(string teamId)
        {
            if (string.IsNullOrWhiteSpace(teamId)) return false;
            try
            {
                if (string.Equals(teamId, GlobalValues.TeamId, StringComparison.Ordinal)) return true;
                return DataTeam.IsOwnedByUser(teamId);
            }
            catch
            {
                return false;
            }
        }

        internal static DataTeam ResolveTeam(string teamId)
        {
            if (string.IsNullOrWhiteSpace(teamId)) return null;
            try { return DataTeams.Get(teamId); } catch { return null; }
        }

        internal static string ResolveTeamName(string teamId)
        {
            if (string.IsNullOrWhiteSpace(teamId)) return "未知俱乐部";
            var t = ResolveTeam(teamId);
            if (t == null) return teamId;
            try
            {
                if (!string.IsNullOrWhiteSpace(t.Name)) return t.Name;
                if (!string.IsNullOrWhiteSpace(t.Nick)) return t.Nick;
            }
            catch { }
            return teamId;
        }

        internal static DataPlayer ResolvePlayer(DataUser user, string playerId)
        {
            try
            {
                if (user != null)
                {
                    var dp = user.TryCast<DataPlayer>();
                    if (dp != null) return dp;
                }
                if (!string.IsNullOrWhiteSpace(playerId))
                    return DataPlayers.Get(playerId);
            }
            catch { }
            return null;
        }

        internal static string ResolvePlayerNick(DataUser user, string playerId)
        {
            if (user != null)
            {
                string n = SafeUserNick(user);
                if (!string.IsNullOrWhiteSpace(n)) return n;
            }
            var dp = ResolvePlayer(null, playerId);
            if (dp != null)
            {
                string n = SafeUserNick(dp);
                if (!string.IsNullOrWhiteSpace(n)) return n;
            }
            return playerId ?? "未知选手";
        }

        internal static string SafeUserNick(DataUser u)
        {
            if (u == null) return "";
            try
            {
                if (!string.IsNullOrWhiteSpace(u.Nick)) return u.Nick;
                string full = $"{u.Name} {u.Surname}".Trim();
                if (!string.IsNullOrWhiteSpace(full)) return full;
            }
            catch { }
            return u.Id ?? "";
        }

        internal static string SafeCurrentGameDate()
        {
            try
            {
                var d = GlobalValues.CurrentDate;
                return string.Format(CultureInfo.InvariantCulture, "{0:D4}-{1:D2}-{2:D2}", d.Year, d.Month, d.Day);
            }
            catch
            {
                return "";
            }
        }
    }
}
