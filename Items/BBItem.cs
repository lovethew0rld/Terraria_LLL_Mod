using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace LLL.Items
{
    /// <summary>
    /// 初始物品袋（BBItem）—— 右键打开可获得一大批消耗品。
    /// 角色第一次进入任何世界时可以获得一次，用于快速起步。
    ///
    /// 【内容】
    ///   · 约 30 种原版药水，每种 10~30 瓶
    ///   · 随机水果 1~100 个（取自原版「水果」配方组，共 19 种）
    ///   · 随机风筝 1 只（纯玩具）
    /// </summary>
    public class BBItem : ModItem
    {
        /// <summary>
        /// 可随机到的风筝：原版全部 24 种玩具风筝。
        /// （<c>WireKite</c> 是"精密线控仪"，不是玩具风筝，故意排除。）
        /// </summary>
        private static readonly int[] Kites =
        {
            ItemID.KiteBlue, ItemID.KiteBlueAndYellow, ItemID.KiteRed, ItemID.KiteRedAndYellow, ItemID.KiteYellow,
            ItemID.KiteWyvern, ItemID.KiteBoneSerpent, ItemID.KiteWorldFeeder, ItemID.KiteBunny, ItemID.KitePigron,
            ItemID.KiteManEater, ItemID.KiteJellyfishBlue, ItemID.KiteJellyfishPink, ItemID.KiteShark,
            ItemID.KiteSandShark, ItemID.KiteBunnyCorrupt, ItemID.KiteBunnyCrimson, ItemID.KiteGoldfish,
            ItemID.KiteAngryTrapper, ItemID.KiteKoi, ItemID.KiteCrawltipede, ItemID.KiteSpectrum,
            ItemID.KiteWanderingEye, ItemID.KiteUnicorn,
        };

        /// <summary>
        /// 「水果」配方组的兜底表：万一组还没建好（理论上不会），就用这份写死的 19 种。
        /// 内容与原版 <c>RecipeGroupID.Fruit</c> 一致。
        /// </summary>
        private static readonly int[] FallbackFruits =
        {
            ItemID.Apple, ItemID.Apricot, ItemID.Banana, ItemID.BlackCurrant, ItemID.BloodOrange,
            ItemID.Cherry, ItemID.Coconut, ItemID.Dragonfruit, ItemID.Elderberry, ItemID.Grapefruit,
            ItemID.Lemon, ItemID.Mango, ItemID.Peach, ItemID.Pineapple, ItemID.Plum,
            ItemID.Rambutan, ItemID.Starfruit, ItemID.SpicyPepper, ItemID.Pomegranate,
        };

        /// <summary>
        /// 设置物品的基础属性。
        /// </summary>
        public override void SetDefaults()
        {
            Item.width = 32;          // 物品图标宽度（像素）
            Item.height = 32;         // 物品图标高度（像素）
            Item.maxStack = 1;        // 最大堆叠数量为1，不可堆叠
            Item.consumable = true;   // 使用后物品消失（消耗品）
            Item.UseSound = SoundID.Item1;  // 使用音效：默认金属声
            Item.rare = 3;            // 物品稀有度（蓝色）
            Item.value = Item.sellPrice(0, 5, 0, 0);  // 售价5金币
        }

        /// <summary>
        /// 允许右键点击使用此物品。
        /// </summary>
        public override bool CanRightClick() => true;

        /// <summary>
        /// 右键点击时的具体逻辑：随机水果、随机风筝，外加每种 10~30 瓶原版药水。
        /// </summary>
        public override void RightClick(Player player)
        {
            // 药水数量：10~30瓶
            int potionCount = Main.rand.Next(10, 31);

            // ─── 随机水果：原版「水果」配方组（19 种），数量 30~100 ───
            int fruit = PickRandomFruit();
            if (fruit > 0)
                player.QuickSpawnItem(player.GetSource_OpenItem(Type), fruit, Main.rand.Next(30, 101));

            // ─── 随机风筝：纯玩具，1 只 ───
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), Kites[Main.rand.Next(Kites.Length)], 1);

            // ---- 各种药水（每种随机数量 10~30 瓶） ----
            // 防御/生存类
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.ObsidianSkinPotion, potionCount); // 黑曜石皮肤
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.RegenerationPotion, potionCount); // 再生
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.IronskinPotion, potionCount);     // 铁皮
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.EndurancePotion, potionCount);   // 耐力
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.LifeforcePotion, potionCount);   // 生命力
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.ThornsPotion, potionCount);      // 荆棘

            // 移动/探索类
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.SwiftnessPotion, potionCount);   // 敏捷
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.GillsPotion, potionCount);       // 鳃
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.WaterWalkingPotion, potionCount);// 水上行走
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.FlipperPotion, potionCount);     // 脚蹼
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.ShinePotion, potionCount);       // 光芒
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.NightOwlPotion, potionCount);    // 夜猫子
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.SpelunkerPotion, potionCount);   // 洞穴探险
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.HunterPotion, potionCount);      // 狩猎
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.TrapsightPotion, potionCount);   // 陷阱感应
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.WarmthPotion, potionCount);      // 温暖

            // 战斗/增益类
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.BattlePotion, potionCount);      // 战斗
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.ArcheryPotion, potionCount);     // 箭术
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.MagicPowerPotion, potionCount);  // 魔法力量
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.ManaRegenerationPotion, potionCount); // 魔力再生
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.RagePotion, potionCount);        // 暴怒
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.WrathPotion, potionCount);       // 怒气
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.InfernoPotion, potionCount);     // 狱火

            // 生产/采集类
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.MiningPotion, potionCount);      // 采矿
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.BuilderPotion, potionCount);     // 建筑

            // 钓鱼/运气类
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.FishingPotion, potionCount);     // 钓鱼
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.SonarPotion, potionCount);       // 声呐
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.CratePotion, potionCount);       // 宝箱
            player.QuickSpawnItem(player.GetSource_OpenItem(Type), ItemID.LuckPotionGreater, potionCount); // 幸运（高级）
        }

        /// <summary>
        /// 从原版「水果」配方组里随机抽一种水果，返回物品 ID。
        ///
        /// 【为什么用配方组而不是写死列表】
        /// 原版在 Recipe.SetupRecipeGroups() 里注册了一个叫 "Fruit" 的组（水果沙拉的"任意水果"就是它），
        /// tModLoader 又把它暴露成 RecipeGroupID.Fruit，组里的物品直接可取（ValidItems）。
        /// 这样以后版本增删水果，这里自动跟随，不用改代码。
        /// </summary>
        private static int PickRandomFruit()
        {
            int[] pool = FallbackFruits;

            if (RecipeGroup.recipeGroups.TryGetValue(RecipeGroupID.Fruit, out RecipeGroup group) &&
                group.ValidItems.Count > 0)
            {
                pool = new int[group.ValidItems.Count];
                group.ValidItems.CopyTo(pool);
            }

            return pool.Length == 0 ? 0 : pool[Main.rand.Next(pool.Length)];
        }
    }
}