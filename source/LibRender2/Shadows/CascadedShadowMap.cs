using System;
using OpenTK.Graphics.OpenGL;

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

		private PixelInternalFormat depthFormat;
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
			PixelInternalFormat format = PixelInternalFormat.DepthComponent16)
		{
			Initialize(cascadeCount, resolution, autoResolution, format);
		}

		/// <summary>
		/// Recreates the atlas with new settings. Call this when the user changes shadow settings.
		/// </summary>
		public void Resize(int newCascadeCount, int newResolution, bool newAutoResolution, PixelInternalFormat format)
		{
			Dispose();
			Initialize(newCascadeCount, newResolution, newAutoResolution, format);
			Console.WriteLine($"[CSM] Resized to {newCascadeCount} cascades, atlas {AtlasWidth}x{AtlasHeight} ({format})");
		}

		private void Initialize(int cascadeCount, int resolution, bool useAutoResolution, PixelInternalFormat format)
		{
			CascadeCount = Math.Max(1, Math.Min(4, cascadeCount));
			Resolution = Math.Max(512, resolution);
			autoResolution = useAutoResolution;
			depthFormat = format;
			Resolutions = BuildResolutions(CascadeCount, Resolution, autoResolution);
			Tiles = new ShadowTile[CascadeCount];
			BuildTiles();

			AtlasTexture = GL.GenTexture();
			GL.BindTexture(TextureTarget.Texture2D, AtlasTexture);
			PixelType uploadType = depthFormat == PixelInternalFormat.DepthComponent16
				? PixelType.UnsignedShort
				: PixelType.UnsignedInt;
			GL.TexImage2D(TextureTarget.Texture2D, 0, depthFormat, AtlasWidth, AtlasHeight, 0,
				PixelFormat.DepthComponent, uploadType, IntPtr.Zero);
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToBorder);
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToBorder);
			// Anything outside the atlas reads as "fully lit".
			float[] borderColor = { 1.0f, 1.0f, 1.0f, 1.0f };
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureBorderColor, borderColor);
			// Enable hardware PCF (compare mode) on the whole atlas.
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureCompareMode,
				(int)TextureCompareMode.CompareRefToTexture);
			GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureCompareFunc, (int)All.Lequal);
			GL.BindTexture(TextureTarget.Texture2D, 0);

			FBO = GL.GenFramebuffer();
			GL.BindFramebuffer(FramebufferTarget.Framebuffer, FBO);
			GL.FramebufferTexture2D(FramebufferTarget.Framebuffer,
				FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, AtlasTexture, 0);
			GL.DrawBuffer(DrawBufferMode.None);
			GL.ReadBuffer(ReadBufferMode.None);

			var status = GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
			if (status != FramebufferErrorCode.FramebufferComplete)
			{
				Console.Error.WriteLine($"[CSM] Shadow atlas FBO incomplete: {status}");
			}
			GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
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
			GL.GetInteger(GetPName.MaxTextureSize, out maxSize);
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
			GL.GetInteger(GetPName.FramebufferBinding, out previousFramebuffer);
			GL.BindFramebuffer(FramebufferTarget.Framebuffer, FBO);
			GL.Viewport(0, 0, AtlasWidth, AtlasHeight);
		}

		/// <summary>Points subsequent draws at one cascade's tile inside the atlas.</summary>
		public void SetCascadeViewport(int cascadeIndex)
		{
			ShadowTile tile = Tiles[cascadeIndex];
			GL.Viewport(tile.X, tile.Y, tile.Size, tile.Size);
		}

		/// <summary>Restores the framebuffer that was bound before the shadow pass.</summary>
		public void Unbind()
		{
			GL.BindFramebuffer(FramebufferTarget.Framebuffer, previousFramebuffer);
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
				GL.BindTexture(TextureTarget.Texture2D, 0);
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
			for (int i = 0; i < CascadeCount; i++)
			{
				FilteredTextures[i] = GL.GenTexture();
				GL.BindTexture(TextureTarget.Texture2D, FilteredTextures[i]);
				GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.R32f,
					Resolutions[i], Resolutions[i], 0, PixelFormat.Red, PixelType.Float, IntPtr.Zero);
				GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
				GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
				GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
				GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
			}
			GL.BindTexture(TextureTarget.Texture2D, 0);
			FilteringEnabled = true;
		}

		/// <summary>Releases the compute filter textures and returns to the hardware PCF path.</summary>
		public void DisableFiltering()
		{
			if (FilteredTextures == null)
			{
				return;
			}
			for (int i = 0; i < FilteredTextures.Length; i++)
			{
				if (FilteredTextures[i] != 0)
				{
					GL.DeleteTexture(FilteredTextures[i]);
					FilteredTextures[i] = 0;
				}
			}
			FilteredTextures = null;
			FilteringEnabled = false;
		}

		/// <summary>Binds one blurred-depth texture as the compute shader's output image.</summary>
		public void BindFilteredForWriting(int cascadeIndex, int imageUnit)
		{
			GL.BindImageTexture(imageUnit, FilteredTextures[cascadeIndex], 0, false, 0,
				TextureAccess.WriteOnly, SizedInternalFormat.R32f);
		}

		/// <summary>Binds all blurred-depth textures sequentially from the given texture unit.</summary>
		public void BindFilteredForReading(TextureUnit baseUnit)
		{
			TextureBinder.BindRange(baseUnit, FilteredTextures, CascadeCount);
		}

		public void Dispose()
		{
			DisableFiltering();
			if (FBO != 0)
			{
				GL.DeleteFramebuffer(FBO);
				FBO = 0;
			}
			if (AtlasTexture != 0)
			{
				GL.DeleteTexture(AtlasTexture);
				AtlasTexture = 0;
			}
		}
	}
}
