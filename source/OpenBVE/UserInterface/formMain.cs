using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Windows.Forms;
using System.Xml;
using LibRender2.MotionBlurs;
using LibRender2.Primitives;
using LibRender2.Text;
using OpenBve.Input;
using OpenBveApi;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Packages;
using OpenBveApi.Interface;
using OpenBveApi.Objects;
using OpenTK.Input;
using ButtonState = OpenTK.Input.ButtonState;
using ContentAlignment = System.Drawing.ContentAlignment;
using Control = System.Windows.Forms.Control;
using Path = OpenBveApi.Path;

namespace OpenBve {
	/// <summary>
	/// Launcher logic holder hosted on a single OpenTK GameWindow (see
	/// GLPageHost + RunLauncher). No longer a WinForms Form: page/dialog
	/// content is 100% GLUI; remaining WinForms references are the
	/// pre-GL failure fallbacks only.
	/// </summary>
	internal partial class formMain
	{
		private formMain()
		{
		}

		internal static LaunchParameters ShowMainDialog(LaunchParameters initial)
		{
			formMain mainDialog = new formMain();
			mainDialog.Result = initial;
			mainDialog.RunLauncher();
			return mainDialog.Result;
		}

		/// <summary>Content-area width in layout units (window minus sidebar), for page root construction.</summary>
		private static float GLContentWidth => (float)GLPageHost.ContentLayoutSize.X;

		/// <summary>Content-area height in layout units, for page root construction.</summary>
		private static float GLContentHeight => (float)GLPageHost.ContentLayoutSize.Y;

		/// <summary>Creates the launcher window, runs the GL setups and the dirty-only ProcessEvents loop.</summary>
		private void RunLauncher() {
			int width = Interface.CurrentOptions.MainMenuWidth;
			int height = Interface.CurrentOptions.MainMenuHeight;
			bool maximized = width == -1 && height == -1;
			if (!maximized && (width <= 0 || height <= 0)) {
				width = 875;
				height = 700;
			}
			var window = GLPageHost.CreateLauncherWindow(width, height);
			try {
				string file = Path.CombineFile(Program.FileSystem.GetDataFolder(), "icon.ico");
				window.Icon = new Icon(file);
			} catch {
				// Ignored
			}
			if (maximized) {
				window.WindowState = OpenTK.WindowState.Maximized;
			} else {
				System.Drawing.Rectangle bounds = OpenTK.DisplayDevice.Default.Bounds;
				window.Location = new System.Drawing.Point(bounds.Left + (bounds.Width - width) / 2, bounds.Top + (bounds.Height - height) / 2);
				if (width >= 0.95 * bounds.Width || height >= 0.95 * bounds.Height) {
					window.WindowState = OpenTK.WindowState.Maximized;
				}
			}
			window.Closing += OnLauncherClosing;
			OnLauncherLoad();
			GlSidebarOnLoad(this, EventArgs.Empty);
			GlStartPageOnLoad(this, EventArgs.Empty);
			GlReviewPageOnLoad(this, EventArgs.Empty);
			GlControlsPageOnLoad(this, EventArgs.Empty);
			GlOptionsPageOnLoad(this, EventArgs.Empty);
			GlPackagesPageOnLoad(this, EventArgs.Empty);
			GLPageHost.InitializeShared();
			// OnLauncherLoad's SetGLNavPage ran before the hosts existed, so
			// activate the initial page now that hosts + renderer are ready.
			SetGLNavPage(glNavPage);
			window.Visible = true;
			DateTime lastTick = DateTime.MinValue;
			while (!window.IsExiting && !GLPageHost.ExitRequested) {
				window.ProcessEvents();
				if (GLPageHost.ExitRequested) {
					break;
				}
				GLPageHost.DrainUIQueue();
				DateTime now = DateTime.UtcNow;
				if ((now - lastTick).TotalMilliseconds >= 100.0) {
					lastTick = now;
					TickLauncher();
				}
				if (GLPageHost.NeedsRedraw) {
					GLPageHost.NeedsRedraw = false;
					GLPageHost.DrawFrame();
				} else {
					System.Threading.Thread.Sleep(5);
				}
			}
			GLPageHost.Shutdown();
		}

