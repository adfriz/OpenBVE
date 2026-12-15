#pragma warning disable 169, 414, IDE0052 //We don't use a bunch of fields, but keep them in case required later
// ReSharper disable NotAccessedField.Local
// ReSharper disable UnusedMember.Local
using System;
using System.Collections.Generic;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using OpenBveApi.Hosts;
using PixelFormat = System.Drawing.Imaging.PixelFormat;

namespace Texture.Tga
{
	public partial class Plugin
	{
		//Extension area information
		private int ExtensionAreaSize;
        //Date, time, author name, job name, job time and comments not needed....
        //Version number
        private Color ExtensionAreaKeyColor;
        private int PixelAspectRatioNumerator;
		private int PixelAspectRatioDenominator;
		private int GammaNumerator;
		private int GammaDenominator;
		private int ColorCorrectionOffset;
		private int PostageStampOffset;
		private int ScanLineOffset;
		private int AttributesType;


		//Basic footer information
		private bool NewTGA;
		private int ExtensionAreaOffset;
		private int DeveloperDirectoryOffset;
		private string ReservedCharacter;
		//Basic header information
		private byte ImageIDLength;
		private byte PixelDepth;
		private byte ImageDescriptor;
		private bool HasColorMap;
		private int AttributeBits;
		private VerticalTransferOrder verticalTransferOrder;
		private HorizontalTransferOrder horizontalTransferOrder;

		internal FirstPixelDestination FirstPixelDestination
		{
			get
			{
				if (verticalTransferOrder == VerticalTransferOrder.Unknown || horizontalTransferOrder == HorizontalTransferOrder.Unknown)
				{
					return FirstPixelDestination.Unknown;
				}
				if (verticalTransferOrder == VerticalTransferOrder.Bottom && horizontalTransferOrder == HorizontalTransferOrder.Left)
				{
					return FirstPixelDestination.BottomLeft;
				}
				if (verticalTransferOrder == VerticalTransferOrder.Bottom && horizontalTransferOrder == HorizontalTransferOrder.Right)
				{
					return FirstPixelDestination.BottomRight;
				}
				if (verticalTransferOrder == VerticalTransferOrder.Top && horizontalTransferOrder == HorizontalTransferOrder.Left)
				{
					return FirstPixelDestination.TopLeft;
				}
				return FirstPixelDestination.TopRight;
			}
		}

		private string ImageID;
		private short ImageWidth;
		private short ImageHeight;

		//Color map
		private ImageTypes ImageType;
		private int ColorMapLength;
		private byte ColorMapEntrySize;
		private readonly List<Color> ColorMap = new List<Color>();

		//Scan line table
		private readonly List<int> ScanLineTable = new List<int>();

		//Color correction table
		private readonly List<Color> ColorCorrectionTable = new List<Color>();

		//Other

		private enum ImageTypes : byte
		{
			None = 0,
			UncompressedColorMapped = 1,
			UncompressedTrueColor = 2,
			UncompressedGreyscale = 3,
			CompressedColorMapped = 9,
			CompressedRGB = 10,
			CompressedGreyscale = 11
		}

