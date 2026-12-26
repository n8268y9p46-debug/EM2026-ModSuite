using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// Grouped deep purple-indigo sidebar (220px) + modern top bar & split Continue/Skip button.
    /// All vanilla references are cached once at build time to keep frame updates near zero cost.
    /// </summary>
    internal static class ModernSidebarAndTopBarModule
    {
        private const string SidebarRootName = "HullModernSidebar";
        private const string EyebrowObjName = "HullHeaderEyebrow";
        private const float SidebarWidth = 220f;
        private const float ItemHeight = 35f;

        private sealed class NavGroupDef
        {
            public readonly string Title;
            public readonly (string Key, string FallbackLabel)[] Items;

            public NavGroupDef(string title, params (string Key, string FallbackLabel)[] items)
            {
                Title = title;
                Items = items;
            }
        }

        private sealed class SidebarNavItem
        {
            public string Key;
            public string GroupTitle;
            public string FallbackLabel;
            public GameObject Go;
            public Button Button;
            public CanvasGroup Cg;
            public Image PillBg;
            public Image PillBorder;
            public RawImage GlowFade;
            public Image AccentBar;
            public Image IconImg;
            public RawImage CustomIconRaw;
            public TextMeshProUGUI LabelTxt;
            public GameObject BadgeGo;
            public Image BadgeBg;
            public TextMeshProUGUI BadgeTxt;

            // Cached vanilla references (zero Find/GetComponent in Tick!)
            public Transform VanillaTr;
            public TMP_Text VanillaLabelTxt;
            public GameObject VanillaLockGo;
            public GameObject VanillaIndGo;
            public TMP_Text VanillaBadgeTxt;

            public bool IsActive;
            public bool IsHovered;
            public bool IsLocked;
            public string LastBadge;
            public string LastRawLabel;
        }

        private static readonly NavGroupDef[] Groups =
        {
            new("生涯", ("home", "首页"), ("inbox", "邮件"), ("talk", "交谈")),
            new("战队与备战", ("squad", "阵容"), ("staffsquad", "员工"), ("training", "训练"), ("tactic", "策略")),
            new("招募", ("scouting", "球探"), ("transfers", "转会")),
            new("赛事", ("tournaments", "赛事"), ("statistic", "统计"), ("EMCstv", "CSTV")),
            new("俱乐部管理", ("basecamp", "基地"), ("shop", "商店"), ("sponsors", "赞助商"), ("finances", "财务"))
        };

        private static readonly Regex TagStripRegex = new("<[^>]+>", RegexOptions.Compiled);

        // Cached sidebar handles
        private static GameObject _sidebarRoot;
        private static Transform _vanillaLeftMenu;
        private static CanvasGroup _vanillaLeftMenuCg;
        private static readonly List<SidebarNavItem> _items = new();
        private static readonly List<IntPtr> _boundPointers = new();

        // Cached Club Crest handles
        private static Image _crestLogoImg;
        private static Image _crestCardBg;
        private static TextMeshProUGUI _crestTeamTxt;
        private static TextMeshProUGUI _crestManagerTxt;
        private static TMP_Text _vanillaMgrTxt;
        private static TMP_Text _vanillaClubTxt;
        private static Image _vanillaClubLogoImg;
        private static string _crestTeamId;

        // Cached TopBar handles
        private static Transform _topMenu;
        private static Image[] _vanillaTopBgs;
        private static CanvasGroup _vanillaLogoOrgCg;
        private static GameObject _vanillaGreenLightGo;
        private static TextMeshProUGUI _eyebrowTxt;
        private static RawImage _continueBg;
        private static RawImage _skipBg;
        private static bool _continueHovered;
        private static bool _skipHovered;
        private static bool _topBarStyled;
        private static float _syncTimer;
        private static string _lastActiveKey;
        private static bool _lastCstvOpen;

        public static bool IsModernSidebarActive =>
            MatchCenterConfig.EnableGlobalUiOverhaul.Value && _sidebarRoot != null && _sidebarRoot.activeInHierarchy;

        public static void Tick()
        {
            if (!MatchCenterConfig.EnableGlobalUiOverhaul.Value)
                return;

            if (!NativeShellIntegration.IsInCareerScene())
            {
                TeardownHandles();
                return;
            }

            try
            {
                EnsureSidebarBuilt();
                KeepVanillaMenuHidden();
                EnsureTopBarStyled();

                // Fast event-driven check for active tab switch (zero allocations)
                string curWin = "";
                try { curWin = MainWindows.Instance?.CurrentWindowName ?? ""; } catch { }
                bool cstvOpen = NativeShellIntegration.IsAnyCustomScreenOpen;
                if (cstvOpen != _lastCstvOpen || !string.Equals(curWin, _lastActiveKey, StringComparison.Ordinal))
                {
                    _lastCstvOpen = cstvOpen;
                    _lastActiveKey = curWin;
                    SyncActiveHighlights(curWin, cstvOpen);
                    SyncHeaderEyebrow(curWin, cstvOpen);
                }

                // Lightweight badge/crest poll every 0.55s using ONLY cached references
                _syncTimer -= Time.unscaledDeltaTime;
                if (_syncTimer <= 0f)
                {
                    _syncTimer = 0.55f;
                    SyncCrestCard();
                    SyncBadgesAndLocks();
                    RefreshContinueColors();
                }
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] ModernSidebarAndTopBar Tick error: {ex.Message}");
            }
        }

        public static void ForceRefreshNow()
        {
            _syncTimer = 0f;
            if (!MatchCenterConfig.EnableGlobalUiOverhaul.Value) return;
            try
            {
                string curWin = MainWindows.Instance?.CurrentWindowName ?? "";
                bool cstvOpen = NativeShellIntegration.IsAnyCustomScreenOpen;
                _lastCstvOpen = cstvOpen;
                _lastActiveKey = curWin;
                if (_sidebarRoot != null)
                {
                    SyncCrestCard();
                    SyncActiveHighlights(curWin, cstvOpen);
                    SyncBadgesAndLocks();
                }
                if (_topMenu != null)
                {
                    SyncHeaderEyebrow(curWin, cstvOpen);
                    RefreshContinueColors();
                }
            }
            catch { }
        }

        private static void TeardownHandles()
        {
            for (int i = 0; i < _boundPointers.Count; i++)
                UiClickRouter.UnbindPointer(_boundPointers[i]);
            _boundPointers.Clear();
            _items.Clear();

            _sidebarRoot = null;
            _vanillaLeftMenu = null;
            _vanillaLeftMenuCg = null;
            _crestLogoImg = null;
            _crestCardBg = null;
            _crestTeamTxt = null;
            _crestManagerTxt = null;
            _vanillaMgrTxt = null;
            _vanillaClubTxt = null;
            _vanillaClubLogoImg = null;
            _crestTeamId = null;

            _topMenu = null;
            _vanillaTopBgs = null;
            _vanillaLogoOrgCg = null;
            _vanillaGreenLightGo = null;
            _eyebrowTxt = null;
            _continueBg = null;
            _skipBg = null;
            _continueHovered = false;
            _skipHovered = false;
            _topBarStyled = false;
            _lastActiveKey = null;
            _lastCstvOpen = false;
        }

        // =====================================================================
        // MODERN GROUPED DEEP-INDIGO SIDEBAR
        // =====================================================================
        private static void EnsureSidebarBuilt()
        {
            if (_sidebarRoot != null) return;

            var mainWindowsGo = GameObject.Find("Canvas/MainWindows");
            var leftMenuGo = GameObject.Find("Canvas/MainWindows/LeftMenu") ?? GameObject.Find("LeftMenu");
            if (mainWindowsGo == null || leftMenuGo == null) return;

            _vanillaLeftMenu = leftMenuGo.transform;
            _vanillaLeftMenuCg = leftMenuGo.GetComponent<CanvasGroup>() ?? leftMenuGo.AddComponent<CanvasGroup>();
            KeepVanillaMenuHidden();

            var old = mainWindowsGo.transform.Find(SidebarRootName);
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);

            _items.Clear();
            for (int i = 0; i < _boundPointers.Count; i++)
                UiClickRouter.UnbindPointer(_boundPointers[i]);
            _boundPointers.Clear();

            var rootGo = UiTheme.CreateRect(SidebarRootName, mainWindowsGo.transform,
                new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(0f, 0f), new Vector2(SidebarWidth, 0f));
            _sidebarRoot = rootGo;

            // Isolate sidebar inside its own nested Canvas + GraphicRaycaster so hover/active changes
            // rebuild ONLY these 18 items instead of re-batching the entire 2000+ Graphic active window!
            var sideCanvas = rootGo.AddComponent<Canvas>();
            sideCanvas.overrideSorting = false;
            rootGo.AddComponent<GraphicRaycaster>();

            var railBg = rootGo.AddComponent<Image>();
            railBg.color = UiTheme.BgSidebar;
            railBg.raycastTarget = true;

            var rightEdge = UiTheme.CreatePanel("RightEdge", rootGo.transform, UiTheme.BorderSubtle,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-1f, 0f), Vector2.zero, rounded: false);
            rightEdge.raycastTarget = false;

            BuildCrestCard(rootGo.transform);

            // Clipped + scrollable middle navigation viewport so 21:9/32:9/720p viewports never overlap Glossary/Settings.
            var navViewportGo = UiTheme.CreateRect("NavViewport", rootGo.transform,
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(0f, 92f), new Vector2(0f, -76f));
            var navVpImg = navViewportGo.AddComponent<Image>();
            navVpImg.color = new Color(0f, 0f, 0f, 0.004f);
            navVpImg.raycastTarget = true;
            navViewportGo.AddComponent<RectMask2D>();
            var navScroll = navViewportGo.AddComponent<ScrollRect>();
            navScroll.horizontal = false;
            navScroll.vertical = true;
            navScroll.scrollSensitivity = 28f;
            navScroll.movementType = ScrollRect.MovementType.Clamped;

            var navContentGo = UiTheme.CreateRect("NavContent", navViewportGo.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            var navContentRt = navContentGo.GetComponent<RectTransform>();
            navContentRt.pivot = new Vector2(0.5f, 1f);

            float y = 6f;
            for (int g = 0; g < Groups.Length; g++)
            {
                var grp = Groups[g];
                var hdr = UiTheme.CreateText($"Grp_{g}", navContentRt, grp.Title, 11f, UiTheme.TextMuted,
                    TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                    new Vector2(0f, 1f), new Vector2(1f, 1f),
                    new Vector2(22f, -(y + 18f)), new Vector2(-12f, -y));
                hdr.characterSpacing = 4f;
                y += 22f;

                for (int k = 0; k < grp.Items.Length; k++)
                {
                    var (key, fallback) = grp.Items[k];
                    if (key == "EMCstv" && !MatchCenterConfig.EnableNativeSidebarEntry.Value)
                        continue;

                    var item = BuildNavItem(navContentRt, key, grp.Title, fallback, y, pinnedBottom: false);
                    _items.Add(item);
                    y += ItemHeight + 1f;
                }

                y += 10f;
            }

            navContentRt.sizeDelta = new Vector2(0f, y + 6f);
            navScroll.viewport = navViewportGo.GetComponent<RectTransform>();
            navScroll.content = navContentRt;

            var settingsItem = BuildNavItem(rootGo.transform, "settings", "系统", "设置", 14f, pinnedBottom: true);
            _items.Add(settingsItem);

            var glossaryTr = FindVanillaGlossaryTransform();
            if (glossaryTr != null)
            {
                var glossaryItem = BuildNavItem(rootGo.transform, glossaryTr.name, "系统", "术语库", 52f, pinnedBottom: true, explicitVanillaTr: glossaryTr);
                _items.Add(glossaryItem);
            }

            var topMenuTr = mainWindowsGo.transform.Find("TopMenu");
            if (topMenuTr != null)
                rootGo.transform.SetSiblingIndex(topMenuTr.GetSiblingIndex() + 1);
            else
                rootGo.transform.SetAsLastSibling();

            CacheVanillaLogoOrgRefs(topMenuTr);

            _crestTeamId = null;
            ForceRefreshNow();
            MatchCenterPlugin.LogSource?.LogInfo($"[HullMatchCenter] Built modern grouped deep-indigo sidebar ({_items.Count} items).");
        }

        private static void CacheVanillaLogoOrgRefs(Transform topMenuTr)
        {
            try
            {
                var topLogo = MainWindows.Instance?._topLogo;
                if (topLogo != null)
                {
                    _vanillaClubLogoImg = topLogo._imageLoader?._logo;
                    _vanillaClubTxt = topLogo._team;
                    _vanillaMgrTxt = topLogo._manager;
                }

                var logoOrg = topMenuTr != null ? topMenuTr.Find("logoOrg") : null;
                if (logoOrg != null)
                {
                    if (_vanillaMgrTxt == null)
                        _vanillaMgrTxt = logoOrg.Find("Text (TMP)")?.GetComponent<TMP_Text>();
                    if (_vanillaClubTxt == null)
                        _vanillaClubTxt = logoOrg.Find("Text (TMP) (1)")?.GetComponent<TMP_Text>();
                    if (_vanillaClubLogoImg == null)
                    {
                        var il = logoOrg.GetComponentInChildren<ImageLoader>(true);
                        if (il != null) _vanillaClubLogoImg = il._logo;
                    }
                }
            }
            catch { }
        }

        private static void KeepVanillaMenuHidden()
        {
            if (_vanillaLeftMenuCg == null) return;
            if (_vanillaLeftMenuCg.alpha > 0.001f) _vanillaLeftMenuCg.alpha = 0f;
            if (_vanillaLeftMenuCg.blocksRaycasts) _vanillaLeftMenuCg.blocksRaycasts = false;
            if (_vanillaLeftMenuCg.interactable) _vanillaLeftMenuCg.interactable = false;
        }

        private static void BuildCrestCard(Transform sidebarTr)
        {
            var card = UiTheme.CreatePanel("CrestCard", sidebarTr,
                new Color(0.098f, 0.110f, 0.355f, 0.94f),
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(12f, -70f), new Vector2(-12f, -12f), rounded: true);
            card.raycastTarget = true;
            _crestCardBg = card;
            UiTheme.AddBorderOutline(card.gameObject, UiTheme.BorderSubtle);

            var btn = card.gameObject.AddComponent<Button>();
            btn.targetGraphic = card;
            btn.transition = Selectable.Transition.None;
            // Clicking the top-left Club Crest opens the Club / Organization detail screen cleanly.
            UiClickRouter.Bind(btn, OpenMyClubOverview, "Sidebar_Crest");
            UiClickRouter.BindHover(btn, hovered =>
            {
                if (_crestCardBg != null)
                    _crestCardBg.color = hovered
                        ? new Color(0.135f, 0.150f, 0.440f, 0.98f)
                        : new Color(0.098f, 0.110f, 0.355f, 0.94f);
            });
            _boundPointers.Add(btn.Pointer);

            var well = UiTheme.CreatePanel("BadgeWell", card.transform,
                new Color(0.055f, 0.064f, 0.240f, 0.96f),
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(9f, -20f), new Vector2(49f, 20f), rounded: true);
            well.raycastTarget = false;
            UiTheme.AddBorderOutline(well.gameObject, UiTheme.GetPrimaryAccentSoft(0.42f));

            var logoGo = UiTheme.CreateRect("Logo", well.transform,
                Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f));
            _crestLogoImg = logoGo.AddComponent<Image>();
            _crestLogoImg.preserveAspect = true;
            _crestLogoImg.raycastTarget = false;

            _crestTeamTxt = UiTheme.CreateText("ClubName", card.transform, "CLUB", 13.5f, UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0f, 0.48f), new Vector2(1f, 1f),
                new Vector2(58f, 0f), new Vector2(-10f, -6f));

            _crestManagerTxt = UiTheme.CreateText("ManagerName", card.transform, "", 11.5f, UiTheme.TextSecondary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                new Vector2(0f, 0f), new Vector2(1f, 0.50f),
                new Vector2(58f, 6f), new Vector2(-10f, 0f));
        }

        private static void OpenMyClubOverview()
        {
            try
            {
                NativeShellIntegration.HideCustomPagesOnly();
                var mw = MainWindows.Instance;
                if (mw == null) return;

                string myTeamId = GlobalValues.TeamId ?? GlobalValues.DataTeam?.Id;
                var squad = mw._squad?.TryCast<SquadWindow>();
                if (squad != null)
                {
                    if (string.IsNullOrEmpty(squad._teamId) || !string.Equals(squad._teamId, myTeamId, StringComparison.Ordinal))
                        mw.SwitchWindows("squad");
                    squad.OnMoreInfo();
                }
                else
                {
                    mw.SwitchWindows("squad");
                }
                ForceRefreshNow();
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] OpenMyClubOverview error: {ex.Message}");
            }
        }

        private static SidebarNavItem BuildNavItem(Transform sidebarTr, string key, string groupTitle, string fallbackLabel, float offsetY, bool pinnedBottom, Transform explicitVanillaTr = null)
        {
            var vanillaTr = explicitVanillaTr ?? FindVanillaMenuItem(key);
            var item = new SidebarNavItem
            {
                Key = key,
                GroupTitle = groupTitle,
                FallbackLabel = fallbackLabel,
                VanillaTr = vanillaTr
            };

            if (vanillaTr != null)
            {
                try
                {
                    item.VanillaLabelTxt = vanillaTr.Find("Text (TMP)")?.GetComponent<TMP_Text>();
                    item.VanillaLockGo = vanillaTr.Find("Lock")?.gameObject;
                    var ind = vanillaTr.Find("Indicator/Container") ?? vanillaTr.Find("Indicator");
                    if (ind != null)
                    {
                        item.VanillaIndGo = ind.gameObject;
                        item.VanillaBadgeTxt = ind.GetComponentInChildren<TMP_Text>(true);
                    }
                }
                catch { }
            }

            GameObject go;
            if (!pinnedBottom)
            {
                go = UiTheme.CreateRect($"Nav_{key}", sidebarTr,
                    new Vector2(0f, 1f), new Vector2(1f, 1f),
                    new Vector2(12f, -(offsetY + ItemHeight)), new Vector2(-12f, -offsetY));
            }
            else
            {
                go = UiTheme.CreateRect($"Nav_{key}", sidebarTr,
                    new Vector2(0f, 0f), new Vector2(1f, 0f),
                    new Vector2(12f, offsetY), new Vector2(-12f, offsetY + ItemHeight));
            }
            item.Go = go;
            item.Cg = go.AddComponent<CanvasGroup>();

            var bg = go.AddComponent<Image>();
            bg.sprite = UiTheme.GetRoundedBoxSprite();
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0f, 0f, 0f, 0f);
            bg.raycastTarget = true;
            item.PillBg = bg;

            var borderGo = UiTheme.CreateRect("Border", go.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var borderImg = borderGo.AddComponent<Image>();
            borderImg.sprite = UiTheme.GetRoundedBorderSprite();
            borderImg.type = Image.Type.Sliced;
            borderImg.color = new Color(0f, 0f, 0f, 0f);
            borderImg.raycastTarget = false;
            item.PillBorder = borderImg;

            var glowGo = UiTheme.CreateRect("Glow", go.transform, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
            var glowRaw = glowGo.AddComponent<RawImage>();
            glowRaw.texture = UiTheme.GetSidebarGlowFadeTexture();
            glowRaw.color = new Color(0f, 0f, 0f, 0f);
            glowRaw.raycastTarget = false;
            item.GlowFade = glowRaw;

            var bar = UiTheme.CreatePanel("AccentBar", go.transform, UiTheme.GetPrimaryAccent(),
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(2f, -10f), new Vector2(5f, 10f), rounded: true, pill: true);
            bar.raycastTarget = false;
            bar.enabled = false;
            item.AccentBar = bar;

            if (key == "EMCstv")
            {
                var icGo = UiTheme.CreateRect("Icon", go.transform,
                    new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(14f, -10f), new Vector2(34f, 10f));
                var raw = icGo.AddComponent<RawImage>();
                raw.texture = UiTheme.GetBroadcastIconTexture();
                raw.color = UiTheme.TextSecondary;
                raw.raycastTarget = false;
                item.CustomIconRaw = raw;
            }
            else
            {
                var icGo = UiTheme.CreateRect("Icon", go.transform,
                    new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(14f, -10f), new Vector2(34f, 10f));
                var img = icGo.AddComponent<Image>();
                img.preserveAspect = true;
                img.raycastTarget = false;
                img.sprite = ExtractVanillaIconSprite(item.VanillaTr);
                img.color = img.sprite != null ? UiTheme.TextSecondary : new Color(0f, 0f, 0f, 0f);
                item.IconImg = img;
            }

            string initLabel = fallbackLabel;
            if (item.VanillaLabelTxt != null && !string.IsNullOrWhiteSpace(item.VanillaLabelTxt.text))
            {
                string cleaned = StripTags(item.VanillaLabelTxt.text).Trim();
                if (!string.IsNullOrEmpty(cleaned)) initLabel = cleaned;
            }

            item.LabelTxt = UiTheme.CreateText("Label", go.transform, initLabel, 13.5f, UiTheme.TextSecondary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false,
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(44f, 0f), new Vector2(-42f, 0f));

            var badgeBg = UiTheme.CreatePanel("Badge", go.transform, UiTheme.GetPrimaryAccent(),
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-36f, -10f), new Vector2(-10f, 10f), rounded: true, pill: true);
            badgeBg.raycastTarget = false;
            item.BadgeGo = badgeBg.gameObject;
            item.BadgeBg = badgeBg;
            item.BadgeTxt = UiTheme.CreateText("T", badgeBg.transform, "", 11f, Color.white,
                TextAlignmentOptions.Center, FontStyles.Bold);
            item.BadgeGo.SetActive(false);

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.transition = Selectable.Transition.None;
            item.Button = btn;

            UiClickRouter.Bind(btn, () =>
            {
                if (item.IsLocked) return;
                NavigateTo(item.Key, item.VanillaTr);
            }, $"Sidebar_{key}");

            UiClickRouter.BindHover(btn, hovered =>
            {
                item.IsHovered = hovered;
                PaintNavItem(item);
            });
            _boundPointers.Add(btn.Pointer);

            return item;
        }

        private static void NavigateTo(string key, Transform vanillaTr)
        {
            try
            {
                if (string.Equals(key, "EMCstv", StringComparison.OrdinalIgnoreCase))
                {
                    NativeShellIntegration.OpenCstvHub(0);
                    SyncActiveHighlights("EMCstv", true);
                    SyncHeaderEyebrow("EMCstv", true);
                    return;
                }

                bool isModalPopupKey = string.Equals(key, "settings", StringComparison.OrdinalIgnoreCase) ||
                                       (vanillaTr != null && !IsStandardMainWindowKey(key));

                if (NativeShellIntegration.IsAnyCustomScreenOpen)
                {
                    if (isModalPopupKey)
                        NativeShellIntegration.CloseCurrentCustomScreen();
                    else
                        NativeShellIntegration.HideCustomPagesOnly();
                }

                var mw = MainWindows.Instance;
                if (mw == null) return;

                var sw = System.Diagnostics.Stopwatch.StartNew();
                bool handledByVanillaBtn = false;
                if (isModalPopupKey)
                {
                    var vBtn = vanillaTr != null ? vanillaTr.GetComponent<Button>() : null;
                    if (vBtn != null && vBtn.onClick != null)
                    {
                        vBtn.onClick.Invoke();
                        handledByVanillaBtn = true;
                    }
                }

                if (!handledByVanillaBtn)
                    mw.SwitchWindows(key);
                sw.Stop();

                _lastActiveKey = key;
                _lastCstvOpen = false;
                SyncActiveHighlights(key, false);
                SyncHeaderEyebrow(key, false);

                if (sw.ElapsedMilliseconds >= 40)
                    MatchCenterPlugin.LogSource?.LogInfo($"[HullMatchCenter] SwitchWindows('{key}') took {sw.ElapsedMilliseconds} ms (vanilla).");
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] Sidebar navigate '{key}' error: {ex.Message}");
            }
        }

        private static bool IsStandardMainWindowKey(string key)
        {
            return key is "home" or "inbox" or "talk" or "squad" or "staffsquad" or "training" or "tactic"
                or "scouting" or "transfers" or "tournaments" or "statistic" or "basecamp" or "shop"
                or "sponsors" or "finances";
        }

        private static Transform FindVanillaMenuItem(string key)
        {
            if (_vanillaLeftMenu == null || string.IsNullOrEmpty(key) || key == "EMCstv")
                return null;
            var exact = _vanillaLeftMenu.Find(key);
            if (exact != null) return exact;
            for (int i = 0; i < _vanillaLeftMenu.childCount; i++)
            {
                var c = _vanillaLeftMenu.GetChild(i);
                if (c != null && string.Equals(c.name, key, StringComparison.OrdinalIgnoreCase))
                    return c;
            }
            return null;
        }

        private static Transform FindVanillaGlossaryTransform()
        {
            if (_vanillaLeftMenu == null) return null;
            for (int i = 0; i < _vanillaLeftMenu.childCount; i++)
            {
                var c = _vanillaLeftMenu.GetChild(i);
                if (c == null) continue;
                string n = c.name ?? "";
                if (n.IndexOf("gloss", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("dict", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("pedia", StringComparison.OrdinalIgnoreCase) >= 0)
                    return c;

                var tmp = c.Find("Text (TMP)")?.GetComponent<TMP_Text>();
                if (tmp != null && !string.IsNullOrEmpty(tmp.text))
                {
                    string txt = StripTags(tmp.text).Trim();
                    if (txt.Contains("术语") || txt.Equals("Glossary", StringComparison.OrdinalIgnoreCase))
                        return c;
                }
            }
            return null;
        }

        private static Sprite ExtractVanillaIconSprite(Transform itemTr)
        {
            if (itemTr == null) return null;
            try
            {
                var iconBack = itemTr.Find("IconBack");
                if (iconBack != null)
                {
                    for (int i = 0; i < iconBack.childCount; i++)
                    {
                        var childImg = iconBack.GetChild(i)?.GetComponent<Image>();
                        if (childImg != null && childImg.sprite != null)
                            return childImg.sprite;
                    }
                    var own = iconBack.GetComponent<Image>();
                    if (own != null && own.sprite != null)
                        return own.sprite;
                }
            }
            catch { }
            return null;
        }

        private static void SyncCrestCard()
        {
            if (_crestTeamTxt == null) return;
            try
            {
                string clubName = "";
                string managerName = "";
                string teamId = "";

                if (_vanillaMgrTxt != null && !string.IsNullOrWhiteSpace(_vanillaMgrTxt.text))
                    managerName = StripTags(_vanillaMgrTxt.text).Trim();
                if (_vanillaClubTxt != null && !string.IsNullOrWhiteSpace(_vanillaClubTxt.text))
                    clubName = StripTags(_vanillaClubTxt.text).Trim();

                var myTeam = GlobalValues.DataTeam;
                if (myTeam != null)
                {
                    teamId = myTeam.Id ?? "";
                    if (string.IsNullOrWhiteSpace(clubName))
                        clubName = myTeam.Name ?? myTeam.Nick ?? "CLUB";
                }

                if (string.IsNullOrWhiteSpace(clubName)) clubName = "CLUB";
                string upperClub = clubName.ToUpperInvariant();
                if (!string.Equals(_crestTeamTxt.text, upperClub, StringComparison.Ordinal))
                    _crestTeamTxt.text = upperClub;
                if (_crestManagerTxt != null && !string.Equals(_crestManagerTxt.text, managerName, StringComparison.Ordinal))
                    _crestManagerTxt.text = managerName;

                // Mirror the exact loaded sprite directly from vanilla TopMenuLogoAndName._imageLoader._logo
                // (works for both vanilla clubs AND custom-org logos!).
                if (_crestLogoImg != null)
                {
                    if (_vanillaClubLogoImg == null)
                        _vanillaClubLogoImg = MainWindows.Instance?._topLogo?._imageLoader?._logo;

                    if (_vanillaClubLogoImg != null && _vanillaClubLogoImg.sprite != null)
                    {
                        if (_crestLogoImg.sprite != _vanillaClubLogoImg.sprite)
                        {
                            _crestLogoImg.sprite = _vanillaClubLogoImg.sprite;
                            _crestLogoImg.color = Color.white;
                        }
                        _crestTeamId = teamId;
                    }
                    else if (!string.IsNullOrEmpty(teamId) && !string.Equals(_crestTeamId, teamId, StringComparison.Ordinal))
                    {
                        _crestTeamId = teamId;
                        UiTheme.LoadIntoImage(_crestLogoImg.gameObject, _crestLogoImg, teamId, ImageLoaderType.TEAM);
                    }
                }
            }
            catch { }
        }

        private static void SyncActiveHighlights(string activeWin, bool cstvOpen)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                if (it.Go == null) continue;

                bool active = it.Key == "EMCstv"
                    ? cstvOpen
                    : (!cstvOpen && string.Equals(activeWin, it.Key, StringComparison.OrdinalIgnoreCase));

                if (it.IsActive != active)
                {
                    it.IsActive = active;
                    PaintNavItem(it);
                }
            }
        }

        private static void SyncBadgesAndLocks()
        {
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                if (it.Go == null) continue;

                bool locked = it.VanillaLockGo != null && it.VanillaLockGo.activeSelf;
                if (it.IsLocked != locked)
                {
                    it.IsLocked = locked;
                    PaintNavItem(it);
                }

                string rawLabel = it.VanillaLabelTxt != null ? it.VanillaLabelTxt.text : null;
                if (!string.IsNullOrWhiteSpace(rawLabel) &&
                    !string.Equals(rawLabel, it.LastRawLabel, StringComparison.Ordinal))
                {
                    it.LastRawLabel = rawLabel;
                    string cleaned = StripTags(rawLabel).Trim();
                    if (!string.IsNullOrEmpty(cleaned) && !string.Equals(it.LabelTxt.text, cleaned, StringComparison.Ordinal))
                        it.LabelTxt.text = cleaned;
                }

                string badgeText = "";
                if (it.VanillaIndGo != null && it.VanillaIndGo.activeInHierarchy)
                {
                    string val = it.VanillaBadgeTxt != null ? StripTags(it.VanillaBadgeTxt.text).Trim() : "";
                    if (!string.IsNullOrEmpty(val) && val != "0")
                        badgeText = val;
                    else if (it.VanillaIndGo.activeSelf && it.VanillaIndGo.name == "Container")
                        badgeText = "!";
                }

                if (!string.Equals(it.LastBadge ?? "", badgeText, StringComparison.Ordinal))
                {
                    it.LastBadge = badgeText;
                    if (it.BadgeGo != null)
                    {
                        bool showBadge = !string.IsNullOrEmpty(badgeText);
                        it.BadgeGo.SetActive(showBadge);
                        if (showBadge)
                        {
                            bool isAlert = badgeText == "!";
                            float w = Mathf.Max(22f, 12f + badgeText.Length * 7f);
                            var brt = it.BadgeGo.GetComponent<RectTransform>();
                            if (brt != null)
                            {
                                brt.offsetMin = new Vector2(-(10f + w), -10f);
                                brt.offsetMax = new Vector2(-10f, 10f);
                            }
                            if (it.BadgeBg != null)
                                it.BadgeBg.color = isAlert ? UiTheme.Gold : UiTheme.GetPrimaryAccent();
                            if (it.BadgeTxt != null)
                            {
                                it.BadgeTxt.text = badgeText;
                                it.BadgeTxt.color = isAlert ? new Color(0.08f, 0.09f, 0.22f, 1f) : Color.white;
                            }
                        }
                    }
                }
            }
        }

        private static void PaintNavItem(SidebarNavItem it)
        {
            if (it == null) return;
            Color accent = UiTheme.GetPrimaryAccent();

            if (it.Cg != null)
                it.Cg.alpha = it.IsLocked ? 0.42f : 1f;

            if (it.IsActive)
            {
                if (it.PillBg != null) it.PillBg.color = UiTheme.WithAlpha(accent, 0.22f);
                if (it.PillBorder != null) it.PillBorder.color = UiTheme.WithAlpha(accent, 0.48f);
                if (it.GlowFade != null) it.GlowFade.color = UiTheme.WithAlpha(accent, 0.34f);
                if (it.AccentBar != null)
                {
                    it.AccentBar.enabled = true;
                    it.AccentBar.color = accent;
                }
                if (it.LabelTxt != null)
                {
                    it.LabelTxt.color = Color.white;
                    it.LabelTxt.fontStyle = FontStyles.Bold;
                }
                if (it.IconImg != null && it.IconImg.sprite != null) it.IconImg.color = Color.white;
                if (it.CustomIconRaw != null) it.CustomIconRaw.color = Color.white;
            }
            else if (it.IsHovered && !it.IsLocked)
            {
                if (it.PillBg != null) it.PillBg.color = new Color(0.663f, 0.675f, 0.867f, 0.10f);
                if (it.PillBorder != null) it.PillBorder.color = new Color(0.663f, 0.675f, 0.867f, 0.14f);
                if (it.GlowFade != null) it.GlowFade.color = new Color(0f, 0f, 0f, 0f);
                if (it.AccentBar != null) it.AccentBar.enabled = false;
                if (it.LabelTxt != null)
                {
                    it.LabelTxt.color = UiTheme.TextPrimary;
                    it.LabelTxt.fontStyle = FontStyles.Normal;
                }
                if (it.IconImg != null && it.IconImg.sprite != null) it.IconImg.color = UiTheme.TextPrimary;
                if (it.CustomIconRaw != null) it.CustomIconRaw.color = UiTheme.TextPrimary;
            }
            else
            {
                if (it.PillBg != null) it.PillBg.color = new Color(0f, 0f, 0f, 0f);
                if (it.PillBorder != null) it.PillBorder.color = new Color(0f, 0f, 0f, 0f);
                if (it.GlowFade != null) it.GlowFade.color = new Color(0f, 0f, 0f, 0f);
                if (it.AccentBar != null) it.AccentBar.enabled = false;
                if (it.LabelTxt != null)
                {
                    it.LabelTxt.color = UiTheme.TextSecondary;
                    it.LabelTxt.fontStyle = FontStyles.Normal;
                }
                if (it.IconImg != null && it.IconImg.sprite != null) it.IconImg.color = UiTheme.TextSecondary;
                if (it.CustomIconRaw != null) it.CustomIconRaw.color = UiTheme.TextSecondary;
            }
        }

        // =====================================================================
        // MODERN TOP HEADER BAR & VIVID ACCENT CONTINUE / SKIP SPLIT BUTTON
        // =====================================================================
        private static void EnsureTopBarStyled()
        {
            if (_topMenu == null)
            {
                var go = GameObject.Find("Canvas/MainWindows/TopMenu");
                if (go == null) return;
                _topMenu = go.transform;
                _topBarStyled = false;

                var list = new List<Image>(3);
                string[] bgNames = { "bg", "bg (1)", "bg (2)" };
                for (int i = 0; i < bgNames.Length; i++)
                {
                    var img = _topMenu.Find(bgNames[i])?.GetComponent<Image>();
                    if (img != null) list.Add(img);
                }
                _vanillaTopBgs = list.ToArray();

                var logoOrg = _topMenu.Find("logoOrg");
                if (logoOrg != null)
                    _vanillaLogoOrgCg = logoOrg.GetComponent<CanvasGroup>() ?? logoOrg.gameObject.AddComponent<CanvasGroup>();

                var cc = _topMenu.Find("ContinueContainer");
                _vanillaGreenLightGo = cc?.Find("continueBtLightPosition")?.gameObject;
            }

            HideVanillaTopBarChrome();

            if (_topBarStyled) return;
            _topBarStyled = true;

            StyleHeaderArrows();
            EnsureHeaderEyebrow();
            StyleContinueAndSkipButtons();
            StyleDateDisplay();
        }

        private static void HideVanillaTopBarChrome()
        {
            if (_vanillaTopBgs != null)
            {
                for (int i = 0; i < _vanillaTopBgs.Length; i++)
                {
                    var img = _vanillaTopBgs[i];
                    if (img != null && img.color.a > 0.01f)
                        img.color = new Color(0f, 0f, 0f, 0f);
                }
            }

            if (_vanillaLogoOrgCg != null)
            {
                if (_vanillaLogoOrgCg.alpha > 0.001f) _vanillaLogoOrgCg.alpha = 0f;
                if (_vanillaLogoOrgCg.blocksRaycasts) _vanillaLogoOrgCg.blocksRaycasts = false;
                if (_vanillaLogoOrgCg.interactable) _vanillaLogoOrgCg.interactable = false;
            }

            if (_vanillaGreenLightGo != null && _vanillaGreenLightGo.activeSelf)
                _vanillaGreenLightGo.SetActive(false);
        }

        private static void StyleHeaderArrows()
        {
            var arrows = _topMenu?.Find("Arrows");
            if (arrows == null) return;

            StyleSingleArrow(arrows.Find("Left"), isLeft: true);
            StyleSingleArrow(arrows.Find("Right"), isLeft: false);
        }

        private static void StyleSingleArrow(Transform tr, bool isLeft)
        {
            if (tr == null) return;
            try
            {
                // Vanilla Left/Right arrows rotate a single prefab by ±90°; counter-rotate our chevron
                // so it always points horizontally (< and >) instead of up/down!
                Quaternion counterRot = Quaternion.Inverse(tr.localRotation);

                var rt = tr.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.sizeDelta = new Vector2(34f, 34f);
                    rt.anchoredPosition = new Vector2(isLeft ? -21f : 21f, 0f);
                }

                var origImg = tr.GetComponent<Image>();
                if (origImg != null) origImg.color = new Color(0f, 0f, 0f, 0f);
                for (int i = 0; i < tr.childCount; i++)
                {
                    var c = tr.GetChild(i);
                    if (c == null || c.name.StartsWith("Hull", StringComparison.Ordinal)) continue;
                    var ci = c.GetComponent<Image>();
                    if (ci != null) ci.color = new Color(0f, 0f, 0f, 0f);
                }

                var existingBg = tr.Find("HullArrowBg");
                Image cardBg;
                if (existingBg == null)
                {
                    cardBg = UiTheme.CreatePanel("HullArrowBg", tr,
                        new Color(0.105f, 0.118f, 0.370f, 0.90f),
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, rounded: true);
                    cardBg.raycastTarget = false;
                    cardBg.transform.SetAsFirstSibling();
                    cardBg.transform.localRotation = counterRot;
                    UiTheme.AddBorderOutline(cardBg.gameObject, UiTheme.BorderSubtle);

                    var chevGo = UiTheme.CreateRect("HullChevron", cardBg.transform,
                        Vector2.zero, Vector2.one, new Vector2(7f, 7f), new Vector2(-7f, -7f));
                    var chev = chevGo.AddComponent<RawImage>();
                    chev.texture = UiTheme.GetChevronTexture(isLeft);
                    chev.color = UiTheme.TextPrimary;
                    chev.raycastTarget = false;
                }
                else
                {
                    cardBg = existingBg.GetComponent<Image>();
                    existingBg.localRotation = counterRot;
                }

                var btn = tr.GetComponent<Button>();
                if (btn != null && cardBg != null)
                {
                    UiClickRouter.BindHover(btn, hovered =>
                    {
                        if (cardBg != null)
                            cardBg.color = hovered
                                ? new Color(0.165f, 0.185f, 0.500f, 0.98f)
                                : new Color(0.105f, 0.118f, 0.370f, 0.90f);
                    });
                    _boundPointers.Add(btn.Pointer);
                }
            }
            catch { }
        }

        private static void EnsureHeaderEyebrow()
        {
            var texts = _topMenu?.Find("Texts");
            if (texts == null) return;

            var existing = texts.Find(EyebrowObjName);
            if (existing != null)
            {
                _eyebrowTxt = existing.GetComponent<TextMeshProUGUI>();
                return;
            }

            var mainTitle = texts.Find("Text (TMP)")?.GetComponent<TMP_Text>();
            if (mainTitle != null)
            {
                mainTitle.color = UiTheme.TextPrimary;
                var trt = mainTitle.rectTransform;
                if (trt != null)
                    trt.anchoredPosition = new Vector2(trt.anchoredPosition.x, trt.anchoredPosition.y - 6f);
            }

            _eyebrowTxt = UiTheme.CreateText(EyebrowObjName, texts, "", 11f,
                new Color(0.64f, 0.67f, 0.95f, 0.95f),
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false,
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -20f), new Vector2(0f, -2f));
            _eyebrowTxt.characterSpacing = 3f;
        }

        private static void SyncHeaderEyebrow(string curWin, bool cstvOpen)
        {
            if (_eyebrowTxt == null) return;
            try
            {
                string club = GlobalValues.DataTeam?.Name ?? GlobalValues.DataTeam?.Nick ?? "CLUB";
                string section = "生涯";
                if (cstvOpen)
                {
                    section = "赛事";
                }
                else
                {
                    for (int i = 0; i < _items.Count; i++)
                    {
                        if (string.Equals(_items[i].Key, curWin, StringComparison.OrdinalIgnoreCase))
                        {
                            section = _items[i].GroupTitle;
                            break;
                        }
                    }
                }

                string text = $"{club.ToUpperInvariant()}  ·  {section}";
                if (!string.Equals(_eyebrowTxt.text, text, StringComparison.Ordinal))
                    _eyebrowTxt.text = text;
            }
            catch { }
        }

        private static void StyleContinueAndSkipButtons()
        {
            var cc = _topMenu?.Find("ContinueContainer");
            if (cc == null) return;

            var contTr = cc.Find("ContinueBtn");
            var skipTr = cc.Find("LoopContinue");

            if (contTr != null)
            {
                var rt = contTr.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchorMin = new Vector2(1f, 0.5f);
                    rt.anchorMax = new Vector2(1f, 0.5f);
                    rt.pivot = new Vector2(1f, 0.5f);
                    rt.sizeDelta = new Vector2(130f, 46f);
                    rt.anchoredPosition = new Vector2(skipTr != null ? -44f : 0f, 0f);
                }

                var origImg = contTr.GetComponent<Image>();
                if (origImg != null) origImg.color = new Color(0f, 0f, 0f, 0f);

                _continueBg = EnsureHalfPillBg(contTr, "HullContBg", roundLeft: true);

                var label = contTr.GetComponentInChildren<TMP_Text>(true);
                if (label != null)
                {
                    label.enableAutoSizing = false;
                    label.fontSize = 15.5f;
                    label.fontStyle = FontStyles.Bold;
                    label.color = Color.white;
                }

                var btn = contTr.GetComponent<Button>();
                if (btn != null)
                {
                    btn.transition = Selectable.Transition.None;
                    UiClickRouter.BindHover(btn, hovered =>
                    {
                        _continueHovered = hovered;
                        RefreshContinueColors();
                    });
                    _boundPointers.Add(btn.Pointer);
                }
            }

            if (skipTr != null)
            {
                var rt = skipTr.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchorMin = new Vector2(1f, 0.5f);
                    rt.anchorMax = new Vector2(1f, 0.5f);
                    rt.pivot = new Vector2(1f, 0.5f);
                    rt.sizeDelta = new Vector2(44f, 46f);
                    rt.anchoredPosition = new Vector2(0f, 0f);
                }

                var origImg = skipTr.GetComponent<Image>();
                if (origImg != null) origImg.color = new Color(0f, 0f, 0f, 0f);

                _skipBg = EnsureHalfPillBg(skipTr, "HullSkipBg", roundLeft: false);

                if (skipTr.Find("HullSkipDiv") == null)
                {
                    var div = UiTheme.CreatePanel("HullSkipDiv", skipTr, new Color(1f, 1f, 1f, 0.22f),
                        new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 9f), new Vector2(1f, -9f), rounded: false);
                    div.raycastTarget = false;
                }

                var btn = skipTr.GetComponent<Button>() ?? skipTr.GetComponentInChildren<Button>(true);
                if (btn != null)
                {
                    btn.transition = Selectable.Transition.None;
                    UiClickRouter.BindHover(btn, hovered =>
                    {
                        _skipHovered = hovered;
                        RefreshContinueColors();
                    });
                    _boundPointers.Add(btn.Pointer);
                }
            }

            RefreshContinueColors();
        }

        private static RawImage EnsureHalfPillBg(Transform parent, string name, bool roundLeft)
        {
            var existing = parent.Find(name);
            RawImage raw;
            if (existing != null)
            {
                raw = existing.GetComponent<RawImage>();
            }
            else
            {
                var go = UiTheme.CreateRect(name, parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                go.transform.SetAsFirstSibling();
                raw = go.AddComponent<RawImage>();
                raw.raycastTarget = false;
            }
            if (raw != null)
                raw.texture = UiTheme.GetHalfPillTexture(roundLeft);
            return raw;
        }

        private static void RefreshContinueColors()
        {
            if (_continueBg != null)
                _continueBg.color = _continueHovered ? UiTheme.GetPrimaryAccentHover() : UiTheme.GetPrimaryAccent();

            if (_skipBg != null)
                _skipBg.color = _skipHovered ? UiTheme.GetPrimaryAccent() : UiTheme.GetPrimaryAccentDark();
        }

        private static void StyleDateDisplay()
        {
            if (_topMenu == null) return;
            try
            {
                var dateCtrl = _topMenu.GetComponentInChildren<DateController>(true);
                if (dateCtrl == null) return;
                var texts = dateCtrl.GetComponentsInChildren<TMP_Text>(true);
                if (texts == null) return;
                for (int i = 0; i < texts.Length; i++)
                {
                    if (texts[i] != null)
                        texts[i].color = i == 0 ? UiTheme.TextSecondary : UiTheme.TextPrimary;
                }
            }
            catch { }
        }

        private static string StripTags(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.IndexOf('<') < 0 ? s : TagStripRegex.Replace(s, "");
        }
    }
}
