using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

namespace EM.HullRealizationSupplement
{
    public enum HomeRankingViewMode
    {
        Global = 0,
        Europe = 1,
        Americas = 2,
        Asia = 3
    }

    /// <summary>
    /// Adds a region switcher button to HomeWindow_rd2's VRS ranking header,
    /// cycling Global -> Europe -> Americas -> Asia -> Global and rebuilding
    /// HomeRankObj rows and STAGE 3/2/1 dividers for the selected region.
    /// </summary>
    public static class HomeRegionalRankingUiModule
    {
        private static ManualLogSource _log;
        private static HomeRankingViewMode _viewMode = HomeRankingViewMode.Global;

        // Per-HomeWindow_rd2 instance state (weakly keyed by IntPtr, auto-cleaned when Unity destroys the window)
        private sealed class HomePanelState
        {
            public HomeWindow_rd2 Window;
            public TMP_Text TitleTmp;
            public string OriginalTitleText;
            public Button SwitchButton;
            public TMP_Text SwitchButtonTmp;
            public RectTransform HolderRt;

            // Original native stage dividers & spacers captured before any reordering
            public readonly List<Transform> OriginalHolderOrder = new();
            public readonly List<Transform> StageHeaders = new(); // [0]=STAGE 3, [1]=STAGE 2, [2]=STAGE 1
            public readonly List<Transform> StageSpacers = new(); // [0]=spacer before S2, [1]=spacer before S1
            public GameObject OutsideMajorHeader;
            public GameObject OutsideMajorSpacer;
            public TMP_Text OutsideMajorTmp;
            public GameObject TrailingDots;
        }

        private static readonly Dictionary<IntPtr, HomePanelState> PanelStates = new();

        // Previous regional rank per team across day advances for rank-delta arrows.
        private static readonly Dictionary<string, (VrsRegion region, int rank, DateTime date)> LastRegionalRank = new(StringComparer.Ordinal);
        private static readonly Dictionary<string, (VrsRegion region, int prevRank)> PrevRegionalRank = new(StringComparer.Ordinal);

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _log = log;

            PatchSafe(harmony, typeof(HomeWindow_rd2), nameof(HomeWindow_rd2.Start),
                postfix: nameof(OnHomeStartPostfix));
            PatchSafe(harmony, typeof(HomeWindow_rd2), nameof(HomeWindow_rd2.SetupRanks),
                prefix: nameof(OnSetupRanksPrefix), postfix: nameof(OnSetupRanksPostfix));
            PatchSafe(harmony, typeof(HomeWindow_rd2), nameof(HomeWindow_rd2.ApplyLocalizedSectionLabels),
                postfix: nameof(OnApplyLocalizedSectionLabelsPostfix));
            PatchSafe(harmony, typeof(LocalizedHomeLabel), nameof(LocalizedHomeLabel.ApplyLocalizedText),
                postfix: nameof(OnLocalizedHomeLabelAppliedPostfix));
            PatchSafe(harmony, typeof(TipPopup), nameof(TipPopup.Click),
                prefix: nameof(OnTipPopupClickPrefix));

            _log.LogInfo("[HullRealization] Hooked HomeWindow_rd2 + TipPopup.Click for native-style VRS Regional Switcher & region-adapted '?' info popup.");
        }

        private static void PatchSafe(Harmony harmony, Type t, string method, string prefix = null, string postfix = null)
        {
            try
            {
                var m = AccessTools.Method(t, method);
                if (m == null) { _log.LogWarning($"[HullRealization] Missing {t.Name}.{method}"); return; }
                harmony.Patch(m,
                    prefix != null ? new HarmonyMethod(typeof(HomeRegionalRankingUiModule), prefix) : null,
                    postfix != null ? new HarmonyMethod(typeof(HomeRegionalRankingUiModule), postfix) : null);
            }
            catch (Exception ex)
            {
                _log.LogWarning($"[HullRealization] Patch error {t.Name}.{method}: {ex.Message}");
            }
        }

        private static bool IsZhLocale()
        {
            try
            {
                string code = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "zh";
                return code.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return true;
            }
        }

        private static string GetButtonLabel(HomeRankingViewMode mode)
        {
            bool zh = IsZhLocale();
            return mode switch
            {
                HomeRankingViewMode.Europe => zh ? "欧洲排名  >" : "Europe  >",
                HomeRankingViewMode.Americas => zh ? "美洲排名  >" : "Americas  >",
                HomeRankingViewMode.Asia => zh ? "亚洲排名  >" : "Asia  >",
                _ => zh ? "世界排名  >" : "Global  >"
            };
        }

        private static string GetSectionTitle(HomeRankingViewMode mode, string originalTitle)
        {
            if (mode == HomeRankingViewMode.Global)
                return string.IsNullOrEmpty(originalTitle) ? (IsZhLocale() ? "VRS 全球排名" : "VRS Global") : originalTitle;

            bool zh = IsZhLocale();
            string core = mode switch
            {
                HomeRankingViewMode.Europe => zh ? "VRS 欧洲排名" : "VRS Europe",
                HomeRankingViewMode.Americas => zh ? "VRS 美洲排名" : "VRS Americas",
                HomeRankingViewMode.Asia => zh ? "VRS 亚洲排名" : "VRS Asia",
                _ => originalTitle
            };
            if (!string.IsNullOrEmpty(originalTitle))
            {
                int lead = 0;
                while (lead < originalTitle.Length && originalTitle[lead] == ' ') lead++;
                if (lead > 0) return originalTitle.Substring(0, lead) + core;
            }
            return core;
        }

