using System;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;

namespace LibRender2.PostProcessing
{
	/// <summary>Colour format of an offscreen target.</summary>
	public enum RenderTargetFormat
	{
		/// <summary>8-bit RGBA, the normal scene/intermediate format.</summary>
		Sdr,
		/// <summary>16-bit float RGBA, for internal HDR and effects needing range.</summary>
		Hdr,
		/// <summary>16-bit float RGBA (explicit alias of <see cref="Hdr"/>).</summary>
		Rgba16f,
		/// <summary>16-bit float RG, useful for signed CoC / velocity in separable effects.</summary>
		Rg16f
	}

	/// <summary>
	/// An offscreen colour target with an optional depth buffer, used as an input/output of
	/// post-processing passes. Exposes the raw texture handle so passes can bind it as a sampler.
	/// </summary>
	/// <remarks>
	/// Migrated to Silk.NET.OpenGL (Phase 1). When the binding is unavailable allocation
	/// is skipped (handles stay 0, <see cref="IsComplete"/> is false) - the same
	/// degradation as the other migrated leaves; handle fields stay <c>int</c> storage
	/// so existing callers/tests comparing against 0 are unchanged.
	/// </remarks>
	public sealed class RenderTarget : IDisposable
	{
		public int Framebuffer { get; private set; }
		public int ColorTexture { get; private set; }
		/// <summary>Second colour attachment, used by complex-number blur passes (imaginary part).</summary>
		public int ColorTexture2 { get; private set; }
		public int AttachmentCount { get; private set; }
		/// <summary>Depth attachment as a texture, so effects such as DOF can sample scene depth.</summary>
		public int DepthTexture { get; private set; }
		public int Width { get; private set; }
		public int Height { get; private set; }
		public bool HasDepth { get; private set; }

		public RenderTargetFormat Format { get; private set; }
		public bool Mipmaps { get; private set; }

		/// <summary>True when the colour attachment is a 16-bit float target.</summary>
		public bool Hdr => Format == RenderTargetFormat.Hdr || Format == RenderTargetFormat.Rgba16f || Format == RenderTargetFormat.Rg16f;

		private readonly bool nearest;
		private readonly bool ownsHandles;
		internal string PoolKey { get; set; }
		private bool disposed;

		/// <summary>
		/// Wraps textures owned by another subsystem (e.g. the upscaler's low-resolution scene)
		/// so an existing pass chain can read them without a copy. Nothing is deleted on dispose.
		/// </summary>
		public static RenderTarget Wrap(int colorTexture, int depthTexture, int width, int height)
		{
			return new RenderTarget(colorTexture, depthTexture, width, height);
		}

		private RenderTarget(int colorTexture, int depthTexture, int width, int height)
		{
			Width = Math.Max(1, width);
			Height = Math.Max(1, height);
			ColorTexture = colorTexture;
			DepthTexture = depthTexture;
			HasDepth = depthTexture != 0;
			Format = RenderTargetFormat.Sdr;
			ownsHandles = false;
		}

		public RenderTarget(int width, int height, bool withDepth = false, bool hdr = false)
			: this(width, height, withDepth, hdr ? RenderTargetFormat.Hdr : RenderTargetFormat.Sdr, false, false)
		{
		}

		public RenderTarget(int width, int height, bool withDepth, RenderTargetFormat format, bool mipmaps = false, bool nearest = false)
			: this(width, height, withDepth, format, mipmaps, nearest, 1)
		{
		}

		public RenderTarget(int width, int height, bool withDepth, RenderTargetFormat format,
			bool mipmaps, bool nearest, int attachments)
		{
			Width = Math.Max(1, width);
			Height = Math.Max(1, height);
			HasDepth = withDepth;
			Format = format;
			Mipmaps = mipmaps;
			this.nearest = nearest;
			ownsHandles = true;
			AttachmentCount = Math.Max(1, Math.Min(2, attachments));
			Allocate();
		}

		private void Allocate()
		{
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			InternalFormat internalFormat;
			PixelFormat pixelFormat;
			PixelType pixelType;
			switch (Format)
			{
				case RenderTargetFormat.Hdr:
				case RenderTargetFormat.Rgba16f:
					internalFormat = InternalFormat.Rgba16f;
					pixelFormat = PixelFormat.Rgba;
					pixelType = PixelType.Float;
					break;
				case RenderTargetFormat.Rg16f:
					internalFormat = InternalFormat.RG16f;
					pixelFormat = PixelFormat.RG;
					pixelType = PixelType.Float;
					break;
				default:
					internalFormat = InternalFormat.Rgba8;
					pixelFormat = PixelFormat.Rgba;
					pixelType = PixelType.UnsignedByte;
					break;
			}

			Framebuffer = (int)gl.GenFramebuffer();
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)Framebuffer);
			// Be explicit: a draw buffer of NONE left over from a shadow FBO would make every
			// full-screen pass a no-op and present an empty (black) target.
			gl.DrawBuffer(DrawBufferMode.ColorAttachment0);
			gl.ReadBuffer(ReadBufferMode.ColorAttachment0);

