using System;
using Silk.NET.OpenGL;

namespace LibRender2
{
	/// <summary>
	/// Helper for sampler setup. On GL 4.5+ textures are bound with <c>glBindTextureUnit</c>,
	/// which targets a unit directly and leaves the global active-texture unit alone. On GL 4.1 the
	/// legacy ActiveTexture + BindTexture pair is used, so behaviour is identical on old contexts.
	/// Configured once from the detected capabilities in BaseRenderer.Initialize().
	/// </summary>
	/// <remarks>
	/// Fully migrated to Silk.NET.OpenGL (Phase 1, documentation/SilkNetMigration.md):
	/// signatures speak Silk enums and the bodies call <see cref="SilkNet.SilkGl.Context"/>.
	/// When that binding is unavailable every method is a no-op - the same degradation the
	/// already-migrated leaves use; the init log line "[Silk.NET.OpenGL] unavailable ..."
	/// is the diagnostic. Enum values are the GL constants themselves, so callers that
	/// only have OpenTK enum values can cast through <c>int</c> at the boundary.
	/// </remarks>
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
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			if (directStateAccess)
			{
				gl.BindTextureUnit((uint)unit, (uint)texture);
			}
			else
			{
				gl.ActiveTexture((TextureUnit)((int)TextureUnit.Texture0 + unit));
				gl.BindTexture(TextureTarget.Texture2D, (uint)texture);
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
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			gl.ActiveTexture(TextureUnit.Texture0);
		}

