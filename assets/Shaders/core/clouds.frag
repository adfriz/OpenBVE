#version 410 core
precision highp float;

in vec2 vUv;
in vec3 vDirection;
out vec4 fragColor;

uniform sampler3D uShape;   // unit 0, baked Perlin-Worley + Worley octaves
uniform sampler3D uDetail;  // unit 1, baked Worley detail volume
uniform sampler2D uWeather; // unit 2, coverage / wetness / cloud type
uniform sampler2D uBlue;    // unit 3, 4-phase interleaved pattern
uniform sampler2D uHistory; // unit 4, previous frame cloud buffer
uniform mat4 uPrevViewProj;
uniform vec3 uPrevCamera;
uniform int uFramePhase;
uniform float uHistoryValid;
uniform vec2 uInvResolution;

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
	vec4 uNightAtmosphere; // airglow strength, Milky Way pole azimuth, elevation, width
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

const int MAX_STEPS = 96;
const int MAX_LIGHT_STEPS = 8;
// A 16 km cap cut the cloud deck off several degrees above the horizon: at a 2000 m
// base and a 5 degree view ray the slab entry is already 20 km away. Keep the march
// budget but let it reach the far slab, with a broad fade so there is no hard edge.
const float MAX_MARCH_DISTANCE = 80000.0;
const float FAR_FADE_START = 35000.0;
// 0.5 / Earth radius in metres. A straight tangent ray is higher above the curved
// ground than its renderer Y suggests; adding this keeps far slabs dipping toward
// the horizon instead of floating above it.
const float EARTH_CURVATURE = 7.848e-8;

/// Vertical extent of one noise feature as a fraction of the horizontal tile. The slab
/// is 2.5 km thick against a 3.5-4 km horizontal tile, so an isotropic mapping crosses
/// barely half a feature vertically and the deck becomes a horizontal slice through the
/// volume. That is the flat sheet. Compressing the vertical scale puts about three
/// features through the slab.
const float VerticalStretch = 0.21;

float Saturate(float x)
{
	return clamp(x, 0.0, 1.0);
}

float Remap(float x, float a, float b, float c, float d)
{
	float denom = b - a;
	if (abs(denom) < 1e-5)
	{
		return c;
	}
	return c + (d - c) * Saturate((x - a) / denom);
}

float HenyeyGreenstein(float cosTheta, float g)
{
	float g2 = g * g;
	return (1.0 - g2) / (12.566370614359172 * pow(max(1.0 + g2 - 2.0 * g * cosTheta, 1e-4), 1.5));
}

/// Vertical silhouette, selected by the cloud type stored in the weather map's blue
/// channel. A single hardcoded gradient makes stratus and cumulus produce the identical
/// slab, which is why every preset looked the same.
float HeightProfile(float h, float cloudType)
{
	// Stratus: narrow band, flat top and bottom.
	float stratus = smoothstep(0.0, 0.08, h) * (1.0 - smoothstep(0.30, 0.55, h));
	// Cumulus: flat base, rounded top that thins out.
	float cumulus = smoothstep(0.0, 0.10, h) * (1.0 - pow(smoothstep(0.45, 1.00, h), 1.6));
	// Cumulonimbus: tall column with an anvil flare near the top.
	float tower = smoothstep(0.0, 0.06, h) * (1.0 - smoothstep(0.80, 1.00, h));
	float anvil = smoothstep(0.62, 0.80, h) * (1.0 - smoothstep(0.88, 1.00, h));
	float cbn = max(tower, anvil * 1.1);

	float t = Saturate(cloudType);
	float low = mix(stratus, cumulus, Saturate(t * 2.0));
	return mix(low, cbn, Saturate((t - 0.5) * 2.0));
}

/// Mip level that matches the ray footprint. Sampling at level 0 everywhere made every
/// fetch an eight-texel read with no cache reuse, which is what dropped the frame rate,
/// and it aliased badly in the far field where a step is longer than a noise feature.
float ShapeLod(float stepLength, float tile)
{
	float texel = tile / 128.0;
	// Minus one level so the near field keeps its detail; the footprint is already
	// conservative because a step spans more than one texel by design.
	return clamp(log2(max(stepLength / texel, 1.0)) - 1.0, 0.0, 3.0);
}

float CurvedAltitude(vec3 position)
{
	vec2 horizontal = position.xz - uVolCamera.xz;
	return position.y + dot(horizontal, horizontal) * EARTH_CURVATURE;
}

