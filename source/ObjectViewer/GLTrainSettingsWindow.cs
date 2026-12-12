using System;
using System.Collections.Generic;
using System.IO;
using LibRender2;
using LibRender2.Primitives;
using OpenBveApi.FunctionScripting;
using OpenBveApi.Math;
using ObjectViewer.Trains;

namespace ObjectViewer
{
	/// <summary>
	/// GLUI replacement for the WinForms train settings form: same fields, enable(
	/// ) rules, Apply/Reset semantics and plugin-state editor, hosted as a modeless
	/// GLWindow (like the message log) instead of a dialog on a UI thread.
	/// Tabs mirror the old form (General/Brake/Doors/Misc/Plugin) plus a Features tab
	/// hosting the player-editable XML action panel (glui-actions.xml, shared with the
	/// main game's F9 panel) wired to this window as connection owner.
	/// </summary>
	internal sealed class GLTrainSettingsWindow : GLWindow
	{
		internal static GLTrainSettingsWindow Instance;

		internal static void ShowTrainSettings()
		{
			if (Program.Renderer == null) return;
			if (Instance == null) Instance = new GLTrainSettingsWindow(Program.Renderer);
			Instance.RefreshFromTrain();
			Instance.RefreshFeatures();
			Instance.Show();
		}

		// Compatibility surface for existing host call sites (formTrain.Instance?.EnableUI() etc.).
		/// <summary>No-op kept for the old form's shutdown call: the GLUI window has no UI thread to join.</summary>
		internal static void WaitTaskFinish() { }

		internal void EnableUI() { Enabled = true; }

		/// <summary>Opening the window always re-enables it: host load paths call DisableUI()
		/// while loading, and a disabled window draws normally but HitTest/input routing
		/// silently drops every click (children still look enabled).</summary>
		public override void Show()
		{
			Enabled = true;
			base.Show();
		}
		internal void DisableUI() { Enabled = false; }
		internal void UpdateSpecsUI() { RefreshFromTrain(); }
		internal void CloseUI_Async() { Hide(); }

		private readonly BaseRenderer renderer;

		private GLToggle enableTrain;
		private GLTabContainer tabs;

		private GLNumericUpDown cars, powerNotchesSpec, brakeNotchesSpec, locoBrakeNotchesSpec;
		private GLNumericUpDown speed, accel;
		private GLNumericUpDown mainPressure, equalizingPressure, pipePressure, cylinderPressure, airPipePressure;
		private GLNumericUpDown leftDoor, rightDoor;
		private GLToggle leftTarget, rightTarget;
		private GLNumericUpDown reverser, powerNotch, brakeNotch, locoBrakeNotch;
		private GLToggle airBrake, holdBrakeSpec, constSpeedSpec, locoBrake;
		private GLToggle setHoldBrake, setEmergency, setConstSpeed;

		private GLToggle enablePlugin;
		private GLVBoxContainer pluginContent;
		private GLTree pluginTree;
		private GLNumericUpDown pluginNumber, pluginState;
		private GLButton removePluginButton;
		private List<PluginState> pluginStates = new List<PluginState>();

		private GLVBoxContainer featuresPage;

