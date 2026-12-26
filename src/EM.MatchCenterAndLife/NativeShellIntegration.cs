using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// Integrates CSTV Hub and HLTV Match Detail directly into the native game UI:
    /// 1. Native full-content host docked inside "Canvas/MainWindows/Windows".
    /// 2. Native cloned "CSTV" button in "LeftMenu" with trimmed spacers to prevent crowding.
    /// 3. MainWindows.OnWindowSwitched + vanilla window tracking for seamless navigation.
    /// 4. Permanent live-stream card inside HomeWindow_rd2's scrim-invitation slot with
    ///    uninitialized placeholder cleanup and dynamic height sync against the Organization section.
    /// </summary>
    internal static class NativeShellIntegration
    {
        private const string CstvNavName = "HullCstvNav";
        private const string ViewportHostName = "HullNativeViewportHost";
        private const string HomeLiveCardName = "HullHomeLiveStreamCard";
        private const string HomeHeaderLiveBtnName = "HullHeaderGoLiveBtn";

        private static GameObject _viewportHostGo;
        private static RectTransform _viewportHostRt;
        private static GameObject _leftMenuGo;
        private static GameObject _sidebarItemGo;
        private static Image _sidebarHighlightImg;
        private static Image _disabledVanillaBg;

        private static MainWindows _subscribedMainWindows;
        private static Il2CppSystem.Action<string> _windowSwitchedHandler;
        private static Windows _hiddenVanillaWindow;
        private static string _returnWindowName = "home";
        private static int _returnToCstvTab = -1;
        private static bool _suppressSwitchHide;
        private static TextMeshProUGUI _homeLiveSubTxt;
        private static TextMeshProUGUI _homeLiveBtnTxt;
        private static RectTransform _homeLiveCardRt;
        private static RectTransform _homeLivePillRt;
        private static RectTransform _homeHeaderLiveBtnRt;
        private static Canvas _homeRootCanvas;
        private static Transform _popupsTrCache;
        private static float _lastOpenHubUnscaledTime = -10f;
        private static float _lastScrimHolderHeight = -1f;

        // Match popup native interview buttons ("接受赛前采访" / "接受赛后采访")
        private static RectTransform _preMatchInterviewBtnRt;
        private static TextMeshProUGUI _preMatchInterviewLbl;
        private static Image _preMatchInterviewBg;
        private static RectTransform _postMatchInterviewBtnRt;
        private static TextMeshProUGUI _postMatchInterviewLbl;
        private static Image _postMatchInterviewBg;
        private static float _popupInterviewCheckTimer;
        private static Vector2 _mouseDownPos;
        private static bool _hasMouseDownPos;

        public static RectTransform ViewportHost
        {
            get
            {
                EnsureViewportHost();
                return _viewportHostRt;
            }
        }

        public static bool IsInCareerScene()
        {
            try
            {
                return MainWindows.Instance != null &&
                       MainWindows.Instance._home != null &&
                       GlobalValues.DataTeam != null;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsAnyCustomScreenOpen =>
            (MatchCenterPlugin.ProLifeHub != null && MatchCenterPlugin.ProLifeHub.IsOpen) ||
            (MatchCenterPlugin.MatchDetailPanel != null && MatchCenterPlugin.MatchDetailPanel.IsOpen);

        public static void EnsureInitialized()
        {
            if (!IsInCareerScene()) return;
            EnsureWindowSwitchSubscription();
            EnsureSidebarButton();
            EnsureViewportHost();
        }

        public static void Tick()
        {
            if (!IsInCareerScene())
            {
                _preMatchInterviewBtnRt = null;
                _preMatchInterviewLbl = null;
                _preMatchInterviewBg = null;
                _postMatchInterviewBtnRt = null;
                _postMatchInterviewLbl = null;
                _postMatchInterviewBg = null;
                HideCustomPagesOnly();
                return;
            }

            if (Input.GetMouseButtonDown(0))
            {
                _mouseDownPos = Input.mousePosition;
                _hasMouseDownPos = true;
            }

            // Inject/refresh native "接受采访" buttons & Squad/Inbox quick entry buttons
            _popupInterviewCheckTimer -= Time.unscaledDeltaTime;
            if (_popupInterviewCheckTimer <= 0f)
            {
                _popupInterviewCheckTimer = 0.65f;
                EnsureMatchPopupInterviewButtons();
                if (!IsAnyCustomScreenOpen)
                {
                    EnsureSquadTeamMeetingButton();
                    EnsureInboxSpecialPressButton();
                }
            }

            // Direct mouse-up hit-test guards (Home Live button + Pre/Post-Match Popup Interview buttons)
            if (!IsAnyCustomScreenOpen && Input.GetMouseButtonUp(0))
            {
                bool isDrag = _hasMouseDownPos && Vector2.Distance(_mouseDownPos, (Vector2)Input.mousePosition) > 14f;
                _hasMouseDownPos = false;
                if (!isDrag)
                {
                    if (!TryHandleDirectPopupInterviewClick())
                        TryHandleDirectHomeLiveClick();
                }
            }

            // If any vanilla window was reactivated directly (e.g. clicking a sidebar tab or link), close our custom view.
            if (IsAnyCustomScreenOpen)
            {
                try
                {
                    var mw = MainWindows.Instance;
                    var cur = mw?._currentWindow;
                    if (cur != null && cur != _hiddenVanillaWindow && cur.gameObject.activeSelf && cur.IsShown)
                    {
                        HideCustomPagesOnly();
                    }
                    else if (_hiddenVanillaWindow != null && _hiddenVanillaWindow.gameObject.activeSelf && _hiddenVanillaWindow.IsShown)
                    {
                        HideCustomPagesOnly();
                    }
                }
                catch { }
            }
        }

        private static bool IsHighPriorityOverlayOpen()
        {
            try
            {
                var canvases = UnityEngine.Object.FindObjectsOfType<Canvas>();
                if (canvases == null) return false;
                for (int i = 0; i < canvases.Length; i++)
                {
                    var c = canvases[i];
                    if (c == null || !c.isActiveAndEnabled || !c.gameObject.activeInHierarchy) continue;
                    if (c.overrideSorting && c.sortingOrder >= 20000)
                        return true;
                }
            }
            catch { }
            return false;
        }

        private static void TryHandleDirectHomeLiveClick()
        {
            if (Time.unscaledTime - _lastOpenHubUnscaledTime < 0.30f) return;
            try
            {
                var mw = MainWindows.Instance;
                if (mw == null || !string.Equals(mw.CurrentWindowName, "home", StringComparison.OrdinalIgnoreCase))
                    return;

                // Do not intercept clicks when any modal popup is open.
                if (_popupsTrCache == null)
                    _popupsTrCache = GameObject.Find("Canvas/Popups")?.transform;
                if (_popupsTrCache != null)
                {
                    for (int i = 0; i < _popupsTrCache.childCount; i++)
                    {
                        var c = _popupsTrCache.GetChild(i);
                        if (c != null && c.gameObject.activeSelf)
                            return;
                    }
                }

                Camera cam = null;
                if (_homeRootCanvas != null && _homeRootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                    cam = _homeRootCanvas.worldCamera;

                Vector2 mouse = Input.mousePosition;
                bool hit = false;
                if (_homeHeaderLiveBtnRt != null && _homeHeaderLiveBtnRt.gameObject.activeInHierarchy &&
                    RectTransformUtility.RectangleContainsScreenPoint(_homeHeaderLiveBtnRt, mouse, cam))
                    hit = true;
                else if (_homeLivePillRt != null && _homeLivePillRt.gameObject.activeInHierarchy &&
                         RectTransformUtility.RectangleContainsScreenPoint(_homeLivePillRt, mouse, cam))
                    hit = true;
                else if (_homeLiveCardRt != null && _homeLiveCardRt.gameObject.activeInHierarchy &&
                         RectTransformUtility.RectangleContainsScreenPoint(_homeLiveCardRt, mouse, cam))
                    hit = true;

                if (hit && !IsHighPriorityOverlayOpen())
                {
                    MatchCenterPlugin.LogSource?.LogInfo("[HullMatchCenter] Home live button triggered via direct screen-rect click.");
                    OpenCstvHub(1);
                }
            }
            catch { }
        }

        public static void OpenCstvHub(int tabIndex = 0)
        {
            if (!IsInCareerScene()) return;
            _lastOpenHubUnscaledTime = Time.unscaledTime;
            EnsureInitialized();
            if (_viewportHostRt == null)
            {
                MatchCenterPlugin.LogSource?.LogWarning("[HullMatchCenter] OpenCstvHub aborted: ViewportHost is null.");
                return;
            }

            CaptureReturnWindowIfFromVanilla();
            _returnToCstvTab = -1;

            if (MatchCenterPlugin.MatchDetailPanel != null && MatchCenterPlugin.MatchDetailPanel.IsOpen)
                MatchCenterPlugin.MatchDetailPanel.HideInternal();

            PrepareNativeFrame("CSTV  ·  职业赛事与生态中心", "全球转播 · 天梯直播 · 发布会与董事会 · AI 生态", highlightCstv: true);

            _viewportHostGo.SetActive(true);
            _viewportHostRt.SetAsLastSibling();

            MatchCenterPlugin.ProLifeHub ??= new ProLifeHubPanel(MatchCenterPlugin.MatchDetailPanel);
            MatchCenterPlugin.ProLifeHub.ShowDocked(tabIndex);
            ModernSidebarAndTopBarModule.ForceRefreshNow();
        }

        public static void OpenPressConference(PressPhase phase, DataMatch targetMatch, bool fromPreMatchPopup = false)
        {
            if (!IsInCareerScene()) return;
            _lastOpenHubUnscaledTime = Time.unscaledTime;
            EnsureInitialized();
            if (_viewportHostRt == null) return;

            CaptureReturnWindowIfFromVanilla();
            _returnToCstvTab = -1;

            if (MatchCenterPlugin.MatchDetailPanel != null && MatchCenterPlugin.MatchDetailPanel.IsOpen)
                MatchCenterPlugin.MatchDetailPanel.HideInternal();

            PrepareNativeFrame(
                phase == PressPhase.PreMatch ? "赛前新闻发布会" : "赛后新闻发布会",
                "媒体记者现场提问 · 先定后果再写报道",
                highlightCstv: true);

            _viewportHostGo.SetActive(true);
            _viewportHostRt.SetAsLastSibling();

            MatchCenterPlugin.ProLifeHub ??= new ProLifeHubPanel(MatchCenterPlugin.MatchDetailPanel);
            MatchCenterPlugin.ProLifeHub.ShowDockedPressConference(phase, targetMatch, fromPreMatchPopup);
            ModernSidebarAndTopBarModule.ForceRefreshNow();
        }

        public static void ReturnToPreMatchPopup()
        {
            var pinned = PressConferenceModule.PinnedPreMatch;
            CloseCurrentCustomScreen();
            try
            {
                var popup = PopupCreator.Instance?._debugMatch;
                if (popup == null) return;

                if (pinned != null && !pinned.IsMatchOver)
                {
                    if (GlobalValues.CurrentMatch == null || !string.Equals(GlobalValues.CurrentMatch.Id, pinned.Id, StringComparison.OrdinalIgnoreCase))
                        GlobalValues.CurrentMatch = pinned;
                }
                if (GlobalValues.CurrentMatch == null || GlobalValues.CurrentMatch.IsMatchOver)
                    return;

                popup.gameObject.SetActive(true);
                popup.Init();
            }
            catch { }
        }

        private static RectTransform ResolvePopupHeaderHost(
            CanvasGroup holderCg,
            Component titleComp,
            out Vector2 anchorMin,
            out Vector2 anchorMax,
            out Vector2 offsetMin,
            out Vector2 offsetMax)
        {
            anchorMin = new Vector2(0f, 1f);
            anchorMax = new Vector2(0f, 1f);
            offsetMin = new Vector2(18f, -45f);
            offsetMax = new Vector2(190f, -13f);

            var holderRt = holderCg != null ? holderCg.GetComponent<RectTransform>() : null;
            if (holderRt == null || holderRt.rect.width <= 10f)
                return null;

            RectTransform cardRt = null;
            RectTransform headerRt = null;

            if (titleComp != null)
            {
                var cur = titleComp.transform;
                while (cur != null)
                {
                    var rt = cur.GetComponent<RectTransform>();
                    if (rt != null)
                    {
                        float w = rt.rect.width;
                        float h = rt.rect.height;
                        if (w >= 520f && w <= 1480f)
                        {
                            if (h >= 320f && h <= 940f)
                                cardRt = rt;
                            else if (headerRt == null && h >= 28f && h <= 96f)
                                headerRt = rt;
                        }
                    }
                    if (cur == holderCg.transform) break;
                    cur = cur.parent;
                }
            }

            if (cardRt == null && holderRt.rect.width >= 520f && holderRt.rect.width <= 1480f &&
                holderRt.rect.height >= 320f && holderRt.rect.height <= 940f)
            {
                cardRt = holderRt;
            }

            if (cardRt != null)
            {
                float yFromTop = -29f;
                if (titleComp != null)
                {
                    try
                    {
                        var titleRt = titleComp.GetComponent<RectTransform>();
                        Vector3 titleWorld = titleRt != null ? titleRt.TransformPoint(titleRt.rect.center) : titleComp.transform.position;
                        Vector3 local = cardRt.InverseTransformPoint(titleWorld);
                        float candidate = local.y - cardRt.rect.yMax;
                        if (candidate <= -18f && candidate >= -58f)
                            yFromTop = candidate;
                    }
                    catch { }
                }
                anchorMin = new Vector2(0f, 1f);
                anchorMax = new Vector2(0f, 1f);
                offsetMin = new Vector2(18f, yFromTop - 16f);
                offsetMax = new Vector2(190f, yFromTop + 16f);
                return cardRt;
            }

            if (headerRt != null)
            {
                anchorMin = new Vector2(0f, 0.5f);
                anchorMax = new Vector2(0f, 0.5f);
                offsetMin = new Vector2(18f, -16f);
                offsetMax = new Vector2(190f, 16f);
                return headerRt;
            }

            // Full-screen holder fallback: align to the top-left of the centered 1000px popup header bar.
            float titleLocalY = 336f;
            if (titleComp != null)
            {
                try
                {
                    var titleRt = titleComp.GetComponent<RectTransform>();
                    Vector3 titleWorld = titleRt != null ? titleRt.TransformPoint(titleRt.rect.center) : titleComp.transform.position;
                    Vector3 local = holderRt.InverseTransformPoint(titleWorld);
                    if (local.y >= 120f && local.y <= holderRt.rect.height * 0.46f)
                        titleLocalY = local.y;
                }
                catch { }
            }
            anchorMin = new Vector2(0.5f, 0.5f);
            anchorMax = new Vector2(0.5f, 0.5f);
            offsetMin = new Vector2(-482f, titleLocalY - 16f);
            offsetMax = new Vector2(-310f, titleLocalY + 16f);
            return holderRt;
        }

        private static void EnsureMatchPopupInterviewButtons()
        {
            try
            {
                var creator = PopupCreator.Instance;
                if (creator == null) return;

                // 1. Pre-Match Popup (PopupStartDebugMatch): anchor to top-left header area.
                var pre = creator._debugMatch;
                if (pre != null && pre.gameObject.activeInHierarchy && pre._holderCg != null)
                {
                    var match = pre._currentMatch;
                    bool showBtn = match != null && match.Type != TypeMatch.TRAINING;

                    if (_preMatchInterviewBtnRt == null)
                    {
                        var hostRt = ResolvePopupHeaderHost(pre._holderCg, pre._title,
                            out var aMin, out var aMax, out var oMin, out var oMax);
                        if (hostRt != null)
                        {
                            var existing = hostRt.Find("HullPreMatchInterviewBtn");
                            if (existing != null)
                            {
                                _preMatchInterviewBtnRt = existing.GetComponent<RectTransform>();
                                _preMatchInterviewLbl = existing.GetComponentInChildren<TextMeshProUGUI>(true);
                                _preMatchInterviewBg = existing.GetComponent<Image>();
                                if (_preMatchInterviewBtnRt != null)
                                {
                                    _preMatchInterviewBtnRt.anchorMin = aMin;
                                    _preMatchInterviewBtnRt.anchorMax = aMax;
                                    _preMatchInterviewBtnRt.offsetMin = oMin;
                                    _preMatchInterviewBtnRt.offsetMax = oMax;
                                }
                            }
                            else
                            {
                                var btn = UiTheme.CreateButton("HullPreMatchInterviewBtn", hostRt,
                                    "接受赛前采访", 12.5f, UiTheme.GetPrimaryAccent(), Color.white,
                                    () => TriggerPreMatchInterviewFromPopup(),
                                    aMin, aMax, oMin, oMax, pill: true);
                                var le = btn.gameObject.AddComponent<LayoutElement>();
                                le.ignoreLayout = true;
                                UiTheme.AddBorderOutline(btn.gameObject, UiTheme.Gold, 1.15f);
                                _preMatchInterviewBtnRt = btn.GetComponent<RectTransform>();
                                _preMatchInterviewLbl = btn.GetComponentInChildren<TextMeshProUGUI>(true);
                                _preMatchInterviewBg = btn.GetComponent<Image>();
                            }
                        }
                    }

                    if (_preMatchInterviewBtnRt != null)
                    {
                        if (_preMatchInterviewBtnRt.gameObject.activeSelf != showBtn)
                            _preMatchInterviewBtnRt.gameObject.SetActive(showBtn);

                        if (showBtn)
                        {
                            _preMatchInterviewBtnRt.SetAsLastSibling();
                            int answered = PressConferenceModule.GetAnsweredQuestionCount(PressPhase.PreMatch, match);
                            int total = PressConferenceModule.MaxQuestionsPerPhase;
                            if (_preMatchInterviewLbl != null)
                            {
                                _preMatchInterviewLbl.text = answered >= total
                                    ? $"赛前采访完成 ({answered}/{total})"
                                    : (answered > 0 ? $"继续赛前采访 ({answered}/{total})" : "接受赛前采访");
                            }
                            if (_preMatchInterviewBg != null)
                            {
                                _preMatchInterviewBg.color = answered >= total
                                    ? new Color(0.14f, 0.44f, 0.36f, 0.96f)
                                    : UiTheme.GetPrimaryAccent();
                            }
                        }
                    }
                }

                // 2. Post-Match Result Popup (WinLossPopup): anchor to top-left header area.
                var post = creator._popupWinLose;
                if (post != null && post.gameObject.activeInHierarchy && post._holderCg != null)
                {
                    DataMatch postMatch = null;
                    try { if (!string.IsNullOrEmpty(post._matchId)) postMatch = MatchStorage.Get(post._matchId); } catch { }
                    bool showPost = postMatch != null && postMatch.Type != TypeMatch.TRAINING;

                    if (_postMatchInterviewBtnRt == null)
                    {
                        var hostRt = ResolvePopupHeaderHost(post._holderCg, post._titleTxt,
                            out var aMin, out var aMax, out var oMin, out var oMax);
                        if (hostRt != null)
                        {
                            var existing = hostRt.Find("HullPostMatchInterviewBtn");
                            if (existing != null)
                            {
                                _postMatchInterviewBtnRt = existing.GetComponent<RectTransform>();
                                _postMatchInterviewLbl = existing.GetComponentInChildren<TextMeshProUGUI>(true);
                                _postMatchInterviewBg = existing.GetComponent<Image>();
                                if (_postMatchInterviewBtnRt != null)
                                {
                                    _postMatchInterviewBtnRt.anchorMin = aMin;
                                    _postMatchInterviewBtnRt.anchorMax = aMax;
                                    _postMatchInterviewBtnRt.offsetMin = oMin;
                                    _postMatchInterviewBtnRt.offsetMax = oMax;
                                }
                            }
                            else
                            {
                                var btn = UiTheme.CreateButton("HullPostMatchInterviewBtn", hostRt,
                                    "接受赛后采访", 12.5f, UiTheme.AccentIndigo, Color.white,
                                    () => TriggerPostMatchInterviewFromPopup(),
                                    aMin, aMax, oMin, oMax, pill: true);
                                var le = btn.gameObject.AddComponent<LayoutElement>();
                                le.ignoreLayout = true;
                                UiTheme.AddBorderOutline(btn.gameObject, UiTheme.Gold, 1.15f);
                                _postMatchInterviewBtnRt = btn.GetComponent<RectTransform>();
                                _postMatchInterviewLbl = btn.GetComponentInChildren<TextMeshProUGUI>(true);
                                _postMatchInterviewBg = btn.GetComponent<Image>();
                            }
                        }
                    }

                    if (_postMatchInterviewBtnRt != null)
                    {
                        if (_postMatchInterviewBtnRt.gameObject.activeSelf != showPost)
                            _postMatchInterviewBtnRt.gameObject.SetActive(showPost);
                        if (showPost)
                        {
                            _postMatchInterviewBtnRt.SetAsLastSibling();
                            int answered = PressConferenceModule.GetAnsweredQuestionCount(PressPhase.PostMatch, postMatch);
                            int total = PressConferenceModule.MaxQuestionsPerPhase;
                            if (_postMatchInterviewLbl != null)
                            {
                                _postMatchInterviewLbl.text = answered >= total
                                    ? $"赛后采访完成 ({answered}/{total})"
                                    : (answered > 0 ? $"继续赛后采访 ({answered}/{total})" : "接受赛后采访");
                            }
                            if (_postMatchInterviewBg != null)
                            {
                                _postMatchInterviewBg.color = answered >= total
                                    ? new Color(0.14f, 0.44f, 0.36f, 0.96f)
                                    : (answered > 0 ? UiTheme.GetPrimaryAccent() : UiTheme.AccentIndigo);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private static bool TryHandleDirectPopupInterviewClick()
        {
            if (Time.unscaledTime - _lastOpenHubUnscaledTime < 0.30f) return false;
            try
            {
                var pos = (Vector2)Input.mousePosition;
                if (_preMatchInterviewBtnRt != null && _preMatchInterviewBtnRt.gameObject.activeInHierarchy)
                {
                    var canvas = _preMatchInterviewBtnRt.GetComponentInParent<Canvas>();
                    Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                    if (RectTransformUtility.RectangleContainsScreenPoint(_preMatchInterviewBtnRt, pos, cam))
                    {
                        if (IsHighPriorityOverlayOpen()) return false;
                        TriggerPreMatchInterviewFromPopup();
                        return true;
                    }
                }
                if (_postMatchInterviewBtnRt != null && _postMatchInterviewBtnRt.gameObject.activeInHierarchy)
                {
                    var canvas = _postMatchInterviewBtnRt.GetComponentInParent<Canvas>();
                    Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                    if (RectTransformUtility.RectangleContainsScreenPoint(_postMatchInterviewBtnRt, pos, cam))
                    {
                        if (IsHighPriorityOverlayOpen()) return false;
                        TriggerPostMatchInterviewFromPopup();
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static void TriggerPreMatchInterviewFromPopup()
        {
            if (Time.unscaledTime - _lastOpenHubUnscaledTime < 0.30f) return;
            try
            {
                var pre = PopupCreator.Instance?._debugMatch;
                var match = pre?._currentMatch;
                if (pre != null && pre.gameObject.activeInHierarchy)
                    pre.Close();
                OpenPressConference(PressPhase.PreMatch, match, fromPreMatchPopup: true);
            }
            catch { }
        }

        private static void TriggerPostMatchInterviewFromPopup()
        {
            if (Time.unscaledTime - _lastOpenHubUnscaledTime < 0.30f) return;
            try
            {
                var post = PopupCreator.Instance?._popupWinLose;
                DataMatch match = null;
                if (post != null && !string.IsNullOrEmpty(post._matchId))
                    match = MatchStorage.Get(post._matchId);
                if (post != null && post.gameObject.activeInHierarchy)
                    post.Close();
                OpenPressConference(PressPhase.PostMatch, match, fromPreMatchPopup: false);
            }
            catch { }
        }

        public static bool OpenMatchDetail(DataMatch match, int fromCstvTab = -1)
        {
            if (match == null || !IsInCareerScene()) return false;
            EnsureInitialized();
            if (_viewportHostRt == null) return false;

            CaptureReturnWindowIfFromVanilla();
            _returnToCstvTab = fromCstvTab;

            if (MatchCenterPlugin.ProLifeHub != null && MatchCenterPlugin.ProLifeHub.IsOpen)
                MatchCenterPlugin.ProLifeHub.HideInternal();

            string subtitle = "";
            try
            {
                var tour = DataTournaments.Get(match.TournamentId);
                if (tour != null) subtitle = tour.Name ?? "";
            }
            catch { }

            PrepareNativeFrame("比赛详情", subtitle, highlightCstv: fromCstvTab >= 0);

            _viewportHostGo.SetActive(true);
            _viewportHostRt.SetAsLastSibling();

            MatchCenterPlugin.MatchDetailPanel ??= new HltvMatchDetailPanel();
            MatchCenterPlugin.MatchDetailPanel.ShowDocked(match);
            ModernSidebarAndTopBarModule.ForceRefreshNow();
            return MatchCenterPlugin.MatchDetailPanel.IsOpen;
        }

        public static void ToggleCstvHub()
        {
            if (!IsInCareerScene()) return;
            if (MatchCenterPlugin.MatchDetailPanel != null && MatchCenterPlugin.MatchDetailPanel.IsOpen)
            {
                CloseCurrentCustomScreen();
                return;
            }
            if (MatchCenterPlugin.ProLifeHub != null && MatchCenterPlugin.ProLifeHub.IsOpen)
                CloseCurrentCustomScreen();
            else
                OpenCstvHub(0);
        }

        public static void CloseCurrentCustomScreen()
        {
            if (MatchCenterPlugin.MatchDetailPanel != null && MatchCenterPlugin.MatchDetailPanel.IsOpen)
            {
                int backTab = _returnToCstvTab;
                _returnToCstvTab = -1;
                if (backTab >= 0)
                {
                    OpenCstvHub(backTab);
                    return;
                }
            }

            var savedWindow = _hiddenVanillaWindow;
            HideCustomPagesOnly();
            RestorePreviousVanillaWindow(savedWindow);
        }

        public static void HideCustomPagesOnly()
        {
            bool wasOpen = IsAnyCustomScreenOpen || (_viewportHostGo != null && _viewportHostGo.activeSelf);
            if (!wasOpen)
            {
                _hiddenVanillaWindow = null;
                return;
            }

            if (MatchCenterPlugin.MatchDetailPanel != null)
                MatchCenterPlugin.MatchDetailPanel.HideInternal();
            if (MatchCenterPlugin.ProLifeHub != null)
                MatchCenterPlugin.ProLifeHub.HideInternal();
            if (_viewportHostGo != null)
                _viewportHostGo.SetActive(false);

            SetCstvHighlight(false);
            _hiddenVanillaWindow = null;
            ModernSidebarAndTopBarModule.ForceRefreshNow();
        }

        private static void CaptureReturnWindowIfFromVanilla()
        {
            if (IsAnyCustomScreenOpen) return;
            try
            {
                string cur = MainWindows.Instance?.CurrentWindowName;
                if (!string.IsNullOrWhiteSpace(cur))
                    _returnWindowName = cur;
            }
            catch { }
        }

        private static void PrepareNativeFrame(string title, string subtitle, bool highlightCstv)
        {
            try
            {
                var mw = MainWindows.Instance;
                if (mw == null) return;

                _hiddenVanillaWindow = mw._currentWindow;
                if (_hiddenVanillaWindow != null)
                {
                    _hiddenVanillaWindow.IsShown = false;
                    _hiddenVanillaWindow.gameObject.SetActive(false);
                }

                // Re-enable all vanilla left sidebar buttons so clicking any tab (including the one we left) works immediately.
                if (mw._topLogo?._allLeftButtons != null)
                {
                    for (int i = 0; i < mw._topLogo._allLeftButtons.Length; i++)
                    {
                        var b = mw._topLogo._allLeftButtons[i];
                        if (b == null) continue;
                        if (string.Equals(b.name, "talk", StringComparison.OrdinalIgnoreCase)) continue;
                        b.interactable = true;
                    }
                }

                if (mw._nameWindow != null)
                    mw._nameWindow.text = title ?? "";
                if (mw._twoNameWindow != null)
                    mw._twoNameWindow.text = subtitle ?? "";

                SetCstvHighlight(highlightCstv);
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] PrepareNativeFrame error: {ex.Message}");
            }
        }

        private static void SetCstvHighlight(bool active)
        {
            try
            {
                if (_sidebarHighlightImg != null)
                    _sidebarHighlightImg.enabled = active;

                if (active)
                {
                    if (_leftMenuGo == null)
                        _leftMenuGo = GameObject.Find("LeftMenu");
                    var bgTr = _leftMenuGo?.transform.Find("bg");
                    var bgImg = bgTr != null ? bgTr.GetComponent<Image>() : null;
                    if (bgImg != null && bgImg.enabled)
                    {
                        bgImg.enabled = false;
                        _disabledVanillaBg = bgImg;
                    }
                }
                else if (_disabledVanillaBg != null)
                {
                    _disabledVanillaBg.enabled = true;
                    _disabledVanillaBg = null;
                }
            }
            catch { }
        }

        internal static void RestorePreviousVanillaWindow(Windows savedWindow = null)
        {
            try
            {
                var mw = MainWindows.Instance;
                if (mw == null) return;

                var win = savedWindow != null ? savedWindow : _hiddenVanillaWindow;
                if (win != null && mw._currentWindow == win)
                {
                    win.gameObject.SetActive(true);
                    win.IsShown = true;
                    try { win.Renew(); } catch { }
                    try
                    {
                        if (mw._nameWindow != null) mw._nameWindow.text = win.GetFirstTitle() ?? "";
                        if (mw._twoNameWindow != null) mw._twoNameWindow.text = win.GetSecondTitle() ?? "";
                    }
                    catch { }
                    ModernSidebarAndTopBarModule.ForceRefreshNow();
                    return;
                }

                string target = string.IsNullOrWhiteSpace(_returnWindowName) ? "home" : _returnWindowName;
                _suppressSwitchHide = true;
                try { mw.SwitchWindows(target); }
                finally { _suppressSwitchHide = false; }
            }
            catch { }
        }

        private static GameObject _inboxSpecialPressBtnGo;

        public static void EnsureInboxSpecialPressButton()
        {
            try
            {
                var mw = MainWindows.Instance;
                var inbox = mw != null && mw._currentWindow != null ? mw._currentWindow.TryCast<InboxWindow>() : null;
                var currentEmail = inbox != null && inbox._emailView != null ? inbox._emailView._email : null;
                bool show = !IsAnyCustomScreenOpen &&
                            inbox != null &&
                            inbox.gameObject.activeInHierarchy &&
                            string.Equals(mw.CurrentWindowName, "inbox", StringComparison.OrdinalIgnoreCase) &&
                            AiEcosystemEngine.CanUseAi(AiRole.PressConference, false) &&
                            TransferEventWatcher.HasPendingTransferAction(currentEmail);
                if (!show)
                {
                    if (_inboxSpecialPressBtnGo != null && _inboxSpecialPressBtnGo.activeSelf)
                        _inboxSpecialPressBtnGo.SetActive(false);
                    return;
                }

                Transform parent = mw._currentWindow.transform;
                if (_inboxSpecialPressBtnGo == null || _inboxSpecialPressBtnGo.transform.parent != parent)
                {
                    if (_inboxSpecialPressBtnGo != null)
                    {
                        var oldBtn = _inboxSpecialPressBtnGo.GetComponent<Button>();
                        if (oldBtn != null) UiClickRouter.Unbind(oldBtn);
                        UnityEngine.Object.Destroy(_inboxSpecialPressBtnGo);
                    }
                    var btn = UiTheme.CreateButton("HullInboxSpecialPressBtn", parent, "召开转会特别发布会", 12.5f,
                        UiTheme.AccentCyan, new Color(0.04f, 0.10f, 0.18f, 1f),
                        () =>
                        {
                            var liveInbox = MainWindows.Instance != null && MainWindows.Instance._currentWindow != null
                                ? MainWindows.Instance._currentWindow.TryCast<InboxWindow>()
                                : null;
                            var activeEmail = liveInbox != null && liveInbox._emailView != null ? liveInbox._emailView._email : null;
                            if (!AiEcosystemEngine.CanUseAi(AiRole.PressConference, false) ||
                                !TransferEventWatcher.HasPendingTransferAction(activeEmail))
                                return;
                            SpecialPressModule.Begin(TransferEventWatcher.SummarizeEmail(activeEmail), activeEmail,
                                () => MatchCenterPlugin.ProLifeHub?.RefreshSpecialPressTab());
                            if (MatchCenterPlugin.ProLifeHub != null)
                                MatchCenterPlugin.ProLifeHub.OpenSpecialPressTab();
                            else
                                OpenCstvHub(2);
                        },
                        new Vector2(0.32f, 0), new Vector2(0.32f, 0),
                        new Vector2(0, 18), new Vector2(280, 60), pill: true);
                    _inboxSpecialPressBtnGo = btn.gameObject;
                    MatchCenterPlugin.LogSource?.LogInfo("[HullMatchCenter] Inbox special press button created at bottom-left.");
                }
                if (!_inboxSpecialPressBtnGo.activeSelf)
                    _inboxSpecialPressBtnGo.SetActive(true);
                _inboxSpecialPressBtnGo.transform.SetAsLastSibling();
            }
            catch
            {
                if (_inboxSpecialPressBtnGo != null && _inboxSpecialPressBtnGo.activeSelf)
                    _inboxSpecialPressBtnGo.SetActive(false);
            }
        }

        private static GameObject _squadMeetingBtnGo;

        public static void EnsureSquadTeamMeetingButton()
        {
            try
            {
                var mw = MainWindows.Instance;
                // A parked squad can still be activeInHierarchy. Check navigation first.
                if (IsAnyCustomScreenOpen || mw == null ||
                    !string.Equals(mw.CurrentWindowName, "squad", StringComparison.OrdinalIgnoreCase))
                {
                    if (_squadMeetingBtnGo != null && _squadMeetingBtnGo.activeSelf)
                        _squadMeetingBtnGo.SetActive(false);
                    return;
                }
                var squad = mw._squad != null ? mw._squad.TryCast<SquadWindow>() : null;
                string myTeamId = GlobalValues.TeamId ?? "";
                string pageTeamId = squad != null ? (squad.PageTeamId ?? squad._teamId ?? "") : "";
                bool isOwnSquad = !string.IsNullOrEmpty(myTeamId) &&
                                  (string.IsNullOrEmpty(pageTeamId) || string.Equals(pageTeamId, myTeamId, StringComparison.OrdinalIgnoreCase));
                if (squad == null || !squad.gameObject.activeInHierarchy || !isOwnSquad)
                {
                    if (_squadMeetingBtnGo != null && _squadMeetingBtnGo.activeSelf)
                        _squadMeetingBtnGo.SetActive(false);
                    return;
                }

                Transform parent = mw._squad.transform;
                if (_squadMeetingBtnGo == null || _squadMeetingBtnGo.transform.parent != parent)
                {
                    if (_squadMeetingBtnGo != null)
                    {
                        var oldBtn = _squadMeetingBtnGo.GetComponent<Button>();
                        if (oldBtn != null) UiClickRouter.Unbind(oldBtn);
                        UnityEngine.Object.Destroy(_squadMeetingBtnGo);
                    }
                    var btn = UiTheme.CreateButton("HullTeamMeetingBtn", parent, "队内闭门会议", 12.5f,
                        UiTheme.AccentIndigo, Color.white,
                        () => { MatchCenterPlugin.ProLifeHub?.OpenTeamMeetingTab(); },
                        new Vector2(1, 0), new Vector2(1, 0),
                        new Vector2(-244, 84), new Vector2(-20, 126), pill: true);
                    _squadMeetingBtnGo = btn.gameObject;
                }
                if (!_squadMeetingBtnGo.activeSelf)
                    _squadMeetingBtnGo.SetActive(true);
                var buttonTransform = _squadMeetingBtnGo.transform;
                if (buttonTransform.GetSiblingIndex() != parent.childCount - 1)
                    buttonTransform.SetAsLastSibling();
            }
            catch { }
        }

        private static void EnsureWindowSwitchSubscription()
        {
            try
            {
                var mw = MainWindows.Instance;
                if (mw == null || mw == _subscribedMainWindows) return;

                _windowSwitchedHandler = (Il2CppSystem.Action<string>)OnVanillaWindowSwitched;
                mw.add_OnWindowSwitched(_windowSwitchedHandler);
                _subscribedMainWindows = mw;
            }
            catch { }
        }

        private static void OnVanillaWindowSwitched(string windowName)
        {
            if (_suppressSwitchHide) return;
            _returnToCstvTab = -1;
            if (!string.IsNullOrWhiteSpace(windowName))
                _returnWindowName = windowName;
            HideCustomPagesOnly();
        }

        // =====================================================================
        // NATIVE FULL-CONTENT VIEWPORT HOST ("Canvas/MainWindows/Windows")
        // =====================================================================
        private static void EnsureViewportHost()
        {
            if (_viewportHostGo != null && _viewportHostRt != null)
                return;

            try
            {
                var windowsGo = GameObject.Find("Canvas/MainWindows/Windows");
                Transform parent = windowsGo != null
                    ? windowsGo.transform
                    : MainWindows.Instance?._home?.transform.parent;
                if (parent == null) return;

                var existing = parent.Find(ViewportHostName);
                if (existing != null)
                {
                    _viewportHostGo = existing.gameObject;
                    _viewportHostRt = existing.GetComponent<RectTransform>();
                    ApplyNativeViewportRect();
                    return;
                }

                _viewportHostGo = new GameObject(ViewportHostName);
                _viewportHostRt = _viewportHostGo.AddComponent<RectTransform>();
                _viewportHostRt.SetParent(parent, false);
                _viewportHostRt.localScale = Vector3.one;

                ApplyNativeViewportRect();

                // Isolate custom full-content pages inside their own nested Canvas + GraphicRaycaster
                // so danmaku & roulette animations never trigger root-canvas re-batching.
                var hostCanvas = _viewportHostGo.AddComponent<Canvas>();
                hostCanvas.overrideSorting = false;
                _viewportHostGo.AddComponent<GraphicRaycaster>();

                // When Global UI Overhaul is enabled, keep host transparent so cards float directly on the radial indigo backdrop.
                var bg = _viewportHostGo.AddComponent<Image>();
                bg.color = MatchCenterConfig.EnableGlobalUiOverhaul.Value
                    ? new Color(0f, 0f, 0f, 0f)
                    : UiTheme.BgCanvas;
                bg.raycastTarget = true;

                _viewportHostGo.SetActive(false);
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] EnsureViewportHost error: {ex.Message}");
            }
        }

        private static void ApplyNativeViewportRect()
        {
            if (_viewportHostRt == null) return;
            // "Canvas/MainWindows/Windows" is already inset beside the left sidebar and below the top bar.
            _viewportHostRt.anchorMin = Vector2.zero;
            _viewportHostRt.anchorMax = Vector2.one;
            _viewportHostRt.pivot = new Vector2(0.5f, 0.5f);
            _viewportHostRt.offsetMin = new Vector2(6f, 6f);
            _viewportHostRt.offsetMax = new Vector2(-6f, -4f);
        }

        // =====================================================================
        // NATIVE LEFT SIDEBAR BUTTON ("CSTV" inside LeftMenu — fallback when Global UI Overhaul is off)
        // =====================================================================
        public static void EnsureSidebarButton(TopMenuLogoAndName explicitLogo = null)
        {
            if (!MatchCenterConfig.EnableNativeSidebarEntry.Value) return;
            // ModernSidebarAndTopBarModule owns the grouped sidebar (including CSTV) when global overhaul is active.
            if (MatchCenterConfig.EnableGlobalUiOverhaul.Value) return;
            if (_sidebarItemGo != null && _sidebarItemGo.transform != null) return;

            try
            {
                _leftMenuGo = GameObject.Find("LeftMenu");
                Transform menuTr = _leftMenuGo != null ? _leftMenuGo.transform : null;

                if (menuTr == null)
                {
                    var topLogo = explicitLogo ?? MainWindows.Instance?._topLogo;
                    if (topLogo?._allLeftButtons != null && topLogo._allLeftButtons.Length > 0 && topLogo._allLeftButtons[0] != null)
                    {
                        menuTr = topLogo._allLeftButtons[0].transform.parent;
                        _leftMenuGo = menuTr?.gameObject;
                    }
                }
                if (menuTr == null) return;

                var old = menuTr.Find(CstvNavName);
                if (old != null) UnityEngine.Object.Destroy(old.gameObject);
                var legacyOld = menuTr.Find("cstv");
                if (legacyOld != null) UnityEngine.Object.Destroy(legacyOld.gameObject);

                var statTr = menuTr.Find("statistic") ?? menuTr.Find("tournaments");
                if (statTr == null) return;

                var itemGo = UnityEngine.Object.Instantiate(statTr.gameObject, menuTr);
                itemGo.name = CstvNavName;
                itemGo.transform.SetSiblingIndex(statTr.GetSiblingIndex() + 1);
                _sidebarItemGo = itemGo;

                // Compact LeftMenu section spacers ("------spacer*") to 10px so Glossary never crowds Settings.
                CompactSidebarSpacers(menuTr);

                StripLocalizationAndLockComponents(itemGo);

                // Ensure CanvasGroup allows clicks and full opacity.
                var cg = itemGo.GetComponent<CanvasGroup>();
                if (cg != null)
                {
                    cg.alpha = 1f;
                    cg.interactable = true;
                    cg.blocksRaycasts = true;
                }

                // Set label text to "CSTV".
                var txtTr = itemGo.transform.Find("Text (TMP)");
                var tmp = txtTr != null ? txtTr.GetComponent<TMP_Text>() : itemGo.GetComponentInChildren<TMP_Text>(true);
                if (tmp != null) tmp.text = "CSTV";

                // Replace cloned pie-chart icon inside IconBack with our crisp procedural TV/Broadcast icon.
                ReplaceSidebarIcon(itemGo.transform);

                // Add dedicated active highlight background behind the CSTV item.
                var hlGo = UiTheme.CreateRect("HullHighlight", itemGo.transform,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                hlGo.transform.SetAsFirstSibling();
                _sidebarHighlightImg = hlGo.AddComponent<Image>();
                _sidebarHighlightImg.color = new Color(0.36f, 0.34f, 0.82f, 0.42f);
                _sidebarHighlightImg.raycastTarget = false;
                _sidebarHighlightImg.enabled = false;

                var btn = itemGo.GetComponent<Button>();
                if (btn != null)
                {
                    btn.interactable = true;
                    UiClickRouter.Bind(btn, () => OpenCstvHub(0), "Sidebar_CSTV");
                }

                UiTheme.ForceRebuildLayout(menuTr as RectTransform);
                MatchCenterPlugin.LogSource?.LogInfo("[HullMatchCenter] Registered native LeftMenu button: CSTV (spacers compacted).");
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] EnsureSidebarButton error: {ex.Message}");
            }
        }

        private static void CompactSidebarSpacers(Transform menuTr)
        {
            if (menuTr == null) return;
            for (int i = 0; i < menuTr.childCount; i++)
            {
                var child = menuTr.GetChild(i);
                if (child == null) continue;
                string name = child.name ?? "";
                if (!name.StartsWith("------spacer", StringComparison.OrdinalIgnoreCase) &&
                    name.IndexOf("spacer", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                var rt = child.GetComponent<RectTransform>();
                if (rt != null && rt.sizeDelta.y > 10.5f)
                    rt.sizeDelta = new Vector2(rt.sizeDelta.x, 10f);

                var le = child.GetComponent<LayoutElement>();
                if (le != null)
                {
                    if (le.preferredHeight > 10.5f) le.preferredHeight = 10f;
                    if (le.minHeight > 10.5f) le.minHeight = 10f;
                }
            }
        }

        private static void ReplaceSidebarIcon(Transform itemTr)
        {
            try
            {
                var iconBack = itemTr.Find("IconBack");
                if (iconBack == null) return;

                var ownImg = iconBack.GetComponent<Image>();
                if (ownImg != null) ownImg.enabled = false;
                for (int i = 0; i < iconBack.childCount; i++)
                {
                    var img = iconBack.GetChild(i)?.GetComponent<Image>();
                    if (img != null) img.enabled = false;
                }

                var tvGo = UiTheme.CreateRect("HullTvIcon", iconBack,
                    Vector2.zero, Vector2.one, new Vector2(1f, 1f), new Vector2(-1f, -1f));
                var raw = tvGo.AddComponent<RawImage>();
                raw.texture = UiTheme.GetBroadcastIconTexture();
                raw.color = new Color(0.92f, 0.93f, 0.98f, 0.92f);
                raw.raycastTarget = false;
            }
            catch { }
        }

        private static void StripLocalizationAndLockComponents(GameObject go)
        {
            try
            {
                var comps = go.GetComponentsInChildren<Component>(true);
                if (comps == null) return;
                for (int i = 0; i < comps.Length; i++)
                {
                    var c = comps[i];
                    if (c == null) continue;
                    string typeName = c.GetIl2CppType().Name;
                    if (typeName.IndexOf("Localize", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        string.Equals(typeName, "LockedMenuItem", StringComparison.OrdinalIgnoreCase))
                        UnityEngine.Object.Destroy(c);
                }
            }
            catch { }
        }

        // =====================================================================
        // PERMANENT LIVE-STREAM BUTTON IN VANILLA HOME SCRIM-INVITE SLOT
        // =====================================================================
        public static void EnsureHomeLiveStreamButton(HomeWindow_rd2 home)
        {
            if (!MatchCenterConfig.EnableHomeLiveStreamButton.Value) return;
            if (home == null) return;

            try
            {
                if (home.skrimsHolder == null) return;
                var holder = home.skrimsHolder;

                // Hide uninitialized placeholder HomeSkrimInvite slots ("#2 Navi are calling").
                int realScrimCount = 0;
                if (home.skrims != null)
                {
                    for (int i = 0; i < home.skrims.Length; i++)
                    {
                        var s = home.skrims[i];
                        if (s == null) continue;
                        bool isReal = home._isSkirmishAvailableToday && s._opponent != null;
                        if (!isReal)
                            s.gameObject.SetActive(false);
                        else
                            realScrimCount++;
                    }
                }

                if (home.noSkrims != null)
                    home.noSkrims.gameObject.SetActive(false);

                // Ensure the scrim/activity container and its CanvasGroup are visible and raycastable.
                if (home.skrimsTitle != null)
                    home.skrimsTitle.SetActive(true);
                holder.gameObject.SetActive(true);

                var holderCg = holder.GetComponent<CanvasGroup>();
                if (holderCg != null)
                {
                    holderCg.alpha = 1f;
                    holderCg.interactable = true;
                    holderCg.blocksRaycasts = true;
                }

                // Ensure VerticalLayoutGroup on skrimsHolder stacks cleanly and NEVER collapses vanilla HomeSkrimInvite rows.
                var vlg = holder.GetComponent<VerticalLayoutGroup>();
                if (vlg != null)
                {
                    vlg.spacing = Math.Max(vlg.spacing, 8f);
                    vlg.childControlWidth = true;
                    vlg.childControlHeight = true;
                    vlg.childForceExpandWidth = true;
                    vlg.childForceExpandHeight = false;
                }

                // Assign explicit LayoutElement heights to active vanilla HomeSkrimInvite rows so they never collapse to 0px and overlap our card.
                if (home.skrims != null)
                {
                    for (int i = 0; i < home.skrims.Length; i++)
                    {
                        var s = home.skrims[i];
                        if (s == null || !s.gameObject.activeSelf) continue;
                        var le = s.gameObject.GetComponent<LayoutElement>() ?? s.gameObject.AddComponent<LayoutElement>();
                        le.minHeight = 68f;
                        le.preferredHeight = 68f;
                        le.flexibleHeight = 0f;
                    }
                }

                var existing = holder.Find(HomeLiveCardName);
                GameObject cardGo;
                if (existing != null)
                {
                    cardGo = existing.gameObject;
                    cardGo.SetActive(true);
                    cardGo.transform.SetSiblingIndex(0);
                    _homeLiveCardRt = cardGo.GetComponent<RectTransform>();
                    _homeLivePillRt = cardGo.transform.Find("GoLivePill")?.GetComponent<RectTransform>();
                    var existingBtn = cardGo.GetComponent<Button>();
                    if (existingBtn != null)
                    {
                        existingBtn.interactable = true;
                        UiClickRouter.Bind(existingBtn, () => OpenCstvHub(1), "HomeLiveCard");
                    }
                    var existingPillBtn = _homeLivePillRt != null ? _homeLivePillRt.GetComponent<Button>() : null;
                    if (existingPillBtn != null)
                    {
                        existingPillBtn.interactable = true;
                        UiClickRouter.Bind(existingPillBtn, () => OpenCstvHub(1), "HomeLiveBtn");
                    }
                }
                else
                {
                    cardGo = BuildHomeLiveCard(holder);
                }

                // Clear raycastTarget on any decorative non-Button direct child of trainingsHolder so nothing swallows clicks.
                for (int i = 0; i < holder.childCount; i++)
                {
                    var ch = holder.GetChild(i);
                    if (ch == null || ch.gameObject == cardGo) continue;
                    if (ch.GetComponent<HomeSkrimInvite>() != null || ch.GetComponent<Button>() != null) continue;
                    var chImg = ch.GetComponent<Image>();
                    if (chImg != null) chImg.raycastTarget = false;
                }

                // Mount a crisp unobstructed "● 立即开播" pill directly on the "» 邀请" header bar too!
                EnsureHeaderLiveButton(home.skrimsTitle);
                _homeRootCanvas = holder.GetComponentInParent<Canvas>();

                // If holder has no VerticalLayoutGroup, manually position our card at top and shift real scrim cards cleanly below it.
                if (vlg == null)
                {
                    var cardRt = cardGo.GetComponent<RectTransform>();
                    if (cardRt != null)
                    {
                        cardRt.anchorMin = new Vector2(0f, 1f);
                        cardRt.anchorMax = new Vector2(1f, 1f);
                        cardRt.pivot = new Vector2(0.5f, 1f);
                        cardRt.anchoredPosition = new Vector2(0f, -4f);
                        cardRt.sizeDelta = new Vector2(-12f, 60f);
                    }
                    float curY = -72f;
                    if (home.skrims != null)
                    {
                        for (int i = 0; i < home.skrims.Length; i++)
                        {
                            var s = home.skrims[i];
                            if (s == null || !s.gameObject.activeSelf) continue;
                            var srt = s.GetComponent<RectTransform>();
                            if (srt != null)
                            {
                                srt.anchorMin = new Vector2(0f, 1f);
                                srt.anchorMax = new Vector2(1f, 1f);
                                srt.pivot = new Vector2(0.5f, 1f);
                                srt.anchoredPosition = new Vector2(0f, curY);
                                curY -= 74f;
                            }
                        }
                    }
                }

                RefreshHomeLiveCardText(realScrimCount);

                // Sync skrimsHolder height to actual active children.
                SyncScrimsHolderHeight(home, holder, realScrimCount);
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] EnsureHomeLiveStreamButton error: {ex.Message}");
            }
        }

        private static GameObject BuildHomeLiveCard(RectTransform holder)
        {
            var card = UiTheme.CreatePanel(HomeLiveCardName, holder,
                UiTheme.BgPanel,
                new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, Vector2.zero, rounded: true);
            card.raycastTarget = true;
            UiTheme.AddBorderOutline(card.gameObject, UiTheme.BorderStrong, 1.2f);
            UiTheme.SetRowHeight(card.gameObject, 60f);
            card.transform.SetSiblingIndex(0);

            // Single Button on the entire card; all inner visuals have raycastTarget = false for reliable clicks.
            var cardBtn = card.gameObject.AddComponent<Button>();
            cardBtn.targetGraphic = card;
            var cb = cardBtn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.12f, 1.14f, 1.24f, 1f);
            cb.pressedColor = new Color(0.88f, 0.88f, 0.94f, 1f);
            cardBtn.colors = cb;
            UiClickRouter.Bind(cardBtn, () => OpenCstvHub(1), "HomeLiveCard");

            Color accent = UiTheme.GetPrimaryAccent();

            // Left accent bar
            var accentBar = UiTheme.CreatePanel("LiveAccentBar", card.transform, accent,
                new Vector2(0, 0), new Vector2(0, 1), new Vector2(2, 8), new Vector2(5, -8), rounded: true, pill: true);
            accentBar.raycastTarget = false;

            // LIVE badge pill
            var badge = UiTheme.CreatePanel("LivePill", card.transform, accent,
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14, -12), new Vector2(68, 12), rounded: true, pill: true);
            badge.raycastTarget = false;
            UiTheme.CreateText("Dot", badge.transform, "● LIVE", 11f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);

            // Title & status subtitle
            UiTheme.CreateText("Title", card.transform, "直播中心  ·  开箱 / 杂谈 / 天梯", 13.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0, 0.48f), new Vector2(1, 1f), new Vector2(76, 0), new Vector2(-104, -4));

            _homeLiveSubTxt = UiTheme.CreateText("Sub", card.transform, "", 11.5f, UiTheme.TextSecondary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                new Vector2(0, 0f), new Vector2(1, 0.50f), new Vector2(76, 4), new Vector2(-104, 0));

            // Right CTA pill with its own dedicated Button (works via UGUI Button.Press AND direct hit-test guard!)
            var ctaPill = UiTheme.CreatePanel("GoLivePill", card.transform, accent,
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-96, -15), new Vector2(-10, 15), rounded: true, pill: true);
            ctaPill.raycastTarget = true;
            var ctaBtn = ctaPill.gameObject.AddComponent<Button>();
            ctaBtn.targetGraphic = ctaPill;
            ctaBtn.transition = Selectable.Transition.None;
            UiClickRouter.Bind(ctaBtn, () => OpenCstvHub(1), "HomeLiveBtn");

            _homeLiveBtnTxt = UiTheme.CreateText("Lbl", ctaPill.transform, "立即开播", 12.5f, Color.white,
                TextAlignmentOptions.Center, FontStyles.Bold);

            _homeLiveCardRt = card.rectTransform;
            _homeLivePillRt = ctaPill.rectTransform;

            return card.gameObject;
        }

        private static void EnsureHeaderLiveButton(GameObject skrimsTitle)
        {
            if (skrimsTitle == null) return;
            try
            {
                var existing = skrimsTitle.transform.Find(HomeHeaderLiveBtnName);
                if (existing != null)
                {
                    _homeHeaderLiveBtnRt = existing.GetComponent<RectTransform>();
                    var b = existing.GetComponent<Button>();
                    if (b != null) UiClickRouter.Bind(b, () => OpenCstvHub(1), "HomeHeaderLiveBtn");
                    return;
                }

                var btn = UiTheme.CreateButton(HomeHeaderLiveBtnName, skrimsTitle.transform, "● 立即开播", 11.5f,
                    UiTheme.GetPrimaryAccent(), Color.white,
                    () => OpenCstvHub(1),
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                    new Vector2(-96f, -12f), new Vector2(-4f, 12f), pill: true);
                _homeHeaderLiveBtnRt = btn.GetComponent<RectTransform>();
            }
            catch { }
        }

        private static void SyncScrimsHolderHeight(HomeWindow_rd2 home, RectTransform holder, int realScrimCount)
        {
            if (holder == null) return;
            try
            {
                var vlg = holder.GetComponent<VerticalLayoutGroup>();
                float spacing = vlg != null ? vlg.spacing : 6f;
                float padV = vlg != null ? (vlg.padding.top + vlg.padding.bottom) : 8f;

                float totalChildH = 60f;
                int activeCount = 1;
                if (home?.skrims != null && realScrimCount > 0)
                {
                    for (int i = 0; i < home.skrims.Length; i++)
                    {
                        var s = home.skrims[i];
                        if (s == null || !s.gameObject.activeSelf) continue;
                        var srt = s.GetComponent<RectTransform>();
                        float sh = (srt != null && srt.rect.height > 20f) ? srt.rect.height : 68f;
                        totalChildH += sh;
                        activeCount++;
                    }
                }

                float targetH = padV + totalChildH + Math.Max(0, activeCount - 1) * spacing + 4f;
                if (Math.Abs(targetH - _lastScrimHolderHeight) < 1f && Math.Abs(holder.sizeDelta.y - targetH) < 1f)
                    return;
                _lastScrimHolderHeight = targetH;

                var csf = holder.GetComponent<ContentSizeFitter>();
                if (csf != null)
                    csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                var le = holder.GetComponent<LayoutElement>() ?? holder.gameObject.AddComponent<LayoutElement>();
                le.minHeight = targetH;
                le.preferredHeight = targetH;
                le.flexibleHeight = 0f;

                holder.sizeDelta = new Vector2(holder.sizeDelta.x, targetH);
                UiTheme.ForceRebuildLayout(holder);
            }
            catch { }
        }

        private static void RefreshHomeLiveCardText(int realScrimCount)
        {
            if (_homeLiveSubTxt == null) return;
            try
            {
                var players = ProLifeEngine.GetUserPlayers();
                int readyCount = 0;
                for (int i = 0; i < players.Count; i++)
                    if (!ProLifeEngine.HasStreamedToday(players[i].Id))
                        readyCount++;

                int pendingOffers = LifeStateStore.Current.PendingReplacementOffers?.Count ?? 0;
                if (pendingOffers > 0)
                    _homeLiveSubTxt.text = $"<color=#F59E0B>★ {pendingOffers} 项 VRS 递补邀请待确认</color> · 点击选择开播模式";
                else
                    _homeLiveSubTxt.text = $"点击选：CS2转盘开箱 / 杂谈(含AI接口) / 真进比赛天梯";

                if (_homeLiveBtnTxt != null)
                    _homeLiveBtnTxt.text = "立即开播";
            }
            catch { }
        }
    }
}