/// One density evaluation: one 3D fetch and one 2D fetch. The same field drives both
/// slabs; the high slab gets a larger tile, a taller vertical profile and lower extinction,
/// which turns the same Perlin-Worley volume into sheet-like altocumulus instead of more
/// puffy cumulus. Erosion still comes from the shape volume's own Worley octaves.
float SampleDensity(vec3 position, float stepLength, bool erode,
	float baseHeight, float topHeight, float densityScale, float coverageInput,
	float tile, float typeBias, float coverageBias, float weatherSelect)
{
	tile = max(tile, 500.0);
	float span = max(topHeight - baseHeight, 1.0);
	float altitude = CurvedAltitude(position);
	vec3 wind = vec3(uVolWind.x, 0.0, uVolWind.y) * uVolWind.z;

	float lod = ShapeLod(stepLength, tile);

	// Weather LUT: R coverage, G wetness, B cloud type. The slider scales the map
	// rather than replacing it, so coverage breaks up spatially instead of uniformly.
	// The weather map is a macro field, not another copy of the shape tile. A 10 km
	// span repeated eight times across the 80 km march and made cloud banks recur.
	// 45 km or larger covers the visible dome and keeps fronts large and non-periodic.
	float weatherSpan = max(tile * 3.0, 45000.0);
	vec2 weatherUv = (position.xz + wind.xz * 0.02) / weatherSpan;
	vec3 weather = textureLod(uWeather, weatherUv, lod).rgb;
	// Vary the top height within the slab. A fixed span gives every region the same
	// flat ceiling; weather G makes some banks shallow and others tall, with no fetch.
	float localSpan = span * mix(0.60, 1.0, weather.g);
	float height = Saturate((altitude - baseHeight) / max(localSpan, 1.0));
	// Coverage must be strongly weather-driven. A narrow 0.60-1.40 spread left the
	// whole slab near the same occupancy, so the volume read as a uniform sprinkle.
	// Squaring the selected channel opens real clear regions and clustered decks.
	// The high slab uses wetness (G) instead of coverage (R), so its gaps do not line
	// up with the low slab's gaps.
	float weatherCoverage = mix(weather.r, weather.g, weatherSelect);
	float coverage = Saturate(coverageInput * (0.15 + 1.70 * weatherCoverage * weatherCoverage) + coverageBias);
	float profile = HeightProfile(height, Saturate(weather.b + typeBias));
	float viewDistance = length(position - uVolCamera.xyz);

	// Vertical shear stops the volume from repeating the same horizontal cross section
	// at each vertical wrap and reads as wind shear. A larger tile stretches the vertical
	// feature size, which is what makes the high slab flat.
	float vertical = (altitude - baseHeight) / (tile * VerticalStretch);
	vec3 shapeUv = vec3(
		(position.x + wind.x) / tile + vertical * 0.08,
		vertical,
		(position.z + wind.z) / tile + vertical * 0.05);
	// Domain warp is strongest at the cloud base, where SunshineClouds2 puts its curl,
	// and fades toward the top so silhouettes stay rounded instead of shredded. It also
	// grows with view distance to stop the baked volume from repeating at long range.
	// Weather G/B are already fetched; the long-period phase breaks the weather map's
	// own repeat without another texture fetch.
	float warp = smoothstep(6000.0, 26000.0, viewDistance)
		* mix(1.0, 0.35, height) * 0.85;
	// The analytic phase costs two transcendentals per sample. Near samples do not
	// need it, so keep them on the cheap weather-only path and spend it only where
	// the baked volume would otherwise repeat at distance.
	if (warp > 0.001)
	{
		vec2 farPhase = position.xz / (tile * 13.0);
		vec2 farWarp = vec2(
			sin(farPhase.x * 6.2831853 + farPhase.y * 2.3999632),
			cos(farPhase.y * 6.2831853 - farPhase.x * 1.6180340));
		shapeUv.xz += warp * ((weather.gb - 0.5) * 0.45 + farWarp * 0.45);
	}
	vec4 shape = textureLod(uShape, shapeUv, lod);

	float macro = shape.r * profile;
	float density = Saturate((macro - (1.0 - coverage)) / max(coverage, 0.02));

	// Far detail is smaller than a pixel. Fade erosion out instead of popping it off,
	// which keeps distant edges soft and removes a little ALU from every horizon ray.
	if (erode && density > 0.0)
	{
		float erodeWeight = 1.0 - smoothstep(6000.0, 14000.0, viewDistance);
		if (erodeWeight > 0.0)
		{
			float oneMinus = 1.0 - Saturate(macro);
			density = Saturate(density - shape.b * oneMinus * oneMinus * oneMinus * 0.35 * erodeWeight);
		}
	}

	return density * exp(-viewDistance / 70000.0) * max(densityScale, 0.0);
}

