using System.ComponentModel;
using Terraria.ModLoader.Config;

namespace LLL
{
    /// <summary>
    /// 服务器端配置文件，对应“游戏机制更改”界面，只能由服务器管理员在菜单中调整。
    /// 大部分选项带有 [ReloadRequired] 特性，修改后需要重载模组才能生效。
    /// </summary>
    public class LLLServerConfig : ModConfig
    {
        public override ConfigScope Mode => ConfigScope.ServerSide;

        // ==================== 合成系统设置 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.Crafting")]

        /// <summary>
        /// 是否启用全局合成材料调整功能。默认禁用。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(false)]
        public bool EnableCraftingCostTweak;

        /// <summary>
        /// 所有配方所需材料的百分比（100% 为原版消耗，1% 为最低消耗）。默认 100%。
        /// </summary>
        [ReloadRequired]
        [Range(1, 1000)]
        [DefaultValue(100)]
        public int CraftingCostMultiplier;

        // ==================== 战斗机制（斩杀） ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.Combat")]

        /// <summary>
        /// 是否对非 Boss 敌怪启用低血量斩杀。默认禁用。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(false)]
        public bool EnableExecute;

        /// <summary>
        /// 非 Boss 敌怪的斩杀线（生命值百分比），低于此值即被击杀。默认 20%。
        /// </summary>
        [ReloadRequired]
        [Range(1, 100)]
        [DefaultValue(20)]
        public int ExecutePercentage;

        /// <summary>
        /// 是否对 Boss 启用低血量斩杀（单独控制）。默认禁用。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(false)]
        public bool EnableBossExecute;

        /// <summary>
        /// Boss 的斩杀线（生命值百分比）。默认 5%。
        /// </summary>
        [ReloadRequired]
        [Range(1, 100)]
        [DefaultValue(5)]
        public int BossExecutePercentage;

        // ==================== 战利品相关 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.LootSettings")]

        /// <summary>
        /// NPC 战利品掉落倍率（整数倍），例如 2 表示掉落数量翻倍。默认 2 倍。
        /// </summary>
        [ReloadRequired]
        [Range(1, 100)]
        [DefaultValue(2)]
        public int LootMultiplier;

        // 说明：多倍掉落“额外生成的那几份”会自动附加随机修饰语（可能负面，25% 概率不带），
        // 原本掉落的那一份不受影响；只有能附魔的物品参与（武器、带伤害的镐/斧/锤、饰品）。
        // 不再提供开关与分类模式配置。

        // ─────────────────────────────────────────────────────────────
        // 战利品掉落概率倍率
        // 和上面的「倍数」是两套独立机制：倍数负责“多掉几份”，这里负责“每种掉落规则更容易掉”。
        // 两者可以同时调高，但会叠加（件数 × 概率倍率），所以界面上加了红色提醒。
        // ─────────────────────────────────────────────────────────────

        /// <summary>
        /// 敌怪掉落表里每条规则的概率倍率（整数倍）。
        /// 1 = 原版掉率；2 = 原本的 2 倍；10 = 原本的 10 倍。
        /// 概率封顶 100%，不影响数量区间、触发条件和物品类型。默认 1 倍。
        /// </summary>
        [ReloadRequired]
        [Range(1, 100)]
        [DefaultValue(1)]
        public int LootChanceMultiplier;

        /// <summary>
        /// 概率倍率是否也作用于 Boss。默认关闭，只影响普通敌怪。
        /// 关闭时，会同时作用于 Boss 的全局掉落规则（例如部分钥匙、魂）也保持原版。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(false)]
        public bool LootChanceIncludeBoss;

        // ==================== 无敌帧设置 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.ImmunityFrames")]

        /// <summary>
        /// 是否禁用玩家的受伤无敌帧（受伤后闪烁保护）。默认不禁用。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(false)]
        public bool DisablePlayerImmunity;

