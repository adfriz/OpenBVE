#version 410 core
precision highp float;

in vec3 vDirection;
in vec2 vCloudUv;
out vec4 fragColor;

uniform sampler2DArray uSkyLut;
uniform sampler3D uToneMapLut;
uniform sampler2D uMoonTexture; // equirectangular lunar albedo, unit 14
uniform sampler2D uGalaxyTexture; // downscaled NASA Milky Way panorama, unit 13
uniform sampler2D uCloudTexture; // seamless RGBA cloud noise, unit 12
uniform sampler2D uVolCloudResult; // half-res volumetric cloud buffer, unit 11

// Shared with the post pass: the same LUT shaper and the same sRGB encode, so the
// self tone map path cannot drift away from the compositor's.
#include "tonemap/display.glsl"

layout(std140) uniform uSkyParams
{
	mat4 uProjection;
	mat4 uView;
	vec4 uSunDir;  // xyz direction, w angular diameter
	vec4 uSlices;  // slice0, slice1, blend, camera height above fog origin
	vec4 uToneMap; // operator, baked LUT available, selfToneMap flag, exposure
	vec4 uSunTransmittance; // rgb extinction toward the sun, w unused
	vec4 uHeightFog; // density, scale height, fog origin height, start distance
	vec4 uHeightFogSun; // glow exponent, glow strength, inscatter contribution, enabled
	vec4 uSkyTuning; // night sky, stars, sun disc brightness, unused
	vec4 uHemisphereTuning; // sky gain, ground gain, bias, enabled
	vec4 uSkyDetail; // aerial enable, aerial strength, aerial start, sky shoulder
	vec4 uNightTuning; // sun limb darkening, night fade start, night fade end, star density
	vec4 uMoonDir; // xyz direction, w angular diameter
	vec4 uMoonParams; // brightness, phase, glow, enabled
	vec4 uNightExtra; // horizon glow, moon texture, fog fade start, fog fade end
	vec4 uNightAtmosphere; // airglow strength, Milky Way pole azimuth, Milky Way pole elevation, Milky Way width
	vec4 uClouds; // mode, coverage, opacity, softness
	vec4 uCloudsSun; // sun shadow, brightness, fade distance, elapsed seconds
	vec4 uCloudsMotion; // altitude, scale, speed, direction
	vec4 uCloudsCamera; // camera x and z in renderer space, parallax thickness, moonlight
	vec4 uCloudsSecond; // high layer enabled, altitude, scale, coverage
	vec4 uCloudsThird; // high layer opacity, speed, direction, unused
	vec4 uVolShape; // base height, top height, density, weather tile size
	vec4 uVolWind; // wind x, wind z, elapsed seconds, unused
	vec4 uVolParams; // coverage, opacity, view steps, light steps
	vec4 uVolLook; // silver, ambient tint, anisotropy, unused
	vec4 uVolCamera; // camera x, camera y, camera z, volumetric enabled
	vec4 uCirrus; // cirrus enabled, scale, speed, direction
	vec4 uVolHighShape; // base height, top height, density, coverage
	vec4 uVolHighLook; // weather scale, type bias, opacity, coverage bias
};

// Shared exponential height-fog integral. Kept inline in every pass that uses it so a
// missing embedded include cannot silently kill shader initialization. uHeightFog.z is the
// fog origin height; the camera height above that origin is carried in uSlices.w.
const float HEIGHT_FOG_MAX_RAY_LENGTH = 20000.0;

float HeightFogOpticalDepth(vec3 dir, float distance)
{
	float start = min(uHeightFog.w, distance);
	float rayLength = max(distance - start, 0.0);
	if (rayLength <= 0.0)
	{
		return 0.0;
	}

	float skyHeight = max(uSlices.w, 0.0);
	float scaleHeight = max(uHeightFog.y, 1.0);
	if (dir.y < -1e-4)
	{
		rayLength = min(rayLength, skyHeight / -dir.y);
	}
	if (rayLength <= 0.0)
	{
		return 0.0;
	}

	float density = max(uHeightFog.x, 0.0) * exp(-skyHeight / scaleHeight);
	if (abs(dir.y) < 1e-4)
	{
		return density * rayLength;
	}

	float falloff = dir.y / scaleHeight;
	return max(density * (1.0 - exp(-falloff * rayLength)) / falloff, 0.0);
}

