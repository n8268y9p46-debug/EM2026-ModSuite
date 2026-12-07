using System;
using System.Collections.Generic;
using UnityEngine;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace EM.MatchCenterAndLife
{
    internal enum PressPhase
    {
        PreMatch = 0,
        PostMatch = 1
    }

    internal enum PressToneKind
    {
        Assertive = 0,
        Calm = 1,
        Passionate = 2,
        Playful = 3,
        Stern = 4,
        Dismissive = 5
    }

    internal sealed class PressAnswerOption
    {
        public string ToneBadge;
        public string FullReply;
        public PressToneKind Tone;
        public int PrHint;
        public int MoraleHint;
        public int FormHint;
        public int TrustHint;
        public int BudgetHint;
        public int ViewerHint;
        public string Tag;
    }

    internal sealed class PressQuestionItem
    {
        public string Outlet;
        public string ReporterName;
        public string TopicTag;
        public string Question;
        public List<PressAnswerOption> Options = new();
    }

    internal sealed class PressOutcomeView
    {
        public string PhaseLabel;
        public string Outlet;
        public string Question;
        public string ManagerAnswer;
        public string Headline;
        public string MediaReport;
        public string FollowUp;
        public string DeltaSummary;
        public string Verdict;
        public bool IsAiGenerated;
        public List<string> Tags = new();
        public List<string> CommunityComments = new();
    }

    /// <summary>
    /// Pre-Match and Post-Match Press Conference module with FM/EA FC style contextual questions,
    /// per-question bespoke dialogue options with tone tags, strict 3-question cap per phase,
    /// and Consequence-First AI / local narrative simulation.
    /// </summary>
    internal static class PressConferenceModule
    {
        public const int MaxQuestionsPerPhase = 3;

        private static readonly System.Random _rng = new();
        private static readonly Dictionary<string, PressQuestionItem> _aiQuestionCache = new(StringComparer.Ordinal);
        private static readonly HashSet<string> _aiQuestionPending = new(StringComparer.Ordinal);
        private static readonly HashSet<string> _aiQuestionFailed = new(StringComparer.Ordinal);
        private static readonly List<string> _recentTransferEvents = new();
        private static DataMatch _pinnedPreMatch;
        private static DataMatch _pinnedPostMatch;
        private static long _activeRequestToken;
        private static string _inFlightQuestionKey = "";

        public static bool IsBusy { get; private set; }
        public static string LastStatus { get; private set; } = "";
        public static PressOutcomeView LatestOutcome { get; private set; }
        public static bool OpenedFromPreMatchPopup { get; set; }

        public static DataMatch PinnedPreMatch => _pinnedPreMatch;

        public static void ResetSessionState()
        {
            _activeRequestToken++;
            _inFlightQuestionKey = "";
            _aiQuestionCache.Clear();
            _aiQuestionPending.Clear();
            _aiQuestionFailed.Clear();
            _recentTransferEvents.Clear();
            TransferEventWatcher.ResetSessionState();
            _pinnedPreMatch = null;
            _pinnedPostMatch = null;
            IsBusy = false;
            LastStatus = "";
            LatestOutcome = null;
            OpenedFromPreMatchPopup = false;
        }

        public static void PinTargetMatch(PressPhase phase, DataMatch match)
        {
            if (phase == PressPhase.PreMatch) _pinnedPreMatch = match;
            else _pinnedPostMatch = match;
        }

        public static DataMatch GetTargetMatch(PressPhase phase)
        {
            if (phase == PressPhase.PreMatch)
            {
                if (_pinnedPreMatch != null && !_pinnedPreMatch.IsMatchOver && _pinnedPreMatch.Type != TypeMatch.TRAINING)
                    return _pinnedPreMatch;
                _pinnedPreMatch = null;

                var next = ProLifeEngine.FindNextUpcomingUserMatch();
                if (next == null || next.Type == TypeMatch.TRAINING) return null;
                try
                {
                    var today = LifeStateStore.GetGameDate();
                    int yr = Math.Clamp(next.Date.Year, 2000, 2100);
                    int mo = Math.Clamp(next.Date.Month, 1, 12);
                    int dy = Math.Clamp(next.Date.Day, 1, DateTime.DaysInMonth(yr, mo));
                    var mDate = new DateTime(yr, mo, dy);
                    if ((mDate.Date - today.Date).TotalDays > 3) return null;
                }
                catch { }
                return next;
            }

            var latestFinished = AiEcosystemEngine.FindLastFinishedUserMatch(maxDaysAgo: 3);
            if (_pinnedPostMatch != null && _pinnedPostMatch.IsMatchOver && _pinnedPostMatch.Type != TypeMatch.TRAINING &&
                (_pinnedPostMatch.Team1Score > 0 || _pinnedPostMatch.Team2Score > 0))
            {
                // Auto-release stale pinned post-match once a newer official match finishes or >3 days pass.
                bool superseded = latestFinished != null &&
                                  !string.Equals(latestFinished.Id, _pinnedPostMatch.Id, StringComparison.OrdinalIgnoreCase) &&
                                  latestFinished.Date.Ticks >= _pinnedPostMatch.Date.Ticks;
                bool expired = false;
                try
                {
                    var today = LifeStateStore.GetGameDate();
                    int yr = Math.Clamp(_pinnedPostMatch.Date.Year, 2000, 2100);
                    int mo = Math.Clamp(_pinnedPostMatch.Date.Month, 1, 12);
                    int dy = Math.Clamp(_pinnedPostMatch.Date.Day, 1, DateTime.DaysInMonth(yr, mo));
                    expired = (today.Date - new DateTime(yr, mo, dy)).TotalDays > 3;
                }
                catch { }

                if (!superseded && !expired)
                    return _pinnedPostMatch;
            }
            _pinnedPostMatch = null;

            return latestFinished;
        }

        private static string BuildQuestionKey(PressPhase phase, string matchId, int questionIndex) =>
            $"{(int)phase}:{matchId}:{questionIndex}";

        private static int MapLegacyOutletToIndex(string outlet)
        {
            if (string.IsNullOrWhiteSpace(outlet)) return -1;
            if (outlet.IndexOf("HLTV", StringComparison.OrdinalIgnoreCase) >= 0) return 0;
            if (outlet.Contains("完美")) return 1;
            if (outlet.Contains("毒舌")) return 2;
            return -1;
        }

        private static int CountStoredKeys(LifeSaveState st, PressPhase phase, string matchId)
        {
            int count = 0;
            for (int i = 0; i < MaxQuestionsPerPhase; i++)
            {
                if (st.AnsweredPressQuestionKeys.Contains(BuildQuestionKey(phase, matchId, i)))
                    count++;
            }
            return count;
        }

        private static void EnsureLegacyPressMigrated(PressPhase phase, DataMatch match)
        {
            if (match == null || string.IsNullOrEmpty(match.Id)) return;
            var st = LifeStateStore.Current;
            var completedSet = phase == PressPhase.PreMatch ? st.CompletedPrePressMatchIds : st.CompletedPostPressMatchIds;
            if (!completedSet.Contains(match.Id)) return;
            if (CountStoredKeys(st, phase, match.Id) > 0) return;

            string phaseLabel = phase == PressPhase.PreMatch ? "赛前发布会" : "赛后发布会";
            var matchedIndices = new HashSet<int>();
            for (int i = 0; i < st.PressHistory.Count; i++)
            {
                var rec = st.PressHistory[i];
                if (rec == null) continue;
                if (!string.Equals(rec.MatchId, match.Id, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(rec.Phase, phaseLabel, StringComparison.Ordinal)) continue;
                int idx = MapLegacyOutletToIndex(rec.Outlet);
                if (idx >= 0 && idx < MaxQuestionsPerPhase)
                    matchedIndices.Add(idx);
            }

            if (matchedIndices.Count > 0)
            {
                foreach (int idx in matchedIndices)
                    st.AnsweredPressQuestionKeys.Add(BuildQuestionKey(phase, match.Id, idx));
                if (matchedIndices.Count < MaxQuestionsPerPhase)
                    completedSet.Remove(match.Id);
            }
            else
            {
                for (int i = 0; i < MaxQuestionsPerPhase; i++)
                    st.AnsweredPressQuestionKeys.Add(BuildQuestionKey(phase, match.Id, i));
            }
            LifeStateStore.Save();
        }

        public static bool IsQuestionAlreadyAnswered(PressPhase phase, DataMatch match, int questionIndex)
        {
            if (match == null || string.IsNullOrEmpty(match.Id)) return false;
            if (questionIndex < 0 || questionIndex >= MaxQuestionsPerPhase) return false;
            EnsureLegacyPressMigrated(phase, match);
            return LifeStateStore.Current.AnsweredPressQuestionKeys.Contains(BuildQuestionKey(phase, match.Id, questionIndex));
        }

        public static int GetAnsweredQuestionCount(PressPhase phase, DataMatch match)
        {
            if (match == null || string.IsNullOrEmpty(match.Id)) return 0;
            EnsureLegacyPressMigrated(phase, match);
            return CountStoredKeys(LifeStateStore.Current, phase, match.Id);
        }

        public static int FindFirstUnansweredQuestionIndex(PressPhase phase, DataMatch match)
        {
            if (match == null || string.IsNullOrEmpty(match.Id)) return 0;
            for (int i = 0; i < MaxQuestionsPerPhase; i++)
            {
                if (!IsQuestionAlreadyAnswered(phase, match, i))
                    return i;
            }
            return 0;
        }

        public static bool IsMatchPressAlreadyHeld(PressPhase phase, DataMatch match)
        {
            if (match == null || string.IsNullOrEmpty(match.Id)) return false;
            return GetAnsweredQuestionCount(phase, match) >= MaxQuestionsPerPhase;
        }

        public static string DescribeTargetMatch(PressPhase phase, DataMatch match)
        {
            if (match == null)
                return phase == PressPhase.PreMatch
                    ? "暂无可召开的赛前发布会：未来 3 天内没有已排期的正式比赛。"
                    : "暂无可召开的赛后发布会：最近 3 天内没有已完赛的正式比赛。";

            string myId = GlobalValues.TeamId ?? "";
            string myClub = GlobalValues.DataTeam?.Name ?? "本队";
            string oppId = match.Team1Id == myId ? match.Team2Id : match.Team1Id;
            string opp = AiEcosystemEngine.GetOpponentName(match);
            string tour = AiEcosystemEngine.GetTourneyName(match);
            if (phase == PressPhase.PreMatch)
            {
                int oppRank = !string.IsNullOrEmpty(oppId) ? AiEcosystemEngine.GetUserVrsRank(oppId, out _) : 99;
                string rankTag = oppRank > 0 && oppRank < 99 ? $" (VRS #{oppRank})" : "";
                return $"下一场正赛：{tour} ({match.SeriesType}) · 我方 {myClub} 对阵 {opp}{rankTag} ({match.Date.Year}-{match.Date.Month:D2}-{match.Date.Day:D2})";
            }

            bool weT1 = match.Team1Id == myId;
            int us = weT1 ? match.Team1Score : match.Team2Score;
            int them = weT1 ? match.Team2Score : match.Team1Score;
            string mvpInfo = AiEcosystemEngine.FormatMvpWithSide(match, myId);
            string mvpTag = string.IsNullOrEmpty(mvpInfo) ? "" : $" · MVP: {mvpInfo}";
            string roundTag = AiEcosystemEngine.FormatMatchScoreWithRounds(match, myId, includeVerdict: true);
            return $"最近正赛：{tour} ({match.SeriesType}) · 我方 {myClub} {us}:{them} {opp} ({(us >= them ? "我方胜" : "我方负")}{roundTag}){mvpTag}";
        }

        private sealed class MatchPressContext
        {
            public string Club = "本队";
            public string Opp = "对手";
            public string Tour = "正赛";
            public string Series = "BO3";
            public int MyRank = 15;
            public int OppRank = 15;
            public string StarNick = "核心选手";
            public string IglNick = "场上指挥";
            public string SlumpNick = "主力步枪手";
            public int SlumpForm = 75;
            public string DramaPlayerNick = "";
            public string OppStarNick = "对手王牌";
            public string OurPickMap = "优势图";
            public string OppPickMap = "对手首选图";
            public int RecentWins;
            public int RecentLosses;
            public int Us;
            public int Them;
            public bool Won;
            public string MvpNick = "";
            public bool MvpIsOurs;
            public int Seed;
            public AiEcosystemEngine.MatchRoundAnalysis RoundInfo = new();

            public string ScoreDisplay => RoundInfo != null && RoundInfo.HasMapScores && !string.IsNullOrEmpty(RoundInfo.MapsCompact)
                ? (RoundInfo.IsBo1 ? RoundInfo.MapsCompact : $"{Us}:{Them}（{RoundInfo.MapsCompact}）")
                : $"{Us}:{Them}";

            public bool IsHeavyFavorite => OppRank - MyRank >= 10;
            public bool IsUnderdog => MyRank - OppRank >= 8;
            public bool IsClashOfTitans => MyRank <= 8 && OppRank <= 8;
            public bool IsHotStreak => RecentWins >= 3 && RecentLosses == 0;
            public bool IsSlump => RecentLosses >= 2;
            public bool IsSweep => Won && (RoundInfo != null && RoundInfo.HasMapScores ? RoundInfo.IsDominantSweep : (Them == 0 && Us >= 2));
            public bool IsCloseWin => Won && (RoundInfo != null && RoundInfo.HasMapScores ? RoundInfo.IsNailBiter : Them > 0);
            public bool IsUpsetWin => Won && IsUnderdog;
            public bool IsUpsetLoss => !Won && IsHeavyFavorite;
            public bool IsSweptLoss => !Won && (RoundInfo != null && RoundInfo.HasMapScores ? RoundInfo.IsDominantLoss : (Us == 0 && Them >= 2));
        }

        private static MatchPressContext CaptureContext(PressPhase phase, DataMatch match)
        {
            var c = new MatchPressContext
            {
                Club = GlobalValues.DataTeam?.Name ?? "本队",
                Opp = AiEcosystemEngine.GetOpponentName(match),
                Tour = AiEcosystemEngine.GetTourneyName(match),
                Series = match.SeriesType.ToString(),
                Seed = StableHash($"{match.Id}:{(int)phase}")
            };

            try
            {
                string myId = GlobalValues.TeamId ?? "";
                string oppId = match.Team1Id == myId ? match.Team2Id : match.Team1Id;
                c.MyRank = AiEcosystemEngine.GetUserVrsRank(myId, out _);
                c.OppRank = AiEcosystemEngine.GetUserVrsRank(oppId, out _);

                var myTeam = GlobalValues.DataTeam;
                if (myTeam != null && !string.IsNullOrWhiteSpace(myTeam.FirstPickMap))
                    c.OurPickMap = myTeam.FirstPickMap;

                var oppTeam = !string.IsNullOrEmpty(oppId) ? DataTeams.Get(oppId) : null;
                if (oppTeam != null)
                {
                    if (!string.IsNullOrWhiteSpace(oppTeam.FirstPickMap))
                        c.OppPickMap = oppTeam.FirstPickMap;

                    if (oppTeam.MainSquad != null && oppTeam.MainSquad.Count > 0)
                    {
                        DataPlayer bestOpp = null;
                        for (int i = 0; i < oppTeam.MainSquad.Count; i++)
                        {
                            var op = DataPlayers.Get(oppTeam.MainSquad.get_Item(i));
                            if (op != null && (bestOpp == null || op.Rating > bestOpp.Rating))
                                bestOpp = op;
                        }
                        if (bestOpp != null && !string.IsNullOrWhiteSpace(bestOpp.Nick))
                            c.OppStarNick = bestOpp.Nick;
                    }
                }

                var players = ProLifeEngine.GetUserPlayers();
                if (players.Count > 0)
                {
                    DataPlayer star = players[0];
                    DataPlayer igl = null;
                    DataPlayer lowestForm = players[0];
                    DataPlayer drama = null;

                    for (int i = 0; i < players.Count; i++)
                    {
                        var p = players[i];
                        if (p == null) continue;
                        if (p.Rating > star.Rating) star = p;
                        if (p.IsIGL && igl == null) igl = p;
                        if (p.Form < lowestForm.Form) lowestForm = p;
                        if (drama == null && (p.WantsTransfer || p.WageDemandPending)) drama = p;
                    }

                    c.StarNick = star.Nick;
                    c.IglNick = (igl ?? (players.Count > 1 ? players[1] : star)).Nick;
                    if (lowestForm == star && players.Count > 1)
                    {
                        // Pick a different player for secondary spotlight when star happens to have lowest form.
                        for (int i = 0; i < players.Count; i++)
                        {
                            if (players[i] != star) { lowestForm = players[i]; break; }
                        }
                    }
                    c.SlumpNick = lowestForm.Nick;
                    c.SlumpForm = lowestForm.Form;
                    if (drama != null) c.DramaPlayerNick = drama.Nick;
                }

                var (w, l, _) = ProLifeEngine.SummarizeRecentOfficialForm();
                c.RecentWins = w;
                c.RecentLosses = l;

                bool weT1 = match.Team1Id == myId;
                c.Us = weT1 ? match.Team1Score : match.Team2Score;
                c.Them = weT1 ? match.Team2Score : match.Team1Score;
                c.Won = c.Us >= c.Them;
                c.RoundInfo = AiEcosystemEngine.AnalyzeMatchRounds(match, myId);

                if (!string.IsNullOrEmpty(match.MVPId))
                {
                    var mvp = DataPlayers.Get(match.MVPId);
                    if (mvp != null && !string.IsNullOrWhiteSpace(mvp.Nick))
                    {
                        c.MvpNick = mvp.Nick;
                        c.MvpIsOurs = players.Exists(p => p != null && string.Equals(p.Id, mvp.Id, StringComparison.OrdinalIgnoreCase));
                    }
                }
            }
            catch { }

            return c;
        }

        private static int StableHash(string s)
        {
            unchecked
            {
                int h = 23;
                if (s != null)
                {
                    for (int i = 0; i < s.Length; i++)
                        h = h * 31 + s[i];
                }
                return h & 0x7FFFFFFF;
            }
        }

        private static PressAnswerOption Opt(
            string badge,
            string reply,
            PressToneKind tone,
            int pr,
            int morale,
            int form,
            int trust,
            int budget,
            int viewers,
            string tag) => new()
        {
            ToneBadge = badge,
            FullReply = reply,
            Tone = tone,
            PrHint = pr,
            MoraleHint = morale,
            FormHint = form,
            TrustHint = trust,
            BudgetHint = budget,
            ViewerHint = viewers,
            Tag = tag
        };

        public static List<PressQuestionItem> BuildContextualQuestions(PressPhase phase, DataMatch match)
        {
            if (match == null)
                return new List<PressQuestionItem>();

            DecayMediaRelationsOnNewPress(phase, match);
            var c = CaptureContext(phase, match);
            var list = phase == PressPhase.PreMatch
                ? new List<PressQuestionItem>
                {
                    BuildPreMatchTacticalQuestion(c),
                    BuildPreMatchSquadQuestion(c),
                    BuildPreMatchMediaDramaQuestion(c)
                }
                : new List<PressQuestionItem>
                {
                    BuildPostMatchStoryQuestion(c),
                    BuildPostMatchLockerRoomQuestion(c),
                    BuildPostMatchHardballQuestion(c)
                };
            ApplyReporterReplacements(list);
            var aiQuestion = GetCachedAiQuestion(phase, match, list.Count - 1);
            if (aiQuestion != null && list.Count > 0)
                list[list.Count - 1] = aiQuestion;
            return list;
        }

        private static void DecayMediaRelationsOnNewPress(PressPhase phase, DataMatch match)
        {
            if (match == null || string.IsNullOrEmpty(match.Id)) return;
            try
            {
                var st = LifeStateStore.Current;
                if (st == null) return;
                string key = $"{(int)phase}:{match.Id}";
                if (string.Equals(st.LastDecayedPressMatchKey, key, StringComparison.OrdinalIgnoreCase))
                    return;

                st.LastDecayedPressMatchKey = key;
                bool changed = false;
                if (st.BannedReporters != null && st.BannedReporters.Count > 0)
                {
                    for (int i = st.BannedReporters.Count - 1; i >= 0; i--)
                    {
                        var b = st.BannedReporters[i];
                        if (b == null) { st.BannedReporters.RemoveAt(i); changed = true; continue; }
                        b.RemainingPresses--;
                        if (b.RemainingPresses <= 0)
                            st.BannedReporters.RemoveAt(i);
                        changed = true;
                    }
                }
                if (st.MediaClimateRemainingPresses > 0)
                {
                    st.MediaClimateRemainingPresses--;
                    if (st.MediaClimateRemainingPresses <= 0)
                        st.MediaClimate = "normal";
                    changed = true;
                }
                if (changed)
                    LifeStateStore.Save();
            }
            catch { }
        }

        private static bool IsReporterBanned(LifeSaveState st, string reporterName, string outlet)
        {
            if (st?.BannedReporters == null || st.BannedReporters.Count == 0) return false;
            for (int i = 0; i < st.BannedReporters.Count; i++)
            {
                var b = st.BannedReporters[i];
                if (b == null || b.RemainingPresses <= 0) continue;
                if (!string.IsNullOrWhiteSpace(b.ReporterName) && !string.IsNullOrWhiteSpace(reporterName) &&
                    (reporterName.IndexOf(b.ReporterName, StringComparison.OrdinalIgnoreCase) >= 0 ||
                     b.ReporterName.IndexOf(reporterName, StringComparison.OrdinalIgnoreCase) >= 0))
                    return true;
                if (!string.IsNullOrWhiteSpace(b.Outlet) && !string.IsNullOrWhiteSpace(outlet) &&
                    string.Equals(b.Outlet, outlet, StringComparison.OrdinalIgnoreCase) &&
                    string.IsNullOrWhiteSpace(b.ReporterName))
                    return true;
            }
            return false;
        }

        private static void ApplyReporterReplacements(List<PressQuestionItem> list)
        {
            if (list == null || list.Count == 0) return;
            try
            {
                var st = LifeStateStore.Current;
                if (st == null) return;
                bool cautious = string.Equals(st.MediaClimate, "cautious", StringComparison.OrdinalIgnoreCase) &&
                                st.MediaClimateRemainingPresses > 0;
                for (int i = 0; i < list.Count; i++)
                {
                    var q = list[i];
                    if (q == null) continue;
                    bool banned = IsReporterBanned(st, q.ReporterName, q.Outlet);
                    if (banned)
                    {
                        if (q.ReporterName.IndexOf("Milan", StringComparison.OrdinalIgnoreCase) >= 0)
                            q.ReporterName = "Lucas · HLTV（替补记者）";
                        else if (q.ReporterName.IndexOf("小K", StringComparison.OrdinalIgnoreCase) >= 0)
                            q.ReporterName = "阿哲 · 完美电竞（替补记者）";
                        else if (q.ReporterName.IndexOf("Duncan", StringComparison.OrdinalIgnoreCase) >= 0)
                            q.ReporterName = "Sam · 外媒特派（替补记者）";
                        else
                            q.ReporterName = $"{q.Outlet} · 替补记者";
                    }
                    if (cautious && !string.IsNullOrEmpty(q.Question) && !q.Question.StartsWith("（"))
                    {
                        q.Question = "（措辞谨慎地）经理您好，冒昧请教一个问题：" + q.Question;
                    }
                }
            }
            catch { }
        }

        private static string RecordMediaRelationFromDecision(AiConsequences cons, PressQuestionItem question)
        {
            if (cons == null || question == null) return "";
            try
            {
                var st = LifeStateStore.Current;
                if (st == null) return "";
                bool changed = false;
                string note = "";

                if (cons.BanReporter)
                {
                    string repName = !string.IsNullOrWhiteSpace(cons.BannedReporterName)
                        ? cons.BannedReporterName.Trim()
                        : (question.ReporterName ?? question.Outlet ?? "记者").Trim();
                    int dot = repName.IndexOf('·');
                    string shortRep = dot > 0 ? repName.Substring(0, dot).Trim() : repName;
                    string reason = !string.IsNullOrWhiteSpace(cons.BanReason) ? cons.BanReason.Trim() : "经理当场要求收证/禁入";

                    st.BannedReporters ??= new List<BannedReporterRecord>();
                    st.BannedReporters.RemoveAll(b => b != null && string.Equals(b.ReporterName, shortRep, StringComparison.OrdinalIgnoreCase));
                    st.BannedReporters.Insert(0, new BannedReporterRecord
                    {
                        ReporterName = shortRep,
                        Outlet = question.Outlet ?? "",
                        BannedDate = LifeStateStore.GetGameDate().ToString("yyyy-MM-dd"),
                        Reason = reason,
                        RemainingPresses = 6
                    });
                    while (st.BannedReporters.Count > 10)
                        st.BannedReporters.RemoveAt(st.BannedReporters.Count - 1);

                    string climate = cons.MediaClimateShift is "cautious" or "hostile" ? cons.MediaClimateShift : "cautious";
                    st.MediaClimate = climate;
                    st.MediaClimateRemainingPresses = 4;
                    changed = true;
                    note = $"已触发媒体收证/禁入：{shortRep} 将暂时缺席后续发布会，新记者提问将更{(climate == "cautious" ? "斟酌谨慎" : "紧绷")}";
                    LifeStateStore.AppendLog("媒体禁令", $"{shortRep}（{question.Outlet}）被禁止出席后续发布会：{reason}");
                }
                else if (cons.MediaClimateShift is "cautious" or "hostile")
                {
                    st.MediaClimate = cons.MediaClimateShift;
                    st.MediaClimateRemainingPresses = 3;
                    changed = true;
                }

                if (changed)
                    LifeStateStore.Save();
                return note;
            }
            catch { return ""; }
        }

        public static void NotifyTransferEvent(string summary)
        {
            if (string.IsNullOrWhiteSpace(summary)) return;
            _recentTransferEvents.Insert(0, summary.Trim());
            while (_recentTransferEvents.Count > 6)
                _recentTransferEvents.RemoveAt(_recentTransferEvents.Count - 1);
        }

        public static string GetPendingTransferContext()
        {
            if (_recentTransferEvents.Count == 0)
            {
                string latest = TransferEventWatcher.GetLatestTransferEmailSummary();
                return string.IsNullOrEmpty(latest) ? "" : "- " + latest;
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < _recentTransferEvents.Count; i++)
                sb.AppendLine($"- {_recentTransferEvents[i]}");
            return sb.ToString().Trim();
        }

        private static string AiQuestionKey(PressPhase phase, DataMatch match, int slot)
        {
            if (match == null || string.IsNullOrEmpty(match.Id)) return "";
            return $"{phase}|{match.Id}|{slot}";
        }

        public static PressQuestionItem GetCachedAiQuestion(PressPhase phase, DataMatch match, int slot)
        {
            string key = AiQuestionKey(phase, match, slot);
            return !string.IsNullOrEmpty(key) && _aiQuestionCache.TryGetValue(key, out var q) ? q : null;
        }

        public static void EnsureAiQuestion(PressPhase phase, DataMatch match, int slot, Action onReady)
        {
            if (match == null || string.IsNullOrEmpty(match.Id)) return;
            if (IsQuestionAlreadyAnswered(phase, match, slot)) return;
            if (!AiEcosystemEngine.CanUseAi(AiRole.PressConference, isAutoTrigger: false)) return;
            string key = AiQuestionKey(phase, match, slot);
            if (string.IsNullOrEmpty(key) || _aiQuestionCache.ContainsKey(key) || _aiQuestionFailed.Contains(key) || !_aiQuestionPending.Add(key))
                return;

            long reqToken = _activeRequestToken;
            string ctx = AiEcosystemEngine.BuildLiveClubContextSnapshot();
            string scenario = DescribeTargetMatch(phase, match) +
                "\n请从历史交手、双方近期比赛、VRS排名、主力球员个人状态/士气/体能、以及近期发布会/董事会/直播/慈善/开箱/商业活动等场外事件中，至少引用两个具体事实来提问。";
            string transferCtx = GetPendingTransferContext();
            if (!string.IsNullOrEmpty(transferCtx))
                scenario += "\n【近期转会/租借/合同/青训变动事件（必须优先围绕这些真实事件提问，分析财务、阵容深度、青训培养、球员信心和舆论影响）】\n" + transferCtx;
            string mediaCtx = AiEcosystemEngine.BuildMediaClimateContext();
            if (!string.IsNullOrEmpty(mediaCtx))
                scenario += "\n【媒体关系与记者禁令（必须严格遵守：更换被禁记者姓名，并按当前采访氛围调整提问分寸）】\n" + mediaCtx;

            const string systemPrompt =
                "你是《Esports Manager 2026》的AI数据记者兼舆论评审。你必须基于用户提供的真实游戏数据，提出一条有具体数据支撑、有新闻张力、并且与当前赛前/赛后语境强相关的中文提问。" +
                "不要泛泛而谈，至少引用两个具体事实（历史交手、近期战绩、双方VRS排名、主力/替补身份、球员状态/士气/体能/合同、发布会/董事会/直播/慈善/开箱/商业活动等）。" +
                "【视角、伤病与自然人话铁律】：严格区分玩家俱乐部（我方）与对手俱乐部，区分我方队员与对手队员（包括MVP归属），区分主力首发与替补席，尊重选手真实的受伤/生病/休假/外出活动状态（不得把因伤休养误当成被无故雪藏）；若涉及转会/租借事件，必须严格分清是我方引援买入还是对方求购我方队员，邮件正文中的“我们”指代发件方而非玩家俱乐部；说话必须像资深一线记者与职业经理，准确引用档案中的选手 Major 冠军、年度 TOP、赛事 MVP 与队伍冠军荣誉（若某项历史细节未在简报展开，严禁以业余考据口吻反问年份或质疑真伪），严禁口播“评分XX/Form XX/士气XX”等游戏内部量化数值；评价比赛必须结合赛制（BO1/BO3/BO5）与具体小分（BO1中1:0绝不等于零封，必须区分13:0剃光头、13:1-13:4碾压、13:5-13:8稳健、13:9-13:11/加时险胜；BO3/BO5需兼顾大比分与每图小分/决胜图走势）；未提供的数字严禁编造。" +
                "严格只输出一个合法JSON对象，不要Markdown代码块，不要多余解释。结构：{" +
                "\"outlet\":\"媒体名\",\"reporter\":\"记者名\",\"topic\":\"议题标签\",\"question\":\"提问内容\",\"options\":[" +
                "{\"badge\":\"四字语气\",\"reply\":\"经理现场回答\",\"tone\":\"assertive|calm|passionate|playful|stern|dismissive\",\"tag\":\"短标签\"}]}" +
                "。options必须恰好4条，语气各不相同，回答必须具体回应提问中的事实。";
            string userPrompt = "【当前俱乐部与赛事真实数据】\n" + ctx + "\n\n【本次发布会场景】\n" + scenario;

            AiEcosystemEngine.RequestRawChat(systemPrompt, userPrompt, 4096, (raw, error) =>
            {
                _aiQuestionPending.Remove(key);
                if (reqToken != _activeRequestToken) return;

                var generated = string.IsNullOrWhiteSpace(raw) ? null : ParseAiQuestionFromContent(raw);
                if (generated != null)
                {
                    _aiQuestionCache[key] = generated;
                    onReady?.Invoke();
                }
                else
                {
                    _aiQuestionFailed.Add(key);
                    if (!string.IsNullOrEmpty(error) && error != "场景或存档已切换")
                        LastStatus = "AI 记者提问已回退本地题库（" + AiEcosystemEngine.Truncate(error, 56) + "）";
                }
            }, temperature: 0.85, requireCareerScene: true);
        }

        private static PressQuestionItem ParseAiQuestionFromContent(string content)
        {
            try
            {
                string cleaned = AiEcosystemEngine.StripReasoningBlocks(content);
                if (string.IsNullOrWhiteSpace(cleaned)) return null;
                int first = cleaned.IndexOf('{');
                int last = cleaned.LastIndexOf('}');
                if (first < 0 || last <= first) return null;
                using var doc = JsonDocument.Parse(cleaned.Substring(first, last - first + 1));
                var root = doc.RootElement;
                var q = new PressQuestionItem
                {
                    Outlet = AiEcosystemEngine.StripUnsupportedSymbols(GetJsonString(root, "outlet", "AI 数据记者")),
                    ReporterName = AiEcosystemEngine.StripUnsupportedSymbols(GetJsonString(root, "reporter", "DataLab · AI 记者")),
                    TopicTag = AiEcosystemEngine.StripUnsupportedSymbols(GetJsonString(root, "topic", "数据深挖")),
                    Question = AiEcosystemEngine.StripUnsupportedSymbols(GetJsonString(root, "question", ""))
                };
                if (string.IsNullOrWhiteSpace(q.Question)) return null;
                if (root.TryGetProperty("options", out var opts) && opts.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in opts.EnumerateArray())
                    {
                        if (q.Options.Count >= 4) break;
                        string reply = AiEcosystemEngine.StripUnsupportedSymbols(GetJsonString(el, "reply", ""));
                        if (string.IsNullOrWhiteSpace(reply)) continue;
                        var tone = ParseTone(GetJsonString(el, "tone", "calm"));
                        q.Options.Add(new PressAnswerOption
                        {
                            ToneBadge = AiEcosystemEngine.StripUnsupportedSymbols(GetJsonString(el, "badge", "数据回应")),
                            FullReply = reply,
                            Tone = tone,
                            PrHint = DefaultPr(tone),
                            MoraleHint = DefaultMorale(tone),
                            FormHint = DefaultForm(tone),
                            TrustHint = DefaultTrust(tone),
                            BudgetHint = DefaultBudget(tone),
                            ViewerHint = DefaultViewers(tone),
                            Tag = AiEcosystemEngine.StripUnsupportedSymbols(GetJsonString(el, "tag", DefaultTag(tone)))
                        });
                    }
                }
                if (q.Options.Count < 4)
                    q.Options = BuildFallbackAiOptions(q.Question);
                return q;
            }
            catch { return null; }
        }

        private static string GetJsonString(JsonElement el, string name, string fallback)
        {
            if (el.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in el.EnumerateObject())
                    if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
                        return p.Value.GetString() ?? fallback;
            }
            return fallback;
        }

        private static PressToneKind ParseTone(string tone)
        {
            switch ((tone ?? "").Trim().ToLowerInvariant())
            {
                case "assertive": return PressToneKind.Assertive;
                case "passionate": return PressToneKind.Passionate;
                case "playful": return PressToneKind.Playful;
                case "stern": return PressToneKind.Stern;
                case "dismissive": return PressToneKind.Dismissive;
                default: return PressToneKind.Calm;
            }
        }

        private static List<PressAnswerOption> BuildFallbackAiOptions(string question)
        {
            return new List<PressAnswerOption>
            {
                new PressAnswerOption { ToneBadge = "数据回应", FullReply = "我们尊重数据，也接受外界用数据来检验我们。下一场会用结果回答。", Tone = PressToneKind.Calm, PrHint = 3, MoraleHint = 1, FormHint = 1, TrustHint = 2, BudgetHint = 300, ViewerHint = 5000, Tag = "稳健回应" },
                new PressAnswerOption { ToneBadge = "强硬回击", FullReply = "数据只能解释过去，不能决定下一场。我们不会活在别人的表格里。", Tone = PressToneKind.Assertive, PrHint = 5, MoraleHint = 2, FormHint = 1, TrustHint = 1, BudgetHint = 600, ViewerHint = 10000, Tag = "强硬表态" },
                new PressAnswerOption { ToneBadge = "幽默化解", FullReply = "看来你们的数据比我教练组的录像还细，那我得回去再开一次会了。", Tone = PressToneKind.Playful, PrHint = 4, MoraleHint = 1, FormHint = 0, TrustHint = 1, BudgetHint = 500, ViewerHint = 9000, Tag = "高情商整活" },
                new PressAnswerOption { ToneBadge = "冷处理", FullReply = "这个问题我已经回答过，发布会继续下一个话题。", Tone = PressToneKind.Dismissive, PrHint = -1, MoraleHint = 0, FormHint = 0, TrustHint = -1, BudgetHint = 0, ViewerHint = 3000, Tag = "拒绝延伸" }
            };
        }

        // =====================================================================
        // PRE-MATCH FM / EA FC QUESTION GENERATORS (3 DISTINCT SLOTS)
        // =====================================================================
        private static PressQuestionItem BuildPreMatchTacticalQuestion(MatchPressContext c)
        {
            var pool = new List<PressQuestionItem>();

            if (c.IsClashOfTitans)
            {
                pool.Add(new PressQuestionItem
                {
                    Outlet = "HLTV 资深记者",
                    ReporterName = "Milan · HLTV",
                    TopicTag = "豪门巅峰战",
                    Question = $"世界 #{c.MyRank} 对阵 #{c.OppRank}，{c.Tour} 这场焦点战被外界看作提前上演的决赛。面对 {c.Opp} 这种级别的对手，你认为胜负手会落在枪法对位还是临场暂停博弈？",
                    Options = new List<PressAnswerOption>
                    {
                        Opt("自信心理战", $"打强队从来不看赛前吹得多响，谁先把对面心态打崩谁就赢。今天在 {c.Tour}，我们会让 {c.Opp} 记住我们的节奏。", PressToneKind.Assertive, 6, 3, 1, 2, 2000, 13500, "巅峰宣战"),
                        Opt("冷静战术流", $"{c.Opp} 的中后期补防非常扎实，所以我们重点演练了默认控图和道具协同，细节执行到位自然会有结果。", PressToneKind.Calm, 3, 2, 1, 4, 900, 4800, "大师博弈"),
                        Opt("力挺指挥", $"关键时刻我完全相信 {c.IglNick} 的临场阅读能力，只要全队把他的指令打透，场上主动权一定在我们手里。", PressToneKind.Passionate, 4, 4, 1, 3, 800, 5600, "信任大脑"),
                        Opt("冷脸挡回", "胜负手是什么，打完三张图你再问我。现在我没兴趣替对手做赛前分析，下一题。", PressToneKind.Dismissive, 1, 0, 0, -1, 0, 6200, "FM 式冷处理")
                    }
                });
            }

            if (c.IsHeavyFavorite)
            {
                pool.Add(new PressQuestionItem
                {
                    Outlet = "HLTV 资深记者",
                    ReporterName = "Milan · HLTV",
                    TopicTag = "大热防翻车",
                    Question = $"你们高居世界 #{c.MyRank}，而 {c.Opp} 排在 #{c.OppRank}，赛前赔率几乎一边倒。你担心队员在这种强弱分明的 {c.Series} 里轻敌大意、被对手拖入泥潭吗？",
                    Options = new List<PressAnswerOption>
                    {
                        Opt("严厉定调", $"排名只是昨天的成绩。我已经在队会里把话说得很重：谁敢在 {c.Opp} 面前松懈一回合，复盘课直接加倍。", PressToneKind.Stern, 3, -1, 2, 5, 600, 6400, "铁腕治军"),
                        Opt("自信放话", $"实力差距摆在这儿，没必要装弱。按正常水平打完两张图早点回酒店休息，就是对 {c.Opp} 最大的尊重。", PressToneKind.Assertive, 5, 2, 1, 1, 1600, 12800, "霸气速推"),
                        Opt("谦虚攒人品", $"CS2 赛场从来没有稳赢的局，{c.Opp} 这种没有包袱的队伍往往最危险，我们会按决赛标准去准备每一张图。", PressToneKind.Calm, 3, 2, 1, 4, 900, 4200, "稳健控场"),
                        Opt("微笑玩梗", "哈哈赔率那么悬殊吗？那我可得叮嘱队员千万别演，不然直播间观众和赞助商都得找我算账。", PressToneKind.Playful, 5, 2, 0, 1, 1400, 11800, "高情商接梗")
                    }
                });
            }

            if (c.IsUnderdog)
            {
                pool.Add(new PressQuestionItem
                {
                    Outlet = "HLTV 资深记者",
                    ReporterName = "Milan · HLTV",
                    TopicTag = "以下克上",
                    Question = $"绝大多数预测都一边倒看好世界 #{c.OppRank} 的 {c.Opp}。作为挑战者出战这场 {c.Series}，你们是准备拿出奇招搏命，还是老老实实打基本功？",
                    Options = new List<PressAnswerOption>
                    {
                        Opt("挑衅放话", $"专家们总喜欢照着排名表抄作业，但比赛是在服务器上打出来的。今天我们就专门来打破 {c.Opp} 的剧本！", PressToneKind.Assertive, 7, 4, 2, 2, 1800, 14200, "黑马宣言"),
                        Opt("卸压护队", $"压力全在 {c.Opp} 那边，我们光脚不怕穿鞋。我告诉队员放开去拼枪，打不出东西算我这个经理的。", PressToneKind.Passionate, 4, 4, 1, 3, 700, 7400, "卸压大师"),
                        Opt("冷静务实", $"面对豪门最忌讳胡乱提速送人头。我们已经针对 {c.Opp} 的默认站位准备了几套反制道具，争取把比赛拖入残局。", PressToneKind.Calm, 3, 2, 1, 4, 800, 4900, "战术针对"),
                        Opt("幽默自嘲", "奇招当然有——比如祈祷对面手枪局全空枪？开个玩笑，其实大家都挺兴奋的，打强队最能练兵。", PressToneKind.Playful, 5, 2, 0, 1, 1100, 10500, "轻松备战")
                    }
                });
            }

            // Always-available rich tactical options
            pool.Add(new PressQuestionItem
            {
                Outlet = "HLTV 资深记者",
                ReporterName = "Milan · HLTV",
                TopicTag = "地图 BP 博弈",
                Question = $"数据看 {c.Opp} 偏爱在 {c.OppPickMap} 上找节奏，而你们在 {c.OurPickMap} 上掌控力很强。今晚这场 {c.Series} 的 BP 环节，你们会正面接招还是藏了冷门选图？",
                Options = new List<PressAnswerOption>
                {
                    Opt("烟雾弹打太极", $"如果我现在就把 BP 思路全告诉你，{c.Opp} 的分析师今晚就可以提前下班了。留点悬念到选图界面看吧。", PressToneKind.Playful, 5, 2, 0, 2, 1200, 9600, "BP 烟雾弹"),
                    Opt("正面硬刚", $"不管他们选不选 {c.OppPickMap}，我们都敢接！只要 {c.OurPickMap} 拿到手，整场节奏就会按我们的方式走。", PressToneKind.Assertive, 6, 3, 1, 2, 1600, 11400, "地图池自信"),
                    Opt("冷静分析", $"过去一周我们重点打磨了薄弱图的防守轮转，现在的图池结构比上个月扎实得多，不怕对手在 BP 上做文章。", PressToneKind.Calm, 3, 2, 1, 4, 900, 4600, "备战充分"),
                    Opt("冷脸挡回", "图池策略属于队内机密，恕无可奉告。换个跟赛场表现有关的问题吧。", PressToneKind.Dismissive, 0, 1, 0, 1, 0, 4400, "严守机密")
                }
            });

            pool.Add(new PressQuestionItem
            {
                Outlet = "HLTV 资深记者",
                ReporterName = "Milan · HLTV",
                TopicTag = "节奏与反制",
                Question = $"{c.Opp} 近期的进攻提速非常激进，尤其擅长在前四十秒撕开缺口。针对他们这种打法，{c.Club} 在赛前训练赛里做了哪些专门布置？",
                Options = new List<PressAnswerOption>
                {
                    Opt("冷静拆解", $"他们喜欢打前期压迫，但反过来说道具消耗也快。只要我们稳住第一波交叉火力，中后期就是我们的节奏。", PressToneKind.Calm, 4, 2, 1, 4, 1000, 5200, "精准读图"),
                    Opt("自信对攻", $"想跟 {c.Club} 比拼前期枪法爆发？那正合我们胃口，看看最后是谁被逼着先叫暂停。", PressToneKind.Assertive, 6, 3, 1, 2, 1700, 11900, "以攻代守"),
                    Opt("力挺团队", $"我们五个人在防守端沟通非常默契，{c.IglNick} 已经把所有预案都烙进肌肉记忆里了，大家场上见真章。", PressToneKind.Passionate, 4, 4, 1, 3, 800, 5800, "防线铁板"),
                    Opt("拒绝剧透", "训练赛内容不方便对外透露，免得明天对手拿去当免费教材。", PressToneKind.Dismissive, 1, 0, 0, 1, 0, 4900, "滴水不漏")
                }
            });

            return pool[c.Seed % pool.Count];
        }

        private static PressQuestionItem BuildPreMatchSquadQuestion(MatchPressContext c)
        {
            var pool = new List<PressQuestionItem>();

            if (!string.IsNullOrEmpty(c.DramaPlayerNick))
            {
                pool.Add(new PressQuestionItem
                {
                    Outlet = "完美电竞专访",
                    ReporterName = "林溪 · 完美电竞",
                    TopicTag = "更衣室传闻",
                    Question = $"最近社区传出 {c.DramaPlayerNick} 对队内角色或合同有些想法。大战将至，这些场外流言会不会影响今晚对阵 {c.Opp} 时的更衣室气氛？",
                    Options = new List<PressAnswerOption>
                    {
                        Opt("当众力挺灭火", $"纯属无稽之谈！{c.DramaPlayerNick} 在训练室里比谁都拼，他是这支队伍不可或缺的核心，别拿谣言来离间我们。", PressToneKind.Passionate, 5, 5, 1, 3, 900, 9400, "力破流言"),
                        Opt("强硬立规矩", "俱乐部有自己的沟通渠道，所有合同话题都在关门后谈。只要穿上队服坐到电脑前，每个人都必须拿出百分百的职业态度。", PressToneKind.Stern, 2, -2, 1, 5, 500, 8100, "经理威严"),
                        Opt("微笑化解", $"哈哈现在小道消息比我这个经理还懂队内情况？昨天 {c.DramaPlayerNick} 还请全队喝奶茶呢，大家别替我们操心了。", PressToneKind.Playful, 5, 3, 0, 2, 1200, 10800, "轻松辟谣"),
                        Opt("无可奉告", "我不对未经证实的论坛传闻发表评论，今天只聊对阵 " + c.Opp + " 的比赛。下一位。", PressToneKind.Dismissive, 0, 0, 0, 1, 0, 5300, "冷处理风波")
                    }
                });
            }

            pool.Add(new PressQuestionItem
            {
                Outlet = "完美电竞专访",
                ReporterName = "林溪 · 完美电竞",
                TopicTag = "王牌正面交锋",
                Question = $"直播间观众最期待的就是 {c.StarNick} 和对面核心 {c.OppStarNick} 的正面对位！赛前你有没有给 {c.StarNick} 下死命令，或者专门安排针对 {c.OppStarNick} 的道具套餐？",
                Options = new List<PressAnswerOption>
                {
                    Opt("霸气撑腰", $"{c.OppStarNick} 确实很强，但论关键时刻的统治力，我永远押 {c.StarNick}！今晚我会给他最自由的发挥空间。", PressToneKind.Assertive, 6, 4, 2, 2, 1800, 13200, "力捧核心"),
                    Opt("团队至上", $"CS2 不是 1v1 个人秀，靠单点锁死 {c.OppStarNick} 不现实。我们会用整体补枪和反清道具限制他的活动区。", PressToneKind.Calm, 3, 2, 1, 4, 900, 5400, "体系压制"),
                    Opt("给队员卸压", $"我从来不给 {c.StarNick} 下什么数据指标，只要他打得舒服、享受比赛，好表现自然水到渠成。", PressToneKind.Passionate, 4, 4, 1, 2, 800, 6800, "暖心卸压"),
                    Opt("幽默玩梗", $"我跟 {c.StarNick} 说好了，今天谁先把 {c.OppStarNick} 刀了，回去俱乐部报销一把新皮肤！", PressToneKind.Playful, 6, 3, 0, 0, 1500, 14600, "热搜金句")
                }
            });

            pool.Add(new PressQuestionItem
            {
                Outlet = "完美电竞专访",
                ReporterName = "林溪 · 完美电竞",
                TopicTag = "状态与首发信任",
                Question = $"有数据博主统计 {c.SlumpNick} 近期在关键残局里的手感有些起伏。这场硬仗面对 {c.Opp}，你会继续给足他信任，还是在战术资源上有所调整？",
                Options = new List<PressAnswerOption>
                {
                    Opt("拍案力挺", $"盯着几场样本数据就否定一名职业选手太肤浅了。{c.SlumpNick} 的团队价值不是面板能体现的，他稳坐首发！", PressToneKind.Passionate, 5, 5, 2, 3, 900, 8800, "铁血护犊"),
                    Opt("公开鞭策", $"竞技体育成绩说话，{c.SlumpNick} 自己也清楚最近达不到最佳水准。今天是他证明自己的最好舞台，我期待看到回应。", PressToneKind.Stern, 2, -2, 2, 4, 600, 9200, "激将敲打"),
                    Opt("战术解释", $"他最近承担了大量先手信息位和脏活累活，数据自然不好看。今天针对 {c.Opp} 我们会帮他创造更舒服的架枪点。", PressToneKind.Calm, 4, 3, 1, 4, 800, 5600, "专业护航"),
                    Opt("微笑反讽", "如果靠看数据表就能拿冠军，那咱们干脆让 Excel 表格上场打比赛好了。", PressToneKind.Playful, 5, 3, 0, 1, 1100, 11600, "机智反击")
                }
            });

            if (c.IsHotStreak)
            {
                pool.Add(new PressQuestionItem
                {
                    Outlet = "完美电竞专访",
                    ReporterName = "林溪 · 完美电竞",
                    TopicTag = "连胜热度",
                    Question = $"{c.Club} 最近气势如虹连战连捷，弹幕和粉丝群里已经开始提前研究冠军奖杯摆哪儿了。面对这么高的期待，你赛前想给粉丝泼点冷水还是加把火？",
                    Options = new List<PressAnswerOption>
                    {
                        Opt("高调加火", $"粉丝想开香槟就开吧！这支 {c.Club} 现在的上限连我自己都害怕，我们的目标就是一路横扫到决赛！", PressToneKind.Assertive, 7, 3, 1, 2, 2200, 15200, "连胜豪言"),
                        Opt("冷静降温", "连胜很容易让人产生错觉。我反而更希望全队把连胜数字忘掉，把对阵 " + c.Opp + " 当成从零开始的揭幕战。", PressToneKind.Calm, 3, 2, 1, 5, 900, 5100, "清醒定力"),
                        Opt("暖心致谢", "有这么多人熬夜守着看我们比赛，是五位选手在台上咬牙拼残局的最大动力。我们会用表现回报每一份支持。", PressToneKind.Passionate, 5, 4, 1, 3, 1300, 8200, "双向奔赴"),
                        Opt("整活立梗", "千万别提前开香槟，万一毒奶一口我可赔不起速效救心丸！老老实实看我们一把一把啃吧。", PressToneKind.Playful, 6, 2, 0, 2, 1400, 12600, "反毒奶整活")
                    }
                });
            }

            int idx = ((c.Seed / 7) + (string.IsNullOrEmpty(c.DramaPlayerNick) ? 0 : 0)) % pool.Count;
            if (!string.IsNullOrEmpty(c.DramaPlayerNick)) idx = 0; // Prioritize real locker room drama when active.
            return pool[idx];
        }

        private static PressQuestionItem BuildPreMatchMediaDramaQuestion(MatchPressContext c)
        {
            var pool = new List<PressQuestionItem>();

            pool.Add(new PressQuestionItem
            {
                Outlet = "毒舌社区外媒",
                ReporterName = "Duncan · 毒舌专栏",
                TopicTag = "对手隔空挑衅",
                Question = $"赛前 {c.Opp} 那边有人放话，说他们已经把 {c.Club} 的默认套路研究透了，今天准备速通打卡下班。听到这种隔空挑衅，你怎么回敬？",
                Options = new List<PressAnswerOption>
                {
                    Opt("硬核反呛", $"嘴上赢比赛谁不会？等会儿进了服务器，希望他们被打得喊不出暂停的时候，嘴巴也能像赛前这么硬！", PressToneKind.Assertive, 7, 4, 2, 1, 2000, 16500, "嘴炮对轰"),
                    Opt("微笑嘲讽", $"能把我们研究透也是好事，至少说明他们熬夜看了不少我们的夺冠录像，挺辛苦的。", PressToneKind.Playful, 6, 3, 1, 2, 1500, 13800, "高级阴阳"),
                    Opt("冷静无视", "赛前放狠话是职业圈拉流量的常规操作，我不会掉进心理战陷阱，用记分牌说话最省口水。", PressToneKind.Calm, 3, 2, 1, 4, 800, 5400, "不动如山"),
                    Opt("冷脸结束", "我对其他队伍赛前吹什么牛毫无兴趣，这种煽风点火的问题没必要再问了。", PressToneKind.Dismissive, 1, 0, 0, 1, 0, 6800, "当场呛记者")
                }
            });

            if (c.IsSlump)
            {
                pool.Add(new PressQuestionItem
                {
                    Outlet = "毒舌社区外媒",
                    ReporterName = "Duncan · 毒舌专栏",
                    TopicTag = "连败追责",
                    Question = $"你们最近几场关键战表现低迷，论坛已经有人喊着要推倒重来。如果今天再输给 {c.Opp}，你准备怎么向董事会和赞助商交代？",
                    Options = new List<PressAnswerOption>
                    {
                        Opt("主动揽责护队", $"所有战绩波动由我这个经理全权负责，不要把炮火对准选手。今天对阵 {c.Opp} 就是我们触底反弹的起点！", PressToneKind.Passionate, 4, 5, 1, 3, 600, 9600, "担当护队"),
                        Opt("军令状反击", $"质疑声越多我越兴奋。你把今天的话录下来——如果打完 {c.Opp} 你们还觉得我们不行，下场发布会我任你问。", PressToneKind.Assertive, 6, 3, 2, 2, 1200, 13400, "背水一战"),
                        Opt("严厉施压", "我和高层一样对近期的松懈不满意，今天每个位置都在接受检验，谁都别想混日子。", PressToneKind.Stern, 1, -3, 2, 5, 400, 10200, "更衣室警钟"),
                        Opt("拒绝假设", "比赛还没打你就急着写悼词了？我不回答「如果输了」这种带节奏的假设题。", PressToneKind.Dismissive, 2, 1, 0, 1, 0, 8400, "硬刚带节奏")
                    }
                });
            }

            pool.Add(new PressQuestionItem
            {
                Outlet = "毒舌社区外媒",
                ReporterName = "Duncan · 毒舌专栏",
                TopicTag = "赛程与专注度",
                Question = $"有评论员吐槽 {c.Club} 近期不仅赛程密集，商业活动和场外曝光也不少，质疑你们到底还有没有把全部精力放在 {c.Tour} 争冠上。你怎么回应？",
                Options = new List<PressAnswerOption>
                {
                    Opt("专业科普回击", $"职业俱乐部既要打好比赛也要健康运营。我们的训练时长和复盘密度都在顶级水准，用场外曝光抹黑努力太外行了。", PressToneKind.Calm, 4, 2, 1, 5, 1400, 6800, "职业标杆"),
                    Opt("霸气硬刚", $"成绩好到连场外活动都能上热搜，说明我们商业价值和竞技实力双在线。拿奖杯的时候欢迎这位评论员再出来复盘。", PressToneKind.Assertive, 6, 3, 1, 3, 2200, 12600, "商业竞技双赢"),
                    Opt("幽默自黑", "怎么，难道赢比赛之前必须先在山洞里闭关三个月、断网吃馒头才算专注？劳逸结合选手手才不僵嘛。", PressToneKind.Playful, 6, 3, 0, 1, 1300, 13100, "神级接招"),
                    Opt("冷脸挡回", "俱乐部内部的日程安排不需要外人指手画脚，有本事等比赛结束看比分。下一题。", PressToneKind.Dismissive, 0, 1, 0, 0, 0, 6500, "拒绝指点")
                }
            });

            int idx = (c.Seed / 13) % pool.Count;
            if (c.IsSlump && pool.Count > 1) idx = 1;
            return pool[idx];
        }

        // =====================================================================
        // POST-MATCH FM / EA FC QUESTION GENERATORS (3 DISTINCT SLOTS)
        // =====================================================================
        private static PressQuestionItem BuildPostMatchStoryQuestion(MatchPressContext c)
        {
            var pool = new List<PressQuestionItem>();

            if (c.Won)
            {
                if (c.IsUpsetWin)
                {
                    pool.Add(new PressQuestionItem
                    {
                        Outlet = "HLTV 资深记者",
                        ReporterName = "Milan · HLTV",
                        TopicTag = "大爆冷复盘",
                        Question = $"赛前几乎没人押你们能击败世界 #{c.OppRank} 的 {c.Opp}，但你们硬是用 {c.Us}:{c.Them} 完成了大冷门！此刻最想对那些唱衰你们的预测家说什么？",
                        Options = new List<PressAnswerOption>
                        {
                            Opt("痛快回击", $"这就是为什么比赛必须进服务器打，而不是在演播厅靠嘴决定胜负！希望预测专家下次多看看我们 {c.Club} 的录像。", PressToneKind.Assertive, 8, 4, 2, 3, 2400, 16800, "冷门打脸"),
                            Opt("冷静归功团队", $"爆冷听起来很刺激，但对我们而言这只是过去两周苦练的正常回报。小伙子们今天把每一套战术都执行得像钟表一样准。", PressToneKind.Calm, 5, 3, 1, 5, 1400, 7400, "实力正名"),
                            Opt("力挺五人组", $"没人看好我们的时候，只有更衣室里这五个人彼此相信！这场胜利属于他们流过的每一滴汗水。", PressToneKind.Passionate, 6, 5, 2, 3, 1200, 9800, "热血黑马"),
                            Opt("幽默补刀", "哈哈听说赛前赔率开得特别离谱？那今天押我们赢的粉丝应该可以加鸡腿了！", PressToneKind.Playful, 6, 3, 0, 1, 1600, 14400, "欢乐爆冷")
                        }
                    });
                }

                if (c.IsSweep)
                {
                    bool isShutout = c.RoundInfo != null && c.RoundInfo.IsTrueShutout;
                    bool isBo1Blowout = c.RoundInfo != null && c.RoundInfo.IsBo1 && !isShutout;
                    string sweepTag = isShutout ? "13:0 零封血洗" : (isBo1Blowout ? "单边碾压" : "零封横扫");
                    string sweepQ = isShutout
                        ? $"直接在 {c.ScoreDisplay} 零封剃光头血洗 {c.Opp}！整张图一分不让、完全不给对手喘息机会，这是近期 {c.Club} 打得最具统治力的一场吗？"
                        : (isBo1Blowout
                            ? $"{c.ScoreDisplay} 单边碾压拿下 {c.Opp}！从手枪局到长枪局几乎全程压制，这是近期 {c.Club} 打得最具统治力的一场吗？"
                            : $"{c.ScoreDisplay} 干脆利落零封 {c.Opp}！整场系列赛几乎没给对手翻盘窗口，这是近期 {c.Club} 打得最具统治力的一场吗？");
                    pool.Add(new PressQuestionItem
                    {
                        Outlet = "HLTV 资深记者",
                        ReporterName = "Milan · HLTV",
                        TopicTag = sweepTag,
                        Question = sweepQ,
                        Options = new List<PressAnswerOption>
                        {
                            Opt("剑指冠军", $"这还远不是我们的上限！今天只是热身，本届 {c.Tour} 无论后面站着谁，我们都会用同样的强度推过去。", PressToneKind.Assertive, 7, 3, 1, 3, 2200, 13800, "统治级宣言"),
                            Opt("冷静挑瑕疵", $"比分很漂亮，但有几个优势残局我们还是打得略急。真正想捧杯，就得在赢球时也拿显微镜挑毛病。", PressToneKind.Calm, 4, 1, 2, 5, 1100, 6200, "冠军标准"),
                            Opt("赞誉全队", $"今天五个人互相补枪太默契了，{c.IglNick} 的中期转点完全把对手牵着鼻子走，我为他们感到骄傲。", PressToneKind.Passionate, 5, 4, 1, 3, 1200, 7800, "教科书胜利"),
                            Opt("轻松调侃", "主要队员们听说早点打完就能早点回去吃晚饭，一个个枪法突然就准得吓人。", PressToneKind.Playful, 5, 3, 0, 1, 1400, 12200, "松弛感拉满")
                        }
                    });
                }

                pool.Add(new PressQuestionItem
                {
                    Outlet = "HLTV 资深记者",
                    ReporterName = "Milan · HLTV",
                    TopicTag = c.IsCloseWin ? "胶着鏖战复盘" : "硬仗转折点",
                    Question = c.IsCloseWin
                        ? $"在 {c.Tour} 以 {c.ScoreDisplay} 惊险拿下 {c.Opp}，双方咬得极紧。你觉得今天在最窒息的回合里，把天平倾向你们这边的关键转折点是什么？"
                        : $"在 {c.Tour} 以 {c.ScoreDisplay} 拿下 {c.Opp}，比赛过程火花四溅。你觉得今天把天平彻底倾向你们这边的关键转折点是什么？",
                    Options = new List<PressAnswerOption>
                    {
                        Opt("复盘战术暂停", $"对面起势的那波我们及时叫停，调整了中路道具交换节奏，把 {c.Opp} 最舒服的默认点位彻底切碎了。", PressToneKind.Calm, 4, 2, 1, 5, 1100, 5900, "神级暂停"),
                        Opt("盛赞大心脏", $"拼到后面比的就是谁手不抖！今天在最窒息的回合里，我们的队员敢打敢拼，这就是强队的底蕴。", PressToneKind.Passionate, 5, 4, 1, 3, 1200, 8100, "大心脏逆袭"),
                        Opt("自信放话", $"其实悬念没外面想的那么大，一旦我们摸清了 {c.Opp} 的经济习惯，剩下的只是时间问题。", PressToneKind.Assertive, 6, 3, 1, 2, 1700, 11800, "尽在掌握"),
                        Opt("幽默收尾", "转折点大概是我在背后站着盯得太凶，队员怕输了回去被我拉着看六小时 Demo 吧！", PressToneKind.Playful, 5, 3, 0, 1, 1300, 11400, "教练梗出圈")
                    }
                });
            }
            else
            {
                if (c.IsUpsetLoss)
                {
                    pool.Add(new PressQuestionItem
                    {
                        Outlet = "HLTV 资深记者",
                        ReporterName = "Milan · HLTV",
                        TopicTag = "爆冷失利",
                        Question = $"作为世界 #{c.MyRank} 却以 {c.Us}:{c.Them} 爆冷输给 #{c.OppRank} 的 {c.Opp}，堪称本届 {c.Tour} 的大冷门。复盘来看，今天最不能接受的失误是什么？",
                        Options = new List<PressAnswerOption>
                        {
                            Opt("主动扛雷", $"这场爆冷的锅我来背。赛前我对 {c.Opp} 的变招预估不足，BP 和针对性部署没有帮队员创造足够优势。", PressToneKind.Passionate, 3, 4, 0, 3, 200, 8600, "主帅担责"),
                            Opt("严厉吹风机", $"没有任何借口可找！丢掉那么多人数优势局，说明我们今天专注度严重掉线，今晚全队必须彻底复盘警醒。", PressToneKind.Stern, 1, -3, 2, 5, 0, 11200, "更衣室吹风机"),
                            Opt("冷静肯定对手", $"必须承认 {c.Opp} 今天准备得比我们更充分，枪法和临场胆识都配得上胜利。输掉一场不是世界末日，我们会马上修正。", PressToneKind.Calm, 3, 1, 1, 4, 400, 5800, "风度复盘"),
                            Opt("冷脸离席感", "结果已经摆在计分板上了，现在站在这儿互相甩锅毫无意义。我们需要的是训练室，不是长篇检讨。", PressToneKind.Dismissive, -1, 0, 0, -2, 0, 7900, "强硬止损")
                        }
                    });
                }

                if (c.IsSweptLoss)
                {
                    bool isShutoutLoss = c.RoundInfo != null && c.RoundInfo.IsBo1 && c.RoundInfo.OppShutoutMaps > 0;
                    string lossTag = isShutoutLoss ? "0:13 零封惨败" : (c.RoundInfo != null && c.RoundInfo.IsBo1 ? "单边惨败复盘" : "零封复盘");
                    pool.Add(new PressQuestionItem
                    {
                        Outlet = "HLTV 资深记者",
                        ReporterName = "Milan · HLTV",
                        TopicTag = lossTag,
                        Question = $"{c.ScoreDisplay} 被 {c.Opp} 压制带走，几乎整场都被压着打。是 BP 阶段就踩进了陷阱，还是队员今天整体状态失常？",
                        Options = new List<PressAnswerOption>
                        {
                            Opt("冷静诊断", $"我们在前期控图权上丢得太快，导致经济链一直被 {c.Opp} 压死。问题很清晰，接下来两天我们会推翻重练这套防守站位。", PressToneKind.Calm, 3, 1, 1, 4, 300, 5400, "对症下药"),
                            Opt("护队揽责", $"队员已经拼尽全力了，是我的战术预案没跟上 {c.Opp} 的临场变化。要骂就冲我来，别去网暴场上五个孩子。", PressToneKind.Passionate, 4, 4, 1, 2, 400, 9100, "铁血担责"),
                            Opt("毫不留情敲打", "如果这种散漫的沟通和失误率不立刻根除，我们走不到淘汰赛深水区。每个人都得照照镜子反思。", PressToneKind.Stern, 0, -4, 2, 4, 0, 10800, "公开敲打"),
                            Opt("放话复仇", $"今天确实被打醒了，但记住这个比分！下一次在 {c.Tour} 碰见 {c.Opp}，我们会连本带利讨回来。", PressToneKind.Assertive, 4, 3, 1, 1, 800, 11400, "立誓复仇")
                        }
                    });
                }

                pool.Add(new PressQuestionItem
                {
                    Outlet = "HLTV 资深记者",
                    ReporterName = "Milan · HLTV",
                    TopicTag = "惜败复盘",
                    Question = $"{c.Us}:{c.Them} 遗憾不敌 {c.Opp}，其实你们距离翻盘只差那么一两个关键残局。输掉这种差一口气的硬仗，现在心里是不是特别不甘？",
                    Options = new List<PressAnswerOption>
                    {
                        Opt("肯定拼劲", $"当然不甘心，但我看到了这支队伍的血性！只要把那两波残局的补枪同步打出来，胜利就会站在我们这边。", PressToneKind.Passionate, 4, 4, 1, 3, 500, 7200, "虽败犹荣"),
                        Opt("冷静挑细节", $"残局从来不是靠运气，最后几个回合我们的道具留存明显不够。把细节磨细，下次碰面就能反超。", PressToneKind.Calm, 3, 2, 1, 4, 600, 5200, "理性复盘"),
                        Opt("严抓关键局", "顶级赛场「差一点」就等于没赢。关键回合反复犯同样的走位毛病，回去必须加练到形成条件反射。", PressToneKind.Stern, 1, -2, 2, 4, 200, 7600, "紧盯细节"),
                        Opt("微笑自嘲卸压", "只能说今天服务器好像不太站我们这边，几个混烟运气差了点。睡一觉明天继续干，别钻牛角尖！", PressToneKind.Playful, 4, 3, 0, 1, 700, 8900, "心态拉满")
                    }
                });
            }

            return pool[c.Seed % pool.Count];
        }

        private static PressQuestionItem BuildPostMatchLockerRoomQuestion(MatchPressContext c)
        {
            var pool = new List<PressQuestionItem>();

            if (c.Won)
            {
                if (c.MvpIsOurs && !string.IsNullOrEmpty(c.MvpNick))
                {
                    pool.Add(new PressQuestionItem
                    {
                        Outlet = "完美电竞专访",
                        ReporterName = "林溪 · 完美电竞",
                        TopicTag = "本场 MVP 盛赞",
                        Question = $"本场 MVP {c.MvpNick} 今天的枪法简直像开了锁一样，弹幕全在刷「神仙下凡」！赛后更衣室大家是怎么夸他的，今晚打算怎么犒劳全队？",
                        Options = new List<PressAnswerOption>
                        {
                            Opt("疯狂夸奖", $"{c.MvpNick} 今天打出了世界第一级别的表现！有他在关键局兜底，对手简直绝望——今晚庆功大餐直接俱乐部全包！", PressToneKind.Passionate, 6, 5, 2, 3, 1800, 13600, "MVP 嘉奖"),
                            Opt("强调全队铺垫", $"{c.MvpNick} 的爆发离不开队友帮他拉枪线、丢瞬爆闪。数据栏写着一个人的名字，但功劳属于五个人。", PressToneKind.Calm, 4, 4, 1, 4, 1100, 6900, "团队文化"),
                            Opt("幽默整活", $"我刚才问 {c.MvpNick} 今天是不是偷偷把鼠标灵敏度调顺了，他说赢了 {c.Opp} 必须放半天假去开箱，我准了！", PressToneKind.Playful, 6, 4, 0, 1, 1500, 14800, "更衣室欢声"),
                            Opt("冷静敲打不飘", $"打得好值得表扬，但 {c.Tour} 还没拿冠呢。表扬到此为止，明天照常训练，别一场 MVP 就飘起来。", PressToneKind.Stern, 2, 0, 2, 5, 700, 7400, "戒骄戒躁")
                        }
                    });
                }

                pool.Add(new PressQuestionItem
                {
                    Outlet = "完美电竞专访",
                    ReporterName = "林溪 · 完美电竞",
                    TopicTag = "更衣室氛围",
                    Question = $"赢下 {c.Opp} 后社区弹幕都在夸 {c.StarNick} 和 {c.IglNick} 的配合越来越默契了。刚才回到休息室，队员们是一种什么状态？",
                    Options = new List<PressAnswerOption>
                    {
                        Opt("分享热血瞬间", $"一推开门大家就在复盘刚才那波残局，眼里全是对下一场的渴望！这种良性化学反应是用钱买不来的。", PressToneKind.Passionate, 5, 4, 1, 3, 1200, 8400, "队魂凝聚"),
                        Opt("高调喊话粉丝", $"帮我谢谢直播间所有刷屏加油的兄弟！只要保持今天这股劲头，{c.Club} 一定带一座沉甸甸的奖杯回去！", PressToneKind.Assertive, 6, 3, 1, 2, 1800, 12400, "冠军承诺"),
                        Opt("务实稳节奏", "大家都很开心，但也挺克制的。赛程还长，今晚好好放松恢复体能，明天继续啃下一场对手的录像。", PressToneKind.Calm, 3, 2, 1, 4, 900, 5100, "职业自律"),
                        Opt("爆料搞笑花絮", $"哈哈哈刚才在休息室，{c.StarNick} 还在吐槽有一波闪光把自己闪白了却顺手盲杀了两个，全队笑得直拍桌子。", PressToneKind.Playful, 6, 3, 0, 1, 1300, 12900, "队内趣事")
                    }
                });
            }
            else
            {
                pool.Add(new PressQuestionItem
                {
                    Outlet = "完美电竞专访",
                    ReporterName = "林溪 · 完美电竞",
                    TopicTag = "赛后安抚与调整",
                    Question = $"输给 {c.Opp} 后镜头扫到 {c.SlumpNick} 和 {c.StarNick} 脸色都很凝重，直播间粉丝也特别心疼。回到休息室后，你对队员说的第一句话是什么？",
                    Options = new List<PressAnswerOption>
                    {
                        Opt("暖心兜底", $"我让他们立刻把手机关掉别看节奏，抬起头来！输掉一场比赛不会定义你们的职业生涯，我们一起把下一场赢回来。", PressToneKind.Passionate, 5, 5, 1, 3, 600, 9200, "定海神针"),
                        Opt("冷静拉回专注", "我说情绪发泄五分钟就够了，接下来把精力放回问题本身。情绪赢不了球，只有扎实的复盘才能让我们变强。", PressToneKind.Calm, 3, 2, 1, 4, 500, 5600, "理性止颓"),
                        Opt("严厉提醒危机", "我直言今天这表现配不上粉丝的熬夜支持。疼一次才能长记性，明天加练强度会明显拉高。", PressToneKind.Stern, 1, -3, 2, 5, 200, 8800, "痛定思痛"),
                        Opt("微笑缓和气氛", $"我跟他们说「行了别苦着脸了，至少今晚不用再看 {c.Opp} 的脸了，先吃饱饭明天卷土重来」——气氛一下子松了下来。", PressToneKind.Playful, 4, 3, 0, 1, 600, 9400, "化解低气压")
                    }
                });

                pool.Add(new PressQuestionItem
                {
                    Outlet = "完美电竞专访",
                    ReporterName = "林溪 · 完美电竞",
                    TopicTag = "回应忠实粉丝",
                    Question = $"虽然今天 {c.Us}:{c.Them} 落败，但看台和弹幕里依然有很多老粉在刷「输了一起扛」。此时此刻，你最想对这些不离不弃的支持者说什么？",
                    Options = new List<PressAnswerOption>
                    {
                        Opt("真诚致歉承诺", "非常抱歉让熬夜守在屏幕前的大家失望了。这份不离不弃我们记在心里，下一场比赛我们会用血性赢回掌声！", PressToneKind.Passionate, 5, 3, 1, 4, 800, 8600, "诚恳圈粉"),
                        Opt("霸气立约", $"低谷时陪我们一起扛的兄弟，冠军领奖台前一定有你们的位置。记住今天，{c.Club} 很快就会强势杀回来！", PressToneKind.Assertive, 5, 3, 1, 2, 1000, 10800, "强势表态"),
                        Opt("务实表态", "感谢每一份理性支持。口号喊得再响不如把训练做好，接下来的赛程我们会用实际改观来回应。", PressToneKind.Calm, 3, 2, 1, 4, 600, 4900, "脚踏实地"),
                        Opt("婉拒煽情", "输球之后我不想卖惨煽情，大家看结果就行。谢谢所有支持者，我们会继续努力。", PressToneKind.Dismissive, 1, 0, 0, 2, 0, 4700, "克制少言")
                    }
                });
            }

            int idx = (c.Seed / 11) % pool.Count;
            if (c.Won && c.MvpIsOurs && !string.IsNullOrEmpty(c.MvpNick)) idx = 0;
            return pool[idx];
        }

        private static PressQuestionItem BuildPostMatchHardballQuestion(MatchPressContext c)
        {
            var pool = new List<PressQuestionItem>();

            if (c.Won)
            {
                if (c.IsCloseWin)
                {
                    pool.Add(new PressQuestionItem
                    {
                        Outlet = "毒舌社区外媒",
                        ReporterName = "Duncan · 毒舌专栏",
                        TopicTag = "胜中挑刺",
                        Question = $"虽然 {c.Us}:{c.Them} 险胜 {c.Opp}，但你们丢掉的那张图暴露了不少道具脱节和白给首杀。带着这种隐患去碰更强豪门，你真不虚吗？",
                        Options = new List<PressAnswerOption>
                        {
                            Opt("硬气回怼", $"连赢得这么惊心动魄的硬仗你都能挑出一堆毛病，说明大家对 {c.Club} 的标准已经按世界冠军来算了——这倒挺让我受宠若惊的！", PressToneKind.Assertive, 6, 3, 1, 2, 1600, 13400, "反客为主"),
                            Opt("大方承认复盘", $"你点出的问题确实存在，那几波中期脱节我已经记在笔记本上了。赢球后还能暴露隐患，其实比稀里糊涂大胜更有价值。", PressToneKind.Calm, 4, 1, 2, 5, 1000, 6400, "清醒复盘"),
                            Opt("护队挡枪", "高强度 BO3 不可能每一回合零失误。队员在逆风下顶住压力赢了下来，这时候我只给他们鼓掌。", PressToneKind.Passionate, 4, 4, 1, 2, 800, 7600, "力挺表现"),
                            Opt("冷脸挡回", "赢了比赛计分板写的是我们晋级，至于其他豪门虚不虚，等他们先站到我们对面再说吧。", PressToneKind.Dismissive, 2, 1, 0, 0, 0, 8200, "高冷封口")
                        }
                    });
                }

                pool.Add(new PressQuestionItem
                {
                    Outlet = "毒舌社区外媒",
                    ReporterName = "Duncan · 毒舌专栏",
                    TopicTag = "含金量质疑",
                    Question = $"赢下 {c.Opp} 固然可喜，但社区有不少酸评说今天纯属对面状态拉胯、这场胜利含金量有限。你怎么看这种唱反调的声音？",
                    Options = new List<PressAnswerOption>
                    {
                        Opt("犀利反击", $"对手为什么会「状态拉胯」？因为我们每一套反清道具都掐死了他们的舒适区！外行只看对面失误，内行才懂是谁把他们逼崩溃的。", PressToneKind.Assertive, 7, 4, 1, 3, 1800, 14200, "专业打脸"),
                        Opt("幽默调侃", "太好了，麻烦各位黑粉继续保持这种高强度毒奶，每次你们说含金量低，我们下一场就打得更顺手！", PressToneKind.Playful, 6, 3, 0, 1, 1500, 15100, "拿捏黑粉"),
                        Opt("冷静淡然", "社区里永远有不同声音，这说明大家都在关注我们。我们不需要赢下评论区，只需要赢下服务器里的比赛。", PressToneKind.Calm, 4, 2, 1, 4, 900, 5800, "大将风度"),
                        Opt("拒绝回应", "网上的匿名嘴炮从来不在我的工作范围内，下一个问题。", PressToneKind.Dismissive, 1, 0, 0, 1, 0, 6100, "经典下一题")
                    }
                });
            }
            else
            {
                pool.Add(new PressQuestionItem
                {
                    Outlet = "毒舌社区外媒",
                    ReporterName = "Duncan · 毒舌专栏",
                    TopicTag = "换人变阵逼宫",
                    Question = $"输给 {c.Opp} 后，社区已经刷屏质疑这套阵容的上限，甚至有人点名要求立刻换人变阵。你今天敢承诺不拆队，还是已经在物色新援了？",
                    Options = new List<PressAnswerOption>
                    {
                        Opt("拍案封死流言", $"我可以当着所有镜头把话说死：我相信现有五人组的潜力！一输球就喊换人是外行键盘侠的通病，我们绝不乱拆体系！", PressToneKind.Passionate, 5, 5, 1, 3, 600, 11400, "力挺阵容"),
                        Opt("冷峻留白施压", "俱乐部的任何位置都不存在铁饭碗，但决定权在专业评估手里，不在论坛热帖里。现在每个人只需用训练表现说话。", PressToneKind.Stern, 2, -3, 2, 5, 300, 12600, "优胜劣汰"),
                        Opt("理性回应", "单场失利就草率换人只会让磨合前功尽弃。我们会系统复盘数据，把精力放在战术升级而不是盲目引援上。", PressToneKind.Calm, 3, 2, 1, 4, 500, 5800, "稳健建队"),
                        Opt("当场呛记者", "你这问题除了给选手制造无端焦虑，有任何建设性吗？转会运作轮不到在赛后发布会讨论，谢谢。", PressToneKind.Dismissive, 1, 2, 0, 0, 0, 9600, "怒呛节奏")
                    }
                });

                pool.Add(new PressQuestionItem
                {
                    Outlet = "毒舌社区外媒",
                    ReporterName = "Duncan · 毒舌专栏",
                    TopicTag = "帅位与高层压力",
                    Question = $"这场 {c.Us}:{c.Them} 落败让 VRS 积分和商业口碑双双受损。有传言说董事会对你的管理方式开始失去耐心，你觉得自己的帅位还稳吗？",
                    Options = new List<PressAnswerOption>
                    {
                        Opt("直面高层压力", "我每天都和董事会保持透明沟通，高层看的是长期曲线而不是一场起落。我手里有完整的反弹计划，对此信心十足。", PressToneKind.Calm, 3, 2, 1, 5, 500, 6800, "稳住高层"),
                        Opt("霸气反击", $"如果我连这点舆论风暴都扛不住，根本不会坐在这个位置上！等着看我们下一轮把质疑者全打闭嘴。", PressToneKind.Assertive, 5, 3, 1, 2, 900, 12400, "硬骨头经理"),
                        Opt("幽默拆招", "帅位稳不稳我不清楚，但我办公室那把电竞椅质量挺好，坐着还挺稳当的——行了，咱们聊点真东西吧。", PressToneKind.Playful, 5, 2, 0, 1, 900, 11800, "神级化险"),
                        Opt("提前结束采访", "毫无根据的八卦我不奉陪。今天发布会到此为止，我要回更衣室陪队员了。", PressToneKind.Dismissive, -1, 2, 0, -2, 0, 10600, "FM 甩门离场")
                    }
                });
            }

            return pool[(c.Seed / 17) % pool.Count];
        }

        // =====================================================================
        // SUBMIT ANSWER (3-QUESTION CAP + SINGLE ANSWER PER QUESTION)
        // =====================================================================
        public static bool SubmitAnswer(
            PressPhase phase,
            DataMatch match,
            int questionIndex,
            PressQuestionItem question,
            PressAnswerOption selectedOption,
            string stanceLabel,
            string managerAnswer,
            Action onCompleted)
        {
            if (IsBusy || match == null || string.IsNullOrEmpty(match.Id) || question == null || string.IsNullOrWhiteSpace(managerAnswer))
                return false;
            if (questionIndex < 0 || questionIndex >= MaxQuestionsPerPhase)
                return false;

            int answeredBefore = GetAnsweredQuestionCount(phase, match);
            if (answeredBefore >= MaxQuestionsPerPhase)
            {
                LastStatus = $"本场发布会全部 {MaxQuestionsPerPhase} 个问题已回答完毕，无法重复作答。";
                return false;
            }
            if (IsQuestionAlreadyAnswered(phase, match, questionIndex))
            {
                LastStatus = $"【{question.Outlet}】的问题已回答过，每个问题仅限回答一次。";
                return false;
            }

            string qKey = BuildQuestionKey(phase, match.Id, questionIndex);
            if (string.Equals(_inFlightQuestionKey, qKey, StringComparison.OrdinalIgnoreCase))
                return false;

            string phaseLabel = phase == PressPhase.PreMatch ? "赛前发布会" : "赛后发布会";
            string cleanAnswer = managerAnswer.Trim();
            string matchSummary = DescribeTargetMatch(phase, match);
            string reporterLabel = string.IsNullOrWhiteSpace(question.ReporterName) ? question.Outlet : question.ReporterName;

            bool useAi = AiEcosystemEngine.CanUseAi(AiRole.PressConference, isAutoTrigger: false);
            long reqToken = ++_activeRequestToken;
            _inFlightQuestionKey = qKey;
            IsBusy = useAi;
            LastStatus = useAi
                ? $"AI 媒体评审团正在裁决舆论后果，撰写【{reporterLabel}】报道与社区热评..."
                : $"本地舆论引擎已完成【{phaseLabel}】裁决。";

            string ctx = AiEcosystemEngine.BuildLiveClubContextSnapshot();
            string scenario =
                $"【发布会阶段】：{phaseLabel}\n" +
                $"【本场进度】：第 {answeredBefore + 1} / {MaxQuestionsPerPhase} 个问题（每个问题仅限回答一次）\n" +
                $"【比赛实况】：{matchSummary}\n" +
                $"【提问记者】：{reporterLabel}（议题：{question.TopicTag}）\n" +
                $"【记者原话】：{question.Question}\n" +
                $"【经理语气风格】：{stanceLabel}\n" +
                $"【经理原话】：{cleanAnswer}\n\n" +
                "请参考 Football Manager / EA FC 赛后新闻的鲜活风格，先严格决定这番回答引发的真实后果" +
                "（pr_delta, morale_delta, form_delta, board_trust_delta, budget_delta, viewer_delta），" +
                "再以抓眼球的媒体头条、带细节的专栏点评、记者追问与 4 条接地气的中文社区弹幕将其合理化！";

            AiEcosystemEngine.RequestDecision(
                AiRole.PressConference,
                isAutoTrigger: false,
                ctx,
                scenario,
                localFallbackFactory: () => BuildLocalPressDecision(phase, match, question, selectedOption, stanceLabel, cleanAnswer),
                onMainThreadResult: decision =>
                {
                    if (reqToken != _activeRequestToken) return;
                    IsBusy = false;
                    _inFlightQuestionKey = "";

                    if (IsQuestionAlreadyAnswered(phase, match, questionIndex) ||
                        GetAnsweredQuestionCount(phase, match) >= MaxQuestionsPerPhase)
                    {
                        LastStatus = $"【{question.Outlet}】的问题已回答完毕，未重复结算。";
                        onCompleted?.Invoke();
                        return;
                    }

                    string deltaSummary = AiEcosystemEngine.ApplyConsequences(decision, null, applyToWholeSquad: true);
                    string mediaBanNote = RecordMediaRelationFromDecision(decision.Consequences, question);
                    if (!string.IsNullOrEmpty(mediaBanNote))
                        deltaSummary = string.IsNullOrEmpty(deltaSummary) ? mediaBanNote : $"{deltaSummary} · {mediaBanNote}";

                    var st = LifeStateStore.Current;
                    st.AnsweredPressQuestionKeys.Add(qKey);
                    int answeredAfter = CountStoredKeys(st, phase, match.Id);
                    if (answeredAfter >= MaxQuestionsPerPhase)
                    {
                        if (phase == PressPhase.PreMatch) st.CompletedPrePressMatchIds.Add(match.Id);
                        else st.CompletedPostPressMatchIds.Add(match.Id);
                    }

                    LatestOutcome = new PressOutcomeView
                    {
                        PhaseLabel = phaseLabel,
                        Outlet = reporterLabel,
                        Question = question.Question,
                        ManagerAnswer = cleanAnswer,
                        Headline = !string.IsNullOrWhiteSpace(decision.Narrative.Headline) ? decision.Narrative.Headline : $"{reporterLabel}：{phaseLabel}直击",
                        MediaReport = decision.Narrative.Body,
                        FollowUp = decision.Narrative.FollowUp,
                        DeltaSummary = deltaSummary,
                        Verdict = decision.Consequences.Verdict,
                        IsAiGenerated = decision.IsAiGenerated,
                        Tags = new List<string>(decision.Consequences.Tags),
                        CommunityComments = new List<string>(decision.Narrative.Danmaku)
                    };

                    st.PressHistory.Insert(0, new PressConferenceRecord
                    {
                        Date = LifeStateStore.GetGameDate().ToString("yyyy-MM-dd"),
                        MatchId = match.Id,
                        Phase = phaseLabel,
                        Outlet = question.Outlet,
                        Headline = LatestOutcome.Headline,
                        Summary = AiEcosystemEngine.Truncate(LatestOutcome.MediaReport, 90),
                        DeltaSummary = deltaSummary,
                        IsAi = decision.IsAiGenerated
                    });
                    while (st.PressHistory.Count > 20)
                        st.PressHistory.RemoveAt(st.PressHistory.Count - 1);

                    LifeStateStore.AppendLog(phaseLabel, $"[{question.Outlet} · {answeredAfter}/{MaxQuestionsPerPhase}] {LatestOutcome.Headline} · {deltaSummary}");
                    SocialMediaAndNewsModule.PublishFromPressConference(
                        phaseLabel,
                        reporterLabel,
                        LatestOutcome.Headline,
                        LatestOutcome.MediaReport,
                        LatestOutcome.FollowUp,
                        deltaSummary,
                        LatestOutcome.Verdict,
                        LatestOutcome.CommunityComments,
                        LatestOutcome.Tags,
                        decision.IsAiGenerated);
                    LastStatus = decision.IsAiGenerated
                        ? $"[AI 记者裁决完成 · {answeredAfter}/{MaxQuestionsPerPhase}] {deltaSummary}"
                        : (!string.IsNullOrEmpty(decision.ErrorMessage)
                            ? $"AI 失败已回退本地裁决（{AiEcosystemEngine.Truncate(decision.ErrorMessage, 50)}）· {answeredAfter}/{MaxQuestionsPerPhase} · {deltaSummary}"
                            : $"[本地舆论裁决完成 · {answeredAfter}/{MaxQuestionsPerPhase}] {deltaSummary}");

                    onCompleted?.Invoke();
                },
                onStaleCancelled: () =>
                {
                    if (reqToken == _activeRequestToken)
                    {
                        IsBusy = false;
                        _inFlightQuestionKey = "";
                    }
                });

            return true;
        }

        // =====================================================================
        // LOCAL FM / EA FC TONE-DRIVEN CONSEQUENCE & NARRATIVE ENGINE
        // =====================================================================
        private static AiDecisionResult BuildLocalPressDecision(
            PressPhase phase,
            DataMatch match,
            PressQuestionItem q,
            PressAnswerOption opt,
            string stance,
            string answer)
        {
            var c = CaptureContext(phase, match);
            string speaker = string.IsNullOrWhiteSpace(q.ReporterName) ? q.Outlet : q.ReporterName;
            var res = new AiDecisionResult { Role = AiRole.PressConference };

            // Determine tone either from bespoke option or from free-form text heuristics
            bool freeFormBlame = opt == null &&
                (answer.Contains("菜") || answer.Contains("垃圾") || answer.Contains("换人") || answer.Contains("摆烂") ||
                 (answer.Contains("队友") && answer.Contains("问题")));

            if (freeFormBlame)
            {
                res.Consequences = new AiConsequences
                {
                    Verdict = "controversial",
                    PrDelta = -3,
                    BudgetDelta = 0,
                    MoraleDelta = -4,
                    FormDelta = -2,
                    BoardTrustDelta = -4,
                    ViewerDelta = 10800,
                    Tags = new List<string> { "更衣室震荡", "舆论风暴" }
                };
                res.Narrative = new AiNarrative
                {
                    Headline = $"火药味引爆新闻厅！{c.Club} 经理公开开火引发更衣室震荡",
                    Speaker = speaker,
                    Body = $"围绕对阵 {c.Opp} 的「{q.TopicTag}」提问，{c.Club} 经理毫不留情的发言迅速刷屏各大电竞论坛。话题热度虽飙升，但多方消息透露队内气氛骤冷，高层亦对公开矛盾感到忧虑。",
                    FollowUp = $"专栏追问：这种强硬措辞是否意味着 {c.Club} 正在酝酿转会期人员调整？",
                    Danmaku = new List<string>
                    {
                        $"好家伙直接开团自己人？{c.Club} 更衣室要地震了",
                        "流量是拉满了，但队员心里估计不好受",
                        "真·FM 赛后丢水瓶名场面哈哈",
                        "董事会连夜拉群开会了属于是"
                    }
                };
                return res;
            }

            PressToneKind tone = opt != null ? opt.Tone : InferToneFromFreeText(stance, answer);
            int jitter = _rng.Next(-1, 2);

            int pr = opt != null ? opt.PrHint + jitter : DefaultPr(tone);
            int morale = opt != null ? opt.MoraleHint : DefaultMorale(tone);
            int form = opt != null ? opt.FormHint : DefaultForm(tone);
            int trust = opt != null ? opt.TrustHint : DefaultTrust(tone);
            int budget = opt != null ? opt.BudgetHint : DefaultBudget(tone);
            int viewers = opt != null ? opt.ViewerHint + _rng.Next(-600, 900) : DefaultViewers(tone);
            string primaryTag = !string.IsNullOrWhiteSpace(opt?.Tag) ? opt.Tag : DefaultTag(tone);

            string verdict = tone switch
            {
                PressToneKind.Assertive => "viral",
                PressToneKind.Playful => "viral",
                PressToneKind.Stern => "tough",
                PressToneKind.Dismissive => "icy",
                _ => "positive"
            };

            res.Consequences = new AiConsequences
            {
                Verdict = verdict,
                PrDelta = Math.Clamp(pr, -8, 10),
                BudgetDelta = Math.Clamp(budget, -1500, 6000),
                MoraleDelta = Math.Clamp(morale, -5, 5),
                FormDelta = Math.Clamp(form, -3, 3),
                BoardTrustDelta = Math.Clamp(trust, -7, 7),
                ViewerDelta = Math.Clamp(viewers, -3000, 20000),
                Tags = new List<string> { primaryTag, q.TopicTag }
            };

            res.Narrative = BuildToneNarrative(tone, phase, c, q, speaker, primaryTag);
            return res;
        }

        private static PressToneKind InferToneFromFreeText(string stance, string answer)
        {
            if (answer.Contains("无可奉告") || answer.Contains("下一题") || answer.Contains("不回答") || answer.Contains("滚"))
                return PressToneKind.Dismissive;
            if (answer.Contains("加练") || answer.Contains("反思") || answer.Contains("严厉") || answer.Contains("不合格") || answer.Contains("警告"))
                return PressToneKind.Stern;
            if (stance.Contains("霸气") || answer.Contains("2-0") || answer.Contains("零封") || answer.Contains("稳赢") || answer.Contains("冠军") || answer.Contains("干碎"))
                return PressToneKind.Assertive;
            if (stance.Contains("整活") || answer.Contains("哈哈") || answer.Contains("抽象") || answer.Contains("乐子") || answer.Contains("开箱"))
                return PressToneKind.Playful;
            if (stance.Contains("保护") || stance.Contains("力挺") || answer.Contains("我的责任") || answer.Contains("信任") || answer.Contains("扛"))
                return PressToneKind.Passionate;
            return PressToneKind.Calm;
        }

        private static int DefaultPr(PressToneKind t) => t switch
        {
            PressToneKind.Assertive => _rng.Next(5, 8),
            PressToneKind.Playful => _rng.Next(4, 7),
            PressToneKind.Passionate => 4,
            PressToneKind.Calm => 3,
            PressToneKind.Stern => 1,
            _ => 1
        };

        private static int DefaultMorale(PressToneKind t) => t switch
        {
            PressToneKind.Passionate => 4,
            PressToneKind.Assertive => 3,
            PressToneKind.Playful => 2,
            PressToneKind.Calm => 2,
            PressToneKind.Stern => -2,
            _ => 0
        };

        private static int DefaultForm(PressToneKind t) => t switch
        {
            PressToneKind.Stern => 2,
            PressToneKind.Assertive => 1,
            PressToneKind.Calm => 1,
            PressToneKind.Passionate => 1,
            _ => 0
        };

        private static int DefaultTrust(PressToneKind t) => t switch
        {
            PressToneKind.Calm => 4,
            PressToneKind.Stern => 4,
            PressToneKind.Passionate => 3,
            PressToneKind.Assertive => 2,
            PressToneKind.Playful => 1,
            _ => 0
        };

        private static int DefaultBudget(PressToneKind t) => t switch
        {
            PressToneKind.Assertive => 1700,
            PressToneKind.Playful => 1200,
            PressToneKind.Calm => 900,
            PressToneKind.Passionate => 700,
            PressToneKind.Stern => 400,
            _ => 0
        };

        private static int DefaultViewers(PressToneKind t) => t switch
        {
            PressToneKind.Playful => 13200,
            PressToneKind.Assertive => 12600,
            PressToneKind.Stern => 9200,
            PressToneKind.Dismissive => 7400,
            PressToneKind.Passionate => 6800,
            _ => 5200
        };

        private static string DefaultTag(PressToneKind t) => t switch
        {
            PressToneKind.Assertive => "强势宣战",
            PressToneKind.Playful => "金句切片",
            PressToneKind.Passionate => "更衣室护盾",
            PressToneKind.Stern => "更衣室吹风机",
            PressToneKind.Dismissive => "FM 式冷处理",
            _ => "沉稳老练"
        };

        private static AiNarrative BuildToneNarrative(
            PressToneKind tone,
            PressPhase phase,
            MatchPressContext c,
            PressQuestionItem q,
            string speaker,
            string tag)
        {
            string stageText = phase == PressPhase.PreMatch ? $"大战 {c.Opp} 前夕" : $"与 {c.Opp} 一战后（{c.Us}:{c.Them}）";
            int v = _rng.Next(2);

            return tone switch
            {
                PressToneKind.Assertive => new AiNarrative
                {
                    Headline = v == 0
                        ? $"火药味拉满！{c.Club} 经理围绕「{q.TopicTag}」霸气亮剑"
                        : $"毫不退缩！{c.Club} 主帅 {stageText} 放出狠话引爆热搜",
                    Speaker = speaker,
                    Body = $"在 {c.Tour} 的新闻厅里，{c.Club} 经理针对「{q.TopicTag}」给出了极具侵略性的回应。这番毫不遮掩的自信宣言迅速登上 HLTV 与国内社区头版，赞助商曝光水涨船高，更衣室也瞬间燃起战意。",
                    FollowUp = $"记者记下笔记调侃：这句狠话全网都已经截屏存档了，期待你们在服务器上兑现承诺！",
                    Danmaku = new List<string>
                    {
                        $"这气场太顶了！{c.Club} 就该这么硬气！",
                        $"已录屏留证，赢了封神输了也是顶流哈哈",
                        $"对面 {c.Opp} 看了估计连夜加练道具",
                        "赞助商笑醒，这波头版曝光血赚"
                    }
                },
                PressToneKind.Playful => new AiNarrative
                {
                    Headline = v == 0
                        ? $"发布会秒变脱口秀！{c.Club} 经理机智接梗化解「{q.TopicTag}」拷问"
                        : $"松弛感拉满：{c.Club} 经理幽默金句一小时播放破十万",
                    Speaker = speaker,
                    Body = $"{stageText}，面对 {speaker} 抛出的「{q.TopicTag}」提问，{c.Club} 经理四两拨千斤的幽默回答直接逗笑了全场同行。相关切片迅速占领各大短视频平台热榜，既收获了路人好感，也悄悄替队员卸去了包袱。",
                    FollowUp = "现场记者笑称：以后每次大赛都盼着你们晋级，不然新闻厅可就少了一半乐子。",
                    Danmaku = new List<string>
                    {
                        "哈哈哈高情商大师，记者都被整不会了",
                        "这切片今晚必上 B 站首页！",
                        $"选手听到这段估计笑出声，压力直接清零",
                        $"路人直接被 {c.Club} 经理圈粉了"
                    }
                },
                PressToneKind.Passionate => new AiNarrative
                {
                    Headline = v == 0
                        ? $"铁血护犊！{c.Club} 经理力挺五人组，公开回击「{q.TopicTag}」质疑"
                        : $"更衣室定心丸：{c.Club} 主帅公开担责赢得全队敬重",
                    Speaker = speaker,
                    Body = $"{stageText}，{c.Club} 经理坚定站在选手身前挡下所有外界炮火。多名队内主力随后在社交平台点赞了采访片段，业内人士一致评价这支队伍的凝聚力正处于极佳状态。",
                    FollowUp = $"随队记者感叹：有这样愿意替队员扛雷的管理者，难怪 {c.StarNick} 等主力愿意死心塌地为俱乐部拼命。",
                    Danmaku = new List<string>
                    {
                        "这才是真·好经理，有事第一个挡在前面！",
                        $"更衣室凝聚力拉满了，{c.StarNick} 他们肯定拼命打",
                        "穆里尼奥式护犊名场面，尊重！",
                        "冲这番话，下场无论输赢我都支持到底"
                    }
                },
                PressToneKind.Stern => new AiNarrative
                {
                    Headline = v == 0
                        ? $"吹风机警告！{c.Club} 经理就「{q.TopicTag}」公开施压，要求全队紧绷神经"
                        : $"铁腕立规：{c.Club} 主帅毫不留情点出隐患，获高层力挺",
                    Speaker = speaker,
                    Body = $"{stageText}，{c.Club} 经理拒绝用漂亮话粉饰太平，直截了当地对状态与纪律敲响警钟。尽管部分年轻队员略感压力，但严厉信号立刻提升了训练紧迫感，俱乐部董事会也对这种高标准管理表示赞赏。",
                    FollowUp = "专栏点评：弗格森式的吹风机是把双刃剑，下一场比赛全队的临场反应将检验这次敲打的成色。",
                    Danmaku = new List<string>
                    {
                        "卧槽经典弗格森吹风机！今晚训练室要加班了",
                        "虽然有点凶，但真想冲冠就得这么严",
                        "董事会估计在台下频频点头",
                        $"希望 {c.Club} 队员知耻后勇，下场直接把对面打穿！"
                    }
                },
                PressToneKind.Dismissive => new AiNarrative
                {
                    Headline = v == 0
                        ? $"「下一题！」{c.Club} 经理冷脸驳回 {speaker} 刁钻提问"
                        : $"滴水不漏：{c.Club} 主帅冷处理「{q.TopicTag}」拒绝配合带节奏",
                    Speaker = speaker,
                    Body = $"面对 {speaker} 抛出的敏感议题「{q.TopicTag}」，{c.Club} 经理干脆利落地一刀切回，根本不给媒体借题发挥的机会。台下快门声响成一片，虽然少了些场面话，却意外在社区收获了「硬核不废话」的评价。",
                    FollowUp = "记者摇头苦笑：想从这位经理嘴里套出半点战术机密，简直比破防铁桶阵还难。",
                    Danmaku = new List<string>
                    {
                        "哈哈哈纯正 FM「无可奉告 -> 下一题」名场面！",
                        "这记者本来就在挖坑，直接怼回去太爽了",
                        "少说废话多赢比赛，就喜欢这种冷酷风格",
                        "公关部擦了把汗：至少没说错话哈哈"
                    }
                },
                _ => new AiNarrative
                {
                    Headline = v == 0
                        ? $"稳扎稳打：{c.Club} 经理沉着拆解「{q.TopicTag}」尽显豪门底蕴"
                        : $"滴水不漏！{c.Club} 主帅 {stageText} 给出教科书级专业回应",
                    Speaker = speaker,
                    Body = $"{stageText}，{c.Club} 经理条理清晰地剖析了比赛细节与备战思路，既不妄自菲薄也不轻视对手。专业克制的表态赢得了资深分析师和俱乐部高层的高度认可。",
                    FollowUp = $"分析师评价：能保持这份冷静与专注，{c.Club} 在 {c.Tour} 的下限绝不会低。",
                    Danmaku = new List<string>
                    {
                        "回答滴水不漏，听得出来真懂比赛！",
                        "不飘不躁攒人品，这波稳了",
                        "专业度拉满，高层和赞助商最爱听这种",
                        $"支持 {c.Club}，稳扎稳打拿下 {c.Tour}！"
                    }
                }
            };
        }
    }
}
