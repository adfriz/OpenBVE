using System;
using OpenTK.Graphics.OpenGL;

namespace LibRender2
{
	/// <summary>
	/// Helper for sampler setup. On GL 4.5+ textures are bound with <see cref="GL.BindTextureUnit"/>,
	/// which targets a unit directly and leaves the global active-texture unit alone. On GL 4.1 the
	/// legacy ActiveTexture + BindTexture pair is used, so behaviour is identical on old contexts.
	/// Configured once from the detected capabilities in BaseRenderer.Initialize().
	/// </summary>
	public static class TextureBinder
	{
		private static bool directStateAccess;
		private static bool immutableStorage;

		/// <summary>True when the current context uses the GL 4.5 direct state access path.</summary>
		public static bool DirectStateAccess
		{
			get { return directStateAccess; }
		}

		/// <summary>True when immutable texture storage (GL 4.2+) is available.</summary>
		public static bool ImmutableStorage
		{
			get { return immutableStorage; }
		}

		public static void Configure(GlCapabilities capabilities)
		{
			directStateAccess = capabilities != null && capabilities.SupportsDirectStateAccess;
			immutableStorage = capabilities != null && capabilities.SupportsImmutableTextures;
		}

		/// <summary>Binds a 2D texture to a numbered texture unit.</summary>
		public static void Bind(int unit, int texture)
		{
			if (directStateAccess)
			{
				GL.BindTextureUnit(unit, texture);
			}
			else
			{
				GL.ActiveTexture((TextureUnit)((int)TextureUnit.Texture0 + unit));
				GL.BindTexture(TextureTarget.Texture2D, texture);
			}
		}

		/// <summary>Binds consecutive textures starting at <paramref name="baseUnit"/>.</summary>
		public static void BindRange(TextureUnit baseUnit, int[] textures, int count)
		{
			int first = (int)baseUnit - (int)TextureUnit.Texture0;
			for (int i = 0; i < count; i++)
			{
				Bind(first + i, textures[i]);
			}
			ResetActiveUnit();
		}

		/// <summary>
		/// Restores the legacy active-texture unit to 0 after a batch of binds.
		/// </summary>
		/// <remarks>
		/// DSA binds (<c>glBindTextureUnit</c>) do not move the active unit, but legacy
		/// <c>glActiveTexture</c>/<c>glBindTexture</c> callers mixed in with them do — diagnostic
		/// read-backs, texture uploads and the per-face albedo binds all assume unit 0 is active.
		/// Skipping the reset on the DSA path therefore left the active unit at whatever a
		/// diagnostic loop last queried (15 for the sky dome), and every subsequent legacy bind
		/// landed on that unit while the default shader sampled the fallback texture left on
		/// unit 0, discarding the whole scene. Always reset; the call is a no-op when already 0.
		/// </remarks>
		public static void ResetActiveUnit()
		{
			GL.ActiveTexture(TextureUnit.Texture0);
		}

		/// <summary>Sets a texture's compare mode without binding it on GL 4.5+.</summary>
		public static void SetCompareMode(int texture, bool enabled)
		{
			int mode = (int)(enabled ? TextureCompareMode.CompareRefToTexture : TextureCompareMode.None);
			if (directStateAccess)
			{
				int[] parameter = { mode };
				GL.TextureParameterI(texture, TextureParameterName.TextureCompareMode, parameter);
			}
			else
			{
				GL.BindTexture(TextureTarget.Texture2D, texture);
				GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureCompareMode, mode);
			}
		}

