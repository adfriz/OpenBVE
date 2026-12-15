using System.Drawing;
using System.IO;
using SkiaSharp;


namespace OpenBve
{
    /// <summary>Provides extension methods for working with images</summary>
    public static class ImageExtensions
    {
		/// <summary>Loads an image from a file, without locking the source file (legacy GDI path, still used by the preview pipeline).</summary>
		/// <param name="fileName">The filename to load</param>
		/// <returns>The new image</returns>
        public static Image FromFile(string fileName)
        {
	        Image image;
	        using (var tempBitmap = new Bitmap(fileName))
	        {
		        image = new Bitmap(tempBitmap);
	        }
			return image;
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