        private static HomePanelState EnsureUiAttached(HomeWindow_rd2 window)
        {
            if (window == null) return null;

            // Prune destroyed HomeWindow instances
            if (PanelStates.Count > 4)
            {
                var dead = new List<IntPtr>();
                foreach (var kv in PanelStates)
                    if (kv.Value.Window == null) dead.Add(kv.Key);
                for (int i = 0; i < dead.Count; i++) PanelStates.Remove(dead[i]);
            }

            if (PanelStates.TryGetValue(window.Pointer, out var existing) && existing.SwitchButton != null)
                return existing;

            var ratingsTr = window.transform.Find("ratings");
            if (ratingsTr == null) return null;

            var titleHolder = ratingsTr.Find("titleHolder");
            var titleTxtTr = titleHolder != null ? titleHolder.Find("titleTxt") : null;
            var titleTmp = titleTxtTr != null ? titleTxtTr.GetComponent<TMP_Text>() : null;

            var state = new HomePanelState
            {
                Window = window,
                TitleTmp = titleTmp,
                OriginalTitleText = titleTmp != null ? titleTmp.text : null
            };

            // Locate holder & capture native STAGE 3 / STAGE 2 / STAGE 1 dividers + spacers
            var holderRt = window.ranksScrollRect != null ? window.ranksScrollRect.content : null;
            if (holderRt == null)
            {
                var ht = ratingsTr.Find("Scroll View/Viewport/holder");
                if (ht != null) holderRt = ht.GetComponent<RectTransform>();
            }
            state.HolderRt = holderRt;

            if (holderRt != null)
            {
                int cc = holderRt.childCount;
                for (int i = 0; i < cc; i++)
                {
                    var ch = holderRt.GetChild(i);
                    state.OriginalHolderOrder.Add(ch);
                    string n = ch.name ?? "";
                    if (n.Equals("stageTxt", StringComparison.OrdinalIgnoreCase))
                        state.StageHeaders.Add(ch);
                    else if (n.StartsWith("GameObject", StringComparison.OrdinalIgnoreCase))
                        state.StageSpacers.Add(ch);
                    else if (n.Equals("dots (1)", StringComparison.OrdinalIgnoreCase))
                        state.TrailingDots = ch.gameObject;
                }

                // Clone one native stageTxt + spacer for the "OUTSIDE MAJOR" cutline divider (hidden in Global mode)
                if (state.StageHeaders.Count > 0)
                {
                    var cloneGo = UnityEngine.Object.Instantiate(state.StageHeaders[0].gameObject, holderRt, false);
                    cloneGo.name = "HullOutsideMajorHeader";
                    state.OutsideMajorHeader = cloneGo;
                    state.OutsideMajorTmp = cloneGo.GetComponentInChildren<TMP_Text>(true);
                    cloneGo.SetActive(false);
                }
                if (state.StageSpacers.Count > 0)
                {
                    var spClone = UnityEngine.Object.Instantiate(state.StageSpacers[0].gameObject, holderRt, false);
                    spClone.name = "HullOutsideMajorSpacer";
                    state.OutsideMajorSpacer = spClone;
                    spClone.SetActive(false);
                }
            }

            // Remove stale button if hot-reloaded
            var oldBtn = ratingsTr.Find("HullRegionSwitchBtn");
            if (oldBtn != null) UnityEngine.Object.Destroy(oldBtn.gameObject);

            // Build native-styled switcher pill right-aligned on the exact same Y baseline as titleHolder
            var btnGo = new GameObject("HullRegionSwitchBtn");
            btnGo.transform.SetParent(ratingsTr, false);
            var brt = btnGo.AddComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.5f, 0.5f);
            brt.anchorMax = new Vector2(0.5f, 0.5f);
            brt.pivot = new Vector2(1f, 0.5f);

            // Align exactly with titleHolder's vertical center and Scroll View/bg's visual right edge!
            float headerY = 380f;
            float rightEdgeX = 258f;
            if (titleHolder != null)
            {
                var thRt = titleHolder.GetComponent<RectTransform>();
                if (thRt != null) headerY = thRt.anchoredPosition.y;
            }
            var scrollBgTr = ratingsTr.Find("Scroll View/bg");
            if (scrollBgTr != null)
            {
                var bgRt = scrollBgTr.GetComponent<RectTransform>();
                var svRt = ratingsTr.Find("Scroll View")?.GetComponent<RectTransform>();
                if (svRt != null && bgRt != null)
                    rightEdgeX = svRt.anchoredPosition.x + (svRt.sizeDelta.x + bgRt.sizeDelta.x) * 0.5f - 2f;
            }

            brt.anchoredPosition = new Vector2(rightEdgeX, headerY);
            brt.sizeDelta = new Vector2(124f, 28f);

            // Match vanilla's dark translucent card background + subtle 1px hairline outline
            var bgImg = btnGo.AddComponent<Image>();
            var scrollBgImg = scrollBgTr != null ? scrollBgTr.GetComponent<Image>() : null;
            if (scrollBgImg != null && scrollBgImg.sprite != null)
            {
                bgImg.sprite = scrollBgImg.sprite;
                bgImg.type = scrollBgImg.type;
                bgImg.pixelsPerUnitMultiplier = scrollBgImg.pixelsPerUnitMultiplier;
            }
            bgImg.color = Color.white;

