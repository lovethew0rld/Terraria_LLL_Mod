using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Graphics.Effects;
using Terraria.Graphics.Shaders;
using Terraria.ModLoader;

namespace LLL.Systems
{
    public enum TeleportHazeStyle
    {
        HeatShimmer,
        Vortex
    }

    /// <summary>
    /// 传送落地后的局部空气扭曲：宝物水晶使用热浪，花之水晶使用旋转卷吸。
    /// 只注册客户端屏幕滤镜；画面捕获、合成和 HUD 隔离都交给原版滤镜管线。
    /// </summary>
    public sealed class TeleportHeatHazeSystem : ModSystem
    {
        private readonly struct HazeSettings
        {
            public readonly int DurationTicks;
            public readonly float RadiusPixels;
            public readonly float PeakDisplacementPixels;
            public readonly float ShaderMode;

            public HazeSettings(int durationTicks, float radiusPixels, float peakDisplacementPixels, float shaderMode)
            {
                DurationTicks = durationTicks;
                RadiusPixels = radiusPixels;
                PeakDisplacementPixels = peakDisplacementPixels;
                ShaderMode = shaderMode;
            }
        }

        private const string FilterKey = "LLL:TeleportHaze";

        // 半径与最大采样偏移均以游戏视野像素计，会随镜头缩放一起变化。
        private static readonly HazeSettings HeatSettings = new HazeSettings(45, 72f, 5.5f, 0f);
        private static readonly HazeSettings VortexSettings = new HazeSettings(54, 90f, 12f, 1f);

        private static Asset<Effect> _shaderAsset;
        private static bool _registered;
        private static int _activePlayerIndex = -1;
        private static int _ageTicks;
        private static TeleportHazeStyle _activeStyle = TeleportHazeStyle.HeatShimmer;

        private static bool IsClient => !Main.dedServ;
        private static HazeSettings ActiveSettings => _activeStyle == TeleportHazeStyle.Vortex ? VortexSettings : HeatSettings;

        public override void Load()
        {
            if (!IsClient)
                return;

            // 登记着色器资源；真正触发前会检查 IsLoaded，未就绪时跳过本次视觉特效。
            _shaderAsset = Mod.Assets.Request<Effect>("Effects/HeatHaze");
            Filters.Scene[FilterKey] = new InstantFilter(
                new ScreenShaderData(_shaderAsset, "HeatHazePass"),
                EffectPriority.High);
            Filters.Scene[FilterKey].Load();
            _registered = true;
        }

        public override void Unload()
        {
            Reset();

            if (_registered && IsClient && Filters.Scene != null)
            {
                try
                {
                    Filter existing = Filters.Scene[FilterKey];
                    if (existing != null && existing.IsActive())
                        Filters.Scene.Deactivate(FilterKey);

                    // EffectManager<T>.Bind 会在 _isLoaded 时调用 value.Load()，
                    // 所以 Filters.Scene[key] = null 会触发空引用；这里直接移除字典项。
                    FieldInfo effectsField = typeof(FilterManager).BaseType?.GetField(
                        "_effects",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    if (effectsField?.GetValue(Filters.Scene) is IDictionary<string, Filter> effects)
                        effects.Remove(FilterKey);
                }
                catch
                {
                    // 卸载阶段必须保持防御性：清理失败也不能中断整个模组的卸载流程。
                }
            }

            _registered = false;
            _shaderAsset = null;
        }

        public override void ClearWorld()
        {
            Reset();
        }

        public override void PostUpdateEverything()
        {
            if (!IsClient || _activePlayerIndex < 0)
                return;

            if (Main.gameMenu || _activePlayerIndex >= Main.maxPlayers)
            {
                Reset();
                return;
            }

            Player player = Main.player[_activePlayerIndex];
            if (!player.active)
            {
                Reset();
                return;
            }

            _ageTicks++;
            HazeSettings settings = ActiveSettings;
            if (_ageTicks >= settings.DurationTicks)
            {
                Finish();
                return;
            }

            Filter filter = Filters.Scene?[FilterKey];
            if (filter == null || !filter.IsActive())
            {
                _activePlayerIndex = -1;
                _ageTicks = 0;
                return;
            }

            float progress = _ageTicks / (float)settings.DurationTicks;
            ApplyShaderSettings(filter.GetShader(), player.Center, progress, settings);
        }

        /// <summary>
        /// 由水晶在 player.Teleport 之后调用。特效会跟随该玩家，并在各自时长结束后淡出。
        /// </summary>
        public static void Begin(Player player, TeleportHazeStyle style)
        {
            if (!IsClient || Main.gameMenu || player.whoAmI != Main.myPlayer)
                return;

            if (Filters.Scene == null)
                return;

            Filter filter = Filters.Scene[FilterKey];
            if (filter == null || _shaderAsset == null || !_shaderAsset.IsLoaded)
                return;

            _activePlayerIndex = player.whoAmI;
            _ageTicks = 0;
            _activeStyle = style;

            HazeSettings settings = ActiveSettings;
            ScreenShaderData shader = Filters.Scene.Activate(FilterKey, player.Center).GetShader();
            ApplyShaderSettings(shader, player.Center, 0f, settings);
        }

        private static void ApplyShaderSettings(ScreenShaderData shader, Vector2 center, float progress, HazeSettings settings)
        {
            shader.UseTargetPosition(center)
                .UseColor(settings.RadiusPixels, settings.PeakDisplacementPixels, settings.ShaderMode)
                .UseProgress(progress)
                .UseIntensity(1f);
        }

        private static void Finish()
        {
            _activePlayerIndex = -1;
            _ageTicks = 0;
            _activeStyle = TeleportHazeStyle.HeatShimmer;

            if (IsClient && Filters.Scene != null && Filters.Scene[FilterKey]?.IsActive() == true)
                Filters.Scene.Deactivate(FilterKey);
        }

        private static void Reset()
        {
            Finish();
        }

        /// <summary>
        /// 原版 FilterManager 会让滤镜每秒渐入渐出；这里改为立即启用/停用，
        /// 振荡的淡入淡出完全由着色器里的 uProgress 曲线控制。
        /// </summary>
        private sealed class InstantFilter : Filter
        {
            public InstantFilter(ScreenShaderData shader, EffectPriority priority) : base(shader, priority)
            {
            }

            public override void Activate(Vector2 position, params object[] args)
            {
                Opacity = 1f;
                base.Activate(position, args);
            }

            public override void Deactivate(params object[] args)
            {
                Opacity = 0f;
                base.Deactivate(args);
            }
        }
    }
}
