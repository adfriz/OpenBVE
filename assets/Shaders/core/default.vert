//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2024, Christopher Lees, S520, The OpenBVE Project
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
precision highp int;
precision highp float;

struct Light
{
	vec3 position;
	vec3 ambient;
	vec3 diffuse;
	vec3 specular;
	vec4 lightModel;
};

struct MaterialColor
{
	vec4 ambient;
	vec4 diffuse;
	vec4 specular;
	vec3 emission;
	float shininess;
};

layout(location = 0) in vec3 iPosition;
layout(location = 1) in vec3 iNormal;
layout(location = 2) in vec2 iUv;
layout(location = 3) in vec4 iColor;
layout(location = 4) in ivec3 iMatrixChain;

uniform mat4 uCurrentProjectionMatrix;
uniform mat4 uCurrentModelViewMatrix;
uniform mat4 uCurrentTextureMatrix;
uniform mat4 uCurrentViewMatrix;
uniform bool uShadowEnabled;
uniform mat4 uLightSpaceMatrix0;  // Cascade 0 (near)
uniform mat4 uLightSpaceMatrix1;  // Cascade 1 (mid)
uniform mat4 uLightSpaceMatrix2;  // Cascade 2 (far)
uniform mat4 uLightSpaceMatrix3;  // Cascade 3 (extra far)
// True normal bias (Unity-style, texel units, shared with fragment shader)
// + per-cascade world texel size. Vertex offsets the receiver along its
// world normal BEFORE light-space transform, so contact stays tight.
uniform float uShadowNormalBias0;
uniform float uShadowNormalBias1;
uniform float uShadowNormalBias2;
uniform float uShadowNormalBias3;
uniform float uShadowTexelWorldSize0;
uniform float uShadowTexelWorldSize1;
uniform float uShadowTexelWorldSize2;
uniform float uShadowTexelWorldSize3;
uniform mat4 uModelMatrix;


uniform bool uIsLight;
uniform Light uLight;
uniform vec4 uMoonLight;      // xyz view-space direction, w unused
uniform vec3 uMoonLightColor; // already scaled by moon phase and visibility
uniform MaterialColor uMaterial;
uniform int uMaterialFlags;
// Shade ambient with a sky/ground hemisphere instead of one flat colour. Enabled by
// RealisticSky whenever sky light supplies the ambient, so legacy routes are untouched.
uniform int uHemisphereAmbient;
uniform vec4 uHemisphereAmbientTuning; // sky gain, ground gain, bias, enabled

layout (std140) uniform uAnimationMatricies {
    mat4 modelMatricies[128];
};

// Per-instance modelview matrices, indexed by gl_InstanceID when instanced rendering is active
// (see BaseRenderer.RenderOpaqueFaces). Bound to uniform buffer binding point 1 so that it does
// not collide with the animation matrices at binding point 0.
layout (std140) uniform uInstanceMatricies {
    mat4 instanceMatricies[256];
};

uniform int uInstanced;

out vec4 oViewPos;
out vec2 oUv;
out vec4 oColor;
out vec4 oLightResult;
out vec4 vPosLightSpace0;
out vec4 vPosLightSpace1;
out vec4 vPosLightSpace2;
out vec4 vPosLightSpace3;
out vec3 vNormal;
// World-space position/normal for image-based lighting (PBR path only)
out vec3 vWorldPos;
out vec3 vWorldNormal;

vec3 safeNormalizeVec3(vec3 v) {
	float l2 = dot(v, v);
	if (l2 < 1e-10) return vec3(0.0, 1.0, 0.0);
	return v * inversesqrt(l2);
}

