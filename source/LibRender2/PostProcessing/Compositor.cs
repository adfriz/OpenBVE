using System;
using System.Collections.Generic;
using LibRender2.PostProcessing.Passes;
using LibRender2.SilkNet;

namespace LibRender2.PostProcessing
{
	/// <summary>Colour format used for the scene inside the compositor.</summary>
	public enum CompositorColorMode
	{
		/// <summary>Current behaviour: scene rendered into an 8-bit target.</summary>
		Sdr,
		/// <summary>Scene rendered into a 16-bit float target, then tone-mapped down to SDR.</summary>
		HdrInternal
	}

	/// <summary>
	/// Owns the offscreen scene target and an ordered chain of full-screen post-processing passes.
	/// Backend-agnostic from the point of view of the rest of the renderer: hosts only call
	/// <see cref="BeginFrame"/> / <see cref="EndFrame"/> around their scene drawing. When disabled,
	/// both calls are no-ops and rendering goes directly to the window as before.
	/// </summary>
	public sealed class Compositor : IDisposable
	{
		/// <summary>A target created by a pass, with the scale used to keep it in sync with the window.</summary>
		private sealed class OwnedTarget
		{
			public RenderTarget Target;
			public float ScaleX;
			public float ScaleY;
		}

		private readonly BaseRenderer renderer;
		private readonly List<PostProcessPass> passes = new List<PostProcessPass>();
		private readonly List<RenderTarget> buffers = new List<RenderTarget>();
		private readonly RenderTargetPool pool = new RenderTargetPool();
		private readonly List<RenderTarget> frameTargets = new List<RenderTarget>();
		private readonly List<PostHistory> histories = new List<PostHistory>();
		private readonly List<OwnedTarget> ownedTargets = new List<OwnedTarget>();
		private int frameNumber;
		private int nextTextureUnit = 2;
		private int maxTextureUnits = -1;
		private readonly CopyPass finalPass = new CopyPass();
		private readonly ToneMapPass toneMapPass = new ToneMapPass();
		private SinglePassDownsampler downsampler;
		/// <summary>SDR is the default: AO and other simple passes must not change the colour pipeline.</summary>
		private CompositorColorMode colorMode = CompositorColorMode.Sdr;
		private int width;
		private int height;
		private bool disposed;
		private bool loggedFrame;
		private bool loggedUpscalerBypass;
		private bool bypassFrame;
		/// <summary>True while the offscreen scene target is the active draw buffer this frame</summary>
		private bool sceneTargetBound;
		/// <summary>True when the scene was actually rendered into buffers[0] this frame.</summary>
		private bool sceneColorValid;
		/// <summary>Prevents a transient per-frame failure from flooding the log</summary>
		private bool loggedFrameFailure;
		private int preUpscaleDepth;
		/// <summary>True when AO was computed at window resolution for the after-upscale chain.</summary>
		private bool aoPreparedAfterUpscale;
		private int afterUpscaleDepthWidth;
		private int afterUpscaleDepthHeight;

		/// <summary>Whether the compositor's targets were created successfully.</summary>
		public bool Available { get; private set; }

		private bool enabled;

		/// <summary>
		/// Off by default so existing rendering (including window MSAA) is unchanged. Set to true
		/// to route the scene through the pass chain; ignored when <see cref="Available"/> is false.
		/// </summary>
		public bool Enabled
		{
			get { return enabled; }
			set { enabled = value && Available; }
		}

		/// <summary>The ordered pass chain. Insert plugins/effects here.</summary>
		public IList<PostProcessPass> Passes => passes;

		/// <summary>The ambient-occlusion pass, used by the upscaler to apply AO before scaling.</summary>
		public AoPass AmbientOcclusion { get; private set; }

		/// <summary>Shared temporal resolve, called directly by the upscaler.</summary>
		public TaaPass TemporalAA { get; private set; }

		/// <summary>Texture unit reserved for the pass chain's source texture.</summary>
		public const int SourceTextureUnit = 0;
		/// <summary>Texture unit conventionally used for the scene depth texture.</summary>
		public const int DepthTextureUnit = 1;

		/// <summary>Depth texture of the scene target, readable by effects such as depth of field.</summary>
		public int SceneDepthTexture => preUpscaleDepth != 0
			? preUpscaleDepth
			: (buffers.Count > 0 ? buffers[0].DepthTexture : 0);

		/// <summary>Frame counter used by temporal effects when advancing their history.</summary>
		public int FrameNumber => frameNumber;

		/// <summary>Whether 16-bit float render targets are usable on this driver.</summary>
		public bool HdrSupported { get; private set; }

		/// <summary>
		/// Builds the mip chain of an SDR RGBA8 target. Uses the GL 4.3 single-pass compute path
		/// when available and glGenerateMipmap on the GL 4.1 baseline or after a driver failure.
		/// </summary>
		public void GenerateMipmaps(RenderTarget target)
		{
			downsampler?.Downsample(target);
		}

