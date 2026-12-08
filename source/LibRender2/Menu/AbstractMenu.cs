//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2024, Maurizo M. Gavioli, The OpenBVE Project
//
//Redistribution and use in source and binary forms, with or without
//modification, are permitted provided that the following conditions are met:
//
//1. Redistributions of source code must retain the above copyright notice, this
//   list of conditions and the following disclaimer.
//2. Redistributions in binary form must reproduce the above copyright notice,
//   this list of conditions and the following disclaimer in the documentation
//   and/or other materials provided with the distribution.
//
//THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
//ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
//WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
//DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
//ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
//(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
//LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
//ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
//(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
//SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

using LibRender2.PostProcessing;
using LibRender2.Screens;
using LibRender2.Text;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using System.Collections.Generic;
using LibRender2.Primitives;
using OpenBveApi;
using OpenBveApi.Input;
using OpenBveApi.Interface;
using OpenBveApi.Hosts;
using LibRender2.Viewports;
using OpenBveApi.Objects;

namespace LibRender2.Menu
{
	/// <summary>Provides the abstract class for creating OpenGL based menus</summary>
	public abstract class AbstractMenu
	{
		/// <summary>The color used for the overlay</summary>
		public readonly Color128 overlayColor = new Color128(0.0f, 0.0f, 0.0f, 0.45f);

		/// <summary>The color used for the menu background</summary>
		public readonly Color128 backgroundColor = new Color128(0.08f, 0.09f, 0.11f, 0.94f);

		/// <summary>The color used to draw the highlight over a selected item</summary>
		public Color128 highlightColor => GLTheme.Accent;

		/// <summary> The color used to draw the highlight over a selected folder</summary>
		public readonly Color128 folderHighlightColor = new Color128(0.0f, 0.69f, 1.0f, 1.0f);

		/// <summary>The color used to draw the highlight over a selected routefile</summary>
		public readonly Color128 routeHighlightColor = new Color128(0.0f, 1.0f, 0.69f, 1.0f);

		/// <summary>The color used for caption text</summary>
		public static readonly Color128 ColourCaption = new Color128(0.58f, 0.75f, 0.98f, 1.0f);

		/// <summary>The color used to draw dimmed text</summary>
		public static readonly Color128 ColourDimmed = new Color128(0.6f, 0.64f, 0.7f, 0.65f);

		/// <summary>The color used to draw highlighted text</summary>
		public static readonly Color128 ColourHighlight = Color128.White;

		/// <summary>The color used to draw normal text</summary>
		public static readonly Color128 ColourNormal = Color128.White;

		/// <summary> Holds the stack of menus</summary>
		public MenuBase[] Menus = { };

		/// <summary>The font currently used for drawing menu items</summary>
		public OpenGlFont MenuFont = null;

		/// <summary>The ratio between the menu font size and the line spacing</summary>
		public const float LineSpacing = 1.75f;

		/// <summary>The number of visible items in the menu</summary>
		public int visibleItems;

		/// <summary>The screen co-ordinates of the top-left of the menu</summary>
		public Vector2 menuMin;

		/// <summary>The screen co-ordinates of the bottom-right of the menu</summary>
		public Vector2 menuMax;

		/// <summary>Holds a reference to the base renderer</summary>
		public readonly BaseRenderer Renderer;

		/// <summary>Holds a reference to the options</summary>
		public readonly BaseOptions CurrentOptions;
		
		/// <summary>The index of the current menu within the stack</summary>
		public int CurrMenu = -1;

		/// <summary>The border for the menu in pixels</summary>
		public static readonly Vector2 Border = new Vector2(16, 16);

		/// <summary>The border for each menu item in pixels</summary>
		public static readonly Vector2 ItemBorder = new Vector2(8, 2);

		/// <summary>The height of the top item in the current menu in pixels</summary>
		public double topItemY;

		/// <summary>The total height of one rendered menu item in pixels</summary>
		public int LineHeight;

		/// <summary>The controls within the menu</summary>
		public List<GLControl> menuControls = new List<GLControl>();

		/// <summary>The tab container for the options panel</summary>
		public GLTabContainer OptionsTabContainer;

		/// <summary>The Post FX tab and its collapsible pass groups, rebuilt when the order changes</summary>
		private GLReorderableList postFxTab;
		private readonly List<GLCollapsibleGroup> postFxGroups = new List<GLCollapsibleGroup>();
		/// <summary>Remember which passes were expanded so rebuilding the list never changes that state</summary>
		private readonly Dictionary<string, bool> expandedPasses = new Dictionary<string, bool>();

		/// <summary>The index of the options row which currently holds keyboard focus</summary>
		private int optionsFocusRow = 0;

		/// <summary>The container holding the rows of the currently selected options tab</summary>
		private GLContainer CurrentOptionsContent
		{
			get { return OptionsTabContainer != null ? OptionsTabContainer.SelectedContent as GLContainer : null; }
		}

		/// <summary>Gets the interactive control within the currently focused options row</summary>
		private GLControl FocusedOptionsControl()
		{
			GLContainer content = CurrentOptionsContent;
			if (content == null || optionsFocusRow < 0 || optionsFocusRow >= content.Children.Count)
			{
				return null;
			}
			GLControl row = content.Children[optionsFocusRow];
			if (row is GLContainer rowContainer && rowContainer.Children.Count >= 2)
			{
				return rowContainer.Children[rowContainer.Children.Count - 1];
			}
			return row;
		}

		/// <summary>Whether the interactive control of an options row can receive input</summary>
		private static bool IsRowInteractive(GLControl row)
		{
			if (row is GLContainer rowContainer && rowContainer.Children.Count >= 2)
			{
				return rowContainer.Children[rowContainer.Children.Count - 1].Enabled;
			}
			return row.Enabled;
		}

		/// <summary>Moves keyboard focus between options rows, scrolling the focused row into view</summary>
		private void MoveOptionsFocus(int direction)
		{
			GLContainer content = CurrentOptionsContent;
			if (content == null || content.Children.Count == 0)
			{
				return;
			}
			// Skip rows whose control is disabled (e.g. FPS limit while VSync is on)
			int next = optionsFocusRow + direction;
			while (next >= 0 && next < content.Children.Count && !IsRowInteractive(content.Children[next]))
			{
				next += direction;
			}
			if (next >= 0 && next < content.Children.Count)
			{
				optionsFocusRow = next;
			}
			if (content is GLScrollContainer scroll && optionsFocusRow < scroll.Children.Count)
			{
				scroll.EnsureVisible(scroll.Children[optionsFocusRow]);
			}
			UpdateOptionsFocus();
		}

		/// <summary>Applies the keyboard focus highlight to the focused options control</summary>
		private void UpdateOptionsFocus()
		{
			GLContainer content = CurrentOptionsContent;
			if (content == null) return;
			for (int i = 0; i < content.Children.Count; i++)
			{
				GLControl row = content.Children[i];
				// Highlight the focused row itself, and ring the interactive control inside it
				// (no control ring when the focused row's control is disabled)
				row.KeyboardFocused = (i == optionsFocusRow);
				if (row is GLContainer rowContainer)
				{
					for (int j = 0; j < rowContainer.Children.Count; j++)
					{
						rowContainer.Children[j].KeyboardFocused = (i == optionsFocusRow && j == rowContainer.Children.Count - 1 && IsRowInteractive(row));
					}
				}
			}
		}

		/// <summary>Handles keyboard navigation of the options panel</summary>
		/// <returns>True if the key was consumed by the options panel</returns>
		private bool ProcessOptionsKey(OpenTK.Input.Key key)
		{
			if (OptionsTabContainer == null || !OptionsTabContainer.IsVisible)
			{
				return false;
			}
			switch (key)
			{
				case OpenTK.Input.Key.Up:
					if (FocusedOptionsControl() is GLDropdown upDropdown && upDropdown.Expanded)
					{
						upDropdown.OnAdjust(-1);
						return true;
					}
					MoveOptionsFocus(-1);
					return true;
				case OpenTK.Input.Key.Down:
					if (FocusedOptionsControl() is GLDropdown downDropdown && downDropdown.Expanded)
					{
						downDropdown.OnAdjust(1);
						return true;
					}
					MoveOptionsFocus(1);
					return true;
				case OpenTK.Input.Key.Left:
					FocusedOptionsControl()?.OnAdjust(-1);
					UpdateOptionsFocus();
					return true;
				case OpenTK.Input.Key.Right:
					FocusedOptionsControl()?.OnAdjust(1);
					UpdateOptionsFocus();
					return true;
				case OpenTK.Input.Key.Enter:
				case OpenTK.Input.Key.Space:
					FocusedOptionsControl()?.OnActivate();
					UpdateOptionsFocus();
					return true;
				case OpenTK.Input.Key.Tab:
					if (OptionsTabContainer.TabTitles.Count > 0)
					{
						OptionsTabContainer.SelectTab((OptionsTabContainer.SelectedTab + 1) % OptionsTabContainer.TabTitles.Count);
						optionsFocusRow = 0;
						UpdateOptionsFocus();
					}
					return true;
			}
			return false;
		}

