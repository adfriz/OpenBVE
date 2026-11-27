#version 410 core
precision highp float;

// Lightweight shared temporal resolve. One history buffer is used for the whole
// frame, so AO, AA and any later effect share the same reprojection instead of
// each owning a history. FSR2 can replace this pass later without changing the
// pass boundary.

#include "common_ao.glsl"

uniform sampler2D uSource;     // current colour, unit 0
uniform sampler2D uHistory;    // previous resolved colour (rgb) + linear depth (a)
uniform sampler2D uDepth;      // current scene depth
uniform mat4 uCurrInvProj;
uniform mat4 uPrevViewProj;    // prevProj * prevView * inverse(currentView)
uniform vec2 uResolution;
uniform vec2 uNearFar;
uniform float uBlend;
uniform int uHasHistory;

in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec3 current = texture(uSource, vUv).rgb;
	if (uHasHistory == 0)
	{
		float d0 = texture(uDepth, vUv).r;
		float linear0 = LinearizeDepth01(d0, uNearFar.x, uNearFar.y);
		fragColor = vec4(current, linear0);
		return;
	}

	float d = texture(uDepth, vUv).r;
	if (d >= 0.99999)
	{
		fragColor = vec4(current, uNearFar.y);
		return;
	}
	float linearDepth = LinearizeDepth01(d, uNearFar.x, uNearFar.y);
	vec3 viewPos = ViewPosFromLinear(vUv, linearDepth, uCurrInvProj);

	vec4 prevClip = uPrevViewProj * vec4(viewPos, 1.0);
	vec2 prevUv = prevClip.xy / max(abs(prevClip.w), 1e-6) * 0.5 + 0.5;
	if (prevClip.w <= 0.0 || any(lessThan(prevUv, vec2(0.0))) || any(greaterThan(prevUv, vec2(1.0))))
	{
		fragColor = vec4(current, linearDepth);
		return;
	}

	vec4 histSample = texture(uHistory, prevUv);
	float depthDiff = abs(histSample.a - linearDepth) / max(linearDepth, 0.1);

	// 3x3 neighbourhood variance clipping (Intel TAA: main anti-ghosting step).
	vec2 texel = 1.0 / max(uResolution, vec2(1.0));
	vec3 mean = vec3(0.0);
	vec3 meanSq = vec3(0.0);
	for (int y = -1; y <= 1; ++y)
	{
		for (int x = -1; x <= 1; ++x)
		{
			vec3 s = texture(uSource, clamp(vUv + vec2(float(x), float(y)) * texel, 0.0, 1.0)).rgb;
			mean += s;
			meanSq += s * s;
		}
	}
	mean /= 9.0;
	meanSq /= 9.0;
	vec3 sigma = sqrt(max(meanSq - mean * mean, vec3(0.0)));
	vec3 lo = mean - sigma;
	vec3 hi = mean + sigma;
	vec3 hist = clamp(histSample.rgb, lo, hi);

	// EMA: the past is trusted when depth agrees, and is dropped entirely on a
	// cut or a large reprojection error. No velocity buffer is required because
	// the scene is mostly static; camera motion is handled by the matrices.
	float depthWeight = clamp(1.0 - depthDiff * 4.0, 0.0, 1.0);
	float alpha = clamp(uBlend, 0.0, 1.0) * depthWeight;
	vec3 resolved = mix(current, hist, alpha);
	fragColor = vec4(resolved, linearDepth);
}
