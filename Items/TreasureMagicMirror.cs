using System;
using System.Collections.Generic;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Microsoft.Xna.Framework;
using Terraria.Localization;
using Terraria.Map;

namespace LLL.Items
{
    /// <summary>
    /// 宝物水晶：传送至随机未开启的宝箱位置，并在工具提示中显示全图宝箱统计。
    /// 未击败骷髅王前排除地牢宝箱，未击败石巨人前排除神庙宝箱。
    /// 右键可切换为花之水晶。
    /// 带有智能缓存，每秒更新一次宝箱数据，极大降低性能开销。
    /// </summary>
    public class TreasureMagicMirror : ModItem
    {
        // ═══════════════════════════════════════════════════════════════
        // 🎞️ 精灵动画（贴图为 64×64 单帧、竖直排列共 16 帧）
        // ═══════════════════════════════════════════════════════════════
        private const int AnimationFrameCount = 16;   // 贴图高度 1024 ÷ 单帧高度 64
        private const int AnimationTicksPerFrame = 8; // 每帧 8 刻（60 刻/秒，约 7.5 帧/秒，一轮约 2.13 秒）

        public override void SetStaticDefaults()
        {
            Main.RegisterItemAnimation(Type, new DrawAnimationVertical(AnimationTicksPerFrame, AnimationFrameCount));
            ItemID.Sets.AnimatesAsSoul[Type] = true; // 掉落在世界中时也播放动画
        }

        // ═══════════════════════════════════════════════════════════════
        // 物品基础属性
        // ═══════════════════════════════════════════════════════════════
        public override void SetDefaults()
        {
            Item.width = 64;
            Item.height = 64;
            Item.maxStack = 1;
            Item.consumable = false;
            Item.useTime = 30;
            Item.useAnimation = 30;
            Item.useStyle = ItemUseStyleID.HoldUp;
            Item.UseSound = SoundID.Item6;
            Item.rare = ItemRarityID.Orange;
            Item.value = Item.sellPrice(0, 5, 0, 0);
        }

        // ═══════════════════════════════════════════════════════════════
        // ✋ 手持显示缩放与位置（只影响角色使用物品时手里的贴图）
        // ═══════════════════════════════════════════════════════════════
        private const float HeldItemScale = 0.65f; // 宝物水晶横向占满贴图，缩放后与花之水晶的视觉大小接近
        private const float HeldOffsetX = 20f;     // 面向右时朝角色方向回移的像素数
        private const float HeldOffsetY = -10f;    // 正常重力时的纵向偏移（负值向上）

        public override void ModifyItemScale(Player player, ref float scale)
        {
            scale *= HeldItemScale;
        }

        // 原版 HoldUp 按整张 64×64 图框定位，缩小后透明边缘会让水晶悬在角色外侧；
        // 把物品位置朝角色回移并略微上移，让水晶贴到举起的手边（左右朝向与重力翻转均适配）。
        public override void UseStyle(Player player, Rectangle heldItemFrame)
        {
            player.itemLocation.X -= player.direction * HeldOffsetX;
            player.itemLocation.Y += player.gravDir * HeldOffsetY;
        }

        // ═══════════════════════════════════════════════════════════════
        // 🔄 形态切换（右键切换为花之水晶）
        // ═══════════════════════════════════════════════════════════════
        public override bool AltFunctionUse(Player player) => true;
        public override bool CanUseItem(Player player)
        {
            if (player.altFunctionUse == 2)
            {
                if (!IsPlanteraSwitchUnlocked)
                {
                    return false;
                }

                SwitchToPlantera();
                Terraria.Audio.SoundEngine.PlaySound(SoundID.Grab);
                return false;
            }
            return true;
        }

        public override bool CanRightClick() => IsPlanteraSwitchUnlocked;
        public override void RightClick(Player player)
        {
            if (!IsPlanteraSwitchUnlocked)
            {
                return;
            }

            SwitchToPlantera();
        }

