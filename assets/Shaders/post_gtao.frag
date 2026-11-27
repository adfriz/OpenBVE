#version 410 core
precision highp float;

// Applies the computed AO to the scene colour. Sky and far pixels stay
// untouched; uDebugView shows AO alone.

uniform sampler2D uSource; // compositor source, unit 0
uniform sampler2D uAo;     // denoised AO, reserved unit
uniform sampler2D uDepth;  // compositor scene depth, unit 1
uniform float uIntensity;
uniform float uShadowClamp;
uniform float uFadeNear;
uniform float uFadeFar;
uniform float uNear;
uniform float uFar;
uniform vec2 uResolution;  // depth texture size (guard step)
uniform int uDebugView;
uniform int uBentNormals;  // rgb = bent normal, a = visibility
uniform vec3 uBentLightDir; // world-up transformed into view space (bent-normal shading)

in vec2 vUv;
out vec4 fragColor;

vec3 Multibounce(float ao, vec3 albedo)
{
	vec3 x = vec3(clamp(ao, 0.0, 1.0));
	vec3 a = 2.0404 * albedo - vec3(0.3324);
	vec3 b = -4.7951 * albedo + vec3(0.6417);
	vec3 c = 2.7552 * albedo + vec3(0.6903);
	return max(x, ((x * a + b) * x + c) * x);
}

float LinearizeDepth(float d)
{
	float denom = max(uFar - d * (uFar - uNear), 1e-6);
	return (uNear * uFar) / denom;
}

void main()
{
	vec4 color = texture(uSource, vUv);
	vec4 aoSample = texture(uAo, vUv);
	float ao = clamp(uBentNormals == 1 ? aoSample.a : aoSample.r, 0.0, 1.0);

	float d = texture(uDepth, vUv).r;
	if (d >= 0.99999)
	{
		ao = 1.0;
	}
	else
	{
		float viewDist = LinearizeDepth(d);
		ao = mix(1.0, ao, clamp(1.0 - smoothstep(uFadeNear, uFadeFar, viewDist), 0.0, 1.0));
	}
	// Fade AO where depth gaps (alpha-tested foliage) would darken the silhouette.
	vec2 texel = 1.0 / max(uResolution, vec2(1.0));
	float centreView = LinearizeDepth(d);
	float spread = 0.0;
	spread += abs(LinearizeDepth(texture(uDepth, vUv + vec2(texel.x, 0.0)).r) - centreView);
	spread += abs(LinearizeDepth(texture(uDepth, vUv - vec2(texel.x, 0.0)).r) - centreView);
	spread += abs(LinearizeDepth(texture(uDepth, vUv + vec2(0.0, texel.y)).r) - centreView);
	spread += abs(LinearizeDepth(texture(uDepth, vUv - vec2(0.0, texel.y)).r) - centreView);
	float detailGuard = clamp(spread / max(centreView * 0.25, 0.05), 0.0, 1.0);

	ao = clamp(ao, clamp(uShadowClamp, 0.0, 1.0), 1.0);
	// A small guard is enough; a larger one erases AO on slopes.
	ao = mix(ao, 1.0, detailGuard * 0.25);
	float k = clamp(uIntensity, 0.0, 2.0);
	float aoM = mix(1.0, ao, k);
	// Bent normals point toward the unoccluded hemisphere; use them to shape
	// ambient light where AO has signal.
	float bentFactor = 1.0;
	if (uBentNormals == 1)
	{
		vec3 rawBent = aoSample.rgb * 2.0 - 1.0;
		float bentLen = length(rawBent);
		vec3 bent = bentLen > 1e-4 ? rawBent / bentLen : vec3(0.0, 0.0, 1.0);
		float dir = clamp(dot(bent, normalize(uBentLightDir)) * 0.5 + 0.5, 0.0, 1.0);
		// Quadratic fade keeps the directional term inside deep crevices. The old
		// (1-ao)*4 reached full strength already at ao=0.75, which spread a halo
		// around thin geometry such as the metal grid.
		float signal = (1.0 - ao) * (1.0 - ao);
		// Cone tilt is suppressed at depth discontinuities so a thin pole cannot
		// darken a wide ring on the ground around its silhouette.
		bentFactor = mix(1.0, dir, clamp(0.25 * k, 0.0, 0.6) * signal * (1.0 - detailGuard));
	}

	if (uDebugView == 1)
	{
		// Debug shows the AO term only: multiplying in bentFactor would make the
		// comparison against bent-normals-off unfair (it adds directional shading).
		color.rgb = vec3(pow(clamp(aoM, 0.0, 1.0), 0.4545));
	}
	else
	{
		// Intensity and multibounce semantics are unchanged when bent normals are off.
		color.rgb *= mix(vec3(1.0), Multibounce(ao, color.rgb), k) * bentFactor;
	}
	fragColor = color;
}
