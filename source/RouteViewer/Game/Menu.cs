using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using LibRender2.Menu;
using LibRender2.Overlays;
using LibRender2.Primitives;
using LibRender2.Screens;
using OpenBveApi;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Input;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Routes;
using OpenBveApi.Textures;
using RouteManager2;
using Path = OpenBveApi.Path;

namespace RouteViewer
{
	public sealed partial class GameMenu : AbstractMenu
	{
		private static string SearchDirectory;
		private static string currentFile;
		private static RouteState RoutefileState;
		private static BackgroundWorker routeWorkerThread;
		private static Textbox routeDescriptionBox;
		private static Picturebox routePictureBox = new Picturebox(Program.Renderer);
		private static GLSidebarPanel sidebarPanel;
		private static Encoding RouteEncoding;
		private static GLScrollContainer railPathsContent;
		private static readonly List<GLHBoxContainer> railPathRows = new List<GLHBoxContainer>();
		private static bool railPathsMode;

		/// <summary>Whether the rail-path sidebar is currently supplying the sidebar content.</summary>
		public bool IsRailPathsMode => railPathsMode;

		/// <summary>Returns the current menu instance (If applicable)</summary>
		public static GameMenu Instance;

		internal GameMenu() : base(Program.Renderer, Interface.CurrentOptions)
		{
		}

		/// <summary>RouteViewer toggles the sidebar with the hide button or F8/O; no edge tab.</summary>
		public override bool ShowSidebarToggle => false;

		/// <summary>The edge stays draggable, but is not highlighted with a visible grip line.</summary>
		public override bool ShowSidebarResizeGrip => false;

		public override void OnOptionChanged(OptionType type)
		{
			if (type == OptionType.ViewingDistance)
			{
				if (Program.CurrentRoute != null && Program.CurrentRoute.CurrentBackground != null)
				{
					Program.CurrentRoute.CurrentBackground.BackgroundImageDistance = Interface.CurrentOptions.ViewingDistance;
				}
				Program.Renderer.UpdateViewingDistances(Interface.CurrentOptions.ViewingDistance);
			}
		}

		public override int ObjectOptimizationIndex
		{
			get => (int)Interface.CurrentOptions.ObjectOptimizationMode;
			set => Interface.CurrentOptions.ObjectOptimizationMode = (ObjectOptimizationMode)value;
		}

		public override int FPSLimitValue
		{
			get => Interface.CurrentOptions.FPSLimit;
			set => Interface.CurrentOptions.FPSLimit = value;
		}

		public override void ApplySunDirection()
		{
			base.ApplySunDirection();
			// RouteViewer recomputes lighting every frame from the route definitions,
			// so propagate the manual sun there too or the next frame overwrites it
			try
			{
				Vector3 pos = Renderer.Lighting.OptionLightPosition;
				if (Program.CurrentRoute != null)
				{
					if (Program.CurrentRoute.LightDefinitions != null)
					{
						for (int i = 0; i < Program.CurrentRoute.LightDefinitions.Length; i++)
						{
							Program.CurrentRoute.LightDefinitions[i].LightPosition = pos;
						}
					}
					if (Program.CurrentRoute.Atmosphere != null)
					{
						Program.CurrentRoute.Atmosphere.LightPosition = pos;
					}
				}
			}
			catch
			{
				// Best-effort
			}
		}

		public override void Initialize()
		{
			routePictureBox = new Picturebox(Renderer);
			routeDescriptionBox = new Textbox(Renderer, Renderer.Fonts.NormalFont, Color128.White, Color128.Black);
			Reset();
			// choose the text font size according to screen height
			// the boundaries follow approximately the progression
			// of font sizes defined in Graphics/Fonts.cs
			if (Renderer.Screen.Height <= 512) MenuFont = Renderer.Fonts.SmallFont;
			else if (Renderer.Screen.Height <= 680) MenuFont = Renderer.Fonts.NormalFont;
			else if (Renderer.Screen.Height <= 890) MenuFont = Renderer.Fonts.LargeFont;
			else if (Renderer.Screen.Height <= 1150) MenuFont = Renderer.Fonts.VeryLargeFont;
			else MenuFont = Renderer.Fonts.EvenLargerFont;

			LineHeight = (int)(MenuFont.FontSize * LineSpacing);
			MenuBackKey = Key.Escape; // fixed in viewers
			int quarterWidth = (int)(Renderer.Screen.Width / 4.0);
			int quarterHeight = (int)(Renderer.Screen.Height / 4.0);
			int descriptionLoc = Renderer.Screen.Width - quarterWidth - quarterWidth / 2;
			int descriptionWidth = quarterWidth + quarterWidth / 2;
			int descriptionHeight = descriptionWidth;
			if (descriptionHeight + quarterWidth > Renderer.Screen.Height - 50)
			{
				descriptionHeight = Renderer.Screen.Height - quarterWidth - 50;
			}
			routeDescriptionBox.Location = new Vector2(descriptionLoc, quarterWidth);
			routeDescriptionBox.Size = new Vector2(descriptionWidth, descriptionHeight);
			int imageLoc = Renderer.Screen.Width - quarterWidth - quarterWidth / 4;
			routePictureBox.Location = new Vector2(imageLoc, 0);
			routePictureBox.Size = new Vector2(quarterWidth, quarterWidth);
			routePictureBox.BackgroundColor = Color128.White;
			SearchDirectory = Interface.CurrentOptions.RouteSearchDirectory;
			
			menuControls.Add(routePictureBox);
			menuControls.Add(routeDescriptionBox);
			sidebarPanel = GLUI.SidebarPanel(Program.Renderer, GLSidebarPanelOptions.RouteViewer);
			sidebarPanel.HideClicked += (sender, e) =>
			{
				// The hide button closes whichever sidebar is showing; don't leave rail-path
				// mode flagged on behind a hidden panel.
				ExitRailPathsMode();
				ToggleSidebar();
			};
			// Input for this panel is routed through ProcessSidebarInput. Adding it to
			// menuControls as well would dispatch each click twice and toggle pickers shut.
			InitializeOptionsTabContainer(HostApplication.RouteViewer);
			if (OptionsTabContainer != null)
			{
				// RouteViewer always uses the sidebar's tab bar. The host container only
				// holds the tab contents, so its own header must never be drawn.
				OptionsTabContainer.ShowTabHeader = false;
				string[] titles = new string[OptionsTabContainer.TabTitles.Count];
				OptionsTabContainer.TabTitles.CopyTo(titles);
				sidebarPanel.SetTabs(titles);
				sidebarPanel.TabChanged += (sender, index) => OptionsTabContainer.SelectTab(index);
			}
			IsInitialized = true;
		}