        /// <summary>
        /// 是否禁用 NPC / 怪物受击后的无敌帧（允许连续攻击）。默认不禁用。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(false)]
        public bool DisableNPCImmunity;

        // ==================== 容器装备生效（背包、银行等） ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.ContainerEquip")]

        /// <summary>
        /// 容器内饰品是否生效的总开关。开启后各子容器生效，关闭则全部失效。默认禁用（代码默认 false，但翻译提示默认开，以代码为准）。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(false)]
        public bool EnableContainerEquip;

        /// <summary>
        /// 主背包内的饰品是否视为已装备。默认禁用（以代码为准）。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(false)]
        public bool EnableInventoryEquip;

        /// <summary>
        /// 虚空保险库内的饰品是否视为已装备。默认禁用。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(false)]
        public bool EnableVoidVaultEquip;

        /// <summary>
        /// 猪猪存钱罐内的饰品是否视为已装备。默认禁用。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(false)]
        public bool EnablePiggyBankEquip;

        /// <summary>
        /// 保险箱内的饰品是否视为已装备。默认禁用。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(false)]
        public bool EnableSafeEquip;

        /// <summary>
        /// 护卫熔炉内的饰品是否视为已装备。默认禁用。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(false)]
        public bool EnableDefenderForgeEquip;

        // ==================== 信息配饰显示扩展 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.InfoDirection")]

        /// <summary>
        /// 是否在角色周围显示金属探测器的浮动方位指示器（目标名称 + 旋转的 ►）。
        /// 纯客户端显示，默认启用；不会改变原版信息栏或原版选择目标的逻辑。
        /// </summary>
        [DefaultValue(true)]
        public bool EnableMetalDetectorDirection;

        /// <summary>
        /// 是否在浮动指示器的名称后显示距离（格）。默认启用。
        /// </summary>
        [DefaultValue(true)]
        public bool ShowMetalDetectorDistance;

        /// <summary>
        /// 是否在角色周围显示生命体分析机的浮动方位指示器（目标名称 + 旋转的 ►）。
        /// 纯客户端显示，默认启用；目标沿用原版生命体分析机当前显示的 NPC。
        /// </summary>
        [DefaultValue(true)]
        public bool EnableLifeformAnalyzerDirection;

        /// <summary>
        /// 是否在生命体分析机浮动指示器的名称后显示距离（格）。默认启用。
        /// </summary>
        [DefaultValue(true)]
        public bool ShowLifeformAnalyzerDistance;

        /// <summary>
        /// 是否在怀表类信息配饰的时间后显示“第N天”。默认关闭。
        /// 天数始终随世界记录，关闭显示不会丢失进度。
        /// </summary>
        [DefaultValue(false)]
        public bool ShowWatchDay;

        /// <summary>
        /// 是否将怀表类信息配饰的时间显示切换为 24 小时制。默认关闭（保持原版 12 小时制）。
        /// </summary>
        [DefaultValue(false)]
        public bool Use24HourClock;

        // ==================== NPC 商店解锁条件调整 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.ShopUnlock")]

        /// <summary>
        /// 是否解锁 NPC 商店中所有有条件物品（如生物群系晶塔、丛林限定商品）的出售限制。默认禁用。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(false)]
        public bool EnableUnlockShopConditions;

        // ==================== 文本特效 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.VisualEffects")]

        /// <summary>
        /// 是否启用伤害类型的文字特效（如彩色伤害数字）。默认启用。
        /// </summary>
        [DefaultValue(true)]
        public bool EnableCoolDamageTooltip;

        /// <summary>
        /// 是否启用物品名字的稀有度特效。默认启用。
        /// </summary>
        [DefaultValue(true)]
        public bool EnableCoolItemName;

        /// <summary>
        /// 是否在召唤法杖的物品说明、以及召唤物 buff 的描述里，显示「当前数量 / 栏位上限」。
        /// 默认启用；关闭后这两个地方都不再显示这一行。
        /// </summary>
        [DefaultValue(true)]
        public bool ShowMinionCount;