		private void OnLauncherClosing(object sender, System.ComponentModel.CancelEventArgs e) {
			// Always complete closing through the save flow + RequestExit;
			// the native close is suppressed so saves/dialogs can finish.
			e.Cancel = true;
			if (workerThread.IsBusy) {
				ShowGLMessageBox(Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages", "error_busy_thread"}), Application.ProductName);
				return;
			}
			buttonClose_Click(null, EventArgs.Empty);
		}

		// members
		private LaunchParameters Result;
		private int[] EncodingCodepages;
		private Image JoystickImage;
		private Image RailDriverImage;
		private Image GamepadImage;
		private Image XboxImage;
		private Image ZukiImage;

		/// <summary>Sentinel sender passed to buttonClose_Click when starting the game (GLUI Start button).</summary>
		private static readonly object StartGame = new object();

		/// <summary>Compatibility signal-set name to file map, shared by the GLUI start page and Options.</summary>
		private readonly Dictionary<string, string> compatibilitySignals = new Dictionary<string, string>();

		private void LoadCompatibilitySignalSets()
		{
			string[] possibleFiles = Directory.GetFiles(Path.CombineDirectory(Program.FileSystem.GetDataFolder("Compatibility"), "Signals"), "*.xml");
			for (int i = 0; i < possibleFiles.Length; i++)
			{
				XmlDocument currentXML = new XmlDocument();
				try
				{
					currentXML.Load(possibleFiles[i]);
					XmlNode node = currentXML.SelectSingleNode("/openBVE/CompatibilitySignals/SignalSetName");
					if (node != null)
					{
						compatibilitySignals.Add(node.InnerText, possibleFiles[i]);
					}
				}
				catch
				{
					//Ignored
				}
			}
		}

		// ====
		// form
		// ====

		// load (window sizing/icon handled by RunLauncher)
		private void OnLauncherLoad()
		{
			System.Globalization.CultureInfo Culture = System.Globalization.CultureInfo.InvariantCulture;
			// options
			Interface.LoadLogs();
			{
				int Tab = 0;
				string[] Args = Environment.GetCommandLineArgs();
				for (int i = 1; i < Args.Length; i++)
				{
					switch (Args[i].ToLowerInvariant())
					{
						case "/newgame": Tab = 0; break;
						case "/review": Tab = 1; break;
						case "/controls": Tab = 2; break;
						case "/options": Tab = 3; break;
						case "/packages": Tab = 4; break;
					}
				}
				switch (Tab)
				{
					case 1: glNavPage = 1; break;
					case 2: glNavPage = 2; break;
					case 3: glNavPage = 3; break;
					case 4: glNavPage = 4; break;
					default: glNavPage = 0; break;
				}
			}
			// icons and images
			string MenuFolder = Program.FileSystem.GetDataFolder("Menu");
			Image KeyboardIcon = LoadImage(MenuFolder, "icon_keyboard.png");
			Image MouseIcon = LoadImage(MenuFolder, "icon_mouse.png");
			Image JoystickIcon = LoadImage(MenuFolder, "icon_joystick.png");
			Image GamepadIcon = LoadImage(MenuFolder, "icon_gamepad.png");
			JoystickImage = LoadImage(MenuFolder, "joystick.png");
			RailDriverImage = LoadImage(MenuFolder, "raildriver2.png");
			GamepadImage = LoadImage(MenuFolder, "gamepad.png");
			XboxImage = LoadImage(MenuFolder, "xbox.png");
			ZukiImage = LoadImage(MenuFolder, "zuki.png");
			// (sidebar logo is loaded by the GLUI sidebar host)
			// encodings
			{
				System.Text.EncodingInfo[] Info = System.Text.Encoding.GetEncodings();
				EncodingCodepages = new int[Info.Length + 1];
				string[] EncodingDescriptions = new string[Info.Length + 1];
				EncodingCodepages[0] = System.Text.Encoding.UTF8.CodePage;
				EncodingDescriptions[0] = $"{System.Text.Encoding.UTF8.EncodingName} - {System.Text.Encoding.UTF8.CodePage}";
				for (int i = 0; i < Info.Length; i++)
				{
					EncodingCodepages[i + 1] = Info[i].CodePage;
					try
					{
						EncodingDescriptions[i + 1] = $"{Info[i].DisplayName} - {Info[i].CodePage.ToString(Culture)}";
					}
					catch
					{
						EncodingDescriptions[i + 1] = Info[i].Name;
					}
				}
				Array.Sort(EncodingDescriptions, EncodingCodepages, 1, Info.Length);
			}
			// review last game (values are populated by the GLUI review page)
			if (Game.LogRouteName.Length == 0 | Game.LogTrainName.Length == 0)
			{
				glNavReviewEnabled = false;
			}
			// controls (list + editor are populated by the GLUI controls page)
			// lists (score log is populated by the GLUI review page)
			if (glReviewReady) PopulateGLReviewPage();
			// result
			Result.Start = false;

			Manipulation.ProgressChanged += OnWorkerProgressChanged;
			Manipulation.ProblemReport += OnWorkerReportsProblem;
			//Load languages last to ensure that everything is populated
			Translations.CurrentLanguageCode = Interface.CurrentOptions.LanguageCode;
			LoadCompatibilitySignalSets();

			SetGLNavPage(glNavPage); // apply the initial page (command-line tab); builds are deferred to InitializeShared
			//Load languages last to ensure that everything is populated
			ApplyLanguage();
		}

		/// <summary>This function is called to change the display language of the program</summary>
		private void ApplyLanguage()
		{
			Translations.SetInGameLanguage(Translations.CurrentLanguageCode);
			// Launcher window title bar
			if (GLPageHost.Window != null) {
				GLPageHost.Window.Title = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"program","title"});
			}
			// Main-panel (sidebar) localisation is read live by SyncGLSidebar.
			// Options-pane localisation now lives in the GLUI options page.
			PopulateGLSettingsPage();
			// Review-pane localisation now lives in the GLUI review page (PopulateGLReviewPage).
			// Controls-page localisation now lives in the GLUI controls page (PopulateGLControlsPage).
			// Package-management localisation now lives in the GLUI packages page.
			PopulateGLPackagesPage();
		}


