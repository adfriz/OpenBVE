using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace OpenBve
{
	/// <summary>Result of a native message dialog (PlatformCompat.ShowMessage).</summary>
	internal enum MessageResult
	{
		Ok,
		Cancel,
		Yes,
		No
	}

	/// <summary>Button sets for PlatformCompat.ShowMessage.</summary>
	internal enum MessageButtons
	{
		Ok,
		OkCancel,
		YesNo
	}

	/// <summary>
	/// Cross-platform replacements for the System.Windows.Forms.Application and
	/// MessageBox services the host used to call. Nothing here references WinForms:
	/// Windows uses user32 MessageBoxW directly, macOS uses osascript, Linux uses
	/// zenity when present and stderr otherwise.
	/// </summary>
	internal static class PlatformCompat
	{
		internal const string ProductName = "OpenBVE";

		/// <summary>Informational version of the entry assembly (what Application.ProductVersion returned).</summary>
		internal static string ProductVersion
		{
			get
			{
				try
				{
					Assembly entry = Assembly.GetEntryAssembly();
					if (entry != null)
					{
						AssemblyInformationalVersionAttribute informational = entry.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
						if (informational != null && !string.IsNullOrEmpty(informational.InformationalVersion))
						{
							return informational.InformationalVersion;
						}
						Version version = entry.GetName().Version;
						if (version != null)
						{
							return version.ToString();
						}
					}
				}
				catch
				{
					// Fall through to the constant below.
				}
				return "0.0.0.0";
			}
		}

		/// <summary>Directory the executable lives in, without a trailing separator.</summary>
		internal static string StartupPath
		{
			get
			{
				string path = AppContext.BaseDirectory;
				if (string.IsNullOrEmpty(path))
				{
					return string.Empty;
				}
				return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
			}
		}

		/// <summary>Full path to the running executable.</summary>
		internal static string ExecutablePath
		{
			get
			{
				string processPath = Environment.ProcessPath;
				if (!string.IsNullOrEmpty(processPath))
				{
					return processPath;
				}
				Assembly entry = Assembly.GetEntryAssembly();
				return entry != null ? entry.Location : string.Empty;
			}
		}

		[DllImport("user32.dll")]
		private static extern bool MessageBeep(uint uType);

		/// <summary>Plays the OS alert sound (WinForms SystemSounds replacement).
		/// Windows uses user32 MessageBeep, other platforms ring the terminal bell.</summary>
		internal static void Beep()
		{
			if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			{
				try { MessageBeep(0x30 /* MB_ICONEXCLAMATION */); } catch { }
				return;
			}
			try
			{
				Console.Out.Write('\a');
				Console.Out.Flush();
			}
			catch { }
		}

		// --- native message dialog -------------------------------------------------

		[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "MessageBoxW")]
		private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

		/// <summary>Shows a native modal message dialog and returns the chosen button.
		/// Never throws: if no dialog backend is available the text goes to stderr and Ok is returned.</summary>
		internal static MessageResult ShowMessage(string message, string caption, MessageButtons buttons = MessageButtons.Ok)
		{
			if (string.IsNullOrEmpty(caption))
			{
				caption = ProductName;
			}
			try
			{
				if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
				{
					return ShowWindowsMessage(message, caption, buttons);
				}
				if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
				{
					return ShowMacMessage(message, caption, buttons);
				}
				return ShowLinuxMessage(message, caption, buttons);
			}
			catch
			{
				// No dialog backend (missing zenity, headless session, ...): stderr is the portable fallback.
				try { Console.Error.WriteLine(caption + ": " + message); } catch { }
				return MessageResult.Ok;
			}
		}

		private static MessageResult ShowWindowsMessage(string message, string caption, MessageButtons buttons)
		{
			const uint MB_OK = 0x0;
			const uint MB_OKCANCEL = 0x1;
			const uint MB_YESNO = 0x4;
			const uint MB_ICONERROR = 0x10;
			const uint MB_SETFOREGROUND = 0x10000;
			uint type = MB_ICONERROR | MB_SETFOREGROUND;
			switch (buttons)
			{
				case MessageButtons.OkCancel: type |= MB_OKCANCEL; break;
				case MessageButtons.YesNo: type |= MB_YESNO; break;
				default: type |= MB_OK; break;
			}
			int result = MessageBoxW(IntPtr.Zero, message, caption, type);
			switch (result)
			{
				case 6: return MessageResult.Yes;
				case 7: return MessageResult.No;
				case 2: return MessageResult.Cancel;
				default: return MessageResult.Ok;
			}
		}

		private static MessageResult ShowMacMessage(string message, string caption, MessageButtons buttons)
		{
			string buttonList;
			string defaultButton;
			switch (buttons)
			{
				case MessageButtons.OkCancel:
					buttonList = "{\"Cancel\", \"OK\"}";
					defaultButton = "OK";
					break;
				case MessageButtons.YesNo:
					buttonList = "{\"No\", \"Yes\"}";
					defaultButton = "Yes";
					break;
				default:
					buttonList = "{\"OK\"}";
					defaultButton = "OK";
					break;
			}
			string script =
				"on run argv\n" +
				"  display dialog (item 1 of argv) with title (item 2 of argv) buttons " + buttonList + " default button \"" + defaultButton + "\"\n" +
				"end run";
			ProcessStartInfo info = new ProcessStartInfo
			{
				FileName = "/usr/bin/osascript",
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true
			};
			info.ArgumentList.Add("-e");
			info.ArgumentList.Add(script);
			info.ArgumentList.Add(message);
			info.ArgumentList.Add(caption);
			using (Process proc = Process.Start(info))
			{
				if (proc == null)
				{
					return MessageResult.Ok;
				}
				string output = proc.StandardOutput.ReadToEnd();
				proc.WaitForExit();
				if (output.IndexOf("button returned:Yes", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					return MessageResult.Yes;
				}
				if (output.IndexOf("button returned:No", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					return MessageResult.No;
				}
				if (output.IndexOf("button returned:Cancel", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					return MessageResult.Cancel;
				}
				return MessageResult.Ok;
			}
		}

		private static MessageResult ShowLinuxMessage(string message, string caption, MessageButtons buttons)
		{
			string okLabel = buttons == MessageButtons.YesNo ? "Yes" : "OK";
			string cancelLabel = buttons == MessageButtons.YesNo ? "No" : "Cancel";
			ProcessStartInfo info = new ProcessStartInfo
			{
				FileName = "zenity",
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true
			};
			if (buttons == MessageButtons.Ok)
			{
				info.ArgumentList.Add("--info");
			}
			else
			{
				info.ArgumentList.Add("--question");
				info.ArgumentList.Add("--ok-label");
				info.ArgumentList.Add(okLabel);
				info.ArgumentList.Add("--cancel-label");
				info.ArgumentList.Add(cancelLabel);
			}
			info.ArgumentList.Add("--title");
			info.ArgumentList.Add(caption);
			info.ArgumentList.Add("--text");
			info.ArgumentList.Add(message);
			Process proc;
			try
			{
				proc = Process.Start(info);
			}
			catch
			{
				// zenity not installed: fall back to stderr.
				try { Console.Error.WriteLine(caption + ": " + message); } catch { }
				return MessageResult.Ok;
			}
			if (proc == null)
			{
				try { Console.Error.WriteLine(caption + ": " + message); } catch { }
				return MessageResult.Ok;
			}
			using (proc)
			{
				proc.WaitForExit();
				if (buttons == MessageButtons.Ok)
				{
					return MessageResult.Ok;
				}
				if (proc.ExitCode == 0)
				{
					return buttons == MessageButtons.YesNo ? MessageResult.Yes : MessageResult.Ok;
				}
				return buttons == MessageButtons.YesNo ? MessageResult.No : MessageResult.Cancel;
			}
		}

		// --- available physical memory ---------------------------------------------

		[StructLayout(LayoutKind.Sequential)]
		private struct MEMORYSTATUSEX
		{
			public uint dwLength;
			public uint dwMemoryLoad;
			public ulong ullTotalPhys;
			public ulong ullAvailPhys;
			public ulong ullTotalPageFile;
			public ulong ullAvailPageFile;
			public ulong ullTotalVirtual;
			public ulong ullAvailVirtual;
			public ulong ullAvailExtendedVirtual;
		}

		[DllImport("kernel32.dll", SetLastError = true)]
		private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

		/// <summary>Available physical memory in MB, or null when it cannot be determined
		/// on this platform (replaces Windows-only PerformanceCounter "Available MBytes").</summary>
		internal static double? GetAvailableMemoryMb()
		{
			try
			{
				if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
				{
					MEMORYSTATUSEX status = new MEMORYSTATUSEX();
					status.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
					if (GlobalMemoryStatusEx(ref status))
					{
						return status.ullAvailPhys / (1024.0 * 1024.0);
					}
					return null;
				}
				if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && File.Exists("/proc/meminfo"))
				{
					foreach (string line in File.ReadLines("/proc/meminfo"))
					{
						if (line.StartsWith("MemAvailable:", StringComparison.Ordinal))
						{
							string[] parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
							double kb;
							if (parts.Length >= 2 && double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out kb))
							{
								return kb / 1024.0;
							}
						}
					}
				}
				// macOS: no cheap, dependency-free source; the crash log simply omits the line.
				return null;
			}
			catch
			{
				return null;
			}
		}
	}
}
