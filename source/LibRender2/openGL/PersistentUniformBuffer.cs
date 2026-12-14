using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using LibRender2.SilkNet;
using OpenBveApi.Objects;
using Silk.NET.Maths;
using Silk.NET.OpenGL;

namespace LibRender2
{
	/// <summary>
	/// Uniform buffer mapped once on GL 4.4+. Three rotating regions with fences keep the CPU
	/// from overwriting data the GPU is still reading. GL 4.1 uses BufferData/BufferSubData.
	/// </summary>
	/// <remarks>
	/// Migrated to Silk.NET.OpenGL (Phase 1, Option B): Silk-enum signatures and bodies via
	/// <see cref="SilkGl.Context"/> (no-op when unavailable, except that uploads still
	/// validate sizes first so programming errors surface the same way). Handles stay
	/// <c>int</c> storage so <see cref="UniformBufferStore"/> registry keys are unchanged.
	/// Matrix uploads take Silk matrices; <see cref="UniformBufferStore"/> converts from
	/// the OpenBveApi double matrices with the same 1:1 row mapping the old OpenTK
	/// staging array used.
	/// </remarks>
	public sealed class PersistentUniformBuffer : IDisposable
	{
		private const int RegionCount = 3;

		private readonly BufferTargetARB target;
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

		internal PersistentUniformBuffer(GlCapabilities capabilities, int capacityBytes, BufferTargetARB target, bool allowPersistent = true)
		{
			this.target = target;
			Capacity = Math.Max(1, capacityBytes);
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			int count = allowPersistent && capabilities != null && capabilities.SupportsPersistentMapping ? RegionCount : 1;
			bool named = BufferSupport.DirectStateAccess;
			bool ok = true;

			if (count == RegionCount)
			{
				BufferStorageMask storageFlags = BufferStorageMask.MapWriteBit | BufferStorageMask.MapPersistentBit |
					BufferStorageMask.MapCoherentBit | BufferStorageMask.DynamicStorageBit;
				MapBufferAccessMask access = MapBufferAccessMask.MapWriteBit | MapBufferAccessMask.MapPersistentBit | MapBufferAccessMask.MapCoherentBit;
				for (int i = 0; i < count; i++)
				{
					handles[i] = (int)gl.GenBuffer();
					// AMD's compatibility driver rejects DSA storage on a fresh buffer name
					// until it has been bound once, just as it does for texture storage.
					gl.BindBuffer(target, (uint)handles[i]);
					unsafe
					{
						if (named)
						{
							gl.NamedBufferStorage((uint)handles[i], (UIntPtr)Capacity, (void*)IntPtr.Zero, storageFlags);
							mapped[i] = (IntPtr)gl.MapNamedBufferRange((uint)handles[i], IntPtr.Zero, (UIntPtr)Capacity, access);
						}
						else
						{
							gl.BufferStorage((BufferStorageTarget)(int)target, (UIntPtr)Capacity, (void*)IntPtr.Zero, storageFlags);
							mapped[i] = (IntPtr)gl.MapBufferRange(target, IntPtr.Zero, (UIntPtr)Capacity, access);
						}
					}
					gl.BindBuffer(target, 0);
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
							gl.DeleteBuffer((uint)handles[i]);
							handles[i] = 0;
						}
					}
					count = 1;
				}
				for (int i = 0; i < count; i++)
				{
					if (handles[i] == 0)
					{
						handles[i] = (int)gl.GenBuffer();
					}
					gl.BindBuffer(target, (uint)handles[i]);
					unsafe
					{
						if (named)
						{
							gl.NamedBufferData((uint)handles[i], (UIntPtr)Capacity, (void*)IntPtr.Zero, BufferUsageARB.DynamicDraw);
						}
						else
						{
							gl.BufferData(target, (UIntPtr)Capacity, (void*)IntPtr.Zero, BufferUsageARB.DynamicDraw);
						}
					}
					gl.BindBuffer(target, 0);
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
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.BindBuffer(target, (uint)handles[current]);
			}
		}

		/// <summary>Rotates regions, waiting on the fence guarding the one about to be reused</summary>
		private void Rotate()
		{
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			int previous = current;
			current = (current + 1) % RegionCount;
			if (fences[current] != IntPtr.Zero)
			{
				Wait(fences[current]);
				gl.DeleteSync(fences[current]);
				fences[current] = IntPtr.Zero;
			}
			if (written[previous] && fences[previous] == IntPtr.Zero)
			{
				fences[previous] = gl.FenceSync(SyncCondition.SyncGpuCommandsComplete, SyncBehaviorFlags.None);
			}
			written[current] = true;
		}

