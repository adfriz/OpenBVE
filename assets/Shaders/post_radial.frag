#version 410 core
precision highp float;

// Zoom blur / light-ray streaks toward an adjustable centre. Eight taps along the
// vector from the centre give a cheap radial smear; zero strength is a no-op.

uniform sampler2D uSource;
uniform float uStrength; // length of the smear in UV units
uniform vec2 uCentre;
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec2 direction = (vUv - uCentre) * uStrength;
	vec3 sum = vec3(0.0);
	for (int i = 0; i < 8; i++)
	{
		sum += texture(uSource, clamp(vUv - direction * (float(i) / 7.0), 0.0, 1.0)).rgb;
	}
	fragColor = vec4(sum / 8.0, 1.0);
}
