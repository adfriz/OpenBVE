using System;
using System.Runtime.InteropServices;
using OpenTK.Graphics.OpenGL;

namespace LibRender2
{
	/// <summary>
	/// Renderer-side policy around GL 3.3-4.6 core state. This is not a second binding layer:
	/// OpenTK remains the only GL entry-point source. These helpers exist only where OpenTK
	/// needs raw enum calls or where the renderer needs one capability-gated decision in one place.
	/// </summary>
	public static class GlCore
	{
		public const MemoryBarrierFlags StorageBarriers = MemoryBarrierFlags.ShaderStorageBarrierBit;
		public const MemoryBarrierFlags ImageBarriers =
			MemoryBarrierFlags.ShaderImageAccessBarrierBit | MemoryBarrierFlags.TextureFetchBarrierBit;
		public const MemoryBarrierFlags IndirectBarriers =
			MemoryBarrierFlags.ShaderStorageBarrierBit | MemoryBarrierFlags.CommandBarrierBit;
		public const MemoryBarrierFlags ComputeBarriers =
			MemoryBarrierFlags.ShaderStorageBarrierBit | MemoryBarrierFlags.ShaderImageAccessBarrierBit |
			MemoryBarrierFlags.TextureFetchBarrierBit | MemoryBarrierFlags.UniformBarrierBit;

		public static void MemoryBarrier(MemoryBarrierFlags flags)
		{
			GL.MemoryBarrier(flags);
		}

		/// <summary>Modern, non-obsolete equivalent of GL.BindBufferBase(BufferTarget, ...).</summary>
		public static void BindBufferBase(BufferTarget target, int bindingPoint, int buffer)
		{
			GL.BindBufferBase((BufferRangeTarget)(int)target, bindingPoint, buffer);
		}

		/// <summary>Binds one mip level of a 2D texture as a compute image.</summary>
		public static void BindImage2D(int unit, int texture, int level, SizedInternalFormat format, TextureAccess access)
		{
			GL.BindImageTexture(unit, texture, level, false, 0, access, format);
		}

		public static void UnbindImage2D(int unit, SizedInternalFormat format)
		{
			GL.BindImageTexture(unit, 0, 0, false, 0, TextureAccess.ReadOnly, format);
		}

		/// <summary>Binds several textures in one call on GL 4.5+; falls back to individual binds.</summary>
		public static void BindTextures(int firstUnit, int[] textures, int count)
		{
			if (textures == null || count <= 0)
			{
				return;
			}
			if (BufferSupport.DirectStateAccess)
			{
				GL.BindTextures(firstUnit, count, textures);
				return;
			}
			for (int i = 0; i < count; i++)
			{
				TextureBinder.Bind(firstUnit + i, textures[i]);
			}
			TextureBinder.ResetActiveUnit();
		}

		/// <summary>Restores the clip convention the current projection matrices assume.</summary>
		public static void UseLegacyClipControl(GlCapabilities capabilities)
		{
			if (capabilities == null || !capabilities.SupportsClipControl)
			{
				return;
			}
			GL.ClipControl(ClipOrigin.LowerLeft, ClipDepthMode.NegativeOneToOne);
		}

		/// <summary>
		/// Selects GL style lower-left origin with [0,1] depth. Needed when the projection matrix
		/// is built for zero-to-one depth or when reversed-Z is enabled.
		/// </summary>
		public static void UseZeroToOneClipControl(GlCapabilities capabilities)
		{
			if (capabilities == null || !capabilities.SupportsClipControl)
			{
				return;
			}
			GL.ClipControl(ClipOrigin.LowerLeft, ClipDepthMode.ZeroToOne);
		}

		/// <summary>Tells the driver the given framebuffer attachments will not be read again.</summary>
		public static void Invalidate(FramebufferTarget target, params FramebufferAttachment[] attachments)
		{
			if (attachments == null || attachments.Length == 0)
			{
				return;
			}
			GL.InvalidateFramebuffer(target, attachments.Length, attachments);
		}

		/// <summary>Typed colour clear, avoiding an implicit format conversion on float targets.</summary>
		public static void ClearColor(float r, float g, float b, float a)
		{
			GL.ClearBuffer(ClearBuffer.Color, 0, new[] { r, g, b, a });
		}

