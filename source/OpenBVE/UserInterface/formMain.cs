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
using LibRender2.Text;
using OpenBve.Input;
using OpenBve.UserInterface;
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
	internal partial class formMain : Form
	{
		private formMain()
		{
			InitializeComponent();
			toolTip = new ToolTip(components);
			Load += GlSidebarOnLoad;
			Load += GlStartPageOnLoad;
			Load += GlReviewPageOnLoad;
			Load += GlControlsPageOnLoad;
			Load += GlOptionsPageOnLoad;
		}

		public sealed override string Text
		{
			get => base.Text;
			set => base.Text = value;
		}
		
		internal static LaunchParameters ShowMainDialog(LaunchParameters initial)
		{
			using (formMain mainDialog = new formMain())
			{
				mainDialog.Result = initial;
				mainDialog.ShowDialog();
				LaunchParameters result = mainDialog.Result;
				//Dispose of the worker thread when closing the form
				//If it's still running, it attempts to update a non-existent form and crashes nastily
				return result;
			}
		}

		// members
		private readonly ToolTip toolTip;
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

		// load
		private void formMain_Load(object sender, EventArgs e)
		{
			MinimumSize = Size;
			if (Interface.CurrentOptions.MainMenuWidth == -1 && Interface.CurrentOptions.MainMenuHeight == -1)
			{
				WindowState = FormWindowState.Maximized;
			}
			else if (Interface.CurrentOptions.MainMenuWidth > 0 && Interface.CurrentOptions.MainMenuHeight > 0)
			{
				Size = new Size(Interface.CurrentOptions.MainMenuWidth, Interface.CurrentOptions.MainMenuHeight);
				CenterToScreen();
			}
			labelVersion.Text = @"v" + Application.ProductVersion + Program.VersionSuffix;
			if (IntPtr.Size != 4)
			{
				labelVersion.Text += @" 64-bit";
			}
			System.Globalization.CultureInfo Culture = System.Globalization.CultureInfo.InvariantCulture;
			// form icon
			try
			{
				string File = Path.CombineFile(Program.FileSystem.GetDataFolder(), "icon.ico");
				Icon = new Icon(File);
			}
			catch
			{
				// Ignored
			}
			radiobuttonStart.Appearance = Appearance.Button;
			radiobuttonStart.AutoSize = false;
			radiobuttonStart.Size = new Size(buttonClose.Width, buttonClose.Height);
			radiobuttonStart.TextAlign = ContentAlignment.MiddleCenter;
			radiobuttonReview.Appearance = Appearance.Button;
			radiobuttonReview.AutoSize = false;
			radiobuttonReview.Size = new Size(buttonClose.Width, buttonClose.Height);
			radiobuttonReview.TextAlign = ContentAlignment.MiddleCenter;
			radiobuttonControls.Appearance = Appearance.Button;
			radiobuttonControls.AutoSize = false;
			radiobuttonControls.Size = new Size(buttonClose.Width, buttonClose.Height);
			radiobuttonControls.TextAlign = ContentAlignment.MiddleCenter;
			radiobuttonOptions.Appearance = Appearance.Button;
			radiobuttonOptions.AutoSize = false;
			radiobuttonOptions.Size = new Size(buttonClose.Width, buttonClose.Height);
			radiobuttonOptions.TextAlign = ContentAlignment.MiddleCenter;
			radioButtonPackages.Appearance = Appearance.Button;
			radioButtonPackages.AutoSize = false;
			radioButtonPackages.Size = new Size(buttonClose.Width, buttonClose.Height);
			radioButtonPackages.TextAlign = ContentAlignment.MiddleCenter;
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
					case 1: radiobuttonReview.Checked = true; break;
					case 2: radiobuttonControls.Checked = true; break;
					case 3: radiobuttonOptions.Checked = true; break;
					case 4: radioButtonPackages.Checked = true; break;
					default: radiobuttonStart.Checked = true; break;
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
			Image Logo = LoadImage(MenuFolder, "logo.png");
			if (Logo != null) pictureboxLogo.Image = Logo;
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
						EncodingDescriptions[i + 1] = Info[i].DisplayName + " - " + Info[i].CodePage.ToString(Culture);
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
				radiobuttonReview.Enabled = false;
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
			try
			{
				SetFont(Controls, Interface.CurrentOptions.Font);
			}
			catch
			{
				// ignore
			}
			
			radiobuttonStart_CheckedChanged(this, EventArgs.Empty); // Mono mucks up the button colors and selections if non-default color and we don't reset them
		}


		public static void SetFont(Control.ControlCollection controls, string fontName)
		{
			foreach (Control ctrl in controls)
			{
				// recursive
				SetFont(ctrl.Controls, fontName);
				ctrl.Font = new Font(fontName, ctrl.Font.Size);
			}
		}

		/// <summary>This function is called to change the display language of the program</summary>
		private void ApplyLanguage()
		{
			Translations.SetInGameLanguage(Translations.CurrentLanguageCode);
			// Main form title bar
			Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"program","title"});
			/*
			 * Localisation for strings in main panel
			 */
			radiobuttonStart.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","start"});
			radiobuttonReview.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","review"});
			radiobuttonControls.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","controls"});
			radiobuttonOptions.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","options"});
			linkHomepage.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","homepage"});
			buttonClose.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","close"});
			radioButtonPackages.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","packages"});
			linkLabelCheckUpdates.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates"});
			linkLabelReportBug.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","reportbug"});
			aboutLabel.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","about"});
			// Options-pane localisation now lives in the GLUI options page.
			PopulateGLSettingsPage();
			// Review-pane localisation now lives in the GLUI review page (PopulateGLReviewPage).
			// Controls-page localisation now lives in the GLUI controls page (PopulateGLControlsPage).
			/*
			 * Localisation for strings in package management display
			 * 
			 */
			//Navigation buttons
			buttonBack.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","button_back"});
			buttonCreatePackage.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","button_create"});
			buttonBack2.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","button_back"});
			buttonNext.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","button_next"});
			buttonCancel.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","button_cancel"});
			buttonProceedAnyway1.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","button_install"});
			buttonCancel2.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","button_cancel"});
			buttonCreateProceed.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","button_next"});
			buttonAbort.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","button_abort"});
			buttonProceedAnyway.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","button_ignore"});
			//Main display tab
			labelPackagesTitle.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","title"});
			labelInstalledPackages.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list"});
			labelPackageListType.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_type"});
			buttonInstallPackage.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","install_button"});
			buttonUninstallPackage.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","uninstall_button"});
			createPackageButton.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_button"});
			comboBoxPackageType.Items[0] = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","type_route"});
			comboBoxPackageType.Items[1] = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","type_train"});
			comboBoxPackageType.Items[2] = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","type_other"});
			routeName.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_name"});
			routeVersion.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_version"});
			routeAuthor.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_author"});
			routeWebsite.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_website"});
			//Creation tab 1
			labelPackageCreationHeader.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_header"});
			SaveFileNameButton.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_saveas_button"});
			labelSaveAs.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_saveas_label"});
			labelDependanciesNextStep.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_dependancies_nextstep"});
			newPackageClearSelectionButton.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_clearselection"});
			addPackageItemsButton.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_additems"});
			labelSelectFiles.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_selecteditems"});
			labelNewGUID.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_new_guid"});
			dataGridViewTextBoxColumn21.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_name"});
			dataGridViewTextBoxColumn22.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_version"});
			dataGridViewTextBoxColumn23.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_author"});
			dataGridViewTextBoxColumn24.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_website"});
			//Replace package panel of creation tab
			replacePackageButton.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","replace_select"});
			packageToReplaceLabel.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","replace_choose"});
			//New package panel
			radioButtonQ2Other.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","type_other"});
			radioButtonQ2Route.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","type_route"});
			radioButtonQ2Train.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","type_train"});
			labelPackageType.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","type_select"});
			labelReplacePackage.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_replace"});
			radioButtonQ1Yes.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_yes"});
			radioButtonQ1No.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_no"});
			//Please wait tab
			labelPleaseWait.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","processing"});
			labelProgressFile.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","unknown_file"});
			//Missing dependancies tab
			/*
			 * NOTE: THIS TAB IS MULTI-FUNCTIONAL, AND MAY BE UPDATED AT RUNTIME
			 * REMEMBER TO RESET AFTERWARDS
			 * 
			 */
			labelMissingDependanciesText1.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","install_dependancies_unmet"});
			labelMissingDependanciesText2.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","shownlist"});
			labelDependancyErrorHeader.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","install_dependancies_unmet_header"});
			//Install tab
			/*
			 * NOTE: THIS TAB IS MULTI-FUNCTIONAL, AND THE HEADER MAY BE UPDATED AT RUNTIME
			 * REMEMBER TO RESET AFTERWARDS
			 * 
			 */
			labelPackageName.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","install_name"});
			labelPackageAuthor.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","install_author"});
			labelPackageVersion.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","install_version"});
			labelPackageWebsite.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","install_website"});
			labelPackageDescription.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","install_description"});

			//Add dependancies panel
			labelDependanciesHeader.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_dependancies"});
			labelInstalledDependancies.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list"});
			labelSelectedDependencies.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","selected"});
			labelDependancyType.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_type"});
			comboBoxDependancyType.Items[0] = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","type_route"});
			comboBoxDependancyType.Items[1] = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","type_train"});
			comboBoxDependancyType.Items[2] = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","type_other"});
			buttonDepends.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_dependancies_add"});
			buttonReccomends.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_reccommends_add"});
			dataGridViewTextBoxColumn13.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_name"});
			dataGridViewTextBoxColumn14.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_version"});
			dataGridViewTextBoxColumn15.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_author"});
			dataGridViewTextBoxColumn16.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_website"});
			dataGridViewTextBoxColumn1.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_name"});
			dataGridViewTextBoxColumn2.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_minimum"});
			dataGridViewTextBoxColumn3.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_maximum"});
			dataGridViewTextBoxColumn4.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_packagetype"});
			buttonRemove.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_dependancies_remove"});
			labelNoDependencyReminder.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","creation_dependancies_skip_if_none"});
			website.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_website"});
			//Version Error panel
			labelBrokenDependancies.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","install_dependancies_broken"});
			labelNewVersion.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","version_new"});
			labelCurrentVersion.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","version_current"});
			dataGridViewTextBoxColumn5.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_name"});
			dataGridViewTextBoxColumn6.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_maximum"});
			dataGridViewTextBoxColumn7.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_minimum"});
			dataGridViewTextBoxColumn8.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_author"});
			website.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_website"});
			groupBoxVersionErrorAction.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","error_action"});
			radioButtonOverwrite.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","error_overwrite"});
			radioButtonReplace.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","error_replace"});
			// *** labelVersionError.Text is set dynamically at runtime ***
			labelVersionErrorHeader.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","install_version_error"});
			dataGridViewTextBoxColumn9.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_name"});
			dataGridViewTextBoxColumn10.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_version"});
			dataGridViewTextBoxColumn11.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_author"});
			dataGridViewTextBoxColumn12.HeaderText = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","list_website"});
			//Please Wait panel
			labelPleaseWait.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages","processing"});
			//Success panel
			// *** Multi-functional, all labels set at runtime ***
			//Uninstall result panel
			// *** All labels set at runtime ***

			
		}


		// form closing
		private void formMain_FormClosing()
		{
			// Options are written through by the GLUI options page handlers;
			// only start-page-owned and derived values remain here.
			Interface.CurrentOptions.GameMode = glStartReady && glModeDropdown != null && glModeDropdown.SelectedIndex >= 0
				? (GameMode)glModeDropdown.SelectedIndex
				: Interface.CurrentOptions.GameMode;
			Interface.CurrentOptions.RouteFolder = glStartReady && glRouteFolder != null ? glRouteFolder : Interface.CurrentOptions.RouteFolder;
			Interface.CurrentOptions.TrainFolder = glStartReady && glTrainFolder != null ? glTrainFolder : Interface.CurrentOptions.TrainFolder;
			Interface.CurrentOptions.MainMenuWidth = WindowState == FormWindowState.Maximized ? -1 : Size.Width;
			Interface.CurrentOptions.MainMenuHeight = WindowState == FormWindowState.Maximized ? -1 : Size.Height;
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
			// finish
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
				MessageBox.Show(ex.Message, "Save options", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			}
#endif
#if !DEBUG
			try
			{
#endif
				Interface.SaveControls(null, Interface.CurrentControls);
#if !DEBUG
			}
			catch (Exception ex)
			{
				MessageBox.Show(ex.Message, "Save controls", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			}
#endif
		}

		// resize
		private void formMain_Resize(object sender, EventArgs e)
		{

		}

		// shown
		private void formMain_Shown(object sender, EventArgs e)
		{
			if (radiobuttonStart.Checked)
			{
				glStartControl?.Focus();
			}
			else if (radiobuttonReview.Checked)
			{
				glReviewControl?.Focus();
			}
			else if (radiobuttonControls.Checked)
			{
				glControlsControl?.Focus();
			}
			else if (radiobuttonOptions.Checked)
			{
				glOptionsControl?.Focus();
			}
			//TODO: Needs focus changing when packages tab is selected
			formMain_Resize(null, null);
			if (WindowState != FormWindowState.Maximized)
			{
				System.Windows.Forms.Screen s = System.Windows.Forms.Screen.FromControl(this);
				if (Width >= 0.95 * s.WorkingArea.Width || Height >= 0.95 * s.WorkingArea.Height)
				{
					WindowState = FormWindowState.Maximized;
				}
			}
			radiobuttonStart.Focus();
			// command-line route/train preselection is handled by the GLUI start page
			// (PopulateGLStartPage initial selection from Result).
		}



		// ========
		// top page
		// ========

		// page selection
		private void radiobuttonStart_CheckedChanged(object sender, EventArgs e)
		{
			if (workerThread.IsBusy)
			{
				radioButtonPackages.Checked = true;
				//If the worker thread is currently extracting or creating a package, don't allow the user to cancel...
				return;
			}
			panelStart.Visible = true;
			panelReview.Visible = false;
			panelControls.Visible = false;
			panelOptions.Visible = false;
			panelPackages.Visible = false;
			UpdatePanelColor();
			//Update the route/ train displays in case a package has been installed
			if (glStartReady) PopulateGLStartPage();
			
		}
		private void radiobuttonReview_CheckedChanged(object sender, EventArgs e)
		{
			if (workerThread.IsBusy)
			{
				radioButtonPackages.Checked = true;
				//If the worker thread is currently extracting or creating a package, don't allow the user to cancel...
				return;
			}
			panelReview.Visible = true;
			panelStart.Visible = false;
			panelControls.Visible = false;
			panelOptions.Visible = false;
			panelPackages.Visible = false;
			UpdatePanelColor();
			if (glReviewReady) PopulateGLReviewPage();
			glReviewControl?.Focus();
		}
		private void radiobuttonControls_CheckedChanged(object sender, EventArgs e)
		{
			if (workerThread.IsBusy)
			{
				radioButtonPackages.Checked = true;
				//If the worker thread is currently extracting or creating a package, don't allow the user to cancel...
				return;
			}
			panelControls.Visible = true;
			panelStart.Visible = false;
			panelReview.Visible = false;
			panelOptions.Visible = false;
			panelPackages.Visible = false;
			UpdatePanelColor();
			if (glControlsReady) PopulateGLControlsPage();
			glControlsControl?.Focus();
		}
		private void radiobuttonOptions_CheckedChanged(object sender, EventArgs e)
		{
			if (workerThread.IsBusy)
			{
				radioButtonPackages.Checked = true;
				//If the worker thread is currently extracting or creating a package, don't allow the user to cancel...
				return;
			}
			panelOptions.Visible = true;
			panelStart.Visible = false;
			panelReview.Visible = false;
			panelControls.Visible = false;
			panelPackages.Visible = false;
			UpdatePanelColor();
			if (glOptionsReady)
			{
				PopulateGLSettingsPage();
				glOptionsPanel.SetPage(0);
			}
			glOptionsControl?.Focus();
		}
		private void radioButtonPackages_CheckedChanged(object sender, EventArgs e)
		{
			if (radioButtonPackages.Checked && workerThread.IsBusy)
			{
				return;
			}
			panelOptions.Visible = false;
			panelStart.Visible = false;
			panelReview.Visible = false;
			panelControls.Visible = false;
			panelPackages.Visible = true;
			UpdatePanelColor();
			//Load packages & rest panel states
			if (radioButtonPackages.Checked)
			{
				ResetInstallerPanels();
				if (Database.LoadDatabase(Program.FileSystem.PackageDatabaseFolder, currentDatabaseFile, out string[] errorMessage))
				{
					PopulatePackageList(Database.currentDatabase.InstalledRoutes, dataGridViewPackages, true, false, false);
				}
				if (errorMessage.Length != 0)
				{
					MessageBox.Show(Translations.GetInterfaceString(HostApplication.OpenBve, errorMessage));
				}
				comboBoxPackageType.SelectedIndex = 0;
			}
		}

		private void UpdatePanelColor() {
			if(panelStart.Visible) {
				panelPanels.BackColor = panelStart.BackColor;
				radiobuttonStart.BackColor = Color.White;
			} else {
				radiobuttonStart.BackColor = Color.LightGray;
			}

			if (panelReview.Visible) {
				panelPanels.BackColor = panelReview.BackColor;
				radiobuttonReview.BackColor = Color.White;
			} else {
				radiobuttonReview.BackColor = Color.LightGray;
			}

			if (panelControls.Visible) {
				panelPanels.BackColor = panelControls.BackColor;
				radiobuttonControls.BackColor = Color.White;
			} else {
				radiobuttonControls.BackColor = Color.LightGray;
			}

			if (panelOptions.Visible) {
				panelPanels.BackColor = panelOptions.BackColor;
				radiobuttonOptions.BackColor = Color.White;
			} else {
				radiobuttonOptions.BackColor = Color.LightGray;
			}

			if (panelPackages.Visible) {
				panelPanels.BackColor = labelPackagesTitle.BackColor;
				radioButtonPackages.BackColor = Color.White;
			} else {
				radioButtonPackages.BackColor = Color.LightGray;
			}
		}

		/// <summary>Launches a web-browser linked to the project homepage</summary>
		private void linkHomepage_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
		{
			try
			{
				Process.Start("http://openbve-project.net");
			}
			catch (Exception ex)
			{
				MessageBox.Show(ex.Message, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Hand);
			}
		}

		private bool currentlyClosing = false;
		private void buttonClose_Click(object sender, EventArgs e)
		{
			currentlyClosing = true;
			if (sender != null)
			{
				//Don't cause an infinite loop
				Close();
			}
			//HACK: Call Application.DoEvents() to force the message pump to process all pending messages when the form closes
			//This fixes the main form failing to close on Linux
			formMain_FormClosing();
			Application.DoEvents();
			if (Program.CurrentHost.MonoRuntime && sender != StartGame)
			{
				//On some systems, the process *still* seems to hang around
				//https://github.com/leezer3/OpenBVE/issues/213
				//Altered (again) https://github.com/cefsharp/CefSharp/issues/990#issuecomment-134962152
				Process.GetCurrentProcess().Kill();
			}
		}

		protected override void OnFormClosing(FormClosingEventArgs e)
		{
			if (currentlyClosing)
			{
				return;
			}
			//Call the explicit closing method
			buttonClose_Click(null, e);
		}


		// ======
		// events
		// ======

		// tick

		private void timerEvents_Tick(object sender, EventArgs e)
		{
			Program.Joysticks.RefreshJoysticks();
			PollGLKeyGrab();
			PollGLJoystickGrab();
			if (glControlsReady && panelControls.Visible)
			{
				glControlsControl.Invalidate();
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
	
		/// <summary>Attempts to load an image into a picture box using the OpenBVE path resolution API</summary>
		private void TryLoadImage(PictureBox pictureBox, string imageFile)
		{
			try
			{
				if (!File.Exists(imageFile))
				{
					string menuFolder = Program.FileSystem.GetDataFolder("Menu");
					imageFile = Path.CombineFile(menuFolder, imageFile);
				}
				if (File.Exists(imageFile))
				{
					FileInfo f = new FileInfo(imageFile);
					if (f.Length == 0)
					{
						pictureBox.Image = pictureBox.ErrorImage;
						return;
					}
					try
					{
						pictureBox.Image = ImageExtensions.FromFile(imageFile);
						return;
					}
					catch
					{
						pictureBox.Image = pictureBox.ErrorImage;
						return;
					}
				}
				pictureBox.Image = pictureBox.ErrorImage;
			}
			catch
			{
				pictureBox.Image = pictureBox.ErrorImage;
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
				MessageBox.Show(Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates_invalid"}), Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates"}), MessageBoxButtons.OK, MessageBoxIcon.Error);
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
				if (DialogResult.OK == MessageBox.Show(this, question, Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates"}), MessageBoxButtons.OKCancel, MessageBoxIcon.Question))
				{
					Process.Start(url);
				}
			}
			else
			{
				bool newerVersion = curVersion.CompareTo(newVersion) < 0;
				if (newerVersion)
				{
					string question = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates_new"});
					question = question.Replace("[version]", newVersion.ToString());
					question = question.Replace("[date]", date);
					if (DialogResult.OK == MessageBox.Show(this, question, Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates"}), MessageBoxButtons.OKCancel, MessageBoxIcon.Question))
					{
						Process.Start(url);
					}
				}
				else
				{
					MessageBox.Show(Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel","updates_old"}));
				}
			}
			
		}

		private void aboutLabel_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
		{
			using (FormAbout f = new FormAbout()) {
				f.ShowDialog();
			}
		}

		private void linkLabelCheckUpdates_Click(object sender, EventArgs e)
		{
			CheckForUpdate();
		}






		private void linkLabelReportBug_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
		{
			var bugReportForm = new formBugReport();
			bugReportForm.ShowDialog();
		}



		private void panelPackageInstall_DragEnter(object sender, DragEventArgs e)
		{
			if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
		}

		private void textboxTrainDescription_LinkClicked(object sender, LinkClickedEventArgs e)
		{
			Process.Start(e.LinkText);
		}

	}
}
