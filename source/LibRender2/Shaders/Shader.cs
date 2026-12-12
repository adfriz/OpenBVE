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

using LibRender2.Fogs;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Objects;
using OpenBveApi.Textures;
using OpenTK;
using OpenTK.Graphics.OpenGL;
using Vector2 = OpenBveApi.Math.Vector2;
using Vector3 = OpenBveApi.Math.Vector3;
using Vector4 = OpenBveApi.Math.Vector4;

namespace LibRender2.Shaders
{
	/// <summary>
	/// Class to represent an OpenGL/OpenTK Shader program
	/// </summary>
	public class Shader : AbstractShader
	{
		public readonly VertexLayout VertexLayout;
		public readonly UniformLayout UniformLayout;
		private readonly int uShadowEnabledLocation;
		private readonly int uShadowStrengthLocation;
		private readonly int uShadowCascadeCountLocation;
		private readonly int uShadowSmoothLocation;
		private readonly int uShadowFilterRadiusLocation;
		private readonly int uShadowLightAngleLocation;
		private readonly int uShadowFilteredLocation;
		private readonly int uCurrentViewMatrixLocation;
		private readonly int uInstancedLocation;
		private readonly int[] uLightSpaceMatrixLocations;
		private readonly int[] uShadowMapLocations;
		private readonly int[] uShadowTileRectLocations;
		private readonly int[] uShadowTileTexelSizeLocations;
		private readonly int[] uShadowFilterLocations;
		private readonly int[] uShadowSplitLocations;
		private readonly int[] uShadowBiasLocations;
		private readonly int[] uShadowNormalBiasLocations;
		private readonly int[] uShadowTexelWorldSizeLocations;
		private readonly int[] uShadowCascadeEnabledLocations;
		private readonly int uShadowReceiverBiasLocation;


