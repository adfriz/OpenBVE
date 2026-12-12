using System;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Godot SpinBox: an editable numeric field with up/down steppers and a
	/// value_changed signal. GLNumericUpDown already implements exactly this widget
	/// (text edit + steppers + ValueChanged); this type gives it the Godot name so
	/// scenes and prefabs can use SpinBox vocabulary.
	/// </summary>
	public class GLSpinBox : GLNumericUpDown
	{
		/// <summary>Godot step alias for Increment.</summary>
		public float Step
		{
			get => Increment;
			set => Increment = value;
		}

		public GLSpinBox(BaseRenderer renderer) : base(renderer)
		{
			FocusMode = GLFocusMode.All;
		}
	}

	/// <summary>
	/// Godot OptionButton: a button showing the selected item that pops up a list.
	/// GLDropdown already implements this widget; this type gives it the Godot name.
	/// Its SelectionChanged event is Godot's item_selected signal.
	/// </summary>
	public class GLOptionButton : GLDropdown
	{
		public GLOptionButton(BaseRenderer renderer) : base(renderer)
		{
			FocusMode = GLFocusMode.All;
		}

		/// <summary>Text of the currently selected item (empty when nothing is selected).</summary>
		public string SelectedItemText =>
			SelectedIndex >= 0 && SelectedIndex < Items.Count ? Items[SelectedIndex] : string.Empty;
	}

	/// <summary>
	/// Godot CheckButton: like CheckBox, but the box is drawn as a small toggle button
	/// (filled when pressed) instead of a tick box. Shares CheckBox state and events;
	/// ButtonPressed/Toggled are the Godot BaseButton names for Checked/OnCheckedChanged.
	/// </summary>
	public class GLCheckButton : GLCheckBox
	{
		/// <summary>Godot BaseButton.button_pressed alias for Checked.</summary>
		public bool ButtonPressed
		{
			get => Checked;
			set => Checked = value;
		}

		/// <summary>Godot BaseButton.toggled: fired (after OnCheckedChanged) whenever the state flips via Toggle().</summary>
		public EventHandler Toggled;

		public GLCheckButton(BaseRenderer renderer) : base(renderer)
		{
		}

		public override void Toggle()
		{
			base.Toggle();
			Toggled?.Invoke(this, EventArgs.Empty);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			float x = (float)GlobalLocation.X;
			float y = (float)GlobalLocation.Y + (float)(Size.Y - BoxSize) / 2f;
			// Button-style box: filled with the check colour when pressed, control colour otherwise.
			Renderer.Rectangle.DrawRounded(null, new Vector2(x, y), new Vector2(BoxSize + 4f, BoxSize), 3f, Checked ? CheckColor : BoxColor);
			Renderer.Rectangle.Draw(null, new Vector2(x, y), new Vector2(BoxSize + 4f, 1f), BorderColor);
			if (Checked)
			{
				float knob = BoxSize * 0.45f;
				Renderer.Rectangle.Draw(null,
					new Vector2(x + BoxSize + 4f - knob - 2f, y + (BoxSize - knob) * 0.5f),
					new Vector2(knob, knob), BoxColor);
			}
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Text,
				new Vector2(x + BoxSize + 10f, (float)GlobalLocation.Y + 3f), TextAlignment.TopLeft,
				Enabled ? TextColor : StyleColor(GLStyleKey.DimmedText, () => GLTheme.DimmedText));
			DrawFocusRing();
		}
	}
}