		public void InitializeOptionsTabContainer(HostApplication host)
		{
			if (OptionsTabContainer != null) return;

			OptionsTabContainer = new GLTabContainer(Renderer);
			OptionsTabContainer.IsVisible = false;
			OptionsTabContainer.BackClicked += (s, e) => PopMenu();

			menuControls.Add(OptionsTabContainer);

			var displayTab = new GLScrollContainer(Renderer) { Spacing = 6f, Padding = 8f };
			var qualityTab = new GLScrollContainer(Renderer) { Spacing = 6f, Padding = 8f };
			var otherTab = new GLScrollContainer(Renderer) { Spacing = 6f, Padding = 8f };
			GLScrollContainer lightingTab = null;
			if (host == HostApplication.RouteViewer || host == HostApplication.ObjectViewer)
			{
				lightingTab = new GLScrollContainer(Renderer) { Spacing = 6f, Padding = 8f };
			}

			OptionsTabContainer.AddTab("Display", displayTab);
			OptionsTabContainer.AddTab("Quality", qualityTab);
			OptionsTabContainer.AddTab("Other", otherTab);
			if (lightingTab != null)
			{
				OptionsTabContainer.AddTab("Lighting", lightingTab);
			}
			if (Renderer.Compositor != null && Renderer.Compositor.Available)
			{
				var postFxTab = new GLReorderableList(Renderer, Renderer.PassReorderTexture);
				AddPostFxControls(postFxTab);
				OptionsTabContainer.AddTab("Post FX", postFxTab);
			}

			// Populate Display Tab
			var resRow = CreateRow("Resolution");
			var resDropdown = new GLDropdown(Renderer);
			foreach (var r in Renderer.Screen.AvailableResolutions)
			{
				resDropdown.Items.Add(r.ToString());
			}
			for (int i = 0; i < Renderer.Screen.AvailableResolutions.Count; i++)
			{
				var r = Renderer.Screen.AvailableResolutions[i];
				if (System.Math.Abs(r.Width - Renderer.Screen.Width) < 5 && System.Math.Abs(r.Height - Renderer.Screen.Height) < 5)
				{
					resDropdown.SelectedIndex = i;
					break;
				}
			}
			resDropdown.SelectionChanged += (s, e) =>
			{
				if (resDropdown.SelectedIndex >= 0 && resDropdown.SelectedIndex < Renderer.Screen.AvailableResolutions.Count)
				{
					var res = Renderer.Screen.AvailableResolutions[resDropdown.SelectedIndex];
					Renderer.SetWindowSize((int)(res.Width * Renderer.ScaleFactor.X), (int)(res.Height * Renderer.ScaleFactor.Y));
					if (!CurrentOptions.FullscreenMode)
					{
						CurrentOptions.WindowWidth = res.Width;
						CurrentOptions.WindowHeight = res.Height;
					}
					ComputePosition();
				}
			};
			resRow.Children.Add(resDropdown);
			displayTab.Children.Add(resRow);

			var fsRow = CreateRow("Fullscreen");
			var fsToggle = new GLToggle(Renderer) { Checked = CurrentOptions.FullscreenMode, Text = "" };
			fsToggle.ValueChanged += (s, e) =>
			{
				CurrentOptions.FullscreenMode = fsToggle.Checked;
				if (!CurrentOptions.FullscreenMode)
				{
					Renderer.SetWindowState(OpenTK.WindowState.Normal);
					OpenTK.DisplayDevice.Default.RestoreResolution();
				}
				else
				{
					var resolutions = OpenTK.DisplayDevice.Default.AvailableResolutions;
					foreach (var res in resolutions)
					{
						if (res.Width == Renderer.Screen.Width / Renderer.ScaleFactor.X && res.Height == Renderer.Screen.Height / Renderer.ScaleFactor.Y)
						{
							try
							{
								OpenTK.DisplayDevice.Default.RestoreResolution();
								OpenTK.DisplayDevice.Default.ChangeResolution(res);
								Renderer.SetWindowState(OpenTK.WindowState.Fullscreen);
								Renderer.SetWindowSize((int)(res.Width * Renderer.ScaleFactor.X), (int)(res.Height * Renderer.ScaleFactor.Y));
								break;
							}
							catch { }
						}
					}
				}
				ComputePosition();
			};
			fsRow.Children.Add(fsToggle);
			displayTab.Children.Add(fsRow);

			if (host == HostApplication.RouteViewer || host == HostApplication.ObjectViewer)
			{
				var vsyncRow = CreateRow("Vertical Synchronization");
				var vsyncToggle = new GLToggle(Renderer) { Checked = CurrentOptions.VerticalSynchronization, Text = "" };
				var fpsRow = CreateRow("FPS Limit");
				int[] fpsPresets = { 0, 30, 60, 120, 240 };
				var fpsDropdown = new GLBoundDropdown<int>(Renderer, fpsPresets, v => v == 0 ? "Unlimited" : v.ToString());
				fpsDropdown.Value = FPSLimitValue;
				fpsDropdown.Enabled = !vsyncToggle.Checked;
				vsyncToggle.ValueChanged += (s, e) =>
				{
					CurrentOptions.VerticalSynchronization = vsyncToggle.Checked;
					Renderer.GameWindow.VSync = vsyncToggle.Checked ? OpenTK.VSyncMode.On : OpenTK.VSyncMode.Off;
					// OpenTK's timer must not fight the swap interval. The options dialog
					// already does this; the live menu used to leave the old FPS cap in place.
					Renderer.GameWindow.TargetRenderFrequency = vsyncToggle.Checked || FPSLimitValue <= 0 ? 0 : FPSLimitValue;
					fpsDropdown.Enabled = !vsyncToggle.Checked;
				};
				fpsDropdown.SelectionChanged += (s, e) =>
				{
					FPSLimitValue = fpsDropdown.Value;
					Renderer.GameWindow.TargetRenderFrequency = FPSLimitValue > 0 ? FPSLimitValue : 0;
				};
				vsyncRow.Children.Add(vsyncToggle);
				displayTab.Children.Add(vsyncRow);
				fpsRow.Children.Add(fpsDropdown);
				displayTab.Children.Add(fpsRow);
			}

			if (host == HostApplication.OpenBve)
			{
				var scaleRow = CreateRow("UI Scale");
				var scaleDropdown = new GLBoundDropdown<int>(Renderer, new[] { 1, 2, 3, 4, 5, 6 }, v => v + "x");
				scaleDropdown.Value = CurrentOptions.UserInterfaceScaleFactor;
				scaleDropdown.SelectionChanged += (s, e) =>
				{
					CurrentOptions.UserInterfaceScaleFactor = scaleDropdown.Value;
				};
				scaleRow.Children.Add(scaleDropdown);
				displayTab.Children.Add(scaleRow);
			}

			// Populate Quality Tab
			var interpRow = CreateRow("Mode");
			var interpDropdown = new GLDropdown(Renderer);
			interpDropdown.Items.AddRange(new[] { "Nearest", "Bilinear", "NearestMipmap", "BilinearMipmap", "TrilinearMipmap", "Anisotropic" });
			interpDropdown.SelectedIndex = (int)CurrentOptions.Interpolation;
			interpDropdown.SelectionChanged += (s, e) =>
			{
				var newInterpolation = (InterpolationMode)interpDropdown.SelectedIndex;
				if (newInterpolation == CurrentOptions.Interpolation) return;
				CurrentOptions.Interpolation = newInterpolation;
				Renderer.TextureManager.UnloadAllTextures(false);
				Renderer.TextureManager.LoadAllTextures();
			};
			interpRow.Children.Add(interpDropdown);
			qualityTab.Children.Add(interpRow);

			var anisoRow = CreateRow("Anisotropic Filtering Level");
			var anisoDropdown = new GLBoundDropdown<int>(Renderer, new[] { 0, 2, 4, 8, 16 });
			anisoDropdown.Value = CurrentOptions.AnisotropicFilteringLevel;
			anisoDropdown.SelectionChanged += (s, e) =>
			{
				int newAniso = anisoDropdown.Value;
				if (newAniso == CurrentOptions.AnisotropicFilteringLevel) return;
				CurrentOptions.AnisotropicFilteringLevel = newAniso;
				Renderer.TextureManager.UnloadAllTextures(false);
				Renderer.TextureManager.LoadAllTextures();
			};
			anisoRow.Children.Add(anisoDropdown);
			qualityTab.Children.Add(anisoRow);

			var aaRow = CreateRow("Antialiasing Level");
			var aaDropdown = new GLBoundDropdown<int>(Renderer, new[] { 0, 2, 4, 8, 16 });
			aaDropdown.Value = CurrentOptions.AntiAliasingLevel;
			aaDropdown.SelectionChanged += (s, e) =>
			{
				CurrentOptions.AntiAliasingLevel = aaDropdown.Value;
			};
			aaRow.Children.Add(aaDropdown);
			qualityTab.Children.Add(aaRow);

			var transRow = CreateRow("Transparency Quality");
			var transDropdown = new GLDropdown(Renderer);
			transDropdown.Items.AddRange(new[] { "Sharp", "Intermediate", "Smooth" });
			transDropdown.SelectedIndex = (int)CurrentOptions.TransparencyMode;
			transDropdown.SelectionChanged += (s, e) =>
			{
				CurrentOptions.TransparencyMode = (TransparencyMode)transDropdown.SelectedIndex;
			};
			transRow.Children.Add(transDropdown);
			qualityTab.Children.Add(transRow);

			var distRow = CreateRow("Viewing Distance (m)");
			var distScrub = GLUI.Scrub(Renderer, CurrentOptions.ViewingDistance, 10f, 9999f, 50f, "0", true);
			distScrub.ValueChanged += (s, e) =>
			{
				CurrentOptions.ViewingDistance = (int)distScrub.Value;
				Renderer.UpdateViewport(ViewportChangeMode.ChangeToScenery);
				if (Renderer.CameraTrackFollower != null)
				{
					Renderer.UpdateViewingDistances(CurrentOptions.ViewingDistance);
				}
				OnOptionChanged(OptionType.ViewingDistance);
			};
			distRow.Children.Add(distScrub);
			qualityTab.Children.Add(distRow);

			var clipRow = CreateRow("Near Clip (m)");
			var clipScrub = GLUI.Scrub(Renderer, (float)CurrentOptions.NearClipBase, 0.01f, 100f, 0.01f, "0.###");
			clipScrub.ValueChanged += (s, e) =>
			{
				CurrentOptions.NearClipBase = clipScrub.Value;
				Renderer.UpdateViewport(ViewportChangeMode.ChangeToScenery);
				OnOptionChanged(OptionType.NearClip);
			};
			clipRow.Children.Add(clipScrub);
			qualityTab.Children.Add(clipRow);

			if (host == HostApplication.RouteViewer || host == HostApplication.ObjectViewer)
			{
				var optimizeRow = CreateRow("Object Optimization Mode");
				var optimizeDropdown = new GLDropdown(Renderer);
				optimizeDropdown.Items.AddRange(new[] { "None", "Low", "High" });
				int optimizeIndex = ObjectOptimizationIndex;
				optimizeDropdown.SelectedIndex = optimizeIndex >= 0 && optimizeIndex < optimizeDropdown.Items.Count ? optimizeIndex : 1;
				optimizeDropdown.SelectionChanged += (s, e) =>
				{
					if (optimizeDropdown.SelectedIndex >= 0) ObjectOptimizationIndex = optimizeDropdown.SelectedIndex;
				};
				optimizeRow.Children.Add(optimizeDropdown);
				qualityTab.Children.Add(optimizeRow);
			}

			// Populate Other Tab
			var themeRow = CreateRow("UI Theme");
			var themeDropdown = new GLDropdown(Renderer);
			string[] themeNames = GLTheme.AvailableNames;
			themeDropdown.Items.AddRange(themeNames);
			int themeSelection = 0;
			for (int i = 0; i < themeNames.Length; i++)
			{
				if (!string.Equals(themeNames[i], GLTheme.CurrentName, System.StringComparison.OrdinalIgnoreCase)) continue;
				themeSelection = i;
				break;
			}
			themeDropdown.SelectedIndex = themeSelection;
			themeDropdown.SelectionChanged += (s, e) =>
			{
				if (themeDropdown.SelectedIndex >= 0 && themeDropdown.SelectedIndex < themeNames.Length)
				{
					GLTheme.TryUse(themeNames[themeDropdown.SelectedIndex]);
				}
			};
			themeRow.Children.Add(themeDropdown);
			otherTab.Children.Add(themeRow);

			var blurRow = CreateRow("Backdrop Blur");
			var blurScrub = GLUI.Scrub(Renderer, GLTheme.BackdropBlur, 0f, 1f, 0.05f, "0.00");
			blurScrub.ValueChanged += (s, e) =>
			{
				GLTheme.Current.BackdropBlur = blurScrub.Value;
				GLTheme.NotifyChanged();
			};
			blurRow.Children.Add(blurScrub);
			otherTab.Children.Add(blurRow);

			var xParserRow = CreateRow("Use New X Parser");
			var xParserDropdown = new GLDropdown(Renderer);
			xParserDropdown.Items.AddRange(new[] { "Original", "NewXParser", "Assimp" });
			xParserDropdown.SelectedIndex = (int)CurrentOptions.CurrentXParser;
			xParserDropdown.SelectionChanged += (s, e) =>
			{
				CurrentOptions.CurrentXParser = (XParsers)xParserDropdown.SelectedIndex;
			};
			xParserRow.Children.Add(xParserDropdown);
			otherTab.Children.Add(xParserRow);

			var objParserRow = CreateRow("Use New Obj Parser");
			var objParserDropdown = new GLDropdown(Renderer);
			objParserDropdown.Items.AddRange(new[] { "Original", "Assimp" });
			objParserDropdown.SelectedIndex = (int)CurrentOptions.CurrentObjParser;
			objParserDropdown.SelectionChanged += (s, e) =>
			{
				CurrentOptions.CurrentObjParser = (ObjParsers)objParserDropdown.SelectedIndex;
			};
			objParserRow.Children.Add(objParserDropdown);
			otherTab.Children.Add(objParserRow);

			if (host == HostApplication.ObjectViewer)
			{
				var reloadRow = CreateRow("Auto Reload Changed Object");
				var reloadToggle = new GLToggle(Renderer) { Checked = CurrentOptions.AutoReloadObjects, Text = "" };
				reloadToggle.ValueChanged += (s, e) =>
				{
					CurrentOptions.AutoReloadObjects = reloadToggle.Checked;
				};
				reloadRow.Children.Add(reloadToggle);
				otherTab.Children.Add(reloadRow);
			}

			if (host == HostApplication.RouteViewer)
			{
				var logoRow = CreateRow("Show Logo");
				var logoToggle = new GLToggle(Renderer) { Checked = CurrentOptions.LoadingLogo, Text = "" };
				logoToggle.ValueChanged += (s, e) => { CurrentOptions.LoadingLogo = logoToggle.Checked; };
				logoRow.Children.Add(logoToggle);
				otherTab.Children.Add(logoRow);

				var bgRow = CreateRow("Show Backgrounds");
				var bgToggle = new GLToggle(Renderer) { Checked = CurrentOptions.LoadingBackground, Text = "" };
				bgToggle.ValueChanged += (s, e) => { CurrentOptions.LoadingBackground = bgToggle.Checked; };
				bgRow.Children.Add(bgToggle);
				otherTab.Children.Add(bgRow);

				var barRow = CreateRow("Show Progress Bar");
				var barToggle = new GLToggle(Renderer) { Checked = CurrentOptions.LoadingProgressBar, Text = "" };
				barToggle.ValueChanged += (s, e) => { CurrentOptions.LoadingProgressBar = barToggle.Checked; };
				barRow.Children.Add(barToggle);
				otherTab.Children.Add(barRow);
			}

			if (host == HostApplication.ObjectViewer)
			{
				var progressRow = CreateRow("Show Loading Progress Bar");
				var progressToggle = new GLToggle(Renderer) { Checked = CurrentOptions.LoadingProgressBar, Text = "" };
				progressToggle.ValueChanged += (s, e) => { CurrentOptions.LoadingProgressBar = progressToggle.Checked; };
				progressRow.Children.Add(progressToggle);
				otherTab.Children.Add(progressRow);
			}

			// Ground reference plane (ObjectViewer F8 parity)
			if (SupportsGroundSettings)
			{
				var groundRow = CreateRow("Show Ground");
				var groundToggle = new GLToggle(Renderer) { Checked = GroundVisible, Text = "" };
				groundToggle.ValueChanged += (s, e) =>
				{
					GroundVisible = groundToggle.Checked;
					RefreshGround();
				};
				groundRow.Children.Add(groundToggle);
				otherTab.Children.Add(groundRow);

				var groundHeightRow = CreateRow("Height (m)");
				var groundHeightScrub = GLUI.Scrub(Renderer, (float)GroundHeightValue, -100f, 100f, 0.5f, "0.0");
				groundHeightScrub.ValueChanged += (s, e) =>
				{
					GroundHeightValue = groundHeightScrub.Value;
					RefreshGround();
				};
				groundHeightRow.Children.Add(groundHeightScrub);
				otherTab.Children.Add(groundHeightRow);

				var groundColorRow = CreateRow("Ground Color");
				var groundPicker = new GLColorPicker(Renderer);
				groundPicker.SetColor(GroundColorValue);
				groundPicker.SelectionChanged += (s, e) =>
				{
					GroundColorValue = groundPicker.SelectedColor;
					RefreshGround();
				};
				groundColorRow.Children.Add(groundPicker);
				otherTab.Children.Add(groundColorRow);
			}

			// Populate Lighting Tab (F8 Shadow & Lighting parity, viewers only)
			if (lightingTab != null)
			{
				var form = new GLForm(Renderer, lightingTab);
				var defaults = (BaseOptions)System.Activator.CreateInstance(CurrentOptions.GetType(), true);
				int defaultStrength = (int)System.Math.Max(1.0, System.Math.Min(100.0, System.Math.Round(defaults.ShadowStrength * 100.0)));
				// Controls that only mean something while the physical sky is drawn: the dome,
				// its disc, and the decks in front of it. They are dimmed rather than hidden --
				// a control that vanishes reads as a bug.
				List<GLControl> skyOnlyControls = new List<GLControl>();
				form.AddCollapsibleSection("Shadow", false);

				var resValues = new[] { ShadowMapResolution.Off, ShadowMapResolution.Low, ShadowMapResolution.Medium, ShadowMapResolution.High, ShadowMapResolution.Ultra };
				var resLabels = new[] { "Off", "Low (512)", "Medium (1024)", "High (2048)", "Ultra (4096)" };
				var shadowRes = form.AddEnum("Resolution", resValues, resLabels, CurrentOptions.ShadowResolution, ShadowMapResolution.High);
				shadowRes.WithReset(defaults.ShadowResolution).OnChanged((s, v) =>
				{
					if (v == CurrentOptions.ShadowResolution) return;
					CurrentOptions.ShadowResolution = v;
					Renderer.ReloadShadowSettings();
				});

				var distValues = new[] { ShadowDistance.Near, ShadowDistance.Medium, ShadowDistance.Far, ShadowDistance.VeryFar, ShadowDistance.ViewingDistance };
				var distLabels = new[] { "Near (150m)", "Medium (300m)", "Far (500m)", "Very Far (800m)", "Viewing Distance" };
				var shadowDist = form.AddEnum("Draw Distance", distValues, distLabels, CurrentOptions.ShadowDrawDistance, ShadowDistance.Medium);
				shadowDist.WithReset(defaults.ShadowDrawDistance).OnChanged((s, v) =>
				{
					if (v == CurrentOptions.ShadowDrawDistance) return;
					CurrentOptions.ShadowDrawDistance = v;
					Renderer.ReloadShadowSettings();
				});

				var cascadeValues = new[] { ShadowCascadeCount.Two, ShadowCascadeCount.Three, ShadowCascadeCount.Four };
				var shadowCascades = form.AddEnum("Cascades", cascadeValues,
					new[] { "2 Cascades", "3 Cascades", "4 Cascades" }, CurrentOptions.ShadowCascades, ShadowCascadeCount.Three);
				shadowCascades.WithReset(defaults.ShadowCascades).OnChanged((s, v) =>
				{
					if (v == CurrentOptions.ShadowCascades) return;
					CurrentOptions.ShadowCascades = v;
					Renderer.ReloadShadowSettings();
				});

				form.AddBool("High precision", CurrentOptions.ShadowHighPrecision).WithReset(defaults.ShadowHighPrecision).OnChanged((s, v) =>
				{
					if (v == CurrentOptions.ShadowHighPrecision) return;
					CurrentOptions.ShadowHighPrecision = v;
					Renderer.ReloadShadowSettings();
				});

				int strength = (int)System.Math.Max(1.0, System.Math.Min(100.0, System.Math.Round(CurrentOptions.ShadowStrength * 100.0)));
				form.AddScrub("Strength (0 - 100%)", strength, 1f, 100f, 1f, "0", true).WithReset(defaultStrength).OnChanged((s, v) =>
				{
					CurrentOptions.ShadowStrength = v / 100.0;
				});
				form.AddScrub("Shadow Bias", (float)CurrentOptions.ShadowBias, 0f, 1f, 0.000001f, "0.000000").WithReset((float)defaults.ShadowBias).OnChanged((s, v) =>
				{
					CurrentOptions.ShadowBias = v;
				});
				form.AddScrub("Normal Bias", (float)CurrentOptions.ShadowNormalBias, 0f, 10f, 0.1f, "0.0").WithReset((float)defaults.ShadowNormalBias).OnChanged((s, v) =>
				{
					CurrentOptions.ShadowNormalBias = v;
				});
				form.AddBool("Per-cascade culling", CurrentOptions.ShadowFilterCascades).WithReset(defaults.ShadowFilterCascades).OnChanged((s, v) =>
				{
					CurrentOptions.ShadowFilterCascades = v;
				});
				form.AddBool("Smooth shadow", CurrentOptions.ShadowSmooth).WithReset(defaults.ShadowSmooth).OnChanged((s, v) =>
				{
					CurrentOptions.ShadowSmooth = v;
				});

				double radius = CurrentOptions.ShadowFilterRadius >= 2.5 ? 2.5 : CurrentOptions.ShadowFilterRadius <= 1.0 ? 1.0 : 1.5;
				form.AddEnum("Smooth Radius", new[] { 1.0, 1.5, 2.5 }, new[] { "Low", "Medium", "High" }, radius, 1.5).WithReset(defaults.ShadowFilterRadius).OnChanged((s, v) =>
				{
					CurrentOptions.ShadowFilterRadius = v;
				});

				form.AddCollapsibleSection("Sun", false);

				form.AddScrub("Azimuth (Phi)", (float)System.Math.Max(-180.0, System.Math.Min(180.0, CurrentOptions.LightAzimuth)), -180f, 180f, 1f, "0°").WithReset((float)defaults.LightAzimuth).OnChanged((s, v) =>
				{
					CurrentOptions.LightAzimuth = v;
					ApplySunDirection();
				});
				form.AddScrub("Elevation (Theta)", (float)System.Math.Max(-90.0, System.Math.Min(90.0, CurrentOptions.LightElevation)), -90f, 90f, 1f, "0°").WithReset((float)defaults.LightElevation).OnChanged((s, v) =>
				{
					CurrentOptions.LightElevation = v;
					ApplySunDirection();
				});
				form.AddScrub("Angular size (0 - 10°)", (float)System.Math.Max(0.0, System.Math.Min(10.0, CurrentOptions.ShadowLightAngle)), 0f, 10f, 0.05f, "0.00°").WithReset((float)defaults.ShadowLightAngle).OnChanged((s, v) =>
				{
					CurrentOptions.ShadowLightAngle = v;
				});
				form.AddBool("Realistic sky", CurrentOptions.RealisticSky).WithReset(defaults.RealisticSky).OnChanged((s, v) =>
				{
					CurrentOptions.RealisticSky = v;
					for (int i = 0; i < skyOnlyControls.Count; i++)
					{
						SetControlsEnabled(skyOnlyControls[i], v);
					}
				});
				form.AddBool("Sky light as ambient", CurrentOptions.UseSkyAmbientLight).WithReset(defaults.UseSkyAmbientLight).OnChanged((s, v) =>
				{
					CurrentOptions.UseSkyAmbientLight = v;
				});

				GLScrubField sunDiscSizeField = form.AddScrub("Sun disc size (degrees)", (float)CurrentOptions.SunDiscDiameter, 0.05f, 5f, 0.01f, "0.00°");
				sunDiscSizeField.WithReset((float)defaults.SunDiscDiameter).OnChanged((s, v) =>
				{
					CurrentOptions.SunDiscDiameter = v;
				});
				GLScrubField sunDiscBrightnessField = form.AddScrub("Sun disc brightness", (float)CurrentOptions.SunDiscBrightness, 0f, 3f, 0.05f, "0.00");
				sunDiscBrightnessField.WithReset((float)defaults.SunDiscBrightness).OnChanged((s, v) =>
				{
					CurrentOptions.SunDiscBrightness = v;
				});
				skyOnlyControls.Add(sunDiscSizeField.Control);
				skyOnlyControls.Add(sunDiscBrightnessField.Control);
				form.AddScrub("Sky ambient level", (float)CurrentOptions.SkyAmbientLevel, 0f, 600f, 5f, "0").WithReset((float)defaults.SkyAmbientLevel).OnChanged((s, v) =>
				{
					CurrentOptions.SkyAmbientLevel = v;
				});
				form.AddScrub("Sky ambient tint", (float)CurrentOptions.SkyAmbientTint, 0f, 1f, 0.05f, "0.00").WithReset((float)defaults.SkyAmbientTint).OnChanged((s, v) =>
				{
					CurrentOptions.SkyAmbientTint = v;
				});
				form.AddScrub("Sky ambient shoulder", (float)CurrentOptions.SkyAmbientShoulder, 0f, 2f, 0.05f, "0.00").WithReset((float)defaults.SkyAmbientShoulder).OnChanged((s, v) =>
				{
					CurrentOptions.SkyAmbientShoulder = v;
				});
				form.AddBool("Hemisphere ambient", CurrentOptions.HemisphereAmbient).WithReset(defaults.HemisphereAmbient).OnChanged((s, v) =>
				{
					CurrentOptions.HemisphereAmbient = v;
				});
				form.AddScrub("Hemisphere sky", (float)CurrentOptions.HemisphereSkyGain, 0f, 3f, 0.05f, "0.00").WithReset((float)defaults.HemisphereSkyGain).OnChanged((s, v) =>
				{
					CurrentOptions.HemisphereSkyGain = v;
				});
				form.AddScrub("Hemisphere ground", (float)CurrentOptions.HemisphereGroundGain, 0f, 2f, 0.05f, "0.00").WithReset((float)defaults.HemisphereGroundGain).OnChanged((s, v) =>
				{
					CurrentOptions.HemisphereGroundGain = v;
				});
				form.AddScrub("Hemisphere bias", (float)CurrentOptions.HemisphereBias, 0f, 1f, 0.01f, "0.00").WithReset((float)defaults.HemisphereBias).OnChanged((s, v) =>
				{
					CurrentOptions.HemisphereBias = v;
				});
				form.AddScrub("Hemisphere ground tint", (float)CurrentOptions.HemisphereGroundTint, 0f, 1f, 0.05f, "0.00").WithReset((float)defaults.HemisphereGroundTint).OnChanged((s, v) =>
				{
					CurrentOptions.HemisphereGroundTint = v;
				});
				GLScrubField skyShoulderField = form.AddScrub("Sky shoulder (0 = off)", (float)CurrentOptions.SkyShoulder, 0f, 8f, 0.05f, "0.00");
				skyShoulderField.WithReset((float)defaults.SkyShoulder).OnChanged((s, v) =>
				{
					CurrentOptions.SkyShoulder = v;
				});
				skyOnlyControls.Add(skyShoulderField.Control);

				// Own section, expanded, after the Sun rows rather than in the middle of them:
				// AddCollapsibleSection retargets everything that follows, so inserting this
				// inside the Sun block moved the sun disc and ambient rows into it.
				form.AddCollapsibleSection("Tone mapping", true);

				// Blender's view transforms. The four with a curve are baked LUTs from its own
				// OCIO config; PBR Neutral and Standard are closed form.
				ToneMappingOperator[] toneMapOperators =
				{
					ToneMappingOperator.AgX, ToneMappingOperator.ACES, ToneMappingOperator.ACES2,
					ToneMappingOperator.Filmic, ToneMappingOperator.PBRNeutral, ToneMappingOperator.Standard
				};
				string[] toneMapOperatorLabels = new string[toneMapOperators.Length];
				for (int i = 0; i < toneMapOperators.Length; i++)
				{
					toneMapOperatorLabels[i] = ToneMapping.OperatorName(toneMapOperators[i]);
				}

				// Declared first: the operator handler has to rebuild the look list, because the
				// looks an operator accepts are not the same set (AgX nine, Filmic seven, the
				// ACES family one, the closed-form operators none).
				GLEnumField<ToneMappingLook> toneMapLookField = null;
				form.AddEnum("Tone mapping", toneMapOperators, toneMapOperatorLabels,
					CurrentOptions.ToneMapOperator, ToneMappingOperator.AgX).WithReset(defaults.ToneMapOperator).OnChanged((s, v) =>
				{
					CurrentOptions.ToneMapOperator = v;
					ToneMappingLook resolved = ToneMapping.SanitizeLook(v, CurrentOptions.ToneMapLook);
					CurrentOptions.ToneMapLook = resolved;
					if (toneMapLookField != null)
					{
						ToneMappingLook[] looks = ToneMapping.AvailableLooks(v);
						string[] labels = new string[looks.Length];
						for (int i = 0; i < looks.Length; i++)
						{
							labels[i] = ToneMapping.LookName(looks[i]);
						}
						toneMapLookField.SetOptions(looks, labels);
						toneMapLookField.Value = resolved;
						// PBR Neutral and Standard have no looks at all: dim the row rather than
						// offering a one-item list that looks selectable but does nothing.
						toneMapLookField.Control.Enabled = looks.Length > 1;
					}
				});

				ToneMappingLook[] toneMapLooks = ToneMapping.AvailableLooks(CurrentOptions.ToneMapOperator);
				string[] toneMapLookLabels = new string[toneMapLooks.Length];
				for (int i = 0; i < toneMapLooks.Length; i++)
				{
					toneMapLookLabels[i] = ToneMapping.LookName(toneMapLooks[i]);
				}
				toneMapLookField = form.AddEnum("Tone map look", toneMapLooks, toneMapLookLabels,
					CurrentOptions.ToneMapLook, ToneMappingLook.None);
				toneMapLookField.Control.Enabled = toneMapLooks.Length > 1;
				toneMapLookField.WithReset(defaults.ToneMapLook).OnChanged((s, v) =>
				{
					CurrentOptions.ToneMapLook = ToneMapping.SanitizeLook(CurrentOptions.ToneMapOperator, v);
				});

				GLCollapsibleSection fogSection = form.AddCollapsibleSection("Atmospheric fog", false);
				GLToggle fogToggle = null;
				fogToggle = fogSection.AddHeaderToggle(CurrentOptions.AtmosphericFog, (s, e) =>
				{
					CurrentOptions.AtmosphericFog = fogToggle.Checked;
				});
				form.AddScrub("Fog density", (float)CurrentOptions.FogDensity, 0f, 0.002f, 0.00001f, "0.00000").WithReset((float)defaults.FogDensity).OnChanged((s, v) =>
				{
					CurrentOptions.FogDensity = v;
				});
				form.AddScrub("Fog scale height", (float)CurrentOptions.FogScaleHeight, 1f, 1000f, 5f, "0").WithReset((float)defaults.FogScaleHeight).OnChanged((s, v) =>
				{
					CurrentOptions.FogScaleHeight = v;
				});
				form.AddScrub("Fog origin height", (float)CurrentOptions.FogOriginHeight, -100f, 1000f, 1f, "0").WithReset((float)defaults.FogOriginHeight).OnChanged((s, v) =>
				{
					CurrentOptions.FogOriginHeight = v;
				});
				form.AddScrub("Fog start distance", (float)CurrentOptions.FogStartDistance, 0f, 500f, 1f, "0").WithReset((float)defaults.FogStartDistance).OnChanged((s, v) =>
				{
					CurrentOptions.FogStartDistance = v;
				});
				form.AddScrub("Fog glow exponent", (float)CurrentOptions.FogGlowExponent, 1f, 128f, 1f, "0").WithReset((float)defaults.FogGlowExponent).OnChanged((s, v) =>
				{
					CurrentOptions.FogGlowExponent = v;
				});
				form.AddScrub("Fog glow strength", (float)CurrentOptions.FogGlowStrength, 0f, 3f, 0.05f, "0.00").WithReset((float)defaults.FogGlowStrength).OnChanged((s, v) =>
				{
					CurrentOptions.FogGlowStrength = v;
				});
				form.AddScrub("Fog inscatter", (float)CurrentOptions.FogInscatter, 0f, 2f, 0.05f, "0.00").WithReset((float)defaults.FogInscatter).OnChanged((s, v) =>
				{
					CurrentOptions.FogInscatter = v;
				});
				form.AddScrub("Fog sun fade start", (float)CurrentOptions.FogSunFadeStart, -30f, 10f, 0.5f, "0.0°").WithReset((float)defaults.FogSunFadeStart).OnChanged((s, v) =>
				{
					CurrentOptions.FogSunFadeStart = v;
				});
				form.AddScrub("Fog sun fade end", (float)CurrentOptions.FogSunFadeEnd, -30f, 20f, 0.5f, "0.0°").WithReset((float)defaults.FogSunFadeEnd).OnChanged((s, v) =>
				{
					CurrentOptions.FogSunFadeEnd = v;
				});

				GLCollapsibleSection aerialSection = form.AddCollapsibleSection("Aerial perspective", false);
				GLToggle aerialToggle = null;
				aerialToggle = aerialSection.AddHeaderToggle(CurrentOptions.AerialPerspective, (s, e) =>
				{
					CurrentOptions.AerialPerspective = aerialToggle.Checked;
				});
				form.AddScrub("Aerial strength", (float)CurrentOptions.AerialStrength, 0f, 3f, 0.05f, "0.00").WithReset((float)defaults.AerialStrength).OnChanged((s, v) =>
				{
					CurrentOptions.AerialStrength = v;
				});
				form.AddScrub("Aerial start distance", (float)CurrentOptions.AerialStartDistance, 0f, 5000f, 10f, "0").WithReset((float)defaults.AerialStartDistance).OnChanged((s, v) =>
				{
					CurrentOptions.AerialStartDistance = v;
				});

				GLCollapsibleSection cloudsSection = form.AddCollapsibleSection("Clouds", false);
				skyOnlyControls.Add(cloudsSection);
				GLEnumField<CloudPreset> cloudPresetField = form.AddEnum("Preset",
					new[] { CloudPreset.Custom, CloudPreset.Clear, CloudPreset.Scattered, CloudPreset.Broken, CloudPreset.Overcast, CloudPreset.Storm },
					new[] { "Custom", "Clear", "Scattered", "Broken", "Overcast", "Storm" },
					CurrentOptions.CloudPreset, CloudPreset.Custom);
				cloudPresetField.WithReset(defaults.CloudPreset);
				GLEnumField<CloudMode> cloudModeField = form.AddEnum("Cloud mode",
					new[] { CloudMode.Off, CloudMode.Clouds2D, CloudMode.Volumetric },
					new[] { "Off", "2D dynamic", "3D volumetric" },
					CurrentOptions.CloudMode, CloudMode.Off);
				cloudModeField.WithReset(defaults.CloudMode);
				cloudModeField.OnChanged((s, v) =>
				{
					CurrentOptions.CloudMode = v;
				});
				GLScrubField cloudCoverageField = form.AddScrub("Coverage", (float)CurrentOptions.CloudCoverage, 0f, 1f, 0.01f, "0.00");
				cloudCoverageField.WithReset((float)defaults.CloudCoverage);
				GLScrubField cloudOpacityField = form.AddScrub("Opacity", (float)CurrentOptions.CloudOpacity, 0f, 1f, 0.01f, "0.00");
				cloudOpacityField.WithReset((float)defaults.CloudOpacity);
				GLScrubField cloudBrightnessField = form.AddScrub("Brightness", (float)CurrentOptions.CloudBrightness, 0f, 4f, 0.05f, "0.00");
				cloudBrightnessField.WithReset((float)defaults.CloudBrightness);
				GLScrubField cloudAltitudeField = form.AddScrub("Altitude", (float)CurrentOptions.CloudAltitude, 100f, 12000f, 25f, "0 m");
				cloudAltitudeField.WithReset((float)defaults.CloudAltitude);
				GLScrubField cloudScaleField = form.AddScrub("Scale", (float)CurrentOptions.CloudScale, 300f, 60000f, 50f, "0 m");
				cloudScaleField.WithReset((float)defaults.CloudScale);
				GLScrubField cloudSoftnessField = form.AddScrub("Softness", (float)CurrentOptions.CloudSoftness, 0.02f, 0.6f, 0.01f, "0.00");
				cloudSoftnessField.WithReset((float)defaults.CloudSoftness);
				GLScrubField cloudThicknessField = form.AddScrub("Thickness", (float)CurrentOptions.CloudThickness, 0f, 3000f, 25f, "0 m");
				cloudThicknessField.WithReset((float)defaults.CloudThickness);
				GLScrubField cloudSunShadowField = form.AddScrub("Sun shadow", (float)CurrentOptions.CloudSunShadow, 0f, 2f, 0.05f, "0.00");
				cloudSunShadowField.WithReset((float)defaults.CloudSunShadow);
				GLScrubField cloudSpeedField = form.AddScrub("Drift speed", (float)CurrentOptions.CloudSpeed, 0f, 200f, 1f, "0 m/s");
				cloudSpeedField.WithReset((float)defaults.CloudSpeed);
				GLScrubField cloudDirectionField = form.AddScrub("Drift direction", (float)CurrentOptions.CloudDirection, -180f, 180f, 1f, "0°");
				cloudDirectionField.WithReset((float)defaults.CloudDirection);
				GLScrubField cloudFadeField = form.AddScrub("Fade distance", (float)CurrentOptions.CloudFadeDistance, 0f, 200000f, 500f, "0 m");
				cloudFadeField.WithReset((float)defaults.CloudFadeDistance);
				GLBoolField cloudHighLayerField = form.AddBool("High layer", CurrentOptions.CloudSecondLayer);
				cloudHighLayerField.WithReset(defaults.CloudSecondLayer);
				GLScrubField cloud2AltitudeField = form.AddScrub("High altitude", (float)CurrentOptions.Cloud2Altitude, 100f, 12000f, 25f, "0 m");
				cloud2AltitudeField.WithReset((float)defaults.Cloud2Altitude);
				GLScrubField cloud2ScaleField = form.AddScrub("High scale", (float)CurrentOptions.Cloud2Scale, 300f, 60000f, 50f, "0 m");
				cloud2ScaleField.WithReset((float)defaults.Cloud2Scale);
				GLScrubField cloud2CoverageField = form.AddScrub("High coverage", (float)CurrentOptions.Cloud2Coverage, 0f, 1f, 0.01f, "0.00");
				cloud2CoverageField.WithReset((float)defaults.Cloud2Coverage);
				GLScrubField cloud2OpacityField = form.AddScrub("High opacity", (float)CurrentOptions.Cloud2Opacity, 0f, 1f, 0.01f, "0.00");
				cloud2OpacityField.WithReset((float)defaults.Cloud2Opacity);
				GLScrubField cloud2SpeedField = form.AddScrub("High drift speed", (float)CurrentOptions.Cloud2Speed, 0f, 200f, 1f, "0 m/s");
				cloud2SpeedField.WithReset((float)defaults.Cloud2Speed);
				GLScrubField cloud2DirectionField = form.AddScrub("High drift direction", (float)CurrentOptions.Cloud2Direction, -180f, 180f, 1f, "0°");
				cloud2DirectionField.WithReset((float)defaults.Cloud2Direction);
				GLScrubField Volumetric(string label, float value, float fallback, float min, float max, float step, string format, System.Action<float> apply)
				{
					var field = form.AddScrub(label, value, min, max, step, format);
					field.WithReset(fallback);
					field.OnChanged((s, v) => apply(v));
					return field;
				}
				GLScrubField volCoverageField = Volumetric("3D coverage", (float)CurrentOptions.VolumetricCloudCoverage, (float)defaults.VolumetricCloudCoverage, 0f, 1f, 0.01f, "0.00", v => CurrentOptions.VolumetricCloudCoverage = v);
				GLScrubField volDensityField = Volumetric("3D density", (float)CurrentOptions.VolumetricCloudDensity, (float)defaults.VolumetricCloudDensity, 0f, 0.02f, 0.0005f, "0.0000", v => CurrentOptions.VolumetricCloudDensity = v);
				GLScrubField volBaseField = Volumetric("3D cloud base", (float)CurrentOptions.VolumetricCloudBase, (float)defaults.VolumetricCloudBase, 200f, 10000f, 50f, "0 m", v => CurrentOptions.VolumetricCloudBase = v);
				GLScrubField volTopField = Volumetric("3D cloud top", (float)CurrentOptions.VolumetricCloudTop, (float)defaults.VolumetricCloudTop, 400f, 14000f, 50f, "0 m", v => CurrentOptions.VolumetricCloudTop = v);
				GLScrubField volStepsField = Volumetric("3D view steps", CurrentOptions.VolumetricViewSteps, defaults.VolumetricViewSteps, 8f, 96f, 1f, "0", v => CurrentOptions.VolumetricViewSteps = (int)(v + 0.5f));
				GLScrubField volLightStepsField = Volumetric("3D light steps", CurrentOptions.VolumetricLightSteps, defaults.VolumetricLightSteps, 2f, 10f, 1f, "0", v => CurrentOptions.VolumetricLightSteps = (int)(v + 0.5f));
				GLScrubField volSilverField = Volumetric("3D silver lining", (float)CurrentOptions.VolumetricSilver, (float)defaults.VolumetricSilver, 0f, 1f, 0.01f, "0.00", v => CurrentOptions.VolumetricSilver = v);
				GLScrubField volAmbientField = Volumetric("3D ambient tint", (float)CurrentOptions.VolumetricAmbientTint, (float)defaults.VolumetricAmbientTint, 0f, 2f, 0.01f, "0.00", v => CurrentOptions.VolumetricAmbientTint = v);
				GLBoolField volHighLayerField = form.AddBool("3D high layer", CurrentOptions.VolumetricHighLayer);
				volHighLayerField.WithReset(defaults.VolumetricHighLayer);
				volHighLayerField.OnChanged((s, v) => CurrentOptions.VolumetricHighLayer = v);
				GLScrubField volHighBaseField = Volumetric("3D high base", (float)CurrentOptions.VolumetricHighBase, (float)defaults.VolumetricHighBase, 500f, 16000f, 50f, "0 m", v => CurrentOptions.VolumetricHighBase = v);
				GLScrubField volHighTopField = Volumetric("3D high top", (float)CurrentOptions.VolumetricHighTop, (float)defaults.VolumetricHighTop, 600f, 20000f, 50f, "0 m", v => CurrentOptions.VolumetricHighTop = v);
				GLScrubField volHighDensityField = Volumetric("3D high density", (float)CurrentOptions.VolumetricHighDensity, (float)defaults.VolumetricHighDensity, 0f, 0.005f, 0.00005f, "0.00000", v => CurrentOptions.VolumetricHighDensity = v);
				GLScrubField volHighCoverageField = Volumetric("3D high coverage", (float)CurrentOptions.VolumetricHighCoverage, (float)defaults.VolumetricHighCoverage, 0f, 1f, 0.01f, "0.00", v => CurrentOptions.VolumetricHighCoverage = v);
				GLScrubField volHighScaleField = Volumetric("3D high scale", (float)CurrentOptions.VolumetricHighScale, (float)defaults.VolumetricHighScale, 1000f, 60000f, 500f, "0 m", v => CurrentOptions.VolumetricHighScale = v);
				GLScrubField volHighOpacityField = Volumetric("3D high opacity", (float)CurrentOptions.VolumetricHighOpacity, (float)defaults.VolumetricHighOpacity, 0f, 1f, 0.01f, "0.00", v => CurrentOptions.VolumetricHighOpacity = v);
				GLBoolField cloudCirrusField = form.AddBool("Cirrus layer", CurrentOptions.CloudCirrus);
				cloudCirrusField.WithReset(defaults.CloudCirrus);
				cloudCirrusField.OnChanged((s, v) => CurrentOptions.CloudCirrus = v);
				GLScrubField cloudCirrusOpacityField = Volumetric("Cirrus opacity", (float)CurrentOptions.CloudCirrusOpacity, (float)defaults.CloudCirrusOpacity, 0f, 1f, 0.01f, "0.00", v => CurrentOptions.CloudCirrusOpacity = v);

				// A preset writes the options, then pushes every value back into its control.
				// Assigning a control's value directly does not raise its change event, so this
				// cannot re-enter the handlers below and cannot clear the preset it just set.
				void SyncCloudControls()
				{
					cloudCoverageField.Value = (float)CurrentOptions.CloudCoverage;
					volCoverageField.Value = (float)CurrentOptions.VolumetricCloudCoverage;
					volHighLayerField.Value = CurrentOptions.VolumetricHighLayer;
					volHighBaseField.Value = (float)CurrentOptions.VolumetricHighBase;
					volHighTopField.Value = (float)CurrentOptions.VolumetricHighTop;
					volHighDensityField.Value = (float)CurrentOptions.VolumetricHighDensity;
					volHighCoverageField.Value = (float)CurrentOptions.VolumetricHighCoverage;
					volHighScaleField.Value = (float)CurrentOptions.VolumetricHighScale;
					volHighOpacityField.Value = (float)CurrentOptions.VolumetricHighOpacity;
					cloudOpacityField.Value = (float)CurrentOptions.CloudOpacity;
					cloudBrightnessField.Value = (float)CurrentOptions.CloudBrightness;
					cloudAltitudeField.Value = (float)CurrentOptions.CloudAltitude;
					cloudScaleField.Value = (float)CurrentOptions.CloudScale;
					cloudSoftnessField.Value = (float)CurrentOptions.CloudSoftness;
					cloudThicknessField.Value = (float)CurrentOptions.CloudThickness;
					cloudSunShadowField.Value = (float)CurrentOptions.CloudSunShadow;
					cloudSpeedField.Value = (float)CurrentOptions.CloudSpeed;
					cloudDirectionField.Value = (float)CurrentOptions.CloudDirection;
					cloudFadeField.Value = (float)CurrentOptions.CloudFadeDistance;
					cloudHighLayerField.Value = CurrentOptions.CloudSecondLayer;
					cloud2AltitudeField.Value = (float)CurrentOptions.Cloud2Altitude;
					cloud2ScaleField.Value = (float)CurrentOptions.Cloud2Scale;
					cloud2CoverageField.Value = (float)CurrentOptions.Cloud2Coverage;
					cloud2OpacityField.Value = (float)CurrentOptions.Cloud2Opacity;
					cloud2SpeedField.Value = (float)CurrentOptions.Cloud2Speed;
					cloud2DirectionField.Value = (float)CurrentOptions.Cloud2Direction;
					// The reset icons refresh on the change signal, which a direct assignment
					// does not raise, so nudge them explicitly.
					cloudCoverageField.RefreshReset();
					volCoverageField.RefreshReset();
					volHighLayerField.RefreshReset();
					volHighBaseField.RefreshReset();
					volHighTopField.RefreshReset();
					volHighDensityField.RefreshReset();
					volHighCoverageField.RefreshReset();
					volHighScaleField.RefreshReset();
					volHighOpacityField.RefreshReset();
					cloudOpacityField.RefreshReset();
					cloudBrightnessField.RefreshReset();
					cloudAltitudeField.RefreshReset();
					cloudScaleField.RefreshReset();
					cloudSoftnessField.RefreshReset();
					cloudThicknessField.RefreshReset();
					cloudSunShadowField.RefreshReset();
					cloudSpeedField.RefreshReset();
					cloudDirectionField.RefreshReset();
					cloudFadeField.RefreshReset();
					cloudHighLayerField.RefreshReset();
					cloud2AltitudeField.RefreshReset();
					cloud2ScaleField.RefreshReset();
					cloud2CoverageField.RefreshReset();
					cloud2OpacityField.RefreshReset();
					cloud2SpeedField.RefreshReset();
					cloud2DirectionField.RefreshReset();
				}

				// Any manual edit means the sliders no longer match the preset, so the dropdown
				// has to say Custom or it would be lying about the current look.
				void MarkCloudCustom()
				{
					if (CurrentOptions.CloudPreset == CloudPreset.Custom) return;
					CurrentOptions.CloudPreset = CloudPreset.Custom;
					cloudPresetField.Value = CloudPreset.Custom;
				}

				cloudPresetField.OnChanged((s, v) =>
				{
					CurrentOptions.CloudPreset = v;
					if (v == CloudPreset.Custom) return;
					CurrentOptions.ApplyCloudPreset();
					SyncCloudControls();
				});

				cloudCoverageField.OnChanged((s, v) =>
				{
					CurrentOptions.CloudCoverage = v;
					CurrentOptions.VolumetricCloudCoverage = v;
					MarkCloudCustom();
				});
				cloudOpacityField.OnChanged((s, v) =>
				{
					CurrentOptions.CloudOpacity = v;
					MarkCloudCustom();
				});
				cloudBrightnessField.OnChanged((s, v) =>
				{
					CurrentOptions.CloudBrightness = v;
					MarkCloudCustom();
				});
				cloudAltitudeField.OnChanged((s, v) =>
				{
					CurrentOptions.CloudAltitude = v;
					MarkCloudCustom();
				});
				cloudScaleField.OnChanged((s, v) =>
				{
					CurrentOptions.CloudScale = v;
					MarkCloudCustom();
				});
				cloudSoftnessField.OnChanged((s, v) =>
				{
					CurrentOptions.CloudSoftness = v;
					MarkCloudCustom();
				});
				cloudThicknessField.OnChanged((s, v) =>
				{
					CurrentOptions.CloudThickness = v;
					MarkCloudCustom();
				});
				cloudSunShadowField.OnChanged((s, v) =>
				{
					CurrentOptions.CloudSunShadow = v;
					MarkCloudCustom();
				});
				cloudSpeedField.OnChanged((s, v) =>
				{
					CurrentOptions.CloudSpeed = v;
					MarkCloudCustom();
				});
				cloudDirectionField.OnChanged((s, v) =>
				{
					CurrentOptions.CloudDirection = v;
					MarkCloudCustom();
				});
				cloudFadeField.OnChanged((s, v) =>
				{
					CurrentOptions.CloudFadeDistance = v;
					MarkCloudCustom();
				});
				cloudHighLayerField.OnChanged((s, v) =>
				{
					CurrentOptions.CloudSecondLayer = v;
					MarkCloudCustom();
				});
				cloud2AltitudeField.OnChanged((s, v) =>
				{
					CurrentOptions.Cloud2Altitude = v;
					MarkCloudCustom();
				});
				cloud2ScaleField.OnChanged((s, v) =>
				{
					CurrentOptions.Cloud2Scale = v;
					MarkCloudCustom();
				});
				cloud2CoverageField.OnChanged((s, v) =>
				{
					CurrentOptions.Cloud2Coverage = v;
					MarkCloudCustom();
				});
				cloud2OpacityField.OnChanged((s, v) =>
				{
					CurrentOptions.Cloud2Opacity = v;
					MarkCloudCustom();
				});
				cloud2SpeedField.OnChanged((s, v) =>
				{
					CurrentOptions.Cloud2Speed = v;
					MarkCloudCustom();
				});
				cloud2DirectionField.OnChanged((s, v) =>
				{
					CurrentOptions.Cloud2Direction = v;
					MarkCloudCustom();
				});

				GLCollapsibleSection nightSkySection = form.AddCollapsibleSection("Night sky", false);
				skyOnlyControls.Add(nightSkySection);
				form.AddScrub("Night sky brightness", (float)CurrentOptions.NightSkyBrightness, 0f, 3f, 0.05f, "0.00").WithReset((float)defaults.NightSkyBrightness).OnChanged((s, v) =>
				{
					CurrentOptions.NightSkyBrightness = v;
				});
				form.AddScrub("Night airglow", (float)CurrentOptions.NightAirglowStrength, 0f, 3f, 0.05f, "0.00").WithReset((float)defaults.NightAirglowStrength).OnChanged((s, v) =>
				{
					CurrentOptions.NightAirglowStrength = v;
				});
				form.AddScrub("Night ambient fill", (float)CurrentOptions.NightAmbientFill, 0f, 3f, 0.05f, "0.00").WithReset((float)defaults.NightAmbientFill).OnChanged((s, v) =>
				{
					CurrentOptions.NightAmbientFill = v;
				});
				form.AddScrub("Star intensity", (float)CurrentOptions.StarIntensity, 0f, 3f, 0.05f, "0.00").WithReset((float)defaults.StarIntensity).OnChanged((s, v) =>
				{
					CurrentOptions.StarIntensity = v;
				});
				form.AddScrub("Sun limb darkening", (float)CurrentOptions.SunLimbDarkening, 0f, 1f, 0.05f, "0.00").WithReset((float)defaults.SunLimbDarkening).OnChanged((s, v) =>
				{
					CurrentOptions.SunLimbDarkening = v;
				});
				form.AddScrub("Night fade start", (float)CurrentOptions.NightFadeStart, -30f, 0f, 0.5f, "0.0°").WithReset((float)defaults.NightFadeStart).OnChanged((s, v) =>
				{
					CurrentOptions.NightFadeStart = v;
				});
				form.AddScrub("Night fade end", (float)CurrentOptions.NightFadeEnd, -30f, 0f, 0.5f, "0.0°").WithReset((float)defaults.NightFadeEnd).OnChanged((s, v) =>
				{
					CurrentOptions.NightFadeEnd = v;
				});
				form.AddScrub("Star density", (float)CurrentOptions.StarDensity, 0f, 0.02f, 0.0005f, "0.0000").WithReset((float)defaults.StarDensity).OnChanged((s, v) =>
				{
					CurrentOptions.StarDensity = v;
				});
				form.AddEnum("Milky Way preset",
					new[] { MilkyWayPreset.Off, MilkyWayPreset.Faint, MilkyWayPreset.Realistic, MilkyWayPreset.Bright, MilkyWayPreset.Cinematic },
					new[] { "Off", "Faint", "Realistic", "Bright", "Cinematic" },
					CurrentOptions.MilkyWayPreset, MilkyWayPreset.Realistic).WithReset(defaults.MilkyWayPreset).OnChanged((s, v) =>
				{
					CurrentOptions.MilkyWayPreset = v;
					CurrentOptions.ApplyMilkyWayPreset();
				});
				form.AddScrub("Milky Way strength", (float)CurrentOptions.MilkyWayStrength, 0f, 2f, 0.05f, "0.00").WithReset((float)defaults.MilkyWayStrength).OnChanged((s, v) =>
				{
					CurrentOptions.MilkyWayStrength = v;
				});
				form.AddScrub("Milky Way azimuth", (float)CurrentOptions.MilkyWayAzimuth, -180f, 180f, 1f, "0°").WithReset((float)defaults.MilkyWayAzimuth).OnChanged((s, v) =>
				{
					CurrentOptions.MilkyWayAzimuth = v;
				});
				form.AddScrub("Milky Way elevation", (float)CurrentOptions.MilkyWayElevation, -89f, 89f, 1f, "0°").WithReset((float)defaults.MilkyWayElevation).OnChanged((s, v) =>
				{
					CurrentOptions.MilkyWayElevation = v;
				});
				form.AddScrub("Milky Way width", (float)CurrentOptions.MilkyWayWidth, 0.3f, 3f, 0.05f, "0.00").WithReset((float)defaults.MilkyWayWidth).OnChanged((s, v) =>
				{
					CurrentOptions.MilkyWayWidth = v;
				});
				form.AddScrub("Night horizon glow", (float)CurrentOptions.NightHorizonGlow, 0f, 2f, 0.05f, "0.00").WithReset((float)defaults.NightHorizonGlow).OnChanged((s, v) =>
				{
					CurrentOptions.NightHorizonGlow = v;
				});

				GLCollapsibleSection moonSection = form.AddCollapsibleSection("Moon", false);
				skyOnlyControls.Add(moonSection);
				GLToggle moonToggle = null;
				moonToggle = moonSection.AddHeaderToggle(CurrentOptions.MoonEnabled, (s, e) =>
				{
					CurrentOptions.MoonEnabled = moonToggle.Checked;
				});
				form.AddScrub("Moon brightness", (float)CurrentOptions.MoonBrightness, 0f, 5f, 0.05f, "0.00").WithReset((float)defaults.MoonBrightness).OnChanged((s, v) =>
				{
					CurrentOptions.MoonBrightness = v;
				});
				form.AddScrub("Moon light intensity", (float)CurrentOptions.MoonLightIntensity, 0f, 3f, 0.05f, "0.00").WithReset((float)defaults.MoonLightIntensity).OnChanged((s, v) =>
				{
					CurrentOptions.MoonLightIntensity = v;
				});
				form.AddScrub("Moon diameter", (float)CurrentOptions.MoonAngularDiameter, 0.1f, 5f, 0.01f, "0.00°").WithReset((float)defaults.MoonAngularDiameter).OnChanged((s, v) =>
				{
					CurrentOptions.MoonAngularDiameter = v;
				});
				form.AddScrub("Moon phase (0 full, 1 new)", (float)CurrentOptions.MoonPhase, 0f, 1f, 0.01f, "0.00").WithReset((float)defaults.MoonPhase).OnChanged((s, v) =>
				{
					CurrentOptions.MoonPhase = v;
				});

				// Applied once the sections are populated, since the rows only exist now.
				for (int i = 0; i < skyOnlyControls.Count; i++)
				{
					SetControlsEnabled(skyOnlyControls[i], CurrentOptions.RealisticSky);
				}
				form.AddScrub("Moon glow", (float)CurrentOptions.MoonGlow, 0f, 3f, 0.05f, "0.00").WithReset((float)defaults.MoonGlow).OnChanged((s, v) =>
				{
					CurrentOptions.MoonGlow = v;
				});
				form.AddScrub("Moon azimuth offset", (float)CurrentOptions.MoonAzimuthOffset, -180f, 180f, 1f, "0°").WithReset((float)defaults.MoonAzimuthOffset).OnChanged((s, v) =>
				{
					CurrentOptions.MoonAzimuthOffset = v;
				});
				form.AddScrub("Moon elevation offset", (float)CurrentOptions.MoonElevationOffset, -90f, 90f, 1f, "0°").WithReset((float)defaults.MoonElevationOffset).OnChanged((s, v) =>
				{
					CurrentOptions.MoonElevationOffset = v;
				});
			}
		}