float LowDensity(vec3 position, float stepLength, bool erode)
{
	float altitude = CurvedAltitude(position);
	if (uVolShape.z <= 0.0 || altitude < uVolShape.x || altitude > uVolShape.y)
	{
		return 0.0;
	}
	return SampleDensity(position, stepLength, erode,
		uVolShape.x, uVolShape.y, uVolShape.z, uVolParams.x, uVolShape.w, 0.0, 0.0, 0.0);
}

float HighDensity(vec3 position, float stepLength, bool erode)
{
	float altitude = CurvedAltitude(position);
	if (uVolHighShape.z <= 0.0 || uVolHighLook.z <= 0.0 ||
		altitude < uVolHighShape.x || altitude > uVolHighShape.y)
	{
		return 0.0;
	}
	return SampleDensity(position, stepLength, erode,
		uVolHighShape.x, uVolHighShape.y, uVolHighShape.z * uVolHighLook.z,
		uVolHighShape.w, uVolHighLook.x, uVolHighLook.y, uVolHighLook.w, 1.0);
}

/// Cheap variant for the sun cone: no erosion.
float SampleDensityCheap(vec3 position, float stepLength)
{
	return LowDensity(position, stepLength, false) + HighDensity(position, stepLength, false);
}

float LightTransmittance(vec3 position, vec3 sunDir)
{
	int lightSteps = clamp(int(uVolParams.w + 0.5), 1, MAX_LIGHT_STEPS);
	// Local self-shadowing only. The full slab thickness made every sample optically
	// thick, so the light term was zero everywhere and the deck had no relief.
	float stepSize = clamp((uVolShape.y - uVolShape.x) / float(lightSteps), 50.0, 220.0);
	float opticalDepth = 0.0;
	for (int i = 0; i < MAX_LIGHT_STEPS; i++)
	{
		if (i >= lightSteps)
		{
			break;
		}
		vec3 samplePos = position + sunDir * (float(i) + 0.5) * stepSize;
		opticalDepth += SampleDensityCheap(samplePos, stepSize) * stepSize;
		// Past this depth the result is exp(-8) = 0.0003 either way.
		if (opticalDepth > 8.0)
		{
			return 0.0;
		}
	}
	return exp(-min(opticalDepth, 12.0));
}

