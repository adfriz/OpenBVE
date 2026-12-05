using System;
using System.Runtime.InteropServices;
using OpenTK.Graphics.OpenGL;

namespace LibRender2
{
	/// <summary>
	/// GL 4.3+ shader storage buffer. Replaces the UBO fallback for CPU-free culling, compaction
	/// and visibility-buffer work. The renderer still runs on GL 4.1 when this class is not used.
	/// </summary>
	public sealed class ShaderStorageBuffer : IDisposable
	{
		private readonly BufferTarget target = BufferTarget.ShaderStorageBuffer;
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
			Capacity = Math.Max(4, capacityBytes);
			handle = GL.GenBuffer();
			GL.BindBuffer(target, handle);

			bool canPersist = allowPersistent && capabilities.SupportsPersistentMapping;
			if (canPersist)
			{
				BufferStorageFlags flags = BufferStorageFlags.MapReadBit | BufferStorageFlags.MapWriteBit |
					BufferStorageFlags.MapPersistentBit | BufferStorageFlags.MapCoherentBit |
					BufferStorageFlags.DynamicStorageBit;
				BufferAccessMask access = BufferAccessMask.MapReadBit | BufferAccessMask.MapWriteBit |
					BufferAccessMask.MapPersistentBit | BufferAccessMask.MapCoherentBit;
				if (BufferSupport.DirectStateAccess)
				{
					GL.NamedBufferStorage(handle, Capacity, IntPtr.Zero, flags);
					mapped = GL.MapNamedBufferRange(handle, IntPtr.Zero, Capacity, access);
				}
				else
				{
					GL.BufferStorage(target, Capacity, IntPtr.Zero, flags);
					mapped = GL.MapBufferRange(target, IntPtr.Zero, Capacity, access);
				}
			}
			if (mapped == IntPtr.Zero)
			{
				// GL 4.3 without buffer storage, or the driver refused the persistent map.
				GL.BufferData(target, Capacity, IntPtr.Zero, BufferUsageHint.DynamicDraw);
			}
			else
			{
				persistent = true;
			}
			GL.BindBuffer(target, 0);
		}

		public void BindBase(int bindingPoint)
		{
			GlCore.BindBufferBase(target, bindingPoint, handle);
		}