		/// <summary>
		/// Constructor
		/// </summary>
		/// <param name="Renderer">A reference to the base renderer</param>
		/// <param name="vertexShaderName">file path and name to vertex shader source</param>
		/// <param name="fragmentShaderName">file path and name to fragment shader source</param>
		/// <param name="isFromStream"></param>
		public Shader(BaseRenderer Renderer, string vertexShaderName, string fragmentShaderName, bool isFromStream = false, bool useDetectedGlslVersion = true, bool deferLink = false) : base(Renderer, vertexShaderName, fragmentShaderName, isFromStream, true, useDetectedGlslVersion, deferLink)
		{
			uShadowEnabledLocation = GL.GetUniformLocation(Handle, "uShadowEnabled");
			uShadowStrengthLocation = GL.GetUniformLocation(Handle, "uShadowStrength");
			uShadowCascadeCountLocation = GL.GetUniformLocation(Handle, "uShadowCascadeCount");
			uShadowSmoothLocation = GL.GetUniformLocation(Handle, "uShadowSmooth");
			uShadowFilterRadiusLocation = GL.GetUniformLocation(Handle, "uShadowFilterRadius");
			uShadowLightAngleLocation = GL.GetUniformLocation(Handle, "uShadowLightAngle");
			uShadowFilteredLocation = GL.GetUniformLocation(Handle, "uShadowFiltered");
			int uShadowMap0Location1 = GL.GetUniformLocation(Handle, "uShadowMap0");
			int uShadowFilter0Location = GL.GetUniformLocation(Handle, "uShadowFilter0");
			int uShadowFilter1Location = GL.GetUniformLocation(Handle, "uShadowFilter1");
			int uShadowFilter2Location = GL.GetUniformLocation(Handle, "uShadowFilter2");
			int uShadowFilter3Location = GL.GetUniformLocation(Handle, "uShadowFilter3");
			int uShadowMap1Location1 = GL.GetUniformLocation(Handle, "uShadowMap1");
			int uShadowMap2Location1 = GL.GetUniformLocation(Handle, "uShadowMap2");
			int uShadowMap3Location1 = GL.GetUniformLocation(Handle, "uShadowMap3");
			uShadowTileRectLocations = new[]
			{
				GL.GetUniformLocation(Handle, "uShadowTileRect[0]"),
				GL.GetUniformLocation(Handle, "uShadowTileRect[1]"),
				GL.GetUniformLocation(Handle, "uShadowTileRect[2]"),
				GL.GetUniformLocation(Handle, "uShadowTileRect[3]")
			};
			uShadowTileTexelSizeLocations = new[]
			{
				GL.GetUniformLocation(Handle, "uShadowTileTexelSize[0]"),
				GL.GetUniformLocation(Handle, "uShadowTileTexelSize[1]"),
				GL.GetUniformLocation(Handle, "uShadowTileTexelSize[2]"),
				GL.GetUniformLocation(Handle, "uShadowTileTexelSize[3]")
			};
			int uShadowSplit0Location1 = GL.GetUniformLocation(Handle, "uShadowSplit0");
			int uShadowSplit1Location1 = GL.GetUniformLocation(Handle, "uShadowSplit1");
			int uShadowSplit2Location1 = GL.GetUniformLocation(Handle, "uShadowSplit2");
			int uShadowSplit3Location = GL.GetUniformLocation(Handle, "uShadowSplit3");
			int uShadowBias0Location = GL.GetUniformLocation(Handle, "uShadowBias0");
			int uShadowBias1Location = GL.GetUniformLocation(Handle, "uShadowBias1");
			int uShadowBias2Location = GL.GetUniformLocation(Handle, "uShadowBias2");
			int uShadowBias3Location = GL.GetUniformLocation(Handle, "uShadowBias3");
			int uShadowNormalBias0Location = GL.GetUniformLocation(Handle, "uShadowNormalBias0");
			int uShadowNormalBias1Location = GL.GetUniformLocation(Handle, "uShadowNormalBias1");
			int uShadowNormalBias2Location = GL.GetUniformLocation(Handle, "uShadowNormalBias2");
			int uShadowNormalBias3Location = GL.GetUniformLocation(Handle, "uShadowNormalBias3");
			int uShadowTexelWorldSize0Location = GL.GetUniformLocation(Handle, "uShadowTexelWorldSize0");
			int uShadowTexelWorldSize1Location = GL.GetUniformLocation(Handle, "uShadowTexelWorldSize1");
			int uShadowTexelWorldSize2Location = GL.GetUniformLocation(Handle, "uShadowTexelWorldSize2");
			int uShadowTexelWorldSize3Location = GL.GetUniformLocation(Handle, "uShadowTexelWorldSize3");
			uShadowReceiverBiasLocation = GL.GetUniformLocation(Handle, "uShadowReceiverBias");
			int uShadowCascadeEnabled0Location = GL.GetUniformLocation(Handle, "uShadowCascadeEnabled[0]");
			int uShadowCascadeEnabled1Location = GL.GetUniformLocation(Handle, "uShadowCascadeEnabled[1]");
			int uShadowCascadeEnabled2Location = GL.GetUniformLocation(Handle, "uShadowCascadeEnabled[2]");
			int uShadowCascadeEnabled3Location = GL.GetUniformLocation(Handle, "uShadowCascadeEnabled[3]");
			int uLightSpaceMatrix0Location = GL.GetUniformLocation(Handle, "uLightSpaceMatrix0");
			int uLightSpaceMatrix1Location = GL.GetUniformLocation(Handle, "uLightSpaceMatrix1");
			int uLightSpaceMatrix2Location = GL.GetUniformLocation(Handle, "uLightSpaceMatrix2");
			int uLightSpaceMatrix3Location = GL.GetUniformLocation(Handle, "uLightSpaceMatrix3");
			uCurrentViewMatrixLocation = GL.GetUniformLocation(Handle, "uCurrentViewMatrix");
			uInstancedLocation = GL.GetUniformLocation(Handle, "uInstanced");
			/*
			 * The instance matrix block is assigned an explicit uniform buffer binding point, so that it
			 * does not collide with the animation matrices which default to binding point 0. The block may
			 * be optimised out if instanced rendering is never referenced by the shader, in which case the
			 * index is GL_INVALID_INDEX (-1) and the binding call must be skipped.
			 */
			int instanceMatrixBlockIndex = GL.GetUniformBlockIndex(Handle, "uInstanceMatricies");
			if (instanceMatrixBlockIndex != -1)
			{
				GL.UniformBlockBinding(Handle, instanceMatrixBlockIndex, 1);
			}
			// PBR material factors are batched into one UBO; binding 2 keeps them clear of
			// animation matrices (0) and instance matrices (1).
			int pbrMaterialBlockIndex = GL.GetUniformBlockIndex(Handle, "uPBRMaterial");
			if (pbrMaterialBlockIndex != -1)
			{
				GL.UniformBlockBinding(Handle, pbrMaterialBlockIndex, 2);
			}
			// Dynamic light UBO at binding 3.
			int sceneLightBlockIndex = GL.GetUniformBlockIndex(Handle, "uSceneLights");
			if (sceneLightBlockIndex != -1)
			{
				GL.UniformBlockBinding(Handle, sceneLightBlockIndex, 3);
			}
			// Froxel grid at 4, compacted light indices at 5. On GL 4.3+ the source is
			// upgraded to GLSL 430+ and these blocks become shader storage blocks; on 4.1 they
			// remain uniform blocks.
			int froxelGridIndex = GL.GetUniformBlockIndex(Handle, "uFroxelGrid");
			if (froxelGridIndex != -1)
			{
				GL.UniformBlockBinding(Handle, froxelGridIndex, 4);
			}
			int froxelIndicesIndex = GL.GetUniformBlockIndex(Handle, "uFroxelIndices");
			if (froxelIndicesIndex != -1)
			{
				GL.UniformBlockBinding(Handle, froxelIndicesIndex, 5);
			}
			if (Renderer != null && Renderer.Capabilities != null && Renderer.Capabilities.SupportsShaderStorageBuffers)
			{
				int gridStorage = GL.GetProgramResourceIndex(Handle, ProgramInterface.ShaderStorageBlock, "uFroxelGrid");
				if (gridStorage >= 0)
				{
					GL.ShaderStorageBlockBinding(Handle, gridStorage, 4);
				}
				int indicesStorage = GL.GetProgramResourceIndex(Handle, ProgramInterface.ShaderStorageBlock, "uFroxelIndices");
				if (indicesStorage >= 0)
				{
					GL.ShaderStorageBlockBinding(Handle, indicesStorage, 5);
				}
			}
			uLightSpaceMatrixLocations = new[] { uLightSpaceMatrix0Location, uLightSpaceMatrix1Location, uLightSpaceMatrix2Location, uLightSpaceMatrix3Location };
			uShadowMapLocations = new[] { uShadowMap0Location1, uShadowMap1Location1, uShadowMap2Location1, uShadowMap3Location1 };
			uShadowFilterLocations = new[] { uShadowFilter0Location, uShadowFilter1Location, uShadowFilter2Location, uShadowFilter3Location };
			uShadowSplitLocations = new[] { uShadowSplit0Location1, uShadowSplit1Location1, uShadowSplit2Location1, uShadowSplit3Location };
			uShadowBiasLocations = new[] { uShadowBias0Location, uShadowBias1Location, uShadowBias2Location, uShadowBias3Location };
			uShadowNormalBiasLocations = new[] { uShadowNormalBias0Location, uShadowNormalBias1Location, uShadowNormalBias2Location, uShadowNormalBias3Location };
			uShadowTexelWorldSizeLocations = new[] { uShadowTexelWorldSize0Location, uShadowTexelWorldSize1Location, uShadowTexelWorldSize2Location, uShadowTexelWorldSize3Location };
			uShadowCascadeEnabledLocations = new[] { uShadowCascadeEnabled0Location, uShadowCascadeEnabled1Location, uShadowCascadeEnabled2Location, uShadowCascadeEnabled3Location };

			VertexLayout = GetVertexLayout();
			UniformLayout = GetUniformLayout();

			// Initialise shadow map units to something non-zero to avoid sampler collision with uTexture
			// Note: GL spec forbids different sampler types (sampler2D and sampler2DShadow) targeting the same unit
			GL.ProgramUniform1(Handle, uShadowMap0Location1, 4);
			if (uShadowMap1Location1 != -1) GL.ProgramUniform1(Handle, uShadowMap1Location1, 5);
			if (uShadowMap2Location1 != -1) GL.ProgramUniform1(Handle, uShadowMap2Location1, 6);
			if (uShadowMap3Location1 != -1) GL.ProgramUniform1(Handle, uShadowMap3Location1, 7);
			// Safe defaults until Shadows.Bind supplies the actual atlas tile rectangles.
			for (int i = 0; i < 4; i++)
			{
				if (uShadowTileRectLocations[i] != -1) GL.ProgramUniform4(Handle, uShadowTileRectLocations[i], 0f, 0f, 1f, 1f);
				if (uShadowTileTexelSizeLocations[i] != -1) GL.ProgramUniform2(Handle, uShadowTileTexelSizeLocations[i], 1f, 1f);
			}
			// The GL 4.3 compute filter textures use a separate unit range: sampler2D and
			// sampler2DShadow may not target the same texture unit.
			for (int i = 0; i < uShadowFilterLocations.Length; i++)
			{
				if (uShadowFilterLocations[i] != -1)
				{
					GL.ProgramUniform1(Handle, uShadowFilterLocations[i], 8 + i);
				}
			}
			if (uShadowFilteredLocation != -1) GL.ProgramUniform1(Handle, uShadowFilteredLocation, 0);
			// Also ensure shadow is disabled by default
			GL.ProgramUniform1(Handle, uShadowEnabledLocation, 0);
			GL.ProgramUniform1(Handle, uShadowCascadeCountLocation, 0);
			GL.ProgramUniform1(Handle, uShadowStrengthLocation, 1.0f);
			if (uShadowTexelWorldSize0Location != -1) GL.ProgramUniform1(Handle, uShadowTexelWorldSize0Location, 0.05f);
			if (uShadowTexelWorldSize1Location != -1) GL.ProgramUniform1(Handle, uShadowTexelWorldSize1Location, 0.05f);
			if (uShadowTexelWorldSize2Location != -1) GL.ProgramUniform1(Handle, uShadowTexelWorldSize2Location, 0.05f);
			if (uShadowTexelWorldSize3Location != -1) GL.ProgramUniform1(Handle, uShadowTexelWorldSize3Location, 0.05f);
			if (uShadowSmoothLocation != -1) GL.ProgramUniform1(Handle, uShadowSmoothLocation, 1);
			if (uShadowFilterRadiusLocation != -1) GL.ProgramUniform1(Handle, uShadowFilterRadiusLocation, 1.5f);
			if (uShadowLightAngleLocation != -1) GL.ProgramUniform1(Handle, uShadowLightAngleLocation, 0.0f);
		}
		
