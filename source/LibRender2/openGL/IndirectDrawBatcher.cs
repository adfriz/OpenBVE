using System;
using System.Collections.Generic;
using OpenTK.Graphics.OpenGL;

namespace LibRender2
{
	/// <summary>GL 4.3+ MultiDrawElementsIndirect batching; callers keep instanced fallback.</summary>
	public sealed class IndirectDrawBatcher : IDisposable
	{
		private const int MaxCommands = 4096;
		private const int CommandFloats = 5;
		private readonly PersistentUniformBuffer buffer;
		private readonly Dictionary<Key, List<uint>> groups = new Dictionary<Key, List<uint>>();
		private bool disposed;

		internal IndirectDrawBatcher(GlCapabilities capabilities)
		{
			if (capabilities == null || !capabilities.IsAtLeast(4, 3))
			{
				return;
			}
			try
			{
				// Flushed once per material group (hundreds of times per frame). A plain
				// BufferSubData upload avoids a fence round-trip on every flush.
				buffer = new PersistentUniformBuffer(capabilities, MaxCommands * CommandFloats * sizeof(uint), BufferTarget.DrawIndirectBuffer, false);
			}
			catch
			{
				// Driver refused indirect storage - caller falls back to instanced draws.
			}
		}

		/// <summary>Whether multi-draw is usable on this context</summary>
		public bool Enabled
		{
			get { return buffer != null; }
		}

		/// <summary>Number of commands waiting to be submitted</summary>
		public int PendingCommands
		{
			get
			{
				int count = 0;
				foreach (List<uint> list in groups.Values)
				{
					count += list.Count / CommandFloats;
				}
				return count;
			}
		}

		/// <summary>Builds one DrawElementsIndirectCommand</summary>
		public static uint[] BuildCommand(int count, int firstIndex, int instances)
		{
			return new uint[] { (uint)count, (uint)instances, (uint)firstIndex, 0, 0 };
		}

		/// <summary>Queues one indexed instanced draw command</summary>
		public void Add(PrimitiveType mode, DrawElementsType indexType, int count, int firstIndex, int instances)
		{
			if (buffer == null || count <= 0 || instances <= 0 || PendingCommands >= MaxCommands)
			{
				return;
			}
			Key key = new Key(mode, indexType);
			List<uint> list;
			if (!groups.TryGetValue(key, out list))
			{
				list = new List<uint>();
				groups.Add(key, list);
			}
			list.AddRange(BuildCommand(count, firstIndex, instances));
		}

		/// <summary>Submits all queued commands and returns the number of draw calls issued</summary>
		public int Flush()
		{
			if (buffer == null)
			{
				return 0;
			}
			int calls = 0;
			foreach (KeyValuePair<Key, List<uint>> group in groups)
			{
				if (group.Value.Count == 0)
				{
					continue;
				}
				uint[] commands = group.Value.ToArray();
				buffer.Upload(commands);
				buffer.BindRaw();
				GL.MultiDrawElementsIndirect(group.Key.Mode, group.Key.IndexType,
					IntPtr.Zero, commands.Length / CommandFloats, 0);
				calls++;
				group.Value.Clear();
			}
			return calls;
		}

		public void Dispose()
		{
			if (!disposed)
			{
				if (buffer != null)
				{
					buffer.Dispose();
				}
				disposed = true;
				GC.SuppressFinalize(this);
			}
		}

		private struct Key : IEquatable<Key>
		{
			public readonly PrimitiveType Mode;
			public readonly DrawElementsType IndexType;

			public Key(PrimitiveType mode, DrawElementsType indexType)
			{
				Mode = mode;
				IndexType = indexType;
			}

			public bool Equals(Key other)
			{
				return Mode == other.Mode && IndexType == other.IndexType;
			}

			public override bool Equals(object obj)
			{
				return obj is Key && Equals((Key)obj);
			}

			public override int GetHashCode()
			{
				return (int)Mode * 31 + (int)IndexType;
			}
		}
	}
}
