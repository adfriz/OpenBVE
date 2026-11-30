#version 410 core
precision highp float;

in vec3 vDirection;
out vec4 fragColor;

uniform sampler2DArray uSkyLut;
uniform sampler2D uNoise;
uniform sampler3D uToneMapLut;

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

const float PI = 3.14159265358979323846;
const float HALF_PI = 1.57079632679489661923;
const float MOON_ANGLE = 0.0092; // ~0.53 degrees

float hash21(vec2 p)
{
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

void main()
{
	vec3 dir = normalize(vDirection);
	vec3 sunDir = normalize(uSunDir.xyz);
	vec3 moonDir = normalize(uMoonDir.xyz);
	float sunAngle = uParams.x;
	float moonPhase = uParams.y;
	float nightMix = uParams.z;

	float elevation = asin(clamp(dir.y, -1.0, 1.0));
	float azimuth = atan(dir.z, dir.x);
	float sunAzimuth = atan(sunDir.z, sunDir.x);

	// Sun-relative LUT with non-linear elevation mapping; blend two slices.
	float u = fract((azimuth - sunAzimuth) / (2.0 * PI) + 0.5);
	float e = clamp(elevation / HALF_PI, -1.0, 1.0);
	float v = clamp(sign(e) * sqrt(abs(e)) * 0.5 + 0.5, 0.0, 1.0);
	vec3 radiance = mix(
		texture(uSkyLut, vec3(u, v, uParams.w)).rgb,
		texture(uSkyLut, vec3(u, v, uSlices.x)).rgb,
		uSlices.y);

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

	if (nightMix > 0.0)
	{
		// Airglow, strongest near the horizon.
		float horizon = 1.0 - smoothstep(0.0, 0.45, abs(elevation));
		radiance += nightMix * vec3(0.008, 0.018, 0.024) * horizon;

		// Zodiacal light: faint warmth around the sun direction.
		float zodiac = pow(max(dot(dir, sunDir), 0.0), 24.0);
		radiance += nightMix * vec3(0.020, 0.014, 0.008) * zodiac * horizon;

		// Milky Way band with two octaves of hash noise.
		vec3 bandNormal = normalize(vec3(0.31, 0.86, 0.41));
		float band = exp(-pow(abs(dot(dir, bandNormal)) / 0.20, 2.0));
		vec2 bandUv = vec2(azimuth, elevation) * 90.0;
		// Bilinear-filtered noise texture: no floor() cells, and only one fetch.
		float dust = texture(uNoise, bandUv / 128.0).r;
		radiance += nightMix * vec3(0.016, 0.018, 0.030) * band * (0.4 + dust);

		// Stars: Pogson magnitude scale (2.512x per magnitude), magnitude ~1..6.
		vec2 grid = vec2(azimuth, elevation) * vec2(420.0, 240.0);
		vec2 cell = floor(grid);
		float h = hash21(cell);
		if (h > 0.988)
		{
			float magnitude = 1.0 + hash21(cell + 13.7) * 5.0;
			float brightness = pow(2.512, -magnitude) * 320.0;
			// Jitter each star inside its cell so the grid is not visible.
			vec2 delta = fract(grid) - (0.25 + 0.5 * vec2(hash21(cell + 3.1), hash21(cell + 7.7)));
			float point = 1.0 - smoothstep(0.0, 0.22, length(delta));
			vec3 colour = mix(vec3(1.0, 0.78, 0.58), vec3(0.68, 0.80, 1.0),
				hash21(cell + 71.3));
			radiance += nightMix * colour * brightness * point;
		}

		// Moon disc with a soft terminator driven by the illuminated fraction.
		float moonAngle = 2.0 * atan(length(dir - moonDir), length(dir + moonDir));
		if (moonAngle < MOON_ANGLE)
		{
			vec3 right = normalize(cross(vec3(0.0, 1.0, 0.0), moonDir));
			vec3 up = cross(moonDir, right);
			vec2 offset = vec2(dot(dir - moonDir, right), dot(dir - moonDir, up)) / MOON_ANGLE;
			float r2 = dot(offset, offset);
			float limb = sqrt(max(0.0, 1.0 - r2));
			float terminator = 2.0 * moonPhase - 1.0;
			float lit = 1.0 - smoothstep(terminator - 0.06, terminator + 0.06, offset.x);
			radiance += nightMix * vec3(2.6, 2.5, 2.3) * lit * (0.35 + 0.65 * limb);
		}
	}

	// SDR has no compositor tone map: one precomputed LUT fetch does the display
	// transform. Internal HDR leaves the radiance linear for the compositor pass.
	vec3 toneUv = clamp(log2(1.0 + max(radiance * uToneMap.w, vec3(0.0))) / 9.9657843, 0.0, 1.0);
	fragColor = vec4(uToneMap.z > 0.5 ? texture(uToneMapLut, toneUv).rgb : radiance, 1.0);
}
