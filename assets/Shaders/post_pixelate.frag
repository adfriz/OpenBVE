#version 410 core
precision highp float;

// Pixelation by snapping the UV to the centre of a block. A block size of one pixel
// samples the exact texel centre, so the effect is a true no-op at its minimum.

uniform sampler2D uSource;
uniform float uStrength;  // block size in pixels (1 = off)
uniform vec2 uResolution; // source size in pixels
in vec2 vUv;
out vec4 fragColor;

void main()
{
	float size = max(1.0, uStrength);
	vec2 cell = floor(vUv * uResolution / size) * size / uResolution
		+ 0.5 * size / uResolution;
	fragColor = texture(uSource, cell);
}
