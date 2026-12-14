using System;
using System.Runtime.InteropServices;

namespace LibRender2.SilkNet
{
	/// <summary>
	/// Win32 display-mode switching and DPI scale (the old OpenTK.DisplayDevice
	/// surface). Silk.NET exposes monitor video-mode enumeration but no runtime
	/// mode switch, so fullscreen resolution changes still go through
	/// ChangeDisplaySettingsEx exactly as OpenTK did. Windows-only; every entry
	/// point degrades to a no-op / 1.0 scale off Windows or on failure.
	/// </summary>
	internal static class DisplayMode
	{
		private const int ENUM_CURRENT_SETTINGS = -1;
		private const int DM_PELSWIDTH = 0x80000;
		private const int DM_PELSHEIGHT = 0x100000;
		private const int CDS_FULLSCREEN = 0x00000004;
		private const int DISP_CHANGE_SUCCESSFUL = 0;

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		private struct DEVMODE
		{
			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
			public string dmDeviceName;
			public short dmSpecVersion;
			public short dmDriverVersion;
			public short dmSize;
			public short dmDriverExtra;
			public int dmFields;
			public int dmPositionX;
			public int dmPositionY;
			public int dmDisplayOrientation;
			public int dmDisplayFixedOutput;
			public short dmColor;
			public short dmDuplex;
			public short dmYResolution;
			public short dmTTOption;
			public short dmCollate;
			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
			public string dmFormName;
			public short dmLogPixels;
			public int dmBitsPerPel;
			public int dmPelsWidth;
			public int dmPelsHeight;
			public int dmDisplayFlags;
			public int dmDisplayFrequency;
			public int dmICMMethod;
			public int dmICMIntent;
			public int dmMediaType;
			public int dmDitherType;
			public int dmReserved1;
			public int dmReserved2;
			public int dmPanningWidth;
			public int dmPanningHeight;
		}

		[DllImport("user32.dll", CharSet = CharSet.Unicode)]
		private static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

		[DllImport("user32.dll", CharSet = CharSet.Unicode)]
		private static extern int ChangeDisplaySettingsEx(string lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, int dwFlags, IntPtr lParam);

		[DllImport("user32.dll", CharSet = CharSet.Unicode)]
		private static extern int ChangeDisplaySettingsEx(string lpszDeviceName, IntPtr lpDevMode, IntPtr hwnd, int dwFlags, IntPtr lParam);

		[DllImport("user32.dll")]
		private static extern uint GetDpiForSystem();

		/// <summary>System DPI scale factor (1.0 = 96dpi), never below 1.0.</summary>
		public static double GetScaleFactor()
		{
			try
			{
				double scale = GetDpiForSystem() / 96.0;
				return scale > 0 ? Math.Max(scale, 1.0) : 1.0;
			}
			catch
			{
				return 1.0;
			}
		}

		/// <summary>Switches the display to the given pixel size (fullscreen). False on failure.</summary>
		public static bool TryChange(int width, int height)
		{
			try
			{
				DEVMODE mode = new DEVMODE();
				mode.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
				if (!EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref mode))
				{
					return false;
				}
				mode.dmPelsWidth = width;
				mode.dmPelsHeight = height;
				mode.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT;
				return ChangeDisplaySettingsEx(null, ref mode, IntPtr.Zero, CDS_FULLSCREEN, IntPtr.Zero) == DISP_CHANGE_SUCCESSFUL;
			}
			catch
			{
				return false;
			}
		}

		/// <summary>Restores the display to its default mode.</summary>
		public static void Restore()
		{
			try
			{
				ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
			}
			catch
			{
				// Non-Windows host: nothing to restore.
			}
		}
	}
}
