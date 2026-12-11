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
	/// Pure container composition: MarginContainer root -> VBox of rows; the table
	/// and joystick panel share the flexible height by stretch ratio, buttons size
	/// from their label minimums. No custom layout code.
	/// </summary>
	public class GLControlsPanel : GLMarginContainer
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
			MarginLeft = 12f;
			MarginTop = 12f;
			MarginRight = 12f;
			MarginBottom = 12f;
			Size = new Vector2(800, 620);

			GLVBoxContainer column = GLUI.Column(renderer, 6f);
			column.Name = "Column";
			AddChild(column);

			Title = GLUI.Label(renderer, string.Empty);
			Title.TextColor = GLTheme.Accent;
			Title.Size = new Vector2(800, 26);
			Title.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(Title);

			ControlsTable = GLUI.Table(renderer, 600, 220);
			ControlsTable.CustomMinimumSize = new Vector2(0.0, 110.0);
			ControlsTable.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(ControlsTable, 52f);
			column.AddChild(ControlsTable);

			// Button band: Add/Remove/Import/Export left, Up/Down right, Reset second row.
			// Button widths fit their label minimums (no fixed widths to overflow).
			GLVBoxContainer buttonBand = GLUI.Column(renderer, 4f);
			buttonBand.Name = "ButtonBand";
			buttonBand.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(buttonBand);
			GLHBoxContainer buttonRow1 = GLUI.Row(renderer, 8f);
			buttonBand.AddChild(buttonRow1);
			AddButton = FitButton(renderer, buttonRow1);
			RemoveButton = FitButton(renderer, buttonRow1);
			ImportButton = FitButton(renderer, buttonRow1);
			ExportButton = FitButton(renderer, buttonRow1);
			GLSpacer buttonSpacer = GLUI.Spacer(renderer, 1f, 1f);
			GLUI.ExpandHorizontal(buttonSpacer);
			buttonRow1.AddChild(buttonSpacer);
			UpButton = FitButton(renderer, buttonRow1);
			DownButton = FitButton(renderer, buttonRow1);
			GLHBoxContainer buttonRow2 = GLUI.Row(renderer, 8f);
			buttonBand.AddChild(buttonRow2);
			ResetButton = FitButton(renderer, buttonRow2);

			SelectionHeader = GLUI.Section(renderer, string.Empty);
			SelectionHeader.Size = new Vector2(800, 22);
			SelectionHeader.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(SelectionHeader);

			// Editor: two halves (command/keyboard left, option/joystick right).
			GLVBoxContainer editor = GLUI.Column(renderer, 6f);
			editor.Name = "Editor";
			editor.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(editor);

			GLHBoxContainer editorRow1 = GLUI.Row(renderer, 16f);
			editor.AddChild(editorRow1);
			GLHBoxContainer commandGroup = GLUI.Row(renderer, 8f);
			GLUI.ExpandHorizontal(commandGroup);
			editorRow1.AddChild(commandGroup);
			CommandLabel = CaptionLabel(renderer);
			CommandLabel.Size = new Vector2(90, 20);
			CommandLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			commandGroup.AddChild(CommandLabel);
			CommandDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			CommandDropdown.Size = new Vector2(110, 24);
			GLUI.ExpandHorizontal(CommandDropdown);
			commandGroup.AddChild(CommandDropdown);
			GLHBoxContainer optionGroup = GLUI.Row(renderer, 8f);
			editorRow1.AddChild(optionGroup);
			CommandOptionLabel = CaptionLabel(renderer);
			CommandOptionLabel.Size = new Vector2(118, 20);
			CommandOptionLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			optionGroup.AddChild(CommandOptionLabel);
			CommandOptionNumber = GLUI.Number(renderer, 0, 0, 100, 1, "0", true);
			CommandOptionNumber.Size = new Vector2(90, 24);
			optionGroup.AddChild(CommandOptionNumber);

			GLHBoxContainer editorRow2 = GLUI.Row(renderer, 8f);
			editor.AddChild(editorRow2);
			KeyboardRadio = GLUI.RadioButton(renderer, string.Empty, "controlmethod", false);
			KeyboardRadio.Size = new Vector2(220, 24);
			editorRow2.AddChild(KeyboardRadio);
			GLSpacer radioSpacer = GLUI.Spacer(renderer, 1f, 1f);
			GLUI.ExpandHorizontal(radioSpacer);
			editorRow2.AddChild(radioSpacer);
			JoystickRadio = GLUI.RadioButton(renderer, string.Empty, "controlmethod", false);
			JoystickRadio.Size = new Vector2(220, 24);
			editorRow2.AddChild(JoystickRadio);
			GLSpacer radioSpacer2 = GLUI.Spacer(renderer, 1f, 1f);
			GLUI.ExpandHorizontal(radioSpacer2);
			editorRow2.AddChild(radioSpacer2);

			GLHBoxContainer editorRow3 = GLUI.Row(renderer, 16f);
			editor.AddChild(editorRow3);
			GLHBoxContainer keyGroup = GLUI.Row(renderer, 8f);
			GLUI.ExpandHorizontal(keyGroup);
			editorRow3.AddChild(keyGroup);
			KeyboardKeyLabel = CaptionLabel(renderer);
			KeyboardKeyLabel.Size = new Vector2(80, 20);
			KeyboardKeyLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			keyGroup.AddChild(KeyboardKeyLabel);
			KeyboardKeyDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			KeyboardKeyDropdown.Size = new Vector2(110, 24);
			GLUI.ExpandHorizontal(KeyboardKeyDropdown);
			keyGroup.AddChild(KeyboardKeyDropdown);
			GLHBoxContainer joystickGroup = GLUI.Row(renderer, 8f);
			GLUI.ExpandHorizontal(joystickGroup);
			editorRow3.AddChild(joystickGroup);
			JoystickAssignmentCaption = CaptionLabel(renderer);
			JoystickAssignmentCaption.Size = new Vector2(110, 20);
			JoystickAssignmentCaption.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			joystickGroup.AddChild(JoystickAssignmentCaption);
			JoystickAssignmentValue = GLUI.Label(renderer, string.Empty);
			JoystickAssignmentValue.TextColor = GLTheme.Text;
			JoystickAssignmentValue.Size = new Vector2(100, 20);
			JoystickAssignmentValue.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			GLUI.ExpandHorizontal(JoystickAssignmentValue);
			joystickGroup.AddChild(JoystickAssignmentValue);

			GLHBoxContainer editorRow4 = GLUI.Row(renderer, 16f);
			editor.AddChild(editorRow4);
			GLHBoxContainer modifierGroup = GLUI.Row(renderer, 8f);
			editorRow4.AddChild(modifierGroup);
			ModifierLabel = CaptionLabel(renderer);
			ModifierLabel.Size = new Vector2(92, 20);
			ModifierLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			modifierGroup.AddChild(ModifierLabel);
			ShiftCheck = FitCheckBox(renderer, modifierGroup);
			CtrlCheck = FitCheckBox(renderer, modifierGroup);
			AltCheck = FitCheckBox(renderer, modifierGroup);
			GrabButton = GLUI.Button(renderer, string.Empty, null);
			GrabButton.TruncateText = true;
			GrabButton.Size = new Vector2(100, 28);
			GLUI.ExpandHorizontal(GrabButton);
			editorRow4.AddChild(GrabButton);

			JoysticksHeader = GLUI.Section(renderer, string.Empty);
			JoysticksHeader.Size = new Vector2(800, 22);
			JoysticksHeader.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(JoysticksHeader);

			JoysticksPanel = GLUI.PanelContainer(renderer, 600, 140, 4f);
			JoysticksPanel.CornerRadius = 0f;
			JoysticksPanel.CustomMinimumSize = new Vector2(0.0, 90.0);
			JoysticksPanel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(JoysticksPanel, 48f);
			column.AddChild(JoysticksPanel);
		}

		/// <summary>Button whose width fits its label minimum (zero own width, so the row allocates the intrinsic size).</summary>
		private static GLButton FitButton(BaseRenderer renderer, GLHBoxContainer row)
		{
			GLButton button = GLUI.Button(renderer, string.Empty, null);
			button.Size = new Vector2(0f, 28f);
			row.AddChild(button);
			return button;
		}

		/// <summary>Checkbox whose width fits its label minimum.</summary>
		private static GLCheckBox FitCheckBox(BaseRenderer renderer, GLHBoxContainer row)
		{
			GLCheckBox check = GLUI.CheckBox(renderer, string.Empty, false);
			check.Size = new Vector2(0f, 24f);
			check.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			row.AddChild(check);
			return check;
		}

		private static GLLabel CaptionLabel(BaseRenderer renderer)
		{
			GLLabel label = GLUI.Label(renderer, string.Empty);
			label.TextColor = GLTheme.DimmedText;
			return label;
		}
	}
}
