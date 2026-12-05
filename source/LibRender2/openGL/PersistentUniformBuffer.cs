using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using OpenBveApi.Objects;
using OpenTK;
using OpenTK.Graphics.OpenGL;

namespace LibRender2
{
	/// <summary>
	/// Uniform buffer mapped once on GL 4.4+. Three rotating regions with fences keep the CPU
	/// from overwriting data the GPU is still reading. GL 4.1 uses BufferData/BufferSubData.
	/// </summary>
	public sealed class PersistentUniformBuffer : IDisposable
	{
		private const int RegionCount = 3;

		private readonly BufferTarget target;
		private readonly int[] handles = new int[RegionCount];
		private readonly IntPtr[] mapped = new IntPtr[RegionCount];
		private readonly IntPtr[] fences = new IntPtr[RegionCount];
		private readonly bool[] written = new bool[RegionCount];
		private int current;
		private bool persistent;
		private bool disposed;

		/// <summary>Stable buffer identity (first region) for registry keys</summary>
		public int Handle
		{
			get { return handles[0]; }
		}

		public int Capacity { get; private set; }

		internal PersistentUniformBuffer(GlCapabilities capabilities, int capacityBytes, BufferTarget target, bool allowPersistent = true)
		{
			this.target = target;
			Capacity = Math.Max(1, capacityBytes);
			int count = allowPersistent && capabilities != null && capabilities.SupportsPersistentMapping ? RegionCount : 1;
			bool named = BufferSupport.DirectStateAccess;
			bool ok = true;

			if (count == RegionCount)
			{
				BufferStorageFlags storageFlags = BufferStorageFlags.MapWriteBit | BufferStorageFlags.MapPersistentBit |
					BufferStorageFlags.MapCoherentBit | BufferStorageFlags.DynamicStorageBit;
				BufferAccessMask access = BufferAccessMask.MapWriteBit | BufferAccessMask.MapPersistentBit | BufferAccessMask.MapCoherentBit;
				for (int i = 0; i < count; i++)
				{
					handles[i] = GL.GenBuffer();
					// AMD's compatibility driver rejects DSA storage on a fresh buffer name
					// until it has been bound once, just as it does for texture storage.
					GL.BindBuffer(target, handles[i]);
					if (named)
					{
						GL.NamedBufferStorage(handles[i], Capacity, IntPtr.Zero, storageFlags);
						mapped[i] = GL.MapNamedBufferRange(handles[i], IntPtr.Zero, Capacity, access);
					}
					else
					{
						GL.BufferStorage(target, Capacity, IntPtr.Zero, storageFlags);
						mapped[i] = GL.MapBufferRange(target, IntPtr.Zero, Capacity, access);
					}
					GL.BindBuffer(target, 0);
					if (mapped[i] == IntPtr.Zero)
					{
						ok = false;
						break;
					}
				}
				if (ok)
				{
					persistent = true;
				}
			}

			if (!persistent)
			{
				if (count == RegionCount)
				{
					for (int i = 0; i < count; i++)
					{
						if (handles[i] != 0)
						{
							GL.DeleteBuffer(handles[i]);
							handles[i] = 0;
						}
					}
					count = 1;
				}
				for (int i = 0; i < count; i++)
				{
					if (handles[i] == 0)
					{
						handles[i] = GL.GenBuffer();
					}
					GL.BindBuffer(target, handles[i]);
					if (named)
					{
						GL.NamedBufferData(handles[i], Capacity, IntPtr.Zero, BufferUsageHint.DynamicDraw);
					}
					else
					{
						GL.BufferData(target, Capacity, IntPtr.Zero, BufferUsageHint.DynamicDraw);
					}
					GL.BindBuffer(target, 0);
				}
			}
		}

		/// <summary>Binds the active region to a uniform buffer binding point</summary>
		public void Bind(int bindingPoint)
		{
			GlCore.BindBufferBase(target, bindingPoint, handles[current]);
		}

		/// <summary>Binds the active region to its buffer target (used for indirect draws)</summary>
		public void BindRaw()
		{
			GL.BindBuffer(target, handles[current]);
		}

