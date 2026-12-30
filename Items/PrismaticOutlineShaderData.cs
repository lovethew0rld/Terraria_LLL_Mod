using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.DataStructures;
using Terraria.Graphics.Shaders;

namespace LLL.Items
{
    /// <summary>
    /// 棱彩轮廓染料的数据类。着色器负责判定轮廓、镂空和调色；
    /// 这里只计算当前绘制帧顶部相对于角色视觉顶部的渐变相位，
    /// 让头、身体、腿和所有配饰共用同一条全身连续的竖向色带。
    /// </summary>
    public sealed class PrismaticOutlineShaderData : ArmorShaderData
    {
        private const float VerticalCyclePixels = 64f;
        private const float PlayerVisualTopOffset = 8f;

        public PrismaticOutlineShaderData(Asset<Effect> shader, string passName)
            : base(shader, passName)
        {
        }

        public override void Apply(Entity entity, DrawData? drawData = null)
        {
            float gradientBase = 0f;

            if (drawData.HasValue)
            {
                // DrawData.position 是屏幕坐标，先还原当前帧顶部所在的世界 Y。
                float frameTopWorldY = Main.screenPosition.Y + drawData.Value.position.Y;
                float anchorWorldY = frameTopWorldY;

                if (entity is Player player)
                {
                    // 角色贴图顶部通常比 42 像素高的碰撞箱再高出约 8 像素。
                    // 以它为锚点，头顶开始出现彩虹起始色，向下连续过渡到脚部。
                    anchorWorldY = player.position.Y - PlayerVisualTopOffset;
                }
                else if (entity != null)
                {
                    // 宠物、坐骑等非玩家实体（若未经过玩家层）各自从碰撞箱顶部起算。
                    anchorWorldY = entity.position.Y;
                }

                gradientBase = (frameTopWorldY - anchorWorldY) / VerticalCyclePixels;
            }

            // 必须先写入自定义 uniform，再调用基类 Apply()：基类末尾会正式应用 pass。
            if (Shader != null)
            {
                Shader.Parameters["uGradientBase"]?.SetValue(gradientBase);
                Shader.Parameters["uGradientSpan"]?.SetValue(VerticalCyclePixels);
                Shader.Parameters["uFlowTime"]?.SetValue(Main.GlobalTimeWrappedHourly);
            }

            base.Apply(entity, drawData);
        }
    }
}