		internal GLTrainSettingsWindow(BaseRenderer renderer) : base(renderer)
		{
			this.renderer = renderer;
			Title = "Train settings";
			Size = new Vector2(680, 560);

			var column = new GLVBoxContainer(renderer) { Spacing = 8f };
			ContentContainer.AddChild(column);

			enableTrain = ToggleBox("Enable train simulation");
			enableTrain.ValueChanged += (s, e) => tabs.Enabled = enableTrain.Checked;
			column.AddChild(enableTrain);

			tabs = new GLTabContainer(renderer);
			tabs.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
			tabs.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			column.AddChild(tabs);

			// --- General ---
			cars = Num(0, 100, "0", true);
			speed = Num(0, 999, "0.#");
			accel = Num(-20, 20, "0.00");
			var general = new GLVBoxContainer(renderer) { Spacing = 6f };
			general.AddChild(FieldRow("Number of cars:", cars));
			general.AddChild(FieldRow("Speed (km/h):", speed));
			general.AddChild(FieldRow("Acceleration (km/h/s):", accel));
			tabs.AddTab("General", general);

			// --- Brake ---
			mainPressure = Num(0, 1500, "0", true);
			equalizingPressure = Num(0, 1500, "0", true);
			pipePressure = Num(0, 1500, "0", true);
			cylinderPressure = Num(0, 1500, "0", true);
			airPipePressure = Num(0, 1500, "0", true);
			var brake = new GLVBoxContainer(renderer) { Spacing = 6f };
			brake.AddChild(GLUI.Label(renderer, "Unit: kPa"));
			brake.AddChild(FieldRow("Main reservoir:", mainPressure));
			brake.AddChild(FieldRow("Equalizing reservoir:", equalizingPressure));
			brake.AddChild(FieldRow("Brake pipe:", pipePressure));
			brake.AddChild(FieldRow("Brake cylinder:", cylinderPressure));
			brake.AddChild(FieldRow("Straight air pipe:", airPipePressure));
			tabs.AddTab("Brake", brake);

			// --- Doors ---
			leftDoor = Num(0, 1, "0.00");
			rightDoor = Num(0, 1, "0.00");
			leftTarget = ToggleBox("The left door is anticipated to open.");
			rightTarget = ToggleBox("The right door is anticipated to open.");
			var doors = new GLVBoxContainer(renderer) { Spacing = 6f };
			doors.AddChild(FieldRow("Left doors:", leftDoor));
			doors.AddChild(leftTarget);
			doors.AddChild(FieldRow("Right doors:", rightDoor));
			doors.AddChild(rightTarget);
			tabs.AddTab("Doors", doors);

			// --- Misc ---
			reverser = Num(-1, 2, "0", true);
			powerNotch = Num(0, 64, "0", true);
			brakeNotch = Num(0, 64, "0", true);
			locoBrakeNotch = Num(0, 64, "0", true);
			powerNotchesSpec = Num(0, 64, "0", true);
			brakeNotchesSpec = Num(0, 64, "0", true);
			locoBrakeNotchesSpec = Num(0, 64, "0", true);
			locoBrake = ToggleBox("With independant loco brake");
			airBrake = ToggleBox("With the automatic air brake");
			holdBrakeSpec = ToggleBox("With hold brake");
			setHoldBrake = ToggleBox("Hold brake");
			constSpeedSpec = ToggleBox("With const speed");
			setConstSpeed = ToggleBox("Const Speed");
			setEmergency = ToggleBox("Emergency brake");

			powerNotchesSpec.ValueChanged += (s, e) =>
			{
				if (powerNotch.Value > powerNotchesSpec.Value) powerNotch.Value = powerNotchesSpec.Value;
				powerNotch.Maximum = powerNotchesSpec.Value;
			};
			brakeNotchesSpec.ValueChanged += (s, e) =>
			{
				if (brakeNotch.Value > brakeNotchesSpec.Value) brakeNotch.Value = brakeNotchesSpec.Value;
				brakeNotch.Maximum = brakeNotchesSpec.Value;
			};
			locoBrakeNotchesSpec.ValueChanged += (s, e) =>
			{
				if (locoBrakeNotch.Value > locoBrakeNotchesSpec.Value) locoBrakeNotch.Value = locoBrakeNotchesSpec.Value;
				locoBrakeNotch.Maximum = locoBrakeNotchesSpec.Value;
			};
			airBrake.ValueChanged += (s, e) =>
			{
				if (airBrake.Checked)
				{
					brakeNotchesSpec.Value = 3;
					brakeNotchesSpec.Enabled = false;
					holdBrakeSpec.Checked = false;
					holdBrakeSpec.Enabled = false;
					setHoldBrake.Checked = false;
					setHoldBrake.Enabled = false;
				}
				else
				{
					brakeNotchesSpec.Enabled = true;
					holdBrakeSpec.Enabled = true;
				}
			};
			holdBrakeSpec.ValueChanged += (s, e) =>
			{
				if (holdBrakeSpec.Checked)
				{
					setHoldBrake.Enabled = true;
				}
				else
				{
					setHoldBrake.Checked = false;
					setHoldBrake.Enabled = false;
				}
			};
			constSpeedSpec.ValueChanged += (s, e) =>
			{
				if (constSpeedSpec.Checked)
				{
					setConstSpeed.Enabled = true;
				}
				else
				{
					setConstSpeed.Checked = false;
					setConstSpeed.Enabled = false;
				}
			};
			locoBrake.ValueChanged += (s, e) =>
			{
				locoBrakeNotch.Enabled = locoBrake.Checked;
				locoBrakeNotchesSpec.Enabled = locoBrake.Checked;
			};

			var misc = new GLVBoxContainer(renderer) { Spacing = 6f };
			misc.AddChild(FieldRow("Reverser:", reverser));
			misc.AddChild(FieldRow("Power notch:", powerNotch));
			misc.AddChild(FieldRow("Brake notch:", brakeNotch));
			misc.AddChild(locoBrake);
			misc.AddChild(FieldRow("Loco brake notch:", locoBrakeNotch));
			misc.AddChild(FieldRow("Loco brake notches:", locoBrakeNotchesSpec));
			misc.AddChild(airBrake);
			misc.AddChild(FieldRow("Power notches:", powerNotchesSpec));
			misc.AddChild(FieldRow("Brake notches:", brakeNotchesSpec));
			misc.AddChild(holdBrakeSpec);
			misc.AddChild(setHoldBrake);
			misc.AddChild(setEmergency);
			misc.AddChild(constSpeedSpec);
			misc.AddChild(setConstSpeed);
			tabs.AddTab("Misc", misc);

			// --- Plugin ---
			enablePlugin = ToggleBox("Enable plugin simulation");
			pluginContent = new GLVBoxContainer(renderer) { Spacing = 6f };
			pluginContent.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
			pluginContent.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			enablePlugin.ValueChanged += (s, e) => pluginContent.Enabled = enablePlugin.Checked;

			pluginTree = new GLTree(renderer);
			pluginTree.CustomMinimumSize = new Vector2(0, 140);
			pluginTree.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
			pluginTree.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			pluginTree.ItemSelected += (s, e) => UpdatePluginEditors();
			pluginContent.AddChild(pluginTree);

			pluginNumber = Num(0, 1000000000f, "0", true);
			pluginNumber.ValueChanged += (s, e) => WritePluginEditor(true);
			pluginState = Num(-1000000000f, 1000000000f, "0", true);
			pluginState.ValueChanged += (s, e) => WritePluginEditor(false);
			pluginContent.AddChild(FieldRow("Number:", pluginNumber));
			pluginContent.AddChild(FieldRow("State:", pluginState));
			pluginNumber.Enabled = false;
			pluginState.Enabled = false;

			var pluginButtons = GLUI.Row(renderer, 8f);
			removePluginButton = new GLButton(renderer) { Text = "Remove" };
			removePluginButton.Enabled = false;
			removePluginButton.OnClick += (s, e) =>
			{
				int i = SelectedPluginIndex();
				if (i < 0) return;
				pluginStates.RemoveAt(i);
				RefreshPluginList(-1);
			};
			var addPluginButton = new GLButton(renderer) { Text = "Add" };
			addPluginButton.OnClick += (s, e) =>
			{
				pluginStates.Add(new PluginState(0, 0));
				RefreshPluginList(pluginStates.Count - 1);
			};
			pluginButtons.AddChild(addPluginButton);
			pluginButtons.AddChild(removePluginButton);
			pluginContent.AddChild(pluginButtons);

			var pluginPage = new GLVBoxContainer(renderer) { Spacing = 6f };
			pluginPage.AddChild(enablePlugin);
			pluginPage.AddChild(pluginContent);
			tabs.AddTab("Plugin", pluginPage);

			// --- Features (custom XML train settings) ---
			featuresPage = new GLVBoxContainer(renderer) { Spacing = 8f };
			featuresPage.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
			featuresPage.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			tabs.AddTab("Features", featuresPage);

			// --- Bottom buttons ---
			var buttons = GLUI.Row(renderer, 8f);
			var spacer = GLUI.ExpandSpacer(renderer);
			buttons.AddChild(spacer);
			var resetButton = new GLButton(renderer) { Text = "Reset", CustomMinimumSize = new Vector2(80, 26) };
			resetButton.OnClick += (s, e) => ResetTrain();
			var applyButton = new GLButton(renderer) { Text = "Apply", CustomMinimumSize = new Vector2(80, 26) };
			applyButton.OnClick += (s, e) => ApplyTrain();
			var okButton = new GLButton(renderer) { Text = "OK", CustomMinimumSize = new Vector2(80, 26) };
			okButton.OnClick += (s, e) => { ApplyTrain(); Hide(); };
			buttons.AddChild(resetButton);
			buttons.AddChild(applyButton);
			buttons.AddChild(okButton);
			column.AddChild(buttons);
		}

