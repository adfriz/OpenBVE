using System;
using System.Collections.Generic;
using System.IO;
using LibRender2.SilkNet;
using OpenBveApi.Graphics;
using SilkPixelFormat = Silk.NET.OpenGL.PixelFormat;
using SilkPixelType = Silk.NET.OpenGL.PixelType;
using SilkTextureTarget = Silk.NET.OpenGL.TextureTarget;

namespace LibRender2.PostProcessing
{
	/// <summary>
	/// The display transforms baked from Blender's OCIO config by tools/bake-tonemap-luts.py.
	///
	/// The file holds one 33^3 RGB16 cube per operator and look. Values are display-linear:
	/// the sRGB encode was undone at bake time because the compositor applies it once for
	/// the whole frame, and the sky's self tone map path applies the same function.
	///
	/// Deliberately static and GL-free apart from Upload(): the post pass and the sky each
	/// own a 3D texture and re-upload from here when the selection changes, which keeps the
	/// texture lifetime tied to the consumer instead of to a shared singleton.
	/// </summary>
	internal static class ToneMapLuts
	{
		/// <summary>Edge length of one cube. Must match the bake script.</summary>
		public const int Size = 33;

		private const int BytesPerEntry = 3 * sizeof(ushort);
		private const int EntriesPerCube = Size * Size * Size;
		private const int CubeBytes = EntriesPerCube * BytesPerEntry;

		private static byte[] fileData;
		private static Dictionary<int, int> slots;
		private static string loadedFrom;
		private static bool loadFailed;
		/// <summary>Offset of the first cube, i.e. past the header and the slot table.</summary>
		private static int dataOffset;

		/// <summary>True when the asset was found and parsed.</summary>
		public static bool Available
		{
			get { return fileData != null; }
		}

		private static int Key(ToneMappingOperator op, ToneMappingLook look)
		{
			return ((int)op << 8) | (int)look;
		}

		/// <summary>
		/// Loads the atlas once. Safe to call every frame: the parse only happens on the
		/// first call, or when a different folder is passed in.
		/// </summary>
		public static bool EnsureLoaded(string folder, Action<string> log)
		{
			if (string.IsNullOrEmpty(folder))
			{
				return false;
			}
			if (fileData != null && loadedFrom == folder)
			{
				return true;
			}
			if (loadFailed && loadedFrom == folder)
			{
				return false;
			}

			string path = Path.Combine(folder, "tonemap-luts.bin");
			try
			{
				if (!File.Exists(path))
				{
					loadFailed = true;
					loadedFrom = folder;
					log?.Invoke("[ToneMap] Display LUTs not found at " + path + "; falling back to the analytic operators.");
					return false;
				}

				byte[] data = File.ReadAllBytes(path);
				if (data.Length < 12 || data[0] != 'T' || data[1] != 'L' || data[2] != 'U' || data[3] != 'T')
				{
					throw new InvalidDataException("bad magic");
				}
				int version = BitConverter.ToUInt16(data, 4);
				int size = BitConverter.ToUInt16(data, 6);
				int count = BitConverter.ToUInt16(data, 8);
				if (version != 1 || size != Size)
				{
					throw new InvalidDataException("unexpected version " + version + " or size " + size);
				}

				int headerBytes = 12 + count * 4;
				if (data.Length < headerBytes + count * CubeBytes)
				{
					throw new InvalidDataException("truncated, expected " + (headerBytes + count * CubeBytes) + " bytes");
				}

				Dictionary<int, int> map = new Dictionary<int, int>(count);
				for (int i = 0; i < count; i++)
				{
					int entry = 12 + i * 4;
					int op = data[entry];
					int look = data[entry + 1];
					map[Key((ToneMappingOperator)op, (ToneMappingLook)look)] = i;
				}

				fileData = data;
				slots = map;
				dataOffset = headerBytes;
				loadedFrom = folder;
				loadFailed = false;
				return true;
			}
			catch (Exception ex)
			{
				fileData = null;
				slots = null;
				loadedFrom = folder;
				loadFailed = true;
				log?.Invoke("[ToneMap] Display LUTs could not be read: " + ex.Message);
				return false;
			}
		}