		internal bool Parse(string fileName, out OpenBveApi.Textures.Texture texture)
		{

			byte[] filebytes = File.ReadAllBytes(fileName);
			if (filebytes.Length > 0)
			{
				using (MemoryStream filestream = new MemoryStream(filebytes))
				{
					if (filestream.Length > 0 && filestream.CanSeek)
					{
						using (BinaryReader binReader = new BinaryReader(filestream))
						{
							//First we need to read the footer
							try
							{
								//Start reading at 18 bytes from the end of the file
								binReader.BaseStream.Seek(-18, SeekOrigin.End);
								//Read the signature string to it's textual representation
								var Signature = System.Text.Encoding.ASCII.GetString(binReader.ReadBytes(16)).TrimEnd('\0');
								if (string.CompareOrdinal(Signature, "TRUEVISION-XFILE") == 0)
								{
									//This is a new TGA format file, so we must read the footer information
									NewTGA = true;
									//Reset seek position
									binReader.BaseStream.Seek((-26), SeekOrigin.End);
									//Read the extension area offset
									ExtensionAreaOffset = binReader.ReadInt32();
									//Read the developer directory offset
									DeveloperDirectoryOffset = binReader.ReadInt32();
									//Skip signature
									binReader.ReadBytes(16);
									//Read the reserved character
									ReservedCharacter = System.Text.Encoding.ASCII.GetString(binReader.ReadBytes(1)).TrimEnd('\0');
								}
							}
							catch
							{
								//Failed to load the footer information from the TGA file....
								CurrentHost.ReportProblem(ProblemType.InvalidOperation, "Failed to load TGA footer.");
								texture = null;
								return false;
							}
							//Now read the basic header....
							try
							{
								//Start reading at the start of the file
								binReader.BaseStream.Seek(0, SeekOrigin.Begin);
								//ImageID Length
								ImageIDLength = binReader.ReadByte();
								//Byte showing the color map type ==> Either none or has a color map
								HasColorMap = binReader.ReadByte() != 0;
								//Byte showing the image type
								ImageType = (ImageTypes)binReader.ReadByte();
								//16-bit integer showing the first entry in the color map
								binReader.ReadInt16();
								//16-bit integer showing the length of the color map
								ColorMapLength = binReader.ReadInt16();
								//Byte showing the size of a color map entry
								ColorMapEntrySize = binReader.ReadByte();
								//16-bit integer showing the X-origin
								binReader.ReadInt16();
								//16-bit integer showing the Y-origin
								binReader.ReadInt16();
								//16-bit integer showing the image width
								ImageWidth = binReader.ReadInt16();
								//16-bit integer showing the image height
								ImageHeight = binReader.ReadInt16();
								//Byte showing the pixel depth
								PixelDepth = binReader.ReadByte();

								ImageDescriptor = binReader.ReadByte();
								AttributeBits = (ImageDescriptor >> 0) & ((1 << 4) - 1);
								verticalTransferOrder = (VerticalTransferOrder)((ImageDescriptor >> 5) & ((1 << 1) - 1));
								horizontalTransferOrder = (HorizontalTransferOrder)((ImageDescriptor >> 4) & ((1 << 1) - 1));
								

								// load ImageID value if any
								if (ImageIDLength > 0)
								{
									ImageID = System.Text.Encoding.ASCII.GetString(binReader.ReadBytes(ImageIDLength)).TrimEnd('\0');
								}
							}
							catch
							{
								//Failed to load the basic header information from the TGA file....
								CurrentHost.ReportProblem(ProblemType.InvalidOperation, "Failed to load TGA header.");
								texture = null;
								return false;
							}
							//Next, we need to read the color map if one is included
							if (HasColorMap)
							{
								if (ColorMapLength > 0)
								{
									try
									{
										for (int i = 0; i < ColorMapLength; i++)
										{
											int a, b, g, r;
											// load each color map entry based on the ColorMapEntrySize value
											switch (ColorMapEntrySize)
											{
												case 15:
													byte[] color15 = binReader.ReadBytes(2);
													ColorMap.Add(GetColorFrom2Bytes(color15[1], color15[0]));
													break;
												case 16:
													byte[] color16 = binReader.ReadBytes(2);
													ColorMap.Add(GetColorFrom2Bytes(color16[1], color16[0]));
													break;
												case 24:
													b = Convert.ToInt32(binReader.ReadByte());
													g = Convert.ToInt32(binReader.ReadByte());
													r = Convert.ToInt32(binReader.ReadByte());
													ColorMap.Add(Color.FromArgb(r, g, b));
													break;
												case 32:
													a = Convert.ToInt32(binReader.ReadByte());
													b = Convert.ToInt32(binReader.ReadByte());
													g = Convert.ToInt32(binReader.ReadByte());
													r = Convert.ToInt32(binReader.ReadByte());
													ColorMap.Add(Color.FromArgb(a, r, g, b));
													break;
												default:
													//No other entry sizes than 15, 16, 24 & 32 are supported....
													throw new NotSupportedException();

											}


										}
									}
									catch
									{
										CurrentHost.ReportProblem(ProblemType.InvalidOperation, "TGA ColorMap not correctly formatted.");
										//Color map not correctly formatted
										texture = null;
										return false;
									}
								}
								else
								{
									//Image requires a color map, and one is not present
									CurrentHost.ReportProblem(ProblemType.InvalidOperation, "TGA Image requires a color map which is not present.");
									texture = null;
									return false;
								}
							}
							//Read the extension area if applicable
							if (NewTGA)
							{
								try
								{
									//Reset seek position to the start of the extension area
									binReader.BaseStream.Seek(ExtensionAreaOffset, SeekOrigin.Begin);
									//Get the size of the extension area
									ExtensionAreaSize = binReader.ReadInt16();
									//Skip the author name- We don't need this
									binReader.ReadBytes(41);
									//Skip the author comments- We don't need this
									binReader.ReadBytes(324);
									//Date & time values, again we don't need these
									binReader.ReadInt16();
									binReader.ReadInt16();
									binReader.ReadInt16();
									binReader.ReadInt16();
									binReader.ReadInt16();
									binReader.ReadInt16();
									//Skip the job name
									binReader.ReadBytes(41);
									//Job date & time values
									binReader.ReadInt16();
									binReader.ReadInt16();
									binReader.ReadInt16();
									//ID name of software which wrote the file, skip
									binReader.ReadBytes(41);
									//Software version number & letter
									binReader.ReadInt16();
									binReader.ReadBytes(1);
									//Aha- Something useful, set the key color
									var a = (int)binReader.ReadByte();
									var r = (int)binReader.ReadByte();
									var b = (int)binReader.ReadByte();
									var g = (int)binReader.ReadByte();
									ExtensionAreaKeyColor = Color.FromArgb(a, r, g, b);
									PixelAspectRatioNumerator = binReader.ReadInt16();
									PixelAspectRatioDenominator = binReader.ReadInt16();
									GammaNumerator = binReader.ReadInt16();
									GammaDenominator = binReader.ReadInt16();
									ColorCorrectionOffset = binReader.ReadInt32();
									PostageStampOffset = binReader.ReadInt32();
									ScanLineOffset = binReader.ReadInt32();
									AttributesType = binReader.ReadByte();
									//If a scan line table offset is included, read this
									if (ScanLineOffset > 0)
									{
										binReader.BaseStream.Seek(ScanLineOffset, SeekOrigin.Begin);
										for (int i = 0; i < ImageHeight; i++)
										{
											ScanLineTable.Add(binReader.ReadInt32());
										}
									}
									//If a color correction table is included, read this
									if (ColorCorrectionOffset > 0)
									{
										binReader.BaseStream.Seek(ColorCorrectionOffset, SeekOrigin.Begin);
										for (int i = 0; i < 256; i++)
										{
											a = binReader.ReadInt16();
											r = binReader.ReadInt16();
											b = binReader.ReadInt16();
											g = binReader.ReadInt16();
											ColorCorrectionTable.Add(Color.FromArgb(a, r, g, b));
										}
									}
								}
								catch
								{
									//Extension area not correctly formatted
									CurrentHost.ReportProblem(ProblemType.InvalidOperation, "TGA Extension Area not correctly formatted.");
									texture = null;
									return false;
								}
								//We should now have all the data required to read our image into memory

								//Calculate the stride value
								int stride = ((ImageWidth * PixelDepth + 31) & ~31) >> 3;
								//Calculate the padding value
								int padding = stride - (((ImageWidth * PixelDepth) + 7) / 8);
								//Next, load the image data into memory

								//Create the temporary row lists
								var rows = new List<List<byte>>();
								var row = new List<byte>();

								//Calculate the offset & seek to the start of the image data
								var ImageDataOffset = 18 + ImageIDLength;
								int Bytes = 0;
								switch (ColorMapEntrySize)
								{
									case 15:
										ImageDataOffset += 2 * ColorMapLength;
										break;
									case 16:
										Bytes = 2 * ColorMapLength;
										break;
									case 24:
										Bytes = 3 * ColorMapLength;
										break;
									case 32:
										Bytes = 4 * ColorMapLength;
										break;

								}
								ImageDataOffset += Bytes;
								binReader.BaseStream.Seek(ImageDataOffset, SeekOrigin.Begin);

								//Size in bytes for each row
								int ImageRowByteSize = ImageWidth * (PixelDepth / 8);

								//Size in bytes for whole image
								int ImageByteSize = ImageRowByteSize * ImageHeight;

								if (ImageType == ImageTypes.CompressedColorMapped || ImageType == ImageTypes.CompressedRGB || ImageType == ImageTypes.CompressedGreyscale)
								{
									var BytesRead = 0;
									var RowBytesRead = 0;
									//Read image
									while (BytesRead < ImageByteSize)
									{
										var Packet = binReader.ReadByte();
										var PacketType = (Packet >> 7) & ((1 << 1) - 1);
										var PixelCount = ((Packet >> 0) & ((1 << 7) - 1)) + 1;
										if (PacketType == 1)
										{
											byte[] Pixel = binReader.ReadBytes(PixelDepth / 8);
											for (int i = 0; i < PixelCount; i++)
											{

												foreach (byte b in Pixel)
												{
													row.Add(b);
												}
												RowBytesRead += Pixel.Length;
												BytesRead += Pixel.Length;

												//If this is a full row, add it to the list of rows, clear it and restart the counter
												if (RowBytesRead == ImageRowByteSize)
												{
													rows.Add(row);
													row = new List<byte>();
													RowBytesRead = 0;
												}
											}
										}
										else
										{
											int BytesToRead = PixelCount * (PixelDepth / 8);
											for (int i = 0; i < BytesToRead; i++)
											{
												row.Add(binReader.ReadByte());
												BytesRead++;
												RowBytesRead++;

												//If this is a full row, add it to the list of rows, clear it and restart the counter
												if (RowBytesRead == ImageRowByteSize)
												{
													rows.Add(row);
													row = new List<byte>();
													RowBytesRead = 0;
												}

											}
										}

									}
								}
								else
								{
									for (int i = 0; i < ImageHeight; i++)
									{
										for (int j = 0; j < ImageRowByteSize; j++)
										{
											row.Add(binReader.ReadByte());
										}
										rows.Add(row);
										row = new List<byte>();
									}
								}
								bool reverseRows = false;
								bool reverseBytes = false;
								//We now need to get the location of the first pixel to see if the rows need to be reversed when converted to bitmap
								switch (FirstPixelDestination)
								{
									case FirstPixelDestination.TopLeft:
										reverseRows = false;
										reverseBytes = true;
										break;
									case FirstPixelDestination.TopRight:
										reverseRows = false;
										reverseBytes = false;
										break;
									case FirstPixelDestination.BottomLeft:
										reverseRows = true;
										reverseBytes = true;
										break;
									case FirstPixelDestination.BottomRight:
									case FirstPixelDestination.Unknown:
										reverseRows = true;
										reverseBytes = true;
										break;
								}
								
								//Check and reverse rows & bytes if necessary
								if (reverseRows)
								{
									rows.Reverse();
								}
								if (reverseBytes)
								{
									for (int i = 0; i < rows.Count; i++)
									{
										rows[i].Reverse();
									}
								}
								byte[] ImageData = new byte[rows.Count * (rows[0].Count + padding)];

								int offset = 0;

								for (int i = 0; i < rows.Count; i++)
								{
									rows[i].CopyTo(ImageData, offset);
									offset += rows[i].Count;
									offset += padding;
								}

								//Convert the byte array into a bitmap

								//First, calculate the stride
								var Stride = ((ImageWidth * PixelDepth + 31) & ~31) >> 3;
								//We now need to calculate the pixel depth from the image attributes
								PixelFormat CurrentPixelFormat = PixelFormat.Undefined;
								switch (PixelDepth)
								{
									case 8:
										CurrentPixelFormat = PixelFormat.Format8bppIndexed;
										break;
									case 16:
										if (NewTGA && ExtensionAreaOffset > 0)
										{
											switch (AttributesType)
											{
												case 0:
												case 1:
												case 2:
													CurrentPixelFormat = PixelFormat.Format16bppRgb555;
													break;

												case 3:
													CurrentPixelFormat = PixelFormat.Format16bppArgb1555;
													break;
											}
										}
										else
										{
											if (AttributeBits == 0)
											{
												CurrentPixelFormat = PixelFormat.Format16bppRgb555;
											}
											if (AttributeBits == 1)
											{
												CurrentPixelFormat = PixelFormat.Format16bppArgb1555;
											}
										}
										break;
									case 24:
										CurrentPixelFormat = PixelFormat.Format24bppRgb;
										break;
									case 32:
										if (NewTGA && ExtensionAreaOffset > 0)
										{
											switch (AttributesType)
											{

												case 0:
												case 1:
												case 2:
													CurrentPixelFormat = PixelFormat.Format32bppRgb;
													break;

												case 3:
													CurrentPixelFormat = PixelFormat.Format32bppArgb;
													break;

												case 4:
													CurrentPixelFormat = PixelFormat.Format32bppPArgb;
													break;

											}
										}
										else
										{
											if (AttributeBits == 0)
											{
												CurrentPixelFormat = PixelFormat.Format32bppRgb;
											}
											if (AttributeBits == 8)
											{
												CurrentPixelFormat = PixelFormat.Format32bppArgb;
											}
										}
										break;
								}
								// Convert the decoded pixel buffer directly to 32bpp BGRA (formerly via a GDI Bitmap wrap + DrawImage conversion).
								byte[] raw = new byte[ImageWidth * ImageHeight * 4];
								switch (CurrentPixelFormat)
								{
									case PixelFormat.Format8bppIndexed:
									{
										bool forceopaque = false;
										if (NewTGA && ExtensionAreaOffset > 0)
										{
											if (AttributesType == 0 || AttributesType == 1)
											{
												forceopaque = true;
											}
										}
										else if (AttributeBits == 0 || AttributeBits == 1)
										{
											forceopaque = true;
										}
										bool greyscale = ColorMap.Count == 0 && PixelDepth == 8 && (ImageType == ImageTypes.UncompressedGreyscale || ImageType == ImageTypes.CompressedGreyscale);
										for (int y = 0; y < ImageHeight; y++)
										{
											for (int x = 0; x < ImageWidth; x++)
											{
												int idx = ImageData[y * Stride + x];
												int o = (y * ImageWidth + x) * 4;
												if (greyscale)
												{
													raw[o] = raw[o + 1] = raw[o + 2] = (byte)idx;
													raw[o + 3] = 255;
												}
												else if (idx < ColorMap.Count)
												{
													Color c = ColorMap[idx];
													raw[o] = c.B;
													raw[o + 1] = c.G;
													raw[o + 2] = c.R;
													raw[o + 3] = forceopaque ? (byte)255 : c.A;
												}
												else
												{
													raw[o + 3] = 255;
												}
												}
										}
										break;
									}
									case PixelFormat.Format16bppRgb555:
									case PixelFormat.Format16bppArgb1555:
									{
										bool hasAlphaBit = CurrentPixelFormat == PixelFormat.Format16bppArgb1555;
										for (int y = 0; y < ImageHeight; y++)
										{
											for (int x = 0; x < ImageWidth; x++)
											{
												int v = ImageData[y * Stride + x * 2] | (ImageData[y * Stride + x * 2 + 1] << 8);
												int o = (y * ImageWidth + x) * 4;
												int b5 = v & 31;
												int g5 = (v >> 5) & 31;
												int r5 = (v >> 10) & 31;
												raw[o] = (byte)((b5 << 3) | (b5 >> 2));
												raw[o + 1] = (byte)((g5 << 3) | (g5 >> 2));
												raw[o + 2] = (byte)((r5 << 3) | (r5 >> 2));
												raw[o + 3] = hasAlphaBit && (v & 0x8000) == 0 ? (byte)0 : (byte)255;
												}
										}
										break;
									}
									case PixelFormat.Format24bppRgb:
									{
										for (int y = 0; y < ImageHeight; y++)
										{
											for (int x = 0; x < ImageWidth; x++)
											{
												int s = y * Stride + x * 3;
												int o = (y * ImageWidth + x) * 4;
												raw[o] = ImageData[s];
												raw[o + 1] = ImageData[s + 1];
												raw[o + 2] = ImageData[s + 2];
												raw[o + 3] = 255;
												}
										}
										break;
									}
									case PixelFormat.Format32bppRgb:
									{
										for (int y = 0; y < ImageHeight; y++)
										{
											for (int x = 0; x < ImageWidth; x++)
											{
												int s = y * Stride + x * 4;
												int o = (y * ImageWidth + x) * 4;
												raw[o] = ImageData[s];
												raw[o + 1] = ImageData[s + 1];
												raw[o + 2] = ImageData[s + 2];
												raw[o + 3] = 255;
												}
										}
										break;
									}
									case PixelFormat.Format32bppArgb:
									{
										for (int y = 0; y < ImageHeight; y++)
										{
											Buffer.BlockCopy(ImageData, y * Stride, raw, y * ImageWidth * 4, ImageWidth * 4);
										}
										break;
									}
									case PixelFormat.Format32bppPArgb:
									{
										for (int y = 0; y < ImageHeight; y++)
										{
											for (int x = 0; x < ImageWidth; x++)
											{
												int s = y * Stride + x * 4;
												int o = (y * ImageWidth + x) * 4;
												byte a = ImageData[s + 3];
												if (a == 0)
												{
												}
												else if (a == 255)
												{
													raw[o] = ImageData[s];
													raw[o + 1] = ImageData[s + 1];
												raw[o + 2] = ImageData[s + 2];
												}
												else
												{
													raw[o] = (byte)Math.Min(255, ImageData[s] * 255 / a);
													raw[o + 1] = (byte)Math.Min(255, ImageData[s + 1] * 255 / a);
													raw[o + 2] = (byte)Math.Min(255, ImageData[s + 2] * 255 / a);
												}
												raw[o + 3] = a;
												}
										}
										break;
									}
									default:
										CurrentHost.ReportProblem(ProblemType.InvalidOperation, "Invalid stride encountered.");
										texture = null;
										return false;
								}
								texture = new OpenBveApi.Textures.Texture(ImageWidth, ImageHeight, OpenBveApi.Textures.PixelFormat.RGBAlpha, raw, (OpenBveApi.Colors.Color24[])null);
								return true;
		}
								}
							}
						}
				}
			texture = null;
			return false;
			}
		internal static Color GetColorFrom2Bytes(byte one, byte two)
		{
			// get the 5 bits used for the RED value from the first byte
			int r1 = GetBits(one, 2, 5);
			int r = r1 << 3;

			// get the two high order bits for GREEN from the from the first byte
			int bit = GetBits(one, 0, 2);
			// shift bits to the high order
			int g1 = bit << 6;

			// get the 3 low order bits for GREEN from the from the second byte
			bit = GetBits(two, 5, 3);
			// shift the low order bits
			int g2 = bit << 3;
			// add the shifted values together to get the full GREEN value
			int g = g1 + g2;

			// get the 5 bits used for the BLUE value from the second byte
			int b1 = GetBits(two, 0, 5);
			int b = b1 << 3;

			// get the 1 bit used for the ALPHA value from the first byte
			int a1 = GetBits(one, 7, 1);
			int a = a1 * 255;

			// return the resulting Color
			return Color.FromArgb(a, r, g, b);
		}
		internal static int GetBits(byte b, int offset, int count)
		{
			return (b >> offset) & ((1 << count) - 1);
		}
	}
}
