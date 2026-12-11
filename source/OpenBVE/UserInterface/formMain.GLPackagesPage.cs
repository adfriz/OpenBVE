using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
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
using OpenBveApi.Packages;
using OpenBveApi.Textures;
using OpenTK.Graphics.OpenGL;
using Path = OpenBveApi.Path;
using Vector2 = OpenBveApi.Math.Vector2;

namespace OpenBve {
	internal partial class formMain {
		// GLUI package-management page: native GLUI implementation (no WinForms
		// mirroring, no WinForms fallback). The install/create wizard state
		// machine, worker-thread extraction/creation and database handling are
		// ported from the legacy WinForms logic; native dialogs (open/save/
		// folder/input/version) remain WinForms dialogs, as with other pages.
		// Drag-and-drop onto the install panel is not forwarded by GLControl
		// and is dropped (the Select button covers the same flow).
		private OpenTK.GLControl glPackagesControl;
		private NewRenderer glPackagesRenderer;
		private GLPanelContainer glPackagesRoot;
		private GLPackagesPanel glPackagesPanel;
		private bool glPackagesReady;
		private bool glPackagesFailed;
		private bool glUpdatingPackages;
		private readonly Dictionary<Image, Texture> glPackagesIconCache = new Dictionary<Image, Texture>();
		private readonly List<Bitmap> glPackagesBitmaps = new List<Bitmap>();
		private readonly Dictionary<GLTableView, bool> glTableColumnsSet = new Dictionary<GLTableView, bool>();
		private OpenFileDialog openPackageFileDialog;
		private string glPackageWebsite;

		private PackageOperation currentOperation = PackageOperation.None;
		private PackageType newPackageType;
		private string ImageFile;
		private string lastSelectedFolder;
		private BackgroundWorker workerThread = new BackgroundWorker();
		private bool RemoveFromDatabase = true;
		private Package dependantPackage;
		private List<string> selectedDependacies = new List<string>();
		private bool ProblemEncountered;
		private bool listPopulating;
		private Package currentPackage;
		private Package oldPackage;
		private List<PackageFile> filesToPackage;
		private string glExtractFiles;
		private static readonly string currentDatabaseFile = OpenBveApi.Path.CombineFile(Program.FileSystem.PackageDatabaseFolder, "packages.xml");

		private void GlPackagesPageOnLoad(object sender, EventArgs e) {
			SetupGLPackagesPage();
		}

		private void SetupGLPackagesPage() {
			try {
				glPackagesRenderer = new NewRenderer(Program.CurrentHost, Interface.CurrentOptions, Program.FileSystem);
				glPackagesRenderer.Screen.Width = panelPackages.Width;
				glPackagesRenderer.Screen.Height = panelPackages.Height;

				glPackagesControl = new OpenTK.GLControl {
					Dock = DockStyle.Fill,
					VSync = false,
					BackColor = Color.Gray
				};
				glPackagesControl.Load += GlPackagesControlLoad;
				glPackagesControl.Paint += GlPackagesControlPaint;
				int ScaleX(int x) => (int)(x * glPackagesRenderer.ScaleFactor.X);
				int ScaleY(int y) => (int)(y * glPackagesRenderer.ScaleFactor.Y);
				glPackagesControl.MouseDown += (s, e) => {
					if (e.Button == MouseButtons.Left && glPackagesReady) {
						glPackagesControl.Focus();
						int mx = ScaleX(e.X);
						int my = ScaleY(e.Y);
						if (currentOperation == PackageOperation.Creating && glPackagesPanel.InstallPanel.IsVisible && IsInRect(mx, my, glPackagesPanel.PackageImage)) {
							OnGLPackageImageClicked();
						}
						glPackagesRoot.MouseDown(mx, my);
						glPackagesControl.Invalidate();
					}
				};
				glPackagesControl.MouseMove += (s, e) => {
					if (glPackagesReady) {
						glPackagesRoot.MouseMove(ScaleX(e.X), ScaleY(e.Y));
						glPackagesControl.Invalidate();
					}
				};
				glPackagesControl.MouseUp += (s, e) => {
					if (e.Button == MouseButtons.Left && glPackagesReady) {
						glPackagesRoot.MouseUp(ScaleX(e.X), ScaleY(e.Y));
						glPackagesControl.Invalidate();
					}
				};
				glPackagesControl.MouseWheel += (s, e) => {
					if (glPackagesReady) {
						glPackagesRoot.MouseWheel(e.Delta / 120);
						glPackagesControl.Invalidate();
					}
				};
				glPackagesControl.TabStop = false;
				glPackagesControl.PreviewKeyDown += (s, e) => {
					if (!glPackagesReady) return;
					if (e.KeyCode == Keys.Tab) {
						if (e.Shift) glPackagesRoot.MoveFocusPrevious();
						else glPackagesRoot.MoveFocusNext();
						e.IsInputKey = true;
						glPackagesControl.Invalidate();
					}
				};
				glPackagesControl.KeyDown += (s, e) => {
					if (!glPackagesReady || e.KeyCode == Keys.Tab) return;
					OpenTK.Input.Key? key = WinFormsKeyToOpenTK(e.KeyCode);
					if (key != null) {
						GLControl.FocusedControl?.KeyDown(key.Value);
						glPackagesControl.Invalidate();
					}
				};
				glPackagesControl.Resize += (s, e) => glPackagesControl.Invalidate();
				for (int i = panelPackages.Controls.Count - 1; i >= 0; i--) {
					panelPackages.Controls.RemoveAt(i);
				}
				panelPackages.Controls.Add(glPackagesControl);
				glPackagesControl.BringToFront();
				Closed += GlPackagesOnClosed;
			} catch (Exception ex) {
				FailGLPackagesPage(ex);
			}
		}

		private static bool IsInRect(int x, int y, GLControl control) {
			return x > control.Location.X && x < control.Location.X + control.Size.X && y > control.Location.Y && y < control.Location.Y + control.Size.Y;
		}

		private void GlPackagesControlLoad(object sender, EventArgs e) {
			try {
				glPackagesControl.MakeCurrent();
				if (Program.Renderer.TextureManager == null) {
					ConstructorInfo ctor = typeof(TextureManager).GetConstructor(
						BindingFlags.NonPublic | BindingFlags.Instance, null,
						new[] {typeof(OpenBveApi.Hosts.HostInterface), typeof(BaseRenderer)}, null);
					Program.Renderer.TextureManager = (TextureManager)ctor.Invoke(new object[] {Program.CurrentHost, Program.Renderer});
				}
				EnsureGLPlugins();
				glPackagesRenderer.Initialize();
				BuildGLPackagesPage();
				PopulateGLPackagesPage();
				ResetInstallerPanels();
				glPackagesReady = true;
				if (glNavPage == 4) {
					RefreshGLPackagesAfterShow();
				}
				glPackagesControl.Invalidate();
			} catch (Exception ex) {
				FailGLPackagesPage(ex);
			}
		}

		private Texture GetGLPackagesTexture(Image image) {
			if (image == null) {
				return null;
			}
			if (glPackagesIconCache.TryGetValue(image, out Texture cached)) {
				return cached;
			}
			try {
				Bitmap bmp = new Bitmap(image);
				glPackagesBitmaps.Add(bmp);
				Texture tex = glPackagesRenderer.TextureManager.RegisterTexture(bmp);
				glPackagesRenderer.TextureManager.LoadTexture(ref tex, OpenGlTextureWrapMode.ClampClamp, 0, Interface.CurrentOptions.Interpolation, Interface.CurrentOptions.AnisotropicFilteringLevel);
				glPackagesIconCache[image] = tex;
				return tex;
			} catch {
				return null;
			}
		}

		private void TryLoadGLImage(GLTextureRect rect, string imageFile) {
			try {
				if (!File.Exists(imageFile)) {
					string menuFolder = Program.FileSystem.GetDataFolder("Menu");
					imageFile = Path.CombineFile(menuFolder, imageFile);
				}
				if (File.Exists(imageFile)) {
					FileInfo info = new FileInfo(imageFile);
					if (info.Length == 0) {
						rect.Texture = null;
						return;
					}
					try {
						rect.Texture = GetGLPackagesTexture(ImageExtensions.FromFile(imageFile));
						return;
					} catch {
						rect.Texture = null;
						return;
					}
				}
				rect.Texture = null;
			} catch {
				rect.Texture = null;
			}
		}

		private static string GLPackagesText(params string[] keys) {
			return Translations.GetInterfaceString(HostApplication.OpenBve, keys);
		}

