using System;
using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader;
using LLL;
using LLL.Systems;

namespace LLL.Items
{
    /// <summary>
    /// 战利品倍率全局类。
    /// 当 NPC 被击杀掉落物品时，根据服务器配置的 LootMultiplier 值，
    /// 将物品数量翻倍（或乘以指定倍数）。
    /// 由 LLLServerConfig.LootMultiplier 控制。
    ///
    /// 【额外战利品的修饰语（前缀）】
    /// 只处理“额外生成的那几份”，原本掉落的那一份完全不动。
    /// 每份额外副本都会从该物品的合法修饰语里随机取一个（可正面、可负面），
    /// 另有 25% 概率轮空（不带修饰语）。
    /// 只有能附魔的物品会参与：武器、带伤害的镐/斧/锤、饰品；鱼竿与时装不附魔。
    /// </summary>
    public class LootMultiplier : GlobalItem
    {
        /// <summary>
        /// 防止递归重复触发的标志。
        /// 因为 OnSpawn 中调用 Item.NewItem 会再次触发 OnSpawn，需防止无限循环。
        /// </summary>
        private static bool isSpawningDouble = false;

        /// <summary>
        /// 物品生成时的钩子（包括从宝箱、掉落、合成等来源）。
        /// 这里只处理 NPC 掉落来源的战利品。
        /// </summary>
        public override void OnSpawn(Item item, IEntitySource source)
        {
            // 若当前正在执行翻倍操作，直接返回以防递归
            if (isSpawningDouble) return;

            // 只处理 NPC 掉落来源
            if (source is not EntitySource_Loot lootSource || lootSource.Entity is not NPC npc) return;

            LLLServerConfig config = ModContent.GetInstance<LLLServerConfig>();

            int lootFactor = config.LootMultiplier;

            // 倍率 <=1 或物品是硬币（钱币）则跳过
            if (lootFactor <= 1) return;
            if (item.IsACoin) return;

            try
            {
                isSpawningDouble = true;

                if (item.maxStack <= 1)
                {
                    // 不可堆叠物品（武器、饰品）：逐份生成额外副本
                    for (int i = 0; i < lootFactor - 1; i++)
                    {
                        int extraIndex = Item.NewItem(source, npc.getRect(), item.type, item.stack);

                        // 只给“额外那几份”加修饰语。
                        // 必须等 NewItem 返回之后再改：原版在 NewItem 内部会先做一次 Prefix(0) 初始化。
                        if (extraIndex >= 0 && extraIndex < Main.maxItems)
                            ApplyPrefixToExtraLoot(Main.item[extraIndex]);
                    }
                }
                else
                {
                    // 可堆叠物品：总量放大后，按 maxStack 拆成若干份
                    SplitStack(item, lootFactor, source, npc);
                }
            }
            finally
            {
                isSpawningDouble = false; // 确保标志重置
            }
        }

        /// <summary>
        /// 可堆叠物品的倍率处理：总量 = 原数量 × 倍率。
        /// 第一份写回原物品本身，超出 maxStack 的部分再按 maxStack 拆成若干份生成。
        ///
        /// 【为什么要拆】
        /// 原版 <c>Item.NewItem</c> 不会把 stack 限制在 maxStack 以内（内部实现只做一次赋值），
        /// 直接 <c>item.stack *= factor</c> 会让地上出现一坨远超上限的堆叠，
        /// 拾取时还得反复抓。拆成合法堆叠更干净，也和原版掉大量金币的做法一致。
        /// </summary>
        private static void SplitStack(Item item, int factor, IEntitySource source, NPC npc)
        {
            long total = (long)item.stack * factor;
            int firstStack = (int)Math.Min(total, item.maxStack);

            item.stack = firstStack;
            long remaining = total - firstStack;

            while (remaining > 0)
            {
                int chunk = (int)Math.Min(remaining, item.maxStack);
                Item.NewItem(source, npc.getRect(), item.type, chunk);
                remaining -= chunk;
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // 额外战利品的修饰语（前缀）
        // ═══════════════════════════════════════════════════════════════

        /// <summary>给“额外复制出来的那一份”战利品加修饰语（随机，另有 25% 概率不加）。</summary>
        /// <param name="item">刚生成的额外副本。</param>
        private static void ApplyPrefixToExtraLoot(Item item)
        {
            if (item == null || item.IsAir) return;
            if (!CanHaveModifier(item)) return;

            // 可能正面、可能负面、也可能轮空（返回 0，不加修饰语）
            int prefix = PrefixRegistry.Roll(item);

            if (prefix > 0)
                item.Prefix(prefix);
        }

        /// <summary>能附魔的物品：武器、带伤害的镐/斧/锤、饰品（鱼竿与时装不附魔）。</summary>
        private static bool CanHaveModifier(Item item)
        {
            if (item.vanity) return false;                                      // 时装 / 时装配饰
            if (item.accessory) return true;                                    // 饰品
            if (item.damage > 0) return true;                                   // 有伤害的武器与工具
            if (item.pick > 0 || item.axe > 0 || item.hammer > 0) return true;  // 万一有零伤害的工具
            return false;
        }
    }
}
