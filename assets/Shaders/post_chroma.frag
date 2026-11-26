#version 410 core
precision highp float;

// Radial chromatic aberration. Red and blue channels are sampled with a small offset
// that grows toward the edges of the frame, imitating a simple lens. One extra pair
// of fetches at the corners, none in the centre.

uniform sampler2D uSource;
uniform float uStrength; // maximum separation in UV units
uniform float uRadius;   // fraction of the frame left untouched in the centre
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec2 direction = vUv - 0.5;
	float distanceFromCentre = length(direction) * 1.41421356;
	float falloff = smoothstep(uRadius, 1.0, distanceFromCentre);
	vec2 offset = direction * falloff * uStrength;

	float red = texture(uSource, vUv + offset).r;
	float green = texture(uSource, vUv).g;
	float blue = texture(uSource, vUv - offset).b;
	fragColor = vec4(red, green, blue, 1.0);
}
