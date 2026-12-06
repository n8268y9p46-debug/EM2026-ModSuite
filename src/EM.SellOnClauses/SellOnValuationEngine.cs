using System;

namespace EM.SellOnClauses
{
    public sealed class SellOnEvaluation
    {
        public int Percent { get; set; }
        public int CashFee { get; set; }
        public float ResaleProbability { get; set; }
        public int EstimatedFutureResalePrice { get; set; }
        public int SellOnCashEquivalent { get; set; }
        public int EffectiveTotalValue { get; set; }
        public int SellerDiscountCredit { get; set; }
        public int BuyerEffectiveBurden { get; set; }
        public int BuyerMaxAcceptablePercent { get; set; }
        public bool ExceedsBuyerCap { get; set; }
        public string AcceptanceTier { get; set; } = "高";
    }

    public static class SellOnValuationEngine
    {
        public static float ComputeResaleProbability(DataPlayer player)
        {
            if (player == null) return 0.25f;

            try
            {
                if (player.WillRetire) return 0.04f;
            }
            catch { }

            int age = 22;
            float rating = 7.0f;
            float potential = 7.5f;
            try { age = player.Age; } catch { }
            try { rating = player.Rating; } catch { }
            try { potential = player.Potential; } catch { }

            float baseProb;
            if (age <= 19) baseProb = 0.68f;
            else if (age <= 21) baseProb = 0.56f;
            else if (age <= 23) baseProb = 0.44f;
            else if (age <= 25) baseProb = 0.30f;
            else if (age <= 27) baseProb = 0.18f;
            else if (age <= 29) baseProb = 0.10f;
            else baseProb = 0.05f;

            float upside = Math.Max(0f, potential - rating);
            float upsideBonus = Math.Clamp(upside * 0.08f, 0f, 0.14f);
            return Math.Clamp(baseProb + upsideBonus, 0.04f, 0.78f);
        }

        public static int ComputeEstimatedFutureResalePrice(DataPlayer player, int currentCashFee)
        {
            int marketValue = currentCashFee;
            try
            {
                if (player != null && player.TransferCost > 0)
                    marketValue = Math.Max(player.TransferCost, currentCashFee);
            }
            catch { }

            if (marketValue <= 0) marketValue = 10000;

            int age = 22;
            float rating = 7.0f;
            float potential = 7.5f;
            try { if (player != null) age = player.Age; } catch { }
            try { if (player != null) rating = player.Rating; } catch { }
            try { if (player != null) potential = player.Potential; } catch { }

            float growthFactor = 1.0f;
            if (age <= 20) growthFactor = 1.35f + Math.Clamp((potential - rating) * 0.12f, 0f, 0.35f);
            else if (age <= 23) growthFactor = 1.15f + Math.Clamp((potential - rating) * 0.08f, 0f, 0.20f);
            else if (age <= 26) growthFactor = 0.95f;
            else growthFactor = 0.72f;

            return Math.Max(1000, (int)Math.Round(marketValue * growthFactor));
        }

        public static void ComputeBuyerClubProfile(DataTeam buyer, out float sensitivity, out int maxAcceptablePct)
        {
            sensitivity = 1.0f;
            maxAcceptablePct = 25;
            if (buyer == null) return;

            bool isAcademy = false;
            int ers = 0;
            try { isAcademy = buyer.IsAcademy; } catch { }
            try { ers = buyer.ERS; } catch { }

            if (isAcademy)
            {
                // 青训/卫星队更习惯转手培养选手，对二转容忍度更高
                sensitivity = 0.85f;
                maxAcceptablePct = 30;
            }
            else if (ers >= 1800)
            {
                // 顶级豪门（Top 8 级别）更反感高比例二转
                sensitivity = 1.28f;
                maxAcceptablePct = 20;
            }
            else if (ers >= 1500)
            {
                sensitivity = 1.10f;
                maxAcceptablePct = 25;
            }
            else
            {
                // 中下游/成长型战队
                sensitivity = 0.92f;
                maxAcceptablePct = 30;
            }
        }

        public static float ComputeNonlinearResistance(int pct)
        {
            if (pct <= 0) return 0f;
            if (pct <= 10) return 1.00f;
            if (pct <= 15) return 1.15f;
            if (pct <= 20) return 1.32f;
            if (pct <= 25) return 1.55f;
            return 1.80f;
        }

        public static SellOnEvaluation Evaluate(
            int cashFee,
            int percent,
            DataPlayer player,
            DataTeam buyerTeam,
            DataTeam sellerTeam,
            bool isUserSeller)
        {
            int pct = SellOnConfig.ClampPercent(percent);
            int safeCash = Math.Max(0, cashFee);

            float prob = ComputeResaleProbability(player);
            int estFuture = ComputeEstimatedFutureResalePrice(player, safeCash);
            ComputeBuyerClubProfile(buyerTeam, out float buyerSensitivity, out int buyerMaxPct);

            // Base expected cash equivalent of the sell-on clause
            double rawExpected = estFuture * (pct / 100.0) * prob;
            int sellOnCashEq = pct > 0 ? (int)Math.Round(rawExpected) : 0;

            // When user is SELLER demanding sell-on: AI buyer feels nonlinear pain
            float resistance = ComputeNonlinearResistance(pct);
            int buyerBurden = pct > 0
                ? (int)Math.Round(rawExpected * buyerSensitivity * resistance)
                : 0;

            // When user is BUYER offering sell-on: AI seller values it at a conservative discount (75% of expected, capped at 24% of cash fee)
            int sellerCredit = 0;
            if (pct > 0 && !isUserSeller)
            {
                double sellerVal = rawExpected * 0.78;
                // Selling clubs with lower ERS (feeder/academy) value sell-on slightly more
                if (sellerTeam != null)
                {
                    try
                    {
                        if (sellerTeam.IsAcademy || sellerTeam.ERS < 1450)
                            sellerVal *= 1.15;
                        else if (sellerTeam.ERS >= 1800)
                            sellerVal *= 0.85;
                    }
                    catch { }
                }
                int maxCredit = Math.Max(1500, (int)Math.Round(safeCash * 0.26));
                sellerCredit = Math.Min((int)Math.Round(sellerVal), maxCredit);
            }

            bool exceedsCap = isUserSeller && pct > buyerMaxPct;
            string tier;
            if (pct == 0)
            {
                tier = "纯现金报价";
            }
            else if (isUserSeller)
            {
                if (exceedsCap) tier = $"偏低（对方上限约 {buyerMaxPct}%）";
                else if (pct <= 15) tier = "高";
                else if (pct <= 20) tier = "中";
                else tier = "偏低";
            }
            else
            {
                if (prob >= 0.45f) tier = "对方看重（可抵扣现金）";
                else if (prob >= 0.22f) tier = "中（小幅抵扣）";
                else tier = "偏低（老将/低转售率）";
            }

            return new SellOnEvaluation
            {
                Percent = pct,
                CashFee = safeCash,
                ResaleProbability = prob,
                EstimatedFutureResalePrice = estFuture,
                SellOnCashEquivalent = sellOnCashEq,
                EffectiveTotalValue = safeCash + sellOnCashEq,
                SellerDiscountCredit = sellerCredit,
                BuyerEffectiveBurden = buyerBurden,
                BuyerMaxAcceptablePercent = buyerMaxPct,
                ExceedsBuyerCap = exceedsCap,
                AcceptanceTier = tier
            };
        }
    }
}