        /// <summary>
        /// “宝物水晶 → 花之水晶”的右键切换是否已解锁：
        /// 原版世界在机械三王全部被击败后才会开始生成世纪之花花苞。
        /// </summary>
        private static bool IsPlanteraSwitchUnlocked =>
            NPC.downedMechBoss1 && NPC.downedMechBoss2 && NPC.downedMechBoss3;

        /// <summary>把当前物品原地换成花之水晶，保留词条与收藏状态。</summary>
        private void SwitchToPlantera()
        {
            int currentPrefix = Item.prefix;
            bool isFavorited = Item.favorited;
            Item.SetDefaults(ModContent.ItemType<PlanteraMagicMirror>());
            Item.Prefix(currentPrefix);
            Item.favorited = isFavorited;
        }

        public override bool ConsumeItem(Player player) => false;

        // ═══════════════════════════════════════════════════════════════
        // 🗺️ 核心传送逻辑
        // ═══════════════════════════════════════════════════════════════
        public override bool? UseItem(Player player)
        {
            TeleportToRandomChest(player);
            return true;
        }

        // ─── Boss 进度门槛 ──────────────────────────────────────────────
        // 原版不会为每个宝箱记录“所属建筑”，所以看宝箱所在格的自然背景墙：
        //   · 地牢：Main.wallDungeon（各色自然生成的地牢背景墙）
        //   · 神庙：WallID.LihzahrdBrickUnsafe（自然生成的丛林蜥蜴神庙背景墙）
        // 这与原版判断传送危险区域的方式一致，不依赖宝箱外观或箱内物品。
        // 安全墙（玩家制作/放置的墙）不在 Main.wallDungeon 中，因此普通宝箱
        // 和玩家用安全墙自建的房间不会被误判为地牢。
        private enum ProtectedArea
        {
            None,
            Dungeon,
            Temple
        }

        private static ProtectedArea GetProtectedArea(Chest chest)
        {
            // 仅在 IsValidTargetChest 已确认坐标合法、该格是宝箱后调用。
            int wallType = Main.tile[chest.x, chest.y].WallType;

            if (wallType == WallID.LihzahrdBrickUnsafe)
                return ProtectedArea.Temple;

            if (wallType < Main.wallDungeon.Length && Main.wallDungeon[wallType])
                return ProtectedArea.Dungeon;

            return ProtectedArea.None;
        }

        /// <summary>
        /// 读取世界保存的原版 Boss 进度（不是只统计本次进世界后击杀的 CorePlayer 进度）：
        /// 骷髅王 → NPC.downedBoss3；石巨人 → NPC.downedGolemBoss。
        /// </summary>
        private static bool IsLockedByProgression(ProtectedArea area)
        {
            if (area == ProtectedArea.Dungeon)
                return !NPC.downedBoss3;

            if (area == ProtectedArea.Temple)
                return !NPC.downedGolemBoss;

            return false;
        }

        // ─── 宝箱有效性过滤器 ──────────────────────────────────────────
        // 📐 边界死区：40格 → 距离世界边缘至少40格（约640像素），
        //    防止传送到地图边界外或生成在不可站立的位置。
        //    该值也可调大（如60）以更安全，但会减少可选宝箱数量。
        private bool IsValidTargetChest(Chest chest)
        {
            if (chest == null) return false;

            if (chest.x < 40 || chest.x > Main.maxTilesX - 40 ||
                chest.y < 40 || chest.y > Main.maxTilesY - 40)
                return false;

            Tile tile = Main.tile[chest.x, chest.y];
            if (tile == null || !tile.HasTile || !TileID.Sets.BasicChest[tile.TileType])
                return false;

            // 注意：不检查 chest.item 是否为空，因为空箱子也可作为传送点
            return true;
        }

