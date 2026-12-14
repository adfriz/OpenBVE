using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using LibRender2.PostProcessing;
using LibRender2.Shaders;
using LibRender2.SilkNet;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Backgrounds
{
	/// <summary>
	/// Physically based sky: CPU-generated single-scattering LUT (Nishita style) over
	/// sun elevation, sampled by a shader with one texture array lookup per pixel.
	/// </summary>
	public sealed class RealisticSky : IDisposable
	{
		private const int LutWidth = SkyScattering.Width;
		private const int LutHeight = SkyScattering.Height;
		// Sun elevation is baked into slices so a route change never rebuilds the LUT.
		private const int ElevationSlices = SkyScattering.Slices;

		private readonly BaseRenderer renderer;
		private Shader shader;
		private int texture;
		private int vao;
		private int vbo;
		internal const int SkyBindingPoint = 6;
		internal const int SkyLutUnit = 15;
		private const int MoonTextureUnit = 14;
		private const int GalaxyTextureUnit = 13;
		private const int CloudTextureUnit = 12;
		private const int UniformFloats = 144; // std140: 2 mat4 + 28 vec4
		private PersistentUniformBuffer uniforms;
		private readonly float[] paramData = new float[UniformFloats];
		private readonly CloudPass cloudPass;
		private int uLut;
		private int uToneMapLut;
		private int uMoonTexture;
		private int uGalaxyTexture;
		private int uCloudTexture;
		private int uVolCloudResult;
		private int moonTexture;
		private int galaxyTexture;
		private int cloudTexture;
		private int toneMapTexture;
		/// <summary>Seconds since the sky was created, used to drift the cloud layer.</summary>
		private double cloudClock;
		private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
		// Angular diameter of the sun as seen from Earth, in degrees (0.526-0.545 depending on
		// the orbit). The shadow softness option is an artistic penumbra control and must not
		// size the disc: at the 3.7 degrees used for soft shadows the sun reads as a nearby
		// ball instead of a distant star.
		private const double SunAngularDiameter = 0.5357;
		private ToneMappingOperator cachedToneOperator = (ToneMappingOperator)(-1);
		private ToneMappingLook cachedToneLook = (ToneMappingLook)(-1);
		/// <summary>True when toneMapTexture holds a baked cube matching the current selection.</summary>
		private bool toneLutValid;
		private readonly bool[] uploaded = new bool[ElevationSlices];
		private readonly ConcurrentDictionary<int, Task<float[]>> pendingSlices = new ConcurrentDictionary<int, Task<float[]>>();
		private bool bakedLutLoaded;
		private bool shaderAttempted;

		/// <summary>CPU slices survive renderer/route changes; keyed by elevation slice index.</summary>
		private static readonly Dictionary<int, float[]> SliceCache = new Dictionary<int, float[]>();

		internal RealisticSky(BaseRenderer renderer)
		{
			this.renderer = renderer;
			cloudPass = new CloudPass(renderer);
			// Upload noise and start the cloud shader link now. On 4.3+ the driver compiles
			// it across frames while the user is still in 2D/off mode.
			cloudPass.Prepare();
		}

		/// <summary>Draws the sky if the option is enabled. Called at the start of background rendering.</summary>
		public void Render()
		{
			if (!UpdateAtmosphere())
			{
				return;
			}
			bool volumetric = renderer.currentOptions.CloudMode == OpenBveApi.CloudMode.Volumetric;
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			// GL_FRAMEBUFFER_BINDING (0x8CA6) - Silk's GetPName has no FramebufferBinding member.
			gl.GetInteger(Silk.NET.OpenGL.GetPName.DrawFramebufferBinding, out int framebufferBefore);
			int[] viewportBefore = new int[4];
			unsafe
			{
				fixed (int* pin = viewportBefore)
				{
					gl.GetInteger(Silk.NET.OpenGL.GetPName.Viewport, pin);
				}
			}
			bool scissorBefore = gl.IsEnabled(Silk.NET.OpenGL.EnableCap.ScissorTest);
			int[] scissorBeforeBox = new int[4];
			if (scissorBefore)
			{
				unsafe
				{
					fixed (int* pin = scissorBeforeBox)
					{
						gl.GetInteger(Silk.NET.OpenGL.GetPName.ScissorBox, pin);
					}
				}
			}
			cloudPass.Render(volumetric);
			// On the first frame after switching to 3D, cloudPass.Ready becomes true only
			// inside Render. The UBO was uploaded before that, so uVolCamera.w is still zero
			// and the prepass writes an empty target while the dome samples the 2D deck.
			// Re-upload once when readiness changes so the first volumetric frame is real.
			if (volumetric && cloudPass.Ready && paramData[131] < 0.5)
			{
				UpdateAtmosphere();
			}
			gl.GetInteger(Silk.NET.OpenGL.GetPName.DrawFramebufferBinding, out int framebufferCloud);
			int[] viewportCloud = new int[4];
			unsafe
			{
				fixed (int* pin = viewportCloud)
				{
					gl.GetInteger(Silk.NET.OpenGL.GetPName.Viewport, pin);
				}
			}
			DrawDome();
			// One-shot evidence line. "Grey screen" has three very different causes and
			// guessing between them has already cost several builds: the dome drawing
			// into the wrong framebuffer, the dome not drawing at all, and the dome
			// drawing a constant. The readback separates them in a single run.
			if (volumetric && !skyDiagnosticsDone)
			{
				skyDiagnosticsDone = true;
				gl.GetInteger(Silk.NET.OpenGL.GetPName.DrawFramebufferBinding, out int framebufferAfter);
				var centre = new byte[4];
				unsafe
				{
					fixed (byte* pin = centre)
					{
						gl.ReadPixels(
							System.Math.Max(viewportBefore[2] / 2, 0), System.Math.Max(viewportBefore[3] / 2, 0), 1, 1,
							Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.UnsignedByte, pin);
					}
				}
				renderer.fileSystem?.AppendToLogFile(string.Format(
					"[Sky] diag: fbo {0}->{1}->{2}, viewport {3}x{4}->{5}x{6}, cloud {7}x{8}, ready={9}, tex={10}, centre={11},{12},{13},{14}",
					framebufferBefore, framebufferCloud, framebufferAfter,
					viewportBefore[2], viewportBefore[3], viewportCloud[2], viewportCloud[3],
					cloudPass.TargetWidth, cloudPass.TargetHeight, cloudPass.Ready, cloudPass.ResultTexture,
					centre[0], centre[1], centre[2], centre[3]));
			}
			// Final invariant. Every subsystem in this path already restores its own
			// state, but a missed viewport or scissor change leaves an axis-aligned
			// black rectangle that is very hard to attribute later. Verify and repair
			// here, and log once if it ever happens again.
			int[] viewportAfter = new int[4];
			unsafe
			{
				fixed (int* pin = viewportAfter)
				{
					gl.GetInteger(Silk.NET.OpenGL.GetPName.Viewport, pin);
				}
			}
			bool scissorAfter = gl.IsEnabled(Silk.NET.OpenGL.EnableCap.ScissorTest);
			int[] scissorAfterBox = new int[4];
			if (scissorAfter)
			{
				unsafe
				{
					fixed (int* pin = scissorAfterBox)
					{
						gl.GetInteger(Silk.NET.OpenGL.GetPName.ScissorBox, pin);
					}
				}
			}
			bool viewportMismatch = !SameInt4(viewportBefore, viewportAfter);
			bool scissorMismatch = scissorAfter != scissorBefore ||
				(scissorBefore && !SameInt4(scissorBeforeBox, scissorAfterBox));
			if (viewportMismatch || scissorMismatch)
			{
				gl.Viewport(viewportBefore[0], viewportBefore[1], (uint)viewportBefore[2], (uint)viewportBefore[3]);
				if (scissorBefore)
				{
					gl.Enable(Silk.NET.OpenGL.EnableCap.ScissorTest);
					gl.Scissor(scissorBeforeBox[0], scissorBeforeBox[1], (uint)scissorBeforeBox[2], (uint)scissorBeforeBox[3]);
				}
				else
				{
					gl.Disable(Silk.NET.OpenGL.EnableCap.ScissorTest);
				}
				if (!renderStateDiagnosticsDone)
				{
					renderStateDiagnosticsDone = true;
					renderer.fileSystem?.AppendToLogFile(string.Format(
						"[Sky] state repaired: viewport {0},{1},{2},{3} -> {4},{5},{6},{7}; " +
						"scissor {8} {9},{10},{11},{12} -> {13} {14},{15},{16},{17}",
						viewportBefore[0], viewportBefore[1], viewportBefore[2], viewportBefore[3],
						viewportAfter[0], viewportAfter[1], viewportAfter[2], viewportAfter[3],
						scissorBefore, scissorBeforeBox[0], scissorBeforeBox[1], scissorBeforeBox[2], scissorBeforeBox[3],
						scissorAfter, scissorAfterBox[0], scissorAfterBox[1], scissorAfterBox[2], scissorAfterBox[3]));
				}
			}
		}

		private bool skyDiagnosticsDone;
		private bool renderStateDiagnosticsDone;

		private static bool SameInt4(int[] a, int[] b)
		{
			return a[0] == b[0] && a[1] == b[1] && a[2] == b[2] && a[3] == b[3];
		}
		private bool skySamplerDiagnosticsDone;

		/// <summary>
		/// Samplers are program state, not shader-object state. Setting them once during
		/// construction silently fails if another program was current, and a post pass can
		/// leave the cached "active" flag stale. Push them every draw with the program
		/// explicitly named so neither failure mode can leak the UI font atlas into the sky.
		/// </summary>
		private void SetSamplerUniforms()
		{
			if (shader == null) return;
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null) return;
			gl.ProgramUniform1((uint)shader.Handle, uLut, SkyLutUnit);
			gl.ProgramUniform1((uint)shader.Handle, uToneMapLut, 7);
			gl.ProgramUniform1((uint)shader.Handle, uMoonTexture, MoonTextureUnit);
			gl.ProgramUniform1((uint)shader.Handle, uGalaxyTexture, GalaxyTextureUnit);
			gl.ProgramUniform1((uint)shader.Handle, uCloudTexture, CloudTextureUnit);
			gl.ProgramUniform1((uint)shader.Handle, uVolCloudResult, CloudPass.ResultUnit);
		}

		private static int BoundTexture(int unit, Silk.NET.OpenGL.GetPName binding)
		{
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return 0;
			}
			gl.ActiveTexture((Silk.NET.OpenGL.TextureUnit)((int)Silk.NET.OpenGL.TextureUnit.Texture0 + unit));
			gl.GetInteger(binding, out int result);
			return result;
		}

		/// <summary>
		/// Fills and uploads the shared atmosphere block. Runs whether or not the dome is drawn:
		/// the geometry shader reads the same block for height fog, aerial perspective and
		/// hemisphere ambient, so tying the upload to the dome draw silently switched all three
		/// off whenever "Realistic sky" was disabled, and left hemisphere ambient enabled with
		/// stale gains from the last frame it ran.
		/// </summary>
		public bool UpdateAtmosphere()
		{
			if (!EnsureResources())
			{
				return false;
			}

			// OpenBVE's world Z axis is inverted relative to the renderer's, so every light
			// vector handed to a shader is (x, y, -z); see TransformedLightPosition in the
			// host renderers. The sky reconstructs its view ray in renderer space, so passing
			// the raw option vector here mirrored the sun's azimuth: the disc sat in front of
			// the camera while the shadows were cast as if the sun were behind it.
			Vector3 optionLight = renderer.Lighting.OptionLightPosition;
			Vector3 light = new Vector3(optionLight.X, optionLight.Y, -optionLight.Z);
			double length = light.Norm();
			if (length < 1e-6)
			{
				renderer.DefaultShader?.SetAerialPerspective(false, Vector3.Zero);
				renderer.DefaultShader?.SetHemisphereAmbient(false, 1.0f, 1.0f, 0.5f, 0.3f);
				return false;
			}
			Vector3 sunDir = light * (1.0 / length);
			double elevation = System.Math.Asin(Math.Max(-1.0, Math.Min(1.0, sunDir.Y)));
			// Slices are uniform in sin(elevation); sunDir.Y is exactly that, so the lookup stays
			// linear without an asin and the extra slices sit where twilight actually changes.
			double slicePos = (sunDir.Y - Math.Sin(SkyScattering.MinElevation)) /
				(Math.Sin(SkyScattering.MaxElevation) - Math.Sin(SkyScattering.MinElevation)) * (ElevationSlices - 1);
			slicePos = Math.Max(0.0, Math.Min(ElevationSlices - 1, slicePos));
			int slice0 = (int)System.Math.Floor(slicePos);
			int slice1 = System.Math.Min(slice0 + 1, ElevationSlices - 1);
			float sliceBlend = (float)(slicePos - slice0);
			if (renderer.currentOptions.UseSkyAmbientLight)
			{
				SkyScattering.GetSkyAmbient(slice0, slice1, sliceBlend,
					out var ambientR, out var ambientG, out var ambientB,
					(float)renderer.currentOptions.SkyAmbientLevel,
					(float)renderer.currentOptions.SkyAmbientTint,
					(float)renderer.currentOptions.SkyAmbientShoulder);
				renderer.Lighting.SkyAmbientColor = new OpenBveApi.Colors.Color24(ambientR, ambientG, ambientB);
				renderer.Lighting.SkyAmbientValid = true;
			}
			if (!bakedLutLoaded)
			{
				EnsureSlice(slice0);
				if (slice1 != slice0) EnsureSlice(slice1);
			}

			// One persistent-buffer memcpy + one UBO bind replaces all per-frame uniforms.
			WriteMatrix(renderer.CurrentProjectionMatrix, paramData, 0);
			WriteMatrix(renderer.CurrentViewMatrix, paramData, 16);
			paramData[32] = (float)sunDir.X;
			paramData[33] = (float)sunDir.Y;
			paramData[34] = (float)sunDir.Z;
			// The disc is independent of the shadow penumbra angle, and is now user tunable.
			paramData[35] = (float)(System.Math.Max(0.05, renderer.currentOptions.SunDiscDiameter) * System.Math.PI / 180.0);
			paramData[36] = slice0;
			paramData[37] = slice1;
			paramData[38] = sliceBlend;
			// Height fog needs the camera height above the fog origin. Without it, the
			// sky pass clips downward rays at the origin instead of at the camera, so a
			// terrain pixel and a sky pixel along the same ray receive different fog.
			paramData[39] = (float)(renderer.Camera.AbsolutePosition.Y - renderer.currentOptions.FogOriginHeight);
			// SDR has no compositor tone map, so the sky display-encodes itself.
			// Internal HDR leaves the radiance linear for the compositor pass.
			paramData[40] = (int)renderer.currentOptions.ToneMapOperator;
			// Filled in below, after EnsureToneMapLut() has decided whether a cube is bound.
			paramData[41] = 0.0f;
			bool compositorToneMaps = renderer.Compositor != null && renderer.Compositor.Enabled &&
			                          (renderer.Upscaler == null || !renderer.Upscaler.Active) &&
			                          renderer.Compositor.HasActivePass() &&
			                          renderer.ColorMode == CompositorColorMode.HdrInternal;
			paramData[42] = compositorToneMaps ? 0.0f : 1.0f;
			paramData[43] = renderer.Compositor?.Exposure ?? 1.0f;
			// Extinction toward the sun, evaluated on the CPU from the same atmosphere model
			// that baked the LUT. Eight quadrature taps per frame, no extra texture.
			SkyScattering.GetSunTransmittance(elevation, out double sunR, out double sunG, out double sunB);
			paramData[44] = (float)sunR;
			paramData[45] = (float)sunG;
			paramData[46] = (float)sunB;
			paramData[47] = 0.0f;
			// Practical exponential height fog, lit by the sky atmosphere (UE's
			// "Support Atmospheric Fog" idea). Density falls off with height, inscattering
			// takes the sky colour at the horizon, and the sun adds a forward-scatter glow.
			// The 3 m origin matches a train camera above the route ground plane.
			paramData[48] = (float)renderer.currentOptions.FogDensity;
			paramData[49] = (float)renderer.currentOptions.FogScaleHeight;
			paramData[50] = (float)renderer.currentOptions.FogOriginHeight;
			paramData[51] = (float)renderer.currentOptions.FogStartDistance;
			paramData[52] = (float)renderer.currentOptions.FogGlowExponent;
			paramData[53] = (float)renderer.currentOptions.FogGlowStrength;
			paramData[54] = (float)renderer.currentOptions.FogInscatter;
			paramData[55] = renderer.currentOptions.AtmosphericFog ? 1.0f : 0.0f;
			paramData[56] = (float)renderer.currentOptions.NightSkyBrightness;
			paramData[57] = (float)renderer.currentOptions.StarIntensity;
			paramData[58] = (float)renderer.currentOptions.SunDiscBrightness;
			paramData[59] = 0.0f;
			paramData[60] = (float)renderer.currentOptions.HemisphereSkyGain;
			paramData[61] = (float)renderer.currentOptions.HemisphereGroundGain;
			paramData[62] = (float)renderer.currentOptions.HemisphereBias;
			paramData[63] = renderer.currentOptions.HemisphereAmbient ? 1.0f : 0.0f;
			paramData[64] = renderer.currentOptions.AerialPerspective ? 1.0f : 0.0f;
			paramData[65] = (float)renderer.currentOptions.AerialStrength;
			paramData[66] = (float)renderer.currentOptions.AerialStartDistance;
			paramData[67] = (float)renderer.currentOptions.SkyShoulder;
			paramData[68] = (float)renderer.currentOptions.SunLimbDarkening;
			paramData[69] = (float)System.Math.Sin(renderer.currentOptions.NightFadeStart * System.Math.PI / 180.0);
			paramData[70] = (float)System.Math.Sin(renderer.currentOptions.NightFadeEnd * System.Math.PI / 180.0);
			paramData[71] = (float)renderer.currentOptions.StarDensity;

			// The default moon sits opposite the sun, with independent offsets. Expressing it
			// in the same renderer space as sunDir keeps the night sky aligned with the route.
			Vector3 moonPos = -sunDir;
			double moonAzimuth = System.Math.Atan2(moonPos.Z, moonPos.X) +
				renderer.currentOptions.MoonAzimuthOffset * System.Math.PI / 180.0;
			double moonElevation = System.Math.Asin(Math.Max(-1.0, Math.Min(1.0, moonPos.Y))) +
				renderer.currentOptions.MoonElevationOffset * System.Math.PI / 180.0;
			double moonCe = System.Math.Cos(moonElevation);
			paramData[72] = (float)(moonCe * System.Math.Cos(moonAzimuth));
			paramData[73] = (float)System.Math.Sin(moonElevation);
			paramData[74] = (float)(moonCe * System.Math.Sin(moonAzimuth));
			paramData[75] = (float)(renderer.currentOptions.MoonAngularDiameter * System.Math.PI / 180.0);
			paramData[76] = (float)renderer.currentOptions.MoonBrightness;
			paramData[77] = (float)renderer.currentOptions.MoonPhase;
			paramData[78] = (float)renderer.currentOptions.MoonGlow;
			paramData[79] = renderer.currentOptions.MoonEnabled ? 1.0f : 0.0f;
			// The remaining night tunings reuse unused lanes in the existing vectors.
			paramData[59] = (float)renderer.currentOptions.MilkyWayStrength;
			paramData[80] = (float)renderer.currentOptions.NightHorizonGlow;
			paramData[81] = moonTexture != 0 ? 1.0f : 0.0f;
			paramData[82] = (float)System.Math.Sin(renderer.currentOptions.FogSunFadeStart * System.Math.PI / 180.0);
			paramData[83] = (float)System.Math.Sin(renderer.currentOptions.FogSunFadeEnd * System.Math.PI / 180.0);
			paramData[84] = (float)renderer.currentOptions.NightAirglowStrength;
			paramData[85] = (float)(renderer.currentOptions.MilkyWayAzimuth * System.Math.PI / 180.0);
			paramData[86] = (float)(renderer.currentOptions.MilkyWayElevation * System.Math.PI / 180.0);
			paramData[87] = (float)renderer.currentOptions.MilkyWayWidth;
			// Cloud layer. Read straight from options every frame, so the mode and every
			// slider take effect on the next frame without touching the shader.
			cloudClock = clock.Elapsed.TotalSeconds;
			paramData[88] = renderer.currentOptions.CloudMode == OpenBveApi.CloudMode.Off ? 0.0f : 1.0f;
			paramData[89] = (float)renderer.currentOptions.CloudCoverage;
			paramData[90] = (float)renderer.currentOptions.CloudOpacity;
			paramData[91] = (float)renderer.currentOptions.CloudSoftness;
			paramData[92] = (float)renderer.currentOptions.CloudSunShadow;
			paramData[93] = (float)renderer.currentOptions.CloudBrightness;
			paramData[94] = (float)renderer.currentOptions.CloudFadeDistance;
			paramData[95] = (float)cloudClock;
			paramData[96] = (float)renderer.currentOptions.CloudAltitude;
			paramData[97] = (float)renderer.currentOptions.CloudScale;
			paramData[98] = (float)renderer.currentOptions.CloudSpeed;
			paramData[99] = (float)(renderer.currentOptions.CloudDirection * System.Math.PI / 180.0);
			// Renderer space mirrors world Z, so the camera's Z is negated here the same
			// way every light vector is. Without the negation the layer parallaxes in the
			// wrong direction as the camera moves.
			paramData[100] = (float)renderer.Camera.AbsolutePosition.X;
			paramData[101] = (float)-renderer.Camera.AbsolutePosition.Z;
			paramData[102] = (float)renderer.currentOptions.CloudThickness;
			// Moonlight strength for the cloud deck. The moon disc and the light it
			// casts are separate: a full moon is a bright disc and a very dim source,
			// so the shader scales this down again before using it.
			paramData[103] = (float)renderer.currentOptions.MoonLightIntensity;
			// Optional high layer. Same texture, different altitude, scale and drift, so
			// it reads as a separate deck rather than a copy of the low layer.
			paramData[104] = renderer.currentOptions.CloudSecondLayer ? 1.0f : 0.0f;
			paramData[105] = (float)renderer.currentOptions.Cloud2Altitude;
			paramData[106] = (float)renderer.currentOptions.Cloud2Scale;
			paramData[107] = (float)renderer.currentOptions.Cloud2Coverage;
			paramData[108] = (float)renderer.currentOptions.Cloud2Opacity;
			paramData[109] = (float)renderer.currentOptions.Cloud2Speed;
			paramData[110] = (float)(renderer.currentOptions.Cloud2Direction * System.Math.PI / 180.0);
			paramData[111] = 0.0f;
			// Volumetric deck. The prepass and the sky dome share these lanes through the
			// same UBO, so a slider change takes effect on the very next frame.
			// Only advertise the volumetric deck when the prepass can actually supply a
			// valid texture. Otherwise sky.frag would sample unit 11 as black with alpha 1,
			// wipe the sky and multiply the sun disc by zero.
			bool volumetric = renderer.currentOptions.CloudMode == OpenBveApi.CloudMode.Volumetric && cloudPass.Ready;
			// Cloud sliders are heights above the current track. The raymarch works in the
			// same absolute Y space as Camera.AbsolutePosition, so add the track elevation
			// here. Without it a 200 m base on an elevated route appeared at 700 m.
			double routeElevation = renderer.CameraTrackFollower?.WorldPosition.Y ?? 0.0;
			float lowBase = (float)renderer.currentOptions.CloudAltitude;
			float lowTop = (float)renderer.currentOptions.VolumetricCloudTop;
			paramData[112] = lowBase + (float)routeElevation;
			paramData[113] = lowTop + (float)routeElevation;
			paramData[114] = (float)renderer.currentOptions.VolumetricCloudDensity;
			paramData[115] = (float)renderer.currentOptions.CloudScale;
			double windDirection = renderer.currentOptions.CloudDirection * System.Math.PI / 180.0;
			float windSpeed = (float)renderer.currentOptions.CloudSpeed;
			paramData[116] = (float)(System.Math.Cos(windDirection) * windSpeed);
			paramData[117] = (float)(System.Math.Sin(windDirection) * windSpeed);
			paramData[118] = (float)cloudClock;
			paramData[119] = 0.0f;
			// 2D coverage is sky area; the raymarch needs slab occupancy. The squared remap
			// keeps one slider useful for both modes without stacking every preset into a wall.
			double sharedCoverage = renderer.currentOptions.CloudCoverage;
			paramData[120] = (float)(0.05 + 0.5 * sharedCoverage * sharedCoverage);
			paramData[121] = (float)renderer.currentOptions.CloudOpacity;
			paramData[122] = renderer.currentOptions.VolumetricViewSteps;
			paramData[123] = renderer.currentOptions.VolumetricLightSteps;
			paramData[124] = (float)renderer.currentOptions.VolumetricSilver;
			paramData[125] = (float)renderer.currentOptions.VolumetricAmbientTint;
			paramData[126] = 0.30f;
			paramData[127] = (float)renderer.currentOptions.CloudCirrusOpacity;
			paramData[128] = (float)renderer.Camera.AbsolutePosition.X;
			paramData[129] = (float)renderer.Camera.AbsolutePosition.Y;
			paramData[130] = (float)-renderer.Camera.AbsolutePosition.Z;
			paramData[131] = volumetric ? 1.0f : 0.0f;
			paramData[132] = renderer.currentOptions.CloudCirrus ? 1.0f : 0.0f;
			paramData[133] = (float)renderer.currentOptions.Cloud2Scale;
			paramData[134] = (float)renderer.currentOptions.Cloud2Speed;
			paramData[135] = (float)(renderer.currentOptions.Cloud2Direction * System.Math.PI / 180.0);
			float Inverse(int extent) => extent > 0 ? 1.0f / extent : 0.0f;
			// Keep the high deck above the low deck. Raising the low top can swallow the
			// high slab, so both layers occupy the same height range and no distinct far
			// clouds can form. Work in track-relative heights, then add the same route
			// elevation used by the low slab.
			float highBase = (float)renderer.currentOptions.Cloud2Altitude;
			float highTop = (float)renderer.currentOptions.VolumetricHighTop;
			if (renderer.currentOptions.CloudSecondLayer && highBase <= lowTop + 100.0f)
			{
				highBase = System.Math.Min(lowTop + 400.0f, 19000.0f);
				highTop = System.Math.Max(highTop, highBase + 800.0f);
			}
			if (highTop <= highBase)
			{
				highTop = highBase + 800.0f;
			}
			paramData[136] = highBase + (float)routeElevation;
			paramData[137] = highTop + (float)routeElevation;
			paramData[138] = renderer.currentOptions.CloudSecondLayer
				? (float)renderer.currentOptions.VolumetricHighDensity
				: 0.0f;
			paramData[139] = (float)renderer.currentOptions.Cloud2Coverage;
			paramData[140] = (float)renderer.currentOptions.Cloud2Scale;
			// Push the weather type toward the tall/anvil profile. The stratus profile
			// tapers to zero by 55% height and erased the high slab entirely. At a 12-24 km
			// tile the tall profile still reads as a sheet because the vertical feature is
			// several times the slab thickness.
			paramData[141] = 0.5f;
			paramData[142] = (float)renderer.currentOptions.Cloud2Opacity;
			// A small bias keeps the high slab alive where its profile is thin, but the
			// wetness-driven coverage now supplies most of the threshold. The old 0.25
			// constant filled the whole sky and read as a uniform sheet.
			paramData[143] = 0.08f;
			EnsureToneMapLut();
			paramData[41] = toneLutValid ? 1.0f : 0.0f;
			uniforms.Upload(paramData);
			uniforms.Bind(SkyBindingPoint);
			// The default shader reads this same UBO for aerial perspective, so it needs the
			// camera origin as well; the sky shader reconstructs its view ray from the matrices.
			renderer.DefaultShader?.SetAerialPerspective(renderer.currentOptions.AerialPerspective, renderer.Camera.AbsolutePosition);
			// The flat sky ambient crushes vertical surfaces at high sun: they get no direct
			// light but the same dim hemisphere average as the ground. Let the vertex shader
			// shade them with a sky/ground hemisphere whenever sky light supplies ambient.
			renderer.DefaultShader?.SetHemisphereAmbient(
				renderer.currentOptions.UseSkyAmbientLight && renderer.currentOptions.HemisphereAmbient,
				(float)renderer.currentOptions.HemisphereSkyGain,
				(float)renderer.currentOptions.HemisphereGroundGain,
				(float)renderer.currentOptions.HemisphereBias,
				(float)renderer.currentOptions.HemisphereGroundTint);

			return true;
		}

		/// <summary>One transparent texel, bound wherever a real texture is unavailable.</summary>
		private int fallbackTexture;

		/// <summary>One transparent texel, bound wherever a real texture is unavailable.</summary>
		private int FallbackTexture
		{
			get
			{
				if (fallbackTexture != 0)
				{
					return fallbackTexture;
				}
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				if (gl == null)
				{
					return 0;
				}
				fallbackTexture = (int)gl.GenTexture();
				gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)fallbackTexture);
				byte[] zero = new byte[4];
				unsafe
				{
					fixed (byte* pin = zero)
					{
						gl.TexImage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, 0, Silk.NET.OpenGL.InternalFormat.Rgba8, 1, 1, 0,
							Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.UnsignedByte, pin);
					}
				}
				gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureWrapS, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
				gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureWrapT, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
				gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)Silk.NET.OpenGL.TextureMinFilter.Nearest);
				gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)Silk.NET.OpenGL.TextureMagFilter.Nearest);
				TextureBinder.ResetActiveUnit();
				return fallbackTexture;
			}
		}

		/// <summary>Draws the dome. Only reached when the sky option is on.</summary>
		private void DrawDome()
		{
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			gl.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
			gl.Disable(Silk.NET.OpenGL.EnableCap.Blend);
			// The fullscreen quad is wound counter-clockwise, while the renderer culls
			// front faces; without this the sky is discarded and only the clear colour shows.
			// Every caller renders with culling enabled from ResetOpenGlState(), so there is
			// no need for a glIsEnabled query here (which stalls on some AMD drivers).
			gl.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
			gl.DepthMask(false);

			// Bind every sampler the dome reads, every frame. A unit left untouched is not
			// empty: it still holds whatever the previous draw left there, and the UI's last
			// draw is text with a font atlas. That is where the two glyph patches came from,
			// one in the sky dome and one showing through gaps in the volumetric slices.
			TextureBinder.Bind(CloudTextureUnit, cloudTexture != 0 ? cloudTexture : FallbackTexture);
			TextureBinder.Bind(CloudPass.ResultUnit,
				cloudPass.Ready && renderer.currentOptions.CloudMode == OpenBveApi.CloudMode.Volumetric
					? cloudPass.ResultTexture
					: FallbackTexture);
			TextureBinder.Bind(GalaxyTextureUnit, galaxyTexture);
			TextureBinder.Bind(MoonTextureUnit, moonTexture);
			TextureBinder.Bind(7, toneMapTexture);
			TextureBinder.Bind(SkyLutUnit, texture);
			TextureBinder.ResetActiveUnit();
			// Force the program cache: post passes bind programs directly and can leave
			// IsActive stale, which makes Activate() a no-op on the wrong program.
			shader.IsActive = false;
			shader.Activate();
			SetSamplerUniforms();
			if (!skySamplerDiagnosticsDone)
			{
				skySamplerDiagnosticsDone = true;
				gl.GetUniform((uint)shader.Handle, uLut, out int lutUnit);
				gl.GetUniform((uint)shader.Handle, uCloudTexture, out int cloudUnit);
				gl.GetUniform((uint)shader.Handle, uVolCloudResult, out int resultUnit);
				gl.GetUniform((uint)shader.Handle, uMoonTexture, out int moonUnit);
				gl.GetUniform((uint)shader.Handle, uGalaxyTexture, out int galaxyUnit);
				gl.GetUniform((uint)shader.Handle, uToneMapLut, out int toneUnit);
				gl.GetInteger(Silk.NET.OpenGL.GetPName.CurrentProgram, out int currentProgram);
				renderer.fileSystem?.AppendToLogFile(string.Format(
					"[Sky] samplers: prog {0}/{1}, lut {2}, cloud {3}, result {4}, moon {5}, galaxy {6}, tone {7}; " +
					"bound 2D u0={8} u5={9} u12={10} u13={11} u14={12}, 3D u7={13}, array u15={14}",
					currentProgram, shader.Handle, lutUnit, cloudUnit, resultUnit, moonUnit, galaxyUnit, toneUnit,
					BoundTexture(0, Silk.NET.OpenGL.GetPName.TextureBinding2D), BoundTexture(5, Silk.NET.OpenGL.GetPName.TextureBinding2D),
					BoundTexture(CloudTextureUnit, Silk.NET.OpenGL.GetPName.TextureBinding2D),
					BoundTexture(GalaxyTextureUnit, Silk.NET.OpenGL.GetPName.TextureBinding2D),
					BoundTexture(MoonTextureUnit, Silk.NET.OpenGL.GetPName.TextureBinding2D),
					BoundTexture(7, Silk.NET.OpenGL.GetPName.TextureBinding3D),
					BoundTexture(SkyLutUnit, Silk.NET.OpenGL.GetPName.TextureBinding2DArray)));
				TextureBinder.ResetActiveUnit();
			}
			if (renderer.lastVAO != vao)
			{
				gl.BindVertexArray((uint)vao);
				renderer.lastVAO = vao;
			}
			gl.DrawArrays(Silk.NET.OpenGL.PrimitiveType.TriangleStrip, 0, 4);
			// TextureBinder uses glBindTextureUnit on 4.5+, which bypasses the renderer's
			// LastBoundTexture cache. The dome's raw binds and the half-res target allocation
			// can leave unit 0 holding a black cloud/history target. Clear the cache again so
			// the first scene face actually binds its material texture instead of sampling
			// that black target. The legacy active unit must be put back on 0 for the same
			// reason: scene/HUD texture binds are plain glBindTexture calls against it, and
			// the sampler diagnostic above leaves it on the sky LUT unit (15) on the DSA path,
			// which sent every face texture to unit 15 and left unit 0 sampling the dome's
			// transparent fallback — alpha 0, so the alpha test discarded the whole scene.
			gl.ActiveTexture(Silk.NET.OpenGL.TextureUnit.Texture0);
			renderer.LastBoundTexture = null;

			gl.DepthMask(true);
			gl.Enable(Silk.NET.OpenGL.EnableCap.DepthTest);
			gl.Enable(Silk.NET.OpenGL.EnableCap.CullFace);
			// Restore the renderer's cached blend state without an IsEnabled query.
			renderer.RestoreBlendFunc();
			// Normal background rendering leaves the default shader active; do the same.
			renderer.DefaultShader?.Activate();
		}

		/// <summary>Creates the shader, textures and uniform buffer once, on first use.</summary>
		private bool EnsureResources()
		{
			if (shader != null)
			{
				return true;
			}
			if (shaderAttempted)
			{
				return false;
			}
			shaderAttempted = true;
			try
			{
				shader = new Shader(renderer, "sky", "sky", true);
				// glUniform* targets the currently bound program; activate sky before
				// assigning the sampler, otherwise the value lands on another shader.
				shader.Activate();
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				uLut = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uSkyLut") : -1;
				uToneMapLut = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uToneMapLut") : -1;
				uMoonTexture = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uMoonTexture") : -1;
				uGalaxyTexture = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uGalaxyTexture") : -1;
				uCloudTexture = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uCloudTexture") : -1;
				uVolCloudResult = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uVolCloudResult") : -1;
				SetSamplerUniforms();
				int block = gl != null ? (int)gl.GetUniformBlockIndex((uint)shader.Handle, "uSkyParams") : -1;
				if (block >= 0) gl.UniformBlockBinding((uint)shader.Handle, (uint)block, SkyBindingPoint);
				// One 192-byte upload per frame. Fence rotation in the persistent path is
				// meant for many uploads per frame; here it only adds a ClientWaitSync
				// stall every third frame. Plain BufferSubData is cheaper and is also the
				// GL 4.1 fallback, so both paths behave identically.
				uniforms = new PersistentUniformBuffer(renderer.Capabilities, UniformFloats * 4,
					Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, false);
				uniforms.Bind(SkyBindingPoint);
				CreateGeometry();
				CreateTexture();
				CreateToneMapTexture();
				LoadMoonTexture();
				LoadGalaxyTexture();
				LoadCloudTexture();
				BindTextureUnit();
			}
			catch (Exception ex)
			{
				renderer.fileSystem?.AppendToLogFile("[Sky] Realistic sky unavailable: " + ex.Message);
				return false;
			}
			return true;
		}

		/// <summary>Loads the equirectangular lunar albedo shipped in Data/Environments.</summary>
		private void LoadMoonTexture()
		{
			try
			{
				string folder = renderer.fileSystem?.GetDataFolder("Environments");
				if (string.IsNullOrEmpty(folder)) return;
				string path = Path.Combine(folder, "moon-2025-2k.jpg");
				if (!File.Exists(path)) return;
				using (System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(path))
				{
					bitmap.RotateFlip(System.Drawing.RotateFlipType.RotateNoneFlipY);
					System.Drawing.Imaging.BitmapData data = bitmap.LockBits(
						new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height),
						System.Drawing.Imaging.ImageLockMode.ReadOnly,
						System.Drawing.Imaging.PixelFormat.Format32bppArgb);
					try
					{
						byte[] pixels = new byte[data.Stride * bitmap.Height];
						System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
						// Format32bppArgb is stored BGRA in memory, matching GL_BGRA.
						Silk.NET.OpenGL.GL gl = SilkGl.Context;
						moonTexture = gl != null ? (int)gl.GenTexture() : 0;
						gl?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)moonTexture);
						gl?.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureWrapS, (int)Silk.NET.OpenGL.TextureWrapMode.Repeat);
						gl?.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureWrapT, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
						gl?.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)Silk.NET.OpenGL.TextureMinFilter.LinearMipmapLinear);
						gl?.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)Silk.NET.OpenGL.TextureMagFilter.Linear);
						if (gl != null) { unsafe { fixed (byte* pin = pixels) { gl.TexImage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, 0, Silk.NET.OpenGL.InternalFormat.Rgba8, (uint)bitmap.Width, (uint)bitmap.Height, 0,
							Silk.NET.OpenGL.PixelFormat.Bgra, Silk.NET.OpenGL.PixelType.UnsignedByte, pin); } } }
						gl?.GenerateMipmap(Silk.NET.OpenGL.TextureTarget.Texture2D);
						TextureBinder.ResetActiveUnit();
						renderer.fileSystem?.AppendToLogFile(string.Format(
							"[Sky] Loaded {0} ({1}x{2}) as texture {3}.",
							Path.GetFileName(path), bitmap.Width, bitmap.Height, moonTexture));
						paramData[81] = 1.0f;
					}
					finally
					{
						bitmap.UnlockBits(data);
					}
				}
			}
			catch (Exception ex)
			{
				renderer.fileSystem?.AppendToLogFile("[Sky] Moon texture unavailable: " + ex.Message);
			}
		}

		/// <summary>Loads the downscaled NASA Milky Way panorama shipped in Data/Environments.</summary>
		private void LoadGalaxyTexture()
		{
			try
			{
				string folder = renderer.fileSystem?.GetDataFolder("Environments");
				if (string.IsNullOrEmpty(folder)) return;
				string path = Path.Combine(folder, "milky-way-512.png");
				if (!File.Exists(path)) return;
				using (System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(path))
				{
					bitmap.RotateFlip(System.Drawing.RotateFlipType.RotateNoneFlipY);
					System.Drawing.Imaging.BitmapData data = bitmap.LockBits(
						new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height),
						System.Drawing.Imaging.ImageLockMode.ReadOnly,
						System.Drawing.Imaging.PixelFormat.Format32bppArgb);
					try
					{
						byte[] pixels = new byte[data.Stride * bitmap.Height];
						System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
						Silk.NET.OpenGL.GL gl = SilkGl.Context;
						galaxyTexture = gl != null ? (int)gl.GenTexture() : 0;
						gl?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)galaxyTexture);
						gl?.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureWrapS, (int)Silk.NET.OpenGL.TextureWrapMode.Repeat);
						gl?.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureWrapT, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
						gl?.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)Silk.NET.OpenGL.TextureMinFilter.LinearMipmapLinear);
						gl?.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)Silk.NET.OpenGL.TextureMagFilter.Linear);
						if (gl != null) { unsafe { fixed (byte* pin = pixels) { gl.TexImage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, 0, Silk.NET.OpenGL.InternalFormat.Rgba8, (uint)bitmap.Width, (uint)bitmap.Height, 0,
							Silk.NET.OpenGL.PixelFormat.Bgra, Silk.NET.OpenGL.PixelType.UnsignedByte, pin); } } }
						gl?.GenerateMipmap(Silk.NET.OpenGL.TextureTarget.Texture2D);
						TextureBinder.ResetActiveUnit();
						renderer.fileSystem?.AppendToLogFile(string.Format(
							"[Sky] Loaded {0} ({1}x{2}) as texture {3}.",
							Path.GetFileName(path), bitmap.Width, bitmap.Height, galaxyTexture));
					}
					finally
					{
						bitmap.UnlockBits(data);
					}
				}
			}
			catch (Exception ex)
			{
				renderer.fileSystem?.AppendToLogFile("[Sky] Milky Way texture unavailable: " + ex.Message);
			}
		}

		/// <summary>Loads the seamless cloud noise shipped in Data/Environments.</summary>
		private void LoadCloudTexture()
		{
			try
			{
				string folder = renderer.fileSystem?.GetDataFolder("Environments");
				if (string.IsNullOrEmpty(folder)) return;
				string path = Path.Combine(folder, "cloud-noise-256.png");
				if (!File.Exists(path))
				{
					renderer.fileSystem?.AppendToLogFile("[Sky] Cloud noise not found at " + path +
						"; the 2D deck and the cirrus layer will draw nothing.");
					return;
				}
				using (System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(path))
				{
					bitmap.RotateFlip(System.Drawing.RotateFlipType.RotateNoneFlipY);
					System.Drawing.Imaging.BitmapData data = bitmap.LockBits(
						new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height),
						System.Drawing.Imaging.ImageLockMode.ReadOnly,
						System.Drawing.Imaging.PixelFormat.Format32bppArgb);
					try
					{
						byte[] pixels = new byte[data.Stride * bitmap.Height];
						System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
						Silk.NET.OpenGL.GL gl = SilkGl.Context;
						cloudTexture = gl != null ? (int)gl.GenTexture() : 0;
						gl?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)cloudTexture);
						// Repeat on both axes: the layer is an infinite tiling field.
						gl?.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureWrapS, (int)Silk.NET.OpenGL.TextureWrapMode.Repeat);
						gl?.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureWrapT, (int)Silk.NET.OpenGL.TextureWrapMode.Repeat);
						gl?.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)Silk.NET.OpenGL.TextureMinFilter.LinearMipmapLinear);
						gl?.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)Silk.NET.OpenGL.TextureMagFilter.Linear);
						if (gl != null) { unsafe { fixed (byte* pin = pixels) { gl.TexImage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, 0, Silk.NET.OpenGL.InternalFormat.Rgba8, (uint)bitmap.Width, (uint)bitmap.Height, 0,
							Silk.NET.OpenGL.PixelFormat.Bgra, Silk.NET.OpenGL.PixelType.UnsignedByte, pin); } } }
						gl?.GenerateMipmap(Silk.NET.OpenGL.TextureTarget.Texture2D);
						TextureBinder.ResetActiveUnit();
						renderer.fileSystem?.AppendToLogFile(string.Format(
							"[Sky] Loaded {0} ({1}x{2}) as texture {3}.",
							Path.GetFileName(path), bitmap.Width, bitmap.Height, cloudTexture));
					}
					finally
					{
						bitmap.UnlockBits(data);
					}
				}
			}
			catch (Exception ex)
			{
				renderer.fileSystem?.AppendToLogFile("[Sky] Cloud texture unavailable: " + ex.Message);
			}
		}

		private static void WriteMatrix(Matrix4D matrix, float[] data, int offset)
		{
			data[offset + 0] = (float)matrix.Row0.X;
			data[offset + 1] = (float)matrix.Row0.Y;
			data[offset + 2] = (float)matrix.Row0.Z;
			data[offset + 3] = (float)matrix.Row0.W;
			data[offset + 4] = (float)matrix.Row1.X;
			data[offset + 5] = (float)matrix.Row1.Y;
			data[offset + 6] = (float)matrix.Row1.Z;
			data[offset + 7] = (float)matrix.Row1.W;
			data[offset + 8] = (float)matrix.Row2.X;
			data[offset + 9] = (float)matrix.Row2.Y;
			data[offset + 10] = (float)matrix.Row2.Z;
			data[offset + 11] = (float)matrix.Row2.W;
			data[offset + 12] = (float)matrix.Row3.X;
			data[offset + 13] = (float)matrix.Row3.Y;
			data[offset + 14] = (float)matrix.Row3.Z;
			data[offset + 15] = (float)matrix.Row3.W;
		}

		private void BindTextureUnit()
		{
			// Bound once. Unit 7 is the tone map LUT, 12 the cloud noise, 13 the
			// Milky Way panorama, 14 the lunar albedo, 15 the scattering LUT.
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			if (TextureBinder.DirectStateAccess)
			{
				gl.BindTextureUnit(7, (uint)toneMapTexture);
				gl.BindTextureUnit(12, (uint)cloudTexture);
				gl.BindTextureUnit(13, (uint)galaxyTexture);
				gl.BindTextureUnit(14, (uint)moonTexture);
				gl.BindTextureUnit(15, (uint)texture);
			}
			else
			{
				gl.ActiveTexture(Silk.NET.OpenGL.TextureUnit.Texture7);
				SilkGl.Context?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture3D, (uint)toneMapTexture);
				gl.ActiveTexture(Silk.NET.OpenGL.TextureUnit.Texture12);
				gl?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)cloudTexture);
				gl.ActiveTexture(Silk.NET.OpenGL.TextureUnit.Texture13);
				gl?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)galaxyTexture);
				gl.ActiveTexture(Silk.NET.OpenGL.TextureUnit.Texture14);
				gl?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)moonTexture);
				gl.ActiveTexture(Silk.NET.OpenGL.TextureUnit.Texture15);
				gl?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2DArray, (uint)texture);
				TextureBinder.ResetActiveUnit();
			}
		}

		private void CreateGeometry()
		{
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			vao = (int)gl.GenVertexArray();
			gl.BindVertexArray((uint)vao);
			vbo = (int)gl.GenBuffer();
			gl.BindBuffer(Silk.NET.OpenGL.BufferTargetARB.ArrayBuffer, (uint)vbo);
			float[] quad = { -1f, -1f, 1f, -1f, -1f, 1f, 1f, 1f };
			unsafe
			{
				fixed (float* pin = quad)
				{
					gl.BufferData(Silk.NET.OpenGL.BufferTargetARB.ArrayBuffer, (UIntPtr)(quad.Length * 4), pin, Silk.NET.OpenGL.BufferUsageARB.StaticDraw);
				}
			}
			int loc = gl.GetAttribLocation((uint)shader.Handle, "iPosition");
			gl.EnableVertexAttribArray((uint)loc);
			unsafe
			{
				gl.VertexAttribPointer((uint)loc, 2, Silk.NET.OpenGL.VertexAttribPointerType.Float, false, 0, (void*)IntPtr.Zero);
			}
			gl.BindVertexArray(0);
		}

		private void CreateTexture()
		{
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			texture = (int)gl.GenTexture();
			gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2DArray, (uint)texture);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2DArray, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)Silk.NET.OpenGL.TextureMinFilter.Linear);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2DArray, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)Silk.NET.OpenGL.TextureMagFilter.Linear);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2DArray, Silk.NET.OpenGL.TextureParameterName.TextureWrapS, (int)Silk.NET.OpenGL.TextureWrapMode.Repeat);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2DArray, Silk.NET.OpenGL.TextureParameterName.TextureWrapT, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
			unsafe
			{
				gl.TexImage3D(Silk.NET.OpenGL.TextureTarget.Texture2DArray, 0, Silk.NET.OpenGL.InternalFormat.Rgba16f,
					(uint)LutWidth, (uint)LutHeight, (uint)ElevationSlices, 0, Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.Float, (void*)IntPtr.Zero);
			}
			// Undefined texture contents would flash garbage while a fallback slice is
			// generated on a worker thread; start from transparent black instead.
			float[] zeros = new float[LutWidth * LutHeight * 4];
			unsafe
			{
				fixed (float* pin = zeros)
				{
					for (int slice = 0; slice < ElevationSlices; slice++)
					{
						gl.TexSubImage3D(Silk.NET.OpenGL.TextureTarget.Texture2DArray, 0, 0, 0, slice,
							(uint)LutWidth, (uint)LutHeight, 1, Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.Float, pin);
					}
				}
			}
			TryLoadBakedLut();
			TextureBinder.ResetActiveUnit();
		}

		private void CreateToneMapTexture()
		{
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			toneMapTexture = (int)gl.GenTexture();
			gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture3D, (uint)toneMapTexture);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture3D, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)Silk.NET.OpenGL.TextureMinFilter.Linear);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture3D, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)Silk.NET.OpenGL.TextureMagFilter.Linear);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture3D, Silk.NET.OpenGL.TextureParameterName.TextureWrapS, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture3D, Silk.NET.OpenGL.TextureParameterName.TextureWrapT, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture3D, Silk.NET.OpenGL.TextureParameterName.TextureWrapR, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
			ToneMapLuts.Allocate();
		}

		/// <summary>
		/// Uploads the baked display cube for the current operator and look. This used to be a
		/// CPU rebuild of AgX, Filmic and ACES from hand-copied matrices, which could not be
		/// kept honest against Blender; the cubes now come from Blender's own OCIO config.
		/// </summary>
		private void EnsureToneMapLut()
		{
			ToneMappingOperator op = renderer.currentOptions.ToneMapOperator;
			ToneMappingLook look = ToneMapping.SanitizeLook(op, renderer.currentOptions.ToneMapLook);
			if (op == cachedToneOperator && look == cachedToneLook) return;
			cachedToneOperator = op;
			cachedToneLook = look;
			toneLutValid = false;

			if (!ToneMapping.UsesBakedLut(op))
			{
				// Closed form in the shader, so no cube is needed and the flag tells it so.
				return;
			}

			string folder = renderer.fileSystem == null ? null : renderer.fileSystem.GetDataFolder("Environments");
			if (!ToneMapLuts.EnsureLoaded(folder, message => renderer.fileSystem?.AppendToLogFile(message)))
			{
				return;
			}
			SilkGl.Context?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture3D, (uint)toneMapTexture);
			toneLutValid = ToneMapLuts.UploadSelection(op, look);
			TextureBinder.ResetActiveUnit();
		}

		private void EnsureSlice(int index)
		{
			if (uploaded[index]) return;
			if (pendingSlices.TryGetValue(index, out Task<float[]> task))
			{
				if (!task.IsCompleted) return;
				if (task.IsFaulted)
				{
					pendingSlices.TryRemove(index, out _);
					renderer.fileSystem?.AppendToLogFile("[Sky] Slice " + index + " generation failed: " + task.Exception?.Message);
					return;
				}
				SliceCache[index] = task.Result;
				pendingSlices.TryRemove(index, out _);
				UploadSlice(index, task.Result);
				return;
			}
			// The baked LUT covers every slice; this path only runs as a fallback.
			double elevation = SkyScattering.SliceElevation(index);
			pendingSlices.TryAdd(index, Task.Run(() => SkyScattering.BuildSlice(elevation)));
		}

		private void UploadSlice(int index, float[] data)
		{
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2DArray, (uint)texture);
			unsafe
			{
				fixed (float* pin = data)
				{
					gl.TexSubImage3D(Silk.NET.OpenGL.TextureTarget.Texture2DArray, 0, 0, 0, index,
						(uint)LutWidth, (uint)LutHeight, 1, Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.Float, pin);
				}
			}
			TextureBinder.ResetActiveUnit();
			uploaded[index] = true;
		}

		/// <summary>Loads the SKYL file baked at build time. No CPU scattering runs when this succeeds.</summary>
		private void TryLoadBakedLut()
		{
			try
			{
				using (Stream stream = typeof(RealisticSky).Assembly.GetManifestResourceStream("LibRender2.sky_lut.bin"))
				{
					if (stream == null) return;
					byte[] header = new byte[SkyScattering.HeaderSize];
					if (ReadExactly(stream, header, 0, header.Length) != header.Length ||
					    !SkyScattering.ValidateHeader(header, out int count))
					{
						renderer.fileSystem?.AppendToLogFile("[Sky] Baked LUT has an invalid header; using CPU fallback.");
						return;
					}
					// Read straight into an exact-size buffer: no MemoryStream growth and no
					// intermediate float[] copy of the whole LUT. Peak RAM stays ~2.4 MiB.
					byte[] payload = new byte[count * 4];
					if (ReadExactly(stream, payload, 0, payload.Length) != payload.Length)
					{
						renderer.fileSystem?.AppendToLogFile("[Sky] Baked LUT is truncated; using CPU fallback.");
						return;
					}
					int pixels = LutWidth * LutHeight;
					float[] rgba = new float[pixels * 4];
					int src = 0;
					for (int slice = 0; slice < ElevationSlices; slice++)
					{
						for (int p = 0; p < pixels; p++)
						{
							rgba[p * 4] = BitConverter.ToSingle(payload, src); src += 4;
							rgba[p * 4 + 1] = BitConverter.ToSingle(payload, src); src += 4;
							rgba[p * 4 + 2] = BitConverter.ToSingle(payload, src); src += 4;
							rgba[p * 4 + 3] = 1.0f;
						}
						UploadSlice(slice, rgba);
					}
					bakedLutLoaded = true;
				}
			}
			catch (Exception ex)
			{
				renderer.fileSystem?.AppendToLogFile("[Sky] Baked LUT unavailable: " + ex.Message);
			}
		}

		private static int ReadExactly(Stream stream, byte[] buffer, int offset, int count)
		{
			int read = 0;
			while (read < count)
			{
				int n = stream.Read(buffer, offset + read, count - read);
				if (n <= 0) break;
				read += n;
			}
			return read;
		}

		public void Dispose()
		{
			cloudPass?.Dispose();
			uniforms?.Dispose();
			uniforms = null;
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl != null)
			{
				if (texture != 0) gl.DeleteTexture((uint)texture);
				if (moonTexture != 0) gl.DeleteTexture((uint)moonTexture);
				if (galaxyTexture != 0) gl.DeleteTexture((uint)galaxyTexture);
				if (cloudTexture != 0) gl.DeleteTexture((uint)cloudTexture);
				if (fallbackTexture != 0) gl.DeleteTexture((uint)fallbackTexture);
				if (toneMapTexture != 0) gl.DeleteTexture((uint)toneMapTexture);
				if (vbo != 0) gl.DeleteBuffer((uint)vbo);
				if (vao != 0)
				{
					uint vaHandle = (uint)vao;
					gl.DeleteVertexArrays(1, ref vaHandle);
				}
			}
			shader?.Dispose();
			texture = moonTexture = galaxyTexture = cloudTexture = toneMapTexture = vbo = vao = 0;
			fallbackTexture = 0;
			shader = null;
		}
	}
}

