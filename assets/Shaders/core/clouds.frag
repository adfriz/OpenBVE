#version 410 core
precision highp float;

in vec2 vUv;
in vec3 vDirection;
out vec4 fragColor;

uniform sampler3D uShape;   // unit 8, baked Perlin-Worley volume
uniform sampler3D uDetail;  // unit 9, baked Worley detail volume
uniform sampler2D uWeather; // unit 10, coverage / type / precipitation
uniform sampler2D uBlue;    // unit 11, 4-phase interleaved pattern
uniform sampler2D uHistory; // unit 12, previous frame cloud buffer
uniform mat4 uPrevViewProj;
uniform vec3 uPrevCamera;
uniform int uFramePhase;
uniform float uHistoryValid;
uniform vec2 uInvResolution;
uniform vec3 uBoundsMin;
uniform vec3 uBoundsMax;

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
const int MAX_LIGHT_STEPS = 10;
const float MAX_CLOUD_DISTANCE = 35000.0;

float gCoverage;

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

/// Finite cloud container, following SebLague's rayBoxDst. An infinite slab clipped
/// at a fixed distance produces straight polygon edges when the camera tilts up.
/// Returns (distance to box, distance inside box).
vec2 RayBoxDst(vec3 ro, vec3 rd)
{
	vec3 safeDir = rd;
	safeDir.x = abs(safeDir.x) < 1e-6 ? (safeDir.x < 0.0 ? -1e-6 : 1e-6) : safeDir.x;
	safeDir.y = abs(safeDir.y) < 1e-6 ? (safeDir.y < 0.0 ? -1e-6 : 1e-6) : safeDir.y;
	safeDir.z = abs(safeDir.z) < 1e-6 ? (safeDir.z < 0.0 ? -1e-6 : 1e-6) : safeDir.z;
	vec3 invDir = 1.0 / safeDir;
	vec3 t0 = (uBoundsMin - ro) * invDir;
	vec3 t1 = (uBoundsMax - ro) * invDir;
	vec3 tmin = min(t0, t1);
	vec3 tmax = max(t0, t1);
	float entry = max(max(tmin.x, tmin.y), tmin.z);
	float exit = min(tmax.x, min(tmax.y, tmax.z));
	return vec2(max(entry, 0.0), max(exit - entry, 0.0));
}

/// Coverage is sampled once per ray; the height profile and weather type still vary
/// along the ray, so the deck breaks up instead of becoming a uniform shell.
float SampleDensity(vec3 position)
{
	vec3 wind = vec3(uVolWind.x, 0.0, uVolWind.y) * uVolWind.z;
	float tile = max(uVolShape.w, 500.0);
	vec3 shapeUv = (position + wind) / tile;
	vec4 shape = texture(uShape, shapeUv);
	vec4 detail = texture(uDetail, (position + wind * 1.7) / (tile * 0.18));

	// Canonical 128^3 RGBA shape layout: R = Perlin-Worley, G/B/A = three Worley
	// octaves. Weight them instead of remapping one channel against another with the
	// wrong sign, which saturated most of the volume to the same value.
	float shapeFBM = dot(shape, vec4(0.55, 0.25, 0.13, 0.07));

	float height = Saturate((position.y - uVolShape.x) / max(uVolShape.y - uVolShape.x, 1.0));
	float gradient = smoothstep(0.0, 0.12, height) * smoothstep(1.0, 0.55, height);
	gradient = mix(gradient * smoothstep(0.45, 0.05, height), gradient, gCoverage);

	float edgeDistance = min(min(position.x - uBoundsMin.x, uBoundsMax.x - position.x),
	                        min(position.z - uBoundsMin.z, uBoundsMax.z - position.z));
	float edgeWeight = smoothstep(0.0, 6000.0, edgeDistance);
	shapeFBM *= gradient * edgeWeight;

	// Weather coverage is a subtractive threshold, not a multiplier on the whole deck.
	// This is what opens clear gaps instead of tinting one solid slab.
	float threshold = mix(0.18, 0.48, 1.0 - gCoverage);
	shapeFBM = Saturate(shapeFBM - threshold);
	if (shapeFBM <= 0.0)
	{
		return 0.0;
	}

	// Canonical 32^3 RGB detail layout: three Worley octaves. Detail erodes only the
	// soft edges of the shape, weighted by (1 - shape)^3, as in SebLague and Nubis.
	float detailFBM = dot(detail.rgb, vec3(0.625, 0.25, 0.125));
	float oneMinusShape = 1.0 - shapeFBM;
	float erosion = (1.0 - detailFBM) * oneMinusShape * oneMinusShape * oneMinusShape * 0.55;
	float density = Saturate(shapeFBM - erosion);

	return density * max(uVolShape.z, 0.0) * 0.20;
}

