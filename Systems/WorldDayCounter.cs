using System;
using Terraria;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace LLL.Systems
{
    /// <summary>
    /// 原版没有累计天数数据，这里按世界维护一个“第几天”计数。
    /// 第一次进入世界视为第 1 天，之后在每天 04:30 的新一天切换时加 1，并随世界存档保存。
    /// </summary>
    public class WorldDayCounter : ModSystem
    {
        private const string SaveKey = "WorldDay";

        public static int CurrentDay { get; private set; } = 1;

        private static bool _baselineInitialized;
        private static bool _lastDayTime;

        public override void ClearWorld()
        {
            Reset();
        }

        public override void OnWorldLoad()
        {
            Reset();
        }

        public override void OnWorldUnload()
        {
            Reset();
        }

        public override void SaveWorldData(TagCompound tag)
        {
            if (CurrentDay > 1)
                tag[SaveKey] = CurrentDay;
        }

        public override void LoadWorldData(TagCompound tag)
        {
            CurrentDay = tag.ContainsKey(SaveKey) ? Math.Max(1, tag.GetInt(SaveKey)) : 1;
            _baselineInitialized = false;
        }

        public override void PostUpdateEverything()
        {
            if (Main.gameMenu)
                return;

            if (!_baselineInitialized)
            {
                _lastDayTime = Main.dayTime;
                _baselineInitialized = true;
                return;
            }

            bool isDayTime = Main.dayTime;
            if (isDayTime && !_lastDayTime)
                CurrentDay++;

            _lastDayTime = isDayTime;
        }

        private static void Reset()
        {
            CurrentDay = 1;
            _baselineInitialized = false;
        }
    }
}
