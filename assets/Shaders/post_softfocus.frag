#version 410 core
precision highp float;

// Small separable-looking 3x3 gaussian blur blended over the source ("soft focus").
// All nine taps happen in one pass; no ping-pong targets are required.

uniform sampler2D uSource;
uniform float uStrength; // blend with the blurred image
uniform float uRadius;   // tap spacing in pixels
uniform vec2 uTexel;
in vec2 vUv;
out vec4 fragColor;

void main()
{
	vec2 r = uTexel * uRadius;
	vec3 blur = texture(uSource, vUv).rgb * 0.25;
	blur += 0.125 * (
		texture(uSource, vUv + vec2(r.x, 0.0)).rgb +
		texture(uSource, vUv - vec2(r.x, 0.0)).rgb +
		texture(uSource, vUv + vec2(0.0, r.y)).rgb +
		texture(uSource, vUv - vec2(0.0, r.y)).rgb);
	blur += 0.0625 * (
		texture(uSource, vUv + r).rgb +
		texture(uSource, vUv - r).rgb +
		texture(uSource, vUv + vec2(r.x, -r.y)).rgb +
		texture(uSource, vUv + vec2(-r.x, r.y)).rgb);

	vec3 centre = texture(uSource, vUv).rgb;
	fragColor = vec4(mix(centre, blur, uStrength), 1.0);
}
