#version 410 core
precision highp float;

// CRT-style horizontal scanline shading. One fetch plus a sine per pixel.

uniform sampler2D uSource;
uniform float uStrength; // darkening amount
uniform float uLines;    // scanline cycles across the full height
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec4 source = texture(uSource, vUv);
	float wave = 0.5 + 0.5 * sin(vUv.y * uLines * 6.2831853);
	fragColor = vec4(source.rgb * (1.0 - uStrength * wave), source.a);
}
