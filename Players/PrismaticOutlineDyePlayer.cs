using LLL.Items;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace LLL.Players
{
    /// <summary>
    /// 棱彩轮廓染料会把盔甲内部镂空，但原版仍会继续绘制盔甲下方的身体皮肤、脸和头发。
    /// 这里只在该槽位确实穿戴着轮廓染料时隐藏对应的底层角色部件，避免镂空后露出裸体底模；
    /// 未染色的部位和配饰保持原样。
    /// </summary>
    public class PrismaticOutlineDyePlayer : ModPlayer
    {
        private static bool IsOutlineDye(Item dye)
        {
            return dye != null && !dye.IsAir && dye.type == ModContent.ItemType<PrismaticOutlineDye>();
        }

        private static bool HasOutlineHead(Player player)
        {
            return player.head > 0 && IsOutlineDye(player.dye[0]);
        }

        private static bool HasOutlineBody(Player player)
        {
            return player.body > 0 && IsOutlineDye(player.dye[1]);
        }

        private static bool HasOutlineLegs(Player player)
        {
            // 长袍会把腿部绘制合并到身体槽，并由 cLegs 继承身体的染料。
            bool legsDyed = IsOutlineDye(player.dye[2]) || (player.wearsRobe && IsOutlineDye(player.dye[1]));
            return legsDyed && (player.legs > 0 || player.wearsRobe);
        }

        private static Texture2D LoadedTexture(Asset<Texture2D> asset)
        {
            return asset != null && asset.IsLoaded ? asset.Value : null;
        }

        private static bool IsTexture(Texture2D texture, Texture2D target)
        {
            return target != null && texture == target;
        }

        public override void ModifyDrawInfo(ref PlayerDrawSet drawInfo)
        {
            Player player = drawInfo.drawPlayer;

            // 分别隐藏对应部位的基础皮肤，而不是整层隐藏：
            // 只染胸甲时保留未染色腿部的正常外观，只染腿甲时也不会影响上身。
            if (HasOutlineBody(player))
                drawInfo.hidesTopSkin = true;

            if (HasOutlineLegs(player))
                drawInfo.hidesBottomSkin = true;

            if (HasOutlineHead(player))
                drawInfo.hideHair = true;
        }

        public override void TransformDrawData(ref PlayerDrawSet drawInfo)
        {
            Player player = drawInfo.drawPlayer;

            if (!HasOutlineHead(player))
                return;

            // 原版的头部层把底模脸、眼睛、头发和头盔放在同一个 PlayerDrawLayer 中，
            // 无法整层隐藏（否则彩虹头盔轮廓也会消失）。这里在最终绘制前只剔除
            // 属于基础头部的贴图条目，保留头盔轮廓以及独立的 FaceAcc 配饰。
            Texture2D headSkin = LoadedTexture(TextureAssets.Players[drawInfo.skinVar, 0]);
            Texture2D eyeWhites = LoadedTexture(TextureAssets.Players[drawInfo.skinVar, 1]);
            Texture2D eyeIrises = LoadedTexture(TextureAssets.Players[drawInfo.skinVar, 2]);
            Texture2D eyelid = LoadedTexture(TextureAssets.Players[drawInfo.skinVar, 15]);
            Texture2D hair = null;
            Texture2D hairAlt = null;

            if (player.hair >= 0 && player.hair < TextureAssets.PlayerHair.Length)
                hair = LoadedTexture(TextureAssets.PlayerHair[player.hair]);

            if (player.hair >= 0 && player.hair < TextureAssets.PlayerHairAlt.Length)
                hairAlt = LoadedTexture(TextureAssets.PlayerHairAlt[player.hair]);

            drawInfo.DrawDataCache.RemoveAll(drawData =>
                IsTexture(drawData.texture, headSkin) ||
                IsTexture(drawData.texture, eyeWhites) ||
                IsTexture(drawData.texture, eyeIrises) ||
                IsTexture(drawData.texture, eyelid) ||
                IsTexture(drawData.texture, hair) ||
                IsTexture(drawData.texture, hairAlt));
        }
    }
}
