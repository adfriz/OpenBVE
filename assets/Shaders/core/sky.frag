#version 410 core
precision highp float;

in vec3 vDirection;
out vec4 fragColor;

uniform sampler2DArray uSkyLut;
uniform sampler3D uToneMapLut;
uniform sampler2D uMoonTexture; // equirectangular lunar albedo, unit 14

layout(std140) uniform uSkyParams
{
	mat4 uProjection;
	mat4 uView;
	vec4 uSunDir;  // xyz direction, w angular diameter
	vec4 uSlices;  // slice0, slice1, blend, unused
	vec4 uToneMap; // operator, contrast, selfToneMap flag, exposure
	vec4 uSunTransmittance; // rgb extinction toward the sun, w unused
	vec4 uHeightFog; // density, scale height, camera height, start distance
	vec4 uHeightFogSun; // glow exponent, glow strength, inscatter contribution, enabled
	vec4 uSkyTuning; // night sky, stars, sun disc brightness, unused
	vec4 uHemisphereTuning; // sky gain, ground gain, bias, enabled
	vec4 uSkyDetail; // aerial enable, aerial strength, aerial start, sky shoulder
	vec4 uNightTuning; // sun limb darkening, night fade start, night fade end, star density
	vec4 uMoonDir; // xyz direction, w angular diameter
	vec4 uMoonParams; // brightness, phase, glow, enabled
	vec4 uNightExtra; // horizon glow, unused, unused, unused
};

const float PI = 3.14159265358979323846;
const float HALF_PI = 1.57079632679489661923;

// Interleaved-gradient-style hash, used by the procedural night details.
float Hash13(vec3 p)
{
	p = fract(p * 0.1031);
	p += dot(p, p.yzx + 33.33);
	return fract((p.x + p.y) * p.z);
}

vec4 Hash42(vec2 p)
{
	vec3 q = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
	q += dot(q, q.yzx + 33.33);
	return fract((q.xxxy + q.yzzx) * vec4(0.11, 0.17, 0.13, 0.19));
}

// Cheap colour temperature ramp. Real stellar colours run from warm M dwarfs to
// blue-white O stars; the range is baked into the hash below.
vec3 StarColour(float temperature)
{
	float t = clamp((temperature - 3500.0) / 5000.0, 0.0, 1.0);
	return mix(vec3(1.0, 0.62, 0.36), vec3(0.62, 0.76, 1.0), smoothstep(0.0, 1.0, t));
}

// Star projection and four-cell stabilisation follow the method published in
// sixthsurge/photon shaders/include/sky/stars.glsl (Photon Shaders License,
// Copyright 2021-2025 Benjamin Stott), itself based on Shadertoy Md2SR3. This
// is an independent implementation without copied source.
vec3 StarCell(vec2 cell, float coverage)
{
	vec4 h = Hash42(cell);
	float present = smoothstep(1.0 - coverage, 1.0, h.x);
	present *= present;
	present *= present;
	present *= present;
	float magnitude = mix(0.2, 1.6, pow(h.z, 4.0));
	return StarColour(mix(3500.0, 8500.0, h.y)) * present * magnitude;
}

vec3 StableStars(vec2 coord, float coverage)
{
	vec2 cell = floor(coord);
	vec2 f = fract(coord);
	f = f * f * (3.0 - 2.0 * f);
	return StarCell(cell, coverage) * (1.0 - f.x) * (1.0 - f.y) +
		StarCell(cell + vec2(1.0, 0.0), coverage) * f.x * (1.0 - f.y) +
		StarCell(cell + vec2(0.0, 1.0), coverage) * (1.0 - f.x) * f.y +
		StarCell(cell + vec2(1.0, 1.0), coverage) * f.x * f.y;
}

vec2 StarProjection(vec3 dir)
{
	// Cube-face-like projection: no polar pinch and no seam at the horizon.
	vec2 p = dir.xy / max(abs(dir.z) + length(dir.xy), 1e-4);
	return (p + 41.21 * sign(dir.z)) * 420.0;
}

