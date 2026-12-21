using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.UI.ResourceSets;
using Terraria.ModLoader;

namespace LLL.Systems
{
    /// <summary>
    /// 生命 / 魔力 HUD 的彩虹炫光叠加层（纯图标表面效果，不画外圈光晕）。
    ///
    /// 两个效果彼此独立：
    ///   · 生命：启用了“额外最大生命值”加成，且已使用 15 个生命水晶 + 20 个生命果；
    ///   · 魔力：启用了“额外最大魔力值”加成，且已使用 9 个魔力水晶。
    /// 同时还要在游戏机制更改的“文本特效”里打开对应的“彩虹炫光”开关（默认开启）。
    ///
    /// 实现方式：
    ///   1. 从原版正在绘制的心 / 星 / 条填充贴图自动生成一张“灰度形状蒙版”
    ///      （只取轮廓透明度和明暗，不带原颜色），按源纹理缓存；
    ///   2. 用这张蒙版把已填充的部分整体重染成随时间流动的彩虹渐变；
    ///   3. 再在图标表面叠一条柔和的白色高光带，让它从左到右周期性扫过。
    /// 支持原版的 Classic、Fancy（含 NewWithText）和横向条状 Bars 三种资源显示样式，
    /// 只给当前有填充的心 / 星 / 条上色，空槽位保持原样。
    /// </summary>
    public class RainbowResourceOverlay : ModResourceOverlay
    {
        // ─── 触发条件 ───────────────────────────────────────────────
        private const int RequiredLifeCrystals = 15;
        private const int RequiredLifeFruit = 20;
        private const int RequiredManaCrystals = 9;

        // ─── 视觉参数（想调整颜色、流速、高光强弱可改这里）──────────
        private const float HueFlowSpeed = 0.14f;        // 彩虹整体随时间流动的速度（每秒循环比例）
        private const float IconHueSpread = 0.26f;       // 单个心 / 星从上到下的色相跨度
        private const float RecolorOpacity = 0.97f;      // 彩虹着色覆盖原图标的程度
        private const int GradientBandCount = 12;        // 图标纵向渐变分段数（越多越平滑）
        private const int HighlightBandCount = 12;       // 图标横向高光分段数（越多越平滑）
        private const float HighlightSpeed = 0.30f;      // 高光带每秒从左扫到右的次数
        private const float HighlightWidth = 0.17f;      // 高光带宽度（占图标宽度的比例，越大越宽）
        private const float HighlightOpacity = 0.82f;    // 高光带最亮处的强度
        private const float BarHighlightOpacity = 0.78f; // 条状样式的流光强度
        private const float BarHighlightFrequency = 0.06f; // 条状流光沿横向的疏密
        private const float BarHighlightSpeed = 3.2f;    // 条状流光移动速度
        private const int EmptyClassicManaBrightness = 32; // 原版经典样式空魔力星的颜色亮度约为 30

        private enum GlowKind
        {
            None,
            Life,
            Mana
        }

        private enum GlowStyle
        {
            None,
            Classic,
            Fancy,
            Bars
        }

        // 原版资源贴图 -> 运行时生成的灰度形状蒙版。
        private readonly Dictionary<Texture2D, Texture2D> _masks = new Dictionary<Texture2D, Texture2D>();
        private bool _drawingLife;
        private bool _glowActive;

        public override void Unload()
        {
            if (_masks.Count == 0)
                return;

            // tModLoader 的 Unload() 运行在后台线程，而 FNA3D 的 Texture2D.Dispose()
            // 必须在主线程调用，否则会抛出 ThreadStateException 并导致卸载失败。
            // 先把字典清空、取出待释放的纹理，再把真正的 Dispose 排进主线程队列；
            // 这里不能等待任务完成，避免和正在等待卸载结束的主线程互相死锁。
            List<Texture2D> masksToDispose = new List<Texture2D>(_masks.Values);
            _masks.Clear();

            Main.QueueMainThreadAction(() =>
            {
                foreach (Texture2D mask in masksToDispose)
                {
                    if (mask != null && !mask.IsDisposed)
                        mask.Dispose();
                }
            });
        }

        // ═══════════════════════════════════════════════════════════════
        // 🎯 每次绘制整组生命 / 魔力资源前，判定这次要不要发光
        // ═══════════════════════════════════════════════════════════════
        public override bool PreDrawResourceDisplay(PlayerStatsSnapshot snapshot, IPlayerResourcesDisplaySet displaySet, bool drawingLife, ref Color textColor, out bool drawText)
        {
            _drawingLife = drawingLife;
            _glowActive = drawingLife ? IsLifeGlowActive() : IsManaGlowActive();
            drawText = true; // 不隐藏 Classic 样式资源上方的数字
            return true; // 永远让原版继续绘制，我们只在图标画完后叠加表面效果
        }

