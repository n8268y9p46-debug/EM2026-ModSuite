using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EM.HullRealizationSupplement
{
    public sealed class VrsSupplementUiBehaviour : MonoBehaviour
    {
        public VrsSupplementUiBehaviour(IntPtr ptr) : base(ptr) { }

        private VrsSupplementDashboard _dashboard;

        private static bool IsAnyInputFieldFocused()
        {
            try
            {
                var es = EventSystem.current;
                if (es == null) return false;
                var sel = es.currentSelectedGameObject;
                if (sel == null) return false;
                var tmp = sel.GetComponent<TMP_InputField>();
                if (tmp != null && tmp.isFocused) return true;
                var legacy = sel.GetComponent<InputField>();
                if (legacy != null && legacy.isFocused) return true;
            }
            catch { }
            return false;
        }

        private static bool IsInMatchSimulation()
        {
            try
            {
                if (UnityEngine.Object.FindObjectOfType<SimulationMod>() != null)
                    return true;
                string sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ?? "";
                if (sc.IndexOf("Simulation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sc.IndexOf("Match", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            catch { }
            return false;
        }

        private void Update()
        {
            try
            {
                if (Input.GetKeyDown(SupplementConfig.DashboardHotkey.Value) &&
                    !IsAnyInputFieldFocused() &&
                    !IsInMatchSimulation())
                {
                    _dashboard ??= new VrsSupplementDashboard();
                    _dashboard.Toggle();
                }
            }
            catch { }
        }
    }

    /// <summary>
    /// Native UGUI dashboard (F10) displaying EU/AM/AS VRS regional standings,
    /// Major 32-slot regional quotas, user club roster/substitute audit, and module toggles.
    /// </summary>
    internal sealed class VrsSupplementDashboard
    {
        private static readonly Color ColBg = new(0.055f, 0.080f, 0.135f, 0.97f);
        private static readonly Color ColCard = new(0.085f, 0.125f, 0.205f, 0.96f);
        private static readonly Color ColHeader = new(0.040f, 0.060f, 0.105f, 0.98f);
        private static readonly Color ColAccent = new(0.14f, 0.48f, 0.80f, 1f);
        private static readonly Color ColOn = new(0.13f, 0.56f, 0.34f, 1f);
        private static readonly Color ColOff = new(0.24f, 0.28f, 0.36f, 1f);
        private static readonly Color ColTextMain = new(0.94f, 0.96f, 1f, 1f);
        private static readonly Color ColTextSub = new(0.72f, 0.80f, 0.90f, 1f);

        private GameObject _canvasGo;
        private GameObject _rootGo;
        private TMP_FontAsset _font;

        private int _activeTab; // 0=EU, 1=AM, 2=AS, 3=Major & Club & Settings
        private readonly Image[] _tabBgs = new Image[4];
        private GameObject _standingsPage;
        private GameObject _overviewPage;

        private TextMeshProUGUI _standingsHeaderTxt;
        private TextMeshProUGUI _standingsBodyTxt;
        private ScrollRect _standingsScroll;

        private TextMeshProUGUI _quotaInfoTxt;
        private TextMeshProUGUI _clubCheckTxt;
        private readonly List<(Image bg, TextMeshProUGUI lbl, Func<bool> get, Action toggle, string text)> _toggles = new();

        public void Toggle()
        {
            if (_canvasGo == null)
                BuildUi();
            if (_rootGo == null) return;

            bool next = !_rootGo.activeSelf;
            _rootGo.SetActive(next);
            if (next)
                RefreshCurrentTab();
        }

        private TMP_FontAsset ResolveGameChineseFont()
        {
            if (_font != null) return _font;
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
                                return _font = t.font;
                    }
                    for (int i = 0; i < tmps.Length; i++)
                        if (tmps[i] != null && tmps[i].font != null)
                            return _font = tmps[i].font;
                }
            }
            catch { }
            return _font = TMP_Settings.defaultFontAsset;
        }

        private void BuildUi()
        {
            ResolveGameChineseFont();

            _canvasGo = new GameObject("HullRealizationSupplement_Canvas");
            UnityEngine.Object.DontDestroyOnLoad(_canvasGo);
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 29400;
            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _canvasGo.AddComponent<GraphicRaycaster>();

            _rootGo = CreatePanel(_canvasGo.transform, "RootWindow", ColBg);
            var rrt = _rootGo.GetComponent<RectTransform>();
            rrt.anchorMin = new Vector2(0.5f, 0.5f);
            rrt.anchorMax = new Vector2(0.5f, 0.5f);
            rrt.pivot = new Vector2(0.5f, 0.5f);
            rrt.sizeDelta = new Vector2(1240f, 760f);

            // Header bar
            var header = CreatePanel(_rootGo.transform, "Header", ColHeader);
            SetTopStretch(header.GetComponent<RectTransform>(), 0f, 54f);
            var title = CreateLabel(header.transform, "Hull realization supplement — CS2 真实 VRS 三大赛区榜 & Major / TOR 规则中心", 20f, ColTextMain, TextAlignmentOptions.MidlineLeft);
            SetRect(title.rectTransform, 18f, 6f, 920f, 42f);

            CreateButton(header.transform, "刷新", 15f, ColAccent, new Vector2(1056f, 10f), new Vector2(80f, 34f), () =>
            {
                MajorAndTorInvitationEngine.InvalidateRegionalSnapshotCache();
                RefreshCurrentTab();
            });
            CreateButton(header.transform, "关闭 (F10)", 15f, ColOff, new Vector2(1144f, 10f), new Vector2(84f, 34f), () => _rootGo.SetActive(false));

            // Tab bar
            var tabBar = CreatePanel(_rootGo.transform, "TabBar", new Color(0.065f, 0.095f, 0.165f, 0.98f));
            SetTopStretch(tabBar.GetComponent<RectTransform>(), 54f, 44f);

            string[] tabTitles = { "欧洲 VRS (EU / CIS / MENA)", "美洲 VRS (AM)", "亚洲 VRS (AS / 大洋洲)", "Major 配额 · 本队体检 · 规则开关" };
            float tx = 14f;
            float tw = 296f;
            for (int i = 0; i < 4; i++)
            {
                int tabIdx = i;
                var (bg, _) = CreateButton(tabBar.transform, tabTitles[i], 15f, i == 0 ? ColAccent : ColOff,
                    new Vector2(tx, 6f), new Vector2(tw, 32f), () => SelectTab(tabIdx));
                _tabBgs[i] = bg;
                tx += tw + 8f;
            }

            // Content host
            var contentHost = new GameObject("Content");
            contentHost.transform.SetParent(_rootGo.transform, false);
            var crt = contentHost.AddComponent<RectTransform>();
            crt.anchorMin = Vector2.zero;
            crt.anchorMax = Vector2.one;
            crt.offsetMin = new Vector2(14f, 14f);
            crt.offsetMax = new Vector2(-14f, -106f);

            BuildStandingsPage(contentHost.transform);
            BuildOverviewPage(contentHost.transform);

            _rootGo.SetActive(false);
        }

        private void BuildStandingsPage(Transform parent)
        {
            _standingsPage = CreatePanel(parent, "StandingsPage", ColCard);
            StretchFull(_standingsPage.GetComponent<RectTransform>());

            _standingsHeaderTxt = CreateLabel(_standingsPage.transform, "", 15f, ColTextSub, TextAlignmentOptions.MidlineLeft);
            SetTopStretch(_standingsHeaderTxt.rectTransform, 8f, 44f, 16f, 16f);

            var scrollGo = new GameObject("Scroll");
            scrollGo.transform.SetParent(_standingsPage.transform, false);
            var srt = scrollGo.AddComponent<RectTransform>();
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(14f, 12f);
            srt.offsetMax = new Vector2(-14f, -58f);

            var vpImg = scrollGo.AddComponent<Image>();
            vpImg.color = new Color(0.045f, 0.065f, 0.115f, 0.92f);
            scrollGo.AddComponent<RectMask2D>();

            var contentGo = new GameObject("ListContent");
            contentGo.transform.SetParent(scrollGo.transform, false);
            var cr = contentGo.AddComponent<RectTransform>();
            cr.anchorMin = new Vector2(0f, 1f);
            cr.anchorMax = new Vector2(1f, 1f);
            cr.pivot = new Vector2(0.5f, 1f);
            cr.offsetMin = new Vector2(12f, 0f);
            cr.offsetMax = new Vector2(-12f, 0f);

            var csf = contentGo.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _standingsBodyTxt = contentGo.AddComponent<TextMeshProUGUI>();
            if (_font != null) _standingsBodyTxt.font = _font;
            _standingsBodyTxt.fontSize = 15.5f;
            _standingsBodyTxt.color = ColTextMain;
            _standingsBodyTxt.alignment = TextAlignmentOptions.TopLeft;
            _standingsBodyTxt.richText = true;
            _standingsBodyTxt.enableWordWrapping = true;

            _standingsScroll = scrollGo.AddComponent<ScrollRect>();
            _standingsScroll.content = cr;
            _standingsScroll.viewport = srt;
            _standingsScroll.horizontal = false;
            _standingsScroll.vertical = true;
            _standingsScroll.scrollSensitivity = 36f;
        }

        private void BuildOverviewPage(Transform parent)
        {
            _overviewPage = new GameObject("OverviewPage");
            _overviewPage.transform.SetParent(parent, false);
            StretchFull(_overviewPage.AddComponent<RectTransform>());

            // Top-left card: Major 32-Slot Dynamic Quotas
            var quotaCard = CreatePanel(_overviewPage.transform, "QuotaCard", ColCard);
            quotaCard.AddComponent<RectMask2D>();
            var qrt = quotaCard.GetComponent<RectTransform>();
            qrt.anchorMin = new Vector2(0f, 0.50f);
            qrt.anchorMax = new Vector2(0.52f, 1f);
            qrt.offsetMin = new Vector2(0f, 6f);
            qrt.offsetMax = new Vector2(-6f, 0f);

            _quotaInfoTxt = CreateLabel(quotaCard.transform, "", 15.5f, ColTextMain, TextAlignmentOptions.TopLeft);
            _quotaInfoTxt.raycastTarget = false;
            StretchFull(_quotaInfoTxt.rectTransform, 14f, 12f);

            // Top-right card: User Club Regional Audit & Substitute Check
            var clubCard = CreatePanel(_overviewPage.transform, "ClubCard", ColCard);
            clubCard.AddComponent<RectMask2D>();
            var crt = clubCard.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.52f, 0.50f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.offsetMin = new Vector2(6f, 6f);
            crt.offsetMax = new Vector2(0f, 0f);

            _clubCheckTxt = CreateLabel(clubCard.transform, "", 15.5f, ColTextMain, TextAlignmentOptions.TopLeft);
            _clubCheckTxt.raycastTarget = false;
            StretchFull(_clubCheckTxt.rectTransform, 14f, 12f);

            // Bottom card: Feature Toggles
            var toggleCard = CreatePanel(_overviewPage.transform, "ToggleCard", ColCard);
            var trt = toggleCard.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 0f);
            trt.anchorMax = new Vector2(1f, 0.50f);
            trt.offsetMin = new Vector2(0f, 0f);
            trt.offsetMax = new Vector2(0f, -6f);

            void AddToggleRow(float yFromTop, Func<bool> get, Action toggle, string label)
            {
                var (bg, lbl) = CreateButton(toggleCard.transform, "", 15f, ColOn,
                    new Vector2(14f, 0f), new Vector2(1184f, 36f), () =>
                    {
                        toggle();
                        MajorAndTorInvitationEngine.InvalidateRegionalSnapshotCache();
                        RefreshOverviewPage();
                    });
                var brt = bg.GetComponent<RectTransform>();
                brt.anchorMin = new Vector2(0f, 1f);
                brt.anchorMax = new Vector2(1f, 1f);
                brt.pivot = new Vector2(0.5f, 1f);
                brt.offsetMin = new Vector2(14f, -(yFromTop + 36f));
                brt.offsetMax = new Vector2(-14f, -yFromTop);
                _toggles.Add((bg, lbl, get, toggle, label));
            }

            AddToggleRow(12f, () => SupplementConfig.EnableRegionalMajorQuotas.Value,
                () => SupplementConfig.EnableRegionalMajorQuotas.Value = !SupplementConfig.EnableRegionalMajorQuotas.Value,
                "Major 三大赛区直邀与次届动态浮动名额（Stage 1 固定 6欧/6美/4亚 + 上届前8→Stage 3 / 9-16→Stage 2 + 全球VRS排种）");
            AddToggleRow(54f, () => SupplementConfig.EnableCrossRegionCooldown.Value,
                () => SupplementConfig.EnableCrossRegionCooldown.Value = !SupplementConfig.EnableCrossRegionCooldown.Value,
                "跨赛区 3 个自然月冷却期（2026/10 新规：3 人核心近 3 个月曾在其他赛区上榜则暂不可占新赛区 Major 名额）");
            AddToggleRow(96f, () => SupplementConfig.EnableTorThirdPartyRules.Value,
                () => SupplementConfig.EnableTorThirdPartyRules.Value = !SupplementConfig.EnableTorThirdPartyRules.Value,
                "Valve TOR 第三方赛事规范（严格顺位不跳队 + 区域/子区域 VRS 筛选 + 拒邀后不得顺延反悔）");
            AddToggleRow(138f, () => SupplementConfig.EnforceTop12BanInTier2Plus.Value,
                () => SupplementConfig.EnforceTop12BanInTier2Plus.Value = !SupplementConfig.EnforceTop12BanInTier2Plus.Value,
                "TOR 级别红线：严禁 Tier 2 及以下第三方赛事邀请全球 VRS 前 12 名战队");
            AddToggleRow(180f, () => SupplementConfig.EnableSeriesMapScoreWeighting.Value,
                () => SupplementConfig.EnableSeriesMapScoreWeighting.Value = !SupplementConfig.EnableSeriesMapScoreWeighting.Value,
                "BO1 / BO3 (2:0 vs 2:1) / BO5 (3:0 vs 3:1 vs 3:2) 小图比分权重调制（保留真实连续浮点 VRS 运算）");
            AddToggleRow(222f, () => SupplementConfig.FixRedZeroVrsDisplay.Value,
                () => SupplementConfig.FixRedZeroVrsDisplay.Value = !SupplementConfig.FixRedZeroVrsDisplay.Value,
                "修复强弱悬殊局真实取整 0 分误显示为红色 0：胜方中性绿 +0、败方中性灰 -0（不伪造假 +1 分）");
            AddToggleRow(264f, () => SupplementConfig.DefaultMonthlySponsorIncome.Value,
                () => SupplementConfig.DefaultMonthlySponsorIncome.Value = !SupplementConfig.DefaultMonthlySponsorIncome.Value,
                "赞助商签约后默认按月发放基础赞助费（无需先完成全部任务；任务仍保留为额外里程碑奖励）");

            _overviewPage.SetActive(false);
        }

        private void SelectTab(int tab)
        {
            _activeTab = tab;
            for (int i = 0; i < _tabBgs.Length; i++)
                if (_tabBgs[i] != null)
                    _tabBgs[i].color = i == tab ? ColAccent : ColOff;

            _standingsPage.SetActive(tab < 3);
            _overviewPage.SetActive(tab == 3);
            RefreshCurrentTab();
        }

        private void RefreshCurrentTab()
        {
            if (_activeTab < 3)
                RefreshStandingsPage((VrsRegion)_activeTab);
            else
                RefreshOverviewPage();
        }

        private void RefreshStandingsPage(VrsRegion region)
        {
            var snap = MajorAndTorInvitationEngine.GetCachedRegionalSnapshot();
            var quota = CareerVrsStateStore.GetActiveMajorQuota();
            var list = snap.ByRegion[region];

            int s3 = quota.GetStage3(region);
            int s2 = quota.GetStage2(region);
            int s1 = quota.GetStage1(region);
            int total = s3 + s2 + s1;

            _standingsHeaderTxt.text =
                $"<b>{VrsRegionClassifier.GetRegionNameZh(region)}</b>  |  共 {list.Count} 支现役战队  |  " +
                $"当前 Major 席位：<b>共 {total} 席</b>（<color=#FFD166>Stage 3: {s3}</color> · <color=#64D2FF>Stage 2: {s2}</color> · <color=#7BE495>Stage 1 保底: {s1}</color>）  |  来源：{quota.SourceMajorName}";

            var sb = new StringBuilder(4096);
            int showCount = Math.Min(list.Count, 80);
            string myTeamId = GlobalValues.TeamId ?? "";

            for (int i = 0; i < showCount; i++)
            {
                var r = list[i];
                bool isMine = string.Equals(r.TeamId, myTeamId, StringComparison.Ordinal);

                string stageBadge = r.InRegionCooldown
                    ? $"<color=#FF7B7B>[跨区冷却至 {r.CooldownExpiresOn:yyyy-MM-dd}]</color>"
                    : r.ProjectedMajorStage switch
                    {
                        StageType.Stage3 => "<color=#FFD166>[Major Stage 3]</color>",
                        StageType.Stage2 => "<color=#64D2FF>[Major Stage 2]</color>",
                        StageType.Stage1 => "<color=#7BE495>[Major Stage 1]</color>",
                        _ => "<color=#7A8799>[-]</color>"
                    };

                string nameStr = r.Team?.Name ?? r.TeamId;
                if (isMine) nameStr = $"<color=#FFE066><b>★ {nameStr}</b></color>";

                sb.Append($"<b>#{r.RegionalRank,2}</b>  (全球 #{r.GlobalRank,3})   <b>{r.ErsPoints,4} VRS</b>   {nameStr}   {stageBadge}   <color=#9DB2CC>{r.Classification.FormatBreakdownZh()}</color>\n");
            }

            if (list.Count == 0)
                sb.Append("暂无有效 VRS 排名数据，请载入生涯存档后点击右上角「刷新」。");

            _standingsBodyTxt.text = sb.ToString();
            if (_standingsScroll != null)
                _standingsScroll.verticalNormalizedPosition = 1f;
        }

        private void RefreshOverviewPage()
        {
            var quota = CareerVrsStateStore.GetActiveMajorQuota();
            var state = CareerVrsStateStore.State;

            var qsb = new StringBuilder();
            qsb.AppendLine("<b><color=#7CC4FF>当前生效的 Major 32 席大洲配额（取消 MRQ · 全员 VRS 直邀）</color></b>");
            qsb.AppendLine($"配额依据：{quota.SourceMajorName}");
            qsb.AppendLine();
            qsb.AppendLine($"  • <b>欧洲区 (EU 含 CIS/MENA)</b>：<b>{quota.GetTotal(VrsRegion.Europe),2} 席</b>  (Stage 1 保底 6 + Stage 2 浮动 {quota.Stage2Europe} + Stage 3 浮动 {quota.Stage3Europe})");
            qsb.AppendLine($"  • <b>美洲区 (AM 北美+南美)</b>：<b>{quota.GetTotal(VrsRegion.Americas),2} 席</b>  (Stage 1 保底 6 + Stage 2 浮动 {quota.Stage2Americas} + Stage 3 浮动 {quota.Stage3Americas})");
            qsb.AppendLine($"  • <b>亚洲区 (AS 亚太+大洋洲)</b>：<b>{quota.GetTotal(VrsRegion.Asia),2} 席</b>  (Stage 1 保底 4 + Stage 2 浮动 {quota.Stage2Asia} + Stage 3 浮动 {quota.Stage3Asia})");
            qsb.AppendLine();
            qsb.AppendLine("<b><color=#A9C0DA>本生涯已结算 Major 历史：</color></b>");
            if (state.CompletedMajors == null || state.CompletedMajors.Count == 0)
            {
                qsb.AppendLine("  暂无已完赛 Major（下一届 Major 结束后将自动按前 8 / 9-16 名赛区归属刷新下届配额）。");
            }
            else
            {
                int start = Math.Max(0, state.CompletedMajors.Count - 4);
                for (int i = state.CompletedMajors.Count - 1; i >= start; i--)
                {
                    var m = state.CompletedMajors[i];
                    var mq = m.EarnedNextQuota;
                    qsb.AppendLine($"  • {m.TournamentName} ({new DateTime(m.EndDateTicks):yyyy-MM}) → EU {mq.GetTotal(VrsRegion.Europe)} / AM {mq.GetTotal(VrsRegion.Americas)} / AS {mq.GetTotal(VrsRegion.Asia)}");
                }
            }
            _quotaInfoTxt.text = qsb.ToString();

            // User club audit
            var csb = new StringBuilder();
            csb.AppendLine("<b><color=#FFD166>本队 VRS 赛区归属 & Major 替补合规体检</color></b>");
            var myTeam = GlobalValues.DataTeam;
            if (myTeam == null)
            {
                csb.AppendLine("\n请先载入生涯存档以查看本队首发国籍映射与替补合规检查。");
            }
            else
            {
                var snap = MajorAndTorInvitationEngine.GetCachedRegionalSnapshot();
                snap.ByTeamId.TryGetValue(myTeam.Id, out var row);
                var countries = VrsRegionClassifier.ExtractStarterCountries(myTeam, out var starterIds);
                var cls = VrsRegionClassifier.ClassifyCountries(countries, myTeam.Country);

                csb.AppendLine($"俱乐部：<b>{myTeam.Name}</b>  |  当前 VRS 赛区：<b><color=#7BE495>{VrsRegionClassifier.GetRegionNameZh(cls.Region)}</color></b>");
                if (row != null)
                {
                    string stTxt = row.ProjectedMajorStage.HasValue ? row.ProjectedMajorStage.Value.ToString() : "暂未入围";
                    csb.AppendLine($"全球 VRS：<b>#{row.GlobalRank}</b>  |  区域 VRS：<b>#{row.RegionalRank}</b>  |  预计 Major 席位：<b>{stTxt}</b>");
                    if (row.InRegionCooldown)
                        csb.AppendLine($"<color=#FF7B7B>⚠ 跨赛区冷却中：近 3 个月曾在 {VrsRegionClassifier.GetRegionNameZh(row.CooldownFromRegion.Value)} 上榜，解禁日 {row.CooldownExpiresOn:yyyy-MM-dd}</color>");
                    else
                        csb.AppendLine("<color=#7BE495>✓ 跨赛区冷却检查通过（3 个月内无跨区记录）</color>");
                }
                csb.AppendLine($"首发 5 人构成：{cls.FormatBreakdownZh()}");

                // Check bench players against Valve Major Substitute Constraint
                csb.AppendLine();
                csb.AppendLine("<b>替补席合规校验（替换任一首发不改变赛区）：</b>");
                int benchChecked = 0;
                if (myTeam.FullSquad != null)
                {
                    var starterSet = new HashSet<string>(starterIds, StringComparer.Ordinal);
                    for (int i = 0; i < myTeam.FullSquad.Count; i++)
                    {
                        string pid = myTeam.FullSquad.get_Item(i);
                        if (string.IsNullOrEmpty(pid) || starterSet.Contains(pid)) continue;
                        var p = DataPlayers.Get(pid);
                        if (p == null) continue;
                        benchChecked++;
                        bool ok = VrsRegionClassifier.IsSubstituteRegionSafe(countries, p.Country, out var conflict);
                        csb.AppendLine(ok
                            ? $"  <color=#7BE495>✓</color> {p.Nick} ({p.Country}) — 合规替补"
                            : $"  <color=#FF7B7B>✗</color> {p.Nick} ({p.Country}) — 违规（顶替某首发将触发改判 {VrsRegionClassifier.GetRegionCode(conflict.Value)}）");
                    }
                }
                if (benchChecked == 0)
                    csb.AppendLine("  当前替补席暂无选手。");
            }
            _clubCheckTxt.text = csb.ToString();

            for (int i = 0; i < _toggles.Count; i++)
            {
                var (bg, lbl, get, _, text) = _toggles[i];
                bool on = get();
                bg.color = on ? ColOn : ColOff;
                lbl.text = (on ? "[已开启]  " : "[已关闭]  ") + text;
            }
        }

        // =====================================================================
        // UGUI BUILDERS
        // =====================================================================
        private static GameObject CreatePanel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var img = go.AddComponent<Image>();
            img.color = color;
            return go;
        }

        private TextMeshProUGUI CreateLabel(Transform parent, string text, float size, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) tmp.font = _font;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.richText = true;
            tmp.enableWordWrapping = true;
            tmp.text = text;
            return tmp;
        }

        private (Image bg, TextMeshProUGUI label) CreateButton(Transform parent, string text, float fontSize, Color bgColor, Vector2 pos, Vector2 size, Action onClick)
        {
            var go = new GameObject("Btn");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(pos.x, -pos.y);
            rt.sizeDelta = size;

            var img = go.AddComponent<Image>();
            img.color = bgColor;
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener((UnityAction)(() => { try { onClick(); } catch { } }));

            var lbl = CreateLabel(go.transform, text, fontSize, Color.white, TextAlignmentOptions.MidlineLeft);
            StretchFull(lbl.rectTransform, 12f, 2f);
            return (img, lbl);
        }

        private static void StretchFull(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        private static void SetTopStretch(RectTransform rt, float top, float height, float padL = 0f, float padR = 0f)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(padL, -(top + height));
            rt.offsetMax = new Vector2(-padR, -top);
        }

        private static void SetRect(RectTransform rt, float x, float yFromTop, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -yFromTop);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}