		public VertexLayout GetVertexLayout()
		{
			return new VertexLayout
			{
				Position = (short)GL.GetAttribLocation(Handle, "iPosition"),
				Normal = (short)GL.GetAttribLocation(Handle, "iNormal"),
				UV = (short)GL.GetAttribLocation(Handle, "iUv"),
				Color = (short)GL.GetAttribLocation(Handle, "iColor"),
				MatrixChain = (short)GL.GetAttribLocation(Handle, "iMatrixChain")
			};


		}
		public UniformLayout GetUniformLayout()
		{
			return new UniformLayout
			{
				CurrentAnimationMatricies = (short)GL.GetUniformBlockIndex(Handle, "uAnimationMatricies"),
				CurrentProjectionMatrix = (short)GL.GetUniformLocation(Handle, "uCurrentProjectionMatrix"),
				CurrentModelViewMatrix = (short)GL.GetUniformLocation(Handle, "uCurrentModelViewMatrix"),
				CurrentTextureMatrix = (short)GL.GetUniformLocation(Handle, "uCurrentTextureMatrix"),
				IsLight = (short)GL.GetUniformLocation(Handle, "uIsLight"),
				LightPosition = (short)GL.GetUniformLocation(Handle, "uLight.position"),
				LightAmbient = (short)GL.GetUniformLocation(Handle, "uLight.ambient"),
				LightDiffuse = (short)GL.GetUniformLocation(Handle, "uLight.diffuse"),
				LightSpecular = (short)GL.GetUniformLocation(Handle, "uLight.specular"),
				LightModel = (short)GL.GetUniformLocation(Handle, "uLight.lightModel"),
				MoonLight = (short)GL.GetUniformLocation(Handle, "uMoonLight"),
				MoonLightColor = (short)GL.GetUniformLocation(Handle, "uMoonLightColor"),
				SceneLightCount = (short)GL.GetUniformLocation(Handle, "uSceneLightCount"),
				UseFroxels = (short)GL.GetUniformLocation(Handle, "uUseFroxels"),
				FroxelViewport = (short)GL.GetUniformLocation(Handle, "uFroxelViewport"),
				FroxelDepthRange = (short)GL.GetUniformLocation(Handle, "uFroxelDepthRange"),
				MaterialAmbient = (short)GL.GetUniformLocation(Handle, "uMaterial.ambient"),
				MaterialDiffuse = (short)GL.GetUniformLocation(Handle, "uMaterial.diffuse"),
				MaterialSpecular = (short)GL.GetUniformLocation(Handle, "uMaterial.specular"),
				MaterialEmission = (short)GL.GetUniformLocation(Handle, "uMaterial.emission"),
				MaterialShininess = (short)GL.GetUniformLocation(Handle, "uMaterial.shininess"),
				MaterialFlags = (short)GL.GetUniformLocation(Handle, "uMaterialFlags"),
				MaterialIsAdditive = (short)GL.GetUniformLocation(Handle, "uIsAdditive"),
				IsFog = (short)GL.GetUniformLocation(Handle, "uIsFog"),
				FogStart = (short)GL.GetUniformLocation(Handle, "uFogStart"),
				FogEnd = (short)GL.GetUniformLocation(Handle, "uFogEnd"),
				FogColor = (short)GL.GetUniformLocation(Handle, "uFogColor"),
				FogIsLinear = (short)GL.GetUniformLocation(Handle, "uFogIsLinear"),
				FogDensity = (short)GL.GetUniformLocation(Handle, "uFogDensity"),
				Texture = (short)GL.GetUniformLocation(Handle, "uTexture"),
				Brightness = (short)GL.GetUniformLocation(Handle, "uBrightness"),
				Opacity = (short)GL.GetUniformLocation(Handle, "uOpacity"),
				ObjectIndex = (short)GL.GetUniformLocation(Handle, "uObjectIndex"),
				Point = (short)GL.GetUniformLocation(Handle, "uPoint"),
				Size = (short)GL.GetUniformLocation(Handle, "uSize"),
				TransformRotate = (short)GL.GetUniformLocation(Handle, "uTransformRotate"),
				TransformPivot = (short)GL.GetUniformLocation(Handle, "uTransformPivot"),
				TransformScale = (short)GL.GetUniformLocation(Handle, "uTransformScale"),
				TransformMat0 = (short)GL.GetUniformLocation(Handle, "uTransformMat0"),
				TransformMat1 = (short)GL.GetUniformLocation(Handle, "uTransformMat1"),
				TransformOffset = (short)GL.GetUniformLocation(Handle, "uTransformOffset"),
				Color = (short)GL.GetUniformLocation(Handle, "uColor"),
				Coordinates = (short)GL.GetUniformLocation(Handle, "uCoordinates"),
				Radius = (short)GL.GetUniformLocation(Handle, "uRadius"),
				Corners = (short)GL.GetUniformLocation(Handle, "uCorners"),
				TextureOffset = (short)GL.GetUniformLocation(Handle, "uTextureOffset"),
				TextureScale = (short)GL.GetUniformLocation(Handle, "uTextureScale"),
				GradientColor = (short)GL.GetUniformLocation(Handle, "uGradientColor"),
				GradientDir = (short)GL.GetUniformLocation(Handle, "uGradientDir"),
				BorderColor = (short)GL.GetUniformLocation(Handle, "uBorderColor"),
				Border = (short)GL.GetUniformLocation(Handle, "uBorder"),
				Shadow = (short)GL.GetUniformLocation(Handle, "uShadow"),
				ShadowColor = (short)GL.GetUniformLocation(Handle, "uShadowColor"),
				ShadowInset = (short)GL.GetUniformLocation(Handle, "uShadowInset"),
				ShadowMode = (short)GL.GetUniformLocation(Handle, "uShadowMode"),
				AtlasLocation = (short)GL.GetUniformLocation(Handle, "uAtlasLocation"),
				AlphaFunction = (short)GL.GetUniformLocation(Handle, "uAlphaTest"),
				AlphaToCoverage = (short)GL.GetUniformLocation(Handle, "uAlphaToCoverage"),
				TonemapInShader = (short)GL.GetUniformLocation(Handle, "uTonemapInShader"),
				LightSpaceMatrix0 = (short)GL.GetUniformLocation(Handle, "uLightSpaceMatrix0"),
				LightSpaceMatrix1 = (short)GL.GetUniformLocation(Handle, "uLightSpaceMatrix1"),
				LightSpaceMatrix2 = (short)GL.GetUniformLocation(Handle, "uLightSpaceMatrix2"),
				ShadowMap0 = (short)GL.GetUniformLocation(Handle, "uShadowMap0"),
				ShadowMap1 = (short)GL.GetUniformLocation(Handle, "uShadowMap1"),
				ShadowMap2 = (short)GL.GetUniformLocation(Handle, "uShadowMap2"),
				CurrentViewMatrix = (short)GL.GetUniformLocation(Handle, "uCurrentViewMatrix"),
				PBRMetallic = (short)GL.GetUniformLocation(Handle, "uPBRMetallic"),
				PBRRoughness = (short)GL.GetUniformLocation(Handle, "uPBRRoughness"),
				PBREmissive = (short)GL.GetUniformLocation(Handle, "uPBREmissive"),
				NormalMap = (short)GL.GetUniformLocation(Handle, "uNormalMap"),
				OcclusionMap = (short)GL.GetUniformLocation(Handle, "uOcclusionMap"),
				EmissiveMap = (short)GL.GetUniformLocation(Handle, "uEmissiveMap"),
				MetallicRoughnessMap = (short)GL.GetUniformLocation(Handle, "uMetallicRoughnessMap"),
				PBRMaps = (short)GL.GetUniformLocation(Handle, "uPBRMaps"),
				PBRNormalScale = (short)GL.GetUniformLocation(Handle, "uPBRNormalScale"),
				PBROcclusionStrength = (short)GL.GetUniformLocation(Handle, "uPBROcclusionStrength"),
				EnvMap = (short)GL.GetUniformLocation(Handle, "uEnvMap"),
				EnvMaxLod = (short)GL.GetUniformLocation(Handle, "uEnvMaxLod"),
				HasEnv = (short)GL.GetUniformLocation(Handle, "uHasEnv"),
				TextureArray = (short)GL.GetUniformLocation(Handle, "uTextureArray"),
				UseTextureArray = (short)GL.GetUniformLocation(Handle, "uUseTextureArray"),
				TextureLayer = (short)GL.GetUniformLocation(Handle, "uTextureLayer"),
				DfgLut = (short)GL.GetUniformLocation(Handle, "uDfgLut"),
				PrefilteredEnv = (short)GL.GetUniformLocation(Handle, "uPrefilteredEnv"),
				HasDfgLut = (short)GL.GetUniformLocation(Handle, "uHasDfgLut"),
				HasPrefilteredEnv = (short)GL.GetUniformLocation(Handle, "uHasPrefilteredEnv"),
				CubeMaxLod = (short)GL.GetUniformLocation(Handle, "uCubeMaxLod"),
				CameraWorldPos = (short)GL.GetUniformLocation(Handle, "uCameraWorldPos"),
				PBRTransmission = (short)GL.GetUniformLocation(Handle, "uPBRTransmission"),
				PBRIor = (short)GL.GetUniformLocation(Handle, "uPBRIor"),
				PBRSpecular = (short)GL.GetUniformLocation(Handle, "uPBRSpecular"),
				PBRSpecularColor = (short)GL.GetUniformLocation(Handle, "uPBRSpecularColor"),
				SpecularMap = (short)GL.GetUniformLocation(Handle, "uSpecularMap"),
				SpecularColorMap = (short)GL.GetUniformLocation(Handle, "uSpecularColorMap"),
				AerialSkyLut = (short)GL.GetUniformLocation(Handle, "uAerialSkyLut"),
				AerialEnabled = (short)GL.GetUniformLocation(Handle, "uAerialEnabled"),
				AerialCameraPos = (short)GL.GetUniformLocation(Handle, "uAerialCameraPos"),
				HemisphereAmbient = (short)GL.GetUniformLocation(Handle, "uHemisphereAmbient"),
				HemisphereTuning = (short)GL.GetUniformLocation(Handle, "uHemisphereAmbientTuning")
			};
		}