		private GLToggle ToggleBox(string text)
		{
			return new GLToggle(renderer) { Text = text };
		}

		private GLNumericUpDown Num(float min, float max, string format, bool integerOnly = false)
		{
			return new GLNumericUpDown(renderer)
			{
				Minimum = min,
				Maximum = max,
				ValueFormat = format,
				IntegerOnly = integerOnly,
				CustomMinimumSize = new Vector2(120, 0)
			};
		}

		private GLHBoxContainer FieldRow(string label, GLControl editor)
		{
			var row = GLUI.Row(renderer, 8f);
			var text = GLUI.Label(renderer, label);
			GLUI.ExpandHorizontal(text);
			row.AddChild(text);
			row.AddChild(editor);
			return row;
		}

		// --- Data binding (ports of the form's UpdateTrain/ApplyTrain/ResetTrain) ---

		internal void RefreshFromTrain()
		{
			if (NearestTrain.Specs == null || NearestTrain.Status == null) return;
			lock (NearestTrain.LockObj)
			{
				enableTrain.Checked = NearestTrain.EnableSimulation;
				tabs.Enabled = enableTrain.Checked;

				NearestTrainSpecs specs = NearestTrain.Specs;
				bool editable = !NearestTrain.IsExtensionsCfg;
				cars.Enabled = editable;
				cars.Value = specs.NumberOfCars;
				powerNotchesSpec.Enabled = editable;
				powerNotchesSpec.Value = specs.PowerNotches;
				airBrake.Enabled = editable;
				airBrake.Checked = specs.IsAirBrake;
				brakeNotchesSpec.Enabled = editable && !specs.IsAirBrake;
				brakeNotchesSpec.Value = specs.BrakeNotches;
				holdBrakeSpec.Enabled = editable;
				holdBrakeSpec.Checked = specs.HasHoldBrake;
				constSpeedSpec.Enabled = editable;
				constSpeedSpec.Checked = specs.HasConstSpeed;

				NearestTrainStatus status = NearestTrain.Status;
				speed.Value = (float)status.Speed;
				accel.Value = (float)status.Acceleration;
				mainPressure.Enabled = editable;
				mainPressure.Value = (float)status.MainReservoirPressure;
				equalizingPressure.Enabled = editable;
				equalizingPressure.Value = (float)status.EqualizingReservoirPressure;
				pipePressure.Enabled = editable;
				pipePressure.Value = (float)status.BrakePipePressure;
				cylinderPressure.Enabled = editable;
				cylinderPressure.Value = (float)status.BrakeCylinderPressure;
				airPipePressure.Enabled = editable;
				airPipePressure.Value = (float)status.StraightAirPipePressure;

				leftDoor.Value = (float)status.LeftDoorState;
				leftTarget.Checked = status.LeftDoorAnticipatedOpen;
				rightDoor.Value = (float)status.RightDoorState;
				rightTarget.Checked = status.RightDoorAnticipatedOpen;

				reverser.Value = status.Reverser;
				powerNotch.Maximum = specs.PowerNotches;
				powerNotch.Value = status.PowerNotch;
				brakeNotch.Maximum = specs.BrakeNotches;
				brakeNotch.Value = status.BrakeNotch;
				locoBrake.Checked = specs.HasLocoBrake;
				locoBrakeNotch.Enabled = specs.HasLocoBrake;
				locoBrakeNotchesSpec.Enabled = specs.HasLocoBrake;
				if (specs.HasLocoBrake) locoBrakeNotchesSpec.Value = specs.LocoBrakeNotches;
				locoBrakeNotch.Maximum = specs.LocoBrakeNotches;
				locoBrakeNotch.Value = status.LocoBrakeNotch;
				setHoldBrake.Enabled = holdBrakeSpec.Checked;
				setHoldBrake.Checked = status.HoldBrake;
				setEmergency.Checked = status.EmergencyBrake;
				setConstSpeed.Enabled = constSpeedSpec.Checked;
				setConstSpeed.Checked = status.ConstSpeed;

				enablePlugin.Checked = NearestTrain.EnablePluginSimulation;
				pluginContent.Enabled = enablePlugin.Checked;
				pluginStates = status.PluginStates != null ? new List<PluginState>(status.PluginStates) : new List<PluginState>();
			}
			RefreshPluginList(-1);
		}