		/// <summary>Sets a texture's compare mode without binding it on GL 4.5+.</summary>
		public static void SetCompareMode(int texture, bool enabled)
		{
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			int mode = (int)(enabled ? TextureCompareMode.CompareRefToTexture : TextureCompareMode.None);
			if (directStateAccess)
			{
				gl.TextureParameterI((uint)texture, TextureParameterName.TextureCompareMode, ref mode);
			}
			else
			{
				gl.BindTexture(TextureTarget.Texture2D, (uint)texture);
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureCompareMode, mode);
			}
		}

		/// <summary>Uploads a byte image into an existing 2D texture without binding it on GL 4.5+.</summary>
		public static void SubImage2D(int texture, int width, int height, PixelFormat format, byte[] pixels)
		{
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null || pixels == null)
			{
				return;
			}
			unsafe
			{
				fixed (byte* pin = pixels)
				{
					if (directStateAccess)
					{
						gl.TextureSubImage2D((uint)texture, 0, 0, 0, (uint)width, (uint)height, format, PixelType.UnsignedByte, pin);
					}
					else
					{
						gl.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, (uint)width, (uint)height, format, PixelType.UnsignedByte, pin);
					}
				}
			}
		}

		/// <summary>Sets a texture parameter without binding on the DSA path.</summary>
		public static void SetParameter(int texture, TextureTarget target, TextureParameterName name, int value)
		{
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			if (directStateAccess)
			{
				gl.TextureParameter((uint)texture, name, value);
			}
			else
			{
				gl.BindTexture(target, (uint)texture);
				gl.TexParameter(target, name, value);
			}
		}

		/// <summary>Allocates a 2D texture: DSA on 4.5, immutable storage on 4.2, TexImage on 4.1.</summary>
		public static void Allocate2D(int texture, TextureTarget target, int levels,
			InternalFormat internalFormat, SizedInternalFormat sized, PixelFormat format, int width, int height)
		{
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			if (directStateAccess)
			{
				gl.TextureStorage2D((uint)texture, (uint)levels, sized, (uint)width, (uint)height);
			}
			else if (immutableStorage)
			{
				gl.TexStorage2D(target, (uint)levels, sized, (uint)width, (uint)height);
			}
			else
			{
				gl.BindTexture(target, (uint)texture);
				unsafe
				{
					gl.TexImage2D(target, 0, internalFormat, (uint)width, (uint)height, 0, format, PixelType.Float, (void*)IntPtr.Zero);
				}
				gl.BindTexture(target, 0);
			}
		}

		/// <summary>Uploads float pixels, avoiding a bind on the DSA path.</summary>
		public static void SubImage2D(int texture, TextureTarget target,
			InternalFormat internalFormat, PixelFormat format, int width, int height, float[] pixels)
		{
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null || pixels == null)
			{
				return;
			}
			unsafe
			{
				fixed (float* pin = pixels)
				{
					if (directStateAccess)
					{
						gl.TextureSubImage2D((uint)texture, 0, 0, 0, (uint)width, (uint)height, format, PixelType.Float, pin);
					}
					else
					{
						gl.BindTexture(target, (uint)texture);
						gl.TexSubImage2D(target, 0, 0, 0, (uint)width, (uint)height, format, PixelType.Float, pin);
						gl.BindTexture(target, 0);
					}
				}
			}
		}

		/// <summary>Allocates a cubemap: DSA/immutable storage once, or one TexImage per face on 4.1.</summary>
		public static void AllocateCube(int texture, int levels, int size, SizedInternalFormat sized)
		{
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			if (directStateAccess)
			{
				gl.TextureStorage2D((uint)texture, (uint)levels, sized, (uint)size, (uint)size);
			}
			else if (immutableStorage)
			{
				gl.TexStorage2D(TextureTarget.TextureCubeMap, (uint)levels, sized, (uint)size, (uint)size);
			}
		}

		/// <summary>Uploads one cubemap face. Amount of storage comes from AllocateCube or TexImage.</summary>
		public static void SubImageCube(int texture, int face, int level, int size,
			InternalFormat internalFormat, PixelFormat format, float[] pixels)
		{
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null || pixels == null)
			{
				return;
			}
			TextureTarget target = (TextureTarget)((int)TextureTarget.TextureCubeMapPositiveX + face);
			unsafe
			{
				fixed (float* pin = pixels)
				{
					if (directStateAccess)
					{
						gl.TextureSubImage3D((uint)texture, level, 0, 0, face, (uint)size, (uint)size, 1, format, PixelType.Float, pin);
					}
					else
					{
						gl.BindTexture(TextureTarget.TextureCubeMap, (uint)texture);
						if (immutableStorage)
						{
							gl.TexSubImage2D(target, level, 0, 0, (uint)size, (uint)size, format, PixelType.Float, pin);
						}
						else
						{
							gl.TexImage2D(target, level, internalFormat, (uint)size, (uint)size, 0, format, PixelType.Float, pin);
						}
						gl.BindTexture(TextureTarget.TextureCubeMap, 0);
					}
				}
			}
		}

		/// <summary>Binds a cubemap to a unit without disturbing the active unit on 4.5+.</summary>
		public static void BindCube(int unit, int texture)
		{
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			if (directStateAccess)
			{
				gl.BindTextureUnit((uint)unit, (uint)texture);
			}
			else
			{
				gl.ActiveTexture((TextureUnit)((int)TextureUnit.Texture0 + unit));
				gl.BindTexture(TextureTarget.TextureCubeMap, (uint)texture);
			}
		}

		/// <summary>Regenerates mipmaps of the given target without binding on GL 4.5+.</summary>
		public static void GenerateMipmap(int texture, TextureTarget target)
		{
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			if (directStateAccess)
			{
				gl.GenerateTextureMipmap((uint)texture);
				return;
			}
			gl.BindTexture(target, (uint)texture);
			gl.GenerateMipmap(target);
			gl.BindTexture(target, 0);
		}

		/// <summary>Regenerates a texture's mipmaps without binding it on GL 4.5+.</summary>
		public static void GenerateMipmap(int texture)
		{
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			if (directStateAccess)
			{
				gl.GenerateTextureMipmap((uint)texture);
			}
			else
			{
				gl.GenerateMipmap(TextureTarget.Texture2D);
			}
		}
	}
}