float HeightFogFactor(vec3 dir, float distance)
{
	return 1.0 - exp(-min(HeightFogOpticalDepth(dir, distance), 20.0));
}

float HeightFogSkyRayLength(vec3 dir)
{
	if (dir.y < -1e-4)
	{
		return min(HEIGHT_FOG_MAX_RAY_LENGTH, max(uSlices.w, 0.0) / -dir.y);
	}
	return HEIGHT_FOG_MAX_RAY_LENGTH;
}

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
// One sparse layer of sub-cell points. The old implementation interpolated a whole
// cell, which made every star a soft multi-pixel blob. Here the hash picks a point
// inside each cell and a fwidth-based radius keeps the core near one screen pixel.
vec3 StarLayer(vec2 coord, float coverage, float size, float gain)
{
	vec2 base = floor(coord);
	vec2 f = fract(coord);
	float pixel = clamp(max(fwidth(coord.x), fwidth(coord.y)), 0.05, 2.0);
	float radius = max(size, pixel * 0.75);
	vec3 acc = vec3(0.0);
	for (int y = -1; y <= 1; y++)
	{
		for (int x = -1; x <= 1; x++)
		{
			vec2 offset = vec2(float(x), float(y));
			vec4 h = Hash42(base + offset);
			float present = smoothstep(1.0 - coverage, 1.0, h.x);
			if (present <= 0.0) continue;
			vec2 centre = offset + vec2(0.15 + 0.7 * h.y, 0.15 + 0.7 * h.z);
			vec2 d = f - centre;
			float core = exp(-dot(d, d) / (radius * radius));
			float brightness = pow(fract(h.w * 13.71 + h.y * 7.13), 5.0);
			float temperature = fract(h.w * 3.77 + h.z * 9.31);
			acc += StarColour(mix(4500.0, 8500.0, temperature)) * present * brightness * core * gain;
		}
	}
	return acc;
}

vec2 StarProjection(vec3 dir)
{
	// Stereographic-style mapping with a hemisphere offset: no texture, no polar pinch.
	vec2 p = dir.xy / max(abs(dir.z) + length(dir.xy), 1e-4);
	return (p + 19.37 * sign(dir.z)) * 1400.0;
}

vec3 MilkyWayBand(vec3 dir)
{
	// The survey is a full-sky equirectangular map, not a band strip: its galactic plane
	// is a great circle tilted about 63 degrees, so sampling it with the old orthographic
	// flat-band coordinates cut that arch with horizontal scan lines and painted the same
	// band several times over. Rotate into the survey's own frame first, then convert to
	// longitude/latitude. The only singularity is at the galactic poles, well outside the
	// band and faded out by bandFade.
	float poleElevation = uNightAtmosphere.z;
	float poleAzimuth = uNightAtmosphere.y;
	vec3 pole = vec3(cos(poleElevation) * cos(poleAzimuth), sin(poleElevation),
		cos(poleElevation) * sin(poleAzimuth));

	vec3 upReference = abs(pole.z) > 0.95 ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 0.0, 1.0);
	vec3 along = normalize(cross(pole, upReference));
	vec3 acrossAxis = normalize(cross(pole, along));
	float alongCoord = dot(dir, along);
	float acrossCoord = dot(dir, acrossAxis);
	float heightCoord = dot(dir, pole);

	// North galactic pole in the survey frame: RA 192.86 deg, Dec +27.13 deg, with the
	// survey's longitude running opposite to RA (lon = 360 - RA).
	const vec3 SurveyPole = vec3(-0.8677, 0.4560, 0.1981);
	vec3 surveyRef = abs(SurveyPole.z) > 0.95 ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 0.0, 1.0);
	vec3 surveyAlong = normalize(cross(SurveyPole, surveyRef));
	vec3 surveyAcross = normalize(cross(SurveyPole, surveyAlong));
	vec3 surveyDir = normalize(surveyAlong * alongCoord + surveyAcross * acrossCoord +
		SurveyPole * heightCoord);
	float longitude = atan(surveyDir.z, surveyDir.x);
	float latitude = asin(clamp(surveyDir.y, -1.0, 1.0));
	vec2 uv = vec2(longitude / (2.0 * PI) + 0.5, 0.5 - latitude / PI);

	// Force a blurrier mip level so small survey details stay smooth.
	vec3 galaxy = textureLod(uGalaxyTexture, uv, 1.5).rgb;
	// sRGB to linear. A steeper curve keeps bright cores from washing out the sky.
	galaxy = pow(galaxy, vec3(2.6));
	// The survey has strong colour contrast; real night vision reads mostly neutral.
	float luminance = dot(galaxy, vec3(0.2126, 0.7152, 0.0722));
	galaxy = mix(vec3(luminance), galaxy, 0.40);
	float bandWidth = max(uNightAtmosphere.w, 0.1);
	float bandFade = 1.0 - smoothstep(0.0, bandWidth * 0.5, abs(heightCoord));
	return galaxy * vec3(1.02, 0.98, 1.06) * 4.00 * bandFade;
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
	// Phase 0 is full, 1 is new. The terminator is the projected great circle where
	// dot(surfaceNormal, lightDirection) = 0. For a light direction in the x-z plane
	// that gives x = -cot(phaseAngle) * z, so it is an ellipse except at first quarter,
	// where it becomes the familiar straight line. The old linear x = 2*phase - 1
	// put a ruler-straight edge through every phase, which looked like a hard cut.
	float phaseAngle = clamp(uMoonParams.y, 0.0, 1.0) * PI;
	float cotAngle = cos(phaseAngle) / max(sin(phaseAngle), 1e-3);
	cotAngle = clamp(cotAngle, -8.0, 8.0);
	float terminator = -cotAngle * limb;
	// Small lunar-relief roughness breaks up the edge. Wider at the limb keeps the
	// terminator from becoming a knife edge where the sphere curves away.
	float roughness = (MoonNoise(uv * 18.0 + vec2(5.0, 13.0)) - 0.5) * 0.035;
	float terminatorWidth = 0.075 + 0.025 * (1.0 - limb);
	float lit = smoothstep(terminator - terminatorWidth + roughness,
		terminator + terminatorWidth + roughness, uv.x);
	// A trace of earthshine keeps the unlit limb from reading as a hard black cutout.
	lit = mix(0.015, 1.0, lit);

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