		private void ApplyTrain()
		{
			lock (NearestTrain.LockObj)
			{
				NearestTrain.EnableSimulation = enableTrain.Checked;

				if (!NearestTrain.IsExtensionsCfg)
				{
					NearestTrainSpecs specs = NearestTrain.Specs;
					specs.NumberOfCars = (int)cars.Value;
					specs.PowerNotches = (int)powerNotchesSpec.Value;
					specs.IsAirBrake = airBrake.Checked;
					specs.BrakeNotches = (int)brakeNotchesSpec.Value;
					specs.HasHoldBrake = holdBrakeSpec.Checked;
					specs.HasConstSpeed = constSpeedSpec.Checked;
					specs.HasLocoBrake = locoBrake.Checked;
					specs.LocoBrakeNotches = (int)locoBrakeNotchesSpec.Value;
				}

				NearestTrainStatus status = NearestTrain.Status;
				status.Speed = speed.Value;
				status.Acceleration = accel.Value;

				if (!NearestTrain.IsExtensionsCfg)
				{
					status.MainReservoirPressure = (int)mainPressure.Value;
					status.EqualizingReservoirPressure = (int)equalizingPressure.Value;
					status.BrakePipePressure = (int)pipePressure.Value;
					status.BrakeCylinderPressure = (int)cylinderPressure.Value;
					status.StraightAirPipePressure = (int)airPipePressure.Value;
				}

				status.LeftDoorState = leftDoor.Value;
				status.LeftDoorAnticipatedOpen = leftTarget.Checked;
				status.RightDoorState = rightDoor.Value;
				status.RightDoorAnticipatedOpen = rightTarget.Checked;

				status.Reverser = (int)reverser.Value;
				status.PowerNotch = (int)powerNotch.Value;
				status.BrakeNotch = (int)brakeNotch.Value;
				status.LocoBrakeNotch = (int)locoBrakeNotch.Value;
				status.HoldBrake = setHoldBrake.Checked;
				status.EmergencyBrake = setEmergency.Checked;
				status.ConstSpeed = setConstSpeed.Checked;

				NearestTrain.EnablePluginSimulation = enablePlugin.Checked;
				NearestTrain.Status.PluginStates = pluginStates.ToArray();
				NearestTrain.RequiredApply = true;
			}
		}