		/// <summary>Returns the atlas slot for an operator and look, or -1 when it is not baked.</summary>
		public static int Slot(ToneMappingOperator op, ToneMappingLook look)
		{
			if (slots == null)
			{
				return -1;
			}
			int slot;
			return slots.TryGetValue(Key(op, look), out slot) ? slot : -1;
		}

		/// <summary>Allocates the storage for one cube. The texture must already be bound.</summary>
		/// <remarks>
		/// Fully migrated to Silk.NET.OpenGL (Phase 1): no OpenTK fallback remains. When the
		/// Silk binding is unavailable this is a no-op and <see cref="Upload"/> returns false,
		/// which callers already handle by using the analytic tonemap operators.
		/// </remarks>
		public static void Allocate()
		{
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			unsafe
			{
				gl.TexImage3D(SilkTextureTarget.Texture3D, 0, Silk.NET.OpenGL.InternalFormat.Rgb16,
					Size, Size, Size, 0, SilkPixelFormat.Rgb, SilkPixelType.UnsignedShort, (void*)IntPtr.Zero);
			}
			gl.TexParameter(SilkTextureTarget.Texture3D, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)Silk.NET.OpenGL.TextureMinFilter.Linear);
			gl.TexParameter(SilkTextureTarget.Texture3D, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)Silk.NET.OpenGL.TextureMagFilter.Linear);
			gl.TexParameter(SilkTextureTarget.Texture3D, Silk.NET.OpenGL.TextureParameterName.TextureWrapS, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
			gl.TexParameter(SilkTextureTarget.Texture3D, Silk.NET.OpenGL.TextureParameterName.TextureWrapT, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
			gl.TexParameter(SilkTextureTarget.Texture3D, Silk.NET.OpenGL.TextureParameterName.TextureWrapR, (int)Silk.NET.OpenGL.TextureWrapMode.ClampToEdge);
		}

		/// <summary>
		/// Uploads one cube into the bound texture. The data is already little-endian RGB16 in
		/// the x-fastest order GL wants, so it goes straight through without a copy.
		/// </summary>
		public static bool Upload(int slot)
		{
			if (fileData == null || slot < 0)
			{
				return false;
			}
			int offset = dataOffset + slot * CubeBytes;
			if (offset < 0 || offset + CubeBytes > fileData.Length)
			{
				return false;
			}
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return false;
			}
			// The blob is a managed array, so it has to be pinned for the duration of the
			// upload; GL reads straight out of it rather than copying first.
			System.Runtime.InteropServices.GCHandle handle =
				System.Runtime.InteropServices.GCHandle.Alloc(fileData, System.Runtime.InteropServices.GCHandleType.Pinned);
			// One row is Size * 3 * 2 = 198 bytes, which is not a multiple of the default
			// 4-byte unpack alignment. GL would then round the row stride up to 200 and read
			// two bytes further into the cube on every row, rotating the channels as it went:
			// that is what turned the sky into a rainbow. Alignment 1 means "rows are packed".
			try
			{
				IntPtr pointer = new IntPtr(handle.AddrOfPinnedObject().ToInt64() + offset);
				gl.PixelStore(Silk.NET.OpenGL.PixelStoreParameter.UnpackAlignment, 1);
				try
				{
					unsafe
					{
						gl.TexSubImage3D(SilkTextureTarget.Texture3D, 0, 0, 0, 0,
							Size, Size, Size, SilkPixelFormat.Rgb, SilkPixelType.UnsignedShort, (void*)pointer);
					}
				}
				finally
				{
					gl.PixelStore(Silk.NET.OpenGL.PixelStoreParameter.UnpackAlignment, 4);
				}
			}
			finally
			{
				handle.Free();
			}
			return true;
		}

		/// <summary>
		/// Resolves the operator and look to a slot and uploads it. Returns false when the
		/// operator is not baked, in which case the caller must use the analytic path.
		/// </summary>
		public static bool UploadSelection(ToneMappingOperator op, ToneMappingLook look)
		{
			if (!ToneMapping.UsesBakedLut(op))
			{
				return false;
			}
			int slot = Slot(op, look);
			if (slot < 0)
			{
				// A look that is not baked for this operator: fall back to its base transform.
				slot = Slot(op, ToneMappingLook.None);
			}
			return Upload(slot);
		}
	}
}
