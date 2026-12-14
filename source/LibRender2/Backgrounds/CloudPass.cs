using System;
using System.Runtime.InteropServices;
using LibRender2.PostProcessing;
using LibRender2.Shaders;
using LibRender2.SilkNet;
using OpenBveApi.Math;
using Silk.NET.Maths;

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
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			// The sky UBO carries the sun, cloud slab, camera and toggle lanes. Without
			// this binding every cloud uniform reads zero and the prepass draws nothing.
			int block = gl != null ? (int)gl.GetUniformBlockIndex((uint)shader.Handle, "uSkyParams") : -1;
			if (block >= 0) gl.UniformBlockBinding((uint)shader.Handle, (uint)block, RealisticSky.SkyBindingPoint);
			uHistory = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uHistory") : -1;
			uPrevViewProj = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uPrevViewProj") : -1;
			uPrevCamera = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uPrevCamera") : -1;
			uFramePhase = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uFramePhase") : -1;
			uHistoryValid = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uHistoryValid") : -1;
			uInvResolution = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uInvResolution") : -1;
			// Samplers are integer uniforms. The old Uniform() helper only had a float
			// overload, so these calls became glProgramUniform1f on sampler uniforms and
			// were rejected with INVALID_OPERATION. Every sampler stayed at its default
			// unit 0 and read the UI font atlas through the gaps in the cloud slices.
			if (gl != null)
			{
				gl.ProgramUniform1((uint)shader.Handle, gl.GetUniformLocation((uint)shader.Handle, "uShape"), ShapeUnit);
				gl.ProgramUniform1((uint)shader.Handle, gl.GetUniformLocation((uint)shader.Handle, "uDetail"), DetailUnit);
				gl.ProgramUniform1((uint)shader.Handle, gl.GetUniformLocation((uint)shader.Handle, "uWeather"), WeatherUnit);
				gl.ProgramUniform1((uint)shader.Handle, gl.GetUniformLocation((uint)shader.Handle, "uBlue"), BlueUnit);
				gl.ProgramUniform1((uint)shader.Handle, uHistory, HistoryUnit);
			}
			setupComplete = true;
			Log("Volumetric prepass linked.");
		}

		private void Uniform(int location, float value)
		{
			if (location != -1)
			{
				SilkGl.Context?.ProgramUniform1((uint)shader.Handle, location, value);
			}
		}

		private void Uniform(int location, float x, float y)
		{
			if (location != -1)
			{
				SilkGl.Context?.ProgramUniform2((uint)shader.Handle, location, x, y);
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
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return 0;
			}
			bool volume = asset.Depth > 1;
			Silk.NET.OpenGL.TextureTarget target = volume ? Silk.NET.OpenGL.TextureTarget.Texture3D : Silk.NET.OpenGL.TextureTarget.Texture2D;
			int texture = (int)gl.GenTexture();
			gl.BindTexture(target, (uint)texture);
			gl.PixelStore(Silk.NET.OpenGL.PixelStoreParameter.UnpackAlignment, 1);

			unsafe
			{
				fixed (byte* pin = asset.Data)
				{
					if (TextureBinder.ImmutableStorage)
					{
						int largest = volume
							? Math.Max(asset.Width, Math.Max(asset.Height, asset.Depth))
							: Math.Max(asset.Width, asset.Height);
						int levels = MipLevels(largest);
						if (volume)
						{
							gl.TexStorage3D(target, (uint)levels, Silk.NET.OpenGL.SizedInternalFormat.Rgba8,
								(uint)asset.Width, (uint)asset.Height, (uint)asset.Depth);
							gl.TexSubImage3D(target, 0, 0, 0, 0, (uint)asset.Width, (uint)asset.Height, (uint)asset.Depth,
								Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.UnsignedByte, pin);
						}
						else
						{
							gl.TexStorage2D(target, (uint)levels, Silk.NET.OpenGL.SizedInternalFormat.Rgba8,
								(uint)asset.Width, (uint)asset.Height);
							gl.TexSubImage2D(target, 0, 0, 0, (uint)asset.Width, (uint)asset.Height,
								Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.UnsignedByte, pin);
						}
					}
					else if (volume)
					{
						gl.TexImage3D(target, 0, Silk.NET.OpenGL.InternalFormat.Rgba8, (uint)asset.Width, (uint)asset.Height, (uint)asset.Depth, 0,
							Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.UnsignedByte, pin);
					}
					else
					{
						gl.TexImage2D(target, 0, Silk.NET.OpenGL.InternalFormat.Rgba8, (uint)asset.Width, (uint)asset.Height, 0,
							Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.UnsignedByte, pin);
					}
				}
			}

			gl.PixelStore(Silk.NET.OpenGL.PixelStoreParameter.UnpackAlignment, 4);
			gl.TexParameter(target, Silk.NET.OpenGL.TextureParameterName.TextureWrapS, (int)Silk.NET.OpenGL.TextureWrapMode.Repeat);
			gl.TexParameter(target, Silk.NET.OpenGL.TextureParameterName.TextureWrapT, (int)Silk.NET.OpenGL.TextureWrapMode.Repeat);
			if (volume)
			{
				gl.TexParameter(target, Silk.NET.OpenGL.TextureParameterName.TextureWrapR, (int)Silk.NET.OpenGL.TextureWrapMode.Repeat);
			}
			gl.TexParameter(target, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)Silk.NET.OpenGL.TextureMinFilter.LinearMipmapLinear);
			gl.TexParameter(target, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)Silk.NET.OpenGL.TextureMagFilter.Linear);
			gl.GenerateMipmap(target);
			TextureBinder.ResetActiveUnit();
			return texture;
		}

		private static void Bind3D(int unit, int texture)
		{
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			if (TextureBinder.DirectStateAccess)
			{
				gl.BindTextureUnit((uint)unit, (uint)texture);
				return;
			}
			gl.ActiveTexture((Silk.NET.OpenGL.TextureUnit)((int)Silk.NET.OpenGL.TextureUnit.Texture0 + unit));
			gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture3D, (uint)texture);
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
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			int previousFramebuffer;
			// GL_FRAMEBUFFER_BINDING (0x8CA6) - Silk's GetPName has no FramebufferBinding member.
			gl.GetInteger(Silk.NET.OpenGL.GetPName.DrawFramebufferBinding, out previousFramebuffer);
			int[] previousViewport = new int[4];
			unsafe
			{
				fixed (int* pin = previousViewport)
				{
					gl.GetInteger(Silk.NET.OpenGL.GetPName.Viewport, pin);
				}
			}
			float[] previousClear = new float[4];
			unsafe
			{
				fixed (float* pin = previousClear)
				{
					gl.GetFloat(Silk.NET.OpenGL.GetPName.ColorClearValue, pin);
				}
			}
			// A scissor left over from a UI panel would clear only part of a history
			// target. The unwritten pixels stay black and later appear as hard-edged
			// rectangles in the composited sky, so always clear the full target.
			bool scissorWasEnabled = gl.IsEnabled(Silk.NET.OpenGL.EnableCap.ScissorTest);
			if (scissorWasEnabled) gl.Disable(Silk.NET.OpenGL.EnableCap.ScissorTest);
			gl.ClearColor(0.0f, 0.0f, 0.0f, 0.0f);
			for (int i = 0; i < history.Length; i++)
			{
				if (history[i] == null) continue;
				gl.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, (uint)history[i].Framebuffer);
				gl.Viewport(0, 0, (uint)width, (uint)height);
				gl.Clear(Silk.NET.OpenGL.ClearBufferMask.ColorBufferBit);
			}
			gl.ClearColor(previousClear[0], previousClear[1], previousClear[2], previousClear[3]);
			if (scissorWasEnabled) gl.Enable(Silk.NET.OpenGL.EnableCap.ScissorTest);
			// The viewport has to come back. This runs from EnsureTargets, which is called
			// before Render captures the "previous" viewport, so leaving it at the half
			// resolution target size made Render save and restore that size for the rest of
			// the frame and every frame after it: the whole scene drew into the bottom left
			// quadrant of the window.
			gl.Viewport(previousViewport[0], previousViewport[1], (uint)previousViewport[2], (uint)previousViewport[3]);
			gl.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, (uint)previousFramebuffer);
		}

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
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			// GL_FRAMEBUFFER_BINDING (0x8CA6) - Silk's GetPName has no FramebufferBinding member.
			gl.GetInteger(Silk.NET.OpenGL.GetPName.DrawFramebufferBinding, out var previousFramebuffer);
			var previousViewport = new int[4];
			unsafe
			{
				fixed (int* pin = previousViewport)
				{
					gl.GetInteger(Silk.NET.OpenGL.GetPName.Viewport, pin);
				}
			}
			bool previousScissor = gl.IsEnabled(Silk.NET.OpenGL.EnableCap.ScissorTest);
			var previousScissorBox = new int[4];
			if (previousScissor)
			{
				unsafe
				{
					fixed (int* pin = previousScissorBox)
					{
						gl.GetInteger(Silk.NET.OpenGL.GetPName.ScissorBox, pin);
					}
				}
			}

			EnsureTargets();

			Uniform(uInvResolution, 1.0f / width, 1.0f / height);

			int write = 1 - current;

			// The cloud target is full-screen in its own FBO. A scissor from an unrelated
			// UI pass would write only part of it, leaving hard black rectangles in the
			// sky when the dome samples the result.
			if (previousScissor) gl.Disable(Silk.NET.OpenGL.EnableCap.ScissorTest);
			gl.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, (uint)history[write].Framebuffer);
			gl.Viewport(0, 0, (uint)width, (uint)height);
			gl.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
			gl.Disable(Silk.NET.OpenGL.EnableCap.Blend);
			gl.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
			gl.DepthMask(false);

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
				gl.GetUniform((uint)shader.Handle, gl.GetUniformLocation((uint)shader.Handle, "uShape"), out int shapeUnit);
				gl.GetUniform((uint)shader.Handle, gl.GetUniformLocation((uint)shader.Handle, "uDetail"), out int detailUnit);
				gl.GetUniform((uint)shader.Handle, gl.GetUniformLocation((uint)shader.Handle, "uWeather"), out int weatherUnit);
				gl.GetUniform((uint)shader.Handle, gl.GetUniformLocation((uint)shader.Handle, "uBlue"), out int blueUnit);
				gl.GetUniform((uint)shader.Handle, uHistory, out int historyUnitValue);
				int[] bound2D = new int[6];
				for (int unit = 0; unit < bound2D.Length; unit++)
				{
					gl.ActiveTexture((Silk.NET.OpenGL.TextureUnit)((int)Silk.NET.OpenGL.TextureUnit.Texture0 + unit));
					gl.GetInteger(Silk.NET.OpenGL.GetPName.TextureBinding2D, out bound2D[unit]);
				}
				TextureBinder.ResetActiveUnit();
				Log(string.Format("samplers shape={0} detail={1} weather={2} blue={3} history={4}; " +
					"bound2D 0={5} 1={6} 2={7} 3={8} 4={9} 5={10}; noise {11},{12},{13},{14}; history {15},{16}",
					shapeUnit, detailUnit, weatherUnit, blueUnit, historyUnitValue,
					bound2D[0], bound2D[1], bound2D[2], bound2D[3], bound2D[4], bound2D[5],
					noiseTextures[0], noiseTextures[1], noiseTextures[2], noiseTextures[3],
					history[0]?.ColorTexture ?? 0, history[1]?.ColorTexture ?? 0));
			}

			if (uPrevViewProj != -1)
			{
				Matrix4X4<float> previous = SilkMathConversions.ToSilk(prevViewProj);
				// GCHandle pin: C# 7.3 rejects pointers to constructed unmanaged types.
				GCHandle pin = GCHandle.Alloc(previous, GCHandleType.Pinned);
				try
				{
					unsafe
					{
						gl.ProgramUniformMatrix4((uint)shader.Handle, uPrevViewProj, false,
							new Span<float>((void*)pin.AddrOfPinnedObject().ToPointer(), 16));
					}
				}
				finally
				{
					pin.Free();
				}
			}
			if (uPrevCamera != -1) gl.ProgramUniform3((uint)shader.Handle, uPrevCamera, (float)prevCamera.X, (float)prevCamera.Y, (float)prevCamera.Z);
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
				unsafe
				{
					fixed (byte* centrePin = centre)
					{
						gl.ReadPixels(width / 2, height / 2, 1, 1,
							Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.UnsignedByte, centrePin);
					}
					fixed (byte* upperPin = upper)
					{
						gl.ReadPixels(width / 2, height - Math.Max(height / 4, 1), 1, 1,
							Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.UnsignedByte, upperPin);
					}
				}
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

			gl.DepthMask(true);
			gl.Enable(Silk.NET.OpenGL.EnableCap.DepthTest);
			gl.Enable(Silk.NET.OpenGL.EnableCap.CullFace);
			gl.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, (uint)previousFramebuffer);
			gl.Viewport(previousViewport[0], previousViewport[1], (uint)previousViewport[2], (uint)previousViewport[3]);
			if (previousScissor)
			{
				gl.Enable(Silk.NET.OpenGL.EnableCap.ScissorTest);
				gl.Scissor(previousScissorBox[0], previousScissorBox[1], (uint)previousScissorBox[2], (uint)previousScissorBox[3]);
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
				if (noiseTextures[i] != 0) SilkGl.Context?.DeleteTexture((uint)noiseTextures[i]);
			}
			Array.Clear(noiseTextures, 0, noiseTextures.Length);
			quad?.Dispose();
			quad = null;
			shader?.Dispose();
			shader = null;
		}
	}
}