		/// <summary>Typed depth clear for float or fixed depth attachments.</summary>
		public static void ClearDepth(float depth)
		{
			GL.ClearBuffer(ClearBuffer.Depth, 0, new[] { depth });
		}

		/// <summary>
		/// GL 4.5 texture barrier: allows a framebuffer texture to be sampled in the same draw
		/// after it has been written, which is required for visibility-buffer resolve loops.
		/// </summary>
		public static void TextureBarrier(GlCapabilities capabilities)
		{
			if (capabilities != null && capabilities.SupportsTextureBarrier)
			{
				GL.TextureBarrier();
			}
		}

		/// <summary>Returns the current GL error without throwing.</summary>
		public static ErrorCode DrainError()
		{
			return GL.GetError();
		}
	}

	/// <summary>GL 3.3 sampler object with the common filter/wrap presets.</summary>
	public sealed class GlSampler : IDisposable
	{
		private int handle;
		private bool disposed;

		public int Handle { get { return handle; } }

		public GlSampler(TextureMinFilter minFilter = TextureMinFilter.Linear,
			TextureMagFilter magFilter = TextureMagFilter.Linear,
			TextureWrapMode wrap = TextureWrapMode.ClampToEdge)
		{
			GL.GenSamplers(1, out handle);
			GL.SamplerParameter(handle, SamplerParameterName.TextureMinFilter, (int)minFilter);
			GL.SamplerParameter(handle, SamplerParameterName.TextureMagFilter, (int)magFilter);
			GL.SamplerParameter(handle, SamplerParameterName.TextureWrapS, (int)wrap);
			GL.SamplerParameter(handle, SamplerParameterName.TextureWrapT, (int)wrap);
			GL.SamplerParameter(handle, SamplerParameterName.TextureWrapR, (int)wrap);
		}

		public void SetAnisotropy(float value)
		{
			GL.SamplerParameter(handle, SamplerParameterName.TextureMaxAnisotropyExt, value);
		}

		public void SetCompareMode(bool enabled)
		{
			GL.SamplerParameter(handle, SamplerParameterName.TextureCompareMode,
				(int)(enabled ? TextureCompareMode.CompareRefToTexture : TextureCompareMode.None));
		}

		public void Bind(int unit)
		{
			GL.BindSampler(unit, handle);
		}

		public static void Unbind(int unit)
		{
			GL.BindSampler(unit, 0);
		}

		public void Dispose()
		{
			if (disposed)
			{
				return;
			}
			if (handle != 0)
			{
				GL.DeleteSamplers(1, ref handle);
			}
			disposed = true;
			GC.SuppressFinalize(this);
		}
	}

	/// <summary>
	/// Optional GL 4.3 debug output. Kept behind an explicit Enable call because a callback on
	/// every driver message costs more than it saves outside development.
	/// </summary>
	public static class GlDebug
	{
		private static DebugProc callback;
		private static Action<string> sink;
		private static bool installed;

		public static bool Enabled { get { return installed; } }

		public static bool Enable(GlCapabilities capabilities, Action<string> log)
		{
			if (installed || capabilities == null || !capabilities.SupportsDebugOutput || log == null)
			{
				return installed;
			}
			try
			{
				sink = log;
				callback = OnDebugMessage;
				GL.DebugMessageCallback(callback, IntPtr.Zero);
				GL.DebugMessageControl(DebugSourceControl.DontCare, DebugTypeControl.DontCare,
					DebugSeverityControl.DontCare, 0, (int[])null, true);
				GL.DebugMessageControl(DebugSourceControl.DontCare, DebugTypeControl.DontCare,
					DebugSeverityControl.DebugSeverityNotification, 0, (int[])null, false);
				installed = true;
			}
			catch
			{
				GL.GetError();
				callback = null;
				sink = null;
			}
			return installed;
		}

		private static void OnDebugMessage(DebugSource source, DebugType type, int id,
			DebugSeverity severity, int length, IntPtr message, IntPtr userParam)
		{
			if (sink == null)
			{
				return;
			}
			string text = length > 0 ? Marshal.PtrToStringAnsi(message, length) : Marshal.PtrToStringAnsi(message);
			sink("[GL " + severity + "/" + type + " " + id + "] " + text);
		}
	}
}
