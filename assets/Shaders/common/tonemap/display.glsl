// Display-space helpers shared by the post pass and the sky's self tone map.
//
// Deliberately free of uniforms: both callers keep their own parameter blocks, and
// the sky reads its operator from a UBO while the post pass uses plain uniforms.
//
// The baked operators (AgX, Filmic, ACES 1.3, ACES 2.0) are 3D LUTs generated from
// Blender's own OCIO config by tools/bake-tonemap-luts.py. They are sampled through
// ToneMapLutUv() and already contain the look, so the shader only applies exposure.
// PBR Neutral and Standard are closed form and are evaluated directly.

// Keep in sync with OpenBveApi.Graphics.ToneMappingOperator.
const int TONEMAP_ACES = 0;
const int TONEMAP_FILMIC = 1;
const int TONEMAP_AGX = 2;
const int TONEMAP_ACES2 = 3;
const int TONEMAP_PBR_NEUTRAL = 4;
const int TONEMAP_STANDARD = 5;

// Log2 shaper domain the LUTs were baked over. Must match the bake script.
const float TONEMAP_LOG_MIN = -12.0;
const float TONEMAP_LOG_MAX = 12.0;

/// Scene-linear to 0..1 LUT coordinate. Below the floor everything maps to black,
/// above the ceiling to the last slice, which is saturated white for every operator.
vec3 ToneMapLutUv(vec3 linear)
{
	vec3 c = max(linear, vec3(exp2(TONEMAP_LOG_MIN)));
	return clamp((log2(c) - TONEMAP_LOG_MIN) / (TONEMAP_LOG_MAX - TONEMAP_LOG_MIN), 0.0, 1.0);
}

/// The sRGB transfer function. The pipeline used to encode with a plain 2.2 power,
/// which is about two percent off in the shadows and is not what the LUTs were baked
/// against, so the whole display chain now uses the real curve.
vec3 EncodeSrgb(vec3 linear)
{
	vec3 c = clamp(linear, 0.0, 1.0);
	vec3 low = c * 12.92;
	vec3 high = 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055;
	return mix(low, high, step(vec3(0.0031308), c));
}

vec3 DecodeSrgb(vec3 encoded)
{
	vec3 c = clamp(encoded, 0.0, 1.0);
	vec3 low = c / 12.92;
	vec3 high = pow((c + 0.055) / 1.055, vec3(2.4));
	return mix(low, high, step(vec3(0.04045), c));
}

/// Khronos PBR Neutral, reference implementation. Linear in, display-linear out.
/// Fits inside the baked set's error budget (worst case 1.4/255 against Blender's
/// own PBR Neutral view transform), so it is cheaper and sharper to evaluate than
/// to resample: the curve's compression knee needs 57 steps before a LUT matches it.
vec3 ToneMapPbrNeutral(vec3 colour)
{
	const float startCompression = 0.8 - 0.04;
	const float desaturation = 0.15;

	float x = min(colour.r, min(colour.g, colour.b));
	float offset = x < 0.08 ? x - 6.25 * x * x : 0.04;
	colour -= offset;

	float peak = max(colour.r, max(colour.g, colour.b));
	if (peak < startCompression)
	{
		return colour;
	}

	const float d = 1.0 - startCompression;
	float newPeak = 1.0 - d * d / (peak + d - startCompression);
	colour *= newPeak / peak;

	float g = 1.0 - 1.0 / (desaturation * (peak - newPeak) + 1.0);
	return mix(colour, vec3(newPeak), g);
}

/// No curve at all: the display clips. Useful as a reference and for debugging.
vec3 ToneMapStandard(vec3 colour)
{
	return clamp(colour, 0.0, 1.0);
}

/// ACES RRT+ODT fit (Stephen Hill). Only used by the geometry shader when it has to
/// display-encode itself because the compositor is bypassed, and no LUT is bound there:
/// the default program already uses every texture unit it can afford, so it cannot take
/// a sampler3D. This is the same curve that path used before the LUTs existed.
vec3 ToneMapAcesFit(vec3 x)
{
	const mat3 acesInput = mat3(
		vec3(0.59719, 0.07600, 0.02840),
		vec3(0.35458, 0.90834, 0.13383),
		vec3(0.04823, 0.01566, 0.83777)
	);
	const mat3 acesOutput = mat3(
		vec3(1.60475, -0.10208, -0.00327),
		vec3(-0.53108, 1.10813, -0.07276),
		vec3(-0.07367, -0.00605, 1.07602)
	);
	vec3 c = acesInput * x;
	vec3 a = c * (c + 0.0245786) - 0.000090537;
	vec3 b = c * (0.983729 * c + 0.4329510) + 0.238081;
	return clamp(acesOutput * (a / b), 0.0, 1.0);
}

/// Entry point for the geometry shader when it has to display-encode itself because the
/// compositor is bypassed (no active pass, or the spatial upscaler is running). Lives here
/// rather than in tonemap.glsl on purpose: the default program is already at its texture
/// unit budget, so it must not pull in the display cube sampler.
vec3 PBR_Output(vec3 linear)
{
	return EncodeSrgb(ToneMapAcesFit(max(linear, vec3(0.0))));
}
