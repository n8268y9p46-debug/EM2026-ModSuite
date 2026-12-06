using TMPro;
using UnityEngine;

namespace EM.MatchCenterAndLife
{
    internal sealed partial class ProLifeHubPanel
    {
        private TMP_InputField _specialPressInput;
        private string _specialPressDraft = "";

        internal void OpenSpecialPressTab()
        {
            _pressBoardSubMode = 0;
            NativeShellIntegration.OpenCstvHub(2);
        }

        internal void RefreshSpecialPressTab()
        {
            if (NativeShellIntegration.IsInCareerScene() && IsOpen && _activeTab == 2 && _pressBoardSubMode == 0 && SpecialPressModule.IsActive)
                SelectTab(2);
        }

        private void BuildSpecialPressSubTab(Transform body)
        {
            var panel = UiTheme.CreatePanel("SpecialPressPanel", body, UiTheme.BgPanel,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(panel.gameObject, UiTheme.AccentCyan, 1.2f);

            UiTheme.CreateText("SpTitle", panel.transform, "特别新闻发布会", 17f,
                UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(18, -42), new Vector2(-115, -8));
            UiTheme.CreateButton("SpClose", panel.transform, "结束发布会", 12f, UiTheme.BgCard, UiTheme.TextSecondary,
                () => { _specialPressDraft = ""; SpecialPressModule.End(); SelectTab(2); },
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(-109, -40), new Vector2(-16, -10), pill: true);

            var interview = UiTheme.CreatePanel("SpInterview", panel.transform, UiTheme.BgCard,
                Vector2.zero, new Vector2(0.55f, 1), new Vector2(16, 16), new Vector2(-6, -49));
            var coverage = UiTheme.CreatePanel("SpCoverage", panel.transform, UiTheme.BgInset,
                new Vector2(0.55f, 0), Vector2.one, new Vector2(6, 16), new Vector2(-16, -49));

            BuildSpecialPressInterview(interview.transform);
            BuildSpecialPressCoverage(coverage.transform);
        }

        private void BuildSpecialPressInterview(Transform parent)
        {
            var scroll = UiTheme.CreateVerticalScroll("SpInterviewScroll", parent, Vector2.zero, Vector2.one,
                new Vector2(10, 104), new Vector2(-10, -10), out var rows, spacing: 8f, pad: 4);
            float width = Mathf.Max(80f, scroll.viewport.rect.width - 8f);
            AddSpecialPressText(rows, SpecialPressModule.EventContext, 12.5f, UiTheme.Gold, width);
            AddSpecialPressText(rows, SpecialPressModule.LastStatus, 12f, UiTheme.TextSecondary, width);

            string question = SpecialPressModule.CurrentQuestion;
            bool canAnswer = !SpecialPressModule.IsBusy && !string.IsNullOrWhiteSpace(question);
            if (!string.IsNullOrWhiteSpace(question))
                AddSpecialPressText(rows, question, 15f, UiTheme.AccentCyan, width, FontStyles.Bold);

            foreach (string option in SpecialPressModule.CurrentOptions)
            {
                var button = UiTheme.CreateButton("SpOption", rows, option, 13f, UiTheme.BgInset, UiTheme.TextPrimary,
                    () => SubmitSpecialPressAnswer(option), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var label = button.transform.Find("Label").GetComponent<TextMeshProUGUI>();
                label.alignment = TextAlignmentOptions.MidlineLeft;
                label.enableWordWrapping = true;
                label.overflowMode = TextOverflowModes.Overflow;
                UiTheme.SetRowHeight(button.gameObject, Mathf.Max(40f, label.GetPreferredValues(option, width - 16f, 0f).y + 16f));
                button.interactable = canAnswer;
            }
            UiTheme.ForceRebuildLayout(rows);

            _specialPressInput = UiTheme.CreateInputField("SpCustomInput", parent,
                "输入你的回答", _specialPressDraft, 13f,
                Vector2.zero, new Vector2(1, 0), new Vector2(12, 56), new Vector2(-122, 94));
            _specialPressInput.interactable = canAnswer;
            _specialPressInput.onValueChanged.AddListener((UnityEngine.Events.UnityAction<string>)(v => _specialPressDraft = v));
            UiTheme.CreateButton("SpSend", parent, "发布回答", 13f, UiTheme.WinPill, Color.white,
                () =>
                {
                    if (!canAnswer) return;
                    SubmitSpecialPressAnswer(_specialPressInput != null ? _specialPressInput.text : _specialPressDraft);
                },
                new Vector2(1, 0), new Vector2(1, 0), new Vector2(-112, 56), new Vector2(-12, 94), pill: true)
                .interactable = canAnswer;

            bool canAskNext = !SpecialPressModule.IsBusy && string.IsNullOrWhiteSpace(question);
            UiTheme.CreateButton("SpAskNext", parent, SpecialPressModule.Turns.Count > 0 ? "请记者继续追问" : "请记者提问",
                13f, UiTheme.AccentIndigo, Color.white,
                () =>
                {
                    if (!canAskNext) return;
                    SpecialPressModule.RequestQuestion(RefreshSpecialPressTab);
                    RefreshSpecialPressTab();
                },
                Vector2.zero, Vector2.zero, new Vector2(12, 10), new Vector2(180, 46), pill: true)
                .interactable = canAskNext;
        }

        private void BuildSpecialPressCoverage(Transform parent)
        {
            UiTheme.CreateText("SpCoverageTitle", parent, "媒体报道与问答记录", 15f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), Vector2.one, new Vector2(14, -40), new Vector2(-14, -8));
            var scroll = UiTheme.CreateVerticalScroll("SpReports", parent, Vector2.zero, Vector2.one,
                new Vector2(10, 10), new Vector2(-10, -44), out var rows, spacing: 9f, pad: 4);
            float width = Mathf.Max(80f, scroll.viewport.rect.width - 8f);
            var turns = SpecialPressModule.Turns;
            if (turns.Count == 0)
                AddSpecialPressText(rows, "发布回答后，报道和影响会显示在这里。", 13f, UiTheme.TextSecondary, width);

            for (int i = turns.Count - 1; i >= 0; i--)
            {
                var turn = turns[i];
                if (i < turns.Count - 1)
                    UiTheme.SetRowHeight(UiTheme.CreatePanel("SpReportSeparator", rows, UiTheme.BorderSubtle,
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: false).gameObject, 1f);
                AddSpecialPressText(rows, turn.Headline, 16f, UiTheme.TextPrimary, width, FontStyles.Bold);
                AddSpecialPressText(rows, turn.Report, 14f, UiTheme.TextPrimary, width);
                if (!string.IsNullOrWhiteSpace(turn.FollowUp))
                    AddSpecialPressText(rows, "媒体追问  " + turn.FollowUp, 13f, UiTheme.AccentCyan, width);
                if (!string.IsNullOrWhiteSpace(turn.Consequences))
                    AddSpecialPressText(rows, "游戏影响  " + turn.Consequences, 13f, UiTheme.Gold, width);
                if (!string.IsNullOrWhiteSpace(turn.Transaction))
                    AddSpecialPressText(rows, turn.Transaction, 13f, UiTheme.Gold, width);
                AddSpecialPressText(rows, "记者  " + turn.Question + "\n\n经理  " + turn.Answer, 13f, UiTheme.TextSecondary, width);
            }
            UiTheme.ForceRebuildLayout(rows);
            scroll.verticalNormalizedPosition = 1f;
        }

        private static void AddSpecialPressText(RectTransform rows, string value, float size, Color color,
            float width, FontStyles style = FontStyles.Normal)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var label = UiTheme.CreateText("SpText", rows, value, size, color,
                TextAlignmentOptions.TopLeft, style, true);
            float height = label.GetPreferredValues(value, width, 0f).y;
            UiTheme.SetRowHeight(label.gameObject, Mathf.Max(size + 4f, height + 4f));
        }

        private void SubmitSpecialPressAnswer(string answer)
        {
            if (SpecialPressModule.IsBusy || string.IsNullOrWhiteSpace(SpecialPressModule.CurrentQuestion) || string.IsNullOrWhiteSpace(answer))
                return;
            _specialPressDraft = "";
            SpecialPressModule.SubmitAnswer(answer, RefreshSpecialPressTab);
            RefreshSpecialPressTab();
        }
    }
}
