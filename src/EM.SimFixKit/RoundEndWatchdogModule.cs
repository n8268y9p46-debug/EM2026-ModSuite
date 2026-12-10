using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EM.SimFixKit
{
    /// <summary>
    /// Zero-hook watchdog for 3D live matches: detects when a round has finished (IsRoundFinished=true)
    /// but the transition to next-round tactics stalls (e.g., paused/fast-forward edge case in 1.1.4.8
    /// or third-party Player Control overlap), and safely unsticks it.
    /// Also supports manual rescue via Ctrl+PageDown.
    /// </summary>
    internal static class RoundEndWatchdogModule
    {
        private static float _pollTimer;
        private static float _stallSeconds;
        private static bool _didGentleRescue;
        private static bool _didForceRescue;
        private static float _forceCooldown;

        private static SimulationMod _cachedSim;
        private static SimUi _cachedUi;
        private static int _cachedSceneHandle = -1;
        private static bool _isNonMatchScene;

        internal static bool IsInActiveMatchScene => !_isNonMatchScene && _cachedSim != null;

        internal static void Tick(float unscaledDt)
        {
            if (SimFixKitPlugin.EnableRoundEndWatchdog != null && !SimFixKitPlugin.EnableRoundEndWatchdog.Value)
                return;

            if (_forceCooldown > 0f)
                _forceCooldown -= unscaledDt;

            // Manual rescue shortcut: Ctrl + PageDown inside 3D match
            if ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) &&
                Input.GetKeyDown(KeyCode.PageDown))
            {
                TryRescue(manual: true);
                return;
            }

            _pollTimer += unscaledDt;
            if (_pollTimer < 0.5f) return;
            float dt = _pollTimer;
            _pollTimer = 0f;

            try
            {
                var activeScene = SceneManager.GetActiveScene();
                if (activeScene.handle != _cachedSceneHandle)
                {
                    _cachedSceneHandle = activeScene.handle;
                    _cachedSim = null;
                    _cachedUi = null;
                    string scName = activeScene.name ?? "";
                    _isNonMatchScene =
                        scName.IndexOf("Main", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        scName.IndexOf("Intro", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        scName.IndexOf("Menu", StringComparison.OrdinalIgnoreCase) >= 0;
                    ResetStall();
                }

                if (_isNonMatchScene)
                {
                    ResetStall();
                    return;
                }

                if (_cachedSim == null)
                    _cachedSim = UnityEngine.Object.FindObjectOfType<SimulationMod>();
                if (_cachedSim == null)
                {
                    ResetStall();
                    return;
                }

                // Never interfere when leaving match
                if (_cachedSim.leavingWatchedMatch)
                {
                    ResetStall();
                    return;
                }

                // Check mgr.IsRoundFinished FIRST!
                // SimulationMod.IsMapFinished() calls UnityEngine.Debug.Log("Current score X:Y")
                // on every invocation (full stack trace + synchronous Player.log flush), so NEVER
                // call IsMapFinished() during normal live rounds!
                SimManager mgr = null;
                try { mgr = _cachedSim.Manager(); } catch { }
                if (mgr == null || !mgr.IsRoundFinished)
                {
                    ResetStall();
                    return;
                }

                if (_cachedUi == null)
                    _cachedUi = UnityEngine.Object.FindObjectOfType<SimUi>();
                if (_cachedUi == null)
                {
                    ResetStall();
                    return;
                }

                // Never interfere when player intentionally has Esc pause menu, next-round tactics, or end-of-map stats open
                if (IsGoActive(_cachedUi.pauseMenuPanel) ||
                    IsGoActive(_cachedUi.nextRoundTactics) ||
                    IsGoActive(_cachedUi.statsWindow))
                {
                    ResetStall();
                    return;
                }

                // Only check IsMapFinished() when we are actually in a potential post-round stall (> 5s)
                if (_stallSeconds >= 5.0f)
                {
                    try { if (_cachedSim.IsMapFinished()) { ResetStall(); return; } } catch { }
                }

                // We are in a finished round with no pause menu, no tactics screen, and no stats screen!
                _stallSeconds += dt;

                // Stage 1 (> 7s): Gentle rescue — clear stuck Time.timeScale=0 & stuck fast-forward state
                if (_stallSeconds >= 7.0f && !_didGentleRescue)
                {
                    _didGentleRescue = true;
                    ApplyGentleRescue(mgr, _cachedUi, manual: false);
                }

                // Stage 2 (> 11.5s): Force advance — kick SimulationMod.NextRound(0.1f)
                if (_stallSeconds >= 11.5f && !_didForceRescue && _forceCooldown <= 0f)
                {
                    _didForceRescue = true;
                    _forceCooldown = 12.0f;
                    ApplyForceRescue(_cachedSim, mgr, _cachedUi, manual: false);
                }
            }
            catch { }
        }

        private static void TryRescue(bool manual)
        {
            try
            {
                var sim = _cachedSim != null ? _cachedSim : UnityEngine.Object.FindObjectOfType<SimulationMod>();
                if (sim == null) return;
                var mgr = sim.Manager();
                var ui = _cachedUi != null ? _cachedUi : UnityEngine.Object.FindObjectOfType<SimUi>();
                if (mgr == null) return;
                ApplyGentleRescue(mgr, ui, manual);
                if (mgr.IsRoundFinished && !sim.IsMapFinished())
                    ApplyForceRescue(sim, mgr, ui, manual);
                ResetStall();
            }
            catch (Exception ex)
            {
                SimFixKitPlugin._log?.LogWarning($"[SimFixKit][RoundWatchdog] Manual rescue error: {ex.Message}");
            }
        }

        private static void ApplyGentleRescue(SimManager mgr, SimUi ui, bool manual)
        {
            bool changed = false;
            try
            {
                if (Time.timeScale < 0.05f)
                {
                    Time.timeScale = 1f;
                    changed = true;
                }
            }
            catch { }

            try
            {
                if (mgr.IsSkippingToRoundEnd)
                {
                    mgr.CancelFastForwardToEndRoundFinished();
                    changed = true;
                }
            }
            catch { }

            try
            {
                if (ui != null)
                {
                    ui.CancelFastForwardToEndRoundFinished();
                }
            }
            catch { }

            if (changed || manual)
            {
                SimFixKitPlugin._log?.LogWarning(
                    $"[SimFixKit][RoundWatchdog] {(manual ? "Manual" : "Auto (>7s)")} gentle rescue: restored Time.timeScale=1 & cleared fast-forward stall.");
            }
        }

        private static void ApplyForceRescue(SimulationMod sim, SimManager mgr, SimUi ui, bool manual)
        {
            try
            {
                if (Time.timeScale < 0.05f) Time.timeScale = 1f;
                try { sim.startingNewRoundCo = false; } catch { }
                sim.NextRound(0.1f);
                SimFixKitPlugin._log?.LogWarning(
                    $"[SimFixKit][RoundWatchdog] {(manual ? "Manual" : "Auto (>11.5s)")} force rescue: invoked SimulationMod.NextRound(0.1f).");
            }
            catch (Exception ex)
            {
                SimFixKitPlugin._log?.LogWarning($"[SimFixKit][RoundWatchdog] Force rescue failed: {ex.Message}");
            }
        }

        private static bool IsGoActive(UnityEngine.Object obj)
        {
            if (obj == null) return false;
            try
            {
                var go = obj.TryCast<GameObject>();
                if (go != null) return go.activeInHierarchy;
                var comp = obj.TryCast<Component>();
                if (comp != null && comp.gameObject != null) return comp.gameObject.activeInHierarchy;
            }
            catch { }
            return false;
        }

        private static void ResetStall()
        {
            _stallSeconds = 0f;
            _didGentleRescue = false;
            _didForceRescue = false;
        }
    }
}
