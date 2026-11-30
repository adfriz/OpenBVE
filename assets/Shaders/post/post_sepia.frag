#version 410 core
precision highp float;

// Warm sepia tone, blended with the original by strength.

uniform sampler2D uSource;
uniform float uStrength;
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec3 c = texture(uSource, vUv).rgb;
	float luma = dot(c, vec3(0.299, 0.587, 0.114));
	vec3 sepia = vec3(luma * 1.07, luma * 0.94, luma * 0.62);
	fragColor = vec4(mix(c, clamp(sepia, 0.0, 1.0), uStrength), 1.0);
}
