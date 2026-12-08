using System;
using LibRender2.PostProcessing;
using LibRender2.Shaders;
using OpenBveApi.Math;
using OpenTK;
using OpenTK.Graphics.OpenGL;

namespace LibRender2.Backgrounds
{
	/// <summary>
	/// Half-resolution volumetric cloud prepass. Writes linear in-scattered radiance in RGB
	/// and deck opacity in A. Each frame refreshes one quarter of the pixels; the rest are
	/// reprojected from the previous frame, so the full raymarch cost is spread over four
	/// frames without freezing the whole buffer.
	/// </summary>
	internal sealed class CloudPass : IDisposable
	{
		// Temporal accumulation was re-enabled to cut the cost of the 48-step march, but
		// reprojection only accepts historyUv inside [0,1]. That test draws a hard-edged
		// rectangle in screen space; inside it the shader copies the previous frame,
		// outside it raymarches. With camera motion the two halves disagree and show up
		// as the floating cloud patches exactly where the old glyphs were.
		// Correctness wins here: refresh every pixel every frame. uFramePhase is pinned
		// to zero so the blue-noise jitter stays fixed per pixel and does not shimmer.
		private const bool TemporalEnabled = false;

		private const int ShapeUnit = 0;
		private const int DetailUnit = 1;
		private const int WeatherUnit = 2;
		private const int BlueUnit = 3;
		private const int HistoryUnit = 4;
		/// <summary>Texture unit sky.frag samples once the prepass is complete.</summary>
		internal const int ResultUnit = 5;

		private enum Noise
		{
			Shape,
			Detail,
			Weather,
			Blue
		}

		private readonly BaseRenderer renderer;
		private readonly RenderTarget[] history = new RenderTarget[2];
		private readonly int[] noiseTextures = new int[4];
		private AbstractShader shader;
		private FullScreenTriangle quad;
		private Matrix4D prevViewProj = Matrix4D.Identity;
		private OpenBveApi.Math.Vector3 prevCamera;
		private bool historyValid;
		private bool lastEnabled;
		private bool attempted;
		private bool setupComplete;
		private bool samplerDiagnosticsDone;
		private bool cloudTargetDiagnosticsDone;
		private bool unavailable;
		private bool disposed;
		private int linkWaitFrames;
		private int warmupFrames;
		private int current;
		private int width;
		private int height;
		private int framePhase;
		private int uHistory;
		private int uPrevViewProj;
		private int uPrevCamera;
		private int uFramePhase;
		private int uHistoryValid;
		private int uInvResolution;

		internal CloudPass(BaseRenderer renderer) => this.renderer = renderer;

		/// <summary>The freshly written cloud radiance/opacity target, or 0 when unavailable.</summary>
		internal int ResultTexture => history[current]?.ColorTexture ?? 0;

		/// <summary>
		/// True only after the shader is linked and a real history target exists. The sky
		/// shader must never sample the volumetric result before this, otherwise unit 11 can
		/// still contain the blue-noise texture or texture 0: black with alpha 1.
		/// </summary>
		internal bool Ready => setupComplete && !unavailable && ResultTexture != 0;

		private void Log(string message) => renderer.fileSystem?.AppendToLogFile("[Clouds] " + message);

		internal void Reset()
		{
			historyValid = false;
			framePhase = 0;
			linkWaitFrames = 0;
			warmupFrames = 0;
		}

		/// <summary>Starts texture upload and shader compilation early, without blocking on a link.</summary>
		internal void Prepare() => EnsureResources();

		private bool EnsureResources()
		{
			if (shader != null) return true;
			if (attempted) return false;
			attempted = true;

			try
			{
				if (!CloudNoise.TryLoad("cloud_shape.bin", CloudNoise.Kind.Shape, out var shape) ||
				    !CloudNoise.TryLoad("cloud_detail.bin", CloudNoise.Kind.Detail, out var detail) ||
				    !CloudNoise.TryLoad("cloud_weather.bin", CloudNoise.Kind.Weather, out var weather) ||
				    !CloudNoise.TryLoad("cloud_blue.bin", CloudNoise.Kind.Blue, out var blue))
				{
					Log("Baked cloud noise is missing or has the wrong version.");
					unavailable = true;
					return false;
				}

				noiseTextures[(int)Noise.Shape] = Upload(shape);
				noiseTextures[(int)Noise.Detail] = Upload(detail);
				noiseTextures[(int)Noise.Weather] = Upload(weather);
				noiseTextures[(int)Noise.Blue] = Upload(blue);

				// Defer the link check: on 4.3+ the driver compiles in the background and
				// BeginFrame polls completion, so the first volumetric frame does not stall.
				shader = new AbstractShader(renderer, "clouds", "clouds", true, true, true, true);
				quad = new FullScreenTriangle();
				Log("Volumetric prepass queued for background link.");
			}
			catch (Exception ex)
			{
				Log("Volumetric prepass unavailable: " + ex.Message);
				unavailable = true;
				Dispose();
				return false;
			}
			return true;
		}

