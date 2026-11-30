#version 410 core
precision highp float;

// Fast Approximate Anti-Aliasing (FXAA), reduced single-pass variant.
// The compositor renders the scene into a plain texture, so window MSAA does not
// apply to post-processed frames. FXAA smooths high-contrast edges in one pass
// with no extra render targets. Thresholds are tunable because the pass runs in
// linear space (gamma is encoded by the final blit), where luminance differs
// from the sRGB values the original presets assume.

uniform sampler2D uSource;
uniform float uStrength;        // amount of the filtered result to keep (0..1)
uniform vec2 uTexel;            // reciprocal of the source resolution
uniform float uEdgeThreshold;   // relative contrast needed to treat a pixel as an edge
uniform float uEdgeThresholdMin;// absolute contrast floor, ignores texture noise
in vec2 vUv;
out vec4 fragColor;

float luma(vec3 c)
{
	return dot(c, vec3(0.299, 0.587, 0.114));
}

void main()
{
	vec3 rgbM = texture(uSource, vUv).rgb;
	vec3 rgbN = texture(uSource, vUv + vec2(0.0, -uTexel.y)).rgb;
	vec3 rgbS = texture(uSource, vUv + vec2(0.0,  uTexel.y)).rgb;
	vec3 rgbW = texture(uSource, vUv + vec2(-uTexel.x, 0.0)).rgb;
	vec3 rgbE = texture(uSource, vUv + vec2( uTexel.x, 0.0)).rgb;

	float lM = luma(rgbM);
	float lN = luma(rgbN);
	float lS = luma(rgbS);
	float lW = luma(rgbW);
	float lE = luma(rgbE);
	float lMin = min(lM, min(min(lN, lS), min(lW, lE)));
	float lMax = max(lM, max(max(lN, lS), max(lW, lE)));
	float range = lMax - lMin;

	// Flat or noisy areas are left untouched, so textures keep their detail.
	if (range < max(uEdgeThresholdMin, range * uEdgeThreshold))
	{
		fragColor = vec4(rgbM, 1.0);
		return;
	}

	// Local luminance gradient gives the direction of the edge. Dividing by the
	// smaller component (with a floor to avoid blow-ups) normalises it to pixels.
	vec2 dir = vec2(-((lW + lE) - 2.0 * lM), (lN + lS) - 2.0 * lM);
	float reduce = max((lN + lW + lE + lS) * 0.03125, 0.0078125);
	float rcpDirMin = 1.0 / (min(abs(dir.x), abs(dir.y)) + reduce);
	dir = clamp(dir * rcpDirMin, -8.0, 8.0) * uTexel;

	// Two inner taps form a cheap blur along the edge; two outer taps refine it.
	vec3 rgbA = 0.5 * (
		texture(uSource, vUv + dir * (1.0 / 3.0 - 0.5)).rgb +
		texture(uSource, vUv + dir * (2.0 / 3.0 - 0.5)).rgb);
	vec3 rgbB = rgbA * 0.5 + 0.25 * (
		texture(uSource, vUv + dir * (0.0 - 0.5)).rgb +
		texture(uSource, vUv + dir * (1.0 - 0.5)).rgb);

	// Reject the wider filter when it overshoots the local luminance range (banding).
	vec3 filtered = luma(rgbB) < lMin || luma(rgbB) > lMax ? rgbA : rgbB;
	fragColor = vec4(mix(rgbM, filtered, clamp(uStrength, 0.0, 1.0)), 1.0);
}
