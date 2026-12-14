using System;
using System.IO;
using LibRender2;
using LibRender2.Primitives;
using OpenBveApi.FunctionScripting;
using OpenBveApi.Interface;
using OpenBveApi.Math;

using TrainManager;
using TrainManager.Car;

namespace OpenBve
{
	/// <summary>
	/// In-game GLUI action panel (F9): loads a player-editable XML panel from the
	/// Settings folder (<c>glui-actions.xml</c>, created with door defaults on first
	/// use) and instantiates it with this class as the connection owner, so XML
	/// <c>&lt;Connection&gt;</c> elements call the baked-in game actions below.
	/// Edit the XML, close/reopen the panel (F9), and the new layout/wiring applies —
	/// no recompile. Logic stays compiled-in; layout and wiring stay editable data.
	/// Mouse/keyboard are forwarded to the panel while it is open, and simulation
	/// keyboard/mouse input is gated by the game window in that state.
	/// </summary>
	internal sealed class GLInGamePanel
	{
		internal static readonly GLInGamePanel Instance = new GLInGamePanel();

		private GLControl root;

		internal bool IsOpen { get; private set; }

		/// <summary>The editable panel definition file (created with defaults on first open).</summary>
		internal static string PanelPath => Path.Combine(Program.FileSystem.SettingsFolder, "glui-actions.xml");

		internal void Toggle(BaseRenderer renderer)
		{
			if (IsOpen)
			{
				ClosePanel();
			}
			else
			{
				Open(renderer);
			}
		}

		internal void Open(BaseRenderer renderer)
		{
			if (renderer == null) return;
			try
			{
				string path = PanelPath;
				string directory = Path.GetDirectoryName(path);
				if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
				if (!File.Exists(path)) File.WriteAllText(path, DefaultPanelXml);

				// Reload on every open: layout/wiring edits in the XML file apply immediately.
				root = GLScene.LoadFromFile(path).Instantiate(renderer, this);
				Vector2 min = root.GetCombinedMinimumSize();
				double width = Math.Min(Math.Max(min.X, 1.0), Math.Max(1.0, renderer.Screen.Width));
				double height = Math.Min(Math.Max(min.Y, 1.0), Math.Max(1.0, renderer.Screen.Height));
				root.Size = new Vector2(width, height);
				root.Location = new Vector2((renderer.Screen.Width - width) / 2.0, (renderer.Screen.Height - height) / 2.0);
				root.IsVisible = true;
				IsOpen = true;
			}
			catch (Exception ex)
			{
				// A mistyped panel file must never crash the game: log it and stay closed.
				root = null;
				IsOpen = false;
				try { Program.FileSystem.AppendToLogFile("GLUI action panel (" + PanelPath + ") failed to load: " + ex.Message); } catch { }
			}
		}

		/// <summary>Closes the panel (also the target of the panel's own Close button).</summary>
		public void ClosePanel()
		{
			IsOpen = false;
			if (root != null) root.IsVisible = false;
		}

		internal void Draw()
		{
			if (IsOpen && root != null) root.Draw();
		}

		internal void MouseDown(int x, int y) { if (IsOpen && root != null) root.MouseDown(x, y); }
		internal void MouseMove(int x, int y) { if (IsOpen && root != null) root.MouseMove(x, y); }
		internal void MouseUp(int x, int y) { if (IsOpen && root != null) root.MouseUp(x, y); }

		internal void KeyDown(OpenBveApi.Input.Key key)
		{
			if (!IsOpen || root == null) return;
			if (key == OpenBveApi.Input.Key.Escape)
			{
				ClosePanel();
				return;
			}
			root.KeyDown(key);
		}

		// --- Baked-in game actions (XML <Connection> targets; rename-proof via did-you-mean errors) ---

		public void ToggleLeftDoors(object sender, EventArgs e) => SetDoors(true, null);
		public void ToggleRightDoors(object sender, EventArgs e) => SetDoors(false, null);
		public void OpenLeftDoors(object sender, EventArgs e) => SetDoors(true, true);
		public void OpenRightDoors(object sender, EventArgs e) => SetDoors(false, true);
		public void CloseLeftDoors(object sender, EventArgs e) => SetDoors(true, false);
		public void CloseRightDoors(object sender, EventArgs e) => SetDoors(false, false);

		public void CloseAllDoors(object sender, EventArgs e)
		{
			SetDoors(true, false);
			SetDoors(false, false);
		}

