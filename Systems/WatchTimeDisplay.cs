using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;

namespace LLL.Systems
{
    /// <summary>
    /// 统一定制所有怀表类 Watches 信息项的文字，是否显示天数和是否使用 24 小时制由配置决定。
    /// 两个开关默认关闭，此时完全保留原版显示；天数计数器本身始终记录世界天数。
    /// 时间精度仍遵循原版怀表等级：铜/锡为整点、银/钨为半小时、金/铂金及升级品为分钟。
    /// </summary>
    public class WatchTimeDisplay : GlobalInfoDisplay
    {
        public override void ModifyDisplayParameters(
            InfoDisplay currentDisplay,
            ref string displayValue,
            ref string displayName,
            ref Color displayColor,
            ref Color displayShadowColor)
        {
            if (currentDisplay != InfoDisplay.Watches)
                return;

            Player player = Main.LocalPlayer;
            if (player == null || !player.active || player.accWatch <= 0)
                return;

            LLLServerConfig config = ModContent.GetInstance<LLLServerConfig>();
            bool showDay = config.ShowWatchDay;
            bool use24Hour = config.Use24HourClock;
            if (!showDay && !use24Hour)
                return;

            // 原版时钟：白天 54000 tick，夜晚 32400 tick，合计 86400 tick；
            // 每天从 04:30 开始，因此把当前周期换算成小时后再加 4.5。
            double rawHours = (Main.time + (Main.dayTime ? 0.0 : 54000.0)) / 86400.0 * 24.0;
            double hour24 = (rawHours + 4.5) % 24.0;
            int totalMinutes = (int)(hour24 * 60.0) % 1440;
            int hour = totalMinutes / 60;
            int minute = totalMinutes % 60;
            int day = WorldDayCounter.CurrentDay;

            // 保留原版各档怀表的精度。
            int minuteShown = player.accWatch switch
            {
                1 => 0,
                2 when minute < 30 => 0,
                2 => 30,
                _ => minute
            };

            if (use24Hour)
            {
                string time24 = $"{hour:00}:{minuteShown:00}";
                displayValue = showDay ? $"{time24}（第{day}天）" : time24;
                return;
            }

            // 12 小时制 + 显示天数：8:00 第1天上午 / 8:30 第1天上午。
            // 如果 showDay 为 false，上面的早退已保留原版文字，因此这里必然需要附加天数。
            int hour12 = hour % 12;
            if (hour12 == 0)
                hour12 = 12;

            string period = hour < 12 ? "上午" : "下午";
            displayValue = $"{hour12}:{minuteShown:00} 第{day}天{period}";
        }
    }
}