		/// <summary>True when mip chains are generated with the GL 4.3 compute path.</summary>
		public bool ComputeDownsamplingAvailable => downsampler != null && downsampler.Available;

		/// <summary>
		/// Reserves consecutive texture units for a pass. Unit 0 is always the chain source and
		/// unit 1 is conventionally depth; this hands out units 2 and up so multi-input effects
		/// cannot silently overwrite each other's samplers.
		/// </summary>
		public int ReserveTextureUnits(int count)
		{
			if (count < 1)
			{
				return SourceTextureUnit;
			}
			if (maxTextureUnits < 0)
			{
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				int value = gl != null ? gl.GetInteger(Silk.NET.OpenGL.GetPName.MaxTextureImageUnits) : 0;
				maxTextureUnits = value > 0 ? value : 8;
			}
			if (nextTextureUnit + count > maxTextureUnits)
			{
				renderer.fileSystem?.AppendToLogFile("[PostFX] Texture units exhausted; reusing depth unit.");
				return DepthTextureUnit;
			}
			int first = nextTextureUnit;
			nextTextureUnit += count;
			return first;
		}

		/// <summary>
		/// Creates a render target owned by the compositor. It is resized with the window using
		/// the given scale and disposed with the compositor, so passes only need to keep the handle.
		/// </summary>
		public RenderTarget CreateTarget(float scaleX, float scaleY, RenderTargetFormat format = RenderTargetFormat.Sdr,
			bool withDepth = false, bool mipmaps = false, bool nearest = false)
		{
			scaleX = Math.Max(0.01f, scaleX);
			scaleY = Math.Max(0.01f, scaleY);
			RenderTarget target = new RenderTarget(Scaled(scaleX, width), Scaled(scaleY, height), withDepth, format, mipmaps, nearest);
			ownedTargets.Add(new OwnedTarget { Target = target, ScaleX = scaleX, ScaleY = scaleY });
			return target;
		}

		/// <summary>Releases a target previously returned by <see cref="CreateTarget"/>.</summary>
		public void ReleaseTarget(RenderTarget target)
		{
			if (target == null)
			{
				return;
			}
			for (int i = ownedTargets.Count - 1; i >= 0; i--)
			{
				if (ownedTargets[i].Target == target)
				{
					ownedTargets.RemoveAt(i);
					break;
				}
			}
			target.Dispose();
		}

		/// <summary>
		/// Borrows a target from the shared pool for the current frame. It is returned
		/// automatically at the end of <see cref="EndFrame"/>, so a pass must not keep it
		/// across frames. Use <see cref="CreateTarget"/> for persistent targets.
		/// </summary>
		public RenderTarget AcquireTarget(PostTargetDesc desc)
		{
			RenderTarget target = pool.Acquire(desc, width, height);
			frameTargets.Add(target);
			return target;
		}

		/// <summary>
		/// Gets a persistent two-target history for a temporal effect. The compositor advances
		/// and resizes it each frame; the pass writes <see cref="PostHistory.Current"/> and calls
		/// <see cref="PostHistory.MarkWritten"/> after a successful resolve.
		/// </summary>
		public PostHistory GetHistory(PostTargetDesc desc)
		{
			PostHistory history = new PostHistory(pool, desc, width, height);
			histories.Add(history);
			return history;
		}

		private int Scaled(float scale, int extent)
		{
			return Math.Max(1, (int)Math.Round(extent * scale));
		}

		/// <summary>True when a pass will actually change the image (enabled and not neutral).</summary>
		private static bool IsActive(PostProcessPass pass)
		{
			return pass.Enabled && !pass.IsNoOp;
		}

		/// <summary>
		/// AO can run at render resolution (in-chain) or, for extra detail, at window resolution
		/// after the upscale. Its configured position relative to the low-resolution group decides
		/// which path is used, so dragging AO above DOF really does apply AO first.
		/// </summary>
		public bool AoRunsBeforeUpscale
		{
			get
			{
				if (!Enabled || AmbientOcclusion == null || !IsActive(AmbientOcclusion))
				{
					return false;
				}
				// Enabling AO while the upscaler is active used to switch it onto a
				// separate window-resolution path: prepare AO against the low-res
				// scene depth, then composite it after the upscale. That combination
				// has been observed to freeze the app the moment GTAO is toggled on.
				// The normal in-chain path at render resolution uses the same depth
				// the upscaler sampled and is the path that works everywhere else.
				if (renderer != null && renderer.Upscaler != null && renderer.Upscaler.Active)
				{
					return true;
				}
				int aoIndex = passes.IndexOf(AmbientOcclusion);
				for (int i = aoIndex + 1; i < passes.Count; i++)
				{
					if (RunsBeforeUpscale(passes[i]))
					{
						return true;
					}
				}
				return false;
			}
		}