        public override void PostDrawResourceDisplay(PlayerStatsSnapshot snapshot, IPlayerResourcesDisplaySet displaySet, bool drawingLife, Color textColor, bool drawText)
        {
            _glowActive = false;
        }

        private static bool IsLifeGlowActive()
        {
            LLLConfig config = ModContent.GetInstance<LLLConfig>();
            LLLServerConfig serverConfig = ModContent.GetInstance<LLLServerConfig>();
            if (!serverConfig.EnableRainbowLifeGlow || config.BonusMaxLife <= 0)
                return false;

            Player player = Main.LocalPlayer;
            return player != null
                && player.ConsumedLifeCrystals >= RequiredLifeCrystals
                && player.ConsumedLifeFruit >= RequiredLifeFruit;
        }

        private static bool IsManaGlowActive()
        {
            LLLConfig config = ModContent.GetInstance<LLLConfig>();
            LLLServerConfig serverConfig = ModContent.GetInstance<LLLServerConfig>();
            if (!serverConfig.EnableRainbowManaGlow || config.BonusMaxMana <= 0)
                return false;

            Player player = Main.LocalPlayer;
            return player != null && player.ConsumedManaCrystals >= RequiredManaCrystals;
        }

        // ═══════════════════════════════════════════════════════════════
        // 🌈 原版图标画完后，用灰度蒙版在它表面重染彩虹并叠加扫光
        // ═══════════════════════════════════════════════════════════════
        public override void PostDrawResource(ResourceOverlayDrawContext context)
        {
            if (!TryGetActiveStyle(context, out GlowStyle style, out GlowKind kind))
                return;

            Texture2D mask = GetOrCreateMask(context.texture.Value);
            if (mask == null)
                return;

            if (style == GlowStyle.Bars)
                DrawBarSurface(context, mask, kind);
            else
                DrawIconSurface(context, mask, kind);
        }

        /// <summary>
        /// 判断当前图元是不是“正在发光的那组资源里、有填充的那一部分”。
        /// 原版三种 HUD 样式的心 / 星 / 条都通过各自的贴图名称或纹理对象识别。
        /// </summary>
        private bool TryGetActiveStyle(ResourceOverlayDrawContext context, out GlowStyle style, out GlowKind kind)
        {
            style = GlowStyle.None;
            kind = GlowKind.None;

            if (!_glowActive || context.texture == null)
                return false;

            if (!TryClassify(context, out style, out kind))
                return false;

            if ((kind == GlowKind.Life) != _drawingLife)
                return false;

            // 完全透明或缩放为 0 的槽位不画光效。
            if (context.color.A == 0 || context.scale.X <= 0.001f || context.scale.Y <= 0.001f)
                return false;

            if (style == GlowStyle.Classic && kind == GlowKind.Mana)
            {
                // Classic 的魔力星只有一张贴图：已填充是亮蓝色，空槽位是暗色（亮度约 30）。
                int brightness = Math.Max(context.color.R, Math.Max(context.color.G, context.color.B));
                if (brightness <= EmptyClassicManaBrightness)
                    return false;
            }

            if (style == GlowStyle.Bars)
            {
                // 条状样式的空分段 source 宽度为 0，只给实际填充出来的部分上色。
                Rectangle source = GetSourceRect(context);
                if (source.Width <= 0 || source.Height <= 0)
                    return false;
            }

            return true;
        }

