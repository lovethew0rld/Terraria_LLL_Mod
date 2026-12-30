using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.Localization;
using Terraria.Map;
using Terraria.ModLoader;
using Terraria.UI;
using Terraria.UI.Chat;

namespace LLL.Systems
{
    /// <summary>
    /// 信息配饰显示扩展中的方位提示：在角色周围用纯文字显示“目标名称 + 旋转的 ► 指针”，
    /// 像 Boss Cursor 一样环绕角色，但不使用任何自定义贴图。
    ///
    /// 目标完全沿用原版，不接管、不改变原版信息栏文字和选择目标的逻辑：
    ///   · 金属探测器：Main.SceneMetrics.bestOre 与 ClosestOrePosition；
    ///   · 生命体分析机：Main.LocalPlayer.accCritterGuideNumber 指向的 Main.npc[index]，
    ///     也就是原版信息栏当前显示的稀有生物 / 小动物 / NPC。
    ///
    /// 名字保持正向，只有“►”按“角色 → 目标”的角度旋转，所以方向是连续的 360°。
    /// 两种信息配饰同时生效时，若两个浮动标签重叠，生命体分析机的标签会自动向外再让一层。
    /// </summary>
    public class InfoDisplayDirection : ModSystem
    {
        private const string ArrowGlyph = "►";

        private const float PlayerClearance = 32f; // 名字靠近玩家的一侧与玩家中心的距离
        private const float ArrowGap = 8f;         // 名字外沿与箭头之间的空隙
        private const float ArrowScale = 1.2f;
        private const float OverlapShift = 26f;    // 标签重叠时每次向外挪动的距离
        private const int MaxOverlapAttempts = 8;

        private static readonly Color MetalLabelColor = new Color(255, 236, 170);
        private static readonly Color MetalArrowColor = new Color(255, 205, 70);
        private static readonly Color LifeformLabelColor = new Color(205, 255, 215);
        private static readonly Color LifeformArrowColor = new Color(130, 255, 165);

        private readonly struct IndicatorLayout
        {
            public readonly Vector2 LabelCenter;
            public readonly Vector2 ArrowCenter;
            public readonly Vector2 LabelSize;
            public readonly Rectangle Bounds;

            public IndicatorLayout(Vector2 labelCenter, Vector2 arrowCenter, Vector2 labelSize, Rectangle bounds)
            {
                LabelCenter = labelCenter;
                ArrowCenter = arrowCenter;
                LabelSize = labelSize;
                Bounds = bounds;
            }
        }

        public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
        {
            int cursorIndex = layers.FindIndex(layer => layer.Name.Equals("Vanilla: Cursor"));
            if (cursorIndex < 0)
                cursorIndex = layers.Count;

            var indicatorLayer = new LegacyGameInterfaceLayer(
                "LLL: Info Display Direction",
                delegate
                {
                    if (!Main.dedServ)
                        DrawIndicators(Main.spriteBatch);
                    return true;
                },
                InterfaceScaleType.Game);

            layers.Insert(cursorIndex, indicatorLayer);
        }

        private static void DrawIndicators(SpriteBatch spriteBatch)
        {
            if (Main.gameMenu || Main.mapFullscreen) return;

            Player player = Main.LocalPlayer;
            if (player == null || !player.active || player.dead) return;

            LLLServerConfig config = ModContent.GetInstance<LLLServerConfig>();

            Rectangle metalDetectorBounds = Rectangle.Empty;
            bool hasMetalDetectorIndicator = false;

            if (TryGetMetalDetectorTarget(player, config, out string metalLabel, out Vector2 metalTargetCenter))
            {
                metalDetectorBounds = DrawFloatingIndicator(
                    spriteBatch,
                    player,
                    metalTargetCenter,
                    metalLabel,
                    MetalLabelColor,
                    MetalArrowColor);
                hasMetalDetectorIndicator = true;
            }

            if (TryGetLifeformAnalyzerTarget(player, config, out string lifeformLabel, out Vector2 lifeformTargetCenter))
            {
                DrawFloatingIndicator(
                    spriteBatch,
                    player,
                    lifeformTargetCenter,
                    lifeformLabel,
                    LifeformLabelColor,
                    LifeformArrowColor,
                    hasMetalDetectorIndicator ? metalDetectorBounds : (Rectangle?)null);
            }
        }

        private static bool TryGetMetalDetectorTarget(
            Player player,
            LLLServerConfig config,
            out string label,
            out Vector2 targetCenter)
        {
            label = null;
            targetCenter = default;

            if (!config.EnableMetalDetectorDirection || !player.accOreFinder) return false;

            SceneMetrics metrics = Main.SceneMetrics;
            if (metrics == null || metrics.bestOre <= 0 || !metrics.ClosestOrePosition.HasValue) return false;

            Point tilePosition = metrics.ClosestOrePosition.Value;
            Tile tile = Framing.GetTileSafely(tilePosition.X, tilePosition.Y);

            // 目标被挖掉 / 已不再有效时先不画，等原版下一次扫描更新数据。
            if (!SceneMetrics.IsValidForOreFinder(tile)) return false;

            string oreName = GetOreName(tilePosition, tile);
            if (string.IsNullOrEmpty(oreName)) return false;

            targetCenter = new Vector2(tilePosition.X * 16f + 8f, tilePosition.Y * 16f + 8f);
            label = BuildLabel(oreName, player.Center, targetCenter, config.ShowMetalDetectorDistance);
            return true;
        }

