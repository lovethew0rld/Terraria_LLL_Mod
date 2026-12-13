using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using Terraria.UI;
using LLL;

namespace LLL.Systems
{
    /// <summary>
    /// 「自动重铸」第一格饰品栏的高亮特效。
    ///
    /// 【坐标策略：定标常量 + 原版饰品栏校准，不再做额外栏的动态推算】
    ///
    /// 1. 有原版饰品栏（armor[3..7]）里的物品被绘制时 → 用它的真实中心反推第一格（最准，且随 UI 缩放自动跟随）。
    /// 2. 没有可校准的物品时 → 用**定标常量**（2026-12-13 实测）：
    ///       x = screenWidth - 69.9
    ///       y = DrawVerticalAlignment + 168.1
    ///    这两个是"锚点偏移"，换分辨率也跟得住。
    ///
    /// ⚠️ 模组的额外饰品栏**不参与校准**：tML 给它们算行号时会受"已绘制了几个原版槽位"影响，
    ///    我们自己复算会差一两行（实测会整体偏上），所以干脆不用它们。
    /// ⚠️ 盔甲栏（armor[0..2]）也不能用：原版在盔甲与饰品之间留了额外间距。
    ///
    /// 【重新定标的方法】
    /// 把 DebugShowCalibration 改成 true，进游戏、3 号位放一件饰品、打开背包，
    /// 聊天框会打出「定标值 / 实测值 / 差值」；按实测值更新下面四个常量即可。
    /// </summary>
    public class AutoReforgeSlotHighlight : ModSystem
    {
        // ═══════════════════════════════════════════════════════════════
        // 定标常量（2026-12-13 实测：screenWidth 1570、UIScale 1.63）
        // ═══════════════════════════════════════════════════════════════

        /// <summary>实测时的屏幕宽度。</summary>
        private const float RefScreenWidth = 1570f;

        /// <summary>实测时第一格饰品的屏幕中心 X。</summary>
        private const float RefCenterX = 1500.1f;

        /// <summary>实测时第一格饰品的屏幕中心 Y。</summary>
        private const float RefCenterY = 598.1f;

        /// <summary>实测时的 AccessorySlotLoader.DrawVerticalAlignment。</summary>
        private const float RefDrawVerticalAlignment = 430f;

        /// <summary>第一个饰品栏在 Player.armor 里的下标。</summary>
        internal const int FirstAccessorySlot = 3;

        /// <summary>相邻两格的垂直间距基数（要乘背包缩放），仅用于校准器计算行差。</summary>
        internal const float RowStep = 56f;

        /// <summary>格子的绘制缩放（用户已确认的尺寸基准）。</summary>
        private const float InventoryScale = 0.85f;

        /// <summary>边框粗细（UI 像素）。</summary>
        private const int BorderThickness = 2;

        /// <summary>光点数量（对称分布）。</summary>
        private const int SparkleCount = 2;

        // ═══════════════════════════════════════════════════════════════
        // 调试开关
        // ═══════════════════════════════════════════════════════════════
        private static bool DebugShowCalibration = false;

        private static Vector2 _lastLoggedDelta = new Vector2(float.NaN, float.NaN);
        private static uint _lastDebugFrame = 0;

        // ═══════════════════════════════════════════════════════════════
        // 校准数据（只用于绘制与调试，不参与长期学习）
        // ═══════════════════════════════════════════════════════════════

        /// <summary>本帧从原版饰品栏反推出的第一格中心。</summary>
        internal static Vector2 CalibratedSlotCenter;

        /// <summary>校准发生在哪一帧。</summary>
        internal static uint CalibratedFrame = uint.MaxValue;

        internal static void SetCalibration(Vector2 slot3Center)
        {
            CalibratedSlotCenter = slot3Center;
            CalibratedFrame = Main.GameUpdateCount;
        }

        // ═══════════════════════════════════════════════════════════════
        // 画层注册
        // ═══════════════════════════════════════════════════════════════