		/// <summary>Builds the rail-path settings from reusable GLUI rows and controls.</summary>
		private void BuildRailPathsContent()
		{
			if (railPathsContent == null)
			{
				railPathsContent = new GLScrollContainer(Renderer)
				{
					Spacing = 6f,
					Padding = 8f,
					ZebraStriping = true,
					StripeStartIndex = 3 // first data row (after the two buttons and the header)
				};
			}
			railPathsContent.Children.Clear();
			railPathRows.Clear();

			GLHBoxContainer renderRow = GLUI.Row(Renderer, "Render Paths");
			GLToggle renderToggle = GLUI.Toggle(Renderer, Program.Renderer.OptionPaths);
			renderToggle.ValueChanged += (sender, e) => Program.Renderer.OptionPaths = renderToggle.Checked;
			renderRow.Children.Add(renderToggle);
			railPathsContent.Children.Add(renderRow);

			GLHBoxContainer buttonsRow = GLUI.Row(Renderer, "All Paths");
			buttonsRow.Children.Add(GLUI.Button(Renderer, "Select All", (sender, e) => SetAllRailPaths(true)));
			buttonsRow.Children.Add(GLUI.Button(Renderer, "Select None", (sender, e) => SetAllRailPaths(false)));
			railPathsContent.Children.Add(buttonsRow);

			GLHBoxContainer header = GLUI.Row(Renderer, 6f);
			header.Children.Add(GLUI.Label(Renderer, "Rail Index"));
			header.Children.Add(GLUI.Label(Renderer, "Description"));
			header.Children.Add(GLUI.Label(Renderer, "Color"));
			header.Children.Add(GLUI.Label(Renderer, "Display"));
			foreach (GLControl control in header.Children)
			{
				if (control is GLLabel label) label.Font = Renderer.Fonts.SmallFont;
			}
			railPathRows.Add(header);
			railPathsContent.Children.Add(header);

			if (Program.CurrentRoute == null || Program.Renderer.trackColors == null) return;
			foreach (KeyValuePair<int, RailPath> pair in Program.Renderer.trackColors.OrderBy(p => p.Key))
			{
				RailPath path = pair.Value;
				if (path == null) continue;
				int key = pair.Key;

				GLHBoxContainer row = GLUI.Row(Renderer, 6f);
				GLLabel name = GLUI.Label(Renderer, "Rail " + key);
				GLTextField description = GLUI.TextField(Renderer, path.Description ?? string.Empty, 130f);
				description.OnTextChanged += (sender, e) => path.Description = description.Text;
				GLColorPicker picker = new GLColorPicker(Renderer)
				{
					Size = new Vector2(90f, 24f),
					Palette = ColorPalettes.Windows256ColorPalette
				};
				picker.SetColor(path.Color);
				picker.SelectionChanged += (sender, e) => path.Color = picker.SelectedColor;
				// Bare switch: the column header already labels this column
				GLToggle show = new GLToggle(Renderer) { Checked = path.Display, Text = string.Empty, Size = new Vector2(44f, 24f) };
				show.ValueChanged += (sender, e) => path.Display = show.Checked;

				row.Children.Add(name);
				row.Children.Add(description);
				row.Children.Add(picker);
				row.Children.Add(show);
				railPathRows.Add(row);
				railPathsContent.Children.Add(row);
			}
		}

		private static void SetAllRailPaths(bool display)
		{
			if (Program.Renderer.trackColors != null)
			{
				foreach (RailPath path in Program.Renderer.trackColors.Values)
				{
					if (path != null) path.Display = display;
				}
			}
			foreach (GLHBoxContainer row in railPathRows)
			{
				if (row.Children.Count > 3 && row.Children[3] is GLToggle toggle)
				{
					toggle.Checked = display;
				}
			}
		}

