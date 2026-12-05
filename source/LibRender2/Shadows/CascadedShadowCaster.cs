using System;
using OpenBveApi.Math;

namespace LibRender2.ShadowMapping
{
	/// <summary>
	/// Computes stable per-cascade light matrices and conservative light-space cull bounds.
	/// The projection uses a rotation-invariant sphere fit; the AABB is used only for culling.
	/// </summary>
	public class CascadedShadowCaster
	{
		public int CascadeCount { get; private set; }
		public double ShadowDistance { get; set; } = 400.0;
		public double SplitLambda { get; set; } = 0.75;
		public double DepthMargin { get; set; } = 40.0;
		public int Resolution { get; set; } = 2048;
		public int[] Resolutions { get; set; }

		/// <summary>Reference occluder height used to derive the along-light caster margin.</summary>
		public double ReferenceCasterHeight { get; set; } = 120.0;
		/// <summary>Filter radius in shadow texels, used to pad the cascade projection.</summary>
		public double FilterRadius { get; set; } = 1.5;
		/// <summary>Whether to reserve half-kernel padding inside each cascade.</summary>
		public bool UseFilterPadding { get; set; } = true;
		public double CasterPullbackMin { get; set; } = 10.0;
		public double CasterPullbackMax { get; set; } = 1000.0;

		public Matrix4D[] LightSpaceMatrices { get; private set; }
		public Matrix4D[] LightViewMatrices { get; private set; }
		public Vector3[] CascadeCenters { get; private set; }
		public float[] CascadeRadii { get; private set; }
		public LightSpaceBounds[] ReceiverBounds { get; private set; }
		public float[] SplitDistances { get; private set; }
		public float[] CascadeBiases { get; private set; }
		public float[] TexelWorldSizes { get; private set; }
		public float[] CasterDepthMargins { get; private set; }
		public bool[] CascadeEnabled { get; private set; }

		private Vector3 lastUp;
		private bool hasLastUp;

		public CascadedShadowCaster(int cascadeCount = 3)
		{
			CascadeCount = cascadeCount;
			LightSpaceMatrices = new Matrix4D[cascadeCount];
			LightViewMatrices = new Matrix4D[cascadeCount];
			CascadeCenters = new Vector3[cascadeCount];
			CascadeRadii = new float[cascadeCount];
			ReceiverBounds = new LightSpaceBounds[cascadeCount];
			SplitDistances = new float[cascadeCount];
			CascadeBiases = new float[cascadeCount];
			TexelWorldSizes = new float[cascadeCount];
			CasterDepthMargins = new float[cascadeCount];
			CascadeEnabled = new bool[cascadeCount];
			for (int i = 0; i < cascadeCount; i++)
			{
				LightSpaceMatrices[i] = Matrix4D.Identity;
				LightViewMatrices[i] = Matrix4D.Identity;
				ReceiverBounds[i].Reset();
				CascadeEnabled[i] = true;
			}
		}

