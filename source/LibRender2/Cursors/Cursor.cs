using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using OpenBveApi.Interface;

namespace LibRender2
{
	/// <summary>An OS cursor image (custom bitmap or a standard cursor kind), applied via Silk input.
	/// Formerly OpenTK.MouseCursor; pixel data is straight RGBA rows copied from the source bitmap.</summary>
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

		/// <summary>Copies a GDI bitmap (32bpp premultiplied BGRA) into straight RGBA rows.</summary>
		internal static CursorImage FromBitmap(Bitmap bitmap, int hotspotX, int hotspotY)
		{
			int w = bitmap.Width;
			int h = bitmap.Height;
			byte[] rgba = new byte[w * h * 4];
			BitmapData data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
			try
			{
				int stride = Math.Abs(data.Stride);
				byte[] scan = new byte[stride * h];
				System.Runtime.InteropServices.Marshal.Copy(data.Scan0, scan, 0, scan.Length);
				for (int y = 0; y < h; y++)
				{
					int srcRow = y * stride;
					for (int x = 0; x < w; x++)
					{
						int s = srcRow + x * 4;
						int d = (y * w + x) * 4;
						rgba[d] = scan[s + 2];
						rgba[d + 1] = scan[s + 1];
						rgba[d + 2] = scan[s];
						rgba[d + 3] = scan[s + 3];
					}
				}
			}
			finally
			{
			}
			return new CursorImage { HotspotX = hotspotX, HotspotY = hotspotY, Width = w, Height = h, Rgba = rgba };
		}
	}

	public class MouseCursor
	{
		internal readonly BaseRenderer Renderer;
		public readonly string FileName;
		public readonly CursorImage MyCursor;
		public readonly CursorImage MyCursorPlus;
		public readonly CursorImage MyCursorMinus;
		public readonly Image Image;

		public MouseCursor(BaseRenderer renderer, string fileName, Bitmap image)
		{
			Renderer = renderer;
			FileName = fileName;
			Image = image;

			Assembly thisAssembly = Assembly.GetExecutingAssembly();
			using (Stream stream = thisAssembly.GetManifestResourceStream("OpenBve.plus.png"))
			{
				if (stream != null)
				{
					Bitmap Plus = new Bitmap(stream);
					using (Graphics g = Graphics.FromImage(Plus))
					{
						g.DrawImage(image, 0.0f, 0.0f, image.Width, image.Height);
						MyCursorPlus = CursorImage.FromBitmap(Plus, 5, 0);
					}
				}
				else
				{
					Bitmap Plus = new Bitmap(OpenBveApi.Path.CombineFile(Renderer.fileSystem.GetDataFolder(), "Cursors\\Symbols\\plus.png"));
					using (Graphics g = Graphics.FromImage(Plus))
					{
						g.DrawImage(image, 0.0f, 0.0f, image.Width, image.Height);
						MyCursorPlus = CursorImage.FromBitmap(Plus, 5, 0);
					}
				}
			}
			using (Stream stream = thisAssembly.GetManifestResourceStream("OpenBve.minus.png"))
			{
				if (stream != null)
				{
					Bitmap Minus = new Bitmap(stream);
					using (Graphics g = Graphics.FromImage(Minus))
					{
						g.DrawImage(image, 0.0f, 0.0f, image.Width, image.Height);
						MyCursorMinus = CursorImage.FromBitmap(Minus, 5, 0);
					}
				}
				else
				{
					Bitmap Minus = new Bitmap(OpenBveApi.Path.CombineFile(Renderer.fileSystem.GetDataFolder(), "Cursors\\Symbols\\minus.png"));
					using (Graphics g = Graphics.FromImage(Minus))
					{
						g.DrawImage(image, 0.0f, 0.0f, image.Width, image.Height);
						MyCursorMinus = CursorImage.FromBitmap(Minus, 5, 0);
					}
				}
			}

			{
				MyCursor = CursorImage.FromBitmap(image, 5, 0);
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
					using (FileStream Fs= new FileStream(File, FileMode.Open, FileAccess.Read))
					{
						if (File.EndsWith("scroll.png", StringComparison.InvariantCultureIgnoreCase))
						{
							Bitmap Image = new Bitmap(Fs);
							MouseCursor c = new MouseCursor(Renderer, Path.GetFileName(File), Image);
							ScrollCursor = c.MyCursor;
						}
						else
						{
							Bitmap Image = new Bitmap(Fs);
							CursorList.Add(new MouseCursor(Renderer, Path.GetFileName(File), Image));	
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
					Bitmap Image = new Bitmap(stream);
					CursorList.Add(new MouseCursor(Renderer, "nk.png", Image));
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
				using (Bitmap bitmap = new Bitmap(file))
				{
					CursorImage cursor = CursorImage.FromBitmap(bitmap, bitmap.Width / 2, bitmap.Height / 2);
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
			using (Bitmap bitmap = new Bitmap(size, size, PixelFormat.Format32bppPArgb))
			{
				using (Graphics g = Graphics.FromImage(bitmap))
				{
					g.Clear(Color.Transparent);
					g.SmoothingMode = SmoothingMode.AntiAlias;
					Point[][] arrows =
					{
						new[] { new Point(center, center - 11), new Point(center - 5, center - 5), new Point(center, center), new Point(center + 5, center - 5), new Point(center, center - 11) },
						new[] { new Point(center, center + 11), new Point(center - 5, center + 5), new Point(center, center), new Point(center + 5, center + 5), new Point(center, center + 11) },
						new[] { new Point(center - 11, center), new Point(center - 5, center - 5), new Point(center, center), new Point(center - 5, center + 5), new Point(center - 11, center) },
						new[] { new Point(center + 11, center), new Point(center + 5, center - 5), new Point(center, center), new Point(center + 5, center + 5), new Point(center + 11, center) }
					};
					using (Pen outline = new Pen(Color.Black, 4f) { LineJoin = LineJoin.Round })
					using (Pen fill = new Pen(Color.White, 2f) { LineJoin = LineJoin.Round })
					{
						foreach (Point[] arrow in arrows)
						{
							g.DrawLines(outline, arrow);
							g.DrawLines(fill, arrow);
						}
					}
				}
				CursorImage cursor = CursorImage.FromBitmap(bitmap, size / 2, size / 2);
				return cursor;
			}
		}

		/// <summary>Procedurally draws a double-headed horizontal arrow cursor</summary>
		private static CursorImage CreateResizeCursor()
		{
			const int size = 32;
			const int cy = size / 2;
			using (Bitmap bitmap = new Bitmap(size, size, PixelFormat.Format32bppPArgb))
			{
				using (Graphics g = Graphics.FromImage(bitmap))
				{
					g.Clear(Color.Transparent);
					g.SmoothingMode = SmoothingMode.AntiAlias;
					Point[] shaft = { new Point(10, cy), new Point(22, cy) };
					Point[] leftHead = { new Point(11, cy - 6), new Point(5, cy), new Point(11, cy + 6) };
					Point[] rightHead = { new Point(21, cy - 6), new Point(27, cy), new Point(21, cy + 6) };
					using (Pen outline = new Pen(Color.Black, 5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
					using (Pen fill = new Pen(Color.White, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
					{
						foreach (Point[] lines in new[] { shaft, leftHead, rightHead })
						{
							g.DrawLines(outline, lines);
							g.DrawLines(fill, lines);
						}
					}
				}
				CursorImage cursor = CursorImage.FromBitmap(bitmap, size / 2, size / 2);
				return cursor;
			}
		}
	}
}



