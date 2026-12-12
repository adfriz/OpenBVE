using System;
using System.IO;
using LibRender2;
using LibRender2.Primitives;
using OpenBveApi.Math;
using OpenTK.Input;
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

		internal void KeyDown(Key key)
		{
			if (!IsOpen || root == null) return;
			if (key == Key.Escape)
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
			"       Add/remove/rearrange buttons freely; keep the method names. -->\n" +
			"  <PanelContainer name=\"ActionPanel\" padding=\"12\">\n" +
			"    <VBoxContainer spacing=\"8\">\n" +
			"      <Label text=\"Actions (F9 closes)\" unique=\"true\"/>\n" +
			"      <Button name=\"ToggleLeft\" text=\"Toggle left doors\" expand_horizontal=\"true\"/>\n" +
			"      <Button name=\"ToggleRight\" text=\"Toggle right doors\" expand_horizontal=\"true\"/>\n" +
			"      <Button name=\"CloseAll\" text=\"Close all doors\" expand_horizontal=\"true\"/>\n" +
			"      <Button name=\"CloseButton\" text=\"Close panel\"/>\n" +
			"    </VBoxContainer>\n" +
			"  </PanelContainer>\n" +
			"  <Connection signal=\"pressed\" from=\"ToggleLeft\" to=\".\" method=\"ToggleLeftDoors\"/>\n" +
			"  <Connection signal=\"pressed\" from=\"ToggleRight\" to=\".\" method=\"ToggleRightDoors\"/>\n" +
			"  <Connection signal=\"pressed\" from=\"CloseAll\" to=\".\" method=\"CloseAllDoors\"/>\n" +
			"  <Connection signal=\"pressed\" from=\"CloseButton\" to=\".\" method=\"ClosePanel\"/>\n" +
			"</GLScene>\n";
	}
}
