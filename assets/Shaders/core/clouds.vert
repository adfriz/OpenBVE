#version 410 core
precision highp float;

// Full-screen triangle generated from gl_VertexID. The view ray is reconstructed with
// the same matrices the sky dome uses, so the cloud buffer lines up pixel for pixel.

out vec2 vUv;
out vec3 vDirection;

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

void main()
{
	vec2 p = vec2(float((gl_VertexID << 1) & 2), float(gl_VertexID & 2));
	vUv = p;
	vec2 ndc = p * 2.0 - 1.0;
	vec4 viewRay = inverse(uProjection) * vec4(ndc, 1.0, 1.0);
	vec3 dirView = normalize(viewRay.xyz / viewRay.w);
	vDirection = normalize((inverse(uView) * vec4(dirView, 0.0)).xyz);
	gl_Position = vec4(ndc, 0.0, 1.0);
}
