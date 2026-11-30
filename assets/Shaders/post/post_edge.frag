#version 410 core
precision highp float;

// Laplacian edge overlay ("cartoon / outline" look from the ReShade catalogue).

uniform sampler2D uSource;
uniform float uStrength;
uniform float uThreshold;
uniform vec2 uTexel;
in vec2 vUv;
out vec4 fragColor;

float lumaAt(vec2 uv)
{
	return dot(texture(uSource, uv).rgb, vec3(0.2126, 0.7152, 0.0722));
}

void main()
{
	float centre = lumaAt(vUv);
	float sum = lumaAt(vUv + vec2(0.0, -uTexel.y))
		+ lumaAt(vUv + vec2(0.0, uTexel.y))
		+ lumaAt(vUv + vec2(-uTexel.x, 0.0))
		+ lumaAt(vUv + vec2(uTexel.x, 0.0));
	float edge = smoothstep(uThreshold, uThreshold + 0.2, abs(4.0 * centre - sum));
	vec3 source = texture(uSource, vUv).rgb;
	fragColor = vec4(mix(source, vec3(0.0), edge * uStrength), 1.0);
}
