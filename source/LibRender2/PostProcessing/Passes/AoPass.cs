using System;
using System.Collections.Generic;
using LibRender2.Shaders;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenTK;
using OpenTK.Graphics.OpenGL;

namespace LibRender2.PostProcessing.Passes
{
	/// <summary>
	/// Screen-space ambient occlusion inside the compositor chain.
	///
	/// Geometry path (GL 4.3): full-res scene depth -&gt; half-res linear depth,
	/// normal and packed depth edges -&gt; weighted 5-level depth MIP chain (hierarchical
	/// sampling) -&gt; GTAO horizon estimate (optionally with a bent normal) or GT-VBAO
	/// sector masks -&gt; edge-aware 3x3 denoise + upsample -&gt; full-screen composite.
	/// The composite is a fragment pass so it works with both SDR and internal-HDR
	/// scenes and never needs to bind the scene colour as a writable image.
	///
	/// Fallbacks: GL &lt; 4.3, failed smoke test, missing kernels, unsupported float
	/// image formats and a missing scene depth texture bypass to a plain copy. The
	/// upscaler's low-resolution depth texture is used when upscaling is active, so AO
	/// and spatial upscaling compose correctly. A per-frame dispatch failure bypasses
	/// only that frame. Nothing here changes scene state permanently.
	///
	/// AZDO: uniform locations are cached once, uniforms go through ProgramUniform*
	/// (no program rebinding for writes), sampler binds use the GL 4.5 DSA path with a
	/// GL 4.1 fallback, and an unchanged configuration skips every uniform write.
	/// </summary>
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
		private ComputeShader smokeShader;
		private ComputeShader depthShader;
		private ComputeShader depthMipsShader;
		private ComputeShader gtaoShader;
		private ComputeShader gtaoBentShader;
		private ComputeShader vbaoShader;
		private ComputeShader bilateralShader;
		private ComputeShader bilateralBentShader;
		private PostMaterial material;
		private PostMaterial copyMaterial;
		private FullScreenTriangle quad;
		// Low-resolution colour target used by the AO-before-upscale path.
		private RenderTarget sceneColorTarget;
		private AoUniformState? afterUpscaleState;

		private int linearDepthTexture;
		private int depthMipsTexture;
		private int depthMipsWidth;
		private int depthMipsHeight;
		private SizedInternalFormat depthMipsFormat;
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
		private SizedInternalFormat linearFormat;
		private SizedInternalFormat normalFormat;
		private SizedInternalFormat edgesFormat;
		private SizedInternalFormat aoFormat;
		private SizedInternalFormat pingFormat;
		private SizedInternalFormat denoisedFormat;

		private bool initialized;
		private bool failed;
		private bool disposed;
		private bool loggedBypass;
		private AoUniformState uploaded;

		public override string Name => "AmbientOcclusion";
		public override string DisplayName => "Ambient Occlusion (GTAO / VBAO)";

		/// <summary>True when the GL 4.3 kernels are compiled and the smoke test passed.</summary>
		public bool Available { get; private set; }

		/// <summary>
		/// Zero intensity means the four compute dispatches cannot change the image, so both the
		/// compositor chain and the upscaler's before-upscale path skip them entirely.
		/// </summary>
		public override bool IsNoOp => renderer.currentOptions.AoIntensity <= 0.0f;

		public AoPass(BaseRenderer renderer)
		{
			this.renderer = renderer;
			Enabled = false;
			// Unit 1 is scene depth; reserve two units for the AO sampler and any
			// future auxiliary input without colliding with other chain passes.
			aoUnit = renderer.Compositor.ReserveTextureUnits(2);
		}

