using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using LibRender2;
using LibRender2.Primitives;
using LibRender2.Textures;
using OpenBve.Graphics;
using OpenBveApi;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Routes;
using OpenBveApi.Textures;
using OpenTK.Graphics.OpenGL;
using RouteManager2;
using Path = OpenBveApi.Path;
using Vector2 = OpenBveApi.Math.Vector2;

namespace OpenBve {
	internal partial class formMain {
		// GLUI start page: native GLUI implementation (no WinForms mirroring).
		// Browsing, preview loading (RouteInterface.LoadRoutePreview), map/gradient
		// generation and Start handling all live here; the WinForms start page
		// controls are only shown again if GL initialization fails.
		private OpenTK.GLControl glStartControl;
		private NewRenderer glStartRenderer;
		private GLPanel glStartRoot;
		private GLLabel glStartHeader;
		private GLBrowserSection glRouteSection;
		private GLBrowserSection glTrainSection;
		private GLTabButton[] glRouteDetailTabButtons;
		private GLHBoxContainer glRouteDetailTabRow;
		private GLTextureRect glRouteDetailImage;
		private GLRichTextLabel glRouteDescription;
		private GLHBoxContainer glVariantRow;
		private GLLabel glVariantLabel;
		private GLDropdown glRouteVariantDropdown;
		private GLHBoxContainer glExportRow;
		private GLButton glRouteExportButton;
		private GLPanel glRouteSettings;
		private GLHBoxContainer glCompatRow;
		private GLLabel glCompatLabel;
		private GLDropdown glCompatDropdown;
		private GLHBoxContainer glRouteEncodingRow;
		private GLLabel glRouteEncodingLabel;
		private GLDropdown glRouteEncodingDropdown;
		private GLHBoxContainer glRouteEncodingButtons;
		private GLButton glRouteEncodingLatin1;
		private GLButton glRouteEncodingBig5;
		private GLButton glRouteEncodingShiftJis;
		private GLLabel glRouteEncodingPreview;
		private GLPanel glTrainDetailsPanel;
		private GLHBoxContainer glTrainDetailTabRow;
		private GLTabButton[] glTrainDetailTabButtons;
		private GLTextureRect glTrainImage;
		private GLRichTextLabel glTrainDescription;
		private GLCheckBox glReverseConsist;
		private GLLabel glReverseConsistLabel;
		private GLLabel glTrainEncodingLabel;
		private GLDropdown glTrainEncodingDropdown;
		private GLHBoxContainer glTrainEncodingButtons;
		private GLButton glTrainEncodingLatin1;
		private GLButton glTrainEncodingBig5;
		private GLButton glTrainEncodingShiftJis;
		private GLLabel glTrainEncodingPreview;
		private GLCheckBox glTrainDefault;
		private GLLabel glModeLabel;
		private GLDropdown glModeDropdown;
		private GLButton glStartButton;
		private System.Windows.Forms.Control[] glWinFormsStartControls;
		private bool glStartReady;
		private bool glStartFailed;

		// Native GL start-page state
		private string glRouteFolder;
		private string glTrainFolder;
		private string glRoutePackageFolder;
		private string glTrainPackageFolder;
		private int glAppliedRouteTab = -1;
		private int glAppliedTrainTab = -1;
		private int glAppliedRoutePathIndex = -1;
		private int glAppliedTrainPathIndex = -1;
		private string glRouteFile;
		private string glTrainFile;
		private Encoding glRouteEncoding;
		private Encoding glTrainEncoding;
		private int glRouteVariant = -1;
		private int glRouteDetailTab;
		private int glTrainDetailTab;
		private bool glRouteFullLoaded;
		private bool glRouteFullLoading;
		private int glAppliedRouteEncodingIndex = -1;
		private int glAppliedTrainEncodingIndex = -1;
		private int glPreviewGeneration;
		private volatile GLRoutePreview glPendingRoute;
		private Bitmap glRouteMapBitmap;
		private Bitmap glRouteGradientBitmap;
		private bool glPendingDrawMap;
		private bool glPendingDrawGradient;
		private readonly List<Bitmap> glStartBitmaps = new List<Bitmap>();
		private readonly Dictionary<Image, Texture> glStartIconCache = new Dictionary<Image, Texture>();
		private readonly Dictionary<GLTextureRect, Size> glStartImageSizes = new Dictionary<GLTextureRect, Size>();
		private readonly Dictionary<GLTextureRect, Image> glStartRectImages = new Dictionary<GLTextureRect, Image>();

		private sealed class GLRoutePreview {
			internal int Generation;
			internal string RouteFile;
			internal string Description;
			internal string ImagePath;
			internal string[] Variants;
			internal string DefaultTrainFolder;
			internal Exception Error;
			internal bool Full;
		}

		private sealed class GLEntry {
			internal string Text;
			internal string Tag;
			internal Image Icon;
		}

		private void GlStartPageOnLoad(object sender, EventArgs e) {
			SetupGLStartPage();
		}

		private void SetupGLStartPage() {
			try {
				glWinFormsStartControls = panelStart.Controls.Cast<System.Windows.Forms.Control>().ToArray();
				glStartRenderer = new NewRenderer(Program.CurrentHost, Interface.CurrentOptions, Program.FileSystem);
				glStartRenderer.Screen.Width = panelStart.Width;
				glStartRenderer.Screen.Height = panelStart.Height;

				glStartControl = new OpenTK.GLControl {
					Dock = DockStyle.Fill,
					VSync = false,
					BackColor = Color.Gray
				};
				glStartControl.Load += GlStartControlLoad;
				glStartControl.Paint += GlStartControlPaint;
				// Layout runs in units scaled by the display factor (fonts are sized by
				// the same factor); mouse coords arrive in surface pixels.
				int ScaleX(int x) => (int)(x * glStartRenderer.ScaleFactor.X);
				int ScaleY(int y) => (int)(y * glStartRenderer.ScaleFactor.Y);
				glStartControl.MouseDown += (s, e) => {
					if (e.Button == MouseButtons.Left && glStartReady) {
						glStartRoot.MouseDown(ScaleX(e.X), ScaleY(e.Y));
						glStartControl.Invalidate();
					}
				};
				glStartControl.MouseMove += (s, e) => {
					if (glStartReady) {
						glStartRoot.MouseMove(ScaleX(e.X), ScaleY(e.Y));
						glStartControl.Invalidate();
					}
				};
				glStartControl.MouseUp += (s, e) => {
					if (e.Button == MouseButtons.Left && glStartReady) {
						glStartRoot.MouseUp(ScaleX(e.X), ScaleY(e.Y));
						glStartControl.Invalidate();
					}
				};
				glStartControl.MouseWheel += (s, e) => {
					if (glStartReady) {
						glStartRoot.MouseWheel(e.Delta / 120);
						glStartControl.Invalidate();
					}
				};
				glStartControl.Resize += (s, e) => glStartControl.Invalidate();
				panelStart.Controls.Add(glStartControl);
				glStartControl.BringToFront();
				foreach (System.Windows.Forms.Control c in glWinFormsStartControls) {
					c.Visible = false;
				}
				Closed += GlStartOnClosed;
			} catch (Exception ex) {
				FailGLStartPage(ex);
			}
		}

		private void GlStartControlLoad(object sender, EventArgs e) {
			try {
				glStartControl.MakeCurrent();
				if (Program.Renderer.TextureManager == null) {
					ConstructorInfo ctor = typeof(TextureManager).GetConstructor(
						BindingFlags.NonPublic | BindingFlags.Instance, null,
						new[] {typeof(OpenBveApi.Hosts.HostInterface), typeof(BaseRenderer)}, null);
					Program.Renderer.TextureManager = (TextureManager)ctor.Invoke(new object[] {Program.CurrentHost, Program.Renderer});
				}
				glStartRenderer.Initialize();
				BuildGLStartPage();
				PopulateGLStartPage(initial: true);
				glStartReady = true;
				glStartControl.Invalidate();
			} catch (Exception ex) {
				FailGLStartPage(ex);
			}
		}

