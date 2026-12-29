using System;
using System.Collections.Generic;
using System.Reflection;
using Terraria;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using LLL;

namespace LLL.Systems
{
    /// <summary>
    /// 「战利品掉落概率倍率」：按配置的倍率放大敌怪掉落规则自身的概率（封顶 100%）。
    ///
    /// 【处理范围】
    ///   · 每只敌怪的专属掉落规则（包含模组通过 ModifyNPCLoot 追加的规则）；
    ///   · 关闭「包含 Boss」时：跳过 Boss 的规则，同时跳过会作用于 Boss 的全局规则
    ///     （例如部分钥匙、魂），以及被 Boss 共用的规则实例；
    ///   · 开启「包含 Boss」时：Boss 与普通敌怪都处理，并连同全局规则一起处理。
    ///
    /// 【不处理】
    ///   · 金币规则、DropNothing；
    ///   · 数量区间（由 LootMultiplier 负责）、触发条件（专家/肉后/世界邪恶等）；
    ///   · 硬编码在 NPC 死亡流程里的掉落（钱、红心等）与宝藏袋/匣子的物品掉落表。
    ///
    /// 【只改一次】
    ///   掉落规则对象在加载后一直复用，直接乘会随着每次进世界越乘越大。
    ///   所以这里为每条规则记录第一次看到时的原始分子/分母，每次都从原始值计算目标概率。
    ///
    /// 【说明】
    ///   本系统按“规则自身的概率字段”乘倍率；如果一个掉落要连续通过多条概率规则
    ///   （例如父规则和子规则都有概率），两层都会各自放大，综合概率不一定严格等于
    ///   “原本综合概率 × 倍率”。条件包装、难度分流等自身没有概率的规则不受影响。
    /// </summary>
    public class LootChanceSystem : ModSystem
    {
        /// <summary>递归深度上限，纯粹是防御性措施（正常规则树不超过 10 层）。</summary>
        private const int MaxDepth = 16;

        /// <summary>
        /// 每条规则第一次被处理时的原始概率。
        /// 用引用相等比较，避免万一某个规则类型重写了 Equals 时把不同规则实例混在一起。
        /// </summary>
        private static readonly Dictionary<IItemDropRule, ChanceSnapshot> Originals =
            new Dictionary<IItemDropRule, ChanceSnapshot>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// DropOneByOne 的概率藏在私有字段里的 Parameters 结构体中：
        /// 公开的 parameters 属性只返回副本，不能直接 ref 修改，所以这里缓存其私有字段。
        /// </summary>
        private static readonly FieldInfo DropOneByOneParametersField = FindDropOneByOneParametersField();

        private sealed class ChanceSnapshot
        {
            public int Numerator;
            public int Denominator;
        }

        public override void OnWorldLoad()
        {
            LLLServerConfig config = ModContent.GetInstance<LLLServerConfig>();
            int multiplier = config.LootChanceMultiplier;

            // 1 倍 = 原版掉率，不需要改动任何规则
            if (multiplier <= 1) return;

            bool includeBoss = config.LootChanceIncludeBoss;

            // 关闭「包含 Boss」时，先收集所有“碰了会影响 Boss”的规则：
            // 1) 全局规则对所有敌怪生效，包括 Boss；
            // 2) 被多个 NPC 共用的规则实例，只要其中一个是 Boss，也要整体跳过。
            HashSet<IItemDropRule> excludedRules = null;
            if (!includeBoss)
            {
                excludedRules = NewIdentitySet();

                foreach (IItemDropRule rule in GetGlobalRules())
                    CollectRuleTree(rule, excludedRules, 0);

                foreach (KeyValuePair<int, NPC> pair in ContentSamples.NpcsByNetId)
                {
                    NPC sample = pair.Value;
                    if (sample == null || !sample.boss) continue;

                    foreach (IItemDropRule rule in Main.ItemDropsDB.GetRulesForNPCID(pair.Key, false))
                        CollectRuleTree(rule, excludedRules, 0);
                }
            }

            int changedFields = 0;
            HashSet<IItemDropRule> processed = NewIdentitySet();

            if (includeBoss)
            {
                // 全局规则只挂在所有 NPC 共用的列表里，不在每只怪的专属列表里，所以单独处理一次
                foreach (IItemDropRule rule in GetGlobalRules())
                    changedFields += ScaleRule(rule, multiplier, 0, excludedRules, processed);
            }

            HashSet<int> visitedTypes = new HashSet<int>();
            foreach (KeyValuePair<int, NPC> pair in ContentSamples.NpcsByNetId)
            {
                NPC sample = pair.Value;
                if (sample == null) continue;
                if (!includeBoss && sample.boss) continue;

                visitedTypes.Add(sample.type);

                // 第三个参数为 false：这里只取该 NPC 自己的规则，全局规则不重复处理
                foreach (IItemDropRule rule in Main.ItemDropsDB.GetRulesForNPCID(pair.Key, false))
                    changedFields += ScaleRule(rule, multiplier, 0, excludedRules, processed);
            }

            string logKey = includeBoss
                ? "Mods.LLL.Logs.LootChanceProcessedWithBoss"
                : "Mods.LLL.Logs.LootChanceProcessedWithoutBoss";

            Mod.Logger.Info(Language.GetTextValue(logKey, visitedTypes.Count, changedFields, multiplier));
        }

