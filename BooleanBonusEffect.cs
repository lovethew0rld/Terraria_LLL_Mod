namespace LLL
{
    /// <summary>
    /// 三个“布尔加成”的编号（存进人物存档的就是这些数字，别改数值）。
    ///
    /// 【版本变更】
    /// 0/1 号在旧版本里是“免疫掉落伤害 / 免疫击退”，现已重做为“循星 / 契印共鸣”。
    /// 编号保持不变，因此旧存档会把新效果直接视为已解锁（相当于白送）。
    /// 2 号以前是“远程武器不消耗弹药”，现已改为普通数值效果
    /// （LLLConfig.AmmoConservationChance），不再参与 Boss 随机解锁；旧存档里的 2 会被忽略。
    /// 3 号是新增的“折镜”，特意不复用 2 号，避免旧存档把折镜误判为已解锁。
    /// </summary>
    public enum BooleanBonusEffect
    {
        /// <summary>循星：每秒蓄能，可让远程/魔法射弹变向（LLLConfig.EnableHomingRedirect）</summary>
        HomingRedirect = 0,

        /// <summary>契印共鸣：召唤物攻击被标记目标时附加随机减益（LLLConfig.EnableWhipDebuff）</summary>
        WhipDebuff = 1,

        /// <summary>折镜：玩家自己的远程/魔法射弹撞到实心物块时反弹（LLLConfig.EnableFoldMirror）</summary>
        FoldMirror = 3,

    }
}
