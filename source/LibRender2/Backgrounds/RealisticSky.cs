using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using LibRender2.PostProcessing;
using LibRender2.Shaders;
using OpenBveApi.Graphics;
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
		private const int LutWidth = SkyScattering.Width;
		private const int LutHeight = SkyScattering.Height;
		// Sun elevation is baked into slices so a route change never rebuilds the LUT.
		private const int ElevationSlices = SkyScattering.Slices;

		private readonly BaseRenderer renderer;
		private Shader shader;
		private int texture;
		private int vao;
		private int vbo;
		private const int SkyBindingPoint = 6;
		private const int UniformFloats = 52; // std140: 2 mat4 + 5 vec4
		private PersistentUniformBuffer uniforms;
		private readonly float[] paramData = new float[UniformFloats];
		private int uLut;
		private int uNoise;
		private int uToneMapLut;
		private int noiseTexture;
		private int toneMapTexture;
		// log2(1 + 1000): the same clamp the CPU scattering LUT uses.
		private const double ToneLogMax = 9.965784284662087;
		private const int ToneLutSize = 32;
		private ToneMappingOperator cachedToneOperator = (ToneMappingOperator)(-1);
		private ToneMappingContrast cachedToneContrast = (ToneMappingContrast)(-1);
		private readonly bool[] uploaded = new bool[ElevationSlices];
		private readonly ConcurrentDictionary<int, Task<float[]>> pendingSlices = new ConcurrentDictionary<int, Task<float[]>>();
		private bool bakedLutLoaded;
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
					uNoise = GL.GetUniformLocation(shader.Handle, "uNoise");
					GL.Uniform1(uNoise, 14);
					uToneMapLut = GL.GetUniformLocation(shader.Handle, "uToneMapLut");
					GL.Uniform1(uToneMapLut, 7);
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
					CreateNoiseTexture();
					CreateToneMapTexture();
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
			double slicePos = (elevation - SkyScattering.MinElevation) / (SkyScattering.MaxElevation - SkyScattering.MinElevation) * (ElevationSlices - 1);
			slicePos = System.Math.Max(0.0, System.Math.Min(ElevationSlices - 1, slicePos));
			int slice0 = (int)System.Math.Floor(slicePos);
			int slice1 = System.Math.Min(slice0 + 1, ElevationSlices - 1);
			float sliceBlend = (float)(slicePos - slice0);
			if (!bakedLutLoaded)
			{
				EnsureSlice(slice0);
				if (slice1 != slice0) EnsureSlice(slice1);
			}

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
			// SDR has no compositor tone map, so the sky display-encodes itself.
			// Internal HDR leaves the radiance linear for the compositor pass.
			paramData[48] = (int)renderer.currentOptions.ToneMapOperator;
			paramData[49] = ToneMapping.ContrastValue(renderer.currentOptions.ToneMapContrast);
			bool compositorToneMaps = renderer.Compositor != null && renderer.Compositor.Enabled &&
			                          (renderer.Upscaler == null || !renderer.Upscaler.Active) &&
			                          renderer.Compositor.HasActivePass() &&
			                          renderer.ColorMode == CompositorColorMode.HdrInternal;
			paramData[50] = compositorToneMaps ? 0.0f : 1.0f;
			paramData[51] = renderer.Compositor?.Exposure ?? 1.0f;
			EnsureToneMapLut();
			uniforms.Upload(paramData);
			uniforms.Bind(SkyBindingPoint);

			GL.Disable(EnableCap.DepthTest);
			GL.Disable(EnableCap.Blend);
			// The fullscreen quad is wound counter-clockwise, while the renderer culls
			// front faces; without this the sky is discarded and only the clear colour shows.
			// Every caller renders with culling enabled from ResetOpenGlState(), so there is
			// no need for a glIsEnabled query here (which stalls on some AMD drivers).
			GL.Disable(EnableCap.CullFace);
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
			GL.Enable(EnableCap.CullFace);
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
			// Bound once. Unit 7 is free (4/8 are shadow maps, 9/12/13 are IBL),
			// 14 is noise and 15 is the scattering LUT.
			if (TextureBinder.DirectStateAccess)
			{
				GL.BindTextureUnit(7, toneMapTexture);
				GL.BindTextureUnit(14, noiseTexture);
				GL.BindTextureUnit(15, texture);
			}
			else
			{
				GL.ActiveTexture(TextureUnit.Texture7);
				GL.BindTexture(TextureTarget.Texture3D, toneMapTexture);
				GL.ActiveTexture(TextureUnit.Texture14);
				GL.BindTexture(TextureTarget.Texture2D, noiseTexture);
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
			// Undefined texture contents would flash garbage while a fallback slice is
			// generated on a worker thread; start from transparent black instead.
			float[] zeros = new float[LutWidth * LutHeight * 4];
			for (int slice = 0; slice < ElevationSlices; slice++)
			{
				GL.TexSubImage3D(TextureTarget.Texture2DArray, 0, 0, 0, slice,
					LutWidth, LutHeight, 1, PixelFormat.Rgba, PixelType.Float, zeros);
			}
			TryLoadBakedLut();
			TextureBinder.ResetActiveUnit();
		}

		private void CreateNoiseTexture()
		{
			const int size = 128;
			byte[] data = new byte[size * size * 4];
			new Random(12345).NextBytes(data);
			noiseTexture = GL.GenTexture();
			GL.BindTexture(TextureTarget.Texture2D, noiseTexture);
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
			GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, size, size, 0,
				PixelFormat.Rgba, PixelType.UnsignedByte, data);
		}

		private void CreateToneMapTexture()
		{
			toneMapTexture = GL.GenTexture();
			GL.BindTexture(TextureTarget.Texture3D, toneMapTexture);
			GL.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
			GL.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
			GL.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
			GL.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
			GL.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureWrapR, (int)TextureWrapMode.ClampToEdge);
			GL.TexImage3D(TextureTarget.Texture3D, 0, PixelInternalFormat.Rgb8,
				ToneLutSize, ToneLutSize, ToneLutSize, 0, PixelFormat.Rgb, PixelType.UnsignedByte, IntPtr.Zero);
		}

		/// <summary>Rebuilds the display LUT only when the operator or look changes.</summary>
		private void EnsureToneMapLut()
		{
			ToneMappingOperator op = renderer.currentOptions.ToneMapOperator;
			ToneMappingContrast look = renderer.currentOptions.ToneMapContrast;
			if (op == cachedToneOperator && look == cachedToneContrast) return;
			cachedToneOperator = op;
			cachedToneContrast = look;
			byte[] data = BuildToneMapLut(op, look);
			GL.BindTexture(TextureTarget.Texture3D, toneMapTexture);
			GL.TexSubImage3D(TextureTarget.Texture3D, 0, 0, 0, 0,
				ToneLutSize, ToneLutSize, ToneLutSize, PixelFormat.Rgb, PixelType.UnsignedByte, data);
			TextureBinder.ResetActiveUnit();
		}

		private static byte[] BuildToneMapLut(ToneMappingOperator op, ToneMappingContrast look)
		{
			byte[] data = new byte[ToneLutSize * ToneLutSize * ToneLutSize * 3];
			double contrast = ToneMapping.ContrastValue(look);
			int index = 0;
			for (int z = 0; z < ToneLutSize; z++)
			{
				for (int y = 0; y < ToneLutSize; y++)
				{
					for (int x = 0; x < ToneLutSize; x++)
					{
						double[] radiance =
						{
							System.Math.Pow(2.0, x / (double)(ToneLutSize - 1) * ToneLogMax) - 1.0,
							System.Math.Pow(2.0, y / (double)(ToneLutSize - 1) * ToneLogMax) - 1.0,
							System.Math.Pow(2.0, z / (double)(ToneLutSize - 1) * ToneLogMax) - 1.0
						};
						double[] colour = ToneMapLinear(radiance, op, contrast);
						data[index++] = (byte)(colour[0] * 255.0 + 0.5);
						data[index++] = (byte)(colour[1] * 255.0 + 0.5);
						data[index++] = (byte)(colour[2] * 255.0 + 0.5);
					}
				}
			}
			return data;
		}

		private static readonly double[][] AcesIn =
		{
			new[] { 0.59719, 0.35458, 0.04823 },
			new[] { 0.07600, 0.90834, 0.01566 },
			new[] { 0.02840, 0.13383, 0.83777 }
		};
		private static readonly double[][] AcesOut =
		{
			new[] { 1.60475, -0.53108, -0.07367 },
			new[] { -0.10208, 1.10813, -0.00605 },
			new[] { -0.00327, -0.07276, 1.07602 }
		};
		private static readonly double[][] SrgbToRec2020 =
		{
			new[] { 0.6274, 0.3293, 0.0433 },
			new[] { 0.0691, 0.9195, 0.0113 },
			new[] { 0.0164, 0.0880, 0.8956 }
		};
		private static readonly double[][] Rec2020ToSrgb =
		{
			new[] { 1.6605, -0.5876, -0.0728 },
			new[] { -0.1246, 1.1329, -0.0083 },
			new[] { -0.0182, -0.1006, 1.1187 }
		};
		private static readonly double[][] AgxInset =
		{
			new[] { 0.856627153315983, 0.0951212405381588, 0.0482516061458583 },
			new[] { 0.137318972929847, 0.761241990602591, 0.101439036467562 },
			new[] { 0.11189821299995, 0.0767994186031903, 0.811302368396859 }
		};
		private static readonly double[][] AgxOutset =
		{
			new[] { 1.1271005818144368, -0.11060664309660323, -0.016493938717834573 },
			new[] { -0.1413297634984383, 1.157823702216272, -0.016493938717834257 },
			new[] { -0.14132976349843826, -0.11060664309660294, 1.2519364065950405 }
		};

		private static double[] Multiply(double[][] matrix, double[] value)
		{
			double[] result = new double[3];
			for (int i = 0; i < 3; i++)
			{
				result[i] = matrix[i][0] * value[0] + matrix[i][1] * value[1] + matrix[i][2] * value[2];
			}
			return result;
		}

		private static double Clamp01(double v)
		{
			return System.Math.Max(0.0, System.Math.Min(1.0, v));
		}

		/// <summary>C# mirror of tonemap.glsl: scene-linear HDR to gamma-encoded display.</summary>
		private static double[] ToneMapLinear(double[] radiance, ToneMappingOperator op, double contrast)
		{
			double[] x = new double[3];
			for (int c = 0; c < 3; c++)
			{
				x[c] = 0.18 * System.Math.Pow(System.Math.Max(radiance[c], 1e-6) / 0.18, contrast);
			}

			double[] mapped;
			if (op == ToneMappingOperator.AgX)
			{
				double[] v = Multiply(AgxInset, Multiply(SrgbToRec2020, x));
				for (int c = 0; c < 3; c++)
				{
					v[c] = Clamp01((System.Math.Log(System.Math.Max(v[c], 1e-10), 2.0) + 12.47393) /
					               (4.026069 + 12.47393));
				}
				for (int c = 0; c < 3; c++)
				{
					double t = v[c], t2 = t * t, t4 = t2 * t2;
					v[c] = 15.5 * t4 * t2 - 40.14 * t4 * t + 31.96 * t4 - 6.868 * t2 * t +
					       0.4298 * t2 + 0.1191 * t - 0.00232;
				}
				v = Multiply(AgxOutset, v);
				for (int c = 0; c < 3; c++) v[c] = System.Math.Pow(System.Math.Max(v[c], 0.0), 2.2);
				mapped = Multiply(Rec2020ToSrgb, v);
			}
			else if (op == ToneMappingOperator.Filmic)
			{
				mapped = new double[3];
				for (int c = 0; c < 3; c++)
				{
					double t = System.Math.Max(0.0, x[c] - 0.004);
					mapped[c] = (t * (6.2 * t + 0.5)) / (t * (6.2 * t + 1.7) + 0.06);
				}
			}
			else
			{
				double[] v = Multiply(AcesIn, x);
				for (int c = 0; c < 3; c++)
				{
					v[c] = (v[c] * (v[c] + 0.0245786) - 0.000090537) /
					       (v[c] * (0.983729 * v[c] + 0.4329510) + 0.238081);
				}
				mapped = Multiply(AcesOut, v);
			}

			double[] result = new double[3];
			for (int c = 0; c < 3; c++)
			{
				result[c] = System.Math.Pow(Clamp01(mapped[c]), 1.0 / 2.2);
			}
			return result;
		}

		private void EnsureSlice(int index)
		{
			if (uploaded[index]) return;
			if (pendingSlices.TryGetValue(index, out Task<float[]> task))
			{
				if (!task.IsCompleted) return;
				if (task.IsFaulted)
				{
					pendingSlices.TryRemove(index, out _);
					renderer.fileSystem?.AppendToLogFile("[Sky] Slice " + index + " generation failed: " + task.Exception?.Message);
					return;
				}
				SliceCache[index] = task.Result;
				pendingSlices.TryRemove(index, out _);
				UploadSlice(index, task.Result);
				return;
			}
			// The baked LUT covers every slice; this path only runs as a fallback.
			double elevation = SkyScattering.SliceElevation(index);
			pendingSlices.TryAdd(index, Task.Run(() => SkyScattering.BuildSlice(elevation)));
		}

		private void UploadSlice(int index, float[] data)
		{
			GL.BindTexture(TextureTarget.Texture2DArray, texture);
			GL.TexSubImage3D(TextureTarget.Texture2DArray, 0, 0, 0, index,
				LutWidth, LutHeight, 1, PixelFormat.Rgba, PixelType.Float, data);
			TextureBinder.ResetActiveUnit();
			uploaded[index] = true;
		}

		/// <summary>Loads the SKYL file baked at build time. No CPU scattering runs when this succeeds.</summary>
		private void TryLoadBakedLut()
		{
			try
			{
				using (Stream stream = typeof(RealisticSky).Assembly.GetManifestResourceStream("LibRender2.sky_lut.bin"))
				{
					if (stream == null) return;
					byte[] header = new byte[SkyScattering.HeaderSize];
					if (ReadExactly(stream, header, 0, header.Length) != header.Length ||
					    !SkyScattering.ValidateHeader(header, out int count))
					{
						renderer.fileSystem?.AppendToLogFile("[Sky] Baked LUT has an invalid header; using CPU fallback.");
						return;
					}
					// Read straight into an exact-size buffer: no MemoryStream growth and no
					// intermediate float[] copy of the whole LUT. Peak RAM stays ~2.4 MiB.
					byte[] payload = new byte[count * 4];
					if (ReadExactly(stream, payload, 0, payload.Length) != payload.Length)
					{
						renderer.fileSystem?.AppendToLogFile("[Sky] Baked LUT is truncated; using CPU fallback.");
						return;
					}
					int pixels = LutWidth * LutHeight;
					float[] rgba = new float[pixels * 4];
					int src = 0;
					for (int slice = 0; slice < ElevationSlices; slice++)
					{
						for (int p = 0; p < pixels; p++)
						{
							rgba[p * 4] = BitConverter.ToSingle(payload, src); src += 4;
							rgba[p * 4 + 1] = BitConverter.ToSingle(payload, src); src += 4;
							rgba[p * 4 + 2] = BitConverter.ToSingle(payload, src); src += 4;
							rgba[p * 4 + 3] = 1.0f;
						}
						UploadSlice(slice, rgba);
					}
					bakedLutLoaded = true;
				}
			}
			catch (Exception ex)
			{
				renderer.fileSystem?.AppendToLogFile("[Sky] Baked LUT unavailable: " + ex.Message);
			}
		}

		private static int ReadExactly(Stream stream, byte[] buffer, int offset, int count)
		{
			int read = 0;
			while (read < count)
			{
				int n = stream.Read(buffer, offset + read, count - read);
				if (n <= 0) break;
				read += n;
			}
			return read;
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
			if (noiseTexture != 0) GL.DeleteTexture(noiseTexture);
			if (toneMapTexture != 0) GL.DeleteTexture(toneMapTexture);
			if (vbo != 0) GL.DeleteBuffer(vbo);
			if (vao != 0) GL.DeleteVertexArray(vao);
			shader?.Dispose();
			texture = noiseTexture = toneMapTexture = vbo = vao = 0;
			shader = null;
		}
	}
}
