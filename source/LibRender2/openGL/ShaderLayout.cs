namespace LibRender2
{
	/// <summary>
	/// Vertex layout
	/// </summary>
	public class VertexLayout
	{
		/// <summary>
		/// The handle of "iPosition" within the shader
		/// </summary>
		public short Position = -1;

		/// <summary>
		/// The handle of "iNormal" within the shader
		/// </summary>
		public short Normal = -1;

		/// <summary>
		/// The handle of "iUv" within the shader
		/// </summary>
		public short UV = -1;

		/// <summary>
		/// The handle of "iColor" within the shader
		/// </summary>
		public short Color = -1;

		/// <summary>
		/// The handle of "iMatrixChain" within the shader
		/// </summary>
		public short MatrixChain = -1;
	}

	public class UniformLayout
	{
		/// <summary>
		/// The handle of "uCurrentProjectionMatrix" within the shader
		/// </summary>
		public short CurrentAnimationMatricies = -1;

		/// <summary>
		/// The handle of "uCurrentProjectionMatrix" within the shader
		/// </summary>
		public short CurrentProjectionMatrix = -1;

		/// <summary>
		/// The handle of "uCurrentModelViewMatrix" within the shader
		/// </summary>
		public short CurrentModelViewMatrix = -1;
		
		/// <summary>
		/// The handle of "uCurrentTextureMatrix" within the shader
		/// </summary>
		public short CurrentTextureMatrix = -1;

		/// <summary>
		/// The handle of "uIsLight" within the shader
		/// </summary>
		public short IsLight = -1;

		/// <summary>
		/// The handle of "uLight.position" within the shader
		/// </summary>
		public short LightPosition = -1;

		/// <summary>
		/// The handle of "uLight.ambient" within the shader
		/// </summary>
		public short LightAmbient = -1;

		/// <summary>
		/// The handle of "uLight.diffuse" within the shader
		/// </summary>
		public short LightDiffuse = -1;

		/// <summary>
		/// The handle of "uLight.specular" within the shader
		/// </summary>
		public short LightSpecular = -1;

		/// <summary>
		/// The handle of "uLight.lightModel" within the shader
		/// </summary>
		public short LightModel = -1;

		/// <summary>The handle of "uMoonLight" within the shader</summary>
		public short MoonLight = -1;

		/// <summary>The handle of "uMoonLightColor" within the shader</summary>
		public short MoonLightColor = -1;

		/// <summary>
		/// The handle of "uSceneLightCount" within the shader
		/// </summary>
		public short SceneLightCount = -1;

		/// <summary>The handle of "uUseFroxels" within the shader</summary>
		public short UseFroxels = -1;

		/// <summary>The handle of "uFroxelViewport" within the shader</summary>
		public short FroxelViewport = -1;

		/// <summary>The handle of "uFroxelDepthRange" within the shader</summary>
		public short FroxelDepthRange = -1;

		/// <summary>The handle of "uDfgLut" within the shader</summary>
		public short DfgLut = -1;

		/// <summary>The handle of "uPrefilteredEnv" within the shader</summary>
		public short PrefilteredEnv = -1;

		/// <summary>The handle of "uTextureArray" within the shader</summary>
		public short TextureArray = -1;

		/// <summary>The handle of "uUseTextureArray" within the shader</summary>
		public short UseTextureArray = -1;

		/// <summary>The handle of "uTextureLayer" within the shader</summary>
		public short TextureLayer = -1;

		/// <summary>The handle of "uHasDfgLut" within the shader</summary>
		public short HasDfgLut = -1;

		/// <summary>The handle of "uHasPrefilteredEnv" within the shader</summary>
		public short HasPrefilteredEnv = -1;

		/// <summary>The handle of "uCubeMaxLod" within the shader</summary>
		public short CubeMaxLod = -1;

		/// <summary>
		/// The handle of "uMaterial.ambient" within the shader
		/// </summary>
		public short MaterialAmbient = -1;

		/// <summary>
		/// The handle of "uMaterial.diffuse" within the shader
		/// </summary>
		public short MaterialDiffuse = -1;

		/// <summary>
		/// The handle of "uMaterial.specular" within the shader
		/// </summary>
		public short MaterialSpecular = -1;

		/// <summary>
		/// The handle of "uMaterial.emission" within the shader
		/// </summary>
		public short MaterialEmission = -1;

		/// <summary>
		/// The handle of "uMaterial.shininess" within the shader
		/// </summary>
		public short MaterialShininess = -1;

		/// <summary>
		/// The handle of "uMaterial.flags" within the shader
		/// </summary>
		public short MaterialFlags = -1;

		/// <summary>
		/// The handle of "uIsAdditive" within the shader
		/// </summary>
		public short MaterialIsAdditive = -1;

		/// <summary>
		/// The handle of "uIsFog" within the shader
		/// </summary>
		public short IsFog = -1;

		/// <summary>
		/// The handle of "uFogStart" within the shader
		/// </summary>
		public short FogStart = -1;

		/// <summary>
		/// The handle of "uFogEnd" within the shader
		/// </summary>
		public short FogEnd = -1;

		/// <summary>
		/// The handle of "uFogColor" within the shader
		/// </summary>
		public short FogColor = -1;

		/// <summary>
		/// The handle of "uFogIsLinear" within the shader
		/// </summary>
		public short FogIsLinear = -1;

		/// <summary>
		/// The handle of "uFogDensity" within the shader
		/// </summary>
		public short FogDensity = -1;
		
		/// <summary>
		/// The handle of "uTexture" within the shader
		/// </summary>
		public short Texture = -1;

		/// <summary>
		/// The handle of "uBrightness" within the shader
		/// </summary>
		public short Brightness = -1;

		/// <summary>
		/// The handle of "uOpacity" within the shader
		/// </summary>
		public short Opacity = -1;

		/// <summary>
		/// The handle of "uObjectIndex" within the shader
		/// </summary>
		public short ObjectIndex = -1;

		/// <summary>
		/// The handle "uPoint" within the shader
		/// </summary>
		public short Point = -1;

		/// <summary>
		/// The handle of "uSize" within the shader
		/// </summary>
		public short Size;

		/// <summary>Handles for the rectangle vertex transform (GLUI Godot-style rotation/scale around a pivot; identity by default). -1 when the program lacks them.</summary>
		public short TransformRotate = -1;
		public short TransformPivot = -1;
		public short TransformScale = -1;

		/// <summary>Handles for the exact GLUI affine draw transform (matrix columns + translation). -1 when the program lacks them.</summary>
		public short TransformMat0 = -1;
		public short TransformMat1 = -1;
		public short TransformOffset = -1;

		/// <summary>
		/// The handle of "uColor" within the shader
		/// </summary>
		public short Color;

		/// <summary>
		/// The handle of "uCoordinates" within the shader
		/// </summary>
		public short Coordinates;

		/// <summary>
		/// The handle of "uRadius" (rounded-corner radius in pixels, 0 = square) within the shader
		/// </summary>
		public short Radius = -1;

		/// <summary>
		/// The handle of "uCorners" (per-corner round mask: x=TL y=TR z=BR w=BL) within the shader
		/// </summary>
		public short Corners = -1;

		/// <summary>Sub-rect mapping for backdrop textures; defaults to (0,0)/(1,1).</summary>
		public short TextureOffset = -1;
		public short TextureScale = -1;

		/// <summary>Style handles for rectangle gradients, borders and soft shadows.</summary>
		public short GradientColor = -1;
		public short GradientDir = -1;
		public short BorderColor = -1;
		public short Border = -1;
		public short Shadow = -1;
		public short ShadowColor = -1;
		public short ShadowInset = -1;
		public short ShadowMode = -1;

		/// <summary>
		/// The handle of "uAtlasLocation" within the shader
		/// </summary>
		public short AtlasLocation;

		/// <summary>
		/// The handle of "uAlphaFunction" within the shader
		/// </summary>
		public short AlphaFunction;

		/// <summary>
		/// The handle of "uAlphaToCoverage" within the shader
		/// </summary>
		public short AlphaToCoverage = -1;

		/// <summary>Handle of "uTonemapInShader" (1 when PBR must display-encode itself)</summary>
		public short TonemapInShader = -1;

		/// <summary>
		/// The handle of "uLightSpaceMatrix0" within the shader
		/// </summary>
		public short LightSpaceMatrix0 = -1;

		/// <summary>
		/// The handle of "uLightSpaceMatrix1" within the shader
		/// </summary>
		public short LightSpaceMatrix1 = -1;

		/// <summary>
		/// The handle of "uLightSpaceMatrix2" within the shader
		/// </summary>
		public short LightSpaceMatrix2 = -1;

		/// <summary>
		/// The handle of "uShadowMap0" within the shader
		/// </summary>
		public short ShadowMap0 = -1;

		/// <summary>
		/// The handle of "uShadowMap1" within the shader
		/// </summary>
		public short ShadowMap1 = -1;

		/// <summary>
		/// The handle of "uShadowMap2" within the shader
		/// </summary>
		public short ShadowMap2 = -1;

		/// <summary>
		/// The handle of "uCurrentViewMatrix" within the shader
		/// </summary>
		public short CurrentViewMatrix = -1;

		/// <summary>Handles for the PBR metallic-roughness path (-1 when the program has no PBR path)</summary>
		public short PBRMetallic = -1;
		public short PBRRoughness = -1;
		public short PBREmissive = -1;
		public short NormalMap = -1;
		public short OcclusionMap = -1;
		public short EmissiveMap = -1;
		public short MetallicRoughnessMap = -1;
		public short PBRMaps = -1;
		public short PBRNormalScale = -1;
		public short PBROcclusionStrength = -1;
		public short EnvMap = -1;
		public short EnvMaxLod = -1;
		public short HasEnv = -1;
		public short CameraWorldPos = -1;
		public short PBRTransmission = -1;
		public short PBRIor = -1;
		public short PBRSpecular = -1;
		public short PBRSpecularColor = -1;
		public short SpecularMap = -1;
		public short SpecularColorMap = -1;

		/// <summary>Aerial perspective: sky LUT sampler, enable flag and world-space camera position</summary>
		public short AerialSkyLut = -1;
		public short AerialEnabled = -1;
		public short AerialCameraPos = -1;

		/// <summary>Hemispheric sky ambient: enable flag and tunable sky/ground/bias values</summary>
		public short HemisphereAmbient = -1;
		public short HemisphereTuning = -1;
	}
}