		private bool RunsBeforeUpscale(PostProcessPass pass)
		{
			if (!IsActive(pass) || pass == TemporalAA || pass == AmbientOcclusion)
			{
				return false;
			}
			return pass.LowResolutionSuitable;
		}

		private bool RunsAfterUpscale(PostProcessPass pass)
		{
			if (!IsActive(pass))
			{
				return false;
			}
			if (pass == TemporalAA)
			{
				return true;
			}
			if (pass == AmbientOcclusion)
			{
				return aoPreparedAfterUpscale;
			}
			return !pass.LowResolutionSuitable;
		}

		/// <summary>
		/// Computes AO at window resolution for the after-upscale chain. Call before
		/// <see cref="ProcessBeforeUpscale"/>. Returns false when AO runs at render resolution
		/// instead (or when AO is inactive), in which case the chain handles it normally.
		/// </summary>
		public bool PrepareAfterUpscale(BaseRenderer renderer, int depthTexture, int windowWidth, int windowHeight,
			int depthWidth, int depthHeight)
		{
			aoPreparedAfterUpscale = false;
			if (!Enabled || AmbientOcclusion == null || AoRunsBeforeUpscale || depthTexture == 0 ||
			    windowWidth < 1 || windowHeight < 1)
			{
				return false;
			}
			aoPreparedAfterUpscale = AmbientOcclusion.PrepareAfterUpscale(renderer, depthTexture, windowWidth, windowHeight);
			if (aoPreparedAfterUpscale)
			{
				afterUpscaleDepthWidth = depthWidth;
				afterUpscaleDepthHeight = depthHeight;
			}
			return aoPreparedAfterUpscale;
		}

		/// <summary>True when at least one effect pass will change the image this frame</summary>
		public bool HasActivePass()
		{
			for (int i = 0; i < passes.Count; i++)
			{
				if (IsActive(passes[i])) return true;
			}
			return false;
		}

		private int ChainSteps()
		{
			int steps = colorMode == CompositorColorMode.HdrInternal ? 1 : 0;
			for (int i = 0; i < passes.Count; i++)
			{
				if (IsActive(passes[i]))
				{
					steps++;
				}
			}
			return steps;
		}

		/// <summary>
		/// Switches between the current SDR pipeline and internal HDR. Switching is a no-op
		/// (with a log message) when HDR targets are unsupported - it never leaves a broken state.
		/// </summary>
		public CompositorColorMode ColorMode
		{
			get { return colorMode; }
			set
			{
				if (value == colorMode)
				{
					return;
				}
				if (value == CompositorColorMode.HdrInternal && !HdrSupported)
				{
					renderer.fileSystem?.AppendToLogFile("[PostFX] HDR targets unsupported; staying in SDR.");
					return;
				}
				colorMode = value;
				DisposeBuffers();
				renderer.fileSystem?.AppendToLogFile("[PostFX] Colour mode: " + colorMode + ".");
			}
		}

		/// <summary>Exposure applied by the internal-HDR tone map. 1.0 is neutral.</summary>
		public float Exposure
		{
			get { return toneMapPass.Exposure; }
			set { toneMapPass.Exposure = value; }
		}

		internal Compositor(BaseRenderer renderer)
		{
			this.renderer = renderer;
		}

