using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using LibRender2.Primitives;
using OpenBve.Input;
using OpenBveApi;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using RouteManager2;
using SharpCompress.Common;
using SharpCompress.Writers;
using Path = OpenBveApi.Path;

namespace OpenBve {
	/// <summary>
	/// GLUI modal dialogs for the launcher: message boxes, About, log viewer,
	/// bug report, RailDriver calibration, image viewer/export and text inputs.
	/// All render on the current page's GL host as overlays above the page
	/// root; WinForms appears only as a pre-GL fallback in ShowGLMessageBox.
	/// </summary>
	internal partial class formMain {
		private GLPageHost CurrentGLHost() {
			switch (glNavPage) {
				case 0: return glStartHost;
				case 1: return glReviewHost;
				case 2: return glControlsHost;
				case 3: return glOptionsHost;
				default: return glPackagesHost;
			}
		}

		/// <summary>Shows a GL message dialog on the current page; the callback receives the result.</summary>
		private void ShowGLMessageBox(string message, string caption = null, GLDialogButtons buttons = GLDialogButtons.Ok, Action<GLDialogResult> onResult = null) {
			GLPageHost host = CurrentGLHost();
			string title = caption ?? Application.ProductName;
			if (host == null || !host.Ready) {
				// The current page's GL context is unavailable (startup race);
				// fall back to the native dialog rather than dropping the message.
				DialogResult fallback;
				if (buttons == GLDialogButtons.YesNo) {
					fallback = MessageBox.Show(message, title, MessageBoxButtons.YesNo);
				} else if (buttons == GLDialogButtons.OkCancel) {
					fallback = MessageBox.Show(message, title, MessageBoxButtons.OKCancel);
				} else {
					fallback = MessageBox.Show(message, title, MessageBoxButtons.OK);
				}
				GLDialogResult mapped = GLDialogResult.Ok;
				if (fallback == DialogResult.Yes) mapped = GLDialogResult.Yes;
				else if (fallback == DialogResult.No) mapped = GLDialogResult.No;
				else if (fallback == DialogResult.Cancel) mapped = GLDialogResult.Cancel;
				onResult?.Invoke(mapped);
				return;
			}
			GLDialog dialog = new GLDialog(host.Renderer);
			dialog.Result += (sender, e) => {
				host.HideOverlay(dialog);
				onResult?.Invoke(e.Result);
			};
			host.ShowOverlay(dialog);
			dialog.Show(title, message, buttons);
			host.Invalidate();
		}

		private static string GLDialogText(string section, string key) {
			return Translations.GetInterfaceString(HostApplication.OpenBve, new[] {section, key});
		}

		// ===== About =====

		private void ShowGLAbout() {
			GLPageHost host = CurrentGLHost();
			if (host == null || !host.Ready) {
				return;
			}
			GLAboutPanel panel = new GLAboutPanel(host.Renderer);
			Image logo = LoadImage(Program.FileSystem.GetDataFolder("Menu"), "logo.png");
			if (logo != null) {
				panel.LogoTexture = host.GetTexture(logo);
			}
			panel.Closed += (sender, e) => host.HideOverlay(panel);
			host.ShowOverlay(panel);
			string title = GLDialogText("program", "title") + @" v" + Application.ProductVersion + Program.VersionSuffix;
			panel.Show(title,
				GLDialogText("about", "description"),
				GLDialogText("about", "open_source_licenses_header"),
				BuildGLLicensesText(),
				GLDialogText("about", "close"));
			host.Invalidate();
		}