		/// <inheritdoc/>
		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Method", new[] { "GTAO", "VBAO" },
				() => renderer.currentOptions.AoMode == AmbientOcclusionMode.Vbao ? 1.0f : 0.0f,
				v => renderer.currentOptions.AoMode = v > 0.5f ? AmbientOcclusionMode.Vbao : AmbientOcclusionMode.Gtao),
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
			// When upscaling is active AO is applied inside the upscaler (before EASU/RCAS),
			// following AMD's pipeline guidance, so this compositor pass is not used then.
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

				GL.MemoryBarrier(MemoryBarrierFlags.TextureFetchBarrierBit);
				DispatchDepth(depthTexture, state, write);
				DispatchDepthMips(state, write);
				DispatchOcclusion(state, write);
				DispatchDenoise(true, state);
				DispatchDenoise(false, state);

				// The compositor has already bound this pass's destination FBO/viewport.
				material.Activate(source.ColorTexture, 0.0f);
				TextureBinder.Bind(aoUnit, aoDenoisedTexture);
				TextureBinder.Bind(DepthUnit, depthTexture);
				SetCompositeUniforms(state, write);
				quad.Draw();
			}
			catch (Exception ex)
			{
				// Never break the frame: bypass this frame only, no permanent latch.
				Log("[AO] dispatch failed, bypassing frame: " + ex.Message);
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

		/// <summary>
		/// Applies AO to the low-resolution scene colour *before* the spatial upscaler runs.
		/// AMD places screen-space ambient occlusion in "Post processing A", i.e. at render
		/// resolution ahead of FSR. The returned texture must be used as the upscaler source.
		/// Returns the untouched input when AO is unavailable, so this is always safe to call.
		/// </summary>
		public int ApplyBeforeUpscale(BaseRenderer host, int inputTexture, int depthTexture, int width, int height)
		{
			if (disposed || inputTexture == 0 || depthTexture == 0)
			{
				return inputTexture;
			}
			EnsureInitialized();
			if (!Available || failed)
			{
				return inputTexture;
			}
			try
			{
				// Honour the user's AO Resolution setting here too. The old code forced
				// fullScale=true, so a 50% setting still ran every GTAO tap at the full
				// render resolution - a large cost that grew with the window size. The
				// bilateral pass already upsamples from the AO resolution to `width`x`height`,
				// so the upscaler still receives a full render-resolution colour texture.
				AoUniformState state = BuildState(host, width, height, true);
				EnsureTextures(state);
				bool write = NeedUniforms(state);

				GL.MemoryBarrier(MemoryBarrierFlags.TextureFetchBarrierBit);
				DispatchDepth(depthTexture, state, write);
				DispatchDepthMips(state, write);
				DispatchOcclusion(state, write);
				DispatchDenoise(true, state);
				DispatchDenoise(false, state);

				if (sceneColorTarget == null || sceneColorTarget.Width != width || sceneColorTarget.Height != height)
				{
					sceneColorTarget?.Dispose();
					sceneColorTarget = new RenderTarget(width, height, false, RenderTargetFormat.Sdr, false, true);
				}
				GL.GetInteger(GetPName.FramebufferBinding, out int savedFbo);
				int[] savedViewport = new int[4];
				GL.GetInteger(GetPName.Viewport, savedViewport);
				bool depthTest = GL.IsEnabled(EnableCap.DepthTest);
				bool cullFace = GL.IsEnabled(EnableCap.CullFace);
				bool blend = GL.IsEnabled(EnableCap.Blend);
				try
				{
					// The scene pass left depth/cull/blend enabled; a fullscreen triangle must
					// not inherit them or the AO composite is silently discarded.
					GL.Disable(EnableCap.DepthTest);
					GL.Disable(EnableCap.CullFace);
					GL.Disable(EnableCap.Blend);
					sceneColorTarget.Bind();
					material.Activate(inputTexture, 0.0f);
					TextureBinder.Bind(aoUnit, aoDenoisedTexture);
					TextureBinder.Bind(DepthUnit, depthTexture);
					SetCompositeUniforms(state, write);
					quad.Draw();
				}
				finally
				{
					GL.BindFramebuffer(FramebufferTarget.Framebuffer, savedFbo);
					GL.Viewport(savedViewport[0], savedViewport[1], savedViewport[2], savedViewport[3]);
					if (depthTest) GL.Enable(EnableCap.DepthTest); else GL.Disable(EnableCap.DepthTest);
					if (cullFace) GL.Enable(EnableCap.CullFace); else GL.Disable(EnableCap.CullFace);
					if (blend) GL.Enable(EnableCap.Blend); else GL.Disable(EnableCap.Blend);
				}
				return sceneColorTarget.ColorTexture;
			}
			catch (Exception ex)
			{
				Log("[AO] before-upscale dispatch failed, using original colour: " + ex.Message);
				return inputTexture;
			}
			finally
			{
				ComputeShader.Deactivate();
				UnbindImages();
				TextureBinder.ResetActiveUnit();
			}
		}

		/// <summary>
		/// Computes the AO buffer only, at the cheap half-render-resolution, without
		/// compositing it. The result is applied by ApplyAfterUpscale once EASU/RCAS is
		/// finished. Keeping the heavy hemisphere sampling at low resolution and moving
		/// only the composite after the upscaler avoids RCAS sharpening AO noise into
		/// stripes while adding just one full-screen pass at native resolution.
		/// </summary>
		public bool PrepareAfterUpscale(BaseRenderer host, int depthTexture, int width, int height,
			int windowWidth, int windowHeight)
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
				// width/height = render resolution (denoise output); windowWidth/Height =
				// native resolution the AO grid is derived from, so AO quality is
				// independent of the upscaler preset. 50% is only the default value
				// of the Resolution slider - it is not forced here. 4x3 GTAO taps
				// keep even the 100% setting affordable.
				AoUniformState state = BuildState(host, width, height, true, windowWidth, windowHeight);
				EnsureTextures(state);
				bool write = NeedUniforms(state);
				GL.MemoryBarrier(MemoryBarrierFlags.TextureFetchBarrierBit);
				DispatchDepth(depthTexture, state, write);
				DispatchDepthMips(state, write);
				DispatchOcclusion(state, write);
				DispatchDenoise(true, state);
				DispatchDenoise(false, state);
				afterUpscaleState = state;
				return true;
			}
			catch (Exception ex)
			{
				Log("[AO] after-upscale prepare failed, AO skipped: " + ex.Message);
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

		/// <summary>
		/// Composites the already-computed AO over the finished full-resolution image.
		/// The upscaled colour and the render-resolution depth are sampled with linear
		/// filtering, so the render-resolution AO buffer is reconstructed smoothly onto
		/// the native grid. No extra GTAO work happens here - this is one textured quad.
		/// </summary>
		public int ApplyAfterUpscale(BaseRenderer host, int inputTexture, int depthTexture, int width, int height)
		{
			AoUniformState? state = afterUpscaleState;
			if (disposed || !state.HasValue || inputTexture == 0 || depthTexture == 0)
			{
				return inputTexture;
			}
			try
			{
				if (sceneColorTarget == null || sceneColorTarget.Width != width || sceneColorTarget.Height != height)
				{
					sceneColorTarget?.Dispose();
					sceneColorTarget = new RenderTarget(width, height, false, RenderTargetFormat.Sdr, false, true);
				}
				GL.GetInteger(GetPName.FramebufferBinding, out int savedFbo);
				int[] savedViewport = new int[4];
				GL.GetInteger(GetPName.Viewport, savedViewport);
				bool depthTest = GL.IsEnabled(EnableCap.DepthTest);
				bool cullFace = GL.IsEnabled(EnableCap.CullFace);
				bool blend = GL.IsEnabled(EnableCap.Blend);
				try
				{
					GL.Disable(EnableCap.DepthTest);
					GL.Disable(EnableCap.CullFace);
					GL.Disable(EnableCap.Blend);
					sceneColorTarget.Bind();
					material.Activate(inputTexture, 0.0f);
					TextureBinder.Bind(aoUnit, aoDenoisedTexture);
					TextureBinder.Bind(DepthUnit, depthTexture);
					SetCompositeUniforms(state.Value, false);
					quad.Draw();
				}
				finally
				{
					GL.BindFramebuffer(FramebufferTarget.Framebuffer, savedFbo);
					GL.Viewport(savedViewport[0], savedViewport[1], savedViewport[2], savedViewport[3]);
					if (depthTest) GL.Enable(EnableCap.DepthTest); else GL.Disable(EnableCap.DepthTest);
					if (cullFace) GL.Enable(EnableCap.CullFace); else GL.Disable(EnableCap.CullFace);
					if (blend) GL.Enable(EnableCap.Blend); else GL.Disable(EnableCap.Blend);
				}
				return sceneColorTarget.ColorTexture;
			}
			catch (Exception ex)
			{
				Log("[AO] after-upscale composite failed, using upscaled colour: " + ex.Message);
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
			if (renderer.Capabilities == null || !renderer.Capabilities.IsAtLeast(4, 3))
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
				GL.GetError();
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
				GL.GetError();
				src = GL.GenTexture();
				GL.BindTexture(TextureTarget.Texture2D, src);
				SetTextureParameters(TextureMinFilter.Nearest, TextureMagFilter.Nearest);
				byte[] white = new byte[size * size * 4];
				for (int i = 0; i < white.Length; i++) white[i] = 255;
				GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, size, size, 0,
					OpenTK.Graphics.OpenGL.PixelFormat.Rgba, PixelType.UnsignedByte, white);
				dst = GL.GenTexture();
				GL.BindTexture(TextureTarget.Texture2D, dst);
				SetTextureParameters(TextureMinFilter.Nearest, TextureMagFilter.Nearest);
				GL.TexStorage2D(TextureTarget2d.Texture2D, 1, SizedInternalFormat.R16f, size, size);
				GL.BindTexture(TextureTarget.Texture2D, 0);

				GL.BindImageTexture(0, src, 0, false, 0, TextureAccess.ReadOnly, SizedInternalFormat.Rgba8);
				GL.BindImageTexture(AoImageUnit, dst, 0, false, 0, TextureAccess.WriteOnly, SizedInternalFormat.R16f);
				smokeShader.Activate();
				smokeShader.Dispatch(1, 1, 1);
				GL.MemoryBarrier(MemoryBarrierFlags.ShaderImageAccessBarrierBit | MemoryBarrierFlags.TextureFetchBarrierBit);
				ComputeShader.Deactivate();
				UnbindImages();
				return GL.GetError() == ErrorCode.NoError;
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
				if (src != 0) GL.DeleteTexture(src);
				if (dst != 0) GL.DeleteTexture(dst);
			}
		}

		private static void SetTextureParameters(TextureMinFilter min, TextureMagFilter mag)
		{
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)min);
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)mag);
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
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
			// XeGTAO's ray-traced auto-tune: the requested world radius is multiplied
			// by 1.457 to counter the inherent screen-space (height-field) bias.
			state.Radius = Clamp(host.currentOptions.AoRadius, 0.1f, 5.0f)
				* Clamp(host.currentOptions.GtaoRadiusMultiplier, 0.3f, 3.0f);
			state.Power = Clamp(host.currentOptions.AoPower, 0.5f, 3.0f);
			state.Intensity = Clamp(host.currentOptions.AoIntensity, 0.0f, 2.0f);
			state.ResolutionScale = host.currentOptions.AoResolutionScale;
			if (state.ResolutionScale <= 0.0f) state.ResolutionScale = 0.5f;
			// AO quality must not follow the upscaler preset: with Ultra Performance
			// the render target is only 33% of the window, so deriving AO from it
			// makes the "100%" resolution setting meaningless. Compute from the
			// native window size instead and honour the user's Resolution value
			// literally (50% is just the DEFAULT, not a hard cap). The denoise V
			// pass still writes at render resolution, keeping the composite cheap.
			int aoSourceWidth = computeWidth > 0 ? computeWidth : width;
			int aoSourceHeight = computeHeight > 0 ? computeHeight : height;
			state.HalfWidth = Math.Max(1, (int)Math.Round(aoSourceWidth * state.ResolutionScale));
			state.HalfHeight = Math.Max(1, (int)Math.Round(aoSourceHeight * state.ResolutionScale));
			state.FullWidth = Math.Max(1, width);
			state.FullHeight = Math.Max(1, height);
			state.Proj = host.CurrentProjectionMatrix;
			state.InvProj = InvertSafe(state.Proj);
			state.InvView = InvertSafe(host.CurrentViewMatrix);
			state.CameraPos = new OpenTK.Vector3(
				(float)host.Camera.AbsolutePosition.X,
				(float)host.Camera.AbsolutePosition.Y,
				(float)-host.Camera.AbsolutePosition.Z);
			state.Slices = Clamp(host.currentOptions.GtaoSlices, 1, 8);
			state.Steps = Clamp(host.currentOptions.GtaoSteps, 1, 8);
			// 6x4 means 48 depth fetches per AO pixel. On top of the half-resolution
			// AO buffer that is still the largest single cost with FSR enabled, so
			// keep the same 4x3 hemisphere budget in the upscaler path. The bilateral
			// upsample and the FSR pass both hide the difference.
			if ((upscalerPath || state.ResolutionScale >= 0.9f) && state.Mode == AmbientOcclusionMode.Gtao)
			{
				state.Slices = Math.Min(state.Slices, 4);
				state.Steps = Math.Min(state.Steps, 3);
			}
			if (state.Mode == AmbientOcclusionMode.Vbao)
			{
				// Paper recommendations (Table 1 / section 4.1): 8-16 depth
				// samples per side, radius 0.8-3 m, stepped quadratically and
				// jittered. The paper can afford fewer slices because it
				// accumulates jittered slices over frames; we have no history
				// buffer, so keep at least 4 slices and 8 steps per side.
				state.Slices = Math.Max(state.Slices, 4);
				state.Steps = Math.Max(state.Steps, 8);
			}
			// Falloff is now a FRACTION of the (biased) effect radius, matching the
			// XeGTAO auto-tuned 0.615 value instead of an absolute metre distance.
			state.FalloffRange = Math.Min(state.Radius * 0.99f,
				Clamp(host.currentOptions.GtaoFalloffRange, 0.05f, 1.0f) * state.Radius);
			state.ThinOccluder = Clamp(host.currentOptions.GtaoThinOccluder, 0.0f, 0.7f);
			state.MipOffset = Clamp(host.currentOptions.GtaoDepthMipOffset, 0.0f, 6.0f);
			state.FastMath = host.currentOptions.AoFastMath ? 1 : 0;
			// Bent normals are a GTAO-only feature (Algorithm 2); VBAO's bitmask
			// estimator has no equivalent directional term.
			state.UseBentNormals = host.currentOptions.AoBentNormals
				&& state.Mode == AmbientOcclusionMode.Gtao ? 1 : 0;
			state.BlurRadius = Clamp(host.currentOptions.AoBlurRadius, 0, 8);
			state.DebugView = host.currentOptions.AoDebugView ? 1 : 0;
			// World-up expressed in view space: rows of the view matrix are the
			// camera basis, so the Y column is its up vector.
			Matrix4D view = host.CurrentViewMatrix;
			state.BentLightDir = new OpenTK.Vector3(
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
			SizedInternalFormat rawFormat = state.UseBentNormals == 1
				? SizedInternalFormat.Rgba16f : SizedInternalFormat.R16f;
			EnsureTexture(ref linearDepthTexture, ref linearWidth, ref linearHeight, ref linearFormat,
				state.HalfWidth, state.HalfHeight, SizedInternalFormat.R16f, SizedInternalFormat.R32f,
				TextureMinFilter.Nearest, TextureMagFilter.Nearest);
			EnsureTexture(ref normalTexture, ref normalWidth, ref normalHeight, ref normalFormat,
				state.HalfWidth, state.HalfHeight, SizedInternalFormat.Rgba16f, SizedInternalFormat.Rgba8,
				TextureMinFilter.Nearest, TextureMagFilter.Nearest);
			EnsureTexture(ref edgesTexture, ref edgesWidth, ref edgesHeight, ref edgesFormat,
				state.HalfWidth, state.HalfHeight, SizedInternalFormat.R8, SizedInternalFormat.R8,
				TextureMinFilter.Nearest, TextureMagFilter.Nearest);
			// Linear filtering here makes each of the denoiser's 9 taps cover a 2x2
			// footprint (an effective 5x5 smoother) without adding any fetch.
			EnsureTexture(ref aoTexture, ref aoWidth, ref aoHeight, ref aoFormat,
				state.HalfWidth, state.HalfHeight, rawFormat, SizedInternalFormat.R8,
				TextureMinFilter.Linear, TextureMagFilter.Linear);
			EnsureTexture(ref aoPingTexture, ref pingWidth, ref pingHeight, ref pingFormat,
				state.HalfWidth, state.HalfHeight, rawFormat, SizedInternalFormat.R8,
				TextureMinFilter.Linear, TextureMagFilter.Linear);
			EnsureTexture(ref aoDenoisedTexture, ref denoisedWidth, ref denoisedHeight, ref denoisedFormat,
				state.FullWidth, state.FullHeight, rawFormat, SizedInternalFormat.R8,
				TextureMinFilter.Linear, TextureMagFilter.Linear);
			if (linearDepthTexture == 0 || normalTexture == 0 || edgesTexture == 0 || aoTexture == 0
				|| aoPingTexture == 0 || aoDenoisedTexture == 0)
			{
				throw new InvalidOperationException("AO target allocation failed");
			}
			// Compute image layouts require the exact formats declared in the kernels.
			if (linearFormat != SizedInternalFormat.R16f || normalFormat != SizedInternalFormat.Rgba16f
				|| edgesFormat != SizedInternalFormat.R8 || depthMipsFormat != SizedInternalFormat.R16f
				|| (aoFormat != SizedInternalFormat.R16f && aoFormat != SizedInternalFormat.Rgba16f))
			{
				throw new InvalidOperationException("float image formats unsupported by this driver");
			}
		}

		private static void EnsureTexture(ref int handle, ref int width, ref int height, ref SizedInternalFormat format,
			int wantedWidth, int wantedHeight, SizedInternalFormat preferred, SizedInternalFormat fallback,
			TextureMinFilter min, TextureMagFilter mag)
		{
			// Format is part of the identity: switching bent normals on/off changes
			// the AO targets from R16F to RGBA16F at the same resolution. Reusing the
			// old handle would bind an R16F texture to an rgba16f image unit.
			if (handle != 0 && width == wantedWidth && height == wantedHeight && format == preferred)
			{
				return;
			}
			if (handle != 0)
			{
				GL.DeleteTexture(handle);
				handle = 0;
			}
			width = 0;
			height = 0;
			GL.GetError();
			int texture = GL.GenTexture();
			GL.BindTexture(TextureTarget.Texture2D, texture);
			SetTextureParameters(min, mag);
			SizedInternalFormat actual = preferred;
			try
			{
				GL.TexStorage2D(TextureTarget2d.Texture2D, 1, preferred, wantedWidth, wantedHeight);
			}
			catch
			{
				GL.GetError();
				actual = fallback;
				GL.TexImage2D(TextureTarget.Texture2D, 0, (PixelInternalFormat)(int)fallback,
					wantedWidth, wantedHeight, 0, OpenTK.Graphics.OpenGL.PixelFormat.Rgba,
					PixelType.UnsignedByte, IntPtr.Zero);
			}
			GL.BindTexture(TextureTarget.Texture2D, 0);
			if (GL.GetError() != ErrorCode.NoError)
			{
				GL.DeleteTexture(texture);
				return;
			}
			handle = texture;
			width = wantedWidth;
			height = wantedHeight;
			format = actual;
		}

		/// <summary>Allocates an immutable R16F texture with five mip levels.</summary>
		private static void EnsureMipTexture(ref int handle, ref int width, ref int height,
			ref SizedInternalFormat format, int wantedWidth, int wantedHeight)
		{
			if (handle != 0 && width == wantedWidth && height == wantedHeight)
			{
				return;
			}
			if (handle != 0)
			{
				GL.DeleteTexture(handle);
				handle = 0;
			}
			width = 0;
			height = 0;
			GL.GetError();
			int texture = GL.GenTexture();
			GL.BindTexture(TextureTarget.Texture2D, texture);
			SetTextureParameters(TextureMinFilter.NearestMipmapLinear, TextureMagFilter.Nearest);
			GL.TexStorage2D(TextureTarget2d.Texture2D, 5, SizedInternalFormat.R16f, wantedWidth, wantedHeight);
			GL.BindTexture(TextureTarget.Texture2D, 0);
			if (GL.GetError() != ErrorCode.NoError)
			{
				GL.DeleteTexture(texture);
				return;
			}
			handle = texture;
			width = wantedWidth;
			height = wantedHeight;
			format = SizedInternalFormat.R16f;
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
				GL.BindImageTexture(AoImageUnit, linearDepthTexture, 0, false, 0, TextureAccess.WriteOnly, linearFormat);
				GL.BindImageTexture(NormalImageUnit, normalTexture, 0, false, 0, TextureAccess.WriteOnly, normalFormat);
				GL.BindImageTexture(EdgesUnit, edgesTexture, 0, false, 0, TextureAccess.WriteOnly, edgesFormat);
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
				GL.BindImageTexture(2, depthMipsTexture, 0, false, 0, TextureAccess.WriteOnly, depthMipsFormat);
				GL.BindImageTexture(3, depthMipsTexture, 1, false, 0, TextureAccess.WriteOnly, depthMipsFormat);
				GL.BindImageTexture(6, depthMipsTexture, 2, false, 0, TextureAccess.WriteOnly, depthMipsFormat);
				GL.BindImageTexture(7, depthMipsTexture, 3, false, 0, TextureAccess.WriteOnly, depthMipsFormat);
				GL.BindImageTexture(8, depthMipsTexture, 4, false, 0, TextureAccess.WriteOnly, depthMipsFormat);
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
				GL.BindImageTexture(AoImageUnit, aoTexture, 0, false, 0, TextureAccess.WriteOnly, aoFormat);
				if (write)
				{
					shader.SetFloat("uNear", state.Near);
					shader.SetFloat("uFar", state.Far);
					shader.SetVector2("uResolution", state.HalfWidth, state.HalfHeight);
					shader.SetMatrix4("uProj", state.Proj);
					shader.SetMatrix4("uInvProj", state.InvProj);
					shader.SetMatrix4("uInvView", state.InvView);
					shader.SetVector3("uCameraPos", state.CameraPos.X, state.CameraPos.Y, state.CameraPos.Z);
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

		private void DispatchDenoise(bool horizontal, AoUniformState state)
		{
			int input = horizontal ? aoTexture : aoPingTexture;
			int output = horizontal ? aoPingTexture : aoDenoisedTexture;
			SizedInternalFormat format = horizontal ? pingFormat : denoisedFormat;
			int width = horizontal ? state.HalfWidth : state.FullWidth;
			int height = horizontal ? state.HalfHeight : state.FullHeight;
			ComputeShader shader = state.UseBentNormals == 1 ? bilateralBentShader : bilateralShader;
			shader.Activate();
			try
			{
				BindSampler(shader, "uValueTex", input, AoSamplerUnit);
				BindSampler(shader, "uEdgesTex", edgesTexture, EdgesUnit);
				GL.BindImageTexture(AoImageUnit, output, 0, false, 0, TextureAccess.WriteOnly, format);
				// These are per-pass values, not state values: uDirection must be
				// rewritten for BOTH passes every frame. Gating them on the
				// unchanged-state shortcut leaves the horizontal pass with the
				// vertical pass's uDirection (=1) while the camera is still,
				// which turns the denoise into a vertical-only streak filter.
				shader.SetVector2("uResolution", width, height);
				shader.SetInt("uDirection", horizontal ? 0 : 1);
				// The visibility-bitmask estimator has a higher variance than
				// GTAO's smooth horizon integral, so it needs the widest
				// bilateral footprint to reach comparable smoothness. Keep an
				// explicit 0 (blur disabled) untouched.
				int blurRadius = state.BlurRadius;
				// At 100% AO resolution there is no bilateral upsample to hide the
				// single-frame sampling noise. Widening the 9-tap footprint costs
				// nothing (same tap count) and removes the horizontal striping.
				if (blurRadius > 0 && state.ResolutionScale >= 0.9f)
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
			GL.MemoryBarrier(MemoryBarrierFlags.ShaderImageAccessBarrierBit | MemoryBarrierFlags.TextureFetchBarrierBit);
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
			GL.BindImageTexture(AoImageUnit, 0, 0, false, 0, TextureAccess.WriteOnly, SizedInternalFormat.R16f);
			GL.BindImageTexture(NormalImageUnit, 0, 0, false, 0, TextureAccess.WriteOnly, SizedInternalFormat.Rgba16f);
			GL.BindImageTexture(EdgesUnit, 0, 0, false, 0, TextureAccess.WriteOnly, SizedInternalFormat.R8);
			GL.BindImageTexture(6, 0, 0, false, 0, TextureAccess.WriteOnly, SizedInternalFormat.R16f);
			GL.BindImageTexture(8, 0, 0, false, 0, TextureAccess.WriteOnly, SizedInternalFormat.R16f);
		}

		private void SetCompositeUniforms(AoUniformState state, bool write)
		{
			// The composite program is rebound by other full-screen passes between AO frames,
			// so its cached uniform values cannot be trusted. Writing these few scalars every
			// frame keeps the clamp and intensity correct regardless of dispatch caching.
			material.SetInt("uAo", aoUnit);
			material.SetInt("uDepth", DepthUnit);
			material.SetFloat("uIntensity", state.Intensity);
			material.SetFloat("uShadowClamp", ShadowClamp);
			material.SetFloat("uFadeNear", state.FadeNear);
			material.SetFloat("uFadeFar", state.FadeFar);
			material.SetFloat("uNear", state.Near);
			material.SetFloat("uFar", state.Far);
			material.SetVec2("uResolution", new OpenTK.Vector2(state.FullWidth, state.FullHeight));
			material.SetInt("uDebugView", state.DebugView);
			material.SetInt("uBentNormals", state.UseBentNormals);
			material.SetVec3("uBentLightDir", state.BentLightDir);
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
			smokeShader = null;
			depthShader = null;
			depthMipsShader = null;
			gtaoShader = null;
			gtaoBentShader = null;
			vbaoShader = null;
			bilateralShader = null;
			bilateralBentShader = null;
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
			sceneColorTarget?.Dispose();
			material = null;
			copyMaterial = null;
			quad = null;
			sceneColorTarget = null;
			GL.DeleteTexture(linearDepthTexture);
			GL.DeleteTexture(depthMipsTexture);
			GL.DeleteTexture(normalTexture);
			GL.DeleteTexture(edgesTexture);
			GL.DeleteTexture(aoTexture);
			GL.DeleteTexture(aoPingTexture);
			GL.DeleteTexture(aoDenoisedTexture);
			linearDepthTexture = depthMipsTexture = normalTexture = edgesTexture = aoTexture = aoPingTexture = aoDenoisedTexture = 0;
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
			public Matrix4D InvView;
			public OpenTK.Vector3 CameraPos;
			public int Slices;
			public int Steps;
			public float FalloffRange;
			public float ThinOccluder;
			public float MipOffset;
			public int FastMath;
			public int UseBentNormals;
			public OpenTK.Vector3 BentLightDir;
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
					&& InvView.Equals(other.InvView) && CameraPos.Equals(other.CameraPos)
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
