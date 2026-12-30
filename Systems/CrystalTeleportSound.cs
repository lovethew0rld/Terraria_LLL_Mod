using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;

namespace LLL.Systems
{
    /// <summary>
    /// 两件水晶共用的原版音效调用入口。
    /// 传送音在落地成功后手动播放；切换音同时处理快捷栏右键和背包内右键两条路径。
    /// </summary>
    public static class CrystalTeleportSound
    {
        private static readonly SoundStyle TeleportSound = SoundID.Item104 with
        {
            MaxInstances = 3
        };

        private static readonly SoundStyle SwitchSound = new SoundStyle("Terraria/Sounds/Item_195")
        {
            MaxInstances = 2
        };

        public static void PlayTeleport(Vector2 position)
        {
            if (!Main.dedServ)
                SoundEngine.PlaySound(TeleportSound, position);
        }

        public static void PlaySwitch(Vector2 position)
        {
            if (!Main.dedServ)
                SoundEngine.PlaySound(SwitchSound, position);
        }
    }
}
