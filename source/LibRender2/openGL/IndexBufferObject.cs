using System;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;

namespace LibRender2
{
	/// <summary>
	/// Class representing the abstract IBO
	/// </summary>
	/// <remarks>
	/// Migrated to Silk.NET.OpenGL (Phase 1, Option B): signatures speak Silk enums and
	/// calls go through <see cref="SilkGl.Context"/> (no-op when unavailable). The handle
	/// stays <c>int</c> storage (cast at the GL boundary) so the deferred-delete lists in
	/// BaseRenderer remain untouched.
	/// </remarks>
	public abstract class IndexBufferObject : IDisposable
	{
		/// <summary>The openGL buffer name</summary>
		private readonly int handle;
		protected readonly BufferUsageARB drawType;
		private bool disposed;

		/// <summary>
		/// Constructor
		/// </summary>
		/// <param name="DrawType">The hint representing how the object is to be used and therefore guides OpenGL's optimization of the object</param>
		protected IndexBufferObject(BufferUsageARB DrawType)
		{
			GL gl = SilkGl.Context;
			handle = gl != null ? (int)gl.GenBuffer() : 0;
			drawType = DrawType;
		}

		/// <summary>
		/// Binds the IBO/EBO ready for use
		/// </summary>
		internal void Bind()
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, (uint)handle);
			}
		}

		/// <summary>Copies the Indices into the IBO/EBO</summary>
		/// <remarks>Must be called before attempting to use the IBO/ EBO</remarks>
		internal abstract void BufferData();

		/// <summary>
		/// Draws the object
		/// </summary>
		/// <param name="DrawMode">Specifies the primitive or primitives that will be created from vertices</param>
		internal abstract void Draw(PrimitiveType DrawMode);

		/// <summary>
		/// Draws the object
		/// </summary>
		/// <param name="DrawMode">Specifies the primitive or primitives that will be created from vertices</param>
		/// <param name="Start">Start position of vertex index</param>
		/// <param name="Count">Number of vertex indices to use</param>
		internal abstract void Draw(PrimitiveType DrawMode, int Start, int Count);

		/// <summary>
		/// Draws multiple instances of the object in a single call
		/// </summary>
		/// <param name="DrawMode">Specifies the primitive or primitives that will be created from vertices</param>
		/// <param name="Start">Start position of vertex index</param>
		/// <param name="Count">Number of vertex indices to use</param>
		/// <param name="InstanceCount">The number of instances to draw</param>
		internal abstract void DrawInstanced(PrimitiveType DrawMode, int Start, int Count, int InstanceCount);

		/// <summary>
		/// Dispose method to clean up the IBO/EBO releases the OpenGL Buffer
		/// </summary>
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
			GC.SuppressFinalize(this);
			disposed = true;
		}

		~IndexBufferObject()
		{
			if (disposed)
			{
				return;
			}

			lock (BaseRenderer.iboToDelete)
			{
				BaseRenderer.iboToDelete.Add(handle);
			}
		}
	}

	public abstract class IndexBufferObject<T> : IndexBufferObject where T : struct
	{
		protected readonly T[] indexData;

		/// <summary>
		/// Constructor
		/// </summary>
		/// <param name="IndexData">An int array of vertex indices that make the object</param>
		/// <param name="DrawType">The hint representing how the object is to be used and therefore guides OpenGL's optimization of the object</param>
		protected IndexBufferObject(T[] IndexData, BufferUsageARB DrawType) : base(DrawType)
		{
			indexData = IndexData;
		}
	}

	public class IndexBufferObjectUS : IndexBufferObject<ushort>
	{
		public IndexBufferObjectUS(ushort[] IndexData, BufferUsageARB DrawType) : base(IndexData, DrawType)
		{
		}

		internal override void BufferData()
		{
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			unsafe
			{
				fixed (ushort* pin = indexData)
				{
					gl.BufferData(BufferTargetARB.ElementArrayBuffer, (UIntPtr)(indexData.Length * sizeof(ushort)), pin, drawType);
				}
			}
		}

		internal override void Draw(PrimitiveType DrawMode)
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				unsafe
				{
					gl.DrawElements(DrawMode, (uint)indexData.Length, DrawElementsType.UnsignedShort, (void*)IntPtr.Zero);
				}
			}
		}

		internal override void Draw(PrimitiveType DrawMode, int Start, int Count)
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				unsafe
				{
					gl.DrawElements(DrawMode, (uint)Count, DrawElementsType.UnsignedShort, (void*)(IntPtr)(Start * sizeof(ushort)));
				}
			}
		}

		internal override void DrawInstanced(PrimitiveType DrawMode, int Start, int Count, int InstanceCount)
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				unsafe
				{
					gl.DrawElementsInstanced(DrawMode, (uint)Count, DrawElementsType.UnsignedShort, (void*)(IntPtr)(Start * sizeof(ushort)), (uint)InstanceCount);
				}
			}
		}
	}

	public class IndexBufferObjectUI : IndexBufferObject<uint>
	{
		public IndexBufferObjectUI(uint[] IndexData, BufferUsageARB DrawType) : base(IndexData, DrawType)
		{
		}

		internal override void BufferData()
		{
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			unsafe
			{
				fixed (uint* pin = indexData)
				{
					gl.BufferData(BufferTargetARB.ElementArrayBuffer, (UIntPtr)(indexData.Length * sizeof(uint)), pin, drawType);
				}
			}
		}

		internal override void Draw(PrimitiveType DrawMode)
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				unsafe
				{
					gl.DrawElements(DrawMode, (uint)indexData.Length, DrawElementsType.UnsignedInt, (void*)IntPtr.Zero);
				}
			}
		}

		internal override void Draw(PrimitiveType DrawMode, int Start, int Count)
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				unsafe
				{
					gl.DrawElements(DrawMode, (uint)Count, DrawElementsType.UnsignedInt, (void*)(IntPtr)(Start * sizeof(uint)));
				}
			}
		}

		internal override void DrawInstanced(PrimitiveType DrawMode, int Start, int Count, int InstanceCount)
		{
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				unsafe
				{
					gl.DrawElementsInstanced(DrawMode, (uint)Count, DrawElementsType.UnsignedInt, (void*)(IntPtr)(Start * sizeof(uint)), (uint)InstanceCount);
				}
			}
		}
	}
}
