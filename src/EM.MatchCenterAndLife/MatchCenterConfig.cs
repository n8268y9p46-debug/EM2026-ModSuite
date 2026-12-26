using System;
using System.Security.Cryptography;
using System.Text;
using BepInEx.Configuration;
using UnityEngine;

namespace EM.MatchCenterAndLife
{
    public static class MatchCenterConfig
    {
        private const string ObfPrefixV1 = "obf:v1:";
        private const string ObfPrefixV2 = "obf:v2:";

        public static bool ApiKeyNeedsReentry { get; private set; }
        // Global UI style overhaul (deep purple-indigo modern esports theme across the entire game)
        public static ConfigEntry<bool> DisablePageParking;
        public static ConfigEntry<string> ParkingExceptions;
        public static ConfigEntry<bool> HideCareer3dBackground;
        public static ConfigEntry<bool> EnableGlobalUiOverhaul;
        public static ConfigEntry<string> UiThemeBaseHex;
        public static ConfigEntry<string> UiThemeAccentMode;
        public static ConfigEntry<string> UiThemeCustomAccentHex;
        public static ConfigEntry<bool> EnableVanillaPageReskin;

        // Native match center, CSTV, and pro-life features
        public static ConfigEntry<bool> EnableHltvMatchDetail;
        public static ConfigEntry<bool> EnableNativeSidebarEntry;
        public static ConfigEntry<bool> EnableHomeLiveStreamButton;
        public static ConfigEntry<KeyCode> HubHotkey;
        public static ConfigEntry<bool> EnableDanmaku;
        public static ConfigEntry<bool> EnableInMatchDanmaku;
        public static ConfigEntry<bool> EnablePreMatchStance;
        public static ConfigEntry<bool> EnableEntertainmentActivities;

        // Shared OpenAI-compatible AI API settings (also synced with TalkAI section for backwards compatibility)
        public static ConfigEntry<string> TalkAiBaseUrl;
        public static ConfigEntry<string> TalkAiApiKey;
        public static ConfigEntry<string> TalkAiModel;
        public static ConfigEntry<string> TalkAiSystemPrompt;

        // Unified AI Ecosystem immersion & per-role opt-in matrix
        public static ConfigEntry<int> AiImmersionLevel;         // 0=Off(Local), 1=Manual Only, 2=Semi-Auto(+Highlights), 3=Full Ecosystem
        public static ConfigEntry<bool> AiRoleAudience;          // AI Audience (live match danmaku, case/stream reactions)
        public static ConfigEntry<bool> AiRolePlayerVoice;       // AI Player Voice (talk show free chat, player reactions)
        public static ConfigEntry<bool> AiRolePressConference;   // AI Journalist (pre/post-match press conference & media verdict)
        public static ConfigEntry<bool> AiRoleBoard;             // AI Club Board (budget approval, trust evaluation, directives)
        public static ConfigEntry<int> AiMaxAutoCallsPerDay;     // Daily cap for automatic background AI calls (live match / case highlight)
        public static ConfigEntry<string> AiCustomClubLore;      // Optional club persona/lore appended to preset system prompts
        public static ConfigEntry<bool> EnableAiSocialInboxEmails; // Deliver AI-written news & netizen reactions to vanilla game Inbox (never sent when AI is off)

        // Dense calendar, double-match days, closed qualifiers, and withdrawals
        public static ConfigEntry<bool> EnableConcurrentOnlineEvents;
        public static ConfigEntry<int> MaxConcurrentOnlineTournaments;
        public static ConfigEntry<int> MaxTeamConcurrentOnline;
        public static ConfigEntry<bool> EnableOnlineDoubleMatchDay;
        public static ConfigEntry<bool> EnableClosedQualifiers;
        public static ConfigEntry<bool> EnableWithdrawalAndReplacement;

