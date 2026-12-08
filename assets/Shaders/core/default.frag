//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2024, Christopher Lees, S520, Aditiya Afrizal, The OpenBVE Project
//
//Redistribution and use in source and binary forms, with or without
//modification, are permitted provided that the following conditions are met:
//
//1. Redistributions of source code must retain the above copyright notice, this
//   list of conditions and the following disclaimer.
//2. Redistributions in binary form must reproduce the above copyright notice,
//   this list of conditions and the following disclaimer in the documentation
//   and/or other materials provided with the distribution.
//
//THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
//ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
//WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
//DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
//ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
//(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
//LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
//ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
//(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
//SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

#version 410 core
precision highp float;
in vec4 oViewPos;
in vec2 oUv;
in vec4 oColor;
in vec4 oLightResult;
// --- SHADOW MAPPING ---
uniform bool              uShadowEnabled;
uniform float             uShadowStrength;
uniform int               uShadowCascadeCount;
uniform bool              uShadowSmooth;
uniform float             uShadowFilterRadius;
// Angular diameter of the directional light source, in radians (0 = fixed texel radius).
uniform float             uShadowLightAngle;
// Shared with default.vert: same program uniforms, already filled by Shadows.Bind.
uniform float             uShadowTexelWorldSize0;
uniform float             uShadowTexelWorldSize1;
uniform float             uShadowTexelWorldSize2;
uniform float             uShadowTexelWorldSize3;

// All cascades live in one depth atlas; xy = tile origin, zw = tile size in atlas UV.
uniform sampler2DShadow   uShadowMap0;
uniform vec4              uShadowTileRect[4];
uniform vec2              uShadowTileTexelSize[4];

// GL 4.3 compute path: blurred raw caster depth, sampled with regular sampler2D.
uniform bool              uShadowFiltered;
uniform sampler2D         uShadowFilter0;
uniform sampler2D         uShadowFilter1;
uniform sampler2D         uShadowFilter2;
uniform sampler2D         uShadowFilter3;

uniform float             uShadowSplit0;      // Boundary where cascade 0 ends and 1 begins
uniform float             uShadowSplit1;      // Boundary where cascade 1 ends and 2 begins
uniform float             uShadowSplit2;      // Boundary where cascade 2 ends and 3 begins
uniform float             uShadowSplit3;      // Final shadow distance boundary

uniform float             uShadowBias0;
uniform float             uShadowBias1;
uniform float             uShadowBias2;
uniform float             uShadowBias3;

uniform float             uShadowNormalBias0;
uniform float             uShadowNormalBias1;
uniform float             uShadowNormalBias2;
uniform float             uShadowNormalBias3;

// 0 = this cascade's tile does not hold valid depth for the current frame (staggered
// cache update skipped it and its coverage margin expired, or it had no casters).
// The receiver then falls through to the next enabled, coarser cascade.
uniform int               uShadowCascadeEnabled[4];
// Scale of the receiver-plane depth bias. Geometrically exact, so it removes acne at
// grazing angles without the peter-panning a large constant bias would cause.
uniform float             uShadowReceiverBias;

uniform vec2              uAlphaTest;
uniform bool              uAlphaToCoverage;
// 1 = no compositor tone map (SDR / post FX off), so PBR must display-encode itself.
uniform int               uTonemapInShader;
uniform sampler2D uTexture;
uniform sampler2DArray uTextureArray;
uniform int uUseTextureArray;
uniform float uTextureLayer;

vec4 SampleAlbedo(vec2 uv)
{
	return uUseTextureArray != 0 ? texture(uTextureArray, vec3(uv, uTextureLayer)) : texture(uTexture, uv);
}

// --- PBR metallic-roughness (glTF and friends), GLSL 410 / macOS 4.1 safe ---
// BRDF after Filament (google/filament, Apache 2.0): GGX NDF + height-correlated
// Smith visibility (exact) + Schlick Fresnel. Nadrin/PBR (MIT, (c) Michal Siejak)
// as the original structural reference; split-sum env uses the Karis UE4
// analytic BRDF (no LUT texture) and a Filament quadratic LOD.
// Per-face PBR material, one std140 block. On GL 4.4+ this buffer is persistently
// mapped, so a face update is a memcpy. The two vec3s are padded to 16-byte offsets.
// The binding point is set from Shader.cs (uPBRMaterial -> 2).
layout(std140) uniform uPBRMaterial
{
	float uPbrMetallic;
	float uPbrRoughness;
	float uPbrNormalScale;
	float uPbrOcclusionStrength;
	float uPbrSpecular;       // KHR_materials_specular weight
	float uPbrTransmission;   // thin-glass factor
	float uPbrIor;            // KHR_materials_ior
	float uPbrMapMask;        // bit mask of present maps (integer stored as float)
	vec3  uPbrEmissive;       // linear emissive colour
	vec3  uPbrSpecularColor;  // linear F0, may exceed 1
};
uniform sampler2D uNormalMap;
uniform sampler2D uOcclusionMap;
uniform sampler2D uEmissiveMap;
uniform sampler2D uMetallicRoughnessMap; // ARM: R occlusion, G roughness, B metallic
uniform sampler2D uSpecularMap; // KHR_materials_specular: specular factor in alpha
uniform sampler2D uSpecularColorMap; // KHR_materials_specular: F0 color in sRGB RGB
// Image-based lighting: one shipped equirect HDR, mipmaps stand in for a prefilter.
// uHasEnv 0 = analytic sun only; 1 = analytic + env (split-sum with analytic BRDF).
uniform sampler2D uEnvMap;
uniform float     uEnvMaxLod;
uniform int       uHasEnv;
uniform vec3      uCameraWorldPos;

