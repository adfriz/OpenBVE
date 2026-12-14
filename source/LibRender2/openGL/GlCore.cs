using System;
using System.Runtime.InteropServices;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;

namespace LibRender2
{
	/// <summary>
	/// Renderer-side policy around GL 3.3-4.6 core state. This is not a second binding layer:
	/// Silk.NET.OpenGL is the only GL entry-point source (migrated from OpenTK in Phase 1,
	/// see documentation/SilkNetMigration.md). These helpers exist only where a raw enum
	/// call or one capability-gated decision in one place is needed.
	/// </summary>
	/// <remarks>
	/// Every helper is a no-op when the Silk binding is unavailable, matching the other
	/// migrated leaves' degradation.
	/// </remarks>
	public static class GlCore
	{
		public const MemoryBarrierMask StorageBarriers = MemoryBarrierMask.ShaderStorageBarrierBit;
		public const MemoryBarrierMask ImageBarriers =
			MemoryBarrierMask.ShaderImageAccessBarrierBit | MemoryBarrierMask.TextureFetchBarrierBit;
		public const MemoryBarrierMask IndirectBarriers =
			MemoryBarrierMask.ShaderStorageBarrierBit | MemoryBarrierMask.CommandBarrierBit;
		public const MemoryBarrierMask ComputeBarriers =
			MemoryBarrierMask.ShaderStorageBarrierBit | MemoryBarrierMask.ShaderImageAccessBarrierBit |
			MemoryBarrierMask.TextureFetchBarrierBit | MemoryBarrierMask.UniformBarrierBit;

