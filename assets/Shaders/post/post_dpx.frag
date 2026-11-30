#version 410 core
precision highp float;

// Cineon DPX film look: gentle contrast curve, slight lift and warm bias.

uniform sampler2D uSource;
uniform float uStrength;
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec3 c = texture(uSource, vUv).rgb;
	vec3 film = pow(c, vec3(1.05)) * 1.05;
	film = film * film * (3.0 - 2.0 * clamp(film, 0.0, 1.0));
	film = pow(film, vec3(1.0, 0.99, 0.98));
	fragColor = vec4(mix(c, clamp(film, 0.0, 1.0), uStrength), 1.0);
}
