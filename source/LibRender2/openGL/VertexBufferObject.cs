using System;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;

namespace LibRender2
{
	/// <summary>
	/// Class that represents an OpenGL vertex buffer object
	/// </summary>
	/// <remarks>
	/// Migrated to Silk.NET.OpenGL (Phase 1, Option B): signatures speak Silk enums and
	/// calls go through <see cref="SilkGl.Context"/> (no-op when unavailable). The handle
	/// stays <c>int</c> storage (cast at the GL boundary) so the deferred-delete lists in
	/// BaseRenderer remain untouched. Attribute offsets are plain byte counts matching
	/// LibRenderVertex's sequential float layout (3/3/2/4 floats), replacing the old
	/// OpenTK Vector*.SizeInBytes constants 1:1.
	/// </remarks>
	public class VertexBufferObject : IDisposable
	{
		private int handle;
		private readonly LibRenderVertex[] vertexData;
		private readonly BufferUsageARB drawType;
		private bool disposed;
		private readonly int vertexSize;
		private IntPtr mapped;
		private bool persistent;

		/// <summary>
		/// Constructor
		/// </summary>
		/// <param name="VertexData">An array containing the actual vertex coordinates and texture coordinates as X, Y, Z, U, V</param>
		/// <param name="DrawType">The hint representing how the object is to be used and therefore guides OpenGL's optimization of the object</param>
		public VertexBufferObject(LibRenderVertex[] VertexData, BufferUsageARB DrawType)
		{
			GL gl = SilkGl.Context;
			handle = gl != null ? (int)gl.GenBuffer() : 0;
			vertexData = VertexData;
			drawType = DrawType;
			/*
			 * Getting the size of the vertex type using marshal is slow, so cache it here
			 * This allows us to meddle with the vertex contents without having to remember to update a const
			 */
			vertexSize = LibRenderVertex.SizeInBytes;
		}

