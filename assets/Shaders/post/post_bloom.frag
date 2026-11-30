#version 410 core
precision highp float;

// Compact kernel bloom: bright pixels are gathered on two concentric rings, so the
// glow costs a fixed number of fetches and needs no extra render target or mip chain.

uniform sampler2D uSource;
uniform float uStrength;  // amount of glow added back
uniform float uThreshold; // luminance above which pixels contribute
uniform float uRadius;    // inner ring radius in pixels
uniform vec2 uTexel;      // reciprocal of the source resolution
in vec2 vUv;
out vec4 fragColor;

vec3 bright(vec2 uv)
{
	vec3 c = texture(uSource, clamp(uv, 0.0, 1.0)).rgb;
	float luma = dot(c, vec3(0.2126, 0.7152, 0.0722));
	return c * smoothstep(uThreshold, uThreshold + 0.2, luma);
}

void main()
{
	vec3 base = texture(uSource, vUv).rgb;
	vec2 r = uTexel * uRadius;
	vec2 diagonal = r * 0.70710678;

	vec3 sum = vec3(0.0);
	sum += bright(vUv + vec2(r.x, 0.0));
	sum += bright(vUv - vec2(r.x, 0.0));
	sum += bright(vUv + vec2(0.0, r.y));
	sum += bright(vUv - vec2(0.0, r.y));
	sum += bright(vUv + diagonal);
	sum += bright(vUv - diagonal);
	sum += bright(vUv + vec2(diagonal.x, -diagonal.y));
	sum += bright(vUv + vec2(-diagonal.x, diagonal.y));
	sum += 0.5 * bright(vUv + vec2(2.0 * r.x, 0.0));
	sum += 0.5 * bright(vUv - vec2(2.0 * r.x, 0.0));
	sum += 0.5 * bright(vUv + vec2(0.0, 2.0 * r.y));
	sum += 0.5 * bright(vUv - vec2(0.0, 2.0 * r.y));

	fragColor = vec4(base + (sum / 10.0) * uStrength, 1.0);
}