vec3 SampleSkyLutRaw(vec3 dir, vec3 sunDir)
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

vec3 SampleSkyLut(vec3 dir, vec3 sunDir)
{
	vec3 sky = SampleSkyLutRaw(dir, sunDir);
	float elevation = asin(clamp(dir.y, -1.0, 1.0));
	if (elevation >= 0.0)
	{
		return sky;
	}
	// The bake clips downward rays at the ground. An observer 100 m up sees the path
	// length fall from about 28 km at -0.2 degrees to 10 km at -0.55 degrees, so the
	// stored radiance jumps over a fraction of a degree and reads as a hard seam when
	// no terrain covers it. Blend only the first two degrees below the horizon back
	// toward the horizon colour; deeper down the sky stays dark and lets the terrain
	// own the frame.
	float fade = smoothstep(-0.035, 0.0, elevation);
	vec3 horizonDir = normalize(vec3(dir.x, 0.002, dir.z));
	return mix(sky, SampleSkyLutRaw(horizonDir, sunDir), fade * 0.8);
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
	vec3 sky = uSkyDetail.w > 0.0 ? horizon / (1.0 + horizon / uSkyDetail.w) : horizon;
	float daylight = FogDaylight(sunDir);
	float up = clamp(fogDir.y, 0.0, 1.0);
	vec3 nightSky = mix(vec3(0.055, 0.066, 0.090), vec3(0.030, 0.037, 0.055),
		smoothstep(0.0, 0.75, up));
	nightSky += vec3(0.022, 0.027, 0.040) * uNightAtmosphere.x;
	nightSky += vec3(0.045, 0.020, 0.010) * uNightExtra.x * exp(-up * 12.0);
	nightSky *= uSkyTuning.x;
	// Blend on sun visibility, not astronomical night. At -5 degrees the fog must already
	// be night-lit even though the upper sky can still show twilight.
	sky = mix(nightSky, sky, daylight);
	vec3 transmittance = max(uSunTransmittance.rgb, vec3(1e-5));
	float luminance = max(dot(transmittance, vec3(0.2126, 0.7152, 0.0722)), 1e-5);
	vec3 sunTint = min(transmittance / luminance, vec3(2.5));
	float glow = pow(max(dot(dir, sunDir), 0.0), uHeightFogSun.x) * uHeightFogSun.y * daylight;
	return sky * uHeightFogSun.z + sunTint * glow;
}

