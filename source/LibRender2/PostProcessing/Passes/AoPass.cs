using System;
using System.Collections.Generic;
using LibRender2.Shaders;
using LibRender2.SilkNet;
using OpenBveApi.Graphics;
using OpenBveApi.Math;


namespace LibRender2.PostProcessing.Passes
{
	/// <summary>GTAO/VBAO compute pass with edge-aware denoising and a copy fallback.</summary>
	public sealed class AoPass : PostProcessPass
	{
		private const int DepthUnit = Compositor.DepthTextureUnit; // 1: scene depth sampler
		private const int AoImageUnit = 2;
		private const int NormalImageUnit = 3;
		private const int LinearSamplerUnit = 4;
		private const int NormalSamplerUnit = 5;
		private const int AoSamplerUnit = 6;
		private const int EdgesUnit = 7; // image in depth pass, sampler in denoise
		private const int LocalSize = 8;
		private const float ShadowClamp = 0.3f;
		private const float FadeNearFactor = 0.3f;
		private const float FadeFarFactor = 0.8f;

		private readonly BaseRenderer renderer;
		private readonly int aoUnit;
		private readonly int hilbertUnit;
		private int hilbertTexture;
		private ComputeShader smokeShader;
		private ComputeShader depthShader;
		private ComputeShader depthMipsShader;
		private ComputeShader gtaoShader;
		private ComputeShader gtaoBentShader;
		private ComputeShader vbaoShader;
		private ComputeShader bilateralShader;
		private ComputeShader bilateralBentShader;
		private ComputeShader atrousShader;
		private ComputeShader atrousBentShader;
		private PostMaterial material;
		private PostMaterial copyMaterial;
		private FullScreenTriangle quad;
		// Target for the full-screen composite.
		private RenderTarget compositeTarget;
		private AoUniformState? afterUpscaleState;

		private int linearDepthTexture;
		private int depthMipsTexture;
		private int depthMipsWidth;
		private int depthMipsHeight;
		private Silk.NET.OpenGL.SizedInternalFormat depthMipsFormat;
		private int normalTexture;
		private int edgesTexture;
		private int aoTexture;
		private int aoPingTexture;
		private int aoDenoisedTexture;
		private int linearWidth;
		private int linearHeight;
		private int normalWidth;
		private int normalHeight;
		private int edgesWidth;
		private int edgesHeight;
		private int aoWidth;
		private int aoHeight;
		private int pingWidth;
		private int pingHeight;
		private int denoisedWidth;
		private int denoisedHeight;
		private Silk.NET.OpenGL.SizedInternalFormat linearFormat;
		private Silk.NET.OpenGL.SizedInternalFormat normalFormat;
		private Silk.NET.OpenGL.SizedInternalFormat edgesFormat;
		private Silk.NET.OpenGL.SizedInternalFormat aoFormat;
		private Silk.NET.OpenGL.SizedInternalFormat pingFormat;
		private Silk.NET.OpenGL.SizedInternalFormat denoisedFormat;

		private bool initialized;
		private bool failed;
		private bool disposed;
		private bool loggedBypass;
		private bool loggedFailure;
		private AoUniformState uploaded;

		public override string Name => "AmbientOcclusion";
		public override string DisplayName => "Ambient Occlusion (GTAO / VBAO)";

		/// <summary>True when the GL 4.3 kernels are compiled and the smoke test passed.</summary>
		public bool Available { get; private set; }

		/// <summary>Zero intensity disables AO entirely.</summary>
		public override bool IsNoOp => renderer.currentOptions.AoIntensity <= 0.0f;

		public AoPass(BaseRenderer renderer)
		{
			this.renderer = renderer;
			Enabled = false;
			// Unit 1 is scene depth; reserve two more for AO inputs.
			aoUnit = renderer.Compositor.ReserveTextureUnits(2);
			// Skip the units hard-coded by the compute kernels so the LUT cannot
			// overwrite the depth MIP binding.
			renderer.Compositor.ReserveTextureUnits(4);
			hilbertUnit = renderer.Compositor.ReserveTextureUnits(1);
		}

