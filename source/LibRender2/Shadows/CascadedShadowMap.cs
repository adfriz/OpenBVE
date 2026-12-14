using System;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;

namespace LibRender2.ShadowMapping
{
	/// <summary>
	/// One rectangular region of the shadow atlas, in texels. Origin is bottom-left (GL convention).
	/// </summary>
	public struct ShadowTile
	{
		public int X;
		public int Y;
		public int Size;

		public ShadowTile(int x, int y, int size)
		{
			X = x;
			Y = y;
			Size = size;
		}
	}

	/// <summary>
	/// Manages a single depth atlas holding up to four cascades. There is exactly one FBO and one
	/// depth texture; each cascade is rendered into its own tile via glViewport, and the shader
	/// remaps light-space UVs into that tile. This replaces the old one-FBO-per-cascade layout.
	/// </summary>
	/// <remarks>
	/// Migrated to Silk.NET.OpenGL (Phase 1, Option B): format/bind signatures speak Silk
	/// enums and calls go through <see cref="SilkGl.Context"/> (no-op when unavailable).
	/// </remarks>
	public class CascadedShadowMap : IDisposable
	{
		/// <summary>Number of cascades (shadow splits).</summary>
		public int CascadeCount { get; private set; }

		/// <summary>Requested base resolution, before any max-texture-size clamp.</summary>
		public int Resolution { get; private set; }

		/// <summary>Per-cascade tile resolutions (near cascades are sharper, far cascades cheaper).</summary>
		public int[] Resolutions { get; private set; }

		/// <summary>Tile rectangles in atlas texels, indexed by cascade.</summary>
		public ShadowTile[] Tiles { get; private set; }

		/// <summary>Atlas dimensions in texels.</summary>
		public int AtlasWidth { get; private set; }

		/// <summary>Atlas dimensions in texels.</summary>
		public int AtlasHeight { get; private set; }

		/// <summary>Framebuffer shared by every cascade.</summary>
		public int FBO { get; private set; }

		/// <summary>The single depth texture shared by every cascade.</summary>
		public int AtlasTexture { get; private set; }

		/// <summary>Per-cascade blurred-depth textures produced by the legacy GL 4.3 compute path.</summary>
		public int[] FilteredTextures { get; private set; }

		/// <summary>Whether the compute filter textures have been allocated.</summary>
		public bool FilteringEnabled { get; private set; }

		private InternalFormat depthFormat;
		private bool autoResolution;
		private int previousFramebuffer;

		/// <summary>
		/// Creates a cascaded shadow atlas.
		/// </summary>
		/// <param name="cascadeCount">Number of cascades (typically 2 to 4).</param>
		/// <param name="resolution">Resolution of the nearest cascade.</param>
		/// <param name="autoResolution">Whether farther cascades use progressively lower resolutions.</param>
		/// <param name="format">Depth texture precision; DepthComponent16 by default.</param>
		public CascadedShadowMap(int cascadeCount = 3, int resolution = 2048, bool autoResolution = true,
			InternalFormat format = InternalFormat.DepthComponent16)
		{
			Initialize(cascadeCount, resolution, autoResolution, format);
		}

		/// <summary>
		/// Recreates the atlas with new settings. Call this when the user changes shadow settings.
		/// </summary>
		public void Resize(int newCascadeCount, int newResolution, bool newAutoResolution, InternalFormat format)
		{
			Dispose();
			Initialize(newCascadeCount, newResolution, newAutoResolution, format);
			Console.WriteLine($"[CSM] Resized to {newCascadeCount} cascades, atlas {AtlasWidth}x{AtlasHeight} ({format})");
		}

