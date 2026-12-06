using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using BepInEx;
using EM.ZhAndVrsPatch;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace EM.ClubAndTourneySuite
{
    /// <summary>
    /// Native Unity UGUI control panel (F9) integrated with ESM26.GodPanel.
    /// </summary>
    public sealed class SuiteUguiPanel
    {
        private GameObject _canvasGo;
        private GameObject _mainPanelGo;
        private GameObject _returnPillGo;
        private RectTransform _returnSwitchBtnRt;
        private RectTransform _returnCloseBtnRt;
        private GameObject _disbandedBannerGo;
        private TextMeshProUGUI _disbandedBannerTxt;

        private TMP_FontAsset _font;
        private int _activeTab;
        private bool _visible;
        private string _teamSearch = "";
        private bool _femaleOnly;
        private bool _disbandedOnly;

        private readonly GameObject[] _tabPages = new GameObject[4];
        private readonly Image[] _tabBtnBgs = new Image[4];
        private TextMeshProUGUI _statusTxt;

        // GodPanel bar dynamic references
        private GameObject _gpConnectedGroup;
        private GameObject _gpMissingGroup;

        // Tab 0 (Bankrupt Teams) dynamic references
        private TMP_InputField _searchInput;
        private TextMeshProUGUI _femaleToggleTxt;
        private Image _femaleToggleBg;
        private TextMeshProUGUI _disbandedToggleTxt;
        private Image _disbandedToggleBg;
        private TextMeshProUGUI _teamCountTxt;
        private Transform _teamListContent;

        // Tab 1 (Auto Travel) dynamic references
        private readonly Image[] _ticketBtnBgs = new Image[3];
        private readonly Image[] _hotelBtnBgs = new Image[3];
        private (Image bg, TextMeshProUGUI txt) _silenceEmailToggle;

        // Tab 2 (ZH & VRS & Sponsors) dynamic references
        private (Image bg, TextMeshProUGUI txt) _fullZhToggle;
        private (Image bg, TextMeshProUGUI txt) _tacticsZhToggle;
        private (Image bg, TextMeshProUGUI txt) _vrsTextToggle;
        private (Image bg, TextMeshProUGUI txt) _vrsAlgoToggle;
        private (Image bg, TextMeshProUGUI txt) _sponsorRealismToggle;
        private (Image bg, TextMeshProUGUI txt) _customSponsorsToggle;
        private TextMeshProUGUI _zhStatsTxt;

        // Tab 3 (Tourney / Trophy / Alpha) dynamic references
        private int _tourneySubTab; // 0 = Planner, 1 = Settings & Summary
        private GameObject _plannerSubPage;
        private GameObject _settingsSubPage;
        private Image _subTabPlannerBg;
        private Image _subTabSettingsBg;
        private bool _plannerEditNextYear; // false = 本年, true = 明年预载
        private CycleYearPlan _draftPlan;
        private (Image bg, TextMeshProUGUI txt) _modeCurYearBtn;
        private (Image bg, TextMeshProUGUI txt) _modeNextYearBtn;
        private TextMeshProUGUI _ratioInfoTxt;
        private (Image bg, TextMeshProUGUI txt) _relaxOverlapBtn;
        private (Image bg, TextMeshProUGUI txt) _applyOrSaveBtn;
        private GameObject _clearPreloadBtnGo;
        private TextMeshProUGUI _plannerLockTxt;
        private Transform _plannerListContent;

        private (Image bg, TextMeshProUGUI txt) _dynTourneyToggle;
        private (Image bg, TextMeshProUGUI txt) _t1RotToggle;
        private (Image bg, TextMeshProUGUI txt) _trophyCustomToggle;
        private (Image bg, TextMeshProUGUI txt) _majorSplitToggle;
        private (Image bg, TextMeshProUGUI txt) _vegasToggle;
        private (Image bg, TextMeshProUGUI txt) _autoAlphaToggle;
        private (Image bg, TextMeshProUGUI txt) _padSquareToggle;
        private (Image bg, TextMeshProUGUI txt) _portraitAlphaToggle;
        private (Image bg, TextMeshProUGUI txt) _centerSnapToggle;
        private TextMeshProUGUI _rollSummaryTitleTxt;
        private TextMeshProUGUI _rollSummaryBodyTxt;

        private static readonly Color ColBgDark = new(0.055f, 0.082f, 0.145f, 0.965f);
        private static readonly Color ColHeader = new(0.086f, 0.130f, 0.220f, 1.0f);
        private static readonly Color ColCard = new(0.095f, 0.138f, 0.225f, 0.92f);
        private static readonly Color ColRow = new(0.115f, 0.165f, 0.260f, 0.90f);
        private static readonly Color ColAccent = new(0.090f, 0.480f, 0.780f, 1.0f);
        private static readonly Color ColTabOff = new(0.145f, 0.195f, 0.290f, 1.0f);
        private static readonly Color ColOn = new(0.100f, 0.540f, 0.360f, 1.0f);
        private static readonly Color ColOff = new(0.210f, 0.255f, 0.340f, 1.0f);
        private static readonly Color ColDanger = new(0.720f, 0.180f, 0.200f, 1.0f);
        private static readonly Color ColAmber = new(0.740f, 0.470f, 0.100f, 1.0f);
        private static readonly Color ColPurple = new(0.380f, 0.240f, 0.680f, 1.0f);
        private static readonly Color ColTextMain = new(0.95f, 0.97f, 1.0f, 1.0f);
        private static readonly Color ColTextSub = new(0.72f, 0.80f, 0.90f, 1.0f);

        public bool IsVisible => _visible;

        public void ToggleMainPanel()
        {
            GodPanelBridgeModule.TryConnect(quietIfMissing: true);

            if (GodPanelBridgeModule.IsAnyGodPanelOpen())
            {
                GodPanelBridgeModule.CloseAllGodPanels();
                SetVisible(true);
            }
            else
            {
                SetVisible(!_visible);
                if (_visible) GodPanelBridgeModule.CloseAllGodPanels();
            }
        }

        public void SetVisible(bool show)
        {
            _visible = show;
            if (show)
            {
                EnsureBuilt();
                RefreshFontIfNeeded();
                RefreshGodPanelStrip();
                SwitchTab(_activeTab);
            }
            if (_mainPanelGo != null)
                _mainPanelGo.SetActive(_visible);
        }

        public void TickOverlays()
        {
            try
            {
                // 1. Disbanded club banner when viewing a disbanded team in OrganizationWindow
                var win = BankruptTeamModule.CurrentOrgWindow;
                var team = BankruptTeamModule.CurrentViewedOrgTeam;
                bool showDisbandedBanner = win != null && team != null && win.gameObject.activeInHierarchy &&
                                           BankruptTeamModule.IsDisbandedSafe(team);

                // 2. Compact top-right return pill while GodPanel is open
                bool showReturnPill = !_visible && GodPanelBridgeModule.IsAnyGodPanelOpen();

                if ((showDisbandedBanner || showReturnPill) && _canvasGo == null)
                    EnsureBuilt();

                if (_disbandedBannerGo != null)
                {
                    if (showDisbandedBanner)
                    {
                        string msg = $"【已破产解散】{team.Name} 已退出职业赛场并移出 VRS 排名 —— 当前仅保留历史静态页面与荣誉记录";
                        if (_disbandedBannerTxt.text != msg) _disbandedBannerTxt.text = msg;
                        if (!_disbandedBannerGo.activeSelf) _disbandedBannerGo.SetActive(true);
                    }
                    else if (_disbandedBannerGo.activeSelf)
                    {
                        _disbandedBannerGo.SetActive(false);
                    }
                }

                if (_returnPillGo != null && _returnPillGo.activeSelf != showReturnPill)
                {
                    _returnPillGo.SetActive(showReturnPill);
                }
            }
            catch { }
        }

        private void EnsureBuilt()
        {
            if (_canvasGo != null) return;
            _font = FindGameChineseFont();

            _canvasGo = new GameObject("EM_ModSuite_UGUI_Canvas");
            UnityEngine.Object.DontDestroyOnLoad(_canvasGo);
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30050;
            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _canvasGo.AddComponent<GraphicRaycaster>();

            BuildDisbandedBanner(_canvasGo.transform);
            BuildReturnPill(_canvasGo.transform);
            BuildMainPanel(_canvasGo.transform);

            _mainPanelGo.SetActive(false);
            _returnPillGo.SetActive(false);
            _disbandedBannerGo.SetActive(false);
        }

        private void RefreshFontIfNeeded()
        {
            if (_font != null || _canvasGo == null) return;
            _font = FindGameChineseFont();
            if (_font == null) return;
            var all = _canvasGo.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null) all[i].font = _font;
            if (_searchInput != null)
                _searchInput.fontAsset = _font;
        }

        private static TMP_FontAsset FindGameChineseFont()
        {
            try
            {
                var tmps = UnityEngine.Object.FindObjectsOfType<TextMeshProUGUI>(true);
                if (tmps != null)
                {
                    for (int i = 0; i < tmps.Length; i++)
                    {
                        var t = tmps[i];
                        if (t == null || t.font == null || string.IsNullOrEmpty(t.text)) continue;
                        for (int c = 0; c < t.text.Length; c++)
                            if (t.text[c] >= 0x4E00 && t.text[c] <= 0x9FFF)
                                return t.font;
                    }
                    for (int i = 0; i < tmps.Length; i++)
                        if (tmps[i] != null && tmps[i].font != null)
                            return tmps[i].font;
                }
            }
            catch { }
            return TMP_Settings.defaultFontAsset;
        }

        private void BuildDisbandedBanner(Transform root)
        {
            _disbandedBannerGo = CreatePanel(root, "DisbandedOrgBanner", new Color(0.72f, 0.12f, 0.14f, 0.96f));
            var rt = _disbandedBannerGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(920f, 48f);
            rt.anchoredPosition = new Vector2(0f, -14f);

            _disbandedBannerTxt = CreateLabel(_disbandedBannerGo.transform, "", 19f, Color.white, TextAlignmentOptions.Center);
            StretchFull(_disbandedBannerTxt.rectTransform, 14f, 4f);
        }

        private void BuildReturnPill(Transform root)
        {
            _returnPillGo = CreatePanel(root, "GodPanelReturnPill", ColHeader);
            var rt = _returnPillGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.sizeDelta = new Vector2(310f, 46f);
            rt.anchoredPosition = new Vector2(-18f, -14f);

            var (swBg, _) = CreateButton(_returnPillGo.transform, "切回 F9 增强套件", 16f, ColAccent,
                new Vector2(6f, 6f), new Vector2(204f, 34f), () =>
                {
                    GodPanelBridgeModule.CloseAllGodPanels();
                    SetVisible(true);
                });
            _returnSwitchBtnRt = swBg != null ? swBg.rectTransform : null;

            var (clBg, _) = CreateButton(_returnPillGo.transform, "关闭", 16f, ColDanger,
                new Vector2(216f, 6f), new Vector2(88f, 34f), () =>
                {
                    GodPanelBridgeModule.CloseAllGodPanels();
                });
            _returnCloseBtnRt = clBg != null ? clBg.rectTransform : null;
        }

        public void TickReturnPillInputBypass()
        {
            if (_returnPillGo == null || !_returnPillGo.activeInHierarchy) return;
            if (!GodPanelBridgeModule.IsAnyGodPanelOpen()) return;
            if (!GodPanelBridgeModule.CheckMouseUpBypassingGodPanel(0)) return;
            try
            {
                Vector2 pos = Input.mousePosition;
                if (_returnSwitchBtnRt != null && RectTransformUtility.RectangleContainsScreenPoint(_returnSwitchBtnRt, pos, null))
                {
                    GodPanelBridgeModule.CloseAllGodPanels();
                    SetVisible(true);
                }
                else if (_returnCloseBtnRt != null && RectTransformUtility.RectangleContainsScreenPoint(_returnCloseBtnRt, pos, null))
                {
                    GodPanelBridgeModule.CloseAllGodPanels();
                }
            }
            catch { }
        }

        private void BuildMainPanel(Transform root)
        {
            const float W = 1140f;
            const float H = 760f;

            _mainPanelGo = CreatePanel(root, "MainControlPanel", ColBgDark);
            var rt = _mainPanelGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(W, H);
            rt.anchoredPosition = Vector2.zero;

            // Subtle outer border frame via top accent bar
            var accentBar = CreatePanel(_mainPanelGo.transform, "TopAccent", ColAccent);
            SetTopStretch(accentBar.GetComponent<RectTransform>(), 0f, 4f);

            // 1. Header bar (height 54)
            var header = CreatePanel(_mainPanelGo.transform, "Header", ColHeader);
            SetTopStretch(header.GetComponent<RectTransform>(), 4f, 54f);

            var title = CreateLabel(header.transform,
                "EM2026 增强套件总控中心 (F9 统一入口)  —  破产解散 / 差旅防骚扰 / 汉化VRS / 动态赛事奖杯 / GodPanel",
                20f, ColTextMain, TextAlignmentOptions.MidlineLeft);
            title.fontStyle = FontStyles.Bold;
            var trt = title.rectTransform;
            trt.anchorMin = new Vector2(0f, 0f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.offsetMin = new Vector2(20f, 4f);
            trt.offsetMax = new Vector2(-130f, -4f);

            CreateButton(header.transform, "关闭 (F9)", 16f, ColDanger,
                new Vector2(W - 118f, 10f), new Vector2(104f, 34f), () => SetVisible(false));

            // 2. Main Tab Bar (y=64, height 42)
            var tabNames = new[] { "1. 破产解散队伍", "2. 差旅/邮件防骚扰", "3. 汉化 & VRS 真实化", "4. 动态赛事 / 奖杯 / 抠图" };
            float tabGap = 8f;
            float tabW = (W - 32f - tabGap * 3) / 4f;
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var (bg, _) = CreateButton(_mainPanelGo.transform, tabNames[i], 18f, ColTabOff,
                    new Vector2(16f + i * (tabW + tabGap), H - 64f - 42f), new Vector2(tabW, 42f),
                    () => SwitchTab(idx));
                _tabBtnBgs[i] = bg;
            }

            // 3. GodPanel Non-Overlapping Switcher Strip (y=114, height 44)
            var gpStrip = CreatePanel(_mainPanelGo.transform, "GodPanelStrip", ColCard);
            SetTopStretch(gpStrip.GetComponent<RectTransform>(), 114f, 44f, 16f, 16f);

            _gpConnectedGroup = new GameObject("Connected");
            _gpConnectedGroup.transform.SetParent(gpStrip.transform, false);
            StretchFull(_gpConnectedGroup.AddComponent<RectTransform>(), 0f, 0f);

            var gpLbl = CreateLabel(_gpConnectedGroup.transform, "上帝修改器 (ESM26.GodPanel · 已接管汉化):", 17f, new Color(0.80f, 0.72f, 1.0f, 1f), TextAlignmentOptions.MidlineLeft);
            SetRect(gpLbl.rectTransform, 14f, 4f, 355f, 36f);

            CreateButton(_gpConnectedGroup.transform, "切到 GodPanel 主修改器", 16f, ColPurple,
                new Vector2(376f, 6f), new Vector2(228f, 32f), () => OpenGodPanelAndHide("main"));
            CreateButton(_gpConnectedGroup.transform, "切到 实时编辑器 (LiveEditor)", 16f, ColPurple,
                new Vector2(614f, 6f), new Vector2(248f, 32f), () => OpenGodPanelAndHide("live"));
            CreateButton(_gpConnectedGroup.transform, "切到 比赛检视器", 16f, ColPurple,
                new Vector2(872f, 6f), new Vector2(220f, 32f), () => OpenGodPanelAndHide("match"));

            _gpMissingGroup = new GameObject("Missing");
            _gpMissingGroup.transform.SetParent(gpStrip.transform, false);
            StretchFull(_gpMissingGroup.AddComponent<RectTransform>(), 0f, 0f);

            var missLbl = CreateLabel(_gpMissingGroup.transform, "上帝修改器 (ESM26.GodPanel)：暂未检测到或尚未初始化完成", 16f, ColTextSub, TextAlignmentOptions.MidlineLeft);
            SetRect(missLbl.rectTransform, 14f, 4f, 700f, 36f);
            CreateButton(_gpMissingGroup.transform, "重新检测 GodPanel", 15f, ColOff,
                new Vector2(W - 32f - 180f, 6f), new Vector2(168f, 32f), () =>
                {
                    bool ok = GodPanelBridgeModule.TryConnect(quietIfMissing: false);
                    RefreshGodPanelStrip();
                    SetStatus(ok ? "已成功连接 ESM26.GodPanel 并注入中文/VRS 词库！" : "未在当前进程中检测到 ESM26.GodPanel。");
                });

            // 4. Content Area (from top 166 to bottom 54 -> height 540)
            var bodyArea = new GameObject("BodyArea");
            bodyArea.transform.SetParent(_mainPanelGo.transform, false);
            var brt = bodyArea.AddComponent<RectTransform>();
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(16f, 52f);
            brt.offsetMax = new Vector2(-16f, -166f);

            _tabPages[0] = BuildBankruptTeamsTab(bodyArea.transform);
            _tabPages[1] = BuildAutoTravelTab(bodyArea.transform);
            _tabPages[2] = BuildZhVrsTab(bodyArea.transform);
            _tabPages[3] = BuildTourneyAlphaTab(bodyArea.transform);

            // 5. Status Footer Bar (bottom 44px)
            var footer = CreatePanel(_mainPanelGo.transform, "Footer", ColHeader);
            var frt = footer.GetComponent<RectTransform>();
            frt.anchorMin = new Vector2(0f, 0f);
            frt.anchorMax = new Vector2(1f, 0f);
            frt.pivot = new Vector2(0.5f, 0f);
            frt.sizeDelta = new Vector2(0f, 42f);
            frt.anchoredPosition = Vector2.zero;

            _statusTxt = CreateLabel(footer.transform, "就绪：按 F9 可随时开关本面板；修改器与本面板互斥切换，不会重叠挡视线。", 16f, new Color(0.55f, 0.90f, 1.0f, 1f), TextAlignmentOptions.MidlineLeft);
            StretchFull(_statusTxt.rectTransform, 18f, 4f);
        }

        private void OpenGodPanelAndHide(string which)
        {
            GodPanelBridgeModule.TryConnect(quietIfMissing: true);
            SetVisible(false);
            if (!GodPanelBridgeModule.OpenGodPanelWindow(which))
            {
                SetVisible(true);
                SetStatus("未能打开 GodPanel 窗口（请确认 GodPanel 插件已启动并进入主界面）。");
            }
        }

        private void RefreshGodPanelStrip()
        {
            bool ok = GodPanelBridgeModule.IsGodPanelPresent;
            if (_gpConnectedGroup != null) _gpConnectedGroup.SetActive(ok);
            if (_gpMissingGroup != null) _gpMissingGroup.SetActive(!ok);
        }

        private void SetStatus(string msg)
        {
            if (_statusTxt != null) _statusTxt.text = msg ?? "";
        }

        private void SwitchTab(int idx)
        {
            _activeTab = Math.Clamp(idx, 0, 3);
            for (int i = 0; i < 4; i++)
            {
                if (_tabPages[i] != null) _tabPages[i].SetActive(i == _activeTab);
                if (_tabBtnBgs[i] != null) _tabBtnBgs[i].color = (i == _activeTab) ? ColAccent : ColTabOff;
            }

            if (_activeTab == 0) RefreshTeamList();
            else if (_activeTab == 1) RefreshAutoTravelVisuals();
            else if (_activeTab == 2) RefreshZhVrsVisuals();
            else if (_activeTab == 3) RefreshTourneyAlphaVisuals();
        }

        // =====================================================================
        // TAB 0: BANKRUPT / KILL TEAM
        // =====================================================================
        private GameObject BuildBankruptTeamsTab(Transform parent)
        {
            var page = new GameObject("Tab_BankruptTeams");
            page.transform.SetParent(parent, false);
            StretchFull(page.AddComponent<RectTransform>(), 0f, 0f);

            // Top filter bar (height 44)
            var filterBar = CreatePanel(page.transform, "FilterBar", ColCard);
            SetTopStretch(filterBar.GetComponent<RectTransform>(), 0f, 44f);

            var searchLbl = CreateLabel(filterBar.transform, "搜索队名:", 17f, ColTextMain, TextAlignmentOptions.MidlineLeft);
            SetRect(searchLbl.rectTransform, 12f, 4f, 88f, 36f);

            _searchInput = CreateInputField(filterBar.transform, "输入队伍英文/简称搜索...", new Vector2(100f, 5f), new Vector2(280f, 34f));
            _searchInput.onValueChanged.AddListener((UnityAction<string>)(val =>
            {
                _teamSearch = val ?? "";
                RefreshTeamList();
            }));

            CreateButton(filterBar.transform, "清空", 15f, ColOff, new Vector2(386f, 5f), new Vector2(58f, 34f), () =>
            {
                _teamSearch = "";
                if (_searchInput != null) _searchInput.text = "";
                RefreshTeamList();
            });

            (_femaleToggleBg, _femaleToggleTxt) = CreateButton(filterBar.transform, "○ 只看女子队 (IsFemale)", 16f, ColOff,
                new Vector2(454f, 5f), new Vector2(226f, 34f), () =>
                {
                    _femaleOnly = !_femaleOnly;
                    RefreshTeamList();
                });

            (_disbandedToggleBg, _disbandedToggleTxt) = CreateButton(filterBar.transform, "○ 只看已破产解散", 16f, ColOff,
                new Vector2(688f, 5f), new Vector2(182f, 34f), () =>
                {
                    _disbandedOnly = !_disbandedOnly;
                    RefreshTeamList();
                });

            CreateButton(filterBar.transform, "刷新列表", 16f, ColAccent,
                new Vector2(878f, 5f), new Vector2(104f, 34f), RefreshTeamList);

            // One-click rescue for accidental mass disband. Restores every club
            // recorded by KillTeam, including squads/sponsors/budgets/tournaments.
            CreateButton(filterBar.transform, "一键全恢复", 14f, ColOn,
                new Vector2(990f, 5f), new Vector2(108f, 34f), () =>
                {
                    SetStatus(BankruptTeamModule.RestoreAllDisbanded());
                    RefreshTeamList();
                });

            // Hint + counter bar anchored to top (top 48..76, safely above TeamScroll topInset 80)
            var hintBar = new GameObject("HintBar");
            hintBar.transform.SetParent(page.transform, false);
            SetTopStretch(hintBar.AddComponent<RectTransform>(), 48f, 28f);

            _teamCountTxt = CreateLabel(hintBar.transform,
                "深度恢复检查本生涯的空阵容，可先预览球队和选手。",
                15f, ColTextSub, TextAlignmentOptions.MidlineLeft);
            SetTopStretch(_teamCountTxt.rectTransform, 0f, 28f, 6f, 380f);

            CreateButton(hintBar.transform, "预览空阵容", 14f, ColPurple,
                new Vector2(730f, 0f), new Vector2(176f, 28f), () =>
                {
                    string preview = BankruptTeamModule.ReviewDeepRecoveryPreview(out var rows);
                    for (int i = _teamListContent.childCount - 1; i >= 0; i--)
                        UnityEngine.Object.Destroy(_teamListContent.GetChild(i).gameObject);
                    if (rows.Count == 0)
                    {
                        AddSimpleRow(_teamListContent, preview);
                        if (_teamCountTxt != null) _teamCountTxt.text = "空阵容恢复预览：当前生涯无待恢复的空阵容（点「刷新列表」返回）。";
                    }
                    else
                    {
                        if (_teamCountTxt != null)
                            _teamCountTxt.text = $"空阵容恢复预览：共 {rows.Count} 支球队待核对（确认无误后点「确认按预览恢复」，或点「刷新列表」返回）";
                        foreach (string row in rows) AddPreviewRow(_teamListContent, row);
                    }
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_teamListContent.GetComponent<RectTransform>());
                    SetStatus(rows.Count > 0 ? $"已生成 {rows.Count} 支空阵容恢复预览，请在下方逐队核对选手后点击「确认按预览恢复」。" : preview);
                });
            CreateButton(hintBar.transform, "确认按预览恢复", 14f, ColOn,
                new Vector2(914f, 0f), new Vector2(186f, 28f), () =>
                {
                    SetStatus(BankruptTeamModule.ReviewDeepRecovery(true));
                    RefreshTeamList();
                });

            // ScrollView for team rows
            var (_, content) = CreateScrollView(page.transform, "TeamScroll", 80f, 0f);
            _teamListContent = content;

            return page;
        }

        private void RefreshTeamList()
        {
            if (_teamListContent == null) return;

            if (_femaleToggleBg != null) _femaleToggleBg.color = _femaleOnly ? ColOn : ColOff;
            if (_femaleToggleTxt != null) _femaleToggleTxt.text = _femaleOnly ? "● 只看女子队 (IsFemale)" : "○ 只看女子队 (IsFemale)";
            if (_disbandedToggleBg != null) _disbandedToggleBg.color = _disbandedOnly ? ColOn : ColOff;
            if (_disbandedToggleTxt != null) _disbandedToggleTxt.text = _disbandedOnly ? "● 只看已破产解散" : "○ 只看已破产解散";

            // Clear existing rows
            for (int i = _teamListContent.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_teamListContent.GetChild(i).gameObject);

            try
            {
                var teams = Il2CppListUtil.ToManaged(DataTeams.List);
                if (teams == null || teams.Count == 0)
                {
                    AddSimpleRow(_teamListContent, "尚未加载存档或当前场景无俱乐部数据（请进入生涯存档主界面后再打开 F9）。");
                    return;
                }

                var places = DataTeams.ERSPlaces();
                var matched = new List<(DataTeam t, int rank)>();
                int femaleTotal = 0, disbandedTotal = 0;

                for (int i = 0; i < teams.Count; i++)
                {
                    var t = teams[i];
                    if (t == null) continue;
                    bool isDis = BankruptTeamModule.IsDisbandedSafe(t);
                    if (t.IsFemale) femaleTotal++;
                    if (isDis) disbandedTotal++;

                    if (_femaleOnly && !t.IsFemale) continue;
                    if (_disbandedOnly && !isDis) continue;
                    if (!string.IsNullOrWhiteSpace(_teamSearch))
                    {
                        bool hit = (t.Name?.IndexOf(_teamSearch, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                   (t.Nick?.IndexOf(_teamSearch, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                   (t.Id?.IndexOf(_teamSearch, StringComparison.OrdinalIgnoreCase) >= 0);
                        if (!hit) continue;
                    }
                    int r = (places != null && t.Id != null && places.ContainsKey(t.Id)) ? places.get_Item(t.Id) : 9999;
                    matched.Add((t, r));
                }

                if (_teamCountTxt != null)
                    _teamCountTxt.text = $"共匹配 {matched.Count} 支战队（存档总计 {teams.Count} 支 | 女子队 {femaleTotal} 支 | 已破产解散 {disbandedTotal} 支）— 显示前 80 支";

                var ordered = matched.OrderBy(x => x.rank).ThenByDescending(x => x.t.Rating).Take(80).ToList();
                if (ordered.Count == 0)
                {
                    AddSimpleRow(_teamListContent, "当前筛选条件下没有匹配的战队。");
                    return;
                }

                foreach (var item in ordered)
                {
                    var team = item.t;
                    bool isDis = BankruptTeamModule.IsDisbandedSafe(team);
                    bool isUser = DataTeam.IsOwnedByUser(team);

                    var row = CreatePanel(_teamListContent, "TeamRow", isDis ? new Color(0.24f, 0.10f, 0.12f, 0.90f) : ColRow);
                    var le = row.AddComponent<LayoutElement>();
                    le.preferredHeight = 44f;
                    le.minHeight = 44f;

                    string rankTag = isDis ? "<color=#FF7070>[已解散]</color>" : (item.rank < 9999 ? $"<color=#38BDF8>#{item.rank}</color>" : "<color=#94A3B8>未上榜</color>");
                    string femTag = team.IsFemale ? "<color=#F472B6>[女]</color> " : "";
                    string ownTag = isUser ? "<color=#4ADE80>[玩家]</color> " : "";
                    string infoStr = $"{rankTag}  {ownTag}{femTag}<b>{team.Name}</b>   <color=#94A3B8>| VRS: {team.ERS}  | 评分: {team.Rating:F1}  | 奖杯: {team.TrophyCount}</color>";

                    var infoTxt = CreateLabel(row.transform, infoStr, 17f, ColTextMain, TextAlignmentOptions.MidlineLeft);
                    SetRect(infoTxt.rectTransform, 14f, 4f, 650f, 36f);

                    if (isUser)
                    {
                        var lockTxt = CreateLabel(row.transform, "玩家执教俱乐部（受保护）", 15f, new Color(0.45f, 0.90f, 0.60f, 1f), TextAlignmentOptions.MidlineRight);
                        SetRect(lockTxt.rectTransform, 670f, 4f, 390f, 36f);
                    }
                    else if (!isDis)
                    {
                        CreateButton(row.transform, "破产解散 + 退役全队", 15f, ColDanger,
                            new Vector2(680f, 5f), new Vector2(196f, 34f), () =>
                            {
                                SetStatus(BankruptTeamModule.KillTeam(team, retirePlayers: true));
                                RefreshTeamList();
                            });

                        CreateButton(row.transform, "仅解散 (变自由人)", 15f, ColAmber,
                            new Vector2(884f, 5f), new Vector2(180f, 34f), () =>
                            {
                                SetStatus(BankruptTeamModule.KillTeam(team, retirePlayers: false));
                                RefreshTeamList();
                            });
                    }
                    else
                    {
                        CreateButton(row.transform, "撤销恢复俱乐部存续", 15f, ColOn,
                            new Vector2(820f, 5f), new Vector2(244f, 34f), () =>
                            {
                                SetStatus(BankruptTeamModule.RestoreTeam(team));
                                RefreshTeamList();
                            });
                    }
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate(_teamListContent.GetComponent<RectTransform>());
            }
            catch (Exception ex)
            {
                AddSimpleRow(_teamListContent, $"读取队伍列表异常: {ex.Message}");
            }
        }

        // =====================================================================
        // TAB 1: AUTO TRAVEL & ANTI-SPAM EMAILS
        // =====================================================================
        private GameObject BuildAutoTravelTab(Transform parent)
        {
            var page = new GameObject("Tab_AutoTravel");
            page.transform.SetParent(parent, false);
            StretchFull(page.AddComponent<RectTransform>(), 0f, 0f);

            var card1 = CreatePanel(page.transform, "TicketCard", ColCard);
            SetTopStretch(card1.GetComponent<RectTransform>(), 0f, 128f);

            var t1 = CreateLabel(card1.transform, "【机票自动预订策略】设定后以后每次打线下赛将自动完成订票，彻底跳过反复弹窗询问：", 18f, ColTextMain, TextAlignmentOptions.MidlineLeft);
            SetTopStretch(t1.rectTransform, 10f, 34f, 18f, 18f);

            string[] tNames = { "每次弹窗询问（原版默认）", "以后永远自动订头等舱 (First Class)", "以后永远自动订商务/经济舱" };
            TravelTicketMode[] tModes = { TravelTicketMode.Ask, TravelTicketMode.FirstClass, TravelTicketMode.BusinessOrEconomy };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var (bg, _) = CreateButton(card1.transform, tNames[i], 17f, ColOff,
                    new Vector2(18f + i * 356f, 20f), new Vector2(342f, 50f), () =>
                    {
                        PatchConfig.TicketMode.Value = tModes[idx];
                        RefreshAutoTravelVisuals();
                        SetStatus($"已设定机票策略：{tNames[idx]}（已自动保存配置）");
                    });
                _ticketBtnBgs[i] = bg;
            }

            var card2 = CreatePanel(page.transform, "HotelCard", ColCard);
            SetTopStretch(card2.GetComponent<RectTransform>(), 144f, 128f);

            var t2 = CreateLabel(card2.transform, "【酒店自动预订策略】设定后以后每次打线下赛将自动完成订房，不再弹出重复对话：", 18f, ColTextMain, TextAlignmentOptions.MidlineLeft);
            SetTopStretch(t2.rectTransform, 10f, 34f, 18f, 18f);

            string[] hNames = { "每次弹窗询问（原版默认）", "以后永远自动订五星酒店 (5-Star)", "以后永远自动订四星酒店 (4-Star)" };
            TravelHotelMode[] hModes = { TravelHotelMode.Ask, TravelHotelMode.FiveStar, TravelHotelMode.FourStar };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var (bg, _) = CreateButton(card2.transform, hNames[i], 17f, ColOff,
                    new Vector2(18f + i * 356f, 20f), new Vector2(342f, 50f), () =>
                    {
                        PatchConfig.HotelMode.Value = hModes[idx];
                        RefreshAutoTravelVisuals();
                        SetStatus($"已设定酒店策略：{hNames[idx]}（已自动保存配置）");
                    });
                _hotelBtnBgs[i] = bg;
            }

            var card3 = CreatePanel(page.transform, "EmailCard", ColCard);
            SetTopStretch(card3.GetComponent<RectTransform>(), 288f, 120f);

            _silenceEmailToggle = CreateButton(card3.transform, "", 17f, ColOn,
                new Vector2(18f, 56f), new Vector2(760f, 44f), () =>
                {
                    PatchConfig.SilenceTravelConfirmEmails.Value = !PatchConfig.SilenceTravelConfirmEmails.Value;
                    RefreshAutoTravelVisuals();
                });

            var tip = CreateLabel(card3.transform,
                "提示：即使保持“每次询问”，当你在交谈界面点开订机票/订酒店对话时，屏幕底部也会自动出现一键“以后永远订头等舱/五星酒店”快捷条。",
                16f, ColTextSub, TextAlignmentOptions.MidlineLeft);
            SetTopStretch(tip.rectTransform, 72f, 38f, 18f, 18f);

            return page;
        }

        private void RefreshAutoTravelVisuals()
        {
            var tm = PatchConfig.TicketMode.Value;
            _ticketBtnBgs[0].color = (tm == TravelTicketMode.Ask) ? ColAccent : ColOff;
            _ticketBtnBgs[1].color = (tm == TravelTicketMode.FirstClass) ? ColOn : ColOff;
            _ticketBtnBgs[2].color = (tm == TravelTicketMode.BusinessOrEconomy) ? ColOn : ColOff;

            var hm = PatchConfig.HotelMode.Value;
            _hotelBtnBgs[0].color = (hm == TravelHotelMode.Ask) ? ColAccent : ColOff;
            _hotelBtnBgs[1].color = (hm == TravelHotelMode.FiveStar) ? ColOn : ColOff;
            _hotelBtnBgs[2].color = (hm == TravelHotelMode.FourStar) ? ColOn : ColOff;

            SetToggleVisual(_silenceEmailToggle, PatchConfig.SilenceTravelConfirmEmails.Value,
                "自动预订后同时静默“已为你订好机票/酒店”的回执确认邮件（强烈推荐开启）");
        }

        // =====================================================================
        // TAB 2: FULL ZH, VRS REALISM & SPONSOR REALISM
        // =====================================================================
        private GameObject BuildZhVrsTab(Transform parent)
        {
            var page = new GameObject("Tab_ZhVrs");
            page.transform.SetParent(parent, false);
            StretchFull(page.AddComponent<RectTransform>(), 0f, 0f);

            var card = CreatePanel(page.transform, "ZhCard", ColCard);
            SetTopStretch(card.GetComponent<RectTransform>(), 0f, 304f);

            _fullZhToggle = CreateButton(card.transform, "", 16f, ColOn, new Vector2(18f, 250f), new Vector2(1070f, 40f), () =>
            {
                PatchConfig.EnableFullZh.Value = !PatchConfig.EnableFullZh.Value;
                RefreshZhVrsVisuals();
            });
            _tacticsZhToggle = CreateButton(card.transform, "", 16f, ColOn, new Vector2(18f, 202f), new Vector2(1070f, 40f), () =>
            {
                PatchConfig.EnableTacticsZh.Value = !PatchConfig.EnableTacticsZh.Value;
                RefreshZhVrsVisuals();
            });
            _vrsTextToggle = CreateButton(card.transform, "", 16f, ColOn, new Vector2(18f, 154f), new Vector2(1070f, 40f), () =>
            {
                PatchConfig.EnableVrsTextRealism.Value = !PatchConfig.EnableVrsTextRealism.Value;
                RefreshZhVrsVisuals();
            });
            _vrsAlgoToggle = CreateButton(card.transform, "", 16f, ColOn, new Vector2(18f, 106f), new Vector2(1070f, 40f), () =>
            {
                PatchConfig.EnableVrsAlgoRealism.Value = !PatchConfig.EnableVrsAlgoRealism.Value;
                RefreshZhVrsVisuals();
            });
            _sponsorRealismToggle = CreateButton(card.transform, "", 16f, ColOn, new Vector2(18f, 58f), new Vector2(1070f, 40f), () =>
            {
                SuiteConfig.EnableSponsorRealism.Value = !SuiteConfig.EnableSponsorRealism.Value;
                if (SuiteConfig.EnableSponsorRealism.Value) SponsorRealismModule.ApplyToLiveDatabase();
                RefreshZhVrsVisuals();
            });
            _customSponsorsToggle = CreateButton(card.transform, "", 16f, ColOn, new Vector2(18f, 10f), new Vector2(1070f, 40f), () =>
            {
                SuiteConfig.EnableCustomSponsors.Value = !SuiteConfig.EnableCustomSponsors.Value;
                if (SuiteConfig.EnableCustomSponsors.Value) SponsorRealismModule.ApplyToLiveDatabase();
                RefreshZhVrsVisuals();
            });

            var actionCard = CreatePanel(page.transform, "ZhActions", ColCard);
            SetTopStretch(actionCard.GetComponent<RectTransform>(), 316f, 254f);

            CreateButton(actionCard.transform, "立即热重载词库 / 赞助商并全屏刷新 VRS", 16f, ColAccent,
                new Vector2(18f, 200f), new Vector2(520f, 40f), () =>
                {
                    SafeSuiteBridge.TriggerReloadAll();
                    RefreshZhVrsVisuals();
                    SetStatus($"已热重载中文词库、赞助商真实化(400原版+{SponsorRealismModule.CustomPoolCount}自定义)并刷新全屏 VRS 文案！");
                });

            CreateButton(actionCard.transform, "一键导出控制台日志与诊断报告 (BepInEx + Player.log)", 16f, ColOn,
                new Vector2(556f, 200f), new Vector2(520f, 40f), () =>
                {
                    SetStatus(ExportConsoleLogsBundle());
                });

            CreateButton(actionCard.transform, "导出历史战绩供 TimelineAnalyzer 分析 (.txt)", 16f, ColAccent,
                new Vector2(18f, 152f), new Vector2(520f, 40f), () =>
                {
                    SetStatus(HistoryExportModule.ExportToFile(out _));
                });

            CreateButton(actionCard.transform, "打开导出文件夹 (日志 / 历史战绩 exports)", 16f, ColOff,
                new Vector2(556f, 152f), new Vector2(520f, 40f), () =>
                {
                    SetStatus(OpenExportsFolder());
                });

            CreateButton(actionCard.transform, "导出未汉化探针清单到磁盘 (untranslated_ui.json)", 16f, ColPurple,
                new Vector2(18f, 104f), new Vector2(520f, 40f), () =>
                {
                    try
                    {
                        SetStatus(SafeSuiteBridge.ExportUntranslatedJson());
                    }
                    catch (Exception ex) { SetStatus($"导出失败: {ex.Message}"); }
                });

            _zhStatsTxt = CreateLabel(actionCard.transform, "", 15f, ColTextSub, TextAlignmentOptions.TopLeft);
            SetTopStretch(_zhStatsTxt.rectTransform, 154f, 86f, 18f, 18f);

            return page;
        }

        private static string GetExportsRootDir()
        {
            return Path.Combine(Paths.ConfigPath, "EM.ModSuite", "exports");
        }

        private static string CopyFileShared(string srcPath, string dstPath)
        {
            if (string.IsNullOrWhiteSpace(srcPath) || !File.Exists(srcPath))
                return null;
            using var fs = new FileStream(srcPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var outFs = new FileStream(dstPath, FileMode.Create, FileAccess.Write, FileShare.Read);
            fs.CopyTo(outFs);
            return dstPath;
        }

        private static string ExportConsoleLogsBundle()
        {
            try
            {
                string root = GetExportsRootDir();
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string bundleDir = Path.Combine(root, $"log_export_{stamp}");
                Directory.CreateDirectory(bundleDir);

                var exported = new List<string>();

                // 1. BepInEx console log (exact mirror of the black console window)
                string bepLogSrc = Path.Combine(Paths.BepInExRootPath, "LogOutput.log");
                string bepLogDst = Path.Combine(bundleDir, "BepInEx_Console_LogOutput.log");
                if (CopyFileShared(bepLogSrc, bepLogDst) != null)
                    exported.Add("BepInEx_Console_LogOutput.log");

                // 2. Unity Player.log
                string playerLogSrc = Application.consoleLogPath;
                string playerLogDst = Path.Combine(bundleDir, "Unity_Player.log");
                if (CopyFileShared(playerLogSrc, playerLogDst) != null)
                    exported.Add("Unity_Player.log");

                // 3. Diagnostic summary + key highlights
                var sb = new StringBuilder();
                sb.AppendLine("=== EM2026 ModSuite 控制台日志与运行诊断报告 ===");
                sb.AppendLine($"导出时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                sb.AppendLine($"Unity 版本: {Application.unityVersion}");
                sb.AppendLine($"已导出文件: {(exported.Count > 0 ? string.Join(", ", exported) : "无")}");
                sb.AppendLine($"赞助商统计: 原版重命名={SponsorRealismModule.LastRenamedCount}, 归属国修正={SponsorRealismModule.LastCountryFixedCount}, 新增池={SponsorRealismModule.CustomPoolCount}, 已注入={SponsorRealismModule.LastInjectedCount}");

                try
                {
                    int teamsCnt = Il2CppListUtil.ToManaged(DataTeams.List)?.Count ?? 0;
                    int sponsorsCnt = Il2CppListUtil.ToManaged(DataSponsors.List)?.Count ?? 0;
                    sb.AppendLine($"当前存档状态: 战队={teamsCnt}, 赞助商={sponsorsCnt}");
                }
                catch
                {
                    sb.AppendLine("当前存档状态: 尚未进入存档或数据未加载");
                }

                if (File.Exists(bepLogDst))
                {
                    sb.AppendLine();
                    sb.AppendLine("--- BepInEx 控制台日志关键摘录 (Warning / Error / Exception / Workshop / ImportQueue / SlotController) ---");
                    var lines = File.ReadAllLines(bepLogDst, Encoding.UTF8);
                    var keyLines = lines.Where(l =>
                        l.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        l.IndexOf("Warning", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        l.IndexOf("Exception", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        l.IndexOf("[Workshop]", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        l.IndexOf("[ImportQueue]", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        l.IndexOf("[SlotController]", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        l.IndexOf("[ClubSuite]", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        l.IndexOf("[SponsorRealism]", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        l.IndexOf("[ZhVrs]", StringComparison.OrdinalIgnoreCase) >= 0).TakeLast(200).ToList();
                    foreach (var kl in keyLines)
                        sb.AppendLine(kl);
                }

                File.WriteAllText(Path.Combine(bundleDir, "Diagnostic_Summary.txt"), sb.ToString(), Encoding.UTF8);
                exported.Add("Diagnostic_Summary.txt");

                try { GUIUtility.systemCopyBuffer = bundleDir; } catch { }
                return $"已导出 {exported.Count} 份日志文件（路径已复制到剪贴板）：{bundleDir}";
            }
            catch (Exception ex)
            {
                return $"导出日志失败：{ex.Message}";
            }
        }

        private static string OpenExportsFolder()
        {
            try
            {
                string root = GetExportsRootDir();
                Directory.CreateDirectory(root);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{root}\"",
                    UseShellExecute = true
                });
                return $"已打开日志导出目录：{root}";
            }
            catch (Exception ex)
            {
                return $"打开目录失败：{ex.Message}";
            }
        }

        private void RefreshZhVrsVisuals()
        {
            SetToggleVisual(_fullZhToggle, PatchConfig.EnableFullZh.Value, "完全汉化覆写注入（热加载 zh_overrides.json，补全原版缺失词条）");
            SetToggleVisual(_tacticsZhToggle, PatchConfig.EnableTacticsZh.Value, "赛中战术与策略选择界面完全汉化（tactics_zh.json + CS2 专业术语）");
            SetToggleVisual(_vrsTextToggle, PatchConfig.EnableVrsTextRealism.Value, "VRS 名称真实化（将游戏内全部 ERS / 电竞地区排名 替换为 VRS / Valve 地区排名）");
            SetToggleVisual(_vrsAlgoToggle, PatchConfig.EnableVrsAlgoRealism.Value, "VRS 算法参数真实化（Valve 180天滚动窗 / 30天宽限 / Top10桶 / 3人核心 / 级别权重）");
            SetToggleVisual(_sponsorRealismToggle, SuiteConfig.EnableSponsorRealism.Value, "原版 400 家赞助商真实化（真名 + 真实高清图标 + 400 家归属国修正 + 简介同步替换）");
            SetToggleVisual(_customSponsorsToggle, SuiteConfig.EnableCustomSponsors.Value,
                $"新增 {SponsorRealismModule.CustomPoolCount} 家自定义真实赞助商（含独立「网络安全 / 电信通信 / 域名与主机」类别）");

            if (_zhStatsTxt != null)
            {
                int captured = SafeSuiteBridge.GetUntranslatedCount();
                _zhStatsTxt.text =
                    $"赞助商状态：已重命名 {SponsorRealismModule.LastRenamedCount} 家 | 归属国修正 {SponsorRealismModule.LastCountryFixedCount} 家 | 新增池 {SponsorRealismModule.CustomPoolCount} 家（已注入 {SponsorRealismModule.LastInjectedCount}）| 简介 {SponsorRealismModule.LastDescRewrittenCount} 条\n" +
                    $"AI 调试桥监听地址：http://127.0.0.1:27499/health （支持 /snapshot /tactics /tournaments /i18n/dump /i18n/reload /inspect/ui）\n" +
                    $"当前探针已捕获潜在未汉化文本：{captured} 条  |  PlayerControl 手控选手：13/13 钩子生效（赛中按 F11 接管）";
            }
        }

        // =====================================================================
        // TAB 3: DYNAMIC TOURNAMENTS PLANNER, TROPHY ROOM & AUTO-ALPHA
        // =====================================================================
        private GameObject BuildTourneyAlphaTab(Transform parent)
        {
            var page = new GameObject("Tab_TourneyAlpha");
            page.transform.SetParent(parent, false);
            StretchFull(page.AddComponent<RectTransform>(), 0f, 0f);

            // Top Sub-Tab Bar (top 0, height 36)
            var subBar = CreatePanel(page.transform, "TourneySubBar", new Color(0.07f, 0.105f, 0.18f, 0.96f));
            SetTopStretch(subBar.GetComponent<RectTransform>(), 0f, 36f);

            (_subTabPlannerBg, _) = CreateButton(subBar.transform, "本年轮换 & 明年预载规划器（T2-T4 比例 / 加场 / 逐项替换）", 16f, ColAccent,
                new Vector2(6f, 3f), new Vector2(540f, 30f), () => { _tourneySubTab = 0; RefreshTourneyAlphaVisuals(); });
            (_subTabSettingsBg, _) = CreateButton(subBar.transform, "基础开关 / 奖杯材质 / 自动抠图 / 换季日志", 16f, ColTabOff,
                new Vector2(554f, 3f), new Vector2(540f, 30f), () => { _tourneySubTab = 1; RefreshTourneyAlphaVisuals(); });

            // ---------- SUB-PAGE 0: INTERACTIVE TOURNAMENT PLANNER ----------
            _plannerSubPage = new GameObject("Sub_Planner");
            _plannerSubPage.transform.SetParent(page.transform, false);
            var prt = _plannerSubPage.AddComponent<RectTransform>();
            prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one;
            prt.offsetMin = Vector2.zero; prt.offsetMax = new Vector2(0f, -42f);

            // Control card (top 0, height 162)
            var pCard = CreatePanel(_plannerSubPage.transform, "PlannerControls", ColCard);
            SetTopStretch(pCard.GetComponent<RectTransform>(), 0f, 162f);

            // Row 1 (y = 122, h = 34): Cycle mode buttons
            _modeCurYearBtn = CreateButton(pCard.transform, "编辑本年赛历", 15f, ColAccent,
                new Vector2(12f, 122f), new Vector2(526f, 34f), () =>
                {
                    _plannerEditNextYear = false;
                    _draftPlan = DynamicTournamentModule.BuildPlanFromCurrentLiveYear();
                    if (_draftPlan.Slots.Count == 0)
                        _draftPlan = DynamicTournamentModule.BuildRandomDraft(DynamicTournamentModule.GetCurrentDateSafe().Year);
                    RefreshTourneyAlphaVisuals();
                });
            _modeNextYearBtn = CreateButton(pCard.transform, "预载明年名单", 15f, ColTabOff,
                new Vector2(548f, 122f), new Vector2(536f, 34f), () =>
                {
                    _plannerEditNextYear = true;
                    int nextY = DynamicTournamentModule.GetCurrentDateSafe().Year + 1;
                    _draftPlan = DynamicTournamentModule.HasSavedNextPlan
                        ? ClonePlan(DynamicTournamentModule.SavedNextPlan)
                        : DynamicTournamentModule.BuildRandomDraft(nextY);
                    _draftPlan.TargetYear = nextY;
                    RefreshTourneyAlphaVisuals();
                });

            // Row 2 (y = 82, h = 32): T2/T3/T4 ratio weights & Extra T3/T4 count +/- buttons
            _ratioInfoTxt = CreateLabel(pCard.transform, "", 14f, ColTextMain, TextAlignmentOptions.MidlineLeft);
            SetRect(_ratioInfoTxt.rectTransform, 14f, 82f, 440f, 32f);

            CreateButton(pCard.transform, "T2-", 14f, ColOff, new Vector2(458f, 83f), new Vector2(44f, 30f), () => AdjustConfig(() => SuiteConfig.T2RatioWeight.Value = Math.Clamp(SuiteConfig.T2RatioWeight.Value - 5, 5, 90)));
            CreateButton(pCard.transform, "T2+", 14f, ColOff, new Vector2(505f, 83f), new Vector2(44f, 30f), () => AdjustConfig(() => SuiteConfig.T2RatioWeight.Value = Math.Clamp(SuiteConfig.T2RatioWeight.Value + 5, 5, 90)));
            CreateButton(pCard.transform, "T3-", 14f, ColOff, new Vector2(556f, 83f), new Vector2(44f, 30f), () => AdjustConfig(() => SuiteConfig.T3RatioWeight.Value = Math.Clamp(SuiteConfig.T3RatioWeight.Value - 5, 5, 90)));
            CreateButton(pCard.transform, "T3+", 14f, ColOff, new Vector2(603f, 83f), new Vector2(44f, 30f), () => AdjustConfig(() => SuiteConfig.T3RatioWeight.Value = Math.Clamp(SuiteConfig.T3RatioWeight.Value + 5, 5, 90)));
            CreateButton(pCard.transform, "T4-", 14f, ColOff, new Vector2(654f, 83f), new Vector2(44f, 30f), () => AdjustConfig(() => SuiteConfig.T4RatioWeight.Value = Math.Clamp(SuiteConfig.T4RatioWeight.Value - 5, 5, 90)));
            CreateButton(pCard.transform, "T4+", 14f, ColOff, new Vector2(701f, 83f), new Vector2(44f, 30f), () => AdjustConfig(() => SuiteConfig.T4RatioWeight.Value = Math.Clamp(SuiteConfig.T4RatioWeight.Value + 5, 5, 90)));

            CreateButton(pCard.transform, "加T3-", 14f, ColPurple, new Vector2(754f, 83f), new Vector2(52f, 30f), () => AdjustConfig(() => SuiteConfig.ExtraT3Count.Value = Math.Clamp(SuiteConfig.ExtraT3Count.Value - 1, 0, 16)));
            CreateButton(pCard.transform, "加T3+", 14f, ColPurple, new Vector2(809f, 83f), new Vector2(52f, 30f), () => AdjustConfig(() => SuiteConfig.ExtraT3Count.Value = Math.Clamp(SuiteConfig.ExtraT3Count.Value + 1, 0, 16)));
            CreateButton(pCard.transform, "加T4-", 14f, ColPurple, new Vector2(868f, 83f), new Vector2(52f, 30f), () => AdjustConfig(() => SuiteConfig.ExtraT4Count.Value = Math.Clamp(SuiteConfig.ExtraT4Count.Value - 1, 0, 16)));
            CreateButton(pCard.transform, "加T4+", 14f, ColPurple, new Vector2(923f, 83f), new Vector2(52f, 30f), () => AdjustConfig(() => SuiteConfig.ExtraT4Count.Value = Math.Clamp(SuiteConfig.ExtraT4Count.Value + 1, 0, 16)));

            _relaxOverlapBtn = CreateButton(pCard.transform, "不避T1/2", 13f, ColOn, new Vector2(982f, 83f), new Vector2(102f, 30f), () =>
            {
                SuiteConfig.RelaxT3T4Overlap.Value = !SuiteConfig.RelaxT3T4Overlap.Value;
                RefreshTourneyAlphaVisuals();
                SetStatus(SuiteConfig.RelaxT3T4Overlap.Value
                    ? "已开启：T3/T4 排期无视 T1/T2 撞车，仅均匀错开同级 T3/T4。"
                    : "已关闭：T3/T4 排期沿用原版避让逻辑。");
            });

            // Row 3 (y = 40, h = 34): Draft & Apply/Save action bar
            CreateButton(pCard.transform, "按当前配比随机生成草稿", 15f, ColAccent,
                new Vector2(12f, 40f), new Vector2(236f, 34f), () =>
                {
                    int targetY = DynamicTournamentModule.GetCurrentDateSafe().Year + (_plannerEditNextYear ? 1 : 0);
                    _draftPlan = DynamicTournamentModule.BuildRandomDraft(targetY);
                    RefreshTourneyAlphaVisuals();
                    SetStatus($"已按 T2:T3:T4={SuiteConfig.T2RatioWeight.Value}:{SuiteConfig.T3RatioWeight.Value}:{SuiteConfig.T4RatioWeight.Value}、加场 T3+{SuiteConfig.ExtraT3Count.Value}/T4+{SuiteConfig.ExtraT4Count.Value} 生成 {targetY} 年草稿（共 {_draftPlan.Slots.Count} 场）。");
                });

            CreateButton(pCard.transform, "读取当前本年实况", 15f, ColOff,
                new Vector2(256f, 40f), new Vector2(174f, 34f), () =>
                {
                    _draftPlan = DynamicTournamentModule.BuildPlanFromCurrentLiveYear();
                    if (_plannerEditNextYear) _draftPlan.TargetYear = DynamicTournamentModule.GetCurrentDateSafe().Year + 1;
                    RefreshTourneyAlphaVisuals();
                    SetStatus($"已读取当前年度实况赛历（共 {_draftPlan.Slots.Count} 场）到编辑器。");
                });

            _applyOrSaveBtn = CreateButton(pCard.transform, "应用到本年赛历", 15f, ColOn,
                new Vector2(438f, 40f), new Vector2(420f, 34f), () =>
                {
                    if (_draftPlan == null || _draftPlan.Slots.Count == 0)
                    {
                        int targetY = DynamicTournamentModule.GetCurrentDateSafe().Year + (_plannerEditNextYear ? 1 : 0);
                        _draftPlan = DynamicTournamentModule.BuildRandomDraft(targetY);
                    }
                    string msg = _plannerEditNextYear
                        ? DynamicTournamentModule.SaveNextYearPlan(_draftPlan)
                        : DynamicTournamentModule.ApplyPlanToCurrentYear(_draftPlan);
                    SetStatus(msg);
                    RefreshTourneyAlphaVisuals();
                });

            var (clrBg, _) = CreateButton(pCard.transform, "清除明年预载", 15f, ColAmber,
                new Vector2(866f, 40f), new Vector2(218f, 34f), () =>
                {
                    SetStatus(DynamicTournamentModule.ClearNextYearPlan());
                    RefreshTourneyAlphaVisuals();
                });
            _clearPreloadBtnGo = clrBg.gameObject;

            // Row 4 (y = 6, h = 28): Lock / Preload status line
            _plannerLockTxt = CreateLabel(pCard.transform, "", 14f, ColTextSub, TextAlignmentOptions.MidlineLeft);
            SetRect(_plannerLockTxt.rectTransform, 14f, 6f, 1070f, 28f);

            // ScrollView for editable slots (top 170 to bottom)
            var (_, planContent) = CreateScrollView(_plannerSubPage.transform, "PlannerScroll", 170f, 0f);
            _plannerListContent = planContent;

            // ---------- SUB-PAGE 1: SETTINGS / TROPHY / ALPHA / LOG ----------
            _settingsSubPage = new GameObject("Sub_Settings");
            _settingsSubPage.transform.SetParent(page.transform, false);
            var srt = _settingsSubPage.AddComponent<RectTransform>();
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one;
            srt.offsetMin = Vector2.zero; srt.offsetMax = new Vector2(0f, -42f);

            var gridCard = CreatePanel(_settingsSubPage.transform, "ToggleGrid", ColCard);
            SetTopStretch(gridCard.GetComponent<RectTransform>(), 0f, 274f);

            const float cw = 528f;
            _dynTourneyToggle = CreateButton(gridCard.transform, "", 16f, ColOn, new Vector2(14f, 172f), new Vector2(cw, 40f), () =>
            {
                SuiteConfig.EnableDynamicTournaments.Value = !SuiteConfig.EnableDynamicTournaments.Value;
                RefreshTourneyAlphaVisuals();
            });
            _t1RotToggle = CreateButton(gridCard.transform, "", 16f, ColOn, new Vector2(558f, 172f), new Vector2(cw, 40f), () =>
            {
                SuiteConfig.EnableT1Rotation.Value = !SuiteConfig.EnableT1Rotation.Value;
                RefreshTourneyAlphaVisuals();
            });

            _trophyCustomToggle = CreateButton(gridCard.transform, "", 16f, ColOn, new Vector2(14f, 122f), new Vector2(cw, 40f), () =>
            {
                SuiteConfig.EnableTrophyCustomization.Value = !SuiteConfig.EnableTrophyCustomization.Value;
                RefreshTourneyAlphaVisuals();
            });
            _majorSplitToggle = CreateButton(gridCard.transform, "", 16f, ColOn, new Vector2(558f, 122f), new Vector2(cw, 40f), () =>
            {
                SuiteConfig.MajorSplitEuNonEu.Value = !SuiteConfig.MajorSplitEuNonEu.Value;
                RefreshTourneyAlphaVisuals();
            });

            _vegasToggle = CreateButton(gridCard.transform, "", 16f, ColOn, new Vector2(14f, 72f), new Vector2(cw, 40f), () =>
            {
                SuiteConfig.IncludeLasVegasEasterEgg.Value = !SuiteConfig.IncludeLasVegasEasterEgg.Value;
                RefreshTourneyAlphaVisuals();
            });
            _autoAlphaToggle = CreateButton(gridCard.transform, "", 16f, ColOn, new Vector2(558f, 72f), new Vector2(cw, 40f), () =>
            {
                SuiteConfig.EnableAutoAlpha.Value = !SuiteConfig.EnableAutoAlpha.Value;
                RefreshTourneyAlphaVisuals();
            });

            _padSquareToggle = CreateButton(gridCard.transform, "", 16f, ColOn, new Vector2(14f, 22f), new Vector2(cw, 40f), () =>
            {
                SuiteConfig.AutoAlphaPadToSquare.Value = !SuiteConfig.AutoAlphaPadToSquare.Value;
                RefreshTourneyAlphaVisuals();
            });
            _portraitAlphaToggle = CreateButton(gridCard.transform, "", 16f, ColOff, new Vector2(558f, 22f), new Vector2(cw, 40f), () =>
            {
                SuiteConfig.AutoAlphaIncludePortraits.Value = !SuiteConfig.AutoAlphaIncludePortraits.Value;
                RefreshTourneyAlphaVisuals();
            });

            _centerSnapToggle = CreateButton(gridCard.transform, "", 16f, ColOn, new Vector2(14f, 222f), new Vector2(1072f, 40f), () =>
            {
                SuiteConfig.AutoAlignKitCenterline.Value = !SuiteConfig.AutoAlignKitCenterline.Value;
                RefreshTourneyAlphaVisuals();
                SetStatus(SuiteConfig.AutoAlignKitCenterline.Value
                    ? "球衣编辑器中线自动吸附已开启：拖动图案/赞助商靠近中线时自动对齐 U=0.5。"
                    : "球衣编辑器中线自动吸附已关闭。");
            });

            var actStrip = CreatePanel(_settingsSubPage.transform, "TourneyActions", ColCard);
            SetTopStretch(actStrip.GetComponent<RectTransform>(), 284f, 50f);

            CreateButton(actStrip.transform, "热重载赛事池 / 奖杯样式 / GodPanel 汉化 JSON", 16f, ColAccent,
                new Vector2(14f, 6f), new Vector2(528f, 38f), () =>
                {
                    DynamicTournamentModule.ReloadConfigs();
                    TrophyCustomizationModule.Reload();
                    GodPanelBridgeModule.ReloadDictionary();
                    RefreshTourneyAlphaVisuals();
                    SetStatus("已热重载 major_cities / t1_pool / tournaments_pool / trophy_styles / godpanel_zh！");
                });

            CreateButton(actStrip.transform, "清空自动抠图缓存并重新统计", 16f, ColAmber,
                new Vector2(558f, 6f), new Vector2(528f, 38f), () =>
                {
                    AutoAlphaModule.ClearCache();
                    SetStatus($"已清空抠图缓存（本局累计处理 {AutoAlphaModule.ProcessedCount} 张纯色底图标，跳过 {AutoAlphaModule.SkippedTransparentCount} 张透明图）。");
                });

            _rollSummaryTitleTxt = CreateLabel(_settingsSubPage.transform, "最近一次换季随机赛历摘要：", 16f, ColTextMain, TextAlignmentOptions.MidlineLeft);
            SetTopStretch(_rollSummaryTitleTxt.rectTransform, 342f, 26f, 6f, 6f);

            var (_, summaryContent) = CreateScrollView(_settingsSubPage.transform, "RollSummaryScroll", 372f, 0f);
            var sumRow = new GameObject("SummaryText");
            sumRow.transform.SetParent(summaryContent, false);
            _rollSummaryBodyTxt = sumRow.AddComponent<TextMeshProUGUI>();
            if (_font != null) _rollSummaryBodyTxt.font = _font;
            _rollSummaryBodyTxt.fontSize = 15f;
            _rollSummaryBodyTxt.color = ColTextSub;
            _rollSummaryBodyTxt.alignment = TextAlignmentOptions.TopLeft;
            var sf = sumRow.AddComponent<ContentSizeFitter>();
            sf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            return page;
        }

        private void AdjustConfig(Action mutate)
        {
            mutate();
            int targetY = DynamicTournamentModule.GetCurrentDateSafe().Year + (_plannerEditNextYear ? 1 : 0);
            _draftPlan = DynamicTournamentModule.BuildRandomDraft(targetY);
            RefreshTourneyAlphaVisuals();
        }

        private static CycleYearPlan ClonePlan(CycleYearPlan src)
        {
            if (src == null) return null;
            return new CycleYearPlan
            {
                TargetYear = src.TargetYear,
                T2Weight = src.T2Weight,
                T3Weight = src.T3Weight,
                T4Weight = src.T4Weight,
                ExtraT3 = src.ExtraT3,
                ExtraT4 = src.ExtraT4,
                RelaxT3T4Overlap = src.RelaxT3T4Overlap,
                SavedAtUtc = src.SavedAtUtc,
                Slots = src.Slots.Select(s => new CycleSlotPlan
                {
                    SlotKind = s.SlotKind,
                    EntryId = s.EntryId,
                    DisplayName = s.DisplayName,
                    Location = s.Location,
                    IsLan = s.IsLan,
                    IsExtra = s.IsExtra
                }).ToList()
            };
        }

        private void RefreshTourneyAlphaVisuals()
        {
            if (_plannerSubPage != null) _plannerSubPage.SetActive(_tourneySubTab == 0);
            if (_settingsSubPage != null) _settingsSubPage.SetActive(_tourneySubTab == 1);
            if (_subTabPlannerBg != null) _subTabPlannerBg.color = (_tourneySubTab == 0) ? ColAccent : ColTabOff;
            if (_subTabSettingsBg != null) _subTabSettingsBg.color = (_tourneySubTab == 1) ? ColAccent : ColTabOff;

            // Update Settings sub-tab
            SetToggleVisual(_dynTourneyToggle, SuiteConfig.EnableDynamicTournaments.Value, "动态随机赛事引擎 (Major 20城 + T2-T4 随机池)");
            SetToggleVisual(_t1RotToggle, SuiteConfig.EnableT1Rotation.Value, "T1 分档轻量轮换 (3 旗舰 + 7 巡回，共10席)");
            SetToggleVisual(_trophyCustomToggle, SuiteConfig.EnableTrophyCustomization.Value, "荣誉室奖杯材质变体 & .obj 3D 奖杯插槽");
            SetToggleVisual(_majorSplitToggle, SuiteConfig.MajorSplitEuNonEu.Value, "Major 上下半年欧洲 / 非欧洲交替举办");
            SetToggleVisual(_vegasToggle, SuiteConfig.IncludeLasVegasEasterEgg.Value, "拉斯维加斯加入 Major 彩蛋城市池");
            SetToggleVisual(_autoAlphaToggle, SuiteConfig.EnableAutoAlpha.Value, "自动将纯色背景图标转为透明空通道 (洪泛去背)");
            SetToggleVisual(_padSquareToggle, SuiteConfig.AutoAlphaPadToSquare.Value, "非正方形队徽/赛事图标自动 1:1 居中补透明边");
            SetToggleVisual(_portraitAlphaToggle, SuiteConfig.AutoAlphaIncludePortraits.Value, "对选手/职员证件照也尝试纯色去背 (默认关)");
            SetToggleVisual(_centerSnapToggle, SuiteConfig.AutoAlignKitCenterline.Value, $"球衣编辑器中线自动吸附（靠近自动对齐；按住 {SuiteConfig.KitEditorCenterlineHoldKey.Value} 拖拽强制保持中线）");

            if (_rollSummaryTitleTxt != null)
                _rollSummaryTitleTxt.text = $"最近一次换季随机赛历摘要（年份：{DynamicTournamentModule.LastRolledYear} | 抠图已处理：{AutoAlphaModule.ProcessedCount} 张 | 定制奖杯：{TrophyCustomizationModule.CustomizedTrophiesCount} 座）：";

            if (_rollSummaryBodyTxt != null)
            {
                if (DynamicTournamentModule.LastSeasonRollSummary.Count == 0)
                    _rollSummaryBodyTxt.text = "（下次跨年换季生成新年度赛历时，将在此显示 Major 城市、T1 分档与 T2-T4 随机抽取结果；所有 104 张透明通道赛事图标已就位）";
                else
                    _rollSummaryBodyTxt.text = string.Join("\n", DynamicTournamentModule.LastSeasonRollSummary);
            }

            // Update Planner sub-tab
            if (_tourneySubTab == 0)
                RefreshPlannerVisuals();
        }

        private void RefreshPlannerVisuals()
        {
            bool canEditCur = DynamicTournamentModule.CanEditCurrentYear(out int curYear, out string lockReason);
            int nextYear = curYear + 1;

            if (_draftPlan == null || _draftPlan.Slots.Count == 0)
            {
                if (_plannerEditNextYear)
                {
                    _draftPlan = DynamicTournamentModule.HasSavedNextPlan
                        ? ClonePlan(DynamicTournamentModule.SavedNextPlan)
                        : DynamicTournamentModule.BuildRandomDraft(nextYear);
                    _draftPlan.TargetYear = nextYear;
                }
                else
                {
                    _draftPlan = DynamicTournamentModule.BuildPlanFromCurrentLiveYear();
                    if (_draftPlan.Slots.Count == 0)
                        _draftPlan = DynamicTournamentModule.BuildRandomDraft(curYear);
                }
            }

            if (_modeCurYearBtn.bg != null) _modeCurYearBtn.bg.color = !_plannerEditNextYear ? ColAccent : ColTabOff;
            if (_modeCurYearBtn.txt != null) _modeCurYearBtn.txt.text = $"编辑本年 ({curYear}) 赛历 [{(canEditCur ? "可轮换" : "已锁定")}]";

            if (_modeNextYearBtn.bg != null) _modeNextYearBtn.bg.color = _plannerEditNextYear ? ColAccent : ColTabOff;
            if (_modeNextYearBtn.txt != null) _modeNextYearBtn.txt.text = $"预载明年 ({nextYear}) 名单 [{(DynamicTournamentModule.HasSavedNextPlan ? "已保存预载" : "未预载")}]";

            DynamicTournamentModule.GetNormalizedRatios(out int p2, out int p3, out int p4);
            if (_ratioInfoTxt != null)
                _ratioInfoTxt.text = $"T2:{p2}% / T3:{p3}% / T4:{p4}%  |  加场: T3+{SuiteConfig.ExtraT3Count.Value} T4+{SuiteConfig.ExtraT4Count.Value}";

            if (_relaxOverlapBtn.bg != null) _relaxOverlapBtn.bg.color = SuiteConfig.RelaxT3T4Overlap.Value ? ColOn : ColOff;
            if (_relaxOverlapBtn.txt != null) _relaxOverlapBtn.txt.text = SuiteConfig.RelaxT3T4Overlap.Value ? "●不避T1/2" : "○原版避让";

            if (_plannerEditNextYear)
            {
                if (_applyOrSaveBtn.bg != null) _applyOrSaveBtn.bg.color = ColOn;
                if (_applyOrSaveBtn.txt != null) _applyOrSaveBtn.txt.text = $"保存为 {nextYear} 年预载名单（共 {_draftPlan.Slots.Count} 场，跨年自动生效）";
                if (_clearPreloadBtnGo != null) _clearPreloadBtnGo.SetActive(true);
                if (_plannerLockTxt != null)
                {
                    _plannerLockTxt.color = DynamicTournamentModule.HasSavedNextPlan ? new Color(0.45f, 0.92f, 0.62f, 1f) : ColTextSub;
                    _plannerLockTxt.text = DynamicTournamentModule.HasSavedNextPlan
                        ? $"已保存明年 ({DynamicTournamentModule.SavedNextPlan.TargetYear}) 预载名单（共 {DynamicTournamentModule.SavedNextPlan.Slots.Count} 场），跨年刷新时将自动按此名单加载！"
                        : $"当前处于【预载明年 ({nextYear})】模式：可随时增减 T3/T4 场次、调整比例或逐项替换，保存后跨年自动生效。";
                }
            }
            else
            {
                if (_applyOrSaveBtn.bg != null) _applyOrSaveBtn.bg.color = canEditCur ? ColOn : ColDanger;
                if (_applyOrSaveBtn.txt != null) _applyOrSaveBtn.txt.text = canEditCur
                    ? $"立即应用草稿到本年 ({curYear}) 赛历（共 {_draftPlan.Slots.Count} 场）"
                    : $"本年 ({curYear}) 已锁定 — 请切到右上角「预载明年」";
                if (_clearPreloadBtnGo != null) _clearPreloadBtnGo.SetActive(false);
                if (_plannerLockTxt != null)
                {
                    _plannerLockTxt.color = canEditCur ? new Color(0.45f, 0.92f, 0.62f, 1f) : new Color(1.0f, 0.58f, 0.52f, 1f);
                    _plannerLockTxt.text = lockReason;
                }
            }

            if (_plannerListContent == null) return;
            for (int i = _plannerListContent.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_plannerListContent.GetChild(i).gameObject);

            if (_draftPlan == null || _draftPlan.Slots.Count == 0)
            {
                AddSimpleRow(_plannerListContent, "暂无赛事草稿，请点击上方「按当前配比随机生成草稿」。");
                return;
            }

            for (int i = 0; i < _draftPlan.Slots.Count; i++)
            {
                int idx = i;
                var s = _draftPlan.Slots[i];
                var row = CreatePanel(_plannerListContent, "SlotRow", s.IsExtra ? new Color(0.14f, 0.13f, 0.25f, 0.92f) : ColRow);
                var le = row.AddComponent<LayoutElement>();
                le.preferredHeight = 36f;
                le.minHeight = 36f;

                string tierCol = s.SlotKind switch
                {
                    "Major" => "#F59E0B",
                    "T1" => "#C084FC",
                    "T2" => "#38BDF8",
                    "T3" => "#34D399",
                    _ => "#94A3B8"
                };
                string extraTag = s.IsExtra ? " <color=#F472B6>[加场]</color>" : "";
                string loc = string.IsNullOrEmpty(s.Location) ? (s.IsLan ? "线下" : "线上") : s.Location;
                var lbl = CreateLabel(row.transform,
                    $"<color={tierCol}><b>[{s.SlotKind}]</b></color>{extraTag}  {s.DisplayName}   <color=#94A3B8>({loc})</color>",
                    15f, ColTextMain, TextAlignmentOptions.MidlineLeft);
                SetRect(lbl.rectTransform, 12f, 2f, 790f, 32f);

                CreateButton(row.transform, "换一个", 14f, ColAccent,
                    new Vector2(820f, 4f), new Vector2(106f, 28f), () =>
                    {
                        DynamicTournamentModule.CycleSlotAlternative(_draftPlan, idx);
                        RefreshPlannerVisuals();
                    });

                if (s.SlotKind == "T2" || s.SlotKind == "T3" || s.SlotKind == "T4")
                {
                    CreateButton(row.transform, "切级别", 14f, ColOff,
                        new Vector2(934f, 4f), new Vector2(114f, 28f), () =>
                        {
                            DynamicTournamentModule.CycleSlotTier(_draftPlan, idx);
                            RefreshPlannerVisuals();
                        });
                }
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(_plannerListContent.GetComponent<RectTransform>());
        }

        // =====================================================================
        // UGUI HELPER PRIMITIVES
        // =====================================================================
        private static void SetToggleVisual((Image bg, TextMeshProUGUI txt) pair, bool on, string label)
        {
            if (pair.bg != null) pair.bg.color = on ? ColOn : ColOff;
            if (pair.txt != null) pair.txt.text = (on ? "● [已开启] " : "○ [已关闭] ") + label;
        }

        private void AddSimpleRow(Transform content, string msg)
        {
            var row = CreatePanel(content, "InfoRow", ColRow);
            var le = row.AddComponent<LayoutElement>();
            le.preferredHeight = 46f;
            var txt = CreateLabel(row.transform, msg, 17f, ColTextSub, TextAlignmentOptions.MidlineLeft);
            StretchFull(txt.rectTransform, 14f, 4f);
        }

        private void AddPreviewRow(Transform content, string msg)
        {
            var row = CreatePanel(content, "PreviewRow", new Color(0.11f, 0.14f, 0.24f, 0.92f));
            var le = row.AddComponent<LayoutElement>();
            int estimatedLines = Math.Max(1, (msg?.Length ?? 0) / 56 + 1);
            float h = Math.Clamp(22f + estimatedLines * 22f, 48f, 120f);
            le.preferredHeight = h;
            le.minHeight = h;
            var txt = CreateLabel(row.transform, msg, 15f, ColTextMain, TextAlignmentOptions.MidlineLeft);
            txt.enableWordWrapping = true;
            StretchFull(txt.rectTransform, 14f, 6f);
        }

        private GameObject CreatePanel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = true;
            return go;
        }

        private TextMeshProUGUI CreateLabel(Transform parent, string text, float fontSize, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var txt = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) txt.font = _font;
            txt.text = text;
            txt.fontSize = fontSize;
            txt.color = color;
            txt.alignment = align;
            txt.raycastTarget = false;
            return txt;
        }

        private (Image bg, TextMeshProUGUI txt) CreateButton(Transform parent, string label, float fontSize, Color bgColor, Vector2 bottomLeftPos, Vector2 size, Action onClick)
        {
            var go = new GameObject("Btn");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = bottomLeftPos;
            rt.sizeDelta = size;

            var img = go.AddComponent<Image>();
            img.color = bgColor;
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener((UnityAction)(() => { try { onClick(); } catch { } }));

            var txt = CreateLabel(go.transform, label, fontSize, Color.white, TextAlignmentOptions.Center);
            StretchFull(txt.rectTransform, 8f, 2f);
            return (img, txt);
        }

        private TMP_InputField CreateInputField(Transform parent, string placeholderText, Vector2 bottomLeftPos, Vector2 size)
        {
            var go = new GameObject("SearchInput");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = bottomLeftPos;
            rt.sizeDelta = size;

            var bg = go.AddComponent<Image>();
            bg.color = new Color(0.05f, 0.08f, 0.14f, 1f);

            var areaGo = new GameObject("TextArea");
            areaGo.transform.SetParent(go.transform, false);
            var areaRt = areaGo.AddComponent<RectTransform>();
            StretchFull(areaRt, 8f, 3f);
            areaGo.AddComponent<RectMask2D>();

            var ph = CreateLabel(areaGo.transform, placeholderText, 16f, new Color(0.55f, 0.62f, 0.72f, 0.85f), TextAlignmentOptions.MidlineLeft);
            StretchFull(ph.rectTransform, 0f, 0f);

            var txt = CreateLabel(areaGo.transform, "", 16f, Color.white, TextAlignmentOptions.MidlineLeft);
            StretchFull(txt.rectTransform, 0f, 0f);
            txt.enableWordWrapping = false;
            txt.overflowMode = TextOverflowModes.Overflow;
            txt.richText = false;

            var input = go.AddComponent<TMP_InputField>();
            input.targetGraphic = bg;
            input.textViewport = areaRt;
            input.textComponent = txt;
            input.placeholder = ph;
            if (_font != null) input.fontAsset = _font;
            input.pointSize = 16f;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.richText = false;
            input.customCaretColor = true;
            input.caretColor = Color.white;
            input.caretWidth = 2;
            input.selectionColor = new Color(0.18f, 0.55f, 0.88f, 0.55f);
            go.SetActive(true);
            return input;
        }

        private (ScrollRect scroll, Transform content) CreateScrollView(Transform parent, string name, float topInset, float bottomInset)
        {
            var go = CreatePanel(parent, name, new Color(0.045f, 0.068f, 0.120f, 0.88f));
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(0f, bottomInset);
            rt.offsetMax = new Vector2(0f, -topInset);

            var vpGo = new GameObject("Viewport");
            vpGo.transform.SetParent(go.transform, false);
            var vpRt = vpGo.AddComponent<RectTransform>();
            StretchFull(vpRt, 6f, 6f);
            vpGo.AddComponent<RectMask2D>();

            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(vpGo.transform, false);
            var crt = contentGo.AddComponent<RectTransform>();
            crt.anchorMin = new Vector2(0f, 1f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(0.5f, 1f);
            crt.anchoredPosition = Vector2.zero;
            crt.sizeDelta = Vector2.zero;

            var vlg = contentGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = contentGo.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sr = go.AddComponent<ScrollRect>();
            sr.viewport = vpRt;
            sr.content = crt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.scrollSensitivity = 40f;
            sr.movementType = ScrollRect.MovementType.Clamped;
            return (sr, contentGo.transform);
        }

        private static void StretchFull(RectTransform rt, float padX, float padY)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        private static void SetTopStretch(RectTransform rt, float topOffset, float height, float padLeft = 0f, float padRight = 0f)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(padLeft, -topOffset - height);
            rt.offsetMax = new Vector2(-padRight, -topOffset);
        }

        private static void SetRect(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}
