using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Objects;
using OpenBveApi.Routes;
using OpenBveApi.Trains;
using OpenBveApi.Interface;

namespace OpenBveApi
{
	/// <summary>Coarse presets for the textured Milky Way band.</summary>
	public enum MilkyWayPreset
	{
		Off,
		Faint,
		Realistic,
		Bright,
		Cinematic
	}

	/// <summary>Cloud rendering mode used by the realistic sky. Every mode is switchable at runtime.</summary>
	public enum CloudMode
	{
		/// <summary>No clouds.</summary>
		Off,
		/// <summary>Panning two-dimensional layer projected onto a virtual plane at the cloud altitude.</summary>
		Clouds2D,
		/// <summary>Half-res raymarched 3D cloud deck with a shared cirrus layer.</summary>
		Volumetric
	}

	/// <summary>Coarse cloud looks. A preset writes every look parameter; editing a slider afterwards switches back to Custom.</summary>
	public enum CloudPreset
	{
		/// <summary>Whatever the sliders currently say. Never applied automatically.</summary>
		Custom,
		/// <summary>Almost clear with a few small clouds.</summary>
		Clear,
		/// <summary>Small scattered cumulus on a blue sky.</summary>
		Scattered,
		/// <summary>Half covered with a high cirrus deck above.</summary>
		Broken,
		/// <summary>Full flat grey lid.</summary>
		Overcast,
		/// <summary>Very dense, dark and fast moving.</summary>
		Storm
	}

