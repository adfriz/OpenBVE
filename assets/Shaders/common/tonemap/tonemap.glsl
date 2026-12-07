// Display transform for the shared sRGB framebuffer. AbstractShader.ResolveIncludes
// expands the tonemap include directive before compilation; GLSL itself has no
// preprocessor.
//
// Kept separate from the BRDF because it is not a lighting concern: every
// shading path that wants display output goes through ToneMap(), so swapping
// the operator (or adding a new one) means editing one file rather than every
// path that happens to tone map.
//
// Operators are Blender's, baked from its OCIO config. The four that need a
// curve (AgX, Filmic, ACES 1.3, ACES 2.0) are 3D LUTs, one per operator and
// look; the look is inside the LUT, so nothing here applies contrast.
//
// Requires the display include to appear first in the shader that pulls this in.
// AbstractShader.ResolveIncludes is one level deep: it skips past the text it
// inserts, so a nested include in here would never be expanded.

uniform sampler3D uToneMapLut;
/// 1 when uToneMapLut holds the operator and look currently selected.
uniform int uToneMapUseLut;
uniform int uToneMapOperator;
uniform float uToneMapExposure;

/// Scene-linear HDR -> display-linear LDR, unencoded. Exposure is applied first
/// because it is a linear scale and therefore belongs before the shaper.
vec3 ToneMap(vec3 linear, int op, float exposure)
{
	vec3 x = max(linear * exposure, vec3(0.0));
	if (uToneMapUseLut == 1)
	{
		return texture(uToneMapLut, ToneMapLutUv(x)).rgb;
	}
	// No usable LUT: the operator either has no baked curve or the asset is missing.
	if (op == TONEMAP_PBR_NEUTRAL)
	{
		return ToneMapPbrNeutral(x);
	}
	return ToneMapStandard(x);
}

/// Scene-linear to framebuffer: tone map, then the sRGB encode.
vec3 ToneMapDisplay(vec3 linear, int op, float exposure)
{
	return EncodeSrgb(ToneMap(linear, op, exposure));
}

/// Entry point for shaders that tone map in-shader rather than through the post
/// pass. Follows the selected operator so the two paths cannot drift apart.
vec3 PBR_Output(vec3 linear)
{
	return EncodeSrgb(ToneMap(linear, uToneMapOperator, uToneMapExposure));
}
