#version 410 core
precision highp float;

// Black and white with adjustable channel weights (film-style panchromatic mix).

uniform sampler2D uSource;
uniform vec3 uWeights;
uniform float uStrength;
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec3 c = texture(uSource, vUv).rgb;
	float grey = dot(c, uWeights);
	fragColor = vec4(mix(c, vec3(grey), uStrength), 1.0);
}
