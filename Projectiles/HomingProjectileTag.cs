using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace LLL.Projectiles
{
    /// <summary>
    /// 给射弹打“远程 / 魔法”标签，供「循星」和「折镜」筛选；同时记录这发弹幕的“出身”
    /// （是哪个玩家放的、是不是 NPC 放的），用来把友好 NPC 的弹幕挡在这两个效果之外。
    ///
    /// tModLoader 通常会自动设置 Projectile.DamageType，但少数模组射弹、或由父射弹派生的
    /// 弹幕可能拿不到；这里在生成时按来源物品 / 父射弹再补一份标记，双保险。
    /// </summary>
    public class HomingProjectileTag : GlobalProjectile
    {
        /// <summary>
        /// 每个射弹实体一份独立实例；不设 true 的话 tModLoader 会拒绝加载带实例字段的 GlobalProjectile。
        /// </summary>
        public override bool InstancePerEntity => true;

        /// <summary>是否为远程 / 魔法射弹（补 DamageType 拿不到的情况）。</summary>
        public bool RangedOrMagic;

        /// <summary>生成这发弹幕的玩家编号（whoAmI）；-1 表示来源不明或不是玩家。</summary>
        public int OwnerPlayer = -1;

        /// <summary>
        /// 由 NPC（城镇 NPC / 友好 NPC / 敌怪）生成。这类弹幕必须排除：
        /// 原版城镇 NPC 开火时同样用 friendly = true、owner = Main.myPlayer，还会把
        /// Projectile.npcProj 置 true —— 只看 friendly / owner 根本区分不出来。
        /// </summary>
        public bool SpawnedByNpc;

        /// <summary>
        /// 是否正被「循星」带着走。置位后每帧由 PostAI 重新对准最近的可见敌怪，
        /// 直到命中或 HomingTicksLeft 耗尽；暂时看不到目标时保持追踪，下一帧继续找。
        /// </summary>
        public bool HomingActive;

        /// <summary>持续追踪剩余帧数。</summary>
        public int HomingTicksLeft;

        /// <summary>
        /// 刚弹射后短暂暂停循星转向的剩余帧数：让反弹先实际飞离物块，
        /// 避免下一帧立刻被重新掰回目标；期间 HomingTicksLeft 仍照常减少。
        /// </summary>
        public int HomingPauseTicks;

        /// <summary>追踪时找目标的最大距离：100 格（与原版鸟妖护身符一致）。</summary>
        public const float HomingSearchRange = 100f * 16f;

        /// <summary>追踪持续时间：180 帧（3 秒）。</summary>
        public const int HomingDurationTicks = 180;

        /// <summary>追踪时速度低于此值会逐帧加速（与原版鸟妖护身符一致）。</summary>
        public const float HomingChaseSpeed = 12f;

        public override void OnSpawn(Projectile projectile, IEntitySource source)
        {
            // 射弹槽位会被复用，先清掉上一个射弹留下的标记。
            RangedOrMagic = false;
            OwnerPlayer = -1;
            SpawnedByNpc = false;
            HomingActive = false;
            HomingTicksLeft = 0;
            HomingPauseTicks = 0;

            switch (source)
            {
                // 玩家使用物品（含弹药）生成的弹幕：能直接拿到玩家与物品。
                case IEntitySource_WithStatsFromItem withStats:
                    if (withStats.Player != null)
                        OwnerPlayer = withStats.Player.whoAmI;
                    if (withStats.Item != null)
                        RangedOrMagic = withStats.Item.CountsAsClass(DamageClass.Ranged)
                            || withStats.Item.CountsAsClass(DamageClass.Magic);
                    break;

                // 其余“有来源实体”的情况：player.GetSource_FromThis()、npc.GetSource_FromAI()
                // （NPC.GetSpawnSource_ForProjectile 也是它）、父射弹派生、Buff 定期开火等。
                case EntitySource_Parent parent:
                    switch (parent.Entity)
                    {
                        // 来源直接是玩家。
                        case Player parentPlayer:
                            OwnerPlayer = parentPlayer.whoAmI;
                            break;

                        // 父射弹派生出的弹幕：继承父射弹的标签。
                        case Projectile parentProjectile:
                            HomingProjectileTag parentTag =
                                parentProjectile.GetGlobalProjectile<HomingProjectileTag>();
                            RangedOrMagic = parentTag.RangedOrMagic;
                            OwnerPlayer = parentTag.OwnerPlayer;
                            SpawnedByNpc = parentTag.SpawnedByNpc;
                            break;

                        // 城镇 NPC / 友好 NPC / 敌怪开火的弹幕。
                        case NPC:
                            SpawnedByNpc = true;
                            break;
                    }
                    break;
            }
        }

        /// <summary>
        /// 持续追踪：每帧把速度方向重新对准“离这发弹幕最近、视线通畅的敌怪”。
        /// 对应原版 1.4.6 鸟妖护身符在 Projectile.AI_001 里的追踪段：
        ///   - FindTargetWithLineOfSight(100 格)，按弹幕位置取最近；
        ///   - Utils.rotateTowards(..., π) 每帧直接对准（这里等价于保留速度大小、改方向）；
        ///   - 速度不足 1 时拉回 1，低于 12 时每帧 ×1.05，最高到 12；
        ///   - 命中目标后结束追踪（穿透弹不会折返）。
        /// </summary>
        public override void PostAI(Projectile projectile)
        {
            if (!HomingActive) return;

            // 只在拥有者客户端上改速度（服务端 / 其他客户端不重复改）。
            if (projectile.owner != Main.myPlayer) return;

            HomingTicksLeft--;
            if (HomingTicksLeft <= 0)
            {
                HomingActive = false;
                return;
            }

            if (HomingPauseTicks > 0)
            {
                HomingPauseTicks--;
                return;
            }

            int targetIndex = projectile.FindTargetWithLineOfSight(HomingSearchRange);
            if (targetIndex < 0)
                return; // 暂时看不到目标：保持追踪状态，下一帧继续找

            NPC target = Main.npc[targetIndex];

            // 保留速度大小，只把方向掰向目标（相当于 rotateTowards 的最大转角 = π）。
            float speed = projectile.velocity.Length();
            Vector2 direction = (target.Center - projectile.Center)
                .SafeNormalize(projectile.velocity.SafeNormalize(Vector2.UnitY));
            projectile.velocity = direction * speed;

            // 与原版一致：速度太慢的弹幕逐帧提速到 12，避免“对准了却追不上”。
            if (projectile.velocity.Length() < 1f)
                projectile.velocity = projectile.velocity.SafeNormalize(Vector2.UnitY);
            if (projectile.velocity.Length() < HomingChaseSpeed)
                projectile.velocity *= 1.05f;

            // 让其他客户端也能看到/跟上改向后的速度。
            if (Main.netMode != NetmodeID.SinglePlayer)
                projectile.netUpdate = true;
        }

        public override void OnHitNPC(Projectile projectile, NPC target, NPC.HitInfo hit, int damageDone)
        {
            // 与原版鸟妖护身符一致：命中后结束追踪，穿透弹继续按当前速度飞，不再折返。
            HomingActive = false;
            HomingTicksLeft = 0;
            HomingPauseTicks = 0;
        }
    }
}
