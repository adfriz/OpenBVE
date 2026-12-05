using System;
using System.Collections.Generic;
using OpenBveApi.Math;
using OpenBveApi.Objects;

namespace LibRender2.ShadowMapping
{
	/// <summary>
	/// Conservative bounds in light-view space. X/Y map to the shadow atlas tile; negative Z is
	/// toward the light. Casters are accepted when their bounding sphere overlaps this volume.
	/// </summary>
	public struct LightSpaceBounds
	{
		public double MinX;
		public double MaxX;
		public double MinY;
		public double MaxY;
		public double MinZ;
		public double MaxZ;
		public bool IsValid;

		public void Reset()
		{
			MinX = double.MaxValue;
			MaxX = double.MinValue;
			MinY = double.MaxValue;
			MaxY = double.MinValue;
			MinZ = double.MaxValue;
			MaxZ = double.MinValue;
			IsValid = false;
		}

		public void Include(Vector3 point)
		{
			if (!IsValid)
			{
				MinX = MaxX = point.X;
				MinY = MaxY = point.Y;
				MinZ = MaxZ = point.Z;
				IsValid = true;
				return;
			}
			if (point.X < MinX) MinX = point.X;
			if (point.X > MaxX) MaxX = point.X;
			if (point.Y < MinY) MinY = point.Y;
			if (point.Y > MaxY) MaxY = point.Y;
			if (point.Z < MinZ) MinZ = point.Z;
			if (point.Z > MaxZ) MaxZ = point.Z;
		}

		/// <summary>Expands XY for filter kernels and Z toward the light for shadow casters.</summary>
		public void Expand(double xyMargin, double towardLight, double awayFromLight)
		{
			if (!IsValid)
			{
				return;
			}
			MinX -= xyMargin;
			MaxX += xyMargin;
			MinY -= xyMargin;
			MaxY += xyMargin;
			MinZ -= towardLight;
			MaxZ += awayFromLight;
		}

		public bool IntersectsSphere(Vector3 center, double radius)
		{
			if (!IsValid || radius < 0.0)
			{
				return false;
			}
			return center.X + radius >= MinX && center.X - radius <= MaxX &&
			       center.Y + radius >= MinY && center.Y - radius <= MaxY &&
			       center.Z + radius >= MinZ && center.Z - radius <= MaxZ;
		}

		public bool Contains(Vector3 point, double margin)
		{
			if (!IsValid)
			{
				return false;
			}
			return point.X >= MinX - margin && point.X <= MaxX + margin &&
			       point.Y >= MinY - margin && point.Y <= MaxY + margin &&
			       point.Z >= MinZ - margin && point.Z <= MaxZ + margin;
		}
	}

	/// <summary>
	/// Cached world-space bounding spheres for shadow caster culling. Mesh bounds are immutable,
	/// so only the per-object transform is recomputed each frame.
	/// </summary>
	public static class ShadowCulling
	{
		private struct LocalSphere
		{
			public Vector3 Center;
			public double Radius;
		}

		private static readonly Dictionary<Mesh, LocalSphere> MeshSpheres = new Dictionary<Mesh, LocalSphere>();

		public static void ClearCache()
		{
			MeshSpheres.Clear();
		}

		/// <summary>
		/// Returns a conservative world-space sphere. The shadow vertex shader negates local Z,
		/// so the same negation is applied before transforming the local bounds.
		/// </summary>
		public static bool TryGetWorldSphere(ObjectState state, Matrix4D cameraTranslation, out Vector3 center, out double radius)
		{
			center = Vector3.Zero;
			radius = 0.0;
			Mesh mesh = state?.Prototype?.Mesh;
			if (mesh == null || mesh.Vertices == null || mesh.Vertices.Length == 0)
			{
				return false;
			}

			LocalSphere local;
			if (!MeshSpheres.TryGetValue(mesh, out local))
			{
				double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
				double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
				for (int i = 0; i < mesh.Vertices.Length; i++)
				{
					Vector3 p = mesh.Vertices[i].Coordinates;
					if (p.X < minX) minX = p.X;
					if (p.X > maxX) maxX = p.X;
					if (p.Y < minY) minY = p.Y;
					if (p.Y > maxY) maxY = p.Y;
					if (p.Z < minZ) minZ = p.Z;
					if (p.Z > maxZ) maxZ = p.Z;
				}
				local.Center = new Vector3((minX + maxX) * 0.5, (minY + maxY) * 0.5, (minZ + maxZ) * 0.5);
				double maxRadiusSq = 0.0;
				for (int i = 0; i < mesh.Vertices.Length; i++)
				{
					double dx = mesh.Vertices[i].Coordinates.X - local.Center.X;
					double dy = mesh.Vertices[i].Coordinates.Y - local.Center.Y;
					double dz = mesh.Vertices[i].Coordinates.Z - local.Center.Z;
					double d2 = dx * dx + dy * dy + dz * dz;
					if (d2 > maxRadiusSq) maxRadiusSq = d2;
				}
				local.Radius = Math.Sqrt(maxRadiusSq);
				MeshSpheres.Add(mesh, local);
			}

			Matrix4D matrix = state.ModelMatrix * cameraTranslation;
			Vector3 localCenter = new Vector3(local.Center.X, local.Center.Y, -local.Center.Z);
			Vector4 transformed = Vector4.Transform(new Vector4(localCenter.X, localCenter.Y, localCenter.Z, 1.0), matrix);
			if (System.Math.Abs(transformed.W) > 1e-10)
			{
				center = new Vector3(transformed.X / transformed.W, transformed.Y / transformed.W, transformed.Z / transformed.W);
			}
			else
			{
				center = transformed.Xyz;
			}
			// Row vectors are used by Matrix4D, so the X basis is column 0.
			double sx = System.Math.Sqrt(matrix.Row0.X * matrix.Row0.X + matrix.Row1.X * matrix.Row1.X + matrix.Row2.X * matrix.Row2.X);
			double sy = System.Math.Sqrt(matrix.Row0.Y * matrix.Row0.Y + matrix.Row1.Y * matrix.Row1.Y + matrix.Row2.Y * matrix.Row2.Y);
			double sz = System.Math.Sqrt(matrix.Row0.Z * matrix.Row0.Z + matrix.Row1.Z * matrix.Row1.Z + matrix.Row2.Z * matrix.Row2.Z);
			double maxScale = System.Math.Max(sx, System.Math.Max(sy, sz));
			radius = local.Radius * maxScale;
			return !double.IsNaN(radius) && !double.IsInfinity(radius) && radius >= 0.0;
		}
	}
}
