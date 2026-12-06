using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EM.SellOnClauses
{
    public static class SellOnOverviewPanel
    {
        private static GameObject _canvasGo;
        private static GameObject _panelGo;
        private static TMP_Text _summaryText;
        private static TMP_Text _bodyText;
        private static readonly Button[] _tabButtons = new Button[3];
        private static readonly Image[] _tabBgs = new Image[3];
        private static int _activeTab; // 0 = Beneficiary, 1 = Obligation, 2 = Settled

        public static bool IsOpen => _panelGo != null && _panelGo.activeSelf;

        public static void Toggle()
        {
            try
            {
                EnsureBuilt();
                if (_panelGo == null) return;
                bool next = !_panelGo.activeSelf;
                _panelGo.SetActive(next);
                if (next) RefreshContent();
            }
            catch (Exception ex)
            {
                SellOnClausesPlugin.LogWarn($"SellOnOverviewPanel.Toggle error: {ex.Message}");
            }
        }

        private static void EnsureBuilt()
        {
            if (_canvasGo != null && _panelGo != null) return;

            TMP_FontAsset font = SellOnPopupUi.ResolveFont();

            _canvasGo = new GameObject("HullSellOnClauses_OverviewCanvas");
            UnityEngine.Object.DontDestroyOnLoad(_canvasGo);
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 520;

            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _canvasGo.AddComponent<GraphicRaycaster>();

            // Dimmed backdrop panel
            _panelGo = new GameObject("OverviewPanel");
            _panelGo.transform.SetParent(_canvasGo.transform, false);
            var rootRt = _panelGo.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;
            var dim = _panelGo.AddComponent<Image>();
            dim.color = new Color(0.02f, 0.04f, 0.09f, 0.72f);

            // Center card
            var card = new GameObject("Card");
            card.transform.SetParent(_panelGo.transform, false);
            var cardRt = card.AddComponent<RectTransform>();
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.sizeDelta = new Vector2(980f, 640f);
            var cardImg = card.AddComponent<Image>();
            cardImg.color = new Color(0.07f, 0.10f, 0.19f, 0.98f);

            var vlg = card.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(22, 22, 18, 18);
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Header bar
            var header = new GameObject("Header");
            header.transform.SetParent(card.transform, false);
            header.AddComponent<RectTransform>().sizeDelta = new Vector2(0f, 40f);
            var hhlg = header.AddComponent<HorizontalLayoutGroup>();
            hhlg.childControlWidth = true;
            hhlg.childControlHeight = true;
            hhlg.childForceExpandWidth = false;
            hhlg.childForceExpandHeight = true;
            hhlg.spacing = 12f;

            var titleGo = new GameObject("Title");
            titleGo.transform.SetParent(header.transform, false);
            var titleLe = titleGo.AddComponent<LayoutElement>();
            titleLe.flexibleWidth = 1f;
            var titleTxt = titleGo.AddComponent<TextMeshProUGUI>();
            if (font != null) titleTxt.font = font;
            titleTxt.fontSize = 24f;
            titleTxt.fontStyle = FontStyles.Bold;
            titleTxt.color = new Color(0.98f, 0.79f, 0.28f, 1f);
            titleTxt.alignment = TextAlignmentOptions.MidlineLeft;
            titleTxt.text = "二转分成条款一览  ·  Hull Sell-On Clauses";

            var closeBtn = CreateButton(header.transform, "关闭 (F4)", 110f, 34f, font, new Color(0.32f, 0.14f, 0.18f, 1f), () =>
            {
                if (_panelGo != null) _panelGo.SetActive(false);
            });
            _ = closeBtn;

            // Summary KPI bar
            var kpiGo = new GameObject("KpiBar");
            kpiGo.transform.SetParent(card.transform, false);
            kpiGo.AddComponent<RectTransform>().sizeDelta = new Vector2(0f, 34f);
            var kpiBg = kpiGo.AddComponent<Image>();
            kpiBg.color = new Color(0.11f, 0.15f, 0.27f, 1f);

            var kpiTxtGo = new GameObject("KpiText");
            kpiTxtGo.transform.SetParent(kpiGo.transform, false);
            var kpiRt = kpiTxtGo.AddComponent<RectTransform>();
            kpiRt.anchorMin = Vector2.zero;
            kpiRt.anchorMax = Vector2.one;
            kpiRt.offsetMin = new Vector2(12f, 0f);
            kpiRt.offsetMax = new Vector2(-12f, 0f);
            _summaryText = kpiTxtGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _summaryText.font = font;
            _summaryText.fontSize = 15f;
            _summaryText.color = new Color(0.84f, 0.90f, 1f, 1f);
            _summaryText.alignment = TextAlignmentOptions.MidlineLeft;

            // Tabs
            var tabsGo = new GameObject("Tabs");
            tabsGo.transform.SetParent(card.transform, false);
            tabsGo.AddComponent<RectTransform>().sizeDelta = new Vector2(0f, 36f);
            var thlg = tabsGo.AddComponent<HorizontalLayoutGroup>();
            thlg.spacing = 10f;
            thlg.childControlWidth = false;
            thlg.childControlHeight = true;
            thlg.childForceExpandWidth = false;
            thlg.childForceExpandHeight = true;

            string[] tabLabels = { "我方持有的二转分成权", "我方需支付的二转义务", "历史已结算账单" };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var (btn, bg) = CreateButton(tabsGo.transform, tabLabels[i], 230f, 34f, font, new Color(0.15f, 0.20f, 0.34f, 1f), () =>
                {
                    _activeTab = idx;
                    RefreshContent();
                });
                _tabButtons[i] = btn;
                _tabBgs[i] = bg;
            }

            // Scrollable body
            var scrollGo = new GameObject("Scroll");
            scrollGo.transform.SetParent(card.transform, false);
            scrollGo.AddComponent<RectTransform>().sizeDelta = new Vector2(0f, 440f);
            var scrollImg = scrollGo.AddComponent<Image>();
            scrollImg.color = new Color(0.05f, 0.08f, 0.15f, 0.95f);

            var scrollRect = scrollGo.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.scrollSensitivity = 28f;

            var viewport = new GameObject("Viewport");
            viewport.transform.SetParent(scrollGo.transform, false);
            var vpRt = viewport.AddComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(14f, 12f);
            vpRt.offsetMax = new Vector2(-14f, -12f);
            viewport.AddComponent<RectMask2D>();

            var content = new GameObject("Content");
            content.transform.SetParent(viewport.transform, false);
            var contentRt = content.AddComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;

            var fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _bodyText = content.AddComponent<TextMeshProUGUI>();
            if (font != null) _bodyText.font = font;
            _bodyText.fontSize = 15f;
            _bodyText.color = new Color(0.90f, 0.93f, 0.99f, 1f);
            _bodyText.alignment = TextAlignmentOptions.TopLeft;
            _bodyText.enableWordWrapping = true;

            scrollRect.viewport = vpRt;
            scrollRect.content = contentRt;

            _panelGo.SetActive(false);
        }

        private static (Button Btn, Image Bg) CreateButton(
            Transform parent,
            string label,
            float width,
            float height,
            TMP_FontAsset font,
            Color bgColor,
            Action onClick)
        {
            var go = new GameObject("Btn_" + label);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>().sizeDelta = new Vector2(width, height);
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = height;

            var img = go.AddComponent<Image>();
            img.color = bgColor;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);

            var txtGo = new GameObject("Text");
            txtGo.transform.SetParent(go.transform, false);
            var rt = txtGo.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var txt = txtGo.AddComponent<TextMeshProUGUI>();
            if (font != null) txt.font = font;
            txt.fontSize = 14f;
            txt.color = Color.white;
            txt.alignment = TextAlignmentOptions.Center;
            txt.text = label;

            return (btn, img);
        }

        private static void RefreshContent()
        {
            SellOnStateStore.GetSnapshots(out var active, out var settled, out var pending);

            for (int i = 0; i < 3; i++)
            {
                if (_tabBgs[i] != null)
                {
                    _tabBgs[i].color = i == _activeTab
                        ? new Color(0.84f, 0.55f, 0.12f, 1f)
                        : new Color(0.15f, 0.20f, 0.34f, 1f);
                }
            }

            var myAssets = new List<ActiveSellOnClause>();
            var myObligations = new List<ActiveSellOnClause>();
            long estAssetTotal = 0;
            long totalEarned = 0;
            long totalPaid = 0;

            foreach (var c in active)
            {
                if (SellOnHooks.IsUserControlledTeam(c.BeneficiaryTeamId))
                {
                    myAssets.Add(c);
                    var dp = SellOnHooks.ResolvePlayer(null, c.PlayerId);
                    int mv = dp != null && dp.TransferCost > 0 ? dp.TransferCost : c.OriginalFee;
                    estAssetTotal += (long)Math.Round(mv * (c.Percent / 100.0));
                }
                if (SellOnHooks.IsUserControlledTeam(c.HolderTeamId))
                {
                    myObligations.Add(c);
                }
            }

            foreach (var s in settled)
            {
                if (SellOnHooks.IsUserControlledTeam(s.BeneficiaryTeamId)) totalEarned += s.PayoutAmount;
                if (SellOnHooks.IsUserControlledTeam(s.SellerTeamId)) totalPaid += s.PayoutAmount;
            }

            if (_summaryText != null)
            {
                _summaryText.text =
                    $"我方分成权：{myAssets.Count} 份（按现身价预估 ${estAssetTotal:N0}）   |   " +
                    $"我方义务：{myObligations.Count} 份   |   " +
                    $"累计二转净收支：+${totalEarned:N0} / -${totalPaid:N0}   |   谈判中待生效：{pending.Count}";
            }

            var sb = new StringBuilder();
            if (_activeTab == 0)
            {
                if (myAssets.Count == 0)
                {
                    sb.AppendLine("<color=#94A3B8>暂无我方持有的生效二转分成权。</color>");
                    sb.AppendLine("<color=#94A3B8>在出售选手（永久转会）的报价弹窗中选择 10%–30% 二转分成，成交后条款将自动登记在此处。</color>");
                }
                else
                {
                    foreach (var c in myAssets)
                    {
                        var dp = SellOnHooks.ResolvePlayer(null, c.PlayerId);
                        int mv = dp != null && dp.TransferCost > 0 ? dp.TransferCost : c.OriginalFee;
                        int est = (int)Math.Round(mv * (c.Percent / 100.0));
                        int age = dp != null ? dp.Age : 0;
                        sb.AppendLine(
                            $"<color=#FBBF24><b>{c.PlayerNick}</b></color> {(age > 0 ? $"({age}岁)" : "")}  —  " +
                            $"未来总价 <b>{c.Percent}%</b>  |  现效力：<b>{c.HolderTeamName}</b>  |  " +
                            $"现参考身价 ${mv:N0}（预估分成 <color=#4ADE80>${est:N0}</color>）  |  原转会费 ${c.OriginalFee:N0}  |  签署日 {c.SignedDate}");
                        sb.AppendLine();
                    }
                }
            }
            else if (_activeTab == 1)
            {
                if (myObligations.Count == 0)
                {
                    sb.AppendLine("<color=#94A3B8>暂无我方需支付的二转分成义务。</color>");
                    sb.AppendLine("<color=#94A3B8>在求购选手（永久转会）时主动提供二转分成可换取现金折扣，成交后义务将登记在此处。</color>");
                }
                else
                {
                    foreach (var c in myObligations)
                    {
                        var dp = SellOnHooks.ResolvePlayer(null, c.PlayerId);
                        int mv = dp != null && dp.TransferCost > 0 ? dp.TransferCost : c.OriginalFee;
                        int est = (int)Math.Round(mv * (c.Percent / 100.0));
                        sb.AppendLine(
                            $"<color=#60A5FA><b>{c.PlayerNick}</b></color>  —  " +
                            $"需分给 <b>{c.BeneficiaryTeamName}</b> 未来总价 <b>{c.Percent}%</b>  |  " +
                            $"现参考身价 ${mv:N0}（若按身价转出预计扣除 <color=#F87171>${est:N0}</color>）  |  原引进费 ${c.OriginalFee:N0}  |  签署日 {c.SignedDate}");
                        sb.AppendLine();
                    }
                }
            }
            else
            {
                if (settled.Count == 0)
                {
                    sb.AppendLine("<color=#94A3B8>暂无已结算的历史二转分成账单。</color>");
                }
                else
                {
                    foreach (var s in settled)
                    {
                        bool earned = SellOnHooks.IsUserControlledTeam(s.BeneficiaryTeamId);
                        string amountTag = s.PayoutAmount <= 0
                            ? "<color=#94A3B8>$0</color>"
                            : (earned ? $"<color=#4ADE80>+${s.PayoutAmount:N0}</color>" : $"<color=#F87171>-${s.PayoutAmount:N0}</color>");
                        sb.AppendLine(
                            $"<b>{s.SettledDate}</b>  |  <b>{s.PlayerNick}</b>（{s.SellerTeamName} → {s.NewBuyerTeamName}，转会费 ${s.ResaleFee:N0}）  |  " +
                            $"条款 {s.Percent}% → {amountTag}  |  <color=#CBD5E1>{s.Note}</color>");
                        sb.AppendLine();
                    }
                }
            }

            if (_bodyText != null) _bodyText.text = sb.ToString();
        }
    }
}