			ColorTexture = (int)gl.GenTexture();
			gl.BindTexture(TextureTarget.Texture2D, (uint)ColorTexture);
			unsafe
			{
				gl.TexImage2D(TextureTarget.Texture2D, 0, internalFormat, (uint)Width, (uint)Height, 0, pixelFormat, pixelType, (void*)IntPtr.Zero);
			}
			// Allocate every mip level up front. glGenerateMipmap used to do this implicitly,
			// but the compute downsampler writes levels with imageStore and needs real storage.
			if (Mipmaps)
			{
				AllocateMipStorage(gl, internalFormat, pixelFormat, pixelType);
			}
			int minFilter = Mipmaps
				? (nearest ? (int)TextureMinFilter.NearestMipmapLinear : (int)TextureMinFilter.LinearMipmapLinear)
				: (nearest ? (int)TextureMinFilter.Nearest : (int)TextureMinFilter.Linear);
			gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, minFilter);
			gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)(nearest ? TextureMagFilter.Nearest : TextureMagFilter.Linear));
			gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
			gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
			gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0,
				TextureTarget.Texture2D, (uint)ColorTexture, 0);

			if (AttachmentCount == 2)
			{
				ColorTexture2 = (int)gl.GenTexture();
				gl.BindTexture(TextureTarget.Texture2D, (uint)ColorTexture2);
				unsafe
				{
					gl.TexImage2D(TextureTarget.Texture2D, 0, internalFormat, (uint)Width, (uint)Height, 0, pixelFormat, pixelType, (void*)IntPtr.Zero);
				}
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, minFilter);
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)(nearest ? TextureMagFilter.Nearest : TextureMagFilter.Linear));
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
				gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment1,
					TextureTarget.Texture2D, (uint)ColorTexture2, 0);
				gl.DrawBuffers(new[] { DrawBufferMode.ColorAttachment0, DrawBufferMode.ColorAttachment1 }.AsSpan());
			}
			else
			{
				gl.DrawBuffers(new[] { DrawBufferMode.ColorAttachment0 }.AsSpan());
			}

			if (HasDepth)
			{
				// A depth *texture* (rather than a renderbuffer) lets post effects read scene depth.
				DepthTexture = (int)gl.GenTexture();
				gl.BindTexture(TextureTarget.Texture2D, (uint)DepthTexture);
				// Linear depth sampling smooths the CoC ramp and removes per-pixel popping
				// when the camera moves. It is still compared as a plain float (no shadow compare).
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureCompareMode, (int)TextureCompareMode.None);
				unsafe
				{
					gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.DepthComponent24, (uint)Width, (uint)Height, 0,
						PixelFormat.DepthComponent, PixelType.UnsignedInt, (void*)IntPtr.Zero);
				}
				gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment,
					TextureTarget.Texture2D, (uint)DepthTexture, 0);
			}

			gl.BindTexture(TextureTarget.Texture2D, 0);
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
		}

		/// <summary>Allocates mip storage level by level; works on the GL 4.1 baseline too.</summary>
		private void AllocateMipStorage(GL gl, InternalFormat internalFormat,
			PixelFormat pixelFormat, PixelType pixelType)
		{
			int width = Width;
			int height = Height;
			int level = 1;
			while (width > 1 || height > 1)
			{
				width = Math.Max(1, width / 2);
				height = Math.Max(1, height / 2);
				unsafe
				{
					gl.TexImage2D(TextureTarget.Texture2D, level, internalFormat, (uint)width, (uint)height, 0,
						pixelFormat, pixelType, (void*)IntPtr.Zero);
				}
				level++;
			}
			gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMaxLevel, level - 1);
		}

		public bool IsComplete()
		{
			GL gl = SilkGl.Context;
			if (gl == null || Framebuffer == 0)
			{
				return false;
			}
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)Framebuffer);
			// GL_FRAMEBUFFER_COMPLETE (0x8CD5).
			bool complete = (int)gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer) == 0x8CD5;
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
			return complete;
		}

		public void Bind()
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)Framebuffer);
				gl.Viewport(0, 0, (uint)Width, (uint)Height);
			}
		}

		/// <summary>Rebuilds the mip chain after the target has been rendered into.</summary>
		public void GenerateMipmaps()
		{
			if (!Mipmaps || ColorTexture == 0)
			{
				return;
			}
			GL gl = SilkGl.Context;
			if (!TextureBinder.DirectStateAccess)
			{
				gl?.BindTexture(TextureTarget.Texture2D, (uint)ColorTexture);
			}
			TextureBinder.GenerateMipmap(ColorTexture);
			if (!TextureBinder.DirectStateAccess)
			{
				gl?.BindTexture(TextureTarget.Texture2D, 0);
			}
		}

		public void Resize(int width, int height)
		{
			width = Math.Max(1, width);
			height = Math.Max(1, height);
			if (width == Width && height == Height)
			{
				return;
			}
			Release();
			Width = width;
			Height = height;
			Allocate();
		}

		private void Release()
		{
			if (!ownsHandles)
			{
				// External textures stay alive; only drop our references to them.
				ColorTexture = 0;
				ColorTexture2 = 0;
				DepthTexture = 0;
				Framebuffer = 0;
				return;
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				ColorTexture = 0;
				ColorTexture2 = 0;
				DepthTexture = 0;
				Framebuffer = 0;
				return;
			}
			if (ColorTexture != 0)
			{
				gl.DeleteTexture((uint)ColorTexture);
				ColorTexture = 0;
			}
			if (ColorTexture2 != 0)
			{
				gl.DeleteTexture((uint)ColorTexture2);
				ColorTexture2 = 0;
			}
			if (DepthTexture != 0)
			{
				gl.DeleteTexture((uint)DepthTexture);
				DepthTexture = 0;
			}
			if (Framebuffer != 0)
			{
				gl.DeleteFramebuffer((uint)Framebuffer);
				Framebuffer = 0;
			}
		}

		public void Dispose()
		{
			if (!disposed)
			{
				Release();
				disposed = true;
				GC.SuppressFinalize(this);
			}
		}
	}
}
