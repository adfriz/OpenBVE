#version 410 core
precision highp float;

in vec3 vDirection;
out vec4 fragColor;

uniform sampler2DArray uSkyLut;
uniform sampler3D uToneMapLut;

layout(std140) uniform uSkyParams
{
	mat4 uProjection;
	mat4 uView;
	vec4 uSunDir;  // xyz direction, w angular diameter
	vec4 uSlices;  // slice0, slice1, blend, unused
	vec4 uToneMap; // operator, contrast, selfToneMap flag, exposure
};

const float PI = 3.14159265358979323846;
const float HALF_PI = 1.57079632679489661923;

void main()
{
	vec3 dir = normalize(vDirection);
	vec3 sunDir = normalize(uSunDir.xyz);
	float sunAngle = uSunDir.w;

	float elevation = asin(clamp(dir.y, -1.0, 1.0));
	float azimuth = atan(dir.z, dir.x);
	float sunAzimuth = atan(sunDir.z, sunDir.x);

	// Sun-relative LUT with non-linear elevation mapping; blend two slices.
	float u = fract((azimuth - sunAzimuth) / (2.0 * PI) + 0.5);
	float e = clamp(elevation / HALF_PI, -1.0, 1.0);
	float v = clamp(sign(e) * sqrt(abs(e)) * 0.5 + 0.5, 0.0, 1.0);
	vec3 radiance = mix(
		texture(uSkyLut, vec3(u, v, uSlices.x)).rgb,
		texture(uSkyLut, vec3(u, v, uSlices.y)).rgb,
		uSlices.z);

	// Sun disc: half a degree is too small to survive baking into the LUT.
	if (sunAngle > 0.0)
	{
		float a = 2.0 * atan(length(dir - sunDir), length(dir + sunDir));
		if (a < sunAngle * 0.5)
		{
			float f = a / (sunAngle * 0.5);
			float limb = 1.0 - 0.6 * (1.0 - sqrt(max(0.0, 1.0 - f * f)));
			radiance += mix(vec3(0.92, 0.72, 0.48), vec3(1.0, 0.98, 0.94),
				smoothstep(0.0, 0.9, e)) * limb;
		}
	}

	// SDR has no compositor tone map: one precomputed LUT fetch does the display
	// transform. Internal HDR leaves the radiance linear for the compositor pass.
	vec3 toneUv = clamp(log2(1.0 + max(radiance * uToneMap.w, vec3(0.0))) / 9.9657843, 0.0, 1.0);
	fragColor = vec4(uToneMap.z > 0.5 ? texture(uToneMapLut, toneUv).rgb : radiance, 1.0);
}