		private static void LayoutRailPathRows(float innerWidth, float rowHeight)
		{
			foreach (GLControl child in railPathsContent.Children)
			{
				if (!(child is GLHBoxContainer row)) continue;
				row.Size = new Vector2(innerWidth, rowHeight);
				if (railPathRows.Contains(row))
				{
					float usable = (float)System.Math.Max(0.0, innerWidth - row.Spacing * 3f);
					float[] weights = { 0.15f, 0.42f, 0.26f, 0.17f };
					for (int i = 0; i < row.Children.Count && i < weights.Length; i++)
					{
						row.Children[i].Size = new Vector2((float)System.Math.Max(10.0, usable * weights[i]), rowHeight);
					}
				}
				else if (row.Children.Count == 2)
				{
					float usable = (float)System.Math.Max(0.0, innerWidth - row.Spacing);
					row.Children[0].Size = new Vector2(usable * 0.35f, rowHeight);
					row.Children[1].Size = new Vector2(usable * 0.65f, rowHeight);
				}
				else
				{
					float usable = (float)System.Math.Max(0.0, innerWidth - row.Spacing * (row.Children.Count - 1));
					float width = (float)(usable / System.Math.Max(1, row.Children.Count));
					foreach (GLControl control in row.Children) control.Size = new Vector2(width, rowHeight);
				}
			}
		}

		/// <summary>Opens the rail-path sidebar, replacing an open options sidebar.</summary>
		public void ShowRailPaths()
		{
			if (!IsInitialized) Initialize();
			if (!IsSidebarMode) return;
			if (railPathsMode && SidebarVisible)
			{
				ExitRailPathsMode();
				ToggleSidebar();
				return;
			}
			if (Program.CurrentRoute == null || Program.Renderer.trackColors == null) return;
			BuildRailPathsContent();
			railPathsMode = true;
			if (sidebarPanel != null) sidebarPanel.ShowTabBar = false;
			if (CurrMenu < 0)
			{
				PushMenu(MenuType.Options);
			}
			else if (Menus[CurrMenu] == null || Menus[CurrMenu].Type != MenuType.Options)
			{
				PushMenu(MenuType.Options, replace: true);
			}
			if (!SidebarVisible) ToggleSidebar();
			ComputePosition();
			if (OptionsTabContainer != null) OptionsTabContainer.IsVisible = false;
			RepositionSidebarControls();
		}

		/// <summary>Toggles the rail-path sidebar with a single, state-independent entry point.</summary>
		public void ToggleRailPaths()
		{
			if (!IsInitialized) Initialize();
			if (!IsSidebarMode) return;
			if (railPathsMode)
			{
				ExitRailPathsMode();
				if (SidebarVisible) ToggleSidebar();
				return;
			}
			ShowRailPaths();
		}

		/// <summary>Restores the options sidebar contents without changing its visibility.</summary>
		public void ExitRailPathsMode()
		{
			if (!railPathsMode) return;
			railPathsMode = false;
			if (OptionsTabContainer != null)
			{
				OptionsTabContainer.IsVisible = CurrMenu >= 0 && Menus[CurrMenu] != null && Menus[CurrMenu].Type == MenuType.Options;
			}
			if (sidebarPanel != null) sidebarPanel.ShowTabBar = true;
			RepositionSidebarControls();
		}

