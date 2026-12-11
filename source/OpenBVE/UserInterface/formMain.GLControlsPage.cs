using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using LibRender2;
using LibRender2.Primitives;
using LibRender2.Textures;
using OpenBve.Graphics;
using OpenBve.Input;
using OpenBve.UserInterface;
using OpenBveApi;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Textures;
using OpenTK.Graphics.OpenGL;
using OpenTK.Input;
using Key = OpenBveApi.Input.Key;
using Path = OpenBveApi.Path;
using Vector2 = OpenBveApi.Math.Vector2;

namespace OpenBve {
	internal partial class formMain {
		// GLUI customize-controls page: native GLUI implementation (no WinForms
		// mirroring, no WinForms fallback), mirroring the start/review hosting.
		// The editor mutates Interface.CurrentControls in place (same array the
		// save path persists); joystick/keyboard grab polling runs from the
		// form timer tick. Device icons are dropped (assignment text describes
		// the method); the joystick visualisation is GLJoystickView.
		private OpenTK.GLControl glControlsControl;
		private NewRenderer glControlsRenderer;
		private GLPanelContainer glControlsRoot;
		private GLControlsPanel glControlsPanel;
		private GLJoystickView glJoystickView;
		private bool glControlsReady;
		private bool glControlsFailed;
		private bool glUpdatingControls;
		private bool glKeyGrab;
		private bool glJoystickGrab;
		private readonly List<Translations.Command> glCommandKeys = new List<Translations.Command>();
		private readonly List<Key> glKeyList = new List<Key>();
		private readonly Dictionary<Image, Texture> glDeviceIconCache = new Dictionary<Image, Texture>();
		private readonly List<Bitmap> glDeviceBitmaps = new List<Bitmap>();

		private void GlControlsPageOnLoad(object sender, EventArgs e) {
			SetupGLControlsPage();
		}

		private void SetupGLControlsPage() {
			try {
				glControlsRenderer = new NewRenderer(Program.CurrentHost, Interface.CurrentOptions, Program.FileSystem);
				glControlsRenderer.Screen.Width = panelControls.Width;
				glControlsRenderer.Screen.Height = panelControls.Height;

				glControlsControl = new OpenTK.GLControl {
					Dock = DockStyle.Fill,
					VSync = false,
					BackColor = Color.Gray
				};
				glControlsControl.Load += GlControlsControlLoad;
				glControlsControl.Paint += GlControlsControlPaint;
				int ScaleX(int x) => (int)(x * glControlsRenderer.ScaleFactor.X);
				int ScaleY(int y) => (int)(y * glControlsRenderer.ScaleFactor.Y);
				glControlsControl.MouseDown += (s, e) => {
					if (e.Button == MouseButtons.Left && glControlsReady) {
						glControlsControl.Focus();
						glControlsRoot.MouseDown(ScaleX(e.X), ScaleY(e.Y));
						glControlsControl.Invalidate();
					}
				};
				glControlsControl.MouseMove += (s, e) => {
					if (glControlsReady) {
						glControlsRoot.MouseMove(ScaleX(e.X), ScaleY(e.Y));
						glControlsControl.Invalidate();
					}
				};
				glControlsControl.MouseUp += (s, e) => {
					if (e.Button == MouseButtons.Left && glControlsReady) {
						glControlsRoot.MouseUp(ScaleX(e.X), ScaleY(e.Y));
						glControlsControl.Invalidate();
					}
				};
				glControlsControl.MouseWheel += (s, e) => {
					if (glControlsReady) {
						glControlsRoot.MouseWheel(e.Delta / 120);
						glControlsControl.Invalidate();
					}
				};
				glControlsControl.TabStop = false;
				glControlsControl.PreviewKeyDown += (s, e) => {
					if (!glControlsReady) return;
					if (e.KeyCode == Keys.Tab) {
						if (e.Shift) glControlsRoot.MoveFocusPrevious();
						else glControlsRoot.MoveFocusNext();
						e.IsInputKey = true;
						glControlsControl.Invalidate();
					}
				};
				glControlsControl.KeyDown += (s, e) => {
					if (!glControlsReady || e.KeyCode == Keys.Tab) return;
					OpenTK.Input.Key? key = WinFormsKeyToOpenTK(e.KeyCode);
					if (key != null) {
						GLControl.FocusedControl?.KeyDown(key.Value);
						glControlsControl.Invalidate();
					}
				};
				glControlsControl.Resize += (s, e) => glControlsControl.Invalidate();
				for (int i = panelControls.Controls.Count - 1; i >= 0; i--) {
					panelControls.Controls.RemoveAt(i);
				}
				panelControls.Controls.Add(glControlsControl);
				glControlsControl.BringToFront();
				Closed += GlControlsOnClosed;
			} catch (Exception ex) {
				FailGLControlsPage(ex);
			}
		}

		private void GlControlsControlLoad(object sender, EventArgs e) {
			try {
				glControlsControl.MakeCurrent();
				if (Program.Renderer.TextureManager == null) {
					ConstructorInfo ctor = typeof(TextureManager).GetConstructor(
						BindingFlags.NonPublic | BindingFlags.Instance, null,
						new[] {typeof(OpenBveApi.Hosts.HostInterface), typeof(BaseRenderer)}, null);
					Program.Renderer.TextureManager = (TextureManager)ctor.Invoke(new object[] {Program.CurrentHost, Program.Renderer});
				}
				EnsureGLPlugins();
				glControlsRenderer.Initialize();
				BuildGLControlsPage();
				PopulateGLControlsPage();
				glControlsReady = true;
				glControlsControl.Invalidate();
			} catch (Exception ex) {
				FailGLControlsPage(ex);
			}
		}