        public static void Bind(ConfigFile config)
        {
            DisablePageParking = config.Bind("Performance", "DisablePageParking", true,
                "Use normal shutdown except for ParkingExceptions. False restores native parking. Restart after changing.");
            ParkingExceptions = config.Bind("Performance", "ParkingExceptions", "SquadWindow",
                "Comma-separated native types allowed to park when the game permits. Empty disables all parking. Restart after changing. Options: SquadWindow, SquadStaffWindow, HomeWindow_rd2, InboxWindow, Player, ShopWindow_v2, Tournaments.");
            HideCareer3dBackground = config.Bind("Performance", "HideCareer3dBackground", true,
                "Suspend 3dBg on 2D career pages even when the global theme is disabled.");
            EnableGlobalUiOverhaul = config.Bind("Theme", "EnableGlobalUiOverhaul", true,
                "Overhaul the entire game UI into the modern deep purple-indigo style (backdrop, grouped sidebar, top bar, continue button, and vanilla pages/popups).");
            UiThemeBaseHex = config.Bind("Theme", "BaseHex", "10124A",
                "Base canvas hex color (RRGGBB). Default 10124A (Deep Royal Indigo). Other presets: 0D1032 (Midnight), 181928 (Graphite), 2C0E28 (Wine).");
            UiThemeAccentMode = config.Bind("Theme", "AccentMode", "Crimson",
                "Primary UI accent color source: Crimson (default), AutoClub (adapts to current club color), Indigo, Custom (uses CustomAccentHex).");
            UiThemeCustomAccentHex = config.Bind("Theme", "CustomAccentHex", "C9364E",
                "Custom accent hex color (RRGGBB) when AccentMode is Custom.");
            EnableVanillaPageReskin = config.Bind("Theme", "EnableVanillaPageReskin", true,
                "Automatically reskin vanilla dark-grey/green panels, cards, buttons, and popups across all screens into the deep purple-indigo palette.");

            EnableHltvMatchDetail = config.Bind("UI", "EnableHltvMatchDetail", true,
                "Render HLTV-style match detail inside the native full-content viewport when clicking matches.");
            EnableNativeSidebarEntry = config.Bind("UI", "EnableNativeSidebarEntry", true,
                "Include a native CSTV navigation entry in the left sidebar.");
            EnableHomeLiveStreamButton = config.Bind("UI", "EnableHomeLiveStreamButton", true,
                "Show a permanent live-stream button inside the Home scrim-invitation area.");
            HubHotkey = config.Bind("UI", "HubHotkey", KeyCode.F6,
                "Hotkey to toggle the native CSTV & Pro-Life Hub screen.");
            EnableDanmaku = config.Bind("Stream", "EnableDanmaku", true,
                "Show scrolling live danmaku bullets during stream sessions.");
            EnableInMatchDanmaku = config.Bind("Stream", "EnableInMatchDanmaku", true,
                "Show a click-through live danmaku and viewer overlay during 3D match simulation.");
            EnablePreMatchStance = config.Bind("Life", "EnablePreMatchStance", true,
                "Settle pre-match trash talk / humble / meme stances after official matches.");
            EnableEntertainmentActivities = config.Bind("Life", "EnableEntertainmentActivities", true,
                "Enable streaming, case opening, showmatches, charity matches, 1v1 duels, and documentaries.");

            TalkAiBaseUrl = config.Bind("TalkAI", "BaseUrl", "",
                "OpenAI-compatible Chat Completions Base URL (e.g. https://api.openai.com/v1 or http://127.0.0.1:11434/v1). Leave empty for built-in local simulation.");
            TalkAiApiKey = config.Bind("TalkAI", "ApiKey", "",
                "API Key for AI ecosystem endpoints (optional for local Ollama/LM Studio).");
            TalkAiModel = config.Bind("TalkAI", "Model", "gpt-4o-mini",
                "Model name for AI ecosystem calls (e.g. gpt-4o-mini, deepseek-chat, qwen2.5).");
            TalkAiSystemPrompt = config.Bind("TalkAI", "SystemPrompt",
                "你是一名正在开播的 CS2 职业选手，请用接地气、幽默真实的中文直播间口吻回复水友弹幕或话题（2-4 句话，可带轻微电竞梗，不打破沉浸感）。",
                "Optional custom persona override for Talk Show AI.");

            AiImmersionLevel = config.Bind("AIEcosystem", "ImmersionLevel", 1,
                "AI integration depth: 0=Off(Local Simulation Only), 1=Manual Core(Talk/Press/Board on click), 2=Semi-Auto(+Live Match & Case Highlight Danmaku), 3=Full Ecosystem.");
            AiRoleAudience = config.Bind("AIEcosystem", "RoleAudience", true,
                "Allow AI to act as live audience/community (in-match danmaku, case opening & stream reactions).");
            AiRolePlayerVoice = config.Bind("AIEcosystem", "RolePlayerVoice", true,
                "Allow AI to act as roster players (talk show free chat & player commentary).");
            AiRolePressConference = config.Bind("AIEcosystem", "RolePressConference", true,
                "Allow AI to act as esports journalists during pre-match and post-match press conferences.");
            AiRoleBoard = config.Bind("AIEcosystem", "RoleBoard", true,
                "Allow AI to act as the club Board of Directors for budget pitches, performance reviews, and directives.");
            AiMaxAutoCallsPerDay = config.Bind("AIEcosystem", "MaxAutoCallsPerDay", 16,
                "Maximum automatic background AI calls per real-world day (protects API quota during live matches).");
            AiCustomClubLore = config.Bind("AIEcosystem", "CustomClubLore", "",
                "Optional extra club background/tone injected into all Consequence-First preset system prompts.");
            EnableAiSocialInboxEmails = config.Bind("AIEcosystem", "EnableAiSocialInboxEmails", true,
                "When AI is connected and generates a report, deliver an AI-written news/social digest email into the game's native Inbox (never sent when AI is disabled).");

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

            // Migrate any legacy plaintext or v1 obfuscated API key to authenticated obf:v2: format on startup.
            MigrateApiKeyOnStartup();
        }

