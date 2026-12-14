using System;
using LibRender2.PostProcessing;
using LibRender2.Shaders;
using LibRender2.SilkNet;
using Shader = LibRender2.Shaders.Shader;
using Silk.NET.OpenGL;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Captures the presented scene once per frame and produces a quarter-resolution
	/// blurred copy for frosted-glass UI panels. Call <see cref="Capture"/> after the
	/// renderer has presented the scene but before any UI is drawn.
	/// </summary>
	public static class GLBackdropBlur
	{
		private static BaseRenderer renderer;
		private static RenderTarget captureTarget;
		private static RenderTarget blurTarget;
		private static Shader shader;
		private static int sourceLocation = -1;
		private static int directionLocation = -1;
		private static int flipLocation = -1;
		private static bool initialized;
		private static bool available;
		private static bool checkedOnce;

		/// <summary>Blur radius multiplier, in quarter-resolution texels.</summary>
		public static float Strength = 10f;

		/// <summary>Whether the blur helper was successfully initialised.</summary>
		public static bool Available => available;

		/// <summary>OpenGL texture name of the current blurred backdrop, or zero.</summary>
		public static int TextureName => captureTarget != null ? captureTarget.ColorTexture : 0;

		private static void Initialize(BaseRenderer host)
		{
			if (initialized) return;
			initialized = true;
			renderer = host;
			try
			{
				shader = new Shader(renderer, "backdrop", "backdrop", true);
				shader.Activate();
				GL gl = SilkGl.Context;
				sourceLocation = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uSource") : -1;
				directionLocation = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uDirection") : -1;
				flipLocation = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uFlipV") : -1;
				available = true;
				renderer.fileSystem?.AppendToLogFile("[GLBackdropBlur] uniforms: source=" + sourceLocation +
					", direction=" + directionLocation + ", flip=" + flipLocation);
			}
			catch (Exception ex)
			{
				available = false;
				renderer.fileSystem?.AppendToLogFile("[GLBackdropBlur] shader failed: " + ex.Message);
			}
		}

		/// <summary>Captures and blurs the scene. Safe to call every frame; no-op on failure.</summary>
		public static void Capture(BaseRenderer host)
		{
			if (host == null) return;
			Initialize(host);
			if (!available || renderer == null) return;

			int width = renderer.Screen.Width;
			int height = renderer.Screen.Height;
			if (width < 2 || height < 2) return;
			int targetWidth = Math.Max(1, width / 4);
			int targetHeight = Math.Max(1, height / 4);
			if (captureTarget == null || captureTarget.Width != targetWidth || captureTarget.Height != targetHeight)
			{
				if (captureTarget != null) captureTarget.Dispose();
				if (blurTarget != null) blurTarget.Dispose();
				captureTarget = new RenderTarget(targetWidth, targetHeight, false, RenderTargetFormat.Sdr);
				blurTarget = new RenderTarget(targetWidth, targetHeight, false, RenderTargetFormat.Sdr);
			}

			GL gl = SilkGl.Context;
			if (gl == null) return;
			int previousDraw;
			gl.GetInteger(GetPName.DrawFramebufferBinding, out previousDraw);
			int previousRead;
			gl.GetInteger(GetPName.ReadFramebufferBinding, out previousRead);
			int[] previousViewport = new int[4];
			gl.GetInteger(GetPName.Viewport, previousViewport.AsSpan());
			bool blendWasEnabled = gl.IsEnabled(EnableCap.Blend);
			bool depthWasEnabled = gl.IsEnabled(EnableCap.DepthTest);
			gl.Disable(EnableCap.Blend);
			gl.Disable(EnableCap.DepthTest);

			try
			{
				int sourceTexture = renderer.SceneColorTexture;
				if (sourceTexture == 0)
				{
					// No compositor scene target: resolve the presented default framebuffer.
					gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, 0);
					gl.ReadBuffer(ReadBufferMode.Back);
					gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, (uint)captureTarget.Framebuffer);
					// The window may be multisampled. Resolving MSAA into a single-sample
					// target requires NEAREST; LINEAR makes the blit fail and leaves black.
					gl.BlitFramebuffer(0, 0, width, height, 0, 0, targetWidth, targetHeight,
						ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest);
					sourceTexture = captureTarget.ColorTexture;
				}

				shader.Activate();
				// Post-processing passes bind programs with GL.UseProgram directly, so the
				// shader's cached IsActive flag can be stale after Compositor.EndFrame().
				// Force the program here; otherwise these passes silently run with the last
				// post shader and produce an unblurred copy of the scene.
				gl.UseProgram((uint)shader.Handle);
				shader.IsActive = true;
				renderer.CurrentShader = shader;
				if (sourceLocation >= 0) gl.Uniform1(sourceLocation, 0);
				gl.ActiveTexture(TextureUnit.Texture0);

				// Horizontal pass: source -> blur.
				gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, (uint)blurTarget.Framebuffer);
				gl.Viewport(0, 0, (uint)targetWidth, (uint)targetHeight);
				gl.BindTexture(TextureTarget.Texture2D, (uint)sourceTexture);
				if (directionLocation >= 0) gl.Uniform2(directionLocation, Strength / targetWidth, 0f);
				if (flipLocation >= 0) gl.Uniform1(flipLocation, 0);
				renderer.dummyVao.Bind();
				gl.DrawArrays(PrimitiveType.Triangles, 0, 3);

				// Vertical pass with V flip: blur -> capture. The flip makes the texture
				// sample correctly with the rectangle shader's top-left UV origin.
				gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, (uint)captureTarget.Framebuffer);
				gl.BindTexture(TextureTarget.Texture2D, (uint)blurTarget.ColorTexture);
				if (directionLocation >= 0) gl.Uniform2(directionLocation, 0f, Strength / targetHeight);
				if (flipLocation >= 0) gl.Uniform1(flipLocation, 1);
				gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
				if (!checkedOnce)
				{
					renderer.fileSystem?.AppendToLogFile("[GLBackdropBlur] ready, source=" + sourceTexture +
						", target=" + targetWidth + "x" + targetHeight);
				}
			}
			finally
			{
				gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, (uint)previousRead);
				gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, (uint)previousDraw);
				gl.Viewport(previousViewport[0], previousViewport[1], (uint)previousViewport[2], (uint)previousViewport[3]);
				if (blendWasEnabled) gl.Enable(EnableCap.Blend);
				if (depthWasEnabled) gl.Enable(EnableCap.DepthTest);
				gl.BindTexture(TextureTarget.Texture2D, 0);
				renderer.LastBoundTexture = null;
				if (!checkedOnce)
				{
					checkedOnce = true;
					GLEnum error = gl.GetError();
					if ((int)error != 0)
					{
						available = false;
						renderer.fileSystem?.AppendToLogFile("[GLBackdropBlur] disabled: " + error);
					}
				}
			}
		}
	}
}