		private Matrix4 ConvertToMatrix4(Matrix4D mat)
		{
			return new Matrix4(
				(float)mat.Row0.X, (float)mat.Row0.Y, (float)mat.Row0.Z, (float)mat.Row0.W,
				(float)mat.Row1.X, (float)mat.Row1.Y, (float)mat.Row1.Z, (float)mat.Row1.W,
				(float)mat.Row2.X, (float)mat.Row2.Y, (float)mat.Row2.Z, (float)mat.Row2.W,
				(float)mat.Row3.X, (float)mat.Row3.Y, (float)mat.Row3.Z, (float)mat.Row3.W
			);
		}

		#region SetUniform

		/// <summary>
		/// Set the projection matrix
		/// </summary>
		/// <param name="ProjectionMatrix"></param>
		public void SetCurrentProjectionMatrix(Matrix4D ProjectionMatrix)
		{
			Renderer.lastObjectState = null; // clear the cached object state, as otherwise it might be stale
			Matrix4 matrix = ConvertToMatrix4(ProjectionMatrix);
			GL.ProgramUniformMatrix4(Handle, UniformLayout.CurrentProjectionMatrix, false, ref matrix);
		}

		/// <summary>
		/// Set the animation matricies
		/// </summary>
		public void SetCurrentAnimationMatricies(ObjectState objectState)
		{
			Renderer.lastObjectState = null; // clear the cached object state, as otherwise it might be stale
			// Plain BufferSubData (no persistent mapping / fence rotation) keeps the core
			// UBO path without the client-wait stalls on animated routes.
			UniformBufferStore.Upload(Renderer, objectState, objectState.Matricies);
		}

		/// <summary>
		/// Set the model view matrix
		/// </summary>
		/// <param name="ModelViewMatrix">
		/// <para>The model view matrix computed with row-major</para>
		/// <para>ScaleMatrix * RotateMatrix * TranslationMatrix * ViewMatrix</para>
		/// </param>
		public void SetCurrentModelViewMatrix(Matrix4D ModelViewMatrix)
		{
			Renderer.lastObjectState = null; // clear the cached object state, as otherwise it might be stale
			Matrix4 matrix = ConvertToMatrix4(ModelViewMatrix);

			// When transpose is false, B is equal to the transposed matrix of A.
			// B = transpose(A) = transpose(M * V) = transpose(V) * transpose(M)
			//
			// The symbols are defined as follows:
			// M: ModelMatrix, V: ViewMatrix
			//
			// Matrix4 (row-major)
			// A =
			// | m11 m12 m13 m14 |
			// | m21 m22 m23 m24 |
			// | m31 m32 m33 m34 |
			// | m41 m42 m43 m44 |
			//
			// OpenGL (column-major)
			// B =
			// | m11 m21 m31 m41 |
			// | m12 m22 m32 m42 |
			// | m13 m23 m33 m43 |
			// | m14 m24 m34 m44 |
			GL.ProgramUniformMatrix4(Handle, UniformLayout.CurrentModelViewMatrix, false, ref matrix);
		}
		
		/// <summary>
		/// Set the texture matrix
		/// </summary>
		/// <param name="TextureMatrix"></param>
		public void SetCurrentTextureMatrix(Matrix4D TextureMatrix)
		{
			if (textureMatrixCached && TextureMatrix == lastTextureMatrix)
			{
				return;
			}
			textureMatrixCached = true;
			lastTextureMatrix = TextureMatrix;
			Matrix4 matrix = ConvertToMatrix4(TextureMatrix);
			GL.ProgramUniformMatrix4(Handle, UniformLayout.CurrentTextureMatrix, false, ref matrix);
		}

		public void SetIsLight(bool IsLight)
		{
			GL.ProgramUniform1(Handle, UniformLayout.IsLight, IsLight ? 1 : 0);
		}

		public void SetLightPosition(Vector3 LightPosition)
		{
			// Pre-normalized on CPU: shader uses uLight.position directly as a direction.
			// Vector3.Normalize() is a no-op on Zero, so the IsLight=false path stays safe.
			LightPosition.Normalize();
			GL.ProgramUniform3(Handle, UniformLayout.LightPosition, (float)LightPosition.X, (float)LightPosition.Y, (float)LightPosition.Z);
		}

