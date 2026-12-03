using System;
using BepInEx.Logging;
using HarmonyLib;

namespace EM.ClubAndTourneySuite
{
    /// <summary>
    /// Expands Kit Editor and 3D Shirt decal support from 6 sponsors to SponsorRealismModule.MaxSponsorSlots (9):
    /// Appends default sponsor anchors to KitLayout.SponsorAnchors for slots 7-9.
    /// </summary>
    internal static class KitSponsorSlotsFix
    {
        private static ManualLogSource _log;

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _log = log;
            try
            {
                var method = AccessTools.Method(typeof(KitLayout), nameof(KitLayout.SponsorAnchors));
                if (method == null)
                {
                    _log?.LogWarning("[KitSponsorSlots] Missing KitLayout.SponsorAnchors.");
                    return;
                }
                harmony.Patch(method, postfix: new HarmonyMethod(typeof(KitSponsorSlotsFix), nameof(OnSponsorAnchorsPostfix)));
                _log?.LogInfo($"[KitSponsorSlots] Patched KitLayout.SponsorAnchors for up to {SponsorRealismModule.MaxSponsorSlots} sponsors.");
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[KitSponsorSlots] Hook error: {ex.Message}");
            }
        }

        private static void OnSponsorAnchorsPostfix(KitGarmentLayout layout, Il2CppSystem.Collections.Generic.List<DataKitDecal> __result)
        {
            if (__result == null || layout == null) return;
            if (__result.Count >= SponsorRealismModule.MaxSponsorSlots) return;

            try
            {
                bool hasFront = layout.TryGetLargest(KitLayout.SideFront, KitLayout.ZoneBody, out var front);
                bool hasBack = layout.TryGetLargest(KitLayout.SideBack, KitLayout.ZoneBody, out var back);

                KitIsland fallback = default;
                bool hasFallback = hasFront || hasBack;
                if (hasFront) fallback = front;
                else if (hasBack) fallback = back;
                else if (layout.Islands != null && layout.Islands.Length > 0)
                {
                    fallback = layout.Islands[0];
                    hasFallback = true;
                }
                if (!hasFallback) return;

                var backIsland = hasBack ? back : fallback;
                var frontIsland = hasFront ? front : fallback;

                // Clean non-overlapping default positions for slots 7, 8, 9 (user can still freely drag/resize/rotate in Kit Editor)
                var extras = new (KitIsland island, float fu, float fv, float widthFraction)[]
                {
                    (backIsland,  0.50f, 0.24f, 0.28f), // Slot 7: lower back center
                    (frontIsland, 0.30f, 0.22f, 0.20f), // Slot 8: lower front left
                    (frontIsland, 0.70f, 0.22f, 0.20f), // Slot 9: lower front right
                };

                int extraIdx = 0;
                while (__result.Count < SponsorRealismModule.MaxSponsorSlots && extraIdx < extras.Length)
                {
                    var (island, fu, fv, wf) = extras[extraIdx++];
                    var decal = KitLayout.Place(DataKitDecal.KindSponsor, "", island, fu, fv, wf);
                    if (decal != null)
                        __result.Add(decal);
                }
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[KitSponsorSlots] OnSponsorAnchorsPostfix error: {ex.Message}");
            }
        }
    }
}