		private GLHBoxContainer CreateRow(string name) => GLUI.Row(Renderer, name);

		/// <summary>
		/// Enables or disables a control and everything inside it. A collapsible section keeps
		/// its header live, so it can still be opened and read while its rows are dimmed.
		/// </summary>
		private static void SetControlsEnabled(GLControl control, bool enabled)
		{
			if (control == null)
			{
				return;
			}
			GLCollapsibleSection section = control as GLCollapsibleSection;
			if (section != null)
			{
				// Children[0] is the header; leave the chevron and title interactive, but take
				// its inline enable switch with the rest of the rows.
				if (section.HeaderToggle != null)
				{
					section.HeaderToggle.Enabled = enabled;
				}
				for (int i = 1; i < section.Children.Count; i++)
				{
					SetControlsEnabled(section.Children[i], enabled);
				}
				return;
			}
			control.Enabled = enabled;
			GLContainer container = control as GLContainer;
			if (container != null)
			{
				for (int i = 0; i < container.Children.Count; i++)
				{
					SetControlsEnabled(container.Children[i], enabled);
				}
			}
		}

		/// <summary>
		/// Recreates the post-processing options from the compositor's registered passes, so all
		/// effects stay adjustable from the GL menu without the WinForms options dialog.
		/// </summary>
		private void AddPostFxControls(GLReorderableList tab)
		{
			postFxTab = tab;
			tab.ReorderRequested += (s, e) => MovePostFxPass(e.FromIndex, e.ToIndex);
			Compositor compositor = Renderer.Compositor;
			if (compositor == null || !compositor.Available)
			{
				return;
			}

			// Upscaler and AO are not compositor tunings, but lived in the old options window.
			// Declare the quality dropdown first: the mode dropdown's handler updates it.
			GLDropdown qualityDropdown = null;
			GLHBoxContainer modeRow = CreateRow("Upscaler mode");
			GLDropdown modeDropdown = null;
			modeDropdown = GLMenuControls.AddDropdown(modeRow, Renderer,
				new[] { "Off", "Qualcomm SGSR v1", "AMD FSR 1.0" }, UpscalerUi.IndexOf(CurrentOptions.UpscalerMode), (s, e) =>
				{
					CurrentOptions.UpscalerMode = UpscalerUi.ModeAt(modeDropdown.SelectedIndex);
					CurrentOptions.UpscalerQuality = UpscalerPresets.SnapToMode(CurrentOptions.UpscalerMode, CurrentOptions.UpscalerQuality);
					qualityDropdown.Items.Clear();
					qualityDropdown.Items.AddRange(UpscalerPresets.GetLabels(CurrentOptions.UpscalerMode));
					qualityDropdown.SelectedIndex = System.Math.Max(0, System.Array.IndexOf(UpscalerPresets.GetQualities(CurrentOptions.UpscalerMode), CurrentOptions.UpscalerQuality));
				});
			tab.Children.Add(modeRow);

			GLHBoxContainer qualityRow = CreateRow("Upscaler quality");
			qualityDropdown = GLMenuControls.AddDropdown(qualityRow, Renderer, UpscalerPresets.GetLabels(CurrentOptions.UpscalerMode),
				System.Math.Max(0, System.Array.IndexOf(UpscalerPresets.GetQualities(CurrentOptions.UpscalerMode), CurrentOptions.UpscalerQuality)), (s, e) =>
				{
					UpscalerQuality[] presets = UpscalerPresets.GetQualities(CurrentOptions.UpscalerMode);
					if (qualityDropdown.SelectedIndex >= 0 && qualityDropdown.SelectedIndex < presets.Length)
					{
						CurrentOptions.UpscalerQuality = presets[qualityDropdown.SelectedIndex];
					}
				});
			tab.Children.Add(qualityRow);

			GLHBoxContainer sharpRow = CreateRow("Upscaler sharpness");
			GLMenuControls.AddSlider(sharpRow, Renderer, 0.0, 1.0,
				CurrentOptions.UpscalerMode == UpscalerMode.Sgsr1 ? CurrentOptions.UpscalerSharpnessSgsr : CurrentOptions.UpscalerSharpnessFsr,
				(s, e) =>
				{
					var slider = (GLSlider)s;
					if (CurrentOptions.UpscalerMode == UpscalerMode.Sgsr1)
					{
						CurrentOptions.UpscalerSharpnessSgsr = slider.Value;
					}
					else
					{
						CurrentOptions.UpscalerSharpnessFsr = slider.Value;
					}
				});
			tab.Children.Add(sharpRow);

			GLHBoxContainer denoiseRow = CreateRow("FSR denoiser");
			GLMenuControls.AddToggle(denoiseRow, Renderer, CurrentOptions.UpscalerDenoise, (s, e) => CurrentOptions.UpscalerDenoise = ((GLToggle)s).Checked);
			tab.Children.Add(denoiseRow);

			// AO mode is already the "Method" tuning inside the Ambient Occlusion pass group,
			// so do not duplicate it here (two controls were able to show different values).

			RebuildPostFxPasses();
		}