        private static bool TryGetLifeformAnalyzerTarget(
            Player player,
            LLLServerConfig config,
            out string label,
            out Vector2 targetCenter)
        {
            label = null;
            targetCenter = default;

            if (!config.EnableLifeformAnalyzerDirection || !player.accCritterGuide) return false;

            int npcIndex = player.accCritterGuideNumber;
            if (npcIndex >= Main.maxNPCs) return false; // 没有目标时原版会留下 255 或越界的值

            NPC npc = Main.npc[npcIndex];
            if (npc == null || !npc.active || npc.rarity <= 0) return false;

            string npcName = npc.GivenOrTypeName;
            if (string.IsNullOrEmpty(npcName)) return false;

            targetCenter = npc.Center;
            label = BuildLabel(npcName, player.Center, targetCenter, config.ShowLifeformAnalyzerDistance);
            return true;
        }

        private static string BuildLabel(string baseName, Vector2 playerCenter, Vector2 targetCenter, bool showDistance)
        {
            if (!showDistance) return baseName;

            int distanceInTiles = (int)Math.Round(
                Vector2.Distance(playerCenter, targetCenter) / 16f,
                MidpointRounding.AwayFromZero);

            return Language.GetTextValue("Mods.LLL.UI.InfoIndicatorLabelWithDistance", baseName, distanceInTiles);
        }

        /// <summary>
        /// 以玩家为中心画“名字 + 旋转的 ►”，返回它占据的屏幕矩形供另一个指示器避让。
        /// </summary>
        private static Rectangle DrawFloatingIndicator(
            SpriteBatch spriteBatch,
            Player player,
            Vector2 targetCenter,
            string label,
            Color labelColor,
            Color arrowColor,
            Rectangle? avoidBounds = null)
        {
            var font = FontAssets.MouseText.Value;

            Vector2 offset = targetCenter - player.Center;
            float distance = offset.Length();
            Vector2 direction = distance > 0.001f ? offset / distance : Vector2.UnitX;

            Vector2 labelSize = font.MeasureString(label);
            IndicatorLayout layout = ComputeIndicatorLayout(player, direction, labelSize, 0f);

            if (avoidBounds.HasValue)
            {
                float extraClearance = 0f;
                for (int attempt = 0;
                     attempt < MaxOverlapAttempts && layout.Bounds.Intersects(avoidBounds.Value);
                     attempt++)
                {
                    extraClearance += OverlapShift;
                    layout = ComputeIndicatorLayout(player, direction, labelSize, extraClearance);
                }
            }

            ChatManager.DrawColorCodedStringWithShadow(
                spriteBatch,
                font,
                label,
                layout.LabelCenter,
                labelColor,
                0f,
                layout.LabelSize / 2f,
                Vector2.One);

            // 屏幕坐标系 Y 向下，Atan2 得到的角度可直接用来顺时针旋转“朝右”的 ►。
            float rotation = (float)Math.Atan2(direction.Y, direction.X);
            ChatManager.DrawColorCodedStringWithShadow(
                spriteBatch,
                font,
                ArrowGlyph,
                layout.ArrowCenter,
                arrowColor,
                rotation,
                font.MeasureString(ArrowGlyph) / 2f,
                Vector2.One * ArrowScale);

            return layout.Bounds;
        }

        private static IndicatorLayout ComputeIndicatorLayout(
            Player player,
            Vector2 direction,
            Vector2 labelSize,
            float extraClearance)
        {
            var font = FontAssets.MouseText.Value;
            Vector2 screenPlayerCenter = player.Center - Main.screenPosition;

            // 名字保持正向，沿目标方向排在玩家外侧：
            // 玩家中心 → 留白 → 名字 → 空隙 → 旋转的 ►
            float labelHalfAlongDirection =
                Math.Abs(direction.X) * labelSize.X * 0.5f +
                Math.Abs(direction.Y) * labelSize.Y * 0.5f;

            Vector2 labelCenter = screenPlayerCenter
                + direction * (PlayerClearance + extraClearance + labelHalfAlongDirection);

            Vector2 arrowSize = font.MeasureString(ArrowGlyph) * ArrowScale;
            // 箭头本身会旋转，旋转后它的宽度方向正好沿着目标方向。
            float arrowHalfAlongDirection = arrowSize.X * 0.5f;
            Vector2 arrowCenter = labelCenter
                + direction * (labelHalfAlongDirection + ArrowGap + arrowHalfAlongDirection);

            Rectangle labelRect = new Rectangle(
                (int)Math.Floor(labelCenter.X - labelSize.X * 0.5f),
                (int)Math.Floor(labelCenter.Y - labelSize.Y * 0.5f),
                (int)Math.Ceiling(labelSize.X),
                (int)Math.Ceiling(labelSize.Y));

            float arrowBox = Math.Max(arrowSize.X, arrowSize.Y);
            Rectangle arrowRect = new Rectangle(
                (int)Math.Floor(arrowCenter.X - arrowBox * 0.5f),
                (int)Math.Floor(arrowCenter.Y - arrowBox * 0.5f),
                (int)Math.Ceiling(arrowBox),
                (int)Math.Ceiling(arrowBox));

            Rectangle bounds = Rectangle.Union(labelRect, arrowRect);
            bounds.Inflate(4, 4);

            return new IndicatorLayout(labelCenter, arrowCenter, labelSize, bounds);
        }

        /// <summary>
        /// 复刻原版金属探测器显示名字时的物块名查找方式。
        /// </summary>
        private static string GetOreName(Point tilePosition, Tile tile)
        {
            int baseOption = 0;
            MapHelper.GetTileBaseOption(tilePosition.X, tilePosition.Y, tile.TileType, tile, ref baseOption);

            // 原版对普通宝箱 / 假宝箱会把选项重置为 0。
            if (TileID.Sets.BasicChest[tile.TileType] || TileID.Sets.BasicChestFake[tile.TileType])
                baseOption = 0;

            int lookup = MapHelper.TileToLookup(tile.TileType, baseOption);
            return Lang.GetMapObjectName(lookup);
        }
    }
}
