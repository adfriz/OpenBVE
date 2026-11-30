#version 410 core
precision highp float;

// Lightweight four-neighbour unsharp mask. The threshold suppresses halos on flat
// surfaces, so only genuine high-frequency detail (rails, sleepers, signage) is lifted.

uniform sampler2D uSource;
uniform float uStrength;   // amount of local detail added back
uniform float uThreshold;  // ignore detail below this local contrast
uniform vec2 uTexel;       // reciprocal of the source resolution
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec3 centre = texture(uSource, vUv).rgb;
	vec3 blur = 0.25 * (
		texture(uSource, vUv + vec2(0.0, -uTexel.y)).rgb +
		texture(uSource, vUv + vec2(0.0,  uTexel.y)).rgb +
		texture(uSource, vUv + vec2(-uTexel.x, 0.0)).rgb +
		texture(uSource, vUv + vec2( uTexel.x, 0.0)).rgb);

	vec3 detail = centre - blur;
	float contrast = max(max(abs(detail.r), abs(detail.g)), abs(detail.b));
	float weight = clamp((contrast - uThreshold) / max(contrast, 0.0001), 0.0, 1.0);
	fragColor = vec4(max(centre + detail * uStrength * weight, 0.0), 1.0);
}
