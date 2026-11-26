#version 410 core
precision highp float;

// Posterization: quantise each channel to a small number of steps.

uniform sampler2D uSource;
uniform float uLevels; // number of steps per channel
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec3 c = texture(uSource, vUv).rgb;
	c = floor(c * uLevels + 0.5) / uLevels;
	fragColor = vec4(clamp(c, 0.0, 1.0), 1.0);
}