	/// <summary>Defines the base shared options to be passed to the Renderer etc.</summary>
	public abstract class BaseOptions
	{
		/// <summary>The ISO 639-1 code for the current user interface language</summary>
		public string LanguageCode;
		/// <summary>Whether the program is to be run in full-screen mode</summary>
		public bool FullscreenMode;
		/// <summary>Whether the program is to be rendered using vertical synchronisation</summary>
		public bool VerticalSynchronization;
		/// <summary>The screen width (Windowed Mode)</summary>
		public int WindowWidth;
		/// <summary>The screen height (Windowed Mode)</summary>
		public int WindowHeight;
		/// <summary>The screen width (Fullscreen Mode)</summary>
		public int FullscreenWidth;
		/// <summary>The screen height (Fullscreen Mode)</summary>
		public int FullscreenHeight;
		/// <summary>The number of bits per pixel (Only relevant in fullscreen mode)</summary>
		public int FullscreenBits;
		/// <summary>The current pixel interpolation mode </summary>
		public InterpolationMode Interpolation;
		/// <summary>The current transparency quality mode</summary>
		public TransparencyMode TransparencyMode;
		/// <summary>Instanced rendering of alpha faces. 0 = off, 1 = order independent, 2 = approximate.</summary>
		public int InstancedAlpha = 1;
		/// <summary>The level of anisotropic filtering to be applied</summary>
		public int AnisotropicFilteringLevel;
		/// <summary>The maximum level of anisotropic filtering supported by the system</summary>
		public int AnisotropicFilteringMaximum;
		/// <summary>The level of antialiasing to be applied</summary>
		public int AntiAliasingLevel;
		/// <summary>The parser to use for Microsoft DirectX objects</summary>
		public XParsers CurrentXParser;
		/// <summary>The parser to use for Wavefront Obj objects</summary>
		public ObjParsers CurrentObjParser;
		/// <summary>Enables / disables various hacks for BVE related content</summary>
		public bool EnableBveTsHacks;
		/// <summary>Stores whether to use fuzzy matching for transparency colors (Matches BVE2 / BVE4 behaviour)</summary>
		public bool OldTransparencyMode;
		/// <summary>The viewing distance in meters</summary>
		public int ViewingDistance;
		/// <summary>The size of a leaf when using QuadTree visibility</summary>
		public int QuadTreeLeafSize;
		/// <summary>Whether toppling is enabled</summary>
		public bool Toppling;
		/// <summary>Whether derailments are enabled</summary>
		public bool Derailments;
		/// <summary>The number 1km/h must be multiplied by to produce your desired speed units, or 0.0 to disable this</summary>
		public double SpeedConversionFactor = 0.0;
		/// <summary>The unit of speed displayed in in-game messages</summary>
		public string UnitOfSpeed = "km/h";
		/// <summary>The default mode for the train's safety system to start in</summary>
		public TrainStartMode TrainStart = TrainStartMode.EmergencyBrakesAts;
		/// <summary>The initial destination for any train within the game</summary>
		public int InitialDestination = -1;
		/// <summary>The initial camera viewpoint</summary>
		public int InitialViewpoint = 0;
		/// <summary>The speed limit for any preceding AI trains</summary>
		public double PrecedingTrainSpeedLimit = double.PositiveInfinity;
		/// <summary>The name of the current train</summary>
		public string TrainName = "";
		/// <summary>The current compatibility signal set</summary>
		public string CurrentCompatibilitySignalSet;
		/// <summary>Allows a forwards compatible context to be forced</summary>
		public bool ForceForwardsCompatibleContext;
		/*
		 * Note: Object optimisation takes time whilst loading, but may increase the render performance of an
		 * object by checking for duplicate vertices etc.
		 */
		/// <summary>The minimum number of vertices for basic optimisation to be performed on an object</summary>
		public int ObjectOptimizationBasicThreshold;
		/// <summary>The maximum number of sounds playing at any one time</summary>
		public int SoundNumber;
		/// <summary>Shadow map resolution per cascade. Off disables shadows.</summary>
		public ShadowMapResolution ShadowResolution = ShadowMapResolution.Off;
		/// <summary>Maximum distance from the camera at which shadows appear.</summary>
		public ShadowDistance ShadowDrawDistance = ShadowDistance.Medium;
		/// <summary>Number of shadow cascades.</summary>
		public ShadowCascadeCount ShadowCascades = ShadowCascadeCount.Three;
		/// <summary>Shadow darkness strength. 0.0 = invisible, 1.0 = full black.</summary>
		public double ShadowStrength = 0.7;
		/// <summary>Shadow bias to prevent shadow acne.</summary>
		public double ShadowBias = 0.000100;
		/// <summary>Shadow normal bias in shadow-map texels (Unity-style). Typical 0.3-1.0; higher detaches shadows.</summary>
		public double ShadowNormalBias = 0.8;
		/// <summary>Whether to filter shadow casters per cascade to improve performance.</summary>
		public bool ShadowFilterCascades = true;
		/// <summary>Whether to show the loading progress bar</summary>
		public bool LoadingProgressBar = true;
		/// <summary>Whether to show the loading logo</summary>
		public bool LoadingLogo = true;
		/// <summary>Whether to show the loading background</summary>
		public bool LoadingBackground = true;
		/// <summary>Whether smooth (Vogel disk + IGN) shadow filtering is enabled. If false, sharp 4-tap grid is used.</summary>
		public bool ShadowSmooth = false;
		/// <summary>Whether far cascades progressively use a lower resolution. If false, every cascade uses the selected resolution.</summary>
		public bool ShadowAutoCascadeResolution = true;
		/// <summary>Use 24-bit depth for the shadow atlas instead of the default 16-bit. Costs more VRAM but reduces depth banding.</summary>
		public bool ShadowHighPrecision = false;
		/// <summary>Shadow filter radius in texels for smooth mode (1.0 = sharper, 2.5 = softer).</summary>
		public double ShadowFilterRadius = 1.5;
		/// <summary>Angular diameter of the directional light source in degrees (the sun is about 0.53).
		/// <para>0 keeps the fixed texel radius; larger values give a wider world-space penumbra.</para></summary>
		public double ShadowLightAngle = 0.53;
		/// <summary>Use a physically based precomputed sky (Nishita-style single scattering LUT) instead of the route background.</summary>
		public bool RealisticSky = false;
		/// <summary>Use the current sky colour as ambient light (Godot/UE-style sky light) instead of the route ambient colour.</summary>
		public bool UseSkyAmbientLight = false;
		/// <summary>Display transform used by both the in-shader scene path and the HDR compositor tone map.</summary>
		public ToneMappingOperator ToneMapOperator = ToneMappingOperator.ACES;
		/// <summary>
		/// Blender view look for the selected operator. Not every look applies to every
		/// operator; see ToneMapping.AvailableLooks. Resolved with ToneMapping.SanitizeLook.
		/// </summary>
		public ToneMappingLook ToneMapLook = ToneMappingLook.None;