		private Texture GetGLDeviceTexture(Image image) {
			if (image == null) {
				return null;
			}
			if (glDeviceIconCache.TryGetValue(image, out Texture cached)) {
				return cached;
			}
			try {
				Bitmap bmp = new Bitmap(image);
				glDeviceBitmaps.Add(bmp);
				Texture tex = glControlsRenderer.TextureManager.RegisterTexture(bmp);
				glControlsRenderer.TextureManager.LoadTexture(ref tex, OpenGlTextureWrapMode.ClampClamp, 0, Interface.CurrentOptions.Interpolation, Interface.CurrentOptions.AnisotropicFilteringLevel);
				glDeviceIconCache[image] = tex;
				return tex;
			} catch {
				return null;
			}
		}

		private void BuildGLControlsPage() {
			BaseRenderer renderer = glControlsRenderer;

			glControlsRoot = GLUI.PanelContainer(renderer, panelControls.Width, panelControls.Height, 0f);
			glControlsRoot.Location = new Vector2(0, 0);
			glControlsRoot.Size = new Vector2(panelControls.Width, panelControls.Height);
			glControlsRoot.CornerRadius = 0f;

			glControlsPanel = GLUI.ControlsPanel(renderer, panelControls.Width, panelControls.Height);
			GLControlsPanel panel = glControlsPanel;
			panel.ControlsTable.SelectionChanged += (s, e) => OnGLControlSelectionChanged();
			panel.CommandDropdown.SelectionChanged += (s, e) => OnGLCommandChanged();
			panel.CommandOptionNumber.ValueChanged += (s, e) => OnGLCommandOptionChanged();
			panel.KeyboardRadio.OnCheckedChanged += (s, e) => OnGLKeyboardMethodChanged();
			panel.JoystickRadio.OnCheckedChanged += (s, e) => OnGLJoystickMethodChanged();
			panel.KeyboardKeyDropdown.SelectionChanged += (s, e) => OnGLKeyboardKeyChanged();
			panel.ShiftCheck.OnCheckedChanged += (s, e) => OnGLModifiersChanged();
			panel.CtrlCheck.OnCheckedChanged += (s, e) => OnGLModifiersChanged();
			panel.AltCheck.OnCheckedChanged += (s, e) => OnGLModifiersChanged();
			panel.GrabButton.OnClick += (s, e) => OnGLGrabClicked();
			panel.AddButton.OnClick += (s, e) => OnGLAddControl();
			panel.RemoveButton.OnClick += (s, e) => OnGLRemoveControl();
			panel.UpButton.OnClick += (s, e) => OnGLMoveControl(-1);
			panel.DownButton.OnClick += (s, e) => OnGLMoveControl(1);
			panel.ImportButton.OnClick += (s, e) => OnGLImportControls();
			panel.ExportButton.OnClick += (s, e) => OnGLExportControls();
			panel.ResetButton.OnClick += (s, e) => OnGLResetControls();
			glControlsRoot.Children.Add(panel);

			glJoystickView = new GLJoystickView(renderer);
			glJoystickView.JoystickTexture = GetGLDeviceTexture(JoystickImage);
			glJoystickView.RailDriverTexture = GetGLDeviceTexture(RailDriverImage);
			glJoystickView.GamepadTexture = GetGLDeviceTexture(GamepadImage);
			glJoystickView.XboxTexture = GetGLDeviceTexture(XboxImage);
			glJoystickView.ZukiTexture = GetGLDeviceTexture(ZukiImage);
			glJoystickView.ConfigureClicked += (s, deviceIndex) => OnGLConfigureClicked(deviceIndex);
			panel.JoysticksPanel.Children.Add(glJoystickView);
		}

		/// <summary>Localised controls-page string straight from the translation table.</summary>
		private static string GLControlsText(params string[] keys) {
			return Translations.GetInterfaceString(HostApplication.OpenBve, keys);
		}

