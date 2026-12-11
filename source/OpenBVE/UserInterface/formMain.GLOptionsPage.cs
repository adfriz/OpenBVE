using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using LibRender2;
using LibRender2.MotionBlurs;
using LibRender2.Overlays;
using LibRender2.Primitives;
using LibRender2.Text;
using LibRender2.Textures;
using OpenBve.Graphics;
using OpenBve.UserInterface;
using OpenBveApi;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Objects;
using OpenBveApi.Packages;
using OpenBveApi.Textures;
using OpenTK.Graphics.OpenGL;
using Path = OpenBveApi.Path;
using Vector2 = OpenBveApi.Math.Vector2;

namespace OpenBve {
	internal partial class formMain {
		// GLUI options page: native GLUI implementation (no WinForms mirroring,
		// no WinForms fallback). Every control writes through to
		// Interface.CurrentOptions on change (seeded from it at populate), so
		// the form-closing save path no longer reads option controls.
		private OpenTK.GLControl glOptionsControl;
		private NewRenderer glOptionsRenderer;
		private GLPanelContainer glOptionsRoot;
		private GLOptionsPanel glOptionsPanel;
		private bool glOptionsReady;
		private bool glOptionsFailed;
		private bool glUpdatingOptions;
		private ToneMappingLook[] toneMapLookList = new ToneMappingLook[0];
		private UpscalerQuality[] upscalerQualityList = new UpscalerQuality[0];
		private readonly List<string> glFontNames = new List<string>();
		private readonly Dictionary<Image, Texture> glOptionsIconCache = new Dictionary<Image, Texture>();
		private readonly List<Bitmap> glOptionsBitmaps = new List<Bitmap>();

		private void GlOptionsPageOnLoad(object sender, EventArgs e) {
			SetupGLOptionsPage();
		}

		private void SetupGLOptionsPage() {
			try {
				glOptionsRenderer = new NewRenderer(Program.CurrentHost, Interface.CurrentOptions, Program.FileSystem);
				glOptionsRenderer.Screen.Width = panelOptions.Width;
				glOptionsRenderer.Screen.Height = panelOptions.Height;

				glOptionsControl = new OpenTK.GLControl {
					Dock = DockStyle.Fill,
					VSync = false,
					BackColor = Color.Gray
				};
				glOptionsControl.Load += GlOptionsControlLoad;
				glOptionsControl.Paint += GlOptionsControlPaint;
				int ScaleX(int x) => (int)(x * glOptionsRenderer.ScaleFactor.X);
				int ScaleY(int y) => (int)(y * glOptionsRenderer.ScaleFactor.Y);
				glOptionsControl.MouseDown += (s, e) => {
					if (e.Button == MouseButtons.Left && glOptionsReady) {
						glOptionsControl.Focus();
						glOptionsRoot.MouseDown(ScaleX(e.X), ScaleY(e.Y));
						glOptionsControl.Invalidate();
					}
				};
				glOptionsControl.MouseMove += (s, e) => {
					if (glOptionsReady) {
						glOptionsRoot.MouseMove(ScaleX(e.X), ScaleY(e.Y));
						glOptionsControl.Invalidate();
					}
				};
				glOptionsControl.MouseUp += (s, e) => {
					if (e.Button == MouseButtons.Left && glOptionsReady) {
						glOptionsRoot.MouseUp(ScaleX(e.X), ScaleY(e.Y));
						glOptionsControl.Invalidate();
					}
				};
				glOptionsControl.MouseWheel += (s, e) => {
					if (glOptionsReady) {
						glOptionsRoot.MouseWheel(e.Delta / 120);
						glOptionsControl.Invalidate();
					}
				};
				glOptionsControl.TabStop = false;
				glOptionsControl.PreviewKeyDown += (s, e) => {
					if (!glOptionsReady) return;
					if (e.KeyCode == System.Windows.Forms.Keys.Tab) {
						if (e.Shift) glOptionsRoot.MoveFocusPrevious();
						else glOptionsRoot.MoveFocusNext();
						e.IsInputKey = true;
						glOptionsControl.Invalidate();
					}
				};
				glOptionsControl.KeyDown += (s, e) => {
					if (!glOptionsReady || e.KeyCode == System.Windows.Forms.Keys.Tab) return;
					OpenTK.Input.Key? key = WinFormsKeyToOpenTK(e.KeyCode);
					if (key != null) {
						GLControl.FocusedControl?.KeyDown(key.Value);
						glOptionsControl.Invalidate();
					}
				};
				glOptionsControl.Resize += (s, e) => glOptionsControl.Invalidate();
				for (int i = panelOptions.Controls.Count - 1; i >= 0; i--) {
					panelOptions.Controls.RemoveAt(i);
				}
				panelOptions.Controls.Add(glOptionsControl);
				glOptionsControl.BringToFront();
				Closed += GlOptionsOnClosed;
			} catch (Exception ex) {
				FailGLOptionsPage(ex);
			}
		}

		private void GlOptionsControlLoad(object sender, EventArgs e) {
			try {
				glOptionsControl.MakeCurrent();
				if (Program.Renderer.TextureManager == null) {
					ConstructorInfo ctor = typeof(TextureManager).GetConstructor(
						BindingFlags.NonPublic | BindingFlags.Instance, null,
						new[] {typeof(OpenBveApi.Hosts.HostInterface), typeof(BaseRenderer)}, null);
				Program.Renderer.TextureManager = (TextureManager)ctor.Invoke(new object[] {Program.CurrentHost, Program.Renderer});
				}
				EnsureGLPlugins();
				glOptionsRenderer.Initialize();
				BuildGLOptionsPage();
				PopulateGLSettingsPage();
				glOptionsReady = true;
				glOptionsControl.Invalidate();
			} catch (Exception ex) {
				FailGLOptionsPage(ex);
			}
		}

		private Texture GetGLOptionsTexture(Image image) {
			if (image == null) {
				return null;
			}
			if (glOptionsIconCache.TryGetValue(image, out Texture cached)) {
				return cached;
			}
			try {
				Bitmap bmp = new Bitmap(image);
				glOptionsBitmaps.Add(bmp);
				Texture tex = glOptionsRenderer.TextureManager.RegisterTexture(bmp);
				glOptionsRenderer.TextureManager.LoadTexture(ref tex, OpenGlTextureWrapMode.ClampClamp, 0, Interface.CurrentOptions.Interpolation, Interface.CurrentOptions.AnisotropicFilteringLevel);
				glOptionsIconCache[image] = tex;
				return tex;
			} catch {
				return null;
			}
		}

		private static string GLOptionsText(params string[] keys) {
			return Translations.GetInterfaceString(HostApplication.OpenBve, keys);
		}

		private static string GLOptionsTextFallback(string fallback, params string[] keys) {
			string text = GLOptionsText(keys);
			return text == keys[keys.Length - 1] ? fallback : text;
		}