		private void Initialize(int cascadeCount, int resolution, bool useAutoResolution, InternalFormat format)
		{
			CascadeCount = Math.Max(1, Math.Min(4, cascadeCount));
			Resolution = Math.Max(512, resolution);
			autoResolution = useAutoResolution;
			depthFormat = format;
			Resolutions = BuildResolutions(CascadeCount, Resolution, autoResolution);
			Tiles = new ShadowTile[CascadeCount];
			BuildTiles();

			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			AtlasTexture = (int)gl.GenTexture();
			gl.BindTexture(TextureTarget.Texture2D, (uint)AtlasTexture);
			PixelType uploadType = depthFormat == InternalFormat.DepthComponent16
				? PixelType.UnsignedShort
				: PixelType.UnsignedInt;
			unsafe
			{
				gl.TexImage2D(TextureTarget.Texture2D, 0, depthFormat, (uint)AtlasWidth, (uint)AtlasHeight, 0,
					PixelFormat.DepthComponent, uploadType, (void*)IntPtr.Zero);
			}
			gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
			gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
			gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToBorder);
			gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToBorder);
			// Anything outside the atlas reads as "fully lit".
			float[] borderColor = { 1.0f, 1.0f, 1.0f, 1.0f };
			unsafe
			{
				fixed (float* pin = borderColor)
				{
					gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureBorderColor, pin);
				}
			}
			// Enable hardware PCF (compare mode) on the whole atlas.
			gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureCompareMode,
				(int)TextureCompareMode.CompareRefToTexture);
			gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureCompareFunc, (int)GLEnum.Lequal);
			gl.BindTexture(TextureTarget.Texture2D, 0);

			FBO = (int)gl.GenFramebuffer();
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)FBO);
			gl.FramebufferTexture2D(FramebufferTarget.Framebuffer,
				FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, (uint)AtlasTexture, 0);
			gl.DrawBuffer(DrawBufferMode.None);
			gl.ReadBuffer(ReadBufferMode.None);

			GLEnum status = gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
			if ((int)status != 0x8CD5)
			{
				Console.Error.WriteLine($"[CSM] Shadow atlas FBO incomplete: {status}");
			}
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
		}

		/// <summary>
		/// Packs the cascade tiles into one texture. With auto resolution the near cascade owns the
		/// first row and the remaining (smaller) cascades sit side by side in a short second row.
		/// With uniform resolution they form a compact grid. The atlas is grown/shrunk to fit the
		/// driver's maximum texture size.
		/// </summary>
		private void BuildTiles()
		{
			int maxSize;
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.GetInteger(GetPName.MaxTextureSize, out maxSize);
			}
			else
			{
				maxSize = 0;
			}
			if (maxSize <= 0) maxSize = 4096;

			while (true)
			{
				int maxResolution = 0;
				for (int i = 0; i < CascadeCount; i++)
				{
					maxResolution = Math.Max(maxResolution, Resolutions[i]);
				}

				if (autoResolution)
				{
					int secondRowWidth = 0;
					int secondRowHeight = 0;
					for (int i = 1; i < CascadeCount; i++)
					{
						secondRowWidth += Resolutions[i];
						secondRowHeight = Math.Max(secondRowHeight, Resolutions[i]);
					}
					AtlasWidth = Math.Max(Resolutions[0], secondRowWidth);
					AtlasHeight = Resolutions[0] + secondRowHeight;
					Tiles[0] = new ShadowTile(0, 0, Resolutions[0]);
					int x = 0;
					for (int i = 1; i < CascadeCount; i++)
					{
						Tiles[i] = new ShadowTile(x, Resolutions[0], Resolutions[i]);
						x += Resolutions[i];
					}
				}
				else
				{
					AtlasWidth = maxResolution * Math.Min(2, CascadeCount);
					AtlasHeight = maxResolution * ((CascadeCount + 1) / 2);
					for (int i = 0; i < CascadeCount; i++)
					{
						Tiles[i] = new ShadowTile((i % 2) * maxResolution, (i / 2) * maxResolution, maxResolution);
					}
				}

				if (AtlasWidth <= maxSize && AtlasHeight <= maxSize) break;
				if (Resolution <= 512) break;
				Resolution = Math.Max(512, Resolution / 2);
				Resolutions = BuildResolutions(CascadeCount, Resolution, autoResolution);
				Console.Error.WriteLine($"[CSM] Atlas {AtlasWidth}x{AtlasHeight} exceeds max texture size {maxSize}; using {Resolution}px cascades");
			}
		}

		/// <summary>Binds the atlas FBO and resets the viewport to the full atlas for clearing.</summary>
		public void BindAtlasForWriting()
		{
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			// GL_FRAMEBUFFER_BINDING (0x8CA6) - Silk's GetPName has no FramebufferBinding member.
			gl.GetInteger(GetPName.DrawFramebufferBinding, out previousFramebuffer);
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)FBO);
			gl.Viewport(0, 0, (uint)AtlasWidth, (uint)AtlasHeight);
		}

		/// <summary>Points subsequent draws at one cascade's tile inside the atlas.</summary>
		public void SetCascadeViewport(int cascadeIndex)
		{
			ShadowTile tile = Tiles[cascadeIndex];
			SilkGl.Context?.Viewport(tile.X, tile.Y, (uint)tile.Size, (uint)tile.Size);
		}

		/// <summary>Restores the framebuffer that was bound before the shadow pass.</summary>
		public void Unbind()
		{
			SilkGl.Context?.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)previousFramebuffer);
		}

		/// <summary>Binds the single atlas to the shadow sampler unit.</summary>
		public void BindAtlasForReading(TextureUnit unit)
		{
			// TextureBinder takes a unit *index*, not a GL enum. Passing (int)unit sent
			// 33988 (GL_TEXTURE4) as an index, so the bind failed with INVALID_VALUE and
			// the atlas was never attached to the shadow unit: the sampler kept reading
			// whatever was there before (the 1x1 null depth map), every comparison saw
			// depth 0 and the whole scene rendered shadowed.
			TextureBinder.Bind((int)unit - (int)TextureUnit.Texture0, AtlasTexture);
		}

		/// <summary>
		/// Farther cascades step down in resolution when autoResolution is enabled (1x / 2x / 4x),
		/// with a 512px floor.
		/// </summary>
		private static int[] BuildResolutions(int cascadeCount, int baseResolution, bool useAutoResolution)
		{
			int[] resolutions = new int[cascadeCount];
			for (int i = 0; i < cascadeCount; i++)
			{
				int scale = useAutoResolution ? (i == 0 ? 1 : (i == 1 ? 2 : 4)) : 1;
				int resolution = baseResolution / scale;
				resolutions[i] = Math.Max(512, resolution);
			}
			return resolutions;
		}

		/// <summary>Switches the atlas between compare mode (hardware PCF) and raw depth reads.</summary>
		public void SetShadowCompareMode(bool enabled)
		{
			TextureBinder.SetCompareMode(AtlasTexture, enabled);
			if (!TextureBinder.DirectStateAccess)
			{
				SilkGl.Context?.BindTexture(TextureTarget.Texture2D, 0);
			}
			TextureBinder.ResetActiveUnit();
		}

		/// <summary>Allocates the float textures that receive the compute-blurred depth (legacy path).</summary>
		public void EnableFiltering()
		{
			if (FilteredTextures != null)
			{
				return;
			}
			FilteredTextures = new int[CascadeCount];
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			for (int i = 0; i < CascadeCount; i++)
			{
				FilteredTextures[i] = (int)gl.GenTexture();
				gl.BindTexture(TextureTarget.Texture2D, (uint)FilteredTextures[i]);
				unsafe
				{
					gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.R32f,
						(uint)Resolutions[i], (uint)Resolutions[i], 0, PixelFormat.Red, PixelType.Float, (void*)IntPtr.Zero);
				}
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
				gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
			}
			gl.BindTexture(TextureTarget.Texture2D, 0);
			FilteringEnabled = true;
		}

		/// <summary>Releases the compute filter textures and returns to the hardware PCF path.</summary>
		public void DisableFiltering()
		{
			if (FilteredTextures == null)
			{
				return;
			}
			GL gl = SilkGl.Context;
			for (int i = 0; i < FilteredTextures.Length; i++)
			{
				if (FilteredTextures[i] != 0)
				{
					gl?.DeleteTexture((uint)FilteredTextures[i]);
					FilteredTextures[i] = 0;
				}
			}
			FilteredTextures = null;
			FilteringEnabled = false;
		}

		/// <summary>Binds one blurred-depth texture as the compute shader's output image.</summary>
		public void BindFilteredForWriting(int cascadeIndex, int imageUnit)
		{
			SilkGl.Context?.BindImageTexture((uint)imageUnit, (uint)FilteredTextures[cascadeIndex], 0, false, 0,
				BufferAccessARB.WriteOnly, InternalFormat.R32f);
		}

		/// <summary>Binds all blurred-depth textures sequentially from the given texture unit.</summary>
		public void BindFilteredForReading(TextureUnit baseUnit)
		{
			TextureBinder.BindRange(baseUnit, FilteredTextures, CascadeCount);
		}

		public void Dispose()
		{
			DisableFiltering();
			GL gl = SilkGl.Context;
			if (gl != null)
			{
				if (FBO != 0)
				{
					gl.DeleteFramebuffer((uint)FBO);
					FBO = 0;
				}
				if (AtlasTexture != 0)
				{
					gl.DeleteTexture((uint)AtlasTexture);
					AtlasTexture = 0;
				}
			}
		}
	}
}
