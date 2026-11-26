#version 410 core
precision highp float;

// Vibrance boosts low-saturation colours more than already saturated ones,
// avoiding the oversaturated skin tones a plain saturation multiplier causes.

uniform sampler2D uSource;
uniform float uStrength; // -1 .. +1
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec3 c = texture(uSource, vUv).rgb;
	float luma = dot(c, vec3(0.2126, 0.7152, 0.0722));
	float saturation = max(max(c.r, c.g), c.b) - luma;
	float gain = clamp(1.0 + uStrength * (1.0 - saturation), 0.0, 2.0);
	fragColor = vec4(max(mix(vec3(luma), c, gain), 0.0), 1.0);
}