		public void BindRange(int bindingPoint, int offset, int size)
		{
			GL.BindBufferRange((BufferRangeTarget)(int)target, bindingPoint, handle, new IntPtr(offset), size);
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
					GL.NamedBufferSubData(handle, IntPtr.Zero, bytes, source);
				}
				else
				{
					GL.BindBuffer(target, handle);
					GL.BufferSubData(target, IntPtr.Zero, bytes, source);
					GL.BindBuffer(target, 0);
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
					GL.GetNamedBufferSubData(handle, IntPtr.Zero, bytes, destination);
				}
				else
				{
					GL.BindBuffer(target, handle);
					GL.GetBufferSubData(target, IntPtr.Zero, bytes, destination);
					GL.BindBuffer(target, 0);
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
			if (persistent && mapped != IntPtr.Zero)
			{
				if (BufferSupport.DirectStateAccess)
				{
					GL.UnmapNamedBuffer(handle);
				}
				else
				{
					GL.BindBuffer(target, handle);
					GL.UnmapBuffer(target);
					GL.BindBuffer(target, 0);
				}
				mapped = IntPtr.Zero;
			}
			GL.DeleteBuffer(handle);
			disposed = true;
			GC.SuppressFinalize(this);
		}
	}

	/// <summary>GL 4.3 atomic counter buffer used by compute compaction and statistics passes.</summary>
	public sealed class AtomicCounterBuffer : IDisposable
	{
		private readonly BufferTarget target = BufferTarget.AtomicCounterBuffer;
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
			count = Math.Max(1, counterCount);
			handle = GL.GenBuffer();
			GL.BindBuffer(target, handle);
			GL.BufferData(target, count * sizeof(uint), IntPtr.Zero, BufferUsageHint.DynamicDraw);
			GL.BindBuffer(target, 0);
			Reset();
		}

		public void BindBase(int bindingPoint)
		{
			GlCore.BindBufferBase(target, bindingPoint, handle);
		}

		public void Reset()
		{
			uint[] zeros = new uint[count];
			GL.BindBuffer(target, handle);
			GL.BufferSubData(target, IntPtr.Zero, zeros.Length * sizeof(uint), zeros);
			GL.BindBuffer(target, 0);
		}

		public uint[] Read()
		{
			uint[] values = new uint[count];
			GL.BindBuffer(target, handle);
			GL.GetBufferSubData(target, IntPtr.Zero, values.Length * sizeof(uint), values);
			GL.BindBuffer(target, 0);
			return values;
		}

		public void Dispose()
		{
			if (disposed)
			{
				return;
			}
			GL.DeleteBuffer(handle);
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
		private readonly BufferTarget target;
		private readonly GlCapabilities capabilities;
		private bool disposed;

		public int Handle { get { return handle; } }
		public BufferTarget Target { get { return target; } }

		public IndirectCommandBuffer(GlCapabilities capabilities, int capacityBytes, bool forComputeDispatch = false)
		{
			if (capabilities == null || !capabilities.SupportsIndirectDraw)
			{
				throw new InvalidOperationException("Indirect commands require OpenGL 4.0.");
			}
			this.capabilities = capabilities;
			target = forComputeDispatch ? BufferTarget.DispatchIndirectBuffer : BufferTarget.DrawIndirectBuffer;
			handle = GL.GenBuffer();
			GL.BindBuffer(target, handle);
			GL.BufferData(target, Math.Max(4, capacityBytes), IntPtr.Zero, BufferUsageHint.DynamicDraw);
			GL.BindBuffer(target, 0);
		}

		public void Upload(uint[] commands)
		{
			if (commands == null || commands.Length == 0)
			{
				return;
			}
			GL.BindBuffer(target, handle);
			GL.BufferSubData(target, IntPtr.Zero, commands.Length * sizeof(uint), commands);
			GL.BindBuffer(target, 0);
		}

		public void Bind()
		{
			GL.BindBuffer(target, handle);
		}

		/// <summary>Executes one indexed draw command written by the GPU.</summary>
		public void DrawElementsIndirect(PrimitiveType mode, DrawElementsType indexType)
		{
			if (target != BufferTarget.DrawIndirectBuffer)
			{
				throw new InvalidOperationException("This buffer is bound to dispatch-indirect commands.");
			}
			Bind();
			GL.DrawElementsIndirect(mode, indexType, IntPtr.Zero);
		}

		/// <summary>Executes a compute dispatch whose group counts were written by the GPU.</summary>
		public void DispatchComputeIndirect(long offsetBytes = 0)
		{
			if (target != BufferTarget.DispatchIndirectBuffer)
			{
				throw new InvalidOperationException("This buffer is bound to draw-indirect commands.");
			}
			Bind();
			GL.DispatchComputeIndirect(new IntPtr(offsetBytes));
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
			if (target != BufferTarget.DrawIndirectBuffer)
			{
				throw new InvalidOperationException("This buffer is bound to dispatch-indirect commands.");
			}
			GL.BindBuffer(BufferTarget.ParameterBuffer, countBuffer);
			Bind();
			GL.MultiDrawElementsIndirectCount(mode, (All)(int)indexType, IntPtr.Zero,
				new IntPtr(countBufferOffset), maxCount, stride);
			GL.BindBuffer(BufferTarget.ParameterBuffer, 0);
		}

		public void Dispose()
		{
			if (disposed)
			{
				return;
			}
			GL.DeleteBuffer(handle);
			disposed = true;
			GC.SuppressFinalize(this);
		}
	}
}
