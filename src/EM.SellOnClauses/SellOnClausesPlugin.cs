using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace EM.SellOnClauses
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class SellOnClausesPlugin : BasePlugin
    {
        public const string PluginGuid = "com.hullcity.em2026.sellonclauses";
        public const string PluginName = "Hull Sell-On Clauses (Standalone)";
        public const string PluginVersion = "1.0.0";

        private static ManualLogSource _log;
        private Harmony _harmony;

        public static void LogInfo(string msg) => _log?.LogInfo(msg);
        public static void LogWarn(string msg) => _log?.LogWarning(msg);

        public override void Load()
        {
            _log = Log;
            SellOnConfig.Bind(Config);
            SellOnStateStore.CacheUnityPersistentPathOnMainThread();

            _harmony = new Harmony(PluginGuid);
            SellOnHooks.Apply(_harmony);
            SellOnPopupUi.Apply(_harmony);

            ClassInjector.RegisterTypeInIl2Cpp<SellOnRuntimeDriver>();
            var go = new GameObject("HullSellOnClauses_Driver");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<SellOnRuntimeDriver>();

            LogInfo($"{PluginName} v{PluginVersion} loaded (hotkey: {SellOnConfig.PanelHotkey.Value}, max: {SellOnConfig.MaxSellOnPercent.Value}%).");
        }
    }

    public sealed class SellOnRuntimeDriver : MonoBehaviour
    {
        private string _lastCheckedGameDate = "";
        private float _nextMaintenanceTime;

        public SellOnRuntimeDriver(IntPtr ptr) : base(ptr) { }

        private void Awake()
        {
            SellOnStateStore.CacheUnityPersistentPathOnMainThread();
        }

        private int _cachedSceneHandle = -1;
        private bool _isMatchSceneCached;
        private bool _isKnownNonMatchScene;
        private float _nextSimProbeTime;

        private bool IsInMatchSceneCached()
        {
            try
            {
                var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                if (sc.handle != _cachedSceneHandle)
                {
                    _cachedSceneHandle = sc.handle;
                    string name = sc.name ?? "";
                    _isKnownNonMatchScene =
                        name.IndexOf("Main", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Intro", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Menu", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (_isKnownNonMatchScene)
                    {
                        _isMatchSceneCached = false;
                    }
                    else
                    {
                        _isMatchSceneCached =
                            name.IndexOf("Simulation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("Match", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            UnityEngine.Object.FindObjectOfType<SimulationMod>() != null;
                        _nextSimProbeTime = Time.unscaledTime + 1.0f;
                    }
                }
                else if (!_isMatchSceneCached && !_isKnownNonMatchScene && Time.unscaledTime >= _nextSimProbeTime)
                {
                    // Re-probe lazily instantiated SimulationMod so we don't stay permanently cached false
                    _nextSimProbeTime = Time.unscaledTime + 1.0f;
                    if (UnityEngine.Object.FindObjectOfType<SimulationMod>() != null)
                        _isMatchSceneCached = true;
                }
                return _isMatchSceneCached;
            }
            catch { return false; }
        }

        private void Update()
        {
            if (SellOnConfig.Enabled == null || !SellOnConfig.Enabled.Value) return;

            // Zero-cost fast-path during 3D live match simulation
            if (IsInMatchSceneCached()) return;

            // 1. Drain any main-thread settlement actions (budget update + native inbox email)
            int safety = 0;
            while (safety++ < 16 && SellOnStateStore.PendingMainThreadActions.TryDequeue(out var act))
            {
                SellOnHooks.ExecuteMainThreadSettlement(act);
            }
            SellOnHooks.DrainDeferredDeactivationsOnMainThread();

            // 2. Periodic career sync & day-change stale clause pruning
            if (Time.unscaledTime >= _nextMaintenanceTime)
            {
                _nextMaintenanceTime = Time.unscaledTime + 1.5f;
                SellOnStateStore.CacheUnityPersistentPathOnMainThread();
                SellOnStateStore.EnsureLoadedForCurrentCareer();

                string curDate = SellOnHooks.SafeCurrentGameDate();
                if (!string.IsNullOrEmpty(curDate) && !string.Equals(curDate, _lastCheckedGameDate, StringComparison.Ordinal))
                {
                    _lastCheckedGameDate = curDate;
                    SellOnHooks.PruneExpiredClausesOnMainThread();
                }
            }

            // 3. Hotkey toggle for Sell-On Overview Panel (guarded against TMP_InputField focus & 3D live match)
            var hotkey = SellOnConfig.PanelHotkey != null ? SellOnConfig.PanelHotkey.Value : KeyCode.F4;
            if (hotkey != KeyCode.None && Input.GetKeyDown(hotkey) && !IsTypingInInputField() && !IsInMatchSimulation())
            {
                SellOnOverviewPanel.Toggle();
            }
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

        private static bool IsTypingInInputField()
        {
            try
            {
                var es = EventSystem.current;
                if (es == null) return false;
                var sel = es.currentSelectedGameObject;
                if (sel == null) return false;
                var tmp = sel.GetComponent<TMP_InputField>();
                if (tmp != null && tmp.isFocused) return true;
                var legacy = sel.GetComponent<UnityEngine.UI.InputField>();
                if (legacy != null && legacy.isFocused) return true;
            }
            catch { }
            return false;
        }
    }
}