		public void Initialize()
		{
			if (renderer.Capabilities == null || !renderer.Capabilities.IsAtLeast(3, 0))
			{
				renderer.fileSystem?.AppendToLogFile("[PostFX] Compositor unavailable: GL 3.0+ required.");
				return;
			}

			width = Math.Max(1, renderer.Screen.Width);
			height = Math.Max(1, renderer.Screen.Height);
			HdrSupported = DetectHdrSupport();
			renderer.fileSystem?.AppendToLogFile("[PostFX] Internal HDR targets " + (HdrSupported ? "available." : "unavailable - SDR only."));
			// SDR is the default: AO and the other opt-in passes must not change the colour
			// pipeline just by being switched on. HDR stays available as an explicit opt-in
			// through ColorMode (RouteViewer exposes it in its options).
			colorMode = CompositorColorMode.Sdr;
			renderer.fileSystem?.AppendToLogFile("[PostFX] Default colour mode: " + colorMode + ".");
			try
			{
				EnsureSceneTarget();
				if (buffers[0] == null || !buffers[0].IsComplete())
				{
					throw new InvalidOperationException("Scene framebuffer is incomplete.");
				}
				// Register new effects here; the options UI lists them automatically.
				passes.Add(new VignettePass());
				passes.Add(new DofPass());
				// AO reads the depth captured in BeginFrame.
				AoPass aoPass = new AoPass(renderer);
				AmbientOcclusion = aoPass;
				passes.Add(aoPass);
				aoPass.Enabled = renderer.currentOptions.AoMode != OpenBveApi.Graphics.AmbientOcclusionMode.Off
					&& renderer.Capabilities != null && renderer.Capabilities.IsAtLeast(4, 3);
				// Shared temporal resolve, placed after AO.
				TaaPass taaPass = new TaaPass(renderer);
				TemporalAA = taaPass;
				passes.Add(taaPass);
				taaPass.Enabled = renderer.currentOptions.TaaEnabled;
				// Remaining effects are opt-in and listed in the UI.
				passes.Add(new FxaaPass());
				passes.Add(new ColorGradePass());
				passes.Add(new SharpenPass());
				passes.Add(new FilmGrainPass());
				passes.Add(new ChromaticAberrationPass());
				passes.Add(new LensDistortionPass());
				passes.Add(new BloomPass());
				passes.Add(new ScanlinePass());
				passes.Add(new SoftFocusPass());
				passes.Add(new PixelatePass());
				passes.Add(new WaveDistortionPass());
				// ReShade / Lightroom-style photo-mode controls and film emulations.
				passes.Add(new WhiteBalancePass());
				passes.Add(new LevelsPass());
				passes.Add(new HighlightsShadowsPass());
				passes.Add(new VibrancePass());
				passes.Add(new SplitTonePass());
				passes.Add(new HueShiftPass());
				passes.Add(new MonochromePass());
				passes.Add(new SepiaPass());
				passes.Add(new LetterboxPass());
				passes.Add(new RadialBlurPass());
				passes.Add(new PosterizePass());
				passes.Add(new HalftonePass());
				passes.Add(new EdgeOutlinePass());
				passes.Add(new KaleidoscopePass());
				passes.Add(new DpxPass());
				passes.Add(new TechnicolorPass());
				downsampler?.Dispose();
				downsampler = new SinglePassDownsampler(renderer);
				Available = true;
				Enabled = aoPass.Enabled;
				renderer.fileSystem?.AppendToLogFile("[PostFX] Compositor ready (" + passes.Count + " registered pass(es), " +
					(aoPass.Enabled ? "AO enabled." : "AO disabled by default."));
			}
			catch (Exception ex)
			{
				renderer.fileSystem?.AppendToLogFile("[PostFX] Compositor unavailable: " + ex.Message);
				DisposeBuffers();
				Available = false;
				enabled = false;
			}
		}