		// Physical sky and atmosphere tunings. These are runtime values, unlike the baked
		// scattering tables, so they can be adjusted live from the GL options menu.
		/// <summary>Angular diameter of the sun disc in degrees. The real sun is about 0.53.</summary>
		public double SunDiscDiameter = 0.5357;
		/// <summary>Brightness multiplier for the sun disc.</summary>
		public double SunDiscBrightness = 1.0;
		/// <summary>Scale from average upper-hemisphere sky radiance to the ambient colour.</summary>
		public double SkyAmbientLevel = 340.0;
		/// <summary>Fraction of sky hue kept in the ambient colour; 0 is neutral, 1 is full sky blue.</summary>
		public double SkyAmbientTint = 0.2;
		/// <summary>Strength of the high-sun ambient compression; 0 disables it.</summary>
		public double SkyAmbientShoulder = 0.8;
		/// <summary>Use a sky/ground hemisphere instead of one flat ambient colour.</summary>
		public bool HemisphereAmbient = false;
		/// <summary>Brightness of the sky end of the hemispheric ambient.</summary>
		public double HemisphereSkyGain = 1.6;
		/// <summary>Brightness of the ground bounce end of the hemispheric ambient.</summary>
		public double HemisphereGroundGain = 0.5;
		/// <summary>Sky bias of the hemispheric ambient; 0.5 is a straight hemisphere.</summary>
		public double HemisphereBias = 0.68;
		/// <summary>Enable exponential height fog lit by the sky atmosphere.</summary>
		public bool AtmosphericFog = false;
		/// <summary>Height fog density per metre at the fog origin.</summary>
		public double FogDensity = 0.00018;
		/// <summary>Height fog density falloff scale in metres.</summary>
		public double FogScaleHeight = 120.0;
		/// <summary>World height of the fog density origin in metres.</summary>
		public double FogOriginHeight = 3.0;
		/// <summary>Distance at which height fog starts in metres.</summary>
		public double FogStartDistance = 4.0;
		/// <summary>Sun glow lobe exponent for height fog inscattering.</summary>
		public double FogGlowExponent = 22.0;
		/// <summary>Strength of the sun glow in height fog inscattering.</summary>
		public double FogGlowStrength = 0.55;
		/// <summary>Amount of atmospheric sky colour in height fog inscattering.</summary>
		public double FogInscatter = 0.75;
		/// <summary>Brightness multiplier for the procedural night sky as drawn by the camera.</summary>
		public double NightSkyBrightness = 1.0;
		/// <summary>Strength of the airglow floor that keeps a moonless sky above black.</summary>
		public double NightAirglowStrength = 1.0;
		/// <summary>Strength of the blue-grey ambient fill used for night shadows.</summary>
		public double NightAmbientFill = 1.0;
		/// <summary>Brightness multiplier for procedural stars.</summary>
		public double StarIntensity = 1.0;
		/// <summary>Enable distance-based aerial perspective on opaque geometry.</summary>
		public bool AerialPerspective = false;
		/// <summary>Strength of aerial perspective; 1 is the calibrated amount.</summary>
		public double AerialStrength = 1.0;
		/// <summary>Distance at which aerial perspective starts, in metres.</summary>
		public double AerialStartDistance = 250.0;
		/// <summary>
		/// White point of the soft shoulder applied to the sky before tone mapping: values are
		/// mapped as x / (1 + x / SkyShoulder). The sky's radiance peaks near 1.9, so the useful
		/// range is roughly 0.3 to 3 and anything much larger is indistinguishable from off.
		/// 0 disables the shoulder.
		/// </summary>
		public double SkyShoulder = 0.0;
		/// <summary>Limb darkening of the sun disc; 0 is flat, 1 is fully darkened at the edge.</summary>
		public double SunLimbDarkening = 0.6;
		/// <summary>Sun elevation where the night fade starts, in degrees.</summary>
		public double NightFadeStart = -6.0;
		/// <summary>Sun elevation where the night fade ends, in degrees.</summary>
		public double NightFadeEnd = -18.0;
		/// <summary>Fraction of grid cells that contain a procedural star.</summary>
		public double StarDensity = 0.0035;
		/// <summary>How much of the ambient colour is taken from the ground rather than neutral luminance.</summary>
		public double HemisphereGroundTint = 0.3;
		/// <summary>Enable the procedural moon in the night sky.</summary>
		public bool MoonEnabled = true;
		/// <summary>Moon brightness multiplier for the drawn disc.</summary>
		public double MoonBrightness = 1.0;
		/// <summary>Intensity of the moon as a directional light on scene geometry.</summary>
		public double MoonLightIntensity = 1.0;
		/// <summary>Moon angular diameter in degrees. The real moon is about 0.52.</summary>
		public double MoonAngularDiameter = 0.52;
		/// <summary>Moon phase from 0 (full) to 1 (new).</summary>
		public double MoonPhase = 0.12;
		/// <summary>Strength of the moon's atmospheric glow.</summary>
		public double MoonGlow = 0.18;
		/// <summary>Azimuth offset of the moon from the anti-sun direction, in degrees.</summary>
		public double MoonAzimuthOffset = 0.0;
		/// <summary>Elevation offset of the moon from the anti-sun direction, in degrees.</summary>
		public double MoonElevationOffset = 0.0;
		/// <summary>Coarse look preset. The sliders below are the fine controls.</summary>
		public MilkyWayPreset MilkyWayPreset = MilkyWayPreset.Realistic;
		/// <summary>Strength of the faint Milky Way band in the night sky.</summary>
		public double MilkyWayStrength = 0.55;
		/// <summary>Azimuth of the Milky Way pole in degrees.</summary>
		public double MilkyWayAzimuth = -41.0;
		/// <summary>Elevation of the Milky Way pole in degrees.</summary>
		public double MilkyWayElevation = 65.3;
		/// <summary>Width multiplier of the Milky Way band; 1 is the calibrated width.</summary>
		public double MilkyWayWidth = 1.0;