        public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
        {
            int inventoryIndex = layers.FindIndex(layer => layer.Name.Equals("Vanilla: Inventory"));
            int insertAt = inventoryIndex >= 0 ? inventoryIndex + 1 : layers.Count;

            layers.Insert(insertAt, new LegacyGameInterfaceLayer(
                "LLL: AutoReforgeSlotHighlight",
                DrawHighlight,
                InterfaceScaleType.UI));
        }

        // ═══════════════════════════════════════════════════════════════
        // 绘制
        // ═══════════════════════════════════════════════════════════════

        private static bool DrawHighlight()
        {
            if (Main.dedServ) return true;
            if (!Main.playerInventory) return true;

            // 只在"护甲/饰品页"显示（0=护甲饰品，1=NPC住房，其余=宠物/矿车/坐骑/照明）
            if (Main.EquipPage != 0) return true;

            if (!ModContent.GetInstance<LLLServerConfig>().EnableAutoReforge) return true;

            if (DebugShowCalibration) DebugOutput();

            if (!TryGetSlotCenter(out Vector2 center)) return true;

            Texture2D pixel = TextureAssets.MagicPixel.Value;
            Texture2D back = TextureAssets.InventoryBack.Value;
            SpriteBatch sb = Main.spriteBatch;
            if (sb == null || pixel == null || back == null) return true;

            float size = back.Width * InventoryScale;
            Rectangle slot = new Rectangle(
                (int)(center.X - size * 0.5f),
                (int)(center.Y - size * 0.5f),
                (int)size,
                (int)size);

            float time = Main.GlobalTimeWrappedHourly;

            // ─── 呼吸边框：透明度在 0.35 ~ 0.9 之间来回 ───
            float pulse = 0.5f + 0.5f * (float)Math.Sin(time * 4f);
            float alpha = MathHelper.Lerp(0.35f, 0.9f, pulse);
            Color gold = new Color(255, 200, 60) * alpha;

            DrawBorder(sb, pixel, slot, gold);

            // ─── 两颗对称光点绕格子中心转圈 ───
            float radius = slot.Width * 0.5f + 6f;
            float baseAngle = time * 0.6f * MathHelper.TwoPi;

            for (int i = 0; i < SparkleCount; i++)
            {
                float angle = baseAngle + i * MathHelper.TwoPi / SparkleCount;
                float twinkle = 0.6f + 0.4f * (float)Math.Sin(time * 6f + i * 2.1f);
                Color sparkColor = new Color(255, 235, 150) * twinkle;

                DrawSpark(sb, pixel, center, angle - 0.18f, radius, 2, sparkColor * 0.45f);
                DrawSpark(sb, pixel, center, angle, radius, 4, sparkColor);
            }

            return true;
        }

        /// <summary>
        /// 取第一格中心：本帧有原版饰品被绘制就用实测值，否则用定标常量。
        /// </summary>
        private static bool TryGetSlotCenter(out Vector2 center)
        {
            if (CalibratedFrame == Main.GameUpdateCount)
            {
                center = CalibratedSlotCenter;
                return true;
            }

            center = GetFixedCenter();
            return true;
        }

        /// <summary>定标常量换算出的第一格中心（锚定屏幕右边缘与 DrawVerticalAlignment）。</summary>
        private static Vector2 GetFixedCenter()
        {
            float x = Main.screenWidth - (RefScreenWidth - RefCenterX);
            float y = AccessorySlotLoader.DrawVerticalAlignment + (RefCenterY - RefDrawVerticalAlignment);
            return new Vector2(x, y);
        }

        // ═══════════════════════════════════════════════════════════════
        // 调试输出：定标值 vs 实测值
        // ═══════════════════════════════════════════════════════════════

