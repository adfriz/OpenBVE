using System;
using System.Collections.Generic;
using LibRender2.Shaders;
using OpenBveApi.Math;
using OpenTK.Graphics.OpenGL;

namespace LibRender2.Backgrounds
{
	/// <summary>
	/// Physically based sky: CPU-generated single-scattering LUT (Nishita style) over
	/// sun elevation, sampled by a shader with one texture array lookup per pixel.
	/// </summary>
	public sealed class RealisticSky : IDisposable
	{
		private const int LutWidth = 128;
		private const int LutHeight = 64;
		// Sun elevation is baked into slices so a route change never rebuilds the LUT.
		private const int ElevationSlices = 24;
		private const double MinElevation = -18.0 * System.Math.PI / 180.0;
		private const double MaxElevation = 90.0 * System.Math.PI / 180.0;
		private const double EarthRadius = 6360e3;
		private const double AtmosphereRadius = 6420e3;
		private const double RayleighScale = 8e3;
		private const double MieScale = 1.2e3;
		private const double MieCoefficient = 21e-6;
		private const double SunIntensity = 20.0;
		private const int ScatterSteps = 16;
		private const double HalfPi = System.Math.PI / 2.0;

		private static readonly double[] RayleighCoefficients = { 5.8e-6, 13.5e-6, 33.1e-6 };
		private static readonly double[] OzoneCoefficients = { 0.65e-6, 1.881e-6, 0.085e-6 };
		// Gauss-Laguerre nodes/weights (scaled by exp(x)) used by Blender's Nishita implementation.
		private static readonly double[] QuadNodes =
		{
			0.006811185292, 0.03614807107, 0.09004346519, 0.1706680068,
			0.2818362161, 0.4303406404, 0.6296271457, 0.9145252695
		};
		private static readonly double[] QuadWeights =
		{
			0.01750893642, 0.04135477391, 0.06678839063, 0.09507698807,
			0.1283416365, 0.1707430204, 0.2327233347, 0.3562490486
		};

		private readonly BaseRenderer renderer;
		private Shader shader;
		private int texture;
		private int vao;
		private int vbo;
		private const int SkyBindingPoint = 6;
		private const int UniformFloats = 48; // std140: 2 mat4 + 4 vec4
		private PersistentUniformBuffer uniforms;
		private readonly float[] paramData = new float[UniformFloats];
		private int uLut;
		private readonly bool[] uploaded = new bool[ElevationSlices];
		private bool shaderAttempted;

		/// <summary>CPU slices survive renderer/route changes; keyed by elevation slice index.</summary>
		private static readonly Dictionary<int, float[]> SliceCache = new Dictionary<int, float[]>();

		internal RealisticSky(BaseRenderer renderer)
		{
			this.renderer = renderer;
		}

