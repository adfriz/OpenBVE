#version 410 core
precision highp float;

// Hue rotation about the grey axis (Rodrigues rotation in RGB space).

uniform sampler2D uSource;
uniform float uAngle; // radians
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec3 c = texture(uSource, vUv).rgb;
	const vec3 axis = vec3(0.57735027);
	float s = sin(uAngle);
	float co = cos(uAngle);
	c = c * co + cross(axis, c) * s + axis * dot(axis, c) * (1.0 - co);
	fragColor = vec4(max(c, 0.0), 1.0);
}