		/// <summary>Rotates regions, waiting on the fence guarding the one about to be reused</summary>
		private void Rotate()
		{
			int previous = current;
			current = (current + 1) % RegionCount;
			if (fences[current] != IntPtr.Zero)
			{
				Wait(fences[current]);
				GL.DeleteSync(fences[current]);
				fences[current] = IntPtr.Zero;
			}
			if (written[previous] && fences[previous] == IntPtr.Zero)
			{
				fences[previous] = GL.FenceSync(SyncCondition.SyncGpuCommandsComplete, WaitSyncFlags.None);
			}
			written[current] = true;
		}

		private static void Wait(IntPtr sync)
		{
			// This runs once per upload, not once per frame: a route with many animated
			// objects uploads a matrix buffer in both the colour and shadow passes, so a
			// blocking glClientWaitSync with SyncFlushCommandsBit flushes and stalls the
			// whole command stream dozens of times per frame and drops the frame rate
			// into the 40s. The region being reused was written three uploads ago and the
			// fences are created after interleaved draws, so it is normally already
			// signaled. Poll without flushing first; only take the blocking path when
			// the GPU genuinely has not finished reading that region yet.
			WaitSyncStatus status = GL.ClientWaitSync(sync, ClientWaitSyncFlags.None, 0);
			if (status == WaitSyncStatus.AlreadySignaled || status == WaitSyncStatus.ConditionSatisfied ||
			    status == WaitSyncStatus.WaitFailed)
			{
				return;
			}
			GL.ClientWaitSync(sync, ClientWaitSyncFlags.SyncFlushCommandsBit, 1000000);
		}

		internal unsafe void Upload(Matrix4[] matrices)
		{
			Upload(matrices, matrices?.Length ?? 0);
		}

		/// <summary>
		/// Uploads the first <paramref name="count"/> matrices of a larger scratch array.
		/// Lets the animated-object path reuse one buffer instead of allocating an array per object.
		/// </summary>
		internal unsafe void Upload(Matrix4[] matrices, int count)
		{
			if (matrices == null || count <= 0)
			{
				return;
			}
			int bytes = count * Marshal.SizeOf(typeof(Matrix4));
			if (bytes > Capacity)
			{
				throw new InvalidOperationException("Animation matrix buffer is too small.");
			}
			if (persistent)
			{
				Rotate();
				fixed (Matrix4* source = matrices)
				{
					System.Buffer.MemoryCopy(source, (void*)mapped[current], bytes, bytes);
				}
				return;
			}
			if (BufferSupport.DirectStateAccess)
			{
				GL.NamedBufferSubData(Handle, IntPtr.Zero, bytes, matrices);
			}
			else
			{
				GL.BindBuffer(target, Handle);
				GL.BufferSubData(target, IntPtr.Zero, bytes, matrices);
				GL.BindBuffer(target, 0);
			}
		}

		/// <summary>Uploads raw floats, used by the PBR material block (one memcpy on GL 4.4+).</summary>
		public unsafe void Upload(float[] values)
		{
			if (values == null || values.Length == 0)
			{
				return;
			}
			int bytes = values.Length * sizeof(float);
			if (bytes > Capacity)
			{
				throw new InvalidOperationException("Uniform buffer is too small for the supplied data.");
			}
			if (persistent)
			{
				Rotate();
				fixed (float* source = values)
				{
					System.Buffer.MemoryCopy(source, (void*)mapped[current], bytes, bytes);
				}
				return;
			}
			if (BufferSupport.DirectStateAccess)
			{
				GL.NamedBufferSubData(Handle, IntPtr.Zero, bytes, values);
			}
			else
			{
				GL.BindBuffer(target, Handle);
				GL.BufferSubData(target, IntPtr.Zero, bytes, values);
				GL.BindBuffer(target, 0);
			}
		}

		/// <summary>Uploads unsigned integers, used by the froxel light-list blocks.</summary>
		public unsafe void Upload(uint[] values)
		{
			if (values == null || values.Length == 0)
			{
				return;
			}
			int bytes = values.Length * sizeof(uint);
			if (bytes > Capacity)
			{
				throw new InvalidOperationException("Uniform buffer is too small for the supplied data.");
			}
			if (persistent)
			{
				Rotate();
				fixed (uint* source = values)
				{
					System.Buffer.MemoryCopy(source, (void*)mapped[current], bytes, bytes);
				}
				return;
			}
			if (BufferSupport.DirectStateAccess)
			{
				GL.NamedBufferSubData(Handle, IntPtr.Zero, bytes, values);
			}
			else
			{
				GL.BindBuffer(target, Handle);
				GL.BufferSubData(target, IntPtr.Zero, bytes, values);
				GL.BindBuffer(target, 0);
			}
		}

