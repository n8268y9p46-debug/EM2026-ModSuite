using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace EM.HullRealizationSupplement
{
    public static class SupplementConfig
    {
        public static ConfigEntry<KeyCode> DashboardHotkey;

        // VRS Regional & Major Rules
        public static ConfigEntry<bool> EnableRegionalMajorQuotas;
        public static ConfigEntry<bool> EnableCrossRegionCooldown;
        public static ConfigEntry<bool> EnableTorThirdPartyRules;
        public static ConfigEntry<bool> EnforceTop12BanInTier2Plus;

        // VRS Math & Display
        public static ConfigEntry<bool> EnableSeriesMapScoreWeighting;
        public static ConfigEntry<bool> FixRedZeroVrsDisplay;
        public static ConfigEntry<bool> ShowSubOneDecimalHint;

        // Sponsors
        public static ConfigEntry<bool> DefaultMonthlySponsorIncome;
    }

    internal static class Il2CppListHelper
    {
        public static List<T> ToManaged<T>(Il2CppSystem.Collections.Generic.List<T> src)
        {
            var res = new List<T>();
            if (src == null) return res;
            int count = src.Count;
            if (count > 0) res.Capacity = count;
            for (int i = 0; i < count; i++)
                res.Add(src.get_Item(i));
            return res;
        }

        public static List<T> ToManaged<T>(Il2CppSystem.Collections.Generic.IReadOnlyList<T> src) where T : Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase
        {
            var res = new List<T>();
            if (src == null) return res;
            var concrete = src.TryCast<Il2CppSystem.Collections.Generic.List<T>>();
            if (concrete != null) return ToManaged(concrete);

            var enumerable = src.TryCast<Il2CppSystem.Collections.IEnumerable>();
            if (enumerable != null)
            {
                var en = enumerable.GetEnumerator();
                if (en != null)
                {
                    while (en.MoveNext())
                    {
                        var cur = en.Current;
                        if (cur != null)
                        {
                            var item = cur.TryCast<T>();
                            if (item != null) res.Add(item);
                        }
                    }
                }
            }
            return res;
        }

        public static DateTime ToManagedDate(Il2CppSystem.DateTime dt)
        {
            try
            {
                if (dt.Year < 1900 || dt.Year > 2200) return DateTime.MinValue;
                return new DateTime(dt.Year, dt.Month, dt.Day);
            }
            catch
            {
                return DateTime.MinValue;
            }
        }
    }

    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class HullRealizationSupplementPlugin : BasePlugin
    {
        public const string PluginGuid = "com.esportsmanager.hullrealizationsupplement";
        public const string PluginName = "Hull realization supplement";
        public const string PluginVersion = "1.0.0";

        private Harmony _harmony;

        public override void Load()
        {
            SupplementConfig.DashboardHotkey = Config.Bind("UI", "DashboardHotkey", KeyCode.F10,
                "打开/关闭 Hull realization supplement 区域 VRS 榜单与 Major 名额面板的快捷键");

            SupplementConfig.EnableRegionalMajorQuotas = Config.Bind("VRS_Major", "EnableRegionalMajorQuotas", true,
                "启用 CS2 2025/06 Major 补充规则书：三大赛区(欧/美/亚) VRS 直邀、Stage 1 固定保底(6欧/6美/4亚) + 上届战绩动态浮动 Stage 2/3 名额 + 全球 VRS 排种");
            SupplementConfig.EnableCrossRegionCooldown = Config.Bind("VRS_Major", "EnableCrossRegionCooldown", true,
                "启用 2026/10 跨赛区 3 个自然月冷却期：3 人核心若过去 3 个月曾在其他赛区 VRS 上榜，则暂不可占新赛区 Major 席位");
            SupplementConfig.EnableTorThirdPartyRules = Config.Bind("VRS_TOR", "EnableTorThirdPartyRules", true,
                "启用 Valve TOR 第三方赛事邀请规范：绝对顺位严禁跳队、区域/子区域赛事按 VRS 赛区筛选、拒邀后不得通过顺延反悔");
            SupplementConfig.EnforceTop12BanInTier2Plus = Config.Bind("VRS_TOR", "EnforceTop12BanInTier2Plus", true,
                "遵循 Valve TOR 红线：全球 VRS 前 12 名战队严禁受邀参加 Tier 2 及以下级别第三方赛事");

            SupplementConfig.EnableSeriesMapScoreWeighting = Config.Bind("VRS_Math", "EnableSeriesMapScoreWeighting", true,
                "启用 BO1/BO3/BO5 赛制与小图比分权重调制（BO3 2:0 > 2:1、BO5 3:0 > 3:1 > 3:2），同时保留真实连续浮点 VRS 计算");
            SupplementConfig.FixRedZeroVrsDisplay = Config.Bind("VRS_Display", "FixRedZeroVrsDisplay", true,
                "修复强弱悬殊对局真实变动落在 (-0.5, +0.5) 显示为红色 0 的误导界面：胜方中性绿 +0、败方中性灰 -0、无效赛中性灰 0");
            SupplementConfig.ShowSubOneDecimalHint = Config.Bind("VRS_Display", "ShowSubOneDecimalHint", false,
                "当有效比赛 VRS 变动绝对值小于 0.5 时显示 1 位小数（如 +0.2 / -0.2）；关闭则按 HLTV 惯例显示 +0 / -0");

            SupplementConfig.DefaultMonthlySponsorIncome = Config.Bind("Sponsors", "DefaultMonthlySponsorIncome", true,
                "签约赞助商默认按月发放基础月费，不再要求先完成全部赞助商任务（赞助商任务仍保留为额外里程碑奖励）");

            CareerVrsStateStore.Initialize(Log);

            _harmony = new Harmony(PluginGuid);
            MajorAndTorInvitationEngine.Initialize(_harmony, Log);
            VrsMathAndDisplayModule.Initialize(_harmony, Log);
            SponsorRetainerModule.Initialize(_harmony, Log);
            HomeRegionalRankingUiModule.Initialize(_harmony, Log);

            ClassInjector.RegisterTypeInIl2Cpp<VrsSupplementUiBehaviour>();
            AddComponent<VrsSupplementUiBehaviour>();

            Log.LogInfo($"[{PluginName}] v{PluginVersion} loaded cleanly (standalone). Press {SupplementConfig.DashboardHotkey.Value} in-game for Regional VRS & Major Quota Dashboard.");
        }

        public override bool Unload()
        {
            _harmony?.UnpatchSelf();
            return base.Unload();
        }
    }
}
