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
		private const int ShapeUnit = 8;
		private const int DetailUnit = 9;
		private const int WeatherUnit = 10;
		private const int BlueUnit = 11;
		private const int HistoryUnit = 12;
		/// <summary>Texture unit sky.frag samples once the prepass is complete.</summary>
		internal const int ResultUnit = 11;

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
		private bool compositorTargets;
		private bool historyValid;
		private bool lastEnabled;
		private bool attempted;
		private bool setupComplete;
		private bool unavailable;
		private bool disposed;
		private int linkWaitFrames;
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
		private int uBoundsMin;
		private int uBoundsMax;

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
			uBoundsMin = GL.GetUniformLocation(shader.Handle, "uBoundsMin");
			uBoundsMax = GL.GetUniformLocation(shader.Handle, "uBoundsMax");
			Uniform(GL.GetUniformLocation(shader.Handle, "uShape"), ShapeUnit);
			Uniform(GL.GetUniformLocation(shader.Handle, "uDetail"), DetailUnit);
			Uniform(GL.GetUniformLocation(shader.Handle, "uWeather"), WeatherUnit);
			Uniform(GL.GetUniformLocation(shader.Handle, "uBlue"), BlueUnit);
			Uniform(uHistory, HistoryUnit);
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
			RenderTarget target = history[index];
			if (target == null) return;
			if (compositorTargets) renderer.Compositor?.ReleaseTarget(target);
			else target.Dispose();
			history[index] = null;
		}

		private void EnsureTargets()
		{
			// Match Compositor.Scaled's rounding, otherwise an odd window size recreates
			// both history targets every frame.
			int wantedWidth = Math.Max(1, (int)Math.Round(renderer.Screen.Width * 0.5));
			int wantedHeight = Math.Max(1, (int)Math.Round(renderer.Screen.Height * 0.5));
			if (history[0] != null && width == wantedWidth && height == wantedHeight) return;

			ReleaseHistory(0);
			ReleaseHistory(1);
			width = wantedWidth;
			height = wantedHeight;
			compositorTargets = renderer.Compositor != null && renderer.Compositor.Available;

			RenderTarget Create() => compositorTargets
				? renderer.Compositor.CreateTarget(0.5f, 0.5f, RenderTargetFormat.Hdr)
				: new RenderTarget(width, height, false, RenderTargetFormat.Hdr);
			for (int i = 0; i < history.Length; i++)
			{
				history[i] = Create();
			}

			// The compositor may size targets from its own render resolution. Trust the
			// target, not the requested scale, or the viewport will not cover the buffer.
			if (history[0] != null)
			{
				width = history[0].Width;
				height = history[0].Height;
			}
			current = 0;
			Reset();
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
			EnsureTargets();

			// SebLague-style finite container. It follows the camera in XZ so the cloud
			// field keeps parallax without the infinite-slab polygon edges.
			const float halfExtent = 16000.0f;
			OpenBveApi.Math.Vector3 cameraPosition = renderer.Camera.AbsolutePosition;
			float cameraX = (float)cameraPosition.X;
			float cameraZ = -(float)cameraPosition.Z;
			float baseHeight = (float)renderer.currentOptions.VolumetricCloudBase;
			float topHeight = (float)renderer.currentOptions.VolumetricCloudTop;
			GL.ProgramUniform3(shader.Handle, uBoundsMin,
				cameraX - halfExtent, baseHeight, cameraZ - halfExtent);
			GL.ProgramUniform3(shader.Handle, uBoundsMax,
				cameraX + halfExtent, topHeight, cameraZ + halfExtent);
			Uniform(uInvResolution, 1.0f / width, 1.0f / height);

			int write = 1 - current;
			GL.GetInteger(GetPName.FramebufferBinding, out var previousFramebuffer);
			var previousViewport = new int[4];
			GL.GetInteger(GetPName.Viewport, previousViewport);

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

			Matrix4 previous = ToFloat(prevViewProj);
			if (uPrevViewProj != -1) GL.ProgramUniformMatrix4(shader.Handle, uPrevViewProj, false, ref previous);
			if (uPrevCamera != -1) GL.ProgramUniform3(shader.Handle, uPrevCamera, prevCamera.X, prevCamera.Y, prevCamera.Z);
			Uniform(uFramePhase, framePhase);
			Uniform(uHistoryValid, historyValid ? 1.0f : 0.0f);
			quad.Draw();

			GL.DepthMask(true);
			GL.Enable(EnableCap.DepthTest);
			GL.Enable(EnableCap.CullFace);
			GL.BindFramebuffer(FramebufferTarget.Framebuffer, previousFramebuffer);
			GL.Viewport(previousViewport[0], previousViewport[1], previousViewport[2], previousViewport[3]);
			renderer.RestoreBlendFunc();
			renderer.DefaultShader?.Activate();

			current = write;
			framePhase = (framePhase + 1) & 3;
			historyValid = true;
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
