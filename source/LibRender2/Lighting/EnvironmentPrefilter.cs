using System;
using LibRender2.SilkNet;
using Silk.NET.Maths;

namespace LibRender2.Lightings
{
	/// <summary>CPU GGX prefilter of the equirect HDR into a mipped cubemap.</summary>
	internal static class EnvironmentPrefilter
	{
		private const int FaceSize = 64;
		private const int MipCount = 7;
		private const int Samples = 64;

		internal static bool TryBuild(RgbeImage image, out int textureName, out float maxLod)
		{
			textureName = 0;
			maxLod = 0.0f;
			try
			{
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				textureName = gl != null ? (int)gl.GenTexture() : 0;
				Silk.NET.OpenGL.TextureTarget target = Silk.NET.OpenGL.TextureTarget.TextureCubeMap;
				TextureBinder.SetParameter(textureName, target, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)Silk.NET.OpenGL.TextureMinFilter.LinearMipmapLinear);
				TextureBinder.SetParameter(textureName, target, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)Silk.NET.OpenGL.TextureMagFilter.Linear);
				TextureBinder.SetParameter(textureName, target, Silk.NET.OpenGL.TextureParameterName.TextureWrapS, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
				TextureBinder.SetParameter(textureName, target, Silk.NET.OpenGL.TextureParameterName.TextureWrapT, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
				TextureBinder.SetParameter(textureName, target, Silk.NET.OpenGL.TextureParameterName.TextureWrapR, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
				TextureBinder.AllocateCube(textureName, MipCount, FaceSize, Silk.NET.OpenGL.SizedInternalFormat.Rgb16f);
				for (int face = 0; face < 6; face++)
				{
					for (int level = 0; level < MipCount; level++)
					{
						int size = FaceSize >> level;
						if (size < 1)
						{
							break;
						}
						float roughness = (level + 0.5f) / MipCount;
						float[] pixels = BuildFace(image, face, size, roughness);
						TextureBinder.SubImageCube(textureName, face, level, size,
							Silk.NET.OpenGL.InternalFormat.Rgb16f, Silk.NET.OpenGL.PixelFormat.Rgb, pixels);
					}
				}
				maxLod = MipCount - 1;
				return true;
			}
			catch
			{
				if (textureName != 0)
				{
					try
					{
						Silk.NET.OpenGL.GL gl = SilkGl.Context;
						if (gl != null)
						{
							gl.DeleteTexture((uint)textureName);
						}
					}
					catch
					{
						// context may be gone
					}
					textureName = 0;
				}
				return false;
			}
		}

		private static float[] BuildFace(RgbeImage image, int face, int size, float roughness)
		{
			float[] result = new float[size * size * 3];
			float alpha = Math.Max(0.02f, roughness * roughness);
			float a2 = alpha * alpha;
			for (int y = 0; y < size; y++)
			{
				for (int x = 0; x < size; x++)
				{
					float u = 2.0f * (x + 0.5f) / size - 1.0f;
					float v = 2.0f * (y + 0.5f) / size - 1.0f;
					Vector3D<float> n = Vector3D.Normalize(FaceDirection(face, u, v));
					Vector3D<float> t;
					Vector3D<float> b;
					Basis(n, out t, out b);
					float weightSum = 0.0f;
					float red = 0.0f;
					float green = 0.0f;
					float blue = 0.0f;
					for (int i = 0; i < Samples; i++)
					{
						float xi1 = (i + 0.5f) / Samples;
						float xi2 = RadicalInverse(i);
						float phi = 2.0f * (float)Math.PI * xi1;
						float cosTheta = (float)Math.Sqrt((1.0f - xi2) / (1.0f + (a2 - 1.0f) * xi2));
						float sinTheta = (float)Math.Sqrt(Math.Max(0.0f, 1.0f - cosTheta * cosTheta));
						Vector3D<float> h = Vector3D.Normalize(t * ((float)Math.Cos(phi) * sinTheta) + b * ((float)Math.Sin(phi) * sinTheta) + n * cosTheta);
						float voH = Vector3D.Dot(n, h);
						Vector3D<float> l = 2.0f * voH * h - n;
						float noL = Vector3D.Dot(n, l);
						if (noL <= 0.0f)
						{
							continue;
						}
						Vector3D<float> radiance = SampleEquirect(image, l);
						red += radiance.X * noL;
						green += radiance.Y * noL;
						blue += radiance.Z * noL;
						weightSum += noL;
					}
					int index = (y * size + x) * 3;
					if (weightSum > 1e-6f)
					{
						result[index] = red / weightSum;
						result[index + 1] = green / weightSum;
						result[index + 2] = blue / weightSum;
					}
					else
					{
						Vector3D<float> fallback = SampleEquirect(image, n);
						result[index] = fallback.X;
						result[index + 1] = fallback.Y;
						result[index + 2] = fallback.Z;
					}
				}
			}
			return result;
		}

		private static Vector3D<float> FaceDirection(int face, float u, float v)
		{
			switch (face)
			{
				case 0: return new Vector3D<float>(1.0f, -v, -u);
				case 1: return new Vector3D<float>(-1.0f, -v, u);
				case 2: return new Vector3D<float>(u, 1.0f, v);
				case 3: return new Vector3D<float>(u, -1.0f, -v);
				case 4: return new Vector3D<float>(u, -v, 1.0f);
				default: return new Vector3D<float>(-u, -v, -1.0f);
			}
		}

		private static void Basis(Vector3D<float> n, out Vector3D<float> t, out Vector3D<float> b)
		{
			Vector3D<float> up = Math.Abs(n.Y) > 0.999f ? Vector3D<float>.UnitZ : Vector3D<float>.UnitY;
			t = Vector3D.Normalize(Vector3D.Cross(up, n));
			b = Vector3D.Cross(n, t);
		}

		private static Vector3D<float> SampleEquirect(RgbeImage image, Vector3D<float> direction)
		{
			float u = (float)(Math.Atan2(direction.Z, direction.X) / (2.0 * Math.PI) + 0.5);
			float v = (float)(Math.Acos(Math.Max(-1.0f, Math.Min(1.0f, direction.Y))) / Math.PI);
			float x = u * image.Width - 0.5f;
			float y = v * image.Height - 0.5f;
			int x0 = (int)Math.Floor(x);
			int y0 = (int)Math.Floor(y);
			float fx = x - x0;
			float fy = y - y0;
			return new Vector3D<float>(
				Bilinear(image, x0, y0, fx, fy, 0),
				Bilinear(image, x0, y0, fx, fy, 1),
				Bilinear(image, x0, y0, fx, fy, 2));
		}

		private static float Bilinear(RgbeImage image, int x0, int y0, float fx, float fy, int channel)
		{
			int width = image.Width;
			int height = image.Height;
			int xa = ((x0 % width) + width) % width;
			int xb = (xa + 1) % width;
			int ya = Math.Max(0, Math.Min(height - 1, y0));
			int yb = Math.Max(0, Math.Min(height - 1, y0 + 1));
			float[] p = image.Pixels;
			float a = p[(ya * width + xa) * 3 + channel];
			float b = p[(ya * width + xb) * 3 + channel];
			float c = p[(yb * width + xa) * 3 + channel];
			float d = p[(yb * width + xb) * 3 + channel];
			return (a * (1.0f - fx) + b * fx) * (1.0f - fy) + (c * (1.0f - fx) + d * fx) * fy;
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

	}
}