		public void Dispose()
		{
			if (!disposed)
			{
				for (int i = 0; i < RegionCount; i++)
				{
					if (fences[i] != IntPtr.Zero)
					{
						GL.DeleteSync(fences[i]);
						fences[i] = IntPtr.Zero;
					}
					if (handles[i] == 0)
					{
						continue;
					}
					if (persistent && mapped[i] != IntPtr.Zero)
					{
						GL.BindBuffer(target, handles[i]);
						GL.UnmapBuffer(target);
						GL.BindBuffer(target, 0);
					}
					GL.DeleteBuffer(handles[i]);
					handles[i] = 0;
				}
				disposed = true;
				GC.SuppressFinalize(this);
			}
		}
	}

	/// <summary>Keeps one buffer per animation matrix handle (shared by both shader passes).</summary>
	public static class UniformBufferStore
	{
		private static readonly Dictionary<int, PersistentUniformBuffer> buffers = new Dictionary<int, PersistentUniformBuffer>();

		/// <summary>
		/// Reused staging array for animated-object matrices. The shadow pass runs once per
		/// cascade and the main pass once more, so a per-object array here is pure GC churn
		/// on animated routes. Uploads happen on the render thread only.
		/// </summary>
		private static Matrix4[] scratch = new Matrix4[64];

		public static void Upload(BaseRenderer renderer, ObjectState state, Matrix4[] matrices)
		{
			Upload(renderer, state, matrices, matrices?.Length ?? 0);
		}

		/// <summary>
		/// Uploads an object's animation matrices straight from the double-precision source,
		/// reusing a shared staging array instead of allocating one per object per pass.
		/// </summary>
		public static void Upload(BaseRenderer renderer, ObjectState state, OpenBveApi.Math.Matrix4D[] source)
		{
			if (source == null || source.Length == 0)
			{
				return;
			}
			if (scratch.Length < source.Length)
			{
				scratch = new Matrix4[Math.Max(source.Length, scratch.Length * 2)];
			}
			for (int i = 0; i < source.Length; i++)
			{
				OpenBveApi.Math.Matrix4D mat = source[i];
				scratch[i] = new Matrix4(
					(float)mat.Row0.X, (float)mat.Row0.Y, (float)mat.Row0.Z, (float)mat.Row0.W,
					(float)mat.Row1.X, (float)mat.Row1.Y, (float)mat.Row1.Z, (float)mat.Row1.W,
					(float)mat.Row2.X, (float)mat.Row2.Y, (float)mat.Row2.Z, (float)mat.Row2.W,
					(float)mat.Row3.X, (float)mat.Row3.Y, (float)mat.Row3.Z, (float)mat.Row3.W);
			}
			Upload(renderer, state, scratch, source.Length);
		}

		private static void Upload(BaseRenderer renderer, ObjectState state, Matrix4[] matrices, int count)
		{
			int bytes = count * Marshal.SizeOf(typeof(Matrix4));
			PersistentUniformBuffer buffer = null;
			if (state.MatrixBufferIndex == 0 || !buffers.TryGetValue(state.MatrixBufferIndex, out buffer) || buffer.Capacity < bytes)
			{
				if (buffer != null)
				{
					buffers.Remove(state.MatrixBufferIndex);
					buffer.Dispose();
				}
				// Keep the AZDO persistent-map path: one memcpy per animated object instead
				// of a synchronous BufferSubData that stalls the command stream. Wait() is
				// already poll-first (see 446cce91e), so fence rotation does not flush here.
				buffer = new PersistentUniformBuffer(renderer.Capabilities, bytes, BufferTarget.UniformBuffer);
				state.MatrixBufferIndex = buffer.Handle;
				buffers[buffer.Handle] = buffer;
			}
			buffer.Upload(matrices, count);
		}

		/// <summary>Binds a registered buffer's active region to a binding point</summary>
		public static void Bind(int bindingPoint, int handle)
		{
			PersistentUniformBuffer buffer;
			if (buffers.TryGetValue(handle, out buffer))
			{
				buffer.Bind(bindingPoint);
			}
		}

		public static void DisposeAll()
		{
			foreach (PersistentUniformBuffer buffer in buffers.Values)
			{
				buffer.Dispose();
			}
			buffers.Clear();
		}
	}
}
