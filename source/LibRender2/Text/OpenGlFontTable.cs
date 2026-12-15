using System;
using OpenBveApi.Math;
using OpenBveApi.Textures;
using SkiaSharp;

namespace LibRender2.Text
{
	/// <summary>Represents a table of 256 consecutive code points rendered into the same texture.
	/// Glyph rasterization is SkiaSharp-backed (formerly GDI+ MeasureString/DrawString).</summary>
	public class OpenGlFontTable : IDisposable
	{
		// --- members ---
		/// <summary>The characters stored in this table.</summary>
		public readonly OpenGlFontChar[] Characters;

		/// <summary>The texture that stores the characters.</summary>
		public readonly Texture Texture;

		// ReSharper disable once PrivateFieldCanBeConvertedToLocalVariable
		// Must remain, else will be disposed of by the GC as this is a separate assembly
		private readonly byte[] myBytes;
		/// <summary>The border around glyphs on the font bitmap</summary>
		private const int drawBorder = 20;
		/// <summary>The border used when calculating texture co-ordinates</summary>
		private const int coordinateBorder = 1;


		// --- constructors ---
		/// <summary>Creates a new table of characters.</summary>
		/// <param name="font">The font.</param>
		/// <param name="offset">The offset from codepoint U+0000.</param>
		public OpenGlFontTable(SKFont font, int offset)
		{
			/*
			 * Measure characters.
			 * Physical size = ink box that must fit in the cell (advance or ink extent, whichever is wider)
			 * Typographic size = advance + line height, used for cursor advance and line layout.
			 * */
			SKFontMetrics metrics = font.Metrics;
			float lineHeightFloat = metrics.Descent - metrics.Ascent + metrics.Leading;
			if (lineHeightFloat <= 0f)
			{
				lineHeightFloat = font.Size;
			}
			Vector2[] physicalSizes = new Vector2[256];
			Vector2[] typographicSizes = new Vector2[256];
			SKRect[] inkBounds = new SKRect[256];
			double lineHeight = 0;
			for (int i = 0; i < 256; i++)
			{
				string character = char.ConvertFromUtf32(offset + i);
				float advance = font.MeasureText(character, out SKRect bounds);
				inkBounds[i] = bounds;
				float physW = Math.Max(advance, bounds.Right - Math.Min(0f, bounds.Left));
				physicalSizes[i] = new Vector2((int)Math.Ceiling(physW), (int)Math.Ceiling(lineHeightFloat));
				typographicSizes[i] = new Vector2((int)Math.Ceiling(advance == 0f ? physW : advance), (int)Math.Ceiling(lineHeightFloat));

				if (typographicSizes[i].Y + drawBorder > lineHeight)
				{
					// Find line height here in case of an oversize glyph in non-zero line
					lineHeight = typographicSizes[i].Y + drawBorder;
				}
			}

			/*
			 * Find suitable bitmap dimensions.
			 *
			 * NOTE:
			 * Draw the characters with a 20px border around each character to prevent bleeding in some fonts with massive tails (e.g. Miama Nuera)
			 * however, use a 1px clamp on the texture border
			 *
			 * Massive tails may still overlap / glitch, but this gives us no bleed
			 * */

			double width = drawBorder;
			double height = drawBorder;
			double lineWidth = 0;

			Vector2[] coordinates = new Vector2[256];

			for (int i = 0; i < 256; i++)
			{
				if (i % 16 == 0)
				{
					// new line
					if (lineWidth > width)
					{
						width = lineWidth;
					}
					lineWidth = drawBorder;

					height += lineHeight;
				}

				coordinates[i] = new Vector2(lineWidth, height);

				lineWidth += physicalSizes[i].X + drawBorder;
			}

			if (lineWidth > width)
			{
				width = lineWidth;
			}
			height += lineHeight;
			width = (int)RoundToPowerOfTwo((uint)width);
			height = (int)RoundToPowerOfTwo((uint)height);

			/*
			 * Draw characters to bitmap.
			 * */
			Characters = new OpenGlFontChar[256];
			using (SKBitmap bitmap = new SKBitmap((int)width, (int)height, SKColorType.Bgra8888, SKAlphaType.Premul))
			{
				using (SKCanvas canvas = new SKCanvas(bitmap))
				{
					canvas.Clear(SKColors.Black);
					using (SKPaint paint = new SKPaint { Color = SKColors.White, IsAntialias = true })
					{
						for (int i = 0; i < 256; i++)
						{
							// Ink may overhang left of the origin (italics); shift right so it stays inside the cell.
							float drawX = (float)coordinates[i].X - Math.Min(0f, inkBounds[i].Left);
							float baselineY = (float)coordinates[i].Y - metrics.Ascent;
							canvas.DrawText(char.ConvertFromUtf32(offset + i), drawX, baselineY, SKTextAlign.Left, font, paint);
							double x0 = (coordinates[i].X - coordinateBorder) / width;
							double y0 = (coordinates[i].Y - coordinateBorder) / height;
							double x1 = (coordinates[i].X + physicalSizes[i].X + coordinateBorder) / width;
							double y1 = (coordinates[i].Y + physicalSizes[i].Y + coordinateBorder) / height;
							Characters[i] = new OpenGlFontChar(new Vector4(x0, y0, x1 - x0, y1 - y0), new Vector2(physicalSizes[i].X + 2.0 * coordinateBorder, physicalSizes[i].Y + 2.0 * coordinateBorder), typographicSizes[i]);
						}
					}
				}
				/*
				 * Copy the data from the bitmap to the array in BGRA format (packed rows).
				 */
				byte[] span = bitmap.GetPixelSpan().ToArray();
				myBytes = new byte[(int)width * (int)height * 4];
				for (int y = 0; y < (int)height; y++)
				{
					Buffer.BlockCopy(span, y * bitmap.RowBytes, myBytes, y * (int)width * 4, (int)width * 4);
				}
			}
			Texture = new Texture((int)width, (int)height, OpenBveApi.Textures.PixelFormat.RGBAlpha, myBytes, (OpenBveApi.Colors.Color24[])null);
		}

		/// <summary>Rounds the specified value to the next-highest power of two.</summary>
		/// <param name="value">The value.</param>
		/// <returns>The value rounded to the next-highest power of two.</returns>
		private static uint RoundToPowerOfTwo(uint value)
		{
			if (value == 0)
			{
				throw new ArgumentException("Unable to round a value of zero.", nameof(value));
			}

			value -= 1;

			for (int i = 1; i < sizeof(int) << 3; i <<= 1)
			{
				value |= value >> i;
			}

			return value + 1;
		}

		public void Dispose()
		{
			GC.SuppressFinalize(this);
		}
	}
}
