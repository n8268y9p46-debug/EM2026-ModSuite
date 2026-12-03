using System;
using HarmonyLib;

namespace EM.SimFixKit
{
    /// <summary>
    /// Applies an odds exponent to the native round probability, after the game
    /// has converted the input map probability into a per-round probability.
    ///
    /// Mapping: odds = p/(1-p); result = odds^k / (1 + odds^k), k = OddsSteepness.
    ///   k = 1.0  -> original behaviour
    ///   k > 1    -> fewer upsets (strong teams favoured)
    ///   k < 1    -> more upsets / closer games
    /// Round probabilities of 0, 0.5 and 1 are unchanged.
    /// </summary>
    internal static class SimOddsModule
    {
        public static void Install(Harmony harmony)
        {
            int patched = 0;

            // Quick-sim map odds (RVA=0xD28C20).
            var mapChance = AccessTools.Method(typeof(MatchOddsCalculator), nameof(MatchOddsCalculator.MapChance),
                new[] { typeof(float), typeof(SeriesType) });
            if (mapChance != null)
            {
                harmony.Patch(mapChance, postfix: new HarmonyMethod(typeof(SimOddsModule), nameof(OnMapChancePostfix)));
                patched++;
            }
            else
            {
                SimFixKitPlugin._log.LogWarning("[SimFixKit][SimOdds] MatchOddsCalculator.MapChance not found.");
            }

            // Live 3D sim / abandoned-match continuation round odds (RVA=0xD26280, Shared=1).
            var roundChance = AccessTools.Method(typeof(MatchAIGenerator), nameof(MatchAIGenerator.RoundChanceForMapChance));
            if (roundChance != null)
            {
                harmony.Patch(roundChance, postfix: new HarmonyMethod(typeof(SimOddsModule), nameof(OnRoundChancePostfix)));
                patched++;
            }
            else
            {
                SimFixKitPlugin._log.LogWarning("[SimFixKit][SimOdds] MatchAIGenerator.RoundChanceForMapChance not found.");
            }

            if (patched > 0)
                SimFixKitPlugin._log.LogInfo($"[SimFixKit][SimOdds] patched {patched}/2 odds hooks (MatchOddsCalculator.MapChance + MatchAIGenerator.RoundChanceForMapChance).");
        }

        private static double Steepen(double p)
        {
            if (!SimFixKitPlugin.EnableOddsSteepening.Value) return p;
            double k = SimFixKitPlugin.OddsSteepness.Value;
            if (!double.IsFinite(k) || k <= 0.0 || Math.Abs(k - 1.0) < 0.001 || !(p > 0.0 && p < 1.0)) return p;
            double logOdds = k * Math.Log(p / (1.0 - p));
            return 1.0 / (1.0 + Math.Exp(-logOdds));
        }

        private static void OnMapChancePostfix(ref float __result)
        {
            double p = __result;
            if (!(p > 0.0 && p < 1.0)) return;
            double remapped = Steepen(p);
            if (double.IsFinite(remapped))
                __result = (float)Math.Clamp(remapped, 0.01, 0.99);
        }

        private static void OnRoundChancePostfix(ref double __result)
        {
            __result = Steepen(__result);
        }
    }
}
