#version 410 core
precision highp float;

// Kaleidoscope: mirror the image into radial segments around the frame centre.

uniform sampler2D uSource;
uniform float uStrength;
uniform float uSegments;
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec2 p = vUv * 2.0 - 1.0;
	float angle = atan(p.y, p.x);
	float radius = length(p);
	float sector = 6.2831853 / max(2.0, uSegments);
	angle = abs(mod(angle, sector) - sector * 0.5);
	vec2 mirrored = vec2(cos(angle), sin(angle)) * radius;
	vec2 uv = clamp(mirrored * 0.5 + 0.5, 0.0, 1.0);
	fragColor = vec4(mix(texture(uSource, vUv).rgb, texture(uSource, uv).rgb, uStrength), 1.0);
}