        public override void Unload()
        {
            Originals.Clear();
        }

        /// <summary>取得游戏全局掉落规则（对所有敌怪生效）。返回的是新列表，里面的规则仍是共享对象。</summary>
        private static List<IItemDropRule> GetGlobalRules()
        {
            return new GlobalLoot(Main.ItemDropsDB).Get(true);
        }

        private static HashSet<IItemDropRule> NewIdentitySet()
        {
            return new HashSet<IItemDropRule>(ReferenceEqualityComparer.Instance);
        }

        /// <summary>
        /// 递归把一条规则（以及它链上 / 分支里的子规则）的概率乘以倍率。
        /// 返回改动的概率字段数量，仅用于日志。
        /// </summary>
        private static int ScaleRule(IItemDropRule rule, int multiplier, int depth, HashSet<IItemDropRule> excludedRules, HashSet<IItemDropRule> processed)
        {
            if (rule == null || depth > MaxDepth) return 0;
            if (excludedRules != null && excludedRules.Contains(rule)) return 0;
            if (!processed.Add(rule)) return 0;

            int changed = 0;

            switch (rule)
            {
                // 常见的“分子/分母”概率规则。ItemDropWithConditionRule、CommonDropWithRerolls
                // 等子类也会走这里；条件、重抽次数、数量区间都不动。
                case CommonDrop common:
                    changed += ScaleExplicitChance(rule, ref common.chanceNumerator, ref common.chanceDenominator, multiplier);
                    break;

                case OneFromOptionsDropRule oneOption:
                    changed += ScaleExplicitChance(rule, ref oneOption.chanceNumerator, ref oneOption.chanceDenominator, multiplier);
                    break;

                case OneFromOptionsNotScaledWithLuckDropRule oneOptionNoLuck:
                    changed += ScaleExplicitChance(rule, ref oneOptionNoLuck.chanceNumerator, ref oneOptionNoLuck.chanceDenominator, multiplier);
                    break;

                case FewFromOptionsDropRule fewOptions:
                    changed += ScaleExplicitChance(rule, ref fewOptions.chanceNumerator, ref fewOptions.chanceDenominator, multiplier);
                    break;

                case FewFromOptionsNotScaledWithLuckDropRule fewOptionsNoLuck:
                    changed += ScaleExplicitChance(rule, ref fewOptionsNoLuck.chanceNumerator, ref fewOptionsNoLuck.chanceDenominator, multiplier);
                    break;

                case OneFromRulesRule oneRule:
                    changed += ScaleExplicitChance(rule, ref oneRule.chanceNumerator, ref oneRule.chanceDenominator, multiplier);
                    changed += ScaleRules(oneRule.options, multiplier, depth + 1, excludedRules, processed);
                    break;

                // 这两种规则只有分母字段（分子固定为 1），只能把分母缩成最接近的值
                case FewFromRulesRule fewRules:
                    changed += ScaleImplicitChance(rule, ref fewRules.chanceDenominator, multiplier);
                    changed += ScaleRules(fewRules.options, multiplier, depth + 1, excludedRules, processed);
                    break;

                case SequentialRulesRule sequential:
                    changed += ScaleImplicitChance(rule, ref sequential.chanceDenominator, multiplier);
                    changed += ScaleRules(sequential.rules, multiplier, depth + 1, excludedRules, processed);
                    break;

                case SequentialRulesNotScalingWithLuckRule sequentialLuck:
                    changed += ScaleExplicitChance(rule, ref sequentialLuck.chanceNumerator, ref sequentialLuck.chanceDenominator, multiplier);
                    changed += ScaleRules(sequentialLuck.rules, multiplier, depth + 1, excludedRules, processed);
                    break;

                // 概率藏在私有 Parameters 结构体里
                case DropOneByOne oneByOne:
                    changed += ScaleDropOneByOne(oneByOne, multiplier);
                    break;

                // 难度分流：两个 / 三个分支都处理，具体走哪支由游戏自己判断
                case DropBasedOnExpertMode expertMode:
                    changed += ScaleRule(expertMode.ruleForNormalMode, multiplier, depth + 1, excludedRules, processed);
                    changed += ScaleRule(expertMode.ruleForExpertMode, multiplier, depth + 1, excludedRules, processed);
                    break;

                case DropBasedOnMasterMode masterMode:
                    changed += ScaleRule(masterMode.ruleForDefault, multiplier, depth + 1, excludedRules, processed);
                    changed += ScaleRule(masterMode.ruleForMasterMode, multiplier, depth + 1, excludedRules, processed);
                    break;

                case DropBasedOnMasterAndExpertMode masterAndExpert:
                    changed += ScaleRule(masterAndExpert.ruleForDefault, multiplier, depth + 1, excludedRules, processed);
                    changed += ScaleRule(masterAndExpert.ruleForExpertmode, multiplier, depth + 1, excludedRules, processed);
                    changed += ScaleRule(masterAndExpert.ruleForMasterMode, multiplier, depth + 1, excludedRules, processed);
                    break;

                // 包了一层“至少成功一个”的规则组：本身没有概率字段，递归子规则即可
                case AlwaysAtleastOneSuccessDropRule always:
                    changed += ScaleRules(always.rules, multiplier, depth + 1, excludedRules, processed);
                    break;

                // 以下规则没有可缩放的概率字段：
                // CoinsRule（金币按数值发放）、DropNothing、FromOptionsWithoutRepeatsDropRule（必定抽若干项）
                case CoinsRule:
                case DropNothing:
                case FromOptionsWithoutRepeatsDropRule:
                    break;
            }

            // 链式规则（LeadingConditionRule 的子规则、.OnSuccess/.OnFailedRoll 挂的规则都在这里）
            if (rule.ChainedRules != null)
            {
                foreach (IItemDropRuleChainAttempt chain in rule.ChainedRules)
                    changed += ScaleRule(chain.RuleToChain, multiplier, depth + 1, excludedRules, processed);
            }

            return changed;
        }

