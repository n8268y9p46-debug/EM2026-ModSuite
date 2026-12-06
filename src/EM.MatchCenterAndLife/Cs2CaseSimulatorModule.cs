using System;
using System.Collections.Generic;
using UnityEngine;

namespace EM.MatchCenterAndLife
{
    internal enum Cs2Rarity
    {
        MilSpec = 0,     // 军规蓝 79.92%
        Restricted = 1,  // 受限紫 15.98%
        Classified = 2,  // 保密粉 3.20%
        Covert = 3,      // 隐秘红 0.64%
        Gold = 4         // ★ 极其罕见金 0.26%
    }

    internal enum WeaponShape
    {
        RifleAk,
        RifleM4,
        SniperAwp,
        PistolDeagle,
        PistolUsp,
        SmgMp9,
        KnifeKarambit,
        KnifeButterfly,
        KnifeKukri,
        Gloves
    }

    internal sealed class Cs2SkinDef
    {
        public string Id;
        public string WeaponName;
        public string SkinName;
        public Cs2Rarity Rarity;
        public WeaponShape Shape;
        public Color PrimaryColor;
        public Color SecondaryColor;
        public Color AccentColor;
        public int BasePriceUsd;
    }

    internal sealed class Cs2CaseDef
    {
        public string Id;
        public string Name;
        public string Subtitle;
        public int KeyCostUsd;
        public Color AccentColor;
        public Cs2SkinDef[] Pool;
    }

    internal sealed class Cs2UnboxResult
    {
        public Cs2CaseDef CaseDef;
        public Cs2SkinDef Skin;
        public bool IsStatTrak;
        public float FloatValue;
        public string WearLabel;
        public int MarketValueUsd;
        public int NetProfitUsd;
        public int PrGain;
        public int ViewerPeak;
        public Cs2SkinDef[] ReelTiles;
        public int WinningTileIndex;
        public List<(string Text, Color Color)> Danmaku = new();
    }

    /// <summary>
    /// Built-in CS2 Case Opening Simulator with authentic drop odds, wear floats, StatTrak,
    /// 6 iconic CS2 cases, procedural 160x104 weapon/knife/glove skin artwork, and 52-tile roulette reels.
    /// </summary>
    internal static class Cs2CaseSimulatorModule
    {
        public const int ReelTileCount = 52;
        public const int WinningSlot = 42;

        private static readonly System.Random _rng = new();
        private static readonly Dictionary<string, Texture2D> _skinTexCache = new(StringComparer.OrdinalIgnoreCase);

        public static int SessionOpenedCount { get; private set; }
        public static int SessionSpentUsd { get; private set; }
        public static int SessionValueUsd { get; private set; }
        public static int SessionLiveViewers { get; private set; } = 12800;
        public static int SessionGiftBonusUsd { get; private set; }
        public static int SessionHypePercent { get; private set; } = 52;
        public static readonly List<Cs2UnboxResult> RecentHighlights = new();
        public static readonly List<(string Author, string Message, Color Color)> LiveAudienceFeed = new();

        public static void ResetSessionState()
        {
            SessionOpenedCount = 0;
            SessionSpentUsd = 0;
            SessionValueUsd = 0;
            SessionLiveViewers = 12800;
            SessionGiftBonusUsd = 0;
            SessionHypePercent = 52;
            RecentHighlights.Clear();
            LiveAudienceFeed.Clear();
        }

        public static void PushAudienceChat(string author, string message, Color color)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            LiveAudienceFeed.Insert(0, (author ?? "水友", AiEcosystemEngine.StripUnsupportedSymbols(message), color));
            if (LiveAudienceFeed.Count > 24)
                LiveAudienceFeed.RemoveAt(LiveAudienceFeed.Count - 1);
        }