// Aerial perspective shares the sky pass's parameter block and baked sun-elevation table.
// Binding point 6 and texture unit 15 are assigned once by BaseRenderer.
layout(std140) uniform uSkyParams
{
	mat4 uProjection;
	mat4 uView;
	vec4 uSunDir;
	vec4 uSlices; // slice0, slice1, blend, camera height above fog origin
	vec4 uToneMap;
	vec4 uSunTransmittance;
	vec4 uHeightFog; // density, scale height, fog origin height, start distance
	vec4 uHeightFogSun; // glow exponent, glow strength, inscatter contribution, enabled
	vec4 uSkyTuning; // night sky, stars, sun disc brightness, unused
	vec4 uHemisphereTuning; // sky gain, ground gain, bias, enabled
	vec4 uSkyDetail; // aerial enable, aerial strength, aerial start, sky shoulder
	vec4 uNightTuning; // sun limb darkening, night fade start, night fade end, star density
	vec4 uMoonDir; // xyz direction, w angular diameter
	vec4 uMoonParams; // brightness, phase, glow, enabled
	vec4 uNightExtra; // horizon glow, moon texture, fog fade start, fog fade end
	vec4 uNightAtmosphere; // airglow strength, unused, unused, unused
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

uniform int uAerialEnabled;
uniform vec3 uAerialCameraPos;
uniform sampler2DArray uAerialSkyLut;

// Dynamic lights: one mat4 per light, view-space data from the CPU.
#define SCENE_LIGHT_COUNT 256
layout(std140) uniform uSceneLights
{
	mat4 sceneLights[SCENE_LIGHT_COUNT];
};
uniform int uSceneLightCount;

// Froxel light list: 16x9x16 grid, CPU/UBO on 4.1, compute/SSBO on 4.3+.
#define FROXEL_TILES_X 16
#define FROXEL_TILES_Y 9
#define FROXEL_SLICES 16
#define FROXEL_COUNT (FROXEL_TILES_X * FROXEL_TILES_Y * FROXEL_SLICES)
#if __VERSION__ >= 430
layout(std430, binding = 4) buffer uFroxelGrid
{
	uint froxelEntries[FROXEL_COUNT];
};
layout(std430, binding = 5) buffer uFroxelIndices
{
	uint froxelLightIndices[4096];
};
#else
layout(std140) uniform uFroxelGrid
{
	uint froxelEntries[FROXEL_COUNT];
};
layout(std140) uniform uFroxelIndices
{
	uint froxelLightIndices[4096];
};
#endif
uniform int uUseFroxels;
uniform vec2 uFroxelViewport;
uniform vec2 uFroxelDepthRange;

// Split-sum BRDF LUT: R = DFG1 (F0 scale), G = DFG2 (F90 scale).
uniform sampler2D uDfgLut;
uniform int uHasDfgLut;

// GGX-prefiltered cubemap; equirect HDR is the fallback.
uniform samplerCube uPrefilteredEnv;
uniform int uHasPrefilteredEnv;
uniform float uCubeMaxLod;

vec2 PBR_EnvUV(vec3 d);

vec3 SampleEnvironment(vec3 direction, float lod)
{
	if (uHasPrefilteredEnv != 0)
	{
		return textureLod(uPrefilteredEnv, direction, min(lod, uCubeMaxLod)).rgb;
	}
	return textureLod(uEnvMap, PBR_EnvUV(direction), lod).rgb;
}

struct Light
{
	vec3 position;
	vec3 ambient;
	vec3 diffuse;
	vec3 specular;
	vec4 lightModel;
};
uniform Light uLight;

// Inputs from vertex shader
in vec3  vNormal;
in vec3  vWorldPos;
in vec3  vWorldNormal;
in vec4  vPosLightSpace0;
in vec4  vPosLightSpace1;
in vec4  vPosLightSpace2;
in vec4  vPosLightSpace3;
uniform int uMaterialFlags;
uniform float uBrightness;
uniform float uOpacity;
uniform bool uIsFog;
uniform float uFogStart;
uniform float uFogEnd;
uniform vec3  uFogColor;
uniform float uFogDensity;
uniform bool uFogIsLinear;
out vec4 fragColor;

const float SHADOW_TWO_PI = 6.28318530718;
const float SHADOW_MIN_RADIUS = 0.5;
const float SHADOW_MAX_RADIUS = 3.0;
const float SHADOW_MIN_BLEND = 8.0;
const float SHADOW_MAX_BLEND = 40.0;
const float SHADOW_BLEND_FRACTION = 0.2;
const float SHADOW_BIAS_GUARD_TEXELS = 4.0;
const float SHADOW_BIAS_EPSILON = 0.00002;
// Ceiling for the receiver-plane term, in the same texel units as the guard above.
// Wide enough to cover the full kernel at a grazing sun angle, tight enough that a
// degenerate Jacobian can never darken the whole surface.
const float SHADOW_RECEIVER_GUARD_TEXELS = 32.0;
// Squared ceiling on |d(normalised light depth)/d(cascade UV)|. A real plane stays under 1.0.
const float SHADOW_RECEIVER_MAX_GRADIENT_SQ = 16.0;

// Interleaved Gradient Noise (Jimenez 2014) - per-pixel rotation without texture
float interleavedGradientNoise(vec2 p) {
    const vec3 magic = vec3(0.06711056, 0.00583715, 52.9829189);
    return fract(magic.z * fract(dot(p, magic.xy)));
}

// Precomputed Vogel disk (n=5): r=sqrt((i+0.5)/5), theta=i*GOLDEN_ANGLE.
// Saves 5x sqrt + 4x cos/sin per pixel vs computing per-tap; single
// rotation by phi (IGN) hides the sampling pattern.
const vec2 VOGEL_DISK_5[5] = vec2[5](
    vec2(0.31622777, 0.0),
    vec2(-0.40387357, 0.36998127),
    vec2(0.06181932, -0.70439930),
    vec2(0.50905647, 0.66397403),
    vec2(-0.93418124, -0.16524351)
);
vec2 vogelDiskSample(int i, float cosPhi, float sinPhi) {
    vec2 o = VOGEL_DISK_5[i];
    return vec2(o.x * cosPhi - o.y * sinPhi, o.x * sinPhi + o.y * cosPhi);
}

/// World units covered by one texel of the given cascade (shared with default.vert).
float GetShadowTexelWorldSize(int idx)
{
    if (idx == 0) return uShadowTexelWorldSize0;
    if (idx == 1) return uShadowTexelWorldSize1;
    if (idx == 2) return uShadowTexelWorldSize2;
    return uShadowTexelWorldSize3;
}

/// Receiver-plane depth gradient, in cascade UV units, from screen-space derivatives.
///
/// The depth stored in the shadow map is the light-space depth of the *blocker*; the
/// value we compare against is the light-space depth of the *receiver*. For a receiver
/// that is a plane, that depth varies linearly across the PCF kernel, so we can predict
/// it exactly at every tap instead of inflating the whole kernel by one constant.
/// This is what removes acne on ground planes at grazing sun angles without pushing
/// shadows off their casters (no peter-panning, no light leak on thin geometry).
///
/// Solved from the screen-space Jacobian of (u, v, z):
///   dz/dx = gx * du/dx + gy * dv/dx
///   dz/dy = gx * du/dy + gy * dv/dy
/// Inverting the 2x2 gives gx, gy. det collapses to 0 at silhouettes and where the
/// cascade projection degenerates, so we fall back to zero gradient there.
vec2 GetReceiverDepthGradient(vec3 projCoords)
{
    vec2 dz = vec2(dFdx(projCoords.z), dFdy(projCoords.z));
    vec2 du = vec2(dFdx(projCoords.x), dFdy(projCoords.x));
    vec2 dv = vec2(dFdx(projCoords.y), dFdy(projCoords.y));
    float det = du.x * dv.y - du.y * dv.x;
    if (abs(det) < 1e-12)
    {
        return vec2(0.0);
    }
    return vec2(dv.y * dz.x - dv.x * dz.y, du.x * dz.y - du.y * dz.x) / det;
}

/// Samples a single cascade using hardware PCF.
/// When uShadowSmooth is true: 5-tap Vogel disk + IGN rotation (soft, no banding).
/// Each tap is hardware PCF bilinear (2x2) -> 5 taps effectively cover a smooth disk.
/// When false: 4-tap tight grid (0.5 texel) for sharp, pixel-perfect shadows.
/// bias is ~1 texel of depth (auto per-cascade + user). normalBias is now Unity-style
/// texels (typ. 0.3-1.0); slope acne is mostly handled by the vertex normal offset,
/// so the depth-side slope term stays small to avoid peter-panning.
float GetCascadeShadowFactor(sampler2DShadow shadowMap, int idx, vec4 posLightSpace, float bias, float normalBias)
{
    vec3 projCoords = posLightSpace.xyz / posLightSpace.w;
    projCoords = projCoords * 0.5 + 0.5;

    // Out-of-bounds check (within the cascade, before atlas remapping)
    if (projCoords.x < 0.0 || projCoords.x > 1.0 ||
        projCoords.y < 0.0 || projCoords.y > 1.0 ||
        projCoords.z < 0.0 || projCoords.z > 1.0)
    {
        return 1.0;
    }

    // Remap the cascade's [0,1] coordinates into its tile in the shared atlas.
    // Every tap is clamped half a texel inside the tile so PCF never reads a neighbour cascade.
    vec4 tile = uShadowTileRect[idx];
    vec2 tileTexel = uShadowTileTexelSize[idx];
    vec2 tileMin = tile.xy + 0.5 * tileTexel;
    vec2 tileMax = tile.xy + tile.zw - 0.5 * tileTexel;
    vec2 atlasUV = clamp(tile.xy + projCoords.xy * tile.zw, tileMin, tileMax);

    // Slope-scaled Z-bias, deliberately small: 1 texel base + up to +1.5 texel at grazing.
    // Capped so a stale config can't push shadows off their caster.
    // Mesa-safe: a zero-length vNormal (uninitialized VAO normals) must not yield NaN.
    // Fall back to the light direction so the slope term is 0 and shadows stay attached.
    vec3 lightDir = uLight.position; // pre-normalized on CPU in SetLightPosition
    float nLen2 = dot(vNormal, vNormal);
    vec3 normal = nLen2 < 1e-10 ? lightDir : vNormal * inversesqrt(nLen2);
    float slope = clamp(1.0 - dot(normal, lightDir), 0.0, 1.0);
    float slopeScale = clamp(normalBias, 0.0, 1.5);
    float activeBias = bias * (1.0 + slope * slopeScale);

    vec2 texelSize = tileTexel;
    // Single clamp, reused for both depth guard and UV spread.
    // Soft kernel spreads taps in UV; depth only needs a small guard, not full scaling.
    // Sharp (0.5 texel) -> 1.0x, max 3.0 -> ~1.6x (was ~2.9x, caused detachment in soft mode).
    float radiusScaled = uShadowSmooth ? clamp(uShadowFilterRadius, SHADOW_MIN_RADIUS, SHADOW_MAX_RADIUS) : SHADOW_MIN_RADIUS;
    if (uShadowSmooth && uShadowLightAngle > 0.0)
    {
        // Blender-style angular size of the light source. Penumbra width in world
        // units grows with receiver distance; converting with this cascade's
        // world-per-texel keeps the *world* softness consistent across cascades.
        // Receiver depth is a cheap stand-in for blocker-receiver separation:
        // no blocker search and no extra texture taps.
        float penumbraWorld = abs(oViewPos.z) * uShadowLightAngle;
        radiusScaled = clamp(penumbraWorld / max(GetShadowTexelWorldSize(idx), 0.00001), SHADOW_MIN_RADIUS, SHADOW_MAX_RADIUS);
    }
    float biasedDepth = projCoords.z - activeBias * (1.0 + (radiusScaled - SHADOW_MIN_RADIUS) * 0.25);
    // Hard clamp: never push more than ~4 texels of depth + epsilon.
    biasedDepth = max(biasedDepth, projCoords.z - (bias * SHADOW_BIAS_GUARD_TEXELS + SHADOW_BIAS_EPSILON));

    // Receiver-plane bias, converted from cascade UV into atlas UV (the tile only covers
    // a fraction of the atlas).
    //
    // This term is SIGNED and that matters: it predicts where the receiving plane actually
    // sits at each tap, so half the kernel needs a shallower reference depth and half needs
    // a deeper one. Clamping it to >= 0 pushes the reference depth behind the surface for
    // the shallower half, which makes the ground shadow itself along with everything else.
    vec2 planeGradient = vec2(0.0);
    if (uShadowReceiverBias > 0.0)
    {
        planeGradient = GetReceiverDepthGradient(projCoords) / max(tile.zw, vec2(1e-6));
        // A plane cannot change normalised light depth faster than 1.0 per unit of cascade
        // UV without leaving the frustum, so anything well beyond that is a degenerate
        // Jacobian at a silhouette or a cascade edge. Drop it rather than trust it.
        if (dot(planeGradient, planeGradient) > SHADOW_RECEIVER_MAX_GRADIENT_SQ)
        {
            planeGradient = vec2(0.0);
        }
    }
    // Cap the correction at the depth span of the widest kernel (radiusScaled texels) at a
    // grazing 85 degrees: bias * radius * tan(85). radiusScaled <= 3, so 32 covers it.
    float planeLimit = bias * SHADOW_RECEIVER_GUARD_TEXELS + SHADOW_BIAS_EPSILON;

    if (uShadowSmooth) {
        // Smooth path: Vogel disk + IGN - rotated per-pixel to hide sampling pattern.
        // radius in texels: fixed radius when light angle is 0, otherwise derived
        // from the light's angular size in world units (see above).
        float phi = interleavedGradientNoise(gl_FragCoord.xy) * SHADOW_TWO_PI;
        float cosPhi = cos(phi);
        float sinPhi = sin(phi);
        float shadow = 0.0;
        // 5 taps, constant loop bounds -> driver will unroll; each tap is HW PCF bilinear.
        for (int i = 0; i < 5; ++i) {
            vec2 offset = vogelDiskSample(i, cosPhi, sinPhi) * texelSize * radiusScaled;
            float tapDepth = biasedDepth + clamp(uShadowReceiverBias * dot(planeGradient, offset), -planeLimit, planeLimit);
            shadow += texture(shadowMap, vec3(clamp(atlasUV + offset, tileMin, tileMax), tapDepth));
        }
        shadow *= 0.2;
        return shadow;
    } else {
        // Sharp path: tight 4-tap grid at 0.5 texels, hardware PCF per tap.
        float shadow = 0.0;
        vec2 o0 = vec2(-0.5, -0.5) * texelSize;
        vec2 o1 = vec2( 0.5, -0.5) * texelSize;
        vec2 o2 = vec2(-0.5,  0.5) * texelSize;
        vec2 o3 = vec2( 0.5,  0.5) * texelSize;
        shadow += texture(shadowMap, vec3(clamp(atlasUV + o0, tileMin, tileMax), biasedDepth + clamp(uShadowReceiverBias * dot(planeGradient, o0), -planeLimit, planeLimit)));
        shadow += texture(shadowMap, vec3(clamp(atlasUV + o1, tileMin, tileMax), biasedDepth + clamp(uShadowReceiverBias * dot(planeGradient, o1), -planeLimit, planeLimit)));
        shadow += texture(shadowMap, vec3(clamp(atlasUV + o2, tileMin, tileMax), biasedDepth + clamp(uShadowReceiverBias * dot(planeGradient, o2), -planeLimit, planeLimit)));
        shadow += texture(shadowMap, vec3(clamp(atlasUV + o3, tileMin, tileMax), biasedDepth + clamp(uShadowReceiverBias * dot(planeGradient, o3), -planeLimit, planeLimit)));
        shadow *= 0.25;
        return shadow;
    }
}

/// Reads one of the compute-blurred cascade depth textures.
float SampleFilteredDepth(int idx, vec2 uv)
{
    if (idx == 0) return texture(uShadowFilter0, uv).r;
    if (idx == 1) return texture(uShadowFilter1, uv).r;
    if (idx == 2) return texture(uShadowFilter2, uv).r;
    if (idx == 3) return texture(uShadowFilter3, uv).r;
    return 1.0;
}

/// Samples the GL 4.3 compute-blurred depth. The per-pixel bias (including the slope term)
/// is still applied here, so shadow acne handling stays identical to the 4.1 path.
/// Smooth mode uses the same Vogel disk as the hardware path; without it the single binary
/// compare of a pre-blurred depth map produced hard, blocky edges and ignored the UI setting.
float GetCascadeShadowFactorFiltered(int idx, vec4 posLightSpace, float bias, float normalBias)
{
    vec3 projCoords = posLightSpace.xyz / posLightSpace.w;
    projCoords = projCoords * 0.5 + 0.5;

    if (projCoords.x < 0.0 || projCoords.x > 1.0 ||
        projCoords.y < 0.0 || projCoords.y > 1.0 ||
        projCoords.z < 0.0 || projCoords.z > 1.0)
    {
        return 1.0;
    }

    vec3 lightDir = uLight.position;
    float nLen2 = dot(vNormal, vNormal);
    vec3 normal = nLen2 < 1e-10 ? lightDir : vNormal * inversesqrt(nLen2);
    float slope = clamp(1.0 - dot(normal, lightDir), 0.0, 1.0);
    float activeBias = bias * (1.0 + slope * clamp(normalBias, 0.0, 1.5));
    float biasedDepth = projCoords.z - activeBias;

    // PCF must filter the comparison results, never the depth values:
    //   average(d < z) != average(d) < z
    // The compute pass therefore copies raw caster depth (radius 0) and all filtering happens
    // here, after each individual depth test - the same rule the hardware 4.1 path follows.
    vec2 texelSize = 1.0 / vec2(textureSize(uShadowFilter0, 0));

    if (uShadowSmooth)
    {
        float radius = clamp(uShadowFilterRadius, SHADOW_MIN_RADIUS, SHADOW_MAX_RADIUS);
        float phi = interleavedGradientNoise(gl_FragCoord.xy) * SHADOW_TWO_PI;
        float cosPhi = cos(phi);
        float sinPhi = sin(phi);
        float shadow = 0.0;
        for (int i = 0; i < 5; ++i)
        {
            vec2 offset = vogelDiskSample(i, cosPhi, sinPhi) * texelSize * radius * 2.0;
            shadow += biasedDepth <= SampleFilteredDepth(idx, projCoords.xy + offset) ? 1.0 : 0.0;
        }
        return shadow * 0.2;
    }

    // Sharp path: tight 4-tap grid, identical to the hardware PCF path in GetCascadeShadowFactor.
    float shadow = 0.0;
    shadow += biasedDepth <= SampleFilteredDepth(idx, projCoords.xy + vec2(-0.5, -0.5) * texelSize) ? 1.0 : 0.0;
    shadow += biasedDepth <= SampleFilteredDepth(idx, projCoords.xy + vec2( 0.5, -0.5) * texelSize) ? 1.0 : 0.0;
    shadow += biasedDepth <= SampleFilteredDepth(idx, projCoords.xy + vec2(-0.5,  0.5) * texelSize) ? 1.0 : 0.0;
    shadow += biasedDepth <= SampleFilteredDepth(idx, projCoords.xy + vec2( 0.5,  0.5) * texelSize) ? 1.0 : 0.0;
    return shadow * 0.25;
}

/// Helper to sample a cascade by index.
float SampleCascadeByIndex(int idx)
{
    if (uShadowFiltered)
    {
        if (idx == 0) return GetCascadeShadowFactorFiltered(0, vPosLightSpace0, uShadowBias0, uShadowNormalBias0);
        if (idx == 1) return GetCascadeShadowFactorFiltered(1, vPosLightSpace1, uShadowBias1, uShadowNormalBias1);
        if (idx == 2) return GetCascadeShadowFactorFiltered(2, vPosLightSpace2, uShadowBias2, uShadowNormalBias2);
        if (idx == 3) return GetCascadeShadowFactorFiltered(3, vPosLightSpace3, uShadowBias3, uShadowNormalBias3);
        return 1.0;
    }
    if (idx == 0) return GetCascadeShadowFactor(uShadowMap0, 0, vPosLightSpace0, uShadowBias0, uShadowNormalBias0);
    if (idx == 1) return GetCascadeShadowFactor(uShadowMap0, 1, vPosLightSpace1, uShadowBias1, uShadowNormalBias1);
    if (idx == 2) return GetCascadeShadowFactor(uShadowMap0, 2, vPosLightSpace2, uShadowBias2, uShadowNormalBias2);
    if (idx == 3) return GetCascadeShadowFactor(uShadowMap0, 3, vPosLightSpace3, uShadowBias3, uShadowNormalBias3);
    return 1.0;
}

/// Helper to get the split distance of a cascade by index.
float GetShadowSplitDistance(int idx)
{
    if (idx == 0) return uShadowSplit0;
    if (idx == 1) return uShadowSplit1;
    if (idx == 2) return uShadowSplit2;
    if (idx == 3) return uShadowSplit3;
    return 0.0;
}

/// Calculates the final shadow factor using CSM with smooth blending.
float CalculateShadowFactor()
{
    if (!uShadowEnabled) return 1.0;
    if (uShadowStrength <= 0.0) return 1.0; // strength 0 = no visible shadow, skip all fetches
    
    // Calculate view depth per-pixel for perspective correctness (crucial for large polygons like ground)
    float vViewDepth = abs(oViewPos.z);

    float shadow = 1.0;
    int cascadeCount = uShadowCascadeCount;

    // The farthest cascade that actually holds valid depth this frame. Only that one
    // fades out; a cascade that was skipped by the staggered cache update is transparent
    // to the loop and the depth falls through to the next coarser cascade instead.
    int lastEnabled = -1;
    for (int i = 0; i < cascadeCount; i++)
    {
        if (uShadowCascadeEnabled[i] != 0) lastEnabled = i;
    }

    for (int i = 0; i < cascadeCount; i++)
    {
        if (uShadowCascadeEnabled[i] == 0) continue;

        float splitDist = GetShadowSplitDistance(i);
        // Proportional blend: 10% of split distance, clamped. Fixed 15.0 was
        // too wide for near cascades and too narrow for far ones.
        float blendRange = clamp(splitDist * SHADOW_BLEND_FRACTION, SHADOW_MIN_BLEND, SHADOW_MAX_BLEND);

        if (vViewDepth < splitDist)
        {
            shadow = SampleCascadeByIndex(i);

            // Blend toward next cascade near the boundary
            if (i < cascadeCount - 1 && uShadowCascadeEnabled[i + 1] != 0)
            {
                float blendStart = splitDist - blendRange;
                if (vViewDepth > blendStart)
                {
                    float nextShadow = SampleCascadeByIndex(i + 1);
                    float t = smoothstep(blendStart, splitDist, vViewDepth);
                    shadow = mix(shadow, nextShadow, t);
                }
            }
            else if (i == lastEnabled)
            {
                // Last cascade: fade out at far edge
                float fadeStart = splitDist - blendRange * 2.0;
                if (vViewDepth > fadeStart)
                {
                    float t = smoothstep(fadeStart, splitDist, vViewDepth);
                    shadow = mix(shadow, 1.0, t);
                }
            }

            break;
        }
    }

    return mix(1.0, shadow, uShadowStrength);
}

#include "tonemap/display.glsl"
#include "pbr.glsl"

/// Sky radiance for a view ray, using the same sun-relative mapping as sky.frag.
vec3 AerialSkyRadiance(vec3 dir)
{
	float elevation = asin(clamp(dir.y, -1.0, 1.0));
	vec3 aerialSun = normalize(uSunDir.xyz);
	float azimuth = atan(dir.z, dir.x) - atan(aerialSun.z, aerialSun.x);
	azimuth = mod(azimuth + 3.14159265359, 6.28318530718) - 3.14159265359;
	float q = azimuth / 3.14159265359;
	float u = sign(q) * sqrt(abs(q)) * 0.5 + 0.5;
	float e = clamp(elevation / 1.57079632679, -1.0, 1.0);
	float v = clamp(sign(e) * sqrt(abs(e)) * 0.5 + 0.5, 0.0, 1.0);
	return mix(
		texture(uAerialSkyLut, vec3(u, v, uSlices.x)).rgb,
		texture(uAerialSkyLut, vec3(u, v, uSlices.y)).rgb,
		uSlices.z);
}

/// Column density along a ray through an exponential layer, in metres.
float AirMass(float distance, float sinElevation, float height, float scaleHeight)
{
	float surface = exp(-height / scaleHeight);
	if (sinElevation < 1e-4)
	{
		return distance * surface;
	}
	float rise = distance * sinElevation;
	return surface * scaleHeight * (1.0 - exp(-rise / scaleHeight)) / sinElevation;
}

/// Fog inscattering: the sky atmosphere lights the fog at the horizon, and the sun adds a
/// smooth forward-scatter lobe. This is the useful part of UE's atmospheric fog support.
/// Sun visibility for height fog inscattering, matching sky.frag.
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

vec3 HeightFogInscatter(vec3 dir)
{
	vec3 sunDir = normalize(uSunDir.xyz);
	// Keep the sampled sky at the real upward elevation so fog does not turn the
	// whole dome into the low-sun horizon colour.
	vec3 fogDir = normalize(vec3(dir.x, dir.y >= 0.0 ? dir.y : 0.02, dir.z));
	vec3 sky = AerialSkyRadiance(fogDir);
	sky = sky / (1.0 + sky / max(uSkyDetail.w, 1.0));
	float daylight = FogDaylight(sunDir);
	float up = clamp(fogDir.y, 0.0, 1.0);
	vec3 nightSky = mix(vec3(0.055, 0.066, 0.090), vec3(0.030, 0.037, 0.055),
		smoothstep(0.0, 0.75, up));
	nightSky += vec3(0.022, 0.027, 0.040) * uNightAtmosphere.x;
	nightSky += vec3(0.045, 0.020, 0.010) * uNightExtra.x * exp(-up * 12.0);
	nightSky *= uSkyTuning.x;
	sky = mix(nightSky, sky, daylight);
	vec3 transmittance = max(uSunTransmittance.rgb, vec3(1e-5));
	float luminance = max(dot(transmittance, vec3(0.2126, 0.7152, 0.0722)), 1e-5);
	vec3 sunTint = min(transmittance / luminance, vec3(2.5));
	float glow = pow(max(dot(dir, sunDir), 0.0), uHeightFogSun.x) * uHeightFogSun.y * daylight;
	return sky * uHeightFogSun.z + sunTint * glow;
}

/// Transmittance from camera to fragment. The 100 m origin matches the bake; ozone is left
/// out because its layer sits above the rays a train camera normally sees.
vec3 AerialTransmittance(vec3 dir, float distance)
{
	float sinElevation = abs(dir.y);
	float rayleigh = AirMass(distance, sinElevation, 100.0, 8000.0);
	float mie = AirMass(distance, sinElevation, 100.0, 1200.0);
	vec3 opticalDepth = vec3(5.8e-6, 13.5e-6, 33.1e-6) * rayleigh + vec3(21e-6) * mie;
	return exp(-min(opticalDepth, vec3(20.0)));
}

void main(void)
{
	vec4 finalColor;
	if((uMaterialFlags & 16) == 0)
	{
		finalColor = vec4(oColor.rgb, 1.0) * SampleAlbedo(oUv); // NOTE: only want the RGB of the color, A is passed in as part of opacity
	}
	else
	{
		// disable alpha channel when rendering texture (MSTS shape)
		finalColor = vec4(oColor.rgb, 1.0) * vec4(SampleAlbedo(oUv).xyz, 1.0);
	}

	if((uMaterialFlags & 1) == 0 && (uMaterialFlags & 4) == 0 && (uMaterialFlags & 128) == 0)
	{
		//Material is not emissive and lighting is enabled, so multiply by brightness
		//(PBR applies brightness itself inside PBRLighting - doing it here would darken twice)
		finalColor.rgb *= uBrightness;
	}
	
	// Multiply material alpha by it's opacity
	finalColor.a *= uOpacity;

	/*
	 * Alpha-to-coverage mode (see bgolus, "Anti-Aliased Alpha Test - The
	 * Esoteric Alpha To Coverage"). Fragment alpha drives the MSAA coverage
	 * mask, so a soft filtered alpha ramp would be quantised to the few
	 * available sample levels, producing banding and a noisy multi-pixel
	 * dither band. Re-centring the ramp on the clip threshold and dividing
	 * by its screen-space derivative normalises the transition to exactly
	 * one pixel wide: the coverage mask then approximates the geometric
	 * edge like regular MSAA, with solid interiors and a one pixel dither
	 * ring. Clear texels are discarded so clipping is guaranteed even if
	 * coverage masking is unavailable.
     * blog source reference https://bgolus.medium.com/anti-aliased-alpha-test-the-esoteric-alpha-to-coverage-8b177335ae4f
	 */
	if(uAlphaToCoverage)
	{
		finalColor.a = (finalColor.a - 0.5) / max(fwidth(finalColor.a), 0.0001) + 0.5;
		finalColor.a = clamp(finalColor.a, 0.0, 1.0);
		if(finalColor.a <= 0.0)
		{
			discard;
		}
	}

	/*
	 * NOTES:
	 * Unused alpha functions must not be added to the shader
	 * This has a nasty affect on framerates
	 *
	 * A switch case block is also ~30% slower than the else-if
	 *
	 * Numbers used are those from the GL.AlphaFunction enum to allow
	 * for direct casts
	 */
	if(uAlphaTest.x == 513) // Less
	{
		if(finalColor.a >= uAlphaTest.y)
		{
			discard;
		}
	}
	else if(uAlphaTest.x == 514) // Equal
	{
		if(!(abs(finalColor.a - uAlphaTest.y) < 0.00001))
		{
			discard;
		}
	}
	else if(uAlphaTest.x == 516) // Greater
	{
		if(finalColor.a <= uAlphaTest.y)
		{
			discard;
		}
	}
		
	/*
	 * Apply the lighting results *after* the final color has been calculated
	 * This *must* also be done after the discard check to get correct results,
	 * as otherwise light coming through a semi-transparent material will 
	 * affect it's final opacity, and hence whether its discarded or not
	 */
	float shadow = CalculateShadowFactor();
	
	if ((uMaterialFlags & 128) != 0 && (uMaterialFlags & 4) == 0)
	{
		// PBR metallic-roughness path (file-agnostic: glTF, FBX, ...). Lighting is
		// computed per-fragment here; oLightResult (per-vertex Blinn-Phong) is ignored.
		finalColor.rgb = PBRLighting(finalColor.rgb, shadow);
	}
	else if ((uMaterialFlags & 1) == 0 && (uMaterialFlags & 4) == 0)
	{
		// Material is not emissive, apply shadow to the light factor
		finalColor.rgb *= (oLightResult.rgb * shadow);
		// Dynamic lamps are independent of the sun's shadow map.
		finalColor.rgb += SceneDynamicDiffuse(finalColor.rgb, normalize(vNormal), oViewPos.xyz);
		finalColor.a *= oLightResult.a;
	}
	else
	{
		finalColor *= oLightResult;
	}
	
	// Aerial perspective: distant geometry dissolves into the sky it occludes, removing the
	// hard tree-line seam. Transmittance is per channel so blue haze builds faster than red.
	if (uAerialEnabled != 0 && uSkyDetail.x > 0.5)
	{
		vec3 toFragment = vWorldPos - uAerialCameraPos;
		float aerialDistance = length(toFragment);
		if (aerialDistance > uSkyDetail.z)
		{
			vec3 aerialDir = toFragment / aerialDistance;
			vec3 aerialT = AerialTransmittance(aerialDir, aerialDistance);
			finalColor.rgb = mix(finalColor.rgb,
				finalColor.rgb * aerialT + AerialSkyRadiance(aerialDir) * (1.0 - aerialT),
				clamp(uSkyDetail.y, 0.0, 1.0));
		}
	}

	// Exponential height fog is applied under the atmosphere, so distant geometry and the
	// empty sky meet at the same colour instead of meeting at a hard horizon line. It is
	// independent of aerial perspective; gating it on uAerialEnabled left geometry unfogged
	// whenever aerial was off. The shared integral uses the same camera height and ground
	// clipping as the sky pass, so the two fog factors agree along the horizon ray.
	if (uHeightFogSun.w > 0.5)
	{
		vec3 fogOffset = vWorldPos - uAerialCameraPos;
		float fogDistance = length(fogOffset);
		vec3 fogDir = fogOffset / max(fogDistance, 1e-4);
		float fogFactorH = HeightFogFactor(fogDir, fogDistance);
		finalColor.rgb = mix(finalColor.rgb, HeightFogInscatter(fogDir), fogFactorH);
	}

	// Fog
	float fogFactor = 1.0;

	if (uIsFog)
	{
		if(uFogIsLinear)
		{
			fogFactor = clamp((uFogEnd - length(oViewPos)) / (uFogEnd - uFogStart), 0.0, 1.0);
		}
		else
		{
			fogFactor = exp(-pow(uFogDensity * (gl_FragCoord.z / gl_FragCoord.w), 2.0));
		}
	}

	fragColor = vec4(mix(uFogColor, finalColor.rgb, fogFactor), finalColor.a);
}
