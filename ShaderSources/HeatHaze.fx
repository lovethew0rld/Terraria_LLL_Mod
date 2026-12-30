sampler uImage0 : register(s0);

float3 uColor;
float2 uScreenResolution;
float2 uScreenPosition;
float2 uTargetPosition;
float uTime;
float uProgress;

// uColor.x = outer radius in game-view pixels
// uColor.y = peak displacement in game-view pixels
// uColor.z = mode: 0 = heat shimmer, 1 = inward-spinning vortex
// The mask is a soft ring: the body center stays readable while the air around
// the outline bends and gradually fades to zero at the outer edge.
float4 HeatHazePS(float2 coords : TEXCOORD0, float4 vertColor : COLOR0) : COLOR0
{
	float2 targetUV = (uTargetPosition - uScreenPosition) / uScreenResolution;
	float2 deltaPx = (coords - targetUV) * uScreenResolution;
	float dist = length(deltaPx);

	float progress = saturate(uProgress);
	float2 direction = (dist > 0.001) ? deltaPx / dist : float2(1.0, 0.0);
	float mode = step(0.5, uColor.z);

	// Heat shimmer path.
	float heatExpand = 1.0 - pow(1.0 - progress, 2.0);
	float heatInner = lerp(10.0, 18.0, heatExpand);
	float heatOuter = uColor.x * lerp(0.90, 1.06, heatExpand);
	float heatRing = smoothstep(heatInner, heatInner + 16.0, dist);
	heatRing *= 1.0 - smoothstep(heatOuter - 24.0, heatOuter, dist);
	float heatFadeIn = smoothstep(0.0, 0.12, progress);
	float heatFadeOut = 1.0 - smoothstep(0.35, 1.0, progress);
	float heatEnvelope = heatFadeIn * heatFadeOut;

	float radialWave = sin(dist * 0.27 - uTime * 7.5);
	float shimmer = sin(deltaPx.y * 0.44 + deltaPx.x * 0.12 - uTime * 10.5);
	float crossWave = sin(deltaPx.x * 0.32 + uTime * 6.0 + sin(deltaPx.y * 0.18));
	float2 heatFlow = direction * (radialWave * 0.50);
	heatFlow += float2(shimmer * 0.30, shimmer * 0.42);
	heatFlow += float2(crossWave * 0.15, -crossWave * 0.15);

	// Vortex: a soft annular shell contracts toward the player while
	// tangential sampling twists the visible image clockwise and inward.
	float contract = smoothstep(0.0, 1.0, progress);
	float vortexInner = lerp(12.0, 6.0, contract);
	float vortexOuter = uColor.x * lerp(1.0, 0.60, contract);
	float vortexRing = smoothstep(vortexInner, vortexInner + 20.0, dist);
	vortexRing *= 1.0 - smoothstep(vortexOuter - 20.0, vortexOuter, dist);
	float vortexFadeIn = smoothstep(0.0, 0.08, progress);
	float vortexFadeOut = 1.0 - smoothstep(0.38, 1.0, progress);
	float vortexEnvelope = vortexFadeIn * vortexFadeOut;

	float angle = atan2(direction.y, direction.x);
	float spiral = sin(angle * 2.0 + dist * 0.085 - uTime * 10.5);
	float pull = 0.35 + 0.18 * sin(dist * 0.19 - uTime * 6.5);
	float2 tangent = float2(-direction.y, direction.x);
	float2 vortexFlow = -tangent * (0.92 + 0.26 * spiral) + direction * pull;

	float ring = lerp(heatRing, vortexRing, mode);
	float envelope = lerp(heatEnvelope, vortexEnvelope, mode);
	float2 flow = lerp(heatFlow, vortexFlow, mode);

	float2 sampleCoords = coords + flow * (uColor.y * envelope * ring) / uScreenResolution;
	float4 image = tex2D(uImage0, sampleCoords);
	// FilterManager applies the sky tint when it composites the result back
	// onto the screen, so do not multiply by vertColor here a second time.
	return image;
}

technique Technique1
{
	pass HeatHazePass
	{
		PixelShader = compile ps_3_0 HeatHazePS();
	}
}
