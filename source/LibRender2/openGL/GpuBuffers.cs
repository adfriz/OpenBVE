using System;
using System.Runtime.InteropServices;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;

namespace LibRender2
{
	/// <summary>
	/// GL 4.3+ shader storage buffer. Replaces the UBO fallback for CPU-free culling, compaction
	/// and visibility-buffer work. The renderer still runs on GL 4.1 when this class is not used.
	/// </summary>
	/// <remarks>
	/// Migrated to Silk.NET.OpenGL (Phase 1, Option B). Construction throws when the Silk
	/// binding is unavailable, matching the existing capability-failure behaviour; uploads
	/// and reads then assume the binding that construction required.
	/// </remarks>
	public sealed class ShaderStorageBuffer : IDisposable
	{
		private readonly BufferTargetARB target = BufferTargetARB.ShaderStorageBuffer;
		private readonly int handle;
		private readonly bool persistent;
		private IntPtr mapped;
		private bool disposed;

		public int Handle { get { return handle; } }
		public int Capacity { get; private set; }
		public bool IsPersistent { get { return persistent; } }

		public ShaderStorageBuffer(GlCapabilities capabilities, int capacityBytes, bool allowPersistent = true)
		{
			if (capabilities == null || !capabilities.SupportsShaderStorageBuffers)
			{
				throw new InvalidOperationException("Shader storage buffers require OpenGL 4.3.");
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				throw new InvalidOperationException("Silk.NET.OpenGL unavailable - cannot create shader storage buffers");
			}
			Capacity = Math.Max(4, capacityBytes);
			handle = (int)gl.GenBuffer();
			gl.BindBuffer(target, (uint)handle);

			bool canPersist = allowPersistent && capabilities.SupportsPersistentMapping;
			if (canPersist)
			{
				BufferStorageMask flags = BufferStorageMask.MapReadBit | BufferStorageMask.MapWriteBit |
					BufferStorageMask.MapPersistentBit | BufferStorageMask.MapCoherentBit |
					BufferStorageMask.DynamicStorageBit;
				MapBufferAccessMask access = MapBufferAccessMask.MapReadBit | MapBufferAccessMask.MapWriteBit |
					MapBufferAccessMask.MapPersistentBit | MapBufferAccessMask.MapCoherentBit;
				unsafe
				{
					if (BufferSupport.DirectStateAccess)
					{
						gl.NamedBufferStorage((uint)handle, (UIntPtr)Capacity, (void*)IntPtr.Zero, flags);
						mapped = (IntPtr)gl.MapNamedBufferRange((uint)handle, IntPtr.Zero, (UIntPtr)Capacity, access);
					}
					else
					{
						gl.BufferStorage((BufferStorageTarget)(int)target, (UIntPtr)Capacity, (void*)IntPtr.Zero, flags);
						mapped = (IntPtr)gl.MapBufferRange(target, IntPtr.Zero, (UIntPtr)Capacity, access);
					}
				}
			}
			if (mapped == IntPtr.Zero)
			{
				// GL 4.3 without buffer storage, or the driver refused the persistent map.
				unsafe
				{
					gl.BufferData(target, (UIntPtr)Capacity, (void*)IntPtr.Zero, BufferUsageARB.DynamicDraw);
				}
			}
			else
			{
				persistent = true;
			}
			gl.BindBuffer(target, 0);
		}

		public void BindBase(int bindingPoint)
		{
			GlCore.BindBufferBase(target, bindingPoint, handle);
		}

