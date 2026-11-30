#version 410 core
precision highp float;

// Cinematic letterbox bars that darken rows outside a chosen visible height.

uniform sampler2D uSource;
uniform float uHeight; // visible fraction of the frame (1 = no bars)
in vec2 vUv;
out vec4 fragColor;

void main()
{
	float halfHeight = uHeight * 0.5;
	if (vUv.y < 0.5 - halfHeight || vUv.y > 0.5 + halfHeight)
	{
		fragColor = vec4(0.0, 0.0, 0.0, 1.0);
		return;
	}
	fragColor = texture(uSource, vUv);
}
