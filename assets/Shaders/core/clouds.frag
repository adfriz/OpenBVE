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
	vec4 uVolReserved0;
	vec4 uVolReserved1;
};

const int MAX_STEPS = 96;
const int MAX_LIGHT_STEPS = 8;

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

/// One density evaluation: one 3D fetch and one 2D fetch. The detail volume is no longer
/// sampled per step; erosion comes from the shape volume's own Worley octaves, which is
/// the same information at a scale the march can actually resolve.
float SampleDensity(vec3 position, float stepLength, bool erode)
{
	float tile = max(uVolShape.w, 500.0);
	float span = max(uVolShape.y - uVolShape.x, 1.0);
	float height = Saturate((position.y - uVolShape.x) / span);
	vec3 wind = vec3(uVolWind.x, 0.0, uVolWind.y) * uVolWind.z;

	float lod = ShapeLod(stepLength, tile);

	// Weather LUT: R coverage, G wetness, B cloud type. The slider scales the map
	// rather than replacing it, so coverage breaks up spatially instead of uniformly.
	vec2 weatherUv = (position.xz + wind.xz * 0.02) / (tile * 2.0);
	vec3 weather = textureLod(uWeather, weatherUv, lod).rgb;
	float coverage = Saturate(uVolParams.x * (0.60 + 0.80 * weather.r));
	float profile = HeightProfile(height, weather.b);

	// Vertical shear. The horizontal sample position used to depend only on x and z, so
	// every vertical wrap of the volume returned the *same* horizontal cross section and
	// the identical cloud pattern reappeared one vertical tile higher: stacked slices.
	// At the default 12 km tile the vertical tile is 2520 m against a 2500 m slab, so the
	// wrap is gone anyway; a small shear keeps the field from aligning with the lattice
	// and reads as wind shear.
	float vertical = (position.y - uVolShape.x) / (tile * VerticalStretch);
	vec3 shapeUv = vec3(
		(position.x + wind.x) / tile + vertical * 0.08,
		vertical,
		(position.z + wind.z) / tile + vertical * 0.05);
	vec4 shape = textureLod(uShape, shapeUv, lod);

	// Coverage remap. The threshold sits at 1 - coverage over a field that is stretched
	// to 0..1 by percentile, so the slider's value is the fraction of the volume that
	// survives instead of an arbitrary offset that leaves 70% of it occupied.
	float macro = shape.r * profile;
	float density = Saturate((macro - (1.0 - coverage)) / max(coverage, 0.02));

	if (erode && density > 0.0)
	{
		// 8-cell octave: 437 m features. The 16-cell octave is 219 m, which a march step
		// of 200-800 m cannot resolve, so it only added speckle.
		float oneMinus = 1.0 - Saturate(macro);
		density = Saturate(density - shape.b * oneMinus * oneMinus * oneMinus * 0.35);
	}

	float viewDistance = length(position - uVolCamera.xyz);
	return density * exp(-viewDistance / 40000.0) * max(uVolShape.z, 0.0);
}

/// Cheap variant for the sun cone: no erosion, and the caller has already established
/// that this sample is inside a cloud, so the extra work buys nothing.
float SampleDensityCheap(vec3 position, float stepLength)
{
	return SampleDensity(position, stepLength, false);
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

	float baseHeight = uVolShape.x;
	float topHeight = uVolShape.y;
	if (dir.y <= 0.0)
	{
		fragColor = vec4(0.0);
		return;
	}
	// Infinite slab in XZ, not a shell or a box. The distance fade hides the far edge.
	float baseDistance = (baseHeight - camera.y) / dir.y;
	float topDistance = (topHeight - camera.y) / dir.y;
	float tNear = max(baseDistance, 0.0);
	float tFar = min(topDistance, 60000.0);
	if (tFar <= tNear)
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
	// Geometric stepping in log space over exactly [t0, marchEnd]. The previous version
	// multiplied the step by 1.13 per iteration and stopped when it ran out of steps, so
	// the last samples were 1.5 km apart against 875 m noise features: the far deck was
	// undersampled along the ray and smeared into horizontal streaks.
	float marchEnd = min(tFar, 16000.0);
	float t0 = max(tNear, 50.0);
	float ratio = pow(max(marchEnd, t0 + 1.0) / t0, 1.0 / float(steps));
	float jitter = fract(pattern.g + float(uFramePhase) * 0.25);

	float transmittance = 1.0;
	vec3 scattering = vec3(0.0);
	float cosTheta = dot(dir, sunDir);
	// Normalised so isotropic scattering is 1.0 rather than 0.08. The unnormalised
	// Henyey-Greenstein peak is 0.03 at 90 degrees, which made the sun term invisible
	// next to ambient.
	float phase = min(max(HenyeyGreenstein(cosTheta, 0.60),
	                      HenyeyGreenstein(cosTheta, 0.95) * uVolLook.x * 6.0) * 4.0 * 3.14159265, 4.0);

	for (int i = 0; i < MAX_STEPS; i++)
	{
		if (i >= steps)
		{
			break;
		}
		float t = t0 * pow(ratio, float(i) + jitter);
		float stepLength = t * (ratio - 1.0);
		if (t > marchEnd)
		{
			break;
		}
		vec3 samplePos = camera + dir * t;
		// Dissolve the far deck into haze. The fade start has to stay far out, otherwise
		// the deck stops well above the horizon and leaves a dead band of empty sky
		// between the cloud and the skyline.
		float fade = marchEnd > 11000.0 ? 1.0 - smoothstep(11000.0, marchEnd, t) : 1.0;
		float density = SampleDensity(samplePos, stepLength, true) * fade;
		if (density > 0.0)
		{
			float sigma = density * stepLength;
			// A thin sample cannot occlude the sun, so the light march would only
			// return 1.0 at the cost of several texture fetches.
			float light = sigma > 0.01 ? LightTransmittance(samplePos, sunDir) : 1.0;
			float powder = 2.0 * exp(-sigma) * (1.0 - exp(-2.0 * sigma));
			light *= mix(1.0, powder, uCloudsSun.x);

			float height = Saturate((samplePos.y - baseHeight) / max(topHeight - baseHeight, 1.0));
			// Ambient stays well under the sun term. At 0.48-0.76 it was twice the direct
			// term, so every sample came out the same brightness and the deck read as flat
			// white paint with no lit tops and no shaded undersides. Matched to the offline
			// simulator, which is where the shading was tuned.
			vec3 ambient = mix(vec3(0.42, 0.50, 0.62), vec3(0.72, 0.76, 0.82), height) * (0.28 * uVolLook.y);
			vec3 direct = sunTint * light * phase * mix(1.0, 0.05, night);
			vec3 moon = vec3(0.55, 0.62, 0.78) * uCloudsCamera.w * 0.02 *
				Saturate(dot(dir, moonDir)) * uMoonParams.w;
			vec3 luminance = direct + ambient + moon;

			float nextTransmittance = exp(-min(sigma, 12.0));
			scattering += transmittance * (1.0 - nextTransmittance) * luminance;
			transmittance *= nextTransmittance;
			if (transmittance < 0.02)
			{
				break;
			}
		}
	}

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