vec4 getLightResult(vec3 normal, vec3 worldNormal)
{
	float nDotVP = max(0.0, dot(normal, vec3(uLight.position))); // pre-normalized on CPU in SetLightPosition
	float nDotHV = max(0.0, dot(normal, normalize(vec3(oViewPos.xyz + uLight.position))));
	float pf = nDotVP == 0.0 ? 0.0 : pow(nDotHV, uMaterial.shininess);

	vec3 ambientColor = uLight.ambient;
	if (uHemisphereAmbient != 0)
	{
		// uLight.ambient is the upper-hemisphere radiance average. A vertical surface
		// sees the bright sky and the dim ground, not that average twice over; at high
		// sun it also gets no direct light, which is why foliage went nearly black.
		// The sky end approximates the zenith (about 1.6x the hemisphere average),
		// the ground end a dim grass bounce. Horizontal faces are biased toward sky
		// because an open scene still exposes a vertical wall to most of the hemisphere.
		float luma = dot(ambientColor, vec3(0.2126, 0.7152, 0.0722));
		vec3 sky = min(ambientColor * uHemisphereAmbientTuning.x, vec3(1.0));
		vec3 ground = mix(vec3(luma), ambientColor, clamp(uHemisphereAmbientTuning.w, 0.0, 1.0)) * uHemisphereAmbientTuning.y;
		float bias = clamp(uHemisphereAmbientTuning.z, 0.0, 1.0);
		float up = clamp(bias + (1.0 - bias) * worldNormal.y, 0.0, 1.0);
		ambientColor = mix(ground, sky, up);
	}
	vec4 ambient = vec4(ambientColor, 1.0);
	vec4 diffuse = vec4(uLight.diffuse, 1.0) * nDotVP;
	vec4 specular = vec4(uLight.specular, 1.0) * pf;

	vec4 sceneColor = (uMaterialFlags & 1) != 0 ? vec4(uMaterial.emission, 1.0) + uMaterial.ambient * uLight.lightModel : uLight.lightModel;
	vec4 finalColor = sceneColor + ambient * uMaterial.ambient + diffuse * uMaterial.diffuse + specular * uMaterial.specular;
	// Secondary moon light. The colour is zero when the moon is down or new, so this
	// stays free during the day and needs no separate disable flag.
	vec3 moonDir = length(uMoonLight.xyz) > 1e-6 ? normalize(uMoonLight.xyz) : vec3(0.0, 1.0, 0.0);
	float moonNdotL = max(0.0, dot(normal, moonDir));
	float moonPf = 0.0;
	if (moonNdotL > 0.0)
	{
		vec3 moonHalf = normalize(vec3(oViewPos.xyz) + moonDir);
		moonPf = pow(max(0.0, dot(normal, moonHalf)), uMaterial.shininess);
	}
	finalColor.rgb += (uMoonLightColor * moonNdotL) * uMaterial.diffuse.rgb +
		(uMoonLightColor * moonPf) * uMaterial.specular.rgb;
	return clamp(finalColor, 0.0, 1.0);
}

vec3 transformVector(vec3 initialVector, int matrixIndex)
{
	float X = (initialVector.x * modelMatricies[matrixIndex][0].x) + (initialVector.y * modelMatricies[matrixIndex][1].x) + (initialVector.z * modelMatricies[matrixIndex][2].x);
	float Y = (initialVector.x * modelMatricies[matrixIndex][0].y) + (initialVector.y * modelMatricies[matrixIndex][1].y) + (initialVector.z * modelMatricies[matrixIndex][2].y);
	float Z = (initialVector.x * modelMatricies[matrixIndex][0].z) + (initialVector.y * modelMatricies[matrixIndex][1].z) + (initialVector.z * modelMatricies[matrixIndex][2].z);
	// ignoreW per DirectX

	X += 1 * modelMatricies[matrixIndex][3].x;
	Y += 1 * modelMatricies[matrixIndex][3].y;
	Z += 1 * modelMatricies[matrixIndex][3].z;
	return vec3(X, Y, Z);
}

