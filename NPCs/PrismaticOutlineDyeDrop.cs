using LLL.Items;
using Terraria;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.ModLoader;

namespace LLL.NPCs
{
    /// <summary>
    /// 棱彩轮廓染料的获取方式：游戏时间处于白天 11:00–13:00 或夜晚 23:00–01:00 时，
    /// 击杀会正常掉落钱币的敌对 NPC，有 1% 概率额外掉落 1 个。
    /// 小动物、雕像生成的 NPC、城镇或友好 NPC 不参与。
    /// </summary>
    public class PrismaticOutlineDyeDrop : GlobalNPC
    {
        private const int DropChanceDenominator = 100;

        public override void ModifyGlobalLoot(GlobalLoot globalLoot)
        {
            globalLoot.Add(ItemDropRule.ByCondition(
                new OutlineDyeDropCondition(),
                ModContent.ItemType<PrismaticOutlineDye>(),
                chanceDenominator: DropChanceDenominator,
                minimumDropped: 1,
                maximumDropped: 1));
        }

        private sealed class OutlineDyeDropCondition : IItemDropRuleCondition
        {
            public bool CanDrop(DropAttemptInfo info)
            {
                return IsActiveDropTime() && IsEligibleCoinDropper(info.npc);
            }

            public bool CanShowItemDropInUI()
            {
                // 全局规则本身不进入单个 NPC 的图鉴掉落列表；这里也显式隐藏，避免限时秘密掉落被列出。
                return false;
            }

            public string GetConditionDescription()
            {
                return null;
            }
        }

        private static bool IsActiveDropTime()
        {
            // 与游戏时钟一致：白天从 04:30 开始（54000 tick），夜晚从 19:30 开始（32400 tick）。
            // 换算为 24 小时制后的有效窗口是 [11:00, 13:00) 与 [23:00, 01:00)。
            double rawHours = (Main.time + (Main.dayTime ? 0.0 : 54000.0)) / 86400.0 * 24.0;
            double hour24 = (rawHours + 4.5) % 24.0;

            if (Main.dayTime)
                return hour24 >= 11.0 && hour24 < 13.0;

            return hour24 >= 23.0 || hour24 < 1.0;
        }

        private static bool IsEligibleCoinDropper(NPC npc)
        {
            if (npc == null)
                return false;

            // 排除城镇 NPC、类城镇 NPC（如老人、骷髅商人、旅商）以及友好 NPC。
            if (npc.townNPC || npc.isLikeATownNPC || npc.friendly)
                return false;

            // 排除雕像生成的怪物。
            if (npc.SpawnedFromStatue)
                return false;

            // 排除小动物，以及可被虫网捕捉的 NPC（防止部分模组小动物漏标 CountsAsCritter）。
            if (NPCID.Sets.CountsAsCritter[npc.type] || npc.catchItem > 0)
                return false;

            // 原版 NPC.value 决定击杀时自然掉落的钱币；
            // extraValue 是它捡到的钱，二者任一大于 0 都说明击杀后会掉钱币。
            return npc.value > 0 || npc.extraValue > 0;
        }
    }
}