        public static readonly Cs2CaseDef[] Cases =
        {
            new()
            {
                Id = "kilowatt",
                Name = "千瓦武器箱",
                Subtitle = "Kilowatt · 廓尔喀刀 / 继承 / 镀铬大炮",
                KeyCostUsd = 3,
                AccentColor = new Color(0.24f, 0.72f, 0.96f, 1f),
                Pool = new[]
                {
                    Skin("kw_kukri_fade", "★ 廓尔喀刀", "渐变之色", Cs2Rarity.Gold, WeaponShape.KnifeKukri, Hex("F59E0B"), Hex("EC4899"), Hex("7C3AED"), 1180),
                    Skin("kw_kukri_slaughter", "★ 廓尔喀刀", "屠夫", Cs2Rarity.Gold, WeaponShape.KnifeKukri, Hex("B91C1C"), Hex("EF4444"), Hex("FCA5A5"), 780),
                    Skin("kw_ak_inh", "AK-47", "继承", Cs2Rarity.Covert, WeaponShape.RifleAk, Hex("E2E8F0"), Hex("2563EB"), Hex("F59E0B"), 215),
                    Skin("kw_awp_chrome", "AWP", "镀铬大炮", Cs2Rarity.Covert, WeaponShape.SniperAwp, Hex("94A3B8"), Hex("7C3AED"), Hex("EC4899"), 165),
                    Skin("kw_m4_lotus", "M4A1-S", "黑莲花", Cs2Rarity.Classified, WeaponShape.RifleM4, Hex("1E1B4B"), Hex("6366F1"), Hex("A855F7"), 46),
                    Skin("kw_usp_jaw", "USP-S", "颚骨破坏者", Cs2Rarity.Classified, WeaponShape.PistolUsp, Hex("FACC15"), Hex("1E293B"), Hex("EF4444"), 34),
                    Skin("kw_glock_block", "Glock-18", "积木-18", Cs2Rarity.Restricted, WeaponShape.PistolUsp, Hex("EF4444"), Hex("3B82F6"), Hex("FACC15"), 11),
                    Skin("kw_m4_etch", "M4A4", "蚀刻领主", Cs2Rarity.Restricted, WeaponShape.RifleM4, Hex("334155"), Hex("38BDF8"), Hex("94A3B8"), 9),
                    Skin("kw_deag_blue", "沙漠之鹰", "浅蓝涂装", Cs2Rarity.MilSpec, WeaponShape.PistolDeagle, Hex("1E3A8A"), Hex("60A5FA"), Hex("CBD5E1"), 2),
                    Skin("kw_mp9_dark", "MP9", "暗夜潜行", Cs2Rarity.MilSpec, WeaponShape.SmgMp9, Hex("1F2937"), Hex("4B5563"), Hex("9CA3AF"), 1)
                }
            },
            new()
            {
                Id = "brokenfang",
                Name = "狂牙武器箱",
                Subtitle = "Broken Fang · 运动手套 / 印花集",
                KeyCostUsd = 6,
                AccentColor = new Color(0.92f, 0.36f, 0.44f, 1f),
                Pool = new[]
                {
                    Skin("bf_glove_snow", "★ 运动手套", "雪豹", Cs2Rarity.Gold, WeaponShape.Gloves, Hex("F1F5F9"), Hex("94A3B8"), Hex("1E293B"), 1420),
                    Skin("bf_glove_sling", "★ 运动手套", "弹弓", Cs2Rarity.Gold, WeaponShape.Gloves, Hex("DC2626"), Hex("F8FAFC"), Hex("475569"), 1650),
                    Skin("bf_m4_print", "M4A1-S", "印花集", Cs2Rarity.Covert, WeaponShape.RifleM4, Hex("F8FAFC"), Hex("E2E8F0"), Hex("EC4899"), 385),
                    Skin("bf_glock_neo", "Glock-18", "黑色魅影", Cs2Rarity.Covert, WeaponShape.PistolUsp, Hex("1E1B4B"), Hex("EC4899"), Hex("38BDF8"), 78),
                    Skin("bf_m4_cyber", "M4A4", "赛博安全", Cs2Rarity.Classified, WeaponShape.RifleM4, Hex("0F172A"), Hex("F43F5E"), Hex("06B6D4"), 42),
                    Skin("bf_usp_monster", "USP-S", "怪兽混搭", Cs2Rarity.Classified, WeaponShape.PistolUsp, Hex("10B981"), Hex("8B5CF6"), Hex("FACC15"), 36),
                    Skin("bf_awp_exo", "AWP", "外骨骼", Cs2Rarity.Restricted, WeaponShape.SniperAwp, Hex("475569"), Hex("94A3B8"), Hex("CBD5E1"), 12),
                    Skin("bf_deag_mech", "沙漠之鹰", "机械工业", Cs2Rarity.Restricted, WeaponShape.PistolDeagle, Hex("E2E8F0"), Hex("1E293B"), Hex("EF4444"), 9),
                    Skin("bf_ak_slate", "AK-47", "工业深灰", Cs2Rarity.MilSpec, WeaponShape.RifleAk, Hex("334155"), Hex("475569"), Hex("64748B"), 2),
                    Skin("bf_mp9_sand", "MP9", "沙尘战术", Cs2Rarity.MilSpec, WeaponShape.SmgMp9, Hex("78716C"), Hex("57534E"), Hex("A8A29E"), 1)
                }
            },
            new()
            {
                Id = "dreams",
                Name = "梦魇武器箱",
                Subtitle = "Dreams & Nightmares · 蝴蝶刀绿宝石",
                KeyCostUsd = 4,
                AccentColor = new Color(0.16f, 0.82f, 0.56f, 1f),
                Pool = new[]
                {
                    Skin("dn_bfk_emerald", "★ 蝴蝶刀", "伽玛多普勒 (绿宝石)", Cs2Rarity.Gold, WeaponShape.KnifeButterfly, Hex("059669"), Hex("34D399"), Hex("A7F3D0"), 8800),
                    Skin("dn_bfk_lore", "★ 蝴蝶刀", "传说", Cs2Rarity.Gold, WeaponShape.KnifeButterfly, Hex("CA8A04"), Hex("FACC15"), Hex("14532D"), 1950),
                    Skin("dn_ak_nightwish", "AK-47", "夜愿", Cs2Rarity.Covert, WeaponShape.RifleAk, Hex("312E81"), Hex("EC4899"), Hex("22D3EE"), 118),
                    Skin("dn_mp9_star", "MP9", "星光保护者", Cs2Rarity.Covert, WeaponShape.SmgMp9, Hex("F8FAFC"), Hex("F59E0B"), Hex("38BDF8"), 48),
                    Skin("dn_m4_abyss", "M4A1-S", "深海复仇者", Cs2Rarity.Classified, WeaponShape.RifleM4, Hex("1E3A8A"), Hex("60A5FA"), Hex("F43F5E"), 28),
                    Skin("dn_usp_ticket", "USP-S", "地狱门票", Cs2Rarity.Classified, WeaponShape.PistolUsp, Hex("18181B"), Hex("F8FAFC"), Hex("EF4444"), 18),
                    Skin("dn_deag_ocean", "沙漠之鹰", "深蓝梦境", Cs2Rarity.Restricted, WeaponShape.PistolDeagle, Hex("1D4ED8"), Hex("38BDF8"), Hex("818CF8"), 8),
                    Skin("dn_awp_dream", "AWP", "迷雾行者", Cs2Rarity.Restricted, WeaponShape.SniperAwp, Hex("4C1D95"), Hex("A78BFA"), Hex("C4B5FD"), 10),
                    Skin("dn_ak_cobalt", "AK-47", "钴蓝夜袭", Cs2Rarity.MilSpec, WeaponShape.RifleAk, Hex("1E3A8A"), Hex("3B82F6"), Hex("1E293B"), 2),
                    Skin("dn_mp9_night", "MP9", "幽暗织网", Cs2Rarity.MilSpec, WeaponShape.SmgMp9, Hex("1E293B"), Hex("475569"), Hex("64748B"), 1)
                }
            },
            new()
            {
                Id = "clutch",
                Name = "命悬一线武器箱",
                Subtitle = "Clutch · 迈阿密风云手套 / 黑色魅影",
                KeyCostUsd = 4,
                AccentColor = new Color(0.92f, 0.28f, 0.68f, 1f),
                Pool = new[]
                {
                    Skin("cl_glove_vice", "★ 运动手套", "迈阿密风云 (Vice)", Cs2Rarity.Gold, WeaponShape.Gloves, Hex("EC4899"), Hex("06B6D4"), Hex("F472B6"), 3200),
                    Skin("cl_glove_amp", "★ 运动手套", "双栖", Cs2Rarity.Gold, WeaponShape.Gloves, Hex("0284C7"), Hex("38BDF8"), Hex("F8FAFC"), 1480),
                    Skin("cl_m4_neo", "M4A4", "黑色魅影", Cs2Rarity.Covert, WeaponShape.RifleM4, Hex("1E1B4B"), Hex("E879F9"), Hex("38BDF8"), 135),
                    Skin("cl_mp7_blood", "MP7", "血腥运动", Cs2Rarity.Covert, WeaponShape.SmgMp9, Hex("DC2626"), Hex("F8FAFC"), Hex("1E293B"), 52),
                    Skin("cl_usp_cortex", "USP-S", "脑洞大开", Cs2Rarity.Classified, WeaponShape.PistolUsp, Hex("334155"), Hex("F472B6"), Hex("E2E8F0"), 24),
                    Skin("cl_awp_mortis", "AWP", "死神", Cs2Rarity.Classified, WeaponShape.SniperAwp, Hex("78350F"), Hex("D97706"), Hex("1C1917"), 19),
                    Skin("cl_glock_moon", "Glock-18", "城里的月光", Cs2Rarity.Restricted, WeaponShape.PistolUsp, Hex("312E81"), Hex("A855F7"), Hex("38BDF8"), 7),
                    Skin("cl_deag_oxide", "沙漠之鹰", "铁锈烈焰", Cs2Rarity.Restricted, WeaponShape.PistolDeagle, Hex("7C2D12"), Hex("EA580C"), Hex("FDE047"), 5),
                    Skin("cl_m4_urban", "M4A1-S", "都市迷彩", Cs2Rarity.MilSpec, WeaponShape.RifleM4, Hex("475569"), Hex("64748B"), Hex("94A3B8"), 2),
                    Skin("cl_ak_grit", "AK-47", "沙砾战损", Cs2Rarity.MilSpec, WeaponShape.RifleAk, Hex("57534E"), Hex("78716C"), Hex("A8A29E"), 1)
                }
            },
            new()
            {
                Id = "revolution",
                Name = "变革武器箱",
                Subtitle = "Revolution · 一发入魂 / 活色生香 / 渐变手套",
                KeyCostUsd = 3,
                AccentColor = new Color(0.96f, 0.56f, 0.16f, 1f),
                Pool = new[]
                {
                    Skin("rv_glove_marble", "★ 专业手套", "渐变大理石", Cs2Rarity.Gold, WeaponShape.Gloves, Hex("EF4444"), Hex("FACC15"), Hex("2563EB"), 1550),
                    Skin("rv_karambit_fade", "★ 爪子刀", "渐变之色", Cs2Rarity.Gold, WeaponShape.KnifeKarambit, Hex("EC4899"), Hex("A855F7"), Hex("F59E0B"), 2950),
                    Skin("rv_m4_temu", "M4A4", "活色生香", Cs2Rarity.Covert, WeaponShape.RifleM4, Hex("F43F5E"), Hex("38BDF8"), Hex("F8FAFC"), 265),
                    Skin("rv_ak_headshot", "AK-47", "一发入魂", Cs2Rarity.Covert, WeaponShape.RifleAk, Hex("F8FAFC"), Hex("F43F5E"), Hex("FACC15"), 155),
                    Skin("rv_awp_duality", "AWP", "二西莫夫·双生", Cs2Rarity.Classified, WeaponShape.SniperAwp, Hex("DC2626"), Hex("F59E0B"), Hex("1E293B"), 34),
                    Skin("rv_glock_umbral", "Glock-18", "影兔", Cs2Rarity.Classified, WeaponShape.PistolUsp, Hex("4C1D95"), Hex("EC4899"), Hex("F8FAFC"), 21),
                    Skin("rv_m4_emph", "M4A1-S", "炽烈之炎", Cs2Rarity.Restricted, WeaponShape.RifleM4, Hex("EA580C"), Hex("FACC15"), Hex("1E293B"), 11),
                    Skin("rv_deag_rebel", "沙漠之鹰", "反叛街头", Cs2Rarity.Restricted, WeaponShape.PistolDeagle, Hex("2563EB"), Hex("F43F5E"), Hex("F8FAFC"), 8),
                    Skin("rv_mp9_feather", "MP9", "羽量突击", Cs2Rarity.MilSpec, WeaponShape.SmgMp9, Hex("334155"), Hex("64748B"), Hex("CBD5E1"), 2),
                    Skin("rv_usp_slate", "USP-S", "冷铁战术", Cs2Rarity.MilSpec, WeaponShape.PistolUsp, Hex("1F2937"), Hex("4B5563"), Hex("9CA3AF"), 1)
                }
            },
            new()
            {
                Id = "cobble",
                Name = "古堡激战纪念包",
                Subtitle = "Cobblestone · AWP 巨龙传说 (高价豪赌)",
                KeyCostUsd = 18,
                AccentColor = new Color(0.96f, 0.75f, 0.22f, 1f),
                Pool = new[]
                {
                    Skin("cb_awp_dlore", "★ AWP", "巨龙传说 (Dragon Lore)", Cs2Rarity.Gold, WeaponShape.SniperAwp, Hex("CA8A04"), Hex("FACC15"), Hex("B91C1C"), 12800),
                    Skin("cb_m4_knight", "M4A1-S", "骑士 (Knight)", Cs2Rarity.Covert, WeaponShape.RifleM4, Hex("18181B"), Hex("D97706"), Hex("FDE047"), 2100),
                    Skin("cb_deag_hand", "沙漠之鹰", "掌炮", Cs2Rarity.Classified, WeaponShape.PistolDeagle, Hex("78716C"), Hex("D6D3D1"), Hex("F59E0B"), 420),
                    Skin("cb_m4_chalice", "M4A1-S", "圣杯", Cs2Rarity.Restricted, WeaponShape.RifleM4, Hex("92400E"), Hex("F59E0B"), Hex("FDE68A"), 145),
                    Skin("cb_usp_royal", "USP-S", "皇家蓝", Cs2Rarity.Restricted, WeaponShape.PistolUsp, Hex("1D4ED8"), Hex("3B82F6"), Hex("93C5FD"), 38),
                    Skin("cb_ak_stone", "AK-47", "古堡石纹", Cs2Rarity.MilSpec, WeaponShape.RifleAk, Hex("57534E"), Hex("78716C"), Hex("A8A29E"), 6),
                    Skin("cb_mp9_storm", "MP9", "风暴古堡", Cs2Rarity.MilSpec, WeaponShape.SmgMp9, Hex("475569"), Hex("64748B"), Hex("94A3B8"), 3)
                }
            }
        };

