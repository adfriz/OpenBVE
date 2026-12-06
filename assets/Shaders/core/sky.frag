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
	vec4 uSunTransmittance; // rgb extinction toward the sun, w unused
};

const float PI = 3.14159265358979323846;
const float HALF_PI = 1.57079632679489661923;

// Interleaved-gradient-style hash, used only for the star field.
float Hash13(vec3 p)
{
	p = fract(p * 0.1031);
	p += dot(p, p.yzx + 33.33);
	return fract((p.x + p.y) * p.z);
}

/// Sparse procedural stars: one candidate per cell of a dense 3D grid, kept when its hash
/// clears a threshold and shaped by the distance to the cell centre.
float StarField(vec3 dir)
{
	vec3 p = dir * 260.0;
	vec3 cell = floor(p);
	vec3 f = fract(p) - 0.5;
	float h = Hash13(cell);
	float present = step(0.9965, h);
	float core = smoothstep(0.30, 0.0, length(f));
	return present * core * (0.35 + 0.65 * fract(h * 97.0));
}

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

	// Soft shoulder on the top end. ACES pushes bright, desaturated values toward
	// yellow-green, and the noon horizon is the brightest, most desaturated part of the sky,
	// which is what made it look dirty. Compressing here keeps the hue neutral without
	// touching the mid tones. Applied before the sun disc so the disc is not clipped.
	radiance = radiance / (1.0 + radiance / 48.0);

	// Night: the LUT ends at astronomical twilight (-18 degrees of sun elevation). Below
	// that no scattered sunlight is left, so fade to a night sky and light it with a cheap
	// procedural star field instead of clamping to the darkest baked slice forever.
	float night = 1.0 - smoothstep(-0.314, -0.105, sunDir.y);
	if (night > 0.0)
	{
		vec3 nightSky = vec3(0.0012, 0.0018, 0.0035);
		radiance = mix(radiance, nightSky, night);
		radiance += vec3(0.85, 0.90, 1.0) * StarField(dir) * night * smoothstep(0.0, 0.20, dir.y);
	}

	// Sun disc: half a degree is too small to survive baking into the LUT.
	if (sunAngle > 0.0)
	{
		float a = 2.0 * atan(length(dir - sunDir), length(dir + sunDir));
		if (a < sunAngle * 0.5)
		{
			float f = a / (sunAngle * 0.5);
			float limb = 1.0 - 0.6 * (1.0 - sqrt(max(0.0, 1.0 - f * f)));
			// The disc takes the atmosphere's extinction: at low sun angles almost all of the
			// green and blue is removed, which is what makes a setting sun red. There is no
			// auto exposure here, so the transmittance is normalised to unit luminance - the
			// disc keeps its brightness and only changes colour, instead of vanishing.
			vec3 transmittance = max(uSunTransmittance.rgb, vec3(1e-5));
			float transmittanceLum = max(dot(transmittance, vec3(0.2126, 0.7152, 0.0722)), 1e-5);
			vec3 sunTint = min(transmittance / transmittanceLum, vec3(4.0));
			// Do not paint the disc below the horizon line; the terrain occludes it anyway,
			// but open water or a missing ground plane would otherwise show a full circle.
			// The sun's own elevation gates it as well, so a fully extinguished sun cannot
			// fall through the epsilon in the normalisation above and come out white.
			float aboveHorizon = smoothstep(-0.004, 0.008, dir.y);
			float sunVisible = smoothstep(-0.005, 0.02, sunDir.y);
			radiance += vec3(1.0, 0.98, 0.94) * limb * sunTint * aboveHorizon * sunVisible;
		}
	}

	// SDR has no compositor tone map: one precomputed LUT fetch does the display
	// transform. Internal HDR leaves the radiance linear for the compositor pass.
	vec3 toneUv = clamp(log2(1.0 + max(radiance * uToneMap.w, vec3(0.0))) / 9.9657843, 0.0, 1.0);
	fragColor = vec4(uToneMap.z > 0.5 ? texture(uToneMapLut, toneUv).rgb : radiance, 1.0);
}