        public static bool TryGetPlainTalkAiApiKey(out string plainKey, out bool needsReentry)
        {
            plainKey = "";
            needsReentry = false;
            string raw = (TalkAiApiKey?.Value ?? "").Trim();
            if (string.IsNullOrEmpty(raw))
            {
                ApiKeyNeedsReentry = false;
                return true;
            }

            if (raw.StartsWith(ObfPrefixV2, StringComparison.Ordinal))
            {
                if (TryUnobfuscateV2(raw, out plainKey))
                {
                    ApiKeyNeedsReentry = false;
                    return true;
                }
                ApiKeyNeedsReentry = true;
                needsReentry = true;
                plainKey = "";
                return false;
            }

            if (raw.StartsWith(ObfPrefixV1, StringComparison.Ordinal))
            {
                if (TryUnobfuscateV1Strict(raw, out plainKey))
                {
                    // Upgrade verified v1 secret to authenticated v2 transparently.
                    TalkAiApiKey.Value = ObfuscateSecretV2(plainKey);
                    ApiKeyNeedsReentry = false;
                    return true;
                }
                ApiKeyNeedsReentry = true;
                needsReentry = true;
                plainKey = "";
                return false;
            }

            // Plaintext pasted manually into .cfg -> migrate to obf:v2:
            SetTalkAiApiKey(raw);
            plainKey = raw;
            ApiKeyNeedsReentry = false;
            return true;
        }

        public static string GetPlainTalkAiApiKey()
        {
            return TryGetPlainTalkAiApiKey(out string plain, out _) ? plain : "";
        }

        public static void SetTalkAiApiKey(string plainOrObf)
        {
            if (TalkAiApiKey == null) return;
            string trimmed = (plainOrObf ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                TalkAiApiKey.Value = "";
                ApiKeyNeedsReentry = false;
                return;
            }

            if (trimmed.StartsWith(ObfPrefixV2, StringComparison.Ordinal))
            {
                TalkAiApiKey.Value = trimmed;
                ApiKeyNeedsReentry = !TryUnobfuscateV2(trimmed, out _);
                return;
            }

            TalkAiApiKey.Value = ObfuscateSecretV2(trimmed);
            ApiKeyNeedsReentry = false;
        }

        private static void MigrateApiKeyOnStartup()
        {
            try
            {
                TryGetPlainTalkAiApiKey(out _, out bool mismatch);
                if (mismatch)
                {
                    MatchCenterPlugin.LogSource?.LogWarning(
                        "[HullMatchCenter] Stored TalkAI ApiKey failed environment integrity check (machine/username changed); keeping stored value untouched until user re-enters key.");
                }
            }
            catch { }
        }

        private static byte[] GetMachineSeedBytes(string domain) =>
            Encoding.UTF8.GetBytes($"{Environment.MachineName}|{Environment.UserName}|{domain}");

        private static byte[] DeriveKeyStream(byte[] nonce, int length, string domain)
        {
            byte[] machineSeed = GetMachineSeedBytes(domain);
            byte[] stream = new byte[length];
            int offset = 0;
            uint counter = 0;
            using var sha = SHA256.Create();
            while (offset < length)
            {
                byte[] input = new byte[machineSeed.Length + nonce.Length + 4];
                Buffer.BlockCopy(machineSeed, 0, input, 0, machineSeed.Length);
                Buffer.BlockCopy(nonce, 0, input, machineSeed.Length, nonce.Length);
                input[input.Length - 4] = (byte)(counter & 0xFF);
                input[input.Length - 3] = (byte)((counter >> 8) & 0xFF);
                input[input.Length - 2] = (byte)((counter >> 16) & 0xFF);
                input[input.Length - 1] = (byte)((counter >> 24) & 0xFF);
                byte[] block = sha.ComputeHash(input);
                int take = Math.Min(block.Length, length - offset);
                Buffer.BlockCopy(block, 0, stream, offset, take);
                offset += take;
                counter++;
            }
            return stream;
        }