		public void Update(Vector3 lightDirection, Matrix4D cameraView, Matrix4D cameraProjection,
			double nearClip, double fovY, double aspect)
		{
			if (lightDirection.IsNullVector())
			{
				return;
			}

			Vector3 ld = lightDirection;
			ld.Normalize();

			Matrix4D vp = cameraView * cameraProjection;
			Matrix4D invVP = Matrix4D.Inverse(vp);
			Vector3[] fullCorners = FrustumUtils.GetFrustumCornersWorldSpace(invVP);

			double cameraFar = GetFarPlaneFromProjection(cameraProjection);
			double shadowFar = Math.Min(ShadowDistance, cameraFar);
			double[] splits = FrustumUtils.ComputeSplitDistances(CascadeCount, nearClip, shadowFar, SplitLambda);
			double fullDepth = Math.Max(1.0, cameraFar - nearClip);

			Matrix4D invView = Matrix4D.Inverse(cameraView);
			Vector3 up = GetStableUp(ld);

			double sunElevation = Math.Asin(Math.Min(1.0, Math.Abs(ld.Y)));
			double casterMargin = ReferenceCasterHeight / Math.Max(Math.Tan(sunElevation), 0.08);
			casterMargin = Math.Max(CasterPullbackMin, Math.Min(CasterPullbackMax, Math.Ceiling(casterMargin)));

			for (int i = 0; i < CascadeCount; i++)
			{
				double stableNear = (i == 0) ? nearClip : splits[i];
				double stableFar = splits[i + 1];
				double centerViewZ = -(stableNear + stableFar) * 0.5;
				Vector3 center = TransformPoint(new Vector3(0.0, 0.0, centerViewZ), invView);

				double radius = FrustumUtils.GetStableRadius(stableNear, stableFar, fovY, aspect);
				// Quantise the sphere radius. This is the ShaderX6/MJP stability trick: the
				// projection stops breathing when the camera rotates.
				radius = Math.Ceiling(radius * 16.0) / 16.0;

				int cascadeResolution = (Resolutions != null && i < Resolutions.Length) ? Resolutions[i] : Resolution;
				cascadeResolution = Math.Max(64, cascadeResolution);
				double paddingTexels = UseFilterPadding ? FilterRadius * 0.5 + 1.0 : 0.0;
				double extentScale = 1.0 / Math.Max(0.5, 1.0 - (2.0 * paddingTexels / cascadeResolution));
				double orthoSize = radius * extentScale;
				double texelWorldSize = (orthoSize * 2.0) / cascadeResolution;

				Matrix4D lightView = Matrix4D.LookAt(center, center + ld, up);
				Vector3 centerLS = TransformPoint(center, lightView);
				centerLS.X = Math.Round(centerLS.X / texelWorldSize) * texelWorldSize;
				centerLS.Y = Math.Round(centerLS.Y / texelWorldSize) * texelWorldSize;
				centerLS.Z = Math.Round(centerLS.Z / texelWorldSize) * texelWorldSize;

				Matrix4D invLightView = Matrix4D.Inverse(lightView);
				Vector3 snappedCenter = TransformPoint(centerLS, invLightView);
				lightView = Matrix4D.LookAt(snappedCenter, snappedCenter + ld, up);

				double zNear = -(radius + casterMargin);
				double zFar = radius + DepthMargin;
				Matrix4D.CreateOrthographic(orthoSize * 2.0, orthoSize * 2.0, zNear, zFar, out Matrix4D lightProj);

				LightViewMatrices[i] = lightView;
				LightSpaceMatrices[i] = lightView * lightProj;
				CascadeCenters[i] = snappedCenter;
				CascadeRadii[i] = (float)radius;
				SplitDistances[i] = (float)splits[i + 1];
				CasterDepthMargins[i] = (float)casterMargin;

				double baseBias = texelWorldSize / (zFar - zNear);
				CascadeBiases[i] = (float)baseBias;
				TexelWorldSizes[i] = (float)texelWorldSize;

				double nearFrac = Math.Max(0.0, Math.Min(1.0, (stableNear - nearClip) / fullDepth));
				double farFrac = Math.Max(0.0, Math.Min(1.0, (stableFar - nearClip) / fullDepth));
				Vector3[] subCorners = FrustumUtils.GetSubFrustumCorners(fullCorners, nearFrac, farFrac);
				LightSpaceBounds bounds = ReceiverBounds[i];
				bounds.Reset();
				for (int c = 0; c < subCorners.Length; c++)
				{
					bounds.Include(TransformPoint(subCorners[c], lightView));
				}
				// Pad XY so PCF taps stay inside the cascade, and sweep Z toward the light so
				// off-screen casters such as tall buildings are still submitted.
				bounds.Expand(paddingTexels * texelWorldSize, casterMargin, DepthMargin);
				ReceiverBounds[i] = bounds;
			}
		}

		private Vector3 GetStableUp(Vector3 lightDirection)
		{
			Vector3 candidate;
			if (Math.Abs(lightDirection.Y) < 0.99)
			{
				candidate = new Vector3(0.0, 1.0, 0.0);
			}
			else
			{
				candidate = new Vector3(1.0, 0.0, 0.0);
			}
			// Avoid flipping the light basis when the sun crosses the pole. Keeping the old
			// up vector while it is still sufficiently perpendicular costs nothing and avoids
			// a full cascade rotation in one frame.
			if (hasLastUp && Math.Abs(Vector3.Dot(lastUp, lightDirection)) < 0.95)
			{
				candidate = lastUp;
			}
			lastUp = candidate;
			hasLastUp = true;
			return candidate;
		}

		private static double GetFarPlaneFromProjection(Matrix4D proj)
		{
			double a = proj.Row2.Z;
			double b = proj.Row3.Z;
			if (Math.Abs(a + 1.0) < 1e-8) return 1000.0;
			double far = b / (a + 1.0);
			return !double.IsNaN(far) && !double.IsInfinity(far) && far > 1.0 ? far : 1000.0;
		}

		private static Vector3 TransformPoint(Vector3 p, Matrix4D m)
		{
			double x = p.X * m.Row0.X + p.Y * m.Row1.X + p.Z * m.Row2.X + m.Row3.X;
			double y = p.X * m.Row0.Y + p.Y * m.Row1.Y + p.Z * m.Row2.Y + m.Row3.Y;
			double z = p.X * m.Row0.Z + p.Y * m.Row1.Z + p.Z * m.Row2.Z + m.Row3.Z;
			double w = p.X * m.Row0.W + p.Y * m.Row1.W + p.Z * m.Row2.W + m.Row3.W;
			if (Math.Abs(w) > 1e-10)
			{
				return new Vector3(x / w, y / w, z / w);
			}
			return new Vector3(x, y, z);
		}
	}
}