		public static void MemoryBarrier(MemoryBarrierMask flags)
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.MemoryBarrier(flags);
			}
		}

		/// <summary>Binds a buffer to an indexed binding point.</summary>
		public static void BindBufferBase(BufferTargetARB target, int bindingPoint, int buffer)
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.BindBufferBase(target, (uint)bindingPoint, (uint)buffer);
			}
		}

		/// <summary>Binds one mip level of a 2D texture as a compute image.</summary>
		public static void BindImage2D(int unit, int texture, int level, SizedInternalFormat format, BufferAccessARB access)
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.BindImageTexture((uint)unit, (uint)texture, level, false, 0, access, (InternalFormat)(int)format);
			}
		}

		public static void UnbindImage2D(int unit, SizedInternalFormat format)
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.BindImageTexture((uint)unit, 0, 0, false, 0, BufferAccessARB.ReadOnly, (InternalFormat)(int)format);
			}
		}

		/// <summary>Binds several textures in one call on GL 4.5+; falls back to individual binds.</summary>
		public static void BindTextures(int firstUnit, int[] textures, int count)
		{
			if (textures == null || count <= 0)
			{
				return;
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			if (BufferSupport.DirectStateAccess)
			{
				unsafe
				{
					fixed (int* pin = textures)
					{
						gl.BindTextures((uint)firstUnit, (uint)count, (uint*)pin);
					}
				}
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
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.ClipControl(ClipControlOrigin.LowerLeft, ClipControlDepth.NegativeOneToOne);
			}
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
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.ClipControl(ClipControlOrigin.LowerLeft, ClipControlDepth.ZeroToOne);
			}
		}

		/// <summary>Tells the driver the given framebuffer attachments will not be read again.</summary>
		public static void Invalidate(FramebufferTarget target, params FramebufferAttachment[] attachments)
		{
			if (attachments == null || attachments.Length == 0)
			{
				return;
			}
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				unsafe
				{
					fixed (FramebufferAttachment* pin = attachments)
					{
						gl.InvalidateFramebuffer(target, (uint)attachments.Length, (GLEnum*)pin);
					}
				}
			}
		}

		/// <summary>Typed colour clear, avoiding an implicit format conversion on float targets.</summary>
		public static void ClearColor(float r, float g, float b, float a)
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				float[] values = { r, g, b, a };
				unsafe
				{
					fixed (float* pin = values)
					{
						gl.ClearBuffer(BufferKind.Color, 0, pin);
					}
				}
			}
		}

		/// <summary>Typed depth clear for float or fixed depth attachments.</summary>
		public static void ClearDepth(float depth)
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				unsafe
				{
					gl.ClearBuffer(BufferKind.Depth, 0, &depth);
				}
			}
		}

		/// <summary>
		/// GL 4.5 texture barrier: allows a framebuffer texture to be sampled in the same draw
		/// after it has been written, which is required for visibility-buffer resolve loops.
		/// </summary>
		public static void TextureBarrier(GlCapabilities capabilities)
		{
			GL gl = SilkGl.Context;
			if (gl != null && capabilities != null && capabilities.SupportsTextureBarrier)
			{
				gl.TextureBarrier();
			}
		}

		/// <summary>Returns the current GL error without throwing, or 0 when unavailable.</summary>
		public static GLEnum DrainError()
		{
			GL gl = SilkGl.Context;
			return gl != null ? gl.GetError() : (GLEnum)0;
		}
	}

	/// <summary>GL 3.3 sampler object with the common filter/wrap presets.</summary>
	/// <remarks>
	/// Migrated to Silk.NET.OpenGL (Phase 1). When the Silk binding is unavailable the
	/// handle stays 0 and every operation is a no-op, matching the other migrated leaves'
	/// degradation.
	/// </remarks>
	public sealed class GlSampler : IDisposable
	{
		private uint handle;
		private bool disposed;

		public uint Handle { get { return handle; } }

		public GlSampler(TextureMinFilter minFilter = TextureMinFilter.Linear,
			TextureMagFilter magFilter = TextureMagFilter.Linear,
			TextureWrapMode wrap = TextureWrapMode.ClampToEdge)
		{
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			handle = gl.GenSampler();
			gl.SamplerParameter(handle, SamplerParameterI.TextureMinFilter, (int)minFilter);
			gl.SamplerParameter(handle, SamplerParameterI.TextureMagFilter, (int)magFilter);
			gl.SamplerParameter(handle, SamplerParameterI.TextureWrapS, (int)wrap);
			gl.SamplerParameter(handle, SamplerParameterI.TextureWrapT, (int)wrap);
			gl.SamplerParameter(handle, SamplerParameterI.TextureWrapR, (int)wrap);
		}

		public void SetAnisotropy(float value)
		{
			GL gl = SilkGl.Context;
			if (gl != null && handle != 0)
			{
				gl.SamplerParameter(handle, SamplerParameterF.TextureMaxAnisotropy, value);
			}
		}

		public void SetCompareMode(bool enabled)
		{
			GL gl = SilkGl.Context;
			if (gl != null && handle != 0)
			{
				gl.SamplerParameter(handle, SamplerParameterI.TextureCompareMode,
					(int)(enabled ? TextureCompareMode.CompareRefToTexture : TextureCompareMode.None));
			}
		}

		public void Bind(int unit)
		{
			GL gl = SilkGl.Context;
			if (gl != null && handle != 0)
			{
				gl.BindSampler((uint)unit, handle);
			}
		}

		public static void Unbind(int unit)
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.BindSampler((uint)unit, 0);
			}
		}

		public void Dispose()
		{
			if (disposed)
			{
				return;
			}
			GL gl = SilkGl.Context;
			if (gl != null && handle != 0)
			{
				gl.DeleteSampler(handle);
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
			GL gl = SilkGl.Context;
			if (installed || gl == null || capabilities == null || !capabilities.SupportsDebugOutput || log == null)
			{
				return installed;
			}
			try
			{
				sink = log;
				callback = OnDebugMessage;
				unsafe
				{
					gl.DebugMessageCallback(callback, (void*)IntPtr.Zero);
				}
				unsafe
				{
					gl.DebugMessageControl(DebugSource.DontCare, (GLEnum)DebugType.DontCare, DebugSeverity.DontCare,
						0, (uint*)null, true);
					gl.DebugMessageControl(DebugSource.DontCare, (GLEnum)DebugType.DontCare,
						DebugSeverity.DebugSeverityNotification, 0, (uint*)null, false);
				}
				installed = true;
			}
			catch
			{
				gl.GetError();
				callback = null;
				sink = null;
			}
			return installed;
		}

		private static void OnDebugMessage(GLEnum source, GLEnum type, int id,
			GLEnum severity, int length, IntPtr message, IntPtr userParam)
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