		public override void RepositionSidebarControls()
		{
			if (!IsInitialized) return;
			base.RepositionSidebarControls();
			double startX = menuMin.X;
			double size = SidebarWidth - 32;
			routePictureBox.Location = new Vector2(startX + 16, Renderer.Screen.Height - size - 150);
			routePictureBox.Size = new Vector2(size, size);
			routeDescriptionBox.Location = new Vector2(startX + 16, Renderer.Screen.Height - 140);
			routeDescriptionBox.Size = new Vector2(size, 120);
			if (sidebarPanel != null)
			{
				bool options = CurrMenu >= 0 && CurrMenu < Menus.Length && Menus[CurrMenu] != null && Menus[CurrMenu].Type == MenuType.Options;
				float backRow = 0f;
				if (OptionsTabContainer != null)
				{
					if (railPathsMode) OptionsTabContainer.IsVisible = false;
					// The sidebar draws the tab bar, so the host only needs to reserve room for
					// its hide row, gap and tab row above the content area.
					backRow = OptionsTabContainer.ShowBackButton ? OptionsTabContainer.BackRowHeight + OptionsTabContainer.BackGap : 0f;
					sidebarPanel.ContentTopOffset = options && !railPathsMode ? backRow : 0f;
					if (!options) OptionsTabContainer.TabHeaderHeight = 30f;
				}
				if (options && OptionsTabContainer != null)
				{
					// Options draws its own tab strip and controls; match its bounds exactly so
					// the themed panel sits behind them instead of leaving edges uncovered.
					sidebarPanel.Location = OptionsTabContainer.Location;
					sidebarPanel.Size = OptionsTabContainer.Size;
					if (!railPathsMode)
					{
						// Reserve the tab bar's ACTUAL bottom edge (from this layout pass), not the
						// nominal Padding+TabRowTop+TabHeight sum: the composed hide row/buttons
						// are taller than nominal, so the nominal reserve left the first content
						// row tucked behind the tab strip. GLTabContainer adds the back row itself,
						// hence the subtraction (the sidebar margin already includes it via
						// ContentTopOffset, so the measured bottom contains it too).
						sidebarPanel.PerformLayout();
						float reserve = sidebarPanel.TabBarBottomGlobal - (float)OptionsTabContainer.GlobalLocation.Y - backRow;
						OptionsTabContainer.TabHeaderHeight = reserve > 0f ? reserve : 30f;
					}
				}
				else
				{
					sidebarPanel.Location = new Vector2((float)(menuMin.X + 28), 28f);
					sidebarPanel.Size = new Vector2((float)(SidebarWidth - 56), (float)(Renderer.Screen.Height - 56));
				}
				sidebarPanel.IsVisible = SidebarVisible;
				if (railPathsMode && railPathsContent != null)
				{
					float rows = sidebarPanel.ShowTabBar ? sidebarPanel.TabRowTop + sidebarPanel.TabHeight : 22f;
					float top = (float)(sidebarPanel.Location.Y + sidebarPanel.Padding + sidebarPanel.ContentTopOffset + rows + 6f);
					float left = (float)(sidebarPanel.Location.X + sidebarPanel.Padding);
					float width = (float)System.Math.Max(0.0, sidebarPanel.Size.X - sidebarPanel.Padding * 2f);
					float height = (float)System.Math.Max(0.0, sidebarPanel.Location.Y + sidebarPanel.Size.Y - sidebarPanel.Padding - top);
					railPathsContent.Location = new Vector2(left, top);
					railPathsContent.Size = new Vector2(width, height);
					LayoutRailPathRows((float)System.Math.Max(0.0, width - 16f), 26f);
				}
			}
		}

		public override void PushMenu(MenuType type, int data = 0, bool replace = false)
		{
			if (Renderer.CurrentInterface < InterfaceType.Menu)
			{
				// Deliberately set to the standard cursor, as touch controls may have set to something else
				Renderer.SetCursor(LibRender2.CursorImage.Default);
			}
			if (!IsInitialized)
				Initialize();
			if (!replace)
			{
				CurrMenu++;
			}

			if (Menus.Length <= CurrMenu)
				Array.Resize(ref Menus, CurrMenu + 1);
			int MaxWidth = 0;
			if ((int)type >= 100)
			{
				MaxWidth = Renderer.Screen.Width / 2;
			}
			Menus[CurrMenu] = new SingleMenu(this, type, data, MaxWidth);
			if (replace)
			{
				Menus[CurrMenu].Selection = 1;
			}
			ComputePosition();
			if (IsSidebarMode)
			{
				SidebarVisible = true;
				startOffset = currentOffset;
				animationElapsed = 0.0;
				isAnimating = true;
			}
			Renderer.CurrentInterface = InterfaceType.Menu;
		}