		private void BuildGLPackagesPage() {
			BaseRenderer renderer = glPackagesRenderer;

			glPackagesRoot = GLUI.PanelContainer(renderer, panelPackages.Width, panelPackages.Height, 0f);
			glPackagesRoot.Location = new Vector2(0, 0);
			glPackagesRoot.Size = new Vector2(panelPackages.Width, panelPackages.Height);
			glPackagesRoot.CornerRadius = 0f;

			glPackagesPanel = GLUI.PackagesPanel(renderer, panelPackages.Width, panelPackages.Height);
			GLPackagesPanel panel = glPackagesPanel;
			glPackagesRoot.Children.Add(panel);

			openPackageFileDialog = new OpenFileDialog();

			panel.PackagesTable.SelectionChanged += (s, e) => OnGLPackagesSelectionChanged();
			panel.TypeDropdown.SelectionChanged += (s, e) => OnGLPackageTypeChanged();
			panel.InstallButton.OnClick += (s, e) => OnGLInstallPackageClicked();
			panel.UninstallButton.OnClick += (s, e) => OnGLUninstallPackageClicked();
			panel.CreateButton.OnClick += (s, e) => OnGLCreatePackageButtonClicked();
			panel.SelectButton.OnClick += (s, e) => OnGLSelectPackageClicked();
			panel.WebsiteButton.OnClick += (s, e) => OnGLWebsiteClicked();
			panel.NextButton.OnClick += (s, e) => OnGLInstallNextClicked();
			panel.Back2Button.OnClick += (s, e) => OnGLBack2Clicked();
			panel.DependenciesTable.SelectionChanged += (s, e) => OnGLDependenciesSelectionChanged();
			panel.ProceedAnywayButton.OnClick += (s, e) => OnGLProceedAnywayClicked();
			panel.AbortButton.OnClick += (s, e) => ResetInstallerPanels();
			panel.ProceedAnyway1Button.OnClick += (s, e) => OnGLProceedAnyway1Clicked();
			panel.CancelButton.OnClick += (s, e) => ResetInstallerPanels();
			panel.InstallFinishButton.OnClick += (s, e) => OnGLInstallFinishedClicked();
			panel.UninstallFinishButton.OnClick += (s, e) => OnGLUninstallFinishClicked();
			panel.AvailableTable.SelectionChanged += (s, e) => OnGLAvailableSelectionChanged();
			panel.SelectedTable.SelectionChanged += (s, e) => {
				bool hasSelection = panel.SelectedTable.SelectedIndex >= 0 && !listPopulating;
				panel.RemoveDependencyButton.Enabled = hasSelection;
			};
			panel.DependencyTypeDropdown.SelectionChanged += (s, e) => OnGLDependencyTypeChanged();
			panel.DependsButton.OnClick += (s, e) => OnGLDependsClicked();
			panel.RecommendsButton.OnClick += (s, e) => OnGLRecommendsClicked();
			panel.RemoveDependencyButton.OnClick += (s, e) => OnGLRemoveDependencyClicked();
			panel.BackButton.OnClick += (s, e) => {
				HideGLPanels();
				glPackagesPanel.ShowPanel(glPackagesPanel.InstallPanel);
			};
			panel.CreatePackageButton.OnClick += (s, e) => OnGLCreatePackageClicked();
			panel.Q1YesRadio.OnCheckedChanged += (s, e) => OnGLQ1Changed();
			panel.Q1NoRadio.OnCheckedChanged += (s, e) => OnGLQ1Changed();
			panel.Q2RouteRadio.OnCheckedChanged += (s, e) => OnGLQ2Changed();
			panel.Q2TrainRadio.OnCheckedChanged += (s, e) => OnGLQ2Changed();
			panel.Q2OtherRadio.OnCheckedChanged += (s, e) => OnGLQ2Changed();
			panel.ReplaceTable.SelectionChanged += (s, e) => OnGLReplaceSelectionChanged();
			panel.ReplaceSelectButton.OnClick += (s, e) => OnGLReplaceSelectClicked();
			panel.AddItemsButton.OnClick += (s, e) => OnGLAddPackageItemsClicked();
			panel.ClearSelectionButton.OnClick += (s, e) => {
				filesToPackage?.Clear();
				panel.FilesToPackageBox.Text = string.Empty;
			};
			panel.SaveFileButton.OnClick += (s, e) => OnGLSaveFileNameClicked();
			panel.CreateProceedButton.OnClick += (s, e) => OnGLCreateProceedClicked();
			panel.Cancel2Button.OnClick += (s, e) => ResetInstallerPanels();
		}

		private void HideGLPanels() {
			glPackagesPanel.HideAllPanels();
		}

		private static void SetContainerEnabled(GLContainer container, bool enabled) {
			container.Enabled = enabled;
			for (int i = 0; i < container.Children.Count; i++) {
				container.Children[i].Enabled = enabled;
			}
		}

		// ===== populate / texts =====

		private void PopulateGLPackagesPage() {
			if (glPackagesPanel == null) {
				return;
			}
			GLPackagesPanel panel = glPackagesPanel;
			panel.Title.Text = GLPackagesText("packages", "title");
			panel.BackButton.Text = GLPackagesText("packages", "button_back");
			panel.Back2Button.Text = GLPackagesText("packages", "button_back");
			panel.CreatePackageButton.Text = GLPackagesText("packages", "button_create");
			panel.NextButton.Text = GLPackagesText("packages", "button_next");
			panel.CancelButton.Text = GLPackagesText("packages", "button_cancel");
			panel.Cancel2Button.Text = GLPackagesText("packages", "button_cancel");
			panel.ProceedAnyway1Button.Text = GLPackagesText("packages", "button_install");
			panel.CreateProceedButton.Text = GLPackagesText("packages", "button_next");
			panel.AbortButton.Text = GLPackagesText("packages", "button_abort");
			panel.ProceedAnywayButton.Text = GLPackagesText("packages", "button_ignore");
			panel.InstalledLabel.Text = GLPackagesText("packages", "list");
			panel.TypeLabel.Text = GLPackagesText("packages", "list_type");
			panel.InstallButton.Text = GLPackagesText("packages", "install_button");
			panel.UninstallButton.Text = GLPackagesText("packages", "uninstall_button");
			panel.CreateButton.Text = GLPackagesText("packages", "creation_button");
			SetGLPackageItems(panel.TypeDropdown, GLPackagesText("packages", "type_route"), GLPackagesText("packages", "type_train"), GLPackagesText("packages", "type_other"));
			SetGLPackageItems(panel.DependencyTypeDropdown, GLPackagesText("packages", "type_route"), GLPackagesText("packages", "type_train"), GLPackagesText("packages", "type_other"));
			panel.CreationHeader.Text = GLPackagesText("packages", "creation_header");
			panel.SaveFileButton.Text = GLPackagesText("packages", "creation_saveas_button");
			panel.SaveAsLabel.Text = GLPackagesText("packages", "creation_saveas_label");
			panel.DependanciesNextStepLabel.Text = GLPackagesText("packages", "creation_dependancies_nextstep");
			panel.ClearSelectionButton.Text = GLPackagesText("packages", "creation_clearselection");
			panel.AddItemsButton.Text = GLPackagesText("packages", "creation_additems");
			panel.SelectFilesLabel.Text = GLPackagesText("packages", "creation_selecteditems");
			panel.NewGUIDLabel.Text = GLPackagesText("packages", "creation_new_guid");
			panel.ReplaceSelectButton.Text = GLPackagesText("packages", "replace_select");
			panel.ReplaceLabel.Text = GLPackagesText("packages", "replace_choose");
			panel.Q2OtherRadio.Text = GLPackagesText("packages", "type_other");
			panel.Q2RouteRadio.Text = GLPackagesText("packages", "type_route");
			panel.Q2TrainRadio.Text = GLPackagesText("packages", "type_train");
			panel.PackageTypeLabel.Text = GLPackagesText("packages", "type_select");
			panel.ReplaceQuestionLabel.Text = GLPackagesText("packages", "creation_replace");
			panel.Q1YesRadio.Text = GLPackagesText("packages", "creation_yes");
			panel.Q1NoRadio.Text = GLPackagesText("packages", "creation_no");
			panel.PleaseWaitLabel.Text = GLPackagesText("packages", "processing");
			panel.ProgressFileLabel.Text = GLPackagesText("packages", "unknown_file");
			panel.MissingText1.Text = GLPackagesText("packages", "install_dependancies_unmet");
			panel.MissingText2.Text = GLPackagesText("packages", "shownlist");
			panel.DependencyErrorHeader.Text = GLPackagesText("packages", "install_dependancies_unmet_header");
			panel.NameLabel.Text = GLPackagesText("packages", "install_name");
			panel.AuthorLabel.Text = GLPackagesText("packages", "install_author");
			panel.VersionLabel.Text = GLPackagesText("packages", "install_version");
			panel.WebsiteLabel.Text = GLPackagesText("packages", "install_website");
			panel.DescriptionLabel.Text = GLPackagesText("packages", "install_description");
			panel.DependenciesHeader.Text = GLPackagesText("packages", "creation_dependancies");
			panel.InstalledDependenciesLabel.Text = GLPackagesText("packages", "list");
			panel.SelectedDependenciesLabel.Text = GLPackagesText("packages", "selected");
			panel.DependencyTypeLabel.Text = GLPackagesText("packages", "list_type");
			panel.DependsButton.Text = GLPackagesText("packages", "creation_dependancies_add");
			panel.RecommendsButton.Text = GLPackagesText("packages", "creation_reccommends_add");
			panel.RemoveDependencyButton.Text = GLPackagesText("packages", "creation_dependancies_remove");
			panel.NoDependencyReminderLabel.Text = GLPackagesText("packages", "creation_dependancies_skip_if_none");
			panel.BrokenDependenciesLabel.Text = GLPackagesText("packages", "install_dependancies_broken");
			panel.NewVersionLabel.Text = GLPackagesText("packages", "version_new");
			panel.CurrentVersionLabel.Text = GLPackagesText("packages", "version_current");
			panel.VersionActionTitle.Text = GLPackagesText("packages", "error_action");
			panel.OverwriteRadio.Text = GLPackagesText("packages", "error_overwrite");
			panel.ReplaceRadio.Text = GLPackagesText("packages", "error_replace");
			panel.VersionErrorHeader.Text = GLPackagesText("packages", "install_version_error");
			glPackagesControl?.Invalidate();
		}