		private void BuildGLStartPage() {
			BaseRenderer renderer = glStartRenderer;

			glStartRoot = GLUI.Panel(renderer, panelStart.Width, panelStart.Height);
			glStartRoot.Location = new Vector2(0, 0);
			glStartRoot.Size = new Vector2(panelStart.Width, panelStart.Height);
			glStartRoot.CornerRadius = 0f;
			glStartRoot.BackgroundColor = GLTheme.PanelBackground;

			glStartHeader = GLUI.Label(renderer, labelStartTitle.Text);
			glStartHeader.Font = renderer.Fonts.LargeFont;
			glStartHeader.TextColor = GLTheme.Accent;
			glStartRoot.Children.Add(glStartHeader);

			glRouteSection = GLUI.BrowserSection(renderer, 400, 300);
			glRouteSection.HasDetails = true;
			glRouteSection.ListWidthRatio = 0.52f;
			glRouteSection.HeaderText = labelRoute.Text;
			glRouteSection.ItemSelected += (s, index) => {
				GLEntry entry = index >= 0 && index < glRouteEntries.Count ? glRouteEntries[index] : null;
				if (entry != null && !string.IsNullOrEmpty(entry.Tag) && File.Exists(entry.Tag)) {
					SelectGLRoute(entry.Tag, userSelectedEncoding: false);
				} else {
					ClearGLRoute();
				}
			};
			glRouteSection.ItemActivated += (s, index) => {
				GLEntry entry = index >= 0 && index < glRouteEntries.Count ? glRouteEntries[index] : null;
				if (entry == null) return;
				if (entry.Tag == null || entry.Tag.Length == 0 || Directory.Exists(entry.Tag)) {
					NavigateGLRouteFolder(entry.Tag ?? string.Empty);
				}
			};
			glStartRoot.Children.Add(glRouteSection);

			GLPanel routeDetails = glRouteSection.DetailsContainer;
			glRouteDetailTabRow = GLUI.Row(renderer, 4f);
			glRouteDetailTabButtons = MakeTabButtons(glRouteDetailTabRow, TabTexts(tabcontrolRouteDetails), index => {
				glRouteDetailTab = index;
			});
			routeDetails.Children.Add(glRouteDetailTabRow);

			glRouteDetailImage = new GLTextureRect(renderer) {Size = new Vector2(200, 140)};
			glRouteDetailImage.OnClick += (s, e) => {
				Bitmap bmp = glRouteDetailTab == 1 ? glRouteMapBitmap : glRouteDetailTab == 2 ? glRouteGradientBitmap : GetGLRectBitmap(glRouteDetailImage);
				if (bmp != null) {
					FormImage.ShowImageDialog(glRouteDetailTab == 1 || glRouteDetailTab == 2 ? bmp : bmp);
				}
			};
			routeDetails.Children.Add(glRouteDetailImage);

			glRouteDescription = GLUI.RichTextLabel(renderer, 200, 100, string.Empty, bbCode: false);
			routeDetails.Children.Add(glRouteDescription);

			glVariantRow = GLUI.Row(renderer, 6f);
			glVariantLabel = GLUI.Label(renderer, labelRouteVariant.Text);
			glVariantRow.Children.Add(glVariantLabel);
			glRouteVariantDropdown = new GLDropdown(renderer) {Size = new Vector2(180, 24)};
			GLUI.ExpandHorizontal(glRouteVariantDropdown);
			glVariantRow.Children.Add(glRouteVariantDropdown);
			routeDetails.Children.Add(glVariantRow);

			glExportRow = GLUI.Row(renderer, 6f);
			GLSpacer exportSpacer = GLUI.Spacer(renderer, 10, 10);
			GLUI.ExpandHorizontal(exportSpacer);
			glExportRow.Children.Add(exportSpacer);
			glRouteExportButton = GLUI.Button(renderer, buttonRouteMapExport.Text, (s, e) => ShowGLEnlargedRouteImage(glRouteDetailTab == 2));
			glRouteExportButton.Size = new Vector2(90, 26);
			glExportRow.Children.Add(glRouteExportButton);
			routeDetails.Children.Add(glExportRow);

			glRouteSettings = GLUI.Panel(renderer, 200, 100);
			glRouteSettings.CornerRadius = 0f;
			glRouteSettings.BackgroundColor = new Color128(0f, 0f, 0f, 0f);
			routeDetails.Children.Add(glRouteSettings);

			glCompatRow = GLUI.Row(renderer, 6f);
			glCompatLabel = GLUI.Label(renderer, labelCompatibilitySignalSet.Text);
			glCompatRow.Children.Add(glCompatLabel);
			glCompatDropdown = new GLDropdown(renderer) {Size = new Vector2(180, 24)};
			GLUI.ExpandHorizontal(glCompatDropdown);
			glCompatRow.Children.Add(glCompatDropdown);
			glRouteSettings.Children.Add(glCompatRow);

			glRouteEncodingRow = GLUI.Row(renderer, 6f);
			glRouteEncodingLabel = GLUI.Label(renderer, labelRouteEncoding.Text);
			glRouteEncodingRow.Children.Add(glRouteEncodingLabel);
			glRouteEncodingDropdown = new GLDropdown(renderer) {Size = new Vector2(180, 24)};
			GLUI.ExpandHorizontal(glRouteEncodingDropdown);
			glRouteEncodingRow.Children.Add(glRouteEncodingDropdown);
			glRouteSettings.Children.Add(glRouteEncodingRow);

			glRouteEncodingButtons = GLUI.Row(renderer, 6f);
			glRouteEncodingLatin1 = MakeEncodingButton(glRouteEncodingButtons, buttonRouteEncodingLatin1, () => ApplyGLRouteEncodingIndex(FindEncodingCodepageIndex(1252)));
			glRouteEncodingBig5 = MakeEncodingButton(glRouteEncodingButtons, buttonRouteEncodingBig5, () => ApplyGLRouteEncodingIndex(FindEncodingCodepageIndex(950)));
			glRouteEncodingShiftJis = MakeEncodingButton(glRouteEncodingButtons, buttonRouteEncodingShiftJis, () => ApplyGLRouteEncodingIndex(FindEncodingCodepageIndex(932)));
			glRouteSettings.Children.Add(glRouteEncodingButtons);

			glRouteEncodingPreview = GLUI.Label(renderer, string.Empty);
			glRouteSettings.Children.Add(glRouteEncodingPreview);

			glTrainSection = GLUI.BrowserSection(renderer, 400, 200);
			glTrainSection.HeaderText = labelTrain.Text;
			glTrainSection.ItemSelected += (s, index) => {
				GLEntry entry = index >= 0 && index < glTrainEntries.Count ? glTrainEntries[index] : null;
				SelectGLTrainEntry(entry);
			};
			glTrainSection.ItemActivated += (s, index) => {
				GLEntry entry = index >= 0 && index < glTrainEntries.Count ? glTrainEntries[index] : null;
				if (entry == null) return;
				if (entry.Tag == null || entry.Tag.Length == 0) {
					NavigateGLTrainFolder(entry.Tag ?? string.Empty);
					return;
				}
				if (Directory.Exists(entry.Tag)) {
					if (!IsGLTrainFolder(entry.Tag) || Directory.EnumerateDirectories(entry.Tag).Count() > 5) {
						NavigateGLTrainFolder(entry.Tag);
					}
				}
			};
			glStartRoot.Children.Add(glTrainSection);

			glTrainDetailsPanel = GLUI.Panel(renderer, 300, 200);
			glTrainDetailsPanel.CornerRadius = 6f;
			glStartRoot.Children.Add(glTrainDetailsPanel);

			glTrainDetailTabRow = GLUI.Row(renderer, 4f);
			glTrainDetailTabButtons = MakeTabButtons(glTrainDetailTabRow, TabTexts(tabcontrolTrainDetails), index => {
				glTrainDetailTab = index;
			});
			glTrainDetailsPanel.Children.Add(glTrainDetailTabRow);

			glTrainImage = new GLTextureRect(renderer);
			glTrainImage.OnClick += (s, e) => {
				Bitmap bmp = GetGLRectBitmap(glTrainImage);
				if (bmp != null) {
					FormImage.ShowImageDialog(bmp);
				}
			};
			glTrainDetailsPanel.Children.Add(glTrainImage);

			glTrainDescription = GLUI.RichTextLabel(renderer, 150, 100, string.Empty, bbCode: false);
			glTrainDetailsPanel.Children.Add(glTrainDescription);

			glReverseConsistLabel = GLUI.Label(renderer, labelReverseConsist.Text);
			glTrainDetailsPanel.Children.Add(glReverseConsistLabel);
			glReverseConsist = GLUI.CheckBox(renderer, string.Empty, false);
			glTrainDetailsPanel.Children.Add(glReverseConsist);

			glTrainEncodingLabel = GLUI.Label(renderer, labelTrainEncoding.Text);
			glTrainDetailsPanel.Children.Add(glTrainEncodingLabel);
			glTrainEncodingDropdown = new GLDropdown(renderer) {Size = new Vector2(180, 24)};
			glTrainDetailsPanel.Children.Add(glTrainEncodingDropdown);
			glTrainEncodingButtons = GLUI.Row(renderer, 6f);
			glTrainEncodingLatin1 = MakeEncodingButton(glTrainEncodingButtons, buttonTrainEncodingLatin1, () => ApplyGLTrainEncodingIndex(FindEncodingCodepageIndex(1252)));
			glTrainEncodingBig5 = MakeEncodingButton(glTrainEncodingButtons, buttonTrainEncodingBig5, () => ApplyGLTrainEncodingIndex(FindEncodingCodepageIndex(950)));
			glTrainEncodingShiftJis = MakeEncodingButton(glTrainEncodingButtons, buttonTrainEncodingShiftJis, () => ApplyGLTrainEncodingIndex(FindEncodingCodepageIndex(932)));
			glTrainDetailsPanel.Children.Add(glTrainEncodingButtons);
			glTrainEncodingPreview = GLUI.Label(renderer, string.Empty);
			glTrainDetailsPanel.Children.Add(glTrainEncodingPreview);

			glTrainDefault = GLUI.CheckBox(renderer, checkboxTrainDefault.Text, checkboxTrainDefault.Checked);
			glTrainDefault.OnCheckedChanged += (s, e) => {
				if (glTrainDefault.Checked) {
					ShowGLDefaultTrain();
				}
			};
			glStartRoot.Children.Add(glTrainDefault);

			glModeLabel = GLUI.Label(renderer, labelMode.Text);
			glStartRoot.Children.Add(glModeLabel);

			glModeDropdown = new GLDropdown(renderer) {Size = new Vector2(180, 24)};
			glStartRoot.Children.Add(glModeDropdown);

			glStartButton = GLUI.Button(renderer, buttonStart.Text, (s, e) => StartGLGame());
			glStartRoot.Children.Add(glStartButton);

			// Initial folders (seeded once from the WinForms initial values)
			glRouteFolder = textboxRouteFolder.Text;
			glTrainFolder = textboxTrainFolder.Text;
			glRoutePackageFolder = Program.FileSystem.RouteInstallationDirectory;
			glTrainPackageFolder = Program.FileSystem.TrainInstallationDirectory;
		}