		public void BindRange(int bindingPoint, int offset, int size)
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.BindBufferRange((GLEnum)(int)target, (uint)bindingPoint, (uint)handle, (IntPtr)offset, (UIntPtr)size);
			}
		}

		public unsafe void Upload<T>(T[] data) where T : struct
		{
			if (data == null || data.Length == 0)
			{
				return;
			}
			int bytes = data.Length * Marshal.SizeOf(typeof(T));
			if (bytes > Capacity)
			{
				throw new InvalidOperationException("Shader storage buffer is too small for the supplied data.");
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			GCHandle pin = GCHandle.Alloc(data, GCHandleType.Pinned);
			try
			{
				IntPtr source = pin.AddrOfPinnedObject();
				if (persistent)
				{
					System.Buffer.MemoryCopy(source.ToPointer(), mapped.ToPointer(), bytes, bytes);
				}
				else if (BufferSupport.DirectStateAccess)
				{
					gl.NamedBufferSubData((uint)handle, IntPtr.Zero, (UIntPtr)bytes, (void*)source);
				}
				else
				{
					gl.BindBuffer(target, (uint)handle);
					gl.BufferSubData(target, IntPtr.Zero, (UIntPtr)bytes, (void*)source);
					gl.BindBuffer(target, 0);
				}
			}
			finally
			{
				pin.Free();
			}
		}

		public unsafe void Read<T>(T[] data) where T : struct
		{
			if (data == null || data.Length == 0)
			{
				return;
			}
			int bytes = data.Length * Marshal.SizeOf(typeof(T));
			if (bytes > Capacity)
			{
				throw new InvalidOperationException("Shader storage buffer is too small for the requested read.");
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			GCHandle pin = GCHandle.Alloc(data, GCHandleType.Pinned);
			try
			{
				IntPtr destination = pin.AddrOfPinnedObject();
				if (persistent)
				{
					System.Buffer.MemoryCopy(mapped.ToPointer(), destination.ToPointer(), bytes, bytes);
				}
				else if (BufferSupport.DirectStateAccess)
				{
					gl.GetNamedBufferSubData((uint)handle, IntPtr.Zero, (UIntPtr)bytes, (void*)destination);
				}
				else
				{
					gl.BindBuffer(target, (uint)handle);
					gl.GetBufferSubData(target, IntPtr.Zero, (UIntPtr)bytes, (void*)destination);
					gl.BindBuffer(target, 0);
				}
			}
			finally
			{
				pin.Free();
			}
		}

		public void Zero()
		{
			byte[] zeros = new byte[Capacity];
			Upload(zeros);
		}

		public void Dispose()
		{
			if (disposed)
			{
				return;
			}
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				if (persistent && mapped != IntPtr.Zero)
				{
					if (BufferSupport.DirectStateAccess)
					{
						gl.UnmapNamedBuffer((uint)handle);
					}
					else
					{
						gl.BindBuffer(target, (uint)handle);
						gl.UnmapBuffer(target);
						gl.BindBuffer(target, 0);
					}
					mapped = IntPtr.Zero;
				}
				if (handle != 0)
				{
					gl.DeleteBuffer((uint)handle);
				}
			}
			disposed = true;
			GC.SuppressFinalize(this);
		}
	}

	/// <summary>GL 4.3 atomic counter buffer used by compute compaction and statistics passes.</summary>
	public sealed class AtomicCounterBuffer : IDisposable
	{
		private readonly BufferTargetARB target = BufferTargetARB.AtomicCounterBuffer;
		private readonly int handle;
		private readonly int count;
		private bool disposed;

		public int Handle { get { return handle; } }
		public int Count { get { return count; } }

		public AtomicCounterBuffer(GlCapabilities capabilities, int counterCount)
		{
			if (capabilities == null || !capabilities.SupportsAtomicCounters)
			{
				throw new InvalidOperationException("Atomic counters require OpenGL 4.3.");
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				throw new InvalidOperationException("Silk.NET.OpenGL unavailable - cannot create atomic counter buffers");
			}
			count = Math.Max(1, counterCount);
			handle = (int)gl.GenBuffer();
			gl.BindBuffer(target, (uint)handle);
			unsafe
			{
				gl.BufferData(target, (UIntPtr)(count * sizeof(uint)), (void*)IntPtr.Zero, BufferUsageARB.DynamicDraw);
			}
			gl.BindBuffer(target, 0);
			Reset();
		}

		public void BindBase(int bindingPoint)
		{
			GlCore.BindBufferBase(target, bindingPoint, handle);
		}

		public void Reset()
		{
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			uint[] zeros = new uint[count];
			gl.BindBuffer(target, (uint)handle);
			unsafe
			{
				fixed (uint* pin = zeros)
				{
					gl.BufferSubData(target, IntPtr.Zero, (UIntPtr)(zeros.Length * sizeof(uint)), pin);
				}
			}
			gl.BindBuffer(target, 0);
		}

		public uint[] Read()
		{
			uint[] values = new uint[count];
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.BindBuffer(target, (uint)handle);
				unsafe
				{
					fixed (uint* pin = values)
					{
						gl.GetBufferSubData(target, IntPtr.Zero, (UIntPtr)(values.Length * sizeof(uint)), pin);
					}
				}
				gl.BindBuffer(target, 0);
			}
			return values;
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
				gl.DeleteBuffer((uint)handle);
			}
			disposed = true;
			GC.SuppressFinalize(this);
		}
	}

	/// <summary>
	/// GPU-generated indirect command storage. Draws use GL_DRAW_INDIRECT_BUFFER; compute
	/// dispatches use GL_DISPATCH_INDIRECT_BUFFER.
	/// </summary>
	public sealed class IndirectCommandBuffer : IDisposable
	{
		private readonly int handle;
		private readonly BufferTargetARB target;
		private readonly GlCapabilities capabilities;
		private bool disposed;

		public int Handle { get { return handle; } }
		public BufferTargetARB Target { get { return target; } }

		public IndirectCommandBuffer(GlCapabilities capabilities, int capacityBytes, bool forComputeDispatch = false)
		{
			if (capabilities == null || !capabilities.SupportsIndirectDraw)
			{
				throw new InvalidOperationException("Indirect commands require OpenGL 4.0.");
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				throw new InvalidOperationException("Silk.NET.OpenGL unavailable - cannot create indirect command buffers");
			}
			this.capabilities = capabilities;
			target = forComputeDispatch ? BufferTargetARB.DispatchIndirectBuffer : BufferTargetARB.DrawIndirectBuffer;
			handle = (int)gl.GenBuffer();
			gl.BindBuffer(target, (uint)handle);
			unsafe
			{
				gl.BufferData(target, (UIntPtr)Math.Max(4, capacityBytes), (void*)IntPtr.Zero, BufferUsageARB.DynamicDraw);
			}
			gl.BindBuffer(target, 0);
		}

		public void Upload(uint[] commands)
		{
			if (commands == null || commands.Length == 0)
			{
				return;
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			gl.BindBuffer(target, (uint)handle);
			unsafe
			{
				fixed (uint* pin = commands)
				{
					gl.BufferSubData(target, IntPtr.Zero, (UIntPtr)(commands.Length * sizeof(uint)), pin);
				}
			}
			gl.BindBuffer(target, 0);
		}

		public void Bind()
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.BindBuffer(target, (uint)handle);
			}
		}

		/// <summary>Executes one indexed draw command written by the GPU.</summary>
		public void DrawElementsIndirect(PrimitiveType mode, DrawElementsType indexType)
		{
			if (target != BufferTargetARB.DrawIndirectBuffer)
			{
				throw new InvalidOperationException("This buffer is bound to dispatch-indirect commands.");
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			Bind();
			unsafe
			{
				gl.DrawElementsIndirect(mode, indexType, (void*)IntPtr.Zero);
			}
		}

		/// <summary>Executes a compute dispatch whose group counts were written by the GPU.</summary>
		public void DispatchComputeIndirect(long offsetBytes = 0)
		{
			if (target != BufferTargetARB.DispatchIndirectBuffer)
			{
				throw new InvalidOperationException("This buffer is bound to draw-indirect commands.");
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			Bind();
			gl.DispatchComputeIndirect((IntPtr)offsetBytes);
		}

		/// <summary>
		/// GL 4.6 indirect-count multi-draw. The count lives in a GPU buffer, so the CPU never
		/// has to read back the number of surviving clusters.
		/// </summary>
		public void MultiDrawElementsIndirectCount(PrimitiveType mode, DrawElementsType indexType,
			int countBuffer, int countBufferOffset, int maxCount, int stride)
		{
			if (!capabilities.SupportsIndirectParameters)
			{
				throw new InvalidOperationException("Indirect-count multi-draw requires OpenGL 4.6.");
			}
			if (target != BufferTargetARB.DrawIndirectBuffer)
			{
				throw new InvalidOperationException("This buffer is bound to dispatch-indirect commands.");
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			gl.BindBuffer(BufferTargetARB.ParameterBuffer, (uint)countBuffer);
			Bind();
			unsafe
			{
				gl.MultiDrawElementsIndirectCount(mode, indexType, (void*)IntPtr.Zero,
					(IntPtr)countBufferOffset, (uint)maxCount, (uint)stride);
			}
			gl.BindBuffer(BufferTargetARB.ParameterBuffer, 0);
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
				gl.DeleteBuffer((uint)handle);
			}
			disposed = true;
			GC.SuppressFinalize(this);
		}
	}
}
