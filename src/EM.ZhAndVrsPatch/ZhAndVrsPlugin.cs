using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace EM.ZhAndVrsPatch
{
    internal static class SafeProbe
    {
        public const string BridgeGuid = "com.esportsmanager.modkit.aibridgeprobe";

        public static bool IsBridgeLoaded()
        {
            try
            {
                var plugins = IL2CPPChainloader.Instance?.Plugins;
                return plugins != null && plugins.ContainsKey(BridgeGuid);
            }
            catch { return false; }
        }

        public static void ObservePossibleUntranslated(string text, string keyOrPath, string scene, string source)
        {
            if (!IsBridgeLoaded()) return;
            try { ObserveImpl(text, keyOrPath, scene, source); } catch { }
        }

        public static void RecordEvent(string category, string summary)
        {
            if (!IsBridgeLoaded()) return;
            try { RecordImpl(category, summary); } catch { }
        }

        public static void RegisterBridgeHooks(Action onReload, Func<object> onHealth)
        {
            if (!IsBridgeLoaded()) return;
            try { RegisterImpl(onReload, onHealth); } catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ObserveImpl(string text, string keyOrPath, string scene, string source) =>
            EM.AiBridgeProbe.ProbeStore.ObservePossibleUntranslated(text, keyOrPath, scene, source);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RecordImpl(string category, string summary) =>
            EM.AiBridgeProbe.ProbeStore.RecordEvent(category, summary);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RegisterImpl(Action onReload, Func<object> onHealth)
        {
            EM.AiBridgeProbe.BridgeBus.OnReloadLocalizationRequested += onReload;
            EM.AiBridgeProbe.BridgeBus.OnExtraHealthRequested += onHealth;
        }
    }

    internal static class Il2CppListUtil
    {
        public static List<T> ToManaged<T>(Il2CppSystem.Collections.Generic.List<T> list) where T : class
        {
            var res = new List<T>();
            if (list == null) return res;
            int n = list.Count;
            for (int i = 0; i < n; i++) res.Add(list.get_Item(i));
            return res;
        }

        public static List<T> ToManaged<T>(Il2CppSystem.Collections.Generic.IReadOnlyList<T> ro) where T : class
        {
            var res = new List<T>();
            if (ro == null) return res;
            var concrete = ro.TryCast<Il2CppSystem.Collections.Generic.List<T>>();
            if (concrete != null) return ToManaged(concrete);
            var col = ro.TryCast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<T>>();
            if (col != null)
            {
                int n = col.Count;
                for (int i = 0; i < n; i++) res.Add(ro.get_Item(i));
            }
            return res;
        }

        public static List<T> ToManaged<T>(Il2CppSystem.Collections.Generic.IList<T> il) where T : class
        {
            var res = new List<T>();
            if (il == null) return res;
            var concrete = il.TryCast<Il2CppSystem.Collections.Generic.List<T>>();
            if (concrete != null) return ToManaged(concrete);
            var col = il.TryCast<Il2CppSystem.Collections.Generic.ICollection<T>>();
            if (col != null)
            {
                int n = col.Count;
                for (int i = 0; i < n; i++) res.Add(il.get_Item(i));
            }
            return res;
        }
    }

    public enum TravelTicketMode
    {
        Ask = 0,
        FirstClass = 1,
        BusinessOrEconomy = 2
    }

    public enum TravelHotelMode
    {
        Ask = 0,
        FiveStar = 1,
        FourStar = 2
    }

    public static class PatchConfig
    {
        public static ConfigEntry<bool> EnableFullZh;
        public static ConfigEntry<bool> EnableTacticsZh;
        public static ConfigEntry<bool> EnableVrsTextRealism;
        public static ConfigEntry<bool> EnableVrsAlgoRealism;
        public static ConfigEntry<int> VrsWindowDays;
        public static ConfigEntry<int> VrsGraceDays;
        public static ConfigEntry<int> VrsBucketSize;
        public static ConfigEntry<double> VrsPrizePoolCap;
        public static ConfigEntry<int> VrsCoreSize;
        public static ConfigEntry<double> TierWeightMajor;
        public static ConfigEntry<double> TierWeightT1;
        public static ConfigEntry<double> TierWeightT2;
        public static ConfigEntry<double> TierWeightT3;
        public static ConfigEntry<double> TierWeightT4;

        public static ConfigEntry<TravelTicketMode> TicketMode;
        public static ConfigEntry<TravelHotelMode> HotelMode;
        public static ConfigEntry<bool> SilenceTravelConfirmEmails;

        public static string ModSuiteConfigDir => Path.Combine(Paths.ConfigPath, "EM.ModSuite");
    }

    public static class TextTransformer
    {
        // Word-boundary ERS -> VRS regexes that never corrupt words like PLAYERS / TRANSFERS / ROSTERS
        private static readonly Regex RxErsWord = new(@"(?<![A-Za-z])ERS(?![A-Za-z])", RegexOptions.Compiled);
        private static readonly Regex RxErsZh = new(@"(?<![A-Za-z])ERS(?=\s*(?:积分|排名|点数|榜单|分数|体系|权重|奖池|池|系统|席位|资格|变化|调整|重置|计算|排行榜))", RegexOptions.Compiled);
        private static readonly Regex RxFakeFullNameEn = new(@"\bEsports\s+(?:Regional\s+Standings|Rating\s+Score|Rating\s+System|Ranking\s+System)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex RxFakeFullNameZh = new(@"电竞地区排名|电子竞技地区排名|电竞评分体系|电子竞技评分", RegexOptions.Compiled);

        private static Dictionary<string, string> _exactTacticsZh = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _tableOverrides = new(StringComparer.Ordinal);
        private static readonly List<(Regex rx, string rep)> _tacticTermRules = BuildDefaultTacticTermRules();

        private static void WriteFileAtomicUtf8(string path, string content)
        {
            string temp = path + ".tmp";
            using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var sw = new StreamWriter(fs, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                sw.Write(content);
                sw.Flush();
                fs.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
            else File.Move(temp, path);
        }

        public static void LoadExternalDictionaries(ManualLogSource log)
        {
            Directory.CreateDirectory(PatchConfig.ModSuiteConfigDir);

            // 1. zh_overrides.json (Table::Key or Key -> zh)
            string zhPath = Path.Combine(PatchConfig.ModSuiteConfigDir, "zh_overrides.json");
            if (!File.Exists(zhPath))
            {
                var seed = new Dictionary<string, string>
                {
                    ["_comment"] = "键格式支持 'Key' 或 'TableName::Key'，保存后可在游戏内按 F9 或通过 AI Bridge /i18n/reload 热重载",
                    ["ERS"] = "VRS",
                    ["ERS Points"] = "VRS 积分",
                    ["ERS Ranking"] = "VRS 世界排名",
                    ["World Ranking"] = "VRS 世界排名"
                };
                WriteFileAtomicUtf8(zhPath, JsonSerializer.Serialize(seed, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                }));
            }

            try
            {
                var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(zhPath, Encoding.UTF8));
                _tableOverrides = new Dictionary<string, string>(StringComparer.Ordinal);
                if (loaded != null)
                {
                    foreach (var kv in loaded)
                    {
                        if (kv.Key.StartsWith("_")) continue;
                        _tableOverrides[kv.Key] = kv.Value;
                    }
                }
            }
            catch (Exception ex) { log?.LogWarning($"[ZhVrs] Failed loading zh_overrides.json: {ex.Message}"); }

            // 2. tactics_zh.json (exact English tactic/strategy names or IDs -> Chinese)
            string tacPath = Path.Combine(PatchConfig.ModSuiteConfigDir, "tactics_zh.json");
            if (!File.Exists(tacPath))
            {
                var seedTac = BuildDefaultExactTacticsDict();
                WriteFileAtomicUtf8(tacPath, JsonSerializer.Serialize(seedTac, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                }));
            }

            try
            {
                var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(tacPath, Encoding.UTF8));
                _exactTacticsZh = BuildDefaultExactTacticsDict();
                if (loaded != null)
                {
                    foreach (var kv in loaded)
                    {
                        if (kv.Key.StartsWith("_")) continue;
                        _exactTacticsZh[kv.Key] = kv.Value;
                    }
                }
            }
            catch (Exception ex) { log?.LogWarning($"[ZhVrs] Failed loading tactics_zh.json: {ex.Message}"); }

            log?.LogInfo($"[ZhVrs] Loaded {_tableOverrides.Count} string overrides & {_exactTacticsZh.Count} tactic translations.");
        }

        public static bool TryGetTableOverride(string tableName, string key, out string val)
        {
            if (_tableOverrides.TryGetValue($"{tableName}::{key}", out val)) return true;
            if (_tableOverrides.TryGetValue(key, out val)) return true;
            val = null;
            return false;
        }

        public static string ApplyVrsRealism(string input)
        {
            if (string.IsNullOrEmpty(input) || !(PatchConfig.EnableVrsTextRealism?.Value ?? true))
                return input;

            if (!input.Contains("ERS", StringComparison.Ordinal) &&
                !input.Contains("Regional Standings", StringComparison.OrdinalIgnoreCase) &&
                !input.Contains("Esports Rating", StringComparison.OrdinalIgnoreCase) &&
                !input.Contains("Esports Ranking", StringComparison.OrdinalIgnoreCase) &&
                !input.Contains("地区排名", StringComparison.Ordinal) &&
                !input.Contains("电竞评分", StringComparison.Ordinal) &&
                !input.Contains("电子竞技评分", StringComparison.Ordinal))
                return input;

            string s = RxFakeFullNameEn.Replace(input, "Valve Regional Standings");
            s = RxFakeFullNameZh.Replace(s, "Valve 地区排名 (VRS)");
            s = RxErsZh.Replace(s, "VRS");
            s = RxErsWord.Replace(s, "VRS");
            return s;
        }

        public static string TranslateTacticText(string raw, string id = null)
        {
            if (string.IsNullOrWhiteSpace(raw) || !(PatchConfig.EnableTacticsZh?.Value ?? true))
                return raw;

            string trimmed = raw.Trim();
            if (!string.IsNullOrEmpty(id) && _exactTacticsZh.TryGetValue(id, out var byId))
                return byId;
            if (_exactTacticsZh.TryGetValue(trimmed, out var exact))
                return exact;

            // Already mostly Chinese? Still run VRS pass and return
            if (ContainsCjk(trimmed) && !HasSubstantialEnglish(trimmed))
                return ApplyVrsRealism(raw);

            string translated = trimmed;
            foreach (var (rx, rep) in _tacticTermRules)
            {
                translated = rx.Replace(translated, rep);
            }
            // Tidy spacing around Chinese characters
            translated = Regex.Replace(translated, @"(?<=[\u4e00-\u9fff])\s+(?=[\u4e00-\u9fff])", "");
            translated = ApplyVrsRealism(translated);

            if (!ContainsCjk(translated) && HasSubstantialEnglish(trimmed))
            {
                SafeProbe.ObservePossibleUntranslated(trimmed, id ?? "tactics", "Sim", "TacticsZh");
            }
            return translated;
        }

        private static bool ContainsCjk(string s)
        {
            for (int i = 0; i < s.Length; i++)
                if (s[i] >= 0x4E00 && s[i] <= 0x9FFF) return true;
            return false;
        }

        private static bool HasSubstantialEnglish(string s)
        {
            int run = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) { if (++run >= 4) return true; }
                else run = 0;
            }
            return false;
        }

        private static Dictionary<string, string> BuildDefaultExactTacticsDict() => new(StringComparer.OrdinalIgnoreCase)
        {
            // Common UI & buy types in RoundTacticsUi
            ["Select Tactic"] = "选择战术",
            ["Select Strategy"] = "选择策略",
            ["Round Tactics"] = "回合战术",
            ["Manage"] = "管理战术",
            ["Manual"] = "手动",
            ["Auto"] = "自动",
            ["Suggested"] = "推荐配装",
            ["Suggested Buy"] = "推荐购买",
            ["Team Money"] = "队伍经济",
            ["Equipment Value"] = "装备价值",
            ["Full Buy"] = "全枪全弹",
            ["Semi Buy"] = "半起",
            ["Semi-Buy"] = "半起",
            ["Force Buy"] = "强起",
            ["Force"] = "强起",
            ["Eco"] = "纯 Eco",
            ["Full Eco"] = "纯 Eco 存钱",
            ["Pistol"] = "手枪局",
            ["Pistol Round"] = "手枪局",
            ["Bonus"] = "福利局",
            ["Bonus Round"] = "福利局",
            ["Save"] = "保枪",
            ["Anti-Eco"] = "防 Eco 局",
            ["Default"] = "默认控图",
            ["Standard Default"] = "标准默认控图",
            ["Balanced"] = "均衡阵型",
            ["Balanced Default"] = "均衡默认",
            ["Aggressive"] = "激进前压",
            ["Passive"] = "稳健防守",
            ["Rush A"] = "快攻 A 点",
            ["Rush B"] = "快攻 B 点",
            ["Fast A"] = "提速打 A",
            ["Fast B"] = "提速打 B",
            ["Slow A"] = "慢摸打 A",
            ["Slow B"] = "慢摸打 B",
            ["Split A"] = "夹击 A 点",
            ["Split B"] = "夹击 B 点",
            ["A Split"] = "夹击 A 点",
            ["B Split"] = "夹击 B 点",
            ["Fake A, Go B"] = "假打 A 转 B",
            ["Fake B, Go A"] = "假打 B 转 A",
            ["Fake A"] = "假打 A 点",
            ["Fake B"] = "假打 B 点",
            ["Execute A"] = "A 点爆弹一波",
            ["Execute B"] = "B 点爆弹一波",
            ["A Execute"] = "A 点爆弹一波",
            ["B Execute"] = "B 点爆弹一波",
            ["Mid Control"] = "中路控制",
            ["Mid to A"] = "中路夹 A",
            ["Mid to B"] = "中路夹 B",
            ["Mid Split A"] = "中路夹击 A 点",
            ["Mid Split B"] = "中路夹击 B 点",
            ["Stack A"] = "重防 A 点",
            ["Stack B"] = "重防 B 点",
            ["A Stack"] = "重防 A 点",
            ["B Stack"] = "重防 B 点",
            ["Retake A"] = "放点回防 A",
            ["Retake B"] = "放点回防 B",
            ["Play for Retake"] = "放点打回防",
            ["Aggressive Mid"] = "中路激进前压",
            ["Passive Hold"] = "稳健架枪防守",
            ["Map Control"] = "全图控图",
            ["Contact A"] = "静音摸 A",
            ["Contact B"] = "静音摸 B",
            ["Lurk"] = "单摸断后",
            ["Default 2-1-2"] = "默认 2-1-2 站位",
            ["Default 1-3-1"] = "默认 1-3-1 控中",
            ["Default 3-1-1"] = "默认 3-1-1 重 A",
            ["Default 1-1-3"] = "默认 1-1-3 重 B",
            ["2-1-2 Setup"] = "2-1-2 标准布防",
            ["1-3-1 Setup"] = "1-3-1 中路重防",
            ["3-1-1 Setup"] = "3-1-1 重防 A 点",
            ["1-1-3 Setup"] = "1-1-3 重防 B 点",
            ["Gambling Stack"] = "赌点重防",
            ["Info Push"] = "前压拿信息",
            ["Early Aggression"] = "开局激进抢点",
            ["Late Execute"] = "后期慢打爆弹",
            ["Fast Cat"] = "快提小道",
            ["Fast Ramp"] = "快攻坡道",
            ["Fast Palace"] = "快提二楼",
            ["Banana Control"] = "香蕉道控制",
            ["Apartments Push"] = "二楼前压",
            ["Outside Control"] = "外场控制",
            ["Secret Split"] = "外场下 K1 夹 B",
            ["Ramp Push"] = "铁板/斜坡前压"
        };

        private static List<(Regex, string)> BuildDefaultTacticTermRules()
        {
            var pairs = new (string pat, string rep)[]
            {
                // Whole phrases first
                (@"\bPoor\s+buy\b", "劣势局"),
                (@"\bFull\s+Mid\s+Domination\b", "中路全面控图"),
                (@"\bMid\s+Lockdown\b", "中路封锁"),
                (@"\bMain\s+Collapse\b", "正面夹击"),
                (@"\bMid\s+Fight\b", "中路交火"),
                (@"\bDeep\s+Eco\b", "纯 Eco 龟缩"),
                (@"\bActive\s+Mid\b", "中路主动控图"),
                (@"\bAnti[\-\s]Push\b", "防前压"),
                (@"\bPlay\s+for\s+picks\b", "默认找首杀"),
                (@"\bPlay\s+for\s+retake\b", "放点打回防"),
                (@"\bPlay\s+passive\b", "稳健保守防守"),
                (@"\bPlay\s+aggressive\b", "激进前压对抗"),
                (@"\bTake\s+mid\s+control\b", "抢占中路控制权"),
                (@"\bMid\s+control\b", "中路控制"),
                (@"\bMap\s+control\b", "地图控制"),
                (@"\bFull\s+buy\b", "全枪全弹"),
                (@"\bSemi[\-\s]buy\b", "半起"),
                (@"\bForce\s+buy\b", "强起"),
                (@"\bPistol\s+round\b", "手枪局"),
                (@"\bAnti[\-\s]eco\b", "防 Eco"),
                (@"\bBomb\s+site\s+A\b", "A 包点"),
                (@"\bBomb\s+site\s+B\b", "B 包点"),
                (@"\bSite\s+A\b", "A 点"),
                (@"\bSite\s+B\b", "B 点"),
                (@"\bA\s+site\b", "A 点"),
                (@"\bB\s+site\b", "B 点"),
                (@"\bFake\s+A\b", "假打 A"),
                (@"\bFake\s+B\b", "假打 B"),
                (@"\bSplit\s+A\b", "夹击 A 点"),
                (@"\bSplit\s+B\b", "夹击 B 点"),
                (@"\bRush\s+A\b", "快攻 A 点"),
                (@"\bRush\s+B\b", "快攻 B 点"),
                (@"\bExecute\s+A\b", "A 点爆弹一波"),
                (@"\bExecute\s+B\b", "B 点爆弹一波"),
                (@"\bStack\s+A\b", "重防 A 点"),
                (@"\bStack\s+B\b", "重防 B 点"),
                (@"\bRetake\s+A\b", "回防 A 点"),
                (@"\bRetake\s+B\b", "回防 B 点"),
                (@"\bFast\s+A\b", "提速打 A"),
                (@"\bFast\s+B\b", "提速打 B"),
                (@"\bSlow\s+A\b", "慢摸打 A"),
                (@"\bSlow\s+B\b", "慢摸打 B"),
                (@"\bMid\s+to\s+A\b", "中路夹 A"),
                (@"\bMid\s+to\s+B\b", "中路夹 B"),
                (@"\bDouble\s+AWP\b", "双狙体系"),
                (@"\bSingle\s+AWP\b", "单狙体系"),
                (@"\bUtility\s+heavy\b", "重道具配合"),
                (@"\bSmoke\s+execute\b", "烟雾爆弹进点"),
                (@"\bFlash\s+peek\b", "闪光反清"),
                (@"\bCrossfire\b", "交叉火力"),
                (@"\bTrade\s+frags?\b", "补枪配合"),
                (@"\bEarly\s+round\b", "回合前期"),
                (@"\bMid\s+round\b", "回合中期"),
                (@"\bLate\s+round\b", "回合后期"),
                (@"\bAfter\s+plant\b", "下包后"),
                (@"\bPost[\-\s]plant\b", "守包阶段"),
                (@"\bBomb\s+planted\b", "下包后"),
                (@"\bSave\s+weapons?\b", "保枪"),
                (@"\bRotate\s+fast\b", "快速回防转点"),
                (@"\bFast\s+rotate\b", "快速转点"),
                (@"\bHold\s+angles?\b", "架点防守"),
                (@"\bPush\s+for\s+info\b", "前压探信息"),
                (@"\bGain\s+information\b", "获取信息"),
                (@"\bFocus\s+on\b", "侧重于"),
                (@"\bDesigned\s+for\b", "适用于"),
                (@"\bEffective\s+against\b", "克制"),
                (@"\bWeak\s+against\b", "畏惧"),
                // Map callouts & CS2 tactical terms
                (@"\bDefault\b", "默认"),
                (@"\bExecute\b", "爆弹一波"),
                (@"\bRush\b", "快攻"),
                (@"\bSplit\b", "夹击"),
                (@"\bFake\b", "假打"),
                (@"\bRetake\b", "回防"),
                (@"\bStack\b", "重防"),
                (@"\bLurk(?:er|ing)?\b", "单摸"),
                (@"\bContact\b", "静音摸点"),
                (@"\bAggressive\b", "激进"),
                (@"\bPassive\b", "稳健"),
                (@"\bBalanced\b", "均衡"),
                (@"\bStandard\b", "标准"),
                (@"\bTactical\b", "战术"),
                (@"\bStrategy\b", "策略"),
                (@"\bTactics?\b", "战术"),
                (@"\bSetup\b", "布防"),
                (@"\bControl\b", "控制"),
                (@"\bPush\b", "前压"),
                (@"\bHold\b", "架防"),
                (@"\bDefend\b", "防守"),
                (@"\bAttack\b", "进攻"),
                (@"\bRotate\b", "转点"),
                (@"\bFlank\b", "绕后"),
                (@"\bEntry\b", "突破"),
                (@"\bSupport\b", "辅助"),
                (@"\bAnchor\b", "主点防守"),
                (@"\bSniper\b", "狙击手"),
                (@"\bBanana\b", "香蕉道"),
                (@"\bApartments?\b", "二楼公寓"),
                (@"\bPalace\b", "A二楼"),
                (@"\bConnector\b", "连接"),
                (@"\bJungle\b", "跳台/警家连接"),
                (@"\bWindow\b", "VIP"),
                (@"\bMarket\b", "超市"),
                (@"\bUnderpass\b", "下水道"),
                (@"\bCatwalk\b", "小道"),
                (@"\bShort\b", "小道"),
                (@"\bLong\b", "大道"),
                (@"\bRamp\b", "斜坡"),
                (@"\bOutside\b", "外场"),
                (@"\bLobby\b", "大厅"),
                (@"\bHeaven\b", "三楼/天堂"),
                (@"\bSecret\b", "K1 通道"),
                (@"\bCave\b", "黑屋"),
                (@"\bDonut\b", "甜甜圈"),
                (@"\bCanal\b", "水下"),
                (@"\bWater\b", "水下"),
                (@"\bMid\b", "中路"),
                (@"\bFast\b", "提速"),
                (@"\bSlow\b", "慢打"),
                (@"\bEarly\b", "前期"),
                (@"\bLate\b", "后期"),
                (@"\bPistol\b", "手枪局"),
                (@"\bEco\b", "Eco 局"),
                (@"\bForce\b", "强起"),
                (@"\bBonus\b", "福利局"),
                (@"\bSave\b", "保枪"),
                (@"\bSuggested\b", "推荐"),
                (@"\bManual\b", "手动"),
                (@"\bManage\b", "管理"),
                (@"\bGrenades?\b", "道具"),
                (@"\bSmokes?\b", "烟雾弹"),
                (@"\bFlashes?\b", "闪光弹"),
                (@"\bMolotovs?\b", "燃烧瓶"),
                (@"\bRed\s+Room\b", "红屋"),
                (@"\bRuins\b", "废墟"),
                (@"\bA\s+Main\b", "A 厅"),
                (@"\bB\s+Main\b", "B 厅"),
                (@"\bDomination\b", "统治控图"),
                (@"\bLockdown\b", "封锁"),
                (@"\bCollapse\b", "夹击合围"),
                (@"\bBurst\b", "爆发提速"),
                (@"\bRotation\b", "转点轮转"),
                (@"\bFight\b", "交火"),
                (@"\bFull\b", "全员"),
                (@"\bMain\b", "主道"),
                (@"\bDouble\b", "双重"),
                (@"\bDeep\b", "深度"),
                (@"\bActive\b", "主动"),
                (@"\bPlayers?\b", "队员"),
                (@"\bTeam\b", "队伍"),
                (@"\bRound\b", "回合")
            };

            return pairs.Select(p => (new Regex(p.pat, RegexOptions.Compiled | RegexOptions.IgnoreCase), p.rep)).ToList();
        }
    }

    internal static class LocalizationAndVrsHooks
    {
        private static ManualLogSource _log;
        private static bool _initialInjectDone;
        private static RoundTacticsUi _roundTactics;
        private static string _selectedTacticId;
        private static string _lastTacticText;

        public static void Install(Harmony harmony, ManualLogSource log)
        {
            _log = log;

            // L2: Tactics & RoundTacticsUi hooks
            PatchSafe(harmony, typeof(TacticsLocalization), nameof(TacticsLocalization.GetDesc), postfix: nameof(OnTacticsGetDesc));
            PatchSafe(harmony, typeof(RoundTacticsUi), nameof(RoundTacticsUi.SetupNextRound), postfix: nameof(OnRoundTacticsUiUpdated));
            PatchSafe(harmony, typeof(RoundTacticsUi), nameof(RoundTacticsUi.SetupTactics), postfix: nameof(OnRoundTacticsUiUpdated));
            PatchSafe(harmony, typeof(RoundTacticsUi), nameof(RoundTacticsUi.SelectTactics), postfix: nameof(OnRoundTacticSelected));
            PatchSafe(harmony, typeof(MapsQObjUi), nameof(MapsQObjUi.Setup), postfix: nameof(OnMatchMapEntrySetup));
            PatchSafe(harmony, typeof(StrategySelectBtnUi), nameof(StrategySelectBtnUi.Setup), postfix: nameof(OnStrategyBtnSetup));
            PatchSafe(harmony, typeof(StrategyManager), nameof(StrategyManager.LoadDefaultTactics), postfix: nameof(OnDefaultTacticsLoaded));
            PatchSafe(harmony, typeof(StrategyManager), nameof(StrategyManager.LoadDefaultStrategies), postfix: nameof(OnDefaultStrategiesLoaded));

            // L3: EmailsDatabase & Glossary VRS/ZH patch
            PatchSafe(harmony, typeof(CreatorDataEmails), nameof(CreatorDataEmails.PublishEmailTexts), postfix: nameof(OnEmailsPublished));
            PatchSafe(harmony, typeof(GlossaryTexts), nameof(GlossaryTexts.Title), postfix: nameof(OnGlossaryString));
            PatchSafe(harmony, typeof(GlossaryTexts), nameof(GlossaryTexts.Body), postfix: nameof(OnGlossaryString));
            PatchSafe(harmony, typeof(GlossaryTexts), nameof(GlossaryTexts.Ui), postfix: nameof(OnGlossaryString));

            // L4: Localized labels & live TMP_Text VRS pass (catches hardcoded scene text like "ERS 全球排名"!)
            PatchSafe(harmony, typeof(LocalizedHomeLabel), nameof(LocalizedHomeLabel.ApplyLocalizedText), postfix: nameof(OnLocalizedLabelApplied));
            PatchSafe(harmony, typeof(LocalizedTournamentLabel), nameof(LocalizedTournamentLabel.ApplyLocalizedText), postfix: nameof(OnLocalizedLabelApplied));
            try
            {
                var tmpSetText = AccessTools.PropertySetter(typeof(TMP_Text), nameof(TMP_Text.text));
                if (tmpSetText != null)
                {
                    harmony.Patch(tmpSetText, prefix: new HarmonyMethod(typeof(LocalizationAndVrsHooks), nameof(OnTmpSetTextPrefix)));
                    _log.LogInfo("[ZhVrs] Hooked TMP_Text.set_text for live ERS -> VRS coverage.");
                }
            }
            catch (Exception ex) { _log.LogWarning($"[ZhVrs] TMP_Text.set_text hook skipped: {ex.Message}"); }

            // VRS TimeModifier hook (RVA=0xD54AF0) applying configured VrsWindowDays and VrsGraceDays.
            PatchSafe(harmony, typeof(VrsModel), nameof(VrsModel.TimeModifier), prefix: nameof(OnVrsTimeModifierPrefix));
        }

        private static bool IsInsideInputField(TMP_Text tmp)
        {
            if (tmp == null) return false;
            try
            {
                return tmp.GetComponentInParent<TMP_InputField>(true) != null;
            }
            catch
            {
                return false;
            }
        }

        private static void OnTmpSetTextPrefix(TMP_Text __instance, ref string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length < 3) return;
            // Ultra-fast rejection for high-frequency 3D match HUD numbers (clock, HP, money, scores)
            char c0 = value[0];
            if ((c0 >= '0' && c0 <= '9') || c0 == '$' || c0 == '+' || c0 == '-') return;
            // Ultra-fast rejection path for 99.99% of strings (avoid OrdinalIgnoreCase on short labels)
            bool hit = value.IndexOf("ERS", StringComparison.Ordinal) >= 0;
            if (!hit && (value.IndexOf('地') >= 0 || value.IndexOf('电') >= 0))
            {
                hit = value.IndexOf("地区排名", StringComparison.Ordinal) >= 0 ||
                      value.IndexOf("电竞评分", StringComparison.Ordinal) >= 0 ||
                      value.IndexOf("电子竞技评分", StringComparison.Ordinal) >= 0;
            }
            if (!hit && value.Length >= 14)
            {
                hit = value.IndexOf("Regional Standings", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      value.IndexOf("Esports Rating", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      value.IndexOf("Esports Ranking", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            if (!hit) return;
            if (IsInsideInputField(__instance)) return;
            value = TextTransformer.ApplyVrsRealism(value);
        }

        public static int RefreshAllActiveTmpTexts()
        {
            if (!(PatchConfig.EnableVrsTextRealism?.Value ?? true)) return 0;
            int updated = 0;
            try
            {
                var all = UnityEngine.Object.FindObjectsOfType<TMP_Text>(true);
                if (all == null) return 0;
                for (int i = 0; i < all.Length; i++)
                {
                    var t = all[i];
                    if (t == null) continue;
                    string cur = t.text;
                    if (string.IsNullOrEmpty(cur)) continue;
                    string next = TextTransformer.ApplyVrsRealism(cur);
                    if (!string.Equals(next, cur, StringComparison.Ordinal))
                    {
                        if (IsInsideInputField(t)) continue;
                        t.text = next;
                        updated++;
                    }
                }
            }
            catch { }
            return updated;
        }

        private static void PatchSafe(Harmony harmony, Type t, string method, string prefix = null, string postfix = null)
        {
            try
            {
                var m = AccessTools.Method(t, method);
                if (m == null) { _log.LogWarning($"[ZhVrs] Missing method {t.Name}.{method}"); return; }
                harmony.Patch(m,
                    prefix != null ? new HarmonyMethod(typeof(LocalizationAndVrsHooks), prefix) : null,
                    postfix != null ? new HarmonyMethod(typeof(LocalizationAndVrsHooks), postfix) : null);
            }
            catch (Exception ex)
            {
                _log.LogWarning($"[ZhVrs] Patch failed {t.Name}.{method}: {ex.Message}");
            }
        }

        public static void TryInjectStringTables(bool force = false)
        {
            if (!force && _initialInjectDone) return;
            try
            {
                var selected = LocalizationSettings.SelectedLocale;
                if (selected == null) return;
                var db = LocalizationSettings.StringDatabase;
                if (db == null) return;

                var tables = Il2CppListUtil.ToManaged(db.GetAllTables(selected).WaitForCompletion());
                if (tables.Count == 0) return;

                int vrsUpdated = 0, zhOverridden = 0;
                bool isZh = (selected.Identifier.Code ?? "").StartsWith("zh", StringComparison.OrdinalIgnoreCase);

                for (int i = 0; i < tables.Count; i++)
                {
                    var tbl = tables[i];
                    if (tbl == null || tbl.SharedData == null || tbl.SharedData.Entries == null) continue;
                    string tName = tbl.TableCollectionName ?? "";
                    var sharedEntries = Il2CppListUtil.ToManaged(tbl.SharedData.Entries);

                    for (int j = 0; j < sharedEntries.Count; j++)
                    {
                        var se = sharedEntries[j];
                        var entry = tbl.GetEntry(se.Id);
                        if (entry == null) continue;
                        string cur = entry.Value ?? "";
                        string next = cur;

                        if (isZh && PatchConfig.EnableFullZh.Value && TextTransformer.TryGetTableOverride(tName, se.Key, out var customZh))
                        {
                            next = customZh;
                            zhOverridden++;
                        }

                        if (PatchConfig.EnableVrsTextRealism.Value)
                        {
                            string vrsNext = TextTransformer.ApplyVrsRealism(next);
                            if (!string.Equals(vrsNext, next, StringComparison.Ordinal))
                            {
                                next = vrsNext;
                                vrsUpdated++;
                            }
                        }

                        if (!string.Equals(next, cur, StringComparison.Ordinal))
                        {
                            entry.Value = next;
                        }
                    }

                    if (isZh && PatchConfig.EnableFullZh.Value &&
                        string.Equals(tName, "Countries", StringComparison.OrdinalIgnoreCase))
                    {
                        var extraCountries = new (string key, string zh)[]
                        {
                            ("Hong Kong", "香港"),
                            ("Macau", "澳门"),
                            ("Macao", "澳门"),
                            ("Taiwan", "台湾"),
                            ("Chinese Taipei", "中华台北")
                        };
                        for (int k = 0; k < extraCountries.Length; k++)
                        {
                            var (ck, cz) = extraCountries[k];
                            try
                            {
                                if (tbl.GetEntry(ck) == null)
                                {
                                    tbl.AddEntry(ck, cz);
                                    zhOverridden++;
                                }
                            }
                            catch { }
                        }
                    }
                }

                // Also patch active EmailsDatabase & any already-rendered TMP_Text immediately
                PatchEmailsDatabaseInstance();
                int liveTmpUpdated = RefreshAllActiveTmpTexts();

                _initialInjectDone = true;
                _log.LogInfo($"[ZhVrs] StringTable inject complete (locale={selected.Identifier.Code}): VRS={vrsUpdated}, ZhOverrides={zhOverridden}, LiveTMP={liveTmpUpdated}");
                SafeProbe.RecordEvent("zh_vrs", $"Injected locale {selected.Identifier.Code}: VRS={vrsUpdated}, ZhOverrides={zhOverridden}, LiveTMP={liveTmpUpdated}");
            }
            catch (Exception ex)
            {
                _log.LogWarning($"[ZhVrs] StringTable inject deferred/failed: {ex.Message}");
            }
        }

        public static void PatchEmailsDatabaseInstance()
        {
            try
            {
                var db = CreatorDataEmails.Emails;
                if (db == null) return;
                int count = 0;
                var props = db.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);
                foreach (var p in props)
                {
                    if (p.PropertyType != typeof(string) || !p.CanRead || !p.CanWrite || p.GetIndexParameters().Length != 0)
                        continue;
                    try
                    {
                        var val = p.GetValue(db) as string;
                        if (string.IsNullOrEmpty(val)) continue;
                        var next = TextTransformer.ApplyVrsRealism(val);
                        if (!string.Equals(next, val, StringComparison.Ordinal))
                        {
                            p.SetValue(db, next);
                            count++;
                        }
                    }
                    catch { }
                }
                if (count > 0)
                    _log.LogInfo($"[ZhVrs] Patched {count} EmailsDatabase fields (ERS -> VRS).");
            }
            catch { }
        }

        private static void OnEmailsPublished()
        {
            PatchEmailsDatabaseInstance();
            TryInjectStringTables(force: true);
        }

        private static void OnGlossaryString(ref string __result)
        {
            if (!string.IsNullOrEmpty(__result))
                __result = TextTransformer.ApplyVrsRealism(__result);
        }

        private static void OnLocalizedLabelApplied(MonoBehaviour __instance)
        {
            try
            {
                if (__instance == null) return;
                var tmp = __instance.GetComponent<TMP_Text>() ?? __instance.GetComponentInChildren<TMP_Text>();
                if (tmp != null && !string.IsNullOrEmpty(tmp.text))
                {
                    var next = TextTransformer.ApplyVrsRealism(tmp.text);
                    if (!string.Equals(next, tmp.text, StringComparison.Ordinal))
                        tmp.text = next;
                }
            }
            catch { }
        }

        private static void OnTacticsGetDesc(TacticsData tactics, ref string __result)
        {
            try
            {
                if (!PatchConfig.EnableTacticsZh.Value || tactics == null || tactics.isCustom) return;
                if (!string.IsNullOrEmpty(__result))
                    __result = TextTransformer.TranslateTacticText(__result, $"{tactics.id}:desc");
            }
            catch { }
        }

        private static void OnDefaultTacticsLoaded(StrategyManager __instance)
        {
            try
            {
                if (!PatchConfig.EnableTacticsZh.Value || __instance == null) return;
                var all = Il2CppListUtil.ToManaged(__instance.GetAllTactics());
                for (int i = 0; i < all.Count; i++)
                {
                    var t = all[i];
                    if (t == null || t.isCustom) continue;
                    if (!string.IsNullOrEmpty(t.name)) t.name = TextTransformer.TranslateTacticText(t.name, t.id);
                    if (!string.IsNullOrEmpty(t.caption)) t.caption = TextTransformer.TranslateTacticText(t.caption, $"{t.id}:caption");
                    // Note: default_*_desc already has full official Chinese in SimTactics StringTable via TacticsLocalization.GetDesc;
                    // only translate fallback t.desc if it's NOT a default_* id backed by SimTactics.
                    if (!string.IsNullOrEmpty(t.desc) && (t.id == null || !t.id.StartsWith("default_", StringComparison.OrdinalIgnoreCase)))
                        t.desc = TextTransformer.TranslateTacticText(t.desc, $"{t.id}:desc");
                }
            }
            catch { }
        }

        private static void OnDefaultStrategiesLoaded(StrategyManager __instance)
        {
            try
            {
                if (!PatchConfig.EnableTacticsZh.Value || __instance == null) return;
                var mapIds = new[] { "", "mirage", "inferno", "dust2", "nuke", "overpass", "ancient", "anubis", "vertigo", "train" };
                foreach (var mid in mapIds)
                {
                    foreach (var side in new[] { TeamSide.Attack, TeamSide.Defend })
                    {
                        var list = Il2CppListUtil.ToManaged(__instance.GetStrategies(mid, side));
                        for (int i = 0; i < list.Count; i++)
                        {
                            var s = list[i];
                            if (s == null || s.isCustom) continue;
                            if (!string.IsNullOrEmpty(s.name)) s.name = TextTransformer.TranslateTacticText(s.name, s.id);
                            if (!string.IsNullOrEmpty(s.desc)) s.desc = TextTransformer.TranslateTacticText(s.desc, $"{s.id}:desc");
                        }
                    }
                }
            }
            catch { }
        }

        private static void OnStrategyBtnSetup(StrategySelectBtnUi __instance, StrategyData strategyData)
        {
            try
            {
                if (!PatchConfig.EnableTacticsZh.Value || __instance == null) return;
                if (strategyData != null && strategyData.isCustom) return;
                if (__instance.titleTxt != null && !string.IsNullOrEmpty(__instance.titleTxt.text))
                    __instance.titleTxt.text = TextTransformer.TranslateTacticText(__instance.titleTxt.text, strategyData?.id);
                if (__instance.descTxt != null && !string.IsNullOrEmpty(__instance.descTxt.text))
                    __instance.descTxt.text = TextTransformer.TranslateTacticText(__instance.descTxt.text, strategyData != null ? $"{strategyData.id}:desc" : null);
            }
            catch { }
        }

        private static void OnRoundTacticsUiUpdated(RoundTacticsUi __instance)
        {
            try
            {
                if (!PatchConfig.EnableTacticsZh.Value || __instance == null) return;
                TranslateTmp(__instance.titleTxt);
                TranslateTmp(__instance.mnlTxt);
                TranslateTmp(__instance.manageTxt);
                TranslateTmp(__instance.suggestedTxt);
                if (_roundTactics != __instance)
                {
                    _roundTactics = __instance;
                    _selectedTacticId = null;
                    _lastTacticText = null;
                }
                RefreshRoundTacticDescription();

                // Translate any TMP_Text on buy buttons inside RoundTacticsUi
                var allTmps = __instance.GetComponentsInChildren<TMP_Text>(true);
                if (allTmps != null)
                {
                    for (int i = 0; i < allTmps.Length; i++)
                    {
                        var label = allTmps[i];
                        if (label != __instance.selectedTacticsNameTxt && label != __instance.selectedTacticsDescTxt)
                            TranslateTmp(label);
                    }
                }
            }
            catch { }
        }

        private static bool IsChineseTacticsEnabled() =>
            (PatchConfig.EnableTacticsZh?.Value ?? false) &&
            (LocalizationSettings.SelectedLocale?.Identifier.Code ?? "").StartsWith("zh", StringComparison.OrdinalIgnoreCase);

        private static void OnRoundTacticSelected(RoundTacticsUi __instance, string id)
        {
            _roundTactics = __instance;
            _selectedTacticId = id;
            _lastTacticText = null;
            RefreshRoundTacticDescription();
        }

        public static void RefreshRoundTacticDescription(bool force = false)
        {
            try
            {
                if (!IsChineseTacticsEnabled()) return;
                if (_roundTactics == null)
                {
                    string scene = SceneManager.GetActiveScene().name;
                    if (!Enum.TryParse<MapType>(scene, true, out _) && scene != "dust2" && scene != "vertigo") return;
                    _roundTactics = UnityEngine.Object.FindObjectOfType<RoundTacticsUi>();
                    _selectedTacticId = null;
                    _lastTacticText = null;
                }
                if (_roundTactics == null || !_roundTactics.isActiveAndEnabled) return;
                var label = _roundTactics.selectedTacticsDescTxt;
                if (label == null || (!force && string.Equals(label.text, _lastTacticText, StringComparison.Ordinal))) return;

                string id = _selectedTacticId;
                if (string.IsNullOrEmpty(id)) id = _roundTactics.ui?.selectedNextRoundTacticsId;
                var manager = StrategyPersistance.GetStrategyManager();
                if (manager == null) return;
                var tactic = string.IsNullOrEmpty(id) ? null : manager.GetTacticsById(id);
                if (tactic != null && tactic.isCustom)
                {
                    _lastTacticText = label.text;
                    return;
                }
                if (tactic == null && !string.IsNullOrWhiteSpace(label.text))
                {
                    string map = SceneManager.GetActiveScene().name;
                    if (map == "dust2") map = "dust";
                    var choices = Il2CppListUtil.ToManaged(manager.GetAllTactics());
                    tactic = choices.FirstOrDefault(t => t != null && !t.isCustom &&
                        string.Equals(t.map, map, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(t.desc, label.text, StringComparison.Ordinal));
                }
                if (tactic == null)
                {
                    _lastTacticText = label.text;
                    return;
                }

                string description = TacticsLocalization.GetDesc(tactic);
                if (string.IsNullOrWhiteSpace(description)) return;
                if (!string.Equals(label.text, description, StringComparison.Ordinal)) label.text = description;
                _lastTacticText = description;
                var name = _roundTactics.selectedTacticsNameTxt;
                if (name != null && !string.IsNullOrWhiteSpace(name.text))
                    name.text = TextTransformer.TranslateTacticText(name.text, tactic.id);
            }
            catch (Exception ex)
            {
                _log?.LogDebug($"[ZhVrs] Could not refresh round tactic description: {ex.Message}");
            }
        }

        private static void OnMatchMapEntrySetup(MapsQObjUi __instance)
        {
            if (!IsChineseTacticsEnabled() || __instance?.liveGo == null) return;
            var label = __instance.liveGo.GetComponentInChildren<TMP_Text>(true);
            if (label != null && string.Equals(label.text?.Trim(), "LIVE", StringComparison.OrdinalIgnoreCase))
                label.text = "直播";
        }

        private static void TranslateTmp(TMP_Text tmp)
        {
            if (tmp == null || string.IsNullOrEmpty(tmp.text)) return;
            string orig = tmp.text;
            string tr = TextTransformer.TranslateTacticText(orig);
            if (!string.Equals(tr, orig, StringComparison.Ordinal))
                tmp.text = tr;
        }

        // Apply configured WindowDays and GraceDays in VrsModel.TimeModifier.
        private static bool OnVrsTimeModifierPrefix(Il2CppSystem.DateTime date, Il2CppSystem.DateTime today, ref double __result)
        {
            if (!(PatchConfig.EnableVrsAlgoRealism?.Value ?? false)) return true;
            try
            {
                int windowDays = Math.Max(30, PatchConfig.VrsWindowDays.Value);
                int graceDays = Math.Clamp(PatchConfig.VrsGraceDays.Value, 0, windowDays - 1);
                if (windowDays == 180 && graceDays == 30) return true;

                var d = new DateTime(date.Year, date.Month, date.Day);
                var t = new DateTime(today.Year, today.Month, today.Day);
                var winStart = t.AddDays(-windowDays);
                var graceStart = t.AddDays(-graceDays);
                double elapsed = (d - winStart).TotalDays;
                double span = Math.Max(1.0, (graceStart - winStart).TotalDays);
                __result = Math.Clamp(elapsed / span, 0.0, 1.0);
                return false;
            }
            catch
            {
                return true;
            }
        }
    }

    internal static class AutoTravelHooks
    {
        private static ManualLogSource _log;
        private static bool _suppressNextTravelLetter;
        public static DataTalk ActiveTravelDialog;
        public static DialogSubject? ActiveTravelSubject;
        public static TalkContent ActiveTalkContent;

        public static void Install(Harmony harmony, ManualLogSource log)
        {
            _log = log;
            try
            {
                var createBySubj = AccessTools.Method(typeof(TalkEventEngine), nameof(TalkEventEngine.CreateDialogBySubject));
                if (createBySubj != null)
                    harmony.Patch(createBySubj, prefix: new HarmonyMethod(typeof(AutoTravelHooks), nameof(OnCreateDialogBySubjectPrefix)));

                var sendTravel = AccessTools.Method(typeof(FinancesEventEngine), nameof(FinancesEventEngine.SendTravelLetter));
                if (sendTravel != null)
                    harmony.Patch(sendTravel, prefix: new HarmonyMethod(typeof(AutoTravelHooks), nameof(OnSendTravelLetterPrefix)));

                var talkInit = AccessTools.Method(typeof(TalkContent), nameof(TalkContent.Init));
                if (talkInit != null)
                    harmony.Patch(talkInit, postfix: new HarmonyMethod(typeof(AutoTravelHooks), nameof(OnTalkContentInitPostfix)));

                var talkDisable = AccessTools.Method(typeof(TalkContent), nameof(TalkContent.OnDisable));
                if (talkDisable != null)
                    harmony.Patch(talkDisable, postfix: new HarmonyMethod(typeof(AutoTravelHooks), nameof(OnTalkContentDisablePostfix)));
            }
            catch (Exception ex)
            {
                _log.LogWarning($"[AutoTravel] Hook setup error: {ex.Message}");
            }
        }

        private static bool OnCreateDialogBySubjectPrefix(TalkEventEngine __instance, DialogSubject subject, DataUser user, string dynamicValue)
        {
            try
            {
                if (subject == DialogSubject.business_class_tickets && PatchConfig.TicketMode.Value != TravelTicketMode.Ask)
                {
                    bool isGold = PatchConfig.TicketMode.Value == TravelTicketMode.FirstClass;
                    var team = TalkEventEngine.TravellingTeamOf(dynamicValue);
                    ExecuteTicketBooking(isGold, team, "Auto-Intercept");
                    return false; // Skip creating the repetitive chat dialog!
                }

                if (subject == DialogSubject.five_star_hotel && PatchConfig.HotelMode.Value != TravelHotelMode.Ask)
                {
                    bool isGold = PatchConfig.HotelMode.Value == TravelHotelMode.FiveStar;
                    var team = TalkEventEngine.TravellingTeamOf(dynamicValue);
                    ExecuteHotelBooking(isGold, team, "Auto-Intercept");
                    return false; // Skip creating the repetitive chat dialog!
                }
            }
            catch (Exception ex)
            {
                _log.LogWarning($"[AutoTravel] Auto-book error ({subject}), falling back to dialog: {ex.Message}");
            }
            return true;
        }

        private static bool OnSendTravelLetterPrefix()
        {
            if (_suppressNextTravelLetter && PatchConfig.SilenceTravelConfirmEmails.Value)
            {
                _suppressNextTravelLetter = false;
                return false;
            }
            return true;
        }

        public static bool ExecuteTicketBooking(bool isFirstClass, DataTeam team, string reason)
        {
            var fe = FinancesEventEngine.Instance;
            if (fe == null) return false;
            _suppressNextTravelLetter = PatchConfig.SilenceTravelConfirmEmails.Value;
            try
            {
                fe.BuyTickets(isFirstClass, team);
                _log.LogInfo($"[AutoTravel] ({reason}) Booked {(isFirstClass ? "头等舱(FirstClass)" : "商务/经济舱")} for {team?.Name ?? "club"}.");
                SafeProbe.RecordEvent("auto_travel", $"Auto booked tickets ({(isFirstClass ? "FirstClass" : "Economy/Business")})");
                return true;
            }
            finally
            {
                _suppressNextTravelLetter = false;
            }
        }

        public static bool ExecuteHotelBooking(bool isFiveStar, DataTeam team, string reason)
        {
            var fe = FinancesEventEngine.Instance;
            if (fe == null) return false;
            _suppressNextTravelLetter = PatchConfig.SilenceTravelConfirmEmails.Value;
            try
            {
                fe.FiveStarHotel(isFiveStar, team);
                _log.LogInfo($"[AutoTravel] ({reason}) Booked {(isFiveStar ? "五星酒店(5-Star)" : "四星酒店(4-Star)")} for {team?.Name ?? "club"}.");
                SafeProbe.RecordEvent("auto_travel", $"Auto booked hotel ({(isFiveStar ? "5-Star" : "4-Star")})");
                return true;
            }
            finally
            {
                _suppressNextTravelLetter = false;
            }
        }

        private static void OnTalkContentInitPostfix(TalkContent __instance, DataTalk dialog)
        {
            ActiveTalkContent = __instance;
            ActiveTravelDialog = null;
            ActiveTravelSubject = null;

            try
            {
                if (dialog == null || dialog.IsEnd || dialog.Messages == null || dialog.Messages.Count == 0) return;
                var last = dialog.Messages.get_Item(dialog.Messages.Count - 1);
                var subj = last?.Message?.Subject;
                if (subj == DialogSubject.business_class_tickets || subj == DialogSubject.five_star_hotel)
                {
                    ActiveTravelDialog = dialog;
                    ActiveTravelSubject = subj;
                }
            }
            catch { }
        }

        private static void OnTalkContentDisablePostfix()
        {
            ActiveTravelDialog = null;
            ActiveTravelSubject = null;
            ActiveTalkContent = null;
        }
    }

    public sealed class ZhVrsRuntimeBehaviour : MonoBehaviour
    {
        public ZhVrsRuntimeBehaviour(IntPtr ptr) : base(ptr) { }

        private float _initRetryTimer;
        private float _tacticsRefreshTimer;
        private int _initAttempts;
        private string _lastLocaleCode = "";
        private string _lastSceneName = "";

        // Native UGUI bottom floating bar for one-click Flight/Hotel Auto-Travel (zero GUILayout!)
        private GameObject _travelCanvasGo;
        private GameObject _travelPanelGo;
        private TextMeshProUGUI _travelTitleTxt;
        private TextMeshProUGUI _btn1Txt;
        private TextMeshProUGUI _btn2Txt;
        private DialogSubject? _shownSubject;

        private void Update()
        {
            _tacticsRefreshTimer += Time.unscaledDeltaTime;
            if (_tacticsRefreshTimer >= 0.5f)
            {
                _tacticsRefreshTimer = 0f;
                LocalizationAndVrsHooks.RefreshRoundTacticDescription();
            }
            _initRetryTimer += Time.unscaledDeltaTime;
            if (_initRetryTimer >= 1.5f)
            {
                _initRetryTimer = 0f;
                try
                {
                    var curLocale = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "";
                    var curScene = SceneManager.GetActiveScene().name ?? "";
                    bool localeChanged = !string.IsNullOrEmpty(curLocale) && !string.Equals(curLocale, _lastLocaleCode, StringComparison.Ordinal);
                    bool sceneChanged = !string.IsNullOrEmpty(curScene) && !string.Equals(curScene, _lastSceneName, StringComparison.Ordinal);

                    if (localeChanged || sceneChanged || (_initAttempts < 2 && !string.IsNullOrEmpty(curLocale)))
                    {
                        _lastLocaleCode = curLocale;
                        _lastSceneName = curScene;
                        _initAttempts++;
                        LocalizationAndVrsHooks.TryInjectStringTables(force: true);
                    }
                    // Dynamic labels are already covered in real time by TMP_Text.set_text hook;
                    // no periodic full-scene FindObjectsOfType<TMP_Text>(true) scan needed.
                }
                catch { }
            }

            if (AutoTravelHooks.ActiveTravelSubject != null || (_travelPanelGo != null && _travelPanelGo.activeSelf))
                UpdateAutoTravelUguiBar();
        }

        private void UpdateAutoTravelUguiBar()
        {
            try
            {
                var activeDialog = AutoTravelHooks.ActiveTravelDialog;
                bool shouldShow = AutoTravelHooks.ActiveTravelSubject != null &&
                                  activeDialog != null &&
                                  !activeDialog.IsEnd &&
                                  AutoTravelHooks.ActiveTalkContent != null &&
                                  AutoTravelHooks.ActiveTalkContent.gameObject.activeInHierarchy;

                if (!shouldShow)
                {
                    if (activeDialog != null && activeDialog.IsEnd)
                    {
                        AutoTravelHooks.ActiveTravelDialog = null;
                        AutoTravelHooks.ActiveTravelSubject = null;
                    }
                    if (_travelPanelGo != null && _travelPanelGo.activeSelf)
                        _travelPanelGo.SetActive(false);
                    _shownSubject = null;
                    return;
                }

                EnsureTravelBarBuilt();
                if (_travelPanelGo == null) return;

                var subj = AutoTravelHooks.ActiveTravelSubject.Value;
                if (!_travelPanelGo.activeSelf || _shownSubject != subj)
                {
                    _shownSubject = subj;
                    if (subj == DialogSubject.business_class_tickets)
                    {
                        _travelTitleTxt.text = "【差旅防骚扰】一键记住机票偏好（点击后自动完成本次预订，以后不再反复弹窗询问）：";
                        _btn1Txt.text = "以后永远自动订头等舱（本次生效）";
                        _btn2Txt.text = "以后永远自动订经济/商务舱（本次生效）";
                    }
                    else
                    {
                        _travelTitleTxt.text = "【差旅防骚扰】一键记住酒店偏好（点击后自动完成本次预订，以后不再反复弹窗询问）：";
                        _btn1Txt.text = "以后永远自动订五星酒店（本次生效）";
                        _btn2Txt.text = "以后永远自动订四星酒店（本次生效）";
                    }
                    _travelPanelGo.SetActive(true);
                }
            }
            catch { }
        }

        private TMP_FontAsset FindGameChineseFont()
        {
            try
            {
                var tmps = UnityEngine.Object.FindObjectsOfType<TextMeshProUGUI>(true);
                if (tmps != null)
                {
                    for (int i = 0; i < tmps.Length; i++)
                    {
                        var t = tmps[i];
                        if (t == null || t.font == null || string.IsNullOrEmpty(t.text)) continue;
                        for (int c = 0; c < t.text.Length; c++)
                            if (t.text[c] >= 0x4E00 && t.text[c] <= 0x9FFF)
                                return t.font;
                    }
                    for (int i = 0; i < tmps.Length; i++)
                        if (tmps[i] != null && tmps[i].font != null)
                            return tmps[i].font;
                }
            }
            catch { }
            return TMP_Settings.defaultFontAsset;
        }

        private void EnsureTravelBarBuilt()
        {
            if (_travelCanvasGo != null) return;
            var font = FindGameChineseFont();

            _travelCanvasGo = new GameObject("EM_AutoTravel_UGUI_Canvas");
            UnityEngine.Object.DontDestroyOnLoad(_travelCanvasGo);
            var canvas = _travelCanvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 28500;
            var scaler = _travelCanvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _travelCanvasGo.AddComponent<GraphicRaycaster>();

            _travelPanelGo = new GameObject("TravelBar");
            _travelPanelGo.transform.SetParent(_travelCanvasGo.transform, false);
            var prt = _travelPanelGo.AddComponent<RectTransform>();
            prt.anchorMin = new Vector2(0.5f, 0f);
            prt.anchorMax = new Vector2(0.5f, 0f);
            prt.pivot = new Vector2(0.5f, 0f);
            prt.sizeDelta = new Vector2(760f, 106f);
            prt.anchoredPosition = new Vector2(0f, 26f);
            var pImg = _travelPanelGo.AddComponent<Image>();
            pImg.color = new Color(0.06f, 0.10f, 0.18f, 0.96f);

            var titleGo = new GameObject("Title");
            titleGo.transform.SetParent(_travelPanelGo.transform, false);
            var trt = titleGo.AddComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(0.5f, 1f);
            trt.offsetMin = new Vector2(16f, -42f);
            trt.offsetMax = new Vector2(-16f, -8f);
            _travelTitleTxt = titleGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _travelTitleTxt.font = font;
            _travelTitleTxt.fontSize = 18f;
            _travelTitleTxt.color = new Color(0.92f, 0.96f, 1f, 1f);
            _travelTitleTxt.alignment = TextAlignmentOptions.MidlineLeft;

            _btn1Txt = CreateTravelButton(_travelPanelGo.transform, font, new Vector2(16f, 12f), new Vector2(356f, 42f),
                new Color(0.11f, 0.45f, 0.72f, 1f), () =>
                {
                    if (_shownSubject == DialogSubject.business_class_tickets) ApplyAndRememberTicket(TravelTicketMode.FirstClass);
                    else if (_shownSubject == DialogSubject.five_star_hotel) ApplyAndRememberHotel(TravelHotelMode.FiveStar);
                });

            _btn2Txt = CreateTravelButton(_travelPanelGo.transform, font, new Vector2(388f, 12f), new Vector2(356f, 42f),
                new Color(0.20f, 0.28f, 0.40f, 1f), () =>
                {
                    if (_shownSubject == DialogSubject.business_class_tickets) ApplyAndRememberTicket(TravelTicketMode.BusinessOrEconomy);
                    else if (_shownSubject == DialogSubject.five_star_hotel) ApplyAndRememberHotel(TravelHotelMode.FourStar);
                });

            _travelPanelGo.SetActive(false);
        }

        private static TextMeshProUGUI CreateTravelButton(Transform parent, TMP_FontAsset font, Vector2 pos, Vector2 size, Color bgColor, Action onClick)
        {
            var go = new GameObject("TravelBtn");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.color = bgColor;
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener((UnityAction)(() => { try { onClick(); } catch { } }));

            var tGo = new GameObject("Label");
            tGo.transform.SetParent(go.transform, false);
            var trt = tGo.AddComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(8f, 2f);
            trt.offsetMax = new Vector2(-8f, -2f);
            var txt = tGo.AddComponent<TextMeshProUGUI>();
            if (font != null) txt.font = font;
            txt.fontSize = 17f;
            txt.color = Color.white;
            txt.alignment = TextAlignmentOptions.Center;
            return txt;
        }

        private static void ApplyAndRememberTicket(TravelTicketMode mode)
        {
            try
            {
                PatchConfig.TicketMode.Value = mode;
                var talk = AutoTravelHooks.ActiveTravelDialog;
                if (talk == null || talk.IsEnd)
                {
                    AutoTravelHooks.ActiveTravelDialog = null;
                    AutoTravelHooks.ActiveTravelSubject = null;
                    return;
                }
                AutoTravelHooks.ActiveTravelDialog = null;
                AutoTravelHooks.ActiveTravelSubject = null;
                string dyn = talk.Messages?.Count > 0 ? talk.Messages.get_Item(talk.Messages.Count - 1)?.DynamicValue : null;
                var team = TalkEventEngine.TravellingTeamOf(dyn);
                if (AutoTravelHooks.ExecuteTicketBooking(mode == TravelTicketMode.FirstClass, team, "OneClick-UI"))
                {
                    try { AutoTravelHooks.ActiveTalkContent?.ClickIgnore(); } catch { }
                }
            }
            catch { }
        }

        private static void ApplyAndRememberHotel(TravelHotelMode mode)
        {
            try
            {
                PatchConfig.HotelMode.Value = mode;
                var talk = AutoTravelHooks.ActiveTravelDialog;
                if (talk == null || talk.IsEnd)
                {
                    AutoTravelHooks.ActiveTravelDialog = null;
                    AutoTravelHooks.ActiveTravelSubject = null;
                    return;
                }
                AutoTravelHooks.ActiveTravelDialog = null;
                AutoTravelHooks.ActiveTravelSubject = null;
                string dyn = talk.Messages?.Count > 0 ? talk.Messages.get_Item(talk.Messages.Count - 1)?.DynamicValue : null;
                var team = TalkEventEngine.TravellingTeamOf(dyn);
                if (AutoTravelHooks.ExecuteHotelBooking(mode == TravelHotelMode.FiveStar, team, "OneClick-UI"))
                {
                    try { AutoTravelHooks.ActiveTalkContent?.ClickIgnore(); } catch { }
                }
            }
            catch { }
        }
    }

    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInDependency(EM.Framework.FrameworkInfo.Guid)]
    [BepInDependency(SafeProbe.BridgeGuid, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class ZhAndVrsPlugin : BasePlugin
    {
        public const string PluginGuid = "com.esportsmanager.modkit.zhandvrspatch";
        public const string PluginName = "EM Full ZH, VRS Realism & AutoTravel";
        public const string PluginVersion = "1.0.0";

        private static ManualLogSource _staticLog;
        private Harmony _harmony;

        public static void ReloadNow()
        {
            if (_staticLog != null)
                TextTransformer.LoadExternalDictionaries(_staticLog);
            LocalizationAndVrsHooks.TryInjectStringTables(force: true);
            LocalizationAndVrsHooks.RefreshRoundTacticDescription(force: true);
        }

        public override void Load()
        {
            PatchConfig.EnableFullZh = Config.Bind("Localization", "EnableFullZh", true, "启用完整汉化覆写注入");
            PatchConfig.EnableTacticsZh = Config.Bind("Localization", "EnableTacticsZh", true, "启用战术与策略选择界面完全汉化");
            PatchConfig.EnableVrsTextRealism = Config.Bind("VRS", "EnableVrsTextRealism", true, "将游戏内假名 ERS 全部真实化为 VRS / Valve 地区排名");
            PatchConfig.EnableVrsAlgoRealism = Config.Bind("VRS", "EnableVrsAlgoRealism", true, "启用 Valve 官方 VRS 规则参数对齐（滚动窗口/核心阵容/Tier权重）");
            PatchConfig.VrsWindowDays = Config.Bind("VRS", "WindowDays", 180, "VRS 有效统计滚动窗口天数（Valve 官方 6 个月 = 180 天）");
            PatchConfig.VrsGraceDays = Config.Bind("VRS", "GraceDays", 30, "VRS 新近比赛全权重宽限天数");
            PatchConfig.VrsBucketSize = Config.Bind("VRS", "BucketSize", 10, "VRS 有效赛事/对手桶容量（Valve 官方 Top 10）");
            PatchConfig.VrsPrizePoolCap = Config.Bind("VRS", "PrizePoolCap", 1000000.0, "VRS 单赛事奖金池计算上限（美元）");
            PatchConfig.VrsCoreSize = Config.Bind("VRS", "CoreSize", 3, "VRS 阵容核心人数继承门槛（Valve 官方 3/5 人）");
            PatchConfig.TierWeightMajor = Config.Bind("VRS", "TierWeightMajor", 1.20, "Major 权重倍率");
            PatchConfig.TierWeightT1 = Config.Bind("VRS", "TierWeightT1", 1.08, "T1 线下大赛权重倍率");
            PatchConfig.TierWeightT2 = Config.Bind("VRS", "TierWeightT2", 1.00, "T2 赛事权重倍率");
            PatchConfig.TierWeightT3 = Config.Bind("VRS", "TierWeightT3", 0.88, "T3 赛事权重倍率");
            PatchConfig.TierWeightT4 = Config.Bind("VRS", "TierWeightT4", 0.72, "T4 线上草根赛权重倍率（降低刷分注水）");

            PatchConfig.TicketMode = Config.Bind("AutoTravel", "TicketPreference", TravelTicketMode.Ask, "机票自动预订策略: Ask / FirstClass(头等舱) / BusinessOrEconomy(经济商务舱)");
            PatchConfig.HotelMode = Config.Bind("AutoTravel", "HotelPreference", TravelHotelMode.Ask, "酒店自动预订策略: Ask / FiveStar(五星酒店) / FourStar(四星酒店)");
            PatchConfig.SilenceTravelConfirmEmails = Config.Bind("AutoTravel", "SilenceTravelConfirmEmails", true, "自动预订机票/酒店后静默回执确认邮件，不再弹红点");

            var gate = EM.Sdk.CompatibilityGate.Check(Log, PluginName);
            Log.LogInfo($"[{PluginName}] CompatibilityGate Passed={gate.Passed} Unity={gate.ReportedUnityVersion}");

            _staticLog = Log;
            TextTransformer.LoadExternalDictionaries(Log);

            _harmony = new Harmony(PluginGuid);
            LocalizationAndVrsHooks.Install(_harmony, Log);
            AutoTravelHooks.Install(_harmony, Log);

            ClassInjector.RegisterTypeInIl2Cpp<ZhVrsRuntimeBehaviour>();
            AddComponent<ZhVrsRuntimeBehaviour>();

            // Hook into AI Bridge hot-reload & health (guarded safely when optional EM.AiBridgeProbe is absent)
            SafeProbe.RegisterBridgeHooks(
                ReloadNow,
                () => new
                {
                    module = PluginName,
                    fullZh = PatchConfig.EnableFullZh.Value,
                    tacticsZh = PatchConfig.EnableTacticsZh.Value,
                    vrsText = PatchConfig.EnableVrsTextRealism.Value,
                    vrsAlgo = PatchConfig.EnableVrsAlgoRealism.Value,
                    ticketMode = PatchConfig.TicketMode.Value.ToString(),
                    hotelMode = PatchConfig.HotelMode.Value.ToString()
                });

            Log.LogInfo($"[{PluginName}] Ready.");
        }

        public override bool Unload()
        {
            _harmony?.UnpatchSelf();
            return base.Unload();
        }
    }
}
