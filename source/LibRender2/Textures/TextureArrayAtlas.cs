using System;
using System.Collections.Generic;
using LibRender2.SilkNet;
using OpenBveApi.Textures;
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
	/// <remarks>Migrated to Silk.NET.OpenGL (Phase 1); when the binding is unavailable
	/// atlases get handle 0 and uploads no-op, so callers keep using 2D textures.</remarks>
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
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				int name = gl != null ? (int)gl.GenTexture() : 0;
				Texture = name;
				int levels = 1 + (int)Math.Floor(Math.Log(Math.Max(width, height), 2.0));
				Silk.NET.OpenGL.TextureTarget target = Silk.NET.OpenGL.TextureTarget.Texture2DArray;
				if (gl != null && TextureBinder.DirectStateAccess)
				{
					gl.TextureStorage3D((uint)name, (uint)levels, Silk.NET.OpenGL.SizedInternalFormat.Rgba8, (uint)width, (uint)height, (uint)MaxLayers);
					gl.TextureParameter((uint)name, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)Silk.NET.OpenGL.TextureMinFilter.LinearMipmapLinear);
					gl.TextureParameter((uint)name, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)Silk.NET.OpenGL.TextureMagFilter.Linear);
					gl.TextureParameter((uint)name, Silk.NET.OpenGL.TextureParameterName.TextureWrapS, Wrap(wrap, true));
					gl.TextureParameter((uint)name, Silk.NET.OpenGL.TextureParameterName.TextureWrapT, Wrap(wrap, false));
				}
				else if (gl != null)
				{
					gl.BindTexture(target, (uint)name);
					if (TextureBinder.ImmutableStorage)
					{
						gl.TexStorage3D(target, (uint)levels, Silk.NET.OpenGL.SizedInternalFormat.Rgba8, (uint)width, (uint)height, (uint)MaxLayers);
					}
					else
					{
						unsafe
						{
							gl.TexImage3D(target, 0, Silk.NET.OpenGL.InternalFormat.Rgba8, (uint)width, (uint)height, (uint)MaxLayers,
								0, Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.UnsignedByte, (void*)IntPtr.Zero);
						}
					}
					gl.TexParameter(target, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)Silk.NET.OpenGL.TextureMinFilter.LinearMipmapLinear);
					gl.TexParameter(target, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)Silk.NET.OpenGL.TextureMagFilter.Linear);
					gl.TexParameter(target, Silk.NET.OpenGL.TextureParameterName.TextureWrapS, Wrap(wrap, true));
					gl.TexParameter(target, Silk.NET.OpenGL.TextureParameterName.TextureWrapT, Wrap(wrap, false));
					gl.BindTexture(target, 0);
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
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				if (gl == null || pixels == null)
				{
					return;
				}
				unsafe
				{
					fixed (byte* pin = pixels)
					{
						if (TextureBinder.DirectStateAccess)
						{
							gl.TextureSubImage3D((uint)Texture, 0, 0, 0, layer, (uint)width, (uint)height, 1,
								Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.UnsignedByte, pin);
							gl.GenerateTextureMipmap((uint)Texture);
						}
						else
						{
							gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2DArray, (uint)Texture);
							gl.TexSubImage3D(Silk.NET.OpenGL.TextureTarget.Texture2DArray, 0, 0, 0, layer, (uint)width, (uint)height, 1,
								Silk.NET.OpenGL.PixelFormat.Rgba, Silk.NET.OpenGL.PixelType.UnsignedByte, pin);
							gl.GenerateMipmap(Silk.NET.OpenGL.TextureTarget.Texture3D);
							gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2DArray, 0);
						}
					}
				}
			}

			private static int Wrap(OpenGlTextureWrapMode wrap, bool horizontal)
			{
				bool repeat = horizontal
					? (wrap & OpenGlTextureWrapMode.RepeatClamp) != 0
					: (wrap & OpenGlTextureWrapMode.ClampRepeat) != 0;
				return (int)(repeat ? Silk.NET.OpenGL.TextureWrapMode.Repeat : Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
			}

			public void Dispose()
			{
				if (!disposed)
				{
					Silk.NET.OpenGL.GL gl = SilkGl.Context;
					if (gl != null && Texture != 0)
					{
						gl.DeleteTexture((uint)Texture);
					}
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