		/// <summary>Draws the sky if the option is enabled. Called at the start of background rendering.</summary>
		public void Render()
		{
			if (!renderer.currentOptions.RealisticSky) return;

			if (shader == null)
			{
				if (shaderAttempted) return;
				shaderAttempted = true;
				try
				{
					shader = new Shader(renderer, "sky", "sky", true);
					// glUniform* targets the currently bound program; activate sky before
					// assigning the sampler, otherwise the value lands on another shader.
					shader.Activate();
					uLut = GL.GetUniformLocation(shader.Handle, "uSkyLut");
					int block = GL.GetUniformBlockIndex(shader.Handle, "uSkyParams");
					if (block >= 0) GL.UniformBlockBinding(shader.Handle, block, SkyBindingPoint);
					GL.Uniform1(uLut, 15);
					// One 192-byte upload per frame. Fence rotation in the persistent path is
					// meant for many uploads per frame; here it only adds a ClientWaitSync
					// stall every third frame. Plain BufferSubData is cheaper and is also the
					// GL 4.1 fallback, so both paths behave identically.
					uniforms = new PersistentUniformBuffer(renderer.Capabilities, UniformFloats * 4,
						BufferTarget.UniformBuffer, false);
					uniforms.Bind(SkyBindingPoint);
					CreateGeometry();
					CreateTexture();
					BindTextureUnit();
				}
				catch (Exception ex)
				{
					renderer.fileSystem?.AppendToLogFile("[Sky] Realistic sky unavailable: " + ex.Message);
					return;
				}
			}

			Vector3 light = renderer.Lighting.OptionLightPosition;
			double length = light.Norm();
			if (length < 1e-6) return;
			Vector3 sunDir = light * (1.0 / length);
			double elevation = System.Math.Asin(System.Math.Max(-1.0, System.Math.Min(1.0, sunDir.Y)));
			double slicePos = (elevation - MinElevation) / (MaxElevation - MinElevation) * (ElevationSlices - 1);
			slicePos = System.Math.Max(0.0, System.Math.Min(ElevationSlices - 1, slicePos));
			int slice0 = (int)System.Math.Floor(slicePos);
			int slice1 = System.Math.Min(slice0 + 1, ElevationSlices - 1);
			float sliceBlend = (float)(slicePos - slice0);
			EnsureSlice(slice0);
			if (slice1 != slice0) EnsureSlice(slice1);

			// No date/latitude in a route: place the moon opposite the sun and let
			// the phase option control how much of the disc is lit.
			double moonAzimuth = System.Math.Atan2(sunDir.Z, sunDir.X) + System.Math.PI;
			double moonElevation = System.Math.Max(0.12, System.Math.Min(1.25, -elevation + 0.35));
			Vector3 moonDir = new Vector3(
				System.Math.Cos(moonElevation) * System.Math.Cos(moonAzimuth),
				System.Math.Sin(moonElevation),
				System.Math.Cos(moonElevation) * System.Math.Sin(moonAzimuth));

			// One persistent-buffer memcpy + one UBO bind replaces all per-frame uniforms.
			WriteMatrix(renderer.CurrentProjectionMatrix, paramData, 0);
			WriteMatrix(renderer.CurrentViewMatrix, paramData, 16);
			paramData[32] = (float)sunDir.X;
			paramData[33] = (float)sunDir.Y;
			paramData[34] = (float)sunDir.Z;
			paramData[35] = 0.0f;
			paramData[36] = (float)moonDir.X;
			paramData[37] = (float)moonDir.Y;
			paramData[38] = (float)moonDir.Z;
			paramData[39] = 0.0f;
			paramData[40] = (float)(System.Math.Max(0.0, renderer.currentOptions.ShadowLightAngle) * System.Math.PI / 180.0);
			paramData[41] = (float)System.Math.Max(0.0, System.Math.Min(1.0, renderer.currentOptions.MoonPhase));
			paramData[42] = 1.0f - Smoothstep(-0.10f, 0.05f, (float)elevation);
			paramData[43] = slice0;
			paramData[44] = slice1;
			paramData[45] = sliceBlend;
			paramData[46] = 0.0f;
			paramData[47] = 0.0f;
			uniforms.Upload(paramData);
			uniforms.Bind(SkyBindingPoint);

			GL.Disable(EnableCap.DepthTest);
			GL.Disable(EnableCap.Blend);
			GL.DepthMask(false);

			shader.Activate();
			if (renderer.lastVAO != vao)
			{
				GL.BindVertexArray(vao);
				renderer.lastVAO = vao;
			}
			GL.DrawArrays(PrimitiveType.TriangleStrip, 0, 4);

			GL.DepthMask(true);
			GL.Enable(EnableCap.DepthTest);
			// Restore the renderer's cached blend state without an IsEnabled query.
			renderer.RestoreBlendFunc();
			// Normal background rendering leaves the default shader active; do the same.
			renderer.DefaultShader?.Activate();
		}

		private static void WriteMatrix(Matrix4D matrix, float[] data, int offset)
		{
			data[offset + 0] = (float)matrix.Row0.X;
			data[offset + 1] = (float)matrix.Row0.Y;
			data[offset + 2] = (float)matrix.Row0.Z;
			data[offset + 3] = (float)matrix.Row0.W;
			data[offset + 4] = (float)matrix.Row1.X;
			data[offset + 5] = (float)matrix.Row1.Y;
			data[offset + 6] = (float)matrix.Row1.Z;
			data[offset + 7] = (float)matrix.Row1.W;
			data[offset + 8] = (float)matrix.Row2.X;
			data[offset + 9] = (float)matrix.Row2.Y;
			data[offset + 10] = (float)matrix.Row2.Z;
			data[offset + 11] = (float)matrix.Row2.W;
			data[offset + 12] = (float)matrix.Row3.X;
			data[offset + 13] = (float)matrix.Row3.Y;
			data[offset + 14] = (float)matrix.Row3.Z;
			data[offset + 15] = (float)matrix.Row3.W;
		}