float LightTransmittance(vec3 position, vec3 sunDir)
{
	float opticalDepth = 0.0;
	float lightInside = RayBoxDst(position, sunDir).y;
	float stepSize = max(lightInside, 1.0) / float(max(uVolParams.w, 1));
	for (int i = 0; i < MAX_LIGHT_STEPS; i++)
	{
		if (i >= uVolParams.w)
		{
			break;
		}
		vec3 samplePos = position + sunDir * (float(i) + 0.5) * stepSize;
		opticalDepth += SampleDensity(samplePos) * stepSize;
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
	vec4 pattern = texture(uBlue, gl_FragCoord.xy * (1.0 / 64.0));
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
	vec2 boxHit = RayBoxDst(camera, dir);
	float tNear = boxHit.x;
	float tFar = boxHit.x + boxHit.y;
	if (boxHit.y <= 0.0 || tFar <= tNear)
	{
		fragColor = vec4(0.0);
		return;
	}

	vec3 sunDir = normalize(uSunDir.xyz);
	vec3 moonDir = normalize(uMoonDir.xyz);
	vec3 sunTint = max(uSunTransmittance.rgb, vec3(1e-5));
	sunTint = min(sunTint / max(dot(sunTint, vec3(0.2126, 0.7152, 0.0722)), 1e-5), vec3(4.0));
	float night = 1.0 - smoothstep(uNightTuning.z, uNightTuning.y, sunDir.y);

	vec3 weatherUv = vec3(camera.x + dir.x * 12000.0, 0.0, camera.z + dir.z * 12000.0);
	weatherUv = (weatherUv + vec3(uVolWind.x, 0.0, uVolWind.y) * uVolWind.z * 0.02) / (uVolShape.w * 2.0);
	gCoverage = clamp(uVolParams.x * mix(0.7, 1.3, texture(uWeather, weatherUv.xz).r), 0.0, 1.0);

	int steps = clamp(int(uVolParams.z + 0.5), 8, MAX_STEPS);
	float stepSize = (tFar - tNear) / float(steps);
	float jitter = pattern.g;
	float transmittance = 1.0;
	vec3 scattering = vec3(0.0);
	float cosTheta = dot(dir, sunDir);
	float phaseWeight = max(HenyeyGreenstein(cosTheta, 0.65),
	                        HenyeyGreenstein(cosTheta, 0.98) * uVolLook.x * 3.0);

	for (int i = 0; i < MAX_STEPS; i++)
	{
		if (i >= steps)
		{
			break;
		}
		float t = tNear + (float(i) + jitter) * stepSize;
		vec3 samplePos = camera + dir * t;
		float density = SampleDensity(samplePos);
		if (density <= 0.001)
		{
			continue;
		}

		float sigma = density * stepSize;
		float light = LightTransmittance(samplePos, sunDir);
		float powder = 2.0 * exp(-sigma) * (1.0 - exp(-2.0 * sigma));
		light *= mix(1.0, powder, uCloudsSun.x);

		float height = Saturate((samplePos.y - baseHeight) / max(topHeight - baseHeight, 1.0));
		// Keep ambient above the old dark-sheet range but below sky radiance, so a
		// correctly shaped deck reads as cloud rather than white paint.
		vec3 ambient = mix(vec3(1.40, 1.55, 1.75), vec3(2.10, 2.05, 1.95), height) * uVolLook.y;
		vec3 direct = sunTint * light * phaseWeight * mix(1.0, 0.18, night);
		vec3 moon = vec3(0.55, 0.62, 0.78) * uCloudsCamera.w * 0.04 *
			Saturate(dot(dir, moonDir)) * uMoonParams.w;
		vec3 luminance = direct + ambient * mix(1.0, 0.22, night) + moon;

		float nextTransmittance = exp(-min(sigma, 12.0));
		scattering += transmittance * (1.0 - nextTransmittance) * luminance;
		transmittance *= nextTransmittance;
		if (transmittance < 0.01)
		{
			break;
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