        private static bool TryClassify(ResourceOverlayDrawContext context, out GlowStyle style, out GlowKind kind)
        {
            style = GlowStyle.None;
            kind = GlowKind.None;

            // Classic：整颗红心 / 整颗魔力星。空的红心用 Heart，上色的只认已填充的 Heart2。
            if (ReferenceEquals(context.texture, TextureAssets.Heart2))
            {
                style = GlowStyle.Classic;
                kind = GlowKind.Life;
                return true;
            }

            if (ReferenceEquals(context.texture, TextureAssets.Mana))
            {
                style = GlowStyle.Classic;
                kind = GlowKind.Mana;
                return true;
            }

            // Fancy / FancyClassic（NewWithText）：识别心 / 星的填充层，忽略外框底板。
            string name = context.texture.Name ?? string.Empty;
            if (name.IndexOf("Heart_Fill", StringComparison.Ordinal) >= 0)
            {
                style = GlowStyle.Fancy;
                kind = GlowKind.Life;
                return true;
            }

            if (name.IndexOf("Star_Fill", StringComparison.Ordinal) >= 0)
            {
                style = GlowStyle.Fancy;
                kind = GlowKind.Mana;
                return true;
            }

            // Horizontal Bars：识别血条 / 魔力条的填充层，忽略面板与边框。
            if (name.IndexOf("HP_Fill", StringComparison.Ordinal) >= 0)
            {
                style = GlowStyle.Bars;
                kind = GlowKind.Life;
                return true;
            }

            if (name.IndexOf("MP_Fill", StringComparison.Ordinal) >= 0)
            {
                style = GlowStyle.Bars;
                kind = GlowKind.Mana;
                return true;
            }

            return false;
        }