/// Everything cloud-related that depends only on uniforms. Computing it once for the
/// whole stack matters: the sky LUT lookup was previously repeated for every layer,
/// and it is two 3D texture fetches plus a full atan/asin projection each time.
struct CloudLight
{
	vec3 lightDir;
	vec2 flatLight;
	vec3 lightColour;
	vec3 shade0;
	vec3 shade1;
	vec3 shade2;
};

CloudLight PrepareCloudLight(vec3 sunDir, float night)
{
	CloudLight l;
	l.lightDir = night > 0.5 ? normalize(uMoonDir.xyz) : sunDir;
	vec2 groundDir = sunDir.xz;
	float groundLength = length(groundDir);
	l.flatLight = groundLength > 1e-4 ? groundDir / groundLength : vec2(1.0, 0.0);

	// The disc keeps its brightness and only changes colour, so the layer does the
	// same: normalise the extinction and let the hue carry the sunset.
	vec3 transmittance = max(uSunTransmittance.rgb, vec3(1e-5));
	float luminance = max(dot(transmittance, vec3(0.2126, 0.7152, 0.0722)), 1e-5);
	vec3 sunColour = min(transmittance / luminance, vec3(3.0));
	// The moon is a very dim source compared with the sun: the disc is bright, the light
	// it casts is not. Scaling by the moonlight slider and the phase keeps a full moon
	// readable without turning the deck into a daylight cloud at midnight.
	float moonLight = max(uCloudsCamera.w, 0.0);
	float moonPhase = pow(1.0 - clamp(uMoonParams.y, 0.0, 1.0), 2.0);
	vec3 moonColour = vec3(0.62, 0.70, 0.92) * (0.06 * moonLight * moonPhase);
	l.lightColour = mix(sunColour, moonColour, night);

	// Lit from above by the sky, so sample the zenith rather than the view direction.
	// Below astronomical twilight the LUT is out of range, so use the night gradient
	// and skip the lookup entirely. Night is a uniform, so the whole draw takes the
	// same side of the branch and nothing diverges.
	vec3 nightAmbient = vec3(0.030, 0.037, 0.055) * (1.0 + uNightAtmosphere.x) * uSkyTuning.x;
	vec3 ambient = nightAmbient;
	if (night < 0.999)
	{
		vec3 dayAmbient = SampleSkyLut(vec3(0.0, 1.0, 0.0), sunDir) * 0.35;
		ambient = mix(dayAmbient, nightAmbient, night);
	}
	// Desaturate toward the light's own luminance rather than toward white. A normalised
	// sunset transmittance is a deep orange, and mixing toward white brightened it, which
	// at night turned a 0.05 moonlight into a 0.47 cloud.
	float lightLuminance = dot(l.lightColour, vec3(0.2126, 0.7152, 0.0722));
	vec3 litTint = mix(l.lightColour, vec3(lightLuminance), 0.45);
	l.shade0 = mix(ambient, litTint, 0.30);
	l.shade1 = mix(ambient, litTint, 0.70);
	l.shade2 = litTint;
	return l;
}