		// form closing
		private void formMain_FormClosing()
		{
			// Options are written through by the GLUI options page handlers;
			// only start-page-owned and derived values remain here.
			Interface.CurrentOptions.GameMode = glStartReady && glFooter.ModeDropdown != null && glFooter.ModeDropdown.SelectedIndex >= 0
				? (GameMode)glFooter.ModeDropdown.SelectedIndex
				: Interface.CurrentOptions.GameMode;
			Interface.CurrentOptions.RouteFolder = glStartReady && glRouteFolder != null ? glRouteFolder : Interface.CurrentOptions.RouteFolder;
			Interface.CurrentOptions.TrainFolder = glStartReady && glTrainFolder != null ? glTrainFolder : Interface.CurrentOptions.TrainFolder;
			Interface.CurrentOptions.MainMenuWidth = GLPageHost.Window != null && GLPageHost.Window.WindowState == OpenTK.WindowState.Maximized ? -1 : GLPageHost.Window != null ? GLPageHost.Window.ClientSize.Width : Interface.CurrentOptions.MainMenuWidth;
			Interface.CurrentOptions.MainMenuHeight = GLPageHost.Window != null && GLPageHost.Window.WindowState == OpenTK.WindowState.Maximized ? -1 : GLPageHost.Window != null ? GLPageHost.Window.ClientSize.Height : Interface.CurrentOptions.MainMenuHeight;
			// Ensure viewing distance exceeds the near clipping plane (values already in CurrentOptions).
			{
				double maxNearClip = Math.Max(Interface.CurrentOptions.NearClipScenery, Math.Max(Interface.CurrentOptions.NearClipCab, Interface.CurrentOptions.NearClipBase));
				if (Interface.CurrentOptions.ViewingDistance <= maxNearClip)
				{
					Interface.CurrentOptions.ViewingDistance = (int)Math.Ceiling(maxNearClip) + 1;
					Interface.CurrentOptions.QuadTreeLeafSize = Math.Max(50, (int)Math.Ceiling(Interface.CurrentOptions.ViewingDistance / 10.0d) * 10);
				}
			}

			if (Result.Start)
			{
				// recently used routes
				if (Interface.CurrentOptions.RecentlyUsedLimit > 0)
				{
					int i; for (i = 0; i < Interface.CurrentOptions.RecentlyUsedRoutes.Length; i++)
					{
						if (string.Compare(Result.RouteFile, Interface.CurrentOptions.RecentlyUsedRoutes[i], StringComparison.OrdinalIgnoreCase) == 0)
						{
							break;
						}
					}
					if (i == Interface.CurrentOptions.RecentlyUsedRoutes.Length)
					{
						if (Interface.CurrentOptions.RecentlyUsedRoutes.Length < Interface.CurrentOptions.RecentlyUsedLimit)
						{
							Array.Resize(ref Interface.CurrentOptions.RecentlyUsedRoutes, i + 1);
						}
						else {
							i--;
						}
					}
					for (int j = i; j > 0; j--)
					{
						Interface.CurrentOptions.RecentlyUsedRoutes[j] = Interface.CurrentOptions.RecentlyUsedRoutes[j - 1];
					}
					Interface.CurrentOptions.RecentlyUsedRoutes[0] = Result.RouteFile;
				}
				// recently used trains
				if (Interface.CurrentOptions.RecentlyUsedLimit > 0)
				{
					int i; for (i = 0; i < Interface.CurrentOptions.RecentlyUsedTrains.Length; i++)
					{
						if (string.Compare(Result.TrainFolder, Interface.CurrentOptions.RecentlyUsedTrains[i], StringComparison.OrdinalIgnoreCase) == 0)
						{
							break;
						}
					}
					if (i == Interface.CurrentOptions.RecentlyUsedTrains.Length)
					{
						if (Interface.CurrentOptions.RecentlyUsedTrains.Length < Interface.CurrentOptions.RecentlyUsedLimit)
						{
							Array.Resize(ref Interface.CurrentOptions.RecentlyUsedTrains, i + 1);
						}
						else {
							i--;
						}
					}
					for (int j = i; j > 0; j--)
					{
						Interface.CurrentOptions.RecentlyUsedTrains[j] = Interface.CurrentOptions.RecentlyUsedTrains[j - 1];
					}
					Interface.CurrentOptions.RecentlyUsedTrains[0] = Result.TrainFolder;
				}
			}
			// remove non-existing recently used routes
			{
				int n = 0;
				string[] a = new string[Interface.CurrentOptions.RecentlyUsedRoutes.Length];
				for (int i = 0; i < Interface.CurrentOptions.RecentlyUsedRoutes.Length; i++)
				{
					if (File.Exists(Interface.CurrentOptions.RecentlyUsedRoutes[i]))
					{
						a[n] = Interface.CurrentOptions.RecentlyUsedRoutes[i];
						n++;
					}
				}
				Array.Resize(ref a, n);
				Interface.CurrentOptions.RecentlyUsedRoutes = a;
			}
			// remove non-existing recently used trains
			{
				int n = 0;
				string[] a = new string[Interface.CurrentOptions.RecentlyUsedTrains.Length];
				for (int i = 0; i < Interface.CurrentOptions.RecentlyUsedTrains.Length; i++)
				{
					if ((Interface.CurrentOptions.RecentlyUsedTrains[i].EndsWith(".con", StringComparison.InvariantCultureIgnoreCase) && File.Exists(Interface.CurrentOptions.RecentlyUsedTrains[i])) || Directory.Exists(Interface.CurrentOptions.RecentlyUsedTrains[i]))
					{
						a[n] = Interface.CurrentOptions.RecentlyUsedTrains[i];
						n++;
					}
				}
				Array.Resize(ref a, n);
				Interface.CurrentOptions.RecentlyUsedTrains = a;
			}
			// remove non-existing route encoding mappings
			{
				int n = 0;
				TextEncoding.EncodingValue[] a = new TextEncoding.EncodingValue[Interface.CurrentOptions.RouteEncodings.Length];
				for (int i = 0; i < Interface.CurrentOptions.RouteEncodings.Length; i++)
				{
					if (File.Exists(Interface.CurrentOptions.RouteEncodings[i].Value))
					{
						a[n] = Interface.CurrentOptions.RouteEncodings[i];
						n++;
					}
				}
				Array.Resize(ref a, n);
				Interface.CurrentOptions.RouteEncodings = a;
			}
			// remove non-existing train encoding mappings
			{
				int n = 0;
				TextEncoding.EncodingValue[] a = new TextEncoding.EncodingValue[Interface.CurrentOptions.TrainEncodings.Length];
				for (int i = 0; i < Interface.CurrentOptions.TrainEncodings.Length; i++)
				{
					if (Directory.Exists(Interface.CurrentOptions.TrainEncodings[i].Value))
					{
						a[n] = Interface.CurrentOptions.TrainEncodings[i];
						n++;
					}
				}
				Array.Resize(ref a, n);
				Interface.CurrentOptions.TrainEncodings = a;
			}
			// Remember enabled input device plugins
			{
				List<string> a = new List<string>();
				for (int i = 0; i < InputDevicePlugin.AvailablePluginInfos.Count; i++)
				{
					if (InputDevicePlugin.AvailablePluginInfos[i].Status != InputDevicePlugin.PluginInfo.PluginStatus.Enable) {
						continue;
					}
					string pluginPath = Path.CombineFile(Program.FileSystem.GetDataFolder("InputDevicePlugins"), InputDevicePlugin.AvailablePluginInfos[i].FileName);
					if (File.Exists(pluginPath))
					{
						a.Add(InputDevicePlugin.AvailablePluginInfos[i].FileName);
					}
				}
				Interface.CurrentOptions.EnabledInputDevicePlugins = a.ToArray();
			}
			// Unload input device plugins if we're closing the program
			if (!Result.Start)
			{
				for (int i = 0; i < InputDevicePlugin.AvailablePluginInfos.Count; i++)
				{
					InputDevicePlugin.CallPluginUnload(i);
				}
			}
			Program.Sounds.DeInitialize();
			{
				Program.CurrentHost.UnloadPlugins(out _);
			}

			workerThread.Dispose();
			glConfigOwner?.Dispose();
			glConfigOwner = null;
			// finish (saves complete the close via RequestExit; GL error
			// dialogs defer exit until dismissed)
#if !DEBUG
			try
			{
#endif
				Interface.CurrentOptions.Save(Path.CombineFile(Program.FileSystem.SettingsFolder, "1.5.0/options.cfg"));
				Program.FileSystem.SaveCurrentFileSystemConfiguration();
#if !DEBUG
			}
			catch (Exception ex)
			{
				ShowGLMessageBox(ex.Message, "Save options", GLDialogButtons.Ok, _ => SaveControlsAndExit());
				return;
			}
#endif
			SaveControlsAndExit();
		}

