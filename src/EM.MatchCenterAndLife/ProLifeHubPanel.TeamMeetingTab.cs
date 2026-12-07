using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EM.MatchCenterAndLife
{
    internal sealed partial class ProLifeHubPanel
    {
        private TMP_InputField _meetingAnswerInput;
        private string _meetingAnswerDraft = "";

        public void OpenTeamMeetingTab()
        {
            _pressBoardSubMode = 4;
            NativeShellIntegration.OpenCstvHub(2);
        }

        private void BuildTeamMeetingSubTab(Transform body)
        {
            var players = ProLifeEngine.GetUserPlayers();
            var left = UiTheme.CreatePanel("MeetingLeft", body, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(0.30f, 1), Vector2.zero, new Vector2(-8, 0), rounded: true);
            UiTheme.AddBorderOutline(left.gameObject, UiTheme.AccentIndigo, 1.1f);

            UiTheme.CreateText("MeetingTitle", left.transform, "队内闭门会议", 16f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -40), new Vector2(-16, -8));
            UiTheme.CreateText("MeetingHint", left.transform,
                "无比赛也可召开。选择一名球员，由 AI（或本地回退）以球员身份提出诉求；你答复后球员会当场回应。",
                12f, UiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -112), new Vector2(-16, -44));

            UiTheme.CreateVerticalScroll("MeetingPlayers", left.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 12), new Vector2(-12, -118), out var playerList, spacing: 6f, pad: 2);

            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                if (p == null) continue;
                bool sel = TeamMeetingModule.SelectedPlayer != null && p.Id == TeamMeetingModule.SelectedPlayer.Id;
                var btn = UiTheme.CreateButton($"MeetP_{i}", playerList.transform,
                    $"{p.Nick}  ·  评分 {p.Rating:0.0}  ·  Form {p.Form}", 12f,
                    sel ? UiTheme.AccentIndigo : UiTheme.BgInset, sel ? Color.white : UiTheme.TextSecondary,
                    () =>
                    {
                        TeamMeetingModule.SelectPlayer(p);
                        _meetingAnswerDraft = "";
                        SelectTab(2);
                    },
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, pill: true);
                UiTheme.SetRowHeight(btn.gameObject, 38f);
            }

            // Include Academy (Youth) team players if the club has created an Academy team
            var acadTeam = AiEcosystemEngine.FindUserAcademyTeam();
            if (acadTeam != null && acadTeam.FullSquad != null && acadTeam.FullSquad.Count > 0)
            {
                var acadPlayers = new List<DataPlayer>();
                var seenMain = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < players.Count; i++)
                    if (players[i] != null && !string.IsNullOrEmpty(players[i].Id)) seenMain.Add(players[i].Id);

                for (int i = 0; i < acadTeam.FullSquad.Count; i++)
                {
                    string apid = acadTeam.FullSquad.get_Item(i);
                    if (string.IsNullOrEmpty(apid) || seenMain.Contains(apid)) continue;
                    var ap = DataPlayers.Get(apid);
                    if (ap != null) acadPlayers.Add(ap);
                }

                if (acadPlayers.Count > 0)
                {
                    var divLbl = UiTheme.CreateText("MeetAcadHeader", playerList.transform,
                        $"— 青训队 · {acadTeam.Name} ({acadPlayers.Count}人) —", 11.5f, UiTheme.AccentCyan,
                        TextAlignmentOptions.Center, FontStyles.Bold, false);
                    UiTheme.SetRowHeight(divLbl.gameObject, 24f);

                    for (int i = 0; i < acadPlayers.Count; i++)
                    {
                        var ap = acadPlayers[i];
                        bool sel = TeamMeetingModule.SelectedPlayer != null && ap.Id == TeamMeetingModule.SelectedPlayer.Id;
                        var btn = UiTheme.CreateButton($"MeetAcadP_{i}", playerList.transform,
                            $"[青训] {ap.Nick}  ·  评分 {ap.Rating:0.0}  ·  Form {ap.Form}", 12f,
                            sel ? UiTheme.AccentCyan : UiTheme.BgInset,
                            sel ? new Color(0.04f, 0.10f, 0.18f, 1f) : UiTheme.TextSecondary,
                            () =>
                            {
                                TeamMeetingModule.SelectPlayer(ap);
                                _meetingAnswerDraft = "";
                                SelectTab(2);
                            },
                            Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, pill: true);
                        UiTheme.SetRowHeight(btn.gameObject, 38f);
                    }
                }
            }
            UiTheme.ForceRebuildLayout(playerList);

            var right = UiTheme.CreatePanel("MeetingRight", body, UiTheme.BgPanel,
                new Vector2(0.30f, 0), new Vector2(1, 1), new Vector2(8, 0), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(right.gameObject, UiTheme.BorderSubtle, 1f);

            var sel2 = TeamMeetingModule.SelectedPlayer;
            bool aiOn = AiEcosystemEngine.CanUseAi(AiRole.PlayerVoice, isAutoTrigger: false);
            bool selIsAcad = sel2 != null && acadTeam != null &&
                             string.Equals(sel2.TeamId, acadTeam.Id, StringComparison.OrdinalIgnoreCase);
            string playerHeader = sel2 == null
                ? "请选择左侧球员开始闭门会议"
                : (selIsAcad ? $"与 {sel2.Nick}（青训队）的一对一闭门会议" : $"与 {sel2.Nick} 的一对一闭门会议");
            UiTheme.CreateText("MeetHdr", right.transform, playerHeader, 15f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -38), new Vector2(-148, -8));

            UiTheme.CreateText("MeetAiTag", right.transform,
                aiOn ? "<color=#2FD07C>[AI 球员已接入]</color>" : "<color=#9896B8>[本地球员模拟]</color>",
                12f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineRight, FontStyles.Bold, false,
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(-146, -38), new Vector2(-16, -8));

            UiTheme.CreateText("MeetStatus", right.transform, TeamMeetingModule.LastStatus ?? "", 12f, UiTheme.Gold,
                TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -64), new Vector2(-16, -40));

            if (sel2 == null)
            {
                UiTheme.CreateText("MeetEmpty", right.transform,
                    "在左侧选择一名球员。系统会结合他的出场时间、状态、士气、合同、转会传闻、队友变动、近期战绩和俱乐部活动，扮演该球员向你提问。",
                    13.5f, UiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(28, 28), new Vector2(-28, -96));
                return;
            }

            // Split non-overlapping columns inside MeetingRight:
            // Left sub-pane (52%): Question prompt + Ask button + 4 multi-line answer choices + custom input
            // Right sub-pane (48%): Scrollable dynamic-height conversation transcript
            var talkPane = UiTheme.CreatePanel("MeetingTalkPane", right.transform, UiTheme.BgCard,
                new Vector2(0f, 0f), new Vector2(0.54f, 1f), new Vector2(14f, 14f), new Vector2(-6f, -70f), rounded: true);
            var logPane = UiTheme.CreatePanel("MeetingLogPane", right.transform, UiTheme.BgInset,
                new Vector2(0.54f, 0f), new Vector2(1f, 1f), new Vector2(6f, 14f), new Vector2(-14f, -70f), rounded: true);

            bool canInteract = !TeamMeetingModule.IsBusy;
            bool hasQuestion = !string.IsNullOrWhiteSpace(TeamMeetingModule.CurrentQuestion);
            bool canAnswer = canInteract && hasQuestion;

            var askBtn = UiTheme.CreateButton("MeetAskBtn", talkPane.transform,
                TeamMeetingModule.IsBusy ? "球员思考中..." : (hasQuestion ? "换一个话题 / 继续提问" : "让球员提出疑问"),
                12.5f, UiTheme.AccentIndigo, Color.white,
                () =>
                {
                    if (TeamMeetingModule.IsBusy) return;
                    TeamMeetingModule.RequestPlayerQuestion(RefreshTeamMeetingTabIfActive);
                    SelectTab(2);
                },
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(12, -46), new Vector2(-12, -10), pill: true);
            askBtn.interactable = canInteract;

            var qScroll = UiTheme.CreateVerticalScroll("MeetQAndOpts", talkPane.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(10, 62), new Vector2(-10, -54), out var optList, spacing: 6f, pad: 4);
            float optWidth = Mathf.Max(140f, qScroll.viewport.rect.width - 12f);

            string qText = hasQuestion
                ? $"【{sel2.Nick}】{TeamMeetingModule.CurrentQuestion}"
                : "点击上方「让球员提出疑问」开启一对一谈心。";
            var qLabel = UiTheme.CreateText("MeetQ", optList, qText, 13f, UiTheme.AccentCyan,
                TextAlignmentOptions.TopLeft, FontStyles.Bold, true);
            float qHeight = qLabel.GetPreferredValues(qText, optWidth, 0f).y;
            UiTheme.SetRowHeight(qLabel.gameObject, Mathf.Max(34f, qHeight + 8f));

            for (int i = 0; i < TeamMeetingModule.CurrentOptions.Count; i++)
            {
                string optText = TeamMeetingModule.CurrentOptions[i] ?? "";
                if (string.IsNullOrWhiteSpace(optText)) continue;
                var b = UiTheme.CreateButton($"MeetOpt_{i}", optList, optText, 12.5f,
                    UiTheme.BgInset, UiTheme.TextPrimary,
                    () =>
                    {
                        if (!canAnswer || TeamMeetingModule.IsBusy) return;
                        TeamMeetingModule.SubmitAnswer(optText, RefreshTeamMeetingTabIfActive);
                        SelectTab(2);
                    },
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, pill: false);
                var lbl = b.transform.Find("Label")?.GetComponent<TextMeshProUGUI>();
                if (lbl != null)
                {
                    lbl.alignment = TextAlignmentOptions.MidlineLeft;
                    lbl.enableWordWrapping = true;
                    lbl.overflowMode = TextOverflowModes.Overflow;
                    float bh = lbl.GetPreferredValues(optText, optWidth - 18f, 0f).y;
                    UiTheme.SetRowHeight(b.gameObject, Mathf.Max(40f, bh + 16f));
                }
                else
                {
                    UiTheme.SetRowHeight(b.gameObject, 44f);
                }
                b.interactable = canAnswer;
            }
            UiTheme.ForceRebuildLayout(optList);

            _meetingAnswerInput = UiTheme.CreateInputField("MeetingCustomInput", talkPane.transform,
                hasQuestion ? "或者在这里输入你自己的回答..." : "请先让球员提出疑问...", _meetingAnswerDraft ?? "", 12.5f,
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(12, 12), new Vector2(-114, 50));
            _meetingAnswerInput.interactable = canAnswer;
            _meetingAnswerInput.onValueChanged.AddListener((UnityEngine.Events.UnityAction<string>)(v => _meetingAnswerDraft = v ?? ""));

            var sendBtn = UiTheme.CreateButton("MeetingSendBtn", talkPane.transform, "回复球员", 12.5f,
                canAnswer ? UiTheme.WinPill : UiTheme.BgInset, canAnswer ? Color.white : UiTheme.TextMuted,
                () =>
                {
                    if (!canAnswer || TeamMeetingModule.IsBusy) return;
                    string ans = _meetingAnswerInput != null ? _meetingAnswerInput.text : _meetingAnswerDraft;
                    if (string.IsNullOrWhiteSpace(ans)) return;
                    _meetingAnswerDraft = "";
                    TeamMeetingModule.SubmitAnswer(ans, RefreshTeamMeetingTabIfActive);
                    SelectTab(2);
                },
                new Vector2(1, 0), new Vector2(1, 0), new Vector2(-106, 12), new Vector2(-12, 50), pill: true);
            sendBtn.interactable = canAnswer;

            // Right sub-pane: Conversation History
            UiTheme.CreateText("MeetLogTitle", logPane.transform, "闭门谈话实录", 14f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -36), new Vector2(-14, -6));

            var histScroll = UiTheme.CreateVerticalScroll("MeetingHistory", logPane.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(10, 10), new Vector2(-10, -40), out var histList, spacing: 6f, pad: 4);
            float histWidth = Mathf.Max(140f, histScroll.viewport.rect.width - 32f);

            for (int i = 0; i < TeamMeetingModule.History.Count; i++)
            {
                var line = TeamMeetingModule.History[i];
                if (line == null) continue;
                var card = UiTheme.CreatePanel($"MeetLine_{i}", histList,
                    line.IsPlayer ? new Color(0.10f, 0.20f, 0.42f, 0.96f) : new Color(0.10f, 0.12f, 0.36f, 0.96f),
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                string formatted = $"<b>{line.Speaker}</b>\n{line.Text}";
                var txt = UiTheme.CreateText("T", card.transform, formatted, 12.5f, UiTheme.TextPrimary,
                    TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 6), new Vector2(-12, -6));
                float th = txt.GetPreferredValues(formatted, histWidth, 0f).y;
                UiTheme.SetRowHeight(card.gameObject, Mathf.Max(48f, th + 16f));
            }
            UiTheme.ForceRebuildLayout(histList);
            histScroll.verticalNormalizedPosition = 0f;
        }

        private void RefreshTeamMeetingTabIfActive()
        {
            if (NativeShellIntegration.IsInCareerScene() && IsOpen && _activeTab == 2 && _pressBoardSubMode == 4)
                SelectTab(2);
        }
    }
}
