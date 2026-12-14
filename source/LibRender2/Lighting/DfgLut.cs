using System;
using LibRender2.SilkNet;
using Silk.NET.Maths;
using Silk.NET.OpenGL;

namespace LibRender2.Lightings
{
	/// <summary>CPU-generated split-sum DFG LUT (x = NoV, y = roughness, rg = DFG1/DFG2).</summary>
	public sealed class DfgLut : IDisposable
	{
		/// <summary>Texture resolution</summary>
		public const int Size = 64;
		/// <summary>Samples per integration point</summary>
		private const int Samples = 128;

		private readonly int textureName;
		private bool disposed;

		/// <summary>Generates and uploads the LUT</summary>
		/// <remarks>Fully Silk.NET now (maths + GL); see documentation/SilkNetMigration.md Phase 1.</remarks>
		public DfgLut()
		{
			float[] pixels = Generate();
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			textureName = gl != null ? (int)gl.GenTexture() : 0;
			TextureTarget target = TextureTarget.Texture2D;
			TextureBinder.SetParameter(textureName, target, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
			TextureBinder.SetParameter(textureName, target, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
			TextureBinder.SetParameter(textureName, target, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
			TextureBinder.SetParameter(textureName, target, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
			TextureBinder.Allocate2D(textureName, target, 1, InternalFormat.Rgba16f, SizedInternalFormat.Rgba16f, PixelFormat.Rgba, Size, Size);
			TextureBinder.SubImage2D(textureName, target, InternalFormat.Rgba16f, PixelFormat.Rgba, Size, Size, pixels);
		}

		/// <summary>Binds the LUT to a texture unit</summary>
		public void Bind(TextureUnit unit)
		{
			TextureBinder.Bind((int)unit - (int)TextureUnit.Texture0, textureName);
			TextureBinder.ResetActiveUnit();
		}

		private static float[] Generate()
		{
			float[] pixels = new float[Size * Size * 4];
			for (int y = 0; y < Size; y++)
			{
				float perceptualRoughness = (y + 0.5f) / Size;
				float alpha = perceptualRoughness * perceptualRoughness;
				float a2 = alpha * alpha;
				for (int x = 0; x < Size; x++)
				{
					float noV = (x + 0.5f) / Size;
					float dfg1 = 0.0f;
					float dfg2 = 0.0f;
					for (int i = 0; i < Samples; i++)
					{
						float xi1 = (i + 0.5f) / Samples;
						float xi2 = RadicalInverse(i);
						float phi = 2.0f * (float)Math.PI * xi1;
						float cosTheta = (float)Math.Sqrt((1.0f - xi2) / (1.0f + (a2 - 1.0f) * xi2));
						float sinTheta = (float)Math.Sqrt(Math.Max(0.0f, 1.0f - cosTheta * cosTheta));
						// Silk.NET.Maths replaces the OpenTK float vector here (first math leaf).
						Vector3D<float> h = new Vector3D<float>((float)Math.Cos(phi) * sinTheta, (float)Math.Sin(phi) * sinTheta, cosTheta);
						Vector3D<float> v = new Vector3D<float>((float)Math.Sqrt(Math.Max(0.0f, 1.0f - noV * noV)), 0.0f, noV);
						float voH = Vector3D.Dot(v, h);
						Vector3D<float> l = 2.0f * voH * h - v;
						if (l.Z <= 0.0f || h.Z <= 0.0f)
						{
							continue;
						}
						float noL = l.Z;
						float noH = h.Z;
						float visibility = SmithVisibility(noV, noL, a2);
						float fc = Pow5(1.0f - voH);
						float weight = visibility * (voH / noH) * noL;
						dfg1 += (1.0f - fc) * weight;
						dfg2 += fc * weight;
					}
					dfg1 *= 4.0f / Samples;
					dfg2 *= 4.0f / Samples;
					int index = (y * Size + x) * 4;
					pixels[index] = dfg1;
					pixels[index + 1] = dfg2;
					pixels[index + 2] = 0.0f;
					pixels[index + 3] = 1.0f;
				}
			}
			return pixels;
		}

		private static float Pow5(float value)
		{
			float value2 = value * value;
			return value2 * value2 * value;
		}

		private static float SmithVisibility(float noV, float noL, float a2)
		{
			float lambdaV = noL * (float)Math.Sqrt(noV * noV * (1.0f - a2) + a2);
			float lambdaL = noV * (float)Math.Sqrt(noL * noL * (1.0f - a2) + a2);
			float sum = lambdaV + lambdaL;
			return sum > 1e-6f ? 0.5f / sum : 0.0f;
		}

		private static float RadicalInverse(int index)
		{
			uint bits = (uint)index;
			bits = (bits << 16) | (bits >> 16);
			bits = ((bits & 0x55555555u) << 1) | ((bits & 0xAAAAAAAAu) >> 1);
			bits = ((bits & 0x33333333u) << 2) | ((bits & 0xCCCCCCCCu) >> 2);
			bits = ((bits & 0x0F0F0F0Fu) << 4) | ((bits & 0xF0F0F0F0u) >> 4);
			bits = ((bits & 0x00FF00FFu) << 8) | ((bits & 0xFF00FF00u) >> 8);
			return (float)((double)bits * (1.0 / 4294967296.0));
		}

		public void Dispose()
		{
			if (!disposed)
			{
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				if (gl != null && textureName != 0)
				{
					gl.DeleteTexture((uint)textureName);
				}
				disposed = true;
			}
		}
	}
}