		private void ResetTrain()
		{
			lock (NearestTrain.LockObj)
			{
				NearestTrain.EnableSimulation = enableTrain.Checked;
				if (!NearestTrain.IsExtensionsCfg) NearestTrain.Specs = new NearestTrainSpecs();
				NearestTrain.Status = new NearestTrainStatus();
				NearestTrain.EnablePluginSimulation = false;
				NearestTrain.RequiredApply = true;
			}
			RefreshFromTrain();
		}

		// --- Plugin state list ---

		private int SelectedPluginIndex()
		{
			GLTreeItem item = pluginTree.SelectedItem;
			return item != null && item.Tag is int index ? index : -1;
		}

		private void RefreshPluginList(int selectIndex)
		{
			pluginTree.Clear();
			for (int i = 0; i < pluginStates.Count; i++)
			{
				GLTreeItem item = pluginTree.AddItem(pluginStates[i].Index + " = " + pluginStates[i].Value);
				item.Tag = i;
				if (i == selectIndex) pluginTree.SelectedItem = item;
			}
			UpdatePluginEditors();
		}

		private void UpdatePluginEditors()
		{
			int i = SelectedPluginIndex();
			bool has = i >= 0 && i < pluginStates.Count;
			removePluginButton.Enabled = has;
			pluginNumber.Enabled = has;
			pluginState.Enabled = has;
			if (has)
			{
				pluginNumber.Value = pluginStates[i].Index;
				pluginState.Value = pluginStates[i].Value;
			}
		}

