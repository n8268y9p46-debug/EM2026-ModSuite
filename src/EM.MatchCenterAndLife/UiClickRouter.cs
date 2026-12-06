using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// Routes clicks and hover events on plugin-created and restyled UGUI controls via verified
    /// Harmony postfixes on Button.Press (RVA 0x4950FE0) and Selectable.OnPointerEnter/Exit
    /// (RVAs 0x4B81570 / 0x4B815E0), dispatching click actions safely on Update().
    /// </summary>
    internal static class UiClickRouter
    {
        private readonly struct ClickBinding
        {
            public readonly int InstanceId;
            public readonly Action Callback;
            public readonly string DebugTag;

            public ClickBinding(int instanceId, Action callback, string debugTag)
            {
                InstanceId = instanceId;
                Callback = callback;
                DebugTag = debugTag;
            }
        }

        private readonly struct HoverBinding
        {
            public readonly int InstanceId;
            public readonly Action<bool> Callback;

            public HoverBinding(int instanceId, Action<bool> callback)
            {
                InstanceId = instanceId;
                Callback = callback;
            }
        }

        private static readonly Dictionary<IntPtr, ClickBinding> _clickBindings = new();
        private static readonly Dictionary<IntPtr, HoverBinding> _hoverBindings = new();
        private static readonly List<(Action Action, string Tag)> _pendingQueue = new();
        private static bool _patched;

        public static void Initialize(Harmony harmony)
        {
            if (_patched) return;
            _patched = true;

            try
            {
                var pressMethod = AccessTools.Method(typeof(Button), "Press");
                if (pressMethod != null)
                {
                    harmony.Patch(pressMethod, postfix: new HarmonyMethod(typeof(UiClickRouter), nameof(OnButtonPressPostfix)));
                    MatchCenterPlugin.LogSource?.LogInfo("[HullMatchCenter] UiClickRouter hooked UnityEngine.UI.Button.Press.");
                }
                else
                {
                    MatchCenterPlugin.LogSource?.LogWarning("[HullMatchCenter] UiClickRouter: Button.Press not found.");
                }

                var enterMethod = AccessTools.Method(typeof(Selectable), nameof(Selectable.OnPointerEnter), new[] { typeof(PointerEventData) });
                var exitMethod = AccessTools.Method(typeof(Selectable), nameof(Selectable.OnPointerExit), new[] { typeof(PointerEventData) });
                if (enterMethod != null)
                    harmony.Patch(enterMethod, postfix: new HarmonyMethod(typeof(UiClickRouter), nameof(OnPointerEnterPostfix)));
                if (exitMethod != null)
                    harmony.Patch(exitMethod, postfix: new HarmonyMethod(typeof(UiClickRouter), nameof(OnPointerExitPostfix)));
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] UiClickRouter patch failed: {ex.Message}");
            }
        }

        public static void Bind(Button btn, Action onClick, string debugTag = null, bool disableExisting = true)
        {
            if (btn == null || onClick == null) return;
            try
            {
                if (disableExisting)
                    DisablePersistentListeners(btn);
                int id = btn.GetInstanceID();
                _clickBindings[btn.Pointer] = new ClickBinding(id, onClick, debugTag ?? btn.name);
            }
            catch { }
        }

        public static void BindHover(Selectable selectable, Action<bool> onHover)
        {
            if (selectable == null || onHover == null) return;
            try
            {
                int id = selectable.GetInstanceID();
                _hoverBindings[selectable.Pointer] = new HoverBinding(id, onHover);
            }
            catch { }
        }

        public static void Unbind(Button btn)
        {
            if (btn == null) return;
            try
            {
                _clickBindings.Remove(btn.Pointer);
                _hoverBindings.Remove(btn.Pointer);
            }
            catch { }
        }

        public static void UnbindPointer(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return;
            _clickBindings.Remove(ptr);
            _hoverBindings.Remove(ptr);
        }

        public static void DisablePersistentListeners(Button btn)
        {
            if (btn == null) return;
            try
            {
                var evt = btn.onClick;
                if (evt == null) return;
                int persistentCount = evt.GetPersistentEventCount();
                for (int i = 0; i < persistentCount; i++)
                    evt.SetPersistentListenerState(i, UnityEventCallState.Off);
                evt.RemoveAllListeners();
            }
            catch { }
        }

        public static void Pump()
        {
            if (_pendingQueue.Count == 0) return;
            var batch = new List<(Action Action, string Tag)>(_pendingQueue);
            _pendingQueue.Clear();

            for (int i = 0; i < batch.Count; i++)
            {
                try
                {
                    batch[i].Action?.Invoke();
                }
                catch (Exception ex)
                {
                    MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] Button click '{batch[i].Tag}' error: {ex.Message}");
                }
            }
        }

        private static void OnButtonPressPostfix(Button __instance)
        {
            if (__instance == null) return;
            try
            {
                if (!__instance.IsActive() || !__instance.IsInteractable())
                    return;
            }
            catch
            {
                return;
            }

            IntPtr ptr = __instance.Pointer;
            if (!_clickBindings.TryGetValue(ptr, out var b)) return;

            int currentId = 0;
            try { currentId = __instance.GetInstanceID(); } catch { }
            if (b.InstanceId != 0 && currentId != 0 && b.InstanceId != currentId)
            {
                _clickBindings.Remove(ptr);
                return;
            }

            if (b.DebugTag != null && (b.DebugTag.StartsWith("Sidebar_", StringComparison.Ordinal) || b.DebugTag == "HomeLiveCard"))
                MatchCenterPlugin.LogSource?.LogInfo($"[HullMatchCenter] Click routed: {b.DebugTag}");

            _pendingQueue.Add((b.Callback, b.DebugTag));
        }

        private static void OnPointerEnterPostfix(Selectable __instance)
        {
            DispatchHover(__instance, true);
        }

        private static void OnPointerExitPostfix(Selectable __instance)
        {
            DispatchHover(__instance, false);
        }

        private static void DispatchHover(Selectable selectable, bool entered)
        {
            if (selectable == null) return;
            IntPtr ptr = selectable.Pointer;
            if (!_hoverBindings.TryGetValue(ptr, out var h)) return;

            int currentId = 0;
            try { currentId = selectable.GetInstanceID(); } catch { }
            if (h.InstanceId != 0 && currentId != 0 && h.InstanceId != currentId)
            {
                _hoverBindings.Remove(ptr);
                return;
            }

            try { h.Callback?.Invoke(entered); }
            catch { }
        }
    }
}