		/// <summary>Uniform locations are only valid once the deferred link has completed.</summary>
		private void FinishSetup()
		{
			if (setupComplete) return;
			shader.EnsureLinked();
			// The sky UBO carries the sun, cloud slab, camera and toggle lanes. Without
			// this binding every cloud uniform reads zero and the prepass draws nothing.
			int block = GL.GetUniformBlockIndex(shader.Handle, "uSkyParams");
			if (block >= 0) GL.UniformBlockBinding(shader.Handle, block, RealisticSky.SkyBindingPoint);
			uHistory = GL.GetUniformLocation(shader.Handle, "uHistory");
			uPrevViewProj = GL.GetUniformLocation(shader.Handle, "uPrevViewProj");
			uPrevCamera = GL.GetUniformLocation(shader.Handle, "uPrevCamera");
			uFramePhase = GL.GetUniformLocation(shader.Handle, "uFramePhase");
			uHistoryValid = GL.GetUniformLocation(shader.Handle, "uHistoryValid");
			uInvResolution = GL.GetUniformLocation(shader.Handle, "uInvResolution");
			// Samplers are integer uniforms. The old Uniform() helper only had a float
			// overload, so these calls became glProgramUniform1f on sampler uniforms and
			// were rejected with INVALID_OPERATION. Every sampler stayed at its default
			// unit 0 and read the UI font atlas through the gaps in the cloud slices.
			GL.ProgramUniform1(shader.Handle, GL.GetUniformLocation(shader.Handle, "uShape"), ShapeUnit);
			GL.ProgramUniform1(shader.Handle, GL.GetUniformLocation(shader.Handle, "uDetail"), DetailUnit);
			GL.ProgramUniform1(shader.Handle, GL.GetUniformLocation(shader.Handle, "uWeather"), WeatherUnit);
			GL.ProgramUniform1(shader.Handle, GL.GetUniformLocation(shader.Handle, "uBlue"), BlueUnit);
			GL.ProgramUniform1(shader.Handle, uHistory, HistoryUnit);
			setupComplete = true;
			Log("Volumetric prepass linked.");
		}

		private void Uniform(int location, float value)
		{
			if (location != -1)
			{
				GL.ProgramUniform1(shader.Handle, location, value);
			}
		}

		private void Uniform(int location, float x, float y)
		{
			if (location != -1)
			{
				GL.ProgramUniform2(shader.Handle, location, x, y);
			}
		}

		private static int MipLevels(int largest)
		{
			int levels = 1;
			while (largest > 1)
			{
				largest >>= 1;
				levels++;
			}
			return levels;
		}

