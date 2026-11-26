#version 410 core
precision highp float;

// Halftone dot pattern: dot size follows local luminance, blended by strength.

uniform sampler2D uSource;
uniform float uStrength;
uniform float uScale;    // dot grid spacing in pixels
uniform vec2 uResolution;
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec3 c = texture(uSource, vUv).rgb;
	float luma = dot(c, vec3(0.2126, 0.7152, 0.0722));
	vec2 cell = mod(gl_FragCoord.xy, uScale) / uScale - 0.5;
	float dotMask = 1.0 - step(length(cell) * 2.0, sqrt(max(luma, 0.0)) * 0.9);
	fragColor = vec4(mix(c, vec3(dotMask), uStrength), 1.0);
}