		/// <summary>Rebuilds the collapsible pass groups from the compositor's current chain order</summary>
		private void RebuildPostFxPasses()
		{
			if (postFxTab == null)
			{
				return;
			}
			postFxTab.CancelDrag();
			// Rebuilding must never flip a pass open or shut, so remember each expanded state.
			foreach (GLCollapsibleGroup existing in postFxGroups)
			{
				expandedPasses[existing.Title] = !existing.Collapsed;
			}
			for (int i = postFxGroups.Count - 1; i >= 0; i--)
			{
				postFxTab.Children.Remove(postFxGroups[i]);
			}
			postFxGroups.Clear();
			Compositor compositor = Renderer.Compositor;
			if (compositor == null || !compositor.Available)
			{
				return;
			}
			for (int i = 0; i < compositor.Passes.Count; i++)
			{
				PostProcessPass pass = compositor.Passes[i];
				var group = new GLCollapsibleGroup(Renderer, pass.DisplayName, Renderer.PassReorderTexture, Renderer.SidebarExpandTexture, Renderer.PassChevronDownTexture)
				{
					Size = new Vector2(300f, GLTheme.RowHeight)
				};

				// The icon is only meaningful when this pass has been changed from its defaults.
				var reset = new GLIconButton(Renderer, Renderer.PassResetTexture)
				{
					Size = new Vector2(GLTheme.IconSize, GLTheme.IconSize),
					IsVisible = pass.IsModified
				};
				reset.OnClick += (s, e) =>
				{
					pass.ResetToDefaults();
					RebuildPostFxPasses();
				};
				group.AddTrailingControl(reset);

				var enable = new GLToggle(Renderer) { Checked = pass.Enabled, Text = "", Size = new Vector2(36f, 20f) };
				enable.ValueChanged += (s, e) =>
				{
					pass.Enabled = enable.Checked;
					if (pass.Enabled) compositor.Enabled = true;
				};
				group.AddTrailingControl(enable);

				IList<PostProcessTuning> tunings = pass.Tunings;
				if (tunings != null)
				{
					foreach (PostProcessTuning tuning in tunings)
					{
						group.AddRow(GLMenuControls.CreateTuningRow(Renderer, tuning, () => reset.IsVisible = pass.IsModified));
					}
				}
				bool wasExpanded;
				if (expandedPasses.TryGetValue(pass.DisplayName, out wasExpanded) && wasExpanded)
				{
					group.SetCollapsed(false);
				}
				postFxGroups.Add(group);
				postFxTab.Children.Add(group);
			}
			postFxTab.PerformLayout();
			RepositionSidebarControls();
		}

