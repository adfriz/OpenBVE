// Silk marks all GL 1.x immediate-mode entry points obsolete (on both bindings);
// this file deliberately uses them via the Legacy binding on compatibility
// contexts (see class remarks), so CS0618 is noise here.
#pragma warning disable CS0618
using System;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;

namespace LibRender2.MotionBlurs
{
	/// <remarks>
	/// Migrated to Silk.NET (Phase 1): texture allocation via the core binding, the
	/// fullscreen immediate-mode quad via Silk.NET.OpenGL.Legacy (the core binding has
	/// no glColor/glBegin/glMatrixMode entry points). When a binding is unavailable the
	/// affected step is skipped, matching the other migrated leaves' degradation.
	/// </remarks>
	public class MotionBlur
	{
		private readonly BaseRenderer renderer;

		/// <summary>The pixel buffer used for rendering the motion blur</summary>
		/// <remarks>Must be static to avoid re-allocating the array memory every frame</remarks>
		private byte[] PixelBuffer;
		/// <summary>The OpenGL texture index from which the blurred image is rendered</summary>
		private int PixelBufferOpenGlTextureIndex;

		internal MotionBlur(BaseRenderer renderer)
		{
			this.renderer = renderer;
		}

		/// <summary>Initializes motion blur</summary>
		public void Initialize(MotionBlurMode mode)
		{
			if (mode == MotionBlurMode.None)
			{
				return;
			}
			renderer.LastBoundTexture = null;
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			if (PixelBufferOpenGlTextureIndex != 0)
			{
				gl.DeleteTexture((uint)PixelBufferOpenGlTextureIndex);
				PixelBufferOpenGlTextureIndex = 0;
			}

			// With the upscaler active, the history buffer lives at the scene resolution
			RenderDimensions(out int width, out int height);
			PixelBuffer = new byte[4 * width * height];

			uint texture = gl.GenTexture();
			gl.BindTexture(TextureTarget.Texture2D, texture);
			gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMagFilter.Linear);
			unsafe
			{
				fixed (byte* pin = PixelBuffer)
				{
					gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgb, (uint)width, (uint)height, 0, PixelFormat.Rgb, PixelType.UnsignedByte, pin);
				}
			}
			PixelBufferOpenGlTextureIndex = (int)texture;
			if (renderer.Screen.Minimized || renderer.Screen.Width <= 0 || renderer.Screen.Height <= 0)
			{
				return;
			}
			// Only copy the current framebuffer contents when the read buffer is at least as large
			// as the history texture (inside the low-res scene pass this is executed per frame instead)
			if (width <= renderer.Screen.Width && height <= renderer.Screen.Height)
			{
				gl.CopyTexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgb, 0, 0, (uint)width, (uint)height, 0);
			}
		}

		/// <summary>
		/// The pixel dimensions the motion blur history buffer must use:
		/// the low-resolution scene size when the upscaler is active,
		/// otherwise the native window size.
		/// </summary>
		private void RenderDimensions(out int width, out int height)
		{
			if (renderer.Upscaler != null && renderer.Upscaler.Active &&
			    renderer.Upscaler.SceneWidth > 0 && renderer.Upscaler.SceneHeight > 0)
			{
				width = renderer.Upscaler.SceneWidth;
				height = renderer.Upscaler.SceneHeight;
			}
			else
			{
				width = renderer.Screen.Width;
				height = renderer.Screen.Height;
			}
		}

		/// <summary>This function renderers full-screen motion blur if selected</summary>
		public void RenderFullscreen(MotionBlurMode mode, double frameRate, double speed)
		{
			if (renderer.Screen.Minimized || renderer.currentOptions.ForceForwardsCompatibleContext)
			{
				/*
		         * HACK:
		         * This breaks if minimized or using a forwards compatible context, even if we don't reset the W / H values
		         */
				return;
			}
			Silk.NET.OpenGL.Legacy.GL gl = SilkGl.LegacyContext;
			if (gl == null)
			{
				return;
			}
			renderer.LastBoundTexture = null;
			gl.Enable(Silk.NET.OpenGL.Legacy.EnableCap.Texture2D);

			// render
			if (PixelBufferOpenGlTextureIndex >= 0)
			{
				double strength;

				switch (mode)
				{
					case MotionBlurMode.Low: strength = 0.0025; break;
					case MotionBlurMode.Medium: strength = 0.0040; break;
					case MotionBlurMode.High: strength = 0.0064; break;
					default: strength = 0.0040; break;
				}

				double denominator = strength * frameRate * Math.Sqrt(speed);
				float factor;

				if (denominator > 0.001)
				{
					factor = (float)Math.Exp(-1.0 / denominator);
				}
				else
				{
					factor = 0.0f;
				}

				// initialize
				renderer.SetBlendFunc(Silk.NET.OpenGL.BlendingFactor.SrcAlpha, Silk.NET.OpenGL.BlendingFactor.OneMinusSrcAlpha);

				gl.MatrixMode(Silk.NET.OpenGL.Legacy.MatrixMode.Projection);
				gl.PushMatrix();
				gl.LoadIdentity();
				gl.Ortho(0.0f, renderer.Screen.Width, 0.0f, renderer.Screen.Height, -1.0f, 1.0f);

				gl.MatrixMode(Silk.NET.OpenGL.Legacy.MatrixMode.Modelview);
				gl.PushMatrix();
				gl.LoadIdentity();

				// render
				gl.BindTexture(Silk.NET.OpenGL.Legacy.TextureTarget.Texture2D, (uint)PixelBufferOpenGlTextureIndex);
				gl.Color4(1.0f, 1.0f, 1.0f, factor);
				gl.Begin(Silk.NET.OpenGL.Legacy.PrimitiveType.Polygon);
				gl.TexCoord2(0.0f, 0.0f);
				gl.Vertex2(0.0f, 0.0f);
				gl.TexCoord2(0.0f, 1.0f);
				gl.Vertex2(0.0f, renderer.Screen.Height);
				gl.TexCoord2(1.0f, 1.0f);
				gl.Vertex2(renderer.Screen.Width, renderer.Screen.Height);
				gl.TexCoord2(1.0f, 0.0f);
				gl.Vertex2(renderer.Screen.Width, 0.0f);
				gl.End();

				// finalize
				gl.PopMatrix();

				gl.MatrixMode(Silk.NET.OpenGL.Legacy.MatrixMode.Projection);
				gl.PopMatrix();
			}

			// retrieve buffer
			{
				RenderDimensions(out int width, out int height);
				gl.BindTexture(Silk.NET.OpenGL.Legacy.TextureTarget.Texture2D, (uint)PixelBufferOpenGlTextureIndex);
				gl.CopyTexImage2D((Silk.NET.OpenGL.Legacy.GLEnum)(int)Silk.NET.OpenGL.Legacy.TextureTarget.Texture2D, 0, (Silk.NET.OpenGL.Legacy.GLEnum)(int)InternalFormat.Rgb8, 0, 0, (uint)width, (uint)height, 0);
			}
			gl.Disable(Silk.NET.OpenGL.Legacy.EnableCap.Texture2D);
		}
	}
}