/// One 2D cloud layer. The view ray is intersected with a plane at the layer altitude
/// and the hit point drives a seamless noise texture. A dome-only projection would be
/// marginally cheaper, but it would not parallax as the camera moves along a route, and
/// the intersection is a single divide.
/// Returns premultiplied colour: rgb already scaled by alpha.
vec4 CloudLayer(vec3 dir, float altitude, float scale, float coverage, float opacity,
	float speed, float direction, CloudLight light)
{
	if (coverage <= 0.0 || opacity <= 0.0) return vec4(0.0);

	// Two distances. The fade needs the true plane distance so repetition still dies
	// before the horizon, but the sampling must not use it: a plane projection scales
	// with 1/dir.y, which at 10 degrees elevation magnifies the noise tenfold and smears
	// the clouds into horizontal taffy. 1/sqrt(dir.y) is a compressed dome projection,
	// 3x less stretch at that elevation, and it keeps the shapes round.
	float planeDistance = max(altitude, 1.0) / max(dir.y, 0.004);
	float sampleDistance = max(altitude, 1.0) * inversesqrt(max(dir.y, 0.004));

	// Fade the layer out well before the tiling becomes visible. Without this the
	// horizon shows a hard band where the texture repeats at grazing angles.
	float fade = 1.0;
	if (uCloudsSun.z > 0.0)
	{
		fade = 1.0 - smoothstep(uCloudsSun.z * 0.75, uCloudsSun.z * 1.25, planeDistance);
		if (fade <= 0.0) return vec4(0.0);
	}

	// The eye position is passed in the UBO rather than extracted from uView. OpenBVE
	// uses a row-vector convention, so the row-major upload lands in std140 as the
	// correct column-vector matrix and uView[3].xyz is the translation; extracting it
	// would work. Two floats in the block are simply cheaper and unambiguous.
	vec2 hit = uCloudsCamera.xy + dir.xz * sampleDistance;

	vec2 wind = vec2(cos(direction), sin(direction)) * speed * uCloudsSun.w;
	float invScale = 1.0 / max(scale, 100.0);
	// Do not wrap this UV. The octave lookup below uses 2.91x, so wrapping the base
	// coordinate still produces a discontinuity at every tile edge. Long-route float
	// precision is less visible than the seams, so keep the original continuous UV.
	vec2 uv = (hit + wind) * invScale;

	// One fetch supplies the height and the mid-frequency deck. The G channel is a
	// separate FBM of comparable frequency to the old 1.73x R fetch, so the second
	// deck stays decorrelated without paying for another lookup.
	vec4 base = texture(uCloudTexture, uv);
	float height = base.r;

	// Parallax: offset the lookup along the view ray by a sampled height, then resample
	// at the shifted position. One tap buys the layer visible thickness, so it stops
	// reading as a decal painted on a plane.
	vec2 shifted = uv + dir.xz * (height * uCloudsCamera.z * invScale);

	float cut = 1.0 - clamp(coverage, 0.0, 1.0);
	float fuzz = max(uClouds.w, 0.005);

	// The finest deck keeps its own fetch at a higher scale. Lower-deck bleeding into
	// the one above is what creates a layered interior instead of flat puffs.
	float n2 = texture(uCloudTexture, shifted * 2.91 + vec2(0.73, 0.55)).r;

	// Erode the threshold instead of cutting the smooth field on a clean level set. A
	// plain threshold traces the noise's own contour, and on a sparse deck that contour
	// is a handful of slabs with a straight rim, because the texture's brightest texels
	// are clipped flat at 1.0. Displacing the cut by a second field breaks that rim into
	// billows. The displacement is mostly the mid deck's own frequency with a little of
	// the fine deck on top, so it reads as soft edges rather than grain; one shared
	// offset keeps the three decks coherent so no second contour appears inside the
	// silhouette.
	float warp = (base.g - 0.5) * 0.7 + (n2 - 0.5) * 0.3;
	float edge = cut + warp * fuzz * 1.2;

	float d0 = smoothstep(edge - fuzz, edge + fuzz, height);
	float d1 = smoothstep(edge - fuzz, edge + fuzz, base.g + d0 * 0.25);
	float d2 = smoothstep(edge - fuzz, edge + fuzz, n2 + d1 * 0.45);

	// Weighted, not summed. Summing three saturated thresholds clamps to 1 across most
	// of a cloud, which flattens the interior and leaves the coverage edge as a visible
	// contour line.
	float density = d0 * 0.58 + d1 * 0.28 + d2 * 0.14;
	density *= smoothstep(0.0, 0.05, dir.y);
	if (density <= 0.0) return vec4(0.0);

	// One tap toward the light, with the parallaxed height standing in for the near
	// sample. The old two-tap gradient was 0.07 of a tile apart; this keeps the same
	// offset and the same weights, minus one fetch.
	float lit = 1.0;
	if (uCloudsSun.x > 0.0)
	{
		float ahead = texture(uCloudTexture, shifted + light.flatLight * 0.07).r;
		float occlusion = clamp((ahead - height) * 1.8 + ahead * 0.3, 0.0, 1.0);
		lit = clamp(1.0 - occlusion * uCloudsSun.x, 0.0, 1.0);
	}

	// Vertical ramp by deck: the base sits in its own shadow, the top catches the sun.
	// Without this the layer is one flat value and reads as painted cotton wool.
	// A sparse deck is thin: nothing sits above it to shadow its own base, so it should
	// read as a lit puff rather than the underside of a lid. shade0 is that shadowed
	// underside, which is right for broken and overcast and wrong for clear, where it
	// turned a few small clouds into dim grey specks.
	vec3 deckBase = mix(light.shade1, light.shade0, clamp(coverage, 0.0, 1.0));
	float weightSum = max(d0 + d1 + d2, 1e-3);
	vec3 colour = (deckBase * d0 + light.shade1 * d1 + light.shade2 * d2) / weightSum;

	// Directional shading across the puff: the far side of a cloud is in its own
	// shadow even when the deck as a whole is lit.
	colour = mix(colour * 0.60, colour, lit);

	// Beer's law through the deck. Grazing rays pass through far more cloud than
	// vertical ones, so the layer darkens toward the horizon. This is what makes it
	// read as volume instead of a flat sheet, and it hides the tile edge.
	float grazing = exp(-2.2 * (1.0 - density * clamp(dir.y, 0.0, 1.0)));
	colour *= mix(0.40, 1.0, grazing);
	colour *= uCloudsSun.y;

	// Forward scatter: thin edges toward the light pick up a silver lining. Three
	// multiplies replace pow(x, 8.0) and avoid a transcendental per pixel.
	float f = max(dot(dir, light.lightDir), 0.0);
	float f2 = f * f;
	float f4 = f2 * f2;
	colour += light.lightColour * (f4 * f4) * (1.0 - density) * 0.6;

	float alpha = clamp(density * opacity * fade, 0.0, 1.0);
	return vec4(colour * alpha, alpha);
}