		private static string[] TabTexts(TabControl tabs) {
			string[] labels = new string[tabs.TabCount];
			for (int i = 0; i < labels.Length; i++) {
				labels[i] = tabs.TabPages[i].Text;
			}
			return labels;
		}

		private GLTabButton[] MakeTabButtons(GLHBoxContainer row, string[] labels, Action<int> onSelect) {
			GLTabButton[] buttons = new GLTabButton[labels.Length];
			for (int i = 0; i < labels.Length; i++) {
				int index = i;
				GLTabButton button = GLUI.TabButton(glStartRenderer, labels[i], (s, e) => onSelect?.Invoke(index));
				button.Size = new Vector2(80, 24);
				GLUI.ExpandHorizontal(button);
				button.MinSize = new Vector2(0, 24);
				button.StretchRatio = Math.Max(1f, (float)glStartRenderer.Fonts.NormalFont.MeasureString(labels[i]).X);
				row.Children.Add(button);
				buttons[i] = button;
			}
			return buttons;
		}

		private GLButton MakeEncodingButton(GLHBoxContainer row, System.Windows.Forms.Button wfButton, Action onClick) {
			GLButton button = GLUI.Button(glStartRenderer, wfButton.Text, (s, e) => onClick?.Invoke());
			button.Size = new Vector2(110, 24);
			button.TruncateText = true;
			row.Children.Add(button);
			return button;
		}

		private Bitmap GetGLRectBitmap(GLTextureRect rect) {
			return glStartRectImages.TryGetValue(rect, out Image img) ? img as Bitmap : null;
		}

		// ===== native browsing =====

		private bool glPluginsLoaded;

		private bool EnsureGLPlugins() {
			if (glPluginsLoaded) {
				return true;
			}
			glPluginsLoaded = Program.CurrentHost.LoadPlugins(Program.FileSystem, Interface.CurrentOptions, out _, Program.TrainManager, Program.Renderer);
			return glPluginsLoaded;
		}

		private readonly Dictionary<string, Image> glMenuIcons = new Dictionary<string, Image>();

		private Image GetGLMenuIcon(string fileName) {
			if (!glMenuIcons.TryGetValue(fileName, out Image image)) {
				image = LoadImage(Program.FileSystem.GetDataFolder("Menu"), fileName);
				glMenuIcons[fileName] = image;
			}
			return image;
		}

		private Texture GetGLIconTexture(Image image) {
			if (image == null) {
				return null;
			}
			if (glStartIconCache.TryGetValue(image, out Texture cached)) {
				return cached;
			}
			try {
				Bitmap bmp = new Bitmap(image);
				glStartBitmaps.Add(bmp);
				Texture tex = glStartRenderer.TextureManager.RegisterTexture(bmp);
				glStartRenderer.TextureManager.LoadTexture(ref tex, OpenGlTextureWrapMode.ClampClamp, 0, Interface.CurrentOptions.Interpolation, Interface.CurrentOptions.AnisotropicFilteringLevel);
				glStartIconCache[image] = tex;
				return tex;
			} catch {
				return null;
			}
		}

		private List<GLEntry> glRouteEntries = new List<GLEntry>();
		private List<GLEntry> glTrainEntries = new List<GLEntry>();

		private void PopulateGLStartPage(bool initial = false) {
			PopulateGLRouteList();
			PopulateGLTrainList();
			if (initial) {
				// Auto-select the first route file, like the WinForms page does
				for (int i = 0; i < glRouteEntries.Count; i++) {
					if (!string.IsNullOrEmpty(glRouteEntries[i].Tag) && File.Exists(glRouteEntries[i].Tag)) {
						glRouteSection.SelectedItemIndex = i;
						break;
					}
				}
			}
		}

		private void NavigateGLRouteFolder(string folder) {
			if (glRouteSection.SelectedTab == 2) {
				glRoutePackageFolder = folder;
			} else {
				glRouteFolder = folder;
			}
			PopulateGLRouteList();
		}

		private void NavigateGLTrainFolder(string folder) {
			if (glTrainSection.SelectedTab == 3) {
				glTrainPackageFolder = folder;
			} else {
				glTrainFolder = folder;
			}
			PopulateGLTrainList();
		}

		private void PopulateGLRouteList() {
			glRouteEntries = new List<GLEntry>();
			List<GLIconListBox.Item> items = new List<GLIconListBox.Item>();
			void Add(string text, string tag, Image icon) {
				glRouteEntries.Add(new GLEntry {Text = text, Tag = tag, Icon = icon});
				items.Add(new GLIconListBox.Item(text, GetGLIconTexture(icon)));
			}
			try {
				if (glRouteSection.SelectedTab == 1) {
					for (int i = 0; i < Interface.CurrentOptions.RecentlyUsedRoutes.Length; i++) {
						string full = Interface.CurrentOptions.RecentlyUsedRoutes[i];
						if (string.IsNullOrEmpty(full)) continue;
						string name = Path.GetFileName(full);
						if (string.IsNullOrEmpty(name)) continue;
						string ext = System.IO.Path.GetExtension(full).ToLowerInvariant();
						Image icon = ext == ".rw" ? GetGLMenuIcon("icon_route_outdatedversion.png") : ext == ".txt" ? GetGLMenuIcon("icon_bve5.png") : ext == ".dat" ? GetGLMenuIcon("icon_mechanik.png") : GetGLMenuIcon("icon_route.png");
						Add(name, full, icon);
					}
				} else {
					string folder = glRouteSection.SelectedTab == 2 ? glRoutePackageFolder : glRouteFolder;
					bool packages = glRouteSection.SelectedTab == 2;
					BuildRouteEntries(folder, packages, Add);
				}
			} catch {
				// Ignore listing errors, like the WinForms page
			}
			glRouteSection.SetItems(items);
			RefreshGLRoutePathDropdown();
		}

		private void BuildRouteEntries(string routeFolder, bool packages, Action<string, string, Image> add) {
			if (string.IsNullOrEmpty(routeFolder)) {
				try {
					foreach (DriveInfo drive in DriveInfo.GetDrives()) {
						add(drive.Name, drive.RootDirectory.FullName, Program.CurrentHost.Platform == HostPlatform.MicrosoftWindows ? GetGLMenuIcon("icon_disk.png") : GetGLMenuIcon("icon_folder.png"));
					}
				} catch {
					// Unable to get list of drives
				}
				return;
			}
			if (!Directory.Exists(routeFolder)) {
				return;
			}
			if (!packages || routeFolder != Program.FileSystem.RouteInstallationDirectory) {
				try {
					DirectoryInfo info = Directory.GetParent(routeFolder);
					add("..", info != null ? info.FullName : string.Empty, GetGLMenuIcon("icon_parent.png"));
				} catch {
					// permissions issue
				}
			}
			try {
				string[] folders = Directory.GetDirectories(routeFolder);
				Array.Sort(folders);
				foreach (string f in folders) {
					DirectoryInfo info = new DirectoryInfo(f);
					string folderName = System.IO.Path.GetFileName(f);
					if ((info.Attributes & FileAttributes.Hidden) == 0 && !string.IsNullOrEmpty(folderName) && folderName[0] != '.') {
						add(folderName, f, GetGLMenuIcon("icon_folder.png"));
					}
				}
			} catch {
				// permissions issue
			}
			try {
				string[] files = Directory.GetFiles(routeFolder);
				Array.Sort(files);
				foreach (string file in files) {
					string fileName = System.IO.Path.GetFileName(file);
					if (string.IsNullOrEmpty(fileName) || fileName[0] == '.') continue;
					string ext = System.IO.Path.GetExtension(file).ToLowerInvariant();
					switch (ext) {
						case ".rw":
							add(fileName, file, GetGLMenuIcon("icon_route_outdatedversion.png"));
							break;
						case ".csv":
							add(fileName, file, CsvFileHasTrackData(file) ? GetGLMenuIcon("icon_route.png") : null);
							break;
						case ".dat":
							if (!Path.IsInvalidDatName(file) && EnsureGLPlugins()) {
								foreach (ContentLoadingPlugin plugin in Program.CurrentHost.Plugins) {
									if (plugin.Route != null && plugin.Route.CanLoadRoute(file)) {
										add(fileName, file, GetGLMenuIcon("icon_mechanik.png"));
										break;
									}
								}
							}
							break;
						case ".txt":
							if (!Path.IsInvalidTxtName(file) && EnsureGLPlugins()) {
								foreach (ContentLoadingPlugin plugin in Program.CurrentHost.Plugins) {
									if (plugin.Route != null && plugin.Route.CanLoadRoute(file)) {
										add(fileName, file, GetGLMenuIcon("icon_bve5.png"));
										break;
									}
								}
							}
							break;
					}
				}
			} catch {
				// Ignore all errors
			}
		}

