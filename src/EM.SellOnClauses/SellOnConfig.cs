using System;
using BepInEx.Configuration;
using UnityEngine;

namespace EM.SellOnClauses
{
    public static class SellOnConfig
    {
        public static ConfigEntry<bool> Enabled { get; private set; }
        public static ConfigEntry<KeyCode> PanelHotkey { get; private set; }
        public static ConfigEntry<int> MaxSellOnPercent { get; private set; }
        public static ConfigEntry<bool> EnableInboxNotifications { get; private set; }
        public static ConfigEntry<bool> ShowPopupHints { get; private set; }

        public static void Bind(ConfigFile config)
        {
            Enabled = config.Bind(
                "General",
                "Enabled",
                true,
                "启用永久转会二转分成系统（卸载本 DLL 即可完全关闭且不污染原版存档）。");

            PanelHotkey = config.Bind(
                "UI",
                "PanelHotkey",
                KeyCode.F4,
                "打开/关闭二转分成条款一览面板的快捷键（默认 F4）。");

            MaxSellOnPercent = config.Bind(
                "Negotiation",
                "MaxSellOnPercent",
                30,
                new ConfigDescription(
                    "允许在转会报价中设置的最大总价二转分成百分比（默认 30%）。",
                    new AcceptableValueRange<int>(10, 50)));

            EnableInboxNotifications = config.Bind(
                "Notifications",
                "EnableInboxNotifications",
                true,
                "当触发二次转会分成结算时，向游戏内收件箱发送财务到账/扣款通知邮件。");

            ShowPopupHints = config.Bind(
                "UI",
                "ShowPopupHints",
                true,
                "在转会报价弹窗的二转选择栏下方显示等效价值与对方接受度预估提示。");
        }

        public static int ClampPercent(int pct)
        {
            int max = MaxSellOnPercent != null ? Math.Clamp(MaxSellOnPercent.Value, 10, 50) : 30;
            return Math.Clamp(pct, 0, max);
        }
    }
}