		private static void Wait(IntPtr sync)
		{
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			// This runs once per upload, not once per frame: a route with many animated
			// objects uploads a matrix buffer in both the colour and shadow passes, so a
			// blocking glClientWaitSync with SyncFlushCommandsBit flushes and stalls the
			// whole command stream dozens of times per frame and drops the frame rate
			// into the 40s. The region being reused was written three uploads ago and the
			// fences are created after interleaved draws, so it is normally already
			// signaled. Poll without flushing first; only take the blocking path when
			// the GPU genuinely has not finished reading that region yet.
			GLEnum status = gl.ClientWaitSync(sync, (SyncObjectMask)0, 0);
			if (status == GLEnum.AlreadySignaled || status == GLEnum.ConditionSatisfied ||
			    status == GLEnum.WaitFailed)
			{
				return;
			}
			gl.ClientWaitSync(sync, SyncObjectMask.SyncFlushCommandsBit, 1000000);
		}

		internal unsafe void Upload(Matrix4X4<float>[] matrices)
		{
			Upload(matrices, matrices?.Length ?? 0);
		}

		/// <summary>
		/// Uploads the first <paramref name="count"/> matrices of a larger scratch array.
		/// Lets the animated-object path reuse one buffer instead of allocating an array per object.
		/// </summary>
		internal unsafe void Upload(Matrix4X4<float>[] matrices, int count)
		{
			if (matrices == null || count <= 0)
			{
				return;
			}
			int bytes = count * Marshal.SizeOf(typeof(Matrix4X4<float>));
			if (bytes > Capacity)
			{
				throw new InvalidOperationException("Animation matrix buffer is too small.");
			}
			// GCHandle pin instead of fixed(Matrix4X4<float>*): C# 7.3 rejects pointers to
			// constructed unmanaged types.
			GCHandle pinHandle = GCHandle.Alloc(matrices, GCHandleType.Pinned);
			try
			{
				void* pin = (void*)pinHandle.AddrOfPinnedObject();
				if (persistent)
				{
					Rotate();
					System.Buffer.MemoryCopy(pin, (void*)mapped[current], bytes, bytes);
					return;
				}
				GL gl = SilkGl.Context;
				if (gl == null)
				{
					return;
				}
				if (BufferSupport.DirectStateAccess)
				{
					gl.NamedBufferSubData((uint)Handle, IntPtr.Zero, (UIntPtr)bytes, pin);
				}
				else
				{
					gl.BindBuffer(target, (uint)Handle);
					gl.BufferSubData(target, IntPtr.Zero, (UIntPtr)bytes, pin);
					gl.BindBuffer(target, 0);
				}
			}
			finally
			{
				pinHandle.Free();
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
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			fixed (float* pin = values)
			{
				if (BufferSupport.DirectStateAccess)
				{
					gl.NamedBufferSubData((uint)Handle, IntPtr.Zero, (UIntPtr)bytes, pin);
				}
				else
				{
					gl.BindBuffer(target, (uint)Handle);
					gl.BufferSubData(target, IntPtr.Zero, (UIntPtr)bytes, pin);
					gl.BindBuffer(target, 0);
				}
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
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			fixed (uint* pin = values)
			{
				if (BufferSupport.DirectStateAccess)
				{
					gl.NamedBufferSubData((uint)Handle, IntPtr.Zero, (UIntPtr)bytes, pin);
				}
				else
				{
					gl.BindBuffer(target, (uint)Handle);
					gl.BufferSubData(target, IntPtr.Zero, (UIntPtr)bytes, pin);
					gl.BindBuffer(target, 0);
				}
			}
		}

		public void Dispose()
		{
			if (!disposed)
			{
				GL gl = SilkGl.Context;
				for (int i = 0; i < RegionCount; i++)
				{
					if (fences[i] != IntPtr.Zero)
					{
						if (gl != null)
						{
							gl.DeleteSync(fences[i]);
						}
						fences[i] = IntPtr.Zero;
					}
					if (handles[i] == 0)
					{
						continue;
					}
					if (gl == null)
					{
						continue;
					}
					if (persistent && mapped[i] != IntPtr.Zero)
					{
						gl.BindBuffer(target, (uint)handles[i]);
						gl.UnmapBuffer(target);
						gl.BindBuffer(target, 0);
					}
					gl.DeleteBuffer((uint)handles[i]);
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
		private static Matrix4X4<float>[] scratch = new Matrix4X4<float>[64];

		public static void Upload(BaseRenderer renderer, ObjectState state, Matrix4X4<float>[] matrices)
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
				scratch = new Matrix4X4<float>[Math.Max(source.Length, scratch.Length * 2)];
			}
			for (int i = 0; i < source.Length; i++)
			{
				scratch[i] = SilkMathConversions.ToSilk(source[i]);
			}
			Upload(renderer, state, scratch, source.Length);
		}

		private static void Upload(BaseRenderer renderer, ObjectState state, Matrix4X4<float>[] matrices, int count)
		{
			int bytes = count * Marshal.SizeOf(typeof(Matrix4X4<float>));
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
				buffer = new PersistentUniformBuffer(renderer.Capabilities, bytes, BufferTargetARB.UniformBuffer);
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