		private void WritePluginEditor(bool numberChanged)
		{
			int i = SelectedPluginIndex();
			if (i < 0 || i >= pluginStates.Count) return;
			pluginStates[i] = numberChanged
				? new PluginState((int)pluginNumber.Value, pluginStates[i].Value)
				: new PluginState(pluginStates[i].Index, (int)pluginState.Value);
			GLTreeItem item = pluginTree.SelectedItem;
			if (item != null) item.Text = pluginStates[i].Index + " = " + pluginStates[i].Value;
		}

		// --- Features tab: player-editable XML panel (shared with the main game's F9 panel) ---

		private static string FeaturesPanelPath => Path.Combine(Program.FileSystem.SettingsFolder, "glui-actions.xml");

		private void RefreshFeatures()
		{
			while (featuresPage.GetChildren().Count > 0) featuresPage.RemoveChild(featuresPage.GetChildren()[0]);
			try
			{
				string path = FeaturesPanelPath;
				string directory = Path.GetDirectoryName(path);
				if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
				if (!File.Exists(path)) File.WriteAllText(path, DefaultFeaturesXml);
				GLControl panel = GLScene.LoadFromFile(path).Instantiate(renderer, this);
				panel.SizeFlagsHorizontal = GLSizeFlags.Fill;
				panel.SizeFlagsVertical = GLSizeFlags.ExpandFill;
				featuresPage.AddChild(panel);
			}
			catch (Exception ex)
			{
				try { Program.FileSystem.AppendToLogFile("GLUI Features tab (" + FeaturesPanelPath + ") failed to load: " + ex.Message); } catch { }
				featuresPage.AddChild(GLUI.Label(renderer, "glui-actions.xml failed to load — see log."));
			}
		}

		/// <summary>Generic XML-wired command bridge (binds="DoorsLeft" etc.): toggles nearest-train door state, which .animated functions follow.</summary>
		public void TriggerCommand(object sender, EventArgs e, string commandName)
		{
			switch ((commandName ?? string.Empty).Trim())
			{
				case "DoorsLeft":
					SetDoor(true, null);
					break;
				case "DoorsRight":
					SetDoor(false, null);
					break;
				default:
					try { Program.FileSystem.AppendToLogFile("GLUI Features tab: unknown command \"" + commandName + "\" (supported here: DoorsLeft, DoorsRight)."); } catch { }
					break;
			}
		}