/// The 2D cloud stack. The low layer is evaluated first so an opaque deck can skip
/// the high layer entirely. Compositing is premultiplied "low over high", which does
/// not depend on the order the two layers were evaluated in.
vec4 Clouds2D(vec3 dir, vec3 sunDir, float night)
{
	if (uClouds.x < 0.5) return vec4(0.0);
	// Below the horizon there is no plane to hit, and the projection explodes as the
	// ray approaches it. The layers stop a little above the horizon line instead.
	if (dir.y <= 0.003) return vec4(0.0);

	CloudLight light = PrepareCloudLight(sunDir, night);
	vec4 low = CloudLayer(dir, uCloudsMotion.x, uCloudsMotion.y, uClouds.y, uClouds.z,
		uCloudsMotion.z, uCloudsMotion.w, light);
	if (low.a >= 0.999 || uCloudsSecond.x < 0.5) return low;

	vec4 high = CloudLayer(dir, uCloudsSecond.y, uCloudsSecond.z, uCloudsSecond.w,
		uCloudsThird.x, uCloudsThird.y, uCloudsThird.z, light);
	return low + high * (1.0 - low.a);
}

/// Samples the half-resolution prepass. The buffer is written in renderer screen space,
/// so gl_FragCoord is the only lookup needed; inverse viewport size rides in the UBO.
vec4 VolumetricClouds()
{
	if (uVolCamera.w < 0.5) return vec4(0.0);
	// Read the actual target size. The old inverse-viewport uniform could be zero on
	// startup or after a resize, which silently disabled the whole volumetric path.
	ivec2 cloudSize = textureSize(uVolCloudResult, 0);
	if (cloudSize.x <= 0 || cloudSize.y <= 0) return vec4(0.0);
	// The quad coordinate is resolution independent, so it stays correct whatever size
	// the scene target happens to be. Dividing gl_FragCoord by the buffer size instead
	// ran 0..2 and clamped everything past the halfway point onto the last texel row and
	// column, which showed up as a hard vertical seam down the middle of the screen.
	vec2 uv = clamp(vCloudUv, vec2(0.0), vec2(1.0));
	// The prepass is half resolution. A fixed cross filter smoothed blocky edges but
	// left per-step stipple on thin wisps. An alpha-guided 3x3 keeps neighbours with
	// similar opacity, so it removes single-pixel speckle without blurring silhouettes.
	ivec2 p = clamp(ivec2(uv * vec2(cloudSize)), ivec2(0), cloudSize - 1);
	vec4 centre = texelFetch(uVolCloudResult, p, 0);
	vec4 sum = centre * 4.0;
	float weightSum = 4.0;
	for (int y = -1; y <= 1; y++)
	{
		for (int x = -1; x <= 1; x++)
		{
			if (x == 0 && y == 0) continue;
			vec4 sampleCloud = texelFetch(uVolCloudResult, p + ivec2(x, y), 0);
			float alphaDiff = abs(centre.a - sampleCloud.a);
			float weight = exp(-alphaDiff * 12.0) * ((x == 0 || y == 0) ? 2.0 : 1.0);
			sum += sampleCloud * weight;
			weightSum += weight;
		}
	}
	// The prepass now uses a finite, camera-centred box with edge falloff, so no
	// additional screen-space fade is needed here.
	return sum / weightSum;
}