        public static Color RarityColor(Cs2Rarity r) => r switch
        {
            Cs2Rarity.Gold => new Color(0.95f, 0.72f, 0.16f, 1f),       // #F2B829 金
            Cs2Rarity.Covert => new Color(0.92f, 0.28f, 0.30f, 1f),     // #EB474D 红
            Cs2Rarity.Classified => new Color(0.83f, 0.18f, 0.90f, 1f), // #D42EE6 粉
            Cs2Rarity.Restricted => new Color(0.54f, 0.29f, 0.96f, 1f), // #8A4AF5 紫
            _ => new Color(0.30f, 0.44f, 0.98f, 1f)                     // #4D70FA 蓝
        };

        public static string RarityName(Cs2Rarity r) => r switch
        {
            Cs2Rarity.Gold => "★ 极其罕见特殊物品",
            Cs2Rarity.Covert => "隐秘级 (红)",
            Cs2Rarity.Classified => "保密级 (粉)",
            Cs2Rarity.Restricted => "受限级 (紫)",
            _ => "军规级 (蓝)"
        };

        public static Cs2UnboxResult RollAndSettle(Cs2CaseDef caseDef, string hostNick, bool settleToCareer = true)
        {
            caseDef ??= Cases[0];

            var winner = RollSkin(caseDef, boostOdds: false);
            bool statTrak = caseDef.Id != "cobble" && _rng.NextDouble() < 0.10;
            float wear = RollWearFloat();
            string wearLabel = FormatWearLabel(wear);

            float wearMult = wear < 0.07f ? 1.55f : wear < 0.15f ? 1.18f : wear < 0.38f ? 0.86f : wear < 0.45f ? 0.68f : 0.56f;
            float stMult = statTrak ? 1.65f : 1.0f;
            int marketValue = Math.Max(1, Mathf.RoundToInt(winner.BasePriceUsd * wearMult * stMult * (0.90f + (float)_rng.NextDouble() * 0.22f)));
            int profit = marketValue - caseDef.KeyCostUsd;

            // Build 52-tile roulette reel with winner locked at slot 42 and realistic near-miss tension
            var tiles = new Cs2SkinDef[ReelTileCount];
            for (int i = 0; i < ReelTileCount; i++)
            {
                if (i == WinningSlot)
                {
                    tiles[i] = winner;
                }
                else if ((i == WinningSlot - 1 || i == WinningSlot + 1) && _rng.NextDouble() < 0.28)
                {
                    // Dramatic CS2 near-miss Red/Gold right beside the needle!
                    tiles[i] = PickByMinRarity(caseDef, Cs2Rarity.Covert);
                }
                else
                {
                    tiles[i] = RollSkin(caseDef, boostOdds: true);
                }
            }

            int prGain = winner.Rarity switch
            {
                Cs2Rarity.Gold => 18,
                Cs2Rarity.Covert => 8,
                Cs2Rarity.Classified => 4,
                Cs2Rarity.Restricted => 2,
                _ => 1
            };

            int viewers = (winner.Rarity switch
            {
                Cs2Rarity.Gold => 58000,
                Cs2Rarity.Covert => 34000,
                Cs2Rarity.Classified => 21000,
                Cs2Rarity.Restricted => 15200,
                _ => 11800
            }) + _rng.Next(1800, 9600);

            int giftBonus = winner.Rarity switch
            {
                Cs2Rarity.Gold => _rng.Next(900, 2400),
                Cs2Rarity.Covert => _rng.Next(260, 720),
                Cs2Rarity.Classified => _rng.Next(80, 240),
                _ => _rng.Next(15, 70)
            };

            SessionLiveViewers = viewers;
            SessionGiftBonusUsd += giftBonus;
            SessionHypePercent = Math.Clamp(
                SessionHypePercent + (winner.Rarity >= Cs2Rarity.Classified ? 18 : (winner.Rarity == Cs2Rarity.Restricted ? 6 : -3)),
                32, 100);

            var res = new Cs2UnboxResult
            {
                CaseDef = caseDef,
                Skin = winner,
                IsStatTrak = statTrak,
                FloatValue = wear,
                WearLabel = wearLabel,
                MarketValueUsd = marketValue,
                NetProfitUsd = profit,
                PrGain = prGain,
                ViewerPeak = viewers,
                ReelTiles = tiles,
                WinningTileIndex = WinningSlot
            };

            BuildCaseDanmaku(res, hostNick);

            // Populate persistent live audience chat & gift reaction feed
            bool nearMiss = (tiles[WinningSlot - 1]?.Rarity >= Cs2Rarity.Covert || tiles[WinningSlot + 1]?.Rarity >= Cs2Rarity.Covert)
                            && winner.Rarity < Cs2Rarity.Covert;
            if (nearMiss)
                PushAudienceChat("弹幕·心脏骤停", "刚才紧挨着指针滑过一把大红/金！差半毫米就逆天改命了！！", UiTheme.Gold);

            string[] chatNames = { "水友·老油条", "舰长·开箱王", "完美路人", "CS2饰品哥", "吃瓜群众", "大地球粉丝" };
            for (int i = 0; i < Math.Min(3, res.Danmaku.Count); i++)
                PushAudienceChat(chatNames[_rng.Next(chatNames.Length)], res.Danmaku[i].Text, res.Danmaku[i].Color);

            if (giftBonus >= 80)
                PushAudienceChat("礼物播报", $"水友狂刷超级火箭助力开箱！直播间打赏 +${giftBonus:N0}", UiTheme.WinGreen);

            SessionOpenedCount++;
            SessionSpentUsd += caseDef.KeyCostUsd;
            SessionValueUsd += marketValue;
            LifeStateStore.Current.TotalCasesOpened++;
            if (winner.Rarity == Cs2Rarity.Gold) LifeStateStore.Current.TotalGoldDrops++;

            if (winner.Rarity >= Cs2Rarity.Classified || RecentHighlights.Count < 8)
            {
                RecentHighlights.Insert(0, res);
                if (RecentHighlights.Count > 16) RecentHighlights.RemoveAt(RecentHighlights.Count - 1);
            }

            if (settleToCareer)
                SettleCareerRewards(res, hostNick, giftBonus);

            return res;
        }