		private static string BuildGLLicensesText() {
			StringBuilder builder = new StringBuilder();
			builder.AppendLine("CoreFX:");
			builder.AppendLine(OpenBveApi.Resource.CoreFX);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("CS Script:");
			builder.AppendLine(OpenBveApi.Resource.CS_Script);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("Cursors:");
			builder.AppendLine(OpenBveApi.Resource.Cursors);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("DotNetZip:");
			builder.AppendLine(OpenBveApi.Resource.DotNetZip);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("NAudio:");
			builder.AppendLine(OpenBveApi.Resource.NAudio);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("NLayer:");
			builder.AppendLine(OpenBveApi.Resource.NLayer);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("NVorbis:");
			builder.AppendLine(OpenBveApi.Resource.NVorbis);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("OpenTK:");
			builder.AppendLine(OpenBveApi.Resource.OpenTK);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("Prism:");
			builder.AppendLine(OpenBveApi.Resource.Prism);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("ReactiveExtensions:");
			builder.AppendLine(OpenBveApi.Resource.ReactiveExtensions);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("ReactiveProperty:");
			builder.AppendLine(OpenBveApi.Resource.ReactiveProperty);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("SanYing Input:");
			builder.AppendLine(OpenBveApi.Resource.SanYing_Input);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("SharpCompress:");
			builder.AppendLine(OpenBveApi.Resource.SharpCompress);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("TrainEditor2 Icons:");
			builder.AppendLine(OpenBveApi.Resource.TrainEditor2_Icons);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("Ude:");
			builder.AppendLine(OpenBveApi.Resource.Ude);
			builder.AppendLine();
			builder.AppendLine(new string('-', 80));
			builder.AppendLine("XamlBehaviors for WPF:");
			builder.AppendLine(OpenBveApi.Resource.XamlBehaviorsForWPF);
			return builder.ToString();
		}

		// ===== log viewer / bug report =====

		private void ShowGLViewLog(GLPageHost host, string text) {
			GLTextViewPanel panel = new GLTextViewPanel(host.Renderer);
			panel.Closed += (sender, e) => host.HideOverlay(panel);
			host.ShowOverlay(panel);
			panel.Show("View Log", text, "Close");
			host.Invalidate();
		}

		private void ShowGLBugReport() {
			GLPageHost host = CurrentGLHost();
			if (host == null || !host.Ready) {
				return;
			}
			GLBugReportPanel panel = new GLBugReportPanel(host.Renderer);
			panel.ViewLogRequested += (sender, e) => OpenGLBugReportLog(false, host);
			panel.ViewCrashLogRequested += (sender, e) => OpenGLBugReportLog(true, host);
			panel.SaveRequested += (sender, e) => {
				SaveGLBugReport(panel.DescriptionText);
				host.HideOverlay(panel);
			};
			panel.Closed += (sender, e) => host.HideOverlay(panel);
			host.ShowOverlay(panel);
			panel.Show();
			host.Invalidate();
		}

		private void OpenGLBugReportLog(bool crashLog, GLPageHost host) {
			try {
				string file;
				if (crashLog) {
					DirectoryInfo directory = new DirectoryInfo(Program.FileSystem.SettingsFolder);
					FileInfo info = directory.GetFiles("OpenBVE Crash*.log").OrderByDescending(f => f.LastWriteTime).First();
					file = info.FullName;
				} else {
					file = Path.CombineFile(Program.FileSystem.SettingsFolder, "log.txt");
					if (!File.Exists(file)) {
						throw new FileNotFoundException(file);
					}
				}
				if (Program.CurrentHost.Platform == HostPlatform.MicrosoftWindows) {
					System.Diagnostics.Process.Start(file);
				} else {
					ShowGLViewLog(host, File.ReadAllText(file));
				}
			} catch {
				// Actually failed to load, but same difference
				string key = crashLog ? "no_crash_log" : "no_log";
				ShowGLMessageBox(GLDialogText("bug_report", key), GLDialogText("bug_report", "title"));
			}
		}