		// Cloud layer. Every value is read straight from the options block each frame, so
		// switching mode or dragging a slider takes effect on the next rendered frame.
		/// <summary>Cloud rendering mode. Off until the user asks for clouds.</summary>
		public CloudMode CloudMode = CloudMode.Off;
		/// <summary>Coarse look preset. The sliders below are the fine controls.</summary>
		public CloudPreset CloudPreset = CloudPreset.Custom;
		/// <summary>Fraction of the sky the layer covers; 0 is clear, 1 is overcast.</summary>
		public double CloudCoverage = 0.50;
		/// <summary>Opacity multiplier of the layer.</summary>
		public double CloudOpacity = 0.85;
		/// <summary>Altitude of the cloud layer above the camera origin, in metres.</summary>
		public double CloudAltitude = 1800.0;
		/// <summary>World size of one noise tile, in metres. Larger means bigger cloud shapes.</summary>
		public double CloudScale = 3500.0;
		/// <summary>Width of the coverage threshold; higher gives wispier edges.</summary>
		public double CloudSoftness = 0.18;
		/// <summary>Parallax depth of the layer, in metres. 0 makes it a flat sheet.</summary>
		public double CloudThickness = 500.0;
		/// <summary>Strength of the sun-direction shading across the layer.</summary>
		public double CloudSunShadow = 0.6;
		/// <summary>Drift speed of the layer, in metres per second.</summary>
		public double CloudSpeed = 12.0;
		/// <summary>Drift direction of the layer, in degrees.</summary>
		public double CloudDirection = 35.0;
		/// <summary>Distance at which the layer fades out, in metres. 0 disables the fade.</summary>
		public double CloudFadeDistance = 45000.0;
		/// <summary>Brightness multiplier of the layer relative to the sky.</summary>
		public double CloudBrightness = 1.0;
		/// <summary>Add a second, higher cloud layer above the first.</summary>
		public bool CloudSecondLayer = false;
		/// <summary>Altitude of the high layer above the camera origin, in metres.</summary>
		public double Cloud2Altitude = 6500.0;
		/// <summary>World size of one noise tile for the high layer, in metres.</summary>
		public double Cloud2Scale = 11000.0;
		/// <summary>Fraction of the sky the high layer covers.</summary>
		public double Cloud2Coverage = 0.30;
		/// <summary>Opacity multiplier of the high layer.</summary>
		public double Cloud2Opacity = 0.55;
		/// <summary>Drift speed of the high layer, in metres per second.</summary>
		public double Cloud2Speed = 30.0;
		/// <summary>Drift direction of the high layer, in degrees.</summary>
		public double Cloud2Direction = 70.0;