        private static void DebugOutput()
        {
            if (CalibratedFrame != Main.GameUpdateCount) return;
            if (Main.GameUpdateCount - _lastDebugFrame < 30) return;

            Vector2 fixedCenter = GetFixedCenter();
            Vector2 delta = CalibratedSlotCenter - fixedCenter;

            bool changed = float.IsNaN(_lastLoggedDelta.X)
                || Math.Abs(delta.X - _lastLoggedDelta.X) >= 1f
                || Math.Abs(delta.Y - _lastLoggedDelta.Y) >= 1f;
            if (!changed) return;

            _lastLoggedDelta = delta;
            _lastDebugFrame = Main.GameUpdateCount;

            string message =
                $"[高亮定标] 实测=({CalibratedSlotCenter.X:F1},{CalibratedSlotCenter.Y:F1}) "
                + $"定标=({fixedCenter.X:F1},{fixedCenter.Y:F1}) 差值=({delta.X:F1},{delta.Y:F1}) "
                + $"| screenWidth={Main.screenWidth} DrawVerticalAlignment={AccessorySlotLoader.DrawVerticalAlignment} "
                + $"UIScale={Main.UIScale:F2} inventoryScale={Main.inventoryScale:F2} "
                + $"格尺寸={(TextureAssets.InventoryBack.Value?.Width ?? 0) * InventoryScale:F1}";

            Main.NewText(message, Color.Yellow);
            ModContent.GetInstance<AutoReforgeSlotHighlight>().Mod.Logger.Info(message);
        }

        /// <summary>
        /// 画四条边的边框。
        /// 用"目标矩形"重载：它不会按贴图原始尺寸再乘一次，避免像素贴图不是 1×1 时被拉成光柱。
        /// </summary>
        private static void DrawBorder(SpriteBatch spriteBatch, Texture2D pixel, Rectangle slot, Color color)
        {
            const int t = BorderThickness;

            spriteBatch.Draw(pixel, new Rectangle(slot.Left, slot.Top, slot.Width, t), color);
            spriteBatch.Draw(pixel, new Rectangle(slot.Left, slot.Bottom - t, slot.Width, t), color);
            spriteBatch.Draw(pixel, new Rectangle(slot.Left, slot.Top, t, slot.Height), color);
            spriteBatch.Draw(pixel, new Rectangle(slot.Right - t, slot.Top, t, slot.Height), color);
        }

        /// <summary>在格子中心周围的指定角度画一个方形光点。</summary>
        private static void DrawSpark(SpriteBatch spriteBatch, Texture2D pixel, Vector2 center, float angle,
            float radius, int size, Color color)
        {
            Vector2 dir = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
            Vector2 pos = center + dir * radius - new Vector2(size * 0.5f);

            spriteBatch.Draw(pixel, new Rectangle((int)pos.X, (int)pos.Y, size, size), color);
        }
    }

    /// <summary>
    /// 坐标校准器：只从**原版饰品栏**反推第一格中心，用于绘制（更准）和调试输出。
    /// 额外饰品栏不参与 —— 它的行号受"已绘制多少个原版槽位"影响，复算会差一两行。
    /// </summary>
    public class AutoReforgeSlotCalibrator : GlobalItem
    {
        public override bool PreDrawInInventory(Item item, SpriteBatch spriteBatch, Vector2 position, Rectangle frame,
            Color drawColor, Color itemColor, Vector2 origin, float scale)
        {
            if (item == null || item.IsAir) return true;

            Player player = Main.LocalPlayer;
            if (player == null) return true;

            // 只认右半屏：拖拽物品、某些预览也会拿同一个 Item 引用在别处绘制
            if (position.X < Main.screenWidth * 0.5f) return true;

            // 行距用"实际绘制该物品时用的缩放"（饰品图标很小，不会被尺寸上限压缩，所以等于格子缩放）
            float slotScale = scale > 0f ? scale : Main.inventoryScale;
            float rowStep = AutoReforgeSlotHighlight.RowStep * slotScale;
            if (rowStep <= 0f) return true;

            for (int i = AutoReforgeSlotHighlight.FirstAccessorySlot; i <= 7; i++)
            {
                if (!ReferenceEquals(player.armor[i], item)) continue;

                Vector2 slot3 = position - new Vector2(0f, (i - AutoReforgeSlotHighlight.FirstAccessorySlot) * rowStep);
                AutoReforgeSlotHighlight.SetCalibration(slot3);
                break;
            }

            return true;
        }
    }
}