            var outline = btnGo.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 1f, 1f, 0.14f);
            outline.effectDistance = new Vector2(1f, -1f);

            var btn = btnGo.AddComponent<Button>();
            btn.targetGraphic = bgImg;
            btn.transition = Selectable.Transition.ColorTint;
            var colors = btn.colors;
            colors.normalColor = new Color(0.105f, 0.145f, 0.215f, 0.78f);
            colors.highlightedColor = new Color(0.185f, 0.245f, 0.345f, 0.94f);
            colors.pressedColor = new Color(0.080f, 0.110f, 0.165f, 0.96f);
            colors.selectedColor = colors.normalColor;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            btn.colors = colors;

            // Optional left vanilla accent dot/chevron cloned from titleTxt/img (matching the exact orange "»")
            var origChevron = titleTxtTr != null ? titleTxtTr.Find("img") : null;
            float leftTextPad = 10f;
            if (origChevron != null)
            {
                var origImg = origChevron.GetComponent<Image>();
                if (origImg != null && origImg.sprite != null)
                {
                    var icoGo = new GameObject("Icon");
                    icoGo.transform.SetParent(btnGo.transform, false);
                    var irt = icoGo.AddComponent<RectTransform>();
                    irt.anchorMin = new Vector2(0f, 0.5f);
                    irt.anchorMax = new Vector2(0f, 0.5f);
                    irt.pivot = new Vector2(0f, 0.5f);
                    irt.anchoredPosition = new Vector2(9f, 0f);
                    irt.sizeDelta = new Vector2(10f, 10f);
                    var ico = icoGo.AddComponent<Image>();
                    ico.sprite = origImg.sprite;
                    ico.color = origImg.color;
                    ico.preserveAspect = true;
                    ico.raycastTarget = false;
                    leftTextPad = 23f;
                }
            }

            // Label styled identically to vanilla TMP typography
            var lblGo = new GameObject("Label");
            lblGo.transform.SetParent(btnGo.transform, false);
            var lrt = lblGo.AddComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(leftTextPad, 0f);
            lrt.offsetMax = new Vector2(-8f, 0f);

            var lbl = lblGo.AddComponent<TextMeshProUGUI>();
            if (titleTmp != null)
            {
                lbl.font = titleTmp.font;
                lbl.fontSharedMaterial = titleTmp.fontSharedMaterial;
                lbl.fontSize = Math.Clamp(titleTmp.fontSize * 0.78f, 13.5f, 16f);
                lbl.fontStyle = titleTmp.fontStyle;
            }
            else
            {
                lbl.fontSize = 14.5f;
            }
            lbl.color = new Color(0.88f, 0.92f, 0.96f, 0.96f);
            lbl.alignment = TextAlignmentOptions.MidlineLeft;
            lbl.enableWordWrapping = false;
            lbl.overflowMode = TextOverflowModes.Overflow;
            lbl.raycastTarget = false;

            state.SwitchButton = btn;
            state.SwitchButtonTmp = lbl;

            btn.onClick.AddListener((UnityAction)(() =>
            {
                try
                {
                    CycleViewMode(window);
                }
                catch (Exception ex)
                {
                    _log?.LogWarning($"[HullRealization] Region switch click error: {ex.Message}");
                }
            }));

            PanelStates[window.Pointer] = state;
            UpdateHeaderVisuals(state);
            return state;
        }

        private static void CycleViewMode(HomeWindow_rd2 window)
        {
            _viewMode = (HomeRankingViewMode)(((int)_viewMode + 1) % 4);
            if (window == null) return;

            // Reset scroll to top on region switch.
            if (window.ranksScrollRect != null)
                window.ranksScrollRect.verticalNormalizedPosition = 1f;

            window.SetupRanks();
        }

        private static void UpdateHeaderVisuals(HomePanelState state)
        {
            if (state == null) return;

            if (state.SwitchButtonTmp != null)
                state.SwitchButtonTmp.text = GetButtonLabel(_viewMode);

            if (state.TitleTmp != null)
            {
                if (_viewMode == HomeRankingViewMode.Global)
                {
                    if (!string.IsNullOrEmpty(state.OriginalTitleText))
                        state.TitleTmp.text = state.OriginalTitleText;
                }
                else
                {
                    state.TitleTmp.text = GetSectionTitle(_viewMode, state.OriginalTitleText);
                }
            }
        }

        private static void RestoreGlobalHolderOrder(HomePanelState state)
        {
            if (state?.HolderRt == null) return;

            if (state.OutsideMajorHeader != null) state.OutsideMajorHeader.SetActive(false);
            if (state.OutsideMajorSpacer != null) state.OutsideMajorSpacer.SetActive(false);
            if (state.TrailingDots != null) state.TrailingDots.SetActive(true);

            for (int i = 0; i < state.StageHeaders.Count; i++)
                if (state.StageHeaders[i] != null) state.StageHeaders[i].gameObject.SetActive(true);
            for (int i = 0; i < state.StageSpacers.Count; i++)
                if (state.StageSpacers[i] != null) state.StageSpacers[i].gameObject.SetActive(true);

            for (int i = 0; i < state.OriginalHolderOrder.Count; i++)
            {
                var tr = state.OriginalHolderOrder[i];
                if (tr != null && tr.parent == state.HolderRt)
                    tr.SetSiblingIndex(i);
            }
        }

        private static void ArrangeRegionalStageDividers(HomePanelState state, VrsRegion region, int shownMainRows)
        {
            if (state?.HolderRt == null || state.Window?.ranks == null) return;

            var quota = CareerVrsStateStore.GetActiveMajorQuota();
            int s3 = quota.GetStage3(region);
            int s2 = quota.GetStage2(region);
            int s1 = quota.GetStage1(region);
            int majorCutoff = s3 + s2 + s1;

            int idx = 0;
            void Place(Transform tr, bool active)
            {
                if (tr == null || tr.parent != state.HolderRt) return;
                tr.gameObject.SetActive(active);
                tr.SetSiblingIndex(idx++);
            }

            var ranks = state.Window.ranks;
            int rankCount = ranks.Length;
            int rowCursor = 0;
            bool placedAnyStage = false;

            // STAGE 3
            if (state.StageHeaders.Count > 0)
            {
                bool showS3 = s3 > 0 && shownMainRows > 0;
                Place(state.StageHeaders[0], showS3);
                if (showS3) placedAnyStage = true;
                int end3 = Math.Min(s3, rankCount);
                for (; rowCursor < end3; rowCursor++)
                    if (ranks[rowCursor] != null) ranks[rowCursor].transform.SetSiblingIndex(idx++);
            }

            // STAGE 2
            if (state.StageHeaders.Count > 1)
            {
                bool showS2 = s2 > 0 && shownMainRows > rowCursor;
                if (state.StageSpacers.Count > 0)
                    Place(state.StageSpacers[0], showS2 && placedAnyStage);
                Place(state.StageHeaders[1], showS2);
                if (showS2) placedAnyStage = true;
                int end2 = Math.Min(s3 + s2, rankCount);
                for (; rowCursor < end2; rowCursor++)
                    if (ranks[rowCursor] != null) ranks[rowCursor].transform.SetSiblingIndex(idx++);
            }

            // STAGE 1
            if (state.StageHeaders.Count > 2)
            {
                bool showS1 = s1 > 0 && shownMainRows > rowCursor;
                if (state.StageSpacers.Count > 1)
                    Place(state.StageSpacers[1], showS1 && placedAnyStage);
                Place(state.StageHeaders[2], showS1);
                if (showS1) placedAnyStage = true;
                int end1 = Math.Min(majorCutoff, rankCount);
                for (; rowCursor < end1; rowCursor++)
                    if (ranks[rowCursor] != null) ranks[rowCursor].transform.SetSiblingIndex(idx++);
            }

            // OUTSIDE MAJOR divider + remaining top-32 regional teams
            bool showOutside = shownMainRows > rowCursor;
            if (state.OutsideMajorSpacer != null)
                Place(state.OutsideMajorSpacer.transform, showOutside && placedAnyStage);
            if (state.OutsideMajorHeader != null)
            {
                if (state.OutsideMajorTmp != null)
                    state.OutsideMajorTmp.text = IsZhLocale() ? "MAJOR 线外" : "OUTSIDE MAJOR";
                Place(state.OutsideMajorHeader.transform, showOutside);
            }

            for (; rowCursor < rankCount; rowCursor++)
                if (ranks[rowCursor] != null) ranks[rowCursor].transform.SetSiblingIndex(idx++);
        }

        private static void UpdateRegionalDeltaMemory(RegionalStandingsSnapshot snap)
        {
            if (snap == null) return;
            DateTime today = snap.Date;
            for (int i = 0; i < snap.Global.Count; i++)
            {
                var r = snap.Global[i];
                if (r == null || string.IsNullOrEmpty(r.TeamId)) continue;

                if (LastRegionalRank.TryGetValue(r.TeamId, out var prev))
                {
                    if (prev.region != r.Classification.Region)
                    {
                        PrevRegionalRank[r.TeamId] = (r.Classification.Region, r.RegionalRank);
                        LastRegionalRank[r.TeamId] = (r.Classification.Region, r.RegionalRank, today);
                    }
                    else if (prev.date != today)
                    {
                        PrevRegionalRank[r.TeamId] = (r.Classification.Region, prev.rank);
                        LastRegionalRank[r.TeamId] = (r.Classification.Region, r.RegionalRank, today);
                    }
                }
                else
                {
                    PrevRegionalRank[r.TeamId] = (r.Classification.Region, r.RegionalRank);
                    LastRegionalRank[r.TeamId] = (r.Classification.Region, r.RegionalRank, today);
                }
            }
        }

        private static int GetPreviousRegionalRank(string teamId, VrsRegion region, int currentRank)
        {
            if (!string.IsNullOrEmpty(teamId) &&
                PrevRegionalRank.TryGetValue(teamId, out var rec) &&
                rec.region == region)
                return rec.prevRank;
            return currentRank;
        }

        // =====================================================================
        // HARMONY HOOKS
        // =====================================================================
        private static void OnHomeStartPostfix(HomeWindow_rd2 __instance)
        {
            try
            {
                EnsureUiAttached(__instance);
            }
            catch { }
        }

        private static void OnApplyLocalizedSectionLabelsPostfix(HomeWindow_rd2 __instance)
        {
            try
            {
                if (__instance == null) return;
                if (PanelStates.TryGetValue(__instance.Pointer, out var state))
                {
                    if (state.TitleTmp != null && _viewMode == HomeRankingViewMode.Global)
                        state.OriginalTitleText = state.TitleTmp.text;
                    UpdateHeaderVisuals(state);
                }
            }
            catch { }
        }

        private static void OnLocalizedHomeLabelAppliedPostfix(LocalizedHomeLabel __instance)
        {
            try
            {
                if (__instance == null || __instance._tmp == null) return;
                foreach (var kv in PanelStates)
                {
                    var st = kv.Value;
                    if (st.TitleTmp == null || st.TitleTmp.Pointer != __instance._tmp.Pointer) continue;

                    if (_viewMode == HomeRankingViewMode.Global)
                    {
                        st.OriginalTitleText = st.TitleTmp.text;
                    }
                    else
                    {
                        st.OriginalTitleText = st.TitleTmp.text;
                        st.TitleTmp.text = GetSectionTitle(_viewMode, st.OriginalTitleText);
                    }
                    break;
                }
            }
            catch { }
        }

        private static bool OnSetupRanksPrefix(HomeWindow_rd2 __instance)
        {
            if (__instance == null) return true;

            try
            {
                var state = EnsureUiAttached(__instance);
                if (state == null) return true;

                if (_viewMode == HomeRankingViewMode.Global)
                {
                    RestoreGlobalHolderOrder(state);
                    UpdateHeaderVisuals(state);
                    return true; // Run exact vanilla Global SetupRanks
                }

                VrsRegion region = _viewMode switch
                {
                    HomeRankingViewMode.Europe => VrsRegion.Europe,
                    HomeRankingViewMode.Americas => VrsRegion.Americas,
                    _ => VrsRegion.Asia
                };

                var snap = MajorAndTorInvitationEngine.GetCachedRegionalSnapshot();
                UpdateRegionalDeltaMemory(snap);
                var regList = snap.ByRegion[region];

                var ranks = __instance.ranks;
                if (ranks == null) return true;

                string myTeamId = GlobalValues.TeamId ?? string.Empty;
                int mainCap = ranks.Length;
                int shownMain = Math.Min(mainCap, regList.Count);
                bool ourTeamInMain = false;

                for (int i = 0; i < mainCap; i++)
                {
                    var rowUi = ranks[i];
                    if (rowUi == null) continue;

                    bool active = i < shownMain;
                    rowUi.gameObject.SetActive(active);
                    if (!active) continue;

                    var entry = regList[i];
                    var team = entry.Team;
                    bool isMine = string.Equals(team.Id, myTeamId, StringComparison.Ordinal);
                    if (isMine) ourTeamInMain = true;

                    int prevRegRank = GetPreviousRegionalRank(team.Id, region, entry.RegionalRank);
                    rowUi.Setup(team.Id, entry.RegionalRank, prevRegRank, team.Name, team.ERS, isMine, __instance.hightLightColor);
                }

                // Populate additionalRanks for the regional list.
                var addRanks = __instance.additionalRanks;
                int addCap = addRanks != null ? addRanks.Length : 0;

                int myIndexInRegion = -1;
                if (!ourTeamInMain && !string.IsNullOrEmpty(myTeamId))
                {
                    for (int i = shownMain; i < regList.Count; i++)
                    {
                        if (string.Equals(regList[i].TeamId, myTeamId, StringComparison.Ordinal))
                        {
                            myIndexInRegion = i;
                            break;
                        }
                    }
                }

                bool hasExtraRows = regList.Count > shownMain && addCap > 0;
                int addStartIdx = shownMain;
                bool showDots = false;

                if (myIndexInRegion >= shownMain && addCap > 0)
                {
                    addStartIdx = Math.Max(shownMain, myIndexInRegion - 2);
                    if (addStartIdx + addCap > regList.Count)
                        addStartIdx = Math.Max(shownMain, regList.Count - addCap);
                    showDots = addStartIdx > shownMain;
                }

                if (__instance.additionalRanksSeparator != null)
                    __instance.additionalRanksSeparator.SetActive(hasExtraRows && !showDots);
                if (__instance.additionalRanksSeparatorDots != null)
                    __instance.additionalRanksSeparatorDots.SetActive(hasExtraRows && showDots);
                if (state.TrailingDots != null)
                    state.TrailingDots.SetActive(hasExtraRows && addStartIdx + addCap < regList.Count);

                for (int i = 0; i < addCap; i++)
                {
                    var rowUi = addRanks[i];
                    if (rowUi == null) continue;

                    int listIdx = addStartIdx + i;
                    bool active = hasExtraRows && listIdx < regList.Count;
                    rowUi.gameObject.SetActive(active);
                    if (!active) continue;

                    var entry = regList[listIdx];
                    var team = entry.Team;
                    bool isMine = string.Equals(team.Id, myTeamId, StringComparison.Ordinal);
                    int prevRegRank = GetPreviousRegionalRank(team.Id, region, entry.RegionalRank);
                    rowUi.Setup(team.Id, entry.RegionalRank, prevRegRank, team.Name, team.ERS, isMine, __instance.hightLightColor);
                }

                // Reposition STAGE 3 / STAGE 2 / STAGE 1 / MAJOR 线外 dividers to match this region's exact Major quotas!
                ArrangeRegionalStageDividers(state, region, shownMain);
                UpdateHeaderVisuals(state);

                if (state.HolderRt != null)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(state.HolderRt);

                return false;
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[HullRealization] Home regional SetupRanks error, falling back to vanilla: {ex.Message}");
                return true;
            }
        }

        private static void OnSetupRanksPostfix(HomeWindow_rd2 __instance)
        {
            try
            {
                if (__instance == null) return;
                if (PanelStates.TryGetValue(__instance.Pointer, out var state))
                {
                    if (_viewMode == HomeRankingViewMode.Global && state.TitleTmp != null && string.IsNullOrEmpty(state.OriginalTitleText))
                        state.OriginalTitleText = state.TitleTmp.text;
                    UpdateHeaderVisuals(state);
                }
            }
            catch { }
        }

        // =====================================================================
        // REGION-ADAPTED "?" INFO POPUP (TipPopup.Click -> PopupCreator.ShowInfoPopup)
        // =====================================================================
        private static bool IsHomeRankingsTransform(Transform tr)
        {
            var cur = tr;
            for (int depth = 0; depth < 8 && cur != null; depth++, cur = cur.parent)
            {
                if (cur.GetComponent<HomeWindow_rd2>() != null)
                    return true;
                string n = cur.name ?? string.Empty;
                if (n.Equals("ratings", StringComparison.OrdinalIgnoreCase) &&
                    cur.parent != null && cur.parent.name.Equals("Home", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool OnTipPopupClickPrefix(TipPopup __instance)
        {
            try
            {
                if (__instance == null || __instance.typeTip != TipPopupEnum.ers)
                    return true;
                if (!IsHomeRankingsTransform(__instance.transform))
                    return true;

                var creator = PopupCreator.Instance;
                if (creator == null) return true;

                bool zh = IsZhLocale();
                var quota = CareerVrsStateStore.GetActiveMajorQuota();
                BuildRegionAdaptedInfoPopup(_viewMode, quota, zh, out string title, out string body);
                creator.ShowInfoPopup(title, body);
                return false;
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[HullRealization] TipPopup.Click prefix error: {ex.Message}");
                return true;
            }
        }

        private static string FormatStageSlotRangeZh(string stageLabel, int startRank, int count, string note)
        {
            if (count <= 0)
                return $"• <b>{stageLabel}</b>：0 席（{note}）";
            string range = count == 1 ? $"区域第 {startRank} 名" : $"区域第 {startRank}–{startRank + count - 1} 名";
            return $"• <b>{stageLabel}</b>：<b>{count} 席</b>（{range}，{note}）";
        }

        private static string FormatStageSlotRangeEn(string stageLabel, int startRank, int count, string note)
        {
            if (count <= 0)
                return $"• <b>{stageLabel}</b>: 0 slots this cycle ({note}).";
            string range = count == 1 ? $"Regional #{startRank}" : $"Regional #{startRank}–#{startRank + count - 1}";
            return $"• <b>{stageLabel}</b>: <b>{count}</b> ({range}, {note}).";
        }

        public static void BuildRegionAdaptedInfoPopup(
            HomeRankingViewMode mode,
            MajorRegionQuota quota,
            bool zh,
            out string title,
            out string body)
        {
            quota ??= new MajorRegionQuota();
            var sb = new StringBuilder(1024);

            if (mode == HomeRankingViewMode.Global)
            {
                if (zh)
                {
                    title = "VRS 全球排名如何运作";
                    sb.AppendLine("<b>VRS（Valve Regional Standings）全球总榜</b>综合衡量全球俱乐部的竞技实力（分值约 400–2000，无年度重置，每日动态重算）。");
                    sb.AppendLine();
                    sb.AppendLine("<b>计入的内容：</b>");
                    sb.AppendLine("• 近 6 个月认证排名赛成绩（越新权重越高，旧赛果逐步衰减）。");
                    sb.AppendLine("• 赛事奖金（自身所获奖金与击败对手的奖金）、对手网络广度与线下（LAN）胜场。");
                    sb.AppendLine("• 直接交锋（H2H）与赛制小图分权重（BO3 2:0 > 2:1、BO5 3:0 > 3:1 > 3:2）；强弱悬殊对局净变动落在 (-0.5, +0.5) 显示 +0 / -0 属真实 VRS 取整机制。");
                    sb.AppendLine("• <b>不计入</b>：弃权判负、训练赛以及未结算赛事。");
                    sb.AppendLine();
                    sb.AppendLine("<b>全球榜与三大区域榜的分工：</b>");
                    sb.AppendLine("• <b>全球总榜</b>：决定 <b>Tier 1 顶级赛事</b>从第 1 名起的连续顺位直邀，以及 <b>Major 32 支入围队伍在各阶段内的初始种子顺位</b>。");
                    sb.AppendLine($"• <b>三大区域榜（欧 / 美 / 亚）</b>：严格按 5 名首发国籍划入唯一赛区，决定 Major 32 个直邀名额（当前周期：欧洲 <b>{quota.GetTotal(VrsRegion.Europe)}</b> 席 · 美洲 <b>{quota.GetTotal(VrsRegion.Americas)}</b> 席 · 亚洲 <b>{quota.GetTotal(VrsRegion.Asia)}</b> 席）。点击右上角按钮可切换各大洲榜单。");
                    sb.AppendLine("• <b>TOR 红线</b>：全球 VRS 前 12 名严禁受邀参加 Tier 2 及以下第三方赛事；你的排名同时影响球员身价、赞助商青睐度与差旅等级。");
                }
                else
                {
                    title = "How Global VRS Works";
                    sb.AppendLine("<b>VRS (Valve Regional Standings) Global</b> ranks all active clubs worldwide (~400–2000 points, no annual reset, recalculated daily).");
                    sb.AppendLine();
                    sb.AppendLine("<b>What counts:</b>");
                    sb.AppendLine("• Ranked tournament matches over the rolling 6-month window (recent results carry full weight).");
                    sb.AppendLine("• Bounty Offered & Collected (prize pools), Opponent Network, LAN Wins, and H2H results with BO1/BO3/BO5 map-score weighting.");
                    sb.AppendLine("• Heavy favorites winning low-margin matchups can naturally round to +0 / -0 when continuous delta is within (-0.5, +0.5).");
                    sb.AppendLine();
                    sb.AppendLine("<b>Global vs. Regional Lists:</b>");
                    sb.AppendLine("• <b>Global VRS</b> governs sequential <b>Tier 1</b> invites from #1 and seeds all 32 Major teams inside each stage.");
                    sb.AppendLine($"• <b>Regional VRS (EU / AM / AS)</b> assigns each club to one region by its 5 starters and awards all 32 direct Major slots (Current cycle: EU <b>{quota.GetTotal(VrsRegion.Europe)}</b> · AM <b>{quota.GetTotal(VrsRegion.Americas)}</b> · AS <b>{quota.GetTotal(VrsRegion.Asia)}</b>).");
                    sb.AppendLine("• <b>TOR Red Line</b>: Global Top 12 teams cannot be invited to Tier 2 or lower third-party events.");
                }

                body = sb.ToString().TrimEnd();
                return;
            }

            VrsRegion region = mode switch
            {
                HomeRankingViewMode.Europe => VrsRegion.Europe,
                HomeRankingViewMode.Americas => VrsRegion.Americas,
                _ => VrsRegion.Asia
            };

            int s3 = quota.GetStage3(region);
            int s2 = quota.GetStage2(region);
            int s1 = quota.GetStage1(region);
            int total = s3 + s2 + s1;
            string source = string.IsNullOrWhiteSpace(quota.SourceMajorName) ? (zh ? "上届 Major 战绩" : "Previous Major") : quota.SourceMajorName;

            if (region == VrsRegion.Europe)
            {
                if (zh)
                {
                    title = "VRS 欧洲赛区排名（EU）";
                    sb.AppendLine("<b>欧洲 VRS 区域榜</b>决定欧洲战队在 <b>CS2 Major</b> 与欧洲认证赛事中的直邀资格，赛区归属严格取决于 <b>5 名核心首发选手国籍</b>（而非俱乐部注册地）。");
                    sb.AppendLine();
                    sb.AppendLine("<b>覆盖地理范围（含 2025/06 更新）：</b>");
                    sb.AppendLine("• 传统欧洲各国、独联体（CIS）、高加索地区与土耳其。");
                    sb.AppendLine("• <b>中东与北非（MENA）</b>：沙特、阿联酋、以色列、埃及、约旦、黎巴嫩、摩洛哥、阿尔及利亚、卡塔尔等国家统一划归欧洲 VRS。");
                    sb.AppendLine();
                    sb.AppendLine("<b>归属与平票裁定规则：</b>");
                    sb.AppendLine("• 单一榜单制：欧洲/MENA 首发占多数（≥3 人）即归属欧洲。");
                    sb.AppendLine("• <b>最高平票优先级（欧 > 美 > 亚）</b>：出现 2-2-1 平票时（如 2欧+2美+1亚 或 2欧+2亚+1美），战队归属优先判给欧洲。");
                    sb.AppendLine("• <b>撒哈拉以南非洲浮动</b>：南非等非 MENA 非洲选手向下兼容计入队内最低优先级赛区（如 2欧+2美+1南非 → 计入美洲成 3美2欧）。");
                    sb.AppendLine("• <b>3 个自然月冷却期</b>：3 人核心近 3 个月曾在其他赛区上榜，则暂不可占用欧洲 Major 席位。");
                    sb.AppendLine();
                    sb.AppendLine($"<b>本周期欧洲区 Major 席位（共 {total} 席 · 依据：{source}）：</b>");
                    sb.AppendLine(FormatStageSlotRangeZh("Stage 3（直通第三阶段）", 1, s3, "上届前 8 动态赢得"));
                    sb.AppendLine(FormatStageSlotRangeZh("Stage 2（直通第二阶段）", s3 + 1, s2, "上届 9–16 名动态赢得"));
                    sb.AppendLine(FormatStageSlotRangeZh("Stage 1（第一阶段保底）", s3 + s2 + 1, s1, "欧洲永久锁定保底"));
                    sb.AppendLine("• 区域榜定资格与进驻阶段，入围后阶段内按<b>全球 VRS</b> 统一排种；欧洲/北欧/CIS 区域次级赛按本赛区顺位筛选且严禁全球前 12 名参赛。");
                }
                else
                {
                    title = "VRS Europe Regional Standings (EU)";
                    sb.AppendLine("<b>Europe VRS</b> determines Major direct invites and European regional event qualification strictly by a roster's <b>5 core starters' nationalities</b>.");
                    sb.AppendLine();
                    sb.AppendLine("<b>Geographic Scope (June 2025 Update):</b>");
                    sb.AppendLine("• Traditional Europe, CIS, Caucasus, Turkey, plus <b>MENA</b> (Saudi Arabia, UAE, Israel, Egypt, Jordan, Lebanon, Morocco, Algeria, Qatar, etc.).");
                    sb.AppendLine();
                    sb.AppendLine("<b>Assignment & Tie-Breaker:</b>");
                    sb.AppendLine("• Single-list rule: majority (>=3) EU/MENA starters places the team in Europe.");
                    sb.AppendLine("• <b>Highest Tie-Breaker Priority (EU > AM > AS)</b>: 2-2-1 ties involving Europe resolve to Europe.");
                    sb.AppendLine("• Sub-Saharan African players float into the lowest-priority region already on the roster; 3-month cross-region cooldown applies to 3-man cores.");
                    sb.AppendLine();
                    sb.AppendLine($"<b>Current Europe Major Quota ({total} Total · Basis: {source}):</b>");
                    sb.AppendLine(FormatStageSlotRangeEn("Stage 3", 1, s3, "earned by previous Major Top 8"));
                    sb.AppendLine(FormatStageSlotRangeEn("Stage 2", s3 + 1, s2, "earned by previous Major 9–16th"));
                    sb.AppendLine(FormatStageSlotRangeEn("Stage 1", s3 + s2 + 1, s1, "permanent fixed floor"));
                    sb.AppendLine("• Regional VRS decides entry stage; Global VRS sets intra-stage seeding. EU/Nordic/CIS Tier 2+ events exclude Global Top 12.");
                }
            }
            else if (region == VrsRegion.Americas)
            {
                if (zh)
                {
                    title = "VRS 美洲赛区排名（AM）";
                    sb.AppendLine("<b>美洲 VRS 区域榜</b>决定美洲战队在 <b>CS2 Major</b> 与美洲认证赛事中的直邀资格，赛区归属严格取决于 <b>5 名核心首发选手国籍</b>（而非俱乐部注册地）。");
                    sb.AppendLine();
                    sb.AppendLine("<b>覆盖地理范围：</b>");
                    sb.AppendLine("• <b>北美 + 南美统一合并</b>：包含美国、加拿大、墨西哥、中美洲/加勒比海以及巴西、阿根廷、智利、乌拉圭、秘鲁等美洲全部国家与地区。");
                    sb.AppendLine();
                    sb.AppendLine("<b>归属与平票裁定规则：</b>");
                    sb.AppendLine("• 单一榜单制：美洲首发占多数（≥3 人）即归属美洲。");
                    sb.AppendLine("• <b>平票优先级第二（欧 > 美 > 亚）</b>：2美+2亚+1欧 判归<b>美洲</b>；2欧+2美+1亚 判归欧洲。");
                    sb.AppendLine("• <b>撒哈拉以南非洲浮动</b>：如 2欧+2美+1南非 阵容，南非选手自动计入队内优先级更低的美洲（成 3美+2欧），最终归属<b>美洲</b>。");
                    sb.AppendLine("• <b>3 个自然月冷却期</b>：3 人核心近 3 个月曾在其他赛区上榜，则暂不可占用美洲 Major 席位。");
                    sb.AppendLine();
                    sb.AppendLine($"<b>本周期美洲区 Major 席位（共 {total} 席 · 依据：{source}）：</b>");
                    sb.AppendLine(FormatStageSlotRangeZh("Stage 3（直通第三阶段）", 1, s3, "上届前 8 动态赢得"));
                    sb.AppendLine(FormatStageSlotRangeZh("Stage 2（直通第二阶段）", s3 + 1, s2, "上届 9–16 名动态赢得"));
                    sb.AppendLine(FormatStageSlotRangeZh("Stage 1（第一阶段保底）", s3 + s2 + 1, s1, "美洲永久锁定保底，不受欧区挤占"));
                    sb.AppendLine("• 区域榜定资格与进驻阶段，入围后阶段内按<b>全球 VRS</b> 统一排种；美洲区域次级赛（FiReLEAGUE / FERJEE / iBUYPOWER / Aorus 等）按美洲榜顺位筛选且严禁全球前 12 名参赛。");
                }
                else
                {
                    title = "VRS Americas Regional Standings (AM)";
                    sb.AppendLine("<b>Americas VRS</b> determines Major direct invites and Americas regional event qualification strictly by a roster's <b>5 core starters' nationalities</b>.");
                    sb.AppendLine();
                    sb.AppendLine("<b>Geographic Scope:</b>");
                    sb.AppendLine("• <b>North & South America unified</b>: USA, Canada, Mexico, Central America/Caribbean, Brazil, Argentina, Chile, Uruguay, Peru, etc.");
                    sb.AppendLine();
                    sb.AppendLine("<b>Assignment & Tie-Breaker:</b>");
                    sb.AppendLine("• Single-list rule: majority (>=3) Americas starters places the team in Americas.");
                    sb.AppendLine("• <b>Second Tie-Breaker Priority (EU > AM > AS)</b>: 2 AM + 2 AS + 1 EU resolves to Americas; 2 EU + 2 AM + 1 AS resolves to Europe.");
                    sb.AppendLine("• Sub-Saharan African players float downward (e.g. 2 EU + 2 AM + 1 ZA becomes 3 AM + 2 EU → Americas); 3-month cross-region cooldown applies.");
                    sb.AppendLine();
                    sb.AppendLine($"<b>Current Americas Major Quota ({total} Total · Basis: {source}):</b>");
                    sb.AppendLine(FormatStageSlotRangeEn("Stage 3", 1, s3, "earned by previous Major Top 8"));
                    sb.AppendLine(FormatStageSlotRangeEn("Stage 2", s3 + 1, s2, "earned by previous Major 9–16th"));
                    sb.AppendLine(FormatStageSlotRangeEn("Stage 1", s3 + s2 + 1, s1, "permanent fixed floor"));
                    sb.AppendLine("• Regional VRS decides entry stage; Global VRS sets intra-stage seeding. Americas Tier 2+ events exclude Global Top 12.");
                }
            }
            else
            {
                if (zh)
                {
                    title = "VRS 亚洲赛区排名（AS）";
                    sb.AppendLine("<b>亚洲 VRS 区域榜</b>决定亚太战队在 <b>CS2 Major</b> 与亚洲认证赛事中的直邀资格，赛区归属严格取决于 <b>5 名核心首发选手国籍</b>（而非俱乐部注册地）。");
                    sb.AppendLine();
                    sb.AppendLine("<b>覆盖地理范围：</b>");
                    sb.AppendLine("• <b>亚洲（除 MENA 外）+ 大洋洲统一合并</b>：含东亚（中国、蒙古、日本、韩国等）、东南亚、南亚、中亚（哈萨克斯坦、乌兹别克斯坦、伊朗等）及大洋洲（澳大利亚、新西兰等）。");
                    sb.AppendLine("• 注：中东与北非（MENA，如沙特、阿联酋、以色列、埃及等）自 2025/06 起划归<b>欧洲区</b>。");
                    sb.AppendLine();
                    sb.AppendLine("<b>归属与平票裁定规则：</b>");
                    sb.AppendLine("• 单一榜单制：亚太/大洋洲首发占多数（≥3 人）即归属亚洲。");
                    sb.AppendLine("• <b>平票优先级第三（欧 > 美 > 亚）</b>：出现 2-2-1 平票时由欧洲或美洲优先。");
                    sb.AppendLine("• <b>撒哈拉以南非洲浮动</b>：当队内已有亚洲选手时，南非等非 MENA 非洲选手自动向下兼容计入亚洲（如 1欧+1美+2亚+1南非 → 3亚 归亚洲）。");
                    sb.AppendLine("• <b>3 个自然月冷却期</b>：严防 Major 前临时换人“润亚”抢直邀，3 人核心近 3 个月曾在其他赛区上榜将暂失亚洲 Major 资格。");
                    sb.AppendLine();
                    sb.AppendLine($"<b>本周期亚洲区 Major 席位（共 {total} 席 · 依据：{source}）：</b>");
                    sb.AppendLine(FormatStageSlotRangeZh("Stage 3（直通第三阶段）", 1, s3, "上届前 8 动态赢得"));
                    sb.AppendLine(FormatStageSlotRangeZh("Stage 2（直通第二阶段）", s3 + 1, s2, "上届 9–16 名动态赢得"));
                    sb.AppendLine(FormatStageSlotRangeZh("Stage 1（第一阶段保底）", s3 + s2 + 1, s1, "亚洲永久锁定保底，高阶段靠实战突破"));
                    sb.AppendLine("• 区域榜定资格与进驻阶段，入围后阶段内按<b>全球 VRS</b> 统一排种；亚洲区域次级赛（CAC / XSE / MESA / Melbourne 等）按亚洲榜顺位筛选且严禁全球前 12 名参赛。");
                }
                else
                {
                    title = "VRS Asia Regional Standings (AS)";
                    sb.AppendLine("<b>Asia VRS</b> determines Major direct invites and Asia-Pacific regional event qualification strictly by a roster's <b>5 core starters' nationalities</b>.");
                    sb.AppendLine();
                    sb.AppendLine("<b>Geographic Scope:</b>");
                    sb.AppendLine("• <b>Asia (excl. MENA) & Oceania unified</b>: East Asia, Southeast Asia, South Asia, Central Asia (Kazakhstan, Uzbekistan, Iran, etc.), Australia & New Zealand.");
                    sb.AppendLine("• Note: MENA nations (Saudi Arabia, UAE, Israel, Egypt, etc.) belong to <b>Europe VRS</b> since June 2025.");
                    sb.AppendLine();
                    sb.AppendLine("<b>Assignment & Tie-Breaker:</b>");
                    sb.AppendLine("• Single-list rule: majority (>=3) Asia/Oceania starters places the team in Asia.");
                    sb.AppendLine("• <b>Third Tie-Breaker Priority (EU > AM > AS)</b>: 2-2-1 ties break to Europe or Americas.");
                    sb.AppendLine("• Sub-Saharan African players float into Asia whenever an Asian starter is present (e.g. 1 EU + 1 AM + 2 AS + 1 ZA → 3 AS); 3-month cross-region cooldown prevents region-shopping.");
                    sb.AppendLine();
                    sb.AppendLine($"<b>Current Asia Major Quota ({total} Total · Basis: {source}):</b>");
                    sb.AppendLine(FormatStageSlotRangeEn("Stage 3", 1, s3, "earned by previous Major Top 8"));
                    sb.AppendLine(FormatStageSlotRangeEn("Stage 2", s3 + 1, s2, "earned by previous Major 9–16th"));
                    sb.AppendLine(FormatStageSlotRangeEn("Stage 1", s3 + s2 + 1, s1, "permanent fixed floor"));
                    sb.AppendLine("• Regional VRS decides entry stage; Global VRS sets intra-stage seeding. Asia Tier 2+ events exclude Global Top 12.");
                }
            }

            body = sb.ToString().TrimEnd();
        }
    }
}