		public override void ProcessCommand(Translations.Command cmd, double timeElapsed)
		{
			if (CurrMenu < 0)
			{
				return;
			}
			MenuBase menu = Menus[CurrMenu];
			// MenuBack is managed independently from single menu data
			if (cmd == Translations.Command.MenuBack)
			{
				if (menu.Type == MenuType.GameStart)
				{
					Reset();
					Renderer.CurrentInterface = InterfaceType.Normal;
				}
				else
				{
					PopMenu();
				}
				return;
			}
			if (menu.Selection == -1)    // if menu has no selection, do nothing
				return;
			if (menu.Selection == int.MaxValue)
			{
				if (menu.Type == MenuType.RouteList && RoutefileState == RouteState.Processed)
				{
					Program.CurrentRouteFile = currentFile;
					Program.UpdateCaption();
					Program.LoadRoute();
					ObjectManager.UpdateAnimatedWorldObjects(0.0, true);
					Program.CurrentlyLoading = false;
					Renderer.Camera.Reset(Program.CurrentRoute.Tracks[0].Direction == TrackDirection.Reverse);
					Program.UpdateCaption();
					Reset();
					Renderer.CurrentInterface = InterfaceType.Normal;
				}
				return;
			}
			switch (cmd)
			{
				case Translations.Command.MenuUp: // UP
					if (menu.Selection > 0 &&
						!(menu.Items[menu.Selection - 1] is MenuCaption))
					{
						menu.Selection--;
						ComputePosition();
					}

					break;
				case Translations.Command.MenuDown: // DOWN
					if (menu.Selection < menu.Items.Length - 1)
					{
						menu.Selection++;
						ComputePosition();
					}

					break;
				//			case Translations.Command.MenuBack:	// ESC:	managed above
				//				break;
				case Translations.Command.MenuEnter: // ENTER
					if (menu.Items[menu.Selection] is MenuCommand menuItem)
					{
						switch (menuItem.Tag)
						{
							// menu management commands
							case MenuTag.MenuBack: // BACK TO PREVIOUS MENU
								Instance.PopMenu();
								break;
							case MenuTag.MenuJumpToStation: // TO STATIONS MENU
								Instance.PushMenu(MenuType.JumpToStation);
								break;
							case MenuTag.MenuExitToMainMenu: // TO EXIT MENU
								Instance.PushMenu(MenuType.ExitToMainMenu);
								break;
							case MenuTag.MenuQuit: // TO QUIT MENU
								Instance.PushMenu(MenuType.Quit);
								break;
							case MenuTag.MenuControls: // TO CONTROLS MENU
								Instance.PushMenu(MenuType.Controls);
								break;
							case MenuTag.BackToSim: // OUT OF MENU BACK TO SIMULATION
								Reset();
								Renderer.CurrentInterface = InterfaceType.Normal;
								break;
							case MenuTag.RouteList:             // TO ROUTE LIST MENU
								Instance.PushMenu(MenuType.RouteList);
								routeDescriptionBox.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "errors", "route_please_select" });
								Program.CurrentHost.RegisterTexture(Path.CombineFile(Program.FileSystem.DataFolder, "Menu\\please_select.png"), TextureParameters.NoChange, out routePictureBox.Texture);
								break;
							case MenuTag.RouteFile:
								RoutefileState = RouteState.Loading;
								currentFile = Path.CombineFile(SearchDirectory, menu.Items[menu.Selection].Text);
								if (!routeWorkerThread.IsBusy)
								{
									routeWorkerThread.RunWorkerAsync();
								}
								break;
							case MenuTag.ErrorList:
								Instance.PushMenu(MenuType.ErrorList);
								break;
							case MenuTag.Directory:     // SHOWS THE LIST OF FILES IN THE SELECTED DIR
								SearchDirectory = SearchDirectory == string.Empty ? menu.Items[menu.Selection].Text : Path.CombineDirectory(SearchDirectory, menu.Items[menu.Selection].Text);
								Instance.PushMenu(Instance.Menus[CurrMenu].Type, 0, true);
								break;
							case MenuTag.ParentDirectory:       // SHOWS THE LIST OF FILES IN THE PARENT DIR
								if (string.IsNullOrEmpty(SearchDirectory))
								{
									return;
								}

								string oldSearchDirectory = SearchDirectory;
								try
								{
									DirectoryInfo newDirectory = Directory.GetParent(SearchDirectory);
									SearchDirectory = newDirectory == null ? string.Empty : Directory.GetParent(SearchDirectory)?.ToString();
								}
								catch
								{
									SearchDirectory = oldSearchDirectory;
									return;
								}
								Instance.PushMenu(Instance.Menus[CurrMenu].Type, 0, true);
								break;
							case MenuTag.Options:
								Instance.PushMenu(MenuType.Options);
								break;
						}
					}
					else if (menu.Items[menu.Selection] is MenuOption opt)
					{
						opt.Flip();
					}
					break;
			}

		}

		protected override void ProcessSidebarInput(int x, int y, bool press)
		{
			// The panel and the rail-path content are separate containers, but an open
			// picker/dropdown gets global capture from GLContainer. Sending one click to
			// both would handle the overlay twice, so route it to exactly one container.
			if (railPathsMode && railPathsContent != null && railPathsContent.IsVisible &&
			    x >= railPathsContent.Location.X && x <= railPathsContent.Location.X + railPathsContent.Size.X &&
			    y >= railPathsContent.Location.Y && y <= railPathsContent.Location.Y + railPathsContent.Size.Y)
			{
				if (press) railPathsContent.MouseDown(x, y);
				else railPathsContent.MouseUp(x, y);
				return;
			}
			if (sidebarPanel != null && sidebarPanel.IsVisible)
			{
				// The sidebar and the options tab container are congruent, and ProcessMouseDown
				// always forwards to the tab container afterwards. Sending the same click to both
				// made an open dropdown handle it twice: once to pick the item, and once on the
				// row underneath once the list had closed. The sidebar only owns its chrome.
				// Route clicks to the sidebar only above the tab bar's ACTUAL bottom edge.
				// The nominal Padding+TabRowTop+TabHeight sum undershoots the composed
				// layout by several px, so the strip's lower portion never reached the
				// sidebar and tab clicks there did nothing.
				double contentTop = sidebarPanel.ShowTabBar
					? sidebarPanel.TabBarBottomGlobal
					: sidebarPanel.GlobalLocation.Y + sidebarPanel.Padding + 40.0;
				if (y <= contentTop)
				{
					if (press) sidebarPanel.MouseDown(x, y);
					else sidebarPanel.MouseUp(x, y);
				}
			}
		}

		public override void ProcessMouseScroll(int Scroll)
		{
			if (railPathsMode && railPathsContent != null)
			{
				railPathsContent.MouseWheel(Scroll);
				return;
			}
			base.ProcessMouseScroll(Scroll);
		}

		public override bool ProcessMouseMove(int x, int y)
		{
			if (HandleSidebarResizeMove(x, y))
			{
				return true;
			}
			Program.SetCursorVisible(true);
			if (CurrMenu < 0)
			{
				return false;
			}
			if (Menus[CurrMenu].Type == MenuType.Options)
			{
				sidebarPanel?.MouseMove(x, y);
				if (railPathsMode)
				{
					railPathsContent?.MouseMove(x, y);
					return true;
				}
				if (OptionsTabContainer != null && OptionsTabContainer.IsVisible)
				{
					OptionsTabContainer.MouseMove(x, y);
					return true;
				}
			}
			if (isScrubbing && scrubbingOption != null)
			{
				int deltaX = x - lastMouseX;
				if (deltaX != 0)
				{
					scrubbingOption.ApplyScrubDelta(deltaX);
					lastMouseX = x;
				}
				return true;
			}
			// if not in menu or during control customisation or down outside menu area, do nothing
			if (Renderer.CurrentInterface < InterfaceType.Menu)
				return false;

			// Load the current menu
			MenuBase menu = Menus[CurrMenu];
			if (menu.TopItem > 1 && y < topItemY && y > menuMin.Y)
			{
				//Item is the scroll up ellipsis
				menu.Selection = menu.TopItem - 1;
				return true;
			}
			if (menu.Type == MenuType.RouteList || menu.Type == MenuType.TrainList || menu.Type == MenuType.PackageInstall || menu.Type == MenuType.Packages || (int)menu.Type >= 107)
			{
				routeDescriptionBox.MouseMove(x, y);
				//HACK: Use this to trigger our menu start button!
				if (x > menuMin.X + SidebarWidth - 200 && x < menuMin.X + SidebarWidth - 10 && y > Renderer.Screen.Height - 40 && y < Renderer.Screen.Height - 10)
				{
					menu.Selection = int.MaxValue;
					return true;
				}
				menu.Selection = int.MinValue;
			}
			if (x < menuMin.X || x > menuMax.X || y < menuMin.Y || y > menuMax.Y)
			{
				return false;
			}

			int item = (int)((y - topItemY) / LineHeight + menu.TopItem);
			// if the mouse is above a command item, select it
			if (item >= 0 && item < menu.Items.Length && (menu.Items[item] is MenuCommand || menu.Items[item] is MenuOption))
			{
				if (item < visibleItems + menu.TopItem + 1)
				{
					//Item is a standard menu entry or the scroll down elipsis
					menu.Selection = item;
					return true;
				}
			}
			return false;
		}

		public override void Draw(double RealTimeElapsed)
		{
			double TimeElapsed = RealTimeElapsed;
			int i;

			UpdateTransition(TimeElapsed);

			if (CurrMenu < 0 || CurrMenu >= Menus.Length)
			{
				return;
			}

			MenuBase menu = Menus[CurrMenu];
			// No fullscreen dim: the sidebar leaves the scene undimmed

			if (menu.Type == MenuType.Options)
			{
				sidebarPanel?.DrawBackground();
				if (railPathsMode)
				{
					railPathsContent?.Draw();
					LibRender2.Primitives.GLColorPicker.ActivePicker?.DrawOverlay();
				}
				else if (OptionsTabContainer != null)
				{
					// Keyboard navigation and tab clicks both end up here; keep the shared
					// tab strip's checked state in sync with the host container's selection.
					if (sidebarPanel != null) sidebarPanel.SelectedTab = OptionsTabContainer.SelectedTab;
					OptionsTabContainer.Draw();
					LibRender2.Primitives.GLDropdown.ActiveDropdown?.DrawOverlay();
					LibRender2.Primitives.GLColorPicker.ActivePicker?.DrawOverlay();
				}
				// The sidebar owns the tab bar: draw its hide and tab rows over the panel background.
				sidebarPanel?.DrawButtons();
				DrawSidebarResizeGrip();
				return;
			}


			double itemLeft, itemX;
			if (menu.Align == TextAlignment.TopLeft)
			{
				itemLeft = menuMin.X + 28;
				itemX = menuMin.X + 44;
				sidebarPanel?.Draw();
			}
			else
			{
				itemLeft = (Renderer.Screen.Width - menu.ItemWidth) / 2; // item left edge
																		 // if menu alignment is left, left-align items, otherwise centre them in the screen
				itemX = (menu.Align & TextAlignment.Left) != 0 ? itemLeft : Renderer.Screen.Width / 2.0;
				Renderer.Rectangle.Draw(null, new Vector2(menuMin.X - Border.X, menuMin.Y - Border.Y), new Vector2(menuMax.X - menuMin.X + 2.0f * Border.X, menuMax.Y - menuMin.Y + 2.0f * Border.Y), backgroundColor);
			}

			// draw the menu background


			int menuBottomItem = menu.TopItem + visibleItems - 1;



			// if not starting from the top of the menu, draw a dimmed ellipsis item
			if (menu.Selection == menu.TopItem - 1)
			{
				Renderer.Rectangle.Draw(null, new Vector2(itemLeft - ItemBorder.X, menuMin.Y /*-ItemBorder.Y*/), new Vector2(menu.ItemWidth + ItemBorder.X, MenuFont.FontSize + ItemBorder.Y * 2), highlightColor);
			}
			if (menu.TopItem > 0)
				Renderer.OpenGlString.Draw(MenuFont, @"...", new Vector2(itemX, menuMin.Y),
					menu.Align, ColourDimmed, false);
			// draw the items
			double itemY = topItemY;
			for (i = menu.TopItem; i <= menuBottomItem && i < menu.Items.Length; i++)
			{
				if (menu.Items[i] == null)
				{
					continue;
				}

				double itemHeight = MenuFont.MeasureString(menu.Items[i].Text).Y;
				double iconX = itemX;
				if (menu.Items[i].Icon != null)
				{
					itemX += itemHeight * 1.25;
				}
				if (i == menu.Selection)
				{
					// draw a solid highlight rectangle under the text
					// HACK! the highlight rectangle has to be shifted a little down to match
					// the text body. OpenGL 'feature'?
					Color128 color = highlightColor;
					if (menu.Items[i] is MenuCommand command)
					{
						switch (command.Tag)
						{
							case MenuTag.Directory:
							case MenuTag.ParentDirectory:
								color = folderHighlightColor;
								break;
							case MenuTag.RouteFile:
								color = routeHighlightColor;
								break;
							default:
								color = highlightColor;
								break;
						}
					}

					if (itemLeft == 0)
					{
						Renderer.Rectangle.Draw(null, new Vector2(ItemBorder.X, itemY /*-ItemBorder.Y*/), new Vector2(menu.Width + 2.0f * ItemBorder.X, MenuFont.FontSize + ItemBorder.Y * 2), color);
					}
					else
					{
						Renderer.Rectangle.Draw(null, new Vector2(itemLeft - ItemBorder.X, itemY /*-ItemBorder.Y*/), new Vector2(menu.ItemWidth + 2.0f * ItemBorder.X, MenuFont.FontSize + ItemBorder.Y * 2), color);
					}

					// draw the text
					Renderer.OpenGlString.Draw(MenuFont, menu.Items[i].DisplayText(TimeElapsed), new Vector2(itemX, itemY),
						menu.Align, ColourHighlight, false);
				}
				else if (menu.Items[i] is MenuCaption)
					Renderer.OpenGlString.Draw(MenuFont, menu.Items[i].DisplayText(TimeElapsed), new Vector2(itemX, itemY),
						menu.Align, ColourCaption, false);
				else
					Renderer.OpenGlString.Draw(MenuFont, menu.Items[i].DisplayText(TimeElapsed), new Vector2(itemX, itemY),
						menu.Align, ColourNormal, false);
				if (menu.Items[i] is MenuOption opt)
				{
					Color128 optColor = (i == menu.Selection) ? ColourHighlight : ColourNormal;
					double optX = IsSidebarMode ? (menuMax.X - 120.0f) : ((menuMax.X - menuMin.X + 2.0f * Border.X) + 4.0f);
					Renderer.OpenGlString.Draw(MenuFont, opt.DisplayValue, new Vector2(optX, itemY),
						IsSidebarMode ? TextAlignment.TopLeft : menu.Align, optColor, false);
				}
				itemY += LineHeight;
				if (menu.Items[i].Icon != null)
				{
					Renderer.Rectangle.DrawAlpha(menu.Items[i].Icon, new Vector2(iconX, itemY - itemHeight * 1.5), new Vector2(itemHeight, itemHeight), Color128.White);
					itemX = iconX;
				}

			}


			if (menu.Selection == menu.TopItem + visibleItems)
			{
				Renderer.Rectangle.Draw(null, new Vector2(itemLeft - ItemBorder.X, itemY /*-ItemBorder.Y*/), new Vector2(menu.ItemWidth + 2.0f * ItemBorder.X, MenuFont.FontSize + ItemBorder.Y * 2), highlightColor);
			}
			// if not at the end of the menu, draw a dimmed ellipsis item at the bottom
			if (i < menu.Items.Length - 1)
				Renderer.OpenGlString.Draw(MenuFont, @"...", new Vector2(itemX, itemY),
					menu.Align, ColourDimmed, false);

			if (menu.Type == MenuType.RouteList)
			{
				routePictureBox.Draw();
				routeDescriptionBox.Draw();
				bool allowNextPhase = menu.Type == MenuType.RouteList && RoutefileState == RouteState.Processed;

				if (menu.Selection == int.MaxValue && allowNextPhase) //HACK: Special value to make this work with minimum extra code
				{
					Program.Renderer.Rectangle.Draw(null, new Vector2(menuMin.X + SidebarWidth - 200, Program.Renderer.Screen.Height - 40), new Vector2(190, 30), Color128.Black);
					Program.Renderer.Rectangle.Draw(null, new Vector2(menuMin.X + SidebarWidth - 197, Program.Renderer.Screen.Height - 37), new Vector2(184, 24), highlightColor);
					Program.Renderer.OpenGlString.Draw(MenuFont, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "start", "start_start" }), new Vector2(menuMin.X + SidebarWidth - 180, Program.Renderer.Screen.Height - 35), TextAlignment.TopLeft, Color128.Black);
				}
				else
				{
					Program.Renderer.Rectangle.Draw(null, new Vector2(menuMin.X + SidebarWidth - 200, Program.Renderer.Screen.Height - 40), new Vector2(190, 30), Color128.Black);
					Program.Renderer.OpenGlString.Draw(MenuFont, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "start", "start_start" }), new Vector2(menuMin.X + SidebarWidth - 180, Program.Renderer.Screen.Height - 35), TextAlignment.TopLeft, Color128.Grey);
				}
			}

			DrawSidebarResizeGrip();
		}

		private static void routeWorkerThread_doWork(object sender, DoWorkEventArgs e)
		{
			if (string.IsNullOrEmpty(currentFile))
			{
				return;
			}
			RouteEncoding = TextEncoding.GetSystemEncodingFromFile(currentFile);
			Program.CurrentHost.RegisterTexture(Path.CombineFile(Program.FileSystem.DataFolder, "Menu\\loading.png"), TextureParameters.NoChange, out routePictureBox.Texture);
			routeDescriptionBox.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "start", "route_processing" });
			Game.Reset(false);
			bool loaded = false;
			for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
			{
				if (Program.CurrentHost.Plugins[i].Route != null && Program.CurrentHost.Plugins[i].Route.CanLoadRoute(currentFile))
				{
					// ReSharper disable once RedundantCast
					object Route = (object)Program.CurrentRoute; // must cast to allow us to use the ref keyword correctly.
					string RailwayFolder = Program.FileSystem.GetRailwayFolder(currentFile, Application.StartupPath);
					string ObjectFolder = Path.CombineDirectory(RailwayFolder, "Object");
					string SoundFolder = Path.CombineDirectory(RailwayFolder, "Sound");
					if (Program.CurrentHost.Plugins[i].Route.LoadRoute(currentFile, RouteEncoding, null, ObjectFolder, SoundFolder, true, ref Route))
					{
						Program.CurrentRoute = (CurrentRoute)Route;
					}
					else
					{
						if (Program.CurrentHost.Plugins[i].Route.LastException != null)
						{
							throw Program.CurrentHost.Plugins[i].Route.LastException; //Re-throw last exception generated by the route parser plugin so that the UI thread captures it
						}
						routeDescriptionBox.Text = "An unknown error was encountered whilst attempting to parse the routefile " + currentFile;
						RoutefileState = RouteState.Error;
					}
					loaded = true;
					break;
				}
			}

			if (!loaded)
			{
				throw new Exception("No plugins capable of loading routefile " + currentFile + " were found.");
			}
		}

		private static void routeWorkerThread_completed(object sender, RunWorkerCompletedEventArgs e)
		{
			RoutefileState = RouteState.Processed;
			if (e.Error != null || Program.CurrentRoute == null)
			{
				Program.CurrentHost.RegisterTexture(Path.CombineFile(Program.FileSystem.DataFolder, "Menu\\route_error.png"), TextureParameters.NoChange, out routePictureBox.Texture);
				if (e.Error != null)
				{
					routeDescriptionBox.Text = e.Error.Message;
					RoutefileState = RouteState.Error;
				}
				routeWorkerThread.Dispose();
				return;
			}
			try
			{
				// image
				if (!string.IsNullOrEmpty(Program.CurrentRoute.Image))
				{

					try
					{
						if (File.Exists(Program.CurrentRoute.Image))
						{
							Program.CurrentHost.RegisterTexture(Program.CurrentRoute.Image, TextureParameters.NoChange, out routePictureBox.Texture);
						}
						else
						{
							Program.CurrentHost.RegisterTexture(Path.CombineFile(Program.FileSystem.DataFolder, "Menu\\route_unknown.png"), TextureParameters.NoChange, out routePictureBox.Texture);
						}

					}
					catch
					{
						routePictureBox.Texture = null;
					}
				}
				else
				{
					string[] f = { ".png", ".bmp", ".gif", ".tiff", ".tif", ".jpeg", ".jpg" };
					int i;
					for (i = 0; i < f.Length; i++)
					{
						string g = Path.CombineFile(Path.GetDirectoryName(currentFile),
							System.IO.Path.GetFileNameWithoutExtension(currentFile) + f[i]);
						if (!File.Exists(g)) continue;
						Program.CurrentHost.RegisterTexture(g, TextureParameters.NoChange, out routePictureBox.Texture);
						break;
					}
					if (i == f.Length)
					{
						Program.CurrentHost.RegisterTexture(Path.CombineFile(Program.FileSystem.DataFolder, "Menu\\route_unknown.png"), TextureParameters.NoChange, out routePictureBox.Texture);
					}
				}

				// description
				string Description = Program.CurrentRoute.Comment.ConvertNewlinesToCrLf();
				routeDescriptionBox.Text = Description.Length != 0 ? Description : System.IO.Path.GetFileNameWithoutExtension(currentFile);
			}
			catch (Exception ex)
			{
				Program.CurrentHost.RegisterTexture(Path.CombineFile(Program.FileSystem.DataFolder, "Menu\\route_error.png"), TextureParameters.NoChange, out routePictureBox.Texture);
				routeDescriptionBox.Text = ex.Message;
				currentFile = null;
			}
		}
	}
}


