#version 410 core
precision highp float;

// Barrel / pincushion lens distortion. The UV is scaled by a quadratic term of its
// distance from the centre; the optional zoom hides the clamped border this creates.

uniform sampler2D uSource;
uniform float uStrength; // negative = barrel, positive = pincushion
uniform float uScale;    // zoom multiplier applied after distortion
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec2 centred = vUv * 2.0 - 1.0;
	float radiusSquared = dot(centred, centred);
	vec2 distorted = centred * (1.0 + uStrength * radiusSquared) * uScale;
	fragColor = texture(uSource, clamp(distorted * 0.5 + 0.5, 0.0, 1.0));
}