		private void BindTextureUnit()
		{
			// Bound once; unit 15 is reserved for this LUT and no other pass uses it.
			if (TextureBinder.DirectStateAccess)
			{
				GL.BindTextureUnit(15, texture);
			}
			else
			{
				GL.ActiveTexture(TextureUnit.Texture15);
				GL.BindTexture(TextureTarget.Texture2DArray, texture);
				TextureBinder.ResetActiveUnit();
			}
		}

		private void CreateGeometry()
		{
			vao = GL.GenVertexArray();
			GL.BindVertexArray(vao);
			vbo = GL.GenBuffer();
			GL.BindBuffer(BufferTarget.ArrayBuffer, vbo);
			float[] quad = { -1f, -1f, 1f, -1f, -1f, 1f, 1f, 1f };
			GL.BufferData(BufferTarget.ArrayBuffer, quad.Length * 4, quad, BufferUsageHint.StaticDraw);
			int loc = GL.GetAttribLocation(shader.Handle, "iPosition");
			GL.EnableVertexAttribArray(loc);
			GL.VertexAttribPointer(loc, 2, VertexAttribPointerType.Float, false, 0, 0);
			GL.BindVertexArray(0);
		}

		private void CreateTexture()
		{
			texture = GL.GenTexture();
			GL.BindTexture(TextureTarget.Texture2DArray, texture);
			GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
			GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
			GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
			GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
			GL.TexImage3D(TextureTarget.Texture2DArray, 0, PixelInternalFormat.Rgba16f,
				LutWidth, LutHeight, ElevationSlices, 0, PixelFormat.Rgba, PixelType.Float, IntPtr.Zero);
		}

		private void EnsureSlice(int index)
		{
			if (uploaded[index]) return;
			uploaded[index] = true;
			if (!SliceCache.TryGetValue(index, out float[] data))
			{
				double elevation = MinElevation + (MaxElevation - MinElevation) * index / (ElevationSlices - 1);
				data = BuildSlice(elevation);
				SliceCache[index] = data;
			}
			GL.BindTexture(TextureTarget.Texture2DArray, texture);
			GL.TexSubImage3D(TextureTarget.Texture2DArray, 0, 0, 0, index,
				LutWidth, LutHeight, 1, PixelFormat.Rgba, PixelType.Float, data);
			TextureBinder.ResetActiveUnit();
		}

		private static float[] BuildSlice(double sunElevation)
		{
			float[] data = new float[LutWidth * LutHeight * 4];
			Vector3 sunDir = new Vector3(System.Math.Cos(sunElevation), System.Math.Sin(sunElevation), 0.0);
			Vector3 origin = new Vector3(0.0, EarthRadius + 100.0, 0.0);

			for (int y = 0; y < LutHeight; y++)
			{
				double s = (y + 0.5) / LutHeight * 2.0 - 1.0;
				double elevation = System.Math.Sign(s) * s * s * HalfPi;
				double ce = System.Math.Cos(elevation);
				double se = System.Math.Sin(elevation);
				for (int x = 0; x < LutWidth; x++)
				{
					double azimuth = ((x + 0.5) / LutWidth) * 2.0 * System.Math.PI - System.Math.PI;
					Vector3 dir = new Vector3(ce * System.Math.Cos(azimuth), se, ce * System.Math.Sin(azimuth));
					double[] radiance = InScatter(dir, sunDir, origin);
					int index = (y * LutWidth + x) * 4;
					for (int c = 0; c < 3; c++)
					{
						data[index + c] = (float)System.Math.Max(0.0, System.Math.Min(1000.0, radiance[c]));
					}
					data[index + 3] = 1.0f;
				}
			}

			return data;
		}

