using System;
using System.Collections.Generic;
using OpenBveApi.Textures;
using OpenTK.Graphics.OpenGL;
using PixelFormat = OpenBveApi.Textures.PixelFormat;

namespace LibRender2.Textures
{
	/// <summary>One texture array: fixed size, RGBA8, identical wrap and mip chain for all layers.</summary>
	public struct TextureArrayBinding
	{
		/// <summary>GL texture name to bind</summary>
		public int Texture;
		/// <summary>Layer index inside that texture</summary>
		public int Layer;
	}

	/// <summary>Groups same-size, same-wrap textures into arrays; others keep 2D.</summary>
	public sealed class TextureArrayAtlas : IDisposable
	{
		/// <summary>GL_MAX_ARRAY_TEXTURE_LAYERS is at least 256 on every supported context</summary>
		private const int MaxLayers = 256;

		private readonly Dictionary<Key, Atlas> atlases = new Dictionary<Key, Atlas>();
		private bool disposed;

		/// <summary>Returns the atlas layer for a texture, or false to keep using 2D</summary>
		public bool TryGet(Texture texture, OpenGlTextureWrapMode wrap, out TextureArrayBinding binding)
		{
			binding = new TextureArrayBinding();
			if (texture == null || texture.Bytes == null || texture.Width <= 0 || texture.Height <= 0)
			{
				return false;
			}
			byte[] pixels = ToRgba(texture);
			if (pixels == null)
			{
				return false;
			}
			Key key = new Key(texture.Width, texture.Height, wrap);
			Atlas atlas;
			if (!atlases.TryGetValue(key, out atlas))
			{
				atlas = new Atlas(texture.Width, texture.Height, wrap);
				atlases.Add(key, atlas);
			}
			int layer;
			if (!atlas.TryAdd(texture, pixels, out layer))
			{
				return false;
			}
			binding.Texture = atlas.Texture;
			binding.Layer = layer;
			return true;
		}

		private static byte[] ToRgba(Texture texture)
		{
			byte[] source = texture.Bytes;
			int pixels = texture.Width * texture.Height;
			if (source == null || source.Length < pixels * 3)
			{
				return null;
			}
			byte[] result = new byte[pixels * 4];
			if (texture.PixelFormat == PixelFormat.RGBAlpha && source.Length >= pixels * 4)
			{
				Array.Copy(source, result, pixels * 4);
				return result;
			}
			if (texture.PixelFormat == PixelFormat.RGB)
			{
				for (int i = 0; i < pixels; i++)
				{
					result[i * 4] = source[i * 3];
					result[i * 4 + 1] = source[i * 3 + 1];
					result[i * 4 + 2] = source[i * 3 + 2];
					result[i * 4 + 3] = 255;
				}
				return result;
			}
			// Paletted and grayscale need the source palette / stride layout; keep 2D for those.
			return null;
		}

		public void Dispose()
		{
			if (!disposed)
			{
				foreach (Atlas atlas in atlases.Values)
				{
					atlas.Dispose();
				}
				atlases.Clear();
				disposed = true;
				GC.SuppressFinalize(this);
			}
		}

		private sealed class Atlas : IDisposable
		{
			private readonly Dictionary<Texture, int> layers = new Dictionary<Texture, int>();
			private readonly int width;
			private readonly int height;
			private int nextLayer = 1; // layer 0 is neutral white
			private bool disposed;

			public int Texture { get; private set; }

			public Atlas(int width, int height, OpenGlTextureWrapMode wrap)
			{
				this.width = width;
				this.height = height;
				GL.GenTextures(1, out int name);
				Texture = name;
				int levels = 1 + (int)Math.Floor(Math.Log(Math.Max(width, height), 2.0));
				TextureTarget target = TextureTarget.Texture2DArray;
				if (TextureBinder.DirectStateAccess)
				{
					GL.TextureStorage3D(name, levels, SizedInternalFormat.Rgba8, width, height, MaxLayers);
					GL.TextureParameter(name, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
					GL.TextureParameter(name, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
					GL.TextureParameter(name, TextureParameterName.TextureWrapS, Wrap(wrap, true));
					GL.TextureParameter(name, TextureParameterName.TextureWrapT, Wrap(wrap, false));
				}
				else
				{
					GL.BindTexture(target, name);
					if (TextureBinder.ImmutableStorage)
					{
						GL.TexStorage3D(TextureTarget3d.Texture2DArray, levels, SizedInternalFormat.Rgba8, width, height, MaxLayers);
					}
					else
					{
						GL.TexImage3D(target, 0, PixelInternalFormat.Rgba8, width, height, MaxLayers,
							0, OpenTK.Graphics.OpenGL.PixelFormat.Rgba, PixelType.UnsignedByte, IntPtr.Zero);
					}
					GL.TexParameter(target, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
					GL.TexParameter(target, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
					GL.TexParameter(target, TextureParameterName.TextureWrapS, Wrap(wrap, true));
					GL.TexParameter(target, TextureParameterName.TextureWrapT, Wrap(wrap, false));
					GL.BindTexture(target, 0);
				}
				byte[] white = new byte[width * height * 4];
				for (int i = 0; i < white.Length; i += 4)
				{
					white[i] = 255;
					white[i + 1] = 255;
					white[i + 2] = 255;
					white[i + 3] = 255;
				}
				Upload(0, white);
			}

			public bool TryAdd(Texture texture, byte[] pixels, out int layer)
			{
				if (layers.TryGetValue(texture, out layer))
				{
					return true;
				}
				if (nextLayer >= MaxLayers)
				{
					layer = -1;
					return false;
				}
				layer = nextLayer++;
				Upload(layer, pixels);
				layers.Add(texture, layer);
				return true;
			}

			private void Upload(int layer, byte[] pixels)
			{
				if (TextureBinder.DirectStateAccess)
				{
					GL.TextureSubImage3D(Texture, 0, 0, 0, layer, width, height, 1,
						OpenTK.Graphics.OpenGL.PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
					GL.GenerateTextureMipmap(Texture);
				}
				else
				{
					GL.BindTexture(TextureTarget.Texture2DArray, Texture);
					GL.TexSubImage3D(TextureTarget.Texture2DArray, 0, 0, 0, layer, width, height, 1,
						OpenTK.Graphics.OpenGL.PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
					GL.GenerateMipmap(GenerateMipmapTarget.Texture3D);
					GL.BindTexture(TextureTarget.Texture2DArray, 0);
				}
			}

			private static int Wrap(OpenGlTextureWrapMode wrap, bool horizontal)
			{
				bool repeat = horizontal
					? (wrap & OpenGlTextureWrapMode.RepeatClamp) != 0
					: (wrap & OpenGlTextureWrapMode.ClampRepeat) != 0;
				return (int)(repeat ? TextureWrapMode.Repeat : TextureWrapMode.ClampToEdge);
			}

			public void Dispose()
			{
				if (!disposed)
				{
					GL.DeleteTexture(Texture);
					disposed = true;
				}
			}
		}

		private struct Key : IEquatable<Key>
		{
			public readonly int Width;
			public readonly int Height;
			public readonly OpenGlTextureWrapMode Wrap;

			public Key(int width, int height, OpenGlTextureWrapMode wrap)
			{
				Width = width;
				Height = height;
				Wrap = wrap;
			}

			public bool Equals(Key other)
			{
				return Width == other.Width && Height == other.Height && Wrap == other.Wrap;
			}

			public override bool Equals(object obj)
			{
				return obj is Key && Equals((Key)obj);
			}

			public override int GetHashCode()
			{
				return Width * 397 ^ Height * 31 ^ (int)Wrap;
			}
		}
	}
}
