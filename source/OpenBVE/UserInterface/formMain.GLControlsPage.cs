using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;
using LibRender2;
using LibRender2.Primitives;
using LibRender2.Textures;
using OpenBve.Graphics;
using OpenBve.Input;
using OpenBveApi;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Textures;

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
		private GLPageHost glControlsHost;
		private NewRenderer glControlsRenderer => glControlsHost?.Renderer;
		private GLPanelContainer glControlsRoot;
		private GLControlsPanel glControlsPanel;
		private GLJoystickView glJoystickView;
		private bool glControlsReady => glControlsHost != null && glControlsHost.Ready;
		private bool glUpdatingControls;
		private bool glKeyGrab;
		private bool glJoystickGrab;

		// Last polled joystick state, compared by the form timer so the
		// controls page only repaints when a device actually moved (the
		// timer otherwise invalidated at 10fps forever, even idle).
		private readonly Dictionary<Guid, double[]> glJoystickAxisSnapshot = new Dictionary<Guid, double[]>();
		private readonly Dictionary<Guid, bool[]> glJoystickButtonSnapshot = new Dictionary<Guid, bool[]>();
		private readonly Dictionary<Guid, int[]> glJoystickHatSnapshot = new Dictionary<Guid, int[]>();
		private int glJoystickSnapshotCount = -1;

		private bool JoystickStateChanged() {
			int count = Program.Joysticks.AttachedJoysticks.Count;
			bool changed = count != glJoystickSnapshotCount;
			glJoystickSnapshotCount = count;
			for (int k = 0; k < count; k++) {
				Guid guid = Program.Joysticks.AttachedJoysticks.ElementAt(k).Key;
				AbstractJoystick joystick = Program.Joysticks.AttachedJoysticks[guid];
				joystick.Poll();
				int axes = joystick.AxisCount();
				double[] axisSnapshot;
				if (!glJoystickAxisSnapshot.TryGetValue(guid, out axisSnapshot) || axisSnapshot.Length != axes) {
					changed = true;
					axisSnapshot = new double[axes];
					glJoystickAxisSnapshot[guid] = axisSnapshot;
				}
				for (int i = 0; i < axes; i++) {
					double value = joystick.GetAxis(i);
					if (Math.Abs(value - axisSnapshot[i]) > 0.004) {
						changed = true;
					}
					axisSnapshot[i] = value;
				}
				int buttons = joystick.ButtonCount();
				bool[] buttonSnapshot;
				if (!glJoystickButtonSnapshot.TryGetValue(guid, out buttonSnapshot) || buttonSnapshot.Length != buttons) {
					changed = true;
					buttonSnapshot = new bool[buttons];
					glJoystickButtonSnapshot[guid] = buttonSnapshot;
				}
				for (int i = 0; i < buttons; i++) {
					bool pressed = joystick.GetButton(i) == OpenBve.Input.ButtonState.Pressed;
					if (pressed != buttonSnapshot[i]) {
						changed = true;
					}
					buttonSnapshot[i] = pressed;
				}
				int hats = joystick.HatCount();
				int[] hatSnapshot;
				if (!glJoystickHatSnapshot.TryGetValue(guid, out hatSnapshot) || hatSnapshot.Length != hats) {
					changed = true;
					hatSnapshot = new int[hats];
					glJoystickHatSnapshot[guid] = hatSnapshot;
				}
				for (int i = 0; i < hats; i++) {
					int position = (int)joystick.GetHat(i).Position;
					if (position != hatSnapshot[i]) {
						changed = true;
					}
					hatSnapshot[i] = position;
				}
			}
			return changed;
		}
		private readonly List<Translations.Command> glCommandKeys = new List<Translations.Command>();
		private readonly List<Key> glKeyList = new List<Key>();

		private void GlControlsPageOnLoad(object sender, EventArgs e) {
			SetupGLControlsPage();
		}

		private void SetupGLControlsPage() {
			glControlsHost = new GLPageHost("controls page",
				"The OpenGL controls page could not be initialised, so controls cannot be customised.",
				renderer => {
					BuildGLControlsPage(renderer);
				PopulateGLControlsPage();
				}, () => glControlsRoot, ensurePlugins: () => EnsureGLPlugins());
			glControlsHost.Setup();
		}


		private void BuildGLControlsPage(BaseRenderer renderer) {

			glControlsRoot = GLUI.PanelContainer(renderer, GLContentWidth, GLContentHeight, 0f);
			glControlsRoot.Location = new Vector2(0, 0);
			glControlsRoot.Size = new Vector2(GLContentWidth, GLContentHeight);
			glControlsRoot.CornerRadius = 0f;

			glControlsPanel = GLUI.ControlsPanel(renderer, GLContentWidth, GLContentHeight);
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
			glJoystickView.JoystickTexture = glControlsHost.GetTexture(JoystickImage);
			glJoystickView.RailDriverTexture = glControlsHost.GetTexture(RailDriverImage);
			glJoystickView.GamepadTexture = glControlsHost.GetTexture(GamepadImage);
			glJoystickView.XboxTexture = glControlsHost.GetTexture(XboxImage);
			glJoystickView.ZukiTexture = glControlsHost.GetTexture(ZukiImage);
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
			glControlsHost?.Invalidate();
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
			glControlsHost?.Invalidate();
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
			glControlsHost?.Invalidate();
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
			ShowGLOpenFilePicker(
				Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"dialog", "controlsfiles"}),
				Program.FileSystem.GetDataFolder("Controls"), "*.controls", true, fileName => {
					try {
						Interface.LoadControls(fileName, out Interface.CurrentControls);
						CancelGLGrab(restoreText: true);
						RebuildGLControlsTable();
					} catch (Exception ex) {
						ShowGLMessageBox(ex.Message, PlatformCompat.ProductName);
					}
				});
		}

		private void OnGLResetControls() {
			try {
				Interface.LoadControls(OpenBveApi.Path.CombineFile(Program.FileSystem.GetDataFolder("Controls"), "Default.controls"), out Interface.CurrentControls);
				CancelGLGrab(restoreText: true);
				RebuildGLControlsTable();
			} catch (Exception ex) {
				ShowGLMessageBox(ex.Message, PlatformCompat.ProductName);
			}
		}

		private void OnGLExportControls() {
			ShowGLSaveFilePicker(
				Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"dialog", "controlsfiles"}),
				Program.FileSystem.GetDataFolder("Controls"), "*.controls", null, "controls", fileName => {
					try {
						Interface.SaveControls(fileName, Interface.CurrentControls);
					} catch (Exception ex) {
						ShowGLMessageBox(ex.Message, PlatformCompat.ProductName);
					}
				});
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
			glControlsHost?.Invalidate();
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
			glControlsHost?.Invalidate();
		}

		private void PollGLKeyGrab() {
			if (!glKeyGrab || glControlsPanel == null) {
				return;
			}
			if (glNavPage != 2) {
				CancelGLGrab(restoreText: true);
				return;
			}
			for (int j = 0; j < glKeyList.Count; j++) {
				Key k = glKeyList[j];
				if (k == Key.Disabled || k == Key.Unknown) {
					continue;
				}
				if (SilkKeyTranslation.IsApiKeyPressed(k)) {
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
			if (glNavPage != 2) {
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
					if (Program.Joysticks.AttachedJoysticks[guid].GetButton(i) == OpenBve.Input.ButtonState.Pressed) {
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
					ShowGLRaildriverCalibration();
					break;
			}
		}

		private void ConfigureInputPlugin(string fileName) {
			for (int p = 0; p < InputDevicePlugin.AvailablePluginInfos.Count; p++) {
				if (string.Equals(InputDevicePlugin.AvailablePluginInfos[p].FileName, fileName, StringComparison.InvariantCultureIgnoreCase)) {
					if (InputDevicePlugin.AvailablePluginInfos[p].Status == InputDevicePlugin.PluginInfo.PluginStatus.Enable) {
						InvokePluginConfig(p);
					} else if (InputDevicePlugin.AvailablePluginInfos[p].Status == InputDevicePlugin.PluginInfo.PluginStatus.Disable) {
						InputDevicePlugin.CallPluginLoad(p, Program.CurrentHost);
						UpdateGLInputDeviceRow(p);
						if (glOptionsPanel != null && glOptionsPanel.InputTable.SelectedIndex == p) {
							UpdateGLInputDeviceComponent(InputDevicePlugin.AvailablePluginInfos[p].Status);
						}
						InvokePluginConfig(p);
					}
				}
			}
		}

		/// <summary>Input-device plugins are net48 WinForms apps that open their own config
		/// dialog from Config(IWin32Window). The host no longer references WinForms (and the
		/// net10 OpenBveApi surface no longer exposes that method), so it is invoked
		/// reflectively with a null owner: WinForms allows an unparented dialog. Plugins that
		/// do not expose Config are ignored.</summary>
		private static void InvokePluginConfig(int index) {
			try {
				if (index < 0 || index >= InputDevicePlugin.AvailablePlugins.Count) {
					return;
				}
				object plugin = InputDevicePlugin.AvailablePlugins[index];
				if (plugin == null) {
					return;
				}
				MethodInfo config = plugin.GetType().GetMethod("Config", BindingFlags.Public | BindingFlags.Instance);
				if (config == null) {
					return;
				}
				object[] arguments = config.GetParameters().Length == 1 ? new object[] { null } : new object[0];
				config.Invoke(plugin, arguments);
			} catch (Exception ex) {
				Program.FileSystem?.AppendToLogFile("Input plugin config dialog failed: " + ex.Message);
			}
		}

		// ===== control details (ported from the legacy WinForms logic) =====

			private string GetGLControlDetails(int index) {
				CultureInfo culture = CultureInfo.InvariantCulture;
				string separator = GLControlsText("controls", "assignment_separator");
				var control = Interface.CurrentControls[index];
				if (control.Method == ControlMethod.Keyboard) {
					// Keyboard parts concatenate directly (translations carry their own separators).
					List<string> parts = new List<string> { GLControlsText("controls", "assignment_keyboard") + separator };
					if ((control.Modifier & KeyboardModifier.Shift) != 0) parts.Add(GLControlsText("controls", "assignment_keyboard_shift"));
					if ((control.Modifier & KeyboardModifier.Ctrl) != 0) parts.Add(GLControlsText("controls", "assignment_keyboard_ctrl"));
					if ((control.Modifier & KeyboardModifier.Alt) != 0) parts.Add(GLControlsText("controls", "assignment_keyboard_alt"));
					if (control.Key != Key.Unknown) {
						parts.Add(Translations.TranslatedKeys.TryGetValue(control.Key, out Translations.KeyInfo keyInfo) ? keyInfo.Description : control.Key.ToString());
					} else {
						parts.Add($"{{{control.Element.ToString(culture)}}}");
					}
					return string.Concat(parts);
				}
				if (control.Method == ControlMethod.Joystick) {
					List<string> parts = new List<string>();
					string deviceText = string.Empty;
					if (Program.Joysticks.AttachedJoysticks.TryGetValue(control.Device, out AbstractJoystick device)) {
						deviceText = GLControlsText("controls", "assignment_joystick").Replace("[index]", (device.Handle + 1).ToString(culture));
					}
					parts.Add(deviceText);
					switch (control.Component) {
						case JoystickComponent.Axis:
							parts.Add(GLControlsText("controls", "assignment_joystick_axis").Replace("[index]", (control.Element + 1).ToString(culture)));
							parts.Add(AxisDirectionText(control.Direction));
							break;
						case JoystickComponent.Button:
							parts.Add(GLControlsText("controls", "assignment_joystick_button").Replace("[index]", (control.Element + 1).ToString(culture)));
							break;
						case JoystickComponent.Hat:
							parts.Add(GLControlsText("controls", "assignment_joystick_hat").Replace("[index]", (control.Element + 1).ToString(culture)));
							parts.Add(HatDirectionText(control.Direction));
							break;
					}
					return string.Join(separator, parts);
				}
				if (control.Method == ControlMethod.RailDriver) {
					List<string> parts = new List<string> { "RailDriver" };
					switch (control.Component) {
						case JoystickComponent.Axis:
							string axisName = null;
							switch (control.Element) {
								case 0: axisName = "Reverser"; break;
								case 1: axisName = "Combined Power / Brake"; break;
								case 2: axisName = "Auto-Brake"; break;
								case 3: axisName = "Independent Brake"; break;
								case 4: axisName = "Bail-Off"; break;
								case 5: axisName = "Wiper Switch"; break;
								case 6: axisName = "Light Switch"; break;
							}
							if (axisName != null) parts.Add(axisName);
							parts.Add(AxisDirectionText(control.Direction));
							break;
						case JoystickComponent.Button:
							parts.Add(GLControlsText("controls", "assignment_joystick_button").Replace("[index]", (control.Element + 1).ToString(culture)));
							break;
					}
					return string.Join(separator, parts);
				}
				return GLControlsText("controls", "assignment_invalid");
			}

			private static string AxisDirectionText(int direction) {
				switch (direction) {
					case -1: return GLControlsText("controls", "assignment_joystick_axis_negative");
					case 1: return GLControlsText("controls", "assignment_joystick_axis_positive");
					default: return GLControlsText("controls", "assignment_joystick_axis_invalid");
				}
			}

			private static string HatDirectionText(int direction) {
				switch ((HatPosition)direction) {
					case HatPosition.Left: return GLControlsText("controls", "assignment_joystick_hat_left");
					case HatPosition.UpLeft: return GLControlsText("controls", "assignment_joystick_hat_upleft");
					case HatPosition.Up: return GLControlsText("controls", "assignment_joystick_hat_up");
					case HatPosition.UpRight: return GLControlsText("controls", "assignment_joystick_hat_upright");
					case HatPosition.Right: return GLControlsText("controls", "assignment_joystick_hat_right");
					case HatPosition.DownRight: return GLControlsText("controls", "assignment_joystick_hat_downright");
					case HatPosition.Down: return GLControlsText("controls", "assignment_joystick_hat_down");
					case HatPosition.DownLeft: return GLControlsText("controls", "assignment_joystick_hat_downleft");
					default: return GLControlsText("controls", "assignment_joystick_hat_invalid");
				}
			}
	}
}