        /// <summary>
        /// 是否给宇宙增幅 Buff 的名称和描述使用斜向彩虹渐变。默认启用。
        /// </summary>
        [DefaultValue(true)]
        public bool EnableRainbowBuffText;

        /// <summary>
        /// 是否给 LLL 的模组配置页里的普通文字使用流动的彩虹渐变。
        /// 红色“需要重载”等带语义颜色的警告、错误提示保持原色。默认启用。
        /// </summary>
        [DefaultValue(true)]
        public bool EnableRainbowConfigText;

        /// <summary>
        /// 是否在“额外最大生命值”加成启用、且已吃满 15 个生命水晶和 20 个生命果后，
        /// 让当前有生命填充的心形 / 血条显示彩虹炫光。默认启用。
        /// </summary>
        [DefaultValue(true)]
        public bool EnableRainbowLifeGlow;

        /// <summary>
        /// 是否在“额外最大魔力值”加成启用、且已吃满 9 个魔力水晶后，
        /// 让当前有魔力填充的星星 / 魔力条显示彩虹炫光。默认启用。
        /// </summary>
        [DefaultValue(true)]
        public bool EnableRainbowManaGlow;

        // ==================== 背包火力全开（万剑齐发） ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.InventoryFire")]

        /// <summary>
        /// 是否启用“发射背包其他武器的射弹”功能：使用非召唤杖武器时，同步发射背包内其他武器的射弹。默认禁用。
        /// </summary>
        [DefaultValue(false)]
        public bool EnableInventoryFire;

        /// <summary>
        /// 背包火力全开时，远程武器是否正常消耗弹药。默认启用（消耗弹药）。
        /// </summary>
        [DefaultValue(true)]
        public bool InventoryFireConsumeAmmo;

        // ==================== 世界生成与福利 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.WorldGen")]

        /// <summary>
        /// 是否在创建世界时于地牢入口生成一个“地牢礼物”上锁金箱，内含一些武器。默认禁用。
        /// </summary>
        [DefaultValue(false)]
        public bool EnableDungeonGift;

        /// <summary>
        /// 是否在新世界生成时把“独立埋藏宝箱”（CaveChestCount）和“地狱宝箱”（UnderworldChestCount）的数量翻倍。
        /// 只加宝箱，不改地下小屋/沙漠额外小屋数量；只影响新建世界。默认启用。
        /// 在世界生成时读取，改动后无需重载模组即可在下一个新世界生效。
        /// </summary>
        [DefaultValue(true)]
        public bool EnableBuriedChestBoost;

        /// <summary>
        /// 是否启用“破裂地牢砖 100% 连锁破坏”：破坏任意一块破裂砖会自动破坏相连的所有破裂砖。默认启用。
        /// </summary>
        [DefaultValue(true)]
        public bool EnableCrackedBrickChain;

        // ==================== 节日 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.Holiday")]

        /// <summary>
        /// 是否强制开启圣诞节（敌人掉礼物、圣诞老人、圣诞主题外观与音乐）。
        /// 改动即时生效，无需重载模组。
        /// </summary>
        [DefaultValue(false)]
        public bool ForceChristmas;

        /// <summary>
        /// 是否强制开启万圣节（敌人掉福袋、南瓜与幽灵主题内容、NPC 变装）。
        /// 可以和圣诞节同时开启；改动即时生效，无需重载模组。
        /// </summary>
        [DefaultValue(false)]
        public bool ForceHalloween;

        // ==================== 监狱建造器设置 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.PrisonBuilder")]

        /// <summary>
        /// 是否让 NPC 监狱建造器使用随机材料（花里胡哨）。默认禁用。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(false)]
        public bool RandomizePrisonMaterials;

