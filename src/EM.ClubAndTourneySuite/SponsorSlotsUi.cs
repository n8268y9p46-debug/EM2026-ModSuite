using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

namespace EM.ClubAndTourneySuite
{
    internal static class SponsorSlotsUi
    {
        private const int OriginalRowCount = 6;
        private static readonly Dictionary<int, Layout> Layouts = new();

        private sealed class Layout
        {
            public GridLayoutGroup Grid;
            public Vector2 OriginalCellSize;
            public int OriginalPageSize;
            public readonly List<TextMeshProUGUI> EmptyRows = new();
            public readonly Dictionary<RectTransform, (Vector3 Scale, Vector2 Pivot)> Cards = new();
        }

        public static void Initialize(Harmony harmony)
        {
            var prepare = new HarmonyMethod(typeof(SponsorSlotsUi), nameof(Prepare));
            harmony.Patch(AccessTools.Method(typeof(ChooseOfSponsors), nameof(ChooseOfSponsors.CheckSearch)), prefix: prepare);
            harmony.Patch(AccessTools.Method(typeof(ChooseOfSponsors), nameof(ChooseOfSponsors.RenewFound)),
                prefix: prepare, postfix: new HarmonyMethod(typeof(SponsorSlotsUi), nameof(RenderEmptyRows)));
            harmony.Patch(AccessTools.Method(typeof(ChooseOfSponsors), nameof(ChooseOfSponsors.OnDisable)),
                postfix: new HarmonyMethod(typeof(SponsorSlotsUi), nameof(Restore)));
        }

        private static void Prepare(ChooseOfSponsors __instance)
        {
            if (!__instance._onlyMySponsors)
            {
                Restore(__instance);
                return;
            }

            var grid = __instance._gridLayout;
            var pagination = __instance._pagination;
            if (grid == null || pagination == null) return;

            var instanceId = __instance.GetInstanceID();
            if (!Layouts.TryGetValue(instanceId, out var layout))
            {
                layout = new Layout
                {
                    Grid = grid,
                    OriginalCellSize = grid.cellSize,
                    OriginalPageSize = pagination.ItemsPerPage
                };
                Layouts.Add(instanceId, layout);
            }

            // Fit nine cards in the original six-row footprint without changing the jersey or details pane.
            var size = layout.OriginalCellSize;
            var spacing = grid.spacing.y;
            size.y = (OriginalRowCount * (size.y + spacing)) / SponsorRealismModule.MaxSponsorSlots - spacing;
            grid.cellSize = size;

            // RenewFound is already responsible for rebuilding pagination; avoid firing OnChangePage recursively.
            pagination._ItemsPerPage_k__BackingField = SponsorRealismModule.MaxSponsorSlots;
        }

        private static void RenderEmptyRows(ChooseOfSponsors __instance)
        {
            if (!Layouts.TryGetValue(__instance.GetInstanceID(), out var layout)) return;

            var sponsors = __instance._sponosrs;
            var views = __instance._sponsorViews;
            int occupied = sponsors?.Count ?? 0;
            int visible = 0;
            float scale = Mathf.Min(1f, layout.Grid.cellSize.y / layout.OriginalCellSize.y);
            if (views != null)
            {
                for (int i = 0; i < views.Count; i++)
                {
                    var view = views.get_Item(i);
                    if (view == null || !view.gameObject.activeSelf) continue;
                    visible++;

                    // The card's logo and background have fixed dimensions inside the grid cell.
                    var rect = view.GetComponent<RectTransform>();
                    if (rect == null) continue;
                    if (!layout.Cards.TryGetValue(rect, out var original))
                    {
                        original = (rect.localScale, rect.pivot);
                        layout.Cards.Add(rect, original);
                    }
                    rect.pivot = new Vector2(0f, original.Pivot.y);
                    rect.localScale = original.Scale * scale;
                }
            }

            // Never label a slot empty when the game has a sponsor for it, even if that card is filtered out.
            occupied = Math.Clamp(Math.Max(occupied, visible), 0, SponsorRealismModule.MaxSponsorSlots);
            int empty = SponsorRealismModule.MaxSponsorSlots - occupied;
            var font = __instance._statusText?.font;
            bool chinese = LocalizationSettings.SelectedLocale?.Identifier.Code?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) == true;
            for (int i = 0; i < empty; i++)
            {
                if (i == layout.EmptyRows.Count)
                    layout.EmptyRows.Add(CreateEmptyRow(layout.Grid.transform, font));

                var label = layout.EmptyRows[i];
                int slot = occupied + i + 1;
                label.text = chinese ? $"槽位 {slot}  ·  空闲" : $"Slot {slot}  ·  Available";
                var row = label.transform.parent;
                row.SetAsLastSibling();
                row.gameObject.SetActive(true);
            }

            for (int i = empty; i < layout.EmptyRows.Count; i++)
                layout.EmptyRows[i].transform.parent.gameObject.SetActive(false);

        }

        private static TextMeshProUGUI CreateEmptyRow(Transform parent, TMP_FontAsset font)
        {
            var row = new GameObject("EM_EmptySponsorSlot");
            row.AddComponent<RectTransform>().SetParent(parent, false);
            var child = new GameObject("Background");
            var rect = child.AddComponent<RectTransform>();
            rect.SetParent(row.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(0f, 4f);
            rect.offsetMax = new Vector2(0f, -4f);
            var background = child.AddComponent<Image>();
            background.color = new Color(0.07f, 0.09f, 0.13f, 0.56f);
            background.raycastTarget = false;

            var textObject = new GameObject("Text");
            var textRect = textObject.AddComponent<RectTransform>();
            textRect.SetParent(row.transform, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(16f, 0f);
            textRect.offsetMax = new Vector2(-10f, 0f);
            var label = textObject.AddComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
            label.fontSize = 17f;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.color = new Color(0.79f, 0.83f, 0.90f, 1f);
            label.raycastTarget = false;
            return label;
        }

        private static void Restore(ChooseOfSponsors __instance)
        {
            if (!Layouts.Remove(__instance.GetInstanceID(), out var layout)) return;

            if (layout.Grid != null) layout.Grid.cellSize = layout.OriginalCellSize;
            var pagination = __instance._pagination;
            if (pagination != null && pagination.ItemsPerPage == SponsorRealismModule.MaxSponsorSlots)
                pagination._ItemsPerPage_k__BackingField = layout.OriginalPageSize;

            foreach (var (card, original) in layout.Cards)
            {
                if (card == null) continue;
                card.pivot = original.Pivot;
                card.localScale = original.Scale;
            }

            foreach (var label in layout.EmptyRows)
            {
                if (label == null) continue;
                var row = label.transform.parent.gameObject;
                row.SetActive(false);
                UnityEngine.Object.Destroy(row);
            }
        }
    }
}