		private static bool CsvFileHasTrackData(string file) {
			try {
				using (StreamReader sr = new StreamReader(file, Encoding.UTF8)) {
					char[] buffer = new char[262144];
					int read = sr.Read(buffer, 0, buffer.Length);
					string text = new string(buffer, 0, read);
					return text.IndexOf("With Track", StringComparison.OrdinalIgnoreCase) >= 0
						|| text.IndexOf("Track.", StringComparison.OrdinalIgnoreCase) >= 0
						|| text.IndexOf("$Include", StringComparison.OrdinalIgnoreCase) >= 0;
				}
			} catch {
				return false;
			}
		}

		private void PopulateGLTrainList() {
			glTrainEntries = new List<GLEntry>();
			List<GLIconListBox.Item> items = new List<GLIconListBox.Item>();
			void Add(string text, string tag, Image icon) {
				glTrainEntries.Add(new GLEntry {Text = text, Tag = tag, Icon = icon});
				items.Add(new GLIconListBox.Item(text, GetGLIconTexture(icon)));
			}
			try {
				if (glTrainSection.SelectedTab == 1) {
					for (int i = 0; i < Interface.CurrentOptions.RecentlyUsedTrains.Length; i++) {
						string full = Interface.CurrentOptions.RecentlyUsedTrains[i];
						if (string.IsNullOrEmpty(full)) continue;
						string name = Path.GetFileName(full);
						string dir = Path.GetDirectoryName(full);
						if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
						Add(name, full, name.EndsWith(".con", StringComparison.InvariantCultureIgnoreCase) ? GetGLMenuIcon("icon_msts.png") : GetGLMenuIcon("icon_train.png"));
					}
				} else if (glTrainSection.SelectedTab != 2) {
					string folder = glTrainSection.SelectedTab == 3 ? glTrainPackageFolder : glTrainFolder;
					bool packages = glTrainSection.SelectedTab == 3;
					BuildTrainEntries(folder, packages, Add);
				}
			} catch {
				// Ignore listing errors, like the WinForms page
			}
			glTrainSection.SetItems(items);
			RefreshGLTrainPathDropdown();
		}

		private void BuildTrainEntries(string selectedFolder, bool packages, Action<string, string, Image> add) {
			if (!EnsureGLPlugins()) {
				return;
			}
			if (string.IsNullOrEmpty(selectedFolder)) {
				try {
					foreach (DriveInfo drive in DriveInfo.GetDrives()) {
						add(drive.Name, drive.RootDirectory.FullName, Program.CurrentHost.Platform == HostPlatform.MicrosoftWindows ? GetGLMenuIcon("icon_disk.png") : GetGLMenuIcon("icon_folder.png"));
					}
				} catch {
					// Unable to get list of drives
				}
				return;
			}
			if (!Directory.Exists(selectedFolder)) {
				return;
			}
			if (!packages || selectedFolder != Program.FileSystem.TrainInstallationDirectory) {
				try {
					DirectoryInfo info = Directory.GetParent(selectedFolder);
					add("..", info != null ? info.FullName : string.Empty, GetGLMenuIcon("icon_parent.png"));
				} catch {
					// permissions issue
				}
			}
			try {
				string[] folders = Directory.GetDirectories(selectedFolder);
				string[] files = Directory.GetFiles(selectedFolder);
				Array.Sort(folders);
				Array.Sort(files);
				bool checkDirectories = !string.IsNullOrEmpty(Program.FileSystem.MSTSDirectory)
					&& selectedFolder.StartsWith(Program.FileSystem.MSTSDirectory, StringComparison.OrdinalIgnoreCase);
				foreach (string f in folders) {
					try {
						DirectoryInfo info = new DirectoryInfo(f);
						string folderName = System.IO.Path.GetFileName(f);
						if ((info.Attributes & FileAttributes.Hidden) == 0 && !string.IsNullOrEmpty(folderName) && folderName[0] != '.') {
							Image icon = GetGLMenuIcon("icon_folder.png");
							if (!checkDirectories) {
								string file = Path.CombineFile(f, "train.dat");
								if (!File.Exists(file)) {
									file = Path.CombineFile(f, "train.xml");
								}
								icon = File.Exists(file) ? GetGLMenuIcon("icon_train.png") : GetGLMenuIcon("icon_folder.png");
							}
							add(folderName, f, icon);
						}
					} catch {
						// permissions
					}
				}
				foreach (string file in files) {
					string fileName = Path.GetFileName(file);
					if (fileName.Length > 0 && fileName[0] == '#' && fileName.EndsWith(".con", StringComparison.InvariantCultureIgnoreCase)) {
						continue;
					}
					foreach (ContentLoadingPlugin plugin in Program.CurrentHost.Plugins) {
						if (plugin.Train != null && plugin.Train.CanLoadTrain(file)) {
							add(System.IO.Path.GetFileName(file), file, GetGLMenuIcon("icon_msts.png"));
							break;
						}
					}
				}
			} catch {
				// Ignore all errors
			}
		}

		private bool IsGLTrainFolder(string folder) {
			if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) {
				return false;
			}
			string file = Path.CombineFile(folder, "train.dat");
			if (!File.Exists(file)) {
				file = Path.CombineFile(folder, "train.xml");
			}
			return File.Exists(file);
		}

		private void RefreshGLRoutePathDropdown() {
			List<string> paths = new List<string>();
			if (!string.IsNullOrEmpty(glRouteFolder)) {
				paths.Add(glRouteFolder);
			}
			foreach (string recent in Interface.CurrentOptions.RecentlyUsedRoutes) {
				string dir = Path.GetDirectoryName(recent);
				if (!string.IsNullOrEmpty(dir) && !paths.Contains(dir)) {
					paths.Add(dir);
				}
			}
			glRouteSection.SetPathItems(paths.Select(TruncatePathForDisplay).ToArray(), 0);
			glAppliedRoutePathIndex = 0;
		}

		private void RefreshGLTrainPathDropdown() {
			List<string> paths = new List<string>();
			if (!string.IsNullOrEmpty(glTrainFolder)) {
				paths.Add(glTrainFolder);
			}
			foreach (string recent in Interface.CurrentOptions.RecentlyUsedTrains) {
				string dir = Path.GetDirectoryName(recent);
				if (!string.IsNullOrEmpty(dir) && !paths.Contains(dir)) {
					paths.Add(dir);
				}
			}
			glTrainSection.SetPathItems(paths.Select(TruncatePathForDisplay).ToArray(), 0);
			glAppliedTrainPathIndex = 0;
		}

		private static string TruncatePathForDisplay(string path) {
			return path != null && path.Length > 48 ? "..." + path.Substring(path.Length - 45) : path;
		}

		// ===== native route preview =====

		private void ClearGLRoute() {
			glRouteFile = null;
			glRouteFullLoaded = false;
			glRouteMapBitmap?.Dispose();
			glRouteMapBitmap = null;
			glRouteGradientBitmap?.Dispose();
			glRouteGradientBitmap = null;
			glRouteDetailImage.Texture = null;
			glStartImageSizes.Remove(glRouteDetailImage);
			glStartRectImages.Remove(glRouteDetailImage);
			glRouteDescription.Text = string.Empty;
			glVariantRow.IsVisible = false;
		}

