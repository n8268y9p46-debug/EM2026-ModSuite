using HarmonyLib;

namespace EM.SimFixKit
{
    /// <summary>
    /// No-op placeholder: MatchAIGenerator+TeamEconomy.PlanBuy (RVA=0xD34930) is inlined into PlayRounds.
    /// </summary>
    internal static class BuyPhaseModule
    {
        public static void Install(Harmony harmony)
        {
            if (harmony == null) return;
            SimFixKitPlugin._log.LogInfo(
                "[SimFixKit][Buy] skipped unsafe/inlined TeamEconomy.PlanBuy detour (vanilla PlayRounds already enforces 4750/3500/2600 thresholds & _keepsGuns inline).");
        }
    }
}