		// Volumetric cloud deck. Every value is off or neutral by default; the 2D path stays
		// the existing behaviour until the user selects CloudMode.Volumetric.
		/// <summary>Fraction of the 3D noise volume that survives the weather threshold.</summary>
		public double VolumetricCloudCoverage = 0.12;
		/// <summary>Extinction per metre at full density. Values around 0.004 give a
		/// broken deck and 0.018 a storm; the offline simulator swept this range.</summary>
		public double VolumetricCloudDensity = 0.007;
		/// <summary>Height of the bottom of the cloud slab, in metres.</summary>
		public double VolumetricCloudBase = 1500.0;
		/// <summary>Height of the top of the cloud slab, in metres.</summary>
		public double VolumetricCloudTop = 4000.0;
		/// <summary>World size of one weather-map tile, in metres. This also sets the size of
		/// one noise cell, because the shape volume is sampled at the same scale. 6 km gives
		/// 1.5 km cells, which read as mush at 2-10 km viewing distance; 12 km gives 3 km cells
		/// that read as individual cumulus. It also makes the vertical tile 2.5 km, matching
		/// the slab, so the volume is crossed once vertically and cannot repeat.</summary>
		public double VolumetricCloudWeatherScale = 12000.0;
		/// <summary>View-ray steps of the raymarch. Temporal accumulation is off because its
		/// reprojection boundary left a hard-edged patch in the sky, so this is the full cost.
		/// 48 gives a 500 m sample spacing at the far edge of a 16 km march.</summary>
		public int VolumetricViewSteps = 48;
		/// <summary>Cone samples toward the sun for self-shadowing. Each one is a full
		/// density fetch, so this is the second largest frame-time knob.</summary>
		public int VolumetricLightSteps = 3;
		/// <summary>Strength of the silver-lining phase lobe.</summary>
		public double VolumetricSilver = 0.40;
		/// <summary>Desaturation of cloud ambient. Prevents blue clouds at night.</summary>
		public double VolumetricAmbientTint = 0.85;
		/// <summary>Add a thin cirrus deck above either cloud mode.</summary>
		public bool CloudCirrus = true;
		/// <summary>Opacity of the shared cirrus deck.</summary>
		public double CloudCirrusOpacity = 0.22;
		/// <summary>Add a second volumetric slab above the main cumulus deck. Presets use this
		/// for altostratus and anvil remnants; Custom leaves it off.</summary>
		public bool VolumetricHighLayer = false;
		/// <summary>Base of the high volumetric slab, in metres.</summary>
		public double VolumetricHighBase = 8000.0;
		/// <summary>Top of the high volumetric slab, in metres.</summary>
		public double VolumetricHighTop = 9000.0;
		/// <summary>Extinction per metre in the high slab.</summary>
		public double VolumetricHighDensity = 0.0004;
		/// <summary>Fraction of the high slab that survives the weather threshold.</summary>
		public double VolumetricHighCoverage = 0.20;
		/// <summary>Weather and noise tile of the high slab. Larger tiles read as sheets.</summary>
		public double VolumetricHighScale = 24000.0;
		/// <summary>Opacity multiplier of the high slab.</summary>
		public double VolumetricHighOpacity = 0.50;