		private void BuildGLOptionsPage() {
			BaseRenderer renderer = glOptionsRenderer;

			glOptionsRoot = GLUI.PanelContainer(renderer, panelOptions.Width, panelOptions.Height, 0f);
			glOptionsRoot.Location = new Vector2(0, 0);
			glOptionsRoot.Size = new Vector2(panelOptions.Width, panelOptions.Height);
			glOptionsRoot.CornerRadius = 0f;

			glOptionsPanel = GLUI.OptionsPanel(renderer, panelOptions.Width, panelOptions.Height);
			GLOptionsPanel panel = glOptionsPanel;
			glOptionsRoot.Children.Add(panel);

			panel.PreviousButton.OnClick += (s, e) => panel.SetPage(panel.CurrentPage - 1);
			panel.NextButton.OnClick += (s, e) => panel.SetPage(panel.CurrentPage + 1);
			panel.LanguageDropdown.SelectionChanged += (s, e) => OnGLLanguageChanged();
			panel.WindowRadio.OnCheckedChanged += (s, e) => { if (panel.WindowRadio.Checked && !glUpdatingOptions) Interface.CurrentOptions.FullscreenMode = false; };
			panel.FullscreenRadio.OnCheckedChanged += (s, e) => { if (panel.FullscreenRadio.Checked && !glUpdatingOptions) Interface.CurrentOptions.FullscreenMode = true; };
			panel.VSyncDropdown.SelectionChanged += (s, e) => OnGLVSyncChanged();
			panel.FPSLimitDropdown.SelectionChanged += (s, e) => {
				if (glUpdatingOptions) return;
				int[] presets = { 0, 30, 60, 120, 240 };
				int idx = panel.FPSLimitDropdown.SelectedIndex;
				Interface.CurrentOptions.FPSLimit = idx >= 0 ? presets[idx] : 0;
			};
			panel.HUDSlider.ValueChanged += (s, e) => {
				if (glUpdatingOptions) return;
				switch ((int)Math.Round(panel.HUDSlider.Value)) {
					case 0: Interface.CurrentOptions.UserInterfaceFolder = "Slim"; break;
					case 1: Interface.CurrentOptions.UserInterfaceFolder = "Default"; break;
					case 2: Interface.CurrentOptions.UserInterfaceFolder = "Large"; break;
				}
			};
			panel.FontDropdown.SelectionChanged += (s, e) => OnGLFontChanged();
			panel.WindowWidthNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.WindowWidth = (int)Math.Round(panel.WindowWidthNumber.Value); };
			panel.WindowHeightNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.WindowHeight = (int)Math.Round(panel.WindowHeightNumber.Value); };
			panel.FullscreenWidthNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.FullscreenWidth = (int)Math.Round(panel.FullscreenWidthNumber.Value); };
			panel.FullscreenHeightNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.FullscreenHeight = (int)Math.Round(panel.FullscreenHeightNumber.Value); };
			panel.FullscreenBitsDropdown.SelectionChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.FullscreenBits = panel.FullscreenBitsDropdown.SelectedIndex == 0 ? 16 : 32; };
			panel.TimeTableDropdown.SelectionChanged += (s, e) => {
				if (glUpdatingOptions) return;
				int idx = panel.TimeTableDropdown.SelectedIndex;
				if (idx >= 0) Interface.CurrentOptions.TimeTableStyle = (TimeTableMode)idx;
			};
			panel.RailDriverUnitsDropdown.SelectionChanged += (s, e) => {
				if (glUpdatingOptions) return;
				switch (panel.RailDriverUnitsDropdown.SelectedIndex) {
					case 0: Interface.CurrentOptions.RailDriverMPH = true; break;
					case 1: Interface.CurrentOptions.RailDriverMPH = false; break;
				}
			};
			panel.RailDriverCalibrationButton.OnClick += (s, e) => {
				using (FormRaildriverCalibration f = new FormRaildriverCalibration()) {
					f.ShowDialog();
				}
			};
			panel.JoysticksUsedCheck.OnCheckedChanged += (s, e) => {
				if (glUpdatingOptions) return;
				Interface.CurrentOptions.UseJoysticks = panel.JoysticksUsedCheck.Checked;
				if (glJoystickView != null) glJoystickView.SectionEnabled = panel.JoysticksUsedCheck.Checked;
			};
			panel.EBAxisCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.AllowAxisEB = panel.EBAxisCheck.Checked; };
			panel.JoystickThresholdSlider.ValueChanged += (s, e) => {
				if (glUpdatingOptions) return;
				Interface.CurrentOptions.JoystickAxisThreshold = panel.JoystickThresholdSlider.Value / 100.0;
				if (glJoystickView != null) glJoystickView.AxisThreshold = Interface.CurrentOptions.JoystickAxisThreshold;
			};
			panel.WarningMessagesCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.ShowWarningMessages = panel.WarningMessagesCheck.Checked; };
			panel.ErrorMessagesCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.ShowErrorMessages = panel.ErrorMessagesCheck.Checked; };
			panel.AccessibilityCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.Accessibility = panel.AccessibilityCheck.Checked; };
			panel.EnableKioskCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.KioskMode = panel.EnableKioskCheck.Checked; };
			panel.KioskTimeoutNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.KioskModeTimer = panel.KioskTimeoutNumber.Value; };
			panel.SoundNumberNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.SoundNumber = (int)Math.Round(panel.SoundNumberNumber.Value); };

			panel.UpscalerDropdown.SelectionChanged += (s, e) => OnGLUpscalerChanged();
			panel.UpscalerQualityDropdown.SelectionChanged += (s, e) => {
				if (glUpdatingOptions) return;
				int idx = panel.UpscalerQualityDropdown.SelectedIndex;
				if (idx >= 0 && idx < upscalerQualityList.Length) Interface.CurrentOptions.UpscalerQuality = upscalerQualityList[idx];
			};
			panel.UpscalerSharpnessSlider.ValueChanged += (s, e) => {
				if (glUpdatingOptions) return;
				panel.UpscalerSharpnessValueLabel.Text = (int)Math.Round(panel.UpscalerSharpnessSlider.Value) + @"%";
				double sharpness = panel.UpscalerSharpnessSlider.Value / 100.0;
				if (Interface.CurrentOptions.UpscalerMode == UpscalerMode.Sgsr1) {
					Interface.CurrentOptions.UpscalerSharpnessSgsr = sharpness;
				} else {
					Interface.CurrentOptions.UpscalerSharpnessFsr = sharpness;
				}
			};
			panel.UpscalerDenoiseCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.UpscalerDenoise = panel.UpscalerDenoiseCheck.Checked; };
			panel.ViewingDistanceNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.ViewingDistance = (int)Math.Round(panel.ViewingDistanceNumber.Value); };
			panel.NearClipSceneryNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.NearClipScenery = panel.NearClipSceneryNumber.Value; };
			panel.NearClipCabNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.NearClipCab = panel.NearClipCabNumber.Value; };
			panel.NearClipBaseNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.NearClipBase = panel.NearClipBaseNumber.Value; };
			panel.MotionBlurDropdown.SelectionChanged += (s, e) => { if (!glUpdatingOptions && panel.MotionBlurDropdown.SelectedIndex >= 0) Interface.CurrentOptions.MotionBlur = (MotionBlurMode)panel.MotionBlurDropdown.SelectedIndex; };
			panel.InterpolationDropdown.SelectionChanged += (s, e) => OnGLInterpolationChanged();
			panel.AnisotropicNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.AnisotropicFilteringLevel = (int)Math.Round(panel.AnisotropicNumber.Value); };
			panel.AntiAliasingNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.AntiAliasingLevel = (int)Math.Round(panel.AntiAliasingNumber.Value); };
			panel.TransparencySlider.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.TransparencyMode = (TransparencyMode)(int)Math.Round(panel.TransparencySlider.Value); };

			panel.ShadowResolutionDropdown.SelectionChanged += (s, e) => OnGLShadowResolutionChanged();
			panel.ShadowDistanceDropdown.SelectionChanged += (s, e) => {
				if (glUpdatingOptions) return;
				switch (panel.ShadowDistanceDropdown.SelectedIndex) {
					case 0: Interface.CurrentOptions.ShadowDrawDistance = ShadowDistance.Near; break;
					case 1: Interface.CurrentOptions.ShadowDrawDistance = ShadowDistance.Medium; break;
					case 2: Interface.CurrentOptions.ShadowDrawDistance = ShadowDistance.Far; break;
					case 3: Interface.CurrentOptions.ShadowDrawDistance = ShadowDistance.VeryFar; break;
					case 4: Interface.CurrentOptions.ShadowDrawDistance = ShadowDistance.ViewingDistance; break;
				}
			};
			panel.ShadowCascadesDropdown.SelectionChanged += (s, e) => {
				if (glUpdatingOptions) return;
				switch (panel.ShadowCascadesDropdown.SelectedIndex) {
					case 0: Interface.CurrentOptions.ShadowCascades = ShadowCascadeCount.Two; break;
					case 1: Interface.CurrentOptions.ShadowCascades = ShadowCascadeCount.Three; break;
					case 2: Interface.CurrentOptions.ShadowCascades = ShadowCascadeCount.Four; break;
				}
			};
			panel.ShadowStrengthSlider.ValueChanged += (s, e) => {
				if (glUpdatingOptions) return;
				panel.ShadowStrengthValueLabel.Text = (int)Math.Round(panel.ShadowStrengthSlider.Value) + @"%";
				Interface.CurrentOptions.ShadowStrength = panel.ShadowStrengthSlider.Value / 100.0;
			};
			panel.ShadowBiasNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.ShadowBias = panel.ShadowBiasNumber.Value; };
			panel.ShadowNormalBiasNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.ShadowNormalBias = panel.ShadowNormalBiasNumber.Value; };
			panel.ShadowFilterCascadesCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.ShadowFilterCascades = panel.ShadowFilterCascadesCheck.Checked; };
			panel.ShadowAutoCascadeCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.ShadowAutoCascadeResolution = panel.ShadowAutoCascadeCheck.Checked; };
			panel.ShadowHighPrecisionCheck.OnCheckedChanged += (s, e) => OnGLShadowHighPrecisionChanged();
			panel.ShadowSmoothCheck.OnCheckedChanged += (s, e) => OnGLShadowSmoothChanged();
			panel.ShadowFilterRadiusDropdown.SelectionChanged += (s, e) => {
				if (glUpdatingOptions) return;
				double[] presets = { 1.0, 1.5, 2.5 };
				int idx = panel.ShadowFilterRadiusDropdown.SelectedIndex;
				if (idx >= 0 && idx < presets.Length) Interface.CurrentOptions.ShadowFilterRadius = presets[idx];
			};
			panel.ShadowLightAngleNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.ShadowLightAngle = panel.ShadowLightAngleNumber.Value; };
			panel.RealisticSkyCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.RealisticSky = panel.RealisticSkyCheck.Checked; };
			panel.SkyAmbientCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.UseSkyAmbientLight = panel.SkyAmbientCheck.Checked; };
			panel.ToneMapDropdown.SelectionChanged += (s, e) => OnGLToneMapChanged();
			panel.ToneMapLookDropdown.SelectionChanged += (s, e) => {
				if (glUpdatingOptions) return;
				int idx = panel.ToneMapLookDropdown.SelectedIndex;
				if (idx >= 0 && idx < toneMapLookList.Length) Interface.CurrentOptions.ToneMapLook = toneMapLookList[idx];
			};
			panel.Panel2ExtendedCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.Panel2ExtendedMode = panel.Panel2ExtendedCheck.Checked; };
			panel.CursorDropdown.SelectionChanged += (s, e) => OnGLCursorChanged();
			panel.HacksCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.EnableBveTsHacks = panel.HacksCheck.Checked; };
			panel.TransparencyFixCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.OldTransparencyMode = panel.TransparencyFixCheck.Checked; };
			panel.UnloadTexturesCheck.OnCheckedChanged += (s, e) => OnGLUnloadTexturesChanged();
			panel.LoadInAdvanceCheck.OnCheckedChanged += (s, e) => OnGLLoadInAdvanceChanged();
			panel.TimeAccelerationNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.TimeAccelerationFactor = (int)panel.TimeAccelerationNumber.Value; };

			panel.InputTable.SelectionChanged += (s, e) => OnGLInputDeviceSelectionChanged();
			panel.InputTable.ItemActivated += (s, e) => {
				if (panel.InputDeviceEnableCheck.Enabled) panel.InputDeviceEnableCheck.Toggle();
			};
			panel.InputDeviceEnableCheck.OnCheckedChanged += (s, e) => OnGLInputDeviceEnableChanged();
			panel.InputDeviceConfigButton.OnClick += (s, e) => {
				int idx = panel.InputTable.SelectedIndex;
				if (idx >= 0) InputDevicePlugin.CallPluginConfig(this, idx);
			};
			panel.RouteDirectoryButton.OnClick += (s, e) => BrowseGLDirectory(path => { Program.FileSystem.RouteInstallationDirectory = path; panel.RouteDirectoryField.Text = path; });
			panel.TrainDirectoryButton.OnClick += (s, e) => BrowseGLDirectory(path => { Program.FileSystem.TrainInstallationDirectory = path; panel.TrainDirectoryField.Text = path; });
			panel.OtherDirectoryButton.OnClick += (s, e) => BrowseGLDirectory(path => { Program.FileSystem.OtherInstallationDirectory = path; panel.OtherDirectoryField.Text = path; });
			panel.MSTSDirectoryButton.OnClick += (s, e) => BrowseGLDirectory(path => { Program.FileSystem.MSTSDirectory = path; panel.MSTSDirectoryField.Text = path; });
			panel.RouteDirectoryField.OnCommit += (s, e) => Program.FileSystem.RouteInstallationDirectory = panel.RouteDirectoryField.Text;
			panel.TrainDirectoryField.OnCommit += (s, e) => Program.FileSystem.TrainInstallationDirectory = panel.TrainDirectoryField.Text;
			panel.OtherDirectoryField.OnCommit += (s, e) => Program.FileSystem.OtherInstallationDirectory = panel.OtherDirectoryField.Text;
			panel.MSTSDirectoryField.OnCommit += (s, e) => Program.FileSystem.MSTSDirectory = panel.MSTSDirectoryField.Text;
			panel.CompressionDropdown.SelectionChanged += (s, e) => {
				if (glUpdatingOptions) return;
				switch (panel.CompressionDropdown.SelectedIndex) {
					case 0: Interface.CurrentOptions.packageCompressionType = CompressionType.Zip; break;
					case 1: Interface.CurrentOptions.packageCompressionType = CompressionType.TarGZ; break;
					case 2: Interface.CurrentOptions.packageCompressionType = CompressionType.BZ2; break;
				}
			};
			panel.CameraInteriorCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.CameraInteriorTransition = panel.CameraInteriorCheck.Checked; };
			panel.CameraExteriorCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.CameraExteriorTransition = panel.CameraExteriorCheck.Checked; };
			panel.CameraTransitionSpeedNumber.ValueChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.CameraTransitionSpeed = panel.CameraTransitionSpeedNumber.Value; };
			panel.XParserDropdown.SelectionChanged += (s, e) => { if (!glUpdatingOptions && panel.XParserDropdown.SelectedIndex >= 0) Interface.CurrentOptions.CurrentXParser = (XParsers)panel.XParserDropdown.SelectedIndex; };
			panel.ObjParserDropdown.SelectionChanged += (s, e) => { if (!glUpdatingOptions && panel.ObjParserDropdown.SelectedIndex >= 0) Interface.CurrentOptions.CurrentObjParser = (ObjParsers)panel.ObjParserDropdown.SelectedIndex; };
			panel.TopplingCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.Toppling = panel.TopplingCheck.Checked; };
			panel.CollisionsCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.Collisions = panel.CollisionsCheck.Checked; };
			panel.DerailmentsCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.Derailments = panel.DerailmentsCheck.Checked; };
			panel.BlackBoxCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.BlackBox = panel.BlackBoxCheck.Checked; };
			panel.LoadingSwayCheck.OnCheckedChanged += (s, e) => { if (!glUpdatingOptions) Interface.CurrentOptions.LoadingSway = panel.LoadingSwayCheck.Checked; };
		}

		private static void BrowseGLDirectory(Action<string> onSelected) {
			using (FolderBrowserDialog dialog = new FolderBrowserDialog()) {
				if (dialog.ShowDialog() == DialogResult.OK) {
					onSelected(dialog.SelectedPath);
				}
			}
		}

		private void OnGLLanguageChanged() {
			if (glUpdatingOptions) return;
			int idx = glOptionsPanel.LanguageDropdown.SelectedIndex;
			if (idx < 0 || idx >= Translations.LanguageCount) return;
			string code = Translations.GetLanguageCodeAt(idx);
			Translations.CurrentLanguageCode = code;
			Interface.CurrentOptions.LanguageCode = code;
			UpdateGLLanguageFlag();
			ApplyLanguage();
		}

		private void UpdateGLLanguageFlag() {
			string flagFolder = Program.FileSystem.GetDataFolder("Flags");
			string path = Translations.GetLanguageFlagPath(flagFolder, Translations.CurrentLanguageCode);
			Image image = null;
			try {
				if (System.IO.File.Exists(path)) image = ImageExtensions.FromFile(path);
			} catch {
				image = null;
			}
			glOptionsPanel.LanguageFlag.Texture = GetGLOptionsTexture(image);
			glOptionsControl?.Invalidate();
		}

		private void OnGLVSyncChanged() {
			UpdateGLFPSLimitEnabled();
			if (!glUpdatingOptions) {
				Interface.CurrentOptions.VerticalSynchronization = glOptionsPanel.VSyncDropdown.SelectedIndex == 1;
			}
		}

		private void UpdateGLFPSLimitEnabled() {
			bool vsyncEnabled = glOptionsPanel.VSyncDropdown.SelectedIndex == 1;
			glOptionsPanel.FPSLimitDropdown.Enabled = !vsyncEnabled;
		}

		private void OnGLFontChanged() {
			if (glUpdatingOptions) return;
			int idx = glOptionsPanel.FontDropdown.SelectedIndex;
			if (idx < 0 || idx >= glFontNames.Count) return;
			string fontName = glFontNames[idx];
			if (fontName == Interface.CurrentOptions.Font) return;
			string oldFont = Interface.CurrentOptions.Font;
			try {
				Interface.CurrentOptions.Font = fontName;
				Program.Renderer.Fonts = new Fonts(Program.CurrentHost, Program.Renderer, fontName);
			} catch {
				MessageBox.Show(@"Failed to set font " + fontName, Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"program", "title"}), MessageBoxButtons.OK, MessageBoxIcon.Warning);
				Interface.CurrentOptions.Font = oldFont;
				Program.Renderer.Fonts = new Fonts(Program.CurrentHost, Program.Renderer, oldFont);
				glUpdatingOptions = true;
				glOptionsPanel.FontDropdown.SelectedIndex = glFontNames.IndexOf(oldFont);
				glUpdatingOptions = false;
			}
		}

		private void OnGLInterpolationChanged() {
			GLOptionsPanel panel = glOptionsPanel;
			int i = panel.InterpolationDropdown.SelectedIndex;
			bool q = i == (int)InterpolationMode.AnisotropicFiltering && panel.AnisotropicNumber.Maximum > panel.AnisotropicNumber.Minimum;
			panel.AnisotropicLabel.Enabled = q;
			panel.AnisotropicNumber.Enabled = q;
			if (!glUpdatingOptions && i >= 0) {
				Interface.CurrentOptions.Interpolation = (InterpolationMode)i;
			}
		}

		private void OnGLShadowResolutionChanged() {
			GLOptionsPanel panel = glOptionsPanel;
			int idx = panel.ShadowResolutionDropdown.SelectedIndex;
			if (!glUpdatingOptions) {
				switch (idx) {
					case 0: Interface.CurrentOptions.ShadowResolution = ShadowMapResolution.Off; break;
					case 1: Interface.CurrentOptions.ShadowResolution = ShadowMapResolution.Low; break;
					case 2: Interface.CurrentOptions.ShadowResolution = ShadowMapResolution.Medium; break;
					case 3: Interface.CurrentOptions.ShadowResolution = ShadowMapResolution.High; break;
					case 4: Interface.CurrentOptions.ShadowResolution = ShadowMapResolution.Ultra; break;
				}
			}
			UpdateGLShadowEnabled();
		}

		private void UpdateGLShadowEnabled() {
			GLOptionsPanel panel = glOptionsPanel;
			bool shadowEnabled = panel.ShadowResolutionDropdown.SelectedIndex != 0;
			panel.ShadowDistanceDropdown.Enabled = shadowEnabled;
			panel.ShadowDistanceLabel.Enabled = shadowEnabled;
			panel.ShadowCascadesDropdown.Enabled = shadowEnabled;
			panel.ShadowCascadesLabel.Enabled = shadowEnabled;
			panel.ShadowStrengthSlider.Enabled = shadowEnabled;
			panel.ShadowStrengthLabel.Enabled = shadowEnabled;
			panel.ShadowStrengthValueLabel.Enabled = shadowEnabled;
			panel.ShadowBiasNumber.Enabled = shadowEnabled;
			panel.ShadowBiasLabel.Enabled = shadowEnabled;
			panel.ShadowNormalBiasNumber.Enabled = shadowEnabled;
			panel.ShadowNormalBiasLabel.Enabled = shadowEnabled;
			panel.ShadowFilterCascadesCheck.Enabled = shadowEnabled;
			panel.ShadowAutoCascadeCheck.Enabled = shadowEnabled;
			panel.ShadowHighPrecisionCheck.Enabled = shadowEnabled;
			panel.ShadowSmoothCheck.Enabled = shadowEnabled;
			bool softnessEnabled = shadowEnabled && panel.ShadowSmoothCheck.Checked;
			panel.ShadowSoftnessLabel.Enabled = softnessEnabled;
			panel.ShadowFilterRadiusDropdown.Enabled = softnessEnabled;
			panel.ShadowLightAngleLabel.Enabled = softnessEnabled;
			panel.ShadowLightAngleNumber.Enabled = softnessEnabled;
			panel.ShadowStrengthValueLabel.Text = shadowEnabled ? (int)Math.Round(panel.ShadowStrengthSlider.Value) + @"%" : @"—";
		}

		private void OnGLShadowSmoothChanged() {
			if (glUpdatingOptions) return;
			Interface.CurrentOptions.ShadowSmooth = glOptionsPanel.ShadowSmoothCheck.Checked;
			UpdateGLShadowEnabled();
		}

		private void OnGLShadowHighPrecisionChanged() {
			if (glUpdatingOptions) return;
			bool value = glOptionsPanel.ShadowHighPrecisionCheck.Checked;
			if (value == Interface.CurrentOptions.ShadowHighPrecision) return;
			Interface.CurrentOptions.ShadowHighPrecision = value;
			try {
				Program.Renderer?.ReloadShadowSettings();
			} catch (Exception ex) {
				Program.FileSystem?.AppendToLogFile("[CSM] Runtime precision change failed: " + ex.Message);
			}
		}

		private void OnGLLoadInAdvanceChanged() {
			if (glUpdatingOptions) return;
			GLOptionsPanel panel = glOptionsPanel;
			Interface.CurrentOptions.LoadInAdvance = panel.LoadInAdvanceCheck.Checked;
			glUpdatingOptions = true;
			try {
				if (panel.LoadInAdvanceCheck.Checked) {
					panel.UnloadTexturesCheck.Checked = false;
					Interface.CurrentOptions.UnloadUnusedTextures = false;
					panel.UnloadTexturesCheck.Enabled = false;
				} else {
					panel.UnloadTexturesCheck.Enabled = true;
				}
			} finally {
				glUpdatingOptions = false;
			}
		}

		private void OnGLUnloadTexturesChanged() {
			if (glUpdatingOptions) return;
			GLOptionsPanel panel = glOptionsPanel;
			Interface.CurrentOptions.UnloadUnusedTextures = panel.UnloadTexturesCheck.Checked;
			glUpdatingOptions = true;
			try {
				if (panel.UnloadTexturesCheck.Checked) {
					panel.LoadInAdvanceCheck.Checked = false;
					Interface.CurrentOptions.LoadInAdvance = false;
					panel.LoadInAdvanceCheck.Enabled = false;
				} else {
					panel.LoadInAdvanceCheck.Enabled = true;
				}
			} finally {
				glUpdatingOptions = false;
			}
		}

		private void OnGLToneMapChanged() {
			if (glUpdatingOptions) return;
			int idx = glOptionsPanel.ToneMapDropdown.SelectedIndex;
			if (idx < 0) return;
			Interface.CurrentOptions.ToneMapOperator = (ToneMappingOperator)idx;
			RefreshGLToneMapLooks();
		}

		private void RefreshGLToneMapLooks() {
			ToneMappingLook[] looks = ToneMapping.AvailableLooks(Interface.CurrentOptions.ToneMapOperator);
			toneMapLookList = looks;
			glUpdatingOptions = true;
			try {
				glOptionsPanel.ToneMapLookDropdown.Items.Clear();
				for (int i = 0; i < looks.Length; i++) {
					glOptionsPanel.ToneMapLookDropdown.Items.Add(ToneMapping.LookName(looks[i]));
				}
				int index = 0;
				for (int i = 0; i < looks.Length; i++) {
					if (looks[i] == Interface.CurrentOptions.ToneMapLook) {
						index = i;
						break;
					}
				}
				glOptionsPanel.ToneMapLookDropdown.SelectedIndex = index;
				if (looks.Length > 0) Interface.CurrentOptions.ToneMapLook = looks[index];
			} finally {
				glUpdatingOptions = false;
			}
		}

		private static string GetGLUpscalerQualityLabel(UpscalerQuality quality) {
			string key = "upscaler_quality_" + quality.ToString().ToLowerInvariant();
			string label = GLOptionsText("options", key);
			if (label == key) {
				label = UpscalerPresets.GetDefaultLabel(quality);
			}
			return label;
		}

		private static double GetGLUpscalerSharpness(UpscalerMode mode) {
			return mode == UpscalerMode.Sgsr1
				? Interface.CurrentOptions.UpscalerSharpnessSgsr
				: Interface.CurrentOptions.UpscalerSharpnessFsr;
		}

		private void OnGLUpscalerChanged() {
			if (glUpdatingOptions) return;
			GLOptionsPanel panel = glOptionsPanel;
			if (panel.UpscalerDropdown.SelectedIndex < 0) return;
			Interface.CurrentOptions.UpscalerMode = UpscalerUi.ModeAt(panel.UpscalerDropdown.SelectedIndex);
			RefreshGLUpscalerForMode();
		}

		private void RefreshGLUpscalerForMode() {
			GLOptionsPanel panel = glOptionsPanel;
			UpscalerMode mode = Interface.CurrentOptions.UpscalerMode;
			bool upscalerEnabled = mode != UpscalerMode.Off;
			panel.UpscalerQualityDropdown.Enabled = upscalerEnabled;
			panel.UpscalerQualityLabel.Enabled = upscalerEnabled;
			panel.UpscalerSharpnessSlider.Enabled = upscalerEnabled;
			panel.UpscalerSharpnessLabel.Enabled = upscalerEnabled;
			panel.UpscalerSharpnessValueLabel.Enabled = upscalerEnabled;
			panel.UpscalerDenoiseCheck.Enabled = mode == UpscalerMode.Fsr1;
			Interface.CurrentOptions.UpscalerQuality = UpscalerPresets.SnapToMode(mode, Interface.CurrentOptions.UpscalerQuality);
			upscalerQualityList = UpscalerPresets.GetQualities(mode);
			glUpdatingOptions = true;
			try {
				panel.UpscalerQualityDropdown.Items.Clear();
				foreach (UpscalerQuality quality in upscalerQualityList) {
					panel.UpscalerQualityDropdown.Items.Add(GetGLUpscalerQualityLabel(quality));
				}
				panel.UpscalerQualityDropdown.SelectedIndex = Array.IndexOf(upscalerQualityList, Interface.CurrentOptions.UpscalerQuality);
				double sharpness = GetGLUpscalerSharpness(mode);
				panel.UpscalerSharpnessSlider.Value = Math.Max(panel.UpscalerSharpnessSlider.Minimum, Math.Min(panel.UpscalerSharpnessSlider.Maximum, Math.Round(sharpness * 100.0)));
				panel.UpscalerSharpnessValueLabel.Text = (int)Math.Round(panel.UpscalerSharpnessSlider.Value) + @"%";
			} finally {
				glUpdatingOptions = false;
			}
		}

		private void OnGLCursorChanged() {
			if (glUpdatingOptions) return;
			int i = glOptionsPanel.CursorDropdown.SelectedIndex;
			if (i < 0 || i >= AvailableCursors.CursorList.Count) return;
			MouseCursor cursor = AvailableCursors.CursorList[i];
			Interface.CurrentOptions.CursorFileName = cursor.FileName;
			AvailableCursors.CurrentCursor = cursor.MyCursor;
			AvailableCursors.CurrentCursorPlus = cursor.MyCursorPlus;
			AvailableCursors.CurrentCursorMinus = cursor.MyCursorMinus;
			glOptionsPanel.CursorPreview.Texture = GetGLOptionsTexture(cursor.Image);
			glOptionsControl?.Invalidate();
		}

		// ===== input device plugins (table on page 3) =====

		private void ListGLInputDevicePlugins() {
			GLOptionsPanel panel = glOptionsPanel;
			panel.InputTable.Clear();
			panel.InputTable.AddColumn(GLOptionsText("options", "input_device_plugin_name"), 200f);
			panel.InputTable.AddColumn(GLOptionsText("options", "input_device_plugin_status"), 110f);
			panel.InputTable.AddColumn(GLOptionsText("options", "input_device_plugin_version"), 90f);
			panel.InputTable.AddColumn(GLOptionsText("options", "input_device_plugin_provider"), 180f);
			panel.InputTable.AddColumn(GLOptionsText("options", "input_device_plugin_file_name"), 180f);
			for (int i = 0; i < InputDevicePlugin.AvailablePluginInfos.Count; i++) {
				if (Array.Exists(Interface.CurrentOptions.EnabledInputDevicePlugins, element => element.Equals(InputDevicePlugin.AvailablePluginInfos[i].FileName))) {
					InputDevicePlugin.CallPluginLoad(i, Program.CurrentHost);
				}
				panel.InputTable.AddRow(BuildGLInputDeviceRow(i));
			}
			UpdateGLInputDeviceComponent((InputDevicePlugin.PluginInfo.PluginStatus)(-1));
		}

		private string[] BuildGLInputDeviceRow(int pluginIndex) {
			string status;
			switch (InputDevicePlugin.AvailablePluginInfos[pluginIndex].Status) {
				case InputDevicePlugin.PluginInfo.PluginStatus.Failure: status = GLOptionsText("options", "input_device_plugin_status_failure"); break;
				case InputDevicePlugin.PluginInfo.PluginStatus.Disable: status = GLOptionsText("options", "input_device_plugin_status_disable"); break;
				default: status = GLOptionsText("options", "input_device_plugin_status_enable"); break;
			}
			return new[] {
				InputDevicePlugin.AvailablePluginInfos[pluginIndex].Name.Title,
				status,
				InputDevicePlugin.AvailablePluginInfos[pluginIndex].Version.Version,
				InputDevicePlugin.AvailablePluginInfos[pluginIndex].Provider.Copyright,
				InputDevicePlugin.AvailablePluginInfos[pluginIndex].FileName
			};
		}

		private void UpdateGLInputDeviceRow(int pluginIndex) {
			if (glOptionsPanel == null || pluginIndex < 0 || pluginIndex >= glOptionsPanel.InputTable.Rows.Count) return;
			glOptionsPanel.InputTable.Rows[pluginIndex] = BuildGLInputDeviceRow(pluginIndex);
			glOptionsControl?.Invalidate();
		}

		private void UpdateGLInputDeviceComponent(InputDevicePlugin.PluginInfo.PluginStatus status) {
			GLOptionsPanel panel = glOptionsPanel;
			glUpdatingOptions = true;
			try {
				switch (status) {
					case InputDevicePlugin.PluginInfo.PluginStatus.Failure:
						panel.InputDeviceEnableCheck.Enabled = false;
						panel.InputDeviceEnableCheck.Checked = false;
						panel.InputDeviceConfigButton.Enabled = false;
						break;
					case InputDevicePlugin.PluginInfo.PluginStatus.Disable:
						panel.InputDeviceEnableCheck.Enabled = true;
						panel.InputDeviceEnableCheck.Checked = false;
						panel.InputDeviceConfigButton.Enabled = false;
						break;
					case InputDevicePlugin.PluginInfo.PluginStatus.Enable:
						panel.InputDeviceEnableCheck.Enabled = true;
						panel.InputDeviceEnableCheck.Checked = true;
						panel.InputDeviceConfigButton.Enabled = true;
						break;
					default:
						panel.InputDeviceEnableCheck.Enabled = false;
						panel.InputDeviceEnableCheck.Checked = false;
						panel.InputDeviceConfigButton.Enabled = false;
						break;
				}
			} finally {
				glUpdatingOptions = false;
			}
		}

		private void OnGLInputDeviceSelectionChanged() {
			if (glUpdatingOptions) return;
			int index = glOptionsPanel.InputTable.SelectedIndex;
			if (index >= 0 && index < InputDevicePlugin.AvailablePluginInfos.Count) {
				UpdateGLInputDeviceComponent(InputDevicePlugin.AvailablePluginInfos[index].Status);
			} else {
				UpdateGLInputDeviceComponent((InputDevicePlugin.PluginInfo.PluginStatus)(-1));
			}
		}

		private void OnGLInputDeviceEnableChanged() {
			if (glUpdatingOptions) return;
			int index = glOptionsPanel.InputTable.SelectedIndex;
			if (index < 0 || index >= InputDevicePlugin.AvailablePluginInfos.Count) return;
			if (glOptionsPanel.InputDeviceEnableCheck.Checked) {
				InputDevicePlugin.CallPluginLoad(index, Program.CurrentHost);
			} else {
				InputDevicePlugin.CallPluginUnload(index);
			}
			UpdateGLInputDeviceComponent(InputDevicePlugin.AvailablePluginInfos[index].Status);
			UpdateGLInputDeviceRow(index);
		}

		// ===== populate =====

		private void PopulateGLSettingsPage() {
			if (glOptionsPanel == null) {
				return;
			}
			GLOptionsPanel panel = glOptionsPanel;
			glUpdatingOptions = true;
			try {
				PopulateGLSettingsTexts(panel);
				PopulateGLSettingsValues(panel);
			} finally {
				glUpdatingOptions = false;
			}
			glOptionsControl?.Invalidate();
		}

		private void PopulateGLSettingsTexts(GLOptionsPanel panel) {
			panel.Title.Text = GLOptionsText("options", "title");
			panel.DisplayModeTitle.Text = GLOptionsText("options", "display_mode");
			panel.WindowRadio.Text = GLOptionsText("options", "display_mode_window");
			panel.FullscreenRadio.Text = GLOptionsText("options", "display_mode_fullscreen");
			panel.VSyncLabel.Text = GLOptionsText("options", "display_vsync");
			panel.FPSLimitLabel.Text = GLOptionsText("options", "display_fpslimit");
			panel.HUDScaleLabel.Text = GLOptionsText("options", "hud_size");
			panel.HUDSmallLabel.Text = GLOptionsText("options", "hud_size_small");
			panel.HUDNormalLabel.Text = GLOptionsText("options", "hud_size_normal");
			panel.HUDLargeLabel.Text = GLOptionsText("options", "hud_size_large");
			panel.FontLabel.Text = GLOptionsText("options", "font");
			panel.WindowTitle.Text = GLOptionsText("options", "display_window");
			panel.WindowWidthLabel.Text = GLOptionsText("options", "display_window_width");
			panel.WindowHeightLabel.Text = GLOptionsText("options", "display_window_height");
			panel.FullscreenTitle.Text = GLOptionsText("options", "display_fullscreen");
			panel.FullscreenWidthLabel.Text = GLOptionsText("options", "display_fullscreen_width");
			panel.FullscreenHeightLabel.Text = GLOptionsText("options", "display_fullscreen_height");
			panel.FullscreenBitsLabel.Text = GLOptionsText("options", "display_fullscreen_bits");
			panel.OtherTitle.Text = GLOptionsText("options", "other");
			panel.TimeTableLabel.Text = GLOptionsText("options", "other_timetable_mode");
			panel.RailDriverTitle.Text = GLOptionsText("raildriver", "setcalibration");
			panel.RailDriverUnitsLabel.Text = GLOptionsText("raildriver", "speedunits");
			panel.RailDriverCalibrationLabel.Text = GLOptionsText("raildriver", "setcalibration");
			panel.RailDriverCalibrationButton.Text = GLOptionsText("raildriver", "launch");
			panel.ControlsTitle.Text = GLOptionsText("options", "misc_controls");
			panel.JoysticksUsedCheck.Text = GLOptionsText("options", "misc_controls_joysticks");
			panel.EBAxisCheck.Text = GLOptionsText("options", "misc_controls_ebaxis");
			panel.JoystickThresholdLabel.Text = GLOptionsText("options", "misc_controls_threshold");
			panel.VerbosityTitle.Text = GLOptionsText("options", "verbosity");
			panel.WarningMessagesCheck.Text = GLOptionsText("options", "verbosity_warningmessages");
			panel.ErrorMessagesCheck.Text = GLOptionsText("options", "verbosity_errormessages");
			panel.AccessibilityCheck.Text = GLOptionsText("options", "verbosity_accessibilityaids");
			panel.KioskTitle.Text = GLOptionsText("options", "kiosk_mode");
			panel.EnableKioskCheck.Text = GLOptionsText("options", "kiosk_mode_enable");
			panel.KioskTimeoutLabel.Text = GLOptionsText("options", "kiosk_mode_timer");
			panel.SoundTitle.Text = GLOptionsText("options", "misc_sound");
			panel.SoundNumberLabel.Text = GLOptionsText("options", "misc_sound_number");
			panel.PreviousButton.Text = GLOptionsText("options", "page_previous");
			panel.NextButton.Text = GLOptionsText("options", "page_next");

			panel.UpscalerLabel.Text = GLOptionsTextFallback("Upscaler:", "options", "upscaler_mode");
			panel.UpscalerQualityLabel.Text = GLOptionsTextFallback("Quality:", "options", "upscaler_quality");
			panel.UpscalerSharpnessLabel.Text = GLOptionsTextFallback("Sharpness:", "options", "upscaler_sharpness");
			panel.UpscalerDenoiseCheck.Text = GLOptionsTextFallback("Denoiser (FSR 1.0)", "options", "upscaler_denoise");
			panel.UpscalerInfoLabel.Text = GLOptionsTextFallback("Renders the world at a lower internal resolution and upscales it to the window. HUD and menus are always drawn at native resolution.", "options", "upscaler_info");
			panel.DistanceTitle.Text = GLOptionsText("options", "quality_distance");
			panel.ViewingDistanceLabel.Text = GLOptionsText("options", "quality_distance_viewingdistance");
			panel.DistanceUnitLabel.Text = GLOptionsText("options", "quality_distance_viewingdistance_meters");
			panel.NearClipSceneryLabel.Text = GLOptionsText("options", "quality_distance_nearclip_scenery");
			panel.NearClipCabLabel.Text = GLOptionsText("options", "quality_distance_nearclip_cab");
			panel.NearClipBaseLabel.Text = GLOptionsText("options", "quality_distance_nearclip_base");
			panel.MotionBlurLabel.Text = GLOptionsText("options", "quality_distance_motionblur");
			panel.InterpolationTitle.Text = GLOptionsText("options", "quality_interpolation");
			panel.InterpolationLabel.Text = GLOptionsText("options", "quality_interpolation_mode");
			panel.AnisotropicLabel.Text = GLOptionsText("options", "quality_interpolation_anisotropic_level");
			panel.AntiAliasingLabel.Text = GLOptionsText("options", "quality_interpolation_antialiasing_level");
			panel.TransparencyLabel.Text = GLOptionsText("options", "quality_interpolation_transparency");
			panel.TransparencyPerformanceLabel.Text = GLOptionsText("options", "quality_interpolation_transparency_sharp");
			panel.TransparencyQualityLabel.Text = GLOptionsText("options", "quality_interpolation_transparency_smooth");

			panel.ShadowsTitle.Text = GLOptionsText("options", "shadows_header");
			panel.ShadowResolutionLabel.Text = GLOptionsText("options", "shadows_resolution");
			panel.ShadowDistanceLabel.Text = GLOptionsText("options", "shadows_distance");
			panel.ShadowCascadesLabel.Text = GLOptionsText("options", "shadows_cascades");
			panel.ShadowStrengthLabel.Text = GLOptionsText("options", "shadows_strength");
			panel.ShadowBiasLabel.Text = GLOptionsTextFallback("Shadow Bias:", "options", "shadows_bias");
			panel.ShadowNormalBiasLabel.Text = "Normal Bias:";
			panel.ShadowFilterCascadesCheck.Text = "Per-cascade culling";
			panel.ShadowAutoCascadeCheck.Text = "Auto cascade resolution";
			panel.ShadowHighPrecisionCheck.Text = "High precision";
			panel.ShadowSmoothCheck.Text = "Smooth Shadow";
			panel.ShadowSoftnessLabel.Text = "Smooth Radius";
			panel.ShadowLightAngleLabel.Text = "Light Angle:";
			panel.RealisticSkyCheck.Text = "Realistic sky";
			panel.SkyAmbientCheck.Text = "Sky light as ambient";
			panel.ToneMapLabel.Text = "Tone map:";
			panel.ToneMapLookLabel.Text = "Look:";
			panel.AdvancedTitle.Text = GLOptionsText("options", "advanced");
			panel.Panel2ExtendedCheck.Text = GLOptionsText("options", "panel2_extended");
			panel.CursorLabel.Text = GLOptionsText("options", "advanced_cursor");
			panel.HacksCheck.Text = GLOptionsText("options", "hacks_enable");
			panel.TransparencyFixCheck.Text = GLOptionsText("options", "transparencyfix");
			panel.UnloadTexturesCheck.Text = GLOptionsText("options", "advanced_unload_textures");
			panel.LoadInAdvanceCheck.Text = GLOptionsText("options", "advanced_load_advance");
			panel.TimeAccelerationLabel.Text = GLOptionsText("options", "advanced_timefactor");

			panel.InputDeviceTitle.Text = GLOptionsText("options", "input_device_plugin");
			panel.InputDeviceWarningLabel.Text = GLOptionsText("options", "input_device_plugin_warning");
			panel.InputDeviceEnableCheck.Text = GLOptionsText("options", "input_device_plugin_switch");
			panel.InputDeviceConfigButton.Text = GLOptionsText("options", "input_device_plugin_config");
			panel.PackageOptionsTitle.Text = GLOptionsText("panel", "packages");
			panel.RouteDirectoryLabel.Text = GLOptionsText("options", "package_route_directory");
			panel.TrainDirectoryLabel.Text = GLOptionsText("options", "package_train_directory");
			panel.OtherDirectoryLabel.Text = GLOptionsText("options", "package_other_directory");
			panel.MSTSDirectoryLabel.Text = GLOptionsText("options", "package_msts_directory");
			panel.CompressionLabel.Text = GLOptionsText("options", "package_compression");
			panel.RouteDirectoryButton.Text = GLOptionsText("options", "package_choose");
			panel.TrainDirectoryButton.Text = GLOptionsText("options", "package_choose");
			panel.OtherDirectoryButton.Text = GLOptionsText("options", "package_choose");
			panel.MSTSDirectoryButton.Text = GLOptionsText("options", "package_choose");

			panel.CameraTitle.Text = GLOptionsText("options", "camera");
			panel.CameraInteriorCheck.Text = GLOptionsText("options", "camera_interior_transition");
			panel.CameraExteriorCheck.Text = GLOptionsText("options", "camera_exterior_transition");
			panel.CameraTransitionSpeedLabel.Text = GLOptionsText("options", "camera_transition_duration");
			panel.ObjectParserTitle.Text = GLOptionsText("options", "object_parser");
			panel.XParserLabel.Text = GLOptionsText("options", "xobject_parser");
			panel.ObjParserLabel.Text = GLOptionsText("options", "objobject_parser");
			panel.SimulationTitle.Text = GLOptionsText("options", "misc_simulation");
			panel.TopplingCheck.Text = GLOptionsText("options", "misc_simulation_toppling");
			panel.CollisionsCheck.Text = GLOptionsText("options", "misc_simulation_collisions");
			panel.DerailmentsCheck.Text = GLOptionsText("options", "misc_simulation_derailments");
			panel.BlackBoxCheck.Text = GLOptionsText("options", "misc_simulation_blackbox");
			panel.LoadingSwayCheck.Text = GLOptionsText("options", "misc_simulation_loadingsway");

			SetGLItems(panel.VSyncDropdown, GLOptionsText("options", "display_vsync_off"), GLOptionsText("options", "display_vsync_on"));
			SetGLItems(panel.FPSLimitDropdown, GLOptionsText("options", "display_fpslimit_unlimited"), "30", "60", "120", "240");
			SetGLItems(panel.FullscreenBitsDropdown, "16", "32");
			SetGLItems(panel.InterpolationDropdown,
				GLOptionsText("options", "quality_interpolation_mode_nearest"),
				GLOptionsText("options", "quality_interpolation_mode_bilinear"),
				GLOptionsText("options", "quality_interpolation_mode_nearestmipmap"),
				GLOptionsText("options", "quality_interpolation_mode_bilinearmipmap"),
				GLOptionsText("options", "quality_interpolation_mode_trilinearmipmap"),
				GLOptionsText("options", "quality_interpolation_mode_anisotropic"));
			SetGLItems(panel.MotionBlurDropdown,
				GLOptionsText("options", "quality_distance_motionblur_none"),
				GLOptionsText("options", "quality_distance_motionblur_low"),
				GLOptionsText("options", "quality_distance_motionblur_medium"),
				GLOptionsText("options", "quality_distance_motionblur_high"));
			SetGLItems(panel.TimeTableDropdown,
				GLOptionsText("options", "other_timetable_mode_none"),
				GLOptionsText("options", "other_timetable_mode_default"),
				GLOptionsText("options", "other_timetable_mode_autogenerated"),
				GLOptionsText("options", "other_timetable_mode_prefercustom"));
			SetGLItems(panel.ShadowResolutionDropdown,
				GLOptionsText("options", "shadows_resolution_off"),
				GLOptionsText("options", "shadows_resolution_low"),
				GLOptionsText("options", "shadows_resolution_medium"),
				GLOptionsText("options", "shadows_resolution_high"),
				GLOptionsText("options", "shadows_resolution_ultra"));
			SetGLItems(panel.ShadowDistanceDropdown,
				GLOptionsText("options", "shadows_distance_near"),
				GLOptionsText("options", "shadows_distance_medium"),
				GLOptionsText("options", "shadows_distance_far"),
				GLOptionsText("options", "shadows_distance_veryfar"),
				GLOptionsText("options", "shadows_distance_viewingdistance"));
			SetGLItems(panel.ShadowCascadesDropdown,
				GLOptionsText("options", "shadows_cascades_2"),
				GLOptionsText("options", "shadows_cascades_3"),
				GLOptionsText("options", "shadows_cascades_4"));
			SetGLItems(panel.ShadowFilterRadiusDropdown, "Low", "Medium", "High");
			SetGLItems(panel.ToneMapDropdown, "ACES 1.3", "Filmic", "AgX", "ACES 2.0", "PBR Neutral", "Standard");
			SetGLItems(panel.CompressionDropdown, "Zip", "Tar.GZ", "BZ2");
			SetGLItems(panel.RailDriverUnitsDropdown, GLOptionsText("raildriver", "milesperhour"), GLOptionsText("raildriver", "kilometersperhour"));
			SetGLItems(panel.XParserDropdown, "Original", "NewXParser", "Assimp");
			SetGLItems(panel.ObjParserDropdown, "Original", "Assimp");
			panel.UpscalerDropdown.Items.Clear();
			panel.UpscalerDropdown.Items.Add(GLOptionsTextFallback("Off", "options", "upscaler_mode_off"));
			panel.UpscalerDropdown.Items.Add(GLOptionsTextFallback("Qualcomm SGSR v1", "options", "upscaler_mode_sgsr1"));
			panel.UpscalerDropdown.Items.Add(GLOptionsTextFallback("AMD FSR 1.0", "options", "upscaler_mode_fsr1"));
			PopulateGLLanguages(panel);
			PopulateGLCursors(panel);
			PopulateGLFonts(panel);
		}

		private static void SetGLItems(GLDropdown dropdown, params string[] items) {
			dropdown.Items.Clear();
			dropdown.Items.AddRange(items);
		}

		private void PopulateGLLanguages(GLOptionsPanel panel) {
			panel.LanguageDropdown.Items.Clear();
			for (int i = 0; i < Translations.LanguageCount; i++) {
				panel.LanguageDropdown.Items.Add(Translations.GetLanguageDisplayName(i));
			}
			panel.LanguageDropdown.SelectedIndex = Translations.GetLanguageIndex(Translations.CurrentLanguageCode);
		}

		private void PopulateGLCursors(GLOptionsPanel panel) {
			panel.CursorDropdown.Items.Clear();
			int idx = -1;
			for (int i = 0; i < AvailableCursors.CursorList.Count; i++) {
				panel.CursorDropdown.Items.Add(AvailableCursors.CursorList[i].ToString());
				if (AvailableCursors.CursorList[i].FileName == Interface.CurrentOptions.CursorFileName) {
					idx = i;
				}
			}
			panel.CursorDropdown.SelectedIndex = idx;
			if (idx >= 0) {
				panel.CursorPreview.Texture = GetGLOptionsTexture(AvailableCursors.CursorList[idx].Image);
			}
		}

		private void PopulateGLFonts(GLOptionsPanel panel) {
			List<FontFamily> fonts = FontFamily.Families.ToList();
			List<string> addedFonts = new List<string>();
			for (int i = fonts.Count - 1; i > 0; i--) {
				if ((Program.CurrentHost.Platform == HostPlatform.WINE && Fonts.BlockedFonts.Any(f => fonts[i].Name.StartsWith(f))) || (Program.CurrentHost.Platform != HostPlatform.WINE && Fonts.BlockedFonts.Contains(fonts[i].Name))) {
					fonts.RemoveAt(i);
					continue;
				}
				if (Program.CurrentHost.Platform == HostPlatform.WINE && fonts[i].Name.StartsWith("Noto") && !fonts[i].Name.EndsWith("Regular")) {
					fonts.RemoveAt(i);
					continue;
				}
				if (fonts[i].Name.IndexOf("MathJax", 0, StringComparison.OrdinalIgnoreCase) != -1) {
					fonts.RemoveAt(i);
					continue;
				}
				if (addedFonts.Contains(fonts[i].Name)) {
					fonts.RemoveAt(i);
					continue;
				}
				addedFonts.Add(fonts[i].Name);
			}
			fonts.Sort((x, y) => string.Compare(x.Name.TrimStart('.'), y.Name.TrimStart('.'), StringComparison.InvariantCultureIgnoreCase));
			glFontNames.Clear();
			panel.FontDropdown.Items.Clear();
			for (int i = 0; i < fonts.Count; i++) {
				glFontNames.Add(fonts[i].Name);
				panel.FontDropdown.Items.Add(fonts[i].Name);
				if (fonts[i].Name == Interface.CurrentOptions.Font) {
					panel.FontDropdown.SelectedIndex = i;
				}
			}
		}

		private void PopulateGLSettingsValues(GLOptionsPanel panel) {
			panel.WindowRadio.Checked = !Interface.CurrentOptions.FullscreenMode;
			panel.FullscreenRadio.Checked = Interface.CurrentOptions.FullscreenMode;
			panel.VSyncDropdown.SelectedIndex = Interface.CurrentOptions.VerticalSynchronization ? 1 : 0;
			switch (Interface.CurrentOptions.FPSLimit) {
				case 30: panel.FPSLimitDropdown.SelectedIndex = 1; break;
				case 60: panel.FPSLimitDropdown.SelectedIndex = 2; break;
				case 120: panel.FPSLimitDropdown.SelectedIndex = 3; break;
				case 240: panel.FPSLimitDropdown.SelectedIndex = 4; break;
				default: panel.FPSLimitDropdown.SelectedIndex = 0; break;
			}
			UpdateGLFPSLimitEnabled();
			switch (Interface.CurrentOptions.UserInterfaceFolder) {
				case "Slim": panel.HUDSlider.Value = 0; break;
				case "Large": panel.HUDSlider.Value = 2; break;
				default: panel.HUDSlider.Value = 1; break;
			}
			panel.WindowWidthNumber.Value = Interface.CurrentOptions.WindowWidth;
			panel.WindowHeightNumber.Value = Interface.CurrentOptions.WindowHeight;
			panel.FullscreenWidthNumber.Value = Interface.CurrentOptions.FullscreenWidth;
			panel.FullscreenHeightNumber.Value = Interface.CurrentOptions.FullscreenHeight;
			panel.FullscreenBitsDropdown.SelectedIndex = Interface.CurrentOptions.FullscreenBits == 16 ? 0 : 1;
			panel.InterpolationDropdown.SelectedIndex = (int)Interface.CurrentOptions.Interpolation >= 0 && (int)Interface.CurrentOptions.Interpolation < panel.InterpolationDropdown.Items.Count
				? (int)Interface.CurrentOptions.Interpolation : 3;
			panel.TimeTableDropdown.SelectedIndex = (int)Interface.CurrentOptions.TimeTableStyle >= 0 && (int)Interface.CurrentOptions.TimeTableStyle < panel.TimeTableDropdown.Items.Count
				? (int)Interface.CurrentOptions.TimeTableStyle : 1;
			if (Interface.CurrentOptions.AnisotropicFilteringMaximum <= 0) {
				panel.AnisotropicLabel.Enabled = false;
				panel.AnisotropicNumber.Enabled = false;
				panel.AnisotropicNumber.Minimum = 0;
				panel.AnisotropicNumber.Maximum = 0;
				panel.AnisotropicNumber.Value = 0;
			} else {
				panel.AnisotropicNumber.Minimum = 1;
				panel.AnisotropicNumber.Maximum = Interface.CurrentOptions.AnisotropicFilteringMaximum;
				panel.AnisotropicNumber.Value = Interface.CurrentOptions.AnisotropicFilteringLevel >= panel.AnisotropicNumber.Minimum && Interface.CurrentOptions.AnisotropicFilteringLevel <= panel.AnisotropicNumber.Maximum
					? Interface.CurrentOptions.AnisotropicFilteringLevel : panel.AnisotropicNumber.Minimum;
			}
			panel.AntiAliasingNumber.Value = Interface.CurrentOptions.AntiAliasingLevel;
			panel.ViewingDistanceNumber.Value = Interface.CurrentOptions.ViewingDistance;
			panel.NearClipSceneryNumber.Value = (float)Interface.CurrentOptions.NearClipScenery;
			panel.NearClipCabNumber.Value = (float)Interface.CurrentOptions.NearClipCab;
			panel.NearClipBaseNumber.Value = (float)Interface.CurrentOptions.NearClipBase;
			panel.MotionBlurDropdown.SelectedIndex = Math.Max(0, Math.Min(panel.MotionBlurDropdown.Items.Count - 1, (int)Interface.CurrentOptions.MotionBlur));
			panel.TransparencySlider.Value = (int)Interface.CurrentOptions.TransparencyMode;
			panel.TimeAccelerationNumber.Value = Math.Min(panel.TimeAccelerationNumber.Maximum, Interface.CurrentOptions.TimeAccelerationFactor);
			panel.TopplingCheck.Checked = Interface.CurrentOptions.Toppling;
			panel.CollisionsCheck.Checked = Interface.CurrentOptions.Collisions;
			panel.DerailmentsCheck.Checked = Interface.CurrentOptions.Derailments;
			panel.LoadInAdvanceCheck.Checked = Interface.CurrentOptions.LoadInAdvance;
			panel.UnloadTexturesCheck.Checked = Interface.CurrentOptions.UnloadUnusedTextures;
			ApplyGLLoadUnloadState();
			switch (Interface.CurrentOptions.ShadowResolution) {
				case ShadowMapResolution.Off: panel.ShadowResolutionDropdown.SelectedIndex = 0; break;
				case ShadowMapResolution.Low: panel.ShadowResolutionDropdown.SelectedIndex = 1; break;
				case ShadowMapResolution.Medium: panel.ShadowResolutionDropdown.SelectedIndex = 2; break;
				case ShadowMapResolution.Ultra: panel.ShadowResolutionDropdown.SelectedIndex = 4; break;
				default: panel.ShadowResolutionDropdown.SelectedIndex = 3; break;
			}
			switch (Interface.CurrentOptions.ShadowDrawDistance) {
				case ShadowDistance.Near: panel.ShadowDistanceDropdown.SelectedIndex = 0; break;
				case ShadowDistance.Far: panel.ShadowDistanceDropdown.SelectedIndex = 2; break;
				case ShadowDistance.VeryFar: panel.ShadowDistanceDropdown.SelectedIndex = 3; break;
				case ShadowDistance.ViewingDistance: panel.ShadowDistanceDropdown.SelectedIndex = 4; break;
				default: panel.ShadowDistanceDropdown.SelectedIndex = 1; break;
			}
			switch (Interface.CurrentOptions.ShadowCascades) {
				case ShadowCascadeCount.Two: panel.ShadowCascadesDropdown.SelectedIndex = 0; break;
				case ShadowCascadeCount.Four: panel.ShadowCascadesDropdown.SelectedIndex = 2; break;
				default: panel.ShadowCascadesDropdown.SelectedIndex = 1; break;
			}
			panel.ShadowStrengthSlider.Value = (int)(Interface.CurrentOptions.ShadowStrength * 100.0);
			panel.ShadowStrengthValueLabel.Text = (int)Math.Round(panel.ShadowStrengthSlider.Value) + @"%";
			panel.ShadowBiasNumber.Value = (float)Interface.CurrentOptions.ShadowBias;
			panel.ShadowNormalBiasNumber.Value = (float)Interface.CurrentOptions.ShadowNormalBias;
			panel.ShadowFilterCascadesCheck.Checked = Interface.CurrentOptions.ShadowFilterCascades;
			panel.ShadowAutoCascadeCheck.Checked = Interface.CurrentOptions.ShadowAutoCascadeResolution;
			panel.ShadowHighPrecisionCheck.Checked = Interface.CurrentOptions.ShadowHighPrecision;
			panel.ShadowSmoothCheck.Checked = Interface.CurrentOptions.ShadowSmooth;
			if (Interface.CurrentOptions.ShadowFilterRadius < 1.25) panel.ShadowFilterRadiusDropdown.SelectedIndex = 0;
			else if (Interface.CurrentOptions.ShadowFilterRadius < 2.0) panel.ShadowFilterRadiusDropdown.SelectedIndex = 1;
			else panel.ShadowFilterRadiusDropdown.SelectedIndex = 2;
			panel.ShadowLightAngleNumber.Value = (float)Math.Max(0.0, Math.Min(10.0, Interface.CurrentOptions.ShadowLightAngle));
			panel.RealisticSkyCheck.Checked = Interface.CurrentOptions.RealisticSky;
			panel.SkyAmbientCheck.Checked = Interface.CurrentOptions.UseSkyAmbientLight;
			UpdateGLShadowEnabled();
			panel.ToneMapDropdown.SelectedIndex = Math.Max(0, Math.Min(panel.ToneMapDropdown.Items.Count - 1, (int)Interface.CurrentOptions.ToneMapOperator));
			RefreshGLToneMapLooks();
			panel.UpscalerDropdown.SelectedIndex = UpscalerUi.IndexOf(Interface.CurrentOptions.UpscalerMode);
			RefreshGLUpscalerForMode();
			panel.UpscalerDenoiseCheck.Checked = Interface.CurrentOptions.UpscalerDenoise;
			panel.TransparencyFixCheck.Checked = Interface.CurrentOptions.OldTransparencyMode;
			panel.HacksCheck.Checked = Interface.CurrentOptions.EnableBveTsHacks;
			panel.BlackBoxCheck.Checked = Interface.CurrentOptions.BlackBox;
			panel.LoadingSwayCheck.Checked = Interface.CurrentOptions.LoadingSway;
			panel.JoysticksUsedCheck.Checked = Interface.CurrentOptions.UseJoysticks;
			panel.EBAxisCheck.Checked = Interface.CurrentOptions.AllowAxisEB;
			panel.JoystickThresholdSlider.Value = Math.Round(Interface.CurrentOptions.JoystickAxisThreshold * 100.0);
			panel.SoundNumberNumber.Value = Interface.CurrentOptions.SoundNumber;
			panel.WarningMessagesCheck.Checked = Interface.CurrentOptions.ShowWarningMessages;
			panel.ErrorMessagesCheck.Checked = Interface.CurrentOptions.ShowErrorMessages;
			panel.CompressionDropdown.SelectedIndex = Math.Max(0, Math.Min(panel.CompressionDropdown.Items.Count - 1, (int)Interface.CurrentOptions.packageCompressionType));
			panel.RailDriverUnitsDropdown.SelectedIndex = Interface.CurrentOptions.RailDriverMPH ? 0 : 1;
			panel.EnableKioskCheck.Checked = Interface.CurrentOptions.KioskMode;
			panel.KioskTimeoutNumber.Value = (float)Interface.CurrentOptions.KioskModeTimer;
			panel.AccessibilityCheck.Checked = Interface.CurrentOptions.Accessibility;
			panel.CameraInteriorCheck.Checked = Interface.CurrentOptions.CameraInteriorTransition;
			panel.CameraExteriorCheck.Checked = Interface.CurrentOptions.CameraExteriorTransition;
			panel.CameraTransitionSpeedNumber.Value = (float)Interface.CurrentOptions.CameraTransitionSpeed;
			panel.XParserDropdown.SelectedIndex = Math.Max(0, Math.Min(panel.XParserDropdown.Items.Count - 1, (int)Interface.CurrentOptions.CurrentXParser));
			panel.ObjParserDropdown.SelectedIndex = Math.Max(0, Math.Min(panel.ObjParserDropdown.Items.Count - 1, (int)Interface.CurrentOptions.CurrentObjParser));
			panel.Panel2ExtendedCheck.Checked = Interface.CurrentOptions.Panel2ExtendedMode;
			panel.RouteDirectoryField.Text = Program.FileSystem.RouteInstallationDirectory;
			panel.TrainDirectoryField.Text = Program.FileSystem.TrainInstallationDirectory;
			panel.OtherDirectoryField.Text = Program.FileSystem.OtherInstallationDirectory;
			panel.MSTSDirectoryField.Text = Program.FileSystem.MSTSDirectory;
			OnGLInterpolationChanged();
			ListGLInputDevicePlugins();
			UpdateGLLanguageFlag();
		}

		private void ApplyGLLoadUnloadState() {
			GLOptionsPanel panel = glOptionsPanel;
			if (panel.LoadInAdvanceCheck.Checked) {
				panel.UnloadTexturesCheck.Checked = false;
				panel.UnloadTexturesCheck.Enabled = false;
			} else {
				panel.UnloadTexturesCheck.Enabled = true;
			}
			if (panel.UnloadTexturesCheck.Checked) {
				panel.LoadInAdvanceCheck.Checked = false;
				panel.LoadInAdvanceCheck.Enabled = false;
			} else {
				panel.LoadInAdvanceCheck.Enabled = true;
			}
		}

		private void GlOptionsControlPaint(object sender, PaintEventArgs e) {
			if (!glOptionsReady || glOptionsFailed) {
				return;
			}
			try {
				glOptionsControl.MakeCurrent();
				int pw = glOptionsControl.ClientSize.Width;
				int ph = glOptionsControl.ClientSize.Height;
				if (pw <= 0 || ph <= 0) {
					return;
				}
				float scale = (float)glOptionsRenderer.ScaleFactor.X;
				int layoutWidth = (int)(pw * scale);
				int layoutHeight = (int)(ph * scale);
				if (glOptionsRenderer.Screen.Width != layoutWidth || glOptionsRenderer.Screen.Height != layoutHeight) {
					glOptionsRenderer.Screen.Width = layoutWidth;
					glOptionsRenderer.Screen.Height = layoutHeight;
					glOptionsRenderer.Rectangle.Update();
					glOptionsRenderer.OpenGlString.Update();
				}
				GL.Viewport(0, 0, pw, ph);
				Color128 bg = GLTheme.PanelBackground;
				GL.ClearColor(bg.R, bg.G, bg.B, bg.A);
				GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

				BaseRenderer renderer = glOptionsRenderer;
				renderer.PushMatrix(MatrixMode.Projection);
				Matrix4D.CreateOrthographicOffCenter(0.0f, layoutWidth, layoutHeight, 0.0f, -1.0f, 1.0f, out renderer.CurrentProjectionMatrix);
				renderer.PushMatrix(MatrixMode.Modelview);
				renderer.CurrentViewMatrix = Matrix4D.Identity;

				glOptionsRoot.Size = new Vector2(layoutWidth, layoutHeight);
				glOptionsRoot.Draw();

				renderer.PopMatrix(MatrixMode.Modelview);
				renderer.PopMatrix(MatrixMode.Projection);
				glOptionsControl.SwapBuffers();
			} catch (Exception ex) {
				FailGLOptionsPage(ex);
			}
		}

		private void FailGLOptionsPage(Exception ex) {
			if (glOptionsFailed) {
				return;
			}
			glOptionsFailed = true;
			glOptionsReady = false;
			try {
				Program.FileSystem.AppendToLogFile("GLUI options page failed: " + ex);
			} catch {
				// ignored
			}
			if (glOptionsControl != null) {
				glOptionsControl.Visible = false;
			}
			try {
				MessageBox.Show("The OpenGL options page could not be initialised, so options cannot be changed.\n\n" + ex.Message,
					"OpenBVE", MessageBoxButtons.OK, MessageBoxIcon.Error);
			} catch {
				// ignored
			}
		}

		private void GlOptionsOnClosed(object sender, EventArgs e) {
			try {
				if (glOptionsRenderer != null && glOptionsControl != null && !glOptionsControl.IsDisposed) {
					glOptionsControl.MakeCurrent();
					glOptionsRenderer.VisibilityThreadShouldRun = false;
					glOptionsRenderer.DeInitialize();
				}
			} catch {
				// The GL context may already be gone; nothing useful to do.
			}
		}
	}
}
