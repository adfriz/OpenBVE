#version 410 core
precision highp float;

// Targeted highlight / shadow recovery using smooth luminance masks.

uniform sampler2D uSource;
uniform float uHighlights; // -1 darken .. +1 lift bright areas
uniform float uShadows;    // -1 darken .. +1 lift dark areas
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec3 c = texture(uSource, vUv).rgb;
	float luma = dot(c, vec3(0.2126, 0.7152, 0.0722));
	float highlightMask = smoothstep(0.45, 0.95, luma);
	float shadowMask = 1.0 - smoothstep(0.05, 0.55, luma);
	c += uHighlights * highlightMask * 0.4 + uShadows * shadowMask * 0.4;
	fragColor = vec4(max(c, 0.0), 1.0);
}
