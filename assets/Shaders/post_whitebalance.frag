#version 410 core
precision highp float;

// White balance: temperature warms/cools red vs blue, tint shifts magenta vs green.

uniform sampler2D uSource;
uniform float uTemperature; // -1 cool .. +1 warm
uniform float uTint;        // -1 green .. +1 magenta
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec3 c = texture(uSource, vUv).rgb;
	c.r *= 1.0 + 0.25 * uTemperature;
	c.b *= 1.0 - 0.25 * uTemperature;
	c.r *= 1.0 + 0.075 * uTint;
	c.b *= 1.0 + 0.075 * uTint;
	c.g *= 1.0 - 0.15 * uTint;
	fragColor = vec4(max(c, 0.0), 1.0);
}