		public void ToggleLeftDoors(object sender, EventArgs e) => SetDoor(true, null);
		public void ToggleRightDoors(object sender, EventArgs e) => SetDoor(false, null);
		public void OpenLeftDoors(object sender, EventArgs e) => SetDoor(true, true);
		public void OpenRightDoors(object sender, EventArgs e) => SetDoor(false, true);
		public void CloseLeftDoors(object sender, EventArgs e) => SetDoor(true, false);
		public void CloseRightDoors(object sender, EventArgs e) => SetDoor(false, false);

		public void CloseAllDoors(object sender, EventArgs e)
		{
			SetDoor(true, false);
			SetDoor(false, false);
		}

		/// <summary>Closes this settings window (target of the shared panel's Close button).</summary>
		public void ClosePanel()
		{
			Hide();
		}

		/// <summary>Generic Emit bridge (same semantics as the main game's panel): toggles, or sets with name=value, an author-defined .animated Emit variable that functions read.</summary>
		public void TriggerEmit(object sender, EventArgs e, string nameAndValue)
		{
			string text = (nameAndValue ?? string.Empty).Trim();
			if (text.Length == 0) return;
			int eq = text.IndexOf('=');
			if (eq > 0)
			{
				double value;
				if (double.TryParse(text.Substring(eq + 1).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value))
				{
					FunctionScript.SetCustomVariable(text.Substring(0, eq).Trim(), value);
				}
			}
			else
			{
				FunctionScript.ToggleCustomVariable(text);
			}
		}

		private void SetDoor(bool left, bool? open)
		{
			double current;
			lock (NearestTrain.LockObj)
			{
				NearestTrainStatus status = NearestTrain.Status;
				if (status == null) return;
				current = left ? status.LeftDoorState : status.RightDoorState;
			}
			bool target = open ?? current <= 0.5;
			SetDoorPosition(left, target ? 1.0 : 0.0);
		}

		/// <summary>Sets a door side to an absolute position (0 closed .. 1 open). Intermediate
		/// values interpolate the .animated door translation directly. Anticipated-open follows
		/// the majority position, matching the toggle buttons at the extremes.</summary>
		private void SetDoorPosition(bool left, double position)
		{
			position = Math.Max(0.0, Math.Min(1.0, position));
			double leftState, rightState;
			bool newLeftTarget, newRightTarget;
			lock (NearestTrain.LockObj)
			{
				NearestTrainStatus status = NearestTrain.Status;
				if (status == null) return;
				if (left)
				{
					status.LeftDoorState = position;
					status.LeftDoorAnticipatedOpen = position > 0.5;
				}
				else
				{
					status.RightDoorState = position;
					status.RightDoorAnticipatedOpen = position > 0.5;
				}
				// Door controls are instant actions, not Apply-gated fields: with simulation
				// off, NearestTrain.Apply() takes the initialize branch and resets the doors
				// to closed, silently swallowing the action. Enable simulation so it applies.
				NearestTrain.EnableSimulation = true;
				NearestTrain.RequiredApply = true;
				leftState = status.LeftDoorState;
				rightState = status.RightDoorState;
				newLeftTarget = status.LeftDoorAnticipatedOpen;
				newRightTarget = status.RightDoorAnticipatedOpen;
			}
			SyncDoorUI(leftState, rightState, newLeftTarget, newRightTarget);
		}

		/// <summary>Pushes door state into the toggle and Doors-tab fields, so the UI
		/// (and a later Apply, which writes the numeric fields back into Status) cannot revert it.</summary>
		private void SyncDoorUI(double leftState, double rightState, bool newLeftTarget, bool newRightTarget)
		{
			enableTrain.Checked = true;
			leftDoor.Value = (float)leftState;
			leftTarget.Checked = newLeftTarget;
			rightDoor.Value = (float)rightState;
			rightTarget.Checked = newRightTarget;
		}

