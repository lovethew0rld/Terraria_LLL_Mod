using System.Collections.Generic;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using LLL;

namespace LLL.Systems
{
    /// <summary>
    /// 鞭痕印记：召唤物/哨兵攻击“被标记”的目标时，附加一段随机减益。
    ///
    /// 【“被标记”怎么判定】
    /// 用 Player.MinionAttackTargetNPC：鞭子命中会设置它，召唤杖右键标记也会设置它。
    /// 命中者必须是该玩家的召唤物/哨兵（DamageClass.Summon），鞭子本体排除。
    /// 这里不需要视线检测——召唤物已经打中了目标，隔不隔墙都算命中。
    ///
    /// 【随机库】
    /// 见 WhipDebuffPool：Main.debuff 里的所有真正减益，排除鞭子 tag、无计时、玩家专属。
    /// 默认只收原版（buff &lt; BuffID.Count），配置里可以打开“包含模组减益”。
    /// 每次从目标不免疫的减益里随机，免疫的跳过，保证不会白给。
    /// </summary>
    public class WhipDebuffNPC : GlobalNPC
    {
        private const int DebuffDuration = 180;   // 3 秒
        private const int TriggerCooldown = 45;   // 同一目标 0.75 秒最多触发一次（1.5 秒最多 2 次）

        /// <summary>NPC whoAmI → 上次触发时的帧数。槽位复用最多导致 1 秒误差，可以接受。</summary>
        private static readonly Dictionary<int, uint> LastTriggerFrame = new Dictionary<int, uint>();

        public override void OnHitByProjectile(NPC npc, Projectile projectile, NPC.HitInfo hit, int damageDone)
        {
            if (!projectile.friendly) return;
            if (projectile.owner < 0 || projectile.owner >= Main.maxPlayers) return;
            if (ProjectileID.Sets.IsAWhip[projectile.type]) return;
            // 原版召唤物/哨兵及其弹幕有 Minion/Sentry 标记；部分模组弹幕只靠召唤伤害类型识别。
            if (!projectile.IsMinionOrSentryRelated &&
                !projectile.CountsAsClass(DamageClass.Summon)) return;

            Player owner = Main.player[projectile.owner];
            if (owner.MinionAttackTargetNPC != npc.whoAmI) return;

            CorePlayer core = owner.GetModPlayer<CorePlayer>();
            if (!core.IsEffectActive(BooleanBonusEffect.WhipDebuff)) return;

            if (LastTriggerFrame.TryGetValue(npc.whoAmI, out uint last) &&
                Main.GameUpdateCount - last < TriggerCooldown)
            {
                return;
            }

            LLLConfig config = ModContent.GetInstance<LLLConfig>();
            List<int> pool = WhipDebuffPool.Debuffs;
            if (pool.Count == 0) return;

            // 从随机位置开始找第一个“能挂上”的减益，避免抽中免疫的白跑一趟。
            int start = Main.rand.Next(pool.Count);
            for (int i = 0; i < pool.Count; i++)
            {
                int buff = pool[(start + i) % pool.Count];
                if (!config.WhipDebuffIncludeModded && buff >= BuffID.Count) continue;
                if (buff >= npc.buffImmune.Length || npc.buffImmune[buff]) continue;

                npc.AddBuff(buff, DebuffDuration);
                LastTriggerFrame[npc.whoAmI] = Main.GameUpdateCount;

                // 小提示：让玩家看到“这一下触发了印记”。
                for (int k = 0; k < 6; k++)
                {
                    Dust.NewDust(npc.position, npc.width, npc.height,
                        DustID.ShadowbeamStaff, 0f, 0f, 0, default, 1.1f);
                }
                return;
            }

            // 目标对所有减益免疫时也记一次冷却，避免每次命中都重扫整个池子。
            LastTriggerFrame[npc.whoAmI] = Main.GameUpdateCount;
        }
    }

    /// <summary>
    /// 鞭痕印记的随机减益池。
    /// 只在加载时构建一次；是否包含模组减益在触发时按配置过滤，所以改配置不需要重建。
    /// </summary>
    public class WhipDebuffPool : ModSystem
    {
        public static readonly List<int> Debuffs = new List<int>();

        public override void PostSetupContent()
        {
            Debuffs.Clear();

            for (int i = 1; i < BuffLoader.BuffCount; i++)
            {
                if (i >= Main.debuff.Length || !Main.debuff[i]) continue;
                if (i < BuffID.Sets.IsATagBuff.Length && BuffID.Sets.IsATagBuff[i]) continue;              // 鞭子 tag 不是真减益
                if (i < BuffID.Sets.TimeLeftDoesNotDecrease.Length && BuffID.Sets.TimeLeftDoesNotDecrease[i]) continue; // 永不过期的不能给
                if (IsPlayerOnlyDebuff(i)) continue;                     // 对敌怪没有意义的
                Debuffs.Add(i);
            }
        }

        public override void Unload()
        {
            Debuffs.Clear();
        }

        /// <summary>玩家专属 / 对敌怪不生效的减益，不能进随机库。</summary>
        private static bool IsPlayerOnlyDebuff(int buff)
        {
            switch (buff)
            {
                case BuffID.Darkness:
                case BuffID.Blackout:
                case BuffID.Confused:
                case BuffID.Bleeding:
                case BuffID.Weak:
                case BuffID.Silenced:
                case BuffID.Horrified:
                case BuffID.TheTongue:
                case BuffID.Cursed:
                case BuffID.Suffocation:
                case BuffID.Burning:
                case BuffID.Webbed:
                case BuffID.Dazed:
                case BuffID.Stoned:
                case BuffID.Obstructed:
                case BuffID.ManaSickness:
                case BuffID.PotionSickness:
                case BuffID.ChaosState:
                case BuffID.ShadowCandle:
                case BuffID.WitheredArmor:
                case BuffID.WitheredWeapon:
                case BuffID.Lovestruck:
                case BuffID.Stinky:
                case BuffID.Slimed:
                    return true;
                default:
                    return false;
            }
        }
    }
}