		/// <summary>Writes every cloud look parameter for the selected preset. Does nothing for Custom.</summary>
		public void ApplyCloudPreset()
		{
			switch (CloudPreset)
			{
				case CloudPreset.Clear:
					// A 0.10 cut selected about three percent of the noise, which read as a
					// couple of grey specks rather than a sky with high cloud in it. Sparse
					// still needs enough mass to be visible.
					CloudCoverage = 0.15;
					CloudOpacity = 0.78;
					CloudSoftness = 0.18;
					CloudThickness = 600.0;
					CloudBrightness = 1.0;
					CloudSunShadow = 0.50;
					CloudAltitude = 1800.0;
					CloudScale = 2400.0;
					CloudSpeed = 9.0;
					CloudSecondLayer = false;
					break;
				case CloudPreset.Scattered:
					CloudCoverage = 0.36;
					CloudOpacity = 0.95;
					CloudSoftness = 0.18;
					CloudThickness = 700.0;
					CloudBrightness = 1.0;
					CloudSunShadow = 0.60;
					CloudAltitude = 1800.0;
					CloudScale = 3400.0;
					CloudSpeed = 12.0;
					CloudSecondLayer = false;
					break;
				case CloudPreset.Broken:
					CloudCoverage = 0.52;
					CloudOpacity = 0.94;
					CloudSoftness = 0.18;
					CloudThickness = 600.0;
					CloudBrightness = 1.0;
					CloudSunShadow = 0.70;
					CloudAltitude = 2000.0;
					CloudScale = 5000.0;
					Cloud2Altitude = 7000.0;
					Cloud2Scale = 11000.0;
					Cloud2Coverage = 0.28;
					Cloud2Opacity = 0.45;
					CloudSpeed = 15.0;
					CloudSecondLayer = true;
					break;
				case CloudPreset.Overcast:
					CloudCoverage = 0.97;
					CloudOpacity = 1.0;
					CloudSoftness = 0.06;
					CloudThickness = 900.0;
					// A full lid blocks the sun, so the deck itself has to come down in
					// brightness or it reads as snow rather than cloud.
					CloudBrightness = 0.62;
					CloudSunShadow = 0.35;
					CloudAltitude = 1600.0;
					CloudScale = 11000.0;
					CloudSpeed = 18.0;
					CloudSecondLayer = false;
					break;
				case CloudPreset.Storm:
					CloudCoverage = 1.0;
					CloudOpacity = 1.0;
					CloudSoftness = 0.05;
					CloudThickness = 1400.0;
					CloudBrightness = 0.38;
					CloudSunShadow = 0.22;
				CloudAltitude = 1200.0;
				CloudScale = 15000.0;
				CloudSpeed = 40.0;
				CloudSecondLayer = false;
				break;
		}
		// The 3D chain reads coverage as the fraction of the slab volume that survives the
		// threshold. A grazing ray stacks those cells, so 30% occupancy is already a blanket
		// while 10-15% reads as separated cumulus. The old squared mapping from the 2D
		// coverage gave every preset almost the same occupancy. Each preset now sets its own
		// 3D values, with a second, thinner slab for the high cloud story.
		switch (CloudPreset)
		{
			case CloudPreset.Clear:
				VolumetricCloudCoverage = 0.055;
				VolumetricCloudDensity = 0.0016;
				VolumetricCloudBase = 1900.0;
				VolumetricCloudTop = 3100.0;
				VolumetricCloudWeatherScale = 15000.0;
				VolumetricHighLayer = true;
				VolumetricHighBase = 8500.0;
				VolumetricHighTop = 9400.0;
				VolumetricHighDensity = 0.00035;
				VolumetricHighCoverage = 0.16;
				VolumetricHighScale = 30000.0;
				VolumetricHighOpacity = 0.35;
				break;
			case CloudPreset.Scattered:
				VolumetricCloudCoverage = 0.10;
				VolumetricCloudDensity = 0.0035;
				VolumetricCloudBase = 1700.0;
				VolumetricCloudTop = 3700.0;
				VolumetricCloudWeatherScale = 13000.0;
				VolumetricHighLayer = true;
				VolumetricHighBase = 8200.0;
				VolumetricHighTop = 9200.0;
				VolumetricHighDensity = 0.00055;
				VolumetricHighCoverage = 0.24;
				VolumetricHighScale = 26000.0;
				VolumetricHighOpacity = 0.48;
				break;
			case CloudPreset.Broken:
				VolumetricCloudCoverage = 0.17;
				VolumetricCloudDensity = 0.0065;
				VolumetricCloudBase = 1400.0;
				VolumetricCloudTop = 4400.0;
				VolumetricCloudWeatherScale = 12000.0;
				VolumetricHighLayer = true;
				VolumetricHighBase = 6800.0;
				VolumetricHighTop = 8000.0;
				VolumetricHighDensity = 0.0010;
				VolumetricHighCoverage = 0.34;
				VolumetricHighScale = 19000.0;
				VolumetricHighOpacity = 0.65;
				break;
			case CloudPreset.Overcast:
				VolumetricCloudCoverage = 0.52;
				VolumetricCloudDensity = 0.010;
				VolumetricCloudBase = 1200.0;
				VolumetricCloudTop = 3900.0;
				VolumetricCloudWeatherScale = 18000.0;
				VolumetricHighLayer = true;
				VolumetricHighBase = 5600.0;
				VolumetricHighTop = 7300.0;
				VolumetricHighDensity = 0.0017;
				VolumetricHighCoverage = 0.58;
				VolumetricHighScale = 22000.0;
				VolumetricHighOpacity = 0.82;
				break;
			case CloudPreset.Storm:
				VolumetricCloudCoverage = 0.70;
				VolumetricCloudDensity = 0.018;
				VolumetricCloudBase = 900.0;
				VolumetricCloudTop = 6000.0;
				VolumetricCloudWeatherScale = 16000.0;
				VolumetricHighLayer = true;
				VolumetricHighBase = 7400.0;
				VolumetricHighTop = 9800.0;
				VolumetricHighDensity = 0.0025;
				VolumetricHighCoverage = 0.62;
				VolumetricHighScale = 17000.0;
				VolumetricHighOpacity = 0.90;
				break;
		}
	}

