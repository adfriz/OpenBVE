#version 410 core
precision highp float;

uniform sampler2D uSource;
uniform float uEncodeGamma; // 1 = encode linear SDR to display space as the very last step
in vec2 vUv;
out vec4 fragColor;

#include "tonemap/display.glsl"

void main()
{
	vec4 color = texture(uSource, vUv);
	if (uEncodeGamma > 0.5)
	{
		// The real sRGB curve, not a 2.2 power. The baked display LUTs are stored
		// display-linear, so this is the only place the encode happens.
		color.rgb = EncodeSrgb(color.rgb);
	}
	fragColor = color;
}