		private void PopulateGLControlsPage() {
			if (glControlsPanel == null) {
				return;
			}
			GLControlsPanel panel = glControlsPanel;
			panel.Title.Text = GLControlsText("controls", "title");
			panel.AddButton.Text = GLControlsText("controls", "add");
			panel.RemoveButton.Text = GLControlsText("controls", "remove");
			panel.ImportButton.Text = GLControlsText("controls", "import");
			panel.ExportButton.Text = GLControlsText("controls", "export");
			panel.ResetButton.Text = GLControlsText("controls", "reset");
			panel.UpButton.Text = GLControlsText("controls", "up");
			panel.DownButton.Text = GLControlsText("controls", "down");
			panel.SelectionHeader.Text = GLControlsText("controls", "selection");
			panel.CommandLabel.Text = GLControlsText("controls", "selection_command");
			panel.CommandOptionLabel.Text = GLControlsText("controls", "selection_command_option");
			panel.KeyboardRadio.Text = GLControlsText("controls", "selection_keyboard");
			panel.KeyboardKeyLabel.Text = GLControlsText("controls", "selection_keyboard_key");
			panel.ModifierLabel.Text = GLControlsText("controls", "selection_keyboard_modifiers");
			panel.ShiftCheck.Text = GLControlsText("controls", "selection_keyboard_modifiers_shift");
			panel.CtrlCheck.Text = GLControlsText("controls", "selection_keyboard_modifiers_ctrl");
			panel.AltCheck.Text = GLControlsText("controls", "selection_keyboard_modifiers_alt");
			panel.JoystickRadio.Text = GLControlsText("controls", "selection_joystick");
			panel.JoystickAssignmentCaption.Text = GLControlsText("controls", "selection_joystick_assignment");
			panel.JoysticksHeader.Text = GLControlsText("controls", "attached");

			glCommandKeys.Clear();
			panel.CommandDropdown.Items.Clear();
			foreach (KeyValuePair<Translations.Command, Translations.CommandInfo> pair in Translations.CommandInfos) {
				glCommandKeys.Add(pair.Key);
				panel.CommandDropdown.Items.Add(pair.Value.Name);
			}
			glKeyList.Clear();
			panel.KeyboardKeyDropdown.Items.Clear();
			foreach (KeyValuePair<Key, Translations.KeyInfo> pair in Translations.TranslatedKeys) {
				glKeyList.Add(pair.Key);
				panel.KeyboardKeyDropdown.Items.Add(pair.Value.Description);
			}

			glJoystickView.AxisThreshold = Interface.CurrentOptions.JoystickAxisThreshold;
			glJoystickView.SectionEnabled = Interface.CurrentOptions.UseJoysticks;
			RebuildGLControlsTable();
			glControlsControl?.Invalidate();
		}

		private void RebuildGLControlsTable() {
			GLControlsPanel panel = glControlsPanel;
			glUpdatingControls = true;
			try {
				panel.ControlsTable.Clear();
				float tableW = Math.Max(320f, (float)glControlsPanel.Size.X - 24f);
				panel.ControlsTable.AddColumn(GLControlsText("controls", "list_command"), tableW * 0.23f);
				panel.ControlsTable.AddColumn(GLControlsText("controls", "list_type"), tableW * 0.12f);
				panel.ControlsTable.AddColumn(GLControlsText("controls", "list_description"), tableW * 0.29f);
				panel.ControlsTable.AddColumn(GLControlsText("controls", "list_assignment"), tableW * 0.28f);
				panel.ControlsTable.AddColumn(GLControlsText("controls", "list_option"), tableW * 0.08f);
				for (int i = 0; i < Interface.CurrentControls.Length; i++) {
					panel.ControlsTable.AddRow(BuildGLControlRow(i));
				}
				panel.ControlsTable.SelectedIndex = -1;
			} finally {
				glUpdatingControls = false;
			}
			RefreshGLEditor(-1);
		}

		private string[] BuildGLControlRow(int index) {
			Translations.CommandInfo info = Translations.CommandInfos.TryGetInfo(Interface.CurrentControls[index].Command);
			string type;
			switch (info.Type) {
				case Translations.CommandType.Digital: type = GLControlsText("controls", "list_type_digital"); break;
				case Translations.CommandType.AnalogHalf: type = GLControlsText("controls", "list_type_analoghalf"); break;
				case Translations.CommandType.AnalogFull: type = GLControlsText("controls", "list_type_analogfull"); break;
				default: type = info.Type.ToString(); break;
			}
			return new[] {
				info.Name,
				type,
				info.Description,
				GetGLControlDetails(index),
				Interface.CurrentControls[index].Option.ToString(CultureInfo.InvariantCulture)
			};
		}

		private void UpdateGLControlRow(int index) {
			if (glControlsPanel == null || index < 0 || index >= glControlsPanel.ControlsTable.Rows.Count) {
				return;
			}
			glControlsPanel.ControlsTable.Rows[index] = BuildGLControlRow(index);
			glControlsControl?.Invalidate();
		}

		private void OnGLControlSelectionChanged() {
			if (glUpdatingControls) {
				return;
			}
			CancelGLGrab(restoreText: true);
			RefreshGLEditor(glControlsPanel.ControlsTable.SelectedIndex);
		}