		/// <summary>Uploads a byte image into an existing 2D texture without binding it on GL 4.5+.</summary>
		public static void SubImage2D(int texture, int width, int height, PixelFormat format, byte[] pixels)
		{
			if (directStateAccess)
			{
				GL.TextureSubImage2D(texture, 0, 0, 0, width, height, format, PixelType.UnsignedByte, pixels);
			}
			else
			{
				GL.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, width, height, format, PixelType.UnsignedByte, pixels);
			}
		}

		/// <summary>Sets a texture parameter without binding on the DSA path.</summary>
		public static void SetParameter(int texture, TextureTarget target, TextureParameterName name, int value)
		{
			if (directStateAccess)
			{
				GL.TextureParameter(texture, name, value);
			}
			else
			{
				GL.BindTexture(target, texture);
				GL.TexParameter(target, name, value);
			}
		}

		/// <summary>Allocates a 2D texture: DSA on 4.5, immutable storage on 4.2, TexImage on 4.1.</summary>
		public static void Allocate2D(int texture, TextureTarget target, int levels,
			PixelInternalFormat internalFormat,SizedInternalFormat sized, PixelFormat format, int width, int height)
		{
			if (directStateAccess)
			{
				GL.TextureStorage2D(texture, levels, sized, width, height);
			}
			else if (immutableStorage)
			{
				GL.TexStorage2D((TextureTarget2d)(int)target, levels, sized, width, height);
			}
			else
			{
				GL.BindTexture(target, texture);
				GL.TexImage2D(target, 0, internalFormat, width, height, 0, format, PixelType.Float, IntPtr.Zero);
				GL.BindTexture(target, 0);
			}
		}

		/// <summary>Uploads float pixels, avoiding a bind on the DSA path.</summary>
		public static void SubImage2D(int texture, TextureTarget target,
			PixelInternalFormat internalFormat,PixelFormat format, int width, int height, float[] pixels)
		{
			if (directStateAccess)
			{
				GL.TextureSubImage2D(texture, 0, 0, 0, width, height, format, PixelType.Float, pixels);
			}
			else
			{
				GL.BindTexture(target, texture);
				GL.TexSubImage2D(target, 0, 0, 0, width, height, format, PixelType.Float, pixels);
				GL.BindTexture(target, 0);
			}
		}

		/// <summary>Allocates a cubemap: DSA/immutable storage once, or one TexImage per face on 4.1.</summary>
		public static void AllocateCube(int texture, int levels, int size, SizedInternalFormat sized)
		{
			if (directStateAccess)
			{
				GL.TextureStorage2D(texture, levels, sized, size, size);
			}
			else if (immutableStorage)
			{
				GL.TexStorage2D(TextureTarget2d.TextureCubeMap, levels, sized, size, size);
			}
		}

		/// <summary>Uploads one cubemap face. Amount of storage comes from AllocateCube or TexImage.</summary>
		public static void SubImageCube(int texture, int face, int level, int size,
			PixelInternalFormat internalFormat,PixelFormat format, float[] pixels)
		{
			TextureTarget target = (TextureTarget)((int)TextureTarget.TextureCubeMapPositiveX + face);
			if (directStateAccess)
			{
				GL.TextureSubImage3D(texture, level, 0, 0, face, size, size, 1, format, PixelType.Float, pixels);
			}
			else
			{
				GL.BindTexture(TextureTarget.TextureCubeMap, texture);
				if (immutableStorage)
				{
					GL.TexSubImage2D(target, level, 0, 0, size, size, format, PixelType.Float, pixels);
				}
				else
				{
					GL.TexImage2D(target, level, internalFormat, size, size, 0, format, PixelType.Float, pixels);
				}
				GL.BindTexture(TextureTarget.TextureCubeMap, 0);
			}
		}

		/// <summary>Binds a cubemap to a unit without disturbing the active unit on 4.5+.</summary>
		public static void BindCube(int unit, int texture)
		{
			if (directStateAccess)
			{
				GL.BindTextureUnit(unit, texture);
			}
			else
			{
				GL.ActiveTexture((TextureUnit)((int)TextureUnit.Texture0 + unit));
				GL.BindTexture(TextureTarget.TextureCubeMap, texture);
			}
		}

		/// <summary>Regenerates mipmaps of the given target without binding on GL 4.5+.</summary>
		public static void GenerateMipmap(int texture, TextureTarget target)
		{
			if (directStateAccess)
			{
				GL.GenerateTextureMipmap(texture);
				return;
			}
			GL.BindTexture(target, texture);
			GL.GenerateMipmap(target == TextureTarget.TextureCubeMap
				? GenerateMipmapTarget.TextureCubeMap : GenerateMipmapTarget.Texture2D);
			GL.BindTexture(target, 0);
		}

		/// <summary>Regenerates a texture's mipmaps without binding it on GL 4.5+.</summary>
		public static void GenerateMipmap(int texture)
		{
			if (directStateAccess)
			{
				GL.GenerateTextureMipmap(texture);
			}
			else
			{
				GL.GenerateMipmap(GenerateMipmapTarget.Texture2D);
			}
		}
	}
}