		/// <summary>One immutable/mutable upload path for both the 3D noise and 2D maps.</summary>
		private static int Upload(CloudNoise.Asset asset)
		{
			bool volume = asset.Depth > 1;
			TextureTarget target = volume ? TextureTarget.Texture3D : TextureTarget.Texture2D;
			GL.GenTextures(1, out int texture);
			GL.BindTexture(target, texture);
			GL.PixelStore(PixelStoreParameter.UnpackAlignment, 1);

			if (TextureBinder.ImmutableStorage)
			{
				int largest = volume
					? Math.Max(asset.Width, Math.Max(asset.Height, asset.Depth))
					: Math.Max(asset.Width, asset.Height);
				int levels = MipLevels(largest);
				if (volume)
				{
					GL.TexStorage3D(TextureTarget3d.Texture3D, levels, SizedInternalFormat.Rgba8,
						asset.Width, asset.Height, asset.Depth);
					GL.TexSubImage3D(target, 0, 0, 0, 0, asset.Width, asset.Height, asset.Depth,
						OpenTK.Graphics.OpenGL.PixelFormat.Rgba, PixelType.UnsignedByte, asset.Data);
				}
				else
				{
					GL.TexStorage2D(TextureTarget2d.Texture2D, levels, SizedInternalFormat.Rgba8,
						asset.Width, asset.Height);
					GL.TexSubImage2D(target, 0, 0, 0, asset.Width, asset.Height,
						OpenTK.Graphics.OpenGL.PixelFormat.Rgba, PixelType.UnsignedByte, asset.Data);
				}
			}
			else if (volume)
			{
				GL.TexImage3D(target, 0, PixelInternalFormat.Rgba8, asset.Width, asset.Height, asset.Depth, 0,
					OpenTK.Graphics.OpenGL.PixelFormat.Rgba, PixelType.UnsignedByte, asset.Data);
			}
			else
			{
				GL.TexImage2D(target, 0, PixelInternalFormat.Rgba8, asset.Width, asset.Height, 0,
					OpenTK.Graphics.OpenGL.PixelFormat.Rgba, PixelType.UnsignedByte, asset.Data);
			}

			GL.PixelStore(PixelStoreParameter.UnpackAlignment, 4);
			GL.TexParameter(target, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
			GL.TexParameter(target, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
			if (volume)
			{
				GL.TexParameter(target, TextureParameterName.TextureWrapR, (int)TextureWrapMode.Repeat);
			}
			GL.TexParameter(target, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
			GL.TexParameter(target, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
			GL.GenerateMipmap(volume ? GenerateMipmapTarget.Texture3D : GenerateMipmapTarget.Texture2D);
			TextureBinder.ResetActiveUnit();
			return texture;
		}

		private static void Bind3D(int unit, int texture)
		{
			if (TextureBinder.DirectStateAccess)
			{
				GL.BindTextureUnit(unit, texture);
				return;
			}
			GL.ActiveTexture((TextureUnit)((int)TextureUnit.Texture0 + unit));
			GL.BindTexture(TextureTarget.Texture3D, texture);
		}

		private void ReleaseHistory(int index)
		{
			history[index]?.Dispose();
			history[index] = null;
		}

		/// <summary>Actual size of the cloud buffer, for the sky diagnostics line.</summary>
		internal int TargetWidth => width;

		/// <summary>Actual size of the cloud buffer, for the sky diagnostics line.</summary>
		internal int TargetHeight => height;

		private int SceneWidth() => renderer.Upscaler != null && renderer.Upscaler.Active
			? renderer.Upscaler.SceneWidth
			: renderer.Screen.Width;

		private int SceneHeight() => renderer.Upscaler != null && renderer.Upscaler.Active
			? renderer.Upscaler.SceneHeight
			: renderer.Screen.Height;

		private void EnsureTargets()
		{
			// Size from the surface the sky is actually drawn to. The diagnostics line
			// proved that is the window (viewport 1920x1002), not the upscaler's scene
			// target (1478x772). Sizing from the scene gave a 739x386 buffer stretched
			// over 1920 pixels, which is the blockiness. Half of the window is a clean
			// 2x upscale, which is what the five-tap filter is designed for.
			int sceneWidth = Math.Max(renderer.Screen.Width, SceneWidth());
			int sceneHeight = Math.Max(renderer.Screen.Height, SceneHeight());
			int wantedWidth = Math.Max(1, (int)Math.Round(sceneWidth * 0.5));
			int wantedHeight = Math.Max(1, (int)Math.Round(sceneHeight * 0.5));
			if (history[0] != null && width == wantedWidth && height == wantedHeight) return;

			ReleaseHistory(0);
			ReleaseHistory(1);
			width = wantedWidth;
			height = wantedHeight;
			// Never size this through the compositor. While the spatial upscaler is active
			// the compositor is bypassed, so its width and height still describe the window
			// rather than the scene, and CreateTarget handed back a buffer of the wrong size.
			// The previous code then adopted that size and compared it against the wanted
			// size on the next frame, which never matched, so both targets were released and
			// reallocated every single frame.
			for (int i = 0; i < history.Length; i++)
			{
				history[i] = new RenderTarget(width, height, false, RenderTargetFormat.Hdr);
			}
			ClearHistory();
			current = 0;
			Reset();
			Log(string.Format("Cloud target {0}x{1}, scene {2}x{3}.", width, height, sceneWidth, sceneHeight));
		}

		/// <summary>
		/// A freshly allocated target holds whatever was in that GPU memory. Nothing reads it
		/// before it has been written, but "written" is one quarter of the pixels per frame, so
		/// the first frames of temporal accumulation sampled garbage. On this machine the pool
		/// still held a font atlas, which is why a rectangle of glyphs appeared in the sky.
		/// </summary>
		private void ClearHistory()
		{
			int previousFramebuffer;
			GL.GetInteger(GetPName.FramebufferBinding, out previousFramebuffer);
			int[] previousViewport = new int[4];
			GL.GetInteger(GetPName.Viewport, previousViewport);
			float[] previousClear = new float[4];
			GL.GetFloat(GetPName.ColorClearValue, previousClear);
			// A scissor left over from a UI panel would clear only part of a history
			// target. The unwritten pixels stay black and later appear as hard-edged
			// rectangles in the composited sky, so always clear the full target.
			bool scissorWasEnabled = GL.IsEnabled(EnableCap.ScissorTest);
			if (scissorWasEnabled) GL.Disable(EnableCap.ScissorTest);
			GL.ClearColor(0.0f, 0.0f, 0.0f, 0.0f);
			for (int i = 0; i < history.Length; i++)
			{
				if (history[i] == null) continue;
				GL.BindFramebuffer(FramebufferTarget.Framebuffer, history[i].Framebuffer);
				GL.Viewport(0, 0, width, height);
				GL.Clear(ClearBufferMask.ColorBufferBit);
			}
			GL.ClearColor(previousClear[0], previousClear[1], previousClear[2], previousClear[3]);
			if (scissorWasEnabled) GL.Enable(EnableCap.ScissorTest);
			// The viewport has to come back. This runs from EnsureTargets, which is called
			// before Render captures the "previous" viewport, so leaving it at the half
			// resolution target size made Render save and restore that size for the rest of
			// the frame and every frame after it: the whole scene drew into the bottom left
			// quadrant of the window.
			GL.Viewport(previousViewport[0], previousViewport[1], previousViewport[2], previousViewport[3]);
			GL.BindFramebuffer(FramebufferTarget.Framebuffer, previousFramebuffer);
		}

		private static Matrix4 ToFloat(Matrix4D value) => new Matrix4(
			(float)value.Row0.X, (float)value.Row0.Y, (float)value.Row0.Z, (float)value.Row0.W,
			(float)value.Row1.X, (float)value.Row1.Y, (float)value.Row1.Z, (float)value.Row1.W,
			(float)value.Row2.X, (float)value.Row2.Y, (float)value.Row2.Z, (float)value.Row2.W,
			(float)value.Row3.X, (float)value.Row3.Y, (float)value.Row3.Z, (float)value.Row3.W);

		/// <summary>
		/// A deferred link that never reports completion is a bug, not a state to wait on
		/// forever. After a short grace period this forces the blocking check; if that fails
		/// the prepass is disabled and the sky keeps using the 2D deck.
		/// </summary>
		private bool CanRender()
		{
			if (unavailable || !EnsureResources())
			{
				return false;
			}
			if (shader.LinkReady)
			{
				return true;
			}
			if (++linkWaitFrames < 120)
			{
				return false;
			}
			try
			{
				shader.EnsureLinked();
			}
			catch (Exception ex)
			{
				Log("Volumetric prepass disabled: " + ex.Message);
				unavailable = true;
				shader?.Dispose();
				shader = null;
				return false;
			}
			return shader.LinkReady;
		}

		/// <summary>Renders one interleaved quarter of the cloud buffer. Call before the sky dome.</summary>
		internal void Render(bool enabled)
		{
			if (!enabled)
			{
				lastEnabled = false;
				return;
			}
			if (!lastEnabled) Reset();
			lastEnabled = true;
			if (!CanRender())
			{
				// Still compiling in the background, or permanently unavailable. Skip this
				// frame; the sky shader will stay on the 2D path because Ready is false.
				return;
			}
			try
			{
				FinishSetup();
			}
			catch (Exception ex)
			{
				Log("Volumetric prepass disabled: " + ex.Message);
				unavailable = true;
				shader?.Dispose();
				shader = null;
				return;
			}
			// Capture the incoming state before anything else runs. EnsureTargets can clear
			// and resize targets, which touches the framebuffer binding and the viewport, and
			// capturing afterwards would save the state this pass left behind rather than the
			// state the caller expects back.
			GL.GetInteger(GetPName.FramebufferBinding, out var previousFramebuffer);
			var previousViewport = new int[4];
			GL.GetInteger(GetPName.Viewport, previousViewport);
			bool previousScissor = GL.IsEnabled(EnableCap.ScissorTest);
			var previousScissorBox = new int[4];
			if (previousScissor) GL.GetInteger(GetPName.ScissorBox, previousScissorBox);

			EnsureTargets();

			Uniform(uInvResolution, 1.0f / width, 1.0f / height);

			int write = 1 - current;

			// The cloud target is full-screen in its own FBO. A scissor from an unrelated
			// UI pass would write only part of it, leaving hard black rectangles in the
			// sky when the dome samples the result.
			if (previousScissor) GL.Disable(EnableCap.ScissorTest);
			GL.BindFramebuffer(FramebufferTarget.Framebuffer, history[write].Framebuffer);
			GL.Viewport(0, 0, width, height);
			GL.Disable(EnableCap.DepthTest);
			GL.Disable(EnableCap.Blend);
			GL.Disable(EnableCap.CullFace);
			GL.DepthMask(false);

			shader.Activate();
			Bind3D(ShapeUnit, noiseTextures[(int)Noise.Shape]);
			Bind3D(DetailUnit, noiseTextures[(int)Noise.Detail]);
			TextureBinder.Bind(WeatherUnit, noiseTextures[(int)Noise.Weather]);
			TextureBinder.Bind(BlueUnit, noiseTextures[(int)Noise.Blue]);
			TextureBinder.Bind(HistoryUnit, history[current].ColorTexture);
			TextureBinder.ResetActiveUnit();

			if (!samplerDiagnosticsDone)
			{
				samplerDiagnosticsDone = true;
				GL.GetUniform(shader.Handle, GL.GetUniformLocation(shader.Handle, "uShape"), out int shapeUnit);
				GL.GetUniform(shader.Handle, GL.GetUniformLocation(shader.Handle, "uDetail"), out int detailUnit);
				GL.GetUniform(shader.Handle, GL.GetUniformLocation(shader.Handle, "uWeather"), out int weatherUnit);
				GL.GetUniform(shader.Handle, GL.GetUniformLocation(shader.Handle, "uBlue"), out int blueUnit);
				GL.GetUniform(shader.Handle, uHistory, out int historyUnitValue);
				int[] bound2D = new int[6];
				for (int unit = 0; unit < bound2D.Length; unit++)
				{
					GL.ActiveTexture((TextureUnit)((int)TextureUnit.Texture0 + unit));
					GL.GetInteger(GetPName.TextureBinding2D, out bound2D[unit]);
				}
				TextureBinder.ResetActiveUnit();
				Log(string.Format("samplers shape={0} detail={1} weather={2} blue={3} history={4}; " +
					"bound2D 0={5} 1={6} 2={7} 3={8} 4={9} 5={10}; noise {11},{12},{13},{14}; history {15},{16}",
					shapeUnit, detailUnit, weatherUnit, blueUnit, historyUnitValue,
					bound2D[0], bound2D[1], bound2D[2], bound2D[3], bound2D[4], bound2D[5],
					noiseTextures[0], noiseTextures[1], noiseTextures[2], noiseTextures[3],
					history[0]?.ColorTexture ?? 0, history[1]?.ColorTexture ?? 0));
			}

			Matrix4 previous = ToFloat(prevViewProj);
			if (uPrevViewProj != -1) GL.ProgramUniformMatrix4(shader.Handle, uPrevViewProj, false, ref previous);
			if (uPrevCamera != -1) GL.ProgramUniform3(shader.Handle, uPrevCamera, prevCamera.X, prevCamera.Y, prevCamera.Z);
			Uniform(uFramePhase, TemporalEnabled ? framePhase : 0);
			// Do not reproject until the buffer has been written through once. While this is
			// zero every pixel refreshes, so one frame fills the whole target; the extra frame
			// is a margin. Without it the first frames of temporal accumulation read memory
			// that has never been rendered to.
			Uniform(uHistoryValid, TemporalEnabled && historyValid && warmupFrames >= 2 ? 1.0f : 0.0f);
			quad.Draw();
			// Wait until the prepass has written a few real frames. The first frame after
			// switching to 3D can still see uVolCamera.w == 0 and correctly writes zero.
			if (!cloudTargetDiagnosticsDone && warmupFrames >= 3)
			{
				cloudTargetDiagnosticsDone = true;
				var centre = new byte[4];
				var upper = new byte[4];
				GL.ReadPixels(width / 2, height / 2, 1, 1,
					PixelFormat.Rgba, PixelType.UnsignedByte, centre);
				GL.ReadPixels(width / 2, height - Math.Max(height / 4, 1), 1, 1,
					PixelFormat.Rgba, PixelType.UnsignedByte, upper);
				Log(string.Format("target diag: tex={0} centre={1},{2},{3},{4} upper={5},{6},{7},{8}; " +
					"mode={9} cov={10:0.####} op={11:0.####} den={12:0.######} base={13:0.#} top={14:0.#} tile={15:0.#} steps={16}; " +
					"high={17} hbase={18:0.#} htop={19:0.#} hden={20:0.######} hcov={21:0.####} htile={22:0.#}",
					history[write].ColorTexture,
					centre[0], centre[1], centre[2], centre[3],
					upper[0], upper[1], upper[2], upper[3],
					renderer.currentOptions.CloudMode,
					renderer.currentOptions.CloudCoverage,
					renderer.currentOptions.CloudOpacity,
					renderer.currentOptions.VolumetricCloudDensity,
					renderer.currentOptions.CloudAltitude,
					renderer.currentOptions.VolumetricCloudTop,
					renderer.currentOptions.CloudScale,
					renderer.currentOptions.VolumetricViewSteps,
					renderer.currentOptions.CloudSecondLayer,
					renderer.currentOptions.Cloud2Altitude,
					renderer.currentOptions.VolumetricHighTop,
					renderer.currentOptions.VolumetricHighDensity,
					renderer.currentOptions.Cloud2Coverage,
					renderer.currentOptions.Cloud2Scale));
			}
			// FullScreenTriangle binds its own VAO without going through the renderer's
			// cache. Leaving the cache pointing at the sky dome's VAO made DrawDome skip
			// its bind and draw four vertices from this empty VAO: zero-area triangles,
			// no sky at all, and the window showed nothing but the clear colour.
			renderer.lastVAO = -1;
			// RenderTarget.Allocate() binds texture 0 with raw GL calls, and the renderer's
			// LastBoundTexture cache does not see it. If the cache still names the previous
			// mesh texture, DrawFaceInstanced skips the real bind and every face samples an
			// empty unit 0, so the world disappears while the sky and clouds still draw.
			// Other offscreen passes already invalidate this cache for the same reason.
			renderer.LastBoundTexture = null;

			GL.DepthMask(true);
			GL.Enable(EnableCap.DepthTest);
			GL.Enable(EnableCap.CullFace);
			GL.BindFramebuffer(FramebufferTarget.Framebuffer, previousFramebuffer);
			GL.Viewport(previousViewport[0], previousViewport[1], previousViewport[2], previousViewport[3]);
			if (previousScissor)
			{
				GL.Enable(EnableCap.ScissorTest);
				GL.Scissor(previousScissorBox[0], previousScissorBox[1], previousScissorBox[2], previousScissorBox[3]);
			}
			renderer.RestoreBlendFunc();
			renderer.DefaultShader?.Activate();

			current = write;
			framePhase = (framePhase + 1) & 3;
			historyValid = true;
			if (warmupFrames < 2)
			{
				warmupFrames++;
			}
			prevViewProj = renderer.CurrentProjectionMatrix * renderer.CurrentViewMatrix;
			prevCamera = renderer.Camera.AbsolutePosition;
		}

		public void Dispose()
		{
			if (disposed) return;
			disposed = true;
			ReleaseHistory(0);
			ReleaseHistory(1);
			for (int i = 0; i < noiseTextures.Length; i++)
			{
				if (noiseTextures[i] != 0) GL.DeleteTexture(noiseTextures[i]);
			}
			Array.Clear(noiseTextures, 0, noiseTextures.Length);
			quad?.Dispose();
			quad = null;
			shader?.Dispose();
			shader = null;
		}
	}
}
