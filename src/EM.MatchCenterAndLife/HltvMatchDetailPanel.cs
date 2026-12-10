using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// Full-width deep purple-indigo HLTV-style match detail view supporting both
    /// post-match breakdown (map cards, veto timeline, MVP card, per-map player stats)
    /// and pre-match preview (VRS delta estimate, map pool comparison, quick pre-match stance).
    /// </summary>
    internal sealed class HltvMatchDetailPanel
    {
        private sealed class PlayerAggRow
        {
            public string PlayerId;
            public string TeamId;
            public string DisplayName;
            public string Nick;
            public string FullName;
            public string Country;
            public int Kills;
            public int Deaths;
            public int Damage;
            public int KastCount;
            public int Rounds;
            public float WeightedRatingSum;
            public int MapCount;
            public float RatingSum;

            public float Adr => Rounds > 0 ? (float)Damage / Rounds : 0f;
            public float KastPct => Rounds > 0 ? Mathf.Clamp((float)KastCount * 100f / Rounds, 0f, 100f) : 0f;
            public float Rating => Rounds > 0 ? WeightedRatingSum / Rounds : (MapCount > 0 ? RatingSum / MapCount : 1.00f);
        }

        private GameObject _rootGo;
        private RectTransform _bodyRoot;
        private DataMatch _currentMatch;
        private List<MapOverallRecord> _currentMaps = new();
        private int _selectedMapIndex = -1; // -1 = All Maps
        private readonly List<(Button btn, Image bg, int mapIdx)> _tabButtons = new();
        private RectTransform _team1ScoreboardRows;
        private RectTransform _team2ScoreboardRows;
        private TextMeshProUGUI _stanceStatusTxt;

        public bool IsOpen => _rootGo != null && _rootGo.activeSelf;

        public void Show(string matchId, int fromCstvTab = -1)
        {
            if (string.IsNullOrWhiteSpace(matchId)) return;
            DataMatch match = null;
            try { match = MatchStorage.Get(matchId); } catch { }
            if (match == null) return;
            NativeShellIntegration.OpenMatchDetail(match, fromCstvTab);
        }

        public void Show(DataMatch match, int fromCstvTab = -1)
        {
            if (match == null) return;
            NativeShellIntegration.OpenMatchDetail(match, fromCstvTab);
        }

        internal void ShowDocked(DataMatch match)
        {
            if (match == null) return;
            EnsureRoot();
            if (_rootGo == null) return;

            _currentMatch = match;
            _selectedMapIndex = -1;
            _currentMaps = CollectMapRecords(match);

            RebuildAll();
            _rootGo.SetActive(true);
        }

        public void Hide()
        {
            NativeShellIntegration.CloseCurrentCustomScreen();
        }

        internal void HideInternal()
        {
            if (_rootGo != null)
                _rootGo.SetActive(false);
        }

        private void EnsureRoot()
        {
            var host = NativeShellIntegration.ViewportHost;
            if (host == null) return;

            if (_rootGo != null && _rootGo.transform.parent == host)
                return;

            if (_rootGo != null)
                UnityEngine.Object.Destroy(_rootGo);

            bool globalOverhaul = MatchCenterConfig.EnableGlobalUiOverhaul.Value;
            var main = UiTheme.CreatePanel("HullHltvMatchDetailRoot", host,
                globalOverhaul ? new Color(0f, 0f, 0f, 0f) : UiTheme.BgCanvas,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: !globalOverhaul);
            main.raycastTarget = true;

            _rootGo = main.gameObject;
            _bodyRoot = main.rectTransform;
            _rootGo.SetActive(false);
        }

        private void RebuildAll()
        {
            UiTheme.ClearChildren(_bodyRoot);
            _tabButtons.Clear();
            _team1ScoreboardRows = null;
            _team2ScoreboardRows = null;
            _stanceStatusTxt = null;

            var match = _currentMatch;
            if (match == null) return;

            var t1 = SafeGetTeam(match.Team1Id);
            var t2 = SafeGetTeam(match.Team2Id);
            var tourney = SafeGetTournament(match.TournamentId);

            BuildTopBanner(match, t1, t2, tourney);

            if (match.IsMatchOver && _currentMaps.Count > 0)
            {
                BuildPostMatchMiddle(match, t1, t2);
                BuildPostMatchScoreboard(match, t1, t2);
            }
            else
            {
                BuildPreMatchPreview(match, t1, t2, tourney);
            }
        }

        private void BuildTopBanner(DataMatch match, DataTeam t1, DataTeam t2, DataTournament tourney)
        {
            var banner = UiTheme.CreatePanel("TopBanner", _bodyRoot, UiTheme.BgPanel,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -126), new Vector2(-14, -10), rounded: true);
            UiTheme.AddBorderOutline(banner.gameObject, UiTheme.BorderSubtle, 1f);

            string t1Name = t1?.Name ?? (string.IsNullOrEmpty(match.Team1Id) ? "待定 (TBD)" : match.Team1Id);
            string t2Name = t2?.Name ?? (string.IsNullOrEmpty(match.Team2Id) ? "待定 (TBD)" : match.Team2Id);

            bool over = match.IsMatchOver;
            bool t1Won = over && match.Team1Score > match.Team2Score;
            bool t2Won = over && match.Team2Score > match.Team1Score;

            // Left Team (Team 1)
            var t1Btn = UiTheme.CreateButton("Team1Name", banner.transform, t1Name, 22f, Color.clear, UiTheme.TextPrimary,
                () => OpenTeamPage(match.Team1Id),
                new Vector2(0, 0), new Vector2(0.31f, 1), new Vector2(24, 16), new Vector2(-100, -16));
            var t1Lbl = t1Btn.GetComponentInChildren<TextMeshProUGUI>();
            if (t1Lbl != null) t1Lbl.alignment = TextAlignmentOptions.MidlineRight;

            UiTheme.CreateGameImage("Team1Logo", banner.transform, match.Team1Id, ImageLoaderType.TEAM,
                new Vector2(0.31f, 0.5f), new Vector2(0.31f, 0.5f), new Vector2(-86, -33), new Vector2(-20, 33));

            Color s1Col = !over ? UiTheme.TextMuted : (t1Won ? UiTheme.WinGreen : UiTheme.AccentCrimson);
            UiTheme.CreateText("Score1", banner.transform, over ? match.Team1Score.ToString() : "-", 38f, s1Col,
                TextAlignmentOptions.Center, FontStyles.Bold, false,
                new Vector2(0.31f, 0), new Vector2(0.37f, 1), Vector2.zero, Vector2.zero);

            // Center Metadata
            var center = UiTheme.CreateRect("CenterMeta", banner.transform,
                new Vector2(0.37f, 0), new Vector2(0.63f, 1), new Vector2(6, 8), new Vector2(-6, -8));

            string dateStr = FormatMatchDate(match.Date);
            UiTheme.CreateText("DateTxt", center.transform, dateStr, 13.5f, UiTheme.TextSecondary,
                TextAlignmentOptions.Center, FontStyles.Normal, false,
                new Vector2(0, 0.78f), new Vector2(1, 1f), Vector2.zero, Vector2.zero);

            string tourneyName = tourney?.Name ?? "职业锦标赛";
            var tourBtn = UiTheme.CreateButton("TourneyBtn", center.transform, tourneyName, 17f, Color.clear, UiTheme.TextPrimary,
                () => OpenTournamentPage(match.TournamentId),
                new Vector2(0, 0.52f), new Vector2(1, 0.78f), Vector2.zero, Vector2.zero);
            var tourLbl = tourBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (tourLbl != null) tourLbl.fontStyle = FontStyles.Bold;

            string subLine = $"{UiTheme.FormatMatchStage(match.Type)}  ·  {match.SeriesType}" +
                             (tourney != null ? $"  ·  {UiTheme.FormatTierName(tourney.Tier)}" : "");
            UiTheme.CreateText("SubTxt", center.transform, subLine, 13f, UiTheme.TextSecondary,
                TextAlignmentOptions.Center, FontStyles.Normal, false,
                new Vector2(0, 0.34f), new Vector2(1, 0.53f), Vector2.zero, Vector2.zero);

            string statusStr = over ? (match.ByTechicalIssue ? "技术判负" : "比赛结束") : "即将开赛";
            UiTheme.CreateText("StatusTxt", center.transform, statusStr, 12.5f, UiTheme.TextMuted,
                TextAlignmentOptions.Center, FontStyles.Normal, false,
                new Vector2(0, 0.18f), new Vector2(1, 0.34f), Vector2.zero, Vector2.zero);

            string vrsText = BuildVrsDeltaLine(match, t1, t2, tourney);
            UiTheme.CreateText("VrsTxt", center.transform, vrsText, 13.5f, over ? UiTheme.WinGreen : UiTheme.AccentCyan,
                TextAlignmentOptions.Center, FontStyles.Bold, false,
                new Vector2(0, 0.00f), new Vector2(1, 0.20f), Vector2.zero, Vector2.zero);

            // Right Team (Team 2)
            Color s2Col = !over ? UiTheme.TextMuted : (t2Won ? UiTheme.WinGreen : UiTheme.AccentCrimson);
            UiTheme.CreateText("Score2", banner.transform, over ? match.Team2Score.ToString() : "-", 38f, s2Col,
                TextAlignmentOptions.Center, FontStyles.Bold, false,
                new Vector2(0.63f, 0), new Vector2(0.69f, 1), Vector2.zero, Vector2.zero);

            UiTheme.CreateGameImage("Team2Logo", banner.transform, match.Team2Id, ImageLoaderType.TEAM,
                new Vector2(0.69f, 0.5f), new Vector2(0.69f, 0.5f), new Vector2(20, -33), new Vector2(86, 33));

            var t2Btn = UiTheme.CreateButton("Team2Name", banner.transform, t2Name, 22f, Color.clear, UiTheme.TextPrimary,
                () => OpenTeamPage(match.Team2Id),
                new Vector2(0.69f, 0), new Vector2(0.89f, 1), new Vector2(100, 16), new Vector2(-10, -16));
            var t2Lbl = t2Btn.GetComponentInChildren<TextMeshProUGUI>();
            if (t2Lbl != null) t2Lbl.alignment = TextAlignmentOptions.MidlineLeft;

            // Top-right action buttons
            float rightX = -14f;
            UiTheme.CreateButton("CloseBtn", banner.transform, "返回", 13.5f, UiTheme.BgCard, UiTheme.TextPrimary,
                Hide,
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(rightX - 66f, -42f), new Vector2(rightX, -12f), pill: true);
            rightX -= 74f;

            UiTheme.CreateButton("NativeBtn", banner.transform, "原版弹窗", 12.5f, UiTheme.BgInset, UiTheme.TextSecondary,
                () =>
                {
                    string mid = match.Id;
                    NativeShellIntegration.CloseCurrentCustomScreen();
                    MatchCenterPlugin.OpenVanillaMatchPopup(mid);
                },
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(rightX - 84f, -42f), new Vector2(rightX, -12f), pill: true);
            rightX -= 92f;

            bool canWatch = false;
            try { canWatch = MatchWatch.CanWatch(match); } catch { }
            if (canWatch)
            {
                UiTheme.CreateButton("WatchBtn", banner.transform, over ? "回放" : "观赛", 13f, UiTheme.AccentCrimson, Color.white,
                    () =>
                    {
                        NativeShellIntegration.HideCustomPagesOnly();
                        try { MatchWatch.Start(match); } catch { }
                    },
                    new Vector2(1, 1), new Vector2(1, 1), new Vector2(rightX - 72f, -42f), new Vector2(rightX, -12f), pill: true);
            }
        }

        private void BuildPostMatchMiddle(DataMatch match, DataTeam t1, DataTeam t2)
        {
            var mid = UiTheme.CreateRect("MiddleRow", _bodyRoot,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -472), new Vector2(-14, -138));

            // Column 1: Map Cards (0..28%)
            var mapsWrap = UiTheme.CreateRect("MapsColumn", mid.transform,
                new Vector2(0, 0), new Vector2(0.28f, 1), Vector2.zero, new Vector2(-6, 0));
            UiTheme.CreateVerticalScroll("MapsScroll", mapsWrap.transform,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, out var mapContent, spacing: 8f, pad: 0);

            var vetoSteps = match.Veto?.Steps != null ? UiTheme.ToList(match.Veto.Steps) : new List<MatchVetoStep>();
            float cardH = _currentMaps.Count <= 3 ? 106f : 64f;

            for (int i = 0; i < _currentMaps.Count; i++)
            {
                int mapIdx = i;
                var rec = _currentMaps[i];
                BuildMapScoreCard(mapContent, match, rec, t1, t2, vetoSteps, cardH, () => SelectMapTab(mapIdx));
            }
            UiTheme.ForceRebuildLayout(mapContent);

            // Column 2: Map Veto Timeline (28%..51%)
            var vetoPanel = UiTheme.CreatePanel("VetoPanel", mid.transform, UiTheme.BgPanel,
                new Vector2(0.28f, 0), new Vector2(0.51f, 1), new Vector2(6, 0), new Vector2(-6, 0), rounded: true);
            UiTheme.AddBorderOutline(vetoPanel.gameObject, UiTheme.BorderSubtle, 1f);

            UiTheme.CreateText("VetoTitle", vetoPanel.transform, "地图禁选", 15.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -38), new Vector2(-16, -8));

            UiTheme.CreateVerticalScroll("VetoScroll", vetoPanel.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(8, 8), new Vector2(-8, -38), out var vetoContent, spacing: 3f, pad: 2);

            if (vetoSteps.Count > 0)
            {
                for (int i = 0; i < vetoSteps.Count; i++)
                    BuildVetoRow(vetoContent, i + 1, vetoSteps[i], match, t1, t2);
            }
            else
            {
                var emptyRow = UiTheme.CreateRect("NoVeto", vetoContent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                UiTheme.SetRowHeight(emptyRow, 70f);
                UiTheme.CreateText("NoVetoTxt", emptyRow.transform, "本场无详细地图禁选记录", 14f, UiTheme.TextMuted,
                    TextAlignmentOptions.Center);
            }

            if (match.HasViewers && match.ViewersPeak > 0)
            {
                var viewersRow = UiTheme.CreatePanel("ViewersInfo", vetoContent, UiTheme.BgInset,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.SetRowHeight(viewersRow.gameObject, 30f);
                UiTheme.CreateText("ViewersTxt", viewersRow.transform,
                    $"峰值观众: {match.ViewersPeak:N0}   ·   累计观看: {match.ViewersTotal:N0}",
                    12.5f, UiTheme.TextSecondary, TextAlignmentOptions.Center);
            }
            UiTheme.ForceRebuildLayout(vetoContent);

            // Column 3: Match MVP Card (51%..100%)
            var mvpPanel = UiTheme.CreatePanel("MvpPanel", mid.transform, UiTheme.BgPanel,
                new Vector2(0.51f, 0), new Vector2(1f, 1), new Vector2(6, 0), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(mvpPanel.gameObject, UiTheme.BorderSubtle, 1f);

            BuildMvpCard(mvpPanel.transform, match, t1, t2);
        }

        private void BuildMapScoreCard(RectTransform parent, DataMatch match, MapOverallRecord rec, DataTeam t1, DataTeam t2,
            List<MatchVetoStep> vetoSteps, float height, Action onClick)
        {
            var card = UiTheme.CreatePanel($"MapCard_{rec.Map}", parent, UiTheme.BgCard,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
            UiTheme.SetRowHeight(card.gameObject, height);
            card.gameObject.AddComponent<RectMask2D>();
            UiTheme.AddBorderOutline(card.gameObject, UiTheme.BorderSubtle, 1f);

            // Map background artwork with dark readable gradient overlay.
            var bgArt = UiTheme.CreateGameImage("MapBg", card.transform, rec.Map.ToString(), ImageLoaderType.MAP,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, preserveAspect: false);
            bgArt.color = new Color(1f, 1f, 1f, 0.58f);

            var grad = UiTheme.CreateRect("MapOverlay", card.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).AddComponent<Image>();
            grad.sprite = UiTheme.GetMapGradientOverlaySprite();
            grad.color = Color.white;
            grad.raycastTarget = false;

            var btn = card.gameObject.AddComponent<Button>();
            btn.targetGraphic = card;
            UiTheme.BindButtonClick(btn, onClick, $"MapCard_{rec.Map}");

            string mapTitle = UiTheme.FormatMapName(rec.Map);
            UiTheme.CreateText("MapName", card.transform, mapTitle, 14.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.Top, FontStyles.Bold, false,
                new Vector2(0, 0.72f), new Vector2(1, 0.96f), Vector2.zero, Vector2.zero);

            int s1 = rec.GetTeamScore(match.Team1Id);
            int s2 = rec.GetTeamScore(match.Team2Id);
            bool w1 = s1 > s2;

            // Veto badge detection
            MatchVetoStep pickStep = null;
            for (int i = 0; i < vetoSteps.Count; i++)
            {
                if (vetoSteps[i] != null && vetoSteps[i].Map == rec.Map &&
                    (vetoSteps[i].Action == VetoAction.Pick || vetoSteps[i].Action == VetoAction.Decider))
                {
                    pickStep = vetoSteps[i];
                    break;
                }
            }

            // Left Team1 block
            UiTheme.CreateGameImage("T1Logo", card.transform, match.Team1Id, ImageLoaderType.TEAM,
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(12, -16), new Vector2(44, 16));
            UiTheme.CreateText("T1Name", card.transform, t1?.Nick ?? t1?.Name ?? "T1", 13.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                new Vector2(0, 0.42f), new Vector2(0.36f, 0.72f), new Vector2(50, 0), Vector2.zero);
            UiTheme.CreateText("T1Score", card.transform, s1.ToString(), 22f, w1 ? UiTheme.WinGreen : UiTheme.AccentCrimson,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 0.12f), new Vector2(0.30f, 0.46f), new Vector2(50, 0), Vector2.zero);

            if (pickStep != null && pickStep.Action == VetoAction.Pick && pickStep.ByTeamOne)
                AddMiniBadge(card.transform, "自选", UiTheme.AccentCrimson, new Vector2(0, 0), new Vector2(0, 0), new Vector2(12, 8), new Vector2(52, 26));

            // Center half scores
            string halves = BuildHalfScoresText(rec, match.Team1Id, match.Team2Id, pickStep?.TeamOneStartsAttack ?? false);
            UiTheme.CreateText("Halves", card.transform, halves, 13.5f, UiTheme.TextSecondary,
                TextAlignmentOptions.Center, FontStyles.Normal, false,
                new Vector2(0.28f, 0.18f), new Vector2(0.72f, 0.65f), Vector2.zero, Vector2.zero);

            if (pickStep != null && pickStep.Action == VetoAction.Decider)
                AddMiniBadge(card.transform, "决胜图", UiTheme.WinPill, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-28, 8), new Vector2(28, 26));

            // Right Team2 block
            UiTheme.CreateGameImage("T2Logo", card.transform, match.Team2Id, ImageLoaderType.TEAM,
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-44, -16), new Vector2(-12, 16));
            UiTheme.CreateText("T2Name", card.transform, t2?.Nick ?? t2?.Name ?? "T2", 13.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineRight, FontStyles.Normal, false,
                new Vector2(0.64f, 0.42f), new Vector2(1, 0.72f), Vector2.zero, new Vector2(-50, 0));
            UiTheme.CreateText("T2Score", card.transform, s2.ToString(), 22f, !w1 ? UiTheme.WinGreen : UiTheme.AccentCrimson,
                TextAlignmentOptions.MidlineRight, FontStyles.Bold, false,
                new Vector2(0.70f, 0.12f), new Vector2(1, 0.46f), Vector2.zero, new Vector2(-50, 0));

            if (pickStep != null && pickStep.Action == VetoAction.Pick && !pickStep.ByTeamOne)
                AddMiniBadge(card.transform, "自选", UiTheme.AccentCrimson, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-52, 8), new Vector2(-12, 26));
        }

        private static void AddMiniBadge(Transform parent, string text, Color bg, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
        {
            var p = UiTheme.CreatePanel("Badge_" + text, parent, bg, aMin, aMax, oMin, oMax, rounded: true, pill: true);
            UiTheme.CreateText("Txt", p.transform, text, 10.5f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        }

        private void BuildVetoRow(RectTransform parent, int index, MatchVetoStep step, DataMatch match, DataTeam t1, DataTeam t2)
        {
            if (step == null) return;
            var row = UiTheme.CreatePanel($"Veto_{index}", parent, UiTheme.BgInset,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
            UiTheme.SetRowHeight(row.gameObject, 30f);

            UiTheme.CreateText("Idx", row.transform, index.ToString(), 13f, UiTheme.TextMuted,
                TextAlignmentOptions.Center, FontStyles.Bold, false,
                new Vector2(0, 0), new Vector2(0, 1), new Vector2(6, 0), new Vector2(28, 0));

            string mapName = UiTheme.FormatMapName(step.Map);
            if (step.Action == VetoAction.Decider)
            {
                UiTheme.CreateText("Desc", row.transform, $"<color=#22C55E><b>{mapName}</b></color> 为剩余决胜图", 13.5f, UiTheme.TextSecondary,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(34, 0), new Vector2(-10, 0));
            }
            else
            {
                string teamId = step.ByTeamOne ? match.Team1Id : match.Team2Id;
                string teamName = step.ByTeamOne ? (t1?.Nick ?? t1?.Name ?? "T1") : (t2?.Nick ?? t2?.Name ?? "T2");
                UiTheme.CreateGameImage("Logo", row.transform, teamId, ImageLoaderType.TEAM,
                    new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(32, -10), new Vector2(52, 10));

                string verb = step.Action == VetoAction.Ban ? "禁用了" : "选择了";
                string mapColor = step.Action == VetoAction.Ban ? "#E64967" : "#7B83FF";
                UiTheme.CreateText("Desc", row.transform,
                    $"<b>{teamName}</b> {verb} <color={mapColor}><b>{mapName}</b></color>",
                    13.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(58, 0), new Vector2(-10, 0));
            }
        }

        private void BuildMvpCard(Transform parent, DataMatch match, DataTeam t1, DataTeam t2)
        {
            UiTheme.CreateText("MvpHeader", parent, "★  比赛 MVP", 15f, UiTheme.Gold,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(18, -38), new Vector2(-18, -8));

            var allRows = AggregatePlayers(-1);
            PlayerAggRow mvp = null;
            if (!string.IsNullOrEmpty(match.MVPId))
                mvp = allRows.FirstOrDefault(r => string.Equals(r.PlayerId, match.MVPId, StringComparison.OrdinalIgnoreCase));
            mvp ??= allRows.OrderByDescending(r => r.Rating).FirstOrDefault();

            if (mvp == null)
            {
                UiTheme.CreateText("NoMvp", parent, "暂无本场选手统计数据", 15f, UiTheme.TextMuted, TextAlignmentOptions.Center);
                return;
            }

            // Portrait Frame
            var portraitBox = UiTheme.CreatePanel("MvpPortraitBox", parent, UiTheme.BgInset,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -238), new Vector2(186, -46), rounded: true);
            UiTheme.AddBorderOutline(portraitBox.gameObject, UiTheme.BorderSubtle, 1f);
            UiTheme.CreateGameImage("MvpPhoto", portraitBox.transform, mvp.PlayerId, ImageLoaderType.PLAYER,
                Vector2.zero, Vector2.one, new Vector2(4, 4), new Vector2(-4, -4), preserveAspect: true);

            var portraitBtn = portraitBox.gameObject.AddComponent<Button>();
            portraitBtn.transition = Selectable.Transition.None;
            UiTheme.BindButtonClick(portraitBtn, () => OpenPlayerPage(mvp.PlayerId), "MvpPortrait");

            // Identity Block
            var nickBtn = UiTheme.CreateButton("MvpNickBtn", parent, mvp.Nick, 30f, Color.clear, UiTheme.TextPrimary,
                () => OpenPlayerPage(mvp.PlayerId),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(204, -104), new Vector2(-20, -52));
            var nickLbl = nickBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (nickLbl != null) { nickLbl.alignment = TextAlignmentOptions.MidlineLeft; nickLbl.fontStyle = FontStyles.Bold; }

            UiTheme.CreateText("MvpFullName", parent, mvp.FullName, 15f, UiTheme.TextSecondary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(212, -134), new Vector2(-20, -106));

            string mvpTeamName = mvp.TeamId == match.Team1Id ? (t1?.Name ?? "Team 1") : (t2?.Name ?? "Team 2");
            UiTheme.CreateGameImage("MvpFlag", parent, mvp.Country, ImageLoaderType.FLAG,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(212, -166), new Vector2(238, -148));
            UiTheme.CreateGameImage("MvpTeamLogo", parent, mvp.TeamId, ImageLoaderType.TEAM,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(246, -170), new Vector2(272, -144));
            UiTheme.CreateText("MvpTeamTxt", parent, mvpTeamName, 15f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(280, -172), new Vector2(-20, -142));

            // 4 Stat Cards Row along bottom of MVP Panel
            var statsRow = UiTheme.CreateRect("MvpStatsRow", parent,
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(18, 16), new Vector2(-18, 104));

            BuildMvpStatBox(statsRow.transform, 0, "评分", mvp.Rating.ToString("F2"), isPill: true, pillColor: UiTheme.RatingPillColor(mvp.Rating));
            BuildMvpStatBox(statsRow.transform, 1, "K-D", $"{mvp.Kills}-{mvp.Deaths}", isPill: false, pillColor: Color.clear);
            BuildMvpStatBox(statsRow.transform, 2, "ADR", mvp.Adr.ToString("F1"), isPill: false, pillColor: Color.clear);
            BuildMvpStatBox(statsRow.transform, 3, "KAST", $"{mvp.KastPct:F1}%", isPill: false, pillColor: Color.clear);
        }

        private static void BuildMvpStatBox(Transform parent, int colIndex, string title, string value, bool isPill, Color pillColor)
        {
            float w = 0.25f;
            float x0 = colIndex * w;
            float x1 = x0 + w;
            var box = UiTheme.CreatePanel($"StatBox_{colIndex}", parent, UiTheme.BgInset,
                new Vector2(x0, 0), new Vector2(x1, 1),
                new Vector2(colIndex == 0 ? 0 : 6, 0),
                new Vector2(colIndex == 3 ? 0 : -6, 0), rounded: true);
            UiTheme.AddBorderOutline(box.gameObject, UiTheme.BorderSubtle, 1f);

            UiTheme.CreateText("Lbl", box.transform, title, 12.5f, UiTheme.TextMuted,
                TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                new Vector2(0, 0.60f), new Vector2(1, 0.92f), new Vector2(14, 0), new Vector2(-10, 0));

            if (isPill)
            {
                var pill = UiTheme.CreatePanel("ValPill", box.transform, pillColor,
                    new Vector2(0, 0.14f), new Vector2(0, 0.56f), new Vector2(14, 0), new Vector2(82, 0), rounded: true, pill: true);
                UiTheme.CreateText("Val", pill.transform, value, 18f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            }
            else
            {
                UiTheme.CreateText("Val", box.transform, value, 22f, UiTheme.TextPrimary,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                    new Vector2(0, 0.10f), new Vector2(1, 0.60f), new Vector2(14, 0), new Vector2(-10, 0));
            }
        }

        private void BuildPostMatchScoreboard(DataMatch match, DataTeam t1, DataTeam t2)
        {
            var panel = UiTheme.CreatePanel("ScoreboardPanel", _bodyRoot, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 12), new Vector2(-14, -484), rounded: true);
            UiTheme.AddBorderOutline(panel.gameObject, UiTheme.BorderSubtle, 1f);

            // Header bar + Map filter tabs
            UiTheme.CreateText("HeaderTitle", panel.transform, "比赛数据", 16f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -42), new Vector2(120, -8));

            float tabX = 128f;
            AddMapTabButton(panel.transform, "所有地图", -1, ref tabX, 98f);
            for (int i = 0; i < _currentMaps.Count; i++)
            {
                int mapIdx = i;
                AddMapTabButton(panel.transform, UiTheme.FormatMapName(_currentMaps[i].Map), mapIdx, ref tabX, 90f);
            }

            // Two team cards side-by-side
            _team1ScoreboardRows = BuildTeamScoreboardShell(panel.transform, "Team1Board",
                new Vector2(0, 0), new Vector2(0.5f, 1), new Vector2(14, 12), new Vector2(-6, -50),
                match.Team1Id, t1?.Name ?? "Team 1");
            _team2ScoreboardRows = BuildTeamScoreboardShell(panel.transform, "Team2Board",
                new Vector2(0.5f, 0), new Vector2(1f, 1), new Vector2(6, 12), new Vector2(-14, -50),
                match.Team2Id, t2?.Name ?? "Team 2");

            SelectMapTab(-1);
        }

        private void AddMapTabButton(Transform parent, string label, int mapIdx, ref float x, float width)
        {
            var btn = UiTheme.CreateButton($"Tab_{mapIdx}", parent, label, 13.5f, UiTheme.BgCard, UiTheme.TextPrimary,
                () => SelectMapTab(mapIdx),
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -40), new Vector2(x + width, -10), pill: true);
            _tabButtons.Add((btn, btn.GetComponent<Image>(), mapIdx));
            x += width + 8f;
        }

        private RectTransform BuildTeamScoreboardShell(Transform parent, string name,
            Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax, string teamId, string teamName)
        {
            var card = UiTheme.CreatePanel(name, parent, UiTheme.BgInset, aMin, aMax, oMin, oMax, rounded: true);
            UiTheme.AddBorderOutline(card.gameObject, UiTheme.BorderSubtle, 1f);

            // Column header bar
            var hdr = UiTheme.CreatePanel("Header", card.transform, UiTheme.BgCardAlt,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -38), Vector2.zero, rounded: false);
            UiTheme.CreateGameImage("Logo", hdr.transform, teamId, ImageLoaderType.TEAM,
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(12, -11), new Vector2(34, 11));
            var tBtn = UiTheme.CreateButton("TeamName", hdr.transform, teamName, 14.5f, Color.clear, UiTheme.TextPrimary,
                () => OpenTeamPage(teamId),
                new Vector2(0, 0), new Vector2(0.55f, 1), new Vector2(36, 0), Vector2.zero);
            var tLbl = tBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (tLbl != null) { tLbl.alignment = TextAlignmentOptions.MidlineLeft; tLbl.fontStyle = FontStyles.Bold; }

            UiTheme.CreateText("ColKD", hdr.transform, "K-D", 12.5f, UiTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold, false,
                new Vector2(0.56f, 0), new Vector2(0.68f, 1), Vector2.zero, Vector2.zero);
            UiTheme.CreateText("ColADR", hdr.transform, "ADR", 12.5f, UiTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold, false,
                new Vector2(0.68f, 0), new Vector2(0.78f, 1), Vector2.zero, Vector2.zero);
            UiTheme.CreateText("ColKAST", hdr.transform, "KAST", 12.5f, UiTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold, false,
                new Vector2(0.78f, 0), new Vector2(0.89f, 1), Vector2.zero, Vector2.zero);
            UiTheme.CreateText("ColRat", hdr.transform, "评分", 12.5f, UiTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold, false,
                new Vector2(0.89f, 0), new Vector2(1.00f, 1), Vector2.zero, Vector2.zero);

            UiTheme.CreateVerticalScroll("RowsScroll", card.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(4, 6), new Vector2(-4, -42), out var content, spacing: 5f, pad: 4);
            return content;
        }

        private void SelectMapTab(int mapIdx)
        {
            _selectedMapIndex = mapIdx;
            for (int i = 0; i < _tabButtons.Count; i++)
            {
                var (_, bg, idx) = _tabButtons[i];
                if (bg != null)
                    bg.color = idx == mapIdx ? UiTheme.AccentIndigo : UiTheme.BgCard;
            }

            if (_team1ScoreboardRows == null || _team2ScoreboardRows == null || _currentMatch == null) return;
            UiTheme.ClearChildren(_team1ScoreboardRows);
            UiTheme.ClearChildren(_team2ScoreboardRows);

            var rows = AggregatePlayers(mapIdx);
            string mvpId = mapIdx >= 0 && mapIdx < _currentMaps.Count
                ? _currentMaps[mapIdx].GetMvpPlayerId()
                : _currentMatch.MVPId;

            var team1Rows = rows.Where(r => r.TeamId == _currentMatch.Team1Id).OrderByDescending(r => r.Rating).ToList();
            var team2Rows = rows.Where(r => r.TeamId == _currentMatch.Team2Id).OrderByDescending(r => r.Rating).ToList();

            foreach (var r in team1Rows) BuildPlayerStatRow(_team1ScoreboardRows, r, mvpId);
            foreach (var r in team2Rows) BuildPlayerStatRow(_team2ScoreboardRows, r, mvpId);
            UiTheme.ForceRebuildLayout(_team1ScoreboardRows);
            UiTheme.ForceRebuildLayout(_team2ScoreboardRows);
        }

        private void BuildPlayerStatRow(RectTransform parent, PlayerAggRow r, string mvpId)
        {
            var row = UiTheme.CreatePanel("Player_" + r.PlayerId, parent, UiTheme.BgCard,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
            UiTheme.SetRowHeight(row.gameObject, 42f);

            UiTheme.CreateGameImage("Flag", row.transform, r.Country, ImageLoaderType.FLAG,
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(10, -8), new Vector2(34, 8));

            bool isMvp = !string.IsNullOrEmpty(mvpId) && string.Equals(r.PlayerId, mvpId, StringComparison.OrdinalIgnoreCase);
            string nameLabel = isMvp ? $"{r.DisplayName}  <color=#F59E0B>★</color>" : r.DisplayName;
            var nameBtn = UiTheme.CreateButton("NameBtn", row.transform, nameLabel, 14f, Color.clear, UiTheme.TextPrimary,
                () => OpenPlayerPage(r.PlayerId),
                new Vector2(0, 0), new Vector2(0.56f, 1), new Vector2(38, 0), Vector2.zero);
            var nLbl = nameBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (nLbl != null) nLbl.alignment = TextAlignmentOptions.MidlineLeft;

            UiTheme.CreateText("KD", row.transform, $"{r.Kills}-{r.Deaths}", 14f, UiTheme.TextPrimary,
                TextAlignmentOptions.Center, FontStyles.Normal, false,
                new Vector2(0.56f, 0), new Vector2(0.68f, 1), Vector2.zero, Vector2.zero);
            UiTheme.CreateText("ADR", row.transform, r.Adr.ToString("F1"), 14f, UiTheme.TextSecondary,
                TextAlignmentOptions.Center, FontStyles.Normal, false,
                new Vector2(0.68f, 0), new Vector2(0.78f, 1), Vector2.zero, Vector2.zero);
            UiTheme.CreateText("KAST", row.transform, $"{r.KastPct:F1}%", 14f, UiTheme.TextSecondary,
                TextAlignmentOptions.Center, FontStyles.Normal, false,
                new Vector2(0.78f, 0), new Vector2(0.89f, 1), Vector2.zero, Vector2.zero);

            var pill = UiTheme.CreatePanel("RatingPill", row.transform, UiTheme.RatingPillColor(r.Rating),
                new Vector2(0.90f, 0.18f), new Vector2(0.985f, 0.82f), Vector2.zero, Vector2.zero, rounded: true, pill: true);
            UiTheme.CreateText("Val", pill.transform, r.Rating.ToString("F2"), 13.5f, Color.white,
                TextAlignmentOptions.Center, FontStyles.Bold);
        }

        private void BuildPreMatchPreview(DataMatch match, DataTeam t1, DataTeam t2, DataTournament tourney)
        {
            var body = UiTheme.CreateRect("PreMatchBody", _bodyRoot,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(20, 18), new Vector2(-20, -150));

            // Left: Map Pool Win-Rate Comparison
            var mapPanel = UiTheme.CreatePanel("MapPoolCompare", body.transform, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(0.49f, 1), Vector2.zero, new Vector2(-6, 0), rounded: true);
            UiTheme.AddBorderOutline(mapPanel.gameObject, UiTheme.BorderSubtle, 1f);

            UiTheme.CreateText("Title", mapPanel.transform, "双方地图池胜率前瞻", 16f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(18, -42), new Vector2(-18, -10));

            UiTheme.CreateVerticalScroll("MapPoolScroll", mapPanel.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 14), new Vector2(-12, -48), out var mapList, spacing: 8f, pad: 4);

            var pool = GetActiveMapPool();
            var stats1 = SafeGetTeamStats(match.Team1Id);
            var stats2 = SafeGetTeamStats(match.Team2Id);

            foreach (var map in pool)
            {
                GetTeamMapWinRate(stats1, map, out float wr1, out int p1);
                GetTeamMapWinRate(stats2, map, out float wr2, out int p2);

                var row = UiTheme.CreatePanel("MapWR_" + map, mapList, UiTheme.BgInset,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.SetRowHeight(row.gameObject, 64f);
                row.gameObject.AddComponent<RectMask2D>();

                var bgArt = UiTheme.CreateGameImage("Art", row.transform, map.ToString(), ImageLoaderType.MAP,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, preserveAspect: false);
                bgArt.color = new Color(1, 1, 1, 0.35f);
                var overlay = UiTheme.CreateRect("Ov", row.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).AddComponent<Image>();
                overlay.sprite = UiTheme.GetMapGradientOverlaySprite();
                overlay.raycastTarget = false;

                UiTheme.CreateText("T1WR", row.transform, p1 > 0 ? $"{wr1:F0}% ({p1}场)" : "暂无数据", 14.5f,
                    wr1 >= wr2 && p1 > 0 ? UiTheme.WinGreen : UiTheme.TextSecondary,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                    new Vector2(0, 0), new Vector2(0.35f, 1), new Vector2(16, 0), Vector2.zero);

                UiTheme.CreateText("Map", row.transform, UiTheme.FormatMapName(map), 16f, UiTheme.TextPrimary,
                    TextAlignmentOptions.Center, FontStyles.Bold, false,
                    new Vector2(0.35f, 0), new Vector2(0.65f, 1), Vector2.zero, Vector2.zero);

                UiTheme.CreateText("T2WR", row.transform, p2 > 0 ? $"{wr2:F0}% ({p2}场)" : "暂无数据", 14.5f,
                    wr2 > wr1 && p2 > 0 ? UiTheme.WinGreen : UiTheme.TextSecondary,
                    TextAlignmentOptions.MidlineRight, FontStyles.Bold, false,
                    new Vector2(0.65f, 0), new Vector2(1, 1), Vector2.zero, new Vector2(-16, 0));
            }
            UiTheme.ForceRebuildLayout(mapList);

            // Right: Starter Rosters + Pre-Match Stance Controls (if user team plays)
            var rightPanel = UiTheme.CreatePanel("RostersAndStance", body.transform, UiTheme.BgPanel,
                new Vector2(0.51f, 0), new Vector2(1f, 1), new Vector2(6, 0), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(rightPanel.gameObject, UiTheme.BorderSubtle, 1f);

            UiTheme.CreateText("RTitle", rightPanel.transform, "双方首发阵容与战力对比", 16f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(18, -42), new Vector2(-18, -10));

            bool isUserMatch = IsUserMatch(match);
            float rosterBottom = isUserMatch ? 196f : 16f;

            var rLeft = UiTheme.CreateRect("T1Roster", rightPanel.transform,
                new Vector2(0, 0), new Vector2(0.5f, 1), new Vector2(14, rosterBottom), new Vector2(-6, -48));
            BuildStarterColumn(rLeft, t1);

            var rRight = UiTheme.CreateRect("T2Roster", rightPanel.transform,
                new Vector2(0.5f, 0), new Vector2(1f, 1), new Vector2(6, rosterBottom), new Vector2(-14, -48));
            BuildStarterColumn(rRight, t2);

            if (isUserMatch && MatchCenterConfig.EnablePreMatchStance.Value)
                BuildInlineStanceBar(rightPanel.transform, match, t1, t2, tourney);
        }

        private void BuildStarterColumn(GameObject host, DataTeam team)
        {
            UiTheme.CreateVerticalScroll("Scroll", host.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, out var content, spacing: 6f, pad: 4);
            var hdr = UiTheme.CreatePanel("Hdr", content, UiTheme.BgCardAlt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
            UiTheme.SetRowHeight(hdr.gameObject, 36f);
            UiTheme.CreateText("Txt", hdr.transform, $"{team?.Name ?? "TBD"}   (VRS {team?.ERS ?? 0})", 14f, UiTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);

            if (team == null)
            {
                UiTheme.ForceRebuildLayout(content);
                return;
            }
            List<DataPlayer> starters = null;
            try { starters = UiTheme.ToList(team.GetMainSquadPlayers()); } catch { }
            if (starters == null)
            {
                UiTheme.ForceRebuildLayout(content);
                return;
            }

            for (int i = 0; i < starters.Count; i++)
            {
                var p = starters[i];
                if (p == null) continue;
                var row = UiTheme.CreatePanel("P_" + p.Id, content, UiTheme.BgInset, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.SetRowHeight(row.gameObject, 48f);

                UiTheme.CreateGameImage("Flag", row.transform, p.Country, ImageLoaderType.FLAG,
                    new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(10, -7), new Vector2(32, 7));
                var btn = UiTheme.CreateButton("Nick", row.transform, p.Nick ?? p.Name ?? p.Id, 14f, Color.clear, UiTheme.TextPrimary,
                    () => OpenPlayerPage(p.Id),
                    new Vector2(0, 0), new Vector2(0.68f, 1), new Vector2(36, 0), Vector2.zero);
                var lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
                if (lbl != null) { lbl.alignment = TextAlignmentOptions.MidlineLeft; lbl.fontStyle = FontStyles.Bold; }

                UiTheme.CreateText("Stats", row.transform, $"状态 {p.Form} · PR {p._prRating}", 12f, UiTheme.TextSecondary,
                    TextAlignmentOptions.MidlineRight, FontStyles.Normal, false,
                    new Vector2(0.62f, 0), new Vector2(1, 1), Vector2.zero, new Vector2(-12, 0));
            }
            UiTheme.ForceRebuildLayout(content);
        }

        private void BuildInlineStanceBar(Transform parent, DataMatch match, DataTeam t1, DataTeam t2, DataTournament tourney)
        {
            var box = UiTheme.CreatePanel("StanceBox", parent, UiTheme.BgInset,
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(14, 14), new Vector2(-14, 182), rounded: true);
            UiTheme.AddBorderOutline(box.gameObject, UiTheme.AccentIndigo, 1.2f);

            UiTheme.CreateText("Title", box.transform, "赛前舆论表态（本场完赛自动结算 · 无 VRS 变动）", 14.5f, UiTheme.Gold,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -36), new Vector2(-14, -8));

            _stanceStatusTxt = UiTheme.CreateText("Status", box.transform, FormatCurrentStanceHint(match.Id), 13f, UiTheme.TextSecondary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -84), new Vector2(-14, -38));

            string oppName = match.Team1Id == GlobalValues.TeamId ? (t2?.Name ?? "对手") : (t1?.Name ?? "对手");
            string tName = tourney?.Name ?? "正赛";

            UiTheme.CreateButton("BtnTrash", box.transform, "赛前放狠话", 13.5f, UiTheme.AccentCrimson, Color.white,
                () => ApplyStance(match.Id, oppName, tName, PreMatchStanceKind.TrashTalk),
                new Vector2(0, 0), new Vector2(0.33f, 0), new Vector2(14, 14), new Vector2(-6, 56), pill: true);

            UiTheme.CreateButton("BtnHumble", box.transform, "谦虚攒人品", 13.5f, UiTheme.AccentIndigo, Color.white,
                () => ApplyStance(match.Id, oppName, tName, PreMatchStanceKind.Humble),
                new Vector2(0.33f, 0), new Vector2(0.66f, 0), new Vector2(6, 14), new Vector2(-6, 56), pill: true);

            UiTheme.CreateButton("BtnMeme", box.transform, "发整活梗图", 13.5f, UiTheme.WinPill, Color.white,
                () => ApplyStance(match.Id, oppName, tName, PreMatchStanceKind.Meme),
                new Vector2(0.66f, 0), new Vector2(1f, 0), new Vector2(6, 14), new Vector2(-14, 56), pill: true);
        }

        private void ApplyStance(string matchId, string oppName, string tourneyName, PreMatchStanceKind kind)
        {
            ProLifeEngine.DeclarePreMatchStance(matchId, oppName, tourneyName, kind);
            if (_stanceStatusTxt != null)
                _stanceStatusTxt.text = FormatCurrentStanceHint(matchId);
        }

        private static string FormatCurrentStanceHint(string matchId)
        {
            var p = LifeStateStore.Current.PendingStance;
            if (p != null && string.Equals(p.MatchId, matchId, StringComparison.OrdinalIgnoreCase))
            {
                string label = p.Kind switch
                {
                    PreMatchStanceKind.TrashTalk => "【已锁定：赛前放狠话】赢球 PR/士气暴涨，输球触发“回旋镖”名场面！",
                    PreMatchStanceKind.Humble => "【已锁定：谦虚攒人品】赢球稳健涨 PR，输球减轻掉状态。",
                    PreMatchStanceKind.Meme => "【已锁定：整活梗图】无论胜负拉满社区互动，低风险涨 PR。",
                    _ => "尚未表态"
                };
                return label;
            }
            return "选择赛前表态后，将在本场正式比赛结束时自动结算媒体热议与邮件反馈。";
        }

        private List<PlayerAggRow> AggregatePlayers(int singleMapIndex)
        {
            var dict = new Dictionary<string, PlayerAggRow>(StringComparer.OrdinalIgnoreCase);
            int start = singleMapIndex >= 0 ? singleMapIndex : 0;
            int end = singleMapIndex >= 0 ? Math.Min(singleMapIndex + 1, _currentMaps.Count) : _currentMaps.Count;

            for (int m = start; m < end; m++)
            {
                var rec = _currentMaps[m];
                if (rec == null) continue;
                try { rec.BindTeamStats(); } catch { }

                var pStats = rec._playerStats;
                if (pStats == null) continue;

                foreach (var kv in pStats)
                {
                    string pid = kv.Key;
                    var mr = kv.Value;
                    if (string.IsNullOrEmpty(pid) || mr == null) continue;

                    string teamId = null;
                    try { teamId = rec.GetPlayerTeam(pid); } catch { }
                    var player = SafeGetPlayer(pid);
                    if (string.IsNullOrEmpty(teamId) && player != null)
                        teamId = player.TeamId;

                    if (!dict.TryGetValue(pid, out var agg))
                    {
                        string nick = player?.Nick ?? pid;
                        string full = player != null ? $"{player.Name} {player.Surname}".Trim() : "";
                        string display = player != null && (!string.IsNullOrEmpty(player.Name) || !string.IsNullOrEmpty(player.Surname))
                            ? $"{player.Name} '{nick}' {player.Surname}".Trim()
                            : nick;
                        agg = new PlayerAggRow
                        {
                            PlayerId = pid,
                            TeamId = teamId ?? "",
                            Nick = nick,
                            FullName = full,
                            DisplayName = display,
                            Country = player?.Country ?? ""
                        };
                        dict[pid] = agg;
                    }

                    int rds = Math.Max(0, mr.RoundCount);
                    float ir = 1.0f;
                    try { ir = mr.GetImpactRating(); } catch { }

                    agg.Kills += mr.Kills;
                    agg.Deaths += mr.Deaths;
                    agg.Damage += mr.Damage;
                    agg.KastCount += mr.KASTCount;
                    agg.Rounds += rds;
                    agg.WeightedRatingSum += ir * Math.Max(1, rds);
                    agg.RatingSum += ir;
                    agg.MapCount++;
                }
            }

            return dict.Values.ToList();
        }

        internal static List<MapOverallRecord> CollectMapRecords(DataMatch match)
        {
            var raw = new List<MapOverallRecord>();
            if (match == null) return raw;
            try
            {
                var direct = match.MapStats;
                if (direct != null && direct.Count > 0)
                {
                    for (int i = 0; i < direct.Count; i++)
                    {
                        var r = direct.get_Item(i);
                        if (r != null) raw.Add(r);
                    }
                }
            }
            catch { }

            if (raw.Count == 0)
            {
                try
                {
                    var ids = match.MapStatsIds;
                    if (ids != null)
                    {
                        for (int i = 0; i < ids.Count; i++)
                        {
                            var r = MapStatsStorage.Get(ids.get_Item(i));
                            if (r != null) raw.Add(r);
                        }
                    }
                }
                catch { }
            }

            if (raw.Count == 0 || !match.IsMatchOver)
                return raw;

            // A finished series can NEVER have more played maps than Team1Score + Team2Score
            // (e.g. a 2:0 BO3 has exactly 2 played maps; vanilla DataMatch.MapStats can occasionally
            // contain unplayed decider maps or leftover maps from reloaded/re-simmed sessions).
            int playedCount = Math.Max(0, match.Team1Score) + Math.Max(0, match.Team2Score);
            if (playedCount <= 0 || raw.Count <= playedCount)
                return raw;

            try
            {
                var pickedOrder = new List<MapType>();
                var bannedSet = new HashSet<MapType>();
                var vetoSteps = match.Veto?.Steps != null ? UiTheme.ToList(match.Veto.Steps) : null;
                if (vetoSteps != null)
                {
                    for (int i = 0; i < vetoSteps.Count; i++)
                    {
                        var st = vetoSteps[i];
                        if (st == null) continue;
                        if (st.Action == VetoAction.Pick || st.Action == VetoAction.Decider)
                        {
                            if (!pickedOrder.Contains(st.Map))
                                pickedOrder.Add(st.Map);
                        }
                        else if (st.Action == VetoAction.Ban)
                        {
                            bannedSet.Add(st.Map);
                        }
                    }
                }

                // 1. Exclude maps explicitly banned in this match's veto (if enough remain)
                var filtered = new List<MapOverallRecord>(raw.Count);
                if (bannedSet.Count > 0)
                {
                    for (int i = 0; i < raw.Count; i++)
                    {
                        if (!bannedSet.Contains(raw[i].Map))
                            filtered.Add(raw[i]);
                    }
                }
                if (filtered.Count < playedCount)
                    filtered = new List<MapOverallRecord>(raw);

                // 2. Deduplicate by MapType (keep first valid record per map)
                var dedup = new List<MapOverallRecord>(filtered.Count);
                var seenMaps = new HashSet<MapType>();
                for (int i = 0; i < filtered.Count; i++)
                {
                    if (seenMaps.Add(filtered[i].Map))
                        dedup.Add(filtered[i]);
                }
                if (dedup.Count >= playedCount)
                    filtered = dedup;

                // 3. If veto pick/decider order is available, take the first playedCount maps in veto order
                if (pickedOrder.Count > 0 && filtered.Count > playedCount)
                {
                    var ordered = new List<MapOverallRecord>(playedCount);
                    for (int p = 0; p < pickedOrder.Count && ordered.Count < playedCount; p++)
                    {
                        var targetMap = pickedOrder[p];
                        for (int i = 0; i < filtered.Count; i++)
                        {
                            if (filtered[i].Map == targetMap)
                            {
                                ordered.Add(filtered[i]);
                                break;
                            }
                        }
                    }
                    if (ordered.Count == playedCount)
                        return ordered;
                }

                // 4. Final hard cap at playedCount
                if (filtered.Count > playedCount)
                    filtered.RemoveRange(playedCount, filtered.Count - playedCount);
                return filtered;
            }
            catch
            {
                if (raw.Count > playedCount)
                    raw.RemoveRange(playedCount, raw.Count - playedCount);
                return raw;
            }
        }

        private static string BuildHalfScoresText(MapOverallRecord rec, string t1Id, string t2Id, bool teamOneStartsAttack)
        {
            try
            {
                rec.BindTeamStats();
                var ts = rec._teamStats;
                if (ts == null) return "";
                if (!ts.TryGetValue(t1Id, out var s1) || !ts.TryGetValue(t2Id, out var s2)) return "";
                if (s1?._statsBySide == null || s2?._statsBySide == null) return "";

                int t1Ct = GetSideWins(s1, Side.CT);
                int t1T = GetSideWins(s1, Side.T);
                int t2Ct = GetSideWins(s2, Side.CT);
                int t2T = GetSideWins(s2, Side.T);

                if (t1Ct + t1T == 0 && t2Ct + t2T == 0) return "";
                return teamOneStartsAttack
                    ? $"({t1T}:{t2Ct}; {t1Ct}:{t2T})"
                    : $"({t1Ct}:{t2T}; {t1T}:{t2Ct})";
            }
            catch { return ""; }
        }

        private static int GetSideWins(TeamMapStats stats, Side side)
        {
            try
            {
                if (stats?._statsBySide != null && stats._statsBySide.TryGetValue(side, out var wlt) && wlt != null)
                    return wlt.GetStat(ResultType.Win);
            }
            catch { }
            return 0;
        }

        private static string BuildVrsDeltaLine(DataMatch match, DataTeam t1, DataTeam t2, DataTournament tourney)
        {
            if (match.IsMatchOver)
            {
                int delta = Math.Abs(match.ERSChange);
                if (delta <= 0) return "无 VRS 积分变动";
                string winnerName = match.Team1Score >= match.Team2Score
                    ? (t1?.Nick ?? t1?.Name ?? "胜者")
                    : (t2?.Nick ?? t2?.Name ?? "胜者");
                return $"{winnerName}  +{delta} VRS 积分";
            }

            try
            {
                if (t1 != null && t2 != null)
                {
                    int w1 = EstimatePreMatchVrsGain(t1.ERS, t2.ERS, tourney?.Tier ?? TournamentType.T2, match.SeriesType);
                    int w2 = EstimatePreMatchVrsGain(t2.ERS, t1.ERS, tourney?.Tier ?? TournamentType.T2, match.SeriesType);
                    return $"VRS 预估：{t1.Nick ?? t1.Name} 胜 +{w1}  ·  {t2.Nick ?? t2.Name} 胜 +{w2}";
                }
            }
            catch { }
            return "VRS 积分赛";
        }

        private static int EstimatePreMatchVrsGain(int winnerErs, int loserErs, TournamentType tier, SeriesType series)
        {
            double baseK = tier switch
            {
                TournamentType.Major => 36.0,
                TournamentType.T1 => 26.0,
                TournamentType.T2 => 18.0,
                TournamentType.T3 => 12.0,
                _ => 8.0
            };
            double seriesMult = series == SeriesType.Bo5 ? 1.20 : (series == SeriesType.Bo3 ? 1.0 : 0.80);
            double expected = 1.0 / (1.0 + Math.Pow(10.0, (loserErs - winnerErs) / 350.0));
            return Math.Max(2, (int)Math.Round(baseK * seriesMult * (1.0 - expected)));
        }

        private static string FormatMatchDate(Il2CppSystem.DateTime d)
        {
            if (d.Year < 2000) return "";
            return $"{d.Year}年{d.Month}月{d.Day}日";
        }

        private static List<MapType> GetActiveMapPool()
        {
            var res = new List<MapType>();
            try
            {
                var pool = GlobalValues.MapPool;
                if (pool != null && pool.Length > 0)
                {
                    for (int i = 0; i < pool.Length; i++)
                        res.Add(pool[i]);
                    return res;
                }
            }
            catch { }
            res.AddRange(new[] { MapType.Dust, MapType.Mirage, MapType.Inferno, MapType.Nuke, MapType.Ancient, MapType.Anubis, MapType.Train });
            return res;
        }

        private static void GetTeamMapWinRate(EntityStats stats, MapType map, out float winRate, out int played)
        {
            winRate = 0f;
            played = 0;
            try
            {
                var dict = stats?.OverAll?._mapStatistics;
                if (dict != null && dict.TryGetValue(map, out var mos) && mos != null)
                {
                    played = mos.Played;
                    if (mos.OverallStats != null)
                    {
                        float wr = mos.OverallStats.WinRate;
                        winRate = wr <= 1.001f ? wr * 100f : wr;
                    }
                }
            }
            catch { }
        }

        private static bool IsUserMatch(DataMatch match)
        {
            string myId = null;
            try { myId = GlobalValues.TeamId; } catch { }
            if (string.IsNullOrEmpty(myId)) return false;
            return string.Equals(match.Team1Id, myId, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(match.Team2Id, myId, StringComparison.OrdinalIgnoreCase);
        }

        private static DataTeam SafeGetTeam(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            try { return DataTeams.Get(id); } catch { return null; }
        }

        private static DataPlayer SafeGetPlayer(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            try { return DataPlayers.Get(id); } catch { return null; }
        }

        private static DataTournament SafeGetTournament(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            try { return DataTournaments.Get(id); } catch { return null; }
        }

        private static EntityStats SafeGetTeamStats(string teamId)
        {
            if (string.IsNullOrEmpty(teamId)) return null;
            try { return TeamStatsDatabase.Get(teamId); } catch { return null; }
        }

        private static void EnsureVanillaWindowVisibleFallback()
        {
            try
            {
                var mw = MainWindows.Instance;
                var cur = mw != null ? mw._currentWindow : null;
                if (cur == null || !cur.gameObject.activeSelf || !cur.IsShown)
                    NativeShellIntegration.RestorePreviousVanillaWindow();
            }
            catch { }
        }

        private void OpenPlayerPage(string playerId)
        {
            if (string.IsNullOrEmpty(playerId) || SafeGetPlayer(playerId) == null) return;
            NativeShellIntegration.HideCustomPagesOnly();
            try
            {
                if (MainWindows.Instance != null)
                    MainWindows.Instance.ClickPlayer(playerId);
            }
            catch { }
            EnsureVanillaWindowVisibleFallback();
        }

        private void OpenTeamPage(string teamId)
        {
            if (string.IsNullOrEmpty(teamId) || SafeGetTeam(teamId) == null) return;
            string link = null;
            try { link = LinkFormatter.GetTeamLinkId(teamId); } catch { }
            if (string.IsNullOrEmpty(link)) return;
            NativeShellIntegration.HideCustomPagesOnly();
            try { LinkHelper.HandleLink(link); }
            catch { }
            EnsureVanillaWindowVisibleFallback();
        }

        private void OpenTournamentPage(string tourneyId)
        {
            if (string.IsNullOrEmpty(tourneyId) || SafeGetTournament(tourneyId) == null) return;
            string link = null;
            try { link = LinkFormatter.GetTournamentLinkId(tourneyId); } catch { }
            if (string.IsNullOrEmpty(link)) return;
            NativeShellIntegration.HideCustomPagesOnly();
            try { LinkHelper.HandleLink(link); }
            catch { }
            EnsureVanillaWindowVisibleFallback();
        }
    }
}
