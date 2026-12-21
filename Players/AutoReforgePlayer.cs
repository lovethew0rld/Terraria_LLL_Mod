using System;
using System.Collections.Generic;
using Terraria;
using Terraria.Localization;
using Terraria.ModLoader;
using Microsoft.Xna.Framework;
using LLL;
using LLL.Systems;

namespace LLL.Players
{
    /// <summary>
    /// 饰品词条同步（俗称“自动重铸”）。
    ///
    /// 【它做什么】
    /// 把任意一个功能饰品栏右上角的“小眼睛”从关闭切换为开启（隐藏 → 显示），
    /// 就把该格饰品的词条（Item.prefix）覆盖到其余所有饰品栏与装饰栏：
    ///   · 原版 7 个饰品栏（armor[3..9]）与 7 个装饰栏（armor[13..19]）
    ///   · 其它模组注册的额外饰品栏（ModAccessorySlot 的 FunctionalItem / VanityItem）
    ///
    /// 【什么时候触发】
    /// 只在“小眼睛”由关变开时触发，完全手动：
    ///   · 原版：Player.hideVisibleAccessory[3..9] 从 true(隐藏) 变为 false(显示)
    ///   · 模组额外栏：ModAccessorySlot.HideVisuals 从 true(隐藏) 变为 false(显示)
    /// 每 10 帧对比一次快照；一次只处理“恰好一格变化且是开启小眼睛”的情况，
    /// 关闭小眼睛、多格同时变化（切换 Loadout、其它模组批量改可见性）直接忽略。
    ///
    /// 【什么时候什么都不做】
    ///   · 总开关关闭
    ///   · 来源格为空 / 不是饰品 / 词条为 0（素饰品）
    ///   · 把已经开启的小眼睛关闭（显示 → 隐藏）
    ///   · 一次检查里多格同时变化
    ///   · 进世界 / 刚打开开关：只建立快照，不自动同步
    ///
    /// 【为什么只改 prefix 就够】
    /// 饰品词条的加成是 Player.ApplyEquipFunctional 每帧按 item.prefix 现算的，
    /// 所以改完 prefix 后，下一帧的装备结算就会用上新词条，不需要重新穿脱装备。
    /// </summary>
    public class AutoReforgePlayer : ModPlayer
    {
        // ═══════════════════════════════════════════════════════════════
        // 📐 原版槽位常量（armor 数组布局）
        //    0..2   装备（头/身/腿）
        //    3..9   饰品栏（7 格）
        //    10..12 时装（头/身/腿）
        //    13..19 装饰栏（7 格）
        // ═══════════════════════════════════════════════════════════════
        private const int FirstAccessorySlot = 3;
        private const int FirstVanitySlot = 13;
        private const int VanillaSlotCount = 7;

        /// <summary>每 10 帧检查一次可见性快照（约 0.1667 秒）。</summary>
        private const int DetectionInterval = 10;

        /// <summary>上一帧的可见性快照（原版 armor 索引）。</summary>
        private bool[] _lastHideVisible;

        /// <summary>上一帧的可见性快照（模组额外栏）。</summary>
        private readonly Dictionary<ModAccessorySlot, bool> _lastExtraHidden =
            new Dictionary<ModAccessorySlot, bool>();

        /// <summary>
        /// 是否已经建立过快照。进世界 / 打开开关后的第一帧只建立快照，不触发同步。
        /// </summary>
        private bool _hasSnapshot;

        // ═══════════════════════════════════════════════════════════════
        // 🔄 生命周期：重置状态
        // ═══════════════════════════════════════════════════════════════

        public override void Initialize()
        {
            ResetSnapshot();
        }

        public override void OnEnterWorld()
        {
            // 全手动：进世界只重建快照，不自动同步。
            ResetSnapshot();
        }

        public override void OnRespawn()
        {
            // 防止死亡/重生时可见性被重置，被误判成“点了眼睛”。
            ResetSnapshot();
        }

        private void ResetSnapshot()
        {
            _hasSnapshot = false;
            _lastHideVisible = null;
            _lastExtraHidden.Clear();
        }

        // ═══════════════════════════════════════════════════════════════
        // ⚙️ 每 10 帧：对比可见性快照，找出被开启小眼睛的那一格
        // ═══════════════════════════════════════════════════════════════

