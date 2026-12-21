using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using Terraria.UI;
using Terraria.UI.Chat;

namespace LLL.Systems
{
    /// <summary>
    /// 给 LLL 的模组配置页加流动的彩虹文字。
    ///
    /// tModLoader 的配置界面（UIModConfig）是内部 UI，没有公开的换肤入口；
    /// 但页面里的标题、标签、按钮、数值、搜索框、悬浮提示最终都会经过
    /// ChatManager.ParseMessage 解析成 TextSnippet 再绘制。
    /// 因此只 hook 这一个入口：当前界面正好是 LLL 的配置页、且 LLL 的开关
    /// 打开时，把普通文本拆成单字并铺上按字符位置 + 时间变化的彩虹色。
    /// 红色“需要重载”、红色/绿色的保存结果等带语义颜色的文字保留原色。
    /// </summary>
    public class RainbowConfigTextSystem : ModSystem
    {
        private const string ModConfigUiTypeName = "Terraria.ModLoader.Config.UI.UIModConfig";

        // 和现有的 Buff 彩虹文本保持一致的观感：亮度足够，颜色不刺眼。
        private const float HueFlowSpeed = 0.08f;   // 色相每秒前进 0.08 圈，约 12.5 秒一轮
        private const float HuePerColumn = 0.022f;  // 横向渐变速度
        private const float HuePerRow = 0.045f;     // 多行提示的斜向偏移
        private const float Saturation = 0.90f;
        private const float Lightness = 0.62f;

        // UIModConfig 是 internal 类型，不能直接引用，只能反射它的私有字段判断当前配置页。
        private static FieldInfo _modConfigField;

        public override void Load()
        {
            On_ChatManager.ParseMessage += RainbowParseMessage;
        }

        public override void Unload()
        {
            On_ChatManager.ParseMessage -= RainbowParseMessage;
            _modConfigField = null;
        }

        private static List<TextSnippet> RainbowParseMessage(
            On_ChatManager.orig_ParseMessage orig, string text, Color baseColor)
        {
            List<TextSnippet> snippets = orig(text, baseColor);
            if (snippets == null || snippets.Count == 0 || !ShouldUseRainbow())
                return snippets;

            return Rainbowify(snippets);
        }

        private static bool ShouldUseRainbow()
        {
            if (Main.dedServ)
                return false;

            UIState state = Main.MenuUI?.CurrentState;
            if (state == null || state.GetType().FullName != ModConfigUiTypeName)
                return false;

            // 只看 LLL 的客户端配置页和服务端配置页，不碰其它模组或配置列表页。
            ModConfig displayedConfig = TryGetDisplayedConfig(state);
            if (!(displayedConfig is LLLConfig) && !(displayedConfig is LLLServerConfig))
                return false;

            LLLServerConfig serverConfig = ModContent.GetInstance<LLLServerConfig>();
            return serverConfig != null && serverConfig.EnableRainbowConfigText;
        }

        private static ModConfig TryGetDisplayedConfig(UIState state)
        {
            if (_modConfigField == null)
            {
                _modConfigField = state.GetType().GetField(
                    "modConfig", BindingFlags.Instance | BindingFlags.NonPublic);
                if (_modConfigField == null)
                    return null;
            }

            return _modConfigField.GetValue(state) as ModConfig;
        }

        private static List<TextSnippet> Rainbowify(List<TextSnippet> snippets)
        {
            float timeHue = (Main.GlobalTimeWrappedHourly * HueFlowSpeed) % 1f;
            if (timeHue < 0f)
                timeHue += 1f;

            var result = new List<TextSnippet>(snippets.Count + 8);
            int line = 0;
            int column = 0;

            foreach (TextSnippet snippet in snippets)
            {
                if (snippet == null)
                    continue;

                if (string.IsNullOrEmpty(snippet.Text))
                {
                    result.Add(snippet);
                    continue;
                }

                // 只改普通文字。解析带颜色的标签得到的非普通 snippet、
                // 以及本身有语义颜色的文字（红/绿提示等）都原样保留。
                if (snippet.GetType() != typeof(TextSnippet) || !IsNeutralTextColor(snippet.Color))
                {
                    AdvancePosition(snippet.Text, ref line, ref column);
                    result.Add(snippet);
                    continue;
                }

                byte alpha = snippet.Color.A;
                TextElementEnumerator enumerator = StringInfo.GetTextElementEnumerator(snippet.Text);
                while (enumerator.MoveNext())
                {
                    string grapheme = enumerator.GetTextElement();

                    if (grapheme == "\r")
                    {
                        result.Add(new TextSnippet(grapheme, snippet.Color, snippet.Scale));
                        continue;
                    }

                    if (grapheme == "\n" || grapheme == "\r\n")
                    {
                        result.Add(new TextSnippet(grapheme, snippet.Color, snippet.Scale));
                        line++;
                        column = 0;
                        continue;
                    }

                    float hue = (timeHue + column * HuePerColumn + line * HuePerRow) % 1f;
                    if (hue < 0f)
                        hue += 1f;

                    Color color = Main.hslToRgb(hue, Saturation, Lightness);
                    color = new Color(color.R, color.G, color.B, alpha);
                    result.Add(new TextSnippet(grapheme, color, snippet.Scale));
                    column++;
                }
            }

            return result;
        }

        // 普通 UI 文字是白/灰等中性色；红字“需要重载”、红/绿消息等故意带颜色，不能覆盖。
        private static bool IsNeutralTextColor(Color color)
        {
            int max = Math.Max(color.R, Math.Max(color.G, color.B));
            int min = Math.Min(color.R, Math.Min(color.G, color.B));
            return color.A > 0 && max >= 80 && max - min <= 24;
        }

        private static void AdvancePosition(string text, ref int line, ref int column)
        {
            TextElementEnumerator enumerator = StringInfo.GetTextElementEnumerator(text);
            while (enumerator.MoveNext())
            {
                string grapheme = enumerator.GetTextElement();
                if (grapheme == "\r")
                    continue;
                if (grapheme == "\n" || grapheme == "\r\n")
                {
                    line++;
                    column = 0;
                }
                else
                {
                    column++;
                }
            }
        }
    }
}
