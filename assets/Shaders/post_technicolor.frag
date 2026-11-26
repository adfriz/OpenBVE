#version 410 core
precision highp float;

// Three-strip Technicolor approximation: saturated, slightly stylised channel mix.

uniform sampler2D uSource;
uniform float uStrength;
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec3 c = texture(uSource, vUv).rgb;
	vec3 film = vec3(
		dot(c, vec3(0.9, 0.25, 0.25)),
		dot(c, vec3(0.25, 0.9, 0.25)),
		dot(c, vec3(0.25, 0.25, 0.9))) * 0.85;
	film = pow(max(film, 0.0), vec3(0.9));
	fragColor = vec4(mix(c, clamp(film, 0.0, 1.0), uStrength), 1.0);
}