		private void SelectGLRoute(string routeFile, bool userSelectedEncoding) {
			glRouteFile = routeFile;
			glRouteFullLoaded = false;
			glRouteFullLoading = false;
			glRouteMapBitmap?.Dispose();
			glRouteMapBitmap = null;
			glRouteGradientBitmap?.Dispose();
			glRouteGradientBitmap = null;
			glPendingDrawMap = false;
			glPendingDrawGradient = false;
			glRouteDetailImage.Texture = null;
			glRouteDescription.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"start", "route_processing"});
			if (!userSelectedEncoding) {
				glRouteVariant = -1;
				DetectGLRouteEncoding(routeFile);
			}
			int generation = ++glPreviewGeneration;
			string file = routeFile;
			Encoding encoding = glRouteEncoding;
			int variant = glRouteVariant;
			Task.Run(() => LoadGLRoutePreviewGL(generation, file, encoding, variant, fullPreview: false));
		}

		private void DetectGLRouteEncoding(string routeFile) {
			glRouteEncoding = TextEncoding.GetSystemEncodingFromFile(routeFile);
			SetGLEncodingDropdownItems(glRouteEncodingDropdown, glRouteEncoding);
			for (int i = 0; i < Interface.CurrentOptions.RouteEncodings.Length; i++) {
				if (Interface.CurrentOptions.RouteEncodings[i].Value == routeFile) {
					for (int j = 1; j < EncodingCodepages.Length; j++) {
						if ((TextEncoding.Encoding)EncodingCodepages[j] == Interface.CurrentOptions.RouteEncodings[i].Codepage) {
							glRouteEncodingDropdown.SelectedIndex = j;
							glRouteEncoding = Encoding.GetEncoding(EncodingCodepages[j]);
							break;
						}
					}
					break;
				}
			}
			glAppliedRouteEncodingIndex = glRouteEncodingDropdown.SelectedIndex;
		}

		private void SetGLEncodingDropdownItems(GLDropdown dropdown, Encoding detected) {
			List<string> items = new List<string>(EncodingCodepages.Length);
			items.Add(detected != null ? $"{detected.EncodingName} - {detected.CodePage}" : $"{Encoding.UTF8.EncodingName} - {Encoding.UTF8.CodePage}");
			foreach (EncodingInfo info in Encoding.GetEncodings()) {
				items.Add(info.DisplayName + " - " + info.CodePage);
			}
			// EncodingCodepages[0] is UTF8, the rest follow GetEncodings order sorted by
			// description in formMain_Load; mirror with the same sort
			string[] rest = items.Skip(1).ToArray();
			int[] codepages = EncodingCodepages.Skip(1).ToArray();
			Array.Sort(rest, codepages);
			dropdown.Items.Clear();
			dropdown.Items.Add(items[0]);
			dropdown.Items.AddRange(rest);
			dropdown.SelectedIndex = 0;
		}

		private void LoadGLRoutePreviewGL(int generation, string routeFile, Encoding encoding, int variant, bool fullPreview) {
			GLRoutePreview result = new GLRoutePreview {Generation = generation, RouteFile = routeFile, Full = fullPreview};
			try {
				if (!EnsureGLPlugins()) {
					throw new Exception("Unable to load the required plugins- Please reinstall OpenBVE");
				}
				Game.Reset(false);
				RouteInterface routeInterface = Program.CurrentHost.Plugins.Select(x => x.Route).FirstOrDefault(x => x != null && x.CanLoadRoute(routeFile));
				if (routeInterface == null) {
					throw new Exception($"No plugins capable of loading route file {routeFile} were found.");
				}
				object route = (object)Program.CurrentRoute;
				string railwayFolder = Program.FileSystem.GetRailwayFolder(routeFile, Application.StartupPath);
				string objectFolder = Path.CombineDirectory(railwayFolder, "Object");
				string soundFolder = Path.CombineDirectory(railwayFolder, "Sound");
				routeInterface.RouteVariantIndex = variant;
				if (!routeInterface.LoadRoutePreview(routeFile, encoding, null, objectFolder, soundFolder, fullPreview, ref route)) {
					throw routeInterface.LastException ?? new Exception($"An unknown error was encountered whilst attempting to parser the route file {routeFile}");
				}
				Program.CurrentRoute = (CurrentRoute)route;
				result.Description = Program.CurrentRoute.Comment;
				result.ImagePath = ResolveGLRouteImagePath(routeFile);
				result.Variants = routeInterface.GetRouteVariants(routeFile) ?? Array.Empty<string>();
				result.DefaultTrainFolder = Loading.GetDefaultTrainFolder(routeFile);
			} catch (Exception ex) {
				result.Error = ex;
			}
			if (generation == glPreviewGeneration) {
				glPendingRoute = result;
			}
		}

		private string ResolveGLRouteImagePath(string routeFile) {
			try {
				if (!string.IsNullOrEmpty(Program.CurrentRoute.Image)) {
					string candidate = Path.IsPathRooted(Program.CurrentRoute.Image)
						? Program.CurrentRoute.Image
						: Path.CombineFile(Path.GetDirectoryName(routeFile), Program.CurrentRoute.Image);
					if (File.Exists(candidate)) {
						return candidate;
					}
				}
				string[] extensions = {".png", ".bmp", ".gif", ".tiff", ".tif", ".jpeg", ".jpg"};
				foreach (string ext in extensions) {
					string candidate = Path.CombineFile(Path.GetDirectoryName(routeFile), System.IO.Path.GetFileNameWithoutExtension(routeFile) + ext);
					if (File.Exists(candidate)) {
						return candidate;
					}
				}
			} catch {
				// fall through to the default image
			}
			return Path.CombineFile(Program.FileSystem.GetDataFolder("Menu"), "route_unknown.png");
		}

		private void ApplyGLPendingRoute() {
			GLRoutePreview pending = glPendingRoute;
			if (pending == null || pending.Generation != glPreviewGeneration) {
				return;
			}
			glPendingRoute = null;
			if (pending.Error != null) {
				glRouteDescription.Text = pending.Error.Message;
				SetGLRectImage(glRouteDetailImage, LoadImage(Program.FileSystem.GetDataFolder("Menu"), "route_error.png"));
				glRouteFile = null;
				glVariantRow.IsVisible = false;
				return;
			}
			string description = pending.Description ?? string.Empty;
			glRouteDescription.Text = WrapDescriptionText(description.Length != 0 ? description : System.IO.Path.GetFileNameWithoutExtension(pending.RouteFile));
			glRouteEncodingPreview.Text = glRouteDescription.Text;
			Image img = null;
			try {
				if (!string.IsNullOrEmpty(pending.ImagePath) && File.Exists(pending.ImagePath)) {
					using (FileStream fs = new FileStream(pending.ImagePath, FileMode.Open, FileAccess.Read)) {
						img = new Bitmap(fs);
					}
				}
			} catch {
				img = null;
			}
			SetGLRectImage(glRouteDetailImage, img);
			// Variants
			string[] variants = pending.Variants ?? Array.Empty<string>();
			List<string> variantItems = new List<string> {Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"start", "route_settings_variant_auto"})};
			variantItems.AddRange(variants.Select(TruncatePathForDisplay));
			glRouteVariantDropdown.Items.Clear();
			glRouteVariantDropdown.Items.AddRange(variantItems);
			glRouteVariantDropdown.SelectedIndex = Math.Min(variantItems.Count - 1, Math.Max(0, glRouteVariant + 1));
			glVariantRow.IsVisible = variants.Length > 0 && glRouteDetailTab == 0;
			glVariantLabel.Text = labelRouteVariant.Text;

			if (pending.Full) {
				glRouteFullLoaded = true;
				glRouteFullLoading = false;
				if (glRouteDetailTab == 1) {
					glPendingDrawMap = true;
				} else if (glRouteDetailTab == 2) {
					glPendingDrawGradient = true;
				}
			} else {
				glRouteFullLoaded = false;
				glRouteDetailTab = 0;
			}
			if (glTrainDefault.Checked) {
				ShowGLDefaultTrain(pending.DefaultTrainFolder);
			}
		}

		private void SetGLRectImage(GLTextureRect rect, Image image) {
			if (image == null) {
				rect.Texture = null;
				glStartImageSizes.Remove(rect);
				glStartRectImages.Remove(rect);
				return;
			}
			try {
				Bitmap bmp = image as Bitmap ?? new Bitmap(image);
				if (!ReferenceEquals(image, bmp)) {
					glStartBitmaps.Add(bmp);
				}
				Texture tex = glStartRenderer.TextureManager.RegisterTexture(bmp);
				glStartRenderer.TextureManager.LoadTexture(ref tex, OpenGlTextureWrapMode.ClampClamp, 0, Interface.CurrentOptions.Interpolation, Interface.CurrentOptions.AnisotropicFilteringLevel);
				rect.Texture = tex;
				glStartImageSizes[rect] = new Size(Math.Max(1, bmp.Width), Math.Max(1, bmp.Height));
				glStartRectImages[rect] = bmp;
			} catch {
				rect.Texture = null;
			}
		}

		private void DrawGLRouteIllustrationIfPending() {
			if (glPendingDrawMap || glPendingDrawGradient) {
				bool isMap = glPendingDrawMap;
				glPendingDrawMap = false;
				glPendingDrawGradient = false;
				try {
					int w = Math.Max(320, (int)glRouteDetailImage.Size.X);
					int h = Math.Max(180, (int)glRouteDetailImage.Size.Y);
					Bitmap bmp;
					lock (BaseRenderer.GdiPlusLock) {
						bmp = isMap
							? Illustrations.CreateRouteMap(w, h, false, out _, font: Program.Renderer.Fonts.NormalFont.Font)
							: Illustrations.CreateRouteGradientProfile(w, h, false, font: Program.Renderer.Fonts.NormalFont.Font);
					}
					if (isMap) {
						glRouteMapBitmap?.Dispose();
						glRouteMapBitmap = bmp;
					} else {
						glRouteGradientBitmap?.Dispose();
						glRouteGradientBitmap = bmp;
					}
					SetGLRectImage(glRouteDetailImage, bmp);
				} catch (Exception ex) {
					glRouteDescription.Text = ex.Message;
					glRouteDetailTab = 0;
				}
			}
		}

		private void ShowGLEnlargedRouteImage(bool isMap) {
			if (glRouteFile == null || (isMap ? glRouteMapBitmap : glRouteGradientBitmap) == null) {
				return;
			}
			try {
				Bitmap image;
				lock (BaseRenderer.GdiPlusLock) {
					Font normalFont = Program.Renderer.Fonts.NormalFont.Font;
					using (Font largeFont = new Font(normalFont.FontFamily, normalFont.Size * 2.0f)) {
						image = isMap
							? Illustrations.CreateRouteMap(1280, 720, false, out _, font: largeFont)
							: Illustrations.CreateRouteGradientProfile(1280, 720, false, font: largeFont);
					}
				}
				using (image) {
					FormImage.ShowImageDialog(image, isMap, glRouteFile);
				}
			} catch {
				FormImage.ShowImageDialog(isMap ? glRouteMapBitmap : glRouteGradientBitmap, isMap, glRouteFile);
			}
		}

		private int FindEncodingCodepageIndex(int codepage) {
			for (int i = 1; i < EncodingCodepages.Length; i++) {
				if (EncodingCodepages[i] == codepage) {
					return i;
				}
			}
			System.Media.SystemSounds.Hand.Play();
			return -1;
		}

		private void ApplyGLRouteEncodingIndex(int index) {
			if (index < 0 || index >= EncodingCodepages.Length || glRouteFile == null) {
				return;
			}
			glAppliedRouteEncodingIndex = index;
			glRouteEncodingDropdown.SelectedIndex = index;
			glRouteEncoding = Encoding.GetEncoding(EncodingCodepages[index]);
			// Mirror the WinForms per-file encoding cache
			if (index == 0) {
				for (int j = 0; j < Interface.CurrentOptions.RouteEncodings.Length; j++) {
					if (Interface.CurrentOptions.RouteEncodings[j].Value == glRouteFile) {
						Interface.CurrentOptions.RouteEncodings[j] = Interface.CurrentOptions.RouteEncodings[Interface.CurrentOptions.RouteEncodings.Length - 1];
						Array.Resize(ref Interface.CurrentOptions.RouteEncodings, Interface.CurrentOptions.RouteEncodings.Length - 1);
						break;
					}
				}
			} else {
				int j;
				for (j = 0; j < Interface.CurrentOptions.RouteEncodings.Length; j++) {
					if (Interface.CurrentOptions.RouteEncodings[j].Value == glRouteFile) {
						Interface.CurrentOptions.RouteEncodings[j].Codepage = (TextEncoding.Encoding)EncodingCodepages[index];
						break;
					}
				}
				if (j == Interface.CurrentOptions.RouteEncodings.Length) {
					Array.Resize(ref Interface.CurrentOptions.RouteEncodings, j + 1);
					Interface.CurrentOptions.RouteEncodings[j].Codepage = (TextEncoding.Encoding)EncodingCodepages[index];
					Interface.CurrentOptions.RouteEncodings[j].Value = glRouteFile;
				}
			}
			SelectGLRoute(glRouteFile, userSelectedEncoding: true);
		}

		// ===== native train preview =====

		private void ClearGLTrain() {
			glTrainFile = null;
			glTrainImage.Texture = null;
			glStartImageSizes.Remove(glTrainImage);
			glStartRectImages.Remove(glTrainImage);
			glTrainDescription.Text = string.Empty;
			glTrainEncodingPreview.Text = string.Empty;
		}

		private void SelectGLTrainEntry(GLEntry entry) {
			if (entry == null || string.IsNullOrEmpty(entry.Tag)) {
				ClearGLTrain();
				return;
			}
			string t = entry.Tag;
			if (t.EndsWith(".con", StringComparison.InvariantCultureIgnoreCase)) {
				SelectGLTrain(t);
				return;
			}
			if (Directory.Exists(t) && IsGLTrainFolder(t)) {
				SelectGLTrain(t);
				glTrainDefault.Checked = false;
			} else {
				ClearGLTrain();
			}
		}

		private void SelectGLTrain(string trainFolder) {
			if (!EnsureGLPlugins()) {
				ClearGLTrain();
				return;
			}
			foreach (ContentLoadingPlugin plugin in Program.CurrentHost.Plugins) {
				if (plugin.Train == null || !plugin.Train.CanLoadTrain(trainFolder)) {
					continue;
				}
				glTrainFile = trainFolder;
				DetectGLTrainEncoding(trainFolder);
				glTrainDescription.Text = WrapDescriptionText(plugin.Train.GetDescription(trainFolder, glTrainEncoding));
				glTrainEncodingPreview.Text = glTrainDescription.Text;
				string trainImage = plugin.Train.GetImage(trainFolder);
				Image img = null;
				try {
					if (!string.IsNullOrEmpty(trainImage) && File.Exists(trainImage)) {
						img = Image.FromFile(trainImage);
					}
				} catch {
					img = null;
				}
				SetGLRectImage(glTrainImage, img);
				return;
			}
			ClearGLTrain();
		}

		private void DetectGLTrainEncoding(string trainFolder) {
			string descriptionFile = Path.CombineFile(trainFolder, "train.txt");
			if (!File.Exists(descriptionFile)) {
				descriptionFile = Path.CombineFile(trainFolder, "readme.txt");
			}
			if (!File.Exists(descriptionFile)) {
				descriptionFile = Path.CombineFile(trainFolder, "read me.txt");
			}
			glTrainEncoding = TextEncoding.GetSystemEncodingFromFile(descriptionFile);
			SetGLEncodingDropdownItems(glTrainEncodingDropdown, glTrainEncoding);
			for (int i = 0; i < Interface.CurrentOptions.TrainEncodings.Length; i++) {
				if (Interface.CurrentOptions.TrainEncodings[i].Value == trainFolder) {
					for (int j = 1; j < EncodingCodepages.Length; j++) {
						if ((TextEncoding.Encoding)EncodingCodepages[j] == Interface.CurrentOptions.TrainEncodings[i].Codepage) {
							glTrainEncodingDropdown.SelectedIndex = j;
							glTrainEncoding = Encoding.GetEncoding(EncodingCodepages[j]);
							break;
						}
					}
					break;
				}
			}
			glAppliedTrainEncodingIndex = glTrainEncodingDropdown.SelectedIndex;
		}

		private void ApplyGLTrainEncodingIndex(int index) {
			if (index < 0 || index >= EncodingCodepages.Length || glTrainFile == null) {
				return;
			}
			glAppliedTrainEncodingIndex = index;
			glTrainEncodingDropdown.SelectedIndex = index;
			glTrainEncoding = Encoding.GetEncoding(EncodingCodepages[index]);
			if (index == 0) {
				for (int j = 0; j < Interface.CurrentOptions.TrainEncodings.Length; j++) {
					if (Interface.CurrentOptions.TrainEncodings[j].Value == glTrainFile) {
						Interface.CurrentOptions.TrainEncodings[j] = Interface.CurrentOptions.TrainEncodings[Interface.CurrentOptions.TrainEncodings.Length - 1];
						Array.Resize(ref Interface.CurrentOptions.TrainEncodings, Interface.CurrentOptions.TrainEncodings.Length - 1);
						break;
					}
				}
			} else {
				int j;
				for (j = 0; j < Interface.CurrentOptions.TrainEncodings.Length; j++) {
					if (Interface.CurrentOptions.TrainEncodings[j].Value == glTrainFile) {
						Interface.CurrentOptions.TrainEncodings[j].Codepage = (TextEncoding.Encoding)EncodingCodepages[index];
						break;
					}
				}
				if (j == Interface.CurrentOptions.TrainEncodings.Length) {
					Array.Resize(ref Interface.CurrentOptions.TrainEncodings, j + 1);
					Interface.CurrentOptions.TrainEncodings[j].Codepage = (TextEncoding.Encoding)EncodingCodepages[index];
					Interface.CurrentOptions.TrainEncodings[j].Value = glTrainFile;
				}
			}
			SelectGLTrain(glTrainFile);
		}

		private void ShowGLDefaultTrain(string defaultTrainFolder = null) {
			string trainFolder = defaultTrainFolder ?? (glRouteFile != null ? Loading.GetDefaultTrainFolder(glRouteFile) : null);
			if (!string.IsNullOrEmpty(trainFolder)) {
				SelectGLTrain(trainFolder);
				return;
			}
			glTrainFile = null;
			string text;
			Image image;
			if (!string.IsNullOrEmpty(Interface.CurrentOptions.TrainDownloadLocation)) {
				text = (Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"start", "train_notfound_download"}) + Interface.CurrentOptions.TrainDownloadLocation).ConvertNewlinesToCrLf();
				text = text.Replace("[train]", Interface.CurrentOptions.TrainName);
				image = LoadImage(Program.FileSystem.GetDataFolder("Menu"), "train_link.png");
			} else {
				text = (Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"start", "train_notfound"}) + Interface.CurrentOptions.TrainName).ConvertNewlinesToCrLf();
				image = LoadImage(Program.FileSystem.GetDataFolder("Menu"), "train_error.png");
			}
			glTrainDescription.Text = WrapDescriptionText(text);
			SetGLRectImage(glTrainImage, image);
		}

		private void StartGLGame() {
			if (glRouteFile == null || glTrainFile == null) {
				System.Media.SystemSounds.Exclamation.Play();
				return;
			}
			if (!EnsureGLPlugins()) {
				System.Media.SystemSounds.Exclamation.Play();
				return;
			}
			bool canLoadRoute = false, canLoadTrain = false;
			foreach (ContentLoadingPlugin plugin in Program.CurrentHost.Plugins) {
				if (!canLoadRoute && plugin.Route != null && plugin.Route.CanLoadRoute(glRouteFile)) {
					canLoadRoute = true;
				}
				if (!canLoadTrain && plugin.Train != null && plugin.Train.CanLoadTrain(glTrainFile)) {
					canLoadTrain = true;
				}
			}
			if (!canLoadRoute || !canLoadTrain) {
				System.Media.SystemSounds.Exclamation.Play();
				return;
			}
			Result.RouteFile = glRouteFile;
			Result.TrainFolder = glTrainFile;
			Result.RouteVariant = glRouteVariant;
			Result.RouteEncoding = glRouteEncoding;
			Result.TrainEncoding = glTrainEncoding;
			Result.ReverseConsist = glReverseConsist.Checked;
			if (glModeDropdown.SelectedIndex >= 0) {
				Interface.CurrentOptions.GameMode = (GameMode)glModeDropdown.SelectedIndex;
			}
			Result.Start = true;
			buttonClose_Click(StartGame, EventArgs.Empty);
			Application.DoEvents();
		}

		// ===== per-frame application of native state =====

		private void ApplyGLStartPageState() {
			glStartHeader.Text = labelStartTitle.Text;
			glRouteSection.HeaderText = labelRoute.Text;
			glTrainSection.HeaderText = labelTrain.Text;

			ApplyGLPendingRoute();
			DrawGLRouteIllustrationIfPending();

			// Route section tab / path changes
			if (glRouteSection.SelectedTab != glAppliedRouteTab) {
				glAppliedRouteTab = glRouteSection.SelectedTab;
				PopulateGLRouteList();
			}
			glRouteSection.PathVisible = glRouteSection.SelectedTab == 0;
			if (glRouteSection.PathVisible && glRouteSection.PathDropdown.SelectedIndex != glAppliedRoutePathIndex && glRouteSection.PathDropdown.SelectedIndex >= 0 && glRouteSection.PathDropdown.SelectedIndex < glRouteSection.PathDropdown.Items.Count) {
				glAppliedRoutePathIndex = glRouteSection.PathDropdown.SelectedIndex;
				string target = glRouteSection.PathDropdown.Items[glRouteSection.PathDropdown.SelectedIndex];
				// Items are tail-truncated for display; match back to the real folder
				foreach (string candidate in new[] {glRouteFolder}.Concat(Interface.CurrentOptions.RecentlyUsedRoutes.Select(r => Path.GetDirectoryName(r)))) {
					if (!string.IsNullOrEmpty(candidate) && TruncatePathForDisplay(candidate) == target) {
						NavigateGLRouteFolder(candidate);
						break;
					}
				}
			}

			// Train section tab / path changes
			if (glTrainSection.SelectedTab != glAppliedTrainTab) {
				glAppliedTrainTab = glTrainSection.SelectedTab;
				PopulateGLTrainList();
			}
			glTrainSection.PathVisible = glTrainSection.SelectedTab == 0;
			if (glTrainSection.PathVisible && glTrainSection.PathDropdown.SelectedIndex != glAppliedTrainPathIndex && glTrainSection.PathDropdown.SelectedIndex >= 0 && glTrainSection.PathDropdown.SelectedIndex < glTrainSection.PathDropdown.Items.Count) {
				glAppliedTrainPathIndex = glTrainSection.PathDropdown.SelectedIndex;
				string target = glTrainSection.PathDropdown.Items[glTrainSection.PathDropdown.SelectedIndex];
				foreach (string candidate in new[] {glTrainFolder}.Concat(Interface.CurrentOptions.RecentlyUsedTrains.Select(r => Path.GetDirectoryName(r)))) {
					if (!string.IsNullOrEmpty(candidate) && TruncatePathForDisplay(candidate) == target) {
						NavigateGLTrainFolder(candidate);
						break;
					}
				}
			}
			bool trainDefaultVisible = glTrainSection.SelectedTab == 2;
			glTrainDefault.IsVisible = trainDefaultVisible;
			glTrainSection.List.IsVisible = !trainDefaultVisible;

			// Route detail tabs + variant
			for (int i = 0; i < glRouteDetailTabButtons.Length; i++) {
				glRouteDetailTabButtons[i].Selected = i == glRouteDetailTab;
			}
			bool variantVisible = glRouteDetailTab == 0 && glRouteVariantDropdown.Items.Count > 1;
			glVariantRow.IsVisible = variantVisible;
			if (glRouteDetailTab == 0 && glRouteVariantDropdown.Items.Count > 1 && glRouteVariantDropdown.SelectedIndex != glRouteVariant + 1) {
				glRouteVariant = glRouteVariantDropdown.SelectedIndex - 1;
				if (glRouteFile != null) {
					SelectGLRoute(glRouteFile, userSelectedEncoding: true);
				}
			}
			glRouteDescription.IsVisible = glRouteDetailTab == 0;
			glRouteDetailImage.IsVisible = glRouteDetailTab != 3;
			glExportRow.IsVisible = glRouteDetailTab == 1 || glRouteDetailTab == 2;
			glRouteSettings.IsVisible = glRouteDetailTab == 3;
			if (glRouteDetailTab == 1 && glRouteMapBitmap != null) {
				SetGLRectImage(glRouteDetailImage, glRouteMapBitmap);
			} else if (glRouteDetailTab == 2 && glRouteGradientBitmap != null) {
				SetGLRectImage(glRouteDetailImage, glRouteGradientBitmap);
			}
			if ((glRouteDetailTab == 1 || glRouteDetailTab == 2) && !glRouteFullLoaded && !glRouteFullLoading && glRouteFile != null) {
				glRouteFullLoading = true;
				int generation = ++glPreviewGeneration;
				string file = glRouteFile;
				Encoding encoding = glRouteEncoding;
				int variant = glRouteVariant;
				Task.Run(() => LoadGLRoutePreviewGL(generation, file, encoding, variant, fullPreview: true));
			}
			if (glRouteDetailTab == 3) {
				glCompatLabel.Text = labelCompatibilitySignalSet.Text;
				if (glCompatDropdown.Items.Count == 0) {
					glCompatDropdown.Items.AddRange(compatibilitySignals.Keys.ToArray());
				}
				if (glCompatDropdown.SelectedIndex >= 0 && glCompatDropdown.SelectedIndex < glCompatDropdown.Items.Count) {
					string name = glCompatDropdown.Items[glCompatDropdown.SelectedIndex];
					if (compatibilitySignals.TryGetValue(name, out string compatPath)) {
						Interface.CurrentOptions.CurrentCompatibilitySignalSet = compatPath;
					}
				}
				glRouteEncodingLabel.Text = labelRouteEncoding.Text;
				glRouteEncodingButtons.IsVisible = panelRouteEncoding.Visible;
				glRouteEncodingPreview.Text = glRouteDescription.Text;
			}

			// Train details tabs
			for (int i = 0; i < glTrainDetailTabButtons.Length; i++) {
				glTrainDetailTabButtons[i].Selected = i == glTrainDetailTab;
			}
			bool trainSettings = glTrainDetailTab == 1;
			glTrainImage.IsVisible = !trainSettings;
			glTrainDescription.IsVisible = !trainSettings;
			glReverseConsistLabel.IsVisible = trainSettings;
			glReverseConsist.IsVisible = trainSettings;
			glTrainEncodingLabel.IsVisible = trainSettings;
			glTrainEncodingDropdown.IsVisible = trainSettings;
			glTrainEncodingButtons.IsVisible = trainSettings && panelTrainEncoding.Visible;
			glTrainEncodingPreview.IsVisible = trainSettings;
			if (trainSettings) {
				glReverseConsistLabel.Text = labelReverseConsist.Text;
				glTrainEncodingLabel.Text = labelTrainEncoding.Text;
			}

			// Encoding dropdown polls (in case of button clicks handled above, this keeps state)
			glModeLabel.Text = labelMode.Text;
			if (glModeDropdown.Items.Count == 0) {
				glModeDropdown.Items.AddRange(new[] {
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"mode", "arcade"}),
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"mode", "normal"}),
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"mode", "expert"})
				});
				glModeDropdown.SelectedIndex = Interface.CurrentOptions.GameMode == GameMode.Arcade ? 0 : Interface.CurrentOptions.GameMode == GameMode.Expert ? 2 : 1;
			}
			glStartButton.Text = buttonStart.Text;
			glStartButton.Enabled = glRouteFile != null && glTrainFile != null;

			// Encoding dropdown picks made in GL
			if (glRouteEncodingDropdown.SelectedIndex != glAppliedRouteEncodingIndex) {
				ApplyGLRouteEncodingIndex(glRouteEncodingDropdown.SelectedIndex);
			}
			if (glTrainEncodingDropdown.SelectedIndex != glAppliedTrainEncodingIndex) {
				ApplyGLTrainEncodingIndex(glTrainEncodingDropdown.SelectedIndex);
			}
		}

		private static string WrapDescriptionText(string text) {
			if (string.IsNullOrEmpty(text)) {
				return string.Empty;
			}
			const int maxChars = 34;
			string[] lines = text.Replace("\r\n", "\n").Split('\n');
			List<string> wrapped = new List<string>();
			foreach (string line in lines) {
				string remaining = line;
				while (remaining.Length > maxChars) {
					int cut = remaining.LastIndexOf(' ', maxChars);
					if (cut <= 0) {
						cut = maxChars;
					}
					wrapped.Add(remaining.Substring(0, cut).TrimEnd());
					remaining = remaining.Substring(cut).TrimStart();
				}
				wrapped.Add(remaining);
			}
			return string.Join("\n", wrapped);
		}

		private void LayoutGLStartPage(int width, int height) {
			const float pad = 12f;
			glStartRoot.Size = new Vector2(width, height);
			glStartHeader.Location = new Vector2(pad, 10);
			glStartHeader.Size = new Vector2(width - pad * 2, 28);

			float availTop = 48f;
			float availHeight = Math.Max(0f, height - availTop - 48f);
			float routeHeight = availHeight * 0.56f;
			float trainTop = availTop + routeHeight + 10f;
			float trainHeight = Math.Max(0f, availHeight - routeHeight - 10f);

			glRouteSection.Location = new Vector2(pad, availTop);
			glRouteSection.Size = new Vector2(width - pad * 2, routeHeight);
			glRouteSection.PerformLayout();
			LayoutGLRouteDetails();

			float trainWidth = (width - pad * 2 - 10f) * 0.62f;
			glTrainSection.Location = new Vector2(pad, trainTop);
			glTrainSection.Size = new Vector2(trainWidth, trainHeight);
			glTrainSection.PerformLayout();

			float detailsX = pad + trainWidth + 10f;
			float detailsWidth = Math.Max(0f, width - pad - detailsX);
			glTrainDetailsPanel.Location = new Vector2(detailsX, trainTop);
			glTrainDetailsPanel.Size = new Vector2(detailsWidth, trainHeight);
			glTrainDetailTabRow.Location = new Vector2(detailsX + 8, trainTop + 8);
			glTrainDetailTabRow.Size = new Vector2(Math.Max(0f, detailsWidth - 16), 24);
			glTrainDetailTabRow.PerformLayout();

			float innerY = trainTop + 40;
			float trainImageWidth = detailsWidth * 0.45f;
			glTrainImage.Location = new Vector2(detailsX + 8, innerY);
			glTrainImage.Size = new Vector2(trainImageWidth, Math.Max(0f, trainHeight - 48));
			glTrainDescription.Location = new Vector2(detailsX + 16 + trainImageWidth, innerY);
			glTrainDescription.Size = new Vector2(Math.Max(0f, detailsWidth - trainImageWidth - 24), Math.Max(0f, trainHeight - 48));

			glReverseConsistLabel.Location = new Vector2(detailsX + 8, innerY);
			glReverseConsistLabel.Size = new Vector2(180, 20);
			glReverseConsist.Location = new Vector2(detailsX + 196, innerY);
			glReverseConsist.Size = new Vector2(20, 20);
			glTrainEncodingLabel.Location = new Vector2(detailsX + 8, innerY + 28);
			glTrainEncodingLabel.Size = new Vector2(140, 24);
			glTrainEncodingDropdown.Location = new Vector2(detailsX + 156, innerY + 28);
			glTrainEncodingDropdown.Size = new Vector2(180, 24);
			glTrainEncodingButtons.Location = new Vector2(detailsX + 8, innerY + 60);
			glTrainEncodingButtons.Size = new Vector2(Math.Max(0f, detailsWidth - 16), 24);
			glTrainEncodingPreview.Location = new Vector2(detailsX + 8, innerY + 92);
			glTrainEncodingPreview.Size = new Vector2(Math.Max(0f, detailsWidth - 16), 28);

			glTrainDefault.Location = new Vector2(pad + 8, trainTop + 92);
			glTrainDefault.Size = new Vector2(220, 20);

			float bottomY = height - 40;
			glModeLabel.Location = new Vector2(pad, bottomY + 2);
			glModeLabel.Size = new Vector2(140, 24);
			glModeDropdown.Location = new Vector2(pad + 148, bottomY);
			glModeDropdown.Size = new Vector2(180, 24);
			glStartButton.Location = new Vector2(width - pad - 120, bottomY - 2);
			glStartButton.Size = new Vector2(120, 28);
		}

		private void LayoutGLRouteDetails() {
			GLPanel details = glRouteSection.DetailsContainer;
			float x = (float)details.Location.X;
			float y = (float)details.Location.Y;
			float w = (float)details.Size.X;
			float h = (float)details.Size.Y;
			bool variantVisible = glRouteDetailTab == 0 && glVariantRow.IsVisible;

			glRouteDetailTabRow.Location = new Vector2(x, y);
			glRouteDetailTabRow.Size = new Vector2(w, 24);
			glRouteDetailTabRow.PerformLayout();

			float cy = y + 30;
			float imageHeight = variantVisible ? 118 : 140;
			glRouteDetailImage.Location = new Vector2(x, cy);
			glRouteDetailImage.Size = new Vector2(w, imageHeight);
			cy += imageHeight + 6;

			if (glRouteDetailTab == 0) {
				float descHeight = Math.Max(0f, y + h - cy - (variantVisible ? 30 : 0));
				glRouteDescription.Location = new Vector2(x, cy);
				glRouteDescription.Size = new Vector2(w, descHeight);
				cy += descHeight + 6;
			}
			if (variantVisible) {
				glVariantRow.Location = new Vector2(x, cy);
				glVariantRow.Size = new Vector2(w, 24);
				glVariantRow.PerformLayout();
				cy += 30;
			}
			if (glRouteDetailTab == 1 || glRouteDetailTab == 2) {
				glExportRow.Location = new Vector2(x, cy);
				glExportRow.Size = new Vector2(w, 26);
				glExportRow.PerformLayout();
			}
			if (glRouteDetailTab == 3) {
				glRouteSettings.Location = new Vector2(x, cy);
				glRouteSettings.Size = new Vector2(w, Math.Max(0f, y + h - cy));
				glCompatRow.Location = new Vector2(x, cy);
				glCompatRow.Size = new Vector2(w, 24);
				glCompatRow.PerformLayout();
				glRouteEncodingRow.Location = new Vector2(x, cy + 30);
				glRouteEncodingRow.Size = new Vector2(w, 24);
				glRouteEncodingRow.PerformLayout();
				glRouteEncodingButtons.Location = new Vector2(x, cy + 60);
				glRouteEncodingButtons.Size = new Vector2(w, 24);
				glRouteEncodingButtons.PerformLayout();
				glRouteEncodingPreview.Location = new Vector2(x, cy + 90);
				glRouteEncodingPreview.Size = new Vector2(w, 28);
			}
		}

		// Letterbox-fit an image rect to its texture aspect (like PictureBox Zoom)
		private void FitGLImage(GLTextureRect rect) {
			if (rect.Texture == null || !glStartImageSizes.TryGetValue(rect, out Size texSize)) {
				return;
			}
			double availW = rect.Size.X;
			double availH = rect.Size.Y;
			if (availW <= 0 || availH <= 0) {
				return;
			}
			double scale = Math.Min(availW / texSize.Width, availH / texSize.Height);
			double fitW = texSize.Width * scale;
			double fitH = texSize.Height * scale;
			rect.Location = new Vector2(rect.Location.X + (availW - fitW) / 2.0, rect.Location.Y + (availH - fitH) / 2.0);
			rect.Size = new Vector2(fitW, fitH);
		}

		private void GlStartControlPaint(object sender, PaintEventArgs e) {
			if (!glStartReady || glStartFailed) {
				return;
			}
			try {
				glStartControl.MakeCurrent();
				int pw = glStartControl.ClientSize.Width;
				int ph = glStartControl.ClientSize.Height;
				if (pw <= 0 || ph <= 0) {
					return;
				}
				float scale = (float)glStartRenderer.ScaleFactor.X;
				int layoutWidth = (int)(pw * scale);
				int layoutHeight = (int)(ph * scale);
				if (glStartRenderer.Screen.Width != layoutWidth || glStartRenderer.Screen.Height != layoutHeight) {
					glStartRenderer.Screen.Width = layoutWidth;
					glStartRenderer.Screen.Height = layoutHeight;
					glStartRenderer.Rectangle.Update();
					glStartRenderer.OpenGlString.Update();
				}
				GL.Viewport(0, 0, pw, ph);
				Color128 bg = GLTheme.PanelBackground;
				GL.ClearColor(bg.R, bg.G, bg.B, bg.A);
				GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

				BaseRenderer renderer = glStartRenderer;
				renderer.PushMatrix(MatrixMode.Projection);
				Matrix4D.CreateOrthographicOffCenter(0.0f, layoutWidth, layoutHeight, 0.0f, -1.0f, 1.0f, out renderer.CurrentProjectionMatrix);
				renderer.PushMatrix(MatrixMode.Modelview);
				renderer.CurrentViewMatrix = Matrix4D.Identity;

				glStartRoot.Size = new Vector2(layoutWidth, layoutHeight);
				ApplyGLStartPageState();
				LayoutGLStartPage(layoutWidth, layoutHeight);
				FitGLImage(glRouteDetailImage);
				FitGLImage(glTrainImage);
				glStartRoot.Draw();

				renderer.PopMatrix(MatrixMode.Modelview);
				renderer.PopMatrix(MatrixMode.Projection);
				glStartControl.SwapBuffers();
			} catch (Exception ex) {
				FailGLStartPage(ex);
			}
		}

		private void FailGLStartPage(Exception ex) {
			if (glStartFailed) {
				return;
			}
			glStartFailed = true;
			glStartReady = false;
			try {
				Program.FileSystem.AppendToLogFile("GL start page failed, using WinForms start page instead: " + ex);
			} catch {
				// ignored
			}
			if (glStartControl != null) {
				glStartControl.Visible = false;
			}
			if (glWinFormsStartControls != null) {
				foreach (System.Windows.Forms.Control c in glWinFormsStartControls) {
					c.Visible = true;
				}
			}
		}

		private void GlStartOnClosed(object sender, EventArgs e) {
			try {
				if (glStartRenderer != null && glStartControl != null && !glStartControl.IsDisposed) {
					glStartControl.MakeCurrent();
					glStartRenderer.VisibilityThreadShouldRun = false;
					glStartRenderer.DeInitialize();
				}
			} catch {
				// The GL context may already be gone; nothing useful to do.
			}
		}
	}
}