        public static void TryRequestAiCaseReaction(Cs2UnboxResult res, string hostNick, Action<List<(string Text, Color Color)>> onBullets)
        {
            if (res == null || res.Skin.Rarity < Cs2Rarity.Covert) return;
            if (!AiEcosystemEngine.CanUseAi(AiRole.Audience, isAutoTrigger: true)) return;

            string st = res.IsStatTrak ? "StatTrak暗金 " : "";
            string ctx = AiEcosystemEngine.BuildLiveClubContextSnapshot();
            string scenario =
                $"直播开箱高光瞬间！选手 {hostNick} 在直播间开【{res.CaseDef.Name}】居然一发出货了：" +
                $"{RarityName(res.Skin.Rarity)} {st}{res.Skin.WeaponName} | {res.Skin.SkinName}（{res.WearLabel}，磨损 {res.FloatValue:0.0000}，估值 ${res.MarketValueUsd:N0}）！\n" +
                $"请先决定这场出货触发的观众热度/打赏/PR后果，再生成 5 条炸裂的实时中文观众弹幕！";

            AiEcosystemEngine.RequestDecision(
                AiRole.Audience,
                isAutoTrigger: true,
                ctx,
                scenario,
                localFallbackFactory: null,
                onMainThreadResult: dec =>
                {
                    if (dec == null || !dec.IsAiGenerated) return;
                    AiEcosystemEngine.ApplyConsequences(dec, null, applyToWholeSquad: false);
                    SessionLiveViewers = Math.Clamp(SessionLiveViewers + dec.Consequences.ViewerDelta, 8000, 220000);
                    var list = new List<(string, Color)>();
                    for (int i = 0; i < dec.Narrative.Danmaku.Count; i++)
                    {
                        Color col = res.Skin.Rarity == Cs2Rarity.Gold ? UiTheme.Gold : UiTheme.AccentCyan;
                        PushAudienceChat("AI观众", dec.Narrative.Danmaku[i], col);
                        list.Add((dec.Narrative.Danmaku[i], col));
                    }
                    onBullets?.Invoke(list);
                });
        }