		private static void SetGLPackageItems(GLDropdown dropdown, params string[] items) {
			dropdown.Items.Clear();
			dropdown.Items.AddRange(items);
		}

		/// <summary>Called when the packages tab is shown (legacy radio handler body).</summary>
		private void RefreshGLPackagesAfterShow() {
			ResetInstallerPanels();
			if (Database.LoadDatabase(Program.FileSystem.PackageDatabaseFolder, currentDatabaseFile, out string[] errorMessage)) {
				PopulatePackageList(Database.currentDatabase.InstalledRoutes, glPackagesPanel.PackagesTable, true, false, false);
				glPackagesPanel.TypeDropdown.SelectedIndex = 0;
			}
			if (errorMessage.Length != 0) {
				MessageBox.Show(Translations.GetInterfaceString(HostApplication.OpenBve, errorMessage));
			}
		}

		private void RefreshPackages() {
			if (Database.SaveDatabase() == false) {
				MessageBox.Show(Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages", "database_save_error"}));
			}
			if (Database.LoadDatabase(Program.FileSystem.PackageDatabaseFolder, currentDatabaseFile, out string[] errorMessage)) {
				PopulatePackageList(Database.currentDatabase.InstalledRoutes, glPackagesPanel.PackagesTable, true, false, false);
				glPackagesPanel.TypeDropdown.SelectedIndex = 0;
			}
			if (errorMessage.Length != 0) {
				MessageBox.Show(Translations.GetInterfaceString(HostApplication.OpenBve, errorMessage));
			}
			currentPackage = null;
		}

		/// <summary>Populates a GL table with packages (legacy PopulatePackageList port).</summary>
		internal void PopulatePackageList(List<Package> packageList, GLTableView table, bool simpleList, bool isDependency, bool isRecommendation) {
			listPopulating = true;
			glUpdatingPackages = true;
			try {
				if (!isRecommendation) {
					table.Clear();
				}
				if (!glTableColumnsSet.ContainsKey(table) || !isRecommendation) {
					SetGLPackageColumns(table, simpleList, isDependency, isRecommendation);
					glTableColumnsSet[table] = true;
				}
				if (!isRecommendation) {
					table.Rows.Clear();
				}
				for (int i = 0; i < packageList.Count; i++) {
					string[] row;
					if (!simpleList) {
						if (isDependency) {
							row = new[] {
								packageList[i].Name, packageList[i].MinimumVersion?.ToString(), packageList[i].MaximumVersion?.ToString(),
								packageList[i].PackageType.ToString(),
								GLPackagesText("packages", "dependancy"), packageList[i].GUID
							};
						} else if (isRecommendation) {
							row = new[] {
								packageList[i].Name, packageList[i].MinimumVersion?.ToString(), packageList[i].MaximumVersion?.ToString(),
								packageList[i].PackageType.ToString(),
								GLPackagesText("packages", "recommendation"), packageList[i].GUID
							};
						} else {
							row = new[] {
								packageList[i].Name, packageList[i].MinimumVersion?.ToString(), packageList[i].MaximumVersion?.ToString(), packageList[i].Author,
								packageList[i].Website, packageList[i].GUID
							};
						}
					} else {
						row = new[] {
							packageList[i].Name, packageList[i].Version?.ToString(), packageList[i].Author, packageList[i].Website, packageList[i].GUID
						};
					}
					if (!selectedDependacies.Contains(packageList[i].GUID) || isDependency || isRecommendation) {
						try {
							table.AddRow(row);
						} catch (Exception ex) {
							CrashHandler.LogCrash(ex.ToString());
						}
					}
				}
				table.SelectedIndex = -1;
			} finally {
				glUpdatingPackages = false;
				listPopulating = false;
			}
			glPackagesControl?.Invalidate();
		}

		private void SetGLPackageColumns(GLTableView table, bool simpleList, bool isDependency, bool isRecommendation) {
			float total = Math.Max(300f, (float)table.Size.X);
			if (simpleList) {
				table.AddColumn(GLPackagesText("packages", "list_name"), total * 0.26f);
				table.AddColumn(GLPackagesText("packages", "list_version"), total * 0.14f);
				table.AddColumn(GLPackagesText("packages", "list_author"), total * 0.28f);
				table.AddColumn(GLPackagesText("packages", "list_website"), total * 0.32f);
			} else if (isDependency || isRecommendation) {
				table.AddColumn(GLPackagesText("packages", "list_name"), total * 0.26f);
				table.AddColumn(GLPackagesText("packages", "list_minimum"), total * 0.18f);
				table.AddColumn(GLPackagesText("packages", "list_maximum"), total * 0.18f);
				table.AddColumn(GLPackagesText("packages", "list_packagetype"), total * 0.18f);
				table.AddColumn(string.Empty, total * 0.20f);
			} else {
				table.AddColumn(GLPackagesText("packages", "list_name"), total * 0.26f);
				table.AddColumn(GLPackagesText("packages", "list_minimum"), total * 0.16f);
				table.AddColumn(GLPackagesText("packages", "list_maximum"), total * 0.16f);
				table.AddColumn(GLPackagesText("packages", "list_author"), total * 0.22f);
				table.AddColumn(GLPackagesText("packages", "list_website"), total * 0.20f);
			}
			// Hidden key column (GUID) values ride along as an extra trailing cell.
		}

		private static string GLPackageKey(GLTableView table, int row) {
			if (row < 0 || row >= table.Rows.Count) return null;
			string[] cells = table.Rows[row];
			return cells.Length > 0 ? cells[cells.Length - 1] : null;
		}

		// ===== selection handlers =====

		private void OnGLPackagesSelectionChanged() {
			if (glUpdatingPackages || listPopulating) {
				currentPackage = null;
				return;
			}
			int row = glPackagesPanel.PackagesTable.SelectedIndex;
			if (row < 0) {
				currentPackage = null;
				return;
			}
			try {
				string key = GLPackageKey(glPackagesPanel.PackagesTable, row);
				switch (glPackagesPanel.TypeDropdown.SelectedIndex) {
					case 0: currentPackage = Database.currentDatabase.InstalledRoutes.FirstOrDefault(x => x.GUID == key); break;
					case 1: currentPackage = Database.currentDatabase.InstalledTrains.FirstOrDefault(x => x.GUID == key); break;
					case 2: currentPackage = Database.currentDatabase.InstalledOther.FirstOrDefault(x => x.GUID == key); break;
				}
			} catch {
				currentPackage = null;
			}
		}

		private void OnGLPackageTypeChanged() {
			if (glUpdatingPackages) return;
			switch (glPackagesPanel.TypeDropdown.SelectedIndex) {
				case 0: PopulatePackageList(Database.currentDatabase.InstalledRoutes, glPackagesPanel.PackagesTable, true, false, false); break;
				case 1: PopulatePackageList(Database.currentDatabase.InstalledTrains, glPackagesPanel.PackagesTable, true, false, false); break;
				case 2: PopulatePackageList(Database.currentDatabase.InstalledOther, glPackagesPanel.PackagesTable, true, false, false); break;
			}
			currentPackage = null;
			glPackagesPanel.PackagesTable.SelectedIndex = -1;
		}

		private void OnGLAvailableSelectionChanged() {
			if (glUpdatingPackages || listPopulating) {
				glPackagesPanel.DependsButton.Enabled = false;
				glPackagesPanel.RecommendsButton.Enabled = false;
				dependantPackage = null;
				return;
			}
			int row = glPackagesPanel.AvailableTable.SelectedIndex;
			if (row < 0) {
				glPackagesPanel.DependsButton.Enabled = false;
				glPackagesPanel.RecommendsButton.Enabled = false;
				dependantPackage = null;
				return;
			}
			glPackagesPanel.DependsButton.Enabled = true;
			glPackagesPanel.RecommendsButton.Enabled = true;
			try {
				string key = GLPackageKey(glPackagesPanel.AvailableTable, row);
				switch (glPackagesPanel.DependencyTypeDropdown.SelectedIndex) {
					case 0: dependantPackage = new Package(Database.currentDatabase.InstalledRoutes.FirstOrDefault(x => x.GUID == key), true); break;
					case 1: dependantPackage = new Package(Database.currentDatabase.InstalledTrains.FirstOrDefault(x => x.GUID == key), true); break;
					case 2: dependantPackage = new Package(Database.currentDatabase.InstalledOther.FirstOrDefault(x => x.GUID == key), true); break;
				}
			} catch {
				glPackagesPanel.DependsButton.Enabled = false;
				glPackagesPanel.RecommendsButton.Enabled = false;
				dependantPackage = null;
			}
		}

		private void OnGLReplaceSelectionChanged() {
			int row = glPackagesPanel.ReplaceTable.SelectedIndex;
			if (row < 0 || listPopulating) {
				glPackagesPanel.ReplaceSelectButton.Enabled = false;
				return;
			}
			glPackagesPanel.ReplaceSelectButton.Enabled = true;
			string key;
			try {
				key = GLPackageKey(glPackagesPanel.ReplaceTable, row);
			} catch {
				return;
			}
			switch (newPackageType) {
				case PackageType.Route:
					currentPackage = new Package(Database.currentDatabase.InstalledRoutes.FirstOrDefault(x => x.GUID == key), false) { PackageType = PackageType.Route };
					break;
				case PackageType.Train:
					currentPackage = new Package(Database.currentDatabase.InstalledTrains.FirstOrDefault(x => x.GUID == key), false) { PackageType = PackageType.Train };
					break;
				case PackageType.Other:
					currentPackage = new Package(Database.currentDatabase.InstalledOther.FirstOrDefault(x => x.GUID == key), false) { PackageType = PackageType.Other };
					break;
			}
		}

		private void OnGLDependenciesSelectionChanged() {
			int row = glPackagesPanel.DependenciesTable.SelectedIndex;
			if (row < 0 || row >= glPackagesPanel.DependenciesTable.Rows.Count) return;
			foreach (string cell in glPackagesPanel.DependenciesTable.Rows[row]) {
				if (cell != null && (cell.StartsWith("www.") || cell.StartsWith("http://"))) {
					Process.Start(cell);
					break;
				}
			}
		}

		private void OnGLDependencyTypeChanged() {
			if (glUpdatingPackages) return;
			switch (glPackagesPanel.DependencyTypeDropdown.SelectedIndex) {
				case 0: PopulatePackageList(Database.currentDatabase.InstalledRoutes, glPackagesPanel.AvailableTable, true, false, false); break;
				case 1: PopulatePackageList(Database.currentDatabase.InstalledTrains, glPackagesPanel.AvailableTable, true, false, false); break;
				case 2: PopulatePackageList(Database.currentDatabase.InstalledOther, glPackagesPanel.AvailableTable, true, false, false); break;
			}
		}

		// ===== install flow =====

		private void OnGLInstallPackageClicked() {
			currentPackage = null;
			glPackagesPanel.InstallText.Text = GLPackagesText("packages", "install_header");
			glPackagesPanel.Back2Button.Text = GLPackagesText("packages", "button_cancel");
			TryLoadGLImage(glPackagesPanel.PackageImage, "route_error.png");
			HideGLPanels();
			glPackagesPanel.ShowPanel(glPackagesPanel.InstallPanel);
		}

		private void OnGLSelectPackageClicked() {
			if (openPackageFileDialog.ShowDialog() == DialogResult.OK) {
				currentPackage = Manipulation.ReadPackage(openPackageFileDialog.FileName);
				if (currentPackage != null) {
					ShowPackageToInstall();
				} else {
					MessageBox.Show(Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages", "install_invalid"}));
				}
			}
		}

		private void ShowPackageToInstall() {
			GLPackagesPanel panel = glPackagesPanel;
			panel.NextButton.Enabled = true;
			panel.NameField.Text = currentPackage.Name;
			panel.AuthorField.Text = currentPackage.Author;
			if (currentPackage.Description != null) {
				panel.DescriptionBox.Text = currentPackage.Description.Replace("\\r\\n", "\r\n");
			}
			panel.VersionField.Text = currentPackage.PackageVersion.ToString();
			if (currentPackage.Website != null) {
				glPackageWebsite = currentPackage.Website;
				panel.WebsiteButton.Text = currentPackage.Website;
			} else {
				glPackageWebsite = null;
				panel.WebsiteButton.Text = GLPackagesText("packages", "selection_none_website");
			}
			if (currentPackage.PackageImage != null) {
				panel.PackageImage.Texture = GetGLPackagesTexture(currentPackage.PackageImage);
			} else {
				TryLoadGLImage(panel.PackageImage, currentPackage.PackageType == 0 ? "route_unknown.png" : "train_unknown.png");
			}
			glPackagesControl?.Invalidate();
		}

		private void OnGLWebsiteClicked() {
			if (currentOperation == PackageOperation.Creating) {
				string website = glPackageWebsite;
				if (ShowInputDialog(ref website) == DialogResult.OK) {
					glPackageWebsite = website;
					currentPackage.Website = website;
					glPackagesPanel.WebsiteButton.Text = website;
				}
			} else {
				if (currentPackage != null && glPackageWebsite != null) {
					string launchLink = null;
					string link = glPackageWebsite.ToLowerInvariant();
					if (!link.StartsWith("http://") && !link.StartsWith("https://")) {
						launchLink += "http://";
					}
					launchLink += glPackageWebsite;
					bool result = Uri.TryCreate(launchLink, UriKind.Absolute, out Uri url) && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps);
					if (result) {
						Process.Start(launchLink);
					}
				}
			}
		}

		private void OnGLPackageImageClicked() {
			if (currentOperation != PackageOperation.Creating) return;
			if (openPackageFileDialog.ShowDialog() == DialogResult.OK) {
				ImageFile = openPackageFileDialog.FileName;
				try {
					glPackagesPanel.PackageImage.Texture = GetGLPackagesTexture(ImageExtensions.FromFile(ImageFile));
				} catch {
					ImageFile = null;
				}
			}
		}

		private void OnGLInstallNextClicked() {
			GLPackagesPanel panel = glPackagesPanel;
			if (currentOperation == PackageOperation.Creating) {
				if (panel.NameField.Text == GLPackagesText("packages", "selection_none")) {
					MessageBox.Show(GLPackagesText("packages", "creation_name"));
					return;
				}
				if (panel.AuthorField.Text == GLPackagesText("packages", "selection_none")) {
					MessageBox.Show(GLPackagesText("packages", "creation_author"));
					return;
				}
				if (panel.DescriptionBox.Text == GLPackagesText("packages", "selection_none")) {
					MessageBox.Show(GLPackagesText("packages", "creation_description"));
					return;
				}
				if (!Version.TryParse(panel.VersionField.Text, out Version parsedVersion)) {
					MessageBox.Show(GLPackagesText("packages", "creation_version"));
					return;
				}
				currentPackage.PackageVersion = parsedVersion;
				if (Program.CurrentHost.MonoRuntime) {
					byte[] nameBytes = Encoding.Default.GetBytes(panel.NameField.Text);
					currentPackage.Name = Encoding.UTF8.GetString(nameBytes);
					byte[] authorBytes = Encoding.Default.GetBytes(panel.AuthorField.Text);
					currentPackage.Author = Encoding.UTF8.GetString(authorBytes);
					byte[] descBytes = Encoding.Default.GetBytes(panel.DescriptionBox.Text);
					currentPackage.Description = Encoding.UTF8.GetString(descBytes).Replace("\r\n", "\\r\\n");
				} else {
					currentPackage.Name = panel.NameField.Text;
					currentPackage.Author = panel.AuthorField.Text;
					currentPackage.Description = panel.DescriptionBox.Text.Replace("\r\n", "\\r\\n");
				}
				HideGLPanels();
				panel.DependencyTypeDropdown.SelectedIndex = 0;
				panel.ShowPanel(panel.DependsAddPanel);
				PopulatePackageList(Database.currentDatabase.InstalledRoutes, panel.AvailableTable, true, false, false);
				return;
			}

			List<Package> dependancies = Database.CheckDependsReccomends(currentPackage.Dependancies.ToList());
			if (dependancies != null) {
				panel.DependencyErrorHeader.Text = GLPackagesText("packages", "install_dependancies_unmet_header");
				panel.MissingText1.Text = GLPackagesText("packages", "install_dependancies_unmet");
				PopulatePackageList(dependancies, panel.DependenciesTable, false, false, false);
				HideGLPanels();
				panel.ShowPanel(panel.DependencyErrorPanel);
				return;
			}
			List<Package> reccomendations = Database.CheckDependsReccomends(currentPackage.Reccomendations.ToList());
			if (reccomendations != null) {
				panel.DependencyErrorHeader.Text = GLPackagesText("packages", "install_reccomends_unmet_header");
				panel.MissingText1.Text = GLPackagesText("packages", "install_reccomends_unmet");
				PopulatePackageList(reccomendations, panel.DependenciesTable, false, false, false);
				HideGLPanels();
				panel.ShowPanel(panel.DependencyErrorPanel);
				return;
			}
			VersionInformation info;
			oldPackage = null;
			switch (currentPackage.PackageType) {
				case PackageType.Route:
					info = Information.CheckVersion(currentPackage, Database.currentDatabase.InstalledRoutes, ref oldPackage);
					break;
				case PackageType.Train:
					info = Information.CheckVersion(currentPackage, Database.currentDatabase.InstalledTrains, ref oldPackage);
					break;
				default:
					info = Information.CheckVersion(currentPackage, Database.currentDatabase.InstalledOther, ref oldPackage);
					break;
			}
			if (info == VersionInformation.NotFound) {
				panel.InstallPanel.IsVisible = false;
				Extract();
			} else {
				switch (info) {
					case VersionInformation.NewerVersion:
						panel.VersionErrorLabel.Text = GLPackagesText("packages", "install_version_new");
						panel.CurrentVersionNumberLabel.Text = oldPackage.PackageVersion.ToString();
						break;
					case VersionInformation.SameVersion:
						panel.VersionErrorLabel.Text = GLPackagesText("packages", "install_version_same");
						panel.CurrentVersionNumberLabel.Text = currentPackage.PackageVersion.ToString();
						break;
					case VersionInformation.OlderVersion:
						panel.VersionErrorLabel.Text = GLPackagesText("packages", "install_version_old");
						panel.CurrentVersionNumberLabel.Text = oldPackage.PackageVersion.ToString();
						break;
				}
				panel.NewVersionNumberLabel.Text = currentPackage.PackageVersion.ToString();
				if (currentPackage.Dependancies.Count != 0) {
					List<Package> brokenDependancies = Information.UpgradeDowngradeDependancies(currentPackage,
						Database.currentDatabase.InstalledRoutes, Database.currentDatabase.InstalledTrains);
					if (brokenDependancies != null) {
						PopulatePackageList(brokenDependancies, panel.BrokenTable, false, false, false);
					}
				}
				HideGLPanels();
				panel.ShowPanel(panel.VersionErrorPanel);
			}
			glPackagesControl?.Invalidate();
		}

		private void OnGLBack2Clicked() {
			if (currentOperation != PackageOperation.Creating) {
				ResetInstallerPanels();
			} else {
				HideGLPanels();
				glPackagesPanel.ShowPanel(glPackagesPanel.CreatePanel);
			}
		}

		private void OnGLProceedAnywayClicked() {
			glPackagesPanel.DependencyErrorPanel.IsVisible = false;
			if (currentOperation == PackageOperation.Uninstalling) {
				UninstallPackage(currentPackage, true);
			} else {
				glPackagesPanel.MissingText1.Text = GLPackagesText("packages", "install_dependancies_unmet");
				Extract(oldPackage);
			}
		}

		private void OnGLProceedAnyway1Clicked() {
			HideGLPanels();
			if (glPackagesPanel.OverwriteRadio.Checked) {
				Extract();
			} else if (glPackagesPanel.ReplaceRadio.Checked) {
				string result = string.Empty;
				Manipulation.UninstallPackage(currentPackage, Program.FileSystem.PackageDatabaseFolder, ref result);
				switch (currentPackage.PackageType) {
					case PackageType.Route:
						for (int i = Database.currentDatabase.InstalledRoutes.Count - 1; i >= 0; i--) {
							if (Database.currentDatabase.InstalledRoutes[i].GUID == currentPackage.GUID) {
								Database.currentDatabase.InstalledRoutes.RemoveAt(i);
							}
						}
						break;
					case PackageType.Train:
						for (int i = Database.currentDatabase.InstalledTrains.Count - 1; i >= 0; i--) {
							if (Database.currentDatabase.InstalledTrains[i].GUID == currentPackage.GUID) {
								Database.currentDatabase.InstalledTrains.RemoveAt(i);
							}
						}
						break;
					case PackageType.Other:
						for (int i = Database.currentDatabase.InstalledOther.Count - 1; i >= 0; i--) {
							if (Database.currentDatabase.InstalledOther[i].GUID == currentPackage.GUID) {
								Database.currentDatabase.InstalledOther.RemoveAt(i);
							}
						}
						break;
				}
				Extract();
			}
		}

		private void OnGLInstallFinishedClicked() {
			if (currentOperation != PackageOperation.Creating) {
				RefreshPackages();
			}
			ResetInstallerPanels();
		}

		private void Extract(Package packageToReplace = null) {
			if (workerThread.IsBusy) {
				MessageBox.Show(Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages", "error_busy_thread"}), Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
				return;
			}
			ProblemEncountered = false;
			glExtractFiles = null;
			glPackagesPanel.ShowPanel(glPackagesPanel.PleaseWaitPanel);
			workerThread.DoWork += delegate {
				string extractionDirectory;
				switch (currentPackage.PackageType) {
					case PackageType.Route:
						extractionDirectory = Program.FileSystem.RouteInstallationDirectory;
						break;
					case PackageType.Train:
						extractionDirectory = Program.FileSystem.TrainInstallationDirectory;
						break;
					case PackageType.Loksim3D:
						extractionDirectory = Program.FileSystem.LoksimPackageInstallationDirectory;
						break;
					default:
						extractionDirectory = Program.FileSystem.OtherInstallationDirectory;
						break;
				}
				string packageFiles = "";
				Manipulation.ExtractPackage(currentPackage, extractionDirectory, Program.FileSystem.PackageDatabaseFolder, ref packageFiles);
				if (ProblemEncountered == false && packageFiles != string.Empty) {
					glExtractFiles = packageFiles;
				}
			};
			workerThread.RunWorkerCompleted += delegate {
				GLPackagesPanel panel = glPackagesPanel;
				if (!ProblemEncountered) {
					if (glExtractFiles != null) {
						panel.FilesInstalledBox.Text = glExtractFiles;
					}
					switch (currentPackage.PackageType) {
						case PackageType.Route:
							if (packageToReplace != null) {
								for (int i = Database.currentDatabase.InstalledRoutes.Count; i > 0; i--) {
									if (Database.currentDatabase.InstalledRoutes[i - 1].GUID == currentPackage.GUID) {
										Database.currentDatabase.InstalledRoutes.Remove(Database.currentDatabase.InstalledRoutes[i - 1]);
									}
								}
							}
							Database.currentDatabase.InstalledRoutes.Add(currentPackage);
							break;
						case PackageType.Train:
							if (packageToReplace != null) {
								for (int i = Database.currentDatabase.InstalledTrains.Count; i > 0; i--) {
									if (Database.currentDatabase.InstalledTrains[i - 1].GUID == currentPackage.GUID) {
										Database.currentDatabase.InstalledTrains.Remove(Database.currentDatabase.InstalledTrains[i - 1]);
									}
								}
							}
							Database.currentDatabase.InstalledTrains.Add(currentPackage);
							break;
						default:
							if (packageToReplace != null) {
								for (int i = Database.currentDatabase.InstalledOther.Count; i > 0; i--) {
									if (Database.currentDatabase.InstalledOther[i - 1].GUID == currentPackage.GUID) {
										Database.currentDatabase.InstalledOther.Remove(Database.currentDatabase.InstalledOther[i - 1]);
									}
								}
							}
							Database.currentDatabase.InstalledOther.Add(currentPackage);
							break;
					}
					Database.currentDatabase.AddDependancies(currentPackage);
					panel.InstallSuccessLabel.Text = GLPackagesText("packages", "install_success");
					panel.InstallSuccessHeader.Text = GLPackagesText("packages", "install_success_header");
					panel.ListFilesInstalledLabel.Text = GLPackagesText("packages", "install_success_files");
				}
				panel.ShowPanel(panel.SuccessPanel);
			};
			workerThread.RunWorkerAsync();
			glPackagesControl?.Invalidate();
		}

		private void OnWorkerProgressChanged(object sender, ProgressReport e) {
			if (InvokeRequired) {
				BeginInvoke((MethodInvoker) delegate {
					OnWorkerProgressChanged(sender, e);
				});
				return;
			}
			glPackagesPanel.ProgressPercentLabel.Text = e.Progress + @"%";
			glPackagesPanel.ProgressFileLabel.Text = e.CurrentFile;
			glPackagesControl?.Invalidate();
		}

		private void OnWorkerReportsProblem(object sender, ProblemReport e) {
			if (InvokeRequired) {
				BeginInvoke((MethodInvoker) delegate {
					OnWorkerReportsProblem(sender, e);
				});
				return;
			}
			ProblemEncountered = true;
			GLPackagesPanel panel = glPackagesPanel;
			if (currentOperation != PackageOperation.Creating) {
				panel.InstallSuccessLabel.Text = GLPackagesText("packages", "install_failure");
				panel.InstallSuccessHeader.Text = GLPackagesText("packages", "install_failure_header");
			} else {
				panel.InstallSuccessLabel.Text = GLPackagesText("packages", "creation_failure");
				panel.InstallSuccessHeader.Text = GLPackagesText("packages", "creation_failure_header");
			}
			panel.ListFilesInstalledLabel.Text = GLPackagesText("packages", "creation_failure_error");
			panel.InstallFinishButton.Text = GLPackagesText("packages", "success");
			if (e.Exception is UnauthorizedAccessException && currentOperation != PackageOperation.Creating) {
				panel.FilesInstalledBox.Text = e.Exception.Message + Environment.NewLine + Environment.NewLine + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"errors", "security_checkaccess"});
				if (Program.CurrentHost.Platform == HostPlatform.MicrosoftWindows) {
					panel.FilesInstalledBox.Text += Environment.NewLine + Environment.NewLine + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"errors", "security_badlocation"});
				}
			} else {
				panel.FilesInstalledBox.Text = e.Exception + @"\r\n \r\n encountered whilst processing the following file: \r\n\r\n" +
											   e.CurrentFile + @" at " + e.Progress + @"% completion.";
				CrashHandler.LogCrash(e.Exception + Environment.StackTrace);
			}
			glPackagesControl?.Invalidate();
		}

		// ===== uninstall =====

		private void OnGLUninstallPackageClicked() {
			if (currentPackage != null && currentPackage.PackageType != PackageType.NotFound) {
				UninstallPackage(currentPackage);
			} else {
				MessageBox.Show(GLPackagesText("packages", "selection_none"), GLPackagesText("packages", "title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
			}
		}

		internal void UninstallPackage(Package packageToUninstall, bool force = false) {
			currentOperation = PackageOperation.Uninstalling;
			List<Package> packages;
			switch (packageToUninstall.PackageType) {
				case PackageType.Route:
					packages = Database.currentDatabase.InstalledRoutes;
					break;
				case PackageType.Train:
					packages = Database.currentDatabase.InstalledTrains;
					break;
				case PackageType.Other:
					packages = Database.currentDatabase.InstalledOther;
					break;
				default:
					throw new Exception("Unknown package type");
			}
			string uninstallResults = "";
			List<Package> brokenDependancies = Database.CheckUninstallDependancies(packageToUninstall.DependantPackages);
			if (brokenDependancies.Count != 0 && force == false) {
				PopulatePackageList(brokenDependancies, glPackagesPanel.DependenciesTable, false, false, false);
				glPackagesPanel.MissingText1.Text = GLPackagesText("packages", "uninstall_broken");
				HideGLPanels();
				glPackagesPanel.ShowPanel(glPackagesPanel.DependencyErrorPanel);
				return;
			}
			if (Manipulation.UninstallPackage(packageToUninstall, Program.FileSystem.PackageDatabaseFolder, ref uninstallResults)) {
				packages.Remove(packageToUninstall);
				switch (packageToUninstall.PackageType) {
					case PackageType.Other:
						DatabaseFunctions.CleanDirectory(Program.FileSystem.OtherInstallationDirectory, ref uninstallResults);
						break;
					case PackageType.Route:
						DatabaseFunctions.CleanDirectory(Program.FileSystem.RouteInstallationDirectory, ref uninstallResults);
						break;
					case PackageType.Train:
						DatabaseFunctions.CleanDirectory(Program.FileSystem.TrainInstallationDirectory, ref uninstallResults);
						break;
				}
				glPackagesPanel.UninstallSuccessLabel.Text = GLPackagesText("packages", "uninstall_success");
				glPackagesPanel.UninstallSuccessHeader.Text = GLPackagesText("packages", "uninstall_success_header");
				glPackagesPanel.UninstallResultBox.Text = uninstallResults;
				HideGLPanels();
				glPackagesPanel.ShowPanel(glPackagesPanel.UninstallResultPanel);
			} else {
				glPackagesPanel.UninstallSuccessLabel.Text = GLPackagesText("packages", "uninstall_success");
				glPackagesPanel.UninstallSuccessHeader.Text = GLPackagesText("packages", "uninstall_success_header");
				if (uninstallResults == null) {
					glPackagesPanel.UninstallResultBox.Text = GLPackagesText("packages", "uninstall_missing_xml");
					currentPackage = packageToUninstall;
					RemoveFromDatabase = false;
				} else {
					glPackagesPanel.UninstallResultBox.Text = uninstallResults;
				}
			}
			HideGLPanels();
			glPackagesPanel.ShowPanel(glPackagesPanel.UninstallResultPanel);
			currentOperation = PackageOperation.None;
			glPackagesControl?.Invalidate();
		}

		private void OnGLUninstallFinishClicked() {
			if (currentPackage != null) {
				if (RemoveFromDatabase == false) {
					if (MessageBox.Show(GLPackagesText("packages", "uninstall_database_remove"), GLPackagesText("packages", "title"), MessageBoxButtons.YesNo) == DialogResult.Yes) {
						RemoveFromDatabase = true;
					}
				}
				if (RemoveFromDatabase) {
					switch (currentPackage.PackageType) {
						case PackageType.Other:
							Database.currentDatabase.InstalledOther.Remove(currentPackage);
							break;
						case PackageType.Route:
							Database.currentDatabase.InstalledRoutes.Remove(currentPackage);
							break;
						case PackageType.Train:
							Database.currentDatabase.InstalledTrains.Remove(currentPackage);
							break;
					}
				}
				currentPackage = null;
			}
			RefreshPackages();
			ResetInstallerPanels();
		}

		// ===== dependency picker =====

		internal void AddDependendsReccomends(Package packageToAdd, ref List<Package> dependsRecommendsList, bool recommendsOnly) {
			try {
				int row = glPackagesPanel.AvailableTable.SelectedIndex;
				string key = GLPackageKey(glPackagesPanel.AvailableTable, row);
				selectedDependacies.Add(key);
				glPackagesPanel.AvailableTable.Rows.RemoveAt(row);
				if (dependsRecommendsList == null) {
					dependsRecommendsList = new List<Package>();
				}
				packageToAdd.PackageVersion = null;
				dependsRecommendsList.Add(packageToAdd);
				glPackagesPanel.AvailableTable.SelectedIndex = -1;
				if (currentPackage.Dependancies != null)
					PopulatePackageList(currentPackage.Dependancies, glPackagesPanel.SelectedTable, false, true, false);
				if (currentPackage.Reccomendations != null)
					PopulatePackageList(currentPackage.Reccomendations, glPackagesPanel.SelectedTable, false, false, true);
			} catch {
				// Ignored, as before
			}
		}

		private void OnGLDependsClicked() {
			if (dependantPackage == null) return;
			if (ShowVersionDialog(ref dependantPackage.MinimumVersion, ref dependantPackage.MaximumVersion, dependantPackage.Version, GLPackagesText("packages", "creation_dependancies_add")) == DialogResult.OK) {
				AddDependendsReccomends(dependantPackage, ref currentPackage.Dependancies, false);
				dependantPackage = null;
			}
		}

		private void OnGLRecommendsClicked() {
			if (dependantPackage == null) return;
			if (ShowVersionDialog(ref dependantPackage.MinimumVersion, ref dependantPackage.MaximumVersion, dependantPackage.Version, GLPackagesText("packages", "creation_reccomends_add")) == DialogResult.OK) {
				AddDependendsReccomends(dependantPackage, ref currentPackage.Reccomendations, true);
				dependantPackage = null;
			}
		}

		private void OnGLRemoveDependencyClicked() {
			try {
				int row = glPackagesPanel.SelectedTable.SelectedIndex;
				if (row < 0) return;
				string key = GLPackageKey(glPackagesPanel.SelectedTable, row);
				selectedDependacies.Remove(key);
				string[] cells = glPackagesPanel.SelectedTable.Rows[row];
				string kind = cells.Length > 1 ? cells[cells.Length - 2] : null;
				if (kind == GLPackagesText("packages", "dependancy")) {
					currentPackage.Dependancies.Remove(currentPackage.Dependancies.FirstOrDefault(x => x.GUID == key));
				} else {
					currentPackage.Reccomendations.Remove(currentPackage.Reccomendations.FirstOrDefault(x => x.GUID == key));
				}
				glPackagesPanel.SelectedTable.Rows.RemoveAt(row);
				glPackagesPanel.SelectedTable.SelectedIndex = -1;
				switch (glPackagesPanel.DependencyTypeDropdown.SelectedIndex) {
					case 0: PopulatePackageList(Database.currentDatabase.InstalledRoutes, glPackagesPanel.AvailableTable, true, false, false); break;
					case 1: PopulatePackageList(Database.currentDatabase.InstalledTrains, glPackagesPanel.AvailableTable, true, false, false); break;
					case 2: PopulatePackageList(Database.currentDatabase.InstalledOther, glPackagesPanel.AvailableTable, true, false, false); break;
				}
			} catch {
				// Ignored, as before
			}
		}

		private void OnGLCreatePackageClicked() {
			if (workerThread.IsBusy) {
				MessageBox.Show(GLPackagesText("packages", "error_busy_thread"), Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
				return;
			}
			string directory = Path.GetDirectoryName(currentPackage.FileName);
			try {
				if (directory == null) {
					throw new DirectoryNotFoundException();
				}
				if (!Directory.Exists(directory)) {
					throw new DirectoryNotFoundException(directory);
				}
				if (!Program.CurrentHost.MonoRuntime) {
					Directory.GetAccessControl(directory);
				}
				using (FileStream fs = File.OpenWrite(currentPackage.FileName)) {
					// Just attempt to open the file for writing as a test
				}
			} catch (Exception ex) {
				if (ex is DirectoryNotFoundException) {
					if (ex.Message == string.Empty) {
						MessageBox.Show(GLPackagesText("packages", "filename_empty"), Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Hand);
					} else {
						MessageBox.Show(GLPackagesText("packages", "directory_missing") + ex.Message, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Hand);
					}
				} else if (ex is UnauthorizedAccessException) {
					MessageBox.Show(GLPackagesText("packages", "directory_nowrite") + directory, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Hand);
				} else {
					MessageBox.Show(GLPackagesText("packages", "file_generic") + currentPackage.FileName, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Hand);
				}
				return;
			}
			HideGLPanels();
			glPackagesPanel.ShowPanel(glPackagesPanel.PleaseWaitPanel);
			ProblemEncountered = false;
			workerThread.DoWork += delegate {
				Manipulation.CreatePackage(currentPackage, Interface.CurrentOptions.packageCompressionType, currentPackage.FileName, ImageFile, filesToPackage);
			};
			workerThread.RunWorkerCompleted += delegate {
				if (ProblemEncountered == false) {
					string text = "";
					if (filesToPackage != null && filesToPackage.Count > 0) {
						for (int i = 0; i < filesToPackage.Count; i++) {
							text += filesToPackage[i].relativePath + "\r\n";
						}
					}
					glPackagesPanel.FilesInstalledBox.Text = text;
					glPackagesPanel.InstallSuccessLabel.Text = GLPackagesText("packages", "creation_success");
					glPackagesPanel.InstallSuccessHeader.Text = GLPackagesText("packages", "creation_success_header");
					glPackagesPanel.ListFilesInstalledLabel.Text = GLPackagesText("packages", "creation_success_files");
					glPackagesPanel.InstallFinishButton.Text = GLPackagesText("packages", "success");
				}
				glPackagesPanel.ShowPanel(glPackagesPanel.SuccessPanel);
			};
			workerThread.RunWorkerAsync();
			glPackagesControl?.Invalidate();
		}

		// ===== creation wizard =====

		private void OnGLCreatePackageButtonClicked() {
			currentPackage = null;
			HideGLPanels();
			glPackagesPanel.SelectButton.IsVisible = false;
			glPackagesPanel.NextButton.Enabled = true;
			glPackagesPanel.ShowPanel(glPackagesPanel.CreatePanel);
			glPackagesControl?.Invalidate();
		}

		private void OnGLCreateProceedClicked() {
			GLPackagesPanel panel = glPackagesPanel;
			if (currentPackage == null || currentPackage.GUID == null) {
				return;
			}
			if (filesToPackage == null || filesToPackage.Count == 0) {
				MessageBox.Show(GLPackagesText("packages", "creation_invalid_nofiles"));
				return;
			}
			currentPackage.FileName = panel.FileNameField.Text;
			FileInfo fi = null;
			try {
				fi = new FileInfo(currentPackage.FileName);
			} catch {
				// Checked below
			}
			if (fi == null) {
				MessageBox.Show(GLPackagesText("packages", "creation_invalid_filename"));
				return;
			}
			try {
				File.Delete(currentPackage.FileName);
			} catch {
				MessageBox.Show(GLPackagesText("packages", "creation_invalid_filename"));
				return;
			}
			panel.SelectButton.Text = GLPackagesText("packages", "creation_proceed");
			currentOperation = PackageOperation.Creating;
			switch (newPackageType) {
				case PackageType.Route:
					TryLoadGLImage(panel.PackageImage, "route_unknown.png");
					break;
				case PackageType.Train:
					TryLoadGLImage(panel.PackageImage, "train_unknown.png");
					break;
				default:
					TryLoadGLImage(panel.PackageImage, "logo.png");
					break;
			}
			panel.InstallText.Text = GLPackagesText("packages", "enter_details_header");
			panel.NameField.Text = currentPackage.Name;
			panel.VersionField.Text = currentPackage.Version;
			panel.AuthorField.Text = currentPackage.Author;
			if (currentPackage.Description != null) {
				panel.DescriptionBox.Text = currentPackage.Description.Replace("\\r\\n", "\r\n");
			}
			HideGLPanels();
			panel.DescriptionBox.ReadOnly = false;
			panel.NameField.Enabled = true;
			panel.VersionField.Enabled = true;
			panel.AuthorField.Enabled = true;
			panel.ShowPanel(panel.InstallPanel);
			glPackagesControl?.Invalidate();
		}

		private void OnGLQ1Changed() {
			GLPackagesPanel panel = glPackagesPanel;
			filesToPackage = null;
			panel.FilesToPackageBox.Text = string.Empty;
			if (panel.Q1YesRadio.Checked) {
				if (Database.currentDatabase.InstalledRoutes.Count == 0 && Database.currentDatabase.InstalledTrains.Count == 0 && Database.currentDatabase.InstalledOther.Count == 0) {
					MessageBox.Show(GLPackagesText("packages", "replace_noneavailable"));
					glUpdatingPackages = true;
					panel.Q1NoRadio.Checked = true;
					glUpdatingPackages = false;
					return;
				}
				panel.ReplaceBox.IsVisible = true;
				panel.NewPackageBox.IsVisible = false;
				switch (newPackageType) {
					case PackageType.Route:
						PopulatePackageList(Database.currentDatabase.InstalledRoutes, panel.ReplaceTable, true, false, false);
						break;
					case PackageType.Train:
						PopulatePackageList(Database.currentDatabase.InstalledTrains, panel.ReplaceTable, true, false, false);
						break;
					case PackageType.Other:
						PopulatePackageList(Database.currentDatabase.InstalledOther, panel.ReplaceTable, true, false, false);
						break;
				}
				panel.ReplaceTable.SelectedIndex = -1;
			} else {
				panel.ReplaceBox.IsVisible = false;
				panel.NewPackageBox.IsVisible = true;
				SetContainerEnabled(panel.NewPackageBox, true);
				CreateNewGLPackage();
			}
			glPackagesControl?.Invalidate();
		}

		private void OnGLQ2Changed() {
			GLPackagesPanel panel = glPackagesPanel;
			filesToPackage = null;
			panel.FilesToPackageBox.Text = string.Empty;
			panel.Q1YesRadio.Enabled = true;
			panel.Q1NoRadio.Enabled = true;
			panel.ReplaceQuestionLabel.Enabled = true;
			if (panel.Q2RouteRadio.Checked) {
				newPackageType = PackageType.Route;
			} else if (panel.Q2TrainRadio.Checked) {
				newPackageType = PackageType.Train;
			} else {
				newPackageType = PackageType.Other;
			}
			if (panel.Q1YesRadio.Checked) {
				panel.ReplaceBox.IsVisible = true;
				panel.NewPackageBox.IsVisible = false;
				switch (newPackageType) {
					case PackageType.Route:
						PopulatePackageList(Database.currentDatabase.InstalledRoutes, panel.ReplaceTable, true, false, false);
						break;
					case PackageType.Train:
						PopulatePackageList(Database.currentDatabase.InstalledTrains, panel.ReplaceTable, true, false, false);
						break;
					case PackageType.Other:
						PopulatePackageList(Database.currentDatabase.InstalledOther, panel.ReplaceTable, true, false, false);
						break;
				}
				panel.ReplaceTable.SelectedIndex = -1;
			} else {
				panel.ReplaceBox.IsVisible = false;
				panel.NewPackageBox.IsVisible = true;
				SetContainerEnabled(panel.NewPackageBox, false);
				if (panel.Q1YesRadio.Checked || panel.Q1NoRadio.Checked) {
					CreateNewGLPackage();
					SetContainerEnabled(panel.NewPackageBox, true);
				}
			}
			glPackagesControl?.Invalidate();
		}

		private void CreateNewGLPackage() {
			GLPackagesPanel panel = glPackagesPanel;
			currentPackage = new Package {
				Name = panel.NameField.Text,
				Author = panel.AuthorField.Text,
				Description = panel.DescriptionBox.Text.Replace("\r\n", "\\r\\n"),
				GUID = Guid.NewGuid().ToString(),
				PackageVersion = new Version(0, 0, 0, 0),
				PackageType = newPackageType
			};
			panel.GUIDField.Text = currentPackage.GUID;
			panel.SaveFileButton.Enabled = true;
		}

		private void OnGLReplaceSelectClicked() {
			if (glPackagesPanel.ReplaceTable.SelectedIndex < 0) {
				return;
			}
			GLPackagesPanel panel = glPackagesPanel;
			panel.NewGUIDLabel.Text = GLPackagesText("packages", "creation_replace_id");
			panel.GUIDField.Text = currentPackage.GUID;
			SetContainerEnabled(panel.NewPackageBox, true);
			panel.AddItemsButton.Enabled = true;
			panel.ClearSelectionButton.Enabled = true;
			panel.SaveFileButton.Enabled = true;
			panel.ReplaceBox.IsVisible = false;
			panel.NewPackageBox.IsVisible = true;
			glPackagesControl?.Invalidate();
		}

		private void OnGLAddPackageItemsClicked() {
			GLPackagesPanel panel = glPackagesPanel;
			bool dialogOk = false;
			string[] files = null;
			string folder = string.Empty;
			string folderDisplay = string.Empty;
			if (OpenTK.Configuration.RunningOnMacOS || OpenTK.Configuration.RunningOnLinux) {
				FolderBrowserDialog monoDialog = new FolderBrowserDialog();
				monoDialog.RootFolder = Environment.SpecialFolder.MyComputer;
				if (lastSelectedFolder != null) monoDialog.SelectedPath = lastSelectedFolder;
				if (monoDialog.ShowDialog() == DialogResult.OK) {
					lastSelectedFolder = monoDialog.SelectedPath;
					folder = Directory.GetParent(monoDialog.SelectedPath)?.ToString();
					folderDisplay = monoDialog.SelectedPath;
					files = Directory.GetFiles(folderDisplay, "*.*", SearchOption.AllDirectories);
					dialogOk = true;
				}
			} else {
				FolderSelectDialog dialog = new FolderSelectDialog();
				if (lastSelectedFolder != null) dialog.InitialDirectory = lastSelectedFolder;
				if (dialog.Show(Handle)) {
					dialogOk = true;
					lastSelectedFolder = dialog.FileName;
					folder = Directory.GetParent(dialog.FileName)?.ToString();
					folderDisplay = dialog.FileName;
					files = Directory.GetFiles(dialog.FileName, "*.*", SearchOption.AllDirectories);
				}
			}
			if (dialogOk && files.Length != 0 && folder != null) {
				panel.FilesToPackageBox.Text += folderDisplay + Environment.NewLine;
				List<PackageFile> tempList = new List<PackageFile>();
				for (int i = 0; i < files.Length; i++) {
					PackageFile tempFile = new PackageFile {
						absolutePath = files[i],
						relativePath = files[i].Replace(folder, "")
					};
					tempList.Add(tempFile);
				}
				if (filesToPackage == null) {
					filesToPackage = new List<PackageFile>();
				}
				filesToPackage.AddRange(DatabaseFunctions.FindFileLocations(tempList));
			}
			glPackagesControl?.Invalidate();
		}

		private void OnGLSaveFileNameClicked() {
			SaveFileDialog saveDialog = new SaveFileDialog {
				Title = GLPackagesText("packages", "creation_save"),
				CheckPathExists = true,
				DefaultExt = "zip",
				Filter = @"ZIP files (*.zip)|*.zip|All files (*.*)|*.*",
				FilterIndex = 2,
				RestoreDirectory = true
			};
			if (saveDialog.ShowDialog() == DialogResult.OK) {
				currentPackage.FileName = saveDialog.FileName;
				glPackagesPanel.FileNameField.Text = saveDialog.FileName;
			}
		}

		private void ResetInstallerPanels() {
			GLPackagesPanel panel = glPackagesPanel;
			if (panel == null) {
				return;
			}
			HideGLPanels();
			panel.ShowPanel(panel.ListPanel);
			currentOperation = PackageOperation.None;
			glUpdatingPackages = true;
			try {
				panel.Q1YesRadio.Checked = false;
				panel.Q1NoRadio.Checked = false;
				panel.Q2RouteRadio.Checked = false;
				panel.Q2TrainRadio.Checked = false;
				panel.Q2OtherRadio.Checked = false;
			} finally {
				glUpdatingPackages = false;
			}
			TryLoadGLImage(panel.PackageImage, "route_unknown.png");
			TryLoadGLImage(panel.ProcessingImage, "logo.png");
			panel.GUIDField.Text = string.Empty;
			panel.GUIDField.Enabled = false;
			panel.SaveFileButton.Enabled = false;
			panel.ReplaceBox.IsVisible = false;
			SetContainerEnabled(panel.NewPackageBox, false);
			panel.NewPackageBox.IsVisible = true;
			panel.DescriptionBox.ReadOnly = true;
			panel.NameField.Enabled = false;
			panel.VersionField.Enabled = false;
			panel.AuthorField.Enabled = false;
			currentOperation = PackageOperation.None;
			currentPackage = null;
			dependantPackage = null;
			newPackageType = PackageType.NotFound;
			ImageFile = null;
			RemoveFromDatabase = true;
			selectedDependacies = new List<string>();
			filesToPackage = null;
			panel.AvailableTable.Rows.Clear();
			panel.SelectedTable.Rows.Clear();
			panel.AuthorField.Text = GLPackagesText("packages", "selection_none");
			panel.NameField.Text = GLPackagesText("packages", "selection_none");
			panel.DescriptionBox.Text = GLPackagesText("packages", "selection_none");
			panel.VersionField.Text = GLPackagesText("packages", "selection_none");
			panel.SelectButton.Text = GLPackagesText("packages", "install_select");
			panel.NewGUIDLabel.Text = GLPackagesText("packages", "creation_new_guid");
			glPackageWebsite = null;
			panel.WebsiteButton.Text = GLPackagesText("packages", "selection_none_website");
			panel.Back2Button.Text = GLPackagesText("packages", "button_back");
			panel.NextButton.Enabled = false;
			panel.SelectButton.IsVisible = true;
			while (workerThread.IsBusy) {
				Thread.Sleep(10);
			}
			workerThread = new BackgroundWorker();
			glPackagesControl?.Invalidate();
		}

		// ===== legacy WinForms input dialogs (kept verbatim) =====

		private static DialogResult ShowInputDialog(ref string input) {
			Size size = new Size(200, 70);
			Form inputBox = new Form {
				FormBorderStyle = FormBorderStyle.FixedDialog,
				MaximizeBox = false,
				MinimizeBox = false,
				StartPosition = FormStartPosition.CenterScreen,
				ClientSize = size,
				Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages", "list_website"})
			};
			TextBox textBox = new TextBox {
				Size = new Size(size.Width - 10, 23),
				Location = new Point(5, 5),
				Text = input
			};
			inputBox.Controls.Add(textBox);
			System.Windows.Forms.Button okButton = new System.Windows.Forms.Button {
				DialogResult = DialogResult.OK,
				Name = "okButton",
				Size = new Size(75, 26),
				Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages", "button_ok"}),
				Location = new Point(size.Width - 80 - 80, 39)
			};
			inputBox.Controls.Add(okButton);
			System.Windows.Forms.Button cancelButton = new System.Windows.Forms.Button {
				DialogResult = DialogResult.Cancel,
				Name = "cancelButton",
				Size = new Size(75, 26),
				Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages", "button_cancel"}),
				Location = new Point(size.Width - 80, 39)
			};
			inputBox.Controls.Add(cancelButton);
			inputBox.AcceptButton = okButton;
			inputBox.CancelButton = cancelButton;
			DialogResult result = inputBox.ShowDialog();
			input = textBox.Text;
			return result;
		}

		private static DialogResult ShowVersionDialog(ref Version minimumVersion, ref Version maximumVersion, string currentVersion, string label) {
			Size size = new Size(300, 80);
			Form inputBox = new Form {
				FormBorderStyle = FormBorderStyle.FixedDialog,
				MaximizeBox = false,
				MinimizeBox = false,
				StartPosition = FormStartPosition.CenterScreen,
				ClientSize = size,
				Text = label
			};
			System.Windows.Forms.Label minLabel = new System.Windows.Forms.Label {
				Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages", "list_minimum"}),
				Location = new Point(5, 6)
			};
			inputBox.Controls.Add(minLabel);
			TextBox textBox = new TextBox {
				Size = new Size(size.Width - 110, 23),
				Location = new Point(105, 5),
				Text = currentVersion
			};
			inputBox.Controls.Add(textBox);
			System.Windows.Forms.Label maxLabel = new System.Windows.Forms.Label {
				Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages", "list_maximum"}),
				Location = new Point(5, 26)
			};
			inputBox.Controls.Add(maxLabel);
			TextBox textBox2 = new TextBox {
				Size = new Size(size.Width - 110, 23),
				Location = new Point(105, 25),
				Text = currentVersion
			};
			inputBox.Controls.Add(textBox2);
			System.Windows.Forms.Button okButton = new System.Windows.Forms.Button {
				DialogResult = DialogResult.OK,
				Name = "okButton",
				Size = new Size(75, 23),
				Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages", "button_ok"}),
				Location = new Point(size.Width - 80 - 80, 49)
			};
			inputBox.Controls.Add(okButton);
			System.Windows.Forms.Button cancelButton = new System.Windows.Forms.Button {
				DialogResult = DialogResult.Cancel,
				Name = "cancelButton",
				Size = new Size(75, 23),
				Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages", "button_cancel"}),
				Location = new Point(size.Width - 80, 49)
			};
			inputBox.Controls.Add(cancelButton);
			inputBox.AcceptButton = okButton;
			inputBox.CancelButton = cancelButton;
			DialogResult result = inputBox.ShowDialog();
			try {
				if (string.IsNullOrEmpty(textBox.Text) || textBox.Text == @"0") {
					minimumVersion = null;
				} else {
					minimumVersion = Version.Parse(textBox.Text);
				}
				if (string.IsNullOrEmpty(textBox2.Text) || textBox2.Text == @"0") {
					maximumVersion = null;
				} else {
					maximumVersion = Version.Parse(textBox2.Text);
				}
			} catch {
				MessageBox.Show(Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"packages", "creation_version_invalid"}));
			}
			return result;
		}

		private void GlPackagesControlPaint(object sender, PaintEventArgs e) {
			if (!glPackagesReady || glPackagesFailed) {
				return;
			}
			try {
				glPackagesControl.MakeCurrent();
				int pw = glPackagesControl.ClientSize.Width;
				int ph = glPackagesControl.ClientSize.Height;
				if (pw <= 0 || ph <= 0) {
					return;
				}
				float scale = (float)glPackagesRenderer.ScaleFactor.X;
				int layoutWidth = (int)(pw * scale);
				int layoutHeight = (int)(ph * scale);
				if (glPackagesRenderer.Screen.Width != layoutWidth || glPackagesRenderer.Screen.Height != layoutHeight) {
					glPackagesRenderer.Screen.Width = layoutWidth;
					glPackagesRenderer.Screen.Height = layoutHeight;
					glPackagesRenderer.Rectangle.Update();
					glPackagesRenderer.OpenGlString.Update();
				}
				GL.Viewport(0, 0, pw, ph);
				Color128 bg = GLTheme.PanelBackground;
				GL.ClearColor(bg.R, bg.G, bg.B, bg.A);
				GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

				BaseRenderer renderer = glPackagesRenderer;
				renderer.PushMatrix(MatrixMode.Projection);
				Matrix4D.CreateOrthographicOffCenter(0.0f, layoutWidth, layoutHeight, 0.0f, -1.0f, 1.0f, out renderer.CurrentProjectionMatrix);
				renderer.PushMatrix(MatrixMode.Modelview);
				renderer.CurrentViewMatrix = Matrix4D.Identity;

				glPackagesRoot.Size = new Vector2(layoutWidth, layoutHeight);
				glPackagesRoot.Draw();

				renderer.PopMatrix(MatrixMode.Modelview);
				renderer.PopMatrix(MatrixMode.Projection);
				glPackagesControl.SwapBuffers();
			} catch (Exception ex) {
				FailGLPackagesPage(ex);
			}
		}

		private void FailGLPackagesPage(Exception ex) {
			if (glPackagesFailed) {
				return;
			}
			glPackagesFailed = true;
			glPackagesReady = false;
			try {
				Program.FileSystem.AppendToLogFile("GLUI packages page failed: " + ex);
			} catch {
				// ignored
			}
			if (glPackagesControl != null) {
				glPackagesControl.Visible = false;
			}
			try {
				MessageBox.Show("The OpenGL package page could not be initialised, so packages cannot be managed.\n\n" + ex.Message,
					"OpenBVE", MessageBoxButtons.OK, MessageBoxIcon.Error);
			} catch {
				// ignored
			}
		}

		private void GlPackagesOnClosed(object sender, EventArgs e) {
			try {
				if (glPackagesRenderer != null && glPackagesControl != null && !glPackagesControl.IsDisposed) {
					glPackagesControl.MakeCurrent();
					glPackagesRenderer.VisibilityThreadShouldRun = false;
					glPackagesRenderer.DeInitialize();
				}
			} catch {
				// The GL context may already be gone; nothing useful to do.
			}
		}
	}
}
