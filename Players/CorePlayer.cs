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
        //   击败第 2 个不同 Boss → 再随机解锁 1 个
        //   击败第 3 个不同 Boss → 全部解锁
        // 不追究历史进度：启用模组（进世界）之前打过的 Boss 不算；累计 3 个不同 Boss 才全部解锁。
        // 检测工作由 Systems/BossProgressDetector 负责，这里只管记录与解锁。

        /// <summary>解锁全部效果所需的“不同 Boss”数量。</summary>
        public const int FullUnlockBossCount = 3;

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
                case BooleanBonusEffect.FoldMirror: return config.EnableFoldMirror;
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
            // 解锁进度存在本人物存档里（击败 1/2/3 个不同 Boss 逐级解锁）
            // “契印共鸣”由 GlobalNPC 在命中时处理，“折镜”由 GlobalProjectile 在撞块时处理，
            // 这里只维护“循星”的蓄能与变向。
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
        // 🌠 循星：蓄能与射弹变向
        // ═══════════════════════════════════════════════════════════════
        // 规则：
        //   - 每 60 帧 +1 发蓄能，上限由 LLLConfig.HomingMaxCharges 控制；死亡不清空。
        //   - 每帧扫描（和原版鸟妖护身符一样，不再每 30 帧才看一次）：只考虑离玩家
        //     20~100 格、远程/魔法伤害、且 100 格内有视线通畅敌怪的射弹；消耗 1 发蓄能，
        //     先把它对准离它最近的可见敌怪，再由 HomingProjectileTag.PostAI 每帧持续追踪
        //     最多 180 帧（3 秒）：期间不断重选最近目标、慢速补速到 12。
        //   - 只变向「本地玩家自己放出来的」射弹：城镇 NPC / 友好 NPC 的弹幕同样是
        //     friendly = true、owner = 本地玩家（原版就是这么刷的），但绝不能替 NPC 改向。
        //   - 同一发射弹只吃一次蓄能；命中或追踪时间结束后恢复普通弹道。
        //   - 召唤物/哨兵弹幕、鞭子、速度接近 0 的弹幕（持续激光等）一律排除。

        /// <summary>当前储存的循星蓄能（发）。</summary>
        public int HomingCharges;

        /// <summary>已经被变向过的射弹（whoAmI），避免同一发吃两次。</summary>
        private static readonly HashSet<int> RedirectedProjectiles = new HashSet<int>();

        /// <summary>
        /// 特殊弹幕黑名单：这些要么自带追踪（再变向浪费蓄能），要么是特殊武器弹幕
        /// （脉冲弓、尖桩发射器、终极棱镜等），不参与循星和折镜。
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
        private const float HomingMinDistance = 20f * 16f;   // 选弹窗口：距玩家至少 20 格
        private const float HomingMaxDistance = 100f * 16f;  // 选弹窗口：距玩家最多 100 格
        private const float HomingEnemyRange = HomingProjectileTag.HomingSearchRange; // 目标搜索半径：100 格

        private void UpdateHoming(LLLConfig config)
        {
            if (!IsEffectActive(BooleanBonusEffect.HomingRedirect))
            {
                HomingCharges = 0;
                return;
            }

            // 变向是“在本机把射弹速度掰过来”的行为，只在本地玩家自己的实例上做：
            // 否则多人游戏里会连其他玩家的射弹一起改向（只在本机生效，纯粹是脱同步）。
            if (Player.whoAmI != Main.myPlayer) return;

            if (Player.dead) return;

            if (Main.GameUpdateCount % HomingChargeInterval == 0 && HomingCharges < config.HomingMaxCharges)
                HomingCharges++;

            // 原版鸟妖护身符每帧都会检查；之前每 30 帧才扫一次，弹幕常在等待期间就飞出
            // 可转向窗口或已经掠过目标，这是“打不准”的原因之一。
            if (HomingCharges > 0)
                TryRedirectProjectile();
        }

        /// <summary>
        /// 「循星」和「折镜」共用的射弹筛选：只考虑本地玩家自己放出来的远程/魔法射弹。
        /// 不包含距离窗口、目标搜索或「是否已吃过循星蓄能」等单个效果自己的条件。
        /// </summary>
        internal static bool IsPlayerEffectProjectile(Projectile projectile, Player owner)
        {
            if (!projectile.active || !projectile.friendly || projectile.hostile) return false;
            if (projectile.owner != owner.whoAmI) return false;
            // 原版城镇 NPC 开火时 friendly = true、owner = Main.myPlayer，
            // 只能靠 npcProj（“由友好城镇 NPC 生成”）这一个标记认出来。
            if (projectile.npcProj) return false;
            if (ExcludedProjectiles.Contains(projectile.type)) return false;
            if (projectile.IsMinionOrSentryRelated) return false;
            if (ProjectileID.Sets.IsAWhip[projectile.type]) return false;

            // 生成来源兜底：NPC（含模组友好 NPC）放的弹幕、以及属于别的玩家的弹幕一律不参与。
            // 模组的友好 NPC 未必会设 npcProj，所以这里再按 OnSpawn 记录下来的来源判一次。
            HomingProjectileTag tag = projectile.GetGlobalProjectile<HomingProjectileTag>();
            if (tag.SpawnedByNpc) return false;
            if (tag.OwnerPlayer >= 0 && tag.OwnerPlayer != owner.whoAmI) return false;

            bool rangedOrMagic = projectile.CountsAsClass(DamageClass.Ranged)
                || projectile.CountsAsClass(DamageClass.Magic)
                || tag.RangedOrMagic;
            if (!rangedOrMagic) return false;

            return true;
        }

        private void TryRedirectProjectile()
        {
            // 清掉已经消失的标记，避免 whoAmI 复用后误判。
            RedirectedProjectiles.RemoveWhere(id =>
                id < 0 || id >= Main.maxProjectiles || !Main.projectile[id].active);

            Projectile best = null;
            int bestTargetIndex = -1;
            float bestDistance = float.MaxValue;

            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile projectile = Main.projectile[i];
                if (!IsPlayerEffectProjectile(projectile, Player)) continue;
                if (RedirectedProjectiles.Contains(i)) continue;
                if (projectile.velocity.LengthSquared() < 1f) continue;

                float distance = Vector2.Distance(projectile.Center, Player.Center);
                if (distance < HomingMinDistance || distance > HomingMaxDistance) continue;
                if (distance >= bestDistance) continue;

                // 和原版鸟妖护身符同一个查找：离这发弹幕最近、100 格内、视线通畅、
                // 尚未处于命中免疫期的敌怪（按弹幕位置而不是玩家位置取最近）。
                int targetIndex = projectile.FindTargetWithLineOfSight(HomingEnemyRange);
                if (targetIndex < 0) continue;

                best = projectile;
                bestTargetIndex = targetIndex;
                bestDistance = distance;
            }

            if (best == null || bestTargetIndex < 0) return;

            // 先对准目标（保留原速度大小，只改方向）；
            // 之后的每帧追踪交给 HomingProjectileTag.PostAI。
            float speed = best.velocity.Length();
            Vector2 direction = (Main.npc[bestTargetIndex].Center - best.Center)
                .SafeNormalize(best.velocity.SafeNormalize(Vector2.UnitX));
            best.velocity = direction * speed;
            best.netUpdate = true;

            HomingProjectileTag bestTag = best.GetGlobalProjectile<HomingProjectileTag>();
            bestTag.HomingActive = true;
            bestTag.HomingTicksLeft = HomingProjectileTag.HomingDurationTicks;

            RedirectedProjectiles.Add(best.whoAmI);
            HomingCharges--;

            // 很小的视觉提示：让玩家知道这一发被“点亮”了。
            for (int i = 0; i < 8; i++)
            {
                Dust.NewDust(best.position, best.width, best.height,
                    DustID.GoldCoin, 0f, 0f, 0, default(Color), 1.2f);
            }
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
