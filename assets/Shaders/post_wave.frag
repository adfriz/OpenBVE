#version 410 core
precision highp float;

// Animated horizontal wave distortion (heat-haze / underwater feel). The phase is
// driven by the compositor frame counter, so no history buffer is needed.

uniform sampler2D uSource;
uniform float uStrength;  // horizontal displacement in UV units
uniform float uFrequency; // wave cycles across the height
uniform float uSpeed;     // animation speed
uniform float uTime;      // seconds, from frame number
in vec2 vUv;
out vec4 fragColor;

void main()
{
	float wave = sin(vUv.y * uFrequency * 6.2831853 + uTime * uSpeed) * uStrength;
	fragColor = texture(uSource, clamp(vUv + vec2(wave, 0.0), 0.0, 1.0));
}