        private static void SettleCareerRewards(Cs2UnboxResult res, string hostNick, int giftBonus)
        {
            try
            {
                var team = GlobalValues.DataTeam;
                if (team != null)
                {
                    team.OperationalBudget += res.NetProfitUsd + giftBonus;
                    var players = ProLifeEngine.GetUserPlayers();
                    if (players.Count > 0)
                    {
                        var host = players.Find(p => string.Equals(p.Nick, hostNick, StringComparison.OrdinalIgnoreCase)) ?? players[0];
                        host.AddPrWithinCeiling(res.PrGain);
                    }
                }

                if (res.Skin.Rarity >= Cs2Rarity.Classified)
                {
                    string st = res.IsStatTrak ? "StatTrak " : "";
                    LifeStateStore.AppendLog("直播开箱",
                        $"({res.CaseDef.Name}) 出货 {st}{res.Skin.WeaponName} | {res.Skin.SkinName} ({res.WearLabel}) 估值 ${res.MarketValueUsd:N0} · 观众 {res.ViewerPeak:N0} · 打赏 +${giftBonus:N0} · PR +{res.PrGain}");
                }
            }
            catch { }
        }

        private static Cs2SkinDef RollSkin(Cs2CaseDef caseDef, bool boostOdds)
        {
            double roll = _rng.NextDouble();
            Cs2Rarity target;
            if (!boostOdds)
            {
                // Official CS2 case probabilities
                if (roll < 0.0026) target = Cs2Rarity.Gold;
                else if (roll < 0.0090) target = Cs2Rarity.Covert;
                else if (roll < 0.0410) target = Cs2Rarity.Classified;
                else if (roll < 0.2008) target = Cs2Rarity.Restricted;
                else target = Cs2Rarity.MilSpec;
            }
            else
            {
                // Visual reel filler has slightly more purple/pink/red flashes for authentic CS2 reel feel
                if (roll < 0.025) target = Cs2Rarity.Gold;
                else if (roll < 0.085) target = Cs2Rarity.Covert;
                else if (roll < 0.220) target = Cs2Rarity.Classified;
                else if (roll < 0.500) target = Cs2Rarity.Restricted;
                else target = Cs2Rarity.MilSpec;
            }

            var matching = new List<Cs2SkinDef>();
            for (int i = 0; i < caseDef.Pool.Length; i++)
                if (caseDef.Pool[i].Rarity == target) matching.Add(caseDef.Pool[i]);

            if (matching.Count > 0)
                return matching[_rng.Next(matching.Count)];

            return caseDef.Pool[_rng.Next(caseDef.Pool.Length)];
        }

