using System;

namespace EM.SellOnClauses
{
    /// <summary>
    /// Reflection-friendly public API for optional soft-integration with other plugins
    /// (such as EM.MatchCenterAndLife's AI Special Press), without creating any compile-time coupling.
    /// </summary>
    public static class SellOnBridgeApi
    {
        public static bool IsEnabled()
        {
            return SellOnConfig.Enabled != null && SellOnConfig.Enabled.Value;
        }

        public static int GetPendingPercent(string offerId, string playerId, string buyerTeamId, string sellerTeamId)
        {
            if (!IsEnabled()) return 0;
            try
            {
                var p = SellOnStateStore.FindPendingOffer(offerId, playerId, buyerTeamId, sellerTeamId);
                return p != null ? p.Percent : 0;
            }
            catch
            {
                return 0;
            }
        }

        public static string FormatOfferSellOnBrief(string offerId, string playerId, string buyerTeamId, string sellerTeamId)
        {
            if (!IsEnabled()) return "";
            try
            {
                var p = SellOnStateStore.FindPendingOffer(offerId, playerId, buyerTeamId, sellerTeamId);
                if (p != null && p.Percent > 0)
                    return $"附带未来总价 {p.Percent}% 二转分成条款";

                var active = SellOnStateStore.FindActiveClauseForPlayer(playerId, sellerTeamId);
                if (active != null && active.Percent > 0)
                    return $"该选手当前背负 {active.BeneficiaryTeamName} 持有的 {active.Percent}% 二转分成条款";
            }
            catch { }
            return "";
        }

        public static string FormatActiveClauseBrief(string playerId)
        {
            if (!IsEnabled() || string.IsNullOrWhiteSpace(playerId)) return "";
            try
            {
                var c = SellOnStateStore.FindActiveClauseForPlayer(playerId);
                if (c == null || c.Percent <= 0) return "";
                return $"二转分成条款：{c.BeneficiaryTeamName} 持有未来总价 {c.Percent}% 分成权（现属 {c.HolderTeamName}）";
            }
            catch
            {
                return "";
            }
        }
    }
}