		/// <summary>XML scrubber bridge: wire a ScrubControl (min 0, max 1) with signal="value_changed" to scrub the left doors.</summary>
		public void OnLeftDoorScrubChanged(object sender, EventArgs e)
		{
			double position;
			if (TryGetDoorPosition(sender, out position)) SetDoorPosition(true, position);
		}

		/// <summary>XML scrubber bridge: wire a ScrubControl (min 0, max 1) with signal="value_changed" to scrub the right doors.</summary>
		public void OnRightDoorScrubChanged(object sender, EventArgs e)
		{
			double position;
			if (TryGetDoorPosition(sender, out position)) SetDoorPosition(false, position);
		}

		/// <summary>Compatibility alias for panels authored with the earlier HSlider door controls.</summary>
		public void OnLeftDoorSliderChanged(object sender, EventArgs e) => OnLeftDoorScrubChanged(sender, e);

		/// <summary>Compatibility alias for panels authored with the earlier HSlider door controls.</summary>
		public void OnRightDoorSliderChanged(object sender, EventArgs e) => OnRightDoorScrubChanged(sender, e);

		private static bool TryGetDoorPosition(object sender, out double position)
		{
			position = 0.0;
			GLScrubControl scrub = sender as GLScrubControl;
			if (scrub != null)
			{
				double range = scrub.Maximum - scrub.Minimum;
				if (range <= 0.0) return false;
				position = (scrub.Value - scrub.Minimum) / range;
				return true;
			}
			GLSlider slider = sender as GLSlider;
			if (slider != null)
			{
				position = slider.Ratio;
				return true;
			}
			return false;
		}

		private const string DefaultFeaturesXml =
			"<GLScene>\n" +
			"  <!-- GLUI action panel. Edit this file, then close/reopen (F9 in game, or reopen Train settings here) to apply.\n" +
			"       Door scrubbers scrub the door position continuously (0 closed .. 1 open); .animated\n" +
			"       door translations interpolate with the value. ToggleLeftDoors/ToggleRightDoors\n" +
			"       button methods also still exist if you prefer buttons. -->\n" +
			"  <PanelContainer name=\"ActionPanel\" padding=\"12\">\n" +
			"    <VBoxContainer spacing=\"8\">\n" +
			"      <Label text=\"Actions\" unique=\"true\"/>\n" +
			"      <Label text=\"Left doors\"/>\n" +
			"      <ScrubControl name=\"LeftDoorScrub\" minimum=\"0\" maximum=\"1\" value=\"0\" increment=\"0.01\" value_format=\"0.00\" show_slider=\"true\" expand_horizontal=\"true\"/>\n" +
			"      <Label text=\"Right doors\"/>\n" +
			"      <ScrubControl name=\"RightDoorScrub\" minimum=\"0\" maximum=\"1\" value=\"0\" increment=\"0.01\" value_format=\"0.00\" show_slider=\"true\" expand_horizontal=\"true\"/>\n" +
			"      <Button name=\"CloseAll\" text=\"Close all doors\" expand_horizontal=\"true\"/>\n" +
			"      <Button name=\"CloseButton\" text=\"Close panel\"/>\n" +
			"    </VBoxContainer>\n" +
			"  </PanelContainer>\n" +
			"  <Connection signal=\"value_changed\" from=\"LeftDoorScrub\" to=\".\" method=\"OnLeftDoorScrubChanged\"/>\n" +
			"  <Connection signal=\"value_changed\" from=\"RightDoorScrub\" to=\".\" method=\"OnRightDoorScrubChanged\"/>\n" +
			"  <Connection signal=\"pressed\" from=\"CloseAll\" to=\".\" method=\"CloseAllDoors\"/>\n" +
			"  <Connection signal=\"pressed\" from=\"CloseButton\" to=\".\" method=\"ClosePanel\"/>\n" +
			"</GLScene>\n";
	}
}
