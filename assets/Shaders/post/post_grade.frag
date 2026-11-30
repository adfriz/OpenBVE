#version 410 core
precision highp float;

// Simple colour grading: brightness, contrast and saturation in one texture fetch.
// Runs on the linear scene before the final gamma blit, so the values are additive /
// multiplicative in linear light rather than display space.

uniform sampler2D uSource;
uniform float uStrength;    // overall blend with the untouched scene
uniform float uBrightness;  // additive linear offset
uniform float uContrast;    // multiplier around mid grey
uniform float uSaturation;  // 0 = greyscale, 1 = unchanged
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec4 source = texture(uSource, vUv);
	vec3 graded = source.rgb + uBrightness;
	graded = (graded - 0.5) * uContrast + 0.5;
	float luma = dot(graded, vec3(0.2126, 0.7152, 0.0722));
	graded = mix(vec3(luma), graded, uSaturation);
	fragColor = vec4(max(mix(source.rgb, graded, uStrength), 0.0), source.a);
}
