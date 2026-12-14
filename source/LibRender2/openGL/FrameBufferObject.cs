using System;
using System.Collections.Generic;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;

namespace LibRender2
{
	/// <remarks>
	/// Migrated to Silk.NET.OpenGL (Phase 1, Option B): signatures speak Silk enums and
	/// calls go through <see cref="SilkGl.Context"/> (no-op when unavailable, handles
	/// stay 0). Handles remain <c>int</c> storage so existing comparisons are unchanged.
	/// </remarks>
	public class FrameBufferObject : IDisposable
	{
		public static List<FrameBufferObject> Disposable = new List<FrameBufferObject>();

		private readonly int handle;
		private readonly Stack<int> previousFramebuffers = new Stack<int>();
		private readonly Dictionary<int, I2dPixelArray> colorBuffers;
		private I2dPixelArray depthBuffer;
		private I2dPixelArray stencilBuffer;
		private bool disposed;

		public FrameBufferObject()
		{
			GL gl = SilkGl.Context;
			handle = gl != null ? (int)gl.GenFramebuffer() : 0;
			colorBuffers = new Dictionary<int, I2dPixelArray>();

			Disposable.Add(this);
		}

		public void Bind()
		{
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			int current;
			// GL_FRAMEBUFFER_BINDING (0x8CA6) - Silk's GetPName has no FramebufferBinding
			// member; DrawFramebufferBinding is the same constant.
			gl.GetInteger(GetPName.DrawFramebufferBinding, out current);
			previousFramebuffers.Push(current);
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)handle);
		}

		public void SetTextureBuffer(TargetBuffer Target, InternalFormat InternalFormat, PixelFormat Format, PixelType Type, int Width, int Height, int Number = 0)
		{
			TextureBuffer buffer = new TextureBuffer(InternalFormat, Format, Type, Width, Height);

			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			switch (Target)
			{
				case TargetBuffer.Color:
					if (colorBuffers.TryGetValue(Number, out I2dPixelArray colorBuffer))
					{
						UnBind();
						colorBuffer.Dispose();
						Bind();
					}
					colorBuffers[Number] = buffer;
					gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, (FramebufferAttachment)((int)FramebufferAttachment.ColorAttachment0 + Number), TextureTarget.Texture2D, (uint)buffer.handle, 0);
					break;
				case TargetBuffer.Depth:
					if (depthBuffer != null)
					{
						UnBind();
						depthBuffer.Dispose();
						Bind();
					}
					depthBuffer = buffer;
					gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, (uint)buffer.handle, 0);
					break;
				case TargetBuffer.Stencil:
					if (stencilBuffer != null)
					{
						UnBind();
						stencilBuffer.Dispose();
						Bind();
					}
					stencilBuffer = buffer;
					gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.StencilAttachment, TextureTarget.Texture2D, (uint)buffer.handle, 0);
					break;
			}
		}

		public void SetRenderBuffer(TargetBuffer Target, InternalFormat Format, int Width, int Height, int Number = 0)
		{
			RenderBuffer buffer = new RenderBuffer(Format, Width, Height);

			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			switch (Target)
			{
				case TargetBuffer.Color:
					if (colorBuffers.TryGetValue(Number, out I2dPixelArray colorBuffer))
					{
						UnBind();
						colorBuffer.Dispose();
						Bind();
					}
					colorBuffers[Number] = buffer;
					gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, (FramebufferAttachment)((int)FramebufferAttachment.ColorAttachment0 + Number), RenderbufferTarget.Renderbuffer, (uint)buffer.handle);
					break;
				case TargetBuffer.Depth:
					if (depthBuffer != null)
					{
						UnBind();
						depthBuffer.Dispose();
						Bind();
					}
					depthBuffer = buffer;
					gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, (uint)buffer.handle);
					break;
				case TargetBuffer.Stencil:
					if (stencilBuffer != null)
					{
						UnBind();
						stencilBuffer.Dispose();
						Bind();
					}
					stencilBuffer = buffer;
					gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.StencilAttachment, RenderbufferTarget.Renderbuffer, (uint)buffer.handle);
					break;
			}
		}

		public void DrawBuffers(DrawBufferMode[] Targets)
		{
			SilkGl.Context?.DrawBuffers(Targets.AsSpan());
		}

		/// <summary>Restores the framebuffer that was bound before <see cref="Bind"/>.</summary>
		public void UnBind()
		{
			SilkGl.Context?.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)(previousFramebuffers.Count > 0 ? previousFramebuffers.Pop() : 0));
		}

		public void BindBuffer(TargetBuffer Target, int Number = 0)
		{
			switch (Target)
			{
				case TargetBuffer.Color:
					colorBuffers[Number].Bind();
					break;
				case TargetBuffer.Depth:
					depthBuffer.Bind();
					break;
				case TargetBuffer.Stencil:
					stencilBuffer.Bind();
					break;
			}
		}

		public void UnBindBuffer(TargetBuffer Target, int Number = 0)
		{
			switch (Target)
			{
				case TargetBuffer.Color:
					colorBuffers[Number].UnBind();
					break;
				case TargetBuffer.Depth:
					depthBuffer.UnBind();
					break;
				case TargetBuffer.Stencil:
					stencilBuffer.UnBind();
					break;
			}
		}

		public void Dispose()
		{
			if (!disposed)
			{
				stencilBuffer?.Dispose();

				depthBuffer?.Dispose();

				foreach (KeyValuePair<int, I2dPixelArray> buffer in colorBuffers)
				{
					buffer.Value?.Dispose();
				}

				GL gl = SilkGl.Context;
				if (gl != null && handle != 0)
				{
					gl.DeleteFramebuffer((uint)handle);
				}
				GC.SuppressFinalize(this);
				disposed = true;
			}
		}

		public enum TargetBuffer
		{
			Color,
			Depth,
			Stencil
		}

		private abstract class I2dPixelArray : IDisposable
		{
			protected bool disposed;
			internal abstract void Bind();
			internal abstract void UnBind();
			public abstract void Dispose();
		}

		private class TextureBuffer : I2dPixelArray
		{
			internal readonly int handle;

			internal TextureBuffer(InternalFormat InternalFormat, PixelFormat Format, PixelType Type, int Width, int Height)
			{
				GL gl = SilkGl.Context;
				if (gl == null)
				{
					handle = 0;
					return;
				}
				handle = (int)gl.GenTexture();
				gl.BindTexture(TextureTarget.Texture2D, (uint)handle);
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
				unsafe
				{
					gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat, (uint)Width, (uint)Height, 0, Format, Type, (void*)IntPtr.Zero);
				}
				gl.BindTexture(TextureTarget.Texture2D, 0);
			}

			internal override void Bind()
			{
				SilkGl.Context?.BindTexture(TextureTarget.Texture2D, (uint)handle);
			}

			internal override void UnBind()
			{
				SilkGl.Context?.BindTexture(TextureTarget.Texture2D, 0);
			}

			public override void Dispose()
			{
				if (!disposed)
				{
					GL gl = SilkGl.Context;
					if (gl != null && handle != 0)
					{
						gl.DeleteTexture((uint)handle);
					}
					GC.SuppressFinalize(this);
					disposed = true;
				}
			}
		}

		private class RenderBuffer : I2dPixelArray
		{
			internal readonly int handle;

			internal RenderBuffer(InternalFormat Format, int Width, int Height)
			{
				GL gl = SilkGl.Context;
				if (gl == null)
				{
					handle = 0;
					return;
				}
				handle = (int)gl.GenRenderbuffer();
				gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, (uint)handle);
				gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, Format, (uint)Width, (uint)Height);
				gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, 0);
			}

			internal override void Bind()
			{
				SilkGl.Context?.BindRenderbuffer(RenderbufferTarget.Renderbuffer, (uint)handle);
			}

			internal override void UnBind()
			{
				SilkGl.Context?.BindRenderbuffer(RenderbufferTarget.Renderbuffer, 0);
			}

			public override void Dispose()
			{
				if (!disposed)
				{
					GL gl = SilkGl.Context;
					if (gl != null && handle != 0)
					{
						gl.DeleteRenderbuffer((uint)handle);
					}
					GC.SuppressFinalize(this);
					disposed = true;
				}
			}
		}
	}
}