		/// <summary>
		/// Generic player-wiring bridge: runs a named simulation command (e.g. DoorsLeft,
		/// PowerIncrease, HornPrimary) through the same control pipeline as keybinds and
		/// cab touch buttons. Train animations in .animated files follow the resulting
		/// train state (door state, levers, horn...), so a GLUI button with
		/// binds="DoorsLeft" drives the animation without any extra code.
		/// Digital commands only; analog lever commands are logged and ignored.
		/// </summary>
		public void TriggerCommand(object sender, EventArgs e, string commandName)
		{
			Translations.Command command;
			if (!Enum.TryParse(commandName ?? string.Empty, true, out command))
			{
				try { Program.FileSystem.AppendToLogFile("GLUI action panel: unknown command \"" + commandName + "\" (check the binds value against Translations.Command names)."); } catch { }
				return;
			}
			if (!MainLoop.TriggerCommand(command))
			{
				try { Program.FileSystem.AppendToLogFile("GLUI action panel: command \"" + commandName + "\" is analog and cannot be triggered by a button click."); } catch { }
			}
		}

		/// <summary>
		/// Generic Emit bridge: toggles (or sets with name=value) an author-defined
		/// .animated variable declared via Emit = in an [Object] section, e.g.
		/// binds="FujikyuLeftDoor" or binds="MyVar=0.5". Animations reading that
		/// variable in their functions follow immediately, in game and preview alike.
		/// </summary>
		public void TriggerEmit(object sender, EventArgs e, string nameAndValue)
		{
			ApplyEmit(nameAndValue);
		}

		internal static void ApplyEmit(string nameAndValue)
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

		/// <summary>XML scrubber bridge: scrubbing sets the door position directly (0 closed .. 1 open);
		/// the door simulation then settles toward the nearest end after release (anticipated follows
		/// the majority position). Automatic door modes are respected like SetDoors.</summary>
		public void OnLeftDoorScrubChanged(object sender, EventArgs e)
		{
			double position;
			if (TryGetDoorPosition(sender, out position)) SetDoorPosition(true, position);
		}

		/// <summary>XML scrubber bridge: see OnLeftDoorScrubChanged.</summary>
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

		private static void SetDoorPosition(bool left, double position)
		{
			var train = TrainManagerBase.PlayerTrain;
			if (train == null || train.Cars == null) return;
			position = Math.Max(0.0, Math.Min(1.0, position));
			bool opening = position > 0.5;
			if (opening && train.Specs.DoorOpenMode == DoorMode.Automatic) return;
			if (!opening && train.Specs.DoorCloseMode == DoorMode.Automatic) return;
			foreach (var car in train.Cars)
			{
				if (car.Doors == null || car.Doors.Length != 2) continue;
				int index = left ? 0 : 1;
				if (car.Doors[index] == null) continue;
				car.Doors[index].State = position;
				car.Doors[index].AnticipatedOpen = opening;
			}
		}

		/// <summary>Same checks as the DoorsLeft/DoorsRight keybinds (ProcessControls.Digital): respect automatic door modes, otherwise open/close via the train API.</summary>
		private static void SetDoors(bool left, bool? open)
		{
			var train = TrainManagerBase.PlayerTrain;
			if (train == null) return;
			bool opened = (train.GetDoorsState(left, !left) & TrainDoorState.Opened) != 0;
			bool targetOpen = open ?? !opened;
			if (targetOpen && !opened && train.Specs.DoorOpenMode != DoorMode.Automatic)
			{
				train.OpenDoors(left, !left);
			}
			else if (!targetOpen && opened && train.Specs.DoorCloseMode != DoorMode.Automatic)
			{
				train.CloseDoors(left, !left);
			}
		}

		private const string DefaultPanelXml =
			"<GLScene>\n" +
			"  <!-- In-game GLUI action panel. Edit this file, then close/reopen with F9 to apply.\n" +
			"       Buttons are wired below to methods baked into the app (ToggleLeftDoors etc.).\n" +
			"       Add/remove/rearrange buttons freely; keep the method names.\n" +
			"       Generic example (animated functions follow train state, so triggering a\n" +
			"       command animates anything bound to that state in .animated files):\n" +
			"         <Button name=\"MyButton\" text=\"My action\"/>\n" +
			"         <Connection signal=\"pressed\" from=\"MyButton\" to=\".\" method=\"TriggerCommand\" binds=\"DoorsLeft\"/>\n" +
			"       Or toggle an author Emit variable declared in .animated (Emit = MyDoor):\n" +
			"         <Connection signal=\"pressed\" from=\"MyButton\" to=\".\" method=\"TriggerEmit\" binds=\"MyDoor\"/>\n" +
			"       Command names: DoorsLeft, DoorsRight, PowerIncrease, BrakeDecrease, HornPrimary, ...\n" +
			"       Door scrubbers scrub the door position continuously (0 closed .. 1 open): -->\n" +
			"  <PanelContainer name=\"ActionPanel\" padding=\"12\">\n" +
			"    <VBoxContainer spacing=\"8\">\n" +
			"      <Label text=\"Actions (F9 closes)\" unique=\"true\"/>\n" +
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