        private static byte[] ComputeMac8(byte[] nonce, byte[] cipher)
        {
            byte[] macKey;
            using (var sha = SHA256.Create())
                macKey = sha.ComputeHash(GetMachineSeedBytes("EM2026_HullMatchCenter_v2_MAC"));
            byte[] payload = new byte[nonce.Length + cipher.Length];
            Buffer.BlockCopy(nonce, 0, payload, 0, nonce.Length);
            Buffer.BlockCopy(cipher, 0, payload, nonce.Length, cipher.Length);
            using var hmac = new HMACSHA256(macKey);
            byte[] full = hmac.ComputeHash(payload);
            byte[] tag = new byte[8];
            Buffer.BlockCopy(full, 0, tag, 0, 8);
            return tag;
        }

        private static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        private static string ObfuscateSecretV2(string plain)
        {
            byte[] data = Encoding.UTF8.GetBytes(plain);
            byte[] nonce = new byte[8];
            RandomNumberGenerator.Fill(nonce);
            byte[] stream = DeriveKeyStream(nonce, data.Length, "EM2026_HullMatchCenter_v2_ENC");
            byte[] cipher = new byte[data.Length];
            for (int i = 0; i < data.Length; i++)
                cipher[i] = (byte)(data[i] ^ stream[i]);

            byte[] mac = ComputeMac8(nonce, cipher);
            byte[] output = new byte[8 + 8 + cipher.Length];
            Buffer.BlockCopy(nonce, 0, output, 0, 8);
            Buffer.BlockCopy(mac, 0, output, 8, 8);
            Buffer.BlockCopy(cipher, 0, output, 16, cipher.Length);
            return ObfPrefixV2 + Convert.ToBase64String(output);
        }

        private static bool TryUnobfuscateV2(string obf, out string plain)
        {
            plain = "";
            try
            {
                byte[] raw = Convert.FromBase64String(obf.Substring(ObfPrefixV2.Length));
                if (raw.Length <= 16) return false;
                byte[] nonce = new byte[8];
                byte[] storedMac = new byte[8];
                int len = raw.Length - 16;
                byte[] cipher = new byte[len];
                Buffer.BlockCopy(raw, 0, nonce, 0, 8);
                Buffer.BlockCopy(raw, 8, storedMac, 0, 8);
                Buffer.BlockCopy(raw, 16, cipher, 0, len);

                byte[] expectedMac = ComputeMac8(nonce, cipher);
                if (!FixedTimeEquals(storedMac, expectedMac))
                    return false;

                byte[] stream = DeriveKeyStream(nonce, len, "EM2026_HullMatchCenter_v2_ENC");
                byte[] data = new byte[len];
                for (int i = 0; i < len; i++)
                    data[i] = (byte)(cipher[i] ^ stream[i]);
                plain = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(data);
                return true;
            }
            catch
            {
                plain = "";
                return false;
            }
        }

        private static bool TryUnobfuscateV1Strict(string obf, out string plain)
        {
            plain = "";
            try
            {
                byte[] raw = Convert.FromBase64String(obf.Substring(ObfPrefixV1.Length));
                if (raw.Length <= 8) return false;
                byte[] nonce = new byte[8];
                Buffer.BlockCopy(raw, 0, nonce, 0, 8);
                int len = raw.Length - 8;
                byte[] stream = DeriveKeyStream(nonce, len, "EM2026_HullMatchCenter_v1");
                byte[] data = new byte[len];
                for (int i = 0; i < len; i++)
                    data[i] = (byte)(raw[8 + i] ^ stream[i]);

                string decoded = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(data);
                // Legacy v1 had no MAC: reject control characters or non-ASCII garbage produced by wrong machine/username.
                for (int i = 0; i < decoded.Length; i++)
                {
                    char c = decoded[i];
                    if (c < 0x21 || c > 0x7E) return false;
                }
                plain = decoded;
                return decoded.Length > 0;
            }
            catch
            {
                plain = "";
                return false;
            }
        }
    }
}
