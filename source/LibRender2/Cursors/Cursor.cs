using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using OpenBveApi.Interface;
using SkiaSharp;

namespace LibRender2
{
	/// <summary>An OS cursor image (custom bitmap or a standard cursor kind), applied via Silk input.
	/// Formerly OpenTK.MouseCursor; pixel data is straight RGBA rows copied from the source bitmap.
	/// Pixel extraction is SkiaSharp-backed (GDI replacement, first slice).</summary>
	public sealed class CursorImage
	{
		public int HotspotX;
		public int HotspotY;
		public int Width;
		public int Height;
		public byte[] Rgba;
		/// <summary>When true, this is a standard OS cursor (see <see cref="Standard"/>) and Rgba is unused.</summary>
		public bool IsStandard;
		public Silk.NET.Input.StandardCursor Standard;

		/// <summary>The default arrow cursor.</summary>
		public static readonly CursorImage Default = new CursorImage { IsStandard = true, Standard = Silk.NET.Input.StandardCursor.Default };

		/// <summary>Copies a Skia bitmap into straight (unpremultiplied) RGBA rows.</summary>
		internal static CursorImage FromSKBitmap(SKBitmap bitmap, int hotspotX, int hotspotY)
		{
			int w = bitmap.Width;
			int h = bitmap.Height;
			using (SKBitmap straight = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul))
			{
				using (SKCanvas canvas = new SKCanvas(straight))
				{
					canvas.DrawBitmap(bitmap, 0, 0, SKSamplingOptions.Default);
				}
				byte[] pixels = straight.GetPixelSpan().ToArray();
				byte[] rgba = new byte[w * h * 4];
				int rowBytes = straight.RowBytes;
				for (int y = 0; y < h; y++)
				{
					Buffer.BlockCopy(pixels, y * rowBytes, rgba, y * w * 4, w * 4);
				}
				return new CursorImage { HotspotX = hotspotX, HotspotY = hotspotY, Width = w, Height = h, Rgba = rgba };
			}
		}

#if NETFRAMEWORK || WINDOWS
		/// <summary>Compatibility shim for callers still decoding with GDI: converts via PNG round-trip to Skia.</summary>
		public static SKBitmap BitmapToSKBitmap(Bitmap bitmap)
		{
			using (MemoryStream stream = new MemoryStream())
			{
				bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
				stream.Position = 0;
				return SKBitmap.Decode(stream);
			}
		}
#endif

#if NETFRAMEWORK || WINDOWS
		/// <summary>Copies a GDI bitmap into straight RGBA rows (compatibility shim; prefer <see cref="FromSKBitmap"/>).</summary>
		internal static CursorImage FromBitmap(Bitmap bitmap, int hotspotX, int hotspotY)
		{
			using (SKBitmap skBitmap = BitmapToSKBitmap(bitmap))
			{
				return FromSKBitmap(skBitmap, hotspotX, hotspotY);
			}
		}
#endif
	}

	public class MouseCursor
	{
		internal readonly BaseRenderer Renderer;
		public readonly string FileName;
		public readonly CursorImage MyCursor;
		public readonly CursorImage MyCursorPlus;
		public readonly CursorImage MyCursorMinus;
#if NETFRAMEWORK || WINDOWS
		/// <summary>The source GDI image (only set by the Bitmap compatibility ctor).</summary>
		public readonly Image Image;
#endif

		internal MouseCursor(BaseRenderer renderer, string fileName, SKBitmap image)
		{
			Renderer = renderer;
			FileName = fileName;

			Assembly thisAssembly = Assembly.GetExecutingAssembly();
			using (Stream stream = thisAssembly.GetManifestResourceStream("OpenBve.plus.png"))
			{
				SKBitmap plus = stream != null ? SKBitmap.Decode(stream) : SKBitmap.Decode(OpenBveApi.Path.CombineFile(Renderer.fileSystem.GetDataFolder(), "Cursors\\Symbols\\plus.png"));
				using (plus)
				{
					MyCursorPlus = OverlaySymbol(image, plus);
				}
			}
			using (Stream stream = thisAssembly.GetManifestResourceStream("OpenBve.minus.png"))
			{
				SKBitmap minus = stream != null ? SKBitmap.Decode(stream) : SKBitmap.Decode(OpenBveApi.Path.CombineFile(Renderer.fileSystem.GetDataFolder(), "Cursors\\Symbols\\minus.png"));
				using (minus)
				{
					MyCursorMinus = OverlaySymbol(image, minus);
				}
			}

			MyCursor = CursorImage.FromSKBitmap(image, 5, 0);
		}

#if NETFRAMEWORK || WINDOWS
		/// <summary>Compatibility ctor for callers still decoding cursor images with GDI.</summary>
		public MouseCursor(BaseRenderer renderer, string fileName, Bitmap image)
			: this(renderer, fileName, CursorImage.BitmapToSKBitmap(image))
		{
			Image = image;
		}
#endif

		/// <summary>Draws the cursor image over a + / - symbol bitmap (symbol size wins, image stretched to it).</summary>
		private static CursorImage OverlaySymbol(SKBitmap image, SKBitmap symbol)
		{
			using (SKBitmap result = new SKBitmap(symbol.Width, symbol.Height, SKColorType.Bgra8888, SKAlphaType.Premul))
			{
				using (SKCanvas canvas = new SKCanvas(result))
				{
					canvas.DrawBitmap(image, new SKRect(0, 0, symbol.Width, symbol.Height), SKSamplingOptions.Default);
				}
				return CursorImage.FromSKBitmap(result, 5, 0);
			}
		}

		public enum Status
		{
			Default,
			Plus,
			Minus
		}

		public override string ToString()
		{
			return FileName;
		}
	}

	public static class AvailableCursors
	{
		public static readonly List<MouseCursor> CursorList = new List<MouseCursor>();
		public static CursorImage CurrentCursor;
		public static CursorImage CurrentCursorPlus;
		public static CursorImage CurrentCursorMinus;
		public static CursorImage ScrollCursor;
		public static CursorImage ResizeCursor;
		private static CursorImage verticalResizeCursor;
		private static CursorImage diagonalResizeCursor;
		private static CursorImage diagonalMirrorResizeCursor;
		private static CursorImage moveCursor;
		internal static BaseRenderer Renderer;
		public static void LoadCursorImages(BaseRenderer renderer, string CursorFolder)
		{
			Renderer = renderer;
			if (!Directory.Exists(CursorFolder))
			{
				Renderer.currentHost.AddMessage(MessageType.Error, true, "Failed to load the default cursor images- Falling back to embedded.");
				LoadEmbeddedCursorImages();
				return;
			}

			string[] CursorImageFiles = Directory.GetFiles(CursorFolder);

			foreach (string File in CursorImageFiles)
			{
				try
				{
					using (FileStream Fs = new FileStream(File, FileMode.Open, FileAccess.Read))
					using (SKBitmap image = SKBitmap.Decode(Fs))
					{
						if (File.EndsWith("scroll.png", StringComparison.InvariantCultureIgnoreCase))
						{
							MouseCursor c = new MouseCursor(Renderer, Path.GetFileName(File), image);
							ScrollCursor = c.MyCursor;
						}
						else
						{
							CursorList.Add(new MouseCursor(Renderer, Path.GetFileName(File), image));
						}
					}
				}
				catch
				{
					// ignored
				}
			}
		}

		private static void LoadEmbeddedCursorImages()
		{
			Assembly thisAssembly = Assembly.GetExecutingAssembly();
			using (Stream stream = thisAssembly.GetManifestResourceStream("OpenBve.nk.png"))
			{
				if (stream != null)
				{
					using (SKBitmap image = SKBitmap.Decode(stream))
					{
						CursorList.Add(new MouseCursor(Renderer, "nk.png", image));
					}
				}
			}
			Renderer.currentOptions.CursorFileName = "nk.png";
		}

		/// <summary>Gets a horizontal (west-east) resize cursor, loading resize_a_horizontal.png on first use</summary>
		public static CursorImage GetResizeCursor()
		{
			if (ResizeCursor == null)
			{
				ResizeCursor = LoadSymbolCursor("resize_a_horizontal.png") ?? CreateResizeCursor();
			}
			return ResizeCursor;
		}

		/// <summary>Gets a vertical (north-south) resize cursor.</summary>
		public static CursorImage GetVerticalResizeCursor()
		{
			if (verticalResizeCursor == null)
			{
				verticalResizeCursor = LoadSymbolCursor("resize_a_vertical.png") ?? GetResizeCursor();
			}
			return verticalResizeCursor;
		}

		/// <summary>Gets a diagonal resize cursor. Mirror is the north-east / south-west direction.</summary>
		public static CursorImage GetDiagonalResizeCursor(bool mirror = false)
		{
			if (mirror)
			{
				if (diagonalMirrorResizeCursor == null)
				{
					diagonalMirrorResizeCursor = LoadSymbolCursor("resize_a_diagonal_mirror.png") ?? GetResizeCursor();
				}
				return diagonalMirrorResizeCursor;
			}
			if (diagonalResizeCursor == null)
			{
				diagonalResizeCursor = LoadSymbolCursor("resize_a_diagonal.png") ?? GetResizeCursor();
			}
			return diagonalResizeCursor;
		}

		/// <summary>Gets a four-way move cursor for dragging window title bars.</summary>
		public static CursorImage GetMoveCursor()
		{
			if (moveCursor == null)
			{
				moveCursor = LoadSymbolCursor("resize_d_cross.png") ?? CreateMoveCursor();
			}
			return moveCursor;
		}

		/// <summary>Loads a cursor image from the Symbols folder of the data directory, or null if unavailable</summary>
		private static CursorImage LoadSymbolCursor(string fileName)
		{
			try
			{
				if (Renderer?.fileSystem == null) return null;
				string file = OpenBveApi.Path.CombineFile(Renderer.fileSystem.GetDataFolder(), "Cursors\\Symbols\\" + fileName);
				if (!File.Exists(file)) return null;
				using (SKBitmap bitmap = SKBitmap.Decode(file))
				{
					if (bitmap == null) return null;
					CursorImage cursor = CursorImage.FromSKBitmap(bitmap, bitmap.Width / 2, bitmap.Height / 2);
					return cursor;
				}
			}
			catch
			{
				return null;
			}
		}

		/// <summary>Procedurally draws a four-headed move cursor.</summary>
		private static CursorImage CreateMoveCursor()
		{
			const int size = 32;
			const int center = size / 2;
			using (SKBitmap bitmap = new SKBitmap(size, size, SKColorType.Bgra8888, SKAlphaType.Premul))
			{
				using (SKCanvas canvas = new SKCanvas(bitmap))
				{
					Point[][] arrows =
					{
						new[] { new Point(center, center - 11), new Point(center - 5, center - 5), new Point(center, center), new Point(center + 5, center - 5), new Point(center, center - 11) },
						new[] { new Point(center, center + 11), new Point(center - 5, center + 5), new Point(center, center), new Point(center + 5, center + 5), new Point(center, center + 11) },
						new[] { new Point(center - 11, center), new Point(center - 5, center - 5), new Point(center, center), new Point(center - 5, center + 5), new Point(center - 11, center) },
						new[] { new Point(center + 11, center), new Point(center + 5, center - 5), new Point(center, center), new Point(center + 5, center + 5), new Point(center + 11, center) }
					};
					using (SKPaint outline = new SKPaint { Color = SKColors.Black, StrokeWidth = 4f, StrokeJoin = SKStrokeJoin.Round, Style = SKPaintStyle.Stroke, IsAntialias = true })
					using (SKPaint fill = new SKPaint { Color = SKColors.White, StrokeWidth = 2f, StrokeJoin = SKStrokeJoin.Round, Style = SKPaintStyle.Stroke, IsAntialias = true })
					{
						foreach (Point[] arrow in arrows)
						{
							SKPath path = ToPath(arrow);
							canvas.DrawPath(path, outline);
							canvas.DrawPath(path, fill);
							path.Dispose();
						}
					}
				}
				return CursorImage.FromSKBitmap(bitmap, size / 2, size / 2);
			}
		}

		/// <summary>Procedurally draws a double-headed horizontal arrow cursor</summary>
		private static CursorImage CreateResizeCursor()
		{
			const int size = 32;
			const int cy = size / 2;
			using (SKBitmap bitmap = new SKBitmap(size, size, SKColorType.Bgra8888, SKAlphaType.Premul))
			{
				using (SKCanvas canvas = new SKCanvas(bitmap))
				{
					Point[] shaft = { new Point(10, cy), new Point(22, cy) };
					Point[] leftHead = { new Point(11, cy - 6), new Point(5, cy), new Point(11, cy + 6) };
					Point[] rightHead = { new Point(21, cy - 6), new Point(27, cy), new Point(21, cy + 6) };
					using (SKPaint outline = new SKPaint { Color = SKColors.Black, StrokeWidth = 5f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, Style = SKPaintStyle.Stroke, IsAntialias = true })
					using (SKPaint fill = new SKPaint { Color = SKColors.White, StrokeWidth = 2f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, Style = SKPaintStyle.Stroke, IsAntialias = true })
					{
						foreach (Point[] lines in new[] { shaft, leftHead, rightHead })
						{
							SKPath path = ToPath(lines);
							canvas.DrawPath(path, outline);
							canvas.DrawPath(path, fill);
							path.Dispose();
						}
					}
				}
				return CursorImage.FromSKBitmap(bitmap, size / 2, size / 2);
			}
		}

		private static SKPath ToPath(Point[] points)
		{
			SKPathBuilder builder = new SKPathBuilder();
			builder.MoveTo(points[0].X, points[0].Y);
			for (int i = 1; i < points.Length; i++)
			{
				builder.LineTo(points[i].X, points[i].Y);
			}
			return builder.Detach();
		}
	}
}
