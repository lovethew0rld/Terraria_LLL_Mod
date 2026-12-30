using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.DataStructures;
using Terraria.Graphics.Shaders;
using Terraria.ID;
using Terraria.ModLoader;

namespace LLL.Items
{
    /// <summary>
    /// 棱彩轮廓染料：装备被染色后只保留剪影外缘，并以光之女皇风格的粉彩霓虹
    /// 做全身连续的竖向渐变；其余部分透明，内部直接透出角色本体或背景。
    /// </summary>
    public class PrismaticOutlineDye : ModItem
    {
        private const int AnimationFrameCount = 60;
        private const int AnimationTicksPerFrame = 4;
        private const string ShaderPath = "Effects/PrismaticOutlineDye";
        private const string ShaderPassName = "PrismaticOutlineDyePass";

        public override void SetStaticDefaults()
        {
            // 专用服务器没有显卡，不能在服务端注册染料着色器。
            if (!Main.dedServ)
            {
                GameShaders.Armor.BindShader(
                    Item.type,
                    new PrismaticOutlineShaderData(Mod.Assets.Request<Effect>(ShaderPath), ShaderPassName));
            }

            Item.ResearchUnlockCount = 3;

            // 贴图为 60 帧竖排动画：每帧 40×40，每帧底部自带 2 像素动画间隔。
            Main.RegisterItemAnimation(Type, new DrawAnimationVertical(AnimationTicksPerFrame, AnimationFrameCount));
            ItemID.Sets.AnimatesAsSoul[Type] = true;
        }

        public override void SetDefaults()
        {
            // 沿用稀有染料的物品规格，不添加工具提示、配方或其它获取方式。
            Item.width = 20;
            Item.height = 20;
            Item.maxStack = Item.CommonMaxStack;
            Item.value = Item.sellPrice(gold: 1, silver: 50);
            Item.rare = ItemRarityID.Orange;
        }
    }
}
