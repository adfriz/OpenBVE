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
		// GLUI start page: native GLUI implementation (no WinForms mirroring, no
		// WinForms fallback). Browsing, preview loading
		// (RouteInterface.LoadRoutePreview), map/gradient generation and Start
		// handling all live here; strings come from Translations directly, initial
		// folders from options, and the legacy WinForms start controls are removed
		// from panelStart at setup.
		private OpenTK.GLControl glStartControl;
		private NewRenderer glStartRenderer;
		private GLPanelContainer glStartRoot;
		// Composed GLUI prefabs (LibRender2/GLUI): toolbar, route/train details, footer.
		// The gl* control fields below are aliases to the components' child controls.
		private GLStartToolbar glToolbar;
		private GLRouteDetailsPanel glRouteDetails;
		private GLTrainDetailsPanel glTrainDetails;
		private GLStartFooter glFooter;
		private GLLabel glSortLabel;
		private GLDropdown glSortDropdown;
		private GLLabel glViewLabel;
		private GLDropdown glViewDropdown;
		private GLLabel glCountsLabel;
		private GLButton glRefreshButton;
		private GLBrowserSection glRouteSection;
		private GLBrowserSection glTrainSection;
		private GLLabel glRouteScenarioLabel;
		private GLLabel glTrainSelectedLabel;
		private GLButton glTrainDefaultButton;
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
		private GLTrainDetailsPanel glTrainDetailsPanel;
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
			internal string Badge;
			internal Color128? BadgeColor;
			internal string[] Lines;
			internal bool IsFolder => string.IsNullOrEmpty(Tag) || Directory.Exists(Tag);
		}

		private int glSortMode;
		private int glViewMode;
		private string glAppliedRouteSearch = string.Empty;
		private string glAppliedTrainSearch = string.Empty;
		private readonly List<GLEntry> glRouteShownEntries = new List<GLEntry>();
		private readonly List<GLEntry> glTrainShownEntries = new List<GLEntry>();

		private void GlStartPageOnLoad(object sender, EventArgs e) {
			SetupGLStartPage();
		}

		private void SetupGLStartPage() {
			try {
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
						glStartControl.Focus();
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
				// Keyboard forwarding (search boxes, list navigation): WinForms host -> GLUI focused control.
				glStartControl.TabStop = false;
				glStartControl.PreviewKeyDown += (s, e) => {
					if (!glStartReady) return;
					if (e.KeyCode == Keys.Tab) {
						if (e.Shift) glStartRoot.MoveFocusPrevious();
						else glStartRoot.MoveFocusNext();
						e.IsInputKey = true;
						glStartControl.Invalidate();
					}
				};
				glStartControl.KeyDown += (s, e) => {
					if (!glStartReady || e.KeyCode == Keys.Tab) return;
					OpenTK.Input.Key? key = WinFormsKeyToOpenTK(e.KeyCode);
					if (key != null) {
						GLControl.FocusedControl?.KeyDown(key.Value);
						glStartControl.Invalidate();
					}
				};
				glStartControl.Resize += (s, e) => glStartControl.Invalidate();
				// GLUI-only start page: the legacy WinForms start controls are removed from
				// the panel outright (not merely hidden), so there is no WinForms fallback
				// to fall back to and no hidden-control state for the GL page to mirror.
				for (int i = panelStart.Controls.Count - 1; i >= 0; i--) {
					panelStart.Controls.RemoveAt(i);
				}
				panelStart.Controls.Add(glStartControl);
				glStartControl.BringToFront();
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
				// Renderer.Initialize registers textures, which needs the texture plugins loaded.
				// (The deleted WinForms population chain used to load them as a side effect.)
				EnsureGLPlugins();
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

			// Fully composed GLUI prefabs: root panel container (fills its child) ->
			// vertical box stack of toolbar / route section / train row / footer.
			// No manual coordinate layout in the host; each prefab lays out its interior.
			glStartRoot = GLUI.PanelContainer(renderer, panelStart.Width, panelStart.Height, 10f);
			glStartRoot.Location = new Vector2(0, 0);
			glStartRoot.Size = new Vector2(panelStart.Width, panelStart.Height);
			glStartRoot.CornerRadius = 0f;

			GLVBoxContainer column = GLUI.Column(renderer, 10f);
			glStartRoot.Children.Add(column);

			glToolbar = GLUI.StartToolbar(renderer, panelStart.Width);
			glToolbar.RefreshClicked += (s, e) => PopulateGLStartPage();
			glSortLabel = glToolbar.SortLabel;
			glSortDropdown = glToolbar.SortDropdown;
			glViewLabel = glToolbar.ViewLabel;
			glViewDropdown = glToolbar.ViewDropdown;
			glCountsLabel = glToolbar.CountsLabel;
			glRefreshButton = glToolbar.RefreshButton;
			column.Children.Add(glToolbar);
			GLUI.FillVertical(glToolbar);

			glRouteSection = GLUI.BrowserSection(renderer, 400, 300);
			glRouteSection.HasDetails = true;
			glRouteSection.ListWidthRatio = 0.52f;
			glRouteSection.ShowHeaderBar = true;
			glRouteSection.HeaderHeight = 30f;
			glRouteSection.SearchVisible = true;
			glRouteSection.UseCardList = true;
			glRouteSection.SearchBox.OnTextChanged += (s, e) => RefreshGLRouteShown();
			glRouteSection.SetTabs(new[] {GLStartText("start", "route_browse"), GLStartText("start", "route_recently"), GLStartText("packages", "list")});
			glRouteSection.HeaderText = GLStartText("start", "route");
			glRouteSection.ItemSelected += (s, index) => {
				GLEntry entry = index >= 0 && index < glRouteShownEntries.Count ? glRouteShownEntries[index] : null;
				if (entry != null && !string.IsNullOrEmpty(entry.Tag) && File.Exists(entry.Tag)) {
					SelectGLRoute(entry.Tag, userSelectedEncoding: false);
				} else {
					ClearGLRoute();
				}
			};
			glRouteSection.ItemActivated += (s, index) => {
				GLEntry entry = index >= 0 && index < glRouteShownEntries.Count ? glRouteShownEntries[index] : null;
				if (entry == null) return;
				if (entry.Tag == null || entry.Tag.Length == 0 || Directory.Exists(entry.Tag)) {
					NavigateGLRouteFolder(entry.Tag ?? string.Empty);
				}
			};
			GLUI.FillVertical(glRouteSection);
			GLUI.ExpandVertical(glRouteSection, 56f);
			glRouteSection.MinSize = new Vector2(0, 140);
			column.Children.Add(glRouteSection);

			// Route details: composed prefab filling the BrowserSection details panel.
			glRouteDetails = GLUI.RouteDetails(renderer);
			glRouteSection.DetailsContainer.Children.Add(glRouteDetails);
			glRouteDetails.SetTabs(new[] {GLStartText("start", "route_description"), GLStartText("start", "route_map"), GLStartText("start", "route_gradient"), GLStartText("start", "route_settings")});
			glRouteDetails.DetailTabChanged += (s, index) => glRouteDetailTab = index;
			glRouteDetails.ExportClicked += (s, e) => ShowGLEnlargedRouteImage(glRouteDetailTab == 2);
			glRouteDetails.EncodingShortcutClicked += (s, codepage) => ApplyGLRouteEncodingIndex(FindEncodingCodepageIndex(codepage));
			glRouteDetailTabRow = glRouteDetails.TabRow;
			glRouteDetailTabButtons = glRouteDetails.TabButtons;
			glRouteScenarioLabel = glRouteDetails.ScenarioLabel;
			glVariantRow = glRouteDetails.VariantRow;
			glVariantLabel = glRouteDetails.VariantLabel;
			glVariantLabel.Text = GLStartText("start", "route_settings_variant");
			glRouteVariantDropdown = glRouteDetails.VariantDropdown;
			glRouteDetailImage = glRouteDetails.DetailImage;
			glRouteDescription = glRouteDetails.Description;
			glExportRow = glRouteDetails.ExportRow;
			glRouteExportButton = glRouteDetails.ExportButton;
			glRouteSettings = glRouteDetails.SettingsPanel;
			glCompatRow = glRouteDetails.CompatRow;
			glCompatLabel = glRouteDetails.CompatLabel;
			glCompatDropdown = glRouteDetails.CompatDropdown;
			glRouteEncodingRow = glRouteDetails.EncodingRow;
			glRouteEncodingLabel = glRouteDetails.EncodingLabel;
			glRouteEncodingDropdown = glRouteDetails.EncodingDropdown;
			glRouteEncodingButtons = glRouteDetails.EncodingButtons;
			glRouteEncodingLatin1 = glRouteDetails.EncodingLatin1Button;
			glRouteEncodingBig5 = glRouteDetails.EncodingBig5Button;
			glRouteEncodingShiftJis = glRouteDetails.EncodingShiftJisButton;
			glRouteEncodingPreview = glRouteDetails.EncodingPreview;
			glRouteDetailImage.OnClick += (s, e) => {
				Bitmap bmp = glRouteDetailTab == 1 ? glRouteMapBitmap : glRouteDetailTab == 2 ? glRouteGradientBitmap : GetGLRectBitmap(glRouteDetailImage);
				if (bmp != null) {
					FormImage.ShowImageDialog(bmp);
				}
			};



			glTrainSection = GLUI.BrowserSection(renderer, 400, 200);
			glTrainSection.ShowHeaderBar = true;
			glTrainSection.HeaderHeight = 30f;
			glTrainSection.SearchVisible = true;
			glTrainSection.UseCardList = true;
			glTrainSection.SearchBox.OnTextChanged += (s, e) => RefreshGLTrainShown();
			glTrainSection.SetTabs(new[] {GLStartText("start", "train_browse"), GLStartText("start", "train_recently"), GLStartText("start", "train_default"), GLStartText("packages", "list")});
			glTrainSection.HeaderText = GLStartText("start", "train");
			glTrainSection.ItemSelected += (s, index) => {
				GLEntry entry = index >= 0 && index < glTrainShownEntries.Count ? glTrainShownEntries[index] : null;
				SelectGLTrainEntry(entry);
			};
			glTrainSection.ItemActivated += (s, index) => {
				GLEntry entry = index >= 0 && index < glTrainShownEntries.Count ? glTrainShownEntries[index] : null;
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
			// Train row: BrowserSection + composed train-details prefab, side by side in a box.
			GLHBoxContainer trainRow = GLUI.Row(renderer, 10f);
			GLUI.FillVertical(trainRow);
			GLUI.ExpandVertical(trainRow, 44f);
			trainRow.MinSize = new Vector2(0, 120);
			column.Children.Add(trainRow);

			GLUI.ExpandHorizontal(glTrainSection, 62f);
			glTrainSection.MinSize = new Vector2(280, 0);
			GLUI.FillHorizontal(glTrainSection);
			trainRow.Children.Add(glTrainSection);

			glTrainDetails = GLUI.TrainDetails(renderer);
			glTrainDetailsPanel = glTrainDetails;
			GLUI.ExpandHorizontal(glTrainDetails, 38f);
			glTrainDetails.MinSize = new Vector2(240, 0);
			GLUI.FillHorizontal(glTrainDetails);
			trainRow.Children.Add(glTrainDetails);
			glTrainDetails.SetTabs(new[] {GLStartText("start", "train_description"), GLStartText("start", "train_settings")});
			glTrainDetails.DetailTabChanged += (s, index) => glTrainDetailTab = index;
			glTrainDetails.EncodingShortcutClicked += (s, codepage) => ApplyGLTrainEncodingIndex(FindEncodingCodepageIndex(codepage));
			glTrainDetailTabRow = glTrainDetails.TabRow;
			glTrainDetailTabButtons = glTrainDetails.TabButtons;
			glTrainSelectedLabel = glTrainDetails.SelectedLabel;
			glTrainDefaultButton = glTrainDetails.DefaultButton;
			glTrainDefaultButton.OnClick += (s, e) => {
				glTrainDefault.Checked = true;
				ShowGLDefaultTrain();
			};
			glTrainImage = glTrainDetails.DetailImage;
			glTrainImage.OnClick += (s, e) => {
				Bitmap bmp = GetGLRectBitmap(glTrainImage);
				if (bmp != null) {
					FormImage.ShowImageDialog(bmp);
				}
			};
			glTrainDescription = glTrainDetails.Description;
			glReverseConsistLabel = glTrainDetails.ReverseLabel;
			glReverseConsist = glTrainDetails.ReverseCheckBox;
			glTrainEncodingLabel = glTrainDetails.EncodingLabel;
			glTrainEncodingDropdown = glTrainDetails.EncodingDropdown;
			glTrainEncodingButtons = glTrainDetails.EncodingButtons;
			glTrainEncodingLatin1 = glTrainDetails.EncodingLatin1Button;
			glTrainEncodingBig5 = glTrainDetails.EncodingBig5Button;
			glTrainEncodingShiftJis = glTrainDetails.EncodingShiftJisButton;
			glTrainEncodingPreview = glTrainDetails.EncodingPreview;
			glTrainDefault = glTrainDetails.DefaultCheckBox;
			glTrainDefault.Text = GLStartText("start", "train_usedefault");
			glTrainDefault.OnCheckedChanged += (s, e) => {
				if (glTrainDefault.Checked) {
					ShowGLDefaultTrain();
				}
			};

			// Footer prefab: mode dropdown + Start button.
			glFooter = GLUI.StartFooter(renderer, panelStart.Width);
			glModeLabel = glFooter.ModeLabel;
			glModeDropdown = glFooter.ModeDropdown;
			glStartButton = glFooter.StartButton;
			glStartButton.OnClick += (s, e) => StartGLGame();
			column.Children.Add(glFooter);
			GLUI.FillVertical(glFooter);

			// Initial folders, seeded directly from options (same rule the WinForms page used)
			glRouteFolder = Interface.CurrentOptions.RouteFolder.Length != 0 && Directory.Exists(Interface.CurrentOptions.RouteFolder)
				? Interface.CurrentOptions.RouteFolder
				: Program.FileSystem.InitialRouteFolder;
			glTrainFolder = Interface.CurrentOptions.TrainFolder.Length != 0 && Directory.Exists(Interface.CurrentOptions.TrainFolder)
				? Interface.CurrentOptions.TrainFolder
				: Program.FileSystem.InitialTrainFolder;
			glRoutePackageFolder = Program.FileSystem.RouteInstallationDirectory;
			glTrainPackageFolder = Program.FileSystem.TrainInstallationDirectory;
			ApplyGLViewMode();
		}

		private void ApplyGLViewMode() {
			bool large = glViewMode == 0;
			foreach (GLBrowserSection section in new[] {glRouteSection, glTrainSection}) {
				if (section == null) continue;
				section.CardList.PreferredCardWidth = large ? 270f : 185f;
				section.CardList.CardHeight = large ? 84f : 66f;
				section.CardList.ThumbnailWidth = large ? 60f : 44f;
			}
		}

		/// <summary>Maps the WinForms host key to the OpenTK key GLUI controls expect.</summary>
		private static OpenTK.Input.Key? WinFormsKeyToOpenTK(Keys key) {
			if (key >= Keys.A && key <= Keys.Z) return (OpenTK.Input.Key)((int)OpenTK.Input.Key.A + (int)(key - Keys.A));
			if (key >= Keys.D0 && key <= Keys.D9) return (OpenTK.Input.Key)((int)OpenTK.Input.Key.Number0 + (int)(key - Keys.D0));
			if (key >= Keys.NumPad0 && key <= Keys.NumPad9) return (OpenTK.Input.Key)((int)OpenTK.Input.Key.Keypad0 + (int)(key - Keys.NumPad0));
			switch (key) {
				case Keys.Back: return OpenTK.Input.Key.BackSpace;
				case Keys.Delete: return OpenTK.Input.Key.Delete;
				case Keys.Left: return OpenTK.Input.Key.Left;
				case Keys.Right: return OpenTK.Input.Key.Right;
				case Keys.Up: return OpenTK.Input.Key.Up;
				case Keys.Down: return OpenTK.Input.Key.Down;
				case Keys.Home: return OpenTK.Input.Key.Home;
				case Keys.End: return OpenTK.Input.Key.End;
				case Keys.PageUp: return OpenTK.Input.Key.PageUp;
				case Keys.PageDown: return OpenTK.Input.Key.PageDown;
				case Keys.Return: return OpenTK.Input.Key.Enter;
				case Keys.Escape: return OpenTK.Input.Key.Escape;
				case Keys.Space: return OpenTK.Input.Key.Space;
				case Keys.OemMinus: return OpenTK.Input.Key.Minus;
				case Keys.Oemplus: return OpenTK.Input.Key.Plus;
				case Keys.OemPeriod: return OpenTK.Input.Key.Period;
				case Keys.Oemcomma: return OpenTK.Input.Key.Comma;
				case Keys.OemQuestion: return OpenTK.Input.Key.Slash;
				case Keys.OemPipe: return OpenTK.Input.Key.BackSlash;
				case Keys.OemSemicolon: return OpenTK.Input.Key.Semicolon;
				case Keys.OemQuotes: return OpenTK.Input.Key.Quote;
				case Keys.Divide: return OpenTK.Input.Key.KeypadDivide;
				case Keys.Multiply: return OpenTK.Input.Key.KeypadMultiply;
				case Keys.Add: return OpenTK.Input.Key.KeypadPlus;
				case Keys.Subtract: return OpenTK.Input.Key.KeypadMinus;
				case Keys.Decimal: return OpenTK.Input.Key.KeypadPeriod;
				default: return null;
			}
		}

		/// <summary>Localised start-page string straight from the translation table (no WinForms label reads).</summary>
		private static string GLStartText(params string[] keys) {
			return Translations.GetInterfaceString(HostApplication.OpenBve, keys);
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
				// Command-line preselection from Result, else auto-select the first route file.
				bool preselected = false;
				if (!string.IsNullOrEmpty(Result.RouteFile)) {
					for (int i = 0; i < glRouteShownEntries.Count; i++) {
						if (string.Equals(glRouteShownEntries[i].Tag, Result.RouteFile, StringComparison.OrdinalIgnoreCase)) {
							glRouteSection.SelectedItemIndex = i;
							preselected = true;
							break;
						}
					}
				}
				if (!preselected) {
					for (int i = 0; i < glRouteShownEntries.Count; i++) {
						if (!string.IsNullOrEmpty(glRouteShownEntries[i].Tag) && File.Exists(glRouteShownEntries[i].Tag)) {
							glRouteSection.SelectedItemIndex = i;
							break;
						}
					}
				}
				if (!string.IsNullOrEmpty(Result.TrainFolder)) {
					for (int i = 0; i < glTrainShownEntries.Count; i++) {
						if (string.Equals(glTrainShownEntries[i].Tag, Result.TrainFolder, StringComparison.OrdinalIgnoreCase)) {
							glTrainSection.SelectedItemIndex = i;
							break;
						}
					}
				}
			}
		}

		private GLEntry MakeGLEntry(string text, string tag, Image icon, bool isRoute) {
			GLEntry entry = new GLEntry {Text = text, Tag = tag, Icon = icon};
			if (entry.IsFolder) {
				if (text == "..") {
					entry.Lines = new[] {"Parent folder"};
				} else if (!string.IsNullOrEmpty(tag) && System.IO.Path.GetPathRoot(tag) == tag) {
					entry.Lines = new[] {"Drive"};
				} else if (!isRoute && !string.IsNullOrEmpty(tag) && IsGLTrainFolder(tag)) {
					entry.Badge = "Train";
					entry.Lines = new[] {"Train folder"};
				} else {
					entry.Lines = new[] {isRoute ? "Folder" : "Folder"};
				}
				return entry;
			}
			string parent = Path.GetFileName(Path.GetDirectoryName(tag));
			entry.Lines = new[] {isRoute ? "Route file" : "Train file", parent};
			string ext = System.IO.Path.GetExtension(tag)?.ToLowerInvariant();
			if (isRoute) {
				switch (ext) {
					case ".txt": entry.Badge = "BVE5"; break;
					case ".csv": entry.Badge = "OpenBVE"; break;
					case ".rw": entry.Badge = "RW"; break;
					case ".dat": entry.Badge = "BVE"; break;
				}
			} else if (ext == ".con") {
				entry.Badge = "MSTS";
				entry.Lines = new[] {"MSTS consist", parent};
			}
			return entry;
		}

		private void SortGLEntries(List<GLEntry> entries) {
			List<GLEntry> folders = entries.Where(e => e.IsFolder).ToList();
			List<GLEntry> files = entries.Where(e => !e.IsFolder).ToList();
			files.Sort((a, b) => {
				int c = string.Compare(glSortMode == 1 ? a.Tag : a.Text, glSortMode == 1 ? b.Tag : b.Text, StringComparison.OrdinalIgnoreCase);
				return c != 0 ? c : string.Compare(a.Text, b.Text, StringComparison.OrdinalIgnoreCase);
			});
			entries.Clear();
			entries.AddRange(folders);
			entries.AddRange(files);
		}

		private static bool MatchesGLSearch(GLEntry entry, string query) {
			if (string.IsNullOrWhiteSpace(query)) return true;
			string haystack = entry.Text + " " + (entry.Tag ?? string.Empty) + " " + string.Join(" ", entry.Lines ?? Array.Empty<string>());
			return haystack.IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
		}

		private void RefreshGLRouteShown() {
			string query = glRouteSection.SearchBox.Text;
			glAppliedRouteSearch = query;
			glRouteShownEntries.Clear();
			foreach (GLEntry entry in glRouteEntries) {
				if (MatchesGLSearch(entry, query)) glRouteShownEntries.Add(entry);
			}
			glRouteSection.SetCardItems(glRouteShownEntries
				.Select(e => new GLCardListBox.Item(e.Text, GetGLIconTexture(e.Icon), e.Badge, e.BadgeColor, e.Lines)).ToList());
			UpdateGLCounts();
		}

		private void RefreshGLTrainShown() {
			string query = glTrainSection.SearchBox.Text;
			glAppliedTrainSearch = query;
			glTrainShownEntries.Clear();
			foreach (GLEntry entry in glTrainEntries) {
				if (MatchesGLSearch(entry, query)) glTrainShownEntries.Add(entry);
			}
			glTrainSection.SetCardItems(glTrainShownEntries
				.Select(e => new GLCardListBox.Item(e.Text, GetGLIconTexture(e.Icon), e.Badge, e.BadgeColor, e.Lines)).ToList());
			UpdateGLCounts();
		}

		private void UpdateGLCounts() {
			if (glCountsLabel == null) return;
			int routes = glRouteEntries.Count(e => !e.IsFolder);
			int trains = glTrainEntries.Count(e => !e.IsFolder || e.Badge == "Train");
			glCountsLabel.Text = routes + " routes \u2022 " + trains + " trains";
		}

		private void NavigateGLRouteFolder(string folder) {
			if (glRouteSection.SelectedTab == 2) {
				glRoutePackageFolder = folder;
			} else {
				glRouteFolder = folder;
				Interface.CurrentOptions.RouteFolder = folder ?? string.Empty;
			}
			PopulateGLRouteList();
		}

		private void NavigateGLTrainFolder(string folder) {
			if (glTrainSection.SelectedTab == 3) {
				glTrainPackageFolder = folder;
			} else {
				glTrainFolder = folder;
				Interface.CurrentOptions.TrainFolder = folder ?? string.Empty;
			}
			PopulateGLTrainList();
		}

		private void PopulateGLRouteList() {
			glRouteEntries = new List<GLEntry>();
			void Add(string text, string tag, Image icon) {
				glRouteEntries.Add(MakeGLEntry(text, tag, icon, isRoute: true));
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
			SortGLEntries(glRouteEntries);
			RefreshGLRouteShown();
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
			void Add(string text, string tag, Image icon) {
				glTrainEntries.Add(MakeGLEntry(text, tag, icon, isRoute: false));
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
			SortGLEntries(glTrainEntries);
			RefreshGLTrainShown();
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
			SetGLImageTextureSize(glRouteDetailImage, null);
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
				SetGLRectImage(glRouteDetailImage, null);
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
			glVariantLabel.Text = GLStartText("start", "route_settings_variant");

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
				SetGLImageTextureSize(rect, null);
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
				SetGLImageTextureSize(rect, new Vector2(Math.Max(1, bmp.Width), Math.Max(1, bmp.Height)));
				glStartRectImages[rect] = bmp;
			} catch {
				rect.Texture = null;
			}
		}

		/// <summary>Routes the texture pixel size to the owning details prefab for letterbox fitting.</summary>
		private void SetGLImageTextureSize(GLTextureRect rect, Vector2? size) {
			if (rect == glRouteDetailImage && glRouteDetails != null) {
				glRouteDetails.ImageTextureSize = size;
			} else if (rect == glTrainImage && glTrainDetails != null) {
				glTrainDetails.ImageTextureSize = size;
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
			if (glTrainSelectedLabel != null) glTrainSelectedLabel.Text = "Selected train:";
			glTrainImage.Texture = null;
			SetGLImageTextureSize(glTrainImage, null);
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
				if (glTrainSelectedLabel != null) {
					string trainName = Path.GetFileName(trainFolder.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar));
					glTrainSelectedLabel.Text = "Selected train: " + (string.IsNullOrEmpty(trainName) ? trainFolder : trainName);
				}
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
			glRouteSection.HeaderText = GLStartText("start", "route");
			glTrainSection.HeaderText = GLStartText("start", "train");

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
			glTrainSection.BodyListVisible = !trainDefaultVisible;

			// Toolbar: sort / view mode, plus search text safety poll (typing also fires OnTextChanged)
			if (glSortDropdown.SelectedIndex >= 0 && glSortDropdown.SelectedIndex != glSortMode) {
				glSortMode = glSortDropdown.SelectedIndex;
				PopulateGLRouteList();
				PopulateGLTrainList();
			}
			if (glViewDropdown.SelectedIndex >= 0 && glViewDropdown.SelectedIndex != glViewMode) {
				glViewMode = glViewDropdown.SelectedIndex;
				ApplyGLViewMode();
			}
			if (glRouteSection.SearchBox.Text != glAppliedRouteSearch) {
				RefreshGLRouteShown();
			}
			if (glTrainSection.SearchBox.Text != glAppliedTrainSearch) {
				RefreshGLTrainShown();
			}

			// Route detail tabs + variant (block visibility is handled inside the prefab)
			glRouteDetails.DetailTab = glRouteDetailTab;
			for (int i = 0; i < glRouteDetailTabButtons.Length; i++) {
				glRouteDetailTabButtons[i].Selected = i == glRouteDetailTab;
			}
			if (glRouteDetails.ShowVariant && glRouteVariantDropdown.SelectedIndex != glRouteVariant + 1) {
				glRouteVariant = glRouteVariantDropdown.SelectedIndex - 1;
				if (glRouteFile != null) {
					SelectGLRoute(glRouteFile, userSelectedEncoding: true);
				}
			}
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
				glCompatLabel.Text = GLStartText("options", "compatibility_signals");
				if (glCompatDropdown.Items.Count == 0) {
					glCompatDropdown.Items.AddRange(compatibilitySignals.Keys.ToArray());
				}
				if (glCompatDropdown.SelectedIndex >= 0 && glCompatDropdown.SelectedIndex < glCompatDropdown.Items.Count) {
					string name = glCompatDropdown.Items[glCompatDropdown.SelectedIndex];
					if (compatibilitySignals.TryGetValue(name, out string compatPath)) {
						Interface.CurrentOptions.CurrentCompatibilitySignalSet = compatPath;
					}
				}
				glRouteEncodingLabel.Text = GLStartText("start", "route_settings_encoding");
				glRouteEncodingPreview.Text = glRouteDescription.Text;
			}

			// Train details tabs (block visibility is handled inside the prefab)
			glTrainDetails.DetailTab = glTrainDetailTab;
			for (int i = 0; i < glTrainDetailTabButtons.Length; i++) {
				glTrainDetailTabButtons[i].Selected = i == glTrainDetailTab;
			}
			bool trainSettings = glTrainDetailTab == 1;
			if (trainSettings) {
				glReverseConsistLabel.Text = GLStartText("start", "train_settings_reverseconsist");
				glTrainEncodingLabel.Text = GLStartText("start", "train_settings_encoding");
			}

			// Encoding dropdown polls (in case of button clicks handled above, this keeps state)
			glModeLabel.Text = GLStartText("start", "start_mode");
			if (glModeDropdown.Items.Count == 0) {
				glModeDropdown.Items.AddRange(new[] {
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"mode", "arcade"}),
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"mode", "normal"}),
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"mode", "expert"})
				});
				glModeDropdown.SelectedIndex = Interface.CurrentOptions.GameMode == GameMode.Arcade ? 0 : Interface.CurrentOptions.GameMode == GameMode.Expert ? 2 : 1;
			}
			glStartButton.Text = GLStartText("start", "start_start");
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
				// Layout is fully container/prefab-driven: Draw runs PerformLayout down the tree.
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
				Program.FileSystem.AppendToLogFile("GLUI start page failed: " + ex);
			} catch {
				// ignored
			}
			if (glStartControl != null) {
				glStartControl.Visible = false;
			}
			// No WinForms fallback: the start page is GLUI-only, so surface the failure
			// instead of silently reviving the removed legacy controls.
			try {
				MessageBox.Show("The OpenGL start page could not be initialised, so no route or train can be selected.\n\n" + ex.Message,
					"OpenBVE", MessageBoxButtons.OK, MessageBoxIcon.Error);
			} catch {
				// ignored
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
