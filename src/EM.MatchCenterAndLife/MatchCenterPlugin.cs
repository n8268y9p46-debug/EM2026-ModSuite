using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace EM.MatchCenterAndLife
{
    [BepInPlugin("com.hull.matchcenterlife", "Hull Match Center & Life", "1.1.0")]
    public sealed class MatchCenterPlugin : BasePlugin
    {
        internal static ManualLogSource LogSource;
        internal static HltvMatchDetailPanel MatchDetailPanel;
        internal static ProLifeHubPanel ProLifeHub;
        private static bool _bypassToVanillaPopup;
        private static PopupMatchDetails _lastVanillaPopup;

        public override void Load()
        {
            LogSource = Log;
            MatchCenterConfig.Bind(Config);

            var harmony = new Harmony("com.hull.matchcenterlife");
            PatchSafe(harmony, typeof(PopupMatchDetails), nameof(PopupMatchDetails.Init),
                prefix: nameof(OnPopupMatchDetailsInitPrefix));
            PatchSafe(harmony, typeof(MatchesEngine), nameof(MatchesEngine.RecordERSResults),
                postfix: nameof(OnRecordErsResultsPostfix));
            PatchSafe(harmony, typeof(TopMenuLogoAndName), nameof(TopMenuLogoAndName.Init),
                postfix: nameof(OnTopMenuInitPostfix));
            PatchSafe(harmony, typeof(HomeWindow_rd2), nameof(HomeWindow_rd2.Renew),
                postfix: nameof(OnHomeWindowRenewPostfix));

            DenseCalendarModule.Initialize(harmony);

            ClassInjector.RegisterTypeInIl2Cpp<MatchCenterHost>();
            var hostGo = new GameObject("HullMatchCenterHost");
            UnityEngine.Object.DontDestroyOnLoad(hostGo);
            hostGo.hideFlags = HideFlags.HideAndDontSave;
            hostGo.AddComponent<MatchCenterHost>();

            Log.LogInfo("[HullMatchCenter] Loaded v1.1.0: Native CSTV Sidebar + Full-Content HLTV Detail + Home Live Entry + Dense Multi-Tournament Calendar & Qualifiers.");
        }

        private static void PatchSafe(Harmony harmony, Type t, string method, string prefix = null, string postfix = null)
        {
            try
            {
                var m = AccessTools.Method(t, method);
                if (m == null) { LogSource?.LogWarning($"[HullMatchCenter] Missing {t.Name}.{method}"); return; }
                harmony.Patch(m,
                    prefix != null ? new HarmonyMethod(typeof(MatchCenterPlugin), prefix) : null,
                    postfix != null ? new HarmonyMethod(typeof(MatchCenterPlugin), postfix) : null);
            }
            catch (Exception ex)
            {
                LogSource?.LogWarning($"[HullMatchCenter] Patch error {t.Name}.{method}: {ex.Message}");
            }
        }

        private static bool OnPopupMatchDetailsInitPrefix(PopupMatchDetails __instance, string matchId)
        {
            _lastVanillaPopup = __instance;
            if (_bypassToVanillaPopup || !MatchCenterConfig.EnableHltvMatchDetail.Value)
                return true;

            if (string.IsNullOrWhiteSpace(matchId)) return true;

            try
            {
                var match = MatchStorage.Get(matchId);
                if (match == null) return true;

                MatchDetailPanel ??= new HltvMatchDetailPanel();
                NativeShellIntegration.OpenMatchDetail(match);

                try { __instance.gameObject.SetActive(false); } catch { }
                return false;
            }
            catch (Exception ex)
            {
                LogSource?.LogWarning($"[HullMatchCenter] HLTV match detail open failed, falling back to vanilla: {ex.Message}");
                return true;
            }
        }

        private static void OnRecordErsResultsPostfix(DataMatch match)
        {
            try { ProLifeEngine.TrySettlePreMatchStance(match); }
            catch { }
        }

        private static void OnTopMenuInitPostfix(TopMenuLogoAndName __instance)
        {
            try { NativeShellIntegration.EnsureSidebarButton(__instance); }
            catch { }
        }

        private static void OnHomeWindowRenewPostfix(HomeWindow_rd2 __instance)
        {
            try { NativeShellIntegration.EnsureHomeLiveStreamButton(__instance); }
            catch { }
        }

        internal static void OpenVanillaMatchPopup(string matchId)
        {
            if (string.IsNullOrEmpty(matchId)) return;
            _bypassToVanillaPopup = true;
            try
            {
                var popup = _lastVanillaPopup ?? PopupCreator.Instance?._matchDetailsPopup;
                if (popup != null)
                {
                    popup.gameObject.SetActive(true);
                    popup.Init(matchId);
                }
            }
            catch { }
            finally
            {
                _bypassToVanillaPopup = false;
            }
        }
    }

    public sealed class MatchCenterHost : MonoBehaviour
    {
        public MatchCenterHost(IntPtr ptr) : base(ptr) { }

        private float _nativeCheckTimer;

        private void Start()
        {
            MatchCenterPlugin.MatchDetailPanel ??= new HltvMatchDetailPanel();
            MatchCenterPlugin.ProLifeHub ??= new ProLifeHubPanel(MatchCenterPlugin.MatchDetailPanel);
        }

        private void Update()
        {
            try
            {
                if (MatchCenterPlugin.MatchDetailPanel == null)
                    MatchCenterPlugin.MatchDetailPanel = new HltvMatchDetailPanel();
                if (MatchCenterPlugin.ProLifeHub == null)
                    MatchCenterPlugin.ProLifeHub = new ProLifeHubPanel(MatchCenterPlugin.MatchDetailPanel);

                _nativeCheckTimer -= Time.unscaledDeltaTime;
                if (_nativeCheckTimer <= 0f)
                {
                    _nativeCheckTimer = 0.6f;
                    NativeShellIntegration.EnsureInitialized();
                }

                NativeShellIntegration.Tick();

                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    if (NativeShellIntegration.IsAnyCustomScreenOpen)
                        NativeShellIntegration.CloseCurrentCustomScreen();
                }
                else if (Input.GetKeyDown(MatchCenterConfig.HubHotkey.Value))
                {
                    NativeShellIntegration.ToggleCstvHub();
                }

                MatchCenterPlugin.ProLifeHub.Tick(Time.unscaledDeltaTime);
            }
            catch { }
        }
    }
}
