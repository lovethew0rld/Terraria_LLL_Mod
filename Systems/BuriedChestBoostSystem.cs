using System;
using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Terraria.ModLoader;
using Terraria.WorldBuilding;
using LLL;

namespace LLL.Systems
{
    /// <summary>
    /// 新建世界时把“独立埋藏宝箱”和“地狱宝箱”的数量翻倍。
    ///
    /// 原版 “Buried Chests” 世界生成步骤从 GameConfiguration 读取 4 个区间：
    ///   CaveHouseCount（地下小屋）/ CaveChestCount（独立埋藏宝箱）/
    ///   UnderworldChestCount（地狱宝箱）/ AdditionalDesertHouseCount（沙漠额外小屋）。
    /// 本系统只放大 CaveChestCount 和 UnderworldChestCount 的 Min/Max（×2），
    /// 小屋相关区间保持原样，所以只会多出宝箱，不会多出地下小屋/沙漠小屋。
    ///
    /// 实现：WorldGenConfiguration 把配置 JSON 放在私有字段 _passRoot 里，每个 pass
    /// 真正执行时才从 JSON 反序列化区间。这里在 ModifyWorldGenTasks（此时配置已加载、
    /// 所有 pass 尚未执行）反射拿到 _passRoot，修改这两个区间的 Min/Max。
    /// 原有的按世界尺寸缩放逻辑（WorldArea / WorldWidth）不变。
    /// 找不到字段或键时只记录警告、保持原版数量，绝不阻塞或破坏世界生成。
    /// </summary>
    public class BuriedChestBoostSystem : ModSystem
    {
        private const string LogPrefix = "[埋藏宝箱翻倍] ";
        private const string PassName = "Buried Chests";
        private const string CaveChestKey = "CaveChestCount";
        private const string UnderworldChestKey = "UnderworldChestCount";
        private const string MinKey = "Min";
        private const string MaxKey = "Max";
        private const string PassRootFieldName = "_passRoot";
        private const int Multiplier = 2;

        private static readonly BindingFlags PassRootFieldFlags =
            BindingFlags.Instance | BindingFlags.NonPublic;

        private static FieldInfo _passRootField;

        /// <summary>已经翻倍过的配置实例，防止同一次世界生成里被重复翻倍。</summary>
        private static WorldGenConfiguration _boostedConfiguration;

        public override void ModifyWorldGenTasks(List<GenPass> tasks, ref double totalWeight)
        {
            // GenVars.configuration 已在 WorldGen.GenerateWorld 开头加载完毕，
            // 而 “Buried Chests” pass 还没执行；此刻改 JSON 区间正好在它读取之前生效。
            TryDoubleBuriedChests();
        }

        private void TryDoubleBuriedChests()
        {
            try
            {
                LLLServerConfig config = ModContent.GetInstance<LLLServerConfig>();
                if (!config.EnableBuriedChestBoost)
                {
                    Mod.Logger.Info(LogPrefix + "开关未开启，保持原版宝箱数量。");
                    return;
                }

                WorldGenConfiguration configuration = GenVars.configuration;
                if (configuration == null)
                {
                    Mod.Logger.Warn(LogPrefix + "GenVars.configuration 为空，跳过宝箱数量翻倍。");
                    return;
                }

                if (ReferenceEquals(configuration, _boostedConfiguration))
                    return;

                if (_passRootField == null)
                    _passRootField = typeof(WorldGenConfiguration).GetField(PassRootFieldName, PassRootFieldFlags);

                if (_passRootField == null || _passRootField.GetValue(configuration) is not JObject passRoot)
                {
                    Mod.Logger.Warn(LogPrefix + "找不到世界生成配置的 Passes 数据（游戏版本可能已变化），保持原版宝箱数量。");
                    return;
                }

                if (passRoot[PassName] is not JObject buriedChests)
                {
                    Mod.Logger.Warn(LogPrefix + "世界生成配置里找不到“Buried Chests”步骤，保持原版宝箱数量。");
                    return;
                }

                var changed = new List<string>();
                if (DoubleRange(buriedChests, CaveChestKey, out string caveLog))
                    changed.Add(caveLog);
                if (DoubleRange(buriedChests, UnderworldChestKey, out string underworldLog))
                    changed.Add(underworldLog);

                if (changed.Count > 0)
                {
                    _boostedConfiguration = configuration;
                    Mod.Logger.Info(LogPrefix + string.Join("；", changed) + "（实际数量仍按世界尺寸缩放）");
                }
            }
            catch (Exception exception)
            {
                Mod.Logger.Error(LogPrefix + "修改世界生成配置失败，保持原版宝箱数量。", exception);
            }
        }

        private bool DoubleRange(JObject passObject, string key, out string log)
        {
            log = string.Empty;

            if (passObject[key] is not JObject range)
            {
                Mod.Logger.Warn(LogPrefix + $"找不到区间 {key}，该项保持原版数量。");
                return false;
            }

            if (!TryGetInt(range, MinKey, out int min) || !TryGetInt(range, MaxKey, out int max))
            {
                Mod.Logger.Warn(LogPrefix + $"区间 {key} 的 Min/Max 不是数字，该项保持原版数量。");
                return false;
            }

            range[MinKey] = min * Multiplier;
            range[MaxKey] = max * Multiplier;
            log = $"{key} {min}~{max} → {min * Multiplier}~{max * Multiplier}";
            return true;
        }

        private static bool TryGetInt(JObject obj, string key, out int value)
        {
            value = 0;
            JToken token = obj[key];
            if (token == null)
                return false;

            if (token.Type == JTokenType.Integer)
            {
                value = token.Value<int>();
                return true;
            }

            return int.TryParse(token.ToString(), out value);
        }
    }
}
