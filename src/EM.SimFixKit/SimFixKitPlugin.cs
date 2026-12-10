using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace EM.SimFixKit
{
    /// <summary>
    /// EM2026 SimFixKit: BuyPhaseModule, SimOddsModule, and SaveSnapshotModule.
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class SimFixKitPlugin : BasePlugin
    {
        public const string PluginGuid = "com.em2026.simfixkit";
        public const string PluginName = "EM2026 SimFixKit";
        public const string PluginVersion = "1.0.0";

        internal static ManualLogSource _log;

        // ---- Buy rules ----
        internal static ConfigEntry<bool> EnableBuyRules;
        internal static ConfigEntry<int> MinMoneyFullBuy;
        internal static ConfigEntry<int> MinMoneySemiBuy;
        internal static ConfigEntry<int> MinMoneyForceBuy;

        // ---- Sim odds ----
        internal static ConfigEntry<bool> EnableOddsSteepening;
        internal static ConfigEntry<float> OddsSteepness;

        // ---- Save snapshots ----
        internal static ConfigEntry<bool> AutoSnapshotPerDay;
        internal static ConfigEntry<int> SnapshotKeepCount;
        internal static ConfigEntry<KeyCode> KeySnapshot;
        internal static ConfigEntry<KeyCode> KeyRestore;

        // ---- Round-end freeze watchdog ----
        internal static ConfigEntry<bool> EnableRoundEndWatchdog;

        public override void Load()
        {
            _log = Log;

            EnableBuyRules = Config.Bind("Buy", "EnableBuyRules", true, "money below threshold forces a lower buy tier (fixes no-armor rifles / sloppy halfbuys)");
            MinMoneyFullBuy = Config.Bind("Buy", "MinMoneyFullBuy", 4500, "minimum team money required for FullBuy");
            MinMoneySemiBuy = Config.Bind("Buy", "MinMoneySemiBuy", 2500, "minimum team money required for SemiBuy");
            MinMoneyForceBuy = Config.Bind("Buy", "MinMoneyForceBuy", 1500, "minimum team money required for ForceBuy");

            EnableOddsSteepening = Config.Bind("SimOdds", "EnableOddsSteepening", true, "steepen round-win chance mapping to suppress quick-sim upsets");
            OddsSteepness = Config.Bind("SimOdds", "OddsSteepness", 1.15f, "odds power factor (>1 fewer upsets, 1 = vanilla passthrough)");

            AutoSnapshotPerDay = Config.Bind("Save", "AutoSnapshotPerDay", true, "capture the complete active slot after the native save writer commits changes");
            SnapshotKeepCount = Config.Bind("Save", "SnapshotKeepCount", 30, "maximum regular snapshots kept per save slot (minimum 1)");
            KeySnapshot = Config.Bind("Save", "KeySnapshot", KeyCode.F7, "manual snapshot key");
            KeyRestore = Config.Bind("Save", "KeyRestore", KeyCode.F8, "restore snapshot key (press twice within 5s to confirm)");
            EnableRoundEndWatchdog = Config.Bind("MatchWatchdog", "EnableRoundEndWatchdog", true, "automatically rescue stalled post-round transitions (>7s gentle / >11.5s NextRound; manual Ctrl+PageDown)");

            try
            {
                var harmony = new HarmonyLib.Harmony(PluginGuid);
                BuyPhaseModule.Install(harmony);
                SimOddsModule.Install(harmony);
                SaveSnapshotModule.Install(this);
                Log.LogInfo($"[{PluginName}] v{PluginVersion} started.");
            }
            catch (Exception ex)
            {
                Log.LogError($"[{PluginName}] install failed: {ex}");
            }
        }
    }
}