        private static Cs2SkinDef PickByMinRarity(Cs2CaseDef caseDef, Cs2Rarity minRarity)
        {
            var list = new List<Cs2SkinDef>();
            for (int i = 0; i < caseDef.Pool.Length; i++)
                if (caseDef.Pool[i].Rarity >= minRarity) list.Add(caseDef.Pool[i]);
            return list.Count > 0 ? list[_rng.Next(list.Count)] : caseDef.Pool[0];
        }

        private static float RollWearFloat()
        {
            double r = _rng.NextDouble();
            if (r < 0.14) return (float)(0.002 + _rng.NextDouble() * 0.066);  // FN
            if (r < 0.38) return (float)(0.071 + _rng.NextDouble() * 0.078);  // MW
            if (r < 0.78) return (float)(0.151 + _rng.NextDouble() * 0.225);  // FT
            if (r < 0.90) return (float)(0.381 + _rng.NextDouble() * 0.068);  // WW
            return (float)(0.451 + _rng.NextDouble() * 0.480);                // BS
        }

        private static string FormatWearLabel(float f)
        {
            if (f < 0.07f) return "崭新出厂 (FN)";
            if (f < 0.15f) return "略有磨损 (MW)";
            if (f < 0.38f) return "久经沙场 (FT)";
            if (f < 0.45f) return "破损不堪 (WW)";
            return "战痕累累 (BS)";
        }

        private static void BuildCaseDanmaku(Cs2UnboxResult res, string hostNick)
        {
            string nick = string.IsNullOrWhiteSpace(hostNick) ? "主播" : hostNick;
            if (res.Skin.Rarity == Cs2Rarity.Gold)
            {
                res.Danmaku.Add(("卧槽！！！！出金了！！！！", UiTheme.Gold));
                res.Danmaku.Add(($"GOLD GOLD GOLD!! {res.Skin.WeaponName} | {res.Skin.SkinName}!!!", UiTheme.Gold));
                res.Danmaku.Add(($"欧皇附体！这把直接价值 ${res.MarketValueUsd:N0}！！", new Color(1f, 0.85f, 0.35f, 1f)));
                res.Danmaku.Add(($"{nick} 别打职业了，专职开箱主播吧哈哈哈", Color.white));
                res.Danmaku.Add(("666666666 录屏切片马上发 B 站！", UiTheme.AccentCyan));
                res.Danmaku.Add(("G胖连夜拔网线！！", UiTheme.LossRed));
            }
            else if (res.Skin.Rarity == Cs2Rarity.Covert)
            {
                res.Danmaku.Add(("出红了！！！隐秘级大货！！", UiTheme.LossRed));
                res.Danmaku.Add(($"{res.Skin.WeaponName} | {res.Skin.SkinName} 血赚！", UiTheme.Gold));
                res.Danmaku.Add(("这波回本还倒赚，继续继续！", Color.white));
                res.Danmaku.Add(("刚滑过那个金色差点心脏骤停", UiTheme.TextSecondary));
            }
            else if (res.Skin.Rarity == Cs2Rarity.Classified)
            {
                res.Danmaku.Add(("出粉了！还可以还可以！", new Color(0.92f, 0.42f, 0.98f, 1f)));
                res.Danmaku.Add(($"{nick} 手气回暖了，下一发必金！", Color.white));
                res.Danmaku.Add(("至少不是蓝天白云哈哈哈", UiTheme.TextSecondary));
            }
            else if (res.Skin.Rarity == Cs2Rarity.Restricted)
            {
                res.Danmaku.Add(("受限紫，小回一口血", new Color(0.68f, 0.52f, 0.98f, 1f)));
                res.Danmaku.Add(("刚才是不是擦肩而过一把红？", UiTheme.TextSecondary));
                res.Danmaku.Add(("下一发！下一发必出金！", Color.white));
            }
            else
            {
                res.Danmaku.Add(("经典蓝天白云，G胖笑醒了哈哈哈", new Color(0.56f, 0.72f, 1f, 1f)));
                res.Danmaku.Add(($"给 {nick} 送 18 块钱大残蓝皮", Color.white));
                res.Danmaku.Add(("戒赌吧，明天还有训练赛呢", UiTheme.TextSecondary));
                res.Danmaku.Add(("再来一发！我已经闻到金色的味道了", UiTheme.Gold));
            }
        }