		private void SaveControlsAndExit()
		{
#if !DEBUG
			try
			{
#endif
				Interface.SaveControls(null, Interface.CurrentControls);
#if !DEBUG
			}
			catch (Exception ex)
			{
				ShowGLMessageBox(ex.Message, "Save controls", GLDialogButtons.Ok, _ => GLPageHost.RequestExit());
				return;
			}
#endif
			GLPageHost.RequestExit();
		}

		// ========
		// top page
		// ========

		// page selection

		/// <summary>Launches a web-browser linked to the project homepage</summary>
		private void linkHomepage_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
		{
			try
			{
				Process.Start("http://openbve-project.net");
			}
			catch (Exception ex)
			{
				ShowGLMessageBox(ex.Message, Application.ProductName);
			}
		}

		private bool launcherCloseStarted;
		private void buttonClose_Click(object sender, EventArgs e)
		{
			// Single OT window: closing completes via RequestExit after the
			// saves in formMain_FormClosing (GL error dialogs defer exit
			// until dismissed). No WinForms pump to drain and no Mono kill
			// hack needed: the launcher loop exits cooperatively.
			if (launcherCloseStarted)
			{
				return;
			}
			launcherCloseStarted = true;
			formMain_FormClosing();
		}


		// ======
		// events
		// ======