        /// <summary>
        /// 是否限制监狱建造器只使用肉前材料（防止微光等后期材料提前出现）。默认启用。
        /// </summary>
        [ReloadRequired]
        [DefaultValue(true)]
        public bool RestrictMaterialsToPreHardmode;

        // ==================== 钓鱼系统 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.Fishing")]

        /// <summary>
        /// 每次挥动鱼竿时额外抛出的鱼漂数量（0 为原版单线）。最多额外 50 条。默认额外 1 条（共 2 条）。
        /// </summary>
        [Range(0, 50)]
        [DefaultValue(1)]
        public int ExtraFishingLines;

        // ==================== 任务鱼调整 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.QuestFish")]

        /// <summary>
        /// 任务鱼调整总开关。默认禁用。
        /// 开启后可以无视生物群系/日期去钓任务鱼，具体规则见下面两项。
        /// </summary>
        [DefaultValue(false)]
        public bool EnableFishingQuestTweak;

        /// <summary>
        /// 任意水域都能钓到「今天的任务鱼」（不再要求待在对应生物群系/深度）。默认启用。
        /// </summary>
        [DefaultValue(true)]
        public bool QuestFishAnyWater;

        /// <summary>
        /// 任意时间都能钓到「当前环境对应的任务鱼」（不再要求今天是这条鱼）。默认启用。
        /// </summary>
        [DefaultValue(true)]
        public bool QuestFishAnyDay;

        /// <summary>
        /// 是否无视困难模式限定（开启后，肉前也能钓到鱼龙、独角兽鱼等肉后专属任务鱼）。默认禁用。
        /// </summary>
        [DefaultValue(false)]
        public bool QuestFishIgnoreHardmode;

        // ==================== 大量获得物品快捷键 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.QuickItemGrab")]

        /// <summary>
        /// 是否启用快捷键获取鼠标悬停物品的最大堆叠数量。默认禁用。
        /// </summary>
        [DefaultValue(false)]
        public bool EnableQuickItemGrab;

        // ==================== 彩蛋设置 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.EasterEggs")]

        /// <summary>
        /// 是否启用彩蛋效果：发散 1~2 伤害的彩虹粒子攻击敌人，且被攻击的非 Boss 敌人最大生命值减半。默认禁用。
        /// </summary>
        [DefaultValue(false)]
        public bool ShowHaloVisual;

        // ==================== 饰品词条同步 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.AutoReforge")]

        /// <summary>
        /// 饰品词条同步总开关。默认禁用。
        /// 开启后，把任意功能饰品栏（原版 armor[3..9] 或模组额外栏）右上角的小眼睛
        /// 从关闭切换为开启（隐藏 → 显示）时，就把该格饰品的词条覆盖到其余所有饰品栏与装饰栏。
        /// 关闭小眼睛不会触发。完全手动：每 10 帧对比一次可见性快照；一次多格变化、来源为空或素饰品时跳过。
        /// </summary>
        [DefaultValue(false)]
        public bool EnableAutoReforge;

        /// <summary>
        /// 同步范围是否包含所有饰品栏：原版 7 格 + 其它模组添加的额外饰品栏。默认启用。
        /// </summary>
        [DefaultValue(true)]
        public bool AutoReforgeIncludeAccessories;

        /// <summary>
        /// 同步范围是否包含所有装饰（社交）栏：原版 7 格 + 其它模组添加的额外装饰栏。默认启用。
        /// </summary>
        [DefaultValue(true)]
        public bool AutoReforgeIncludeVanity;

        // ==================== 开发者测试功能 ====================
        [Header("$Mods.LLL.Configs.LLLServerConfig.Headers.DeveloperTesting")]

        /// <summary>
        /// 是否在所有敌怪头顶显示实时生命值（当前/最大），方便测试生命值减半等机制。默认禁用。
        /// </summary>
        [DefaultValue(false)]
        public bool ShowEnemyHealth;
    }
}