        // =====================================================================
        // PROCEDURAL 160x104 WEAPON / KNIFE / GLOVE SKIN ARTWORK GENERATOR
        // =====================================================================
        public static Texture2D GetSkinArtworkTexture(Cs2SkinDef skin)
        {
            if (skin == null) return null;
            if (_skinTexCache.TryGetValue(skin.Id, out var cached) && cached != null)
                return cached;

            const int w = 160;
            const int h = 104;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];

            Color rarCol = RarityColor(skin.Rarity);
            Color bgTop = Color.Lerp(new Color(0.06f, 0.07f, 0.22f, 1f), rarCol, 0.14f);
            Color bgBot = Color.Lerp(new Color(0.04f, 0.05f, 0.16f, 1f), rarCol, 0.28f);

            for (int y = 0; y < h; y++)
            {
                float ny = y / (float)(h - 1);
                for (int x = 0; x < w; x++)
                {
                    float nx = x / (float)(w - 1);
                    Color bg = Color.Lerp(bgBot, bgTop, ny);

                    // Radial studio spotlight behind weapon
                    float dx = (nx - 0.5f) * 1.45f;
                    float dy = (ny - 0.54f) * 1.9f;
                    float glow = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    bg = Color.Lerp(bg, Color.Lerp(rarCol, Color.white, 0.25f), glow * glow * 0.28f);

                    // Bottom rarity indicator strip (y: 0..6)
                    if (y < 6)
                        bg = rarCol;
                    else if (y == 6)
                        bg = Color.Lerp(rarCol, Color.white, 0.35f);

                    // Weapon / Knife / Glove silhouette + skin finish
                    int mask = SampleWeaponShape(skin.Shape, nx, ny);
                    if (mask > 0)
                    {
                        Color surf;
                        if (mask == 1)
                        {
                            // Painted receiver / blade / glove main finish
                            float grad = Mathf.Clamp01(nx * 0.72f + (1f - ny) * 0.28f);
                            float stripe = Mathf.Sin((nx * 14f + ny * 6f)) * 0.5f + 0.5f;
                            surf = Color.Lerp(skin.PrimaryColor, skin.SecondaryColor, grad);
                            if (stripe > 0.62f)
                                surf = Color.Lerp(surf, skin.AccentColor, (stripe - 0.62f) * 1.9f);
                            // Metallic top bevel highlight
                            if (ny > 0.52f && ny < 0.64f)
                                surf = Color.Lerp(surf, Color.white, 0.22f);
                        }
                        else if (mask == 2)
                        {
                            // Dark gunmetal barrel / scope / magazine / handle
                            surf = new Color(0.14f, 0.15f, 0.22f, 1f);
                        }
                        else
                        {
                            // Bright metallic trim / accent detail
                            surf = Color.Lerp(skin.AccentColor, Color.white, 0.25f);
                        }
                        bg = surf;
                    }

                    px[y * w + x] = bg;
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;

            _skinTexCache[skin.Id] = tex;
            return tex;
        }

        // Returns 0=bg, 1=painted body, 2=gunmetal detail, 3=accent trim
        private static int SampleWeaponShape(WeaponShape shape, float x, float y)
        {
            switch (shape)
            {
                case WeaponShape.SniperAwp:
                    // Scope
                    if (Rect(x, y, 0.36f, 0.66f, 0.58f, 0.74f)) return 2;
                    if (Rect(x, y, 0.41f, 0.60f, 0.44f, 0.66f) || Rect(x, y, 0.51f, 0.60f, 0.54f, 0.66f)) return 2;
                    // Long barrel
                    if (Rect(x, y, 0.58f, 0.54f, 0.94f, 0.60f)) return 2;
                    if (Rect(x, y, 0.90f, 0.53f, 0.95f, 0.61f)) return 3;
                    // Painted chassis & stock
                    if (Rect(x, y, 0.08f, 0.42f, 0.32f, 0.58f)) return 1;
                    if (Rect(x, y, 0.28f, 0.48f, 0.68f, 0.60f)) return 1;
                    // Magazine
                    if (Rect(x, y, 0.46f, 0.34f, 0.53f, 0.48f)) return 2;
                    return 0;

                case WeaponShape.RifleAk:
                    // Stock
                    if (Rect(x, y, 0.09f, 0.40f, 0.30f, 0.56f)) return 1;
                    // Receiver + handguard
                    if (Rect(x, y, 0.28f, 0.48f, 0.72f, 0.61f)) return 1;
                    // Gas tube & barrel
                    if (Rect(x, y, 0.64f, 0.55f, 0.91f, 0.60f)) return 2;
                    if (Rect(x, y, 0.85f, 0.58f, 0.88f, 0.65f)) return 2;
                    // Curved banana magazine
                    if (x >= 0.49f && x <= 0.61f && y >= 0.25f && y <= 0.48f)
                    {
                        float curve = 0.51f + (0.48f - y) * 0.24f;
                        if (Mathf.Abs(x - curve) < 0.042f) return 3;
                    }
                    // Pistol grip
                    if (Rect(x, y, 0.34f, 0.32f, 0.40f, 0.48f)) return 2;
                    return 0;

                case WeaponShape.RifleM4:
                    // Telescoping stock
                    if (Rect(x, y, 0.08f, 0.44f, 0.26f, 0.58f)) return 2;
                    // Upper/lower receiver + rail
                    if (Rect(x, y, 0.26f, 0.48f, 0.70f, 0.62f)) return 1;
                    // Carry handle / optic
                    if (Rect(x, y, 0.35f, 0.62f, 0.52f, 0.68f)) return 3;
                    // Silencer / barrel
                    if (Rect(x, y, 0.70f, 0.52f, 0.93f, 0.59f)) return 1;
                    // Mag + grip
                    if (Rect(x, y, 0.50f, 0.30f, 0.57f, 0.48f)) return 2;
                    if (Rect(x, y, 0.34f, 0.32f, 0.40f, 0.48f)) return 2;
                    return 0;

                case WeaponShape.PistolDeagle:
                case WeaponShape.PistolUsp:
                    // Slide
                    if (Rect(x, y, 0.24f, 0.52f, 0.76f, 0.68f)) return 1;
                    if (shape == WeaponShape.PistolUsp && Rect(x, y, 0.76f, 0.55f, 0.90f, 0.65f)) return 2;
                    // Frame
                    if (Rect(x, y, 0.26f, 0.46f, 0.72f, 0.52f)) return 3;
                    // Angled grip
                    if (y >= 0.22f && y <= 0.48f)
                    {
                        float gx = 0.34f - (0.48f - y) * 0.25f;
                        if (Mathf.Abs(x - gx) < 0.065f) return 2;
                    }
                    return 0;

                case WeaponShape.SmgMp9:
                    if (Rect(x, y, 0.22f, 0.46f, 0.72f, 0.64f)) return 1;
                    if (Rect(x, y, 0.72f, 0.52f, 0.84f, 0.59f)) return 2;
                    if (Rect(x, y, 0.44f, 0.24f, 0.52f, 0.46f)) return 3;
                    if (Rect(x, y, 0.60f, 0.32f, 0.66f, 0.46f)) return 2;
                    return 0;

                case WeaponShape.KnifeKarambit:
                    {
                        // Iconic curved talon blade + finger ring
                        float cx = 0.50f, cy = 0.32f;
                        float r = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy) * 0.75f);
                        if (r > 0.22f && r < 0.36f && y > 0.30f && x > 0.24f && x < 0.84f) return 1;
                        // Finger ring on left
                        float rx = 0.26f, ry = 0.42f;
                        float rr = Mathf.Sqrt((x - rx) * (x - rx) + (y - ry) * (y - ry));
                        if (rr > 0.055f && rr < 0.095f) return 3;
                        return 0;
                    }

                case WeaponShape.KnifeButterfly:
                    // Center spear blade
                    if (x >= 0.44f && x <= 0.86f && Mathf.Abs(y - 0.54f) < 0.09f * (1f - (x - 0.44f) * 1.45f)) return 1;
                    // Split twin butterfly handles
                    if (x >= 0.14f && x <= 0.46f && Mathf.Abs((y - 0.56f) - (0.46f - x) * 0.52f) < 0.042f) return 2;
                    if (x >= 0.14f && x <= 0.46f && Mathf.Abs((y - 0.52f) + (0.46f - x) * 0.52f) < 0.042f) return 3;
                    return 0;

                case WeaponShape.KnifeKukri:
                    if (Rect(x, y, 0.16f, 0.44f, 0.40f, 0.56f)) return 2;
                    if (x >= 0.38f && x <= 0.86f)
                    {
                        float bend = Mathf.Sin((x - 0.38f) * 5.2f) * 0.10f;
                        float thickness = 0.095f * (1f - Mathf.Max(0f, x - 0.68f) * 3.8f);
                        if (Mathf.Abs(y - (0.54f + bend)) < thickness) return 1;
                    }
                    return 0;

                case WeaponShape.Gloves:
                    // Pair of CS2 sport gloves side by side
                    if (SampleSingleGlove(x - 0.32f, y - 0.48f)) return 1;
                    if (SampleSingleGlove(0.68f - x, y - 0.48f)) return 1;
                    if (Rect(x, y, 0.23f, 0.25f, 0.39f, 0.32f) || Rect(x, y, 0.61f, 0.25f, 0.77f, 0.32f)) return 3;
                    return 0;
            }
            return 0;
        }

        private static bool SampleSingleGlove(float dx, float dy)
        {
            // Palm
            if (Mathf.Abs(dx) < 0.095f && dy > -0.18f && dy < 0.08f) return true;
            // Four fingers
            if (dy >= 0.06f && dy < 0.24f)
            {
                for (int f = 0; f < 4; f++)
                {
                    float fx = -0.072f + f * 0.048f;
                    float top = f == 1 || f == 2 ? 0.24f : 0.20f;
                    if (Mathf.Abs(dx - fx) < 0.018f && dy < top) return true;
                }
            }
            // Thumb
            if (dx > 0.075f && dx < 0.145f && dy > -0.08f && dy < 0.06f) return true;
            return false;
        }

        private static bool Rect(float x, float y, float x0, float y0, float x1, float y1) =>
            x >= x0 && x <= x1 && y >= y0 && y <= y1;

        private static Cs2SkinDef Skin(string id, string weapon, string name, Cs2Rarity r, WeaponShape shape, Color p, Color s, Color a, int price) =>
            new()
            {
                Id = id,
                WeaponName = weapon,
                SkinName = name,
                Rarity = r,
                Shape = shape,
                PrimaryColor = p,
                SecondaryColor = s,
                AccentColor = a,
                BasePriceUsd = price
            };

        private static Color Hex(string hex) => UiTheme.ParseHex(hex, Color.white);
    }
}