		// tick

		/// <summary>Periodic launcher tick (formerly the WinForms timer): grab polls + device-state repaint gating.</summary>
		private void TickLauncher()
		{
			// Battery: only enumerate devices when the controls page is shown
			// or a grab is active (the polls below no-op otherwise), and only
			// repaint the controls page when a device state actually changed.
			// All other pages are purely paint-on-demand (Invalidate driven).
			bool controlsPage = glControlsReady && glNavPage == 2;
			if (controlsPage || glKeyGrab || glJoystickGrab)
			{
				Program.Joysticks.RefreshJoysticks();
			}
			PollGLKeyGrab();
			PollGLJoystickGrab();
			if (controlsPage && JoystickStateChanged())
			{
				glControlsHost.Invalidate();
			}
		}
		
		// =========
		// functions
		// =========

		/// <summary>Attempts to load an image into memory using the OpenBVE path resolution API</summary>
		private Image LoadImage(string imageFolder, string fileName)
		{
			try
			{
				fileName = Path.CombineFile(imageFolder, fileName);
				if (File.Exists(fileName))
				{
					try
					{
						return ImageExtensions.FromFile(fileName);
					}
					catch
					{
						return null;
					}
				}
				return null;
			}
			catch
			{
				return null;
			}
		}
	


		private void CheckForUpdate()
		{
			string xmlUrl = Interface.CurrentOptions.DailyBuildUpdates ? "https://vps.bvecornwall.co.uk/OpenBVE/Builds/version.xml" : "http://openbve-project.net/version.xml";
			HttpWebRequest hwRequest = (HttpWebRequest)WebRequest.Create(xmlUrl);
			hwRequest.Timeout = 5000;
			HttpWebResponse hwResponse = null;
			XmlTextReader reader = null;
			string url = null;
			string date = null;
			Version newVersion = new Version();
			try
			{
				hwResponse = (HttpWebResponse)hwRequest.GetResponse();
				// ReSharper disable once AssignNullToNotNullAttribute
				reader = new XmlTextReader(hwResponse.GetResponseStream());
				reader.MoveToContent();
				string elementName = "";
				if ((reader.NodeType == XmlNodeType.Element) &&
					(reader.Name == "openBVE"))
				{
					while (reader.Read())
					{
						if (reader.NodeType == XmlNodeType.Element)
							elementName = reader.Name.ToLowerInvariant();
						else
						{
							if ((reader.NodeType == XmlNodeType.Text) && (reader.HasValue))
							{
								switch (elementName)
								{
									case "version":
										if (!Interface.CurrentOptions.DailyBuildUpdates)
										{
											newVersion = new Version(reader.Value);
										}
										break;
									case "url":
										url = reader.Value;
										break;
									case "date":
										date = reader.Value;
										break;
								}
							}
						}
					}
				}

			}
			catch (WebException)
			{
				//The internet connection is broken.....
				ShowGLMessageBox(Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates_invalid"}), Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates"}));
				return;
			}
			finally
			{
				reader?.Close();
				hwResponse?.Close();
			}
			Version curVersion = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
			if (url == null)
			{
				return;
			}
			if (Interface.CurrentOptions.DailyBuildUpdates)
			{
				string question = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates_daily"});
				question = question.Replace("[date]", date);
				string updatesUrl = url;
				ShowGLMessageBox(question, Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates"}), GLDialogButtons.OkCancel, result => {
					if (result == GLDialogResult.Ok) {
						Process.Start(updatesUrl);
					}
				});
			}
			else
			{
				bool newerVersion = curVersion.CompareTo(newVersion) < 0;
				if (newerVersion)
				{
					string question = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates_new"});
					question = question.Replace("[version]", newVersion.ToString());
					question = question.Replace("[date]", date);
					string updatesUrl = url;
					ShowGLMessageBox(question, Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates"}), GLDialogButtons.OkCancel, result => {
						if (result == GLDialogResult.Ok) {
							Process.Start(updatesUrl);
						}
					});
				}
				else
				{
					ShowGLMessageBox(Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates_old"}), Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates"}));
				}
			}
			
		}

		private void aboutLabel_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
		{
			ShowGLAbout();
		}

		private void linkLabelCheckUpdates_Click(object sender, EventArgs e)
		{
			CheckForUpdate();
		}






		private void linkLabelReportBug_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
		{
			ShowGLBugReport();
		}




		private void textboxTrainDescription_LinkClicked(object sender, LinkClickedEventArgs e)
		{
			Process.Start(e.LinkText);
		}

	}
}
