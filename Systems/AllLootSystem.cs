using Terraria;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using LLL;

namespace LLL.Systems
{
    /// <summary>
    /// 「全部战利品掉落」：把每只敌怪掉落表里所有规则的概率改成 100%。
    ///
    /// 【实现思路】
    /// 原版的掉落是一棵规则树（CommonDrop、N 选 1、序列规则、条件包装……），
    /// 每条叶子规则自己带着"概率分母"。我们不去重建规则，只是把分母改成 1，
    /// 于是：
    ///   · 触发条件（专家模式 / 肉后 / 世界邪恶 / 事件）原样保留 —— 判断是游戏自己的代码；
    ///   · 数量区间（amountDroppedMinimum / Maximum）原样保留 —— 和概率是两个独立字段；
    ///   · 不会重复掉落 —— 因为改的就是原版规则本身，不是额外补发。
    ///
    /// 【为什么在进世界时改，而不是在 ModifyNPCLoot 里改】
    /// ModifyNPCLoot 是各模组按加载顺序依次调用的，那时改只能覆盖到"前面已经注册的规则"；
    /// 等世界加载完再统一扫一遍，所有模组的规则都已经就位，覆盖面最完整。
    ///
    /// 【已知边界】
    ///   · 其它模组注册的「全局掉落」（对所有怪生效的规则）不处理：它们的规则实例是共享的，
    ///     改了会连 Boss 一起改，和「是否包含 Boss」的开关冲突。
    ///   · Boss 常用的 DropOneByOne 规则，概率藏在 parameters 结构体里（不是普通字段），
    ///     这里不处理；这类规则原本就多是必掉的数量型掉落。
    ///   · 金币、红心走的是另一套流程，不受影响。
    /// </summary>
    public class AllLootSystem : ModSystem
    {
        /// <summary>递归深度上限，纯粹是防御性措施（正常规则树不超过 10 层）。</summary>
        private const int MaxDepth = 12;

        public override void OnWorldLoad()
        {
            LLLServerConfig config = ModContent.GetInstance<LLLServerConfig>();
            if (!config.EnableAllLootDrops) return;

            int npcCount = NPCID.Count;
            int forcedRules = 0;
            int visitedNpcs = 0;

            for (int type = 0; type < npcCount; type++)
            {
                if (!ContentSamples.NpcsByNetId.TryGetValue(type, out NPC sample) || sample == null)
                    continue;

                // 是否跳过 Boss
                if (!config.AllLootIncludeBoss && sample.boss)
                    continue;

                visitedNpcs++;

                foreach (IItemDropRule rule in Main.ItemDropsDB.GetRulesForNPCID(type, false))
                    forcedRules += ForceRule(rule, 0);
            }

            string logKey = config.AllLootIncludeBoss
                ? "Mods.LLL.Logs.AllLootProcessedWithBoss"
                : "Mods.LLL.Logs.AllLootProcessedWithoutBoss";

            Mod.Logger.Info(Language.GetTextValue(logKey, visitedNpcs, forcedRules));
        }

        /// <summary>
        /// 递归把一条规则（以及它链上 / 分支里的子规则）的概率改成 100%。
        /// 返回被改动的字段数量，仅用于日志。
        /// </summary>
        private static int ForceRule(IItemDropRule rule, int depth)
        {
            if (rule == null || depth > MaxDepth) return 0;

            int changed = 0;

            switch (rule)
            {
                // 最常见的"1/N 掉某件物品"（ItemDropWithConditionRule 是它的子类，会走这里）
                case CommonDrop common:
                    changed += ForceToOne(ref common.chanceDenominator);
                    changed += ForceToOne(ref common.chanceNumerator);
                    break;

                case OneFromOptionsDropRule oneOption:
                    changed += ForceToOne(ref oneOption.chanceDenominator);
                    changed += ForceToOne(ref oneOption.chanceNumerator);
                    break;

                case FewFromOptionsDropRule fewOptions:
                    changed += ForceToOne(ref fewOptions.chanceDenominator);
                    changed += ForceToOne(ref fewOptions.chanceNumerator);
                    break;

                case OneFromRulesRule oneRule:
                    changed += ForceToOne(ref oneRule.chanceDenominator);
                    changed += ForceToOne(ref oneRule.chanceNumerator);
                    if (oneRule.options != null)
                        foreach (IItemDropRule sub in oneRule.options)
                            changed += ForceRule(sub, depth + 1);
                    break;

                case FewFromRulesRule fewRules:
                    changed += ForceToOne(ref fewRules.chanceDenominator);
                    if (fewRules.options != null)
                        foreach (IItemDropRule sub in fewRules.options)
                            changed += ForceRule(sub, depth + 1);
                    break;

                case SequentialRulesRule sequential:
                    changed += ForceToOne(ref sequential.chanceDenominator);
                    if (sequential.rules != null)
                        foreach (IItemDropRule sub in sequential.rules)
                            changed += ForceRule(sub, depth + 1);
                    break;

                case SequentialRulesNotScalingWithLuckRule sequentialLuck:
                    changed += ForceToOne(ref sequentialLuck.chanceDenominator);
                    changed += ForceToOne(ref sequentialLuck.chanceNumerator);
                    if (sequentialLuck.rules != null)
                        foreach (IItemDropRule sub in sequentialLuck.rules)
                            changed += ForceRule(sub, depth + 1);
                    break;

                // 难度分流：两个分支都要处理，具体走哪支由游戏自己判断
                case DropBasedOnExpertMode expertMode:
                    changed += ForceRule(expertMode.ruleForNormalMode, depth + 1);
                    changed += ForceRule(expertMode.ruleForExpertMode, depth + 1);
                    break;

                case DropBasedOnMasterMode masterMode:
                    changed += ForceRule(masterMode.ruleForDefault, depth + 1);
                    changed += ForceRule(masterMode.ruleForMasterMode, depth + 1);
                    break;

                case DropBasedOnMasterAndExpertMode masterAndExpert:
                    changed += ForceRule(masterAndExpert.ruleForDefault, depth + 1);
                    changed += ForceRule(masterAndExpert.ruleForExpertmode, depth + 1);
                    changed += ForceRule(masterAndExpert.ruleForMasterMode, depth + 1);
                    break;

                // 包了一层"至少成功一个"的规则组：本身没有概率字段，递归子规则即可
                case AlwaysAtleastOneSuccessDropRule always:
                    if (always.rules != null)
                        foreach (IItemDropRule sub in always.rules)
                            changed += ForceRule(sub, depth + 1);
                    break;

                // 金币与"什么都不掉"不参与
                case CoinsRule:
                case DropNothing:
                    return changed;
            }

            // 链式规则（LeadingConditionRule 的子规则也挂在这里）
            if (rule.ChainedRules != null)
            {
                foreach (IItemDropRuleChainAttempt chain in rule.ChainedRules)
                    changed += ForceRule(chain.RuleToChain, depth + 1);
            }

            return changed;
        }

        /// <summary>把概率分子/分母改成 1（已经是 1 则不动），返回改动计数。</summary>
        private static int ForceToOne(ref int field)
        {
            if (field == 1) return 0;
            field = 1;
            return 1;
        }
    }
}