		/// <summary>Commits a completed drag: moves the pass to its final slot and refreshes the GL list</summary>
		private void MovePostFxPass(int fromIndex, int toIndex)
		{
			Compositor compositor = Renderer?.Compositor;
			if (compositor == null)
			{
				return;
			}
			if (fromIndex < 0 || fromIndex >= compositor.Passes.Count || toIndex < 0 || toIndex >= compositor.Passes.Count || fromIndex == toIndex)
			{
				return;
			}
			PostProcessPass pass = compositor.Passes[fromIndex];
			compositor.Passes.RemoveAt(fromIndex);
			// toIndex is the slot in the final chain, so it is valid after the removal too.
			compositor.Passes.Insert(toIndex, pass);
			RebuildPostFxPasses();
		}

		/// <summary>Object optimization mode index (None/Low/High), or -1 when unsupported by this host</summary>
		public virtual int ObjectOptimizationIndex { get => -1; set { } }

		/// <summary>FPS limit preset value, or -1 when unsupported by this host</summary>
		public virtual int FPSLimitValue { get => -1; set { } }

		/// <summary>Whether this host has flat-ground reference plane settings (ObjectViewer)</summary>
		public virtual bool SupportsGroundSettings => false;

		/// <summary>Whether the flat ground reference plane is shown</summary>
		public virtual bool GroundVisible { get => false; set { } }

