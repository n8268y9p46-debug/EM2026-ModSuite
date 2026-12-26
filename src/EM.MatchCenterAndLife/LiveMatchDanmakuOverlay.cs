using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// Click-through real-time scrolling danmaku and live viewer HUD mounted automatically inside
    /// the 3D match simulation scene (SimulationMod). Observes real kills, headshots, 3K/4K/ACE
    /// multi-kills, 1vN clutches, bomb plants, and round scores with zero Harmony hooks on SimMod,
    /// and optionally feeds milestone match moments to AiEcosystemEngine (AiRole.Audience).
    /// </summary>
    internal static class LiveMatchDanmakuOverlay
    {
        private sealed class LiveBullet
        {
            public RectTransform Rt;
            public TextMeshProUGUI Label;
            public float Speed;
            public float Width;
        }

        private static readonly System.Random _rng = new();

        private static SimulationMod _simMod;
        private static float _findTimer;
        private static float _pollTimer;
        private static float _spawnTimer;
        private static float _aiCooldownTimer;

        private static GameObject _canvasGo;
        private static RectTransform _stageRt;
        private static TextMeshProUGUI _hudPillText;
        private static Button _toggleBtn;
        private static bool _danmakuVisible = true;

        private static readonly List<LiveBullet> _activeBullets = new();
        private static readonly Stack<LiveBullet> _freeBullets = new();
        private static readonly Queue<(string Text, Color Color, bool Big)> _pendingBullets = new();
        private static int _nextLane;

        // Live match tracking state
        private static long _matchSessionSeq;
        private static string _trackedMapId = "";
        private static int _lastRoundCount = -1;
        private static int _scoreUs;
        private static int _scoreEnemy;
        private static int _ourTeamIdx;
        private static bool _lastBombPlanted;
        private static bool _clutchAnnouncedThisRound;
        private static int _liveViewers = 18500;
        private static readonly Dictionary<string, int> _lastKills = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> _lastHs = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> _announcedRoundMulti = new(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> _recentEventLog = new();

        public static bool IsInLiveSimulationScene => _simMod != null && !IsReplayOrTestSimulation(_simMod);

        private static bool IsReplayOrTestSimulation(SimulationMod sim)
        {
            if (sim == null) return true;
            try
            {
                if (sim.isTestMatch || sim.autoTestingMode) return true;
                if (sim.replayViewer != null && sim.replayViewer.gameObject != null && sim.replayViewer.gameObject.activeInHierarchy)
                    return true;
                if (sim.manager != null && sim.manager.ViewerOnly)
                    return true;
            }
            catch { }
            return false;
        }

        public static void Tick(float dt)
        {
            try
            {
                if (NativeShellIntegration.IsInCareerScene())
                {
                    if (_canvasGo != null || !ReferenceEquals(_simMod, null)) Teardown();
                    _findTimer = 0f;
                    return;
                }

                // The host uses simulation state even when the overlay is disabled.
                if (_simMod == null)
                {
                    if (_canvasGo != null) Teardown();
                    _findTimer -= dt;
                    if (_findTimer > 0f) return;
                    _findTimer = 0.75f;
                    var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                    if (scene.name == "MainMenu" || scene.name == "Intro") return;
                    _simMod = UnityEngine.Object.FindObjectOfType<SimulationMod>();
                }

                if (!IsInLiveSimulationScene || !MatchCenterConfig.EnableInMatchDanmaku.Value)
                {
                    if (_canvasGo != null) ClearOverlay();
                    return;
                }

                if (_canvasGo == null)
                {
                    ResetMatchTracking();
                    EnsureOverlayCanvas();
                }

                if (_aiCooldownTimer > 0f)
                    _aiCooldownTimer -= dt;

                _pollTimer -= dt;
                if (_pollTimer <= 0f)
                {
                    _pollTimer = 0.35f;
                    PollSimulationState();
                }

                AnimateBullets(dt);
            }
            catch
            {
                // Keep simulation scene completely safe even during scene transitions
            }
        }

        private static void ResetMatchTracking()
        {
            _matchSessionSeq++;
            _trackedMapId = "";
            _lastRoundCount = -1;
            _scoreUs = 0;
            _scoreEnemy = 0;
            _ourTeamIdx = 0;
            _lastBombPlanted = false;
            _clutchAnnouncedThisRound = false;
            _aiCooldownTimer = 6f;
            _lastKills.Clear();
            _lastHs.Clear();
            _announcedRoundMulti.Clear();
            _recentEventLog.Clear();
            _pendingBullets.Clear();
            _danmakuVisible = MatchCenterConfig.EnableDanmaku.Value;
            _liveViewers = LadderPugMatchModule.HasActivePugMatch ? 21400 + _rng.Next(1200, 6800) : 34000 + _rng.Next(4000, 18000);
        }

        private static void EnsureOverlayCanvas()
        {
            if (_canvasGo != null) return;

            _canvasGo = new GameObject("HullLiveMatchDanmakuCanvas");
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 520;

            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Only the tiny top-right toggle pill receives raycasts; danmaku bullets are 100% click-through
            _canvasGo.AddComponent<GraphicRaycaster>();

            // Upper-band click-through danmaku stage on its own sub-Canvas so moving bullets
            // never dirty or rebuild the LiveViewerPill (which has an Outline component).
            var stageGo = UiTheme.CreateRect("DanmakuStage", _canvasGo.transform,
                new Vector2(0.16f, 0.62f), new Vector2(0.84f, 0.89f), Vector2.zero, Vector2.zero);
            stageGo.AddComponent<Canvas>();
            stageGo.AddComponent<RectMask2D>();
            _stageRt = stageGo.GetComponent<RectTransform>();

            // Compact top-right LIVE viewer + toggle pill
            var pill = UiTheme.CreatePanel("LiveViewerPill", _canvasGo.transform, new Color(0.055f, 0.062f, 0.210f, 0.88f),
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-334f, -82f), new Vector2(-18f, -46f), rounded: true, pill: true);
            UiTheme.AddBorderOutline(pill.gameObject, new Color(0.79f, 0.21f, 0.31f, 0.85f), 1.1f);
            pill.raycastTarget = true;

            _hudPillText = UiTheme.CreateText("ViewerTxt", pill.transform,
                BuildHudPillLabel(), 13f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 0), new Vector2(-92, 0));

            _toggleBtn = UiTheme.CreateButton("ToggleDmBtn", pill.transform,
                _danmakuVisible ? "弹幕: 开" : "弹幕: 关", 12f,
                _danmakuVisible ? UiTheme.GetPrimaryAccent() : UiTheme.BgCard, Color.white,
                () =>
                {
                    _danmakuVisible = !_danmakuVisible;
                    if (!_danmakuVisible) ClearActiveBullets();
                    if (_toggleBtn != null)
                    {
                        var lbl = _toggleBtn.GetComponentInChildren<TextMeshProUGUI>();
                        if (lbl != null) lbl.text = _danmakuVisible ? "弹幕: 开" : "弹幕: 关";
                        var bg = _toggleBtn.GetComponent<Image>();
                        if (bg != null) bg.color = _danmakuVisible ? UiTheme.GetPrimaryAccent() : UiTheme.BgCard;
                    }
                },
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-86, -13), new Vector2(-6, 13), pill: true);
        }

        private static string BuildHudPillLabel()
        {
            string modeTag = LadderPugMatchModule.HasActivePugMatch ? "天梯直播" : "赛事直播";
            string aiTag = AiEcosystemEngine.CanUseAi(AiRole.Audience, isAutoTrigger: true) ? " [AI]" : "";
            return $"<color=#F43F5E>● {modeTag}</color>  观众 <b>{_liveViewers:N0}</b>{aiTag}";
        }

        private static void PollSimulationState()
        {
            if (_simMod == null) return;

            var teams = _simMod.teams;
            if (teams == null || teams.Length < 2) return;

            string myTeamId = _simMod.playerTeamId ?? GlobalValues.TeamId ?? "";
            _ourTeamIdx = (!string.IsNullOrEmpty(myTeamId) && string.Equals(teams[1]?.id, myTeamId, StringComparison.OrdinalIgnoreCase)) ? 1 : 0;
            int enemyIdx = 1 - _ourTeamIdx;

            var ourTeam = teams[_ourTeamIdx];
            var enemyTeam = teams[enemyIdx];
            string ourName = ourTeam?.name ?? "主队";
            string enemyName = enemyTeam?.name ?? "对手";

            // Update viewer count from native SimMod viewer estimator if higher/available
            try
            {
                int nativeViewers = _simMod.ViewersOfRoundOnTable();
                if (nativeViewers > 0)
                    _liveViewers = Math.Max(nativeViewers, LadderPugMatchModule.HasActivePugMatch ? _liveViewers : nativeViewers);
                else
                    _liveViewers = Math.Clamp(_liveViewers + _rng.Next(-180, 320), 6500, 260000);
            }
            catch { }

            if (_hudPillText != null)
            {
                string nextPill = BuildHudPillLabel();
                if (!string.Equals(_hudPillText.text, nextPill, StringComparison.Ordinal))
                    _hudPillText.text = nextPill;
            }

            // 1. Detect Map start / switch
            string mapId = "";
            try { mapId = _simMod.liveStats?.CurrentMap?.mapId ?? _simMod.ui?.mapNameTxt?.text ?? ""; } catch { }
            if (!string.IsNullOrEmpty(mapId) && !string.Equals(mapId, _trackedMapId, StringComparison.OrdinalIgnoreCase))
            {
                _trackedMapId = mapId;
                _lastRoundCount = 0;
                _lastKills.Clear();
                _lastHs.Clear();
                _announcedRoundMulti.Clear();
                string niceMap = mapId.Replace("de_", "", StringComparison.OrdinalIgnoreCase).ToUpperInvariant();
                if (LadderPugMatchModule.HasActivePugMatch)
                {
                    var cameos = LadderPugMatchModule.CurrentSession?.ProCameoNicks;
                    if (cameos != null && cameos.Count > 0)
                    {
                        string cameoStr = string.Join(" & ", cameos);
                        Enqueue($"卧槽！！高分天梯排到真职业哥 {cameoStr} 了！！({niceMap})", UiTheme.Gold, big: true);
                        Enqueue($"直播效果拉满！{ourName} 正面撞车 {cameoStr} 带队的 {enemyName}！", UiTheme.AccentCyan);
                        Enqueue("前排买好瓜子！看看今天谁能把对面职业哥打沉默哈哈", Color.white);
                    }
                    else
                    {
                        Enqueue($"天梯直播开打！{ourName} 排到高分路人队 {enemyName} ({niceMap})", UiTheme.Gold, big: true);
                        Enqueue("职业哥降维打击路人局，前排买好瓜子看戏！", Color.white);
                        Enqueue("对面居然是高分五排车队，别大意翻车哈哈", UiTheme.AccentCyan);
                    }
                }
                else
                {
                    Enqueue($"正赛转播开启：{ourName} vs {enemyName} · {niceMap}！", UiTheme.Gold, big: true);
                    Enqueue($"{ourName} 冲冲冲！这图必须拿下！", UiTheme.WinGreen);
                    Enqueue("前排打卡！直播间人数起飞了！", Color.white);
                }
                RecordRecentEvent($"地图 {niceMap} 开赛：{ourName} vs {enemyName}");
            }

            // 2. Detect live Kills, Headshots, 3K/4K/ACE Multi-kills & 1vN Clutches
            int ourAlive = 0;
            int enemyAlive = 0;
            string lastOurAliveNick = "";
            bool bigMilestoneThisTick = false;
            string milestoneDesc = "";

            ScanTeamPlayers(ourTeam, isOurTeam: true, ref ourAlive, ref lastOurAliveNick, ref bigMilestoneThisTick, ref milestoneDesc);
            string dummyNick = "";
            ScanTeamPlayers(enemyTeam, isOurTeam: false, ref enemyAlive, ref dummyNick, ref bigMilestoneThisTick, ref milestoneDesc);

            // Detect 1v2+ clutch moment
            if (!_clutchAnnouncedThisRound && ourAlive == 1 && enemyAlive >= 2 && !string.IsNullOrEmpty(lastOurAliveNick))
            {
                _clutchAnnouncedThisRound = true;
                _liveViewers += 1600;
                Enqueue($"1v{enemyAlive} 残局时刻！！{lastOurAliveNick} 顶住压力啊！！", UiTheme.Gold, big: true);
                Enqueue("屏住呼吸！能翻吗能翻吗？！", Color.white);
                RecordRecentEvent($"{lastOurAliveNick} 进入 1v{enemyAlive} 残局");
                if (enemyAlive >= 3)
                {
                    bigMilestoneThisTick = true;
                    milestoneDesc = $"{lastOurAliveNick} 正在打 1v{enemyAlive} 超级残局";
                }
            }

            // 3. Detect Bomb Plant (SiteDefinition: A=0, B=1, Any=2, None=3)
            SiteDefinition site = SiteDefinition.None;
            try { if (_simMod.manager != null) site = _simMod.manager.bombPlanted; } catch { }
            bool bombPlanted = site == SiteDefinition.A || site == SiteDefinition.B;
            if (bombPlanted && !_lastBombPlanted)
            {
                string siteName = site == SiteDefinition.A ? "A" : "B";
                Enqueue($"C4 已安放在 {siteName} 包点！回防大战一触即发！", UiTheme.AccentCyan);
                RecordRecentEvent($"C4 已安放在 {siteName} 包点");
            }
            _lastBombPlanted = bombPlanted;

            // 4. Detect Round Finished & Score Changes
            try
            {
                var rounds = _simMod.liveStats?.CurrentMap?.rounds;
                if (rounds != null && rounds.Count != _lastRoundCount)
                {
                    int prevCount = _lastRoundCount;
                    _lastRoundCount = rounds.Count;

                    int uScore = 0, eScore = 0;
                    for (int i = 0; i < rounds.Count; i++)
                    {
                        var r = rounds.get_Item(i);
                        if (r == null) continue;
                        if (r.winnerTeamNo == _ourTeamIdx) uScore++;
                        else eScore++;
                    }
                    _scoreUs = uScore;
                    _scoreEnemy = eScore;
                    if (LadderPugMatchModule.HasActivePugMatch)
                        LadderPugMatchModule.RecordLiveRoundScore(uScore, eScore);

                    if (prevCount >= 0 && rounds.Count > prevCount)
                    {
                        _clutchAnnouncedThisRound = false;
                        _announcedRoundMulti.Clear();
                        var lastR = rounds.get_Item(rounds.Count - 1);
                        bool weWonRound = lastR != null && lastR.winnerTeamNo == _ourTeamIdx;

                        OnRoundFinished(ourName, enemyName, uScore, eScore, weWonRound, rounds.Count, ref bigMilestoneThisTick, ref milestoneDesc);
                    }
                }
            }
            catch { }

            // 5. Optional Opt-In AI Audience Director on milestone moments
            if (_danmakuVisible && bigMilestoneThisTick && _aiCooldownTimer <= 0f && AiEcosystemEngine.CanUseAi(AiRole.Audience, isAutoTrigger: true))
            {
                _aiCooldownTimer = 22f;
                RequestAiLiveMatchDanmaku(ourName, enemyName, milestoneDesc);
            }
        }

        private static void ScanTeamPlayers(
            TeamData team,
            bool isOurTeam,
            ref int aliveCount,
            ref string lastAliveNick,
            ref bool bigMilestone,
            ref string milestoneDesc)
        {
            if (team?.players == null) return;
            for (int i = 0; i < team.players.Length; i++)
            {
                var p = team.players[i];
                if (p == null || string.IsNullOrEmpty(p.nick)) continue;

                if (p.currentHp > 0)
                {
                    aliveCount++;
                    lastAliveNick = p.nick;
                }

                string key = p.id ?? p.nick;
                int prevK = _lastKills.TryGetValue(key, out var pk) ? pk : p.kills;
                int prevHs = _lastHs.TryGetValue(key, out var ph) ? ph : p.headShotKills;

                if (p.kills > prevK)
                {
                    int gained = p.kills - prevK;
                    bool isHs = p.headShotKills > prevHs;
                    string wep = p.currentWeapon ?? "";
                    bool isAwp = wep.IndexOf("awp", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool isDeagle = wep.IndexOf("deagle", StringComparison.OrdinalIgnoreCase) >= 0;

                    int rKills = p.currentRoundKills;
                    int prevMulti = _announcedRoundMulti.TryGetValue(key, out var pm) ? pm : 0;

                    if (rKills >= 5 && prevMulti < 5)
                    {
                        _announcedRoundMulti[key] = 5;
                        _liveViewers += 5500;
                        Enqueue($"ACE 五杀清场！！{p.nick} 一个人打穿了整个赛场！！", UiTheme.Gold, big: true);
                        Enqueue($"666666666 {p.nick} 封神之战！快切片！", UiTheme.AccentCyan);
                        RecordRecentEvent($"{p.nick} 轰出 ACE 五杀！");
                        bigMilestone = true;
                        milestoneDesc = $"{p.nick} 刚刚完成单局 ACE 五杀！";
                    }
                    else if (rKills == 4 && prevMulti < 4)
                    {
                        _announcedRoundMulti[key] = 4;
                        _liveViewers += 3200;
                        Enqueue($"四杀！！{p.nick} 杀疯了！！给最后一个让个五杀啊！！", UiTheme.Gold, big: true);
                        Enqueue("这枪法简直不是人！！", Color.white);
                        RecordRecentEvent($"{p.nick} 轰出四杀！");
                        bigMilestone = true;
                        milestoneDesc = $"{p.nick} 刚刚完成单局四杀";
                    }
                    else if (rKills == 3 && prevMulti < 3)
                    {
                        _announcedRoundMulti[key] = 3;
                        _liveViewers += 1400;
                        Enqueue(isOurTeam
                            ? $"三杀刷屏！{p.nick} 这波火力直接融化对面！"
                            : $"注意！对面 {p.nick} 居然刷了个三杀！",
                            isOurTeam ? UiTheme.WinGreen : UiTheme.LossRed);
                        RecordRecentEvent($"{p.nick} 单局三杀");
                    }
                    else if (isOurTeam && (isHs || isAwp || isDeagle || gained >= 2) && _pendingBullets.Count < 4)
                    {
                        if (isAwp)
                            Enqueue($"{p.nick} 大狙一枪秒杀！根本不给机会！", UiTheme.AccentCyan);
                        else if (isDeagle)
                            Enqueue($"{p.nick} 沙鹰一颗带走！太帅了！", UiTheme.Gold);
                        else if (isHs && _rng.NextDouble() < 0.55)
                            Enqueue($"{p.nick} 一枪爆头秒杀！这就是职业哥的定位！", Color.white);
                    }
                }

                _lastKills[key] = p.kills;
                _lastHs[key] = p.headShotKills;
            }
        }

        private static void OnRoundFinished(
            string ourName,
            string enemyName,
            int uScore,
            int eScore,
            bool weWon,
            int totalRounds,
            ref bool bigMilestone,
            ref string milestoneDesc)
        {
            bool isPug = LadderPugMatchModule.HasActivePugMatch;
            RecordRecentEvent($"第 {totalRounds} 回合结束：{(weWon ? ourName : enemyName)} 拿分，比分 {uScore}:{eScore}");

            if (uScore >= 12 || eScore >= 12)
            {
                _liveViewers += 4200;
                Enqueue($"赛点局！！当前比分 {ourName} {uScore} : {eScore} {enemyName}！！", UiTheme.Gold, big: true);
                bigMilestone = true;
                milestoneDesc = $"比赛进入赛点，目前 {ourName} {uScore}:{eScore} {enemyName}";
            }
            else if (weWon)
            {
                _liveViewers += 480;
                string[] winLines = isPug
                    ? new[]
                    {
                        $"轻松拿下！{uScore}:{eScore}，职业哥打路人跟人机一样哈哈",
                        $"这波战术拉满，对面高分路人被打懵了 {uScore}:{eScore}",
                        $"干净利落！直播间礼物刷起来！{uScore}:{eScore}"
                    }
                    : new[]
                    {
                        $"漂亮！{ourName} 拿下关键一分！{uScore}:{eScore}",
                        $"这回合执行太教科书了！{uScore}:{eScore}",
                        $"稳住节奏继续扩大优势！{uScore}:{eScore}"
                    };
                Enqueue(winLines[_rng.Next(winLines.Length)], UiTheme.WinGreen);
            }
            else
            {
                string[] loseLines = isPug
                    ? new[]
                    {
                        $"卧槽路人队 {enemyName} 居然偷了一分 ({uScore}:{eScore})！兄弟们别演了哈哈",
                        $"哈哈哈路人哥高光时刻，截屏能吹一年了！",
                        $"稳住稳住，让一分给对面留点体验 ({uScore}:{eScore})"
                    }
                    : new[]
                    {
                        $"可惜这分被 {enemyName} 拿下了 ({uScore}:{eScore})，下回合调整！",
                        $"没事没事，经济缓一下马上反扑！{uScore}:{eScore}",
                        $"对面这波枪法有点硬，注意道具配合！"
                    };
                Enqueue(loseLines[_rng.Next(loseLines.Length)], UiTheme.LossRed);
            }

            if (totalRounds > 0 && totalRounds % 4 == 0 && !bigMilestone)
            {
                bigMilestone = true;
                milestoneDesc = $"第 {totalRounds} 回合战罢，当前比分 {ourName} {uScore}:{eScore} {enemyName}";
            }
        }

        private static void RequestAiLiveMatchDanmaku(string ourName, string enemyName, string milestoneDesc)
        {
            string modeLabel = LadderPugMatchModule.HasActivePugMatch ? "CS2高分路人天梯直播局" : "职业正赛直播";
            var sb = new StringBuilder();
            sb.AppendLine($"比赛类型：{modeLabel} | 地图：{_trackedMapId} | 当前比分：{ourName} {_scoreUs}:{_scoreEnemy} {enemyName}");
            sb.AppendLine($"刚刚发生的焦点瞬间：{milestoneDesc}");
            if (_recentEventLog.Count > 0)
            {
                sb.AppendLine("近期赛场流水：");
                int start = Math.Max(0, _recentEventLog.Count - 5);
                for (int i = start; i < _recentEventLog.Count; i++)
                    sb.AppendLine("- " + _recentEventLog[i]);
            }
            sb.AppendLine("请根据场上真实发生的比分与选手表现，先判断直播间热度后果，再生成 5 条接地气、各不相同的中文实时观众弹幕！");

            long reqSeq = _matchSessionSeq;
            string reqMapId = _trackedMapId;
            string ctx = AiEcosystemEngine.BuildLiveClubContextSnapshot();
            AiEcosystemEngine.RequestDecision(
                AiRole.Audience,
                isAutoTrigger: true,
                ctx,
                sb.ToString(),
                localFallbackFactory: null,
                onMainThreadResult: dec =>
                {
                    if (dec == null || !dec.IsAiGenerated || _simMod == null) return;
                    if (_matchSessionSeq != reqSeq || !string.Equals(_trackedMapId, reqMapId, StringComparison.OrdinalIgnoreCase))
                        return;
                    _liveViewers = Math.Clamp(_liveViewers + dec.Consequences.ViewerDelta, 6000, 300000);
                    for (int i = 0; i < dec.Narrative.Danmaku.Count; i++)
                    {
                        Color col = (i % 3) switch
                        {
                            0 => UiTheme.Gold,
                            1 => UiTheme.AccentCyan,
                            _ => Color.white
                        };
                        Enqueue(dec.Narrative.Danmaku[i], col);
                    }
                });
        }

        private static void RecordRecentEvent(string line)
        {
            _recentEventLog.Add(line);
            if (_recentEventLog.Count > 12)
                _recentEventLog.RemoveAt(0);
        }

        private static void Enqueue(string text, Color color, bool big = false)
        {
            if (!_danmakuVisible || string.IsNullOrWhiteSpace(text)) return;
            if (_pendingBullets.Count > 18) return;
            _pendingBullets.Enqueue((AiEcosystemEngine.StripUnsupportedSymbols(text), color, big));
        }

        private static void AnimateBullets(float dt)
        {
            if (_stageRt == null) return;
            if (_activeBullets.Count == 0 && (!_danmakuVisible || _pendingBullets.Count == 0)) return;

            if (_danmakuVisible && _pendingBullets.Count > 0)
            {
                _spawnTimer -= dt;
                if (_spawnTimer <= 0f)
                {
                    _spawnTimer = 0.36f;
                    var (txt, col, big) = _pendingBullets.Dequeue();
                    SpawnBullet(txt, col, big);
                }
            }

            for (int i = _activeBullets.Count - 1; i >= 0; i--)
            {
                var b = _activeBullets[i];
                if (b.Rt == null) { _activeBullets.RemoveAt(i); continue; }
                var pos = b.Rt.anchoredPosition;
                pos.x -= b.Speed * dt;
                b.Rt.anchoredPosition = pos;
                if (pos.x < -b.Width - 80f)
                {
                    RecycleBullet(b);
                    _activeBullets.RemoveAt(i);
                }
            }
        }

        private static void SpawnBullet(string text, Color color, bool big)
        {
            if (_stageRt == null) return;
            float stageW = Math.Max(900f, _stageRt.rect.width);
            float stageH = _stageRt.rect.height > 60f ? _stageRt.rect.height : 240f;
            const int lanes = 5;
            int lane = _nextLane++ % lanes;
            float y = -22f - lane * ((stageH - 36f) / lanes);

            LiveBullet bullet = null;
            while (_freeBullets.Count > 0)
            {
                var candidate = _freeBullets.Pop();
                if (candidate.Rt == null || candidate.Label == null) continue;
                bullet = candidate;
                break;
            }
            bullet ??= CreateBullet();
            float fontSize = big ? 20f : 16.5f;
            bullet.Width = Math.Clamp(text.Length * (fontSize * 1.15f) + 48f, 220f, 820f);
            bullet.Speed = (big ? 165f : 195f) + (lane % 3) * 28f;
            bullet.Rt.sizeDelta = new Vector2(bullet.Width, 34f);
            bullet.Rt.anchoredPosition = new Vector2(stageW + 24f, y);
            bullet.Label.text = text;
            bullet.Label.fontSize = fontSize;
            bullet.Label.color = new Color(color.r, color.g, color.b, 0.94f);
            bullet.Rt.gameObject.SetActive(true);
            _activeBullets.Add(bullet);
        }

        private static LiveBullet CreateBullet()
        {
            var go = new GameObject("MatchDmBullet");
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(_stageRt, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 0.5f);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            var font = UiTheme.GetFont();
            if (font != null) tmp.font = font;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.enableWordWrapping = false;
            tmp.raycastTarget = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.90f);
            outline.effectDistance = new Vector2(1.4f, -1.4f);
            return new LiveBullet { Rt = rt, Label = tmp };
        }

        private static void RecycleBullet(LiveBullet bullet)
        {
            if (bullet.Rt == null) return;
            if (_freeBullets.Count >= 48)
            {
                UnityEngine.Object.Destroy(bullet.Rt.gameObject);
                return;
            }
            bullet.Rt.gameObject.SetActive(false);
            _freeBullets.Push(bullet);
        }

        private static void ClearActiveBullets()
        {
            _pendingBullets.Clear();
            foreach (var bullet in _activeBullets)
                RecycleBullet(bullet);
            _activeBullets.Clear();
        }

        internal static void Teardown()
        {
            _simMod = null;
            ClearOverlay();
        }

        private static void ClearOverlay()
        {
            _matchSessionSeq++;
            // All bullet objects are children of this canvas and die with it.
            _pendingBullets.Clear();
            _activeBullets.Clear();
            _freeBullets.Clear();
            if (_toggleBtn != null)
            {
                UiClickRouter.Unbind(_toggleBtn);
                _toggleBtn = null;
            }
            if (_canvasGo != null)
            {
                UnityEngine.Object.Destroy(_canvasGo);
                _canvasGo = null;
            }
            _stageRt = null;
            _hudPillText = null;
        }
    }
}