		/// <summary>
		/// Binds the VBO ready for use
		/// </summary>
		internal void Bind()
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.BindBuffer(BufferTargetARB.ArrayBuffer, (uint)handle);
			}
		}

		/// <summary>Copies the VertexData into the the VBO</summary>
		/// <remarks>This method must be called before attempting to use the VBO</remarks>
		internal unsafe void BufferData()
		{
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			int contentBytes = vertexData.Length * vertexSize;
			int bytes = Math.Max(1, contentBytes);
			if (BufferSupport.PersistentMapping && (drawType == BufferUsageARB.DynamicDraw || drawType == BufferUsageARB.StreamDraw))
			{
				gl.BindBuffer(BufferTargetARB.ArrayBuffer, (uint)handle);
				gl.BufferStorage(BufferStorageTarget.ArrayBuffer, (UIntPtr)bytes, (void*)IntPtr.Zero,
					BufferStorageMask.MapWriteBit | BufferStorageMask.MapPersistentBit |
					BufferStorageMask.MapCoherentBit | BufferStorageMask.DynamicStorageBit);
				mapped = (IntPtr)gl.MapBufferRange(BufferTargetARB.ArrayBuffer, IntPtr.Zero, (UIntPtr)bytes,
					MapBufferAccessMask.MapWriteBit | MapBufferAccessMask.MapPersistentBit | MapBufferAccessMask.MapCoherentBit);
				gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
				if (mapped != IntPtr.Zero)
				{
					persistent = true;
					if (contentBytes > 0)
					{
						fixed (LibRenderVertex* source = vertexData)
						{
							System.Buffer.MemoryCopy(source, (void*)mapped, contentBytes, contentBytes);
						}
					}
					return;
				}
				// Driver refused the mapping: the immutable store cannot be reused, so start over.
				gl.DeleteBuffer((uint)handle);
				handle = (int)gl.GenBuffer();
			}
			fixed (LibRenderVertex* pin = vertexData)
			{
				gl.BufferData(BufferTargetARB.ArrayBuffer, (UIntPtr)(vertexData.Length * vertexSize), pin, drawType);
			}
		}

		/// <summary>Updates the VertexData contained within the VBO</summary>
		internal unsafe void BufferSubData(LibRenderVertex[] VertexData, int Offset = 0)
		{
			if (persistent)
			{
				// The mapped store is fixed-size; never write past its end.
				if (VertexData.Length > vertexData.Length || Offset < 0 || VertexData.Length + Offset > vertexData.Length)
				{
					return;
				}
				int bytes = VertexData.Length * vertexSize;
				fixed (LibRenderVertex* source = VertexData)
				{
					System.Buffer.MemoryCopy(source, (void*)(mapped + Offset * vertexSize), bytes, bytes);
				}
				return;
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			fixed (LibRenderVertex* pin = VertexData)
			{
				gl.BufferSubData(BufferTargetARB.ArrayBuffer, (IntPtr)(Offset * vertexSize), (UIntPtr)(VertexData.Length * vertexSize), pin);
			}
		}

		/// <summary>Enables a specific vertex attribute array</summary>
		internal void EnableAttribute(VertexLayout VertexLayout)
		{
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			if (VertexLayout.Position >= 0)
			{
				gl.EnableVertexAttribArray((uint)VertexLayout.Position);
			}

			if (VertexLayout.Normal >= 0)
			{
				gl.EnableVertexAttribArray((uint)VertexLayout.Normal);
			}

			if (VertexLayout.UV >= 0)
			{
				gl.EnableVertexAttribArray((uint)VertexLayout.UV);
			}

			if (VertexLayout.Color >= 0)
			{
				gl.EnableVertexAttribArray((uint)VertexLayout.Color);
			}

			if (VertexLayout.MatrixChain >= 0)
			{
				gl.EnableVertexAttribArray((uint)VertexLayout.MatrixChain);
			}
		}

		/// <summary>
		/// Sets the attribute ready for use in the VAO
		/// </summary>
		internal unsafe void SetAttribute(VertexLayout VertexLayout)
		{
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			int offset = 0;
			if (VertexLayout.Position >= 0)
			{
				gl.VertexAttribPointer((uint)VertexLayout.Position, 3, VertexAttribPointerType.Float, false, (uint)vertexSize, (void*)(IntPtr)offset);
				offset += sizeof(float) * 3;
			}

			if (VertexLayout.Normal >= 0)
			{
				gl.VertexAttribPointer((uint)VertexLayout.Normal, 3, VertexAttribPointerType.Float, false, (uint)vertexSize, (void*)(IntPtr)offset);
				offset += sizeof(float) * 3;
			}

			if (VertexLayout.UV >= 0)
			{
				gl.VertexAttribPointer((uint)VertexLayout.UV, 2, VertexAttribPointerType.Float, false, (uint)vertexSize, (void*)(IntPtr)offset);
				offset += sizeof(float) * 2;
			}

			if (VertexLayout.Color >= 0)
			{
				gl.VertexAttribPointer((uint)VertexLayout.Color, 4, VertexAttribPointerType.Float, false, (uint)vertexSize, (void*)(IntPtr)offset);
				offset += sizeof(float) * 4;
			}

			if (VertexLayout.MatrixChain >= 0)
			{
				// NOTE: Must use VertexAttribIPointer here, as VertexAttribPointer actually converts to float and normalizes.....
				gl.VertexAttribIPointer((uint)VertexLayout.MatrixChain, 3, VertexAttribIType.Int, (uint)vertexSize, (IntPtr)offset);
			}
		}

		/// <summary>
		/// Disables the attribute
		/// </summary>
		internal void DisableAttribute(VertexLayout VertexLayout)
		{
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			if (VertexLayout.Position >= 0)
			{
				gl.DisableVertexAttribArray((uint)VertexLayout.Position);
			}

			if (VertexLayout.Normal >= 0)
			{
				gl.DisableVertexAttribArray((uint)VertexLayout.Normal);
			}

			if (VertexLayout.UV >= 0)
			{
				gl.DisableVertexAttribArray((uint)VertexLayout.UV);
			}

			if (VertexLayout.Color >= 0)
			{
				gl.DisableVertexAttribArray((uint)VertexLayout.Color);
			}

			if (VertexLayout.MatrixChain >= 0)
			{
				gl.DisableVertexAttribArray((uint)VertexLayout.MatrixChain);
			}
		}

		/// <summary>
		/// Dispose method to clean up the VBO releases the OpenGL Buffer
		/// </summary>
		public void Dispose()
		{
			if (disposed)
			{
				return;
			}

			GL gl = SilkGl.Context;
			if (gl != null)
			{
				if (persistent)
				{
					gl.BindBuffer(BufferTargetARB.ArrayBuffer, (uint)handle);
					gl.UnmapBuffer(BufferTargetARB.ArrayBuffer);
					gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
					persistent = false;
					mapped = IntPtr.Zero;
				}
				if (handle != 0)
				{
					gl.DeleteBuffer((uint)handle);
				}
			}
			GC.SuppressFinalize(this);
			disposed = true;
		}

		~VertexBufferObject()
		{
			if (disposed)
			{
				return;
			}

			lock (BaseRenderer.vboToDelete)
			{
				BaseRenderer.vboToDelete.Add(handle);
			}
		}
	}
}