        // ═══════════════════════════════════════════════════════════════
        // ✨ 心 / 星图标：整体彩虹渐变 + 表面上扫过的高光带
        // ═══════════════════════════════════════════════════════════════
        private void DrawIconSurface(ResourceOverlayDrawContext context, Texture2D mask, GlowKind kind)
        {
            Rectangle source = GetSourceRect(context);
            if (source.Width <= 0 || source.Height <= 0)
                return;

            float time = Main.GlobalTimeWrappedHourly;
            float baseHue = GetHue(context, time);
            float visibility = GetVisibility(context, kind);

            // ① 用灰度蒙版把整颗已填充的心 / 星重染成纵向流动的彩虹渐变。
            //    纵向切成若干细带分别着色，细带足够密时看起来就是连续渐变。
            int gradientBands = Math.Min(GradientBandCount, source.Height);
            for (int i = 0; i < gradientBands; i++)
            {
                int y0 = source.Top + i * source.Height / gradientBands;
                int y1 = source.Top + (i + 1) * source.Height / gradientBands;
                if (y1 <= y0)
                    continue;

                float t = (i + 0.5f) / gradientBands; // 0 = 顶部，1 = 底部
                float bandHue = baseHue + (t - 0.5f) * IconHueSpread;
                Color tint = Rainbow(bandHue, 0.80f, 0.63f) * (RecolorOpacity * visibility);
                DrawMaskBand(context, mask, new Rectangle(source.Left, y0, source.Width, y1 - y0), tint);
            }

            // ② 温柔的白色高光带：从左到右周期性扫过图标，形成玻璃般的光泽。
            float phase = time * HighlightSpeed
                + context.position.X * 0.006f
                + context.position.Y * 0.004f;
            phase -= (float)Math.Floor(phase);
            float bandCenter = -0.25f + phase * 1.5f; // 从图标左侧外扫到右侧外，循环无跳变

            int highlightBands = Math.Min(HighlightBandCount, source.Width);
            for (int i = 0; i < highlightBands; i++)
            {
                int x0 = source.Left + i * source.Width / highlightBands;
                int x1 = source.Left + (i + 1) * source.Width / highlightBands;
                if (x1 <= x0)
                    continue;

                float u = (i + 0.5f) / highlightBands;
                float d = (u - bandCenter) / HighlightWidth;
                float intensity = (float)Math.Exp(-0.5f * d * d);
                float alpha = HighlightOpacity * intensity * visibility;
                if (alpha < 0.01f)
                    continue;

                DrawMaskBand(context, mask, new Rectangle(x0, source.Top, x1 - x0, source.Height), Color.White * alpha);
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // 📊 条状 Bars：只给当前填充出来的血条 / 魔力条整体染彩虹 + 流光
        // ═══════════════════════════════════════════════════════════════
        private void DrawBarSurface(ResourceOverlayDrawContext context, Texture2D mask, GlowKind kind)
        {
            Rectangle source = GetSourceRect(context);
            if (source.Width <= 0 || source.Height <= 0)
                return;

            float time = Main.GlobalTimeWrappedHourly;
            float visibility = GetVisibility(context, kind);

            // ① 每一小段按所在位置取色：相邻分段的色相自然错开，整条形成流动彩虹。
            Color tint = Rainbow(GetHue(context, time), 0.80f, 0.63f) * (RecolorOpacity * visibility);
            DrawMaskBand(context, mask, source, tint);

            // ② 一条沿横向移动的柔和高光，让整个填充条有流动的光泽。
            float wave = 0.5f + 0.5f * (float)Math.Sin(context.position.X * BarHighlightFrequency - time * BarHighlightSpeed + context.position.Y * 0.01f);
            wave *= wave;
            float alpha = BarHighlightOpacity * wave * visibility;
            if (alpha >= 0.01f)
                DrawMaskBand(context, mask, source, Color.White * alpha);
        }

        // ═══════════════════════════════════════════════════════════════
        // 🎨 蒙版生成与绘制辅助
        // ═══════════════════════════════════════════════════════════════

        /// <summary>
        /// 把一张原版资源贴图转成灰度形状蒙版：保留轮廓透明度和内部明暗，
        /// 但去掉原有色相，之后就可以用任意彩虹色给它重新上色。
        /// 结果按源纹理缓存，只在第一次用到时生成。
        /// </summary>
        private Texture2D GetOrCreateMask(Texture2D source)
        {
            if (source == null || source.IsDisposed)
                return null;

            if (_masks.TryGetValue(source, out Texture2D existing) && existing != null && !existing.IsDisposed)
                return existing;

            int width = source.Width;
            int height = source.Height;
            Color[] pixels = new Color[width * height];
            source.GetData(pixels);

            for (int i = 0; i < pixels.Length; i++)
            {
                Color p = pixels[i];
                if (p.A == 0)
                {
                    pixels[i] = default;
                    continue;
                }

                // 若纹理是预乘 alpha 的，先还原成直通色再取最大通道作为明暗；
                // 非预乘纹理在低 alpha 边缘会夹到 1，同样能得到干净的抗锯齿轮廓。
                float a = p.A / 255f;
                float r = MathHelper.Clamp(p.R / 255f / a, 0f, 1f);
                float g = MathHelper.Clamp(p.G / 255f / a, 0f, 1f);
                float b = MathHelper.Clamp(p.B / 255f / a, 0f, 1f);
                float shade = Math.Max(r, Math.Max(g, b));
                shade = (float)Math.Pow(shade, 0.82f); // 稍微提亮中间调，让重染后的色彩更通透

                // 生成的纹理直接按 SpriteBatch 需要的预乘 alpha 写入。
                byte v = (byte)Math.Round(255f * shade * a);
                pixels[i] = new Color(v, v, v, p.A);
            }

            Texture2D mask = new Texture2D(source.GraphicsDevice, width, height);
            mask.SetData(pixels);
            _masks[source] = mask;
            return mask;
        }

        /// <summary>
        /// 把蒙版的一部分（源贴图坐标 band）按原图元的位置、原点、缩放、朝向画出来。
        /// 由整块切成细带后仍能精确拼回原位置。
        /// </summary>
        private static void DrawMaskBand(ResourceOverlayDrawContext context, Texture2D mask, Rectangle band, Color tint)
        {
            Rectangle fullSource = GetSourceRect(context);
            band = Rectangle.Intersect(band, fullSource);
            if (band.Width <= 0 || band.Height <= 0)
                return;

            Vector2 origin = context.origin - new Vector2(band.X - fullSource.X, band.Y - fullSource.Y);
            context.SpriteBatch.Draw(
                mask,
                context.position,
                band,
                tint,
                context.rotation,
                origin,
                context.scale,
                context.effects,
                0f);
        }

        private static Rectangle GetSourceRect(ResourceOverlayDrawContext context)
        {
            if (context.source.HasValue)
                return context.source.Value;

            Texture2D texture = context.texture.Value;
            return new Rectangle(0, 0, texture.Width, texture.Height);
        }

        /// <summary>随时间流动的彩虹色。相邻心 / 星的屏幕坐标不同，因此色相会沿着整排图标自然错开。</summary>
        private static float GetHue(ResourceOverlayDrawContext context, float time)
        {
            return time * HueFlowSpeed
                + context.position.X * 0.0032f
                + context.position.Y * 0.0024f;
        }

        /// <summary>让光效跟随原图标本身的透明度与明暗：半满的魔力星不会像满格一样亮。</summary>
        private static float GetVisibility(ResourceOverlayDrawContext context, GlowKind kind)
        {
            float alpha = context.color.A / 255f;
            if (kind == GlowKind.Mana)
            {
                float brightness = Math.Max(context.color.R, Math.Max(context.color.G, context.color.B)) / 255f;
                return alpha * (0.45f + 0.55f * MathHelper.Clamp(brightness, 0f, 1f));
            }

            return alpha;
        }

        private static Color Rainbow(float hue, float saturation, float lightness)
        {
            hue -= (float)Math.Floor(hue);
            return Main.hslToRgb(hue, saturation, lightness);
        }
    }
}