void main()
{
	vec3 pos = vec3(iPosition);
	oColor = iColor;

	if(iMatrixChain.x != 0)
	{	
		// unpack packed matrix indicies
		int m0 = (iMatrixChain.x & (0xff << 24)) >> 24;
		int m1 = (iMatrixChain.x >> 16) & 0xff;
		int m2 = (iMatrixChain.x & 0xff00) >> 8;
		int m3 = (iMatrixChain.x & 0xff);
        
		if(m0 >=0 && m0 < 255)
		{	
			pos = transformVector(pos, m0);
		}
		
		if(m1 >=0 && m1 < 255)
		{
			pos = transformVector(pos, m1);
		}
		
		if(m2 >=0 && m2 < 255)
		{
			pos = transformVector(pos, m2);
		}

		if(m3 >=0 && m3 < 255)
		{
			pos = transformVector(pos, m3);
		}		
	}
	
	if(iMatrixChain.y != 0)
	{	
		// unpack packed matrix indicies
		int m0 = (iMatrixChain.y & (0xff << 24)) >> 24;
		int m1 = (iMatrixChain.y >> 16) & 0xff;
		int m2 = (iMatrixChain.y & 0xff00) >> 8;
		int m3 = (iMatrixChain.y & 0xff);
        
		if(m0 >=0 && m0 < 255)
		{	
			pos = transformVector(pos, m0);
		}
		
		if(m1 >=0 && m1 < 255)
		{
			pos = transformVector(pos, m1);
		}
		
		if(m2 >=0 && m2 < 255)
		{
			pos = transformVector(pos, m2);
		}

		if(m3 >=0 && m3 < 255)
		{
			pos = transformVector(pos, m3);
		}		
	}

	if(iMatrixChain.z != 0)
	{	
		// unpack packed matrix indicies
		int m0 = (iMatrixChain.z & (0xff << 24)) >> 24;
		int m1 = (iMatrixChain.z >> 16) & 0xff;
		int m2 = (iMatrixChain.z & 0xff00) >> 8;
		int m3 = (iMatrixChain.z & 0xff);
        
		if(m0 >=0 && m0 < 255)
		{	
			pos = transformVector(pos, m0);
		}
		
		if(m1 >=0 && m1 < 255)
		{
			pos = transformVector(pos, m1);
		}
		
		if(m2 >=0 && m2 < 255)
		{
			pos = transformVector(pos, m2);
		}

		if(m3 >=0 && m3 < 255)
		{
			pos = transformVector(pos, m3);
		}		
	}
	
	pos.z = -pos.z;
	vec4 transformedPosition = vec4(pos, 1.0);

	/*
	 * Instanced rendering supplies a per-instance modelview matrix selected by gl_InstanceID.
	 * Every other draw (non-instanced faces, shadow depth pass, cubes, backgrounds) uses the
	 * uniform modelview matrix, so the branch is neutral when instancing is not active.
	 */
	mat4 mv = (uInstanced == 1) ? instanceMatricies[gl_InstanceID] : uCurrentModelViewMatrix;

	oViewPos = mv * transformedPosition;
	gl_Position = uCurrentProjectionMatrix * oViewPos;
	
	// Pass normal to fragment shader (un-negated Z to match lighting expected convention)
	// safeNormalize: Cube/ground and any VAO with zero normals must not produce NaN on Mesa.
	vNormal = safeNormalizeVec3(mat3(transpose(inverse(mv))) * vec3(iNormal.x, iNormal.y, -iNormal.z));
	// World-space pair for IBL: view rotation is orthonormal so transpose == inverse.
	// uModelMatrix is not bound for regular meshes, so derive world from the view matrix.
	vec4 worldPos4 = inverse(uCurrentViewMatrix) * oViewPos;
	vWorldPos = worldPos4.xyz / max(worldPos4.w, 1e-6);
	vWorldNormal = transpose(mat3(uCurrentViewMatrix)) * vNormal;

	if (uShadowEnabled)
	{
		// Compute world space (relative to camera) accurately from the view position.
		// OpenBVE does not bind uModelMatrix for regular mesh rendering.
		vec4 worldPos4 = inverse(uCurrentViewMatrix) * oViewPos;

		// Receiver-side normal offset: push along world normal toward the light side
		// by (texels * worldTexelSize). Front faces move closer to the light (=> lit,
		// no acne), contact point barely shifts (=> no peter-panning).
		// View->world rotation is orthonormal, so transpose == inverse.
		vec3 worldNormal = safeNormalizeVec3(transpose(mat3(uCurrentViewMatrix)) * vNormal);
		vec4 wp0 = vec4(worldPos4.xyz + worldNormal * (uShadowNormalBias0 * uShadowTexelWorldSize0), 1.0);
		vec4 wp1 = vec4(worldPos4.xyz + worldNormal * (uShadowNormalBias1 * uShadowTexelWorldSize1), 1.0);
		vec4 wp2 = vec4(worldPos4.xyz + worldNormal * (uShadowNormalBias2 * uShadowTexelWorldSize2), 1.0);
		vec4 wp3 = vec4(worldPos4.xyz + worldNormal * (uShadowNormalBias3 * uShadowTexelWorldSize3), 1.0);

		vPosLightSpace0 = uLightSpaceMatrix0 * wp0;
		vPosLightSpace1 = uLightSpaceMatrix1 * wp1;
		vPosLightSpace2 = uLightSpaceMatrix2 * wp2;
		vPosLightSpace3 = uLightSpaceMatrix3 * wp3;
	}
	else
	{
		vPosLightSpace0 = vec4(0.0);
		vPosLightSpace1 = vec4(0.0);
		vPosLightSpace2 = vec4(0.0);
		vPosLightSpace3 = vec4(0.0);
	}

	oUv = (uCurrentTextureMatrix * vec4(iUv, 1.0, 1.0)).xy;
	
	oLightResult = uIsLight && (uMaterialFlags & 4) == 0 ? getLightResult(vNormal, vWorldNormal) : uMaterial.ambient;
}