/// Marches one height slab with its own step budget. Each slab gets its own near/far
/// interval, so the ray never spends samples crossing the empty gap between decks.
void MarchSlab(float tNear, float tFar, int count, bool high,
	vec3 camera, vec3 dir, vec3 sunDir, vec3 directScale, vec3 moonTerm,
	vec4 pattern, inout float transmittance, inout vec3 scattering)
{
	if (count <= 0 || tFar <= tNear || transmittance < 0.01)
	{
		return;
	}
	float marchEnd = min(tFar, MAX_MARCH_DISTANCE);
	float t0 = max(tNear, 50.0);
	if (t0 >= marchEnd)
	{
		return;
	}
	float ratio = pow(marchEnd / t0, 1.0 / float(count));
	float jitter = fract(pattern.g + float(uFramePhase) * 0.25);
	// Temporal accumulation is disabled, so a full-step blue-noise offset turns step
	// phase into visible salt-and-pepper on thin wisps. Keep the dither for ring
	// suppression but limit it to a quarter of a geometric step.
	float jitterPhase = 0.5 + (jitter - 0.5) * 0.25;
	float slabBase = high ? uVolHighShape.x : uVolShape.x;
	float slabTop = high ? uVolHighShape.y : uVolShape.y;
	bool sunContributes = dot(directScale, vec3(1.0)) > 0.02;

	// Trapezoidal integration. d1 is reused as the next d0, so this removes the
	// rectangle-rule terracing without adding a texture fetch per step. One pow
	// seeds the geometric sequence; the rest of the traversal is multiplies.
	float t = min(t0 * pow(ratio, jitterPhase), marchEnd);
	float prevLength = max(t * (ratio - 1.0), 1.0);
	vec3 prevPos = camera + dir * t;
	float prevFade = marchEnd > FAR_FADE_START ? 1.0 - smoothstep(FAR_FADE_START, marchEnd, t) : 1.0;
	float prevDensity = (high
		? HighDensity(prevPos, prevLength, true)
		: LowDensity(prevPos, prevLength, true)) * prevFade;

	for (int i = 0; i < MAX_STEPS; i++)
	{
		if (i >= count || t >= marchEnd)
		{
			break;
		}
		float nextT = min(t * ratio, marchEnd);
		float stepLength = max(nextT - t, 0.0);
		if (stepLength <= 0.0)
		{
			break;
		}
		vec3 nextPos = camera + dir * nextT;
		float nextFade = marchEnd > FAR_FADE_START ? 1.0 - smoothstep(FAR_FADE_START, marchEnd, nextT) : 1.0;
		float nextDensity = (high
			? HighDensity(nextPos, stepLength, true)
			: LowDensity(nextPos, stepLength, true)) * nextFade;
		float density = 0.5 * (prevDensity + nextDensity);
		float midDistance = t + 0.5 * stepLength;
		vec3 samplePos = camera + dir * midDistance;
		prevDensity = nextDensity;
		t = nextT;
		if (density <= 0.0)
		{
			continue;
		}

		float sigma = density * stepLength;
		float height = Saturate((CurvedAltitude(samplePos) - slabBase) / max(slabTop - slabBase, 1.0));
		// Samples that skip the sun cone still need a base-to-top gradient. Giving them
		// full light was the main reason undersides read as a flat grey sheet: the base
		// was as bright as the lit top even when no cone march ran.
		float light = sunContributes ? mix(0.30, 1.0, height) : 1.0;
		if (sunContributes && sigma > 0.10 && height > 0.05 && midDistance < 14000.0)
		{
			light = LightTransmittance(samplePos, sunDir);
			float powder = 2.0 * exp(-sigma) * (1.0 - exp(-2.0 * sigma));
			light *= mix(1.0, powder, uCloudsSun.x);
		}
		else if (sunContributes && midDistance >= 14000.0)
		{
			light = mix(0.35, 1.0, height);
		}

		// Strong vertical ambient gradient. The old range only spanned about 0.12 to
		// 0.20, which lifted cloud bases almost to the brightness of their tops. Bases
		// now sit in blue-grey shadow while tops keep a bright rim.
		vec3 ambient = mix(vec3(0.16, 0.22, 0.34), vec3(0.82, 0.86, 0.92), pow(height, 0.7))
			* (0.30 * uVolLook.y);
		vec3 luminance = directScale * light + ambient + moonTerm;

		float nextTransmittance = exp(-min(sigma, 12.0));
		scattering += transmittance * (1.0 - nextTransmittance) * luminance;
		transmittance *= nextTransmittance;
		if (transmittance < 0.01)
		{
			break;
		}
	}
}

vec2 Reproject(vec3 dir)
{
	vec4 world = vec4(uPrevCamera + dir * 20000.0, 1.0);
	vec4 clip = uPrevViewProj * world;
	if (clip.w <= 1e-4)
	{
		return vec2(-1.0);
	}
	return (clip.xy / clip.w) * 0.5 + 0.5;
}

