#version 410 core
precision highp float;

// Classic black point / white point / gamma levels adjustment.

uniform sampler2D uSource;
uniform float uBlack;
uniform float uWhite;
uniform float uGamma;
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec3 c = texture(uSource, vUv).rgb;
	c = clamp((c - uBlack) / max(0.001, uWhite - uBlack), 0.0, 1.0);
	c = pow(c, vec3(1.0 / uGamma));
	fragColor = vec4(c, 1.0);
}
