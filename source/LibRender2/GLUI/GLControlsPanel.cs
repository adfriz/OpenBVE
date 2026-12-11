using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Composed customize-controls page prefab: controls table, add/remove/
	/// move/import/export/reset button band, selection editor (command,
	/// option, keyboard modifiers / joystick assignment + grab) and the
	/// attached-joysticks panel slot. The host sets texts/values, wires
	/// events and adds its joystick visualisation into <see cref="JoysticksPanel"/>.
	/// </summary>
	public class GLControlsPanel : GLContainer
	{
		public readonly GLLabel Title;
		public readonly GLTableView ControlsTable;
		public readonly GLButton AddButton;
		public readonly GLButton RemoveButton;
		public readonly GLButton ImportButton;
		public readonly GLButton ExportButton;
		public readonly GLButton ResetButton;
		public readonly GLButton UpButton;
		public readonly GLButton DownButton;
		public readonly GLSectionHeader SelectionHeader;
		public readonly GLLabel CommandLabel;
		public readonly GLDropdown CommandDropdown;
		public readonly GLLabel CommandOptionLabel;
		public readonly GLNumericUpDown CommandOptionNumber;
		public readonly GLRadioButton KeyboardRadio;
		public readonly GLRadioButton JoystickRadio;
		public readonly GLLabel KeyboardKeyLabel;
		public readonly GLDropdown KeyboardKeyDropdown;
		public readonly GLLabel ModifierLabel;
		public readonly GLCheckBox ShiftCheck;
		public readonly GLCheckBox CtrlCheck;
		public readonly GLCheckBox AltCheck;
		public readonly GLLabel JoystickAssignmentCaption;
		public readonly GLLabel JoystickAssignmentValue;
		public readonly GLButton GrabButton;
		public readonly GLSectionHeader JoysticksHeader;
		public readonly GLPanelContainer JoysticksPanel;

		public GLControlsPanel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(800, 620);

			Title = GLUI.Label(renderer, string.Empty);
			Title.TextColor = GLTheme.Accent;
			Children.Add(Title);

			ControlsTable = GLUI.Table(renderer, 600, 220);
			Children.Add(ControlsTable);

			AddButton = GLUI.Button(renderer, string.Empty, null);
			RemoveButton = GLUI.Button(renderer, string.Empty, null);
			ImportButton = GLUI.Button(renderer, string.Empty, null);
			ExportButton = GLUI.Button(renderer, string.Empty, null);
			ResetButton = GLUI.Button(renderer, string.Empty, null);
			UpButton = GLUI.Button(renderer, string.Empty, null);
			DownButton = GLUI.Button(renderer, string.Empty, null);
			Children.Add(AddButton);
			Children.Add(RemoveButton);
			Children.Add(ImportButton);
			Children.Add(ExportButton);
			Children.Add(ResetButton);
			Children.Add(UpButton);
			Children.Add(DownButton);

			SelectionHeader = GLUI.Section(renderer, string.Empty);
			Children.Add(SelectionHeader);

			CommandLabel = CaptionLabel(renderer);
			Children.Add(CommandLabel);
			CommandDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			Children.Add(CommandDropdown);
			CommandOptionLabel = CaptionLabel(renderer);
			Children.Add(CommandOptionLabel);
			CommandOptionNumber = GLUI.Number(renderer, 0, 0, 100, 1, "0", true);
			Children.Add(CommandOptionNumber);

			KeyboardRadio = GLUI.RadioButton(renderer, string.Empty, "controlmethod", false);
			JoystickRadio = GLUI.RadioButton(renderer, string.Empty, "controlmethod", false);
			Children.Add(KeyboardRadio);
			Children.Add(JoystickRadio);

			KeyboardKeyLabel = CaptionLabel(renderer);
			Children.Add(KeyboardKeyLabel);
			KeyboardKeyDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			Children.Add(KeyboardKeyDropdown);
			ModifierLabel = CaptionLabel(renderer);
			Children.Add(ModifierLabel);
			ShiftCheck = GLUI.CheckBox(renderer, string.Empty, false);
			Children.Add(ShiftCheck);
			CtrlCheck = GLUI.CheckBox(renderer, string.Empty, false);
			Children.Add(CtrlCheck);
			AltCheck = GLUI.CheckBox(renderer, string.Empty, false);
			Children.Add(AltCheck);

			JoystickAssignmentCaption = CaptionLabel(renderer);
			Children.Add(JoystickAssignmentCaption);
			JoystickAssignmentValue = GLUI.Label(renderer, string.Empty);
			JoystickAssignmentValue.TextColor = GLTheme.Text;
			Children.Add(JoystickAssignmentValue);
			GrabButton = GLUI.Button(renderer, string.Empty, null);
			GrabButton.TruncateText = true;
			Children.Add(GrabButton);

			JoysticksHeader = GLUI.Section(renderer, string.Empty);
			Children.Add(JoysticksHeader);
			JoysticksPanel = GLUI.PanelContainer(renderer, 600, 140, 4f);
			JoysticksPanel.CornerRadius = 0f;
			Children.Add(JoysticksPanel);
		}

		private static GLLabel CaptionLabel(BaseRenderer renderer)
		{
			GLLabel label = GLUI.Label(renderer, string.Empty);
			label.TextColor = GLTheme.DimmedText;
			return label;
		}

		public override void PerformLayout()
		{
			const float margin = 12f;
			const float rowH = 24f;
			float x = (float)Location.X + margin;
			float y = (float)Location.Y + margin;
			float w = (float)Size.X - 2f * margin;
			float bottom = (float)Location.Y + (float)Size.Y - margin;

			Title.Location = new Vector2(x, y);
			Title.Size = new Vector2(w, 26f);
			y += 30f;

			// Flexible band: table and joystick view share what the fixed rows leave.
			const float buttonsH = 62f;
			const float editorH = 158f;
			const float headersH = 26f + 8f;
			float flexH = Math.Max(220f, bottom - y - buttonsH - 10f - headersH - editorH - 10f - headersH - 8f);
			float tableH = Math.Max(110f, flexH * 0.52f);
			ControlsTable.Location = new Vector2(x, y);
			ControlsTable.Size = new Vector2(w, tableH);
			y += tableH + 10f;

			// Button band: Add/Remove/Import/Export left, Up/Down right, Reset second row.
			// Widths fit the label text (AutoSize) so long/localised captions
			// never overflow a fixed-width button.
			const float btnH = 28f;
			AddButton.AutoSize();
			RemoveButton.AutoSize();
			ImportButton.AutoSize();
			ExportButton.AutoSize();
			UpButton.AutoSize();
			DownButton.AutoSize();
			ResetButton.AutoSize();
			float bx = x;
			AddButton.Location = new Vector2(bx, y);
			bx += (float)AddButton.Size.X + 8f;
			RemoveButton.Location = new Vector2(bx, y);
			bx += (float)RemoveButton.Size.X + 8f;
			ImportButton.Location = new Vector2(bx, y);
			bx += (float)ImportButton.Size.X + 8f;
			ExportButton.Location = new Vector2(bx, y);
			DownButton.Location = new Vector2(x + w - (float)DownButton.Size.X, y);
			UpButton.Location = new Vector2((float)DownButton.Location.X - 8f - (float)UpButton.Size.X, y);
			ResetButton.Location = new Vector2(x, y + btnH + 4f);
			y += buttonsH + 16f;

			SelectionHeader.Location = new Vector2(x, y);
			SelectionHeader.Size = new Vector2(w, 22f);
			y += 26f;

			// Editor row 1: command (left) and option (right).
			float halfW = (w - 16f) / 2f;
			float rightX = x + halfW + 16f;
			float optionX = rightX;
			CommandLabel.Location = new Vector2(x, y + 3f);
			CommandLabel.Size = new Vector2(90f, 20f);
			CommandDropdown.Location = new Vector2(x + 98f, y);
			CommandDropdown.Size = new Vector2(Math.Max(110f, optionX - x - 106f), rowH);
			CommandOptionLabel.Location = new Vector2(optionX, y + 3f);
			CommandOptionLabel.Size = new Vector2(118f, 20f);
			CommandOptionNumber.Location = new Vector2(optionX + 126f, y);
			CommandOptionNumber.Size = new Vector2(90f, rowH);
			y += rowH + 6f;

			// Editor row 2: method radios, aligned over their halves.
			KeyboardRadio.Location = new Vector2(x, y);
			KeyboardRadio.Size = new Vector2(220f, rowH);
			JoystickRadio.Location = new Vector2(rightX, y);
			JoystickRadio.Size = new Vector2(220f, rowH);
			y += rowH + 6f;
			KeyboardKeyLabel.Location = new Vector2(x, y + 3f);
			KeyboardKeyLabel.Size = new Vector2(80f, 20f);
			KeyboardKeyDropdown.Location = new Vector2(x + 88f, y);
			KeyboardKeyDropdown.Size = new Vector2(halfW - 88f, rowH);
			JoystickAssignmentCaption.Location = new Vector2(rightX, y + 3f);
			JoystickAssignmentCaption.Size = new Vector2(110f, 20f);
			JoystickAssignmentValue.Location = new Vector2(rightX + 118f, y + 3f);
			JoystickAssignmentValue.Size = new Vector2(halfW - 118f, 20f);
			y += rowH + 6f;
			ModifierLabel.Location = new Vector2(x, y + 3f);
			ModifierLabel.Size = new Vector2(92f, 20f);
			ShiftCheck.AutoSize();
			ShiftCheck.Location = new Vector2(x + 100f, y);
			CtrlCheck.AutoSize();
			CtrlCheck.Location = new Vector2((float)ShiftCheck.Location.X + (float)ShiftCheck.Size.X + 8f, y);
			AltCheck.AutoSize();
			AltCheck.Location = new Vector2((float)CtrlCheck.Location.X + (float)CtrlCheck.Size.X + 8f, y);
			GrabButton.Location = new Vector2(rightX, y);
			GrabButton.Size = new Vector2(halfW, 28f);
			y += 34f;

			JoysticksHeader.Location = new Vector2(x, y);
			JoysticksHeader.Size = new Vector2(w, 22f);
			y += 26f;
			JoysticksPanel.Location = new Vector2(x, y);
			JoysticksPanel.Size = new Vector2(w, Math.Max(90f, bottom - y));

			base.PerformLayout();
		}
	}
}
