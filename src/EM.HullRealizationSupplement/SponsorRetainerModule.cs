using System;
using BepInEx.Logging;
using HarmonyLib;

namespace EM.HullRealizationSupplement
{
    /// <summary>
    /// Pays monthly sponsor retainer income for contracted sponsors inside SponsorsEventEngine.SendPassiveIncome
    /// regardless of quest completion, and unlocks the monthly revenue indicator in ChooseOfSponsors.
    /// </summary>
    public static class SponsorRetainerModule
    {
        private static ManualLogSource _log;
        private static int _inSendPassiveIncomeDepth;

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _log = log;

            PatchSafe(harmony, typeof(SponsorsEventEngine), nameof(SponsorsEventEngine.SendPassiveIncome),
                prefix: nameof(OnSendPassiveIncomePrefix), finalizer: nameof(OnSendPassiveIncomeFinalizer));
            PatchSafe(harmony, typeof(DataSponsor), nameof(DataSponsor.HasAllCompletedQuests),
                prefix: nameof(OnHasAllCompletedQuestsPrefix));
            PatchSafe(harmony, typeof(ChooseOfSponsors), nameof(ChooseOfSponsors.ChooseSponor),
                postfix: nameof(OnChooseSponsorPostfix));

            _log.LogInfo("[HullRealization] Hooked SponsorsEventEngine.SendPassiveIncome + DataSponsor.HasAllCompletedQuests + ChooseOfSponsors.ChooseSponor (default monthly retainer).");
        }

        private static void PatchSafe(Harmony harmony, Type t, string method, string prefix = null, string postfix = null, string finalizer = null)
        {
            try
            {
                var m = AccessTools.Method(t, method);
                if (m == null) { _log.LogWarning($"[HullRealization] Missing {t.Name}.{method}"); return; }
                harmony.Patch(m,
                    prefix != null ? new HarmonyMethod(typeof(SponsorRetainerModule), prefix) : null,
                    postfix != null ? new HarmonyMethod(typeof(SponsorRetainerModule), postfix) : null,
                    finalizer: finalizer != null ? new HarmonyMethod(typeof(SponsorRetainerModule), finalizer) : null);
            }
            catch (Exception ex)
            {
                _log.LogWarning($"[HullRealization] Patch error {t.Name}.{method}: {ex.Message}");
            }
        }

        /// <summary>
        /// Resets SponsorsEventEngine._lastPassiveIncomeStamp on career load/start.
        /// </summary>
        public static void ResetSessionPayoutStamp()
        {
            try
            {
                SponsorsEventEngine._lastPassiveIncomeStamp = 0;
            }
            catch { }
        }

        private static void OnSendPassiveIncomePrefix()
        {
            _inSendPassiveIncomeDepth++;
        }

        private static Exception OnSendPassiveIncomeFinalizer(Exception __exception)
        {
            if (_inSendPassiveIncomeDepth > 0)
                _inSendPassiveIncomeDepth--;
            return __exception;
        }

        private static bool OnHasAllCompletedQuestsPrefix(DataSponsor __instance, ref bool __result)
        {
            if (_inSendPassiveIncomeDepth <= 0) return true;
            if (!(SupplementConfig.DefaultMonthlySponsorIncome?.Value ?? true)) return true;
            if (__instance == null || __instance.Status != SponsorStatus.ContractSigned) return true;

            __result = true;
            return false;
        }

        private static void OnChooseSponsorPostfix(ChooseOfSponsors __instance, DataSponsor sponsor)
        {
            if (__instance == null || sponsor == null) return;
            if (!(SupplementConfig.DefaultMonthlySponsorIncome?.Value ?? true)) return;
            if (sponsor.Status != SponsorStatus.ContractSigned) return;

            try
            {
                // Unlock monthly revenue indicator immediately for contracted sponsors
                if (__instance._revenueLock != null)
                    __instance._revenueLock.SetActive(false);
                if (__instance._revenueCanvasG != null)
                    __instance._revenueCanvasG.alpha = 1f;
                if (__instance._revenueInactive != null)
                    __instance._revenueInactive.SetActive(false);
                if (__instance._revenueActive != null)
                    __instance._revenueActive.SetActive(true);
                if (__instance._revenueTitle != null)
                    __instance._revenueTitle.color = new UnityEngine.Color(0f, 1f, 0f, 1f);
            }
            catch { }
        }
    }
}