        private void TeleportToRandomChest(Player player)
        {
            List<Vector2> chestPositions = new List<Vector2>();
            int lockedChestCount = 0;

            // 遍历所有宝箱（最多 8000 个）
            for (int i = 0; i < Main.chest.Length; i++)
            {
                Chest chest = Main.chest[i];
                if (!IsValidTargetChest(chest))
                    continue;

                // 被 Boss 进度锁定的宝箱不进入候选池，因此不会被抽中，
                // 也不会改变其它可传送宝箱被抽中的概率。
                if (IsLockedByProgression(GetProtectedArea(chest)))
                {
                    lockedChestCount++;
                    continue;
                }

                chestPositions.Add(new Vector2(chest.x * 16f, chest.y * 16f));
            }

            if (chestPositions.Count > 0)
            {
                Vector2 targetPosition = Main.rand.Next(chestPositions);

                // ✨ 传送特效（起飞和落地各20个粒子）
                //    粒子类型：金币 + 魔法镜碎片
                //    DustID.GoldCoin → 金色闪光
                //    DustID.MagicMirror → 蓝紫色魔法粒子
                //    📐 数量 20 可调（10~40），影响华丽程度。
                for (int i = 0; i < 20; i++)
                {
                    Dust.NewDust(player.position, player.width, player.height,
                        DustID.GoldCoin, 0f, 0f, 150, default(Color), 1.5f);
                    Dust.NewDust(player.position, player.width, player.height,
                        DustID.MagicMirror, 0f, 0f, 150, default(Color), 1.2f);
                }

                player.Teleport(targetPosition, 1);
                player.velocity = Vector2.Zero;

                // 落地特效
                for (int i = 0; i < 20; i++)
                {
                    Dust.NewDust(player.position, player.width, player.height,
                        DustID.GoldCoin, 0f, 0f, 150, default(Color), 1.5f);
                    Dust.NewDust(player.position, player.width, player.height,
                        DustID.MagicMirror, 0f, 0f, 150, default(Color), 1.2f);
                }
            }
            else
            {
                // 还有宝箱，只是全在未解锁区域时，不再误报为“地图里没有宝箱”。
                string failKey = lockedChestCount > 0
                    ? "Mods.LLL.Items.TreasureMagicMirror.NoAvailableChestsFound"
                    : "Mods.LLL.Items.TreasureMagicMirror.NoChestsFound";
                string failText = Language.GetTextValue(failKey);
                Main.NewText(failText, Color.Red);
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // 🏷️ 获取宝箱名称（支持原版、模组、玩家自定义）
        // ═══════════════════════════════════════════════════════════════
        private string GetChestName(Chest chest)
        {
            // 1. 玩家自定义名字（铁砧命名）优先级最高
            if (!string.IsNullOrEmpty(chest.name))
                return chest.name;

            Tile tile = Main.tile[chest.x, chest.y];
            int type = tile.TileType;
            int style = tile.TileFrameX / 36; // 每个宝箱样式占用36像素宽度

            // 2. 原版宝箱：使用官方本地化数组
            if (type == TileID.Containers && style < Lang.chestType.Length)
                return Lang.chestType[style].Value;
            if (type == TileID.Containers2 && style < Lang.chestType2.Length)
                return Lang.chestType2[style].Value;

            // 3. Mod 宝箱兜底：通过掉落物名称
            int dropItemId = TileLoader.GetItemDropFromTypeAndStyle(type, style);
            if (dropItemId > 0)
                return Lang.GetItemNameValue(dropItemId);

            // 4. Mod 宝箱：直接取 ModTile 名称
            ModTile modTile = TileLoader.GetTile(type);
            if (modTile != null)
                return modTile.Name;

            // 5. 终极兜底
            return Language.GetTextValue("Mods.LLL.Items.TreasureMagicMirror.UnknownChest");
        }

        // ═══════════════════════════════════════════════════════════════
        // 📊 工具提示 —— 显示宝箱统计（带缓存）
        // ═══════════════════════════════════════════════════════════════
        // 缓存策略：每60帧（约1秒）重新扫描一次全图宝箱，
        // 避免每帧遍历8000个宝箱影响性能。
        private static Dictionary<string, int> _cachedChestStats = new Dictionary<string, int>();
        private static int _cachedEligibleChestCount = 0;
        private static int _cachedLockedChestCount = 0;
        private static uint _lastUpdateFrame = 0;
        private static bool _cachedDungeonUnlocked = false;
        private static bool _cachedTempleUnlocked = false;

        public override void ModifyTooltips(List<TooltipLine> tooltips)
        {
            if (Main.gameMenu) return;

            // 右键切换的说明：未解锁时只显示灰色的解锁条件，解锁后显示正常的切换提示。
            string switchText = Language.GetTextValue(IsPlanteraSwitchUnlocked
                ? "Mods.LLL.Items.TreasureMagicMirror.SwitchUnlocked"
                : "Mods.LLL.Items.TreasureMagicMirror.SwitchLocked");

            TooltipLine switchLine = new TooltipLine(Mod, "PlanteraSwitch", switchText);
            if (!IsPlanteraSwitchUnlocked)
            {
                switchLine.OverrideColor = Color.Gray;
            }
            tooltips.Add(switchLine);

            // 🚀 性能优化：每隔60帧（1秒）更新一次缓存
            //    60帧是性能和实时性的良好平衡点。
            //    可调范围：30~120。值越小更新越频繁，但性能消耗也越大。
            //    刚击败骷髅王/石巨人时也立即刷新，让可传送宝箱的数量和分布同步变化。
            bool dungeonUnlocked = NPC.downedBoss3;
            bool templeUnlocked = NPC.downedGolemBoss;
            if (Main.GameUpdateCount - _lastUpdateFrame > 60 || _lastUpdateFrame == 0 ||
                _cachedDungeonUnlocked != dungeonUnlocked || _cachedTempleUnlocked != templeUnlocked)
            {
                _cachedChestStats.Clear();
                _cachedEligibleChestCount = 0;
                _cachedLockedChestCount = 0;

                for (int i = 0; i < Main.chest.Length; i++)
                {
                    Chest chest = Main.chest[i];
                    if (!IsValidTargetChest(chest))
                        continue;

                    if (IsLockedByProgression(GetProtectedArea(chest)))
                    {
                        _cachedLockedChestCount++;
                        continue;
                    }

                    _cachedEligibleChestCount++;

                    string chestName = GetChestName(chest);
                    if (!_cachedChestStats.ContainsKey(chestName))
                        _cachedChestStats[chestName] = 0;
                    _cachedChestStats[chestName]++;
                }

                _cachedDungeonUnlocked = dungeonUnlocked;
                _cachedTempleUnlocked = templeUnlocked;
                _lastUpdateFrame = Main.GameUpdateCount;
            }

            // 替换描述中的 {0} 为当前可传送的宝箱总数（不含被 Boss 进度锁定的宝箱）
            foreach (TooltipLine line in tooltips)
            {
                if (line.Text.Contains("{0}"))
                {
                    line.Text = line.Text.Replace("{0}", _cachedEligibleChestCount.ToString());
                }
            }

            // 如果有宝箱，显示分类统计列表
            if (_cachedEligibleChestCount > 0)
            {
                string headerText = Language.GetTextValue("Mods.LLL.Items.TreasureMagicMirror.ChestListHeader");
                tooltips.Add(new TooltipLine(Mod, "ChestStatsHeader", headerText) { OverrideColor = Color.Gray });

                foreach (var kvp in _cachedChestStats)
                {
                    tooltips.Add(new TooltipLine(Mod, $"ChestStat_{kvp.Key}",
                        $"{kvp.Key}: {kvp.Value}") { OverrideColor = Color.LightGoldenrodYellow });
                }
            }
            else
            {
                // 没有可传送的宝箱时显示红色警告；若只是被区域门槛锁定，使用中性的提示。
                string failKey = _cachedLockedChestCount > 0
                    ? "Mods.LLL.Items.TreasureMagicMirror.NoAvailableChestsFound"
                    : "Mods.LLL.Items.TreasureMagicMirror.NoChestsFound";
                string failText = Language.GetTextValue(failKey);
                tooltips.Add(new TooltipLine(Mod, "NoChestsWarning", failText) { OverrideColor = Color.Red });
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // 🔧 合成配方
        // ═══════════════════════════════════════════════════════════════
        public override void AddRecipes()
        {
            Recipe recipe = CreateRecipe();
            recipe.AddIngredient(ItemID.MagicMirror, 1);
            recipe.AddIngredient(ItemID.FallenStar, 10);
            recipe.AddTile(TileID.WorkBenches);
            recipe.Register();
        }
    }
}