		/// <summary>Height of the ground plane in meters</summary>
		public virtual double GroundHeightValue { get => 0.0; set { } }

		/// <summary>Color of the ground plane</summary>
		public virtual Color24 GroundColorValue { get => new Color24(128, 128, 128); set { } }

		/// <summary>Rebuilds the ground plane after a ground setting changed</summary>
		public virtual void RefreshGround() { }

		/// <summary>Applies a changed sun direction (hosts add route-specific propagation)</summary>
		public virtual void ApplySunDirection()
		{
			double azimuthRad = CurrentOptions.LightAzimuth * System.Math.PI / 180.0;
			double elevationRad = CurrentOptions.LightElevation * System.Math.PI / 180.0;
			Renderer.Lighting.OptionLightPosition = new Vector3(
				(float)(-System.Math.Cos(elevationRad) * System.Math.Sin(azimuthRad)),
				(float)System.Math.Sin(elevationRad),
				(float)(-System.Math.Cos(elevationRad) * System.Math.Cos(azimuthRad)));
		}

		/// <summary>Whether the menu system is initialized</summary>
		public bool IsInitialized = false;

		/// <summary>The key used to go back within the menu stack</summary>
		public Key MenuBackKey;

		/// <summary>Creates a new menu instance</summary>
		protected AbstractMenu(BaseRenderer renderer, BaseOptions currentOptions)
		{
			Renderer = renderer;
			CurrentOptions = currentOptions;
		}

		/// <summary>Initializes the menu system upon first use</summary>
		public abstract void Initialize();

		/// <summary>Resets the menu system to it's initial condition</summary>
		public virtual void Reset()
		{
			CurrMenu = -1;
			Menus = new MenuBase[] { };
		}

		/// <summary>Pushes a menu into the menu stack</summary>
		/// <param name= "type">The type of menu to push</param>
		/// <param name= "data">The index of the menu in the menu stack (If pushing an existing higher level menu)</param>
		/// <param name="replace">Whether we are replacing the selected menu item</param>
		public abstract void PushMenu(MenuType type, int data = 0, bool replace = false);

		/// <summary>Pops the previous menu in the menu stack</summary>
		public void PopMenu()
		{
			if (CurrMenu > 0)           // if more than one menu remaining...
			{
				CurrMenu--;             // ...back to previous menu
				if (CurrMenu > 0 && Menus[CurrMenu] == null)
				{
					// HACK: choose train dialog with not found train, needs special reset to get back to route list correctly
					CurrMenu--;
					Menus[CurrMenu].TopItem = 1;
					Menus[CurrMenu].Selection = -1;
				}
				ComputePosition();
			}
			else
			{                           // if only one menu remaining...
				Reset();
				Renderer.CurrentInterface = InterfaceType.Normal;  // return to simulation
				if (IsSidebarMode)
				{
					SidebarVisible = false;
					startOffset = currentOffset;
					animationElapsed = 0.0;
					isAnimating = true;
				}
			}
		}

