using System;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Lightings
{
	/// <summary>CPU-built froxel light list for clustered forward shading.</summary>
	public sealed class FroxelLightGrid
	{
		/// <summary>Horizontal tile count</summary>
		public const int TilesX = 16;
		/// <summary>Vertical tile count</summary>
		public const int TilesY = 9;
		/// <summary>Number of exponential depth slices</summary>
		public const int Slices = 16;
		/// <summary>Total number of froxels</summary>
		public const int FroxelCount = TilesX * TilesY * Slices;
		/// <summary>Capacity of the compacted light index list</summary>
		public const int MaxLightIndices = 4096;

		/// <summary>Depth of the first slice in metres; Filament defaults to 5 m</summary>
		public float FirstSliceDepth = 5.0f;
		/// <summary>Depth of the last slice in metres; Filament defaults to 100 m</summary>
		public float LastSliceDistance = 100.0f;

		private readonly uint[] entries = new uint[FroxelCount];
		private readonly uint[] indices = new uint[MaxLightIndices];
		private readonly ulong[] masks = new ulong[FroxelCount * 4];
		private readonly int[] counts = new int[FroxelCount];
		private readonly int[] offsets = new int[FroxelCount];
		private readonly int[] write = new int[FroxelCount];
		private long lastSignature;
		private bool hasBuilt;

		/// <summary>True when the last Build call actually rebuilt the grid</summary>
		public bool WasRebuilt { get; private set; }

		/// <summary>Packed (offset | count&lt;&lt;16) entry for every froxel</summary>
		public uint[] Entries
		{
			get { return entries; }
		}

		/// <summary>Compacted light indices referenced by the froxel entries</summary>
		public uint[] Indices
		{
			get { return indices; }
		}

		/// <summary>Rebuilds the grid from view-space lights, unless nothing changed</summary>
		public void Build(SceneLight[] lights, int lightCount, float aspect, float verticalFov, Matrix4D view)
		{
			long signature = Signature(lights, lightCount, aspect, verticalFov, view);
			if (hasBuilt && signature == lastSignature)
			{
				WasRebuilt = false;
				return;
			}
			lastSignature = signature;
			hasBuilt = true;
			WasRebuilt = true;

			Array.Clear(entries, 0, entries.Length);
			Array.Clear(indices, 0, indices.Length);
			Array.Clear(masks, 0, masks.Length);
			Array.Clear(counts, 0, counts.Length);
			Array.Clear(write, 0, write.Length);

			float near = Math.Max(FirstSliceDepth, 0.1f);
			float far = Math.Max(LastSliceDistance, near * 2.0f);
			float logRatio = (float)Math.Log(far / near);
			float tanY = (float)Math.Tan(verticalFov * 0.5f);
			if (tanY < 1e-4f)
			{
				tanY = 1e-4f;
			}
			float tanX = tanY * aspect;

			for (int i = 0; i < lightCount; i++)
			{
				SceneLight light = lights[i];
				if (!light.Enabled || light.Type == SceneLightType.Directional)
				{
					continue;
				}
				int x0, x1, y0, y1, z0, z1;
				if (!BuildBox(light, near, far, logRatio, tanX, tanY,
					out x0, out x1, out y0, out y1, out z0, out z1))
				{
					continue;
				}
				int word = i >> 6;
				ulong bit = 1UL << (i & 63);
				for (int z = z0; z <= z1; z++)
				{
					for (int y = y0; y <= y1; y++)
					{
						for (int x = x0; x <= x1; x++)
						{
							int froxel = (z * TilesY + y) * TilesX + x;
							int maskIndex = froxel * 4 + word;
							if ((masks[maskIndex] & bit) == 0)
							{
								masks[maskIndex] |= bit;
								counts[froxel]++;
							}
						}
					}
				}
			}

			int next = 0;
			for (int froxel = 0; froxel < FroxelCount; froxel++)
			{
				offsets[froxel] = next;
				if (counts[froxel] > 255)
				{
					counts[froxel] = 255;
				}
				next += counts[froxel];
				if (next > MaxLightIndices)
				{
					counts[froxel] = 0;
					next = MaxLightIndices;
				}
			}

			for (int i = 0; i < lightCount; i++)
			{
				SceneLight light = lights[i];
				if (!light.Enabled || light.Type == SceneLightType.Directional)
				{
					continue;
				}
				int x0, x1, y0, y1, z0, z1;
				if (!BuildBox(light, near, far, logRatio, tanX, tanY,
					out x0, out x1, out y0, out y1, out z0, out z1))
				{
					continue;
				}
				ulong bit = 1UL << (i & 63);
				for (int z = z0; z <= z1; z++)
				{
					for (int y = y0; y <= y1; y++)
					{
						for (int x = x0; x <= x1; x++)
						{
							int froxel = (z * TilesY + y) * TilesX + x;
							if ((masks[froxel * 4 + (i >> 6)] & bit) == 0 || write[froxel] >= counts[froxel])
							{
								continue;
							}
							int slot = offsets[froxel] + write[froxel]++;
							if (slot < MaxLightIndices)
							{
								indices[slot] = (uint)i;
							}
						}
					}
				}
			}

			for (int froxel = 0; froxel < FroxelCount; froxel++)
			{
				entries[froxel] = (uint)(offsets[froxel] & 0xFFFF) | ((uint)(write[froxel] & 0xFFFF) << 16);
			}
		}

		/// <summary>Computes the conservative froxel box touched by a light sphere</summary>
		private static bool BuildBox(SceneLight light, float near, float far, float logRatio,
			float tanX, float tanY, out int x0, out int x1, out int y0, out int y1,
			out int z0, out int z1)
		{
			x0 = 0;
			x1 = -1;
			y0 = 0;
			y1 = -1;
			z0 = 0;
			z1 = -1;
			float cx = (float)light.Position.X;
			float cy = (float)light.Position.Y;
			float cz = (float)light.Position.Z;
			float depth = -cz;
			float radius = light.Range > 0.0f ? light.Range : far;
			if (!InFrustum(cx, cy, cz, radius, tanX, tanY, near, far))
			{
				return false;
			}
			float minDepth = Math.Max(near, depth - radius);
			float maxDepth = Math.Min(far, depth + radius);
			z0 = Slice(minDepth, near, logRatio);
			z1 = Slice(maxDepth, near, logRatio);
			if (z0 > z1)
			{
				return false;
			}

			float uMin = float.MaxValue;
			float uMax = float.MinValue;
			float vMin = float.MaxValue;
			float vMax = float.MinValue;
			for (int pass = 0; pass < 2; pass++)
			{
				float d = pass == 0 ? Math.Max(near, near * (float)Math.Exp(logRatio * z0 / Slices))
					: Math.Max(near, near * (float)Math.Exp(logRatio * (z1 + 1) / Slices));
				float halfWidth = Math.Max(d * tanX, 1e-4f);
				float halfHeight = Math.Max(d * tanY, 1e-4f);
				AddRange(cx - radius, cx + radius, halfWidth, ref uMin, ref uMax);
				AddRange(cy - radius, cy + radius, halfHeight, ref vMin, ref vMax);
			}
			if (uMax < 0.0f || uMin > 1.0f || vMax < 0.0f || vMin > 1.0f)
			{
				return false;
			}
			x0 = Math.Max(0, (int)Math.Floor(uMin * TilesX));
			x1 = Math.Min(TilesX - 1, (int)Math.Floor(uMax * TilesX));
			y0 = Math.Max(0, (int)Math.Floor(vMin * TilesY));
			y1 = Math.Min(TilesY - 1, (int)Math.Floor(vMax * TilesY));
			return x0 <= x1 && y0 <= y1;
		}

		private static void AddRange(float min, float max, float halfExtent, ref float uMin, ref float uMax)
		{
			float a = 0.5f + min / (2.0f * halfExtent);
			float b = 0.5f + max / (2.0f * halfExtent);
			if (a > b)
			{
				float swap = a;
				a = b;
				b = swap;
			}
			uMin = Math.Min(uMin, a);
			uMax = Math.Max(uMax, b);
		}

		/// <summary>Conservative sphere test against the four frustum sides and depth range</summary>
		private static bool InFrustum(float x, float y, float z, float radius,
			float tanX, float tanY, float near, float far)
		{
			float depth = -z;
			if (depth + radius < near || depth - radius > far)
			{
				return false;
			}
			float normalX = (float)Math.Sqrt(1.0 + tanX * tanX);
			float normalY = (float)Math.Sqrt(1.0 + tanY * tanY);
			if (x + z * tanX > radius * normalX || -x + z * tanX > radius * normalX)
			{
				return false;
			}
			if (y + z * tanY > radius * normalY || -y + z * tanY > radius * normalY)
			{
				return false;
			}
			return true;
		}

		/// <summary>Stable hash of every input that can affect the generated list</summary>
		private long Signature(SceneLight[] lights, int count, float aspect, float verticalFov, Matrix4D view)
		{
			unchecked
			{
				long hash = 17;
				hash = Combine(hash, aspect);
				hash = Combine(hash, verticalFov);
				hash = Combine(hash, FirstSliceDepth);
				hash = Combine(hash, LastSliceDistance);
				for (int i = 0; i < count; i++)
				{
					SceneLight light = lights[i];
					hash = Combine(hash, light.Position.X);
					hash = Combine(hash, light.Position.Y);
					hash = Combine(hash, light.Position.Z);
					hash = Combine(hash, light.Direction.X);
					hash = Combine(hash, light.Direction.Y);
					hash = Combine(hash, light.Direction.Z);
					hash = Combine(hash, light.Range);
					hash = Combine(hash, light.CosInner);
					hash = Combine(hash, light.CosOuter);
					hash = Combine(hash, light.Enabled ? 1.0 : 0.0);
					hash = Combine(hash, (double)(int)light.Type);
				}
				hash = Combine(hash, view.Row0.X);
				hash = Combine(hash, view.Row0.Y);
				hash = Combine(hash, view.Row0.Z);
				hash = Combine(hash, view.Row1.X);
				hash = Combine(hash, view.Row1.Y);
				hash = Combine(hash, view.Row1.Z);
				hash = Combine(hash, view.Row2.X);
				hash = Combine(hash, view.Row2.Y);
				hash = Combine(hash, view.Row2.Z);
				hash = Combine(hash, view.Row3.X);
				hash = Combine(hash, view.Row3.Y);
				hash = Combine(hash, view.Row3.Z);
				return hash;
			}
		}

		private static long Combine(long hash, double value)
		{
			unchecked
			{
				return hash * 31 + BitConverter.DoubleToInt64Bits(value);
			}
		}

		private static int Slice(float depth, float near, float logRatio)
		{
			float value = (float)Math.Log(Math.Max(depth, near) / near) / logRatio * Slices;
			if (float.IsNaN(value) || value < 0.0f)
			{
				return 0;
			}
			return Math.Min(Slices - 1, (int)value);
		}
	}
}
