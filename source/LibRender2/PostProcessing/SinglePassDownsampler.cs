using System;
using LibRender2.Shaders;
using LibRender2.SilkNet;

namespace LibRender2.PostProcessing
{
	/// <summary>
	/// FidelityFX-style single-pass mip chain generation. A GL 4.3 compute shader builds all
	/// mip levels in one dispatch using LDS plus a global atomic counter; every other context
	/// (including the GL 4.1 baseline) uses glGenerateMipmap instead. The compute path is
	/// validated with a canary dispatch on creation and silently retires to the fallback on
	/// any shader or driver failure. Only SDR RGBA8 targets are supported by the compute path.
	/// </summary>
	/// <remarks>
	/// Fully migrated to Silk.NET.OpenGL (see documentation/SilkNetMigration.md Phase 1):
	/// this file has no OpenTK reference. When the Silk binding is unavailable the compute
	/// path simply stays disabled and <see cref="Downsample"/> uses the target's
	/// glGenerateMipmap fallback - that is the designed degradation, not an OpenTK fallback.
	/// Unit-0 texture binds still go through <see cref="TextureBinder"/> (the shared,
	/// not-yet-migrated helper) so active-unit handling stays in one place.
	/// </remarks>
	public sealed class SinglePassDownsampler : IDisposable
	{
		private const int MaxMipLevels = 12;
		private const int CounterUnit = 0;
		private const Silk.NET.OpenGL.MemoryBarrierMask ImageBarriers =
			Silk.NET.OpenGL.MemoryBarrierMask.ShaderImageAccessBarrierBit | Silk.NET.OpenGL.MemoryBarrierMask.TextureFetchBarrierBit;

		private readonly BaseRenderer renderer;
		private readonly Silk.NET.OpenGL.GL gl;
		private ComputeShader shader;
		private uint counterBuffer;
		private bool available;
		private bool disposed;

		public bool Available => available;
		public bool UsingFallback => !available;

		public SinglePassDownsampler(BaseRenderer renderer)
		{
			this.renderer = renderer;
			gl = SilkGl.Context;
			if (gl == null)
			{
				Log("Silk.NET.OpenGL unavailable (" + SilkGl.InitError + "); using glGenerateMipmap fallback.");
				return;
			}
			if (renderer.Capabilities == null || !renderer.Capabilities.SupportsComputeShaders)
			{
				Log("GL 4.3 unavailable; using glGenerateMipmap fallback.");
				return;
			}
			try
			{
				Validate();
				available = true;
				Log("GL 4.3 compute path available.");
			}
			catch (Exception ex)
			{
				gl.GetError();
				Log("Compute validation failed: " + ex.Message + "; using glGenerateMipmap fallback.");
				ReleaseGpu();
			}
		}