		/// <summary>Processes a scroll wheel event</summary>
		/// <param name="Scroll">The delta</param>
		public virtual void ProcessMouseScroll(int Scroll)
		{
			// Controls which opt in to wheel handling take precedence over the menu list
			for (int i = menuControls.Count - 1; i >= 0; i--)
			{
				GLControl control = menuControls[i];
				if (control == null || !control.IsVisible || !control.Enabled || !control.HandlesMouseWheel) continue;
				if (!control.HitTest(lastMouseX, lastMouseY)) continue;
				control.MouseWheel(Scroll);
				return;
			}
			if (Menus.Length == 0)
			{
				return;
			}
			if (CurrMenu >= 0 && Menus[CurrMenu].Type == MenuType.Options && OptionsTabContainer != null && OptionsTabContainer.IsVisible)
			{
				OptionsTabContainer.MouseWheel(Scroll);
				return;
			}
			// Load the current menu
			Menus[CurrMenu].ProcessScroll(Scroll, visibleItems);
		}

		/// <summary>Whether the menu system is configured as a sliding sidebar on the left</summary>
		public bool IsSidebarMode = true;

		/// <summary>Whether the sidebar collapse tab is shown (OpenBVE in-game opens via ESC instead)</summary>
		public virtual bool ShowSidebarToggle => true;

		/// <summary>Whether the resize edge is drawn. Hit-testing and dragging are unaffected.</summary>
		public virtual bool ShowSidebarResizeGrip => true;

		/// <summary>Whether the sidebar is currently open/visible</summary>
		public bool SidebarVisible = false;

		/// <summary>The width of the sidebar as a fraction of screen width</summary>
		public double SidebarWidthRatio = 0.25;

		/// <summary>Gets the current calculated width of the sidebar panel</summary>
		public double SidebarWidth => Renderer.Screen.Width * SidebarWidthRatio;

		public double currentOffset = -99999.0;
		public double animationElapsed = 0.0;
		public double animationDuration = 0.4;
		public double startOffset = 0.0;
		public bool isAnimating = false;

		public bool isScrubbing = false;
		public MenuOption scrubbingOption = null;
		public int lastMouseX = 0;
		public int lastMouseY = 0;

		public Vector4 GetToggleButtonRect()
		{
			double buttonX = IsSidebarMode ? (currentOffset < -90000.0 ? (SidebarVisible ? SidebarWidth : 0) : (currentOffset + SidebarWidth)) : 0;
			double buttonY = Renderer.Screen.Height / 2.0 - 20;
			return new Vector4((float)buttonX, (float)buttonY, 24f, 40f);
		}

		/// <summary>The width (in px) of the grab/hover zone on the sidebar's right edge</summary>
		private const float SidebarResizeZone = 8f;

		/// <summary>Whether the user is currently dragging the sidebar edge to resize it</summary>
		public bool isResizingSidebar = false;

		/// <summary>Whether the mouse is currently hovering the sidebar resize edge (0..1 for highlight fade)</summary>
		public float sidebarResizeHover = 0f;

		/// <summary>Whether the sidebar resize cursor is currently applied (avoids redundant OS cursor updates)</summary>
		private bool sidebarResizeCursorActive = false;

		/// <summary>Shows the horizontal-resize cursor while on the sidebar edge, restoring the default otherwise</summary>
		private void SetSidebarResizeCursor(bool onEdge)
		{
			if (onEdge == sidebarResizeCursorActive) return;
			sidebarResizeCursorActive = onEdge;
			Renderer.SetCursor(onEdge ? AvailableCursors.GetResizeCursor() : OpenTK.MouseCursor.Default);
		}

		/// <summary>The screen X co-ordinate of the sidebar's right edge, or -1 if not currently shown</summary>
		public double SidebarEdgeX => IsSidebarMode && SidebarVisible ? (currentOffset < -90000.0 ? (SidebarVisible ? SidebarWidth : 0) : (currentOffset + SidebarWidth)) : -1;

		/// <summary>The background width of the current menu panel</summary>
		/// <remarks>In sidebar mode the panel ends exactly at the resize edge, so no
		/// border overhang is drawn past the grip line. Classic menus keep the border padding.</remarks>
		public double MenuBackgroundWidth =>
			IsSidebarMode ? menuMax.X - menuMin.X : menuMax.X - menuMin.X + 2.0f * Border.X;

		/// <summary>Tests whether the given point is within the sidebar resize grip</summary>
		private bool IsOnResizeEdge(int x, int y)
		{
			if (!IsSidebarMode || !SidebarVisible) return false;
			double edge = SidebarEdgeX;
			if (edge < 0) return false;
			return x >= edge - SidebarResizeZone && x <= edge + SidebarResizeZone && y >= 0 && y <= Renderer.Screen.Height;
		}

		/// <summary>Processes a mouse up event</summary>

		/// <summary>The current fade amount of the sidebar (0 = fully hidden, 1 = fully shown)</summary>
		public double SidebarFade = 0.0;

		public void UpdateTransition(double TimeElapsed)
		{
			// Advance the pass drag easing every frame, independent of the sidebar transition.
			if (postFxTab != null && postFxTab.IsVisible)
			{
				postFxTab.UpdateAnimation(TimeElapsed);
			}
			if (!IsSidebarMode) return;

			double target = SidebarVisible ? 0 : -SidebarWidth;
			if (currentOffset < -90000.0)
			{
				currentOffset = target;
				startOffset = target;
				isAnimating = false;
			}

			if (isAnimating)
			{
				animationElapsed += TimeElapsed;
				double x = System.Math.Min(animationElapsed / animationDuration, 1.0);
				double progress = 1.0 - System.Math.Pow(1.0 - x, 3.0); // easeOutCubic
				currentOffset = startOffset + (target - startOffset) * progress;
				// Fade follows the same eased progress so the colour transition is smooth
				SidebarFade = SidebarVisible ? progress : 1.0 - progress;

				if (x >= 1.0)
				{
					currentOffset = target;
					SidebarFade = SidebarVisible ? 1.0 : 0.0;
					isAnimating = false;
					if (!SidebarVisible)
					{
						Reset();
					}
				}
			}
			else
			{
				currentOffset = target;
				SidebarFade = SidebarVisible ? 1.0 : 0.0;
			}

			menuMin.X = currentOffset;
			menuMax.X = menuMin.X + SidebarWidth;

			RepositionSidebarControls();
		}

		public virtual void RepositionSidebarControls()
		{
			if (OptionsTabContainer != null)
			{
				// Back chevron only when another menu sits below the options panel
				OptionsTabContainer.ShowBackButton = CurrMenu > 0;
				OptionsTabContainer.Location = new Vector2((float)menuMin.X + 8f, 16f);
				float panelWidth = (float)SidebarWidth - 16f;
				OptionsTabContainer.Size = new Vector2(panelWidth, (float)Renderer.Screen.Height - 32f);
				// Inner width available to a row after the scroll container's padding and scrollbar
				float innerWidth = panelWidth - 16f - 8f;

				// Row height follows the current UI font so labels and controls never clip.
				float rowHeight = Renderer.Fonts.NormalFont.FontSize + 10f;
				foreach (var tab in OptionsTabContainer.TabContents)
				{
					if (tab is GLContainer container)
					{
						// Fixed two-column layout for this tab, including rows nested in
						// collapsible groups, so every control starts on the same column.
						GLMenuControls.AlignRows(container, innerWidth, rowHeight);
					}
				}
			}
		}

		/// <summary>Processes a mouse move event</summary>
		/// <param name="x">The screen-relative x coordinate of the move event</param>
		/// <param name="y">The screen-relative y coordinate of the move event</param>
		public virtual bool ProcessMouseMove(int x, int y)
		{
			return true;
		}

		/// <summary>Toggles the sidebar open/closed, mirroring the on-screen toggle button</summary>
		public void ToggleSidebar()
		{
			if (!IsSidebarMode) return;
			SidebarVisible = !SidebarVisible;
			startOffset = currentOffset;
			animationElapsed = 0.0;
			isAnimating = true;
			if (SidebarVisible)
			{
				if (CurrMenu == -1)
				{
					PushMenu(MenuType.Options);
				}
				else
				{
					Renderer.CurrentInterface = InterfaceType.Menu;
				}
			}
			else
			{
				Renderer.CurrentInterface = InterfaceType.Normal;
				SetSidebarResizeCursor(false);
			}
			ComputePosition();
		}

		/// <summary>Hook for host-specific controls that share input with the options panel (e.g. sidebar buttons).</summary>
		protected virtual void ProcessSidebarInput(int x, int y, bool press) { }

		/// <summary>Processes a mouse down event</summary>
		/// <param name="x">The screen-relative x coordinate of the down event</param>
		/// <param name="y">The screen-relative y coordinate of the down event</param>
		public void ProcessMouseDown(int x, int y)
		{
			if (IsSidebarMode)
			{
				if (IsOnResizeEdge(x, y))
				{
					isResizingSidebar = true;
					return;
				}
				if (ShowSidebarToggle)
				{
					Vector4 rect = GetToggleButtonRect();
					if (x >= rect.X && x <= rect.X + rect.Z && y >= rect.Y && y <= rect.Y + rect.W)
					{
						ToggleSidebar();
						return;
					}
				}
			}
			if (GLControl.FocusedControl is GLNumericUpDown focusedNumber && !focusedNumber.HitTest(x, y))
			{
				// Clicking away from a numeric field commits the value and releases keyboard focus
				focusedNumber.CommitEdit();
			}
			if (GLControl.FocusedControl is GLScrubControl focusedScrub && !focusedScrub.HitTest(x, y))
			{
				focusedScrub.CommitEdit();
			}
			if (CurrMenu >= 0 && Menus.Length > 0 && Menus[CurrMenu].Type == MenuType.Options)
			{
				ProcessSidebarInput(x, y, true);
				if (OptionsTabContainer != null && OptionsTabContainer.IsVisible)
				{
					OptionsTabContainer.MouseDown(x, y);
					return;
				}
			}
			if (CurrMenu >= 0 && Menus.Length > 0)
			{
				var menu = Menus[CurrMenu];
				if (menu.Selection >= 0 && menu.Selection < menu.Items.Length)
				{
					var entry = menu.Items[menu.Selection];
					if (entry is MenuOption opt && (opt.Type == OptionType.ViewingDistance || opt.Type == OptionType.NearClip))
					{
						isScrubbing = true;
						scrubbingOption = opt;
						lastMouseX = x;
					}
				}
			}

			for (int i = 0; i < menuControls.Count; i++)
			{
				if (menuControls[i].IsVisible)
				{
					menuControls[i].MouseDown(x, y);
				}
			}
			if (ProcessMouseMove(x, y))
			{
				if (Menus[CurrMenu].Selection == Menus[CurrMenu].TopItem + visibleItems)
				{
					ProcessCommand(Translations.Command.MenuDown, 0);
					return;
				}
				if (Menus[CurrMenu].Selection == Menus[CurrMenu].TopItem - 1)
				{
					ProcessCommand(Translations.Command.MenuUp, 0);
					return;
				}
				// If scrubbing, do not trigger entry actions
				if (!isScrubbing)
				{
					ProcessCommand(Translations.Command.MenuEnter, 0);
				}
			}
		}

		/// <summary>Processes a mouse up event</summary>
		/// <summary>Handles hover highlighting and edge-drag resizing of the sidebar. Returns true if the event was consumed.</summary>
		/// <param name="x">The screen-relative x coordinate</param>
		/// <param name="y">The screen-relative y coordinate</param>
		public bool HandleSidebarResizeMove(int x, int y)
		{
			if (!IsSidebarMode || !SidebarVisible)
			{
				sidebarResizeHover = 0f;
				SetSidebarResizeCursor(false);
				return false;
			}
			if (isResizingSidebar)
			{
				double ratio = (double)x / Renderer.Screen.Width;
				// Keep at least 280px so the tab bar and rows never collapse into ellipsis
				double minRatio = 280.0 / System.Math.Max(1, Renderer.Screen.Width);
				SidebarWidthRatio = System.Math.Max(System.Math.Min(minRatio, 0.5), System.Math.Min(ratio, 0.5));
				ComputePosition();
				SetSidebarResizeCursor(true);
				return true;
			}
			bool onEdge = IsOnResizeEdge(x, y);
			sidebarResizeHover = onEdge ? 1f : 0f;
			SetSidebarResizeCursor(onEdge);
			return false;
		}