        private static int ScaleRules(IItemDropRule[] rules, int multiplier, int depth, HashSet<IItemDropRule> excludedRules, HashSet<IItemDropRule> processed)
        {
            if (rules == null) return 0;

            int changed = 0;
            foreach (IItemDropRule sub in rules)
                changed += ScaleRule(sub, multiplier, depth, excludedRules, processed);
            return changed;
        }

        /// <summary>
        /// 处理同时有 chanceNumerator / chanceDenominator 的规则：
        /// 保持分母不变，把分子乘以倍率，封顶为分母（100%）。
        /// </summary>
        private static int ScaleExplicitChance(IItemDropRule rule, ref int numerator, ref int denominator, int multiplier)
        {
            if (denominator <= 0) return 0;

            if (!Originals.TryGetValue(rule, out ChanceSnapshot snapshot))
            {
                snapshot = new ChanceSnapshot { Numerator = numerator, Denominator = denominator };
                Originals.Add(rule, snapshot);
            }

            long boosted = (long)snapshot.Numerator * multiplier;
            if (boosted > snapshot.Denominator) boosted = snapshot.Denominator;
            if (boosted < 0) boosted = 0;

            int newNumerator = (int)boosted;
            if (newNumerator == numerator) return 0;

            numerator = newNumerator;
            return 1;
        }

        /// <summary>
        /// 处理只有分母（分子固定为 1）的规则：把分母缩小到最接近 target = 1 / (原分母 / 倍率) 的整数。
        /// 能整除或倍率已足够让概率达到 100% 时结果是精确的，否则会有取整误差。
        /// </summary>
        private static int ScaleImplicitChance(IItemDropRule rule, ref int denominator, int multiplier)
        {
            if (denominator <= 0) return 0;

            if (!Originals.TryGetValue(rule, out ChanceSnapshot snapshot))
            {
                snapshot = new ChanceSnapshot { Numerator = 1, Denominator = denominator };
                Originals.Add(rule, snapshot);
            }

            int originalDenominator = snapshot.Denominator;
            int newDenominator;

            if (originalDenominator <= multiplier)
            {
                newDenominator = 1;
            }
            else
            {
                newDenominator = (int)Math.Round(originalDenominator / (double)multiplier, MidpointRounding.AwayFromZero);
                if (newDenominator < 1) newDenominator = 1;
            }

            if (newDenominator == denominator) return 0;

            denominator = newDenominator;
            return 1;
        }

