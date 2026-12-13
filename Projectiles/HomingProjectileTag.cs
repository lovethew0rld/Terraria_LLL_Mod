using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader;

namespace LLL.Projectiles
{
    /// <summary>
    /// 给射弹打“远程 / 魔法”标签，供「星轨导引」筛选。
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

        public bool RangedOrMagic;

        public override void OnSpawn(Projectile projectile, IEntitySource source)
        {
            // 射弹槽位会被复用，先清掉上一个射弹留下的标记。
            RangedOrMagic = false;

            switch (source)
            {
                case EntitySource_ItemUse itemUse when itemUse.Item != null:
                    RangedOrMagic = itemUse.Item.CountsAsClass(DamageClass.Ranged)
                        || itemUse.Item.CountsAsClass(DamageClass.Magic);
                    break;

                case EntitySource_Parent parent when parent.Entity is Projectile parentProjectile:
                    RangedOrMagic = parentProjectile.GetGlobalProjectile<HomingProjectileTag>().RangedOrMagic;
                    break;
            }
        }
    }
}