		public void SetLightAmbient(Color24 LightAmbient)
		{
			GL.ProgramUniform3(Handle, UniformLayout.LightAmbient, LightAmbient.R / 255.0f, LightAmbient.G / 255.0f, LightAmbient.B / 255.0f);
		}

		public void SetLightDiffuse(Color24 LightDiffuse)
		{
			GL.ProgramUniform3(Handle, UniformLayout.LightDiffuse, LightDiffuse.R / 255.0f, LightDiffuse.G / 255.0f, LightDiffuse.B / 255.0f);
		}

		public void SetLightSpecular(Color24 LightSpecular)
		{
			GL.ProgramUniform3(Handle, UniformLayout.LightSpecular, LightSpecular.R / 255.0f, LightSpecular.G / 255.0f, LightSpecular.B / 255.0f);
		}

		public void SetLightModel(Vector4 LightModel)
		{
			GL.ProgramUniform4(Handle, UniformLayout.LightModel, (float)LightModel.X, (float)LightModel.Y, (float)LightModel.Z, (float)LightModel.W);
		}

		/// <summary>Sets the secondary moon light direction and colour (zero colour disables it).</summary>
		public void SetMoonLight(Vector3 Direction, Color24 Diffuse)
		{
			if (UniformLayout.MoonLight >= 0)
			{
				Direction.Normalize();
				GL.ProgramUniform4(Handle, UniformLayout.MoonLight,
					(float)Direction.X, (float)Direction.Y, (float)Direction.Z, 0.0f);
			}
			if (UniformLayout.MoonLightColor >= 0)
			{
				GL.ProgramUniform3(Handle, UniformLayout.MoonLightColor,
					Diffuse.R / 255.0f, Diffuse.G / 255.0f, Diffuse.B / 255.0f);
			}
		}

		/// <summary>Sets the number of active dynamic scene lights</summary>
		public void SetSceneLightCount(int count)
		{
			if (UniformLayout.SceneLightCount >= 0)
			{
				GL.ProgramUniform1(Handle, UniformLayout.SceneLightCount, count);
			}
		}

		/// <summary>Enables or disables the froxel light list</summary>
		public void SetUseFroxels(bool use)
		{
			if (UniformLayout.UseFroxels >= 0)
			{
				GL.ProgramUniform1(Handle, UniformLayout.UseFroxels, use ? 1 : 0);
			}
		}

		/// <summary>Sets the viewport size used to map fragments to froxel tiles</summary>
		public void SetFroxelViewport(float width, float height)
		{
			if (UniformLayout.FroxelViewport >= 0)
			{
				GL.ProgramUniform2(Handle, UniformLayout.FroxelViewport, width, height);
			}
		}

		/// <summary>Sets the near/far distances of the exponential froxel slices</summary>
		public void SetFroxelDepthRange(float near, float far)
		{
			if (UniformLayout.FroxelDepthRange >= 0)
			{
				GL.ProgramUniform2(Handle, UniformLayout.FroxelDepthRange, near, far);
			}
		}

		public void SetMaterialAmbient(Color32 MaterialAmbient)
		{
			GL.ProgramUniform4(Handle, UniformLayout.MaterialAmbient, MaterialAmbient.R / 255.0f, MaterialAmbient.G / 255.0f, MaterialAmbient.B / 255.0f, MaterialAmbient.A / 255.0f);
		}

		public void SetMaterialDiffuse(Color32 MaterialDiffuse)
		{
			GL.ProgramUniform4(Handle, UniformLayout.MaterialDiffuse, MaterialDiffuse.R / 255.0f, MaterialDiffuse.G / 255.0f, MaterialDiffuse.B / 255.0f, MaterialDiffuse.A / 255.0f);
		}

		public void SetMaterialSpecular(Color32 MaterialSpecular)
		{
			GL.ProgramUniform4(Handle, UniformLayout.MaterialSpecular, MaterialSpecular.R / 255.0f, MaterialSpecular.G / 255.0f, MaterialSpecular.B / 255.0f, MaterialSpecular.A / 255.0f);
		}

		// Accepts Color32 for API consistency, but only sends RGB (vec3) to the GLSL shader
		public void SetMaterialEmission(Color32 MaterialEmission)
		{
			if (emissionCached && MaterialEmission == lastEmission)
			{
				return;
			}
			emissionCached = true;
			lastEmission = MaterialEmission;
			GL.ProgramUniform3(Handle, UniformLayout.MaterialEmission, MaterialEmission.R / 255.0f, MaterialEmission.G / 255.0f, MaterialEmission.B / 255.0f);
		}

		public void SetMaterialShininess(float materialShininess)
		{
			if (materialShininess == lastShininess)
			{
				return;
			}
			lastShininess = materialShininess;
			GL.ProgramUniform1(Handle, UniformLayout.MaterialShininess, materialShininess);
		}

		public void SetMaterialFlags(MaterialFlags Flags)
		{
			if (Flags == lastMaterialFlags)
			{
				return;
			}
			lastMaterialFlags = Flags;
			GL.ProgramUniform1(Handle, UniformLayout.MaterialFlags, (int)Flags);
		}

		/// <summary>Binds the PBR map samplers to fixed texture units (call once after init)</summary>
		public void SetPBRMapUnits(int normalUnit, int occlusionUnit, int emissiveUnit, int armUnit, int specularUnit, int specularColorUnit)
		{
			if (UniformLayout.NormalMap >= 0) GL.ProgramUniform1(Handle, UniformLayout.NormalMap, normalUnit);
			if (UniformLayout.OcclusionMap >= 0) GL.ProgramUniform1(Handle, UniformLayout.OcclusionMap, occlusionUnit);
			if (UniformLayout.EmissiveMap >= 0) GL.ProgramUniform1(Handle, UniformLayout.EmissiveMap, emissiveUnit);
			if (UniformLayout.MetallicRoughnessMap >= 0) GL.ProgramUniform1(Handle, UniformLayout.MetallicRoughnessMap, armUnit);
			if (UniformLayout.SpecularMap >= 0) GL.ProgramUniform1(Handle, UniformLayout.SpecularMap, specularUnit);
			if (UniformLayout.SpecularColorMap >= 0) GL.ProgramUniform1(Handle, UniformLayout.SpecularColorMap, specularColorUnit);
		}

		public void SetPBRFactors(float metallic, float roughness)
		{
			if (UniformLayout.PBRMetallic >= 0) GL.ProgramUniform1(Handle, UniformLayout.PBRMetallic, metallic);
			if (UniformLayout.PBRRoughness >= 0) GL.ProgramUniform1(Handle, UniformLayout.PBRRoughness, roughness);
		}

		public void SetPBRTransmission(float transmission)
		{
			if (UniformLayout.PBRTransmission >= 0) GL.ProgramUniform1(Handle, UniformLayout.PBRTransmission, transmission);
		}