        /// <summary>处理 DropOneByOne：只改其 Parameters 结构体里的概率分子，数量与分堆设置保持原样。</summary>
        private static int ScaleDropOneByOne(DropOneByOne rule, int multiplier)
        {
            if (DropOneByOneParametersField == null) return 0;

            DropOneByOne.Parameters parameters =
                (DropOneByOne.Parameters)DropOneByOneParametersField.GetValue(rule);

            if (parameters.ChanceDenominator <= 0) return 0;

            if (!Originals.TryGetValue(rule, out ChanceSnapshot snapshot))
            {
                snapshot = new ChanceSnapshot
                {
                    Numerator = parameters.ChanceNumerator,
                    Denominator = parameters.ChanceDenominator
                };
                Originals.Add(rule, snapshot);
            }

            long boosted = (long)snapshot.Numerator * multiplier;
            if (boosted > snapshot.Denominator) boosted = snapshot.Denominator;
            if (boosted < 0) boosted = 0;

            int newNumerator = (int)boosted;
            if (newNumerator == parameters.ChanceNumerator) return 0;

            parameters.ChanceNumerator = newNumerator;
            DropOneByOneParametersField.SetValue(rule, parameters);
            return 1;
        }

        private static FieldInfo FindDropOneByOneParametersField()
        {
            foreach (FieldInfo field in typeof(DropOneByOne).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
            {
                if (field.FieldType == typeof(DropOneByOne.Parameters))
                    return field;
            }

            return null;
        }

        /// <summary>
        /// 某条规则是否位于“被排除”的规则树里。除了顶层规则，还要递归子规则和链式规则，
        /// 这样共用的子规则也不会误伤 Boss。
        /// </summary>
        private static void CollectRuleTree(IItemDropRule rule, HashSet<IItemDropRule> set, int depth)
        {
            if (rule == null || depth > MaxDepth) return;
            if (!set.Add(rule)) return;

            switch (rule)
            {
                case OneFromRulesRule oneRule:
                    CollectRules(oneRule.options, set, depth + 1);
                    break;

                case FewFromRulesRule fewRules:
                    CollectRules(fewRules.options, set, depth + 1);
                    break;

                case SequentialRulesRule sequential:
                    CollectRules(sequential.rules, set, depth + 1);
                    break;

                case SequentialRulesNotScalingWithLuckRule sequentialLuck:
                    CollectRules(sequentialLuck.rules, set, depth + 1);
                    break;

                case DropBasedOnExpertMode expertMode:
                    CollectRuleTree(expertMode.ruleForNormalMode, set, depth + 1);
                    CollectRuleTree(expertMode.ruleForExpertMode, set, depth + 1);
                    break;

                case DropBasedOnMasterMode masterMode:
                    CollectRuleTree(masterMode.ruleForDefault, set, depth + 1);
                    CollectRuleTree(masterMode.ruleForMasterMode, set, depth + 1);
                    break;

                case DropBasedOnMasterAndExpertMode masterAndExpert:
                    CollectRuleTree(masterAndExpert.ruleForDefault, set, depth + 1);
                    CollectRuleTree(masterAndExpert.ruleForExpertmode, set, depth + 1);
                    CollectRuleTree(masterAndExpert.ruleForMasterMode, set, depth + 1);
                    break;

                case AlwaysAtleastOneSuccessDropRule always:
                    CollectRules(always.rules, set, depth + 1);
                    break;
            }

            if (rule.ChainedRules != null)
            {
                foreach (IItemDropRuleChainAttempt chain in rule.ChainedRules)
                    CollectRuleTree(chain.RuleToChain, set, depth + 1);
            }
        }

        private static void CollectRules(IItemDropRule[] rules, HashSet<IItemDropRule> set, int depth)
        {
            if (rules == null) return;

            foreach (IItemDropRule sub in rules)
                CollectRuleTree(sub, set, depth);
        }
    }
}
