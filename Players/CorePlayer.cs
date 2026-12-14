using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using LLL.Buffs;
using LLL.Projectiles;
using LLL.Systems;
using LLL;

namespace LLL
{
    /// <summary>
    /// 核心玩家类 —— 模组最核心的增益逻辑。
    /// 负责：永久施加宇宙增幅Buff、阶段系数计算、属性加成、
    /// 磁力拾取快捷键、弹药节省、伤害倍率等。
    /// 
    /// 【快捷键引用说明】
    /// 本类不再自行注册快捷键，所有快捷键统一从 KeybindSystem 中读取。
    /// 这样可以集中管理，避免快捷键注册分散在多个文件中。
    /// </summary>
    public class CorePlayer : ModPlayer
    {
        // ═══════════════════════════════════════════════════════════════
        // 🌍 Boss 进度与布尔加成解锁（**存在人物存档里**，一个字符一套进度）
        // ═══════════════════════════════════════════════════════════════
        // 规则：
        //   击败第 1 个不同 Boss → 从未解锁且已启用的效果里随机解锁 1 个
        //   击败第 2 个不同 Boss → 全部解锁
        // 不追究历史进度：启用模组（进世界）之前打过的 Boss 不算，完结存档也要重新打 2 个。
        // 检测工作由 Systems/BossProgressDetector 负责，这里只管记录与解锁。

        /// <summary>解锁全部效果所需的“不同 Boss”数量。</summary>
        public const int FullUnlockBossCount = 2;

        private readonly HashSet<int> _defeatedBossTypes = new HashSet<int>();
        private readonly HashSet<int> _unlockedEffects = new HashSet<int>();

        /// <summary>已击败的不同 Boss 数量（界面进度用）。</summary>
        public int DefeatedBossCount => _defeatedBossTypes.Count;

        /// <summary>是否已处于“全解锁”状态（配置里勾了“开局即解锁”也算）。</summary>
        public bool AllUnlocked =>
            ModContent.GetInstance<LLLConfig>().UnlockBooleanBonusesAtStart
            || _defeatedBossTypes.Count >= FullUnlockBossCount;

        /// <summary>已解锁的效果编号（日志用）。</summary>
        public IEnumerable<int> UnlockedEffectIds => _unlockedEffects;

        /// <summary>新建人物时清空（随后 LoadData 会从存档读回）。</summary>
        public override void Initialize()
        {
            _defeatedBossTypes.Clear();
            _unlockedEffects.Clear();
        }

        /// <summary>进入世界时清空运行期的蓄能，避免跨世界残留。</summary>
        public override void OnEnterWorld()
        {
            HomingCharges = 0;
            RedirectedProjectiles.Clear();
        }

        public override void SaveData(TagCompound tag)
        {
            tag["LLLDefeatedBossTypes"] = new List<int>(_defeatedBossTypes);
            tag["LLLUnlockedEffects"] = new List<int>(_unlockedEffects);
        }

        public override void LoadData(TagCompound tag)
        {
            _defeatedBossTypes.Clear();
            _unlockedEffects.Clear();

            foreach (int type in tag.GetList<int>("LLLDefeatedBossTypes"))
                _defeatedBossTypes.Add(type);

            foreach (int effect in tag.GetList<int>("LLLUnlockedEffects"))
                _unlockedEffects.Add(effect);
        }

        /// <summary>
        /// 登记一个“不同 Boss”（由 BossProgressDetector 调用）。
        /// 返回 true 表示这是新进度（已顺带完成解锁计算）。
        /// </summary>
        public bool RecordBoss(int bossType)
        {
            if (!_defeatedBossTypes.Add(bossType))
                return false;   // 同一只 Boss 刷多次 → 自动去重

            ReconcileUnlocks();
            return true;
        }

        /// <summary>某个布尔加成此刻是否生效 = 配置里启用了它 **且** 已解锁它。</summary>
        public bool IsEffectActive(BooleanBonusEffect effect)
        {
            if (!IsEnabledInConfig(effect)) return false;
            if (AllUnlocked) return true;
            return _unlockedEffects.Contains((int)effect);
        }

        /// <summary>配置里是否启用了这个效果（玩家可以单独关掉某一个）。</summary>
        public static bool IsEnabledInConfig(BooleanBonusEffect effect)
        {
            LLLConfig config = ModContent.GetInstance<LLLConfig>();
            switch (effect)
            {
                case BooleanBonusEffect.HomingRedirect: return config.EnableHomingRedirect;
                case BooleanBonusEffect.WhipDebuff: return config.EnableWhipDebuff;
                default: return false;
            }
        }