		public void SetPBRSpecular(float specularFactor, Vector3 specularColorFactor, float ior)
		{
			if (UniformLayout.PBRSpecular >= 0) GL.ProgramUniform1(Handle, UniformLayout.PBRSpecular, specularFactor);
			if (UniformLayout.PBRSpecularColor >= 0) GL.ProgramUniform3(Handle, UniformLayout.PBRSpecularColor, (float)specularColorFactor.X, (float)specularColorFactor.Y, (float)specularColorFactor.Z);
			if (UniformLayout.PBRIor >= 0) GL.ProgramUniform1(Handle, UniformLayout.PBRIor, ior);
		}

		public void SetPBREmissive(Color32 emissive)
		{
			if (UniformLayout.PBREmissive >= 0) GL.ProgramUniform3(Handle, UniformLayout.PBREmissive, emissive.R / 255.0f, emissive.G / 255.0f, emissive.B / 255.0f);
		}

		public void SetPBRMaps(int mapMask)
		{
			if (UniformLayout.PBRMaps >= 0) GL.ProgramUniform1(Handle, UniformLayout.PBRMaps, mapMask);
		}

		public void SetPBRScales(float normalScale, float occlusionStrength)
		{
			if (UniformLayout.PBRNormalScale >= 0) GL.ProgramUniform1(Handle, UniformLayout.PBRNormalScale, normalScale);
			if (UniformLayout.PBROcclusionStrength >= 0) GL.ProgramUniform1(Handle, UniformLayout.PBROcclusionStrength, occlusionStrength);
		}

		/// <summary>Binds the environment sampler to its unit (call once after init)</summary>
		public void SetEnvMapUnit(int unit)
		{
			if (UniformLayout.EnvMap >= 0) GL.ProgramUniform1(Handle, UniformLayout.EnvMap, unit);
		}

		public void SetEnvMaxLod(float maxLod)
		{
			if (UniformLayout.EnvMaxLod >= 0) GL.ProgramUniform1(Handle, UniformLayout.EnvMaxLod, maxLod);
		}

		public void SetHasEnv(bool hasEnv)
		{
			if (UniformLayout.HasEnv >= 0) GL.ProgramUniform1(Handle, UniformLayout.HasEnv, hasEnv ? 1 : 0);
		}

		/// <summary>Binds the world texture array sampler</summary>
		public void SetTextureArrayUnit(int unit)
		{
			if (UniformLayout.TextureArray >= 0) GL.ProgramUniform1(Handle, UniformLayout.TextureArray, unit);
		}

		/// <summary>Selects array sampling instead of the 2D albedo sampler</summary>
		public void SetUseTextureArray(bool use)
		{
			if (UniformLayout.UseTextureArray >= 0) GL.ProgramUniform1(Handle, UniformLayout.UseTextureArray, use ? 1 : 0);
		}

		/// <summary>Selects the array layer used by the next draws</summary>
		public void SetTextureLayer(int layer)
		{
			if (UniformLayout.TextureLayer >= 0) GL.ProgramUniform1(Handle, UniformLayout.TextureLayer, layer);
		}

		/// <summary>Binds the split-sum BRDF LUT sampler</summary>
		public void SetDfgLutUnit(int unit)
		{
			if (UniformLayout.HasDfgLut >= 0)
			{
				GL.ProgramUniform1(Handle, UniformLayout.HasDfgLut, 1);
			}
			if (UniformLayout.DfgLut >= 0) GL.ProgramUniform1(Handle, UniformLayout.DfgLut, unit);
		}

		/// <summary>Binds the prefiltered environment cubemap sampler</summary>
		public void SetPrefilteredEnvUnit(int unit, float maxLod)
		{
			if (UniformLayout.PrefilteredEnv >= 0) GL.ProgramUniform1(Handle, UniformLayout.PrefilteredEnv, unit);
			if (UniformLayout.HasPrefilteredEnv >= 0) GL.ProgramUniform1(Handle, UniformLayout.HasPrefilteredEnv, 1);
			if (UniformLayout.CubeMaxLod >= 0) GL.ProgramUniform1(Handle, UniformLayout.CubeMaxLod, maxLod);
		}

		/// <summary>Disables the prefiltered environment cubemap</summary>
		public void SetNoPrefilteredEnv()
		{
			if (UniformLayout.HasPrefilteredEnv >= 0) GL.ProgramUniform1(Handle, UniformLayout.HasPrefilteredEnv, 0);
		}

		public void SetCameraWorldPos(Vector3 position)
		{
			if (UniformLayout.CameraWorldPos >= 0) GL.ProgramUniform3(Handle, UniformLayout.CameraWorldPos, (float)position.X, (float)position.Y, (float)position.Z);
		}

		/// <summary>Binds the realistic-sky LUT to the aerial-perspective sampler.</summary>
		public void SetAerialSkyLutUnit(int unit)
		{
			if (UniformLayout.AerialSkyLut >= 0) GL.ProgramUniform1(Handle, UniformLayout.AerialSkyLut, unit);
		}

		/// <summary>Enables aerial perspective and uploads the world-space camera origin.</summary>
		public void SetAerialPerspective(bool enabled, Vector3 cameraPosition)
		{
			if (UniformLayout.AerialEnabled >= 0) GL.ProgramUniform1(Handle, UniformLayout.AerialEnabled, enabled ? 1 : 0);
			// Height fog uses the same camera origin even when aerial perspective is off,
			// so this must be uploaded unconditionally.
			if (UniformLayout.AerialCameraPos >= 0)
			{
				GL.ProgramUniform3(Handle, UniformLayout.AerialCameraPos,
					(float)cameraPosition.X, (float)cameraPosition.Y, (float)cameraPosition.Z);
			}
		}

		/// <summary>Enables hemispheric sky ambient instead of one flat ambient colour for every normal.</summary>
		public void SetHemisphereAmbient(bool enabled, float skyGain, float groundGain, float bias, float groundTint)
		{
			if (UniformLayout.HemisphereAmbient >= 0) GL.ProgramUniform1(Handle, UniformLayout.HemisphereAmbient, enabled ? 1 : 0);
			if (UniformLayout.HemisphereTuning >= 0)
			{
				GL.ProgramUniform4(Handle, UniformLayout.HemisphereTuning, skyGain, groundGain, bias, groundTint);
			}
		}

		/// <summary>True when the PBR path must tone map itself because no compositor pass will.</summary>
		public void SetTonemapInShader(bool enabled)
		{
			if (UniformLayout.TonemapInShader >= 0)
			{
				GL.ProgramUniform1(Handle, UniformLayout.TonemapInShader, enabled ? 1 : 0);
			}
		}

		public override void SetFog(bool enabled)
		{
			if (lastFogEnabled == enabled)
			{
				return;
			}
			lastFogEnabled = enabled;
			GL.ProgramUniform1(Handle, UniformLayout.IsFog, enabled ? 1 : 0);
		}

		public override void SetFog(Fog Fog)
		{
			GL.ProgramUniform1(Handle, UniformLayout.FogStart, Fog.Start);
			GL.ProgramUniform1(Handle, UniformLayout.FogEnd, Fog.End);
			GL.ProgramUniform3(Handle, UniformLayout.FogColor, Fog.Color.R / 255.0f, Fog.Color.G / 255.0f, Fog.Color.B / 255.0f);
			GL.ProgramUniform1(Handle, UniformLayout.FogIsLinear, Fog.IsLinear ? 1 : 0);
			GL.ProgramUniform1(Handle, UniformLayout.FogDensity, Fog.Density);
		}
		