		private void RefreshGLEditor(int i) {
			if (glControlsPanel == null) {
				return;
			}
			GLControlsPanel panel = glControlsPanel;
			glUpdatingControls = true;
			try {
				bool hasSelection = i >= 0 && i < Interface.CurrentControls.Length;
				bool keyboard = false;
				bool joystick = false;
				if (hasSelection) {
					Translations.CommandInfo info = Translations.CommandInfos.TryGetInfo(Interface.CurrentControls[i].Command);
					panel.CommandDropdown.SelectedIndex = glCommandKeys.IndexOf(Interface.CurrentControls[i].Command);
					panel.CommandOptionNumber.Value = Interface.CurrentControls[i].Option;
					bool optionEnabled = Translations.CommandInfos.ContainsKey(Interface.CurrentControls[i].Command) && info.EnableOption;
					panel.CommandOptionLabel.Enabled = optionEnabled;
					panel.CommandOptionNumber.Enabled = optionEnabled;
					switch (Interface.CurrentControls[i].Method) {
						case ControlMethod.Keyboard: keyboard = true; break;
						case ControlMethod.Joystick:
						case ControlMethod.RailDriver: joystick = true; break;
					}
					panel.KeyboardRadio.Checked = keyboard;
					panel.JoystickRadio.Checked = joystick;
					if (keyboard) {
						panel.KeyboardKeyDropdown.SelectedIndex = glKeyList.IndexOf(Interface.CurrentControls[i].Key);
						panel.ShiftCheck.Checked = (Interface.CurrentControls[i].Modifier & KeyboardModifier.Shift) != 0;
						panel.CtrlCheck.Checked = (Interface.CurrentControls[i].Modifier & KeyboardModifier.Ctrl) != 0;
						panel.AltCheck.Checked = (Interface.CurrentControls[i].Modifier & KeyboardModifier.Alt) != 0;
					} else if (joystick) {
						panel.JoystickAssignmentValue.Text = GetGLControlDetails(i);
					} else {
						panel.KeyboardKeyDropdown.SelectedIndex = -1;
						panel.ShiftCheck.Checked = false;
						panel.CtrlCheck.Checked = false;
						panel.AltCheck.Checked = false;
					}
				} else {
					panel.CommandDropdown.SelectedIndex = -1;
					panel.CommandOptionNumber.Value = 0;
					panel.CommandOptionLabel.Enabled = false;
					panel.CommandOptionNumber.Enabled = false;
					panel.KeyboardRadio.Checked = false;
					panel.JoystickRadio.Checked = false;
					panel.KeyboardKeyDropdown.SelectedIndex = -1;
					panel.ShiftCheck.Checked = false;
					panel.CtrlCheck.Checked = false;
					panel.AltCheck.Checked = false;
					panel.JoystickAssignmentValue.Text = string.Empty;
				}
				panel.CommandLabel.Enabled = hasSelection;
				panel.CommandDropdown.Enabled = hasSelection;
				panel.KeyboardRadio.Enabled = hasSelection;
				panel.JoystickRadio.Enabled = hasSelection;
				panel.KeyboardKeyLabel.Enabled = hasSelection && keyboard;
				panel.KeyboardKeyDropdown.Enabled = hasSelection && keyboard;
				panel.ModifierLabel.Enabled = hasSelection && keyboard;
				panel.ShiftCheck.Enabled = hasSelection && keyboard;
				panel.CtrlCheck.Enabled = hasSelection && keyboard;
				panel.AltCheck.Enabled = hasSelection && keyboard;
				panel.JoystickAssignmentCaption.Enabled = hasSelection && joystick;
				panel.JoystickAssignmentValue.Enabled = hasSelection && joystick;
				panel.GrabButton.Enabled = hasSelection && (keyboard || joystick);
				if (!glKeyGrab && !glJoystickGrab) {
					panel.GrabButton.Text = GLControlsText("controls", joystick ? "selection_joystick_assignment_grab" : "selection_keyboard_assignment_grab");
				}
				panel.RemoveButton.Enabled = hasSelection;
				panel.UpButton.Enabled = hasSelection && i > 0;
				panel.DownButton.Enabled = hasSelection && i < Interface.CurrentControls.Length - 1;
				UpdateGLJoystickHighlight(i, joystick);
			} finally {
				glUpdatingControls = false;
			}
			glControlsControl?.Invalidate();
		}

		private void UpdateGLJoystickHighlight(int i, bool joystickMethod) {
			if (glJoystickView == null) {
				return;
			}
			glJoystickView.HighlightDevice = -1;
			glJoystickView.HighlightElement = -1;
			if (!joystickMethod || i < 0 || i >= Interface.CurrentControls.Length) {
				return;
			}
			int deviceIndex = -1;
			int n = 0;
			foreach (Guid guid in Program.Joysticks.AttachedJoysticks.Keys) {
				if (guid == Interface.CurrentControls[i].Device) {
					deviceIndex = n;
					break;
				}
				n++;
			}
			glJoystickView.HighlightDevice = deviceIndex;
			glJoystickView.HighlightComponent = Interface.CurrentControls[i].Component;
			glJoystickView.HighlightElement = Interface.CurrentControls[i].Element;
			glJoystickView.HighlightDirection = Interface.CurrentControls[i].Direction;
			glJoystickView.HighlightFullAxis = Interface.CurrentControls[i].InheritedType == Translations.CommandType.AnalogFull;
		}

		private void OnGLCommandChanged() {
			if (glUpdatingControls) return;
			int i = glControlsPanel.ControlsTable.SelectedIndex;
			int j = glControlsPanel.CommandDropdown.SelectedIndex;
			if (i < 0 || j < 0 || j >= glCommandKeys.Count) return;
			Translations.Command selectedCommand = glCommandKeys[j];
			Interface.CurrentControls[i].Command = selectedCommand;
			Translations.CommandInfo info = Translations.CommandInfos.TryGetInfo(selectedCommand);
			Interface.CurrentControls[i].InheritedType = info.Type;
			bool optionEnabled = Translations.CommandInfos[selectedCommand].EnableOption;
			glControlsPanel.CommandOptionLabel.Enabled = optionEnabled;
			glControlsPanel.CommandOptionNumber.Enabled = optionEnabled;
			UpdateGLControlRow(i);
		}

