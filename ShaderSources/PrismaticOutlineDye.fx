sampler uImage0 : register(s0);
sampler uImage1 : register(s1);

float3 uColor;
float3 uSecondaryColor;
float uOpacity;
float uSaturation;
float uRotation;
float uTime;
float4 uSourceRect;
float2 uWorldPosition;
float uDirection;
float3 uLightSource;
float2 uImageSize0;
float2 uImageSize1;
float2 uTargetPosition;
float4 uLegacyArmorSourceRect;
float2 uLegacyArmorSheetSize;

// 由 PrismaticOutlineShaderData.Apply 传入：
// uGradientBase = 当前绘制帧顶部相对角色视觉顶部的相位（以 uGradientSpan 归一化）
// uGradientSpan = 一个完整竖向彩虹周期的像素高度
// uFlowTime = C# 每帧传入的全局动画时间；独立于基类 uTime，确保颜色流动始终生效
float uGradientBase;
float uGradientSpan;
float uFlowTime;

// 光之女皇风格的粉彩霓虹色环：粉红 → 蜜桃 → 浅金 → 薄荷 → 水青 → 长春花蓝 → 紫罗兰 → 粉红
static const float3 Palette0 = float3(1.00, 0.40, 0.80);
static const float3 Palette1 = float3(1.00, 0.66, 0.52);
static const float3 Palette2 = float3(1.00, 0.90, 0.50);
static const float3 Palette3 = float3(0.46, 0.98, 0.68);
static const float3 Palette4 = float3(0.28, 0.90, 1.00);
static const float3 Palette5 = float3(0.46, 0.62, 1.00);
static const float3 Palette6 = float3(0.80, 0.46, 1.00);

float3 PrismaticNeon(float phase)
{
	phase = frac(phase);
	float segment = phase * 7.0;
	float local = frac(segment);
	float blend = local * local * (3.0 - 2.0 * local);

	if (segment < 1.0)
		return lerp(Palette0, Palette1, blend);
	if (segment < 2.0)
		return lerp(Palette1, Palette2, blend);
	if (segment < 3.0)
		return lerp(Palette2, Palette3, blend);
	if (segment < 4.0)
		return lerp(Palette3, Palette4, blend);
	if (segment < 5.0)
		return lerp(Palette4, Palette5, blend);
	if (segment < 6.0)
		return lerp(Palette5, Palette6, blend);

	return lerp(Palette6, Palette0, blend);
}

// 只在当前绘制帧内部取样；越出帧边界的邻居视为透明，
// 避免相邻动画帧或物品图集其它区域干扰轮廓。
float NeighborAlpha(float2 coords, float2 localPixel, float2 offset)
{
	float2 neighborPixel = localPixel + offset;
	if (neighborPixel.x < 0.0 || neighborPixel.y < 0.0 ||
		neighborPixel.x >= uSourceRect.z || neighborPixel.y >= uSourceRect.w)
		return 0.0;

	return step(0.5, tex2D(uImage0, coords + offset / uImageSize0).a);
}

float4 PrismaticOutlineDyePS(float4 sampleColor : COLOR0, float2 coords : TEXCOORD0) : COLOR0
{
	float4 source = tex2D(uImage0, coords);

	// 原本透明的像素始终透明，不扩展剪影。
	if (source.a < 0.5)
		return float4(0.0, 0.0, 0.0, 0.0);

	float2 localPixel = coords * uImageSize0 - uSourceRect.xy;

	// 四邻域全不透明的是内部，直接镂空；任一邻居透明或越界的是轮廓。
	float north = NeighborAlpha(coords, localPixel, float2(0.0, -1.0));
	float south = NeighborAlpha(coords, localPixel, float2(0.0, 1.0));
	float west = NeighborAlpha(coords, localPixel, float2(-1.0, 0.0));
	float east = NeighborAlpha(coords, localPixel, float2(1.0, 0.0));
	float isOutline = 1.0 - step(0.5, north * south * west * east);

	if (isOutline < 0.5)
		return float4(0.0, 0.0, 0.0, 0.0);

	float span = max(uGradientSpan, 1.0);
	float vertical = localPixel.y / span + uGradientBase;
	// vertical 向下递增；减去时间项后，整条粉彩霓虹色带会稳定地自上向下流动。
	float huePhase = frac(vertical - uFlowTime * 0.20);

	float3 rainbow = PrismaticNeon(huePhase);
	rainbow = lerp(rainbow, float3(1.0, 0.98, 1.0), 0.08);

	// 一条柔和的白色高光沿轮廓自上而下扫过，让轮廓更有光之女皇的流动光感。
	float sheen = 0.5 + 0.5 * sin((vertical - uFlowTime * 0.32) * 6.2831853);
	float glint = smoothstep(0.86, 1.0, sheen) * 0.20;
	rainbow = lerp(rainbow, float3(1.0, 0.985, 1.0), glint);

	// 自发光：不乘 sampleColor.rgb，因此不受环境光压暗；
	// 但保留游戏传入的 alpha，隐身或其它整体透明效果仍然正常生效。
	float alpha = sampleColor.a;
	return float4(rainbow * alpha, alpha);
}

technique Technique1
{
	pass PrismaticOutlineDyePass
	{
		PixelShader = compile ps_3_0 PrismaticOutlineDyePS();
	}
}
