using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// Integrates CSTV Hub and HLTV Match Detail directly into the native game UI:
    /// 1. Native full-content viewport host docked beside the left sidebar and below the top bar.
    /// 2. Native cloned "CSTV" button registered in TopMenuLogoAndName._allLeftButtons.
    /// 3. MainWindows.OnWindowSwitched coordination so native sidebar switching hides custom pages cleanly.
    /// 4. Permanent live-stream button inside HomeWindow_rd2's scrim-invitation slot.
    /// </summary>
    internal static class NativeShellIntegration
    {
        private const string CstvButtonName = "cstv";
        private const string ViewportHostName = "HullNativeViewportHost";
        private const string HomeLiveCardName = "HullHomeLiveStreamCard";

        private static GameObject _viewportHostGo;
        private static RectTransform _viewportHostRt;
        private static Button _sidebarButton;
        private static MainWindows _subscribedMainWindows;
        private static Il2CppSystem.Action<string> _windowSwitchedHandler;
        private static string _returnWindowName = "home";
        private static int _returnToCstvTab = -1;
        private static bool _suppressSwitchHide;
        private static Vector2Int _lastScreenSize;
        private static TextMeshProUGUI _homeLiveSubTxt;
        private static TextMeshProUGUI _homeLiveBtnTxt;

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
                HideCustomPagesOnly();
                return;
            }

            if (Screen.width != _lastScreenSize.x || Screen.height != _lastScreenSize.y)
            {
                _lastScreenSize = new Vector2Int(Screen.width, Screen.height);
                SyncViewportBounds();
            }

            // If a vanilla window reactivated through a direct navigation path, hide our custom view.
            if (IsAnyCustomScreenOpen)
            {
                try
                {
                    var mw = MainWindows.Instance;
                    var cur = mw?._currentWindow;
                    if (cur != null && cur.gameObject.activeSelf && cur.IsShown)
                    {
                        var rt = cur.GetComponent<RectTransform>();
                        if (rt == null || rt.anchoredPosition.magnitude < 4000f)
                            HideCustomPagesOnly();
                    }
                }
                catch { }
            }
        }

        public static void OpenCstvHub(int tabIndex = 0)
        {
            if (!IsInCareerScene()) return;
            EnsureInitialized();
            if (_viewportHostRt == null) return;

            CaptureReturnWindowIfFromVanilla();
            _returnToCstvTab = -1;

            if (MatchCenterPlugin.MatchDetailPanel != null && MatchCenterPlugin.MatchDetailPanel.IsOpen)
                MatchCenterPlugin.MatchDetailPanel.HideInternal();

            PrepareNativeFrame("CSTV  ·  职业赛事与生态中心", "全球赛程 · 天梯直播 · 娱乐生态 · 赛程调度", CstvButtonName);
            _viewportHostGo.SetActive(true);
            SyncViewportBounds();

            MatchCenterPlugin.ProLifeHub ??= new ProLifeHubPanel(MatchCenterPlugin.MatchDetailPanel);
            MatchCenterPlugin.ProLifeHub.ShowDocked(tabIndex);
        }

        public static void OpenMatchDetail(DataMatch match, int fromCstvTab = -1)
        {
            if (match == null || !IsInCareerScene()) return;
            EnsureInitialized();
            if (_viewportHostRt == null) return;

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

            PrepareNativeFrame("比赛详情", subtitle, fromCstvTab >= 0 ? CstvButtonName : "");
            _viewportHostGo.SetActive(true);
            SyncViewportBounds();

            MatchCenterPlugin.MatchDetailPanel ??= new HltvMatchDetailPanel();
            MatchCenterPlugin.MatchDetailPanel.ShowDocked(match);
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

            HideCustomPagesOnly();
            RestorePreviousVanillaWindow();
        }

        public static void HideCustomPagesOnly()
        {
            if (MatchCenterPlugin.MatchDetailPanel != null)
                MatchCenterPlugin.MatchDetailPanel.HideInternal();
            if (MatchCenterPlugin.ProLifeHub != null)
                MatchCenterPlugin.ProLifeHub.HideInternal();
            if (_viewportHostGo != null)
                _viewportHostGo.SetActive(false);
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

        private static void PrepareNativeFrame(string title, string subtitle, string highlightButtonName)
        {
            try
            {
                var mw = MainWindows.Instance;
                if (mw == null) return;

                mw.OffAll();
                if (mw._currentWindow != null)
                    mw._currentWindow.IsShown = false;

                if (mw._nameWindow != null)
                    mw._nameWindow.text = title ?? "";
                if (mw._twoNameWindow != null)
                    mw._twoNameWindow.text = subtitle ?? "";

                if (mw._topLogo != null)
                    mw._topLogo.SelectMenuButton(highlightButtonName ?? "");
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] PrepareNativeFrame error: {ex.Message}");
            }
        }

        private static void RestorePreviousVanillaWindow()
        {
            try
            {
                var mw = MainWindows.Instance;
                if (mw == null) return;
                string target = string.IsNullOrWhiteSpace(_returnWindowName) ? "home" : _returnWindowName;
                _suppressSwitchHide = true;
                try { mw.SwitchWindows(target); }
                finally { _suppressSwitchHide = false; }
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
        // NATIVE FULL-CONTENT VIEWPORT HOST
        // =====================================================================
        private static void EnsureViewportHost()
        {
            if (_viewportHostGo != null && _viewportHostRt != null)
                return;

            try
            {
                var mw = MainWindows.Instance;
                var home = mw?._home;
                if (home == null || home.transform.parent == null) return;

                var parent = home.transform.parent;
                var existing = parent.Find(ViewportHostName);
                if (existing != null)
                {
                    _viewportHostGo = existing.gameObject;
                    _viewportHostRt = existing.GetComponent<RectTransform>();
                    SyncViewportBounds();
                    return;
                }

                _viewportHostGo = new GameObject(ViewportHostName);
                _viewportHostRt = _viewportHostGo.AddComponent<RectTransform>();
                _viewportHostRt.SetParent(parent, false);

                // Place right after _home inside the native window stack so sidebar, top bar, and popups remain on top.
                int homeIdx = home.transform.GetSiblingIndex();
                _viewportHostRt.SetSiblingIndex(Math.Min(homeIdx + 1, parent.childCount - 1));

                _viewportHostRt.anchorMin = Vector2.zero;
                _viewportHostRt.anchorMax = Vector2.one;
                _viewportHostRt.pivot = new Vector2(0.5f, 0.5f);
                _viewportHostRt.localScale = Vector3.one;

                // Opaque deep-indigo canvas fill inside the content viewport so underlying 3D scene stays clean.
                var bg = _viewportHostGo.AddComponent<Image>();
                bg.color = UiTheme.BgCanvas;
                bg.raycastTarget = true;

                _viewportHostGo.SetActive(false);
                _lastScreenSize = new Vector2Int(Screen.width, Screen.height);
                SyncViewportBounds();
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] EnsureViewportHost error: {ex.Message}");
            }
        }

        public static void SyncViewportBounds()
        {
            if (_viewportHostRt == null) return;
            var parentRt = _viewportHostRt.parent as RectTransform;
            if (parentRt == null) return;

            float leftInset = 216f;
            float topInset = 88f;
            float rightInset = 16f;
            float bottomInset = 14f;

            try
            {
                var mw = MainWindows.Instance;
                var pRect = parentRt.rect;
                var corners = new Vector3[4];

                // Measure live right edge of left sidebar buttons in parent local space.
                if (mw?._topLogo?._allLeftButtons != null && mw._topLogo._allLeftButtons.Length > 0)
                {
                    float maxRightLocalX = float.MinValue;
                    for (int i = 0; i < mw._topLogo._allLeftButtons.Length; i++)
                    {
                        var b = mw._topLogo._allLeftButtons[i];
                        if (b == null || !b.gameObject.activeInHierarchy) continue;
                        var brt = b.GetComponent<RectTransform>();
                        if (brt == null) continue;
                        brt.GetWorldCorners(corners);
                        float rightLocal = parentRt.InverseTransformPoint(corners[2]).x;
                        if (rightLocal > maxRightLocalX) maxRightLocalX = rightLocal;
                    }

                    if (maxRightLocalX > float.MinValue)
                    {
                        float distFromLeft = maxRightLocalX - pRect.xMin;
                        // If parentRt is already inset to the right of the sidebar, use minimal padding.
                        leftInset = distFromLeft <= 24f ? 12f : Mathf.Clamp(distFromLeft + 14f, 188f, 340f);
                    }
                }

                // Measure live bottom edge of the top header bar in parent local space.
                float minTopLocalY = float.MaxValue;
                if (mw?._nameWindow != null)
                {
                    mw._nameWindow.rectTransform.GetWorldCorners(corners);
                    float botLocal = parentRt.InverseTransformPoint(corners[0]).y;
                    if (botLocal < minTopLocalY) minTopLocalY = botLocal;
                }
                if (CalendarController.Instance?._continueText != null)
                {
                    CalendarController.Instance._continueText.rectTransform.GetWorldCorners(corners);
                    float botLocal = parentRt.InverseTransformPoint(corners[0]).y;
                    if (botLocal < minTopLocalY) minTopLocalY = botLocal;
                }

                if (minTopLocalY < float.MaxValue)
                {
                    float distFromTop = pRect.yMax - minTopLocalY;
                    topInset = distFromTop <= 24f ? 10f : Mathf.Clamp(distFromTop + 16f, 76f, 132f);
                }
            }
            catch { }

            _viewportHostRt.anchorMin = Vector2.zero;
            _viewportHostRt.anchorMax = Vector2.one;
            _viewportHostRt.offsetMin = new Vector2(leftInset, bottomInset);
            _viewportHostRt.offsetMax = new Vector2(-rightInset, -topInset);
        }

        // =====================================================================
        // NATIVE LEFT SIDEBAR BUTTON ("CSTV")
        // =====================================================================
        public static void EnsureSidebarButton(TopMenuLogoAndName explicitLogo = null)
        {
            if (!MatchCenterConfig.EnableNativeSidebarEntry.Value) return;
            if (_sidebarButton != null) return;

            try
            {
                var topLogo = explicitLogo ?? MainWindows.Instance?._topLogo;
                if (topLogo == null || topLogo._allLeftButtons == null || topLogo._allLeftButtons.Length == 0)
                    return;

                Button template = null;
                Button tournamentsBtn = null;
                Button existingCstv = null;

                for (int i = 0; i < topLogo._allLeftButtons.Length; i++)
                {
                    var b = topLogo._allLeftButtons[i];
                    if (b == null) continue;
                    string n = b.name ?? "";
                    if (string.Equals(n, CstvButtonName, StringComparison.OrdinalIgnoreCase))
                    {
                        existingCstv = b;
                        break;
                    }
                    if (string.Equals(n, "statistic", StringComparison.OrdinalIgnoreCase))
                        template = b;
                    else if (string.Equals(n, "tournaments", StringComparison.OrdinalIgnoreCase))
                        tournamentsBtn = b;
                }

                if (existingCstv != null)
                {
                    _sidebarButton = existingCstv;
                    WireSidebarButton(existingCstv);
                    return;
                }

                template ??= tournamentsBtn ?? topLogo._allLeftButtons[0];
                if (template == null || template.transform.parent == null) return;

                var parent = template.transform.parent;
                var existingChild = parent.Find(CstvButtonName);
                GameObject btnGo;
                if (existingChild != null)
                {
                    btnGo = existingChild.gameObject;
                }
                else
                {
                    btnGo = UnityEngine.Object.Instantiate(template.gameObject, parent);
                    btnGo.name = CstvButtonName;
                    PlaceClonedSidebarButton(btnGo, template, topLogo);
                }

                // Strip localization bindings so Unity Localization does not overwrite "CSTV".
                StripLocalizationComponents(btnGo);

                var texts = btnGo.GetComponentsInChildren<TMP_Text>(true);
                if (texts != null)
                {
                    for (int i = 0; i < texts.Length; i++)
                    {
                        if (texts[i] == null) continue;
                        // Keep short badge counters hidden if cloned; set main label to CSTV.
                        if (i == 0) texts[i].text = "CSTV";
                        else texts[i].text = "";
                    }
                }

                var cstvBtn = btnGo.GetComponent<Button>();
                if (cstvBtn == null) return;

                WireSidebarButton(cstvBtn);
                topLogo.RegisterMenuButton(cstvBtn);
                _sidebarButton = cstvBtn;

                MatchCenterPlugin.LogSource?.LogInfo("[HullMatchCenter] Registered native sidebar button: CSTV");
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] EnsureSidebarButton error: {ex.Message}");
            }
        }

        private static void WireSidebarButton(Button btn)
        {
            btn.onClick = new Button.ButtonClickedEvent();
            btn.onClick.AddListener((UnityAction)(() => OpenCstvHub(0)));
            btn.interactable = true;
        }

        private static void PlaceClonedSidebarButton(GameObject clonedGo, Button template, TopMenuLogoAndName topLogo)
        {
            var parent = template.transform.parent;
            bool hasLayoutGroup = parent.GetComponent<LayoutGroup>() != null;
            if (hasLayoutGroup)
            {
                clonedGo.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
                UiTheme.ForceRebuildLayout(parent as RectTransform);
                return;
            }

            // Fixed anchored positions: insert directly below "statistic" and shift lower non-setting buttons only if needed.
            var cloneRt = clonedGo.GetComponent<RectTransform>();
            var tplRt = template.GetComponent<RectTransform>();
            if (cloneRt == null || tplRt == null) return;

            var sameParentBtns = new List<(Button btn, RectTransform rt, float y)>();
            for (int i = 0; i < topLogo._allLeftButtons.Length; i++)
            {
                var b = topLogo._allLeftButtons[i];
                if (b == null || b.transform.parent != parent) continue;
                var rt = b.GetComponent<RectTransform>();
                if (rt != null) sameParentBtns.Add((b, rt, rt.anchoredPosition.y));
            }
            sameParentBtns.Sort((a, b) => b.y.CompareTo(a.y)); // top to bottom

            float stepY = Math.Max(34f, tplRt.rect.height + 4f);
            for (int i = 0; i < sameParentBtns.Count - 1; i++)
            {
                float d = sameParentBtns[i].y - sameParentBtns[i + 1].y;
                if (d >= 24f && d <= 52f)
                {
                    stepY = d;
                    break;
                }
            }

            float tplY = tplRt.anchoredPosition.y;
            float targetY = tplY - stepY;

            // Check whether the next button below template would overlap targetY.
            var belowBtns = sameParentBtns.Where(x => x.y < tplY - 4f).ToList();
            if (belowBtns.Count > 0)
            {
                float nextY = belowBtns[0].y;
                float neededShift = (nextY + stepY * 0.92f) - targetY;
                if (neededShift > 0f)
                {
                    // Find bottom-most "setting" button so shifted items never touch it.
                    var settingEntry = belowBtns.FirstOrDefault(x =>
                        x.btn.name.IndexOf("setting", StringComparison.OrdinalIgnoreCase) >= 0);
                    float maxShift = neededShift;
                    if (settingEntry.rt != null)
                    {
                        var lowestNonSetting = belowBtns
                            .Where(x => x.btn != settingEntry.btn)
                            .OrderBy(x => x.y)
                            .FirstOrDefault();
                        if (lowestNonSetting.rt != null)
                        {
                            float availGap = (lowestNonSetting.y - settingEntry.y) - stepY * 1.15f;
                            maxShift = Mathf.Clamp(neededShift, 0f, Math.Max(0f, availGap));
                        }
                    }

                    if (maxShift > 1f)
                    {
                        foreach (var item in belowBtns)
                        {
                            if (item.btn.name.IndexOf("setting", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                            var pos = item.rt.anchoredPosition;
                            pos.y -= maxShift;
                            item.rt.anchoredPosition = pos;
                        }
                    }
                }
            }

            cloneRt.anchoredPosition = new Vector2(tplRt.anchoredPosition.x, targetY);
            clonedGo.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
        }

        private static void StripLocalizationComponents(GameObject go)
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
                    if (typeName.IndexOf("Localize", StringComparison.OrdinalIgnoreCase) >= 0)
                        UnityEngine.Object.DestroyImmediate(c);
                }
            }
            catch { }
        }

        // =====================================================================
        // PERMANENT LIVE-STREAM ENTRY IN VANILLA HOME SCRIM-INVITE SLOT
        // =====================================================================
        public static void EnsureHomeLiveStreamButton(HomeWindow_rd2 home)
        {
            if (!MatchCenterConfig.EnableHomeLiveStreamButton.Value) return;
            if (home == null) return;

            try
            {
                Transform targetParent = home.skrimsHolder != null
                    ? home.skrimsHolder.transform
                    : (home.orgRt != null ? home.orgRt.parent : null);
                if (targetParent == null) return;

                // Keep the native scrim-invitation slot visible even on days with zero vanilla scrim invites.
                if (home.skrimsHolder != null && !home.skrimsHolder.gameObject.activeSelf)
                    home.skrimsHolder.gameObject.SetActive(true);
                if (home.skrimsTitle != null && !home.skrimsTitle.activeSelf)
                    home.skrimsTitle.SetActive(true);

                var existing = targetParent.Find(HomeLiveCardName);
                bool hasLayout = targetParent.GetComponent<LayoutGroup>() != null;
                if (!hasLayout && home.noSkrims != null && !HasAnyActiveScrimInvite(home))
                    home.noSkrims.gameObject.SetActive(false);

                if (existing != null)
                {
                    existing.gameObject.SetActive(true);
                    if (!hasLayout && existing is RectTransform ert)
                        ert.anchoredPosition = new Vector2(0f, ComputeNonOverlappingScrimY(home));
                    RefreshHomeLiveCardText();
                    UiTheme.ForceRebuildLayout(targetParent as RectTransform);
                    return;
                }

                // Build a compact native-styled card matching the dark Home aesthetic with a crimson LIVE badge.
                var card = UiTheme.CreatePanel(HomeLiveCardName, targetParent,
                    new Color(0.105f, 0.115f, 0.185f, 0.96f),
                    new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, Vector2.zero, rounded: true);
                UiTheme.AddBorderOutline(card.gameObject, new Color(0.42f, 0.36f, 0.82f, 0.65f), 1.1f);

                if (hasLayout)
                {
                    UiTheme.SetRowHeight(card.gameObject, 64f);
                    card.transform.SetSiblingIndex(0);
                }
                else
                {
                    var rt = card.rectTransform;
                    rt.anchorMin = new Vector2(0f, 1f);
                    rt.anchorMax = new Vector2(1f, 1f);
                    rt.pivot = new Vector2(0.5f, 1f);
                    float yOffset = ComputeNonOverlappingScrimY(home);
                    rt.anchoredPosition = new Vector2(0f, yOffset);
                    rt.sizeDelta = new Vector2(0f, 64f);
                }

                // Left LIVE accent bar
                UiTheme.CreatePanel("LiveAccentBar", card.transform, UiTheme.AccentCrimson,
                    new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 6), new Vector2(4, -6), rounded: false);

                // LIVE indicator pill
                var badge = UiTheme.CreatePanel("LivePill", card.transform, new Color(0.78f, 0.18f, 0.30f, 0.95f),
                    new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(12, -12), new Vector2(68, 12), rounded: true, pill: true);
                UiTheme.CreateText("Dot", badge.transform, "● LIVE", 11f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);

                // Title & dynamic status subtitle
                UiTheme.CreateText("Title", card.transform, "天梯直播  ·  职业生态中心", 14f, UiTheme.TextPrimary,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                    new Vector2(0, 0.5f), new Vector2(1, 1f), new Vector2(78, 0), new Vector2(-106, -4));

                _homeLiveSubTxt = UiTheme.CreateText("Sub", card.transform, "", 12f, UiTheme.TextSecondary,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                    new Vector2(0, 0f), new Vector2(1, 0.52f), new Vector2(78, 4), new Vector2(-106, 0));

                // Click whole card -> jump directly to Tab 1 (Live Ladder Stream)
                var cardBtn = card.gameObject.AddComponent<Button>();
                cardBtn.targetGraphic = card;
                var cb = cardBtn.colors;
                cb.normalColor = Color.white;
                cb.highlightedColor = new Color(1.08f, 1.08f, 1.16f, 1f);
                cb.pressedColor = new Color(0.90f, 0.90f, 0.96f, 1f);
                cardBtn.colors = cb;
                cardBtn.onClick.AddListener((UnityAction)(() => OpenCstvHub(1)));

                // Right CTA button
                var cta = UiTheme.CreateButton("GoLiveBtn", card.transform, "立即开播", 12.5f, UiTheme.AccentCrimson, Color.white,
                    () => OpenCstvHub(1),
                    new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-98, -16), new Vector2(-10, 16), pill: true);
                _homeLiveBtnTxt = cta.GetComponentInChildren<TextMeshProUGUI>();

                RefreshHomeLiveCardText();
                UiTheme.ForceRebuildLayout(targetParent as RectTransform);
                if (targetParent.parent is RectTransform gp)
                    UiTheme.ForceRebuildLayout(gp);
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] EnsureHomeLiveStreamButton error: {ex.Message}");
            }
        }

        private static bool HasAnyActiveScrimInvite(HomeWindow_rd2 home)
        {
            if (home?.skrims == null) return false;
            for (int i = 0; i < home.skrims.Length; i++)
                if (home.skrims[i] != null && home.skrims[i].gameObject.activeSelf)
                    return true;
            return false;
        }

        private static float ComputeNonOverlappingScrimY(HomeWindow_rd2 home)
        {
            if (home.skrims == null || home.skrims.Length == 0) return 0f;
            float lowestBottom = 0f;
            bool anyActive = false;
            for (int i = 0; i < home.skrims.Length; i++)
            {
                var s = home.skrims[i];
                if (s == null || !s.gameObject.activeSelf) continue;
                var rt = s.GetComponent<RectTransform>();
                if (rt == null) continue;
                anyActive = true;
                float bot = rt.anchoredPosition.y - rt.rect.height;
                if (bot < lowestBottom) lowestBottom = bot;
            }
            return anyActive ? lowestBottom - 8f : 0f;
        }

        private static void RefreshHomeLiveCardText()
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
                {
                    _homeLiveSubTxt.text = $"<color=#F59E0B>★ 有 {pendingOffers} 项 VRS 递补邀请待处理</color> · 今日可开播 {readyCount} 人";
                }
                else if (readyCount > 0)
                {
                    _homeLiveSubTxt.text = $"今日 {readyCount} 名队员可开播 · 涨 PR / 收礼物（零 VRS）";
                }
                else
                {
                    _homeLiveSubTxt.text = "全队今日已播 · 可进入开箱 / 慈善赛 / 赛程调度";
                }

                if (_homeLiveBtnTxt != null)
                    _homeLiveBtnTxt.text = readyCount > 0 ? "立即开播" : "进入中心";
            }
            catch { }
        }
    }
}
