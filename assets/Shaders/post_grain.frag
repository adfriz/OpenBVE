#version 410 core
precision highp float;

// Animated film grain. A hash of the pixel block and frame number gives temporal noise
// without any history buffer or extra render target. Grain is reduced in bright areas.

uniform sampler2D uSource;
uniform float uStrength; // grain amplitude
uniform float uFrame;    // compositor frame counter, animates the pattern
uniform float uScale;    // grain block size in pixels
in vec2 vUv;
out vec4 fragColor;

float hash(vec2 p)
{
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

void main()
{
	vec4 source = texture(uSource, vUv);
	vec2 block = floor(gl_FragCoord.xy / max(1.0, uScale));
	float noise = hash(block + vec2(uFrame * 13.7, uFrame * 7.3)) - 0.5;
	float luma = dot(source.rgb, vec3(0.2126, 0.7152, 0.0722));
	float amplitude = uStrength * (1.0 - 0.5 * clamp(luma, 0.0, 1.0));
	fragColor = vec4(max(source.rgb + noise * amplitude, 0.0), source.a);
}
