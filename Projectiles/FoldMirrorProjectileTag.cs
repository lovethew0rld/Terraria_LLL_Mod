using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader;

namespace LLL.Projectiles
{
    /// <summary>
    /// 「折镜」：玩家自己的远程/魔法射弹撞到实心物块时反弹。
    /// 每发射弹独立记录已弹射次数，次数用完后恢复原版物块碰撞处理。
    /// 适用对象与「循星」共用 CorePlayer.IsPlayerEffectProjectile。
    /// </summary>
    public class FoldMirrorProjectileTag : GlobalProjectile
    {
        /// <summary>
        /// 弹射后短暂暂停循星转向的帧数（约 0.1 秒），让反弹先飞离物块。
        /// 物块碰撞在 PostAI 之后结算；不暂停的话，下一帧循星会立刻把速度掰回目标。
        /// </summary>
        private const int HomingPauseAfterBounceTicks = 6;

        /// <summary>
        /// 每个射弹实体一份独立实例，用来记录该射弹已经弹射过几次。
        /// </summary>
        public override bool InstancePerEntity => true;

        /// <summary>这发射弹已经弹射过几次。</summary>
        public int BouncesUsed;

        public override void OnSpawn(Projectile projectile, IEntitySource source)
        {
            BouncesUsed = 0;
        }

        public override bool OnTileCollide(Projectile projectile, Vector2 oldVelocity)
        {
            // 沿用现有的单人逻辑：只处理本地玩家自己的射弹。
            if (projectile.owner != Main.myPlayer)
                return true;

            // 只让本来就会正常撞物块的弹幕弹射（穿透/不撞块的弹幕不参与）。
            if (!projectile.tileCollide)
                return true;

            CorePlayer core = Main.player[projectile.owner].GetModPlayer<CorePlayer>();
            if (!core.IsEffectActive(BooleanBonusEffect.FoldMirror))
                return true;

            // 与循星共用适用对象筛选（远程/魔法、非 NPC 弹幕、非召唤/哨兵、非鞭子、非黑名单等）。
            if (!CorePlayer.IsPlayerEffectProjectile(projectile, Main.player[projectile.owner]))
                return true;

            if (oldVelocity.LengthSquared() < 1f)
                return true;

            LLLConfig config = ModContent.GetInstance<LLLConfig>();
            if (BouncesUsed >= config.FoldMirrorMaxBounces)
                return true;

            // oldVelocity 是撞块前的速度；projectile.velocity 是原版根据碰撞调整后的速度。
            // 哪个轴被碰撞改动，就把哪个轴反号，保留撞击前的速度大小。
            bool hitX = Math.Abs(projectile.velocity.X - oldVelocity.X) > float.Epsilon;
            bool hitY = Math.Abs(projectile.velocity.Y - oldVelocity.Y) > float.Epsilon;
            if (!hitX && !hitY)
                return true; // 没有可反射的方向：交回原版处理，避免卡在物块里空耗次数。

            if (hitX)
                projectile.velocity.X = -oldVelocity.X;
            if (hitY)
                projectile.velocity.Y = -oldVelocity.Y;

            BouncesUsed++;

            // 与循星同时生效：保留循星追踪状态和剩余时长，只短暂让出方向控制，让反弹实际发生。
            HomingProjectileTag homingTag = projectile.GetGlobalProjectile<HomingProjectileTag>();
            if (homingTag.HomingActive)
                homingTag.HomingPauseTicks = HomingPauseAfterBounceTicks;

            projectile.netUpdate = true;
            return false;
        }
    }
}
