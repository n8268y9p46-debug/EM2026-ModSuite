using BepInEx.Configuration;
using UnityEngine;

namespace EM.MatchCenterAndLife
{
    public static class MatchCenterConfig
    {
        public static ConfigEntry<bool> EnableHltvMatchDetail;
        public static ConfigEntry<bool> EnableNativeSidebarEntry;
        public static ConfigEntry<bool> EnableHomeLiveStreamButton;
        public static ConfigEntry<KeyCode> HubHotkey;
        public static ConfigEntry<bool> EnableDanmaku;
        public static ConfigEntry<bool> EnablePreMatchStance;
        public static ConfigEntry<bool> EnableEntertainmentActivities;

        // Dense calendar, double-match days, closed qualifiers, and withdrawals
        public static ConfigEntry<bool> EnableConcurrentOnlineEvents;
        public static ConfigEntry<int> MaxConcurrentOnlineTournaments;
        public static ConfigEntry<int> MaxTeamConcurrentOnline;
        public static ConfigEntry<bool> EnableOnlineDoubleMatchDay;
        public static ConfigEntry<bool> EnableClosedQualifiers;
        public static ConfigEntry<bool> EnableWithdrawalAndReplacement;

        public static void Bind(ConfigFile config)
        {
            EnableHltvMatchDetail = config.Bind("UI", "EnableHltvMatchDetail", true,
                "Render HLTV-style match detail inside the native full-content viewport when clicking matches.");
            EnableNativeSidebarEntry = config.Bind("UI", "EnableNativeSidebarEntry", true,
                "Add a native CSTV navigation entry to the game left sidebar.");
            EnableHomeLiveStreamButton = config.Bind("UI", "EnableHomeLiveStreamButton", true,
                "Show a permanent live-stream button inside the Home scrim-invitation area.");
            HubHotkey = config.Bind("UI", "HubHotkey", KeyCode.F6,
                "Hotkey to toggle the native CSTV & Pro-Life Hub screen.");
            EnableDanmaku = config.Bind("Stream", "EnableDanmaku", true,
                "Show scrolling live danmaku bullets during ladder stream sessions.");
            EnablePreMatchStance = config.Bind("Life", "EnablePreMatchStance", true,
                "Settle pre-match trash talk / humble / meme stances after official matches.");
            EnableEntertainmentActivities = config.Bind("Life", "EnableEntertainmentActivities", true,
                "Enable streaming, case opening, showmatches, charity matches, 1v1 duels, and documentaries.");

            EnableConcurrentOnlineEvents = config.Bind("Calendar", "EnableConcurrentOnlineEvents", true,
                "Allow non-LAN online tournaments to overlap on the calendar and allow teams to enter multiple concurrent online events.");
            MaxConcurrentOnlineTournaments = config.Bind("Calendar", "MaxConcurrentOnlineTournaments", 3,
                "Maximum number of overlapping non-LAN online tournaments allowed on the calendar (1-4).");
            MaxTeamConcurrentOnline = config.Bind("Calendar", "MaxTeamConcurrentOnline", 2,
                "Maximum number of simultaneous online tournaments a single team can play (1-3).");
            EnableOnlineDoubleMatchDay = config.Bind("Calendar", "EnableOnlineDoubleMatchDay", true,
                "Allow online tournaments to schedule up to 2 matches per day for participating teams.");
            EnableClosedQualifiers = config.Bind("Calendar", "EnableClosedQualifiers", true,
                "Run VRS-seeded online Closed Qualifiers before eligible T1/T2 main events.");
            EnableWithdrawalAndReplacement = config.Bind("Calendar", "EnableWithdrawalAndReplacement", true,
                "Handle pre-event withdrawals and VRS replacement invitations before tournament start.");
        }
    }
}