        /// <summary>按当前 Boss 进度把解锁数量补齐（幂等）。</summary>
        private void ReconcileUnlocks()
        {
            var enabled = new List<BooleanBonusEffect>();
            foreach (BooleanBonusEffect effect in System.Enum.GetValues<BooleanBonusEffect>())
            {
                if (IsEnabledInConfig(effect))
                    enabled.Add(effect);
            }

            if (enabled.Count == 0) return;

            int target = System.Math.Min(_defeatedBossTypes.Count, FullUnlockBossCount);

            if (target >= FullUnlockBossCount)
            {
                foreach (BooleanBonusEffect effect in enabled)
                    _unlockedEffects.Add((int)effect);
                return;
            }

            int unlockedEnabled = 0;
            foreach (BooleanBonusEffect effect in enabled)
            {
                if (_unlockedEffects.Contains((int)effect))
                    unlockedEnabled++;
            }

            for (int i = unlockedEnabled; i < target && i < enabled.Count; i++)
            {
                var candidates = new List<BooleanBonusEffect>();
                foreach (BooleanBonusEffect effect in enabled)
                {
                    if (!_unlockedEffects.Contains((int)effect))
                        candidates.Add(effect);
                }

                if (candidates.Count == 0) break;
                _unlockedEffects.Add((int)candidates[Main.rand.Next(candidates.Count)]);
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // 📐 阶段系数计算
        // ═══════════════════════════════════════════════════════════════
        /// <summary>
        /// 根据游戏进度返回当前阶段的加成系数。
        /// 如果 EnableProgression 为 false，则始终返回 1.0（满效）。
        /// 否则：月后→Phase3，肉后→Phase2，肉前→Phase1。
        /// </summary>
        private float GetCurrentCoefficient()
        {
            var config = ModContent.GetInstance<LLLConfig>();
            if (!config.EnableProgression) return 1f;
            if (NPC.downedMoonlord) return config.Phase3Coefficient;
            if (Main.hardMode) return config.Phase2Coefficient;
            return config.Phase1Coefficient;
        }

        // ═══════════════════════════════════════════════════════════════
        // ⌨️ 磁力拾取快捷键（统一从 KeybindSystem 引用）
        // ═══════════════════════════════════════════════════════════════
        // 💡 原代码在此处注册了 MagnetKey，现已迁移至 KeybindSystem.cs。
        //    现在通过静态属性访问，保持功能不变，代码更整洁。

        /// <summary>
        /// 磁力拾取快捷键的引用（从 KeybindSystem 获取）。
        /// 这是一个便捷属性，避免每次写 KeybindSystem.MagnetKeybind。
        /// </summary>
        private static ModKeybind MagnetKey => KeybindSystem.MagnetKeybind;

        // ⚠️ 注意：Load() 和 Unload() 方法已被移除，
        //    因为快捷键注册现在由 KeybindSystem 统一管理。

        // 冷却计时器（防止频繁触发导致性能问题）
        private static int cooldown = 0;

        // ═══════════════════════════════════════════════════════════════
        // 🔄 每帧更新：Buff 维持 + 快捷键检测
        // ═══════════════════════════════════════════════════════════════
        public override void PostUpdateMiscEffects()
        {
            // 永久施加宇宙增幅 Buff（每帧刷新持续时间，确保不断）
            // 📐 持续时间 2 帧：每帧重新添加，保证 Buff 图标常驻
            Player.AddBuff(ModContent.BuffType<Buffs.AmplifierBuff>(), 2);

            // 冷却递减
            if (cooldown > 0)
                cooldown--;

            // 快捷键检测：按下 Z 且冷却为0
            var config = ModContent.GetInstance<LLLConfig>();
            if (config.EnableMagnetKey && MagnetKey.JustPressed && cooldown == 0)
            {
                PullItemsToPlayer();
                cooldown = 30; // 📐 冷却 30 帧（0.5 秒），防止疯狂触发
                // 可调范围 10~60，值越小响应越快但性能开销越大。
            }
        }

        /// <summary>
        /// 磁力拾取核心：遍历所有掉落物，将其位置设到玩家中心。
        /// 简单粗暴但有效，省去复杂的物理模拟。
        /// </summary>
        private void PullItemsToPlayer()
        {
            for (int i = 0; i < Main.maxItems; i++)
            {
                Item drop = Main.item[i];
                if (drop.active && !drop.favorited) // 只取活跃且未收藏的物品
                {
                    drop.position = Player.Center; // 直接传送至玩家中心
                }
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // 📊 属性加成应用（在装备更新后触发）
        // ═══════════════════════════════════════════════════════════════
        public override void PostUpdateEquips()
        {
            var config = ModContent.GetInstance<LLLConfig>();
            float coeff = GetCurrentCoefficient(); // 当前阶段系数

            // ─── 数值加成（均乘以系数） ───
            // 📐 暴击率：直接加算（百分比）
            Player.GetCritChance(DamageClass.Generic) += (int)(config.BonusCritChance * coeff);

            // 📐 魔力消耗减免：乘法叠加，1.0 - 减免百分比
            Player.manaCost *= (1.0f - config.ManaCostReduction / 100f * coeff);

            // 📐 挖掘速度：乘法叠加，数值越大速度越快（此处为速度加成百分比）
            Player.pickSpeed *= (1.0f - config.MiningSpeedIncrease / 100f * coeff);

            // 📐 召唤栏位和哨兵栏位：直接加算
            Player.maxMinions += (int)(config.BonusMaxMinions * coeff);
            Player.maxTurrets += (int)(config.BonusMaxTurrets * coeff);

            // 📐 护甲穿透：直接加算
            Player.GetArmorPenetration(DamageClass.Generic) += (int)(config.BonusArmorPen * coeff);

            // ─── 特殊效果（逐个判定：配置启用 + 已解锁） ───
            // 解锁进度存在本人物存档里（击败 1/2 个不同 Boss 逐级解锁）
            // “鞭痕印记”由 GlobalNPC 在命中时处理，这里只维护“星轨导引”的蓄能与变向。
            UpdateHoming(config);

            // ─── 其他防御 / 资源加成 ───
            // 📐 伤害减免：直接加算（上限 90%，由游戏本身限制）
            Player.endurance += config.DamageReduction / 100f * coeff;

            // 📐 最大生命、魔力：直接加算
            Player.statLifeMax2 += (int)(config.BonusMaxLife * coeff);
            Player.statManaMax2 += (int)(config.BonusMaxMana * coeff);

            // 📐 攻击速度：加算，数值为百分比（如40% → 使用时间减少40%）
            Player.GetAttackSpeed(DamageClass.Generic) += config.BonusAttackSpeed / 100f * coeff;
        }

        // ═══════════════════════════════════════════════════════════════
        // 🌠 星轨导引：蓄能与射弹变向
        // ═══════════════════════════════════════════════════════════════
        // 规则（与设计稿一致）：
        //   - 每 60 帧 +1 发蓄能，上限由 LLLConfig.HomingMaxCharges 控制；死亡不清空。
        //   - 每 30 帧扫描一次：只考虑离玩家 20~100 格、远程/魔法伤害、且与 200 格内
        //     敌怪视线通畅的射弹；消耗 1 发，把它的速度方向一次性指向离玩家最近的敌怪。
        //   - 同一发射弹只吃一次变向；变向后不再追踪，目标死了也不管。
        //   - 召唤物/哨兵弹幕、鞭子、速度接近 0 的弹幕（持续激光等）一律排除。

        /// <summary>当前储存的星轨蓄能（发）。</summary>
        public int HomingCharges;

        /// <summary>已经被变向过的射弹（whoAmI），避免同一发吃两次。</summary>
        private static readonly HashSet<int> RedirectedProjectiles = new HashSet<int>();

        /// <summary>
        /// 特殊弹幕黑名单：这些要么自带追踪（再变向浪费蓄能），要么是特殊武器弹幕
        /// （脉冲弓、尖桩发射器、终极棱镜等），不参与星轨导引。
        /// </summary>
        private static readonly HashSet<int> ExcludedProjectiles = new HashSet<int>
        {
            ProjectileID.PulseBolt,
            ProjectileID.Stake,
            ProjectileID.ChlorophyteBullet,
            ProjectileID.NebulaArcanum,
            ProjectileID.LastPrismLaser,
        };

        private const int HomingChargeInterval = 60;    // 每 60 帧 +1 发
        private const int HomingScanInterval = 30;      // 每 30 帧扫描一次
        private const float HomingMinDistance = 20f * 16f;
        private const float HomingMaxDistance = 100f * 16f;
        private const float HomingEnemyRange = 200f * 16f;

        private void UpdateHoming(LLLConfig config)
        {
            if (!IsEffectActive(BooleanBonusEffect.HomingRedirect))
            {
                HomingCharges = 0;
                return;
            }

            if (Player.dead) return;

            if (Main.GameUpdateCount % HomingChargeInterval == 0 && HomingCharges < config.HomingMaxCharges)
                HomingCharges++;

            if (Main.GameUpdateCount % HomingScanInterval == 0 && HomingCharges > 0)
                TryRedirectProjectile();
        }

        private void TryRedirectProjectile()
        {
            // 清掉已经消失的标记，避免 whoAmI 复用后误判。
            RedirectedProjectiles.RemoveWhere(id =>
                id < 0 || id >= Main.maxProjectiles || !Main.projectile[id].active);

            Projectile best = null;
            NPC bestTarget = null;
            float bestDistance = float.MaxValue;

            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile projectile = Main.projectile[i];
                if (!projectile.active || !projectile.friendly) continue;
                if (projectile.owner != Player.whoAmI) continue;
                if (RedirectedProjectiles.Contains(i)) continue;
                if (ExcludedProjectiles.Contains(projectile.type)) continue;
                if (projectile.IsMinionOrSentryRelated) continue;
                if (ProjectileID.Sets.IsAWhip[projectile.type]) continue;
                bool rangedOrMagic = projectile.CountsAsClass(DamageClass.Ranged)
                    || projectile.CountsAsClass(DamageClass.Magic);
                if (!rangedOrMagic &&
                    projectile.TryGetGlobalProjectile<HomingProjectileTag>(out var tag))
                {
                    rangedOrMagic = tag.RangedOrMagic;
                }
                if (!rangedOrMagic) continue;
                if (projectile.velocity.LengthSquared() < 1f) continue;

                float distance = Vector2.Distance(projectile.Center, Player.Center);
                if (distance < HomingMinDistance || distance > HomingMaxDistance) continue;
                if (distance >= bestDistance) continue;

                NPC target = FindVisibleTarget(projectile);
                if (target == null) continue;

                best = projectile;
                bestTarget = target;
                bestDistance = distance;
            }

            if (best == null || bestTarget == null) return;

            // 一次性转向：保留原速度大小，只改方向。
            float speed = best.velocity.Length();
            Vector2 direction = (bestTarget.Center - best.Center)
                .SafeNormalize(best.velocity.SafeNormalize(Vector2.UnitX));
            best.velocity = direction * speed;
            best.netUpdate = true;

            RedirectedProjectiles.Add(best.whoAmI);
            HomingCharges--;

            // 很小的视觉提示：让玩家知道这一发被“点亮”了。
            for (int i = 0; i < 8; i++)
            {
                Dust.NewDust(best.position, best.width, best.height,
                    DustID.GoldCoin, 0f, 0f, 0, default(Color), 1.2f);
            }
        }

        /// <summary>找离玩家最近、且从这枚射弹看过去视线通畅的敌怪。</summary>
        private NPC FindVisibleTarget(Projectile projectile)
        {
            NPC result = null;
            float bestDistance = HomingEnemyRange;

            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC npc = Main.npc[i];
                if (!npc.active || npc.friendly) continue;
                if (!npc.CanBeChasedBy(projectile)) continue;

                float distance = Vector2.Distance(npc.Center, Player.Center);
                if (distance > bestDistance) continue;
                if (!Collision.CanHitLine(projectile.Center, 1, 1, npc.Center, 1, 1)) continue;

                result = npc;
                bestDistance = distance;
            }

            return result;
        }

        // ═══════════════════════════════════════════════════════════════
        // 🍀 运气加成
        // ═══════════════════════════════════════════════════════════════
        public override void ModifyLuck(ref float luck)
        {
            luck += ModContent.GetInstance<LLLConfig>().BonusLuck;
        }

        // ═══════════════════════════════════════════════════════════════
        // ⚔️ 伤害倍率（应用于所有伤害）
        // ═══════════════════════════════════════════════════════════════
        public override void ModifyHitNPC(NPC target, ref NPC.HitModifiers modifiers)
        {
            // 📐 最终伤害倍率 = 配置值 × 阶段系数
            modifiers.FinalDamage *= ModContent.GetInstance<LLLConfig>().MeleeDamageMultiplier * GetCurrentCoefficient();
        }

        // ═══════════════════════════════════════════════════════════════
        // 🏹 弹药节省（按配置概率）
        // ═══════════════════════════════════════════════════════════════
        public override bool CanConsumeAmmo(Item weapon, Item ammo)
        {
            LLLConfig config = ModContent.GetInstance<LLLConfig>();
            int chance = (int)(config.AmmoConservationChance * GetCurrentCoefficient());

            // 实际概率 = 配置值 × 当前阶段系数；100% 时等价于旧版的“永远不消耗”。
            if (chance > 0 && weapon.CountsAsClass(DamageClass.Ranged) && Main.rand.Next(100) < chance)
            {
                return false; // 返回 false 表示不消耗弹药
            }
            return base.CanConsumeAmmo(weapon, ammo);
        }
    }
}