		/// <inheritdoc/>
		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Method", new[] { "GTAO", "VBAO" },
				() => renderer.currentOptions.AoMode == AmbientOcclusionMode.Vbao ? 1.0f : 0.0f,
				v =>
				{
					// Reading saved tunings must not resurrect AO after the user turned it off.
					if (renderer.currentOptions.AoMode != AmbientOcclusionMode.Off)
					{
						renderer.currentOptions.AoMode = v > 0.5f ? AmbientOcclusionMode.Vbao : AmbientOcclusionMode.Gtao;
					}
				}),
			new PostProcessTuning("Intensity", 0.0f, 2.0f,
				() => renderer.currentOptions.AoIntensity, v => renderer.currentOptions.AoIntensity = v),
			new PostProcessTuning("Radius (m)", 0.1f, 5.0f,
				() => renderer.currentOptions.AoRadius, v => renderer.currentOptions.AoRadius = v),
			new PostProcessTuning("Contrast", 0.5f, 3.0f,
				() => renderer.currentOptions.AoPower, v => renderer.currentOptions.AoPower = v),
			new PostProcessTuning("Quality", new[] { "Fast", "Balanced", "Quality" },
				() => QualityIndex(), SetQuality),
			new PostProcessTuning("Resolution", new[] { "25%", "50%", "100%" },
				() => ScaleIndex(), SetScale),
			new PostProcessTuning("AO only (debug)",
				() => renderer.currentOptions.AoDebugView, v => renderer.currentOptions.AoDebugView = v),
			new PostProcessTuning("Radius bias", 0.3f, 3.0f,
				() => renderer.currentOptions.GtaoRadiusMultiplier, v => renderer.currentOptions.GtaoRadiusMultiplier = v),
			new PostProcessTuning("Thin occluder", 0.0f, 0.7f,
				() => renderer.currentOptions.GtaoThinOccluder, v => renderer.currentOptions.GtaoThinOccluder = v),
			new PostProcessTuning("Depth MIP offset", 0.0f, 6.0f,
				() => renderer.currentOptions.GtaoDepthMipOffset, v => renderer.currentOptions.GtaoDepthMipOffset = v),
			new PostProcessTuning("Fast math",
				() => renderer.currentOptions.AoFastMath, v => renderer.currentOptions.AoFastMath = v),
			new PostProcessTuning("Bent normals",
				() => renderer.currentOptions.AoBentNormals, v => renderer.currentOptions.AoBentNormals = v)
		};

		private int QualityIndex()
		{
			if (renderer.currentOptions.GtaoSlices <= 3) return 0;
			return renderer.currentOptions.GtaoSlices >= 6 ? 2 : 1;
		}

		private void SetQuality(float value)
		{
			switch ((int)Math.Round(value))
			{
				case 0:
					renderer.currentOptions.GtaoSlices = 3;
					renderer.currentOptions.GtaoSteps = 2;
					break;
				case 2:
					renderer.currentOptions.GtaoSlices = 6;
					renderer.currentOptions.GtaoSteps = 4;
					break;
				default:
					renderer.currentOptions.GtaoSlices = 4;
					renderer.currentOptions.GtaoSteps = 3;
					break;
			}
		}

		private int ScaleIndex()
		{
			float scale = renderer.currentOptions.AoResolutionScale;
			if (scale <= 0.3f) return 0;
			return scale >= 0.9f ? 2 : 1;
		}

		private void SetScale(float value)
		{
			switch ((int)Math.Round(value))
			{
				case 0: renderer.currentOptions.AoResolutionScale = 0.25f; break;
				case 2: renderer.currentOptions.AoResolutionScale = 1.0f; break;
				default: renderer.currentOptions.AoResolutionScale = 0.5f; break;
			}
		}

		/// <inheritdoc/>
		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (disposed || source == null || source.ColorTexture == 0)
			{
				return;
			}
			EnsureInitialized();
			if (!Available || failed)
			{
				Passthrough(source);
				return;
			}
			// With the upscaler active this in-chain path is used when AO is ordered ahead
			// of a low-resolution pass; otherwise the compositor applies the prepared result.
			int depthTexture = renderer.Compositor == null ? 0 : renderer.Compositor.SceneDepthTexture;
			if (depthTexture == 0)
			{
				LogBypass("scene depth unavailable");
				Passthrough(source);
				return;
			}
			try
			{
				AoUniformState state = BuildState(renderer, source);
				EnsureTextures(state);
				bool write = NeedUniforms(state);

				SilkGl.Context?.MemoryBarrier(Silk.NET.OpenGL.MemoryBarrierMask.TextureFetchBarrierBit);
				DispatchDepth(depthTexture, state, write);
				DispatchDepthMips(state, write);
				DispatchOcclusion(state, write);
				DispatchATrous(state);
				DispatchDenoise(state);

				// The compositor has already bound this pass's destination FBO/viewport.
				material.Activate(source.ColorTexture, 0.0f);
				TextureBinder.Bind(aoUnit, aoDenoisedTexture);
				TextureBinder.Bind(DepthUnit, depthTexture);
				SetCompositeUniforms(state, source.Width, source.Height);
				quad.Draw();
				loggedFailure = false;
			}
			catch (Exception ex)
			{
				// Never break the frame: bypass this frame only, no permanent latch.
				LogFailure("[AO] dispatch failed, bypassing frame: " + ex.Message);
				try
				{
					Passthrough(source);
				}
				catch
				{
					// ignored: blit must not throw
				}
			}
			finally
			{
				ComputeShader.Deactivate();
				UnbindImages();
				TextureBinder.ResetActiveUnit();
			}
		}

		/// <summary>Computes AO on a reduced grid and reconstructs it at native resolution.</summary>
		public bool PrepareAfterUpscale(BaseRenderer host, int depthTexture, int windowWidth, int windowHeight)
		{
			if (disposed || depthTexture == 0)
			{
				return false;
			}
			EnsureInitialized();
			if (!Available || failed)
			{
				return false;
			}
			try
			{
				// AO grid follows the window, not the upscaler preset.
				AoUniformState state = BuildState(host, windowWidth, windowHeight, true, windowWidth, windowHeight);
				EnsureTextures(state);
				bool write = NeedUniforms(state);
				SilkGl.Context?.MemoryBarrier(Silk.NET.OpenGL.MemoryBarrierMask.TextureFetchBarrierBit);
				DispatchDepth(depthTexture, state, write);
				DispatchDepthMips(state, write);
				DispatchOcclusion(state, write);
				DispatchATrous(state);
				DispatchDenoise(state);
				afterUpscaleState = state;
				loggedFailure = false;
				return true;
			}
			catch (Exception ex)
			{
				LogFailure("[AO] after-upscale prepare failed, AO skipped: " + ex.Message);
				afterUpscaleState = null;
				return false;
			}
			finally
			{
				ComputeShader.Deactivate();
				UnbindImages();
				TextureBinder.ResetActiveUnit();
			}
		}

		/// <summary>Composites AO over the upscaled image; presentToScreen skips the extra copy.</summary>
		public int ApplyAfterUpscale(BaseRenderer host, int inputTexture, int depthTexture, int width, int height,
			int depthWidth, int depthHeight, bool presentToScreen = false)
		{
			AoUniformState? state = afterUpscaleState;
			if (disposed || !state.HasValue || inputTexture == 0 || depthTexture == 0)
			{
				return inputTexture;
			}
			try
			{
				if (!presentToScreen && (compositeTarget == null || compositeTarget.Width != width || compositeTarget.Height != height))
				{
					compositeTarget?.Dispose();
					compositeTarget = new RenderTarget(width, height, false, RenderTargetFormat.Sdr, false, true);
				}
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				int savedFbo = 0;
				int[] savedViewport = new int[4];
				bool depthTest = false;
				bool cullFace = false;
				bool blend = false;
				if (gl != null)
				{
					// GL_FRAMEBUFFER_BINDING (0x8CA6) - Silk's GetPName has no FramebufferBinding member.
					gl.GetInteger(Silk.NET.OpenGL.GetPName.DrawFramebufferBinding, out savedFbo);
					unsafe
					{
						fixed (int* pin = savedViewport)
						{
							gl.GetInteger(Silk.NET.OpenGL.GetPName.Viewport, pin);
						}
					}
					depthTest = gl.IsEnabled(Silk.NET.OpenGL.EnableCap.DepthTest);
					cullFace = gl.IsEnabled(Silk.NET.OpenGL.EnableCap.CullFace);
					blend = gl.IsEnabled(Silk.NET.OpenGL.EnableCap.Blend);
				}
				try
				{
					gl?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
					gl?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
					gl?.Disable(Silk.NET.OpenGL.EnableCap.Blend);
					if (presentToScreen)
					{
						gl?.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, 0);
						gl?.Viewport(0, 0, (uint)width, (uint)height);
					}
					else
					{
						compositeTarget.Bind();
					}
					material.Activate(inputTexture, 0.0f);
					TextureBinder.Bind(aoUnit, aoDenoisedTexture);
					TextureBinder.Bind(DepthUnit, depthTexture);
					SetCompositeUniforms(state.Value, depthWidth, depthHeight);
					quad.Draw();
				}
				finally
				{
					gl?.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, (uint)savedFbo);
					gl?.Viewport(savedViewport[0], savedViewport[1], (uint)savedViewport[2], (uint)savedViewport[3]);
					if (depthTest) gl?.Enable(Silk.NET.OpenGL.EnableCap.DepthTest); else gl?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
					if (cullFace) gl?.Enable(Silk.NET.OpenGL.EnableCap.CullFace); else gl?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
					if (blend) gl?.Enable(Silk.NET.OpenGL.EnableCap.Blend); else gl?.Disable(Silk.NET.OpenGL.EnableCap.Blend);
				}
				loggedFailure = false;
				return presentToScreen ? 0 : compositeTarget.ColorTexture;
			}
			catch (Exception ex)
			{
				LogFailure("[AO] after-upscale composite failed, using upscaled colour: " + ex.Message);
				return inputTexture;
			}
			finally
			{
				TextureBinder.ResetActiveUnit();
			}
		}

		/// <summary>Initializes compute kernels and resources once, with a canary dispatch.</summary>
		private void EnsureInitialized()
		{
			if (initialized)
			{
				return;
			}
			initialized = true;
			try
			{
				material = new PostMaterial(renderer, "post_gtao");
				copyMaterial = new PostMaterial(renderer, "post_copy");
				quad = new FullScreenTriangle();
			}
			catch (Exception ex)
			{
				Log("[AO] Composite material failed, pass bypasses: " + ex.Message);
				failed = true;
				return;
			}
			if (renderer.Capabilities == null || !renderer.Capabilities.SupportsComputeShaders)
			{
				Log("[AO] GL 4.3 compute unavailable; using passthrough.");
				return;
			}
			try
			{
				smokeShader = new ComputeShader("ao_smoke");
				depthShader = new ComputeShader("ao_depth");
				depthMipsShader = new ComputeShader("ao_depth_mips");
				gtaoShader = new ComputeShader("ao_gtao");
				gtaoBentShader = new ComputeShader("ao_gtao", "#define AO_BENT_NORMALS 1" + Environment.NewLine);
				vbaoShader = new ComputeShader("ao_vbao");
				bilateralShader = new ComputeShader("bilateral");
				bilateralBentShader = new ComputeShader("bilateral", "#define AO_BENT_NORMALS 1" + Environment.NewLine);
				atrousShader = new ComputeShader("ao_atrous");
				atrousBentShader = new ComputeShader("ao_atrous", "#define AO_BENT_NORMALS 1" + Environment.NewLine);
				if (!RunSmokeTest())
				{
					ReleaseKernels();
					Log("[AO] Compute smoke test failed; using passthrough.");
					return;
				}
				Available = true;
				Log("[AO] GL 4.3 compute kernels ready (GTAO + VBAO, weighted depth MIPs, optional bent normals).");
			}
			catch (Exception ex)
			{
				ReleaseKernels();
				SilkGl.Context?.GetError();
				Log("[AO] Compute setup failed, using passthrough: " + ex.Message);
			}
		}

		private bool RunSmokeTest()
		{
			const int size = 8;
			int src = 0;
			int dst = 0;
			try
			{
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				if (gl == null)
				{
					throw new InvalidOperationException("Silk.NET.OpenGL unavailable");
				}
				gl.GetError();
				src = (int)gl.GenTexture();
				gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)src);
				SetTextureParameters(Silk.NET.OpenGL.TextureMinFilter.Nearest, Silk.NET.OpenGL.TextureMagFilter.Nearest);
				byte[] white = new byte[size * size * 4];
				for (int i = 0; i < white.Length; i++) white[i] = 255;
				unsafe
				{
					fixed (byte* pin = white)
					{
						gl.TexImage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, 0, Silk.NET.OpenGL.InternalFormat.Rgba8, (uint)size, (uint)size, 0,
							Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.UnsignedByte, pin);
					}
				}
				dst = (int)gl.GenTexture();
				gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)dst);
				SetTextureParameters(Silk.NET.OpenGL.TextureMinFilter.Nearest, Silk.NET.OpenGL.TextureMagFilter.Nearest);
				gl.TexStorage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, 1, Silk.NET.OpenGL.SizedInternalFormat.R16f, (uint)size, (uint)size);
				gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, 0);

				gl.BindImageTexture(0, (uint)src, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.ReadOnly, Silk.NET.OpenGL.InternalFormat.Rgba8);
				gl.BindImageTexture(AoImageUnit, (uint)dst, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, Silk.NET.OpenGL.InternalFormat.R16f);
				smokeShader.Activate();
				smokeShader.Dispatch(1, 1, 1);
				SilkGl.Context?.MemoryBarrier(Silk.NET.OpenGL.MemoryBarrierMask.ShaderImageAccessBarrierBit | Silk.NET.OpenGL.MemoryBarrierMask.TextureFetchBarrierBit);
				ComputeShader.Deactivate();
				UnbindImages();
				return (int)gl.GetError() == 0;
			}
			catch (Exception ex)
			{
				Log("[AO] Smoke test exception: " + ex.Message);
				return false;
			}
			finally
			{
				ComputeShader.Deactivate();
				UnbindImages();
				if (src != 0) SilkGl.Context?.DeleteTexture((uint)src);
				if (dst != 0) SilkGl.Context?.DeleteTexture((uint)dst);
			}
		}

		private static void SetTextureParameters(Silk.NET.OpenGL.TextureMinFilter min, Silk.NET.OpenGL.TextureMagFilter mag)
		{
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)min);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)mag);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureWrapS, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureWrapT, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
		}

		private AoUniformState BuildState(BaseRenderer host, RenderTarget source)
		{
			return BuildState(host, source.Width, source.Height);
		}

		private AoUniformState BuildState(BaseRenderer host, int width, int height, bool upscalerPath = false,
			int computeWidth = 0, int computeHeight = 0)
		{
			AoUniformState state = new AoUniformState();
			state.Mode = host.currentOptions.AoMode;
			state.Near = (float)Math.Max(0.01, host.currentOptions.NearClipScenery);
			state.Far = Math.Max(state.Near + 1.0f, (float)host.currentOptions.ViewingDistance);
			// Bias counteracts the height-field assumption.
			state.Radius = Clamp(host.currentOptions.AoRadius, 0.1f, 5.0f)
				* Clamp(host.currentOptions.GtaoRadiusMultiplier, 0.3f, 3.0f);
			state.Power = Clamp(host.currentOptions.AoPower, 0.5f, 3.0f);
			state.Intensity = Clamp(host.currentOptions.AoIntensity, 0.0f, 2.0f);
			state.ResolutionScale = host.currentOptions.AoResolutionScale;
			if (state.ResolutionScale <= 0.0f) state.ResolutionScale = 0.5f;
			// AO resolution is relative to the window, not the upscaler target.
			int aoSourceWidth = computeWidth > 0 ? computeWidth : width;
			int aoSourceHeight = computeHeight > 0 ? computeHeight : height;
			state.HalfWidth = Math.Max(1, (int)Math.Round(aoSourceWidth * state.ResolutionScale));
			state.HalfHeight = Math.Max(1, (int)Math.Round(aoSourceHeight * state.ResolutionScale));
			state.FullWidth = Math.Max(1, width);
			state.FullHeight = Math.Max(1, height);
			state.Proj = host.CurrentProjectionMatrix;
			state.InvProj = InvertSafe(state.Proj);
			state.Slices = Clamp(host.currentOptions.GtaoSlices, 1, 8);
			state.Steps = Clamp(host.currentOptions.GtaoSteps, 1, 8);
			// 4x3 keeps the hemisphere affordable in the upscaler path.
			if ((upscalerPath || state.ResolutionScale >= 0.9f) && state.Mode == AmbientOcclusionMode.Gtao)
			{
				state.Slices = Math.Min(state.Slices, 4);
				state.Steps = Math.Min(state.Steps, 3);
			}
			if (state.Mode == AmbientOcclusionMode.Vbao)
			{
				// Without temporal accumulation VBAO needs more samples than GTAO.
				state.Slices = Math.Max(state.Slices, 4);
				state.Steps = Math.Max(state.Steps, 8);
			}
			// Falloff is a fraction of the biased radius, matching XeGTAO's 0.615.
			state.FalloffRange = Math.Min(state.Radius * 0.99f,
				Clamp(host.currentOptions.GtaoFalloffRange, 0.05f, 1.0f) * state.Radius);
			state.ThinOccluder = Clamp(host.currentOptions.GtaoThinOccluder, 0.0f, 0.7f);
			state.MipOffset = Clamp(host.currentOptions.GtaoDepthMipOffset, 0.0f, 6.0f);
			state.FastMath = host.currentOptions.AoFastMath ? 1 : 0;
			// Bent normals are GTAO-only; VBAO has no directional term.
			state.UseBentNormals = host.currentOptions.AoBentNormals
				&& state.Mode == AmbientOcclusionMode.Gtao ? 1 : 0;
			state.BlurRadius = Clamp(host.currentOptions.AoBlurRadius, 0, 8);
			state.DebugView = host.currentOptions.AoDebugView ? 1 : 0;
			// World-up in view space, taken from the camera basis.
			Matrix4D view = host.CurrentViewMatrix;
			state.BentLightDir = new Vector3(
				(float)view.Row0.Y, (float)view.Row1.Y, (float)view.Row2.Y);
			state.FadeNear = state.Far * FadeNearFactor;
			state.FadeFar = state.Far * FadeFarFactor;
			return state;
		}

		private static float Clamp(float value, float min, float max)
		{
			return value < min ? min : value > max ? max : value;
		}

		private static int Clamp(int value, int min, int max)
		{
			return value < min ? min : value > max ? max : value;
		}

		private static Matrix4D InvertSafe(Matrix4D value)
		{
			try
			{
				return Matrix4D.Invert(value);
			}
			catch
			{
				return Matrix4D.Identity;
			}
		}

		private void EnsureTextures(AoUniformState state)
		{
			// Five weighted depth MIPs (see ao_depth_mips.comp) are read with textureLod.
			EnsureMipTexture(ref depthMipsTexture, ref depthMipsWidth, ref depthMipsHeight,
				ref depthMipsFormat, state.HalfWidth, state.HalfHeight);
			// Bent normals pack XYZ + visibility into RGBA16F; without them the
			// single-channel R16F path keeps its lower bandwidth.
			Silk.NET.OpenGL.SizedInternalFormat rawFormat = state.UseBentNormals == 1
				? Silk.NET.OpenGL.SizedInternalFormat.Rgba16f : Silk.NET.OpenGL.SizedInternalFormat.R16f;
			EnsureTexture(ref linearDepthTexture, ref linearWidth, ref linearHeight, ref linearFormat,
				state.HalfWidth, state.HalfHeight, Silk.NET.OpenGL.SizedInternalFormat.R16f, Silk.NET.OpenGL.SizedInternalFormat.R32f,
				Silk.NET.OpenGL.TextureMinFilter.Nearest, Silk.NET.OpenGL.TextureMagFilter.Nearest);
			EnsureTexture(ref normalTexture, ref normalWidth, ref normalHeight, ref normalFormat,
				state.HalfWidth, state.HalfHeight, Silk.NET.OpenGL.SizedInternalFormat.Rgba16f, Silk.NET.OpenGL.SizedInternalFormat.Rgba8,
				Silk.NET.OpenGL.TextureMinFilter.Nearest, Silk.NET.OpenGL.TextureMagFilter.Nearest);
			EnsureTexture(ref edgesTexture, ref edgesWidth, ref edgesHeight, ref edgesFormat,
				state.HalfWidth, state.HalfHeight, Silk.NET.OpenGL.SizedInternalFormat.R8, Silk.NET.OpenGL.SizedInternalFormat.R8,
				Silk.NET.OpenGL.TextureMinFilter.Nearest, Silk.NET.OpenGL.TextureMagFilter.Nearest);
			// Linear filtering gives each tap a 2x2 footprint at no extra fetch cost.
			EnsureTexture(ref aoTexture, ref aoWidth, ref aoHeight, ref aoFormat,
				state.HalfWidth, state.HalfHeight, rawFormat, Silk.NET.OpenGL.SizedInternalFormat.R8,
				Silk.NET.OpenGL.TextureMinFilter.Linear, Silk.NET.OpenGL.TextureMagFilter.Linear);
			EnsureTexture(ref aoPingTexture, ref pingWidth, ref pingHeight, ref pingFormat,
				state.HalfWidth, state.HalfHeight, rawFormat, Silk.NET.OpenGL.SizedInternalFormat.R8,
				Silk.NET.OpenGL.TextureMinFilter.Linear, Silk.NET.OpenGL.TextureMagFilter.Linear);
			EnsureTexture(ref aoDenoisedTexture, ref denoisedWidth, ref denoisedHeight, ref denoisedFormat,
				state.FullWidth, state.FullHeight, rawFormat, Silk.NET.OpenGL.SizedInternalFormat.R8,
				Silk.NET.OpenGL.TextureMinFilter.Linear, Silk.NET.OpenGL.TextureMagFilter.Linear);
			if (linearDepthTexture == 0 || normalTexture == 0 || edgesTexture == 0 || aoTexture == 0
				|| aoPingTexture == 0 || aoDenoisedTexture == 0)
			{
				throw new InvalidOperationException("AO target allocation failed");
			}
			// Compute image layouts require the exact formats declared in the kernels.
			if (linearFormat != Silk.NET.OpenGL.SizedInternalFormat.R16f || normalFormat != Silk.NET.OpenGL.SizedInternalFormat.Rgba16f
				|| edgesFormat != Silk.NET.OpenGL.SizedInternalFormat.R8 || depthMipsFormat != Silk.NET.OpenGL.SizedInternalFormat.R16f
				|| (aoFormat != Silk.NET.OpenGL.SizedInternalFormat.R16f && aoFormat != Silk.NET.OpenGL.SizedInternalFormat.Rgba16f))
			{
				throw new InvalidOperationException("float image formats unsupported by this driver");
			}
		}

		private static void EnsureTexture(ref int handle, ref int width, ref int height, ref Silk.NET.OpenGL.SizedInternalFormat format,
			int wantedWidth, int wantedHeight, Silk.NET.OpenGL.SizedInternalFormat preferred, Silk.NET.OpenGL.SizedInternalFormat fallback,
			Silk.NET.OpenGL.TextureMinFilter min, Silk.NET.OpenGL.TextureMagFilter mag)
		{
			// Format is part of the target identity: bent normals switch R16F to RGBA16F.
			if (handle != 0 && width == wantedWidth && height == wantedHeight && format == preferred)
			{
				return;
			}
			if (handle != 0)
			{
				SilkGl.Context?.DeleteTexture((uint)handle);
				handle = 0;
			}
			width = 0;
			height = 0;
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			gl.GetError();
			int texture = (int)gl.GenTexture();
			gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)texture);
			SetTextureParameters(min, mag);
			Silk.NET.OpenGL.SizedInternalFormat actual = preferred;
			try
			{
				gl.TexStorage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, 1, preferred, (uint)wantedWidth, (uint)wantedHeight);
			}
			catch
			{
				gl.GetError();
				actual = fallback;
				unsafe
				{
					gl.TexImage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, 0, (Silk.NET.OpenGL.InternalFormat)(int)fallback,
						(uint)wantedWidth, (uint)wantedHeight, 0, Silk.NET.OpenGL.PixelFormat.Rgba,
						Silk.NET.OpenGL.PixelType.UnsignedByte, (void*)IntPtr.Zero);
				}
			}
			gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, 0);
			if ((int)gl.GetError() != 0)
			{
				gl.DeleteTexture((uint)texture);
				return;
			}
			handle = texture;
			width = wantedWidth;
			height = wantedHeight;
			format = actual;
		}

		/// <summary>Allocates an immutable R16F texture with five mip levels.</summary>
		private static void EnsureMipTexture(ref int handle, ref int width, ref int height,
			ref Silk.NET.OpenGL.SizedInternalFormat format, int wantedWidth, int wantedHeight)
		{
			if (handle != 0 && width == wantedWidth && height == wantedHeight)
			{
				return;
			}
			if (handle != 0)
			{
				SilkGl.Context?.DeleteTexture((uint)handle);
				handle = 0;
			}
			width = 0;
			height = 0;
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			gl.GetError();
			int texture = (int)gl.GenTexture();
			gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)texture);
			SetTextureParameters(Silk.NET.OpenGL.TextureMinFilter.NearestMipmapLinear, Silk.NET.OpenGL.TextureMagFilter.Nearest);
			gl.TexStorage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, 5, Silk.NET.OpenGL.SizedInternalFormat.R16f, (uint)wantedWidth, (uint)wantedHeight);
			gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, 0);
			if ((int)gl.GetError() != 0)
			{
				gl.DeleteTexture((uint)texture);
				return;
			}
			handle = texture;
			width = wantedWidth;
			height = wantedHeight;
			format = Silk.NET.OpenGL.SizedInternalFormat.R16f;
		}

		private bool NeedUniforms(AoUniformState state)
		{
			if (uploaded.Equals(state))
			{
				return false;
			}
			uploaded = state;
			return true;
		}

		private void DispatchDepth(int depthTexture, AoUniformState state, bool write)
		{
			depthShader.Activate();
			try
			{
				BindSampler(depthShader, "uDepthTex", depthTexture, DepthUnit);
				SilkGl.Context?.BindImageTexture((uint)AoImageUnit, (uint)linearDepthTexture, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, (Silk.NET.OpenGL.InternalFormat)(int)linearFormat);
				SilkGl.Context?.BindImageTexture((uint)NormalImageUnit, (uint)normalTexture, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, (Silk.NET.OpenGL.InternalFormat)(int)normalFormat);
				SilkGl.Context?.BindImageTexture((uint)EdgesUnit, (uint)edgesTexture, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, (Silk.NET.OpenGL.InternalFormat)(int)edgesFormat);
				if (write)
				{
					depthShader.SetFloat("uNear", state.Near);
					depthShader.SetFloat("uFar", state.Far);
					depthShader.SetVector2("uResolution", state.HalfWidth, state.HalfHeight);
					depthShader.SetMatrix4("uInvProj", state.InvProj);
				}
				RunKernel(depthShader, state.HalfWidth, state.HalfHeight);
			}
			finally
			{
				EndDispatch();
			}
		}

		/// <summary>Builds the weighted depth MIP chain used for distant AO taps.</summary>
		private void DispatchDepthMips(AoUniformState state, bool write)
		{
			depthMipsShader.Activate();
			try
			{
				BindSampler(depthMipsShader, "uLinearDepthTex", linearDepthTexture, LinearSamplerUnit);
				// Five levels of the same R16F texture bound to distinct image units.
				SilkGl.Context?.BindImageTexture(2, (uint)depthMipsTexture, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, (Silk.NET.OpenGL.InternalFormat)(int)depthMipsFormat);
				SilkGl.Context?.BindImageTexture(3, (uint)depthMipsTexture, 1, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, (Silk.NET.OpenGL.InternalFormat)(int)depthMipsFormat);
				SilkGl.Context?.BindImageTexture(6, (uint)depthMipsTexture, 2, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, (Silk.NET.OpenGL.InternalFormat)(int)depthMipsFormat);
				SilkGl.Context?.BindImageTexture(7, (uint)depthMipsTexture, 3, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, (Silk.NET.OpenGL.InternalFormat)(int)depthMipsFormat);
				SilkGl.Context?.BindImageTexture(8, (uint)depthMipsTexture, 4, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, (Silk.NET.OpenGL.InternalFormat)(int)depthMipsFormat);
				if (write)
				{
					depthMipsShader.SetVector2("uResolution", state.HalfWidth, state.HalfHeight);
					depthMipsShader.SetFloat("uRadius", state.Radius);
				}
				// Each invocation covers a 2x2 block of mip 0.
				int threadsX = Math.Max(1, (state.HalfWidth + 1) / 2);
				int threadsY = Math.Max(1, (state.HalfHeight + 1) / 2);
				RunKernel(depthMipsShader, threadsX, threadsY);
			}
			finally
			{
				EndDispatch();
			}
		}

		private static uint HilbertIndex(int x, int y)
		{
			uint px = (uint)x & 63u;
			uint py = (uint)y & 63u;
			uint index = 0u;
			for (uint level = 32u; level > 0u; level /= 2u)
			{
				uint rx = (px & level) != 0u ? 1u : 0u;
				uint ry = (py & level) != 0u ? 1u : 0u;
				index += level * level * ((3u * rx) ^ ry);
				if (ry == 0u)
				{
					if (rx == 1u)
					{
						px = 63u - px;
						py = 63u - py;
					}
					uint temp = px;
					px = py;
					py = temp;
				}
			}
			return index;
		}

		private void EnsureHilbertLut()
		{
			if (hilbertTexture != 0)
			{
				return;
			}
			const int size = 64;
			float[] values = new float[size * size];
			for (int y = 0; y < size; y++)
			{
				for (int x = 0; x < size; x++)
				{
					values[y * size + x] = HilbertIndex(x, y);
				}
			}
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			hilbertTexture = (int)gl.GenTexture();
			gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)hilbertTexture);
			unsafe
			{
				fixed (float* pin = values)
				{
					gl.TexImage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, 0, Silk.NET.OpenGL.InternalFormat.R32f, (uint)size, (uint)size, 0,
						Silk.NET.OpenGL.PixelFormat.Red, Silk.NET.OpenGL.PixelType.Float, pin);
				}
			}
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)Silk.NET.OpenGL.TextureMinFilter.Nearest);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)Silk.NET.OpenGL.TextureMagFilter.Nearest);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureWrapS, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
			gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureWrapT, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
			gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, 0);
		}

		private void DispatchOcclusion(AoUniformState state, bool write)
		{
			ComputeShader shader;
			if (state.Mode == AmbientOcclusionMode.Vbao)
			{
				shader = vbaoShader;
			}
			else
			{
				shader = state.UseBentNormals == 1 ? gtaoBentShader : gtaoShader;
			}
			shader.Activate();
			try
			{
				// The hierarchical depth texture replaces the base-level linear depth.
				BindSampler(shader, "uLinearDepthTex", depthMipsTexture, LinearSamplerUnit);
				BindSampler(shader, "uNormalTex", normalTexture, NormalSamplerUnit);
				EnsureHilbertLut();
				BindSampler(shader, "uHilbertLut", hilbertTexture, hilbertUnit);
				SilkGl.Context?.BindImageTexture((uint)AoImageUnit, (uint)aoTexture, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, (Silk.NET.OpenGL.InternalFormat)(int)aoFormat);
				if (write)
				{
					shader.SetFloat("uNear", state.Near);
					shader.SetFloat("uFar", state.Far);
					shader.SetVector2("uResolution", state.HalfWidth, state.HalfHeight);
					shader.SetMatrix4("uProj", state.Proj);
					shader.SetMatrix4("uInvProj", state.InvProj);
					shader.SetFloat("uRadius", state.Radius);
					shader.SetFloat("uPower", state.Power);
					shader.SetInt("uSlices", state.Slices);
					shader.SetInt("uSteps", state.Steps);
					shader.SetFloat("uFalloffRange", state.FalloffRange);
					shader.SetFloat("uMipOffset", state.MipOffset);
					shader.SetFloat("uThinOccluder", state.ThinOccluder);
					shader.SetInt("uFastMath", state.FastMath);
				}
				RunKernel(shader, state.HalfWidth, state.HalfHeight);
			}
			finally
			{
				EndDispatch();
			}
		}

		/// <summary>Two edge-aware a-trous levels on the AO grid, wider than the 3x3 bilateral.</summary>
		private void DispatchATrous(AoUniformState state)
		{
			for (int level = 0; level < 2; level++)
			{
				int input = level == 0 ? aoTexture : aoPingTexture;
				int output = level == 0 ? aoPingTexture : aoTexture;
				Silk.NET.OpenGL.SizedInternalFormat format = level == 0 ? pingFormat : aoFormat;
				ComputeShader shader = state.UseBentNormals == 1 ? atrousBentShader : atrousShader;
				if (shader == null)
				{
					return;
				}
				shader.Activate();
				try
				{
					BindSampler(shader, "uValueTex", input, AoSamplerUnit);
					BindSampler(shader, "uEdgesTex", edgesTexture, EdgesUnit);
					SilkGl.Context?.BindImageTexture((uint)AoImageUnit, (uint)output, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, (Silk.NET.OpenGL.InternalFormat)(int)format);
					shader.SetVector2("uResolution", state.HalfWidth, state.HalfHeight);
					shader.SetInt("uStep", level == 0 ? 1 : 2);
					RunKernel(shader, state.HalfWidth, state.HalfHeight);
				}
				finally
				{
					EndDispatch();
				}
			}
		}

		/// <summary>Final edge-aware upsample from the denoised AO grid to native size.</summary>
		private void DispatchDenoise(AoUniformState state)
		{
			int input = aoTexture;
			int output = aoDenoisedTexture;
			Silk.NET.OpenGL.SizedInternalFormat format = denoisedFormat;
			int width = state.FullWidth;
			int height = state.FullHeight;
			ComputeShader shader = state.UseBentNormals == 1 ? bilateralBentShader : bilateralShader;
			shader.Activate();
			try
			{
				BindSampler(shader, "uValueTex", input, AoSamplerUnit);
				BindSampler(shader, "uEdgesTex", edgesTexture, EdgesUnit);
				SilkGl.Context?.BindImageTexture((uint)AoImageUnit, (uint)output, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, (Silk.NET.OpenGL.InternalFormat)(int)format);
				shader.SetVector2("uResolution", width, height);
				shader.SetInt("uDirection", 1);
				int blurRadius = state.BlurRadius;
				// Widen the footprint where there is no upsample to hide noise.
				if (blurRadius > 0 && (state.UseBentNormals == 1 || state.ResolutionScale >= 0.9f))
				{
					blurRadius = Math.Max(blurRadius, 5);
				}
				if (state.Mode == AmbientOcclusionMode.Vbao && blurRadius > 0)
				{
					blurRadius = 8;
				}
				shader.SetInt("uRadius", blurRadius);
				RunKernel(shader, width, height);
			}
			finally
			{
				EndDispatch();
			}
		}

		/// <summary>Issues one 8x8 work-group dispatch and the dependent-read barrier.</summary>
		private static void RunKernel(ComputeShader shader, int width, int height)
		{
			int groupsX = Math.Max(1, (width + LocalSize - 1) / LocalSize);
			int groupsY = Math.Max(1, (height + LocalSize - 1) / LocalSize);
			shader.Dispatch(groupsX, groupsY, 1);
			SilkGl.Context?.MemoryBarrier(Silk.NET.OpenGL.MemoryBarrierMask.ShaderImageAccessBarrierBit | Silk.NET.OpenGL.MemoryBarrierMask.TextureFetchBarrierBit);
		}

		private static void EndDispatch()
		{
			ComputeShader.Deactivate();
			UnbindImages();
		}

		private static void BindSampler(ComputeShader shader, string uniform, int texture, int unit)
		{
			if (texture == 0)
			{
				return;
			}
			TextureBinder.Bind(unit, texture);
			shader.SetInt(uniform, unit);
		}

		private static void UnbindImages()
		{
			SilkGl.Context?.BindImageTexture((uint)AoImageUnit, 0, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, Silk.NET.OpenGL.InternalFormat.R16f);
			SilkGl.Context?.BindImageTexture((uint)NormalImageUnit, 0, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, Silk.NET.OpenGL.InternalFormat.Rgba16f);
			SilkGl.Context?.BindImageTexture((uint)EdgesUnit, 0, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, Silk.NET.OpenGL.InternalFormat.R8);
			SilkGl.Context?.BindImageTexture(6, 0, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, Silk.NET.OpenGL.InternalFormat.R16f);
			SilkGl.Context?.BindImageTexture(8, 0, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, Silk.NET.OpenGL.InternalFormat.R16f);
		}

		private void SetCompositeUniforms(AoUniformState state, int depthWidth, int depthHeight)
		{
			// Other passes rebind this program, so rewrite the uniforms every frame.
			material.SetInt("uAo", aoUnit);
			material.SetInt("uDepth", DepthUnit);
			material.SetFloat("uIntensity", state.Intensity);
			material.SetFloat("uShadowClamp", ShadowClamp);
			material.SetFloat("uFadeNear", state.FadeNear);
			material.SetFloat("uFadeFar", state.FadeFar);
			material.SetFloat("uNear", state.Near);
			material.SetFloat("uFar", state.Far);
			// The guard samples uDepth, so its step must match the depth texel size.
			material.SetVec2("uResolution", new Silk.NET.Maths.Vector2D<float>(depthWidth, depthHeight));
			material.SetInt("uDebugView", state.DebugView);
			material.SetInt("uBentNormals", state.UseBentNormals);
			material.SetVec3("uBentLightDir", SilkMathConversions.ToSilk(state.BentLightDir));
		}

		private void Passthrough(RenderTarget source)
		{
			if (copyMaterial == null || quad == null)
			{
				return;
			}
			copyMaterial.Activate(source.ColorTexture, 0.0f);
			quad.Draw();
		}

		private void LogBypass(string reason)
		{
			if (loggedBypass)
			{
				return;
			}
			loggedBypass = true;
			Log("[AO] Bypassing AO: " + reason + ".");
		}

		private void Log(string text)
		{
			try
			{
				renderer.fileSystem?.AppendToLogFile(text);
			}
			catch
			{
				// ignored: logging must not throw
			}
		}

		/// <summary>
		/// Per-frame failures must not append to the log forever. A driver rejecting one
		/// image format used to write a line every frame at 60 fps, which grew the log
		/// without bound and could stall the app. Report the first occurrence only.
		/// </summary>
		private void LogFailure(string text)
		{
			if (loggedFailure)
			{
				return;
			}
			loggedFailure = true;
			Log(text);
		}

		private void ReleaseKernels()
		{
			smokeShader?.Dispose();
			depthShader?.Dispose();
			depthMipsShader?.Dispose();
			gtaoShader?.Dispose();
			gtaoBentShader?.Dispose();
			vbaoShader?.Dispose();
			bilateralShader?.Dispose();
			bilateralBentShader?.Dispose();
			atrousShader?.Dispose();
			atrousBentShader?.Dispose();
			smokeShader = null;
			depthShader = null;
			depthMipsShader = null;
			gtaoShader = null;
			gtaoBentShader = null;
			vbaoShader = null;
			bilateralShader = null;
			bilateralBentShader = null;
			atrousShader = null;
			atrousBentShader = null;
			Available = false;
		}

		public override void Resize(int width, int height)
		{
			// Textures are keyed off the compositor source size and rebuilt lazily in
			// EnsureTextures; no explicit work is needed here.
		}

		public override void Dispose()
		{
			if (disposed)
			{
				return;
			}
			disposed = true;
			ReleaseKernels();
			material?.Dispose();
			copyMaterial?.Dispose();
			quad?.Dispose();
			compositeTarget?.Dispose();
			material = null;
			copyMaterial = null;
			quad = null;
			compositeTarget = null;
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.DeleteTexture((uint)linearDepthTexture);
				gl.DeleteTexture((uint)depthMipsTexture);
				gl.DeleteTexture((uint)normalTexture);
				gl.DeleteTexture((uint)edgesTexture);
				gl.DeleteTexture((uint)aoTexture);
				gl.DeleteTexture((uint)aoPingTexture);
				gl.DeleteTexture((uint)aoDenoisedTexture);
				gl.DeleteTexture((uint)hilbertTexture);
			}
			linearDepthTexture = depthMipsTexture = normalTexture = edgesTexture = aoTexture = aoPingTexture = aoDenoisedTexture = 0;
			hilbertTexture = 0;
			GC.SuppressFinalize(this);
		}

		private struct AoUniformState : IEquatable<AoUniformState>
		{
			public AmbientOcclusionMode Mode;
			public float Near;
			public float Far;
			public float Radius;
			public float Power;
			public float Intensity;
			public float ResolutionScale;
			public int HalfWidth;
			public int HalfHeight;
			public int FullWidth;
			public int FullHeight;
			public Matrix4D Proj;
			public Matrix4D InvProj;
			public int Slices;
			public int Steps;
			public float FalloffRange;
			public float ThinOccluder;
			public float MipOffset;
			public int FastMath;
			public int UseBentNormals;
			public Vector3 BentLightDir;
			public int BlurRadius;
			public int DebugView;
			public float FadeNear;
			public float FadeFar;

			public bool Equals(AoUniformState other)
			{
				return Mode == other.Mode && Near == other.Near && Far == other.Far
					&& Radius == other.Radius && Power == other.Power && Intensity == other.Intensity
					&& ResolutionScale == other.ResolutionScale && HalfWidth == other.HalfWidth
					&& HalfHeight == other.HalfHeight && FullWidth == other.FullWidth && FullHeight == other.FullHeight
					&& Proj.Equals(other.Proj) && InvProj.Equals(other.InvProj)
					&& Slices == other.Slices && Steps == other.Steps && FalloffRange == other.FalloffRange
					&& ThinOccluder == other.ThinOccluder && MipOffset == other.MipOffset
					&& FastMath == other.FastMath && UseBentNormals == other.UseBentNormals
					&& BentLightDir.Equals(other.BentLightDir)
					&& BlurRadius == other.BlurRadius
					&& DebugView == other.DebugView && FadeNear == other.FadeNear && FadeFar == other.FadeFar;
			}

			public override bool Equals(object obj)
			{
				return obj is AoUniformState && Equals((AoUniformState)obj);
			}

			public override int GetHashCode()
			{
				return HalfWidth ^ (HalfHeight << 8) ^ (int)(Radius * 100.0f) ^ Slices ^ Steps;
			}
		}
	}
}