		private void OnGLCommandOptionChanged() {
			if (glUpdatingControls) return;
			int i = glControlsPanel.ControlsTable.SelectedIndex;
			if (i < 0 || glControlsPanel.CommandDropdown.SelectedIndex < 0) return;
			Interface.CurrentControls[i].Option = (int)glControlsPanel.CommandOptionNumber.Value;
			UpdateGLControlRow(i);
		}

		private void OnGLKeyboardMethodChanged() {
			if (glUpdatingControls || !glControlsPanel.KeyboardRadio.Checked) return;
			int i = glControlsPanel.ControlsTable.SelectedIndex;
			if (i < 0) return;
			Interface.CurrentControls[i].Method = ControlMethod.Keyboard;
			UpdateGLControlRow(i);
			RefreshGLEditor(i);
		}

		private void OnGLJoystickMethodChanged() {
			if (glUpdatingControls || !glControlsPanel.JoystickRadio.Checked) return;
			int i = glControlsPanel.ControlsTable.SelectedIndex;
			if (i < 0) return;
			Interface.CurrentControls[i].Method = ControlMethod.Joystick;
			UpdateGLControlRow(i);
			RefreshGLEditor(i);
		}

		private void OnGLKeyboardKeyChanged() {
			if (glUpdatingControls) return;
			int i = glControlsPanel.ControlsTable.SelectedIndex;
			int j = glControlsPanel.KeyboardKeyDropdown.SelectedIndex;
			if (i < 0 || j < 0 || j >= glKeyList.Count) return;
			Interface.CurrentControls[i].Key = glKeyList[j];
			UpdateGLControlRow(i);
		}

		private void OnGLModifiersChanged() {
			if (glUpdatingControls) return;
			int i = glControlsPanel.ControlsTable.SelectedIndex;
			if (i < 0) return;
			Interface.CurrentControls[i].Modifier = (glControlsPanel.ShiftCheck.Checked ? KeyboardModifier.Shift : KeyboardModifier.None) |
				(glControlsPanel.CtrlCheck.Checked ? KeyboardModifier.Ctrl : KeyboardModifier.None) |
				(glControlsPanel.AltCheck.Checked ? KeyboardModifier.Alt : KeyboardModifier.None);
			UpdateGLControlRow(i);
		}

		private void OnGLAddControl() {
			glControlsPanel.ControlsTable.SelectedIndex = -1;
			int n = Interface.CurrentControls.Length;
			Array.Resize(ref Interface.CurrentControls, n + 1);
			Interface.CurrentControls[n].Command = Translations.Command.None;
			glControlsPanel.ControlsTable.AddRow(BuildGLControlRow(n));
			glControlsPanel.ControlsTable.SelectedIndex = n;
		}

		private void OnGLRemoveControl() {
			int j = glControlsPanel.ControlsTable.SelectedIndex;
			if (j < 0 || j >= Interface.CurrentControls.Length) return;
			for (int i = j; i < Interface.CurrentControls.Length - 1; i++) {
				Interface.CurrentControls[i] = Interface.CurrentControls[i + 1];
			}
			Array.Resize(ref Interface.CurrentControls, Interface.CurrentControls.Length - 1);
			glControlsPanel.ControlsTable.Rows.RemoveAt(j);
			glControlsPanel.ControlsTable.SelectedIndex = -1;
			CancelGLGrab(restoreText: true);
			RefreshGLEditor(-1);
		}

		private void OnGLMoveControl(int delta) {
			int j = glControlsPanel.ControlsTable.SelectedIndex;
			if (j < 0) return;
			int target = j + delta;
			if (target < 0 || target >= Interface.CurrentControls.Length) return;
			(Interface.CurrentControls[j], Interface.CurrentControls[target]) = (Interface.CurrentControls[target], Interface.CurrentControls[j]);
			string[] row = glControlsPanel.ControlsTable.Rows[j];
			glControlsPanel.ControlsTable.Rows.RemoveAt(j);
			glControlsPanel.ControlsTable.Rows.Insert(target, row);
			glControlsPanel.ControlsTable.SelectedIndex = target;
		}