void main()
{
	if (uVolCamera.w < 0.5)
	{
		fragColor = vec4(0.0);
		return;
	}

	// Reconstruct the view ray per fragment from the inverse matrices. Interpolating
	// a normalised direction across the full-screen triangle is not perspective exact
	// and produced straight polygon edges when the camera pitched up.
	vec2 ndc = gl_FragCoord.xy * uInvResolution * 2.0 - 1.0;
	vec4 viewRay = inverse(uProjection) * vec4(ndc, 1.0, 1.0);
	vec3 dirView = normalize(viewRay.xyz / viewRay.w);
	vec3 dir = normalize((inverse(uView) * vec4(dirView, 0.0)).xyz);
	vec3 camera = uVolCamera.xyz;
	vec4 pattern = textureLod(uBlue, gl_FragCoord.xy * (1.0 / 64.0), 0.0);
	int framePhase = clamp(int(floor(pattern.r * 4.0)), 0, 3);
	bool refresh = uHistoryValid < 0.5 || framePhase == uFramePhase;
	if (!refresh)
	{
		vec2 historyUv = Reproject(dir);
		if (historyUv.x >= 0.0 && historyUv.x <= 1.0 && historyUv.y >= 0.0 && historyUv.y <= 1.0)
		{
			fragColor = texture(uHistory, historyUv);
			return;
		}
	}

	if (dir.y <= 0.0)
	{
		fragColor = vec4(0.0);
		return;
	}
	// Infinite slabs in XZ. March each slab with its own budget: one combined interval
	// spent nearly every sample crossing the empty gap and left the high deck with one
	// or two samples at the far end. The low slab is nearer, so accumulate it first and
	// let its remaining transmittance attenuate the high slab.
	float lowNear = (uVolShape.x - camera.y) / dir.y;
	float lowFar = (uVolShape.y - camera.y) / dir.y;
	bool hasLow = lowFar > 0.0;
	bool hasHigh = uVolHighShape.z > 0.0 && uVolHighLook.z > 0.0;
	float highNear = 1e9;
	float highFar = 0.0;
	if (hasHigh)
	{
		highNear = (uVolHighShape.x - camera.y) / dir.y;
		highFar = (uVolHighShape.y - camera.y) / dir.y;
		hasHigh = highFar > 0.0;
	}
	if (!hasLow && !hasHigh)
	{
		fragColor = vec4(0.0);
		return;
	}

	vec3 sunDir = normalize(uSunDir.xyz);
	vec3 moonDir = normalize(uMoonDir.xyz);
	vec3 sunTint = max(uSunTransmittance.rgb, vec3(1e-5));
	sunTint = min(sunTint / max(dot(sunTint, vec3(0.2126, 0.7152, 0.0722)), 1e-5), vec3(4.0));
	float night = 1.0 - smoothstep(uNightTuning.z, uNightTuning.y, sunDir.y);

	int steps = clamp(int(uVolParams.z + 0.5), 8, MAX_STEPS);
	int lowSteps = steps;
	int highSteps = 0;
	if (hasLow && hasHigh)
	{
		highSteps = max(6, steps / 2);
		lowSteps = steps - highSteps;
	}
	else if (hasHigh)
	{
		highSteps = steps;
		lowSteps = 0;
	}

	float transmittance = 1.0;
	vec3 scattering = vec3(0.0);
	float cosTheta = dot(dir, sunDir);
	// Normalised so isotropic scattering is 1.0 rather than 0.08. The unnormalised
	// Henyey-Greenstein peak is 0.03 at 90 degrees, which made the sun term invisible
	// next to ambient.
	float phase = min(max(HenyeyGreenstein(cosTheta, 0.60),
	                      HenyeyGreenstein(cosTheta, 0.95) * uVolLook.x * 6.0) * 4.0 * 3.14159265, 4.0);
	// Scattering phase, sun tint, day/night fade and moon light are constant for the
	// whole ray. Computing them once here keeps them out of the per-sample loop.
	vec3 directScale = sunTint * phase * mix(1.0, 0.05, night);
	vec3 moonTerm = vec3(0.55, 0.62, 0.78) * uCloudsCamera.w * 0.02 *
		Saturate(dot(dir, moonDir)) * uMoonParams.w;

	MarchSlab(lowNear, lowFar, lowSteps, false, camera, dir, sunDir, directScale, moonTerm, pattern, transmittance, scattering);
	MarchSlab(highNear, highFar, highSteps, true, camera, dir, sunDir, directScale, moonTerm, pattern, transmittance, scattering);

	float opticalAlpha = 1.0 - transmittance;
	float alpha = Saturate(opticalAlpha * uVolParams.y);
	vec3 color = scattering / max(opticalAlpha, 1e-4) * max(uCloudsSun.y, 0.0);

	if (uHistoryValid > 0.5 && framePhase == uFramePhase)
	{
		vec2 historyUv = Reproject(dir);
		if (historyUv.x >= 0.0 && historyUv.x <= 1.0 && historyUv.y >= 0.0 && historyUv.y <= 1.0)
		{
			vec4 history = texture(uHistory, historyUv);
			vec3 premultiplied = color * alpha;
			fragColor = vec4(mix(history.rgb, premultiplied, 0.45), mix(history.a, alpha, 0.45));
			return;
		}
	}
	// sky.frag composites this buffer as premultiplied colour, same as the 2D deck.
	fragColor = vec4(color * alpha, alpha);
}
