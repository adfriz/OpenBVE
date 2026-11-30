#version 410 core
precision highp float;

in vec2 iPosition;
out vec3 vDirection;

// One UBO upload per frame replaces many glUniform calls (AZDO style).
layout(std140) uniform uSkyParams
{
	mat4 uProjection;
	mat4 uView;
	vec4 uSunDir;
	vec4 uMoonDir;
	vec4 uParams;  // sunAngle, moonPhase, nightMix, slice0
	vec4 uSlices;  // slice1, blend, unused, unused
	vec4 uToneMap; // operator, contrast, selfToneMap flag, exposure
};

void main()
{
	// Reconstruct a view ray the same way default.vert reconstructs world positions.
	vec4 viewRay = inverse(uProjection) * vec4(iPosition, 1.0, 1.0);
	vec3 dirView = normalize(viewRay.xyz / viewRay.w);
	vDirection = normalize((inverse(uView) * vec4(dirView, 0.0)).xyz);
	gl_Position = vec4(iPosition, 1.0, 1.0);
}