		private void OnGLImportControls() {
			OpenFileDialog dialog = new OpenFileDialog {
				CheckFileExists = true,
				Filter =
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"dialog", "controlsfiles"}) + @"|*.controls|" +
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"dialog", "allfiles"}) + @"|*"
			};
			if (dialog.ShowDialog() == DialogResult.OK) {
				try {
					Interface.LoadControls(dialog.FileName, out Interface.CurrentControls);
					CancelGLGrab(restoreText: true);
					RebuildGLControlsTable();
				} catch (Exception ex) {
					MessageBox.Show(ex.Message, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Hand);
				}
			}
		}

		private void OnGLResetControls() {
			try {
				Interface.LoadControls(OpenBveApi.Path.CombineFile(Program.FileSystem.GetDataFolder("Controls"), "Default.controls"), out Interface.CurrentControls);
				CancelGLGrab(restoreText: true);
				RebuildGLControlsTable();
			} catch (Exception ex) {
				MessageBox.Show(ex.Message, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Hand);
			}
		}

		private void OnGLExportControls() {
			SaveFileDialog dialog = new SaveFileDialog {
				OverwritePrompt = true,
				Filter =
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"dialog", "controlsfiles"}) + @"|*.controls|" +
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"dialog", "allfiles"}) + @"|*"
			};
			if (dialog.ShowDialog() == DialogResult.OK) {
				try {
					Interface.SaveControls(dialog.FileName, Interface.CurrentControls);
				} catch (Exception ex) {
					MessageBox.Show(ex.Message, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Hand);
				}
			}
		}

		// ===== grab (keyboard + joystick assignment capture) =====

		private void OnGLGrabClicked() {
			if (glControlsPanel == null) return;
			if (glKeyGrab || glJoystickGrab) {
				CancelGLGrab(restoreText: true);
				return;
			}
			if (glControlsPanel.KeyboardRadio.Checked) {
				glKeyGrab = true;
				glControlsPanel.GrabButton.Text = GLControlsText("controls", "selection_keyboard_assignment_grabbing");
			} else if (glControlsPanel.JoystickRadio.Checked) {
				bool fullAxis = false;
				int i = glControlsPanel.ControlsTable.SelectedIndex;
				if (i >= 0 && i < Interface.CurrentControls.Length && Interface.CurrentControls[i].InheritedType == Translations.CommandType.AnalogFull) {
					fullAxis = true;
				}
				glJoystickGrab = true;
				glControlsPanel.GrabButton.Text = GLControlsText("controls", fullAxis ? "selection_joystick_assignment_grab_fullaxis" : "selection_joystick_assignment_grab_normal");
			}
			glControlsControl?.Invalidate();
		}

		private void CancelGLGrab(bool restoreText) {
			if (!glKeyGrab && !glJoystickGrab) {
				return;
			}
			glKeyGrab = false;
			glJoystickGrab = false;
			if (restoreText && glControlsPanel != null) {
				glControlsPanel.GrabButton.Text = GLControlsText("controls", glControlsPanel.JoystickRadio.Checked ? "selection_joystick_assignment_grab" : "selection_keyboard_assignment_grab");
			}
			glControlsControl?.Invalidate();
		}

		private void PollGLKeyGrab() {
			if (!glKeyGrab || glControlsPanel == null) {
				return;
			}
			if (!panelControls.Visible) {
				CancelGLGrab(restoreText: true);
				return;
			}
			OpenTK.Input.KeyboardState kbState = OpenTK.Input.Keyboard.GetState();
			for (int j = 0; j < glKeyList.Count; j++) {
				Key k = glKeyList[j];
				if (k == Key.Disabled || k == Key.Unknown) {
					continue;
				}
				if (kbState.IsKeyDown((OpenTK.Input.Key)k)) {
					int i = glControlsPanel.ControlsTable.SelectedIndex;
					if (i < 0) {
						CancelGLGrab(restoreText: true);
						return;
					}
					Interface.CurrentControls[i].Key = k;
					UpdateGLControlRow(i);
					glUpdatingControls = true;
					glControlsPanel.KeyboardKeyDropdown.SelectedIndex = j;
					glUpdatingControls = false;
					CancelGLGrab(restoreText: true);
					GLControl.FocusedControl = glControlsPanel.KeyboardKeyDropdown;
					return;
				}
			}
		}

		private void PollGLJoystickGrab() {
			if (!glJoystickGrab || glControlsPanel == null) {
				return;
			}
			if (!panelControls.Visible) {
				CancelGLGrab(restoreText: true);
				return;
			}
			if (glUpdatingControls) {
				return;
			}
			int j = glControlsPanel.ControlsTable.SelectedIndex;
			if (j < 0 || j >= Interface.CurrentControls.Length) {
				CancelGLGrab(restoreText: true);
				return;
			}
			for (int k = 0; k < Program.Joysticks.AttachedJoysticks.Count; k++) {
				Guid guid = Program.Joysticks.AttachedJoysticks.ElementAt(k).Key;
				Program.Joysticks.AttachedJoysticks[guid].Poll();
				bool railDriver = Program.Joysticks.AttachedJoysticks[guid] is AbstractRailDriver;
				int axes = Program.Joysticks.AttachedJoysticks[guid].AxisCount();
				for (int i = 0; i < axes; i++) {
					double a = Program.Joysticks.AttachedJoysticks[guid].GetAxis(i);
					if (a < -0.75) {
						if (railDriver) {
							if (i == 4) {
								// Bail-off lever, starts at negative
								continue;
							}
							Interface.CurrentControls[j].Method = ControlMethod.RailDriver;
						}
						Interface.CurrentControls[j].Device = guid;
						Interface.CurrentControls[j].Component = JoystickComponent.Axis;
						Interface.CurrentControls[j].Element = i;
						Interface.CurrentControls[j].Direction = -1;
						FinishGLJoystickGrab(j);
						return;
					}
					if (a > 0.75) {
						if (railDriver) {
							Interface.CurrentControls[j].Method = ControlMethod.RailDriver;
						}
						Interface.CurrentControls[j].Device = guid;
						Interface.CurrentControls[j].Component = JoystickComponent.Axis;
						Interface.CurrentControls[j].Element = i;
						Interface.CurrentControls[j].Direction = 1;
						FinishGLJoystickGrab(j);
						return;
					}
				}
				int buttons = Program.Joysticks.AttachedJoysticks[guid].ButtonCount();
				for (int i = 0; i < buttons; i++) {
					if (Program.Joysticks.AttachedJoysticks[guid].GetButton(i) == OpenTK.Input.ButtonState.Pressed) {
						if (railDriver) {
							Interface.CurrentControls[j].Method = ControlMethod.RailDriver;
						}
						Interface.CurrentControls[j].Device = guid;
						Interface.CurrentControls[j].Component = JoystickComponent.Button;
						Interface.CurrentControls[j].Element = i;
						Interface.CurrentControls[j].Direction = 1;
						FinishGLJoystickGrab(j);
						return;
					}
				}
				int hats = Program.Joysticks.AttachedJoysticks[guid].HatCount();
				for (int i = 0; i < hats; i++) {
					JoystickHatState hat = Program.Joysticks.AttachedJoysticks[guid].GetHat(i);
					if (hat.Position != HatPosition.Centered) {
						Interface.CurrentControls[j].Device = guid;
						Interface.CurrentControls[j].Component = JoystickComponent.Hat;
						Interface.CurrentControls[j].Element = i;
						Interface.CurrentControls[j].Direction = (int)hat.Position;
						FinishGLJoystickGrab(j);
						return;
					}
				}
			}
		}

		private void FinishGLJoystickGrab(int j) {
			UpdateGLControlRow(j);
			CancelGLGrab(restoreText: true);
			GLControl.FocusedControl = glControlsPanel.JoystickRadio;
			RefreshGLEditor(j);
		}

		private void OnGLConfigureClicked(int deviceIndex) {
			if (deviceIndex < 0 || deviceIndex >= Program.Joysticks.AttachedJoysticks.Count) {
				return;
			}
			AbstractJoystick joystick = Program.Joysticks.AttachedJoysticks.ElementAt(deviceIndex).Value;
			switch (joystick.ConfigurationLink) {
				case ConfigurationLink.DenshaDeGo:
					ConfigureInputPlugin("DenshaDeGoInput.dll");
					break;
				case ConfigurationLink.Zuiki:
					ConfigureInputPlugin("ZuikiInput.dll");
					break;
				case ConfigurationLink.RailDriver:
					using (FormRaildriverCalibration f = new FormRaildriverCalibration()) {
						f.ShowDialog();
					}
					break;
			}
		}

		private void ConfigureInputPlugin(string fileName) {
			for (int p = 0; p < InputDevicePlugin.AvailablePluginInfos.Count; p++) {
				if (string.Equals(InputDevicePlugin.AvailablePluginInfos[p].FileName, fileName, StringComparison.InvariantCultureIgnoreCase)) {
					if (InputDevicePlugin.AvailablePluginInfos[p].Status == InputDevicePlugin.PluginInfo.PluginStatus.Enable) {
						InputDevicePlugin.AvailablePlugins[p].Config(this);
					} else if (InputDevicePlugin.AvailablePluginInfos[p].Status == InputDevicePlugin.PluginInfo.PluginStatus.Disable) {
						InputDevicePlugin.CallPluginLoad(p, Program.CurrentHost);
						UpdateInputDeviceListViewItem(listviewInputDevice.Items[p], p, true);
						if (listviewInputDevice.SelectedIndices.Contains(p)) {
							UpdateInputDeviceComponent(InputDevicePlugin.AvailablePluginInfos[p].Status);
						}
						InputDevicePlugin.AvailablePlugins[p].Config(this);
					}
				}
			}
		}

		// ===== control details (ported from the legacy WinForms logic) =====

		private string GetGLControlDetails(int index) {
			CultureInfo culture = CultureInfo.InvariantCulture;
			string separator = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_separator"});
			if (Interface.CurrentControls[index].Method == ControlMethod.Keyboard) {
				string t = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_keyboard"}) + separator;
				if ((Interface.CurrentControls[index].Modifier & KeyboardModifier.Shift) != 0) t += Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_keyboard_shift"});
				if ((Interface.CurrentControls[index].Modifier & KeyboardModifier.Ctrl) != 0) t += Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_keyboard_ctrl"});
				if ((Interface.CurrentControls[index].Modifier & KeyboardModifier.Alt) != 0) t += Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_keyboard_alt"});
				if (Interface.CurrentControls[index].Key != Key.Unknown) {
					if (Translations.TranslatedKeys.ContainsKey(Interface.CurrentControls[index].Key)) {
						t += Translations.TranslatedKeys[Interface.CurrentControls[index].Key].Description;
						return t;
					}
					t += Interface.CurrentControls[index].Key;
					return t;
				}
				t += "{" + Interface.CurrentControls[index].Element.ToString(culture) + "}";
				return t;
			}
			if (Interface.CurrentControls[index].Method == ControlMethod.Joystick) {
				string t = string.Empty;
				if (Program.Joysticks.AttachedJoysticks.ContainsKey(Interface.CurrentControls[index].Device)) {
					t = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick"}).Replace("[index]", Program.Joysticks.AttachedJoysticks[Interface.CurrentControls[index].Device].Handle + 1.ToString(culture));
				}
				switch (Interface.CurrentControls[index].Component) {
					case JoystickComponent.Axis:
						t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_axis"}).Replace("[index]", (Interface.CurrentControls[index].Element + 1).ToString(culture));
						switch (Interface.CurrentControls[index].Direction) {
							case -1: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_axis_negative"}); break;
							case 1: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_axis_positive"}); break;
							default: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_axis_invalid"}); break;
						}
						break;
					case JoystickComponent.Button:
						t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_button"}).Replace("[index]", (Interface.CurrentControls[index].Element + 1).ToString(culture));
						break;
					case JoystickComponent.Hat:
						t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_hat"}).Replace("[index]", (Interface.CurrentControls[index].Element + 1).ToString(culture));
						switch (Interface.CurrentControls[index].Direction) {
							case (int)HatPosition.Left: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_hat_left"}); break;
							case (int)HatPosition.UpLeft: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_hat_upleft"}); break;
							case (int)HatPosition.Up: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_hat_up"}); break;
							case (int)HatPosition.UpRight: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_hat_upright"}); break;
							case (int)HatPosition.Right: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_hat_right"}); break;
							case (int)HatPosition.DownRight: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_hat_downright"}); break;
							case (int)HatPosition.Down: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_hat_down"}); break;
							case (int)HatPosition.DownLeft: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_hat_downleft"}); break;
							default: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_hat_invalid"}); break;
						}
						break;
				}
				return t;
			}
			if (Interface.CurrentControls[index].Method == ControlMethod.RailDriver) {
				string t = "RailDriver";
				switch (Interface.CurrentControls[index].Component) {
					case JoystickComponent.Axis:
						switch (Interface.CurrentControls[index].Element) {
							case 0: t += separator + "Reverser"; break;
							case 1: t += separator + "Combined Power / Brake"; break;
							case 2: t += separator + "Auto-Brake"; break;
							case 3: t += separator + "Independent Brake"; break;
							case 4: t += separator + "Bail-Off"; break;
							case 5: t += separator + "Wiper Switch"; break;
							case 6: t += separator + "Light Switch"; break;
						}
						switch (Interface.CurrentControls[index].Direction) {
							case -1: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_axis_negative"}); break;
							case 1: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_axis_positive"}); break;
							default: t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_axis_invalid"}); break;
						}
						break;
					case JoystickComponent.Button:
						t += separator + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_joystick_button"}).Replace("[index]", (Interface.CurrentControls[index].Element + 1).ToString(culture));
						break;
				}
				return t;
			}
			return Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"controls", "assignment_invalid"});
		}

		private void GlControlsControlPaint(object sender, PaintEventArgs e) {
			if (!glControlsReady || glControlsFailed) {
				return;
			}
			try {
				glControlsControl.MakeCurrent();
				int pw = glControlsControl.ClientSize.Width;
				int ph = glControlsControl.ClientSize.Height;
				if (pw <= 0 || ph <= 0) {
					return;
				}
				float scale = (float)glControlsRenderer.ScaleFactor.X;
				int layoutWidth = (int)(pw * scale);
				int layoutHeight = (int)(ph * scale);
				if (glControlsRenderer.Screen.Width != layoutWidth || glControlsRenderer.Screen.Height != layoutHeight) {
					glControlsRenderer.Screen.Width = layoutWidth;
					glControlsRenderer.Screen.Height = layoutHeight;
					glControlsRenderer.Rectangle.Update();
					glControlsRenderer.OpenGlString.Update();
				}
				GL.Viewport(0, 0, pw, ph);
				Color128 bg = GLTheme.PanelBackground;
				GL.ClearColor(bg.R, bg.G, bg.B, bg.A);
				GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

				BaseRenderer renderer = glControlsRenderer;
				renderer.PushMatrix(MatrixMode.Projection);
				Matrix4D.CreateOrthographicOffCenter(0.0f, layoutWidth, layoutHeight, 0.0f, -1.0f, 1.0f, out renderer.CurrentProjectionMatrix);
				renderer.PushMatrix(MatrixMode.Modelview);
				renderer.CurrentViewMatrix = Matrix4D.Identity;

				glControlsRoot.Size = new Vector2(layoutWidth, layoutHeight);
				glControlsRoot.Draw();

				renderer.PopMatrix(MatrixMode.Modelview);
				renderer.PopMatrix(MatrixMode.Projection);
				glControlsControl.SwapBuffers();
			} catch (Exception ex) {
				FailGLControlsPage(ex);
			}
		}

		private void FailGLControlsPage(Exception ex) {
			if (glControlsFailed) {
				return;
			}
			glControlsFailed = true;
			glControlsReady = false;
			try {
				Program.FileSystem.AppendToLogFile("GLUI controls page failed: " + ex);
			} catch {
				// ignored
			}
			if (glControlsControl != null) {
				glControlsControl.Visible = false;
			}
			try {
				MessageBox.Show("The OpenGL controls page could not be initialised, so controls cannot be customised.\n\n" + ex.Message,
					"OpenBVE", MessageBoxButtons.OK, MessageBoxIcon.Error);
			} catch {
				// ignored
			}
		}

		private void GlControlsOnClosed(object sender, EventArgs e) {
			try {
				if (glControlsRenderer != null && glControlsControl != null && !glControlsControl.IsDisposed) {
					glControlsControl.MakeCurrent();
					glControlsRenderer.VisibilityThreadShouldRun = false;
					glControlsRenderer.DeInitialize();
				}
			} catch {
				// The GL context may already be gone; nothing useful to do.
			}
		}
	}
}
