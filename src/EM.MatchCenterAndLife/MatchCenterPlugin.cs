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

        public override void Load()
        {
            LogSource = Log;
            MatchCenterConfig.Bind(Config);
            LifeStateStore.OnCareerContextChanged += ResetAllCareerSessions;

            var harmony = new Harmony("com.hull.matchcenterlife");
            UiClickRouter.Initialize(harmony);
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

            DenseCalendarModule.Initialize(harmony);
            LadderPugMatchModule.Initialize(harmony);

            ClassInjector.RegisterTypeInIl2Cpp<MatchCenterHost>();
            var hostGo = new GameObject("HullMatchCenterHost");
            UnityEngine.Object.DontDestroyOnLoad(hostGo);
            hostGo.hideFlags = HideFlags.HideAndDontSave;
            hostGo.AddComponent<MatchCenterHost>();

            Log.LogInfo($"[HullMatchCenter] Loaded v{PluginVersion}: Consequence-First AI Ecosystem + High-ELO Pro Cameo Clones + Live 3D Match Danmaku + Slot-Local Atomic Persistence.");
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

        private void Start()
        {
            MatchCenterPlugin.MatchDetailPanel ??= new HltvMatchDetailPanel();
            MatchCenterPlugin.ProLifeHub ??= new ProLifeHubPanel(MatchCenterPlugin.MatchDetailPanel);
        }

        private void Update()
        {
            try
            {
                UiClickRouter.Pump();
                AiEcosystemEngine.PumpCallbacks();
                LiveMatchDanmakuOverlay.Tick(Time.unscaledDeltaTime);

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
                    else if (Input.GetKeyDown(MatchCenterConfig.HubHotkey.Value))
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
