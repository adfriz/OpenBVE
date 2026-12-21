using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace LibRender2
{
	/// <summary>
	/// Cross-platform replacements for the System.Windows.Forms.Application, MessageBox and
	/// Clipboard services the viewer tools used to call. Nothing here references WinForms:
	/// Windows uses user32 / kernel32 directly, macOS uses osascript / pbcopy, Linux uses
	/// zenity / wl-copy / xclip / xsel when present and stderr otherwise.
	/// Compiles for net48 as well as net10.0, so it sticks to Framework-era APIs
	/// (no ProcessStartInfo.ArgumentList, no Environment.ProcessPath).
	/// </summary>
	public static class PlatformCompat
	{
		public const string ProductName = "OpenBVE";

		/// <summary>Informational version of the entry assembly (what Application.ProductVersion returned).</summary>
		public static string ProductVersion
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
		public static string StartupPath
		{
			get
			{
				string path = AppContext.BaseDirectory;
				if (string.IsNullOrEmpty(path))
				{
					try
					{
						Assembly entry = Assembly.GetEntryAssembly();
						if (entry != null)
						{
							path = System.IO.Path.GetDirectoryName(entry.Location);
						}
					}
					catch
					{
						path = null;
					}
				}
				if (string.IsNullOrEmpty(path))
				{
					return string.Empty;
				}
				return path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
			}
		}

		/// <summary>Full path to the running executable.</summary>
		public static string ExecutablePath
		{
			get
			{
				try
				{
					Assembly entry = Assembly.GetEntryAssembly();
					if (entry != null)
					{
						return entry.Location;
					}
				}
				catch
				{
					// ignored
				}
				return string.Empty;
			}
		}

		// --- native message dialog -------------------------------------------------

		[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "MessageBoxW")]
		private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

		/// <summary>Shows a native modal message dialog with a single OK button.
		/// Never throws: if no dialog backend is available the text goes to stderr.</summary>
		public static void ShowMessage(string message, string caption = null)
		{
			if (string.IsNullOrEmpty(caption))
			{
				caption = ProductName;
			}
			try
			{
				if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
				{
					MessageBoxW(IntPtr.Zero, message ?? string.Empty, caption, 0x0 /* MB_OK */ | 0x10000 /* MB_SETFOREGROUND */);
					return;
				}
				if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
				{
					ShowMacMessage(message ?? string.Empty, caption);
					return;
				}
				ShowLinuxMessage(message ?? string.Empty, caption);
			}
			catch
			{
				// No dialog backend (missing zenity, headless session, ...): stderr is the portable fallback.
				try { Console.Error.WriteLine(caption + ": " + message); } catch { }
			}
		}

		private static string QuoteArgument(string value)
		{
			if (value == null)
			{
				return "\"\"";
			}
			return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
		}

		private static void ShowMacMessage(string message, string caption)
		{
			// Embed text as AppleScript string literals and pass each script line with its own -e.
			string scriptMessage = message.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
			string scriptCaption = caption.Replace("\\", "\\\\").Replace("\"", "\\\"");
			string[] lines =
			{
				"on run",
				"display dialog \"" + scriptMessage + "\" with title \"" + scriptCaption + "\" buttons {\"OK\"} default button \"OK\"",
				"end run"
			};
			StringBuilder arguments = new StringBuilder();
			for (int i = 0; i < lines.Length; i++)
			{
				if (i > 0) arguments.Append(' ');
				arguments.Append("-e ").Append(QuoteArgument(lines[i]));
			}
			ProcessStartInfo info = new ProcessStartInfo
			{
				FileName = "/usr/bin/osascript",
				Arguments = arguments.ToString(),
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true
			};
			using (Process proc = Process.Start(info))
			{
				if (proc == null)
				{
					try { Console.Error.WriteLine(caption + ": " + message); } catch { }
					return;
				}
				proc.StandardOutput.ReadToEnd();
				proc.StandardError.ReadToEnd();
				proc.WaitForExit();
			}
		}

		private static void ShowLinuxMessage(string message, string caption)
		{
			ProcessStartInfo info = new ProcessStartInfo
			{
				FileName = "zenity",
				Arguments = "--info --title " + QuoteArgument(caption) + " --text " + QuoteArgument(message),
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true
			};
			Process proc;
			try
			{
				proc = Process.Start(info);
			}
			catch
			{
				// zenity not installed: fall back to stderr.
				try { Console.Error.WriteLine(caption + ": " + message); } catch { }
				return;
			}
			if (proc == null)
			{
				try { Console.Error.WriteLine(caption + ": " + message); } catch { }
				return;
			}
			using (proc)
			{
				proc.StandardOutput.ReadToEnd();
				proc.StandardError.ReadToEnd();
				proc.WaitForExit();
			}
		}

		// --- clipboard -------------------------------------------------------------

		[DllImport("user32.dll", SetLastError = true)]
		private static extern bool OpenClipboard(IntPtr hWndNewOwner);

		[DllImport("user32.dll", SetLastError = true)]
		private static extern bool CloseClipboard();

		[DllImport("user32.dll", SetLastError = true)]
		private static extern bool EmptyClipboard();

		[DllImport("user32.dll", SetLastError = true)]
		private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

		[DllImport("kernel32.dll", SetLastError = true)]
		private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

		[DllImport("kernel32.dll", SetLastError = true)]
		private static extern IntPtr GlobalLock(IntPtr hMem);

		[DllImport("kernel32.dll", SetLastError = true)]
		private static extern bool GlobalUnlock(IntPtr hMem);

		[DllImport("kernel32.dll", SetLastError = true)]
		private static extern IntPtr GlobalFree(IntPtr hMem);

		/// <summary>Copies text to the system clipboard. Returns false when no clipboard
		/// backend is available on this host.</summary>
		public static bool SetClipboardText(string text)
		{
			if (text == null)
			{
				text = string.Empty;
			}
			try
			{
				if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
				{
					return SetWindowsClipboard(text);
				}
				if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
				{
					return RunWithStdin("/usr/bin/pbcopy", string.Empty, text);
				}
				return RunWithStdin("wl-copy", string.Empty, text)
					|| RunWithStdin("xclip", "-selection clipboard", text)
					|| RunWithStdin("xsel", "--clipboard --input", text);
			}
			catch
			{
				return false;
			}
		}

		private static bool SetWindowsClipboard(string text)
		{
			const uint CF_UNICODETEXT = 13;
			const uint GMEM_MOVEABLE = 0x0002;
			if (!OpenClipboard(IntPtr.Zero))
			{
				return false;
			}
			try
			{
				if (!EmptyClipboard())
				{
					return false;
				}
				char[] chars = text.ToCharArray();
				int bytes = (chars.Length + 1) * 2;
				IntPtr hGlobal = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)bytes);
				if (hGlobal == IntPtr.Zero)
				{
					return false;
				}
				IntPtr target = GlobalLock(hGlobal);
				if (target == IntPtr.Zero)
				{
					GlobalFree(hGlobal);
					return false;
				}
				try
				{
					Marshal.Copy(chars, 0, target, chars.Length);
					Marshal.WriteInt16(target, chars.Length * 2, 0);
				}
				finally
				{
					GlobalUnlock(hGlobal);
				}
				if (SetClipboardData(CF_UNICODETEXT, hGlobal) == IntPtr.Zero)
				{
					GlobalFree(hGlobal);
					return false;
				}
				return true;
			}
			finally
			{
				CloseClipboard();
			}
		}

		private static bool RunWithStdin(string fileName, string arguments, string text)
		{
			try
			{
				ProcessStartInfo info = new ProcessStartInfo
				{
					FileName = fileName,
					Arguments = arguments ?? string.Empty,
					UseShellExecute = false,
					RedirectStandardInput = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					CreateNoWindow = true
				};
				using (Process proc = Process.Start(info))
				{
					if (proc == null)
					{
						return false;
					}
					byte[] bytes = new UTF8Encoding(false).GetBytes(text ?? string.Empty);
					proc.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
					proc.StandardInput.BaseStream.Flush();
					proc.StandardInput.Close();
					proc.StandardOutput.ReadToEnd();
					proc.StandardError.ReadToEnd();
					proc.WaitForExit();
					return proc.ExitCode == 0;
				}
			}
			catch
			{
				return false;
			}
		}

		// --- sibling tool launching ------------------------------------------------

		/// <summary>Finds a sibling executable (e.g. "ObjectViewer") next to the running tool.</summary>
		public static string FindSiblingExecutable(string baseName)
		{
			if (string.IsNullOrEmpty(baseName))
			{
				return null;
			}
			string directory = StartupPath;
			if (string.IsNullOrEmpty(directory))
			{
				return null;
			}
			string[] candidates = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
				? new[] { baseName + ".exe", baseName }
				: new[] { baseName, baseName + ".exe" };
			for (int i = 0; i < candidates.Length; i++)
			{
				string path = System.IO.Path.Combine(directory, candidates[i]);
				if (File.Exists(path))
				{
					return path;
				}
			}
			return null;
		}

		/// <summary>Starts a sibling executable with raw argument text. On non-Windows
		/// hosts a .NET Framework .exe is launched through mono.</summary>
		public static bool LaunchSiblingExecutable(string baseName, string arguments = null)
		{
			string path = FindSiblingExecutable(baseName);
			if (path == null)
			{
				return false;
			}
			try
			{
				ProcessStartInfo info = new ProcessStartInfo();
				if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
				{
					info.FileName = "mono";
					info.Arguments = QuoteArgument(path) + (string.IsNullOrEmpty(arguments) ? string.Empty : " " + arguments);
				}
				else
				{
					info.FileName = path;
					info.Arguments = arguments ?? string.Empty;
				}
				info.UseShellExecute = false;
				Process.Start(info);
				return true;
			}
			catch
			{
				return false;
			}
		}
	}
}
