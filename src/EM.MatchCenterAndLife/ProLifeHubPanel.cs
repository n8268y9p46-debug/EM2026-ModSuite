using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// Native full-content 5-tab CSTV & Pro-Life Hub docked inside the game's main viewport:
    /// Tab 0: CSTV Today's Matches
    /// Tab 1: Live Ladder Stream (with 6-lane animated scrolling danmaku) + Case Opening
    /// Tab 2: Charity Showmatch / Celebrity Showmatch / 1v1 Aim Duel
    /// Tab 3: Pre-Match Stance + Club Documentary / Voice Comms + Activity Log
    /// Tab 4: Dense Schedule, Voluntary Withdrawal, VRS Replacement Offers & Closed Qualifiers
    /// </summary>
    internal sealed class ProLifeHubPanel
    {
        private sealed class ActiveDanmaku
        {
            public RectTransform Rt;
            public float Speed;
            public float Width;
        }

        private readonly HltvMatchDetailPanel _matchDetail;
        private GameObject _rootGo;
        private RectTransform _contentHost;
        private readonly Image[] _tabBgs = new Image[5];
        private int _activeTab;

        // CSTV filters
        private int _cstvTierFilter = -1; // -1=All, 0=Major, 1=T1, 2=T2, 3=T3, 4=T4
        private int _cstvStatusFilter;    // 0=All, 1=Upcoming, 2=Finished

        // Stream room state
        private readonly HashSet<string> _selectedStreamPlayerIds = new(StringComparer.OrdinalIgnoreCase);
        private StreamPlatform _selectedPlatform = StreamPlatform.FaceitFpl;
        private int _selectedHours = 2;
        private StreamSessionResult _activeStream;
        private CaseOpenResult _lastCaseResult;
        private ActivityOutcome _lastActivityOutcome;
        private ActivityOutcome _lastMediaOutcome;
        private string _selectedDuelPlayerId = "";
        private string _scheduleActionNotice = "";

        // Live danmaku & stream animation state
        private RectTransform _danmakuStage;
        private TextMeshProUGUI _streamHeaderTxt;
        private TextMeshProUGUI _streamScoreTxt;
        private TextMeshProUGUI _streamSummaryTxt;
        private readonly List<ActiveDanmaku> _activeBullets = new();
        private readonly Queue<(string text, Color color)> _pendingBullets = new();
        private float _bulletSpawnTimer;
        private float _streamElapsed;
        private bool _streamAnimating;
        private int _nextLane;

        public bool IsOpen => _rootGo != null && _rootGo.activeSelf;

        public ProLifeHubPanel(HltvMatchDetailPanel matchDetail)
        {
            _matchDetail = matchDetail;
        }

        public void Show(int tabIndex = 0)
        {
            NativeShellIntegration.OpenCstvHub(tabIndex);
        }

        internal void ShowDocked(int tabIndex)
        {
            EnsureShell();
            if (_rootGo == null) return;

            _activeTab = Math.Clamp(tabIndex, 0, 4);
            _rootGo.SetActive(true);
            SelectTab(_activeTab);
        }

        public void Hide()
        {
            NativeShellIntegration.CloseCurrentCustomScreen();
        }

        internal void HideInternal()
        {
            ClearDanmaku();
            _streamAnimating = false;
            if (_rootGo != null)
                _rootGo.SetActive(false);
        }

        public void Tick(float dt)
        {
            if (!IsOpen || _activeTab != 1 || _danmakuStage == null) return;

            if (_streamAnimating && _activeStream != null)
            {
                _streamElapsed += dt;
                float progress = Mathf.Clamp01(_streamElapsed / 7.5f);
                int curOur = Mathf.RoundToInt(_activeStream.OurScore * progress);
                int curEn = Mathf.RoundToInt(_activeStream.EnemyScore * progress);
                int curView = Mathf.RoundToInt(_activeStream.PeakViewers * (0.45f + 0.55f * Mathf.Sin(progress * Mathf.PI * 0.75f)));
                int curGift = Mathf.RoundToInt(_activeStream.TotalGiftIncome * progress);

                if (_streamHeaderTxt != null)
                    _streamHeaderTxt.text = $"<color=#EF4444>● LIVE</color>   【{_activeStream.PlatformName}】 {string.Join(" / ", _activeStream.PlayerNicks)}  ·  {_activeStream.MapName}  |  观众 {curView:N0}  ·  礼物 ${curGift:N0}";
                if (_streamScoreTxt != null)
                    _streamScoreTxt.text = $"{_activeStream.MapName}   <b>{curOur} : {curEn}</b>   （{_activeStream.DurationHours}h · 零 VRS）";

                if (progress >= 1f)
                {
                    _streamAnimating = false;
                    FinishStreamReadout();
                }
            }

            if (MatchCenterConfig.EnableDanmaku.Value && _pendingBullets.Count > 0)
            {
                _bulletSpawnTimer -= dt;
                if (_bulletSpawnTimer <= 0f)
                {
                    _bulletSpawnTimer = 0.28f;
                    var (text, color) = _pendingBullets.Dequeue();
                    SpawnDanmakuBullet(text, color);
                }
            }

            for (int i = _activeBullets.Count - 1; i >= 0; i--)
            {
                var b = _activeBullets[i];
                if (b.Rt == null) { _activeBullets.RemoveAt(i); continue; }
                var pos = b.Rt.anchoredPosition;
                pos.x -= b.Speed * dt;
                b.Rt.anchoredPosition = pos;
                if (pos.x < -b.Width - 60f)
                {
                    UnityEngine.Object.Destroy(b.Rt.gameObject);
                    _activeBullets.RemoveAt(i);
                }
            }
        }

        private void EnsureShell()
        {
            var host = NativeShellIntegration.ViewportHost;
            if (host == null) return;

            if (_rootGo != null && _rootGo.transform.parent == host)
                return;

            if (_rootGo != null)
                UnityEngine.Object.Destroy(_rootGo);

            var main = UiTheme.CreatePanel("HullProLifeHubRoot", host, UiTheme.BgCanvas,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(main.gameObject, UiTheme.BorderSubtle, 1.2f);
            main.raycastTarget = true;
            _rootGo = main.gameObject;

            // Top tab navigation strip (58px tall, responsive proportional tab slots)
            var top = UiTheme.CreatePanel("TopBar", main.transform, UiTheme.BgPanel,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -68), new Vector2(-14, -10), rounded: true);
            UiTheme.AddBorderOutline(top.gameObject, UiTheme.BorderSubtle, 1f);

            var tabArea = UiTheme.CreateRect("TabArea", top.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 8), new Vector2(-118, -8));

            string[] tabLabels =
            {
                "CSTV 今日赛程",
                "直播打天梯 & 开箱",
                "娱乐 / 慈善 / 1v1",
                "赛前表态 & 纪录片",
                "赛程调度 & 递补"
            };
            float slotW = 1f / tabLabels.Length;
            for (int i = 0; i < tabLabels.Length; i++)
            {
                int idx = i;
                var tb = UiTheme.CreateButton($"Tab_{i}", tabArea.transform, tabLabels[i], 13.5f, UiTheme.BgCard, UiTheme.TextPrimary,
                    () => SelectTab(idx),
                    new Vector2(i * slotW, 0), new Vector2((i + 1) * slotW, 1),
                    new Vector2(i == 0 ? 0f : 5f, 0f), new Vector2(i == tabLabels.Length - 1 ? 0f : -5f, 0f), pill: true);
                _tabBgs[i] = tb.GetComponent<Image>();
            }

            UiTheme.CreateButton("CloseBtn", top.transform, "返回", 13f, UiTheme.BgCard, UiTheme.TextSecondary,
                Hide,
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-104, -17), new Vector2(-12, 17), pill: true);

            var content = UiTheme.CreateRect("ContentHost", main.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 14), new Vector2(-14, -78));
            _contentHost = content.GetComponent<RectTransform>();

            _rootGo.SetActive(false);
        }

        private void SelectTab(int tab)
        {
            _activeTab = Math.Clamp(tab, 0, 4);
            for (int i = 0; i < _tabBgs.Length; i++)
                if (_tabBgs[i] != null)
                    _tabBgs[i].color = i == _activeTab ? UiTheme.AccentIndigo : UiTheme.BgCard;

            ClearDanmaku();
            _danmakuStage = null;
            _streamHeaderTxt = null;
            _streamScoreTxt = null;
            _streamSummaryTxt = null;
            _streamAnimating = false;

            UiTheme.ClearChildren(_contentHost);

            switch (_activeTab)
            {
                case 0: BuildCstvTab(); break;
                case 1: BuildStreamAndCaseTab(); break;
                case 2: BuildEntertainmentTab(); break;
                case 3: BuildMediaAndStanceTab(); break;
                case 4: BuildScheduleAndWithdrawalTab(); break;
            }
        }

        // =====================================================================
        // TAB 0: CSTV TODAY'S MATCHES
        // =====================================================================
        private void BuildCstvTab()
        {
            var bar = UiTheme.CreatePanel("FilterBar", _contentHost, UiTheme.BgPanel,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -54), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(bar.gameObject, UiTheme.BorderSubtle, 1f);

            var today = LifeStateStore.GetGameDate();
            UiTheme.CreateText("DateLbl", bar.transform, $"今日全球转播  ·  {today:yyyy年M月d日}", 15f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 0), new Vector2(0, 1), new Vector2(16, 0), new Vector2(276, 0));

            string[] tierNames = { "全部", "Major", "T1", "T2", "T3", "T4" };
            int[] tierVals = { -1, 0, 1, 2, 3, 4 };
            float x = 284f;
            for (int i = 0; i < tierNames.Length; i++)
            {
                int val = tierVals[i];
                Color col = _cstvTierFilter == val ? UiTheme.AccentIndigo : UiTheme.BgCard;
                UiTheme.CreateButton("Tier_" + i, bar.transform, tierNames[i], 13f, col, UiTheme.TextPrimary,
                    () => { _cstvTierFilter = val; SelectTab(0); },
                    new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(x, -16), new Vector2(x + 70f, 16), pill: true);
                x += 78f;
            }

            string[] statusNames = { "全部状态", "未开赛", "已完赛" };
            float sx = -316f;
            for (int i = 0; i < statusNames.Length; i++)
            {
                int sval = i;
                Color col = _cstvStatusFilter == sval ? UiTheme.AccentCrimson : UiTheme.BgCard;
                UiTheme.CreateButton("St_" + i, bar.transform, statusNames[i], 12.5f, col, UiTheme.TextPrimary,
                    () => { _cstvStatusFilter = sval; SelectTab(0); },
                    new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(sx, -16), new Vector2(sx + 94f, 16), pill: true);
                sx += 102f;
            }

            var listPanel = UiTheme.CreatePanel("CstvListPanel", _contentHost, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(1, 1), Vector2.zero, new Vector2(0, -64), rounded: true);
            UiTheme.AddBorderOutline(listPanel.gameObject, UiTheme.BorderSubtle, 1f);

            UiTheme.CreateVerticalScroll("CstvScroll", listPanel.transform,
                Vector2.zero, Vector2.one, new Vector2(10, 10), new Vector2(-10, -10), out var content, spacing: 8f, pad: 4);

            var allMatches = ProLifeEngine.GetTodayAndActiveMatches();
            var filtered = new List<DataMatch>();
            foreach (var m in allMatches)
            {
                if (_cstvStatusFilter == 1 && m.IsMatchOver) continue;
                if (_cstvStatusFilter == 2 && !m.IsMatchOver) continue;
                if (_cstvTierFilter >= 0)
                {
                    DataTournament t = null;
                    try { t = DataTournaments.Get(m.TournamentId); } catch { }
                    if (t == null) continue;
                    int mapped = t.Tier switch
                    {
                        TournamentType.Major => 0,
                        TournamentType.T1 => 1,
                        TournamentType.T2 => 2,
                        TournamentType.T3 => 3,
                        _ => 4
                    };
                    if (mapped != _cstvTierFilter) continue;
                }
                filtered.Add(m);
            }

            if (filtered.Count == 0)
            {
                var empty = UiTheme.CreateRect("Empty", content, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                UiTheme.SetRowHeight(empty, 140f);
                UiTheme.CreateText("Txt", empty.transform, "今日筛选条件下暂无比赛安排（点击右上角“继续”推进赛程即可刷新 CSTV 转播列表）。", 15f, UiTheme.TextMuted, TextAlignmentOptions.Center);
                UiTheme.ForceRebuildLayout(content);
                return;
            }

            foreach (var m in filtered)
                BuildCstvMatchRow(content, m);
            UiTheme.ForceRebuildLayout(content);
        }

        private void BuildCstvMatchRow(RectTransform parent, DataMatch match)
        {
            var row = UiTheme.CreatePanel("Match_" + match.Id, parent, UiTheme.BgCard,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
            UiTheme.SetRowHeight(row.gameObject, 64f);
            UiTheme.AddBorderOutline(row.gameObject, UiTheme.BorderSubtle, 1f);

            DataTeam t1 = null, t2 = null;
            DataTournament tour = null;
            try { t1 = DataTeams.Get(match.Team1Id); } catch { }
            try { t2 = DataTeams.Get(match.Team2Id); } catch { }
            try { tour = DataTournaments.Get(match.TournamentId); } catch { }

            var tier = tour?.Tier ?? TournamentType.T3;
            var tierPill = UiTheme.CreatePanel("TierPill", row.transform, UiTheme.TierBadgeColor(tier),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(12, -13), new Vector2(74, 13), rounded: true, pill: true);
            UiTheme.CreateText("T", tierPill.transform, UiTheme.FormatTierName(tier), 11.5f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);

            UiTheme.CreateText("TourName", row.transform, $"{tour?.Name ?? "锦标赛"}\n<color=#8E8CB5>{UiTheme.FormatMatchStage(match.Type)} · {match.SeriesType}</color>",
                13f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 0), new Vector2(0.28f, 1), new Vector2(84, 0), Vector2.zero);

            // Team 1
            UiTheme.CreateText("T1", row.transform, t1?.Name ?? "TBD", 15f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineRight, FontStyles.Bold, false,
                new Vector2(0.29f, 0), new Vector2(0.49f, 1), Vector2.zero, new Vector2(-46, 0));
            UiTheme.CreateGameImage("T1Logo", row.transform, match.Team1Id, ImageLoaderType.TEAM,
                new Vector2(0.49f, 0.5f), new Vector2(0.49f, 0.5f), new Vector2(-38, -17), new Vector2(-4, 17));

            // Center Score / VS
            string midText = match.IsMatchOver ? $"{match.Team1Score}  :  {match.Team2Score}" : "VS";
            Color midColor = match.IsMatchOver ? UiTheme.WinGreen : UiTheme.AccentCyan;
            UiTheme.CreateText("Score", row.transform, midText, 18f, midColor,
                TextAlignmentOptions.Center, FontStyles.Bold, false,
                new Vector2(0.49f, 0), new Vector2(0.57f, 1), Vector2.zero, Vector2.zero);

            // Team 2
            UiTheme.CreateGameImage("T2Logo", row.transform, match.Team2Id, ImageLoaderType.TEAM,
                new Vector2(0.57f, 0.5f), new Vector2(0.57f, 0.5f), new Vector2(4, -17), new Vector2(38, 17));
            UiTheme.CreateText("T2", row.transform, t2?.Name ?? "TBD", 15f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0.57f, 0), new Vector2(0.79f, 1), new Vector2(46, 0), Vector2.zero);

            // Buttons: HLTV Detail + Watch
            UiTheme.CreateButton("DetailBtn", row.transform, match.IsMatchOver ? "HLTV 详情" : "赛前前瞻", 13f, UiTheme.AccentIndigo, Color.white,
                () => _matchDetail.Show(match, fromCstvTab: 0),
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-204, -17), new Vector2(-104, 17), pill: true);

            bool canWatch = false;
            try { canWatch = MatchWatch.CanWatch(match); } catch { }
            var watchBtn = UiTheme.CreateButton("WatchBtn", row.transform, match.IsMatchOver ? "录像" : "观赛", 13f,
                canWatch ? UiTheme.AccentCrimson : UiTheme.BgInset,
                canWatch ? Color.white : UiTheme.TextMuted,
                () =>
                {
                    if (!canWatch) return;
                    NativeShellIntegration.HideCustomPagesOnly();
                    try { MatchWatch.Start(match); } catch { }
                },
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-96, -17), new Vector2(-14, 17), pill: true);
            watchBtn.interactable = canWatch;
        }

        // =====================================================================
        // TAB 1: LIVE LADDER STREAM (WITH DANMAKU) + CASE OPENING
        // =====================================================================
        private void BuildStreamAndCaseTab()
        {
            var players = ProLifeEngine.GetUserPlayers();
            if (_selectedStreamPlayerIds.Count == 0 && players.Count > 0)
                _selectedStreamPlayerIds.Add(players[0].Id);

            var left = UiTheme.CreatePanel("StreamSetup", _contentHost, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(0.38f, 1), Vector2.zero, new Vector2(-8, 0), rounded: true);
            UiTheme.AddBorderOutline(left.gameObject, UiTheme.BorderSubtle, 1f);

            UiTheme.CreateText("Title", left.transform, "直播打天梯配置（零 VRS · 涨 PR 与礼物 · 熬夜掉状态）", 14.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -40), new Vector2(-16, -8));

            UiTheme.CreateVerticalScroll("PlayerPickScroll", left.transform,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(12, -312), new Vector2(-12, -46), out var pList, spacing: 6f, pad: 4);

            foreach (var p in players)
            {
                bool picked = _selectedStreamPlayerIds.Contains(p.Id);
                bool streamedToday = ProLifeEngine.HasStreamedToday(p.Id);
                var rec = LifeStateStore.GetOrCreatePlayer(p.Id);
                string fatigueWarn = rec.ConsecutiveDays >= 2 ? $"  <color=#EF4444>连播{rec.ConsecutiveDays}天</color>" : "";
                string doneTag = streamedToday ? " <color=#9896B8>[今日已播]</color>" : "";

                var row = UiTheme.CreatePanel("Pick_" + p.Id, pList, picked ? UiTheme.AccentIndigo : UiTheme.BgInset,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.SetRowHeight(row.gameObject, 42f);

                var btn = row.gameObject.AddComponent<Button>();
                btn.targetGraphic = row;
                string pid = p.Id;
                btn.onClick.AddListener((UnityEngine.Events.UnityAction)(() =>
                {
                    if (_selectedStreamPlayerIds.Contains(pid))
                    {
                        if (_selectedStreamPlayerIds.Count > 1) _selectedStreamPlayerIds.Remove(pid);
                    }
                    else
                    {
                        _selectedStreamPlayerIds.Add(pid);
                    }
                    SelectTab(1);
                }));

                UiTheme.CreateText("Lbl", row.transform,
                    $"{(picked ? "✓ " : "○ ")}<b>{p.Nick}</b>   PR {p._prRating} · Form {p.Form}{fatigueWarn}{doneTag}",
                    13f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 0), new Vector2(-10, 0));
            }
            UiTheme.ForceRebuildLayout(pList);

            UiTheme.CreateButton("FiveStackBtn", left.transform, "全队五排整活车队", 12.5f, UiTheme.BgCard, UiTheme.AccentCyan,
                () =>
                {
                    _selectedStreamPlayerIds.Clear();
                    foreach (var p in players.Take(5)) _selectedStreamPlayerIds.Add(p.Id);
                    SelectTab(1);
                },
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -352), new Vector2(-14, -320), pill: true);

            UiTheme.CreateText("PlatLbl", left.transform, "选择天梯平台", 13f, UiTheme.TextSecondary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -382), new Vector2(-16, -358));

            BuildPlatformBtn(left.transform, "FACEIT FPL", StreamPlatform.FaceitFpl, 0);
            BuildPlatformBtn(left.transform, "完美平台", StreamPlatform.PerfectWorld, 1);
            BuildPlatformBtn(left.transform, "5EPL", StreamPlatform.FiveEpl, 2);

            UiTheme.CreateText("DurLbl", left.transform, "直播时长（通宵 6h 显著增加掉状态风险）", 13f, UiTheme.TextSecondary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -454), new Vector2(-16, -430));

            BuildDurationBtn(left.transform, "轻量 2h", 2, 0);
            BuildDurationBtn(left.transform, "冲榜 4h", 4, 1);
            BuildDurationBtn(left.transform, "通宵 6h", 6, 2);

            var chosenPlayers = players.Where(p => _selectedStreamPlayerIds.Contains(p.Id)).ToList();
            bool anyStreamed = chosenPlayers.Any(p => ProLifeEngine.HasStreamedToday(p.Id));
            var startBtn = UiTheme.CreateButton("StartStreamBtn", left.transform,
                anyStreamed ? "所选队员今日已开播（推进一天后可再播）" : $"开启直播打天梯 ({chosenPlayers.Count}人 · {_selectedHours}h)",
                14.5f, anyStreamed ? UiTheme.BgInset : UiTheme.AccentCrimson,
                anyStreamed ? UiTheme.TextMuted : Color.white,
                () =>
                {
                    if (anyStreamed || chosenPlayers.Count == 0) return;
                    _activeStream = ProLifeEngine.RunLadderStream(chosenPlayers, _selectedPlatform, _selectedHours);
                    SelectTab(1);
                    StartStreamPlayback(_activeStream);
                },
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -548), new Vector2(-14, -502), pill: true);
            startBtn.interactable = !anyStreamed && chosenPlayers.Count > 0;

            var caseBox = UiTheme.CreatePanel("CaseBox", left.transform, UiTheme.BgInset,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 14), new Vector2(-14, -562), rounded: true);
            UiTheme.AddBorderOutline(caseBox.gameObject, UiTheme.Gold, 1f);

            UiTheme.CreateText("CTitle", caseBox.transform, "直播间开箱整活（纯娱乐 · 出金翻倍礼物 / 连黑红温）", 13.5f, UiTheme.Gold,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(12, -34), new Vector2(-12, -6));

            string hostNick = chosenPlayers.Count > 0 ? chosenPlayers[0].Nick : "选手";
            UiTheme.CreateButton("Case10", caseBox.transform, "10连开箱 (-$500)", 13f, UiTheme.AccentIndigo, Color.white,
                () =>
                {
                    _lastCaseResult = ProLifeEngine.RunCaseOpening(chosenPlayers.FirstOrDefault(), 10);
                    SelectTab(1);
                    EnqueueCaseDanmaku(_lastCaseResult);
                },
                new Vector2(0, 1), new Vector2(0.5f, 1), new Vector2(12, -80), new Vector2(-6, -40), pill: true);

            UiTheme.CreateButton("Case50", caseBox.transform, "50连爆肝 (-$2,000)", 13f, UiTheme.Gold, new Color(0.10f, 0.08f, 0.16f, 1f),
                () =>
                {
                    _lastCaseResult = ProLifeEngine.RunCaseOpening(chosenPlayers.FirstOrDefault(), 50);
                    SelectTab(1);
                    EnqueueCaseDanmaku(_lastCaseResult);
                },
                new Vector2(0.5f, 1), new Vector2(1f, 1), new Vector2(6, -80), new Vector2(-12, -40), pill: true);

            string caseText = _lastCaseResult != null
                ? $"【上次开箱：{hostNick}】{_lastCaseResult.Headline}\n出货统计：金 {_lastCaseResult.Golds} · 红 {_lastCaseResult.Reds} · 粉 {_lastCaseResult.Pinks} · 紫 {_lastCaseResult.Purples} · 蓝 {_lastCaseResult.Blues}  |  打赏 +${_lastCaseResult.BonusGiftIncome:N0}"
                : $"由当前首位选中选手（{hostNick}）现场直播开箱，弹幕实时互动！";
            UiTheme.CreateText("CaseRes", caseBox.transform, caseText, 12.5f, UiTheme.TextSecondary,
                TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 10), new Vector2(-12, -88));

            var right = UiTheme.CreatePanel("BroadcastMonitor", _contentHost, UiTheme.BgPanel,
                new Vector2(0.38f, 0), new Vector2(1f, 1), new Vector2(8, 0), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(right.gameObject, UiTheme.BorderSubtle, 1f);

            var topStrip = UiTheme.CreatePanel("LiveStrip", right.transform, UiTheme.BgInset,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -52), new Vector2(-14, -12), rounded: true);
            _streamHeaderTxt = UiTheme.CreateText("LiveHdr", topStrip.transform,
                _activeStream != null
                    ? $"<color=#22C55E>● 回放结算</color>   【{_activeStream.PlatformName}】 {string.Join(" / ", _activeStream.PlayerNicks)}  ·  {_activeStream.MapName}  |  峰值观众 {_activeStream.PeakViewers:N0}"
                    : "<color=#9896B8>● 直播间待机中</color>   选择左侧选手并点击“开启直播打天梯”即可开播并观看实时弹幕",
                14f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 0), new Vector2(-110, 0));

            UiTheme.CreateButton("SkipAnimBtn", topStrip.transform, "直接结算", 12f, UiTheme.BgCard, UiTheme.TextSecondary,
                () =>
                {
                    if (_streamAnimating)
                    {
                        _streamAnimating = false;
                        FinishStreamReadout();
                    }
                },
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-98, -14), new Vector2(-10, 14), pill: true);

            var stage = UiTheme.CreatePanel("DanmakuStage", right.transform, new Color(0.068f, 0.064f, 0.145f, 1f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -420), new Vector2(-14, -62), rounded: true);
            stage.gameObject.AddComponent<RectMask2D>();
            UiTheme.AddBorderOutline(stage.gameObject, UiTheme.BorderSubtle, 1f);
            _danmakuStage = stage.rectTransform;

            _streamScoreTxt = UiTheme.CreateText("LiveScore", stage.transform,
                _activeStream != null
                    ? $"{_activeStream.MapName}   <b>{_activeStream.OurScore} : {_activeStream.EnemyScore}</b>   （{_activeStream.DurationHours}h · 零 VRS）"
                    : "CS2 天梯直播间 · 实时弹幕互动区",
                22f, new Color(0.95f, 0.96f, 1f, 0.25f), TextAlignmentOptions.Center, FontStyles.Bold);

            var summaryBox = UiTheme.CreatePanel("StreamSummary", right.transform, UiTheme.BgInset,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 14), new Vector2(-14, -432), rounded: true);
            UiTheme.AddBorderOutline(summaryBox.gameObject, UiTheme.BorderSubtle, 1f);

            UiTheme.CreateText("SumTitle", summaryBox.transform, "本场直播播报与结算面板", 14.5f, UiTheme.AccentCyan,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -38), new Vector2(-16, -8));

            _streamSummaryTxt = UiTheme.CreateText("SumBody", summaryBox.transform,
                _activeStream != null ? string.Join("\n", _activeStream.TickerLines) : BuildIdleStreamTips(),
                14f, UiTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(16, 14), new Vector2(-16, -44));
        }

        private void BuildPlatformBtn(Transform parent, string label, StreamPlatform plat, int col)
        {
            float w = 1f / 3f;
            Color bg = _selectedPlatform == plat ? UiTheme.AccentIndigo : UiTheme.BgCard;
            UiTheme.CreateButton("Plat_" + col, parent, label, 12.5f, bg, UiTheme.TextPrimary,
                () => { _selectedPlatform = plat; SelectTab(1); },
                new Vector2(col * w, 1), new Vector2((col + 1) * w, 1),
                new Vector2(col == 0 ? 14 : 4, -422), new Vector2(col == 2 ? -14 : -4, -386), pill: true);
        }

        private void BuildDurationBtn(Transform parent, string label, int hrs, int col)
        {
            float w = 1f / 3f;
            Color bg = _selectedHours == hrs ? (hrs >= 6 ? UiTheme.AccentCrimson : UiTheme.AccentIndigo) : UiTheme.BgCard;
            UiTheme.CreateButton("Dur_" + col, parent, label, 12.5f, bg, UiTheme.TextPrimary,
                () => { _selectedHours = hrs; SelectTab(1); },
                new Vector2(col * w, 1), new Vector2((col + 1) * w, 1),
                new Vector2(col == 0 ? 14 : 4, -494), new Vector2(col == 2 ? -14 : -4, -458), pill: true);
        }

        private void StartStreamPlayback(StreamSessionResult res)
        {
            if (res == null) return;
            ClearDanmaku();
            _streamElapsed = 0f;
            _streamAnimating = true;
            _bulletSpawnTimer = 0.05f;
            foreach (var b in res.DanmakuScript)
                _pendingBullets.Enqueue(b);
            if (_streamSummaryTxt != null)
                _streamSummaryTxt.text = $"[正在直播] {string.Join(" / ", res.PlayerNicks)} 正在 {res.PlatformName} 激战 {res.MapName}...\n弹幕正在涌入直播间，稍后自动结算 PR、粉丝打赏与熬夜状态影响！";
        }

        private void EnqueueCaseDanmaku(CaseOpenResult res)
        {
            if (res == null) return;
            _bulletSpawnTimer = 0.05f;
            for (int r = 0; r < 2; r++)
                foreach (var b in res.BurstDanmaku)
                    _pendingBullets.Enqueue(b);
        }

        private void FinishStreamReadout()
        {
            if (_activeStream == null) return;
            if (_streamHeaderTxt != null)
                _streamHeaderTxt.text = $"<color=#22C55E>● 已下播结算</color>   【{_activeStream.PlatformName}】 {string.Join(" / ", _activeStream.PlayerNicks)}  ·  {_activeStream.MapName}  |  峰值观众 {_activeStream.PeakViewers:N0}  ·  礼物 +${_activeStream.TotalGiftIncome:N0}";
            if (_streamScoreTxt != null)
                _streamScoreTxt.text = $"{_activeStream.MapName}   <b>{_activeStream.OurScore} : {_activeStream.EnemyScore}</b>   （{(_activeStream.Won ? "胜利" : "落败")} · 零 VRS）";
            if (_streamSummaryTxt != null)
                _streamSummaryTxt.text = string.Join("\n", _activeStream.TickerLines);
        }

        private void SpawnDanmakuBullet(string text, Color color)
        {
            if (_danmakuStage == null) return;
            float stageW = Math.Max(780f, _danmakuStage.rect.width);
            float stageH = Math.Max(300f, _danmakuStage.rect.height);
            int lane = _nextLane++ % 6;
            float y = -28f - lane * ((stageH - 48f) / 6f);

            var go = new GameObject("Bullet");
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(_danmakuStage, false);
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 0.5f);
            float estWidth = Math.Clamp(text.Length * 18f + 40f, 180f, 680f);
            rt.sizeDelta = new Vector2(estWidth, 34f);
            rt.anchoredPosition = new Vector2(stageW + 20f, y);

            var tmp = go.AddComponent<TextMeshProUGUI>();
            var font = UiTheme.GetFont();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = 16.5f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.enableWordWrapping = false;
            tmp.raycastTarget = false;

            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, 0.85f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);

            _activeBullets.Add(new ActiveDanmaku
            {
                Rt = rt,
                Speed = 165f + (lane % 3) * 35f,
                Width = estWidth
            });
        }

        private void ClearDanmaku()
        {
            _pendingBullets.Clear();
            for (int i = 0; i < _activeBullets.Count; i++)
                if (_activeBullets[i].Rt != null)
                    UnityEngine.Object.Destroy(_activeBullets[i].Rt.gameObject);
            _activeBullets.Clear();
        }

        private static string BuildIdleStreamTips()
        {
            var st = LifeStateStore.Current;
            return $"· 累计直播/内容净收益：${st.TotalStreamRevenue:N0}   ·   累计开箱：{st.TotalCasesOpened} 个（出金 {st.TotalGoldDrops} 次）\n" +
                   "· 机制说明：直播打天梯与开箱整活【绝不产生 VRS 积分】，可稳定提升选手 PR 知名度与俱乐部打赏收益。\n" +
                   "· 熬夜惩罚：单日通宵 6h、或连续 3 天及以上直播，会触发疲劳掉状态（降低 Form 并可能影响心态）。\n" +
                   "· 彩蛋提示：支持单排、双排或全队五排整活车队；若大赛临近或队内有特殊跨界选手，弹幕会动态玩梗！";
        }

        // =====================================================================
        // TAB 2: CHARITY SHOWMATCH / CELEBRITY SHOWMATCH / 1V1 AIM DUEL
        // =====================================================================
        private void BuildEntertainmentTab()
        {
            var today = LifeStateStore.GetGameDate();
            var st = LifeStateStore.Current;
            var charitySponsor = ProLifeEngine.FindSignedCharitySponsor();
            var players = ProLifeEngine.GetUserPlayers();
            if (string.IsNullOrEmpty(_selectedDuelPlayerId) && players.Count > 0)
                _selectedDuelPlayerId = players[0].Id;

            var cardsRow = UiTheme.CreateRect("ActivityCards", _contentHost,
                new Vector2(0, 0.28f), new Vector2(1, 1), Vector2.zero, Vector2.zero);

            int cCd = Math.Max(0, 14 - LifeStateStore.DaysSince(st.LastCharityDate, today));
            string cDesc = "组织全队参加公益慈善表演赛，为公益组织筹款。\n\n" +
                           "· VRS 变动：0（无排位影响）\n" +
                           "· 奖金收益：$0（全部捐给公益项目）\n" +
                           $"· PR 收益：全队 +{(charitySponsor != null ? "6（含公益赞助商 +50% 联动加成！）" : "4")}\n" +
                           "· 额外效果：全队心态小幅回暖，Form +1\n\n" +
                           (charitySponsor != null
                               ? $"<color=#F59E0B>★ 已检测到签约公益赞助商：{charitySponsor.Name}</color>"
                               : "<color=#9896B8>提示：签约任意公益类赞助商可激活 +50% PR 联动</color>");
            BuildActivityCard(cardsRow.transform, 0, "公益慈善表演赛", cDesc, UiTheme.Gold,
                cCd > 0 ? $"冷却中（还剩 {cCd} 天）" : "举办慈善表演赛", cCd == 0,
                () => { _lastActivityOutcome = ProLifeEngine.RunCharityShowmatch(); SelectTab(2); });

            int sCd = Math.Max(0, 10 - LifeStateStore.DaysSince(st.LastShowmatchDate, today));
            string sDesc = "受邀参加主播/退役名宿全明星整活表演赛（全员大狙、混编赛、让枪娱乐局等）。\n\n" +
                           "· VRS 变动：0（无排位影响）\n" +
                           "· 出场费收益：约 $8,000 - $18,000（按俱乐部 VRS 知名度浮动）\n" +
                           "· PR 收益：全队 +2 ~ +4\n" +
                           "· 代价：轻度体能消耗（全队 Form -1）\n" +
                           "· 冷却周期：每 10 天一次";
            BuildActivityCard(cardsRow.transform, 1, "主播 & 名宿跨界娱乐赛", sDesc, UiTheme.AccentIndigo,
                sCd > 0 ? $"冷却中（还剩 {sCd} 天）" : "接受跨界表演赛邀请", sCd == 0,
                () => { _lastActivityOutcome = ProLifeEngine.RunCelebrityShowmatch(); SelectTab(2); });

            int dCd = Math.Max(0, 5 - LifeStateStore.DaysSince(st.LastOneVOneDate, today));
            var duelPlayer = players.FirstOrDefault(p => p.Id == _selectedDuelPlayerId) ?? players.FirstOrDefault();
            BuildDuelCard(cardsRow.transform, players, duelPlayer, dCd);

            var outBox = UiTheme.CreatePanel("ActivityOutcome", _contentHost, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(1, 0.26f), Vector2.zero, new Vector2(0, -10), rounded: true);
            UiTheme.AddBorderOutline(outBox.gameObject, UiTheme.BorderSubtle, 1f);

            string outTitle = _lastActivityOutcome != null ? _lastActivityOutcome.Title : "活动战报面板";
            string outBody = _lastActivityOutcome != null
                ? _lastActivityOutcome.Body
                : "休赛期或无正赛日可参与上述三类娱乐与公益活动，赚取俱乐部现金流、拉升全队 PR 或找回单兵手感（绝不干扰正式 VRS 排名）。";

            UiTheme.CreateText("OTitle", outBox.transform, outTitle, 15.5f,
                _lastActivityOutcome?.Success == false ? UiTheme.AccentCrimson : UiTheme.WinGreen,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(18, -40), new Vector2(-18, -8));
            UiTheme.CreateText("OBody", outBox.transform, outBody, 14f, UiTheme.TextPrimary,
                TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(18, 12), new Vector2(-18, -44));
        }

        private void BuildActivityCard(Transform parent, int col, string title, string desc, Color accent,
            string btnText, bool enabled, Action onClick)
        {
            float w = 1f / 3f;
            var card = UiTheme.CreatePanel("Card_" + col, parent, UiTheme.BgPanel,
                new Vector2(col * w, 0), new Vector2((col + 1) * w, 1),
                new Vector2(col == 0 ? 0 : 8, 0), new Vector2(col == 2 ? 0 : -8, 0), rounded: true);
            UiTheme.AddBorderOutline(card.gameObject, accent, 1.2f);

            var hdr = UiTheme.CreatePanel("Hdr", card.transform, UiTheme.BgCardAlt,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -52), Vector2.zero, rounded: false);
            UiTheme.CreateText("T", hdr.transform, title, 16.5f, accent, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(18, 0), new Vector2(-18, 0));

            UiTheme.CreateText("Desc", card.transform, desc, 13.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(18, 74), new Vector2(-18, -64));

            var btn = UiTheme.CreateButton("ActBtn", card.transform, btnText, 14f,
                enabled ? accent : UiTheme.BgInset,
                enabled ? (accent == UiTheme.Gold ? new Color(0.10f, 0.08f, 0.16f, 1f) : Color.white) : UiTheme.TextMuted,
                onClick,
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(18, 16), new Vector2(-18, 60), pill: true);
            btn.interactable = enabled;
        }

        private void BuildDuelCard(Transform parent, List<DataPlayer> players, DataPlayer selected, int cooldown)
        {
            float w = 1f / 3f;
            var card = UiTheme.CreatePanel("Card_Duel", parent, UiTheme.BgPanel,
                new Vector2(2 * w, 0), new Vector2(1f, 1), new Vector2(8, 0), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(card.gameObject, UiTheme.AccentCrimson, 1.2f);

            var hdr = UiTheme.CreatePanel("Hdr", card.transform, UiTheme.BgCardAlt,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -52), Vector2.zero, rounded: false);
            UiTheme.CreateText("T", hdr.transform, "1v1 Aim 擂台单挑赛", 16.5f, UiTheme.AccentCrimson,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(18, 0), new Vector2(-18, 0));

            UiTheme.CreateText("Desc", card.transform,
                "派出 1 名枪男参加职业圈 aim_redline BO3 擂台单挑赛（零 VRS）。\n获胜可大涨个人手感（Form +2~+4）、PR +3 并赢取粉丝赏金！",
                13f, UiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -130), new Vector2(-16, -62));

            UiTheme.CreateVerticalScroll("DuelPickScroll", card.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 74), new Vector2(-14, -134), out var list, spacing: 5f, pad: 4);

            foreach (var p in players)
            {
                bool isSel = selected != null && p.Id == selected.Id;
                var row = UiTheme.CreatePanel("DP_" + p.Id, list, isSel ? UiTheme.AccentCrimson : UiTheme.BgInset,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.SetRowHeight(row.gameObject, 38f);
                var b = row.gameObject.AddComponent<Button>();
                b.targetGraphic = row;
                string pid = p.Id;
                b.onClick.AddListener((UnityEngine.Events.UnityAction)(() => { _selectedDuelPlayerId = pid; SelectTab(2); }));

                UiTheme.CreateText("L", row.transform,
                    $"{(isSel ? "▶ " : "")}<b>{p.Nick}</b>   Form {p.Form} · PR {p._prRating}",
                    13f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 0), new Vector2(-10, 0));
            }
            UiTheme.ForceRebuildLayout(list);

            bool canRun = cooldown == 0 && selected != null;
            var btn = UiTheme.CreateButton("RunDuel", card.transform,
                cooldown > 0 ? $"冷却中（还剩 {cooldown} 天）" : $"派出 {selected?.Nick ?? "选手"} 打 1v1",
                14f, canRun ? UiTheme.AccentCrimson : UiTheme.BgInset, canRun ? Color.white : UiTheme.TextMuted,
                () => { _lastActivityOutcome = ProLifeEngine.RunOneVOneDuel(selected); SelectTab(2); },
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(18, 16), new Vector2(-18, 60), pill: true);
            btn.interactable = canRun;
        }

        // =====================================================================
        // TAB 3: PRE-MATCH STANCE + DOCUMENTARY / VOICE COMMS + LIFE LOG
        // =====================================================================
        private void BuildMediaAndStanceTab()
        {
            var today = LifeStateStore.GetGameDate();
            var st = LifeStateStore.Current;
            var nextMatch = ProLifeEngine.FindNextUpcomingUserMatch();

            var left = UiTheme.CreateRect("MediaLeft", _contentHost,
                new Vector2(0, 0), new Vector2(0.56f, 1), Vector2.zero, new Vector2(-8, 0));

            var stanceCard = UiTheme.CreatePanel("StanceCard", left.transform, UiTheme.BgPanel,
                new Vector2(0, 0.54f), new Vector2(1, 1), Vector2.zero, Vector2.zero, rounded: true);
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
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(18, 72), new Vector2(-18, -46));

            bool canDeclare = nextMatch != null;
            var b1 = UiTheme.CreateButton("BtnTrash", stanceCard.transform, "赛前放狠话", 13.5f,
                canDeclare ? UiTheme.AccentCrimson : UiTheme.BgInset, canDeclare ? Color.white : UiTheme.TextMuted,
                () => { if (!canDeclare) return; ProLifeEngine.DeclarePreMatchStance(nextMatch.Id, oppName, tourName, PreMatchStanceKind.TrashTalk); SelectTab(3); },
                new Vector2(0, 0), new Vector2(0.33f, 0), new Vector2(18, 16), new Vector2(-6, 58), pill: true);
            b1.interactable = canDeclare;

            var b2 = UiTheme.CreateButton("BtnHumble", stanceCard.transform, "谦虚攒人品", 13.5f,
                canDeclare ? UiTheme.AccentIndigo : UiTheme.BgInset, canDeclare ? Color.white : UiTheme.TextMuted,
                () => { if (!canDeclare) return; ProLifeEngine.DeclarePreMatchStance(nextMatch.Id, oppName, tourName, PreMatchStanceKind.Humble); SelectTab(3); },
                new Vector2(0.33f, 0), new Vector2(0.66f, 0), new Vector2(6, 16), new Vector2(-6, 58), pill: true);
            b2.interactable = canDeclare;

            var b3 = UiTheme.CreateButton("BtnMeme", stanceCard.transform, "发整活梗图", 13.5f,
                canDeclare ? UiTheme.WinPill : UiTheme.BgInset, canDeclare ? Color.white : UiTheme.TextMuted,
                () => { if (!canDeclare) return; ProLifeEngine.DeclarePreMatchStance(nextMatch.Id, oppName, tourName, PreMatchStanceKind.Meme); SelectTab(3); },
                new Vector2(0.66f, 0), new Vector2(1f, 0), new Vector2(6, 16), new Vector2(-18, 58), pill: true);
            b3.interactable = canDeclare;

            var docCard = UiTheme.CreatePanel("DocCard", left.transform, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(1, 0.52f), Vector2.zero, new Vector2(0, -10), rounded: true);
            UiTheme.AddBorderOutline(docCard.gameObject, UiTheme.BorderSubtle, 1f);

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
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(18, 72), new Vector2(-18, -46));

            var btnVc = UiTheme.CreateButton("BtnVoiceComms", docCard.transform,
                docCd > 0 ? $"冷却中 ({docCd}天)" : "发布《队内语音》 (-$1,800)", 13.5f,
                docCd == 0 ? UiTheme.AccentIndigo : UiTheme.BgInset, docCd == 0 ? Color.white : UiTheme.TextMuted,
                () => { _lastMediaOutcome = ProLifeEngine.PublishClubDocumentary(isVoiceComms: true); SelectTab(3); },
                new Vector2(0, 0), new Vector2(0.5f, 0), new Vector2(18, 16), new Vector2(-6, 58), pill: true);
            btnVc.interactable = docCd == 0;

            var btnDoc = UiTheme.CreateButton("BtnDoc", docCard.transform,
                docCd > 0 ? $"冷却中 ({docCd}天)" : "发布《战队纪录片》 (-$3,500)", 13.5f,
                docCd == 0 ? UiTheme.AccentCyan : UiTheme.BgInset, docCd == 0 ? new Color(0.08f, 0.10f, 0.18f, 1f) : UiTheme.TextMuted,
                () => { _lastMediaOutcome = ProLifeEngine.PublishClubDocumentary(isVoiceComms: false); SelectTab(3); },
                new Vector2(0.5f, 0), new Vector2(1f, 0), new Vector2(6, 16), new Vector2(-18, 58), pill: true);
            btnDoc.interactable = docCd == 0;

            var right = UiTheme.CreatePanel("LogPanel", _contentHost, UiTheme.BgPanel,
                new Vector2(0.56f, 0), new Vector2(1f, 1), new Vector2(8, 0), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(right.gameObject, UiTheme.BorderSubtle, 1f);

            UiTheme.CreateText("LTitle", right.transform, "俱乐部场外生态历史记录", 16f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(18, -42), new Vector2(-18, -10));

            UiTheme.CreateVerticalScroll("LogScroll", right.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 14), new Vector2(-12, -48), out var logList, spacing: 6f, pad: 4);

            if (st.Logs.Count == 0)
            {
                var empty = UiTheme.CreateRect("EmptyLog", logList, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                UiTheme.SetRowHeight(empty, 80f);
                UiTheme.CreateText("T", empty.transform, "暂无场外生态记录，开启一次直播、开箱或表演赛即可留下俱乐部编年记录。", 13.5f, UiTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal, true);
            }
            else
            {
                foreach (var entry in st.Logs)
                {
                    var item = UiTheme.CreatePanel("LogItem", logList, UiTheme.BgInset, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                    UiTheme.SetRowHeight(item.gameObject, 58f);
                    UiTheme.CreateText("Txt", item.transform,
                        $"<color=#8E8CB5>[{entry.Date}]</color>  <color=#F59E0B><b>[{entry.Category}]</b></color>\n{entry.Summary}",
                        12.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true,
                        new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 4), new Vector2(-12, -4));
                }
            }
            UiTheme.ForceRebuildLayout(logList);
        }

        // =====================================================================
        // TAB 4: DENSE SCHEDULE, VOLUNTARY WITHDRAWAL, VRS REPLACEMENTS & QUALIFIERS
        // =====================================================================
        private void BuildScheduleAndWithdrawalTab()
        {
            var st = LifeStateStore.Current;
            var myTourneys = DenseCalendarModule.GetUserScheduledTournaments();

            // Top status banner
            var topInfo = UiTheme.CreatePanel("ScheduleStatusBar", _contentHost, UiTheme.BgPanel,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -54), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(topInfo.gameObject, UiTheme.BorderSubtle, 1f);

            string summary = $"密集赛程引擎：线上并发上限 {MatchCenterConfig.MaxConcurrentOnlineTournaments.Value} 项 · 单队同时线上 {MatchCenterConfig.MaxTeamConcurrentOnline.Value} 项 · " +
                             $"线上双赛 {(MatchCenterConfig.EnableOnlineDoubleMatchDay.Value ? "已开启" : "已关闭")} · " +
                             $"封闭预选赛 {(MatchCenterConfig.EnableClosedQualifiers.Value ? "已开启" : "已关闭")}";
            UiTheme.CreateText("SumTxt", topInfo.transform,
                string.IsNullOrEmpty(_scheduleActionNotice) ? summary : $"<color=#22C55E>★ {_scheduleActionNotice}</color>",
                13.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(16, 0), new Vector2(-16, 0));

            // Left Half: My Active/Registered Events + Voluntary Withdrawal
            var left = UiTheme.CreatePanel("MySchedulePanel", _contentHost, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(0.52f, 1), Vector2.zero, new Vector2(-8, -64), rounded: true);
            UiTheme.AddBorderOutline(left.gameObject, UiTheme.BorderSubtle, 1f);

            UiTheme.CreateText("LTitle", left.transform, $"本队已报名 / 进行中赛事（{myTourneys.Count} 项 · 开赛前可一键退赛让位）",
                15f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -40), new Vector2(-16, -8));

            UiTheme.CreateVerticalScroll("MyTourneyScroll", left.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(10, 12), new Vector2(-10, -46), out var myList, spacing: 8f, pad: 4);

            if (myTourneys.Count == 0)
            {
                var empty = UiTheme.CreateRect("EmptyMy", myList, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                UiTheme.SetRowHeight(empty, 110f);
                UiTheme.CreateText("T", empty.transform, "本队当前暂无已报名或进行中的赛事。\n接受邮件邀请或右侧 VRS 递补邀请后将显示在此。", 13.5f, UiTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal, true);
            }
            else
            {
                foreach (var t in myTourneys)
                    BuildMyTournamentRow(myList, t, myTourneys);
            }
            UiTheme.ForceRebuildLayout(myList);

            // Right Half: Top = Pending VRS Replacement Offers, Bottom = Closed Qualifiers
            var rightWrap = UiTheme.CreateRect("RightScheduleCol", _contentHost,
                new Vector2(0.52f, 0), new Vector2(1f, 1), new Vector2(8, 0), new Vector2(0, -64));

            // Top-Right: VRS Emergency Replacement Offers
            var repPanel = UiTheme.CreatePanel("ReplacementPanel", rightWrap.transform, UiTheme.BgPanel,
                new Vector2(0, 0.52f), new Vector2(1, 1), Vector2.zero, Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(repPanel.gameObject, UiTheme.Gold, 1.1f);

            UiTheme.CreateText("RTitle", repPanel.transform, $"VRS 紧急递补邀请（{st.PendingReplacementOffers.Count} 项待确认）",
                15f, UiTheme.Gold, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -40), new Vector2(-16, -8));

            UiTheme.CreateVerticalScroll("ReplacementScroll", repPanel.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(10, 10), new Vector2(-10, -44), out var repList, spacing: 8f, pad: 4);

            if (st.PendingReplacementOffers.Count == 0)
            {
                var empty = UiTheme.CreateRect("EmptyRep", repList, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                UiTheme.SetRowHeight(empty, 90f);
                UiTheme.CreateText("T", empty.transform, "当前暂无待处理的 VRS 递补邀请。\n当赛前 1-2 天有战队因撞期/签证退赛时，若本队 VRS 顺位靠前将收到紧急递补通知。",
                    13f, UiTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal, true);
            }
            else
            {
                foreach (var offer in st.PendingReplacementOffers.ToList())
                    BuildReplacementOfferRow(repList, offer);
            }
            UiTheme.ForceRebuildLayout(repList);

            // Bottom-Right: Closed Qualifiers
            var qualPanel = UiTheme.CreatePanel("ClosedQualPanel", rightWrap.transform, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(1, 0.50f), Vector2.zero, new Vector2(0, -10), rounded: true);
            UiTheme.AddBorderOutline(qualPanel.gameObject, UiTheme.AccentCyan, 1.1f);

            UiTheme.CreateText("QTitle", qualPanel.transform, $"T1/T2 线上封闭预选赛战况（{st.ActiveClosedQualifiers.Count} 期）",
                15f, UiTheme.AccentCyan, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -40), new Vector2(-16, -8));

            UiTheme.CreateVerticalScroll("QualifierScroll", qualPanel.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(10, 10), new Vector2(-10, -44), out var qualList, spacing: 8f, pad: 4);

            if (st.ActiveClosedQualifiers.Count == 0)
            {
                var empty = UiTheme.CreateRect("EmptyQual", qualList, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                UiTheme.SetRowHeight(empty, 90f);
                UiTheme.CreateText("T", empty.transform, "近期暂无封闭预选赛开战。\n在 T1/T2 赛事开赛前 3-5 天，系统会自动为 VRS 边缘队伍组织四强线上 BO3 预选赛。",
                    13f, UiTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal, true);
            }
            else
            {
                foreach (var q in st.ActiveClosedQualifiers)
                    BuildClosedQualifierRow(qualList, q);
            }
            UiTheme.ForceRebuildLayout(qualList);
        }

        private void BuildMyTournamentRow(RectTransform parent, DataTournament t, List<DataTournament> allMine)
        {
            var row = UiTheme.CreatePanel("MyT_" + t.Id, parent, UiTheme.BgCard,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
            UiTheme.SetRowHeight(row.gameObject, 74f);
            UiTheme.AddBorderOutline(row.gameObject, UiTheme.BorderSubtle, 1f);

            var tierPill = UiTheme.CreatePanel("Tier", row.transform, UiTheme.TierBadgeColor(t.Tier),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(12, -13), new Vector2(74, 13), rounded: true, pill: true);
            UiTheme.CreateText("Txt", tierPill.transform, UiTheme.FormatTierName(t.Tier), 11.5f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);

            bool hasConflict = allMine.Any(o => o.Id != t.Id && DenseCalendarModule.DatesOverlap(t, o));
            string modeTag = t.IsLan ? "<color=#F59E0B>线下 LAN</color>" : "<color=#38BDF8>线上赛</color>";
            string conflictTag = hasConflict ? "  <color=#EF4444>[赛程重叠]</color>" : "";
            string stateLabel = t.State == TournamentState.InProgress ? "进行中" : "已报名";
            DateTime ds = DenseCalendarModule.ToManagedDate(t.DateStart);
            DateTime de = DenseCalendarModule.ToManagedDate(t.DateEnd);

            UiTheme.CreateText("Info", row.transform,
                $"<b>{t.Name}</b>   {modeTag}{conflictTag}\n<color=#8E8CB5>{ds:yyyy-MM-dd} ~ {de:MM-dd}  ·  状态：{stateLabel}  ·  奖金 ${t.PrizeFund:N0}</color>",
                13f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(84, 6), new Vector2(-128, -6));

            bool canWithdraw = t.State == TournamentState.Registration;
            string tid = t.Id;
            var btn = UiTheme.CreateButton("WithdrawBtn", row.transform,
                canWithdraw ? "退赛让位" : "已开赛",
                12.5f, canWithdraw ? UiTheme.AccentCrimson : UiTheme.BgInset,
                canWithdraw ? Color.white : UiTheme.TextMuted,
                () =>
                {
                    if (!canWithdraw) return;
                    var (_, msg) = DenseCalendarModule.WithdrawUserFromTournament(tid);
                    _scheduleActionNotice = msg;
                    SelectTab(4);
                },
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-116, -17), new Vector2(-12, 17), pill: true);
            btn.interactable = canWithdraw;
        }

        private void BuildReplacementOfferRow(RectTransform parent, ReplacementOfferRecord offer)
        {
            var row = UiTheme.CreatePanel("Offer_" + offer.TournamentId, parent, UiTheme.BgCard,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
            UiTheme.SetRowHeight(row.gameObject, 78f);
            UiTheme.AddBorderOutline(row.gameObject, UiTheme.Gold, 1f);

            string mode = offer.IsLan ? "线下 LAN" : "线上赛";
            UiTheme.CreateText("Info", row.transform,
                $"<b>{offer.TournamentName}</b>  <color=#F59E0B>[{offer.TierLabel} · {mode}]</color>\n<color=#B4B2D8>{offer.WithdrawnTeamName} 因{offer.Reason}退赛 · 截止 {offer.ExpiresDate}</color>",
                12.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 6), new Vector2(-188, -6));

            string tid = offer.TournamentId;
            UiTheme.CreateButton("AcceptBtn", row.transform, "接受递补", 12.5f, UiTheme.WinPill, Color.white,
                () =>
                {
                    var (_, msg) = DenseCalendarModule.AcceptReplacementOffer(tid);
                    _scheduleActionNotice = msg;
                    SelectTab(4);
                },
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-178, -16), new Vector2(-88, 16), pill: true);

            UiTheme.CreateButton("DeclineBtn", row.transform, "婉拒", 12.5f, UiTheme.BgInset, UiTheme.TextSecondary,
                () =>
                {
                    DenseCalendarModule.DeclineReplacementOffer(tid);
                    _scheduleActionNotice = $"已婉拒 {offer.TournamentName} 递补邀请。";
                    SelectTab(4);
                },
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-82, -16), new Vector2(-10, 16), pill: true);
        }

        private void BuildClosedQualifierRow(RectTransform parent, ClosedQualifierRecord q)
        {
            var row = UiTheme.CreatePanel("Qual_" + q.TournamentId, parent, UiTheme.BgCard,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
            UiTheme.SetRowHeight(row.gameObject, 78f);
            UiTheme.AddBorderOutline(row.gameObject, UiTheme.BorderSubtle, 1f);

            string statusLine;
            DataMatch inspectMatch = null;
            if (q.Completed && !string.IsNullOrEmpty(q.WinnerTeamId))
            {
                string wName = q.WinnerTeamId;
                try { wName = DataTeams.Get(q.WinnerTeamId)?.Name ?? wName; } catch { }
                statusLine = $"<color=#22C55E>★ 晋级冠军：{wName}</color>";
                try { inspectMatch = MatchStorage.Get(q.FinalMatchId); } catch { }
            }
            else if (!string.IsNullOrEmpty(q.FinalMatchId))
            {
                try { inspectMatch = MatchStorage.Get(q.FinalMatchId); } catch { }
                statusLine = inspectMatch != null ? FormatQualMatchBrief("决赛", inspectMatch) : "决赛待开赛";
            }
            else
            {
                DataMatch m1 = null, m2 = null;
                try { m1 = MatchStorage.Get(q.Semi1MatchId); } catch { }
                try { m2 = MatchStorage.Get(q.Semi2MatchId); } catch { }
                inspectMatch = m1 ?? m2;
                statusLine = $"{FormatQualMatchBrief("半决赛1", m1)}  |  {FormatQualMatchBrief("半决赛2", m2)}";
            }

            UiTheme.CreateText("Info", row.transform,
                $"<b>{q.TournamentName} 封闭预选赛</b>  <color=#38BDF8>[{q.TierLabel}]</color>\n<color=#B4B2D8>{statusLine}</color>",
                12.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 6), new Vector2(-108, -6));

            if (inspectMatch != null)
            {
                var target = inspectMatch;
                UiTheme.CreateButton("InspectQual", row.transform, "查看战况", 12f, UiTheme.AccentIndigo, Color.white,
                    () => _matchDetail.Show(target, fromCstvTab: 4),
                    new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-98, -16), new Vector2(-10, 16), pill: true);
            }
        }

        private static string FormatQualMatchBrief(string tag, DataMatch m)
        {
            if (m == null) return $"{tag}: 待定";
            string n1 = m.Team1Id, n2 = m.Team2Id;
            try { n1 = DataTeams.Get(m.Team1Id)?.Nick ?? DataTeams.Get(m.Team1Id)?.Name ?? n1; } catch { }
            try { n2 = DataTeams.Get(m.Team2Id)?.Nick ?? DataTeams.Get(m.Team2Id)?.Name ?? n2; } catch { }
            return m.IsMatchOver ? $"{tag}: {n1} {m.Team1Score}-{m.Team2Score} {n2}" : $"{tag}: {n1} vs {n2}";
        }

        private static string FormatStanceName(PreMatchStanceKind kind) => kind switch
        {
            PreMatchStanceKind.TrashTalk => "赛前放狠话",
            PreMatchStanceKind.Humble => "谦虚攒人品",
            PreMatchStanceKind.Meme => "发整活梗图",
            _ => "无"
        };
    }
}
