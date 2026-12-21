using System.IO;
using SkiaSharp;


namespace OpenBve
{
    /// <summary>Provides extension methods for working with images</summary>
    public static class ImageExtensions
    {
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