		private void SaveGLBugReport(string description) {
			string fileName = "openBVE Bug Report" + DateTime.Now.ToString("dd_MM_yyyy") + ".zip";
			try {
				using (FileStream report = File.OpenWrite(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), fileName))) {
					using (IWriter zipWriter = WriterFactory.OpenWriter(report, ArchiveType.Zip, new WriterOptions(CompressionType.LZMA))) {
						//Add log file to the archive
						string file = Path.CombineFile(Program.FileSystem.SettingsFolder, "log.txt");
						if (File.Exists(file)) {
							zipWriter.Write("log.txt", file);
						}
						//Find the latest crash log and add to the archive (Even if this isn't related to the current crash, we probably want to see it anyway....)
						FileInfo crashLog = null;
						try {
							DirectoryInfo directory = new DirectoryInfo(Program.FileSystem.SettingsFolder);
							crashLog = directory.GetFiles("OpenBVE Crash*.log").OrderByDescending(f => f.LastWriteTime).First();
						} catch {
							// unable to find / load crash log- Access issues?
						}
						if (crashLog != null) {
							zipWriter.Write(crashLog.Name, crashLog);
						}
						//Save the problem description to the archive using a memory stream
						MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(description ?? string.Empty));
						zipWriter.Write("Problem Description.txt", ms);
						//Finally add the package database to the archive
						DirectoryInfo packageDatabase = new DirectoryInfo(Program.FileSystem.PackageDatabaseFolder);
						if (packageDatabase.Exists) {
							FileInfo[] databaseFiles = packageDatabase.GetFiles("*.xml", SearchOption.AllDirectories);
							foreach (FileInfo currentFile in databaseFiles) {
								if (currentFile.Name.ToLowerInvariant() == "packages.xml") {
									zipWriter.Write("PackageDatabase\\" + currentFile.Name, currentFile);
								} else {
									zipWriter.Write("PackageDatabase\\Installed\\" + currentFile.Name, currentFile);
								}
							}
						}
						// Successful, would've thrown into the catch block otherwise.
						ShowGLMessageBox(GLDialogText("bug_report", "saved").Replace("[filename]", fileName), GLDialogText("bug_report", "title"));
					}
				}
			} catch {
				ShowGLMessageBox(GLDialogText("bug_report", "save_failed"), GLDialogText("bug_report", "title"));
			}
		}

		// ===== RailDriver calibration =====

		private void ShowGLRaildriverCalibration() {
			if (Program.Joysticks.RailDriverCount == 0) {
				ShowGLMessageBox(GLDialogText("raildriver", "notdetected"), Application.ProductName);
				return;
			}
			GLPageHost host = CurrentGLHost();
			if (host == null || !host.Ready) {
				return;
			}
			GLRaildriverCalibrationView view = new GLRaildriverCalibrationView(host.Renderer, host.GetTexture);
			view.Closed += (sender, e) => host.HideOverlay(view);
			host.ShowOverlay(view);
			view.Show();
			host.Invalidate();
		}

		// ===== image viewer / export =====

		private void ShowGLImageDialog(Image image) {
			GLPageHost host = glStartHost;
			if (host == null || !host.Ready || image == null) {
				return;
			}
			GLImageViewerPanel panel = new GLImageViewerPanel(host.Renderer);
			panel.Closed += (sender, e) => host.HideOverlay(panel);
			host.ShowOverlay(panel);
			panel.Show(host.GetTexture(image), false);
			host.Invalidate();
		}

		private void ShowGLImageExportDialog(Image image, bool isMap, string routeFile) {
			GLPageHost host = glStartHost;
			if (host == null || !host.Ready || image == null) {
				return;
			}
			GLImageViewerPanel panel = new GLImageViewerPanel(host.Renderer);
			panel.Closed += (sender, e) => host.HideOverlay(panel);
			panel.BrowseRequested += (sender, e) => BrowseGLImageExport(panel);
			panel.ExportRequested += (sender, e) => ExportGLImage(panel, e, isMap);
			host.ShowOverlay(panel);
			string suffix = isMap ? " - Map" : " - Gradient Profile";
			panel.PathText = System.IO.Path.Combine(
				System.IO.Path.GetDirectoryName(routeFile),
				System.IO.Path.GetFileNameWithoutExtension(routeFile) + suffix + ".png");
			panel.Show(host.GetTexture(image), true);
			host.Invalidate();
		}

		private void BrowseGLImageExport(GLImageViewerPanel panel) {
			bool jpg = panel.IsJpegFormat;
			ShowGLSaveFilePicker(@"Export Image",
				System.IO.Path.GetDirectoryName(panel.PathText),
				jpg ? "*.jpg" : "*.png",
				System.IO.Path.GetFileName(panel.PathText),
				jpg ? "jpg" : "png",
				picked => panel.PathText = picked);
		}

		private void ExportGLImage(GLImageViewerPanel panel, GLImageExportEventArgs args, bool isMap) {
			string extension = args.IsJpeg ? "jpg" : "png";
			string directory = System.IO.Path.GetDirectoryName(args.Path);
			if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) {
				ShowGLMessageBox(GLDialogText("errors", "security_checkaccess"), @"Export Image");
				return;
			}
			string finalPath = args.Path;
			if (!string.Equals(System.IO.Path.GetExtension(finalPath), "." + extension, StringComparison.OrdinalIgnoreCase)) {
				finalPath = System.IO.Path.ChangeExtension(finalPath, extension);
			}
			bool transparent = !args.IsJpeg && args.Transparent;
			try {
				// Scale the font with the export width so text stays readable at any size.
				float scale = (float)args.Width / 640.0f;
				Font normalFont = Program.Renderer.Fonts.NormalFont.Font;
				using (Font font = new Font(normalFont.FontFamily, normalFont.Size * scale)) {
					using (Image image = isMap
						? Illustrations.CreateRouteMap(args.Width, args.Height, false, out _, font: font, transparent: transparent)
						: Illustrations.CreateRouteGradientProfile(args.Width, args.Height, false, font: font, transparent: transparent)) {
						if (args.IsJpeg) {
							SaveAsJpeg(image, finalPath);
						} else {
							image.Save(finalPath, System.Drawing.Imaging.ImageFormat.Png);
						}
					}
				}
			} catch (Exception ex) {
				Program.FileSystem.AppendToLogFile($"Export failed ({finalPath}): {ex}");
				ShowGLMessageBox(ex.Message + "\n" + finalPath, @"Export Image");
				return;
			}
			Program.FileSystem.AppendToLogFile($"Exported image: {finalPath}");
			glStartHost.HideOverlay(panel);
		}

		private static void SaveAsJpeg(Image image, string path) {
			System.Drawing.Imaging.ImageCodecInfo jpegCodec = null;
			System.Drawing.Imaging.ImageCodecInfo[] codecs = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders();
			for (int i = 0; i < codecs.Length; i++) {
				if (codecs[i].MimeType == "image/jpeg") {
					jpegCodec = codecs[i];
					break;
				}
			}
			System.Drawing.Imaging.EncoderParameters parameters = new System.Drawing.Imaging.EncoderParameters(1);
			parameters.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
			image.Save(path, jpegCodec, parameters);
		}

		// ===== text input dialogs (Packages) =====

		private void ShowGLInputDialog(string title, string label, string initial, Action<string> onOk) {
			GLPageHost host = CurrentGLHost();
			if (host == null || !host.Ready) {
				return;
			}
			GLInputDialog dialog = new GLInputDialog(host.Renderer);
			dialog.OkText = GLDialogText("packages", "button_ok");
			dialog.CancelText = GLDialogText("packages", "button_cancel");
			dialog.Result += (sender, e) => {
				host.HideOverlay(dialog);
				if (e.Result == GLDialogResult.Ok) {
					onOk?.Invoke(dialog.InputText);
				}
			};
			host.ShowOverlay(dialog);
			dialog.Show(title, label, initial);
			host.Invalidate();
		}

		private void ShowGLVersionDialog(string title, string currentVersion, Action<string, string> onOk) {
			GLPageHost host = CurrentGLHost();
			if (host == null || !host.Ready) {
				return;
			}
			GLInputDialog dialog = new GLInputDialog(host.Renderer);
			dialog.OkText = GLDialogText("packages", "button_ok");
			dialog.CancelText = GLDialogText("packages", "button_cancel");
			dialog.Result += (sender, e) => {
				host.HideOverlay(dialog);
				if (e.Result == GLDialogResult.Ok) {
					onOk?.Invoke(dialog.InputText, dialog.SecondInputText);
				}
			};
			host.ShowOverlay(dialog);
			dialog.Show(title,
				GLDialogText("packages", "list_minimum"), currentVersion,
				GLDialogText("packages", "list_maximum"), currentVersion);
			host.Invalidate();
		}

		// ===== file/folder pickers (GL replacement for the WinForms dialogs) =====

		private string glLastPickerDirectory;

		private static string ResolveGLPickerDirectory(string preferred) {
			if (!string.IsNullOrEmpty(preferred) && Directory.Exists(preferred)) {
				return preferred;
			}
			string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
			if (!string.IsNullOrEmpty(documents) && Directory.Exists(documents)) {
				return documents;
			}
			string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
			if (!string.IsNullOrEmpty(desktop) && Directory.Exists(desktop)) {
				return desktop;
			}
			return preferred;
		}

		private void RememberGLPickerDirectory(string picked, GLFileDialogMode mode) {
			glLastPickerDirectory = mode == GLFileDialogMode.SelectFolder
				? picked
				: System.IO.Path.GetDirectoryName(picked);
		}

		private void ShowGLOpenFilePicker(string title, string initialDirectory, string filter, bool requireExistingFile, Action<string> onPicked) {
			ShowGLFilePicker(GLFileDialogMode.OpenFile, title, initialDirectory, filter, null, null, requireExistingFile, false, onPicked);
		}

		private void ShowGLSaveFilePicker(string title, string initialDirectory, string filter, string suggestedFileName, string defaultExtension, Action<string> onPicked) {
			ShowGLFilePicker(GLFileDialogMode.SaveFile, title, initialDirectory, filter, suggestedFileName, defaultExtension, false, true, onPicked);
		}

		private void ShowGLFolderPicker(string title, string initialDirectory, Action<string> onPicked) {
			ShowGLFilePicker(GLFileDialogMode.SelectFolder, title, initialDirectory, null, null, null, false, false, onPicked);
		}

		private void ShowGLFilePicker(GLFileDialogMode mode, string title, string initialDirectory, string filter, string suggestedFileName, string defaultExtension, bool requireExistingFile, bool promptOverwrite, Action<string> onPicked) {
			GLPageHost host = CurrentGLHost();
			if (host == null || !host.Ready) {
				return;
			}
			if (string.IsNullOrEmpty(title)) {
				title = mode == GLFileDialogMode.SaveFile ? "Save" : mode == GLFileDialogMode.SelectFolder ? "Select Folder" : "Open";
			}
			GLFileDialog dialog = new GLFileDialog(host.Renderer);
			dialog.Result += (sender, e) => {
				host.HideOverlay(dialog);
				if (e.Result != GLDialogResult.Ok) {
					return;
				}
				string picked = dialog.FileName;
				if (string.IsNullOrEmpty(picked)) {
					return;
				}
				if (mode == GLFileDialogMode.SaveFile && !string.IsNullOrEmpty(defaultExtension) && string.IsNullOrEmpty(System.IO.Path.GetExtension(picked))) {
					picked = System.IO.Path.ChangeExtension(picked, defaultExtension);
				}
				if (mode == GLFileDialogMode.OpenFile && requireExistingFile && !File.Exists(picked)) {
					ShowGLMessageBox(GLDialogText("errors", "filesystem_invalid") + Environment.NewLine + Environment.NewLine + picked, Application.ProductName);
					return;
				}
				if (mode == GLFileDialogMode.SaveFile && promptOverwrite && File.Exists(picked)) {
					string existing = picked;
					ShowGLMessageBox($"{existing} already exists. Overwrite?", title, GLDialogButtons.YesNo, result => {
						if (result == GLDialogResult.Yes) {
							RememberGLPickerDirectory(existing, mode);
							onPicked?.Invoke(existing);
						}
					});
					return;
				}
				RememberGLPickerDirectory(picked, mode);
				onPicked?.Invoke(picked);
			};
			host.ShowOverlay(dialog);
			dialog.Show(ResolveGLPickerDirectory(initialDirectory ?? glLastPickerDirectory), title, mode, filter);
			if (!string.IsNullOrEmpty(suggestedFileName)) {
				dialog.NameField.Text = suggestedFileName;
			}
			GLControl.FocusedControl = dialog.NameField;
			host.Invalidate();
		}
	}
}