		public void DisableTexturing()
		{
			if (Renderer.LastBoundTexture != Renderer.whitePixel.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp]) 
			{
				/*
				 * If we do not want to use a texture, set a single white pixel instead
				 * This eliminates some shader branching, and is marginally faster in some cases
				 */
				Renderer.currentHost.LoadTexture(ref Renderer.whitePixel, OpenGlTextureWrapMode.ClampClamp);
				GL.BindTexture(TextureTarget.Texture2D, Renderer.whitePixel.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp].Name);
				Renderer.LastBoundTexture = Renderer.whitePixel.OpenGlTextures[(int) OpenGlTextureWrapMode.ClampClamp];
			}
		}

		public void SetTexture(int textureUnit)
		{
			GL.ProgramUniform1(Handle, UniformLayout.Texture, textureUnit);
		}

		private float lastBrightness;
		// Uniforms are per-program state, so avoid re-sending values which have not changed.
		private float lastOpacity = float.NaN;
		private float lastShininess = float.NaN;
		private MaterialFlags lastMaterialFlags = (MaterialFlags)(-1);
		private Color32 lastEmission;
		private bool emissionCached;
		private bool? lastFogEnabled;
		private int lastAlphaFunction = -1;
		private float lastAlphaComparison;
		private bool textureMatrixCached;
		private Matrix4D lastTextureMatrix;

		public void SetBrightness(float brightness)
		{
			if(brightness == lastBrightness)
			{
				return;
			}
			lastBrightness = brightness;
			GL.ProgramUniform1(Handle, UniformLayout.Brightness, brightness);
		}

		public void SetOpacity(float opacity)
		{
			if (opacity == lastOpacity)
			{
				return;
			}
			lastOpacity = opacity;
			GL.ProgramUniform1(Handle, UniformLayout.Opacity, opacity);
		}

		public void SetObjectIndex(int objectIndex)
		{
			GL.ProgramUniform1(Handle, UniformLayout.ObjectIndex, objectIndex);
		}

		public void SetPoint(Vector2 point)
		{
			GL.ProgramUniform2(Handle, UniformLayout.Point, (float)point.X, (float)point.Y);
		}

		public void SetSize(Vector2 size)
		{
			GL.ProgramUniform2(Handle, UniformLayout.Size, (float)size.X, (float) size.Y);
		}

		/// <summary>Sets the rectangle vertex transform (cos/sin rotation, pivot point, scale). Programs without these uniforms ignore the call.</summary>
		public void SetTransform(Vector2 rotateCosSin, Vector2 pivot, Vector2 scale)
		{
			if (UniformLayout.TransformRotate != -1) GL.ProgramUniform2(Handle, UniformLayout.TransformRotate, (float)rotateCosSin.X, (float)rotateCosSin.Y);
			if (UniformLayout.TransformPivot != -1) GL.ProgramUniform2(Handle, UniformLayout.TransformPivot, (float)pivot.X, (float)pivot.Y);
			if (UniformLayout.TransformScale != -1) GL.ProgramUniform2(Handle, UniformLayout.TransformScale, (float)scale.X, (float)scale.Y);
		}

		/// <summary>Sets the exact GLUI affine vertex transform (2x2 columns + translation, pixel space). Programs without these uniforms ignore the call.</summary>
		public void SetTransformAffine(Vector2 matCol0, Vector2 matCol1, Vector2 offset)
		{
			if (UniformLayout.TransformMat0 != -1) GL.ProgramUniform2(Handle, UniformLayout.TransformMat0, (float)matCol0.X, (float)matCol0.Y);
			if (UniformLayout.TransformMat1 != -1) GL.ProgramUniform2(Handle, UniformLayout.TransformMat1, (float)matCol1.X, (float)matCol1.Y);
			if (UniformLayout.TransformOffset != -1) GL.ProgramUniform2(Handle, UniformLayout.TransformOffset, (float)offset.X, (float)offset.Y);
		}

		public void SetColor(Color128 color)
		{
			GL.ProgramUniform4(Handle, UniformLayout.Color, color.R, color.G, color.B, color.A);
		}

		public void SetCoordinates(Vector2 coordinates)
		{
			GL.ProgramUniform2(Handle, UniformLayout.Coordinates, (float)coordinates.X, (float)coordinates.Y);
		}

		/// <summary>Sets the rounded-corner radius (pixels) for rectangle draws; 0 = square</summary>
		public void SetRadius(float radius)
		{
			if (UniformLayout.Radius != -1)
			{
				GL.ProgramUniform1(Handle, UniformLayout.Radius, radius);
			}
		}

		/// <summary>Sets the per-corner round mask (x=TL y=TR z=BR w=BL, 1=round 0=square)</summary>
		public void SetCorners(Vector4 corners)
		{
			if (UniformLayout.Corners != -1)
			{
				GL.ProgramUniform4(Handle, UniformLayout.Corners, (float)corners.X, (float)corners.Y, (float)corners.Z, (float)corners.W);
			}
		}

		/// <summary>Maps the sampled texture sub-rect; pass (0,0)/(1,1) for a full texture.</summary>
		public void SetTextureWindow(Vector2 offset, Vector2 scale)
		{
			if (UniformLayout.TextureOffset != -1) GL.ProgramUniform2(Handle, UniformLayout.TextureOffset, (float)offset.X, (float)offset.Y);
			if (UniformLayout.TextureScale != -1) GL.ProgramUniform2(Handle, UniformLayout.TextureScale, (float)scale.X, (float)scale.Y);
		}

		/// <summary>Sets the second gradient colour and direction; a zero direction disables the gradient.</summary>
		public void SetGradient(Color128 color, Vector2 direction)
		{
			if (UniformLayout.GradientColor != -1) GL.ProgramUniform4(Handle, UniformLayout.GradientColor, color.R, color.G, color.B, color.A);
			if (UniformLayout.GradientDir != -1) GL.ProgramUniform2(Handle, UniformLayout.GradientDir, (float)direction.X, (float)direction.Y);
		}

		/// <summary>Sets an inner SDF border; a zero width disables it.</summary>
		public void SetBorder(Color128 color, float width)
		{
			if (UniformLayout.BorderColor != -1) GL.ProgramUniform4(Handle, UniformLayout.BorderColor, color.R, color.G, color.B, color.A);
			if (UniformLayout.Border != -1) GL.ProgramUniform2(Handle, UniformLayout.Border, width, width > 0f ? 1f : 0f);
		}

		/// <summary>Configures a soft shadow silhouette pass.</summary>
		public void SetShadow(Color128 color, float offsetX, float offsetY, float softness, float intensity, float inset, bool shadowMode)
		{
			if (UniformLayout.Shadow != -1) GL.ProgramUniform4(Handle, UniformLayout.Shadow, offsetX, offsetY, softness, intensity);
			if (UniformLayout.ShadowColor != -1) GL.ProgramUniform4(Handle, UniformLayout.ShadowColor, color.R, color.G, color.B, color.A);
			if (UniformLayout.ShadowInset != -1) GL.ProgramUniform1(Handle, UniformLayout.ShadowInset, inset);
			if (UniformLayout.ShadowMode != -1) GL.ProgramUniform1(Handle, UniformLayout.ShadowMode, shadowMode ? 1 : 0);
		}

		public void SetAtlasLocation(Vector4 atlasLocation)
		{
			GL.ProgramUniform4(Handle, UniformLayout.AtlasLocation, (float)atlasLocation.X, (float)atlasLocation.Y, (float)atlasLocation.Z, (float)atlasLocation.W);
		}

		public override void SetAlphaFunction(AlphaFunction alphaFunction, float alphaComparison)
		{
			if ((int)alphaFunction == lastAlphaFunction && alphaComparison == lastAlphaComparison)
			{
				return;
			}
			lastAlphaFunction = (int)alphaFunction;
			lastAlphaComparison = alphaComparison;
			GL.ProgramUniform2(Handle, UniformLayout.AlphaFunction, lastAlphaFunction, alphaComparison);
		}

		public override void SetAlphaTest(bool enabled)
		{
			if (!enabled)
			{
				SetAlphaFunction(AlphaFunction.Never, 1.0f);
			}
		}

		public override void SetAlphaToCoverage(bool enabled)
		{
			GL.ProgramUniform1(Handle, UniformLayout.AlphaToCoverage, enabled ? 1 : 0);
		}

		public void SetShadowEnabled(bool enabled)
		{
			GL.ProgramUniform1(Handle, uShadowEnabledLocation, enabled ? 1 : 0);
		}

		/// <summary>Resolves a per-cascade uniform location. Returns -1 for out-of-range cascades.</summary>
		private static int CascadeLocation(int[] locations, int cascade)
		{
			if (cascade < 0 || cascade >= locations.Length) return -1;
			return locations[cascade];
		}

		public void SetCascadeLightSpaceMatrix(int cascade, Matrix4D matrix)
		{
			int loc = CascadeLocation(uLightSpaceMatrixLocations, cascade);
			if (loc == -1) return;
			Matrix4 OpenTKMatrix = ConvertToMatrix4(matrix);
			GL.ProgramUniformMatrix4(Handle, loc, false, ref OpenTKMatrix);
		}

		public void SetCascadeShadowMapUnit(int cascade, int textureUnit)
		{
			int loc = CascadeLocation(uShadowMapLocations, cascade);
			if (loc == -1) return;
			GL.ProgramUniform1(Handle, loc, textureUnit);
		}

		/// <summary>
		/// Supplies one cascade's rectangle in the shadow atlas: xy = UV origin, zw = UV size,
		/// plus the size of one atlas texel (used to keep PCF taps inside the tile).
		/// </summary>
		public void SetShadowTile(int cascade, Vector4 rect, Vector2 texelSize)
		{
			int rectLocation = CascadeLocation(uShadowTileRectLocations, cascade);
			if (rectLocation != -1)
			{
				GL.ProgramUniform4(Handle, rectLocation, (float)rect.X, (float)rect.Y, (float)rect.Z, (float)rect.W);
			}
			int texelLocation = CascadeLocation(uShadowTileTexelSizeLocations, cascade);
			if (texelLocation != -1)
			{
				GL.ProgramUniform2(Handle, texelLocation, (float)texelSize.X, (float)texelSize.Y);
			}
		}

		public void SetShadowSplitDistance(int cascade, float distance)
		{
			int loc = CascadeLocation(uShadowSplitLocations, cascade);
			if (loc == -1) return;
			GL.ProgramUniform1(Handle, loc, distance);
		}

		public void SetCascadeBias(int cascade, float bias)
		{
			int loc = CascadeLocation(uShadowBiasLocations, cascade);
			if (loc == -1) return;
			GL.ProgramUniform1(Handle, loc, bias);
		}

		public void SetNormalBias(int cascade, float bias)
		{
			int loc = CascadeLocation(uShadowNormalBiasLocations, cascade);
			if (loc == -1) return;
			GL.ProgramUniform1(Handle, loc, bias);
		}

		/// <summary>Sets per-cascade world-space texel size for true normal offset in the vertex shader.</summary>
		public void SetTexelWorldSize(int cascade, float worldSize)
		{
			int loc = CascadeLocation(uShadowTexelWorldSizeLocations, cascade);
			if (loc != -1) GL.ProgramUniform1(Handle, loc, worldSize);
		}

		public void SetShadowCascadeCount(int count)
		{
			GL.ProgramUniform1(Handle, uShadowCascadeCountLocation, count);
		}

		/// <summary>
		/// Marks one cascade as valid for this frame. Cascades skipped by the staggered cache
		/// update stay disabled so the receiver falls through to a coarser cascade instead of
		/// sampling a stale tile that no longer covers the visible area.
		/// </summary>
		public void SetShadowCascadeEnabled(int cascade, bool enabled)
		{
			int loc = CascadeLocation(uShadowCascadeEnabledLocations, cascade);
			if (loc != -1) GL.ProgramUniform1(Handle, loc, enabled ? 1 : 0);
		}

		/// <summary>
		/// Receiver-plane depth bias in normalised light-space units. Applied in the fragment
		/// shader against the interpolated light-space depth gradient, which is far cheaper than
		/// inflating the caster geometry and does not leak shadow from thin casters.
		/// </summary>
		public void SetShadowReceiverBias(float bias)
		{
			if (uShadowReceiverBiasLocation != -1) GL.ProgramUniform1(Handle, uShadowReceiverBiasLocation, bias);
		}

		public void SetShadowStrength(float strength)
		{
			GL.ProgramUniform1(Handle, uShadowStrengthLocation, strength);
		}

		public void SetShadowSmooth(bool smooth)
		{
			if (uShadowSmoothLocation != -1) GL.ProgramUniform1(Handle, uShadowSmoothLocation, smooth ? 1 : 0);
		}

		public void SetShadowFilterRadius(float radius)
		{
			if (uShadowFilterRadiusLocation != -1) GL.ProgramUniform1(Handle, uShadowFilterRadiusLocation, radius);
		}

		/// <summary>Sets the angular diameter of the directional light source in radians (0 = fixed radius).</summary>
		public void SetShadowLightAngle(float radians)
		{
			if (uShadowLightAngleLocation != -1) GL.ProgramUniform1(Handle, uShadowLightAngleLocation, radians);
		}

		/// <summary>Enables sampling of the GL 4.3 compute-blurred depth instead of the 4.1 PCF loop.</summary>
		public void SetShadowFiltered(bool enabled)
		{
			if (uShadowFilteredLocation != -1) GL.ProgramUniform1(Handle, uShadowFilteredLocation, enabled ? 1 : 0);
		}

		public void SetCascadeFilterUnit(int cascade, int textureUnit)
		{
			int loc = CascadeLocation(uShadowFilterLocations, cascade);
			if (loc != -1) GL.ProgramUniform1(Handle, loc, textureUnit);
		}

		public void SetCurrentViewMatrix(Matrix4D viewMatrix)
		{
			Matrix4 matrix = ConvertToMatrix4(viewMatrix);
			GL.ProgramUniformMatrix4(Handle, uCurrentViewMatrixLocation, false, ref matrix);
		}

		/// <summary>Selects whether the vertex shader should read the per-instance matrix block (via gl_InstanceID) instead of the uniform modelview matrix.</summary>
		public void SetInstanced(bool enabled)
		{
			if (uInstancedLocation != -1)
			{
				GL.ProgramUniform1(Handle, uInstancedLocation, enabled ? 1 : 0);
			}
		}
		#endregion
	}
}
