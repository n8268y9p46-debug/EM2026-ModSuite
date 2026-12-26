using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace EM.MatchCenterAndLife
{
    [BepInPlugin("com.hull.matchcenterlife", "Hull Match Center & Life", PluginVersion)]
    public sealed class MatchCenterPlugin : BasePlugin
    {
        internal const string PluginVersion = "2.4.0";
        internal static ManualLogSource LogSource;
        internal static HltvMatchDetailPanel MatchDetailPanel;
        internal static ProLifeHubPanel ProLifeHub;
        private static bool _bypassToVanillaPopup;
        private static PopupMatchDetails _lastVanillaPopup;
        private static readonly System.Collections.Generic.Queue<(string Name, Action Run)> _deferredInitSteps = new();
        internal static bool HasDeferredInit => _deferredInitSteps.Count > 0;

        internal static void PumpOneDeferredInit()
        {
            if (_deferredInitSteps.Count == 0) return;
            var step = _deferredInitSteps.Dequeue();
            try { step.Run(); }
            catch (Exception ex) { LogSource?.LogWarning($"[HullMatchCenter] Deferred init '{step.Name}' failed: {ex.Message}"); }
        }

        internal static void FlushAllDeferredInit()
        {
            while (_deferredInitSteps.Count > 0)
                PumpOneDeferredInit();
        }

        public override void Load()
        {
            LogSource = Log;
            MatchCenterConfig.Bind(Config);
            LifeStateStore.OnCareerContextChanged += ResetAllCareerSessions;

            var harmony = new Harmony("com.hull.matchcenterlife");
            UiClickRouter.Initialize(harmony);
            if (MatchCenterConfig.DisablePageParking.Value)
            {
                foreach (var item in MatchCenterConfig.ParkingExceptions.Value.Split(','))
                    if (!string.IsNullOrWhiteSpace(item)) ParkingAllowed.Add(item.Trim());
                PatchSafe(harmony, typeof(MainWindows), nameof(MainWindows.CanPark),
                    postfix: nameof(OnCanParkPostfix));
            }

            // Defer career/match hooks until after Unity opens the Intro/MainMenu window;
            // flushed synchronously if a Career scene loads early.
            _deferredInitSteps.Enqueue(("CoreUiHooks", () =>
            {
                PatchSafe(harmony, typeof(PopupMatchDetails), nameof(PopupMatchDetails.Init),
                    prefix: nameof(OnPopupMatchDetailsInitPrefix));
                PatchSafe(harmony, typeof(MatchesEngine), nameof(MatchesEngine.RecordERSResults),
                    postfix: nameof(OnRecordErsResultsPostfix));
                PatchSafe(harmony, typeof(TopMenuLogoAndName), nameof(TopMenuLogoAndName.Init),
                    postfix: nameof(OnTopMenuInitPostfix));
                PatchSafe(harmony, typeof(HomeWindow_rd2), nameof(HomeWindow_rd2.Renew),
                    postfix: nameof(OnHomeWindowRenewPostfix));
                PatchSafe(harmony, typeof(EmailView), nameof(EmailView.SetupBody),
                    postfix: nameof(OnEmailViewSetupBodyPostfix));
            }));
            _deferredInitSteps.Enqueue(("DenseCalendar", () => DenseCalendarModule.Initialize(harmony)));
            _deferredInitSteps.Enqueue(("LadderPug", () => LadderPugMatchModule.Initialize(harmony)));

            try
            {
                UnityEngine.SceneManagement.SceneManager.add_sceneLoaded(
                    (UnityEngine.Events.UnityAction<UnityEngine.SceneManagement.Scene, UnityEngine.SceneManagement.LoadSceneMode>)((scene, _) =>
                    {
                        string sn = scene.name ?? "";
                        if (sn.IndexOf("Intro", StringComparison.OrdinalIgnoreCase) < 0 &&
                            sn.IndexOf("Main", StringComparison.OrdinalIgnoreCase) < 0 &&
                            sn.IndexOf("Menu", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            FlushAllDeferredInit();
                        }
                    }));
            }
            catch { }

            ClassInjector.RegisterTypeInIl2Cpp<MatchCenterHost>();
            var hostGo = new GameObject("HullMatchCenterHost");
            UnityEngine.Object.DontDestroyOnLoad(hostGo);
            hostGo.hideFlags = HideFlags.HideAndDontSave;
            hostGo.AddComponent<MatchCenterHost>();

            Log.LogInfo($"[HullMatchCenter] Loaded v{PluginVersion} (deferred career hooks queued for fast startup).");
        }

        internal static void ResetAllCareerSessions()
        {
            try
            {
                PressConferenceModule.ResetSessionState();
                SpecialPressModule.End();
                SocialMediaAndNewsModule.ResetSessionState();
                TeamMeetingModule.ResetSessionState();
                BoardReviewModule.ResetSessionState();
                LiveTalkShowModule.ResetSessionState();
                Cs2CaseSimulatorModule.ResetSessionState();
                LadderPugMatchModule.ResetSessionState();
                DenseCalendarModule.ResetSessionState();
                LiveMatchDanmakuOverlay.Teardown();
                ProLifeHub?.ResetSessionState();
            }
            catch { }
        }

        // Let the original navigation code handle closing, animation and reopening.
        private static readonly System.Collections.Generic.HashSet<string> ParkingAllowed =
            new(StringComparer.OrdinalIgnoreCase);
        private static bool _loggedParking;
        private static readonly System.Collections.Generic.HashSet<string> LoggedExceptions = new();
        private static void OnCanParkPostfix(Windows __0, ref bool __result)
        {
            if (!__result || __0 == null) return;
            if (ParkingAllowed.Count > 0)
            {
                var page = __0.GetIl2CppType().Name;
                if (ParkingAllowed.Contains(page))
                {
                    if (LoggedExceptions.Add(page))
                        LogSource?.LogInfo($"[HullMatchCenter] Allowed native page parking for {page}.");
                    return;
                }
            }
            __result = false;
            if (_loggedParking) return;
            _loggedParking = true;
            LogSource?.LogInfo("[HullMatchCenter] Prevented native page parking.");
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
                if (!NativeShellIntegration.OpenMatchDetail(match))
                    return true;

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
            try
            {
                NativeShellIntegration.EnsureHomeLiveStreamButton(__instance);
                GlobalUiOverhaulModule.RequestActiveWindowReskin();
            }
            catch { }
        }

        private static void OnEmailViewSetupBodyPostfix(EmailView __instance)
        {
            try
            {
                if (__instance == null || __instance._email == null) return;
                string note = TransferEventWatcher.BuildCounterOfferBodyNote(__instance._email);
                if (string.IsNullOrEmpty(note)) return;

                // Append-only into the active email body text without touching vanilla fee display or mutating DataEmail in save.
                var target = __instance._bodyAfterContent != null &&
                             __instance._bodyAfterContent.gameObject.activeSelf &&
                             !string.IsNullOrWhiteSpace(__instance._bodyAfterContent.text)
                    ? __instance._bodyAfterContent
                    : __instance._bodyBeforeContent;

                if (target == null)
                    target = __instance._bodyAfterContent;
                if (target == null) return;

                string cur = target.text ?? "";
                if (cur.IndexOf("【对方最新还价】", StringComparison.Ordinal) >= 0) return;

                if (!target.gameObject.activeSelf)
                    target.gameObject.SetActive(true);
                target.text = string.IsNullOrWhiteSpace(cur) ? note : (cur.TrimEnd() + "\n\n" + note);
            }
            catch { }
        }

        internal static void OpenVanillaMatchPopup(string matchId)
        {
            if (string.IsNullOrEmpty(matchId)) return;
            _bypassToVanillaPopup = true;
            try
            {
                PopupMatchDetails popup = _lastVanillaPopup != null
                    ? _lastVanillaPopup
                    : (PopupCreator.Instance != null ? PopupCreator.Instance._matchDetailsPopup : null);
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
        private bool _wasInCareerOrSim;
        private bool _wasInputFocused;
        private float _deferredTimer = 0.35f;
        private int _framesSinceStart;

        private void Start()
        {
            MatchCenterPlugin.MatchDetailPanel ??= new HltvMatchDetailPanel();
            MatchCenterPlugin.ProLifeHub ??= new ProLifeHubPanel(MatchCenterPlugin.MatchDetailPanel);
        }

        private void Update()
        {
            try
            {
                _framesSinceStart++;
                if (_framesSinceStart >= 4 && MatchCenterPlugin.HasDeferredInit)
                {
                    if (NativeShellIntegration.IsInCareerScene())
                    {
                        MatchCenterPlugin.FlushAllDeferredInit();
                    }
                    else
                    {
                        _deferredTimer -= Time.unscaledDeltaTime;
                        if (_deferredTimer <= 0f)
                        {
                            _deferredTimer = 0.25f;
                            MatchCenterPlugin.PumpOneDeferredInit();
                        }
                    }
                }

                UiClickRouter.Pump();
                AiEcosystemEngine.PumpCallbacks();
                LiveMatchDanmakuOverlay.Tick(Time.unscaledDeltaTime);

                // Fast-path during 3D live match simulation: skip all Career-only UI/sidebar/overhaul/input ticks!
                if (LiveMatchDanmakuOverlay.IsInLiveSimulationScene)
                {
                    if (LadderPugMatchModule.HasActivePugMatch)
                        LadderPugMatchModule.Tick();
                    return;
                }

                if (MatchCenterPlugin.MatchDetailPanel == null)
                    MatchCenterPlugin.MatchDetailPanel = new HltvMatchDetailPanel();
                if (MatchCenterPlugin.ProLifeHub == null)
                    MatchCenterPlugin.ProLifeHub = new ProLifeHubPanel(MatchCenterPlugin.MatchDetailPanel);

                _nativeCheckTimer -= Time.unscaledDeltaTime;
                if (_nativeCheckTimer <= 0f)
                {
                    _nativeCheckTimer = 1.2f;
                    bool inCareer = NativeShellIntegration.IsInCareerScene();
                    if (inCareer)
                    {
                        _wasInCareerOrSim = true;
                        LifeStateStore.EnsureLoadedForCurrentCareer();
                        NativeShellIntegration.EnsureInitialized();
                    }
                    else if (_wasInCareerOrSim && GlobalValues.DataTeam == null)
                    {
                        // Only scan for SimulationMod when leaving career with no active team (never while in career!)
                        bool inSimScene = LiveMatchDanmakuOverlay.IsInLiveSimulationScene ||
                                          UnityEngine.Object.FindObjectOfType<SimulationMod>() != null;
                        if (!inSimScene)
                        {
                            _wasInCareerOrSim = false;
                            LiveMatchDanmakuOverlay.Teardown();
                            LadderPugMatchModule.AbandonSessionOnMainMenu();
                            LifeStateStore.ResetLoadedContext();
                            MatchCenterPlugin.ResetAllCareerSessions();
                        }
                    }
                }

                GlobalUiOverhaulModule.Tick();
                ModernSidebarAndTopBarModule.Tick();
                LadderPugMatchModule.Tick();
                NativeShellIntegration.Tick();
                TransferEventWatcher.Tick(Time.unscaledDeltaTime);

                bool inputFocusedNow = UiTheme.IsAnyInputFieldFocused();
                bool suppressHotkeys = inputFocusedNow || _wasInputFocused;
                _wasInputFocused = inputFocusedNow;

                if (!suppressHotkeys)
                {
                    if (Input.GetKeyDown(KeyCode.Escape))
                    {
                        if (NativeShellIntegration.IsAnyCustomScreenOpen)
                            NativeShellIntegration.CloseCurrentCustomScreen();
                    }
                    else if (Input.GetKeyDown(MatchCenterConfig.HubHotkey.Value) &&
                             !LiveMatchDanmakuOverlay.IsInLiveSimulationScene &&
                             UnityEngine.Object.FindObjectOfType<SimulationMod>() == null)
                    {
                        NativeShellIntegration.ToggleCstvHub();
                    }
                }

                MatchCenterPlugin.ProLifeHub.Tick(Time.unscaledDeltaTime);
            }
            catch { }
        }
    }
}
