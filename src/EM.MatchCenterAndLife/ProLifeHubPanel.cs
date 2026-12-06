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
    internal sealed partial class ProLifeHubPanel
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
        private readonly Image[] _tabBgs = new Image[6];
        private int _activeTab;

        // CSTV filters
        private int _cstvTierFilter = -1; // -1=All, 0=Major, 1=T1, 2=T2, 3=T3, 4=T4
        private int _cstvStatusFilter;    // 0=All, 1=Upcoming, 2=Finished

        // Stream room & 3-mode broadcast center state
        private int _liveSubMode; // 0 = CS2 Case Roulette, 1 = Talk Show (Auto / AI), 2 = Real Ladder Match
        private readonly HashSet<string> _selectedStreamPlayerIds = new(StringComparer.OrdinalIgnoreCase);
        private StreamPlatform _selectedPlatform = StreamPlatform.FaceitFpl;
        private LadderQueueType _selectedLadderQueue = LadderQueueType.Cs2Premier25k;
        private int _selectedHours = 2;
        private StreamSessionResult _activeStream;
        private string _ladderLaunchNotice = "";

        // CS2 Case Simulator state
        private int _selectedCaseIdx;
        private bool _instantCaseOpen;
        private Cs2UnboxResult _activeUnbox;
        private RectTransform _caseReelStrip;
        private TextMeshProUGUI _caseLiveBarTxt;
        private float _reelElapsed;
        private float _reelStartX;
        private float _reelTargetX;
        private bool _reelAnimating;
        private bool _reelRevealed;

        // Talk Show state
        private int _selectedTalkTopicIdx;
        private TMP_InputField _talkPromptInput;
        private string _talkPromptDraft = "";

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

            _activeTab = Math.Clamp(tabIndex, 0, 5);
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
            _reelAnimating = false;
            ClearEcoDrafts();
            if (_rootGo != null)
                _rootGo.SetActive(false);
        }

        internal void ResetSessionState()
        {
            ClearDanmaku();
            _selectedStreamPlayerIds.Clear();
            _activeStream = null;
            _ladderLaunchNotice = "";
            _activeUnbox = null;
            _reelAnimating = false;
            _reelRevealed = false;
            _streamAnimating = false;
            _lastActivityOutcome = null;
            _lastMediaOutcome = null;
            _selectedDuelPlayerId = "";
            _scheduleActionNotice = "";
            _aiConfigFeedback = "";
            _talkPromptDraft = "";
            ClearAllInputDrafts();
            ResetPressBoardAndAiInputs();
        }

        public void Tick(float dt)
        {
            if (!IsOpen || _activeTab != 1) return;

            // 1. Drive smooth CS2 Case Opening roulette deceleration animation + live viewer surge
            if (_liveSubMode == 0 && _reelAnimating && _caseReelStrip != null)
            {
                _reelElapsed += dt;
                const float duration = 4.4f;
                float t = Mathf.Clamp01(_reelElapsed / duration);
                float eased = 1f - Mathf.Pow(1f - t, 3.2f);
                float x = Mathf.Lerp(_reelStartX, _reelTargetX, eased);
                _caseReelStrip.anchoredPosition = new Vector2(x, 0f);

                if (_caseLiveBarTxt != null && _activeUnbox != null)
                {
                    int liveNow = Mathf.RoundToInt(Mathf.Lerp(
                        Math.Max(9500, Cs2CaseSimulatorModule.SessionLiveViewers - 3800),
                        _activeUnbox.ViewerPeak,
                        eased));
                    _caseLiveBarTxt.text =
                        $"<color=#F43F5E>● LIVE 开箱转盘滚动中...</color>   在线观众 <b>{liveNow:N0}</b>   ·   直播间热度 <b>{Math.Min(100, Cs2CaseSimulatorModule.SessionHypePercent + (int)(eased * 18))}%</b>   ·   水友屏息围观中！";
                }

                if (t >= 1f)
                {
                    _reelAnimating = false;
                    _reelRevealed = true;
                    var revealed = _activeUnbox;
                    SelectTab(1); // Rebuild FIRST so revealed showcase + audience chat render
                    if (revealed != null)
                    {
                        for (int i = 0; i < revealed.Danmaku.Count; i++)
                            _pendingBullets.Enqueue(revealed.Danmaku[i]);

                        string hostNick = GetPrimarySelectedPlayer()?.Nick ?? "主播";
                        Cs2CaseSimulatorModule.TryRequestAiCaseReaction(revealed, hostNick, aiBullets =>
                        {
                            if (!IsOpen || _activeTab != 1 || _liveSubMode != 0) return;
                            SelectTab(1);
                            for (int i = 0; i < aiBullets.Count; i++)
                                _pendingBullets.Enqueue(aiBullets[i]);
                        });
                    }
                    return;
                }
            }

            // 3. Drive quick-sim ladder playback
            if (_streamAnimating && _activeStream != null && _liveSubMode == 2)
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

            // 4. Drive 6-lane scrolling danmaku bullets across all 3 broadcast sub-modes
            if (_danmakuStage == null) return;

            if (MatchCenterConfig.EnableDanmaku.Value && _pendingBullets.Count > 0)
            {
                _bulletSpawnTimer -= dt;
                if (_bulletSpawnTimer <= 0f)
                {
                    _bulletSpawnTimer = 0.26f;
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

            bool globalOverhaul = MatchCenterConfig.EnableGlobalUiOverhaul.Value;
            var main = UiTheme.CreatePanel("HullProLifeHubRoot", host,
                globalOverhaul ? new Color(0f, 0f, 0f, 0f) : UiTheme.BgCanvas,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: !globalOverhaul);
            if (!globalOverhaul)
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
                "直播中心 (开箱/杂谈/天梯)",
                "发布会 & 董事会",
                "娱乐 / 慈善 / 1v1",
                "赛程调度 & 递补",
                "AI 生态配置 & 记录"
            };
            float slotW = 1f / tabLabels.Length;
            for (int i = 0; i < tabLabels.Length; i++)
            {
                int idx = i;
                var tb = UiTheme.CreateButton($"Tab_{i}", tabArea.transform, tabLabels[i], 13f, UiTheme.BgCard, UiTheme.TextPrimary,
                    () => SelectTab(idx),
                    new Vector2(i * slotW, 0), new Vector2((i + 1) * slotW, 1),
                    new Vector2(i == 0 ? 0f : 4f, 0f), new Vector2(i == tabLabels.Length - 1 ? 0f : -4f, 0f), pill: true);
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
            CaptureActiveInputDrafts();

            _activeTab = Math.Clamp(tab, 0, 5);
            for (int i = 0; i < _tabBgs.Length; i++)
                if (_tabBgs[i] != null)
                    _tabBgs[i].color = i == _activeTab ? UiTheme.AccentIndigo : UiTheme.BgCard;

            ClearDanmaku();
            _danmakuStage = null;
            _caseReelStrip = null;
            _caseLiveBarTxt = null;
            _talkPromptInput = null;
            _streamHeaderTxt = null;
            _streamScoreTxt = null;
            _streamSummaryTxt = null;
            _streamAnimating = false;
            _reelAnimating = false;
            ResetPressBoardAndAiInputs();

            UiTheme.ClearChildren(_contentHost);

            switch (_activeTab)
            {
                case 0: BuildCstvTab(); break;
                case 1: BuildStreamAndCaseTab(); break;
                case 2: BuildPressAndBoardTab(); break;
                case 3: BuildEntertainmentTab(); break;
                case 4: BuildScheduleAndWithdrawalTab(); break;
                case 5: BuildAiEcosystemAndLogsTab(); break;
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

            // Clean column header strip above the match list
            var colHdr = UiTheme.CreatePanel("ColHeader", listPanel.transform, UiTheme.BgCardAlt,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(10, -42), new Vector2(-10, -10), rounded: true);
            UiTheme.CreateText("H1", colHdr.transform, "赛事级别 / 阶段", 12.5f, UiTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 0), new Vector2(0.28f, 1), new Vector2(14, 0), Vector2.zero);
            UiTheme.CreateText("H2", colHdr.transform, "对阵双方与比分", 12.5f, UiTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold, false,
                new Vector2(0.28f, 0), new Vector2(0.79f, 1), Vector2.zero, Vector2.zero);
            UiTheme.CreateText("H3", colHdr.transform, "详情 / 观赛", 12.5f, UiTheme.TextMuted, TextAlignmentOptions.MidlineRight, FontStyles.Bold, false,
                new Vector2(0.79f, 0), new Vector2(1f, 1), Vector2.zero, new Vector2(-18, 0));

            UiTheme.CreateVerticalScroll("CstvScroll", listPanel.transform,
                Vector2.zero, Vector2.one, new Vector2(10, 10), new Vector2(-10, -48), out var content, spacing: 6f, pad: 4);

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
            UiTheme.SetRowHeight(row.gameObject, 56f);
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
        // TAB 1: 3-MODE LIVE BROADCAST CENTER (CS2 CASE ROULETTE / TALK+AI / REAL LADDER MATCH)
        // =====================================================================
        private DataPlayer GetPrimarySelectedPlayer()
        {
            var players = ProLifeEngine.GetUserPlayers();
            if (players.Count == 0) return null;
            foreach (var p in players)
                if (_selectedStreamPlayerIds.Contains(p.Id)) return p;
            return players[0];
        }

        private void BuildStreamAndCaseTab()
        {
            var players = ProLifeEngine.GetUserPlayers();
            if (_selectedStreamPlayerIds.Count == 0 && players.Count > 0)
                _selectedStreamPlayerIds.Add(players[0].Id);

            // Top 3-mode broadcast chooser strip (52px tall)
            var modeBar = UiTheme.CreatePanel("BroadcastModeBar", _contentHost, UiTheme.BgPanel,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -52), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(modeBar.gameObject, UiTheme.BorderSubtle);

            UiTheme.CreateText("ModeHint", modeBar.transform, "选择直播内容", 14f, UiTheme.TextSecondary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 0), new Vector2(0, 1), new Vector2(16, 0), new Vector2(138, 0));

            string[] modeLabels =
            {
                "[开箱]  CS2 直播开箱（转盘模拟器）",
                "[杂谈]  直播杂谈（自动模拟 / AI选手）",
                "[天梯]  直播打天梯（进入真实比赛）"
            };
            var modeArea = UiTheme.CreateRect("ModeButtons", modeBar.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(142, 7), new Vector2(-14, -7));
            float mw = 1f / 3f;
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                bool active = _liveSubMode == idx;
                Color bg = active ? UiTheme.GetPrimaryAccent() : UiTheme.BgCard;
                UiTheme.CreateButton($"LiveMode_{i}", modeArea.transform, modeLabels[i], 13.5f,
                    bg, active ? Color.white : UiTheme.TextSecondary,
                    () => { _liveSubMode = idx; SelectTab(1); },
                    new Vector2(i * mw, 0), new Vector2((i + 1) * mw, 1),
                    new Vector2(i == 0 ? 0f : 6f, 0f), new Vector2(i == 2 ? 0f : -6f, 0f), pill: true);
            }

            // Sub-mode workspace body below modeBar
            var body = UiTheme.CreateRect("LiveModeBody", _contentHost,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, 0), new Vector2(0, -62));

            switch (_liveSubMode)
            {
                case 0: BuildCaseSimulatorSubTab(body.transform, players); break;
                case 1: BuildTalkShowSubTab(body.transform, players); break;
                default: BuildRealLadderSubTab(body.transform, players); break;
            }
        }

        // ---------------------------------------------------------------------
        // MODE 0: BUILT-IN CS2 CASE OPENING ROULETTE SIMULATOR
        // ---------------------------------------------------------------------
        private void BuildCaseSimulatorSubTab(Transform body, List<DataPlayer> players)
        {
            var host = GetPrimarySelectedPlayer();
            string hostNick = host?.Nick ?? "主播";
            _selectedCaseIdx = Math.Clamp(_selectedCaseIdx, 0, Cs2CaseSimulatorModule.Cases.Length - 1);
            var activeCase = Cs2CaseSimulatorModule.Cases[_selectedCaseIdx];

            // 1. Case Selector Strip (62px tall)
            var caseBar = UiTheme.CreatePanel("CasePickerBar", body, UiTheme.BgPanel,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -64), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(caseBar.gameObject, UiTheme.BorderSubtle);

            float cw = 1f / Cs2CaseSimulatorModule.Cases.Length;
            for (int i = 0; i < Cs2CaseSimulatorModule.Cases.Length; i++)
            {
                int idx = i;
                var c = Cs2CaseSimulatorModule.Cases[i];
                bool sel = i == _selectedCaseIdx;
                var btn = UiTheme.CreateButton($"Case_{c.Id}", caseBar.transform,
                    $"{c.Name}\n<size=11>${c.KeyCostUsd} / 发</size>", 12.5f,
                    sel ? Color.Lerp(UiTheme.BgCard, c.AccentColor, 0.35f) : UiTheme.BgInset,
                    sel ? Color.white : UiTheme.TextSecondary,
                    () =>
                    {
                        _selectedCaseIdx = idx;
                        _activeUnbox = null;
                        _reelRevealed = false;
                        SelectTab(1);
                    },
                    new Vector2(i * cw, 0), new Vector2((i + 1) * cw, 1),
                    new Vector2(i == 0 ? 10 : 4, 8), new Vector2(i == Cs2CaseSimulatorModule.Cases.Length - 1 ? -10 : -4, -8), pill: false);
                if (sel) UiTheme.AddBorderOutline(btn.gameObject, c.AccentColor);
            }

            // 2. Roulette Reel Stage (198px tall: live viewer telemetry bar + horizontal 52-tile strip + golden center needle + danmaku overlay)
            var reelCard = UiTheme.CreatePanel("RouletteStage", body, UiTheme.BgInset,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -272), new Vector2(0, -74), rounded: true);
            UiTheme.AddBorderOutline(reelCard.gameObject, activeCase.AccentColor);

            string aiAudTag = AiEcosystemEngine.CanUseAi(AiRole.Audience, isAutoTrigger: true)
                ? "  <color=#2FD07C>[AI观众反应已启]</color>"
                : "";
            _caseLiveBarTxt = UiTheme.CreateText("CaseLiveBar", reelCard.transform,
                $"<color=#F43F5E>● LIVE</color>  主播：<b>{hostNick}</b>  ·  在线观众 <b>{Cs2CaseSimulatorModule.SessionLiveViewers:N0}</b>  ·  " +
                $"热度 <b>{Cs2CaseSimulatorModule.SessionHypePercent}%</b>  ·  水友打赏 <color=#2FD07C>+${Cs2CaseSimulatorModule.SessionGiftBonusUsd:N0}</color>{aiAudTag}",
                13f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                new Vector2(0, 1), new Vector2(0.66f, 1), new Vector2(16, -30), new Vector2(0, -4));

            UiTheme.CreateText("CaseSub", reelCard.transform,
                $"【{activeCase.Name}】 蓝79.9% / 紫16% / 粉3.2% / 红0.64% / ★金0.26%",
                12f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineRight, FontStyles.Normal, false,
                new Vector2(0.66f, 1), new Vector2(1, 1), new Vector2(0, -30), new Vector2(-16, -4));

            var viewport = UiTheme.CreatePanel("ReelViewport", reelCard.transform, new Color(0.032f, 0.036f, 0.125f, 1f),
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 12), new Vector2(-14, -34), rounded: true);
            viewport.gameObject.AddComponent<RectMask2D>();
            _danmakuStage = viewport.rectTransform;

            // Populate 52-tile horizontal strip with left-edge pivot (0, 0.5) so -(slot * stride + tileW*0.5) centers slot on the needle
            const float tileW = 136f;
            const float tileGap = 8f;
            const float stride = tileW + tileGap;
            var stripGo = UiTheme.CreateRect("ReelStrip", viewport.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _caseReelStrip = stripGo.GetComponent<RectTransform>();
            _caseReelStrip.pivot = new Vector2(0f, 0.5f);
            _caseReelStrip.sizeDelta = new Vector2(Cs2CaseSimulatorModule.ReelTileCount * stride, 134f);

            Cs2SkinDef[] displayTiles = _activeUnbox?.ReelTiles;
            if (displayTiles == null)
            {
                displayTiles = new Cs2SkinDef[Cs2CaseSimulatorModule.ReelTileCount];
                for (int i = 0; i < displayTiles.Length; i++)
                    displayTiles[i] = activeCase.Pool[i % activeCase.Pool.Length];
            }

            for (int i = 0; i < displayTiles.Length; i++)
            {
                var sk = displayTiles[i];
                Color rCol = Cs2CaseSimulatorModule.RarityColor(sk.Rarity);
                var tile = UiTheme.CreatePanel($"Tile_{i}", _caseReelStrip, new Color(0.08f, 0.09f, 0.25f, 0.96f),
                    new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                    new Vector2(i * stride, -64f), new Vector2(i * stride + tileW, 64f), rounded: true);
                tile.raycastTarget = false;

                var artGo = UiTheme.CreateRect("Art", tile.transform,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(4, 36), new Vector2(-4, -4));
                var raw = artGo.AddComponent<RawImage>();
                raw.texture = Cs2CaseSimulatorModule.GetSkinArtworkTexture(sk);
                raw.color = Color.white;
                raw.raycastTarget = false;

                var bar = UiTheme.CreatePanel("RarBar", tile.transform, rCol,
                    new Vector2(0, 0), new Vector2(1, 0), new Vector2(2, 2), new Vector2(-2, 7), rounded: false);
                bar.raycastTarget = false;

                UiTheme.CreateText("Wep", tile.transform, sk.WeaponName, 11f, UiTheme.TextSecondary,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                    new Vector2(0, 0), new Vector2(1, 0), new Vector2(7, 21), new Vector2(-6, 36));
                UiTheme.CreateText("Skin", tile.transform, sk.SkinName, 11.5f, sk.Rarity >= Cs2Rarity.Covert ? rCol : UiTheme.TextPrimary,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                    new Vector2(0, 0), new Vector2(1, 0), new Vector2(7, 6), new Vector2(-6, 22));
            }

            // Position reel strip centered on revealed winner or idle slot 5 (filling entire viewport with skin tiles!)
            float winCenterX = -(Cs2CaseSimulatorModule.WinningSlot * stride + tileW * 0.5f);
            if (_reelRevealed && _activeUnbox != null)
                _caseReelStrip.anchoredPosition = new Vector2(winCenterX, 0f);
            else if (!_reelAnimating)
                _caseReelStrip.anchoredPosition = new Vector2(-(6f * stride + tileW * 0.5f), 0f);

            // Glowing golden center needle
            var needle = UiTheme.CreatePanel("CenterNeedle", viewport.transform, UiTheme.Gold,
                new Vector2(0.5f, 0), new Vector2(0.5f, 1), new Vector2(-1.5f, 0), new Vector2(1.5f, 0), rounded: false);
            needle.raycastTarget = false;

            // 3. Action Controls Bar (52px tall)
            var actBar = UiTheme.CreatePanel("CaseActions", body, UiTheme.BgPanel,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -334), new Vector2(0, -282), rounded: true);
            UiTheme.AddBorderOutline(actBar.gameObject, UiTheme.BorderSubtle);

            UiTheme.CreateButton("OpenOneBtn", actBar.transform,
                $"[开箱] 开一发 ({activeCase.Name} · ${activeCase.KeyCostUsd})", 13.5f, UiTheme.GetPrimaryAccent(), Color.white,
                () => TriggerCaseSpin(activeCase, hostNick, count: 1),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14, -18), new Vector2(288, 18), pill: true);

            UiTheme.CreateButton("OpenFiveBtn", actBar.transform,
                $"[五连] 五连豪赌 (${activeCase.KeyCostUsd * 5})", 13f, UiTheme.Gold, new Color(0.08f, 0.08f, 0.20f, 1f),
                () => TriggerCaseSpin(activeCase, hostNick, count: 5),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(298, -18), new Vector2(468, 18), pill: true);

            UiTheme.CreateButton("InstantToggleBtn", actBar.transform,
                _instantCaseOpen ? "跳过动画：开" : "跳过动画：关", 12.5f,
                _instantCaseOpen ? UiTheme.AccentIndigo : UiTheme.BgCard, Color.white,
                () => { _instantCaseOpen = !_instantCaseOpen; SelectTab(1); },
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(478, -17), new Vector2(598, 17), pill: true);

            int netSession = Cs2CaseSimulatorModule.SessionValueUsd - Cs2CaseSimulatorModule.SessionSpentUsd;
            string netCol = netSession >= 0 ? "#2FD07C" : "#F43F5E";
            UiTheme.CreateText("SessionStats", actBar.transform,
                $"已开 {Cs2CaseSimulatorModule.SessionOpenedCount} 发 · 投入 ${Cs2CaseSimulatorModule.SessionSpentUsd:N0} · 估值 ${Cs2CaseSimulatorModule.SessionValueUsd:N0} · 盈亏 <color={netCol}>{(netSession >= 0 ? "+" : "")}${netSession:N0}</color>",
                12.5f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineRight, FontStyles.Bold, false,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(610, 0), new Vector2(-16, 0));

            // 4. Bottom 3-Column Showcase: Reveal Card (40%) + Live Audience Chat Reactions (34%) + Highlights Shelf (26%)
            var revealBox = UiTheme.CreatePanel("RevealCard", body, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(0.40f, 1), new Vector2(0, 0), new Vector2(-6, -344), rounded: true);
            Color revealRim = (_activeUnbox != null && _reelRevealed)
                ? Cs2CaseSimulatorModule.RarityColor(_activeUnbox.Skin.Rarity)
                : UiTheme.BorderSubtle;
            UiTheme.AddBorderOutline(revealBox.gameObject, revealRim);

            if (_activeUnbox != null && _reelRevealed)
            {
                var sk = _activeUnbox.Skin;
                Color rCol = Cs2CaseSimulatorModule.RarityColor(sk.Rarity);
                string stTag = _activeUnbox.IsStatTrak ? "<color=#F59E0B>StatTrak </color>" : "";

                var bigArt = UiTheme.CreateRect("BigArt", revealBox.transform,
                    new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14, -68), new Vector2(210, 68));
                var raw = bigArt.AddComponent<RawImage>();
                raw.texture = Cs2CaseSimulatorModule.GetSkinArtworkTexture(sk);
                raw.color = Color.white;
                raw.raycastTarget = false;
                UiTheme.AddBorderOutline(bigArt, rCol);

                UiTheme.CreateText("RarTag", revealBox.transform, Cs2CaseSimulatorModule.RarityName(sk.Rarity), 12.5f, rCol,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                    new Vector2(0, 1), new Vector2(1, 1), new Vector2(224, -34), new Vector2(-12, -10));

                UiTheme.CreateText("DropName", revealBox.transform, $"{stTag}{sk.WeaponName} | {sk.SkinName}", 17.5f, Color.white,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Bold, true,
                    new Vector2(0, 1), new Vector2(1, 1), new Vector2(224, -78), new Vector2(-12, -36));

                string profitStr = _activeUnbox.NetProfitUsd >= 0 ? $"<color=#2FD07C>+${_activeUnbox.NetProfitUsd:N0}</color>" : $"<color=#F43F5E>-${Math.Abs(_activeUnbox.NetProfitUsd):N0}</color>";
                UiTheme.CreateText("DropMeta", revealBox.transform,
                    $"磨损：<b>{_activeUnbox.FloatValue:0.0000}</b> · {_activeUnbox.WearLabel}\n" +
                    $"估值：<b><color=#F5B841>${_activeUnbox.MarketValueUsd:N0}</color></b> | 盈亏：{profitStr}\n" +
                    $"峰值观众 {_activeUnbox.ViewerPeak:N0} · PR <color=#2FD07C>+{_activeUnbox.PrGain}</color> · 零 VRS",
                    12.5f, UiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(224, 12), new Vector2(-12, -84));
            }
            else
            {
                UiTheme.CreateText("IdleHint", revealBox.transform,
                    _reelAnimating
                        ? "转盘高速旋转中... 直播间观众正在屏息等待指针停下！"
                        : "点击上方「开一发」或「五连豪赌」启动 CS2 横滚转盘开箱模拟器！\n支持真实 CS2 掉率、StatTrak 暗金计数、5 档磨损度与实时观众弹幕/打赏反应。",
                    13.5f, UiTheme.TextSecondary, TextAlignmentOptions.Center, FontStyles.Normal, true,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(18, 12), new Vector2(-18, -12));
            }

            // Middle Column: Live Audience Reactions & Gift Chat Box
            var chatBox = UiTheme.CreatePanel("AudienceFeedCard", body, UiTheme.BgPanel,
                new Vector2(0.40f, 0), new Vector2(0.74f, 1), new Vector2(6, 0), new Vector2(-6, -344), rounded: true);
            UiTheme.AddBorderOutline(chatBox.gameObject, UiTheme.BorderSubtle);

            UiTheme.CreateText("ChatTitle", chatBox.transform, "直播间观众实时反应 & 礼物播报", 13.5f, UiTheme.AccentCyan,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -34), new Vector2(-14, -6));

            UiTheme.CreateVerticalScroll("AudFeedScroll", chatBox.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(8, 8), new Vector2(-8, -38), out var cList, spacing: 5f, pad: 3);

            if (Cs2CaseSimulatorModule.LiveAudienceFeed.Count == 0)
            {
                var empty = UiTheme.CreatePanel("EmptyChat", cList, UiTheme.BgInset, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.SetRowHeight(empty.gameObject, 54f);
                UiTheme.CreateText("T", empty.transform, "开一发箱子即可看到水友实时反应、擦肩尖叫与礼物打赏！", 12f, UiTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal, true);
            }
            else
            {
                for (int i = 0; i < Cs2CaseSimulatorModule.LiveAudienceFeed.Count; i++)
                {
                    var msg = Cs2CaseSimulatorModule.LiveAudienceFeed[i];
                    var row = UiTheme.CreatePanel($"AF_{i}", cList, UiTheme.BgInset, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                    int lines = Math.Max(1, (msg.Message.Length / 26) + 1);
                    UiTheme.SetRowHeight(row.gameObject, Math.Max(36f, 18f + lines * 18f));
                    string hex = ColorUtility.ToHtmlStringRGB(msg.Color);
                    UiTheme.CreateText("T", row.transform,
                        $"<color=#{hex}><b>[{msg.Author}]</b></color> {msg.Message}",
                        12f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true,
                        new Vector2(0, 0), new Vector2(1, 1), new Vector2(10, 4), new Vector2(-10, -4));
                }
            }
            UiTheme.ForceRebuildLayout(cList);

            // Right Column: Recent Highlights Shelf
            var histBox = UiTheme.CreatePanel("HighlightsCard", body, UiTheme.BgPanel,
                new Vector2(0.74f, 0), new Vector2(1f, 1), new Vector2(6, 0), new Vector2(0, -344), rounded: true);
            UiTheme.AddBorderOutline(histBox.gameObject, UiTheme.BorderSubtle);

            UiTheme.CreateText("HistTitle", histBox.transform, "本次出货收藏", 13.5f, UiTheme.Gold,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -34), new Vector2(-14, -6));

            UiTheme.CreateVerticalScroll("HistScroll", histBox.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(8, 8), new Vector2(-8, -38), out var hList, spacing: 5f, pad: 3);

            if (Cs2CaseSimulatorModule.RecentHighlights.Count == 0)
            {
                var empty = UiTheme.CreatePanel("Empty", hList, UiTheme.BgInset, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.SetRowHeight(empty.gameObject, 48f);
                UiTheme.CreateText("T", empty.transform, "祝你第一发直接出金！", 12.5f, UiTheme.TextMuted, TextAlignmentOptions.Center);
            }
            else
            {
                for (int i = 0; i < Cs2CaseSimulatorModule.RecentHighlights.Count; i++)
                {
                    var rec = Cs2CaseSimulatorModule.RecentHighlights[i];
                    Color rc = Cs2CaseSimulatorModule.RarityColor(rec.Skin.Rarity);
                    var row = UiTheme.CreatePanel($"H_{i}", hList, UiTheme.BgInset, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                    UiTheme.SetRowHeight(row.gameObject, 38f);

                    var strip = UiTheme.CreatePanel("S", row.transform, rc, new Vector2(0, 0), new Vector2(0, 1), new Vector2(2, 4), new Vector2(6, -4), rounded: false);
                    strip.raycastTarget = false;

                    string st = rec.IsStatTrak ? "ST " : "";
                    UiTheme.CreateText("L", row.transform, $"{st}{rec.Skin.WeaponName} | {rec.Skin.SkinName}", 12f,
                        rec.Skin.Rarity >= Cs2Rarity.Covert ? rc : UiTheme.TextPrimary,
                        TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                        new Vector2(0, 0), new Vector2(0.72f, 1), new Vector2(12, 0), Vector2.zero);

                    UiTheme.CreateText("R", row.transform, $"${rec.MarketValueUsd:N0}", 12f, UiTheme.Gold,
                        TextAlignmentOptions.MidlineRight, FontStyles.Bold, false,
                        new Vector2(0.72f, 0), new Vector2(1, 1), Vector2.zero, new Vector2(-10, 0));
                }
            }
            UiTheme.ForceRebuildLayout(hList);
        }

        private void TriggerCaseSpin(Cs2CaseDef caseDef, string hostNick, int count)
        {
            Cs2UnboxResult best = null;
            for (int i = 0; i < count; i++)
            {
                var r = Cs2CaseSimulatorModule.RollAndSettle(caseDef, hostNick, settleToCareer: true);
                if (best == null || r.Skin.Rarity > best.Skin.Rarity || (r.Skin.Rarity == best.Skin.Rarity && r.MarketValueUsd > best.MarketValueUsd))
                    best = r;
            }
            _activeUnbox = best;
            if (_instantCaseOpen || count > 1)
            {
                _reelAnimating = false;
                _reelRevealed = true;
                SelectTab(1);
                if (best != null)
                {
                    for (int i = 0; i < best.Danmaku.Count; i++)
                        _pendingBullets.Enqueue(best.Danmaku[i]);
                    Cs2CaseSimulatorModule.TryRequestAiCaseReaction(best, hostNick, aiBullets =>
                    {
                        if (!IsOpen || _activeTab != 1 || _liveSubMode != 0) return;
                        SelectTab(1);
                        for (int i = 0; i < aiBullets.Count; i++)
                            _pendingBullets.Enqueue(aiBullets[i]);
                    });
                }
            }
            else
            {
                _reelRevealed = false;
                _reelAnimating = false;
                SelectTab(1);

                const float stride = 144f;
                const float tileW = 136f;
                float jitter = UnityEngine.Random.Range(-42f, 42f);
                _reelStartX = -(4f * stride + tileW * 0.5f);
                _reelTargetX = -(Cs2CaseSimulatorModule.WinningSlot * stride + tileW * 0.5f) + jitter;
                _reelElapsed = 0f;
                _reelAnimating = true;
                if (_caseReelStrip != null)
                    _caseReelStrip.anchoredPosition = new Vector2(_reelStartX, 0f);

                _pendingBullets.Enqueue(("来了来了！全屏刷出金！！", UiTheme.Gold));
                _pendingBullets.Enqueue(("指针千万别滑过去啊！", Color.white));
            }
        }

        // ---------------------------------------------------------------------
        // MODE 1: LIVE TALK SHOW (AUTO SIMULATION + RESERVED AI API FREE CHAT)
        // ---------------------------------------------------------------------
        private void BuildTalkShowSubTab(Transform body, List<DataPlayer> players)
        {
            var host = GetPrimarySelectedPlayer();
            string hostNick = host?.Nick ?? "队长";

            // Left Column (36%): Host picker + Topics + Auto Simulate + Reserved AI API settings
            var left = UiTheme.CreatePanel("TalkLeft", body, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(0.36f, 1), Vector2.zero, new Vector2(-8, 0), rounded: true);
            UiTheme.AddBorderOutline(left.gameObject, UiTheme.BorderSubtle);

            UiTheme.CreateText("T1", left.transform, "1. 选择出镜主播选手", 13.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -34), new Vector2(-14, -8));

            int pShow = Math.Min(players.Count, 5);
            float pw = pShow > 0 ? 1f / pShow : 1f;
            for (int i = 0; i < pShow; i++)
            {
                var p = players[i];
                bool sel = host != null && p.Id == host.Id;
                string pid = p.Id;
                UiTheme.CreateButton($"THost_{i}", left.transform, p.Nick, 12f,
                    sel ? UiTheme.GetPrimaryAccent() : UiTheme.BgInset,
                    sel ? Color.white : UiTheme.TextSecondary,
                    () =>
                    {
                        _selectedStreamPlayerIds.Clear();
                        _selectedStreamPlayerIds.Add(pid);
                        SelectTab(1);
                    },
                    new Vector2(i * pw, 1), new Vector2((i + 1) * pw, 1),
                    new Vector2(i == 0 ? 14 : 3, -72), new Vector2(i == pShow - 1 ? -14 : -3, -38), pill: true);
            }

            UiTheme.CreateText("T2", left.transform, "2. 选择杂谈话题（自动模拟零配置即玩）", 13.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -106), new Vector2(-14, -80));

            for (int i = 0; i < LiveTalkShowModule.Topics.Length; i++)
            {
                int idx = i;
                bool sel = _selectedTalkTopicIdx == idx;
                float topY = -112f - i * 38f;
                UiTheme.CreateButton($"Topic_{i}", left.transform, LiveTalkShowModule.Topics[i], 12.5f,
                    sel ? UiTheme.AccentIndigo : UiTheme.BgInset,
                    sel ? Color.white : UiTheme.TextSecondary,
                    () => { _selectedTalkTopicIdx = idx; SelectTab(1); },
                    new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, topY - 32f), new Vector2(-14, topY), pill: true);
            }

            UiTheme.CreateButton("AutoTalkBtn", left.transform,
                $"[开播] 开始自动杂谈直播（{hostNick}）", 14f, UiTheme.GetPrimaryAccent(), Color.white,
                () =>
                {
                    var res = LiveTalkShowModule.RunAutoTalkShow(host, _selectedTalkTopicIdx);
                    SelectTab(1);
                    for (int i = 0; i < res.Danmaku.Count; i++)
                        _pendingBullets.Enqueue(res.Danmaku[i]);
                },
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -396), new Vector2(-14, -350), pill: true);

            // Unified AI Ecosystem shortcut button
            bool aiOn = AiEcosystemEngine.CanUseAi(AiRole.PlayerVoice, isAutoTrigger: false);
            UiTheme.CreateButton("OpenAiEcoBtn", left.transform,
                aiOn
                    ? $"[AI 已接入] {MatchCenterConfig.TalkAiModel.Value} · 点此进入 AI 生态配置"
                    : "[AI 设置] 配置 OpenAI / DeepSeek / Ollama 与接入深度",
                12f, aiOn ? new Color(0.14f, 0.45f, 0.36f, 0.95f) : UiTheme.BgCard, Color.white,
                () => SelectTab(5),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -442), new Vector2(-14, -408), pill: true);

            var infoBox = UiTheme.CreatePanel("TalkInfo", left.transform, UiTheme.BgInset,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 14), new Vector2(-14, -454), rounded: true);
            UiTheme.CreateText("Inf", infoBox.transform,
                "• 自动杂谈：一键模拟多轮水友 Q&A、弹幕互动与随机爆梗切片，零 VRS、稳涨 PR 与礼物打赏。\n" +
                "• 先定后果再写文案：右侧发送自由提问后，AI（或本地引擎）会先裁定本次回应带来的 PR / 礼物 / 士气 / 热度后果，再由选手说出自然回复与 4 条实时水友弹幕！",
                12.5f, UiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 10), new Vector2(-12, -10));

            // Right Column (64%): Live Viewer Banner + Danmaku Stage + Live Chat Transcript + Free Chat Input Bar
            var right = UiTheme.CreatePanel("TalkRight", body, UiTheme.BgPanel,
                new Vector2(0.36f, 0), new Vector2(1, 1), new Vector2(8, 0), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(right.gameObject, UiTheme.BorderSubtle);

            // Top danmaku stream monitor (116px tall) with live viewer count & gift telemetry
            var dStage = UiTheme.CreatePanel("TalkDanmaku", right.transform, new Color(0.045f, 0.050f, 0.165f, 1f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -126), new Vector2(-14, -12), rounded: true);
            dStage.gameObject.AddComponent<RectMask2D>();
            UiTheme.AddBorderOutline(dStage.gameObject, UiTheme.BorderSubtle);
            _danmakuStage = dStage.rectTransform;

            UiTheme.CreateText("TalkLiveTop", dStage.transform,
                $"<color=#F43F5E>● LIVE</color>  主播：<b>{hostNick}</b>  ·  在线观众 <b>{LiveTalkShowModule.LiveViewers:N0}</b>  ·  热度 <b>{LiveTalkShowModule.SessionHype}%</b>  ·  本场打赏 <color=#2FD07C>+${LiveTalkShowModule.SessionGifts:N0}</color>",
                12.5f, UiTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(12, -26), new Vector2(-12, -6));

            string statusMsg = !string.IsNullOrEmpty(LiveTalkShowModule.LastAiStatus)
                ? LiveTalkShowModule.LastAiStatus
                : (aiOn ? $"● AI 选手已就绪（{MatchCenterConfig.TalkAiModel.Value}）· 下方发送弹幕触发先定后果再回复" : "● 本地互动模式就绪 · 下方可直接发送水友问题与选手互动");
            UiTheme.CreateText("TalkStat", dStage.transform, statusMsg, 12f, UiTheme.TextSecondary,
                TextAlignmentOptions.BottomLeft, FontStyles.Normal, false,
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(12, 6), new Vector2(-12, 26));

            // Transcript scroll area
            UiTheme.CreateVerticalScroll("TalkTranscript", right.transform,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 68), new Vector2(-14, -134), out var tList, spacing: 8f, pad: 6);

            if (LiveTalkShowModule.Transcript.Count == 0)
            {
                var empty = UiTheme.CreatePanel("TEmpty", tList, UiTheme.BgInset, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.SetRowHeight(empty.gameObject, 64f);
                UiTheme.CreateText("L", empty.transform, "点击左侧「开始自动杂谈直播」，或在下方输入框直接发弹幕和选手聊天！", 13.5f, UiTheme.TextMuted, TextAlignmentOptions.Center);
            }
            else
            {
                for (int i = 0; i < LiveTalkShowModule.Transcript.Count; i++)
                {
                    var line = LiveTalkShowModule.Transcript[i];
                    Color rowBg = line.IsSystem ? UiTheme.BgHeaderBand : (line.IsPlayer ? new Color(0.13f, 0.15f, 0.44f, 0.96f) : UiTheme.BgInset);
                    var row = UiTheme.CreatePanel($"TL_{i}", tList, rowBg, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                    bool hasDelta = !string.IsNullOrEmpty(line.DeltaBadges);
                    int approxLines = Math.Max(1, (line.Text.Length / 42) + 1) + (hasDelta ? 1 : 0);
                    UiTheme.SetRowHeight(row.gameObject, Math.Max(46f, 26f + approxLines * 20f));

                    string badge = line.IsAiGenerated ? " <color=#2FD07C>[AI]</color>" : "";
                    string deltaLine = hasDelta ? $"\n<size=11.5><color=#2FD07C>[后果裁决] {line.DeltaBadges}</color></size>" : "";
                    Color spkCol = line.IsSystem ? UiTheme.Gold : (line.IsPlayer ? UiTheme.AccentCyan : UiTheme.TextSecondary);
                    UiTheme.CreateText("Txt", row.transform, $"<b><color=#{ColorUtility.ToHtmlStringRGB(spkCol)}>{line.Speaker}{badge}</color></b>：{line.Text}{deltaLine}",
                        13.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true,
                        new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 6), new Vector2(-14, -6));
                }
            }
            UiTheme.ForceRebuildLayout(tList);

            // Bottom free-chat input bar
            _talkPromptInput = UiTheme.CreateInputField("TalkInput", right.transform,
                aiOn ? $"向 {hostNick} 发送自由对话（AI 先定后果再实时回复）..." : $"输入水友弹幕/问题与 {hostNick} 互动（可在 AI 生态配置接入真实大模型）...",
                _talkPromptDraft ?? "", 13.5f, new Vector2(0, 0), new Vector2(1, 0), new Vector2(14, 14), new Vector2(-146, 56));

            var sendBtn = UiTheme.CreateButton("TalkSendBtn", right.transform,
                LiveTalkShowModule.IsAiBusy ? "生成中..." : (aiOn ? "发送 (AI)" : "发送互动"),
                13.5f, LiveTalkShowModule.IsAiBusy ? UiTheme.BgInset : UiTheme.GetPrimaryAccent(), Color.white,
                () =>
                {
                    if (LiveTalkShowModule.IsAiBusy) return;
                    string msg = _talkPromptInput?.text;
                    if (string.IsNullOrWhiteSpace(msg)) return;
                    _talkPromptDraft = "";
                    _talkPromptInput = null;
                    if (LiveTalkShowModule.SendFreeChat(host, msg, bullets =>
                    {
                        if (!NativeShellIntegration.IsInCareerScene() || !IsOpen || _activeTab != 1 || _liveSubMode != 1) return;
                        SelectTab(1);
                        if (bullets != null)
                            for (int i = 0; i < bullets.Count; i++)
                                _pendingBullets.Enqueue(bullets[i]);
                    }))
                    {
                        if (LiveTalkShowModule.IsAiBusy)
                        {
                            SelectTab(1);
                            _pendingBullets.Enqueue(($"[水友] {msg.Trim()}", UiTheme.AccentCyan));
                        }
                    }
                },
                new Vector2(1, 0), new Vector2(1, 0), new Vector2(-136, 14), new Vector2(-14, 56), pill: true);
            sendBtn.interactable = !LiveTalkShowModule.IsAiBusy;
        }

        // ---------------------------------------------------------------------
        // MODE 2: LIVE LADDER STREAM — REAL IN-GAME BO1 MATCH VS 1-2★ CS2 PUG TEAM
        // ---------------------------------------------------------------------
        private void BuildRealLadderSubTab(Transform body, List<DataPlayer> players)
        {
            var left = UiTheme.CreatePanel("LadderLeft", body, UiTheme.BgPanel,
                new Vector2(0, 0), new Vector2(0.41f, 1), Vector2.zero, new Vector2(-8, 0), rounded: true);
            UiTheme.AddBorderOutline(left.gameObject, UiTheme.BorderSubtle);

            var mainIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var ms = GlobalValues.DataTeam?.MainSquad;
                if (ms != null)
                    for (int i = 0; i < ms.Count; i++)
                        mainIds.Add(ms.get_Item(i));
            }
            catch { }

            int pickedCnt = players.Count(p => _selectedStreamPlayerIds.Contains(p.Id));
            UiTheme.CreateText("LTitle", left.transform,
                $"1. 选择实际出战选手（已选 {pickedCnt}/5 人 · 不足 5 人自动匹配路人队友）", 13f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -36), new Vector2(-14, -8));

            UiTheme.CreateVerticalScroll("LadderPlayerScroll", left.transform,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(12, -238), new Vector2(-12, -42), out var pList, spacing: 5f, pad: 4);

            foreach (var p in players)
            {
                bool picked = _selectedStreamPlayerIds.Contains(p.Id);
                bool streamedToday = ProLifeEngine.HasStreamedToday(p.Id);
                string squadTag = mainIds.Contains(p.Id) ? "<color=#38BDF8>[首发]</color>" : "<color=#9896B8>[替补]</color>";
                string doneTag = streamedToday ? " <color=#F59E0B>[今日已播]</color>" : "";

                var row = UiTheme.CreatePanel("LPick_" + p.Id, pList, picked ? UiTheme.AccentIndigo : UiTheme.BgInset,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.SetRowHeight(row.gameObject, 38f);

                var btn = row.gameObject.AddComponent<Button>();
                btn.targetGraphic = row;
                string pid = p.Id;
                UiTheme.BindButtonClick(btn, () =>
                {
                    if (_selectedStreamPlayerIds.Contains(pid))
                    {
                        if (_selectedStreamPlayerIds.Count > 1)
                        {
                            _selectedStreamPlayerIds.Remove(pid);
                            _ladderLaunchNotice = "";
                        }
                    }
                    else
                    {
                        if (_selectedStreamPlayerIds.Count >= 5)
                        {
                            _ladderLaunchNotice = "每场天梯最多选择 5 名俱乐部选手出战，请先取消 1 名再切换。";
                        }
                        else
                        {
                            _selectedStreamPlayerIds.Add(pid);
                            _ladderLaunchNotice = "";
                        }
                    }
                    SelectTab(1);
                }, "LadderPick_" + pid);

                UiTheme.CreateText("Lbl", row.transform,
                    $"{(picked ? "[已选] " : "[  ] ")}{squadTag} <b>{p.Nick}</b>  PR {p._prRating} · Form {p.Form}{doneTag}",
                    12.5f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(10, 0), new Vector2(-10, 0));
            }
            UiTheme.ForceRebuildLayout(pList);

            UiTheme.CreateButton("AllFiveBtn", left.transform, "全队五排车队上播", 12.5f, UiTheme.BgCard, UiTheme.AccentCyan,
                () =>
                {
                    _selectedStreamPlayerIds.Clear();
                    foreach (var p in players.Take(5)) _selectedStreamPlayerIds.Add(p.Id);
                    _ladderLaunchNotice = "";
                    SelectTab(1);
                },
                new Vector2(0, 1), new Vector2(0.5f, 1), new Vector2(14, -276), new Vector2(-4, -244), pill: true);

            UiTheme.CreateButton("SoloOneBtn", left.transform, "单排（仅留 1 人 + 4 路人）", 12f, UiTheme.BgCard, UiTheme.TextSecondary,
                () =>
                {
                    var keep = players.FirstOrDefault(p => _selectedStreamPlayerIds.Contains(p.Id)) ?? players.FirstOrDefault();
                    _selectedStreamPlayerIds.Clear();
                    if (keep != null) _selectedStreamPlayerIds.Add(keep.Id);
                    _ladderLaunchNotice = "";
                    SelectTab(1);
                },
                new Vector2(0.5f, 1), new Vector2(1, 1), new Vector2(4, -276), new Vector2(-14, -244), pill: true);

            // 2. Real CS2 Ladder Queue Selector (Premier 25k+ vs FACEIT Lvl 10) with Emblem Preview
            UiTheme.CreateText("QTitle", left.transform, "2. 选择高分 CS2 匹配池（1-2★ 路人 + 概率撞车现役职业哥）", 13f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -310), new Vector2(-14, -284));

            BuildQueueOptionCard(left.transform, LadderQueueType.Cs2Premier25k,
                "CS2 Premier 优先模式 · 25,000+",
                "红/金分段徽章 · 1-2★ 高分路人 · 概率撞车其他战队职业选手",
                LadderPugMatchModule.GetPremierBadgeSprite(false), -316f);

            BuildQueueOptionCard(left.transform, LadderQueueType.FaceitLevel10,
                "FACEIT Level 10 车队 · 3000 ELO",
                "FACEIT 10 级橙环 · 高分五排车队 · 概率撞车职业单排/双排",
                LadderPugMatchModule.GetFaceitLevel10Sprite(), -392f);

            var chosenPlayers = players.Where(p => _selectedStreamPlayerIds.Contains(p.Id)).Take(5).ToList();
            int fillCount = Math.Max(0, 5 - chosenPlayers.Count);
            string lineupPreview = chosenPlayers.Count == 5
                ? $"实际出战五人：{string.Join(" / ", chosenPlayers.Select(x => x.Nick))}"
                : $"实际出战：{string.Join(" / ", chosenPlayers.Select(x => x.Nick))} + {fillCount} 名随机 1-2★ 路人队友";

            UiTheme.CreateText("LineupPrev", left.transform, lineupPreview, 12f, UiTheme.AccentCyan,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -490), new Vector2(-14, -466));

            // Primary CTA: LAUNCH REAL IN-GAME MATCH!
            UiTheme.CreateButton("LaunchRealLadderBtn", left.transform,
                $"[开战] 按以上阵容进入真实比赛 (BO1 / 零 VRS)", 13.5f, UiTheme.GetPrimaryAccent(), Color.white,
                () =>
                {
                    if (!LadderPugMatchModule.LaunchRealLadderMatch(_selectedLadderQueue, chosenPlayers, out string err))
                    {
                        _ladderLaunchNotice = err ?? "无法进入比赛。";
                        SelectTab(1);
                    }
                },
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -544), new Vector2(-14, -494), pill: true);

            // Secondary button: Fast Text-Sim Fallback (no 3D scene load)
            UiTheme.CreateButton("QuickSimLadderBtn", left.transform,
                "[快播] 快速弹幕模拟天梯（不切比赛场景，适合快速刷 PR）", 12.5f, UiTheme.BgCard, UiTheme.TextSecondary,
                () =>
                {
                    if (chosenPlayers.Count == 0) return;
                    _activeStream = ProLifeEngine.RunLadderStream(chosenPlayers, _selectedPlatform, _selectedHours);
                    SelectTab(1);
                    StartStreamPlayback(_activeStream);
                },
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -588), new Vector2(-14, -552), pill: true);

            if (!string.IsNullOrEmpty(_ladderLaunchNotice))
            {
                UiTheme.CreateText("ErrNote", left.transform, _ladderLaunchNotice, 12f, UiTheme.LossRed,
                    TextAlignmentOptions.TopLeft, FontStyles.Bold, true,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 6), new Vector2(-14, -594));
            }

            // Right Column (59%): Broadcast Monitor + Real Match Info & Settlement
            var right = UiTheme.CreatePanel("LadderRight", body, UiTheme.BgPanel,
                new Vector2(0.41f, 0), new Vector2(1, 1), new Vector2(8, 0), Vector2.zero, rounded: true);
            UiTheme.AddBorderOutline(right.gameObject, UiTheme.BorderSubtle);

            var topStrip = UiTheme.CreatePanel("LiveStrip", right.transform, UiTheme.BgInset,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -52), new Vector2(-14, -12), rounded: true);
            _streamHeaderTxt = UiTheme.CreateText("LiveHdr", topStrip.transform,
                _activeStream != null
                    ? $"<color=#22C55E>● 快速模拟结算</color>   【{_activeStream.PlatformName}】 {string.Join(" / ", _activeStream.PlayerNicks)}  ·  {_activeStream.MapName}  |  峰值观众 {_activeStream.PeakViewers:N0}"
                    : "<color=#F59E0B>● 实战天梯就绪</color>   点击左侧「进入真实比赛」即可直接载入游戏内 BO1 对局对阵 1-2★ 路人队",
                13.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 0), new Vector2(-16, 0));

            var stage = UiTheme.CreatePanel("DanmakuStage", right.transform, new Color(0.045f, 0.050f, 0.165f, 1f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -330), new Vector2(-14, -62), rounded: true);
            stage.gameObject.AddComponent<RectMask2D>();
            UiTheme.AddBorderOutline(stage.gameObject, UiTheme.BorderSubtle);
            _danmakuStage = stage.rectTransform;

            _streamScoreTxt = UiTheme.CreateText("LiveScore", stage.transform,
                _activeStream != null
                    ? $"{_activeStream.MapName}   <b>{_activeStream.OurScore} : {_activeStream.EnemyScore}</b>   （零 VRS）"
                    : "CS2 天梯实战直播间\n<size=14>真实进入游戏比赛引擎 · 对阵临时 1-2★ 高分路人五排</size>",
                20f, new Color(0.95f, 0.96f, 1f, 0.34f), TextAlignmentOptions.Center, FontStyles.Bold, true);

            var summaryBox = UiTheme.CreatePanel("StreamSummary", right.transform, UiTheme.BgInset,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 14), new Vector2(-14, -342), rounded: true);
            UiTheme.AddBorderOutline(summaryBox.gameObject, UiTheme.BorderSubtle);

            UiTheme.CreateText("SumTitle", summaryBox.transform, "天梯实战机制与结算播报", 14.5f, UiTheme.AccentCyan,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -36), new Vector2(-16, -8));

            string bodyText;
            if (!string.IsNullOrEmpty(LadderPugMatchModule.LastMatchSettlementNotice))
                bodyText = $"<color=#2FD07C><b>{LadderPugMatchModule.LastMatchSettlementNotice}</b></color>\n\n" + BuildRealLadderRulesText();
            else if (_activeStream != null)
                bodyText = string.Join("\n", _activeStream.TickerLines);
            else
                bodyText = BuildRealLadderRulesText();

            _streamSummaryTxt = UiTheme.CreateText("SumBody", summaryBox.transform, bodyText,
                13.5f, UiTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Normal, true,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(16, 14), new Vector2(-16, -42));
        }

        private void BuildQueueOptionCard(Transform parent, LadderQueueType queueType, string title, string sub, Sprite emblem, float topY)
        {
            bool sel = _selectedLadderQueue == queueType;
            var card = UiTheme.CreatePanel($"Queue_{queueType}", parent,
                sel ? new Color(0.145f, 0.165f, 0.480f, 0.98f) : UiTheme.BgInset,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, topY - 68f), new Vector2(-14, topY), rounded: true);
            card.raycastTarget = true;
            UiTheme.AddBorderOutline(card.gameObject, sel ? UiTheme.GetPrimaryAccent() : UiTheme.BorderSubtle);

            var btn = card.gameObject.AddComponent<Button>();
            btn.targetGraphic = card;
            btn.transition = Selectable.Transition.None;
            UiTheme.BindButtonClick(btn, () => { _selectedLadderQueue = queueType; SelectTab(1); }, $"Queue_{queueType}");

            var icGo = UiTheme.CreateRect("Emblem", card.transform,
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(12, -24), new Vector2(60, 24));
            var img = icGo.AddComponent<Image>();
            img.sprite = emblem;
            img.preserveAspect = true;
            img.raycastTarget = false;

            UiTheme.CreateText("T", card.transform, title, 13.5f, Color.white,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 0.48f), new Vector2(1, 1), new Vector2(72, 0), new Vector2(-12, -6));
            UiTheme.CreateText("S", card.transform, sub, 11.5f, UiTheme.TextSecondary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                new Vector2(0, 0), new Vector2(1, 0.50f), new Vector2(72, 6), new Vector2(-12, 0));
        }

        private static string BuildRealLadderRulesText() =>
            "• <b>真实进比赛 + 实况弹幕浮层</b>：直接调用 3D 比赛引擎进入 BO1 实战，并自动在顶部挂载实时滚动弹幕与在线观众人数浮层（右上角可一键开关，支持接入 AI 观众根据场上击杀/残局/比分动态发弹幕）。\n" +
            "• <b>校准后的真 1-2★ 高分路人对手</b>：按游戏真实 1-20 属性刻度生成（枪法 5.6–8.0 / 道具战术配合 3.0–5.2，对比 5★ 职业哥 16–20），采用真实 CS2 命名与 Premier/FACEIT 徽章，绝不再出现路人暴打职业哥。\n" +
            "• <b>赛后自动结算与彻底清理</b>：打完返回生涯自动结算观众峰值、礼物打赏与 PR 涨幅（<b>零 VRS 变动</b>，同一天多次开播掉状态），立即删除临时路人队与临时假人，绝不污染存档！";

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
            float stageW = Math.Max(520f, _danmakuStage.rect.width);
            float stageH = _danmakuStage.rect.height > 48f ? _danmakuStage.rect.height : 130f;
            int lanes = Math.Clamp((int)((stageH - 20f) / 30f), 2, 6);
            int lane = _nextLane++ % lanes;
            float y = -20f - lane * ((stageH - 36f) / lanes);

            var go = new GameObject("Bullet");
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(_danmakuStage, false);
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 0.5f);
            float estWidth = Math.Clamp(text.Length * 18f + 40f, 180f, 680f);
            rt.sizeDelta = new Vector2(estWidth, 32f);
            rt.anchoredPosition = new Vector2(stageW + 20f, y);

            var tmp = go.AddComponent<TextMeshProUGUI>();
            var font = UiTheme.GetFont();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = 15.5f;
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
                () => { _lastActivityOutcome = ProLifeEngine.RunCharityShowmatch(); SelectTab(3); });

            int sCd = Math.Max(0, 10 - LifeStateStore.DaysSince(st.LastShowmatchDate, today));
            string sDesc = "受邀参加主播/退役名宿全明星整活表演赛（全员大狙、混编赛、让枪娱乐局等）。\n\n" +
                           "· VRS 变动：0（无排位影响）\n" +
                           "· 出场费收益：约 $8,000 - $18,000（按俱乐部 VRS 知名度浮动）\n" +
                           "· PR 收益：全队 +2 ~ +4\n" +
                           "· 代价：轻度体能消耗（全队 Form -1）\n" +
                           "· 冷却周期：每 10 天一次";
            BuildActivityCard(cardsRow.transform, 1, "主播 & 名宿跨界娱乐赛", sDesc, UiTheme.AccentIndigo,
                sCd > 0 ? $"冷却中（还剩 {sCd} 天）" : "接受跨界表演赛邀请", sCd == 0,
                () => { _lastActivityOutcome = ProLifeEngine.RunCelebrityShowmatch(); SelectTab(3); });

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
                UiTheme.BindButtonClick(b, () => { _selectedDuelPlayerId = pid; SelectTab(3); }, "DuelPick_" + pid);

                UiTheme.CreateText("L", row.transform,
                    $"{(isSel ? "▸ " : "")}<b>{p.Nick}</b>   Form {p.Form} · PR {p._prRating}",
                    13f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                    new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 0), new Vector2(-10, 0));
            }
            UiTheme.ForceRebuildLayout(list);

            bool canRun = cooldown == 0 && selected != null;
            var btn = UiTheme.CreateButton("RunDuel", card.transform,
                cooldown > 0 ? $"冷却中（还剩 {cooldown} 天）" : $"派出 {selected?.Nick ?? "选手"} 打 1v1",
                14f, canRun ? UiTheme.AccentCrimson : UiTheme.BgInset, canRun ? Color.white : UiTheme.TextMuted,
                () => { _lastActivityOutcome = ProLifeEngine.RunOneVOneDuel(selected); SelectTab(3); },
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(18, 16), new Vector2(-18, 60), pill: true);
            btn.interactable = canRun;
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
