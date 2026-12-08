using System;
using System.IO;
using System.Reflection;
using System.Text;

namespace LibRender2.Backgrounds
{
	/// <summary>
	/// Reads the baked cloud noise binaries embedded in the assembly. Every file has a
	/// fixed 28-byte header so a stamp mismatch fails loudly instead of uploading garbage.
	/// </summary>
	internal static class CloudNoise
	{
		internal const int HeaderSize = 28;
		private const int Version = 1;

		internal enum Kind
		{
			Shape = 0,
			Detail = 1,
			Weather = 2,
			Blue = 3
		}

		internal sealed class Asset
		{
			public Kind Type { get; }
			public int Width { get; }
			public int Height { get; }
			public int Depth { get; }
			public int Channels { get; }
			public byte[] Data { get; }

			public Asset(Kind type, int width, int height, int depth, int channels, byte[] data)
			{
				Type = type;
				Width = width;
				Height = height;
				Depth = depth;
				Channels = channels;
				Data = data;
			}
		}

		internal static bool TryLoad(string resourceName, Kind expected, out Asset asset)
		{
			asset = null;
			try
			{
				using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LibRender2." + resourceName))
				{
					if (stream == null) return false;

					bool Read(byte[] buffer) => ReadExactly(stream, buffer, 0, buffer.Length) == buffer.Length;
					var header = new byte[HeaderSize];
					if (!Read(header)) return false;

					if (Encoding.ASCII.GetString(header, 0, 4) != "VCLD" ||
					    BitConverter.ToInt32(header, 4) != Version ||
					    BitConverter.ToInt32(header, 8) != (int)expected)
					{
						return false;
					}

					int width = BitConverter.ToInt32(header, 12);
					int height = BitConverter.ToInt32(header, 16);
					int depth = BitConverter.ToInt32(header, 20);
					int channels = BitConverter.ToInt32(header, 24);
					if (width < 1 || height < 1 || depth < 1 || channels != 4) return false;

					long count = (long)width * height * depth * channels;
					if (count > int.MaxValue) return false;

					var data = new byte[(int)count];
					if (!Read(data)) return false;

					asset = new Asset(expected, width, height, depth, channels, data);
					return true;
				}
			}
			catch
			{
				return false;
			}
		}

		private static int ReadExactly(Stream stream, byte[] buffer, int offset, int count)
		{
			int read = 0;
			while (read < count)
			{
				int n = stream.Read(buffer, offset + read, count - read);
				if (n <= 0) break;
				read += n;
			}
			return read;
		}
	}
}