		/// <summary>Draws the sidebar resize grip / highlight on the right edge</summary>
		public void DrawSidebarResizeGrip()
		{
			if (!IsSidebarMode || !SidebarVisible || !ShowSidebarResizeGrip) return;
			// Use the same edge as the hit-test and toggle button, so the grip
			// stays under the mouse while dragging / animating
			double edge = SidebarEdgeX;
			if (edge < 0) return;
			float fade = (float)System.Math.Max(SidebarFade, 0.001);
			float baseAlpha = 0.5f * fade;
			float alpha = (0.5f + 0.5f * sidebarResizeHover) * fade;
			float screenHeight = (float)Renderer.Screen.Height;
			// Leave a clean gap where the toggle tab sits, so it reads as a handle plugged into the edge
			// (no gap when the toggle tab is hidden)
			float gapTop = 0f;
			float gapBottom = 0f;
			if (ShowSidebarToggle)
			{
				Vector4 tab = GetToggleButtonRect();
				gapTop = (float)System.Math.Max(0.0, tab.Y);
				gapBottom = (float)System.Math.Min((double)screenHeight, tab.Y + tab.W);
			}
			float upperHeight = gapTop;
			float lowerHeight = screenHeight - gapBottom;
			// Always-visible grip line so the user knows the edge is draggable
			Renderer.Rectangle.Draw(null, new Vector2((float)(edge - 1), 0f), new Vector2(2f, upperHeight), new Color128(GLTheme.Accent.R, GLTheme.Accent.G, GLTheme.Accent.B, baseAlpha));
			Renderer.Rectangle.Draw(null, new Vector2((float)(edge - 1), gapBottom), new Vector2(2f, lowerHeight), new Color128(GLTheme.Accent.R, GLTheme.Accent.G, GLTheme.Accent.B, baseAlpha));
			if (sidebarResizeHover > 0f)
			{
				Renderer.Rectangle.Draw(null, new Vector2((float)(edge - 3), 0f), new Vector2(6f, upperHeight), new Color128(GLTheme.Accent.R, GLTheme.Accent.G, GLTheme.Accent.B, 0.4f * alpha));
				Renderer.Rectangle.Draw(null, new Vector2((float)(edge - 3), gapBottom), new Vector2(6f, lowerHeight), new Color128(GLTheme.Accent.R, GLTheme.Accent.G, GLTheme.Accent.B, 0.4f * alpha));
				Renderer.Rectangle.Draw(null, new Vector2((float)edge - 0.5f, 0f), new Vector2(1.5f, upperHeight), new Color128(GLTheme.Accent.R, GLTheme.Accent.G, GLTheme.Accent.B, alpha));
				Renderer.Rectangle.Draw(null, new Vector2((float)edge - 0.5f, gapBottom), new Vector2(1.5f, lowerHeight), new Color128(GLTheme.Accent.R, GLTheme.Accent.G, GLTheme.Accent.B, alpha));
			}
		}

		public void ProcessMouseUp(int x, int y)
		{
			isScrubbing = false;
			scrubbingOption = null;
			isResizingSidebar = false;
			SetSidebarResizeCursor(IsOnResizeEdge(x, y));
			if (CurrMenu >= 0 && Menus.Length > 0 && Menus[CurrMenu].Type == MenuType.Options)
			{
				ProcessSidebarInput(x, y, false);
				if (OptionsTabContainer != null && OptionsTabContainer.IsVisible)
				{
					OptionsTabContainer.MouseUp(x, y);
					return;
				}
			}
			for (int i = 0; i < menuControls.Count; i++)
			{
				if (menuControls[i].IsVisible)
				{
					menuControls[i].MouseUp(x, y);
				}
			}
		}

		/// <summary>Processes a user command for the current menu</summary>
		/// <param name="cmd">The command to apply to the current menu</param>
		/// <param name="timeElapsed">The time elapsed since previous frame</param>
		public virtual void ProcessCommand(Translations.Command cmd, double timeElapsed)
		{

		}

		/// <summary>Processes a file drop event</summary>
		public virtual void DragFile(object sender, OpenTK.Input.FileDropEventArgs e)
		{

		}

		/// <summary>Computes the position in the screen of the current menu.</summary>
		/// <remarks>Also sets the menu size</remarks>
		public void ComputePosition()
		{
			if (CurrMenu < 0 || CurrMenu >= Menus.Length)
				return;

			MenuBase menu = Menus[CurrMenu];
			if (OptionsTabContainer != null)
			{
				OptionsTabContainer.IsVisible = (menu.Type == MenuType.Options);
			}
			for (int i = 0; i < menu.Items.Length; i++)
			{
				/*
				 * HACK: This is a property method, and is also used to
				 * reset the timer and display string back to the starting values
				 */
				if (menu.Items[i] != null)
				{
					menu.Items[i].DisplayLength = menu.Items[i].DisplayLength;
				}
			}

			if (IsSidebarMode)
			{
				menu.Align = TextAlignment.TopLeft;
				menu.Width = SidebarWidth - 2.0 * Border.X;
				menu.ItemWidth = menu.Width;

				menuMin.X = SidebarVisible ? 0 : -SidebarWidth;
				menuMax.X = menuMin.X + SidebarWidth;
				menuMin.Y = 0;
				menuMax.Y = Renderer.Screen.Height;
				topItemY = Border.Y;
				visibleItems = (int)(Renderer.Screen.Height - Border.Y * 2) / LineHeight;

				RepositionSidebarControls();
			}
			else
			{
				// HORIZONTAL PLACEMENT
				switch (menu.Align)
				{
					case TextAlignment.TopLeft:
						// Left aligned
						menuMin.X = 0;
						break;
					default:
						// Centered in window
						menuMin.X = (Renderer.Screen.Width - menu.Width) / 2;     // menu left edge (border excluded)	
						break;
				}

				menuMax.X = menuMin.X + menu.Width;               // menu right edge (border excluded)
																  // VERTICAL PLACEMENT: centre the menu in the main window
				menuMin.Y = (Renderer.Screen.Height - menu.Height) / 2;       // menu top edge (border excluded)
				menuMax.Y = menuMin.Y + menu.Height;              // menu bottom edge (border excluded)
				topItemY = menuMin.Y;                                // top edge of top item
																	 // assume all items fit in the screen
				visibleItems = menu.Items.Length;

				// if there are more items than can fit in the screen height,
				// (there should be at least room for the menu top border)
				if (menuMin.Y < Border.Y)
				{
					// the number of lines which fit in the screen
					int numOfLines = (int)(Renderer.Screen.Height - Border.Y * 2) / LineHeight;
					visibleItems = numOfLines - 2;                  // at least an empty line at the top and at the bottom
																	// split the menu in chunks of 'visibleItems' items
																	// and display the chunk which contains the currently selected item
					menu.TopItem = menu.Selection - (menu.Selection % visibleItems);
					visibleItems = menu.Items.Length - menu.TopItem < visibleItems ?    // in the last chunk,
						menu.Items.Length - menu.TopItem : visibleItems;                // display remaining items only
					menuMin.Y = (Renderer.Screen.Height - numOfLines * LineHeight) / 2.0;
					menuMax.Y = menuMin.Y + numOfLines * LineHeight;
					// first menu item is drawn on second line (first line is empty
					// on first screen and contains an ellipsis on following screens
					topItemY = menuMin.Y + LineHeight;
				}
			}
		}

		public void DrawSidebarToggleButton(double RealTimeElapsed)
		{
			if (!IsSidebarMode || !ShowSidebarToggle) return;
			Vector4 rect = GetToggleButtonRect();
			Renderer.Rectangle.DrawRoundedCorners(null, new Vector2(rect.X, rect.Y), new Vector2(rect.Z, rect.W), 8f, new Vector4(0.0, 1.0, 1.0, 0.0), backgroundColor);
			var icon = SidebarVisible ? Renderer.SidebarCollapseTexture : Renderer.SidebarExpandTexture;
			if (icon != null)
			{
				// 16px icon centered in the 24x40 tab; fall back to a text glyph if the asset is missing
				Renderer.Rectangle.Draw(icon, new Vector2(rect.X + 4.0, rect.Y + 12.0), new Vector2(16.0, 16.0), Color128.White);
				return;
			}
			string arrow = SidebarVisible ? "<" : ">";
			if (MenuFont == null)
			{
				MenuFont = Renderer.Fonts.NormalFont;
			}
			Renderer.OpenGlString.Draw(MenuFont, arrow, new Vector2(rect.X + 8, rect.Y + 10), TextAlignment.TopLeft, ColourNormal, false);
		}

		public MenuEntry[] CreateOptionsEntries(HostApplication host)
		{
			List<MenuEntry> items = new List<MenuEntry>();
			items.Add(new MenuCaption(this, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "panel", "options" })));
			
			items.Add(new MenuOption(this, OptionType.ScreenResolution, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "options", "resolution" }), Renderer.Screen.AvailableResolutions.ToArray()));
			items.Add(new MenuOption(this, OptionType.FullScreen, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "options", "display_mode_fullscreen" }), new[] { "true", "false" }));
			
			items.Add(new MenuOption(this, OptionType.Interpolation, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "options", "quality_interpolation" }), new[]
			{
				Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"options","quality_interpolation_mode_nearest"}),
				Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"options","quality_interpolation_mode_bilinear"}),
				Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"options","quality_interpolation_mode_nearestmipmap"}),
				Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"options","quality_interpolation_mode_bilinearmipmap"}),
				Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"options","quality_interpolation_mode_trilinearmipmap"}),
				Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"options","quality_interpolation_mode_anisotropic"})
			}));
			
			items.Add(new MenuOption(this, OptionType.AnisotropicLevel, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "options", "quality_interpolation_anisotropic_level" }), new[] { "0", "2", "4", "8", "16" }));
			items.Add(new MenuOption(this, OptionType.AntialiasingLevel, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "options", "quality_interpolation_antialiasing_level" }), new[] { "0", "2", "4", "8", "16" }));
			
			items.Add(new MenuOption(this, OptionType.TransparencyQuality, "Transparency Quality", new[] { "Sharp", "Intermediate", "Smooth" }));
			
			items.Add(new MenuOption(this, OptionType.ViewingDistance, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "options", "quality_distance_viewingdistance" }), new[] { "400", "600", "800", "1000", "1500", "2000" }));
			items.Add(new MenuOption(this, OptionType.NearClip, "Near clip", new[] { "0.001", "0.01", "0.05", "0.1", "0.2", "0.5" }));

			// Spatial upscaler and ambient occlusion (preserved from the GLNext branch).
			items.Add(new MenuOption(this, OptionType.Upscaler, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "options", "upscaler_mode" }), new[] { "Off", "Qualcomm SGSR v1", "AMD FSR 1.0" }));
			items.Add(new MenuOption(this, OptionType.UpscalerQuality, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "options", "upscaler_quality" }), UpscalerPresets.GetLabels(Renderer.currentOptions.UpscalerMode)));
			items.Add(new MenuOption(this, OptionType.UpscalerSharpness, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "options", "upscaler_sharpness" }), new[] { "0", "0.2", "0.4", "0.6", "0.8", "1" }));
			items.Add(new MenuOption(this, OptionType.UpscalerDenoise, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "options", "upscaler_denoise" }), new[] { "true", "false" }));
			items.Add(new MenuOption(this, OptionType.AmbientOcclusion, "Ambient Occlusion", new[] { "Off", "GTAO", "VBAO" }));

			if (host == HostApplication.OpenBve)
			{
				items.Add(new MenuOption(this, OptionType.UIScaleFactor, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "options", "ui_scalefactor" }), new[] { "1x", "2x", "3x", "4x", "5x", "6x" }));
				items.Add(new MenuOption(this, OptionType.NumberOfSounds, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "options", "misc_sound_number" }), new[] { "16", "32", "64", "128"}));
				items.Add(new MenuOption(this, OptionType.ShadowQuality, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "options", "shadows_resolution" }), new[]
				{
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"options","shadows_resolution_off"}),
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"options","shadows_resolution_low"}),
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"options","shadows_resolution_medium"}),
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"options","shadows_resolution_high"}),
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"options","shadows_resolution_ultra"})
				}));
				items.Add(new MenuOption(this, OptionType.ShadowFilterCascades, "Per-cascade culling", new[] { "true", "false" }));
			}

			items.Add(new MenuOption(this, OptionType.NewXParser, "Use New X Parser", new[] { "Original", "NewXParser", "Assimp" }));
			items.Add(new MenuOption(this, OptionType.NewObjParser, "Use New Obj Parser", new[] { "Original", "Assimp" }));

			if (host == HostApplication.ObjectViewer)
			{
				items.Add(new MenuOption(this, OptionType.AutoReloadObjects, "Automatically Reload Objects", new[] { "true", "false" }));
			}
			
			if (host == HostApplication.RouteViewer)
			{
				items.Add(new MenuOption(this, OptionType.ShowLogo, "Show Logo", new[] { "true", "false" }));
				items.Add(new MenuOption(this, OptionType.ShowBackgrounds, "Show Backgrounds", new[] { "true", "false" }));
				items.Add(new MenuOption(this, OptionType.ShowProgressBar, "Show Progress Bar", new[] { "true", "false" }));
			}

			items.Add(new MenuCommand(this, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "menu", "back" }), MenuTag.MenuBack, 0));
			return items.ToArray();
		}

		/// <summary>Called when a menu option changes</summary>
		/// <param name="type">The option type that changed</param>
		public virtual void OnOptionChanged(OptionType type)
		{
		}

		/// <summary>Processes raw key down events for numeric option entry</summary>
		/// <param name="key">The keyboard key pressed</param>
		public virtual void ProcessKeyDown(OpenTK.Input.Key key)
		{
			if (GLControl.FocusedControl != null && GLControl.FocusedControl.IsVisible)
			{
				GLControl.FocusedControl.KeyDown(key);
				return;
			}
			if (CurrMenu >= 0 && Menus.Length > 0 && Menus[CurrMenu].Type == MenuType.Options && ProcessOptionsKey(key))
			{
				return;
			}
			if (CurrMenu < 0 || Menus.Length == 0) return;
			var menu = Menus[CurrMenu];
			if (menu.Selection >= 0 && menu.Selection < menu.Items.Length)
			{
				var selectedEntry = menu.Items[menu.Selection];
				if (selectedEntry is MenuOption opt)
				{
					opt.ProcessKeyDown(key);
				}
			}
		}

		/// <summary>Draws the current menu</summary>
		/// <param name="RealTimeElapsed">The real time elapsed since the last draw call</param>
		/// <remarks>Note that the real time elapsed may be different to the game time elapsed</remarks>
		public abstract void Draw(double RealTimeElapsed);
	}
}