		/// <summary>Probes RGBA16F renderability with a 1x1 framebuffer. Never throws.</summary>
		private static bool DetectHdrSupport()
		{
			try
			{
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				if (gl == null)
				{
					return false;
				}
				uint texture = gl.GenTexture();
				uint framebuffer = gl.GenFramebuffer();
				gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, texture);
				unsafe
				{
					gl.TexImage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, 0, Silk.NET.OpenGL.InternalFormat.Rgba16f, 1, 1, 0,
						Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.Float, (void*)IntPtr.Zero);
				}
				gl.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, framebuffer);
				gl.FramebufferTexture2D(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, Silk.NET.OpenGL.FramebufferAttachment.ColorAttachment0,
					Silk.NET.OpenGL.TextureTarget.Texture2D, texture, 0);
				bool complete = gl.CheckFramebufferStatus(Silk.NET.OpenGL.FramebufferTarget.Framebuffer) == Silk.NET.OpenGL.GLEnum.FramebufferComplete;
				gl.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, 0);
				gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, 0);
				gl.DeleteFramebuffer(framebuffer);
				gl.DeleteTexture(texture);
				return complete && (int)gl.GetError() == 0;
			}
			catch
			{
				return false;
			}
		}

		/// <summary>The scene target is persistent; only intermediate targets are pooled.</summary>
		private void EnsureSceneTarget()
		{
			bool hdr = colorMode == CompositorColorMode.HdrInternal;
			if (buffers.Count == 0)
			{
				buffers.Add(new RenderTarget(width, height, true, hdr));
			}
			else if (buffers[0].Hdr != hdr)
			{
				buffers[0].Dispose();
				buffers[0] = new RenderTarget(width, height, true, hdr);
			}
			else
			{
				buffers[0].Resize(width, height);
			}
		}

		/// <summary>
		/// Borrows at most two pooled targets: the chain ping-pongs between them. With many
		/// effects enabled this keeps GPU memory flat instead of allocating one full-size target
		/// per pass.
		/// </summary>
		private void AcquireChainTargets()
		{
			int needed = Math.Min(2, ChainSteps());
			PostTargetDesc desc = new PostTargetDesc("chain", RenderTargetFormat.Sdr, PostTargetScale.Full);
			while (buffers.Count - 1 < needed)
			{
				buffers.Add(pool.Acquire(desc, width, height));
			}
			while (buffers.Count - 1 > needed)
			{
				RenderTarget extra = buffers[buffers.Count - 1];
				buffers.RemoveAt(buffers.Count - 1);
				pool.Release(extra);
			}
		}

		/// <summary>Returns every per-frame target to the pool.</summary>
		private void ReleaseFrameTargets()
		{
			for (int i = 1; i < buffers.Count; i++)
			{
				pool.Release(buffers[i]);
			}
			if (buffers.Count > 1)
			{
				buffers.RemoveRange(1, buffers.Count - 1);
			}
			for (int i = 0; i < frameTargets.Count; i++)
			{
				pool.Release(frameTargets[i]);
			}
			frameTargets.Clear();
		}

		/// <summary>Binds the offscreen scene target. Call before the scene is drawn.</summary>
		public void BeginFrame(int frameWidth, int frameHeight)
		{
			bypassFrame = false;
			sceneTargetBound = false;
			sceneColorValid = false;
			// The upscaler owns the scene target while active: it renders low-res, applies
			// AO before EASU/RCAS and presents to the window itself. Running the chain here
			// would read an empty scene target (and break the upscaler's target restore).
			if (renderer.Upscaler != null && renderer.Upscaler.Active)
			{
				if (!loggedUpscalerBypass)
				{
					loggedUpscalerBypass = true;
					renderer.fileSystem?.AppendToLogFile("[PostFX] Compositor bypassed while the spatial upscaler is active (AO runs in the upscaler).");
				}
				return;
			}
			if (!Enabled || frameWidth < 1 || frameHeight < 1)
			{
				return;
			}
			// With no active effect there is nothing to composite: draw straight to the window
			// and skip the offscreen render, tone map and gamma blit. HDR internal mode used to
			// always run those two steps, making an "all effects off" scene look brighter than
			// the same scene with the compositor disabled.
			if (!HasActivePass())
			{
				bypassFrame = true;
				return;
			}
			// A previous frame might have ended early; never hand out the same target twice.
			ReleaseFrameTargets();
			EnsureSceneTarget();
			if (frameWidth != width || frameHeight != height)
			{
				width = frameWidth;
				height = frameHeight;
				EnsureSceneTarget();
				for (int i = 0; i < passes.Count; i++)
				{
					passes[i].Resize(width, height);
				}
				for (int i = 0; i < ownedTargets.Count; i++)
				{
					OwnedTarget owned = ownedTargets[i];
					owned.Target.Resize(Scaled(owned.ScaleX, width), Scaled(owned.ScaleY, height));
				}
				for (int i = 0; i < histories.Count; i++)
				{
					histories[i].Resize(width, height);
				}
				pool.Trim(width, height);
			}
			frameNumber++;
			for (int i = 0; i < histories.Count; i++)
			{
				histories[i].Advance(frameNumber);
			}
			AcquireChainTargets();
			buffers[0].Bind();
			sceneTargetBound = true;
			sceneColorValid = true;
			if (!loggedFrame)
			{
				loggedFrame = true;
				renderer.fileSystem?.AppendToLogFile("[PostFX] Scene target FBO=" + buffers[0].Framebuffer +
					" texture=" + buffers[0].ColorTexture + " targets=" + buffers.Count +
					" pooled=" + frameTargets.Count + " err=" + (SilkGl.Context?.GetError().ToString() ?? "n/a"));
			}
		}

		/// <summary>
		/// Restores the offscreen scene target after a subsystem (notably the shadow map pass)
		/// unbinds it. No-op when the compositor is bypassed or the upscaler owns the scene.
		/// </summary>
		public void RebindSceneTarget()
		{
			if (!sceneTargetBound || buffers.Count == 0) return;
			buffers[0].Bind();
		}

		private void BindScreen()
		{
			SilkGl.Context?.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, 0);
			SilkGl.Context?.Viewport(0, 0, (uint)width, (uint)height);
		}

		/// <summary>
		/// Binds the next free intermediate target. At most two exist, so they alternate: a pass
		/// never samples the texture it is writing to. When only one step is active, the same
		/// single target is reused every frame.
		/// </summary>
		private RenderTarget BindNextTarget(ref int writeIndex)
		{
			int index = buffers.Count > 2 ? writeIndex : 1;
			RenderTarget destination = buffers[index];
			destination.Bind();
			if (buffers.Count > 2)
			{
				writeIndex = index == 1 ? 2 : 1;
			}
			return destination;
		}

		/// <summary>Runs the pass chain and presents the result to the default framebuffer.</summary>
		public void EndFrame()
		{
			if (bypassFrame)
			{
				bypassFrame = false;
				sceneColorValid = false;
				return;
			}
			if (!Enabled || (renderer.Upscaler != null && renderer.Upscaler.Active))
			{
				return;
			}

			// Passes can be toggled between BeginFrame and here; make sure the scratch
			// targets exist for whatever is actually active in this frame.
			AcquireChainTargets();
			bool depthTest = SilkGl.Context != null && SilkGl.Context.IsEnabled(Silk.NET.OpenGL.EnableCap.DepthTest);
			bool cullFace = SilkGl.Context != null && SilkGl.Context.IsEnabled(Silk.NET.OpenGL.EnableCap.CullFace);
			bool blend = SilkGl.Context != null && SilkGl.Context.IsEnabled(Silk.NET.OpenGL.EnableCap.Blend);
			try
			{
				loggedFrameFailure = false;
				// Full-screen passes must not inherit scene depth/cull/blend state: a depth test
				// against a target without a depth attachment, or SrcAlpha blending against an
				// empty destination, silently turns the chain black.
				SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
				SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
				SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.Blend);
				int writeIndex = 1;
				RenderTarget current = buffers[0];
				int lastActive = -1;
				for (int i = 0; i < passes.Count; i++)
				{
					if (IsActive(passes[i]))
					{
						lastActive = i;
					}
				}
				if (colorMode == CompositorColorMode.HdrInternal)
				{
					// Float scene -> display-linear SDR. gamma is encoded in the final blit.
					RenderTarget destination = BindNextTarget(ref writeIndex);
					toneMapPass.Execute(renderer, current);
					current = destination;
				}
				for (int i = 0; i < passes.Count; i++)
				{
					if (!IsActive(passes[i]))
					{
						continue;
					}
					// In SDR the final blit is an identity copy. Let the last effect write
					// straight to the window and drop that whole full-screen pass.
					if (colorMode == CompositorColorMode.Sdr && i == lastActive)
					{
						BindScreen();
						passes[i].Execute(renderer, current);
						current = null;
						continue;
					}
					RenderTarget destination = BindNextTarget(ref writeIndex);
					passes[i].Execute(renderer, current);
					current = destination;
				}
				if (current != null)
				{
					// Gamma correction is the very last step, after every effect (GPU Gems 3
					// ch.24). The blit must target the default framebuffer: sampling the texture
					// still attached to the bound FBO is undefined and leaves the screen blank.
					finalPass.EncodeGamma = colorMode == CompositorColorMode.HdrInternal;
					BindScreen();
					finalPass.Execute(renderer, current);
				}
			}
			catch (Exception ex)
			{
				// A load/reload can invalidate a target for a single frame. Never latch the
				// compositor off permanently: present the untouched scene and retry next frame.
				if (!loggedFrameFailure)
				{
					loggedFrameFailure = true;
					renderer.fileSystem?.AppendToLogFile("[PostFX] Pass failed, presenting source directly: " + ex + Environment.NewLine + ex.StackTrace);
				}
				try
				{
					if (buffers.Count > 0 && buffers[0].ColorTexture != 0)
					{
						finalPass.EncodeGamma = false;
						BindScreen();
						finalPass.Execute(renderer, buffers[0]);
					}
				}
				catch
				{
					// Nothing else can be done without breaking the frame.
				}
			}
			finally
			{
				sceneTargetBound = false;
				ReleaseFrameTargets();
				SilkGl.Context?.BindVertexArray(0);
				TextureBinder.ResetActiveUnit();
				SilkGl.Context?.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, 0);
				SilkGl.Context?.Viewport(0, 0, (uint)width, (uint)height);
				if (depthTest) SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.DepthTest); else SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
				if (cullFace) SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.CullFace); else SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
				if (blend) SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.Blend); else SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.Blend);
				renderer.lastVAO = -1;
				renderer.LastBoundTexture = null;
			}
		}

		/// <summary>The scene colour texture, available to UI effects after the scene pass.</summary>
		/// <summary>
		/// Scene colour texture for this frame, or zero when the scene was drawn straight to
		/// the window (compositor disabled / bypassed). Callers must treat zero as "blit the
		/// default framebuffer instead"; the target still exists but contains no scene.
		/// </summary>
		public int SceneColorTexture => sceneColorValid && buffers.Count > 0 ? buffers[0].ColorTexture : 0;

		/// <summary>True when an active effect must run after the upscale.</summary>
		public bool HasFullResolutionPasses
		{
			get
			{
				if (!Enabled)
				{
					return false;
				}
				for (int i = 0; i < passes.Count; i++)
				{
					if (RunsAfterUpscale(passes[i]))
					{
						return true;
					}
				}
				return false;
			}
		}

		/// <summary>
		/// Runs render-resolution effects before EASU/RCAS, following the configured pass
		/// order. AO joins this group when it is positioned ahead of a low-resolution pass.
		/// Returns the source texture unchanged when nothing is active.
		/// </summary>
		public int ProcessBeforeUpscale(BaseRenderer renderer, int sceneTexture, int depthTexture, int width, int height)
		{
			if (!Enabled || sceneTexture == 0 || width < 1 || height < 1)
			{
				return sceneTexture;
			}
			ReleaseFrameTargets();
			int active = 0;
			bool aoBefore = AoRunsBeforeUpscale;
			for (int i = 0; i < passes.Count; i++)
			{
				if (RunsBeforeUpscale(passes[i]) || (aoBefore && passes[i] == AmbientOcclusion))
				{
					active++;
				}
			}
			if (active == 0)
			{
				return sceneTexture;
			}
			frameNumber++;
			int targets = Math.Min(2, active);
			PostTargetDesc desc = new PostTargetDesc("pre-upscale", RenderTargetFormat.Sdr, PostTargetScale.Full);
			RenderTarget[] scratch = new RenderTarget[targets];
			for (int i = 0; i < targets; i++)
			{
				scratch[i] = pool.Acquire(desc, width, height);
				frameTargets.Add(scratch[i]);
			}
			RenderTarget source = RenderTarget.Wrap(sceneTexture, depthTexture, width, height);
			preUpscaleDepth = depthTexture;
			bool depthTest = SilkGl.Context != null && SilkGl.Context.IsEnabled(Silk.NET.OpenGL.EnableCap.DepthTest);
			bool cullFace = SilkGl.Context != null && SilkGl.Context.IsEnabled(Silk.NET.OpenGL.EnableCap.CullFace);
			bool blend = SilkGl.Context != null && SilkGl.Context.IsEnabled(Silk.NET.OpenGL.EnableCap.Blend);
			int write = 0;
			try
			{
				SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
				SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
				SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.Blend);
				for (int i = 0; i < passes.Count; i++)
				{
					if (!RunsBeforeUpscale(passes[i]) && !(aoBefore && passes[i] == AmbientOcclusion))
					{
						continue;
					}
					RenderTarget destination = scratch[write];
					destination.Bind();
					passes[i].Execute(renderer, source);
					source = destination;
					if (targets > 1)
					{
						write = write == 0 ? 1 : 0;
					}
				}
				return source.ColorTexture;
			}
			catch (Exception ex)
			{
				renderer.fileSystem?.AppendToLogFile("[PostFX] Pre-upscale chain failed, using scene directly: " + ex.Message);
				return sceneTexture;
			}
			finally
			{
				if (depthTest) SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.DepthTest); else SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
				if (cullFace) SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.CullFace); else SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
				if (blend) SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.Blend); else SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.Blend);
				preUpscaleDepth = 0;
				SilkGl.Context?.BindVertexArray(0);
				TextureBinder.ResetActiveUnit();
				renderer.lastVAO = -1;
				renderer.LastBoundTexture = null;
			}
		}

		/// <summary>
		/// Runs effects that need the full-resolution image and presents the result.
		/// </summary>
		public void ProcessAfterUpscale(BaseRenderer renderer, int upscaledTexture, int width, int height,
			int depthWidth, int depthHeight)
		{
			if (!Enabled || upscaledTexture == 0 || width < 1 || height < 1)
			{
				return;
			}
			ReleaseFrameTargets();
			int active = 0;
			int lastActive = -1;
			for (int i = 0; i < passes.Count; i++)
			{
				if (RunsAfterUpscale(passes[i]))
				{
					active++;
					lastActive = i;
				}
			}
			if (active == 0)
			{
				return;
			}
			int targets = Math.Min(2, active);
			PostTargetDesc desc = new PostTargetDesc("post-upscale", RenderTargetFormat.Sdr, PostTargetScale.Full);
			RenderTarget[] scratch = new RenderTarget[targets];
			for (int i = 0; i < targets; i++)
			{
				scratch[i] = pool.Acquire(desc, width, height);
				frameTargets.Add(scratch[i]);
			}
			RenderTarget current = RenderTarget.Wrap(upscaledTexture, 0, width, height);
			bool depthTest = SilkGl.Context != null && SilkGl.Context.IsEnabled(Silk.NET.OpenGL.EnableCap.DepthTest);
			bool cullFace = SilkGl.Context != null && SilkGl.Context.IsEnabled(Silk.NET.OpenGL.EnableCap.CullFace);
			bool blend = SilkGl.Context != null && SilkGl.Context.IsEnabled(Silk.NET.OpenGL.EnableCap.Blend);
			int write = 0;
			try
			{
				SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
				SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
				SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.Blend);
				for (int i = 0; i < passes.Count; i++)
				{
					if (!RunsAfterUpscale(passes[i]))
					{
						continue;
					}
					if (i == lastActive)
					{
						SilkGl.Context?.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, 0);
						SilkGl.Context?.Viewport(0, 0, (uint)width, (uint)height);
						ExecuteAfterUpscalePass(renderer, passes[i], current, width, height, depthWidth, depthHeight, true);
						current = null;
						continue;
					}
					RenderTarget destination = scratch[write];
					destination.Bind();
					current = ExecuteAfterUpscalePass(renderer, passes[i], current, width, height,
						depthWidth, depthHeight, false) ?? destination;
					if (targets > 1)
					{
						write = write == 0 ? 1 : 0;
					}
				}
			}
			catch (Exception ex)
			{
				renderer.fileSystem?.AppendToLogFile("[PostFX] Post-upscale chain failed: " + ex + Environment.NewLine + ex.StackTrace);
				try
				{
					// Still present the finished upscale rather than leaving a stale window.
					SilkGl.Context?.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, 0);
					SilkGl.Context?.Viewport(0, 0, (uint)width, (uint)height);
					finalPass.EncodeGamma = false;
					finalPass.Execute(renderer, RenderTarget.Wrap(upscaledTexture, 0, width, height));
				}
				catch
				{
					// Nothing else can be done without breaking the frame.
				}
			}
			finally
			{
				if (depthTest) SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.DepthTest); else SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
				if (cullFace) SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.CullFace); else SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
				if (blend) SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.Blend); else SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.Blend);
				SilkGl.Context?.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, 0);
				SilkGl.Context?.Viewport(0, 0, (uint)width, (uint)height);
				SilkGl.Context?.BindVertexArray(0);
				TextureBinder.ResetActiveUnit();
				renderer.lastVAO = -1;
				renderer.LastBoundTexture = null;
			}
		}

		/// <summary>
		/// Executes one pass of the after-upscale chain at its configured position. AO uses its
		/// window-resolution composite instead of the normal in-chain path; every other pass
		/// (including TAA) draws to the framebuffer the caller has already bound.
		/// Returns a replacement source texture for AO, or null when the pass wrote to the bound FBO.
		/// </summary>
		private RenderTarget ExecuteAfterUpscalePass(BaseRenderer renderer, PostProcessPass pass,
			RenderTarget source, int width, int height, int depthWidth, int depthHeight, bool presentToScreen)
		{
			if (pass == AmbientOcclusion && aoPreparedAfterUpscale)
			{
				int texture = AmbientOcclusion.ApplyAfterUpscale(renderer, source.ColorTexture,
					SceneDepthTexture, width, height, depthWidth, depthHeight, presentToScreen);
				return texture == 0 ? null : RenderTarget.Wrap(texture, 0, width, height);
			}
			pass.Execute(renderer, source);
			return null;
		}

		/// <summary>Presents an upscaled texture when no full-resolution pass needs to run.</summary>
		public void PresentUpscaled(BaseRenderer renderer, int texture, int width, int height)
		{
			if (!Enabled || texture == 0 || width < 1 || height < 1)
			{
				return;
			}
			bool depthTest = SilkGl.Context != null && SilkGl.Context.IsEnabled(Silk.NET.OpenGL.EnableCap.DepthTest);
			bool cullFace = SilkGl.Context != null && SilkGl.Context.IsEnabled(Silk.NET.OpenGL.EnableCap.CullFace);
			bool blend = SilkGl.Context != null && SilkGl.Context.IsEnabled(Silk.NET.OpenGL.EnableCap.Blend);
			try
			{
				SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
				SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
				SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.Blend);
				SilkGl.Context?.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, 0);
				SilkGl.Context?.Viewport(0, 0, (uint)width, (uint)height);
				finalPass.EncodeGamma = false;
				finalPass.Execute(renderer, RenderTarget.Wrap(texture, 0, width, height));
			}
			catch (Exception ex)
			{
				renderer.fileSystem?.AppendToLogFile("[PostFX] Final presentation failed: " + ex.Message);
			}
			finally
			{
				if (depthTest) SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.DepthTest); else SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
				if (cullFace) SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.CullFace); else SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
				if (blend) SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.Blend); else SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.Blend);
				SilkGl.Context?.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, 0);
				SilkGl.Context?.Viewport(0, 0, (uint)width, (uint)height);
				SilkGl.Context?.BindVertexArray(0);
				TextureBinder.ResetActiveUnit();
				renderer.lastVAO = -1;
				renderer.LastBoundTexture = null;
			}
		}

		private void DisposeBuffers()
		{
			if (buffers.Count > 0)
			{
				buffers[0].Dispose();
			}
			for (int i = 1; i < buffers.Count; i++)
			{
				pool.Release(buffers[i]);
			}
			buffers.Clear();
			for (int i = 0; i < frameTargets.Count; i++)
			{
				pool.Release(frameTargets[i]);
			}
			frameTargets.Clear();
		}

		public void Dispose()
		{
			if (!disposed)
			{
				enabled = false;
				Available = false;
				downsampler?.Dispose();
				downsampler = null;
				DisposeBuffers();
				for (int i = 0; i < passes.Count; i++)
				{
					passes[i].Dispose();
				}
				passes.Clear();
				for (int i = 0; i < ownedTargets.Count; i++)
				{
					ownedTargets[i].Target.Dispose();
				}
				ownedTargets.Clear();
				for (int i = 0; i < histories.Count; i++)
				{
					histories[i].Dispose();
				}
				histories.Clear();
				pool.Dispose();
				toneMapPass.Dispose();
				finalPass.Dispose();
				disposed = true;
				GC.SuppressFinalize(this);
			}
		}
	}
}
