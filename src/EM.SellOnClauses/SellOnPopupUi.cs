using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EM.SellOnClauses
{
    public static class SellOnPopupUi
    {
        private static readonly int[] Presets = { 0, 10, 15, 20, 25, 30 };

        private sealed class PopupBinding
        {
            public GameObject Root;
            public TMP_Text HintText;
            public readonly List<(int Pct, Button Btn, Image Bg, TMP_Text Label)> Buttons = new List<(int, Button, Image, TMP_Text)>();
            public int SelectedPercent;
        }

        private static readonly Dictionary<int, PopupBinding> Bindings = new Dictionary<int, PopupBinding>();
        private static TMP_FontAsset _cachedChineseFont;

        public static void Apply(Harmony harmony)
        {
            Patch(harmony, "Init", postfix: nameof(RefreshPopup_Postfix));
            Patch(harmony, "InitByOffer", postfix: nameof(InitByOffer_Postfix));
            Patch(harmony, "InitForListing", postfix: nameof(HidePopup_Postfix));
            Patch(harmony, "OnDropdownValueChanged", postfix: nameof(RefreshPopup_Postfix));
            Patch(harmony, "RestackTermsIfNeeded", postfix: nameof(RefreshPopup_Postfix));
            Patch(harmony, "Update", postfix: nameof(UpdateHint_Postfix));

            Patch(harmony, "CreateOffer", prefix: nameof(SyncSelectedBeforeSend_Prefix));
            Patch(harmony, "SendAsSeller", prefix: nameof(SyncSelectedBeforeSend_Prefix));
            Patch(harmony, "SendAsSellerConfirmed", prefix: nameof(SyncSelectedBeforeSend_Prefix));
        }

        private static void Patch(Harmony harmony, string methodName, string prefix = null, string postfix = null)
        {
            try
            {
                var m = AccessTools.Method(typeof(TransferOfferPopup), methodName);
                if (m == null) return;
                harmony.Patch(
                    m,
                    prefix: prefix != null ? new HarmonyMethod(typeof(SellOnPopupUi), prefix) : null,
                    postfix: postfix != null ? new HarmonyMethod(typeof(SellOnPopupUi), postfix) : null);
            }
            catch (Exception ex)
            {
                SellOnClausesPlugin.LogWarn($"SellOnPopupUi failed patching {methodName}: {ex.Message}");
            }
        }

        private static float _nextHintRefreshTime;

        private static void InitByOffer_Postfix(TransferOfferPopup __instance)
        {
            if (__instance == null) return;
            try
            {
                var binding = EnsureBinding(__instance);
                if (binding == null) return;

                int initialPct = 0;
                var offer = __instance._offer;
                if (offer != null && !offer.IsStaffDeal && offer.TypeContract == TypeContract.FULLTIME)
                {
                    var pending = SellOnStateStore.FindPendingOffer(offer.Id, offer.UserId, offer.TeamInput, offer.TeamOutput);
                    if (pending != null) initialPct = SellOnConfig.ClampPercent(pending.Percent);
                }

                binding.SelectedPercent = initialPct;
                SellOnHooks.CurrentPopupSelectedPercent = initialPct;
                RefreshVisibilityAndHint(__instance, binding);
            }
            catch (Exception ex)
            {
                SellOnClausesPlugin.LogWarn($"InitByOffer_Postfix error: {ex.Message}");
            }
        }

        private static void HidePopup_Postfix(TransferOfferPopup __instance)
        {
            if (__instance == null) return;
            try
            {
                int id = __instance.GetInstanceID();
                if (Bindings.TryGetValue(id, out var b) && b.Root != null)
                {
                    b.SelectedPercent = 0;
                    b.Root.SetActive(false);
                }
                SellOnHooks.CurrentPopupSelectedPercent = 0;
            }
            catch { }
        }

        private static void RefreshPopup_Postfix(TransferOfferPopup __instance)
        {
            if (__instance == null) return;
            try
            {
                var binding = EnsureBinding(__instance);
                if (binding == null) return;
                RefreshVisibilityAndHint(__instance, binding);
            }
            catch { }
        }

        private static void UpdateHint_Postfix(TransferOfferPopup __instance)
        {
            if (__instance == null) return;
            if (Time.unscaledTime < _nextHintRefreshTime) return;
            _nextHintRefreshTime = Time.unscaledTime + 0.25f;

            try
            {
                int id = __instance.GetInstanceID();
                if (!Bindings.TryGetValue(id, out var binding) || binding.Root == null || !binding.Root.activeSelf)
                    return;
                RefreshHintText(__instance, binding);
            }
            catch { }
        }

        private static void SyncSelectedBeforeSend_Prefix(TransferOfferPopup __instance)
        {
            if (__instance == null)
            {
                SellOnHooks.CurrentPopupSelectedPercent = 0;
                return;
            }

            try
            {
                if (!ShouldShowForPopup(__instance))
                {
                    SellOnHooks.CurrentPopupSelectedPercent = 0;
                    return;
                }

                int id = __instance.GetInstanceID();
                if (Bindings.TryGetValue(id, out var binding))
                    SellOnHooks.CurrentPopupSelectedPercent = SellOnConfig.ClampPercent(binding.SelectedPercent);
                else
                    SellOnHooks.CurrentPopupSelectedPercent = 0;
            }
            catch
            {
                SellOnHooks.CurrentPopupSelectedPercent = 0;
            }
        }

        private static bool ShouldShowForPopup(TransferOfferPopup popup)
        {
            if (popup == null) return false;
            if (SellOnConfig.Enabled == null || !SellOnConfig.Enabled.Value) return false;
            try
            {
                if (popup._isListingMode) return false;
                if (popup._typeContract != TypeContract.FULLTIME) return false;
                var u = popup._user;
                if (u == null || u.TryCast<DataPlayer>() == null) return false;
                var offer = popup._offer;
                if (offer != null && offer.IsStaffDeal) return false;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static PopupBinding EnsureBinding(TransferOfferPopup popup)
        {
            int id = popup.GetInstanceID();
            if (Bindings.TryGetValue(id, out var existing) && existing.Root != null)
                return existing;

            TMP_FontAsset font = ResolveFont(popup);
            Transform parent = popup._termsBlock != null ? popup._termsBlock.transform : popup.transform;
            if (parent == null) return null;

            var rootGo = new GameObject("HullSellOn_Row");
            rootGo.transform.SetParent(parent, false);
            var rootRt = rootGo.AddComponent<RectTransform>();

            // Anchor neatly below the standard terms rows inside _termsBlock
            rootRt.anchorMin = new Vector2(0f, 0f);
            rootRt.anchorMax = new Vector2(1f, 0f);
            rootRt.pivot = new Vector2(0.5f, 1f);
            rootRt.anchoredPosition = new Vector2(0f, -10f);
            rootRt.sizeDelta = new Vector2(0f, 68f);

            var bg = rootGo.AddComponent<Image>();
            bg.color = new Color(0.08f, 0.11f, 0.22f, 0.92f);

            var vlg = rootGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 6, 6);
            vlg.spacing = 4f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Top row: Title + 6 pill buttons
            var topRow = new GameObject("TopRow");
            topRow.transform.SetParent(rootGo.transform, false);
            var topRt = topRow.AddComponent<RectTransform>();
            topRt.sizeDelta = new Vector2(0f, 28f);

            var hlg = topRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            var titleGo = new GameObject("Label");
            titleGo.transform.SetParent(topRow.transform, false);
            var titleRt = titleGo.AddComponent<RectTransform>();
            titleRt.sizeDelta = new Vector2(126f, 26f);
            var titleLe = titleGo.AddComponent<LayoutElement>();
            titleLe.preferredWidth = 126f;
            titleLe.minWidth = 110f;

            var titleTxt = titleGo.AddComponent<TextMeshProUGUI>();
            if (font != null) titleTxt.font = font;
            titleTxt.fontSize = 14f;
            titleTxt.color = new Color(0.96f, 0.78f, 0.30f, 1f);
            titleTxt.alignment = TextAlignmentOptions.MidlineLeft;
            titleTxt.text = "二转分成 (总价)";

            var binding = new PopupBinding { Root = rootGo, SelectedPercent = 0 };
            int maxPct = SellOnConfig.MaxSellOnPercent != null ? SellOnConfig.MaxSellOnPercent.Value : 30;

            foreach (int pct in Presets)
            {
                if (pct > maxPct) continue;
                var btnGo = new GameObject($"Pct_{pct}");
                btnGo.transform.SetParent(topRow.transform, false);
                var btnRt = btnGo.AddComponent<RectTransform>();
                btnRt.sizeDelta = new Vector2(46f, 26f);
                var le = btnGo.AddComponent<LayoutElement>();
                le.preferredWidth = 46f;
                le.minWidth = 42f;

                var btnImg = btnGo.AddComponent<Image>();
                btnImg.color = new Color(0.16f, 0.20f, 0.34f, 1f);

                var btn = btnGo.AddComponent<Button>();
                btn.targetGraphic = btnImg;

                var lblGo = new GameObject("Text");
                lblGo.transform.SetParent(btnGo.transform, false);
                var lblRt = lblGo.AddComponent<RectTransform>();
                lblRt.anchorMin = Vector2.zero;
                lblRt.anchorMax = Vector2.one;
                lblRt.offsetMin = Vector2.zero;
                lblRt.offsetMax = Vector2.zero;

                var lbl = lblGo.AddComponent<TextMeshProUGUI>();
                if (font != null) lbl.font = font;
                lbl.fontSize = 13f;
                lbl.alignment = TextAlignmentOptions.Center;
                lbl.color = Color.white;
                lbl.text = $"{pct}%";

                int capturedPct = pct;
                btn.onClick.AddListener((Action)(() =>
                {
                    binding.SelectedPercent = capturedPct;
                    SellOnHooks.CurrentPopupSelectedPercent = capturedPct;
                    UpdateButtonStyles(binding);
                    RefreshHintText(popup, binding);
                }));

                binding.Buttons.Add((pct, btn, btnImg, lbl));
            }

            // Bottom row: dynamic valuation & acceptance hint
            var hintGo = new GameObject("HintText");
            hintGo.transform.SetParent(rootGo.transform, false);
            var hintRt = hintGo.AddComponent<RectTransform>();
            hintRt.sizeDelta = new Vector2(0f, 22f);
            var hintTxt = hintGo.AddComponent<TextMeshProUGUI>();
            if (font != null) hintTxt.font = font;
            hintTxt.fontSize = 12f;
            hintTxt.color = new Color(0.78f, 0.85f, 0.96f, 0.95f);
            hintTxt.alignment = TextAlignmentOptions.MidlineLeft;
            hintTxt.overflowMode = TextOverflowModes.Ellipsis;
            binding.HintText = hintTxt;

            Bindings[id] = binding;
            UpdateButtonStyles(binding);
            return binding;
        }

        private static void RefreshVisibilityAndHint(TransferOfferPopup popup, PopupBinding binding)
        {
            if (binding == null || binding.Root == null) return;
            bool show = ShouldShowForPopup(popup);
            binding.Root.SetActive(show);
            if (!show) return;

            UpdateButtonStyles(binding);
            RefreshHintText(popup, binding);
        }

        private static void UpdateButtonStyles(PopupBinding binding)
        {
            if (binding == null) return;
            foreach (var item in binding.Buttons)
            {
                bool active = item.Pct == binding.SelectedPercent;
                if (item.Bg != null)
                {
                    item.Bg.color = active
                        ? new Color(0.86f, 0.56f, 0.12f, 1f)
                        : new Color(0.16f, 0.20f, 0.34f, 1f);
                }
                if (item.Label != null)
                {
                    item.Label.color = active ? new Color(0.06f, 0.08f, 0.14f, 1f) : new Color(0.90f, 0.93f, 1f, 1f);
                    item.Label.fontStyle = active ? FontStyles.Bold : FontStyles.Normal;
                }
            }
        }

        private static void RefreshHintText(TransferOfferPopup popup, PopupBinding binding)
        {
            if (binding == null || binding.HintText == null) return;
            bool showHints = SellOnConfig.ShowPopupHints == null || SellOnConfig.ShowPopupHints.Value;
            binding.HintText.gameObject.SetActive(showHints);
            if (!showHints) return;

            try
            {
                int fee = popup._fee;
                if (fee <= 0 && popup._feeTxt != null)
                {
                    string raw = (popup._feeTxt.text ?? "").Replace("$", "").Replace(",", "").Replace(" ", "").Trim();
                    int.TryParse(raw, out fee);
                }

                DataPlayer dp = popup._user != null ? popup._user.TryCast<DataPlayer>() : null;
                bool isUserSeller = popup._isUserSeller;
                string buyerId = isUserSeller
                    ? (popup._offer != null ? popup._offer.TeamInput : "")
                    : SellOnHooks.ResolveUserSideTeamId(false);
                string sellerId = isUserSeller
                    ? (popup._offer != null ? popup._offer.TeamOutput : (GlobalValues.TeamId ?? ""))
                    : (dp != null ? dp.TeamId : "");

                var eval = SellOnValuationEngine.Evaluate(
                    fee,
                    binding.SelectedPercent,
                    dp,
                    SellOnHooks.ResolveTeam(buyerId),
                    SellOnHooks.ResolveTeam(sellerId),
                    isUserSeller);

                if (binding.SelectedPercent <= 0)
                {
                    binding.HintText.text = $"纯现金报价（预估该选手未来二次转售概率 {(int)Math.Round(eval.ResaleProbability * 100)}%）";
                    binding.HintText.color = new Color(0.72f, 0.78f, 0.90f, 0.9f);
                }
                else if (isUserSeller)
                {
                    binding.HintText.text =
                        $"二转等效估值 +${eval.SellOnCashEquivalent:N0} · 转售率 {(int)Math.Round(eval.ResaleProbability * 100)}% · 买方接受度：{eval.AcceptanceTier}";
                    binding.HintText.color = eval.ExceedsBuyerCap
                        ? new Color(1.0f, 0.52f, 0.44f, 1f)
                        : new Color(0.62f, 0.92f, 0.72f, 1f);
                }
                else
                {
                    binding.HintText.text =
                        $"可为卖方抵扣约 ${eval.SellerDiscountCredit:N0} 现金 · 转售率 {(int)Math.Round(eval.ResaleProbability * 100)}% · 卖方认可度：{eval.AcceptanceTier}";
                    binding.HintText.color = new Color(0.58f, 0.88f, 1.0f, 1f);
                }
            }
            catch
            {
                binding.HintText.text = "选择未来永久转出时的总价分成比例（仅对永久转会生效）。";
            }
        }

        internal static TMP_FontAsset ResolveFont(Component context = null)
        {
            if (_cachedChineseFont != null) return _cachedChineseFont;
            try
            {
                if (context != null)
                {
                    var tmp = context.GetComponentInChildren<TMP_Text>(true);
                    if (tmp != null && tmp.font != null)
                    {
                        _cachedChineseFont = tmp.font;
                        return _cachedChineseFont;
                    }
                }

                var all = UnityEngine.Object.FindObjectsOfType<TMP_Text>(true);
                if (all != null)
                {
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i] != null && all[i].font != null)
                        {
                            _cachedChineseFont = all[i].font;
                            return _cachedChineseFont;
                        }
                    }
                }
            }
            catch { }
            return null;
        }
    }
}