		/// <summary>Applies a coarse Milky Way look without moving the band's position.</summary>
		public void ApplyMilkyWayPreset()
		{
			switch (MilkyWayPreset)
			{
				case MilkyWayPreset.Off:
					MilkyWayStrength = 0.0;
					MilkyWayWidth = 1.0;
					break;
				case MilkyWayPreset.Faint:
					MilkyWayStrength = 0.25;
					MilkyWayWidth = 0.9;
					break;
				case MilkyWayPreset.Bright:
					MilkyWayStrength = 1.0;
					MilkyWayWidth = 1.15;
					break;
				case MilkyWayPreset.Cinematic:
					MilkyWayStrength = 1.6;
					MilkyWayWidth = 1.35;
					break;
				default:
					MilkyWayStrength = 0.55;
					MilkyWayWidth = 1.0;
					break;
			}
		}

		/// <summary>Extra twilight glow near the horizon; 0 disables it.</summary>
		public double NightHorizonGlow = 0.35;
		/// <summary>Sun elevation where sun-driven height fog inscattering starts to fade out, in degrees.</summary>
		public double FogSunFadeStart = -5.0;
		/// <summary>Sun elevation where sun-driven height fog inscattering is fully off, in degrees.</summary>
		public double FogSunFadeEnd = 2.0;


		/// <summary>The sun azimuth in degrees</summary>
		public double LightAzimuth = -26.57;
		/// <summary>The sun elevation in degrees</summary>
		public double LightElevation = 60.0;
		/// <summary>Whether debug logs should be generated</summary>
		public bool GenerateDebugLogging;
		/// <summary>Whether loading sway is added</summary>
		public bool LoadingSway;
		/// <summary>The game mode- Affects how the score is calculated</summary>
		public GameMode GameMode;
		/// <summary>Whether Panel2 is loaded using the extended touch controls mode</summary>
		public bool Panel2ExtendedMode;
		/// <summary>The minimum size for a Panel2 control to be considered touch sensitive</summary>
		public int Panel2ExtendedMinSize;
		/// <summary>Whether various accessibility helpers are enabled</summary>
		public bool Accessibility;
		/// <summary>The font to use</summary>
		public string Font;
		/// <summary>The object disposal mode in use</summary>
		/// <remarks>Not saved</remarks>
		public ObjectDisposalMode ObjectDisposalMode;
		/// <summary>Uses the native Windows GDI+ decoders for PNG / JPG</summary>
		public bool UseGDIDecoders;
		/// <summary>The filename of the current cursor</summary>
		public string CursorFileName;
		/// <summary>The download location for the train required by the current route</summary>
		public string TrainDownloadLocation = "";
		/// <summary>Whether delayed animated updates based upon track position are used</summary>
		/// <remarks>Not saved</remarks>
		public bool DelayedAnimatedUpdates;
		/// <summary>Whether the adhesion hack is enabled</summary>
		/// <remarks>Not saved</remarks>
		public bool AdhesionHack;
		/// <summary>Enables scripted trains on BVE5 routes</summary>
		public bool EnableBve5ScriptedTrain;
		/// <summary>The scale factor for the user interface</summary>
		public int UserInterfaceScaleFactor;
		/// <summary>Whether loaded objects are automatically reloaded on change</summary>
		public bool AutoReloadObjects;
		