float MilkyWayBand(vec3 dir)
{
	// Fixed galactic pole; the band is a broad, low-frequency haze rather than a texture.
	const vec3 pole = vec3(0.315, 0.910, -0.275);
	float d = dot(dir, normalize(pole));
	float band = exp(-d * d * 34.0);
	float clump = Hash13(floor(dir * 26.0)) * 0.45 + Hash13(floor(dir * 9.0)) * 0.55;
	return band * (0.55 + 0.45 * clump);
}

float MoonNoise(vec2 p)
{
	vec2 cell = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = Hash13(vec3(cell, 0.0));
	float b = Hash13(vec3(cell + vec2(1.0, 0.0), 0.0));
	float c = Hash13(vec3(cell + vec2(0.0, 1.0), 0.0));
	float d = Hash13(vec3(cell + vec2(1.0, 1.0), 0.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

vec3 MoonDisc(vec3 dir, vec3 moonDir, vec2 tangent, float radius)
{
	vec3 up = abs(moonDir.y) > 0.95 ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 1.0, 0.0);
	vec3 right = normalize(cross(up, moonDir));
	vec3 localUp = normalize(cross(moonDir, right));
	vec2 uv = vec2(dot(dir, right), dot(dir, localUp)) / max(radius, 1e-5);
	float r2 = dot(uv, uv);
	float limb = sqrt(max(0.0, 1.0 - r2));
	// phase 0 is full, phase 1 is new; the terminator crosses the disc linearly.
	float phase = clamp(uMoonParams.y, 0.0, 1.0);
	float terminator = 2.0 * phase - 1.0;
	float lit = smoothstep(terminator - 0.08, terminator + 0.08, uv.x);

	vec3 surface;
	if (uNightExtra.y > 0.5)
	{
		// Treat the disc as a small sphere and map its normal into the equirectangular
		// JPEG. The texture is a photographic albedo, so convert sRGB to linear light.
		vec3 normal = normalize(vec3(uv, limb));
		vec2 celestial = vec2(
			atan(normal.x, normal.z) / (2.0 * PI) + 0.5,
			asin(clamp(normal.y, -1.0, 1.0)) / PI + 0.5);
		surface = pow(texture(uMoonTexture, celestial).rgb, vec3(2.2));
		surface *= vec3(1.06, 1.02, 0.96);
	}
	else
	{
		float maria = smoothstep(0.36, 0.72, MoonNoise(uv * 2.4 + vec2(11.0, 7.0)));
		surface = mix(vec3(1.0, 0.985, 0.94), vec3(0.49, 0.52, 0.58), maria * 0.65);
	}
	return surface * mix(0.35, 1.0, limb) * lit;
}

vec3 SampleSkyLut(vec3 dir, vec3 sunDir)
{
	float elevation = asin(clamp(dir.y, -1.0, 1.0));
	float azimuth = atan(dir.z, dir.x) - atan(sunDir.z, sunDir.x);
	azimuth = mod(azimuth + PI, 2.0 * PI) - PI;
	float q = azimuth / PI;
	float u = sign(q) * sqrt(abs(q)) * 0.5 + 0.5;
	float e = clamp(elevation / HALF_PI, -1.0, 1.0);
	float v = clamp(sign(e) * sqrt(abs(e)) * 0.5 + 0.5, 0.0, 1.0);
	return mix(
		texture(uSkyLut, vec3(u, v, uSlices.x)).rgb,
		texture(uSkyLut, vec3(u, v, uSlices.y)).rgb,
		uSlices.z);
}

/// Height fog for the sky pass. The inscattering colour is the atmosphere at the horizon,
/// which is what UE's atmospheric-fog support does: the fog is lit by the sky, so a view ray
/// and the terrain below it converge instead of meeting at a hard line.
float HeightFogOpticalDepth(vec3 dir, float distance)
{
	float start = min(uHeightFog.w, distance);
	float t = max(distance - start, 0.0);
	if (dir.y < -1e-4)
	{
		t = min(t, max(uHeightFog.z, 0.0) / -dir.y);
	}
	float density = max(uHeightFog.x, 0.0) * exp(-max(uHeightFog.z, 0.0) / max(uHeightFog.y, 1.0));
	if (abs(dir.y) < 1e-4)
	{
		return density * t;
	}
	float optical = density * uHeightFog.y / dir.y *
		(1.0 - exp(-dir.y * t / max(uHeightFog.y, 1.0)));
	return max(optical, 0.0);
}

/// Daylight contribution to height fog. UE keeps the fog at night, but the sun-driven
/// directional inscattering disappears when the light is below the horizon. The fallback
/// range is used until the host uploads the two GLUI tunings.
float FogDaylight(vec3 sunDir)
{
	float start = uNightExtra.z;
	float end = uNightExtra.w;
	if (end <= start)
	{
		start = -0.0872; // -5 degrees
		end = 0.0349;    // +2 degrees
	}
	return smoothstep(start, end, sunDir.y);
}

vec3 HeightFogInscatter(vec3 dir, vec3 sunDir)
{
	// Upward rays must keep their real elevation. Clamping them to the horizon made
	// thick height fog paint the whole upper sky with the bright low-sun LUT colour.
	vec3 fogDir = normalize(vec3(dir.x, dir.y >= 0.0 ? dir.y : 0.02, dir.z));
	vec3 horizon = SampleSkyLut(fogDir, sunDir);
	vec3 sky = horizon / (1.0 + horizon / max(uSkyDetail.w, 1.0));
	float daylight = FogDaylight(sunDir);
	float up = clamp(fogDir.y, 0.0, 1.0);
	vec3 nightSky = mix(vec3(0.060, 0.075, 0.130), vec3(0.018, 0.032, 0.080),
		smoothstep(0.0, 0.75, up)) * uSkyTuning.x;
	nightSky += vec3(0.045, 0.020, 0.010) * uNightExtra.x * exp(-up * 12.0);
	// Blend on sun visibility, not astronomical night. At -5 degrees the fog must already
	// be night-lit even though the upper sky can still show twilight.
	sky = mix(nightSky, sky, daylight);
	vec3 transmittance = max(uSunTransmittance.rgb, vec3(1e-5));
	float luminance = max(dot(transmittance, vec3(0.2126, 0.7152, 0.0722)), 1e-5);
	vec3 sunTint = min(transmittance / luminance, vec3(2.5));
	float glow = pow(max(dot(dir, sunDir), 0.0), uHeightFogSun.x) * uHeightFogSun.y * daylight;
	return sky * uHeightFogSun.z + sunTint * glow;
}

void main()
{
	vec3 dir = normalize(vDirection);
	vec3 sunDir = normalize(uSunDir.xyz);
	float sunAngle = uSunDir.w;

	vec3 radiance = SampleSkyLut(dir, sunDir);

	// Soft shoulder on the top end. ACES pushes bright, desaturated values toward
	// yellow-green, and the noon horizon is the brightest, most desaturated part of the sky,
	// which is what made it look dirty. Compressing here keeps the hue neutral without
	// touching the mid tones. Applied before the sun disc so the disc is not clipped.
	radiance = radiance / (1.0 + radiance / max(uSkyDetail.w, 1.0));

	// Night: the LUT ends at astronomical twilight. Below it the sky is replaced by a
	// gradient, a faint Milky Way band, layered stars and an optional moon. Values are
	// deliberately above the tone LUT's first texel; the old 0.0012 base was crushed to
	// black by ACES and was the reason the night sky looked empty.
	float night = 1.0 - smoothstep(uNightTuning.z, uNightTuning.y, sunDir.y);
	if (night > 0.0)
	{
		float up = clamp(dir.y, 0.0, 1.0);
		vec3 horizon = vec3(0.060, 0.075, 0.130);
		vec3 zenith = vec3(0.018, 0.032, 0.080);
		vec3 nightSky = mix(horizon, zenith, smoothstep(0.0, 0.75, up));
		// Residual low-altitude glow keeps twilight from snapping to flat blue.
		nightSky += vec3(0.045, 0.020, 0.010) * uNightExtra.x *
			exp(-up * 12.0) * (1.0 - night * 0.35);
		nightSky *= uSkyTuning.x;

		float galaxy = MilkyWayBand(dir) * max(uSkyTuning.w, 0.0);
		nightSky += vec3(0.030, 0.027, 0.050) * galaxy;

		vec2 starCoord = StarProjection(dir);
		float coverage = uNightTuning.w * (1.0 + 1.4 * galaxy);
		vec3 stars = StableStars(starCoord, coverage);
		stars += StableStars(starCoord * 0.41 + vec2(17.0, 9.0), coverage * 0.35) * 0.8;
		nightSky += stars * uSkyTuning.y * smoothstep(-0.02, 0.12, dir.y);

		vec3 moonDir = normalize(uMoonDir.xyz);
		float moonRadius = max(uMoonDir.w * 0.5, 1e-5);
		float moonAngle = 2.0 * atan(length(dir - moonDir), length(dir + moonDir));
		float aboveHorizon = smoothstep(-0.01, 0.03, dir.y);
		float moonAbove = smoothstep(-0.03, 0.04, moonDir.y);
		if (uMoonParams.w > 0.5 && moonAngle < moonRadius * 8.0)
		{
			float disc = 1.0 - smoothstep(moonRadius * 0.97, moonRadius * 1.03, moonAngle);
			vec3 surface = MoonDisc(dir, moonDir, starCoord, moonRadius);
			vec3 moonLight = vec3(1.0, 0.97, 0.90) * surface * disc * uMoonParams.x * 6.0;
			float halo = exp(-moonAngle / max(moonRadius * 3.0, 1e-4)) * uMoonParams.z;
			moonLight += vec3(0.30, 0.36, 0.48) * halo * uMoonParams.x;
			nightSky += moonLight * aboveHorizon * moonAbove;
		}

		radiance = mix(radiance, nightSky, night);
	}

	// Height fog. For upward rays integrate a long path; for downward rays stop at the
	// nominal ground. Same lighting as the geometry pass, so the horizon boundary dissolves.
	if (uHeightFogSun.w > 0.5)
	{
		float fogDistance = dir.y < -1e-4
			? max(uHeightFog.z, 0.0) / -dir.y
			: 20000.0;
		float fogDepth = HeightFogOpticalDepth(dir, fogDistance);
		float fogFactor = 1.0 - exp(-fogDepth);
		radiance = mix(radiance, HeightFogInscatter(dir, sunDir), fogFactor);
	}

	// Sun disc: half a degree is too small to survive baking into the LUT.
	if (sunAngle > 0.0)
	{
		float a = 2.0 * atan(length(dir - sunDir), length(dir + sunDir));
		if (a < sunAngle * 0.5)
		{
			float f = a / (sunAngle * 0.5);
			float limb = 1.0 - clamp(uNightTuning.x, 0.0, 1.0) * (1.0 - sqrt(max(0.0, 1.0 - f * f)));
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
			radiance += vec3(1.0, 0.98, 0.94) * limb * sunTint * aboveHorizon * sunVisible * uSkyTuning.z;
		}
	}

	// SDR has no compositor tone map: one precomputed LUT fetch does the display
	// transform. Internal HDR leaves the radiance linear for the compositor pass.
	vec3 toneUv = clamp(log2(1.0 + max(radiance * uToneMap.w, vec3(0.0))) / 9.9657843, 0.0, 1.0);
	fragColor = vec4(uToneMap.z > 0.5 ? texture(uToneMapLut, toneUv).rgb : radiance, 1.0);
}
