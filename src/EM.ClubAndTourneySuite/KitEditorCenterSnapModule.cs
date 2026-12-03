using System;
using BepInEx.Logging;
using HarmonyLib;

namespace EM.ClubAndTourneySuite
{
    /// <summary>
    /// Centerline snapping for KitEditorWindow via OnShirtDrag, OnShirtUp, and Update postfixes.
    /// </summary>
    internal static class KitEditorCenterSnapModule
    {
        private static ManualLogSource _log;

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _log = log;
            try
            {
                var drag = AccessTools.Method(typeof(KitEditorWindow), nameof(KitEditorWindow.OnShirtDrag));
                if (drag != null)
                    harmony.Patch(drag, postfix: new HarmonyMethod(typeof(KitEditorCenterSnapModule), nameof(OnDragPostfix)));

                var up = AccessTools.Method(typeof(KitEditorWindow), nameof(KitEditorWindow.OnShirtUp));
                if (up != null)
                    harmony.Patch(up, postfix: new HarmonyMethod(typeof(KitEditorCenterSnapModule), nameof(OnUpPostfix)));

                var update = AccessTools.Method(typeof(KitEditorWindow), nameof(KitEditorWindow.Update));
                if (update != null)
                    harmony.Patch(update, postfix: new HarmonyMethod(typeof(KitEditorCenterSnapModule), nameof(OnUpdatePostfix)));

                _log?.LogInfo("[KitCenterSnap] Installed drag/up/update centerline snap hooks. HoldKey=" +
                    (SuiteConfig.KitEditorCenterlineHoldKey?.Value.ToString() ?? "?"));
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[KitCenterSnap] Install failed: {ex.Message}");
            }
        }

        private static void OnDragPostfix(KitEditorWindow __instance) => TrySnap(__instance, IsHoldKeyPressed());
        private static void OnUpPostfix(KitEditorWindow __instance) => TrySnap(__instance, false);

        private static void OnUpdatePostfix(KitEditorWindow __instance)
        {
            try
            {
                if (UnityEngine.Input.GetMouseButton(0) && IsHoldKeyPressed())
                    TrySnap(__instance, true);
            }
            catch { }
        }

        private static float GetCenterU(KitEditorWindow win, DataKitDecal decal)
        {
            try
            {
                var layout = win?._shirt?.Layout;
                if (layout != null && decal != null)
                {
                    KitIsland island;
                    if (layout.TryGetIsland(decal.Island, out island))
                        return island.Uv.x + island.Uv.width * 0.5f;
                }
            }
            catch { }
            return 0.5f;
        }

        private static bool IsHoldKeyPressed()
        {
            try
            {
                var key = SuiteConfig.KitEditorCenterlineHoldKey?.Value ?? UnityEngine.KeyCode.None;
                if (key == UnityEngine.KeyCode.None) return false;
                return UnityEngine.Input.GetKey(key);
            }
            catch { return false; }
        }

        private static void TrySnap(KitEditorWindow win, bool forceCenter)
        {
            if (win == null || win._draft == null) return;
            if (!SuiteConfig.AutoAlignKitCenterline.Value) return;

            float threshold = SuiteConfig.AutoAlignKitCenterlineThreshold.Value;
            if (!forceCenter && threshold <= 0f) return;

            try
            {
                var decal = win.SelectedDrawn();
                if (decal == null)
                {
                    try { decal = win._draft.Find(win._selectedKind, win._selectedRef); } catch { }
                }
                if (decal == null) return;

                float centerU = GetCenterU(win, decal);
                float delta = Math.Abs(decal.U - centerU);
                if (delta <= 0.0005f) return;
                if (!forceCenter && delta > threshold) return;

                win._draft.MoveDecal(decal, decal.Island, centerU, decal.V, 0f);
                win.Changed();
            }
            catch { }
        }
    }
}