/// A thin, fast cirrus deck projected on the sky plane. Shared by both cloud modes so
/// switching between 2D and volumetric cumulus does not remove the high haze.
vec4 CirrusLayer(vec3 dir, vec3 sunDir, float night)
{
	if (uCirrus.x < 0.5 || dir.y <= 0.02) return vec4(0.0);
	vec2 coords = dir.xz / dir.y;
	vec2 drift = vec2(cos(uCirrus.w), sin(uCirrus.w)) * uCirrus.z * uCloudsSun.w * 0.00005;
	vec2 uv = coords / max(uCirrus.y, 100.0) + drift;
	float base = texture(uCloudTexture, uv).r;
	float detail = texture(uCloudTexture, uv * 2.37 + vec2(0.31, 0.67)).r;
	float streak = smoothstep(0.58, 0.82, base * 0.72 + detail * 0.28);
	float fade = smoothstep(0.02, 0.16, dir.y) * (1.0 - smoothstep(0.65, 1.0, dir.y));
	float alpha = streak * fade * max(uVolLook.w, 0.0);
	if (alpha <= 0.0) return vec4(0.0);
	vec3 colour = mix(vec3(0.58, 0.64, 0.74), vec3(0.95, 0.94, 0.90), base);
	colour *= 0.45 + 0.55 * max(dot(dir, sunDir), 0.0);
	colour *= mix(1.0, 0.28, night);
	return vec4(colour * alpha, alpha);
}

