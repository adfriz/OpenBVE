// Display transform for the shared sRGB framebuffer, included via
// `#include "tonemap/tonemap.glsl"`. GLSL has no preprocessor, so
// AbstractShader.ResolveIncludes expands this before compilation.
//
// Kept separate from the BRDF because it is not a lighting concern: every
// shading path that wants filmic output goes through ToneMapDisplay(), so
// swapping the operator (or adding a new one) means editing one file rather
// than every path that happens to tone map.

// Operators. Keep in sync with LibRender2.ToneMappingOperator / BaseOptions.
const int TONEMAP_ACES = 0;
const int TONEMAP_FILMIC = 1;
const int TONEMAP_AGX = 2;

// Look strength applied in log space around middle grey, as Blender's Filmic
// and AgX looks do. 1.0 is the default (no look), below 1 flattens contrast,
// above 1 deepens it.
uniform int uToneMapOperator;
uniform float uToneMapContrast;
uniform float uToneMapExposure;

/// Real ACES (Stephen Hill RRT+ODT fit, same as three.js ACESFilmicToneMapping
/// and the OCIO ACES output transform family): proper Academy transfer with
/// sRGB in/out matrices, NOT the washed-out Narkowicz approximation.
/// Exposure is 1.0.
vec3 PBR_ACES(vec3 x)
{
	const mat3 ACESInputMat = mat3(
		vec3(0.59719, 0.07600, 0.02840),
		vec3(0.35458, 0.90834, 0.13383),
		vec3(0.04823, 0.01566, 0.83777)
	);
	const mat3 ACESOutputMat = mat3(
		vec3(1.60475, -0.10208, -0.00327),
		vec3(-0.53108, 1.10813, -0.07276),
		vec3(-0.07367, -0.00605, 1.07602)
	);
	vec3 c = x;
	c = ACESInputMat * c;
	vec3 a = c * (c + 0.0245786) - 0.000090537;
	vec3 b = c * (0.983729 * c + 0.4329510) + 0.238081;
	c = a / b;
	c = ACESOutputMat * c;
	return clamp(c, 0.0, 1.0);
}

// Matrices for rec 2020 <> rec 709 colour space conversion.
// Matrix values are given in row-major form and transposed for GLSL.
const mat3 LINEAR_REC2020_TO_LINEAR_SRGB = mat3(
	vec3(1.6605, -0.1246, -0.0182),
	vec3(-0.5876, 1.1329, -0.1006),
	vec3(-0.0728, -0.0083, 1.1187)
);
const mat3 LINEAR_SRGB_TO_LINEAR_REC2020 = mat3(
	vec3(0.6274, 0.0691, 0.0164),
	vec3(0.3293, 0.9195, 0.0880),
	vec3(0.0433, 0.0113, 0.8956)
);

// iolite-engine.com/blog_posts/minimal_agx_implementation
vec3 AgXDefaultContrastApprox(vec3 x)
{
	vec3 x2 = x * x;
	vec3 x4 = x2 * x2;
	return + 15.5 * x4 * x2
		- 40.14 * x4 * x
		+ 31.96 * x4
		- 6.868 * x2 * x
		+ 0.4298 * x2
		+ 0.1191 * x
		- 0.00232;
}

/// Filmic toe-and-shoulder curve (Jim Hejl / Richard Burgess-Dawson, via
/// filmicworlds.com). Its classic form bakes gamma 2.2 into the curve; that
/// is left to ToneMapDisplay so every operator shares one display step.
vec3 ToneMapFilmic(vec3 x)
{
	vec3 c = max(vec3(0.0), x - 0.004);
	return clamp((c * (6.2 * c + 0.5)) / (c * (6.2 * c + 1.7) + 0.06), 0.0, 1.0);
}

/// AgX, based on Filament / Blender using Rec.2020 primaries
/// (github.com/google/filament/pull/7236). Input and output are linear-sRGB.
vec3 ToneMapAgX(vec3 x)
{
	const mat3 AgXInsetMatrix = mat3(
		vec3(0.856627153315983, 0.137318972929847, 0.11189821299995),
		vec3(0.0951212405381588, 0.761241990602591, 0.0767994186031903),
		vec3(0.0482516061458583, 0.101439036467562, 0.811302368396859)
	);
	const mat3 AgXOutsetMatrix = mat3(
		vec3(1.1271005818144368, -0.1413297634984383, -0.14132976349843826),
		vec3(-0.11060664309660323, 1.157823702216272, -0.11060664309660294),
		vec3(-0.016493938717834573, -0.016493938717834257, 1.2519364065950405)
	);
	const float AgxMinEv = -12.47393;
	const float AgxMaxEv = 4.026069;

	x = LINEAR_SRGB_TO_LINEAR_REC2020 * x;
	x = AgXInsetMatrix * x;
	x = max(x, vec3(1e-10));
	x = (log2(x) - AgxMinEv) / (AgxMaxEv - AgxMinEv);
	x = AgXDefaultContrastApprox(clamp(x, 0.0, 1.0));
	x = AgXOutsetMatrix * x;
	x = pow(max(vec3(0.0), x), vec3(2.2));
	x = LINEAR_REC2020_TO_LINEAR_SRGB * x;
	return clamp(x, 0.0, 1.0);
}

/// Scene-linear HDR -> display-linear LDR. Exposure and the contrast look are
/// applied before the operator so all three share the same pipeline.
vec3 ToneMap(vec3 linear, int op, float contrast, float exposure)
{
	vec3 x = max(linear * exposure, vec3(1e-6));
	// Contrast around middle grey in log space, like a Blender view look.
	x = vec3(0.18) * pow(x / 0.18, vec3(contrast));
	if (op == TONEMAP_AGX) return ToneMapAgX(x);
	if (op == TONEMAP_FILMIC) return ToneMapFilmic(x);
	return PBR_ACES(x);
}

/// Scene-linear to framebuffer: tone map, then the approx gamma 2.2 encode.
/// Web viewers render glTF in linear space with ACES tone mapping; we keep the
/// shared sRGB framebuffer and convert at the edges, so both steps belong
/// together and must not be applied independently.
vec3 ToneMapDisplay(vec3 linear, int op, float contrast, float exposure)
{
	return pow(clamp(ToneMap(linear, op, contrast, exposure), 0.0, 1.0), vec3(1.0 / 2.2));
}

/// Legacy entry point used by callers that have no operator selection yet.
vec3 PBR_Output(vec3 linear)
{
	return pow(clamp(PBR_ACES(linear), 0.0, 1.0), vec3(1.0 / 2.2));
}
