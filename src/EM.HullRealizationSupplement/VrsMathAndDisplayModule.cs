using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace EM.HullRealizationSupplement
{
    /// <summary>
    /// VRS calculation and match-details display:
    /// 1. Applies BO1/BO3/BO5 map-score weighting in VrsModel.SingleMatch, MatchesEngine.GetERSChange, and RecordERSResults.
    /// 2. Formats rounded-zero deltas in MatchERSDetails.Setup as "+0" / "-0" (or one-decimal hints) with distinct colors.
    /// </summary>
    public static class VrsMathAndDisplayModule
    {
        private static readonly Color SubOneWinColor = new(0.55f, 0.80f, 0.62f, 1f);
        private static readonly Color NeutralZeroColor = new(0.68f, 0.72f, 0.78f, 1f);

        private static ManualLogSource _log;

        // VrsModel.Compute replay tracking
        private static int _inComputeDepth;
        private static VrsModel _activeModel;
        private static StandingsLedger _activeLedger;
        private static int _h2hCursor;

        // Bounded cache: matchId -> BO1/BO3/BO5 series-map factor
        private static readonly Dictionary<string, double> SeriesFactorCache = new(StringComparer.Ordinal);
        private static readonly Queue<string> SeriesFactorOrder = new();
        private const int MaxSeriesCacheSize = 8192;

        // PopupMatchDetailsSetup tracking so MatchERSDetails.Setup knows which match is being displayed
        private static DataMatch _activePopupMatch;

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _log = log;

            PatchSafe(harmony, typeof(VrsModel), nameof(VrsModel.Compute),
                prefix: nameof(OnVrsComputePrefix), finalizer: nameof(OnVrsComputeFinalizer));
            PatchSafe(harmony, typeof(VrsModel), nameof(VrsModel.SingleMatch),
                prefix: nameof(OnVrsSingleMatchPrefix));

            PatchSafe(harmony, typeof(MatchesEngine), nameof(MatchesEngine.GetERSChange),
                prefix: nameof(OnGetErsChangePrefix));
            PatchSafe(harmony, typeof(MatchesEngine), nameof(MatchesEngine.RecordERSResults),
                postfix: nameof(OnRecordErsResultsPostfix));

            PatchSafe(harmony, typeof(PopupMatchDetailsSetup), nameof(PopupMatchDetailsSetup.Setup),
                prefix: nameof(OnPopupMatchDetailsSetupPrefix),
                postfix: nameof(OnPopupMatchDetailsSetupPostfix),
                finalizer: nameof(OnPopupMatchDetailsSetupFinalizer));
            PatchSafe(harmony, typeof(MatchERSDetails), nameof(MatchERSDetails.Setup),
                postfix: nameof(OnMatchErsDetailsSetupPostfix));

            _log.LogInfo("[HullRealization] Hooked VrsModel, MatchesEngine, PopupMatchDetailsSetup & MatchERSDetails (continuous VRS + BO3/BO5 weighting + neutral +0/-0).");
        }

        private static void PatchSafe(Harmony harmony, Type t, string method, string prefix = null, string postfix = null, string finalizer = null)
        {
            try
            {
                var m = AccessTools.Method(t, method);
                if (m == null) { _log.LogWarning($"[HullRealization] Missing {t.Name}.{method}"); return; }
                harmony.Patch(m,
                    prefix != null ? new HarmonyMethod(typeof(VrsMathAndDisplayModule), prefix) : null,
                    postfix != null ? new HarmonyMethod(typeof(VrsMathAndDisplayModule), postfix) : null,
                    finalizer: finalizer != null ? new HarmonyMethod(typeof(VrsMathAndDisplayModule), finalizer) : null);
            }
            catch (Exception ex)
            {
                _log.LogWarning($"[HullRealization] Patch error {t.Name}.{method}: {ex.Message}");
            }
        }

        /// <summary>
        /// Pure series & map-score decisiveness multiplier centered around 1.00:
        /// - BO5: 3:0 -> 1.20, 3:1 -> 1.08, 3:2 -> 0.95
        /// - BO3: 2:0 -> 1.10, 2:1 -> 0.92
        /// - BO1: 0.88 (optionally refined ±5% by round margin when inspectMapRounds=true)
        /// </summary>
        public static double ComputeSeriesMapFactorPure(SeriesType seriesType, int winnerMaps, int loserMaps, double? avgRoundDiff = null)
        {
            double baseFactor;
            if (seriesType == SeriesType.Bo5 || winnerMaps >= 3)
            {
                baseFactor = loserMaps <= 0 ? 1.20 : (loserMaps == 1 ? 1.08 : 0.95);
            }
            else if (seriesType == SeriesType.Bo3 || winnerMaps == 2)
            {
                baseFactor = loserMaps <= 0 ? 1.10 : 0.92;
            }
            else
            {
                baseFactor = 0.88;
            }

            if (avgRoundDiff.HasValue && !double.IsNaN(avgRoundDiff.Value))
            {
                // Gentle round-margin refinement around a typical 13:9 (+4 round diff) map win
                double maxShift = seriesType == SeriesType.Bo1 ? 0.05 : 0.03;
                double normalized = Math.Clamp((avgRoundDiff.Value - 4.0) / 8.0, -1.0, 1.0);
                baseFactor += normalized * maxShift;
            }

            return Math.Clamp(baseFactor, 0.80, 1.25);
        }

        private static double ComputeSeriesMapFactor(DataMatch match, bool inspectMapRounds)
        {
            if (match == null) return 1.0;

            int s1 = Math.Max(0, match.Team1Score);
            int s2 = Math.Max(0, match.Team2Score);
            int wMaps = Math.Max(s1, s2);
            int lMaps = Math.Min(s1, s2);

            double? avgRd = null;
            if (inspectMapRounds)
            {
                try
                {
                    string winId = match.WinnerId;
                    string loseId = match.LosserId;
                    var maps = match.MapStats;
                    if (!string.IsNullOrEmpty(winId) && !string.IsNullOrEmpty(loseId) && maps != null && maps.Count > 0)
                    {
                        double sum = 0;
                        int n = 0;
                        for (int i = 0; i < maps.Count; i++)
                        {
                            var ms = maps.get_Item(i);
                            if (ms == null) continue;
                            int wr = ms.GetTeamScore(winId);
                            int lr = ms.GetTeamScore(loseId);
                            if (wr > 0 || lr > 0)
                            {
                                sum += (wr - lr);
                                n++;
                            }
                        }
                        if (n > 0) avgRd = sum / n;
                    }
                }
                catch { }
            }

            double factor = ComputeSeriesMapFactorPure(match.SeriesType, wMaps, lMaps, avgRd);

            if (!string.IsNullOrEmpty(match.Id))
            {
                bool exists = SeriesFactorCache.ContainsKey(match.Id);
                if (!exists)
                {
                    while (SeriesFactorOrder.Count >= MaxSeriesCacheSize)
                    {
                        string oldest = SeriesFactorOrder.Dequeue();
                        SeriesFactorCache.Remove(oldest);
                    }
                    SeriesFactorOrder.Enqueue(match.Id);
                    SeriesFactorCache[match.Id] = factor;
                }
                else if (inspectMapRounds)
                {
                    SeriesFactorCache[match.Id] = factor;
                }
            }

            return factor;
        }

        private static double GetCachedSeriesFactor(string matchId)
        {
            if (string.IsNullOrEmpty(matchId)) return 1.0;
            if (SeriesFactorCache.TryGetValue(matchId, out double cached))
                return cached;

            try
            {
                // Read SeriesType, Team1Score, Team2Score, and MapStats round margins consistently with SingleMatch/PopupMatchDetails.
                var dm = MatchStorage.Get(matchId);
                if (dm != null)
                    return ComputeSeriesMapFactor(dm, inspectMapRounds: true);
            }
            catch { }

            return 1.0;
        }

        private static double GetVanillaTierWeight(TournamentType tier) => tier switch
        {
            TournamentType.T1 => 1.0,
            TournamentType.Major => 1.0,
            TournamentType.T2 => 0.5,
            TournamentType.T3 => 0.25,
            TournamentType.T4 => 0.10,
            _ => 0.25
        };

        private static bool IsValidRankedMatch(DataMatch match, bool givenAway)
        {
            if (match == null) return false;
            if (match.Type == TypeMatch.TRAINING) return false;
            if (string.IsNullOrEmpty(match.TournamentId)) return false;
            if (match.ByTechicalIssue && !givenAway) return false;
            return true;
        }

        private static double ComputeRawWinnerDelta(DataMatch match, bool givenAway, bool inspectMapRounds)
        {
            if (!IsValidRankedMatch(match, givenAway)) return 0.0;

            var winner = match.IsTeamOneWon ? match.Team1 : match.Team2;
            var loser = match.IsTeamOneWon ? match.Team2 : match.Team1;
            if (winner == null || loser == null) return 0.0;

            var tourney = DataTournaments.Get(match.TournamentId);
            double tierWeight = tourney != null ? GetVanillaTierWeight(tourney.Tier) : 0.25;
            double seriesFactor = (SupplementConfig.EnableSeriesMapScoreWeighting?.Value ?? true)
                ? ComputeSeriesMapFactor(match, inspectMapRounds)
                : 1.0;

            double info = Math.Clamp(tierWeight * seriesFactor, 0.02, 1.50);
            return VrsModel.WinnerDelta(winner.ERS, loser.ERS, info);
        }

        // =====================================================================
        // HARMONY HOOKS
        // =====================================================================
        private static void OnVrsComputePrefix(VrsModel __instance, StandingsLedger ledger)
        {
            _inComputeDepth++;
            if (_inComputeDepth == 1)
            {
                _activeModel = __instance;
                _activeLedger = ledger;
                _h2hCursor = 0;
            }
        }

        private static Exception OnVrsComputeFinalizer(Exception __exception)
        {
            if (_inComputeDepth > 0) _inComputeDepth--;
            if (_inComputeDepth == 0)
            {
                _activeModel = null;
                _activeLedger = null;
                _h2hCursor = 0;
            }
            return __exception;
        }

        private static void OnVrsSingleMatchPrefix(ref double info)
        {
            if (_inComputeDepth <= 0 || _activeModel == null || _activeLedger == null) return;
            if (!(SupplementConfig.EnableSeriesMapScoreWeighting?.Value ?? true)) return;

            try
            {
                int k = _h2hCursor++;
                var order = _activeModel._order;
                var counted = _activeModel._counted;
                var matches = _activeLedger.Matches;
                if (order == null || counted == null || matches == null) return;
                if (k < 0 || k >= counted.Count || k >= order.Length) return;

                int countedIdx = (int)(order[k] & 0xFFFFFFFFL);
                if (countedIdx < 0 || countedIdx >= counted.Count) return;

                int ledgerIdx = counted.get_Item(countedIdx);
                if (ledgerIdx < 0 || ledgerIdx >= matches.Count) return;

                var sm = matches.get_Item(ledgerIdx);
                if (sm == null || string.IsNullOrEmpty(sm.MatchId)) return;

                double factor = GetCachedSeriesFactor(sm.MatchId);
                if (Math.Abs(factor - 1.0) > 0.001)
                    info = Math.Clamp(info * factor, 0.01, 1.80);
            }
            catch { }
        }

        private static bool OnGetErsChangePrefix(DataMatch match, bool givenAway, ref int __result)
        {
            if (!(SupplementConfig.EnableSeriesMapScoreWeighting?.Value ?? true)) return true;
            try
            {
                double raw = ComputeRawWinnerDelta(match, givenAway, inspectMapRounds: true);
                __result = (int)Math.Round(raw, MidpointRounding.AwayFromZero);
                return false;
            }
            catch
            {
                return true;
            }
        }

        private static void OnRecordErsResultsPostfix(DataMatch match, bool givenAway)
        {
            if (match == null) return;
            if (!(SupplementConfig.EnableSeriesMapScoreWeighting?.Value ?? true)) return;
            try
            {
                double raw = ComputeRawWinnerDelta(match, givenAway, inspectMapRounds: true);
                match.ERSChange = (int)Math.Round(raw, MidpointRounding.AwayFromZero);
            }
            catch { }
        }

        private static void OnPopupMatchDetailsSetupPrefix(string matchId)
        {
            try
            {
                _activePopupMatch = !string.IsNullOrEmpty(matchId) ? MatchStorage.Get(matchId) : null;
            }
            catch
            {
                _activePopupMatch = null;
            }
        }

        private static void OnPopupMatchDetailsSetupPostfix(PopupMatchDetailsSetup __instance)
        {
            if (__instance == null || __instance._ersDetails == null) return;
            var m = __instance._match ?? _activePopupMatch;
            if (m != null && m.ERSChange == 0)
            {
                ApplyZeroDisplayFix(__instance._ersDetails, 0, 0, m);
            }
        }

        private static Exception OnPopupMatchDetailsSetupFinalizer(Exception __exception)
        {
            _activePopupMatch = null;
            return __exception;
        }

        private static void OnMatchErsDetailsSetupPostfix(MatchERSDetails __instance, int t1Ers, int t2ERS)
        {
            ApplyZeroDisplayFix(__instance, t1Ers, t2ERS, _activePopupMatch);
        }

        private static void ApplyZeroDisplayFix(MatchERSDetails details, int t1Ers, int t2ERS, DataMatch match)
        {
            if (details == null) return;
            if (!(SupplementConfig.FixRedZeroVrsDisplay?.Value ?? true)) return;

            try
            {
                // Format rounded-zero deltas on ranked matches.
                if (t1Ers == 0 && t2ERS == 0)
                {
                    bool rankedFinished = match != null && match.IsMatchOver && IsValidRankedMatch(match, givenAway: false);
                    if (rankedFinished)
                    {
                        double raw = ComputeRawWinnerDelta(match, givenAway: false, inspectMapRounds: true);
                        bool showDec = (SupplementConfig.ShowSubOneDecimalHint?.Value ?? false) && raw > 0.005 && raw < 0.5;
                        string rawStr = raw.ToString("0.0", CultureInfo.InvariantCulture);
                        string winTxt = showDec ? "+" + rawStr : "+0";
                        string loseTxt = showDec ? "-" + rawStr : "-0";

                        if (details._t1Ers != null)
                        {
                            details._t1Ers.text = match.IsTeamOneWon ? winTxt : loseTxt;
                            details._t1Ers.color = match.IsTeamOneWon ? SubOneWinColor : NeutralZeroColor;
                        }
                        if (details._t2Ers != null)
                        {
                            details._t2Ers.text = match.IsTeamOneWon ? loseTxt : winTxt;
                            details._t2Ers.color = match.IsTeamOneWon ? NeutralZeroColor : SubOneWinColor;
                        }
                        return;
                    }
                }

                // Unranked or exact zero delta -> neutral slate gray.
                if (t1Ers == 0 && details._t1Ers != null)
                    details._t1Ers.color = NeutralZeroColor;
                if (t2ERS == 0 && details._t2Ers != null)
                    details._t2Ers.color = NeutralZeroColor;
            }
            catch { }
        }
    }
}