void main()
{
	vec3 dir = normalize(vDirection);
	vec3 sunDir = normalize(uSunDir.xyz);
	float sunAngle = uSunDir.w;

	vec3 radiance = SampleSkyLut(dir, sunDir);

	// Soft shoulder on the top end: Reinhard with white point K, so anything far below K is
	// left alone. The sky's own radiance peaks around 1.9 in this LUT (measured over all 18
	// elevation slices), so K only does anything in the range 0.3 to 3; the old 1..1000
	// slider spent its whole travel above the signal and looked dead. 0 disables it.
	// Applied before the sun disc so the disc is not clipped.
	if (uSkyDetail.w > 0.0)
	{
		radiance = radiance / (1.0 + radiance / uSkyDetail.w);
	}

	// Night: the LUT ends at astronomical twilight. Below it the sky is replaced by a
	// gradient, a faint Milky Way band, layered stars and an optional moon. Values are
	// deliberately above the tone LUT's first texel; the old 0.0012 base was crushed to
	// black by ACES and was the reason the night sky looked empty.
	float night = 1.0 - smoothstep(uNightTuning.z, uNightTuning.y, sunDir.y);
	if (night > 0.0)
	{
		float up = clamp(dir.y, 0.0, 1.0);
		vec3 horizon = vec3(0.055, 0.066, 0.090);
		vec3 zenith = vec3(0.030, 0.037, 0.055);
		vec3 nightSky = mix(horizon, zenith, smoothstep(0.0, 0.75, up));
		// Residual low-altitude glow keeps twilight from snapping to flat blue.
		nightSky += vec3(0.022, 0.027, 0.040) * uNightAtmosphere.x;
		nightSky += vec3(0.045, 0.020, 0.010) * uNightExtra.x *
			exp(-up * 12.0) * (1.0 - night * 0.35);
		nightSky *= uSkyTuning.x;

		vec3 galaxy = MilkyWayBand(dir) * max(uSkyTuning.w, 0.0);
		nightSky += galaxy;

		vec2 starCoord = StarProjection(dir);
		// Photon-style coverage mapping: 0.05 * density of cells carry a star. Split into
		// three magnitude layers so there are many faint points and very few bright ones.
		float galaxyLight = max(max(galaxy.r, galaxy.g), galaxy.b);
		float coverage = uNightTuning.w * 0.05 * (1.0 + 0.6 * galaxyLight);
		vec3 stars = StarLayer(starCoord, coverage * 0.70, 0.035, 0.16);
		stars += StarLayer(starCoord * 0.71 + vec2(17.0, 9.0), coverage * 0.25, 0.055, 0.45);
		stars += StarLayer(starCoord * 0.43 + vec2(37.0, 23.0), coverage * 0.05, 0.080, 1.25);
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
			float haloRadius = max(moonRadius * 1.8, 1e-4);
			float haloFalloff = exp(-pow(moonAngle / haloRadius, 1.35));
			float halo = haloFalloff * uMoonParams.z;
			moonLight += vec3(0.30, 0.36, 0.48) * halo * uMoonParams.x;
			nightSky += moonLight * aboveHorizon * moonAbove;
		}

		radiance = mix(radiance, nightSky, night);
	}

	// Cloud layer. Composited before the height fog so the fog sits in front of the
	// clouds, which is the physical order: fog is between the camera and the layer.
	vec4 clouds = uVolCamera.w > 0.5 ? VolumetricClouds() : Clouds2D(dir, sunDir, night);
	vec4 cirrus = CirrusLayer(dir, sunDir, night);
	clouds = clouds + cirrus * (1.0 - clouds.a);
	// The sun disc is drawn after everything, but it is at infinity and therefore behind
	// the deck. Keep the transmittance so it can be occluded below.
	float cloudTransmittance = 1.0 - clouds.a;
	if (clouds.a > 0.0)
	{
		radiance = radiance * cloudTransmittance + clouds.rgb;
	}

	// Height fog. The shared integral clips downward rays at the same ground plane that
	// terrain uses and caps upward rays at a finite range. A sky pixel and a terrain pixel
	// looking along the same direction therefore receive the same fog opacity, which makes
	// the horizon dissolve instead of becoming a flat grey band with a hard lower edge.
	if (uHeightFogSun.w > 0.5)
	{
		float fogFactor = HeightFogFactor(dir, HeightFogSkyRayLength(dir));
		radiance = mix(radiance, HeightFogInscatter(dir, sunDir), fogFactor);
	}

	// Sun disc: half a degree is too small to survive baking into the LUT. The rim is
	// feathered over +/-10% of the radius instead of being a hard cut; that keeps the
	// edge from crawling when the disc is only a few pixels across.
	if (sunAngle > 0.0)
	{
		float discRadius = sunAngle * 0.5;
		float innerRadius = discRadius * 0.9;
		float outerRadius = discRadius * 1.1;
		float a = 2.0 * atan(length(dir - sunDir), length(dir + sunDir));
		if (a < outerRadius)
		{
			float f = clamp(a / discRadius, 0.0, 1.0);
			float limb = 1.0 - clamp(uNightTuning.x, 0.0, 1.0) * (1.0 - sqrt(max(0.0, 1.0 - f * f)));
			float discEdge = 1.0 - smoothstep(innerRadius, outerRadius, a);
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
			radiance += vec3(1.0, 0.98, 0.94) * limb * discEdge * sunTint * aboveHorizon * sunVisible *
				uSkyTuning.z * cloudTransmittance;
		}
	}

	// SDR has no compositor tone map: one precomputed LUT fetch does the display
	// transform. Internal HDR leaves the radiance linear for the compositor pass.
	vec3 displayColor = radiance;
	if (uToneMap.z > 0.5)
	{
		// The compositor is off, so this shader is the display transform. Same LUT and
		// the same operators as the post pass; encoded here because the target is 8-bit.
		vec3 exposed = max(radiance * uToneMap.w, vec3(0.0));
		int op = int(uToneMap.x + 0.5);
		vec3 mapped;
		if (uToneMap.y > 0.5)
		{
			mapped = texture(uToneMapLut, ToneMapLutUv(exposed)).rgb;
		}
		else if (op == TONEMAP_PBR_NEUTRAL)
		{
			mapped = ToneMapPbrNeutral(exposed);
		}
		else
		{
			mapped = ToneMapStandard(exposed);
		}
		displayColor = EncodeSrgb(mapped);
	}
	// One LSB of display-space dither breaks up the dark blue halo's 8-bit contours.
	displayColor += (Hash13(vec3(gl_FragCoord.xy, 0.0)) - 0.5) / 255.0;
	fragColor = vec4(displayColor, 1.0);
}