        public override void PostUpdateEquips()
        {
            // 只处理本地玩家（模组的其余功能同样只考虑单人）
            if (Player.whoAmI != Main.myPlayer) return;

            LLLServerConfig config = ModContent.GetInstance<LLLServerConfig>();

            if (!config.EnableAutoReforge)
            {
                // 关闭期间不记录；重新打开后从当前状态重建快照，不会把关闭期间的变化当成点击。
                _hasSnapshot = false;
                return;
            }

            if (!_hasSnapshot)
            {
                CaptureSnapshot();
                return;
            }

            if (Main.GameUpdateCount % DetectionInterval != 0) return;

            int changedVanillaSlot = -1;
            ModAccessorySlot changedModSlot = null;
            int changeCount = 0;
            bool turnedEyeOn = false;

            // ─── 原版饰品栏的“小眼睛” ───
            // hideVisibleAccessory[i]：true = 隐藏（小眼睛关闭），false = 显示（小眼睛开启）。
            bool[] hide = Player.hideVisibleAccessory;
            for (int i = FirstAccessorySlot; i < FirstAccessorySlot + VanillaSlotCount; i++)
            {
                if (i >= hide.Length || _lastHideVisible == null || i >= _lastHideVisible.Length) break;
                if (hide[i] == _lastHideVisible[i]) continue;

                changedVanillaSlot = i;
                turnedEyeOn = !hide[i]; // 只有 隐藏(true) → 显示(false) 才算开启小眼睛
                changeCount++;
            }

            // ─── 模组额外饰品栏的“小眼睛” ───
            // HideVisuals：true = 隐藏（小眼睛关闭），false = 显示（小眼睛开启）。
            if (ModAccessorySlot.Player == Player)
            {
                foreach (ModAccessorySlot slot in ModContent.GetContent<ModAccessorySlot>())
                {
                    if (slot == null) continue;
                    if (!_lastExtraHidden.TryGetValue(slot, out bool last)) continue;
                    if (slot.HideVisuals == last) continue;

                    changedModSlot = slot;
                    turnedEyeOn = !slot.HideVisuals; // 同上，只认 隐藏 → 显示
                    changeCount++;
                }
            }

            CaptureSnapshot();

            // 只认“恰好一格变化，且是把小眼睛从关闭切换为开启”；
            // 关闭小眼睛、多格同时变化（异常 / 套装切换）一律忽略。
            if (changeCount != 1 || !turnedEyeOn) return;

            Item source = changedVanillaSlot >= 0
                ? Player.armor[changedVanillaSlot]
                : changedModSlot?.FunctionalItem;

            // 来源格为空 / 不是饰品 / 没有词条（素饰品）→ 跳过，避免把别人洗白。
            if (source == null || source.IsAir || !source.accessory) return;
            if (source.prefix <= 0) return;
            if (!source.IsAPrefixableAccessory()) return;

            int changed = SyncAll(source.prefix, config, changedVanillaSlot, changedModSlot);
            if (changed <= 0) return;

            string sourceLabel = changedVanillaSlot >= 0
                ? $"armor[{changedVanillaSlot}]"
                : changedModSlot?.GetType().Name ?? "unknown";

            Mod.Logger.Info(Language.GetTextValue(
                "Mods.LLL.Logs.AutoReforgeSynced",
                sourceLabel, changed, source.prefix));

            string message = Language.GetTextValue("Mods.LLL.Messages.AutoReforgeSynced", changed);
            Main.NewText(message, new Color(120, 200, 255));
        }

        /// <summary>记录当前所有可见性开关的状态。</summary>
        private void CaptureSnapshot()
        {
            bool[] hide = Player.hideVisibleAccessory;
            if (_lastHideVisible == null || _lastHideVisible.Length != hide.Length)
                _lastHideVisible = new bool[hide.Length];
            Array.Copy(hide, _lastHideVisible, hide.Length);

            _lastExtraHidden.Clear();
            if (ModAccessorySlot.Player == Player)
            {
                foreach (ModAccessorySlot slot in ModContent.GetContent<ModAccessorySlot>())
                {
                    if (slot == null) continue;
                    _lastExtraHidden[slot] = slot.HideVisuals;
                }
            }

            _hasSnapshot = true;
        }

        // ═══════════════════════════════════════════════════════════════
        // 🔁 同步本体
        // ═══════════════════════════════════════════════════════════════

        /// <summary>
        /// 把指定词条覆盖到所有目标格子，返回真正被改动的件数。
        /// sourceVanillaSlot / sourceModSlot 是模板格，本身不再被覆盖。
        /// </summary>
        private int SyncAll(int prefix, LLLServerConfig config, int sourceVanillaSlot, ModAccessorySlot sourceModSlot)
        {
            int changed = 0;

            // ─── 原版饰品栏（跳过模板格） ───
            if (config.AutoReforgeIncludeAccessories)
            {
                for (int i = FirstAccessorySlot; i < FirstAccessorySlot + VanillaSlotCount; i++)
                {
                    if (i == sourceVanillaSlot) continue;
                    changed += TryApplyPrefix(Player.armor[i], prefix);
                }
            }

            // ─── 原版装饰栏 ───
            if (config.AutoReforgeIncludeVanity)
            {
                for (int i = FirstVanitySlot; i < FirstVanitySlot + VanillaSlotCount; i++)
                    changed += TryApplyPrefix(Player.armor[i], prefix);
            }

            // ─── 其它模组的额外饰品栏 ───
            // ModAccessorySlot 是每个额外栏一个实例，FunctionalItem / VanityItem 直接给物品。
            // 注意：ModAccessorySlot.Player 是静态属性（内部就是 Main.CurrentPlayer），
            // 所以它不是“这个槽属于谁”，而是“当前正在结算谁”——单人下永远等于本地玩家。
            if (ModAccessorySlot.Player == Player)
            {
                foreach (ModAccessorySlot slot in ModContent.GetContent<ModAccessorySlot>())
                {
                    if (slot == null) continue;

                    // 模板格的功能饰品跳过；同一格的装饰品仍作为目标。
                    if (config.AutoReforgeIncludeAccessories && slot != sourceModSlot)
                        changed += TryApplyPrefix(slot.FunctionalItem, prefix);

                    if (config.AutoReforgeIncludeVanity)
                        changed += TryApplyPrefix(slot.VanityItem, prefix);
                }
            }

            return changed;
        }

        /// <summary>
        /// 给单个物品套用词条。返回 1 表示真的改了，0 表示跳过。
        /// </summary>
        private static int TryApplyPrefix(Item item, int prefix)
        {
            if (item == null || item.IsAir || !item.accessory) return 0;
            if (item.prefix == prefix) return 0;                 // 已经是目标词条
            if (!item.IsAPrefixableAccessory()) return 0;        // 这饰品天生不能附魔
            if (!PrefixRegistry.IsValid(item, prefix)) return 0; // 该词条对这件物品不合法（含模组词条）

            // Item.Prefix 内部还会再校验一次，并重算 damage / crit / value 等数值
            return item.Prefix(prefix) ? 1 : 0;
        }
    }
}