		/// <summary>The near clipping plane for scenery</summary>
		public double NearClipScenery = 0.5;
		/// <summary>The near clipping plane for the cab</summary>
		public double NearClipCab = 0.025;
		/// <summary>The near clipping plane for the base renderer</summary>
		public double NearClipBase = 0.2;
		/// <summary>The spatial upscaler applied to the 3D world rendering (Off keeps the classic path)</summary>
		public UpscalerMode UpscalerMode = UpscalerMode.Off;
		/// <summary>The internal render resolution preset used by the upscaler</summary>
		public UpscalerQuality UpscalerQuality = UpscalerQuality.Quality;
		/// <summary>FSR 1.0 RCAS sharpening amount (0.0 = off, 0.2 = FSR default, 1.0 = maximum)</summary>
		public double UpscalerSharpnessFsr = 0.2;
		/// <summary>SGSR v1 edge sharpening amount (0.0 = minimum, 1.0 = official maximum/default)</summary>
		public double UpscalerSharpnessSgsr = 1.0;
		/// <summary>Whether the FSR 1.0 RCAS noise removal path is applied</summary>
		public bool UpscalerDenoise;

		/// <summary>Ambient occlusion method. Off keeps the compositor AO pass inactive.</summary>
		public AmbientOcclusionMode AoMode = AmbientOcclusionMode.Off;
		/// <summary>AO strength (0 = disabled result, 1 = full, 2 = exaggerated).</summary>
		public float AoIntensity = 1.0f;
		/// <summary>AO sampling radius in metres, before the screen-space bias multiplier.</summary>
		public float AoRadius = 0.75f;
		/// <summary>AO contrast exponent (XeGTAO's ray-traced auto-tuned value).</summary>
		public float AoPower = 2.2f;
		/// <summary>AO internal resolution scale (0.25 / 0.5 / 1.0).</summary>
		public float AoResolutionScale = 0.5f;
		/// <summary>Edge-aware denoise tap stride.</summary>
		public int AoBlurRadius = 3;
		/// <summary>GTAO slice count (Fast 3 / Balanced 4 / Quality 6).</summary>
		public int GtaoSlices = 4;
		/// <summary>GTAO steps per side (Fast 2 / Balanced 3 / Quality 4).</summary>
		public int GtaoSteps = 3;
		/// <summary>Fraction of the effect radius inside which GTAO keeps full weight.</summary>
		public float GtaoFalloffRange = 0.615f;
		/// <summary>Radius bias for the height-field assumption.</summary>
		public float GtaoRadiusMultiplier = 1.457f;
		/// <summary>Thin-occluder falloff bias (0..0.7).</summary>
		public float GtaoThinOccluder = 0.25f;
		/// <summary>Depth MIP offset for distant taps.</summary>
		public float GtaoDepthMipOffset = 3.30f;
		/// <summary>Use polynomial acos/sqrt in the GTAO kernels.</summary>
		public bool AoFastMath = true;
		/// <summary>Add directional shading from bent normals.</summary>
		public bool AoBentNormals;
		/// <summary>When true the AO pass shows the occlusion term instead of the shaded scene.</summary>
		public bool AoDebugView;
		/// <summary>Opt-in shared temporal resolve for the whole frame (one history, not per effect).</summary>
		public bool TaaEnabled;

		/// <summary>The color used by the renderer when issuing GL.Clear()</summary>
		/// <remarks>Not saved</remarks>
		public Color24 ClearColor = new Color24(170, 170, 170);

		/// <summary>Saves the options to the specified filename</summary>
		/// <param name="fileName">The filename to save the options to</param>
		public abstract void Save(string fileName);
	}
}
