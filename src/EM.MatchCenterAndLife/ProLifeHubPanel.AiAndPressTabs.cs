using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// Tab 2 (Press Conference, Club Board of Directors, Pre-Match Stance & Documentary)
    /// and Tab 5 (Consequence-First AI Ecosystem Configuration Center & Club Chronicles Log).
    /// </summary>
    internal sealed partial class ProLifeHubPanel
    {
        // Tab 2 state: 0 = Press Conference (AI Journalist), 1 = Board Meeting (AI Board), 2 = Stance & Documentary
        private int _pressBoardSubMode;
        private PressPhase _selectedPressPhase = PressPhase.PostMatch;
        private int _selectedPressQuestionIdx;
        private TMP_InputField _pressCustomAnswerInput;
        private string _pressCustomAnswerDraft = "";

        private int _selectedBoardAgendaIdx;
        private TMP_InputField _boardCustomPitchInput;
        private string _boardCustomPitchDraft = "";

        // Tab 5 state: Unified AI Ecosystem Configuration
        private TMP_InputField _ecoBaseUrlInput;
        private TMP_InputField _ecoApiKeyInput;
        private TMP_InputField _ecoModelInput;
        private TMP_InputField _ecoLoreInput;
        private TMP_InputField _ecoAutoCapInput;
        private bool _hasEcoDraft;
        private string _ecoBaseUrlDraft = "";
        private string _ecoApiKeyDraft = "";
        private string _ecoModelDraft = "";
        private string _ecoLoreDraft = "";
        private string _ecoAutoCapDraft = "";
        private int _previewPromptRoleIdx = 2; // Default preview: PressConference / Board
        private string _aiConfigFeedback = "";

        internal void ShowDockedPressConference(PressPhase phase, DataMatch match, bool fromPreMatchPopup)
        {
            if (SpecialPressModule.IsActive)
                SpecialPressModule.End();
            PressConferenceModule.PinTargetMatch(phase, match);
            PressConferenceModule.OpenedFromPreMatchPopup = fromPreMatchPopup;
            _pressBoardSubMode = 0;
            _selectedPressPhase = phase;
            var resolved = PressConferenceModule.GetTargetMatch(phase);
            _selectedPressQuestionIdx = PressConferenceModule.FindFirstUnansweredQuestionIndex(phase, resolved);
            ShowDocked(2);
        }

        private void CaptureActiveInputDrafts()
        {
            try
            {
                if (_talkPromptInput != null)
                    _talkPromptDraft = _talkPromptInput.text ?? "";
                if (_pressCustomAnswerInput != null)
                    _pressCustomAnswerDraft = _pressCustomAnswerInput.text ?? "";
                if (_specialPressInput != null)
                    _specialPressDraft = _specialPressInput.text ?? "";
                if (_meetingAnswerInput != null)
                    _meetingAnswerDraft = _meetingAnswerInput.text ?? "";
                if (_boardCustomPitchInput != null)
                    _boardCustomPitchDraft = _boardCustomPitchInput.text ?? "";
                if (_ecoBaseUrlInput != null)
                {
                    _hasEcoDraft = true;
                    _ecoBaseUrlDraft = _ecoBaseUrlInput.text ?? "";
                    if (_ecoApiKeyInput != null) _ecoApiKeyDraft = _ecoApiKeyInput.text ?? "";
                    if (_ecoModelInput != null) _ecoModelDraft = _ecoModelInput.text ?? "";
                    if (_ecoLoreInput != null) _ecoLoreDraft = _ecoLoreInput.text ?? "";
                    if (_ecoAutoCapInput != null) _ecoAutoCapDraft = _ecoAutoCapInput.text ?? "";
                }
            }
            catch { }
        }

        private void ClearEcoDrafts()
        {
            _hasEcoDraft = false;
            _ecoBaseUrlDraft = "";
            _ecoApiKeyDraft = "";
            _ecoModelDraft = "";
            _ecoLoreDraft = "";
            _ecoAutoCapDraft = "";
            _ecoBaseUrlInput = null;
            _ecoApiKeyInput = null;
            _ecoModelInput = null;
            _ecoLoreInput = null;
            _ecoAutoCapInput = null;
        }

        private void ClearAllInputDrafts()
        {
            _pressCustomAnswerDraft = "";
            _specialPressDraft = "";
            _meetingAnswerDraft = "";
            _boardCustomPitchDraft = "";
            ClearEcoDrafts();
        }

        private void ResetPressBoardAndAiInputs()
        {
            _pressCustomAnswerInput = null;
            _specialPressInput = null;
            _meetingAnswerInput = null;
            _boardCustomPitchInput = null;
            _ecoBaseUrlInput = null;
            _ecoApiKeyInput = null;
            _ecoModelInput = null;
            _ecoLoreInput = null;
            _ecoAutoCapInput = null;
        }

        // =====================================================================
        // TAB 2: PRESS CONFERENCE (AI JOURNALIST) + BOARD OF DIRECTORS (AI BOARD) + STANCE/DOC
        // =====================================================================
        private void BuildPressAndBoardTab()
        {
            var modeBar = UiTheme.CreatePanel("PressBoardBar", _contentHost, UiTheme.BgPanel,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -52), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(modeBar.gameObject, UiTheme.BorderSubtle);

            var st = LifeStateStore.Current;
            string trustCol = st.BoardTrust >= 70 ? "#2FD07C" : (st.BoardTrust >= 45 ? "#F5B841" : "#F43F5E");
            UiTheme.CreateText("TrustPill", modeBar.transform,
                $"董事会信任 <color={trustCol}><b>{st.BoardTrust}/100</b></color>", 13.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 0), new Vector2(0, 1), new Vector2(16, 0), new Vector2(182, 0));

            string[] subLabels =
            {
                "[新闻厅] 赛前/赛后发布会",
                "[社媒广场] 热搜 & 网友评论",
                "[董事会] 俱乐部高层汇报",
                "[宣传部] 舆论表态 & 纪录片",
                "[队内] 闭门会议 / 球员谈心"
            };
            var area = UiTheme.CreateRect("PBSubBtns", modeBar.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(188, 7), new Vector2(-14, -7));
            float sw = 1f / subLabels.Length;
            for (int i = 0; i < subLabels.Length; i++)
            {
                int idx = i;
                bool active = _pressBoardSubMode == idx;
                UiTheme.CreateButton($"PBMode_{i}", area.transform, subLabels[i], 12f,
                    active ? UiTheme.GetPrimaryAccent() : UiTheme.BgCard,
                    active ? Color.white : UiTheme.TextSecondary,
                    () => { _pressBoardSubMode = idx; SelectTab(2); },
                    new Vector2(i * sw, 0), new Vector2((i + 1) * sw, 1),
                    new Vector2(i == 0 ? 0f : 3f, 0f), new Vector2(i == subLabels.Length - 1 ? 0f : -3f, 0f), pill: true);
            }

            var body = UiTheme.CreateRect("PBBody", _contentHost,
                new Vector2(0, 0), new Vector2(1, 1), Vector2.zero, new Vector2(0, -62));

            switch (_pressBoardSubMode)
            {
                case 0: BuildPressConferenceSubTab(body.transform); break;
                case 1: BuildSocialFeedSubTab(body.transform); break;
                case 2: BuildBoardMeetingSubTab(body.transform); break;
                case 3: BuildStanceAndDocSubTab(body.transform); break;
                default: BuildTeamMeetingSubTab(body.transform); break;
            }
        }

        private void BuildPressConferenceSubTab(Transform body)
        {
            if (SpecialPressModule.IsActive)
            {
                BuildSpecialPressSubTab(body);
                return;
            }
            var match = PressConferenceModule.GetTargetMatch(_selectedPressPhase);
            var questions = PressConferenceModule.BuildContextualQuestions(_selectedPressPhase, match);
            int aiSlot = questions.Count - 1;
            if (questions.Count > 0 && !PressConferenceModule.IsQuestionAlreadyAnswered(_selectedPressPhase, match, aiSlot))
            {
                PressConferenceModule.EnsureAiQuestion(_selectedPressPhase, match, aiSlot, () =>
                {
                    if (!NativeShellIntegration.IsInCareerScene() || !IsOpen || _activeTab != 2 || _pressBoardSubMode != 0)
                        return;
                    // Avoid yanking the active question card out from under the player while they are typing on that slot.
                    if (_selectedPressQuestionIdx == aiSlot && UiTheme.IsAnyInputFieldFocused())
                        return;
                    SelectTab(2);
                });
            }
            bool hasMatch = match != null && questions.Count > 0;
            bool aiOn = AiEcosystemEngine.CanUseAi(AiRole.PressConference, isAutoTrigger: false);

            // Left Column (52%): Phase switch + Real Match Context + (Empty Notice OR Journalist Q&A)
            var left = UiTheme.CreatePanel("PressLeft", body, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(0.52f, 1), Vector2.zero, new Vector2(-8, 0), rounded: true);
            UiTheme.AddBorderOutline(left.gameObject, UiTheme.BorderSubtle);

            DataEmail pendingOfferEmail = null;
            bool hasPendingTransfer = !PressConferenceModule.OpenedFromPreMatchPopup &&
                                      aiOn && TransferEventWatcher.TryGetLatestPendingOfferEmail(out pendingOfferEmail);
            var acadTeam = !PressConferenceModule.OpenedFromPreMatchPopup ? AiEcosystemEngine.FindUserAcademyTeam() : null;
            var acadLastMatch = acadTeam != null ? AiEcosystemEngine.FindLastFinishedTeamMatch(acadTeam.Id, maxDaysAgo: 7) : null;

            // Phase toggle row (clean 3-column layout; zero academy clutter when no academy team exists!)
            UiTheme.CreateButton("PhasePre", left.transform, "赛前新闻发布会", 13f,
                _selectedPressPhase == PressPhase.PreMatch ? UiTheme.AccentIndigo : UiTheme.BgInset,
                Color.white,
                () =>
                {
                    _selectedPressPhase = PressPhase.PreMatch;
                    _selectedPressQuestionIdx = PressConferenceModule.FindFirstUnansweredQuestionIndex(
                        _selectedPressPhase, PressConferenceModule.GetTargetMatch(_selectedPressPhase));
                    SelectTab(2);
                },
                new Vector2(0, 1), new Vector2(0.35f, 1), new Vector2(14, -46), new Vector2(-4, -12), pill: true);

            UiTheme.CreateButton("PhasePost", left.transform, "赛后新闻发布会", 13f,
                _selectedPressPhase == PressPhase.PostMatch ? UiTheme.AccentIndigo : UiTheme.BgInset,
                Color.white,
                () =>
                {
                    _selectedPressPhase = PressPhase.PostMatch;
                    _selectedPressQuestionIdx = PressConferenceModule.FindFirstUnansweredQuestionIndex(
                        _selectedPressPhase, PressConferenceModule.GetTargetMatch(_selectedPressPhase));
                    SelectTab(2);
                },
                new Vector2(0.35f, 1), new Vector2(0.70f, 1), new Vector2(4, -46), new Vector2(-4, -12), pill: true);

            if (PressConferenceModule.OpenedFromPreMatchPopup && _selectedPressPhase == PressPhase.PreMatch)
            {
                UiTheme.CreateButton("ReturnToMatchPopupBtn", left.transform, "返回开赛界面", 12f,
                    UiTheme.WinPill, Color.white,
                    () =>
                    {
                        PressConferenceModule.OpenedFromPreMatchPopup = false;
                        NativeShellIntegration.ReturnToPreMatchPopup();
                    },
                    new Vector2(0.70f, 1), new Vector2(1, 1), new Vector2(4, -46), new Vector2(-14, -12), pill: true);
            }
            else if (hasPendingTransfer)
            {
                UiTheme.CreateButton("OpenSpecialPressBtn", left.transform, "召开转会特别发布会", 12f,
                    UiTheme.AccentCyan, new Color(0.04f, 0.10f, 0.18f, 1f),
                    () =>
                    {
                        if (!AiEcosystemEngine.CanUseAi(AiRole.PressConference, false) ||
                            !TransferEventWatcher.HasPendingTransferAction(pendingOfferEmail))
                        {
                            SelectTab(2);
                            return;
                        }
                        SpecialPressModule.Begin(TransferEventWatcher.SummarizeEmail(pendingOfferEmail), pendingOfferEmail, RefreshSpecialPressTab);
                        SelectTab(2);
                    },
                    new Vector2(0.70f, 1), new Vector2(1, 1), new Vector2(0, -46), new Vector2(-14, -12), pill: true);
            }
            else
            {
                UiTheme.CreateText("AiModeTag", left.transform,
                    aiOn ? "<color=#2FD07C>[AI 记者]</color>" : "<color=#9896B8>[本地记者]</color>",
                    12.5f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineRight, FontStyles.Bold, false,
                    new Vector2(0.70f, 1), new Vector2(1, 1), new Vector2(0, -46), new Vector2(-14, -12));
            }

            // Dedicated Academy press bar — ONLY rendered when the club actually has an Academy team!
            float bodyTopOffset = 0f;
            if (acadTeam != null)
            {
                bodyTopOffset = 36f;
                int acadRank = AiEcosystemEngine.GetUserVrsRank(acadTeam.Id, out _);
                var acadBar = UiTheme.CreatePanel("AcademyPressBar", left.transform, UiTheme.BgInset,
                    new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -84), new Vector2(-14, -52), rounded: true);
                UiTheme.AddBorderOutline(acadBar.gameObject, UiTheme.Gold, 0.7f);

                bool hasAcadPost = acadLastMatch != null;
                float lblEnd = hasAcadPost ? 0.44f : 0.66f;
                UiTheme.CreateText("AcadBarLbl", acadBar.transform,
                    $"青训队 · VRS #{acadRank}", 12f, UiTheme.Gold,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                    new Vector2(0, 0), new Vector2(lblEnd, 1), new Vector2(10, 0), new Vector2(-4, 0));

                if (hasAcadPost)
                {
                    UiTheme.CreateButton("OpenAcadPostBtn", acadBar.transform, "青训赛后发布会", 11.5f,
                        UiTheme.AccentCyan, new Color(0.04f, 0.10f, 0.18f, 1f),
                        () =>
                        {
                            SpecialPressModule.BeginAcademyPostMatch(acadTeam, acadLastMatch, RefreshSpecialPressTab);
                            SelectTab(2);
                        },
                        new Vector2(0.44f, 0), new Vector2(0.72f, 1), new Vector2(3, 3), new Vector2(-3, -3), pill: true);

                    UiTheme.CreateButton("OpenAcadMoveBtn", acadBar.transform, "青训流动发布会", 11.5f,
                        UiTheme.Gold, new Color(0.10f, 0.08f, 0.02f, 1f),
                        () =>
                        {
                            SpecialPressModule.BeginAcademyMovement(RefreshSpecialPressTab);
                            SelectTab(2);
                        },
                        new Vector2(0.72f, 0), new Vector2(1f, 1), new Vector2(3, 3), new Vector2(-6, -3), pill: true);
                }
                else
                {
                    UiTheme.CreateButton("OpenAcadMoveBtn", acadBar.transform, "召开青训流动发布会", 11.5f,
                        UiTheme.Gold, new Color(0.10f, 0.08f, 0.02f, 1f),
                        () =>
                        {
                            SpecialPressModule.BeginAcademyMovement(RefreshSpecialPressTab);
                            SelectTab(2);
                        },
                        new Vector2(0.66f, 0), new Vector2(1f, 1), new Vector2(3, 3), new Vector2(-6, -3), pill: true);
                }
            }

            var leftBody = UiTheme.CreateRect("PressLeftBody", left.transform,
                Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -bodyTopOffset)).transform;

            if (!hasMatch)
            {
                var emptyCard = UiTheme.CreatePanel("NoPressCard", leftBody, UiTheme.BgInset,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 16), new Vector2(-14, -58), rounded: true);
                UiTheme.AddBorderOutline(emptyCard.gameObject, UiTheme.BorderSubtle);

                string phaseTitle = _selectedPressPhase == PressPhase.PreMatch ? "暂无赛前新闻发布会可开" : "暂无赛后新闻发布会可开";
                string phaseHint = _selectedPressPhase == PressPhase.PreMatch
                    ? "未来 3 天内暂无已排期的正式比赛。\n\n推进日程直到有正式比赛赛程（小组赛 / 淘汰赛 / 预选赛）排定后，媒体记者会自动到场提问！"
                    : "最近 3 天内暂无已完赛的正式比赛记录。\n\n打完一场正式比赛（非训练赛）后再进入新闻厅，记者会根据真实比分与胜负情况向你发问！";

                UiTheme.CreateText("NoPressTitle", emptyCard.transform, phaseTitle, 18f, UiTheme.Gold,
                    TextAlignmentOptions.Center, FontStyles.Bold, false,
                    new Vector2(0, 0.52f), new Vector2(1, 0.72f), new Vector2(20, 0), new Vector2(-20, 0));
                UiTheme.CreateText("NoPressBody", emptyCard.transform, phaseHint, 13.5f, UiTheme.TextSecondary,
                    TextAlignmentOptions.Top, FontStyles.Normal, true,
                    new Vector2(0, 0.18f), new Vector2(1, 0.50f), new Vector2(28, 0), new Vector2(-28, 0));
            }
            else
            {
                _selectedPressQuestionIdx = Math.Clamp(_selectedPressQuestionIdx, 0, questions.Count - 1);
                int qIdx = _selectedPressQuestionIdx;
                var activeQ = questions[qIdx];
                int answeredCount = PressConferenceModule.GetAnsweredQuestionCount(_selectedPressPhase, match);
                bool allDone = answeredCount >= PressConferenceModule.MaxQuestionsPerPhase;
                bool activeAnswered = PressConferenceModule.IsQuestionAlreadyAnswered(_selectedPressPhase, match, qIdx);
                bool canAnswerCurrent = !PressConferenceModule.IsBusy && !allDone && !activeAnswered;

                // Match context strip
                var ctxBox = UiTheme.CreatePanel("MatchCtx", leftBody, UiTheme.BgInset,
                    new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -104), new Vector2(-14, -54), rounded: true);
                string progressTag = allDone
                    ? $"  <color=#2FD07C>[本场已全部作答 {answeredCount}/{PressConferenceModule.MaxQuestionsPerPhase}]</color>"
                    : (answeredCount > 0
                        ? $"  <color=#F5B841>[本场进度 {answeredCount}/{PressConferenceModule.MaxQuestionsPerPhase} 题]</color>"
                        : $"  <color=#38BDF8>[本场共 {PressConferenceModule.MaxQuestionsPerPhase} 题 · 每题限答一次]</color>");
                UiTheme.CreateText("CtxTxt", ctxBox.transform,
                    PressConferenceModule.DescribeTargetMatch(_selectedPressPhase, match) + progressTag,
                    12.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, true,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 4), new Vector2(-12, -4));

                // 3 Media Outlet Tabs (each question answerable once; 3 questions total per conference)
                UiTheme.CreateText("QPickLbl", leftBody,
                    $"1. 选择举手提问的媒体记者（已答 {answeredCount}/{PressConferenceModule.MaxQuestionsPerPhase} 题，每题仅限回答一次）：",
                    13f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                    new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -134), new Vector2(-14, -110));

                float qw = 1f / questions.Count;
                for (int i = 0; i < questions.Count; i++)
                {
                    int idx = i;
                    bool sel = i == qIdx;
                    bool qDone = PressConferenceModule.IsQuestionAlreadyAnswered(_selectedPressPhase, match, i);
                    string tabLabel = qDone ? $"{questions[i].Outlet} [已答]" : questions[i].Outlet;
                    Color bgCol = sel
                        ? (qDone ? new Color(0.14f, 0.44f, 0.36f, 0.96f) : UiTheme.GetPrimaryAccent())
                        : (qDone ? new Color(0.09f, 0.24f, 0.22f, 0.92f) : UiTheme.BgInset);
                    Color txtCol = sel
                        ? Color.white
                        : (qDone ? new Color(0.55f, 0.88f, 0.72f, 1f) : UiTheme.TextSecondary);

                    UiTheme.CreateButton($"Outlet_{i}", leftBody, tabLabel, 12f, bgCol, txtCol,
                        () => { _selectedPressQuestionIdx = idx; SelectTab(2); },
                        new Vector2(i * qw, 1), new Vector2((i + 1) * qw, 1),
                        new Vector2(i == 0 ? 14 : 4, -172), new Vector2(i == questions.Count - 1 ? -14 : -4, -138), pill: true);
                }

                // Active Journalist Question Box
                var qCard = UiTheme.CreatePanel("QuestionCard", leftBody, new Color(0.095f, 0.110f, 0.340f, 0.98f),
                    new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -284), new Vector2(-14, -178), rounded: true);
                UiTheme.AddBorderOutline(qCard.gameObject, activeAnswered ? UiTheme.WinPill : UiTheme.AccentCyan, 1.1f);
                string reporterTitle = string.IsNullOrWhiteSpace(activeQ.ReporterName) ? activeQ.Outlet : activeQ.ReporterName;
                string topicSuffix = string.IsNullOrWhiteSpace(activeQ.TopicTag) ? "" : $"  ·  {activeQ.TopicTag}";
                string qHeader = activeAnswered
                    ? $"[{reporterTitle}{topicSuffix}]  <color=#2FD07C>[已回答 · 不可重复作答]</color>"
                    : $"[{reporterTitle}{topicSuffix}]";
                UiTheme.CreateText("QT", qCard.transform, qHeader, 13f, activeAnswered ? UiTheme.WinPill : UiTheme.AccentCyan,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                    new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -28), new Vector2(-14, -6));
                UiTheme.CreateText("QB", qCard.transform, $"「{activeQ.Question}」", 13.5f, Color.white,
                    TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 8), new Vector2(-14, -32));

                // FM / EA FC style bespoke dialogue choices per question
                string ansPrompt = allDone
                    ? $"本场发布会全部 {PressConferenceModule.MaxQuestionsPerPhase} 个问题已回答完毕（每个项目限答 {PressConferenceModule.MaxQuestionsPerPhase} 题）。"
                    : (activeAnswered
                        ? $"该记者的问题已回答完毕（本场进度 {answeredCount}/{PressConferenceModule.MaxQuestionsPerPhase}），请在上方切换未回答的记者。"
                        : "2. 选择你的现场发言（不同语气与措辞对应不同后果，也可在下方自由输入）：");
                UiTheme.CreateText("AnsLbl", leftBody, ansPrompt, 12.5f,
                    (allDone || activeAnswered) ? UiTheme.Gold : UiTheme.TextSecondary,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                    new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -314), new Vector2(-14, -290));

                void OnAnswerFinished()
                {
                    int nextIdx = PressConferenceModule.FindFirstUnansweredQuestionIndex(_selectedPressPhase, match);
                    if (!PressConferenceModule.IsQuestionAlreadyAnswered(_selectedPressPhase, match, nextIdx))
                        _selectedPressQuestionIdx = nextIdx;
                    if (NativeShellIntegration.IsInCareerScene() && IsOpen && _activeTab == 2 && _pressBoardSubMode == 0)
                        SelectTab(2);
                }

                UiTheme.CreateVerticalScroll("PressOptionsScroll", leftBody,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 72), new Vector2(-14, -318), out var optList, spacing: 7f, pad: 2);

                var opts = activeQ.Options;
                for (int i = 0; i < opts.Count; i++)
                {
                    var opt = opts[i];
                    Color toneCol = GetPressToneColor(opt.Tone);
                    string toneHex = GetPressToneHex(opt.Tone);

                    Color baseBg = canAnswerCurrent
                        ? new Color(0.105f, 0.120f, 0.345f, 0.96f)
                        : new Color(0.075f, 0.085f, 0.230f, 0.85f);
                    Color hoverBg = new Color(0.155f, 0.180f, 0.470f, 0.98f);

                    var card = UiTheme.CreatePanel($"PressOpt_{i}", optList, baseBg, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                    UiTheme.SetRowHeight(card.gameObject, 66f);
                    card.raycastTarget = true;
                    UiTheme.AddBorderOutline(card.gameObject,
                        canAnswerCurrent ? new Color(toneCol.r, toneCol.g, toneCol.b, 0.58f) : UiTheme.BorderSubtle, 1.0f);

                    // Left tone stripe
                    var stripe = UiTheme.CreatePanel("Stripe", card.transform,
                        canAnswerCurrent ? toneCol : UiTheme.BorderSubtle,
                        new Vector2(0, 0), new Vector2(0, 1), new Vector2(2, 6), new Vector2(6, -6));
                    stripe.raycastTarget = false;

                    string quoteText = canAnswerCurrent
                        ? $"<b><color={toneHex}>[{opt.ToneBadge}]</color></b>  “{opt.FullReply}”"
                        : $"<b>[{opt.ToneBadge}]</b>  “{opt.FullReply}”";
                    UiTheme.CreateText("Txt", card.transform, quoteText, 12.5f,
                        canAnswerCurrent ? UiTheme.TextPrimary : UiTheme.TextMuted,
                        TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true,
                        new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 5), new Vector2(-12, -5));

                    var btn = card.gameObject.AddComponent<Button>();
                    btn.targetGraphic = card;
                    btn.transition = Selectable.Transition.None;
                    btn.interactable = canAnswerCurrent;
                    UiTheme.BindButtonClick(btn, () =>
                    {
                        if (!canAnswerCurrent || PressConferenceModule.IsBusy) return;
                        if (PressConferenceModule.SubmitAnswer(_selectedPressPhase, match, qIdx, activeQ, opt, opt.ToneBadge, opt.FullReply, OnAnswerFinished) &&
                            PressConferenceModule.IsBusy)
                            SelectTab(2);
                    }, $"PressOpt_{i}");
                    if (canAnswerCurrent)
                        UiClickRouter.BindHover(btn, hovered => { if (card != null) card.color = hovered ? hoverBg : baseBg; });
                }
                UiTheme.ForceRebuildLayout(optList);

                // Free-form custom manager answer bar
                string inputPlaceholder = allDone
                    ? $"本场发布会 {PressConferenceModule.MaxQuestionsPerPhase} 个问题已全部作答完毕"
                    : (activeAnswered
                        ? "该记者问题已回答完毕，请在上方切换其他未回答的记者..."
                        : "或者在这里输入你的自由发言（AI/本地引擎将根据原话先定后果，再写媒体头条与社区评论）...");
                _pressCustomAnswerInput = UiTheme.CreateInputField("PressCustomInput", left.transform,
                    inputPlaceholder, _pressCustomAnswerDraft ?? "", 13f,
                    new Vector2(0, 0), new Vector2(1, 0), new Vector2(14, 16), new Vector2(-156, 62));
                _pressCustomAnswerInput.interactable = canAnswerCurrent;

                string submitLabel = allDone
                    ? $"已完成 ({answeredCount}/{PressConferenceModule.MaxQuestionsPerPhase})"
                    : (activeAnswered ? "该题已答" : (PressConferenceModule.IsBusy ? "裁决中..." : "发布回答"));
                var sendCustom = UiTheme.CreateButton("SendPressCustom", left.transform, submitLabel, 13.5f,
                    canAnswerCurrent ? UiTheme.GetPrimaryAccent() : UiTheme.BgInset,
                    canAnswerCurrent ? Color.white : UiTheme.TextMuted,
                    () =>
                    {
                        if (!canAnswerCurrent || PressConferenceModule.IsBusy) return;
                        string txt = _pressCustomAnswerInput?.text;
                        if (string.IsNullOrWhiteSpace(txt)) return;
                        _pressCustomAnswerDraft = "";
                        _pressCustomAnswerInput = null;
                        if (PressConferenceModule.SubmitAnswer(_selectedPressPhase, match, qIdx, activeQ, null, "自由发言", txt, OnAnswerFinished) &&
                            PressConferenceModule.IsBusy)
                            SelectTab(2);
                    },
                    new Vector2(1, 0), new Vector2(1, 0), new Vector2(-146, 16), new Vector2(-14, 62), pill: true);
                sendCustom.interactable = canAnswerCurrent;
            }

            // Right Column (48%): Consequence Verdict + Media Report + Live Community Reactions + History
            var right = UiTheme.CreatePanel("PressRight", body, UiTheme.BgPanel,
                new Vector2(0.52f, 0), new Vector2(1, 1), new Vector2(8, 0), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(right.gameObject, UiTheme.BorderSubtle);

            UiTheme.CreateText("PRTitle", right.transform,
                string.IsNullOrEmpty(PressConferenceModule.LastStatus)
                    ? "媒体舆论裁决与社区热评"
                    : PressConferenceModule.LastStatus,
                13.5f, UiTheme.Gold, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -38), new Vector2(-16, -10));

            UiTheme.CreateVerticalScroll("PressResultScroll", right.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 12), new Vector2(-12, -44), out var rList, spacing: 8f, pad: 4);

            var outcome = PressConferenceModule.LatestOutcome;
            if (outcome == null)
            {
                var empty = UiTheme.CreatePanel("EmptyPress", rList, UiTheme.BgInset, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.SetRowHeight(empty.gameObject, 128f);
                UiTheme.CreateText("T", empty.transform,
                    "在左侧选择一名记者并发表你的回答！\n\n系统采用「先定后果 -> 再写文案」机制：\n1. 先由 AI（或本地引擎）裁定 PR / 士气 / 状态 / 董事会信任 / 赞助曝光变动；\n2. 再围绕该后果写出完全自洽的媒体头条、记者追问与社区弹幕热评。",
                    13f, UiTheme.TextSecondary, TextAlignmentOptions.Center, FontStyles.Normal, true,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(16, 8), new Vector2(-16, -8));
            }
            else
            {
                string srcTag = outcome.IsAiGenerated ? "<color=#2FD07C>[AI 裁决]</color>" : "<color=#9896B8>[本地裁决]</color>";
                string tagsStr = outcome.Tags.Count > 0 ? "  ·  " + string.Join(" / ", outcome.Tags) : "";

                // Consequence Banner Card
                var consCard = UiTheme.CreatePanel("ConsBanner", rList, new Color(0.11f, 0.13f, 0.36f, 0.98f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.SetRowHeight(consCard.gameObject, 66f);
                UiTheme.AddBorderOutline(consCard.gameObject, UiTheme.Gold, 1.1f);
                UiTheme.CreateText("CT", consCard.transform,
                    $"<b>{srcTag}  已触发后果（定性：{outcome.Verdict}{tagsStr}）</b>\n<color=#2FD07C><b>{outcome.DeltaSummary}</b></color>",
                    13f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 6), new Vector2(-14, -6));

                // Media Report Card
                var repCard = UiTheme.CreatePanel("MediaRep", rList, UiTheme.BgInset, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                int repLines = Math.Max(4, (outcome.MediaReport?.Length ?? 0) / 34 + 4);
                UiTheme.SetRowHeight(repCard.gameObject, Math.Max(128f, 44f + repLines * 20f));
                string fuLine = string.IsNullOrEmpty(outcome.FollowUp) ? "" : $"\n<color=#38BDF8>记者追问/备注：{outcome.FollowUp}</color>";
                UiTheme.CreateText("RT", repCard.transform,
                    $"<color=#F5B841><b>【{outcome.Outlet}】{outcome.Headline}</b></color>\n{outcome.MediaReport}{fuLine}",
                    13.5f, UiTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 10), new Vector2(-14, -10));

                // Community Audience Reactions
                if (outcome.CommunityComments.Count > 0)
                {
                    var comCard = UiTheme.CreatePanel("CommCard", rList, UiTheme.BgInset, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                    UiTheme.SetRowHeight(comCard.gameObject, 38f + outcome.CommunityComments.Count * 24f);
                    string joined = string.Join("\n", outcome.CommunityComments.ConvertAll(x => $"  ● {x}"));
                    UiTheme.CreateText("CMT", comCard.transform,
                        $"<color=#38BDF8><b>社区观众实时反应</b></color>\n{joined}",
                        13f, UiTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                        new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 8), new Vector2(-14, -8));
                }
            }

            // Recent Press History
            var hist = LifeStateStore.Current.PressHistory;
            if (hist.Count > 0)
            {
                var hHdr = UiTheme.CreateRect("PHHdr", rList, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                UiTheme.SetRowHeight(hHdr, 26f);
                UiTheme.CreateText("T", hHdr.transform, "近期发布会档案", 13f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);

                for (int i = 0; i < Math.Min(hist.Count, 5); i++)
                {
                    var h = hist[i];
                    var row = UiTheme.CreatePanel($"PH_{i}", rList, UiTheme.BgCard, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                    UiTheme.SetRowHeight(row.gameObject, 54f);
                    UiTheme.CreateText("T", row.transform,
                        $"<color=#9896B8>[{h.Date} · {h.Phase}]</color> <b>{h.Headline}</b>\n<color=#2FD07C>{h.DeltaSummary}</color>",
                        12f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true,
                        new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 4), new Vector2(-12, -4));
                }
            }
            UiTheme.ForceRebuildLayout(rList);
        }

        private void BuildBoardMeetingSubTab(Transform body)
        {
            bool aiOn = AiEcosystemEngine.CanUseAi(AiRole.Board, isAutoTrigger: false);
            int cd = BoardReviewModule.GetCooldownDaysRemaining();

            // Top Board Telemetry Strip
            var infoStrip = UiTheme.CreatePanel("BoardInfoStrip", body, UiTheme.BgPanel,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -68), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(infoStrip.gameObject, UiTheme.Gold, 1.1f);
            UiTheme.CreateText("BI", infoStrip.transform, BoardReviewModule.BuildBoardBriefingSummary(),
                13.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(16, 6), new Vector2(-150, -6));
            UiTheme.CreateText("BAiTag", infoStrip.transform,
                aiOn ? "<color=#2FD07C>[AI 董事会已接入]</color>" : "<color=#9896B8>[本地董事会模拟]</color>",
                12.5f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineRight, FontStyles.Bold, false,
                new Vector2(1, 0), new Vector2(1, 1), new Vector2(-148, 0), new Vector2(-14, 0));

            // Left Column (50%): Agenda Picker + Free-form Pitch + Convene Button
            var left = UiTheme.CreatePanel("BoardLeft", body, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(0.50f, 1), Vector2.zero, new Vector2(-8, -78), rounded: true);
            UiTheme.AddBorderOutline(left.gameObject, UiTheme.BorderSubtle);

            UiTheme.CreateText("B1", left.transform, "1. 选择本次董事会核心议题（每 7 天可正式召开一次）：", 13.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -36), new Vector2(-14, -8));

            for (int i = 0; i < BoardReviewModule.Agendas.Length; i++)
            {
                int idx = i;
                bool sel = i == _selectedBoardAgendaIdx;
                var ag = BoardReviewModule.Agendas[i];
                float topY = -44f - i * 64f;
                var card = UiTheme.CreatePanel($"Agenda_{i}", left.transform,
                    sel ? new Color(0.145f, 0.165f, 0.480f, 0.98f) : UiTheme.BgInset,
                    new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, topY - 56f), new Vector2(-14, topY), rounded: true);
                card.raycastTarget = true;
                UiTheme.AddBorderOutline(card.gameObject, sel ? UiTheme.GetPrimaryAccent() : UiTheme.BorderSubtle);

                var btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = card;
                btn.transition = Selectable.Transition.None;
                UiTheme.BindButtonClick(btn, () => { _selectedBoardAgendaIdx = idx; SelectTab(2); }, $"Agenda_{i}");

                UiTheme.CreateText("T", card.transform, $"{(sel ? "▸ " : "  ")}{ag.Title}", 13.5f, Color.white,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                    new Vector2(0, 0.48f), new Vector2(1, 1), new Vector2(12, 0), new Vector2(-12, -4));
                UiTheme.CreateText("S", card.transform, ag.Hint, 11.5f, UiTheme.TextSecondary,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                    new Vector2(0, 0), new Vector2(1, 0.50f), new Vector2(12, 4), new Vector2(-12, 0));
            }

            UiTheme.CreateText("B2", left.transform, "2. 经理向董事会补充陈述（留空则使用该议题标准汇报词）：", 13f, UiTheme.TextSecondary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -332), new Vector2(-14, -306));

            _boardCustomPitchInput = UiTheme.CreateInputField("BoardPitchInput", left.transform,
                "输入你想对董事会说的话（如：请求 $20,000 签新选手 / 承诺打进 Major 四强）...", _boardCustomPitchDraft ?? "", 13f,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -388), new Vector2(-14, -338));

            bool canMeet = cd == 0 && !BoardReviewModule.IsBusy;
            var submitBtn = UiTheme.CreateButton("ConveneBoardBtn", left.transform,
                BoardReviewModule.IsBusy
                    ? "董事会正在审议裁决中..."
                    : (cd > 0 ? $"董事会例会冷却中（还剩 {cd} 天）" : "召开俱乐部董事会 · 提交提案"),
                14f, canMeet ? UiTheme.GetPrimaryAccent() : UiTheme.BgInset,
                canMeet ? Color.white : UiTheme.TextMuted,
                () =>
                {
                    if (!canMeet) return;
                    string pitch = _boardCustomPitchInput?.text;
                    _boardCustomPitchDraft = "";
                    _boardCustomPitchInput = null;
                    BoardReviewModule.ConveneBoardMeeting(_selectedBoardAgendaIdx, pitch, () =>
                    {
                        if (NativeShellIntegration.IsInCareerScene() && IsOpen && _activeTab == 2 && _pressBoardSubMode == 2)
                            SelectTab(2);
                    });
                    SelectTab(2);
                },
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -448), new Vector2(-14, -398), pill: true);
            submitBtn.interactable = canMeet;

            UiTheme.CreateText("BoardHint", left.transform,
                "提示：董事会会真实读取你当前的 VRS 世界排名、运营预算、奖杯数与信任度。高信任 + 亮眼战绩可批复最高 $35,000 补贴；连败期盲目伸手要钱则可能被驳回并扣减信任度！",
                12f, UiTheme.TextMuted, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 12), new Vector2(-14, -458));

            // Right Column (50%): Latest Board Resolution + Directives + History
            var right = UiTheme.CreatePanel("BoardRight", body, UiTheme.BgPanel,
                new Vector2(0.50f, 0), new Vector2(1, 1), new Vector2(8, 0), new Vector2(0, -78), rounded: true);
            UiTheme.AddBorderOutline(right.gameObject, UiTheme.BorderSubtle);

            UiTheme.CreateText("BRTitle", right.transform,
                string.IsNullOrEmpty(BoardReviewModule.LastStatus) ? "董事会决议纪要与历史记录" : BoardReviewModule.LastStatus,
                13.5f, UiTheme.Gold, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -38), new Vector2(-16, -10));

            UiTheme.CreateVerticalScroll("BoardResScroll", right.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 12), new Vector2(-12, -44), out var bList, spacing: 8f, pad: 4);

            var outc = BoardReviewModule.LatestOutcome;
            if (outc == null)
            {
                var empty = UiTheme.CreatePanel("EmptyBoard", bList, UiTheme.BgInset, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.SetRowHeight(empty.gameObject, 118f);
                UiTheme.CreateText("T", empty.transform,
                    "点击左侧「召开俱乐部董事会」提交预算申请、战绩汇报或危机说明。\nAI 董事会将先决定实际预算批复与信任度增减，再下达正式会议纪要与新战略指令！",
                    13f, UiTheme.TextSecondary, TextAlignmentOptions.Center, FontStyles.Normal, true,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 8), new Vector2(-14, -8));
            }
            else
            {
                string srcTag = outc.IsAiGenerated ? "<color=#2FD07C>[AI 董事会]</color>" : "<color=#9896B8>[本地董事会]</color>";
                var banner = UiTheme.CreatePanel("BResBanner", bList, new Color(0.11f, 0.13f, 0.36f, 0.98f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.SetRowHeight(banner.gameObject, 64f);
                UiTheme.AddBorderOutline(banner.gameObject, UiTheme.Gold, 1.1f);
                UiTheme.CreateText("T", banner.transform,
                    $"<b>{srcTag}  {outc.Headline}</b>\n<color=#2FD07C><b>{outc.DeltaSummary}</b></color>",
                    13f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 6), new Vector2(-14, -6));

                var minCard = UiTheme.CreatePanel("BMinutes", bList, UiTheme.BgInset, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                int lines = Math.Max(4, (outc.Minutes?.Length ?? 0) / 34 + 4);
                UiTheme.SetRowHeight(minCard.gameObject, Math.Max(120f, 44f + lines * 20f));
                UiTheme.CreateText("T", minCard.transform,
                    $"<b>会议纪要：</b>\n{outc.Minutes}\n\n<color=#38BDF8><b>新阶段董事会指令：</b>{outc.NewDirective}</color>",
                    13.5f, UiTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 10), new Vector2(-14, -10));
            }

            var bHist = LifeStateStore.Current.BoardHistory;
            if (bHist.Count > 0)
            {
                var hdr = UiTheme.CreateRect("BHHdr", bList, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                UiTheme.SetRowHeight(hdr, 26f);
                UiTheme.CreateText("T", hdr.transform, "历次董事会纪要档案", 13f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);

                for (int i = 0; i < Math.Min(bHist.Count, 6); i++)
                {
                    var h = bHist[i];
                    var row = UiTheme.CreatePanel($"BH_{i}", bList, UiTheme.BgCard, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                    UiTheme.SetRowHeight(row.gameObject, 58f);
                    UiTheme.CreateText("T", row.transform,
                        $"<color=#9896B8>[{h.Date} · {h.Agenda}]</color> <b>{h.Headline}</b>\n<color=#2FD07C>{h.DeltaSummary}</color>",
                        12f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true,
                        new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 4), new Vector2(-12, -4));
                }
            }
            UiTheme.ForceRebuildLayout(bList);
        }

        private void BuildStanceAndDocSubTab(Transform body)
        {
            var today = LifeStateStore.GetGameDate();
            var st = LifeStateStore.Current;
            var nextMatch = ProLifeEngine.FindNextUpcomingUserMatch();

            var stanceCard = UiTheme.CreatePanel("StanceCard", body, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(0.50f, 1), Vector2.zero, new Vector2(-8, 0), rounded: true);
            UiTheme.AddBorderOutline(stanceCard.gameObject, UiTheme.AccentIndigo, 1.2f);

            UiTheme.CreateText("STitle", stanceCard.transform, "赛前舆论表态（完赛自动结算 · 邮件反馈）", 16f, UiTheme.Gold,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(18, -42), new Vector2(-18, -10));

            string matchDesc;
            string oppName = "对手";
            string tourName = "正赛";
            if (nextMatch != null)
            {
                DataTeam t1 = null, t2 = null;
                DataTournament tour = null;
                try { t1 = DataTeams.Get(nextMatch.Team1Id); } catch { }
                try { t2 = DataTeams.Get(nextMatch.Team2Id); } catch { }
                try { tour = DataTournaments.Get(nextMatch.TournamentId); } catch { }
                oppName = nextMatch.Team1Id == GlobalValues.TeamId ? (t2?.Name ?? "对手") : (t1?.Name ?? "对手");
                tourName = tour?.Name ?? "正赛";
                matchDesc = $"下一场正赛：<b>{t1?.Name ?? "TBD"}  vs  {t2?.Name ?? "TBD"}</b>\n赛事：{tourName}（{nextMatch.SeriesType} · {nextMatch.Date.Year}-{nextMatch.Date.Month:D2}-{nextMatch.Date.Day:D2}）";
            }
            else
            {
                matchDesc = "当前暂无已排期的下一场正式比赛（进入赛事赛程后将自动识别）。";
            }

            string pendingText = st.PendingStance != null
                ? $"\n<color=#22C55E>当前已锁定表态：{FormatStanceName(st.PendingStance.Kind)}（对阵 {st.PendingStance.OpponentName}）</color>"
                : "\n<color=#9896B8>尚未对下一场正式比赛发表赛前表态。</color>";

            UiTheme.CreateText("SInfo", stanceCard.transform,
                matchDesc + pendingText +
                "\n\n· <b>放狠话</b>：赢球 PR +5 / Form +3；输球触发「回旋镖」Form -3 但黑红 PR +2。\n" +
                "· <b>谦虚攒人品</b>：赢球 PR +2 / Form +1；输球稳住口碑补偿 Form +1。\n" +
                "· <b>发整活梗图</b>：低风险高互动，无论输赢稳涨 PR。",
                13.5f, UiTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(18, 72), new Vector2(-18, -48));

            bool canDeclare = nextMatch != null;
            var b1 = UiTheme.CreateButton("BtnTrash", stanceCard.transform, "赛前放狠话", 13.5f,
                canDeclare ? UiTheme.AccentCrimson : UiTheme.BgInset, canDeclare ? Color.white : UiTheme.TextMuted,
                () => { if (!canDeclare) return; ProLifeEngine.DeclarePreMatchStance(nextMatch.Id, oppName, tourName, PreMatchStanceKind.TrashTalk); SelectTab(2); },
                new Vector2(0, 0), new Vector2(0.33f, 0), new Vector2(18, 18), new Vector2(-6, 60), pill: true);
            b1.interactable = canDeclare;

            var b2 = UiTheme.CreateButton("BtnHumble", stanceCard.transform, "谦虚攒人品", 13.5f,
                canDeclare ? UiTheme.AccentIndigo : UiTheme.BgInset, canDeclare ? Color.white : UiTheme.TextMuted,
                () => { if (!canDeclare) return; ProLifeEngine.DeclarePreMatchStance(nextMatch.Id, oppName, tourName, PreMatchStanceKind.Humble); SelectTab(2); },
                new Vector2(0.33f, 0), new Vector2(0.66f, 0), new Vector2(6, 18), new Vector2(-6, 60), pill: true);
            b2.interactable = canDeclare;

            var b3 = UiTheme.CreateButton("BtnMeme", stanceCard.transform, "发整活梗图", 13.5f,
                canDeclare ? UiTheme.WinPill : UiTheme.BgInset, canDeclare ? Color.white : UiTheme.TextMuted,
                () => { if (!canDeclare) return; ProLifeEngine.DeclarePreMatchStance(nextMatch.Id, oppName, tourName, PreMatchStanceKind.Meme); SelectTab(2); },
                new Vector2(0.66f, 0), new Vector2(1f, 0), new Vector2(6, 18), new Vector2(-18, 60), pill: true);
            b3.interactable = canDeclare;

            var docCard = UiTheme.CreatePanel("DocCard", body, UiTheme.BgPanel,
                new Vector2(0.50f, 0), new Vector2(1, 1), new Vector2(8, 0), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(docCard.gameObject, UiTheme.AccentCyan, 1.1f);

            UiTheme.CreateText("DTitle", docCard.transform, "俱乐部内容制作：《队内语音》 / 《大赛纪录片》", 16f, UiTheme.AccentCyan,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(18, -42), new Vector2(-18, -10));

            var (_, _, recentSummary) = ProLifeEngine.SummarizeRecentOfficialForm();
            int docCd = Math.Max(0, 14 - LifeStateStore.DaysSince(st.LastDocumentaryDate, today));
            string docText = $"当前素材背景：{recentSummary}\n" +
                             "连胜/高光期发布可收割百万播放、高额广告分成与大额 PR；连败期发布则会收获满屏“喜剧片”整活热评！\n\n" +
                             (_lastMediaOutcome != null ? $"<color=#22C55E>{_lastMediaOutcome.Title}</color>\n{_lastMediaOutcome.Body}" : "每 14 天可制作发布一期内容（严格零 VRS 影响）。");

            UiTheme.CreateText("DInfo", docCard.transform, docText, 13.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(18, 74), new Vector2(-18, -48));

            var btnVc = UiTheme.CreateButton("BtnVoiceComms", docCard.transform,
                docCd > 0 ? $"冷却中 ({docCd}天)" : "发布《队内语音》 (-$1,800)", 13.5f,
                docCd == 0 ? UiTheme.AccentIndigo : UiTheme.BgInset, docCd == 0 ? Color.white : UiTheme.TextMuted,
                () => { _lastMediaOutcome = ProLifeEngine.PublishClubDocumentary(isVoiceComms: true); SelectTab(2); },
                new Vector2(0, 0), new Vector2(0.5f, 0), new Vector2(18, 18), new Vector2(-6, 60), pill: true);
            btnVc.interactable = docCd == 0;

            var btnDoc = UiTheme.CreateButton("BtnDoc", docCard.transform,
                docCd > 0 ? $"冷却中 ({docCd}天)" : "发布《战队纪录片》 (-$3,500)", 13.5f,
                docCd == 0 ? UiTheme.AccentCyan : UiTheme.BgInset, docCd == 0 ? new Color(0.08f, 0.10f, 0.18f, 1f) : UiTheme.TextMuted,
                () => { _lastMediaOutcome = ProLifeEngine.PublishClubDocumentary(isVoiceComms: false); SelectTab(2); },
                new Vector2(0.5f, 0), new Vector2(1f, 0), new Vector2(6, 18), new Vector2(-18, 60), pill: true);
            btnDoc.interactable = docCd == 0;
        }

        // =====================================================================
        // TAB 5: UNIFIED AI ECOSYSTEM CONTROL CENTER + PRESET PROMPT + CHRONICLES LOG
        // =====================================================================
        private void BuildAiEcosystemAndLogsTab()
        {
            var st = LifeStateStore.Current;
            int level = Math.Clamp(MatchCenterConfig.AiImmersionLevel.Value, 0, 3);
            int remainAuto = AiEcosystemEngine.GetAutoCallsRemainingToday();
            int capAuto = MatchCenterConfig.AiMaxAutoCallsPerDay.Value;

            // Left Column (54%): API Config + 4-Level Immersion Preset + 4 Role Toggles + In-Match Danmaku Toggle
            var left = UiTheme.CreatePanel("AiEcoLeft", _contentHost, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(0.54f, 1), Vector2.zero, new Vector2(-8, 0), rounded: true);
            UiTheme.AddBorderOutline(left.gameObject, UiTheme.AccentIndigo, 1.2f);

            UiTheme.CreateText("AiHdr", left.transform,
                $"AI 生态接入控制中心  ·  状态：{(AiEcosystemEngine.IsEndpointConfigured ? $"<color=#2FD07C>已配置 ({MatchCenterConfig.TalkAiModel.Value})</color>" : "<color=#F5B841>未配置（当前纯本地模拟）</color>")}",
                14.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -38), new Vector2(-16, -8));

            // 1. OpenAI-Compatible API Fields (preserve unsaved drafts across option/toggle rebuilds)
            bool keyOk = MatchCenterConfig.TryGetPlainTalkAiApiKey(out string decodedKey, out bool keyMismatch);
            string keyPlaceholder = keyMismatch
                ? "电脑/账户变更导致旧 Key 不可解密（已保留原密文），请重新输入 API Key"
                : "API Key (本地 Ollama / LM Studio 可留空)";

            string urlInitial = _hasEcoDraft ? _ecoBaseUrlDraft : MatchCenterConfig.TalkAiBaseUrl.Value;
            string keyInitial = _hasEcoDraft ? _ecoApiKeyDraft : (keyOk ? decodedKey : "");
            string modelInitial = _hasEcoDraft ? _ecoModelDraft : MatchCenterConfig.TalkAiModel.Value;
            string loreInitial = _hasEcoDraft ? _ecoLoreDraft : MatchCenterConfig.AiCustomClubLore.Value;
            string capInitial = _hasEcoDraft ? _ecoAutoCapDraft : capAuto.ToString();

            _ecoBaseUrlInput = UiTheme.CreateInputField("EcoUrl", left.transform,
                "OpenAI 兼容 Base URL (如 https://api.openai.com/v1 或 http://127.0.0.1:11434/v1)",
                urlInitial, 12.5f,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -78), new Vector2(-16, -44));

            _ecoApiKeyInput = UiTheme.CreateInputField("EcoKey", left.transform,
                keyPlaceholder,
                keyInitial, 12.5f,
                new Vector2(0, 1), new Vector2(0.56f, 1), new Vector2(16, -118), new Vector2(-6, -84), isPassword: true);

            _ecoModelInput = UiTheme.CreateInputField("EcoModel", left.transform,
                "模型名 (如 gpt-4o-mini / deepseek-chat / qwen2.5)",
                modelInitial, 12.5f,
                new Vector2(0.56f, 1), new Vector2(1, 1), new Vector2(6, -118), new Vector2(-16, -84));

            _ecoLoreInput = UiTheme.CreateInputField("EcoLore", left.transform,
                "可选：自定义俱乐部人设/梗补充（将自动注入所有角色预设提示词）",
                loreInitial, 12f,
                new Vector2(0, 1), new Vector2(0.76f, 1), new Vector2(16, -158), new Vector2(-6, -124));

            _ecoAutoCapInput = UiTheme.CreateInputField("EcoCap", left.transform,
                "每日自动上限", capInitial, 12.5f,
                new Vector2(0.76f, 1), new Vector2(1, 1), new Vector2(6, -158), new Vector2(-16, -124));

            // Save / Test / Clear buttons
            UiTheme.CreateButton("EcoSaveBtn", left.transform, "保存配置", 13f, UiTheme.WinPill, Color.white,
                () =>
                {
                    MatchCenterConfig.TalkAiBaseUrl.Value = _ecoBaseUrlInput?.text?.Trim() ?? "";
                    string typedKey = _ecoApiKeyInput?.text?.Trim() ?? "";
                    bool keptOldUnreadableKey = MatchCenterConfig.ApiKeyNeedsReentry && string.IsNullOrEmpty(typedKey);
                    if (!keptOldUnreadableKey)
                        MatchCenterConfig.SetTalkAiApiKey(typedKey);
                    string typedModel = _ecoModelInput?.text?.Trim();
                    MatchCenterConfig.TalkAiModel.Value = string.IsNullOrWhiteSpace(typedModel) ? "gpt-4o-mini" : typedModel;
                    MatchCenterConfig.AiCustomClubLore.Value = _ecoLoreInput?.text?.Trim() ?? "";
                    if (int.TryParse(_ecoAutoCapInput?.text?.Trim(), out int parsedCap))
                        MatchCenterConfig.AiMaxAutoCallsPerDay.Value = Math.Clamp(parsedCap, 0, 200);
                    _aiConfigFeedback = keptOldUnreadableKey
                        ? "<color=#F5B841>其他配置已保存；旧 API Key 因环境变更未覆写，请重新输入新 Key（或点清空恢复纯本地）。</color>"
                        : "<color=#2FD07C>配置已保存至 BepInEx 配置文件（API Key 已认证混淆存储）！</color>";
                    ClearEcoDrafts();
                    SelectTab(5);
                },
                new Vector2(0, 1), new Vector2(0.34f, 1), new Vector2(16, -200), new Vector2(-4, -166), pill: true);

            bool ecoBusy = AiEcosystemEngine.IsBusy;
            var testBtn = UiTheme.CreateButton("EcoTestBtn", left.transform, ecoBusy ? "测试中..." : "测试 API 连接", 13f,
                ecoBusy ? UiTheme.BgInset : UiTheme.AccentIndigo, Color.white,
                () =>
                {
                    if (AiEcosystemEngine.IsBusy) return;
                    MatchCenterConfig.TalkAiBaseUrl.Value = _ecoBaseUrlInput?.text?.Trim() ?? MatchCenterConfig.TalkAiBaseUrl.Value;
                    string typedKey = _ecoApiKeyInput?.text?.Trim() ?? "";
                    if (!MatchCenterConfig.ApiKeyNeedsReentry || !string.IsNullOrEmpty(typedKey))
                        MatchCenterConfig.SetTalkAiApiKey(typedKey);
                    string typedModel = _ecoModelInput?.text?.Trim();
                    if (!string.IsNullOrWhiteSpace(typedModel))
                        MatchCenterConfig.TalkAiModel.Value = typedModel;
                    AiEcosystemEngine.TestConnection((ok, msg) =>
                    {
                        _aiConfigFeedback = ok ? $"<color=#2FD07C>{msg}</color>" : $"<color=#F43F5E>{msg}</color>";
                        if (NativeShellIntegration.IsInCareerScene() && IsOpen && _activeTab == 5)
                            SelectTab(5);
                    });
                    SelectTab(5);
                },
                new Vector2(0.34f, 1), new Vector2(0.68f, 1), new Vector2(4, -200), new Vector2(-4, -166), pill: true);
            testBtn.interactable = !ecoBusy;

            UiTheme.CreateButton("EcoClearBtn", left.transform, "清空恢复纯本地", 12.5f, UiTheme.BgCard, UiTheme.TextSecondary,
                () =>
                {
                    MatchCenterConfig.TalkAiBaseUrl.Value = "";
                    MatchCenterConfig.SetTalkAiApiKey("");
                    MatchCenterConfig.AiImmersionLevel.Value = 0;
                    _aiConfigFeedback = "已清空 API 并切换为 0 级纯本地模拟。";
                    ClearEcoDrafts();
                    SelectTab(5);
                },
                new Vector2(0.68f, 1), new Vector2(1, 1), new Vector2(4, -200), new Vector2(-16, -166), pill: true);

            // 2. Immersion Level Selector (0..3)
            UiTheme.CreateText("ImmLbl", left.transform,
                $"2. 选择 AI 接入程度（今日自动触发剩余配额：{remainAuto} / {capAuto}，手动点击不计入自动配额）：",
                12.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -234), new Vector2(-16, -208));

            string[] lvlShort =
            {
                "0级 关闭 AI\n<size=10>全本地规则模拟</size>",
                "1级 仅手动触发\n<size=10>杂谈/发布会/董事会</size>",
                "2级 半自动生态\n<size=10>+比赛/开箱高光弹幕</size>",
                "3级 全生态导演\n<size=10>全部 4 角色全接入</size>"
            };
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                bool active = level == idx;
                float lw = 0.25f;
                var b = UiTheme.CreateButton($"Lvl_{i}", left.transform, lvlShort[i], 12f,
                    active ? UiTheme.GetPrimaryAccent() : UiTheme.BgInset,
                    active ? Color.white : UiTheme.TextSecondary,
                    () => { MatchCenterConfig.AiImmersionLevel.Value = idx; SelectTab(5); },
                    new Vector2(i * lw, 1), new Vector2((i + 1) * lw, 1),
                    new Vector2(i == 0 ? 16 : 4, -290), new Vector2(i == 3 ? -16 : -4, -238), pill: false);
                if (active) UiTheme.AddBorderOutline(b.gameObject, UiTheme.Gold);
            }

            // 3. Per-Role Granular Switches (2x2 Grid)
            UiTheme.CreateText("RoleLbl", left.transform, "3. 精细控制各游戏角色是否交给 AI 扮演（关闭则自动回退本地模拟）：",
                12.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -322), new Vector2(-16, -298));

            BuildRoleToggleBtn(left.transform, 0, "AI 当观众（比赛实时弹幕 / 开箱反应）", MatchCenterConfig.AiRoleAudience.Value,
                () => { MatchCenterConfig.AiRoleAudience.Value = !MatchCenterConfig.AiRoleAudience.Value; SelectTab(5); });
            BuildRoleToggleBtn(left.transform, 1, "AI 当选手（直播杂谈自由对话 / 表态）", MatchCenterConfig.AiRolePlayerVoice.Value,
                () => { MatchCenterConfig.AiRolePlayerVoice.Value = !MatchCenterConfig.AiRolePlayerVoice.Value; SelectTab(5); });
            BuildRoleToggleBtn(left.transform, 2, "AI 当记者（赛前 / 赛后新闻发布会）", MatchCenterConfig.AiRolePressConference.Value,
                () => { MatchCenterConfig.AiRolePressConference.Value = !MatchCenterConfig.AiRolePressConference.Value; SelectTab(5); });
            BuildRoleToggleBtn(left.transform, 3, "AI 当董事会（预算审批 / 信任裁决）", MatchCenterConfig.AiRoleBoard.Value,
                () => { MatchCenterConfig.AiRoleBoard.Value = !MatchCenterConfig.AiRoleBoard.Value; SelectTab(5); });

            // 4. In-Match Live Danmaku HUD Toggle + AI Inbox Social News Toggle (side-by-side)
            bool matchDm = MatchCenterConfig.EnableInMatchDanmaku.Value;
            UiTheme.CreateButton("ToggleMatchDm", left.transform,
                matchDm ? "3D 比赛内弹幕浮层：开" : "3D 比赛内弹幕浮层：关",
                12f, matchDm ? new Color(0.14f, 0.44f, 0.36f, 0.96f) : UiTheme.BgInset, Color.white,
                () => { MatchCenterConfig.EnableInMatchDanmaku.Value = !MatchCenterConfig.EnableInMatchDanmaku.Value; SelectTab(5); },
                new Vector2(0, 1), new Vector2(0.48f, 1), new Vector2(16, -462), new Vector2(-4, -426), pill: true);

            bool inboxNews = MatchCenterConfig.EnableAiSocialInboxEmails.Value;
            UiTheme.CreateButton("ToggleAiInboxMail", left.transform,
                inboxNews ? "AI 社媒新闻投递原版收件箱：开" : "AI 社媒新闻投递原版收件箱：关",
                12f, inboxNews ? new Color(0.14f, 0.44f, 0.36f, 0.96f) : UiTheme.BgInset, Color.white,
                () => { MatchCenterConfig.EnableAiSocialInboxEmails.Value = !MatchCenterConfig.EnableAiSocialInboxEmails.Value; SelectTab(5); },
                new Vector2(0.48f, 1), new Vector2(1, 1), new Vector2(4, -462), new Vector2(-16, -426), pill: true);

            // Preset System Prompt Preview Drawer
            var promptBox = UiTheme.CreatePanel("PromptPreview", left.transform, UiTheme.BgInset,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(16, 14), new Vector2(-16, -472), rounded: true);
            UiTheme.AddBorderOutline(promptBox.gameObject, UiTheme.BorderSubtle);

            string fb = !string.IsNullOrEmpty(_aiConfigFeedback) ? _aiConfigFeedback : $"实时状态：{AiEcosystemEngine.LastGlobalStatus}";
            UiTheme.CreateText("Fb", promptBox.transform, fb, 12f, UiTheme.Gold,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(12, -26), new Vector2(-12, -4));

            string[] roleTabs = { "观众预设", "选手预设", "记者预设", "董事会预设" };
            for (int i = 0; i < 4; i++)
            {
                int rIdx = i;
                bool sel = _previewPromptRoleIdx == rIdx;
                UiTheme.CreateButton($"PRole_{i}", promptBox.transform, roleTabs[i], 11.5f,
                    sel ? UiTheme.AccentIndigo : UiTheme.BgCard, sel ? Color.white : UiTheme.TextSecondary,
                    () => { _previewPromptRoleIdx = rIdx; SelectTab(5); },
                    new Vector2(i * 0.25f, 1), new Vector2((i + 1) * 0.25f, 1),
                    new Vector2(i == 0 ? 10 : 3, -54), new Vector2(i == 3 ? -10 : -3, -30), pill: true);
            }

            string previewText = AiEcosystemEngine.BuildPresetSystemPrompt((AiRole)_previewPromptRoleIdx);
            UiTheme.CreateText("PromptBody", promptBox.transform, AiEcosystemEngine.Truncate(previewText, 460),
                11f, UiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 8), new Vector2(-12, -58));

            // Right Column (46%): Club Chronicles & AI Decision Log
            var right = UiTheme.CreatePanel("LogPanel", _contentHost, UiTheme.BgPanel,
                new Vector2(0.54f, 0), new Vector2(1f, 1), new Vector2(8, 0), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(right.gameObject, UiTheme.BorderSubtle, 1f);

            UiTheme.CreateText("LTitle", right.transform, "俱乐部场外生态编年史（发布会 / 董事会 / 直播 / 开箱）", 14.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -40), new Vector2(-16, -8));

            UiTheme.CreateVerticalScroll("LogScroll", right.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 12), new Vector2(-12, -46), out var logList, spacing: 6f, pad: 4);

            if (st.Logs.Count == 0)
            {
                var empty = UiTheme.CreateRect("EmptyLog", logList, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                UiTheme.SetRowHeight(empty, 80f);
                UiTheme.CreateText("T", empty.transform, "暂无场外生态记录，开启一次直播、开箱、新闻发布会或董事会即可留下俱乐部编年记录。",
                    13f, UiTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal, true);
            }
            else
            {
                foreach (var entry in st.Logs)
                {
                    var item = UiTheme.CreatePanel("LogItem", logList, UiTheme.BgInset, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                    UiTheme.SetRowHeight(item.gameObject, 60f);
                    UiTheme.CreateText("Txt", item.transform,
                        $"<color=#8E8CB5>[{entry.Date}]</color>  <color=#F59E0B><b>[{entry.Category}]</b></color>\n{entry.Summary}",
                        12f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true,
                        new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 4), new Vector2(-12, -4));
                }
            }
            UiTheme.ForceRebuildLayout(logList);
        }

        private static Color GetPressToneColor(PressToneKind tone) => tone switch
        {
            PressToneKind.Assertive => UiTheme.AccentCrimson,
            PressToneKind.Calm => UiTheme.AccentCyan,
            PressToneKind.Passionate => UiTheme.WinPill,
            PressToneKind.Playful => UiTheme.Gold,
            PressToneKind.Stern => new Color(0.98f, 0.57f, 0.24f, 1f),
            _ => new Color(0.58f, 0.64f, 0.72f, 1f)
        };

        private static string GetPressToneHex(PressToneKind tone) => tone switch
        {
            PressToneKind.Assertive => "#F43F5E",
            PressToneKind.Calm => "#38BDF8",
            PressToneKind.Passionate => "#2FD07C",
            PressToneKind.Playful => "#F5B841",
            PressToneKind.Stern => "#FB923C",
            _ => "#94A3B8"
        };

        private static void BuildRoleToggleBtn(Transform parent, int idx, string label, bool enabled, Action onClick)
        {
            int col = idx % 2;
            int row = idx / 2;
            float topY = -328f - row * 46f;
            UiTheme.CreateButton($"RoleTog_{idx}", parent,
                $"{(enabled ? "[开] " : "[关] ")}{label}", 12f,
                enabled ? new Color(0.145f, 0.165f, 0.480f, 0.98f) : UiTheme.BgInset,
                enabled ? Color.white : UiTheme.TextMuted,
                onClick,
                new Vector2(col * 0.5f, 1), new Vector2((col + 1) * 0.5f, 1),
                new Vector2(col == 0 ? 16 : 4, topY - 38f), new Vector2(col == 1 ? -16 : -4, topY), pill: true);
        }
    }
}
