#version 410 core
precision highp float;

// Split toning: teal in the shadows, warm amber in the highlights (cinematic look).

uniform sampler2D uSource;
uniform float uStrength;
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec3 c = texture(uSource, vUv).rgb;
	float luma = dot(c, vec3(0.2126, 0.7152, 0.0722));
	float shadows = 1.0 - smoothstep(0.0, 0.6, luma);
	float highlights = smoothstep(0.4, 1.0, luma);
	vec3 shadowTint = vec3(-0.10, 0.04, 0.16);
	vec3 highlightTint = vec3(0.18, 0.06, -0.12);
	c += uStrength * (shadows * shadowTint + highlights * highlightTint);
	fragColor = vec4(max(c, 0.0), 1.0);
}