		/// <summary>Throws if the compute path cannot run on this driver.</summary>
		private void Validate()
		{
			shader = new ComputeShader("post_spd");
			gl.GenBuffers(1, out counterBuffer);
			gl.BindBuffer(Silk.NET.OpenGL.BufferTargetARB.AtomicCounterBuffer, counterBuffer);
			unsafe
			{
				gl.BufferData(Silk.NET.OpenGL.BufferTargetARB.AtomicCounterBuffer, new UIntPtr(4), (void*)IntPtr.Zero, Silk.NET.OpenGL.BufferUsageARB.DynamicDraw);
			}
			gl.BindBuffer(Silk.NET.OpenGL.BufferTargetARB.AtomicCounterBuffer, 0);

			// 64x64 canary with storage for mips 1..6, so every imageStore has a destination.
			uint canary = gl.GenTexture();
			gl.ActiveTexture(Silk.NET.OpenGL.TextureUnit.Texture0);
			gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, canary);
			unsafe
			{
				gl.TexImage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, 0, Silk.NET.OpenGL.InternalFormat.Rgba8, 64, 64, 0,
					Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.UnsignedByte, (void*)IntPtr.Zero);
				for (int level = 1; level <= 6; level++)
				{
					int size = 64 >> level;
					gl.TexImage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, level, Silk.NET.OpenGL.InternalFormat.Rgba8, (uint)size, (uint)size, 0,
						Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.UnsignedByte, (void*)IntPtr.Zero);
				}
			}
			for (int level = 1; level <= MaxMipLevels; level++)
			{
				gl.BindImageTexture((uint)level, level <= 6 ? canary : 0, level <= 6 ? level : 0,
					false, 0, Silk.NET.OpenGL.BufferAccessARB.ReadWrite, Silk.NET.OpenGL.InternalFormat.Rgba8);
			}
			ResetCounter();
			TextureBinder.Bind(0, (int)canary);
			shader.Activate();
			shader.SetInt("uMipCount", 6);
			shader.SetInt("uNumGroups", 1);
			shader.Dispatch(1, 1, 1);
			gl.MemoryBarrier(ImageBarriers);
			ComputeShader.Deactivate();
			UnbindImages();

			Silk.NET.OpenGL.GLEnum error = gl.GetError();
			gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, 0);
			gl.DeleteTexture(canary);
			if ((int)error != 0)
			{
				throw new InvalidOperationException("Canary dispatch reported GL error " + error);
			}
		}

		private void ResetCounter()
		{
			uint zero = 0;
			gl.BindBuffer(Silk.NET.OpenGL.BufferTargetARB.AtomicCounterBuffer, counterBuffer);
			gl.BufferSubData(Silk.NET.OpenGL.BufferTargetARB.AtomicCounterBuffer, IntPtr.Zero, new UIntPtr(4), ref zero);
			gl.BindBufferBase(Silk.NET.OpenGL.BufferTargetARB.AtomicCounterBuffer, CounterUnit, counterBuffer);
			gl.BindBuffer(Silk.NET.OpenGL.BufferTargetARB.AtomicCounterBuffer, 0);
		}

		private void UnbindImages()
		{
			for (int level = 1; level <= MaxMipLevels; level++)
			{
				gl.BindImageTexture((uint)level, 0, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.ReadWrite, Silk.NET.OpenGL.InternalFormat.Rgba8);
			}
		}

		private static int MipLevelCount(int width, int height)
		{
			int max = Math.Max(width, height);
			int levels = 1;
			while (max > 1 && levels < MaxMipLevels)
			{
				max >>= 1;
				levels++;
			}
			return levels;
		}

		/// <summary>
		/// Generates the mip chain of an SDR RGBA8 target in one dispatch, or falls back to
		/// glGenerateMipmap. Targets smaller than one 64x64 tile or HDR targets always fall back.
		/// </summary>
		public void Downsample(RenderTarget target)
		{
			if (target == null || !target.Mipmaps || target.ColorTexture == 0)
			{
				return;
			}
			if (!available || target.Hdr || target.Width < 64 || target.Height < 64)
			{
				target.GenerateMipmaps();
				return;
			}
			try
			{
				int levels = MipLevelCount(target.Width, target.Height);
				int groupsX = (target.Width + 63) / 64;
				int groupsY = (target.Height + 63) / 64;
				ResetCounter();
				TextureBinder.Bind(0, target.ColorTexture);
				for (int level = 1; level < levels; level++)
				{
					gl.BindImageTexture((uint)level, (uint)target.ColorTexture, level, false, 0,
						Silk.NET.OpenGL.BufferAccessARB.ReadWrite, Silk.NET.OpenGL.InternalFormat.Rgba8);
				}
				shader.Activate();
				shader.SetInt("uMipCount", levels - 1);
				shader.SetInt("uNumGroups", groupsX * groupsY);
				shader.Dispatch(groupsX, groupsY, 1);
				gl.MemoryBarrier(ImageBarriers);
				ComputeShader.Deactivate();
				UnbindImages();

				Silk.NET.OpenGL.GLEnum error = gl.GetError();
				if ((int)error != 0)
				{
					throw new InvalidOperationException("Downsample dispatch reported GL error " + error);
				}
			}
			catch (Exception ex)
			{
				Log("Compute downsample failed, reverting to GL 4.1: " + ex.Message);
				UnbindImages();
				ReleaseGpu();
				available = false;
				target.GenerateMipmaps();
			}
		}

		private void ReleaseGpu()
		{
			shader?.Dispose();
			shader = null;
			if (counterBuffer != 0)
			{
				gl.DeleteBuffers(1, ref counterBuffer);
				counterBuffer = 0;
			}
		}

		private void Log(string message)
		{
			renderer.fileSystem?.AppendToLogFile("[SPD] " + message);
		}

		public void Dispose()
		{
			if (!disposed)
			{
				ReleaseGpu();
				disposed = true;
				GC.SuppressFinalize(this);
			}
		}
	}
}


