using System.Drawing;
using System.IO;
using SkiaSharp;


namespace OpenBve
{
    /// <summary>Provides extension methods for working with images</summary>
    public static class ImageExtensions
    {
		/// <summary>Converts a GDI image to a Skia bitmap via PNG round-trip (for APIs still returning GDI images).</summary>
		/// <param name="image">The image to convert (caller keeps ownership).</param>
		/// <returns>The new bitmap (caller owns it), or null if the image is null.</returns>
		public static SKBitmap ImageToSKBitmap(Image image)
		{
			if (image == null) return null;
			using (MemoryStream ms = new MemoryStream())
			{
				image.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
				ms.Position = 0;
				return SKBitmap.Decode(ms);
			}
		}

		/// <summary>Loads an image from a file as a Skia bitmap, without locking the source file.</summary>
		/// <param name="fileName">The filename to load</param>
		/// <returns>The new bitmap (caller owns it), or null if the file could not be decoded.</returns>
		public static SKBitmap FromFileSkia(string fileName)
		{
			using (FileStream fs = File.OpenRead(fileName))
			{
				return SKBitmap.Decode(fs);
			}
		}
    }
}