		private static double[] InScatter(Vector3 dir, Vector3 sunDir, Vector3 origin)
		{
			double[] result = { 0.0, 0.0, 0.0 };
			double rayLength = AtmosphereDistance(origin, dir);
			if (rayLength <= 0.0) return result;

			double segmentLength = rayLength / ScatterSteps;
			Vector3 segment = dir * segmentLength;
			double mu = Vector3.Dot(dir, sunDir);
			double phaseR = 3.0 / (16.0 * System.Math.PI) * (1.0 + mu * mu);
			double g2 = 0.76 * 0.76;
			double phaseM = 3.0 * (1.0 - g2) / (8.0 * System.Math.PI * (2.0 + g2)) *
				(1.0 + mu * mu) / System.Math.Pow(1.0 + g2 - 2.0 * 0.76 * mu, 1.5);

			double odR = 0.0, odM = 0.0, odO = 0.0;
			Vector3 p = origin + segment * 0.5;

			for (int i = 0; i < ScatterSteps; i++)
			{
				double height = System.Math.Max(0.0, p.Norm() - EarthRadius);
				double densR = System.Math.Exp(-height / RayleighScale);
				double densM = System.Math.Exp(-height / MieScale);
				double densO = System.Math.Max(0.0, 1.0 - System.Math.Abs(height - 25000.0) / 15000.0);

				odR += segmentLength * densR;
				odM += segmentLength * densM;
				odO += segmentLength * densO;

				if (!HitsEarth(p, sunDir))
				{
					OpticalDepthToSun(p, sunDir, out double sunR, out double sunM, out double sunO);
					for (int c = 0; c < 3; c++)
					{
						double tau = (odR + sunR) * RayleighCoefficients[c] +
							(odM + sunM) * MieCoefficient + (odO + sunO) * OzoneCoefficients[c];
						double attenuation = System.Math.Exp(-tau);
						double scatter = segmentLength *
							(densR * RayleighCoefficients[c] * phaseR + densM * MieCoefficient * phaseM);
						result[c] += attenuation * scatter * SunIntensity;
					}
				}

				p += segment;
			}

			return result;
		}

		private static void OpticalDepthToSun(Vector3 origin, Vector3 sunDir,
			out double opticalR, out double opticalM, out double opticalO)
		{
			opticalR = opticalM = opticalO = 0.0;
			double length = AtmosphereDistance(origin, sunDir);
			if (length <= 0.0) return;
			for (int i = 0; i < QuadNodes.Length; i++)
			{
				Vector3 p = origin + sunDir * (QuadNodes[i] * length);
				double height = System.Math.Max(0.0, p.Norm() - EarthRadius);
				double w = QuadWeights[i] * length;
				opticalR += w * System.Math.Exp(-height / RayleighScale);
				opticalM += w * System.Math.Exp(-height / MieScale);
				opticalO += w * System.Math.Max(0.0, 1.0 - System.Math.Abs(height - 25000.0) / 15000.0);
			}
		}

		private static double AtmosphereDistance(Vector3 origin, Vector3 dir)
		{
			double b = 2.0 * Vector3.Dot(origin, dir);
			double c = origin.NormSquared() - AtmosphereRadius * AtmosphereRadius;
			double discriminant = b * b - 4.0 * c;
			if (discriminant <= 0.0) return 0.0;
			return (-b + System.Math.Sqrt(discriminant)) / 2.0;
		}

		private static bool HitsEarth(Vector3 origin, Vector3 dir)
		{
			double b = 2.0 * Vector3.Dot(origin, dir);
			double c = origin.NormSquared() - EarthRadius * EarthRadius;
			double discriminant = b * b - 4.0 * c;
			if (discriminant <= 0.0) return false;
			double t = (-b - System.Math.Sqrt(discriminant)) / 2.0;
			return t > 0.0;
		}

		private static float Smoothstep(float min, float max, float value)
		{
			float t = System.Math.Max(0.0f, System.Math.Min(1.0f, (value - min) / (max - min)));
			return t * t * (3.0f - 2.0f * t);
		}

		public void Dispose()
		{
			uniforms?.Dispose();
			uniforms = null;
			if (texture != 0) GL.DeleteTexture(texture);
			if (vbo != 0) GL.DeleteBuffer(vbo);
			if (vao != 0) GL.DeleteVertexArray(vao);
			shader?.Dispose();
			texture = vbo = vao = 0;
			shader = null;
		}
	}
}
