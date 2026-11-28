using System;
using System.Collections.Generic;

namespace LibRender2.Primitives
{
	/// <summary>
	/// One-line constructors for the GL controls, with theme defaults already applied.
	/// UI code describes what it wants instead of repeating size, format and event plumbing.
	/// </summary>
	public static class GLUi
	{
		/// <summary>Creates a labelled option row.</summary>
		public static GLHBoxContainer Row(BaseRenderer renderer, string label, float spacing = 12f)
		{
			return GLMenuControls.CreateRow(renderer, label, spacing);
		}

		/// <summary>Creates a text label sized to its content.</summary>
		public static GLLabel Label(BaseRenderer renderer, string text)
		{
			var label = new GLLabel(renderer) { Text = text };
			label.AutoSize();
			return label;
		}

		/// <summary>Creates a switch without an inline caption.</summary>
		public static GLToggle Toggle(BaseRenderer renderer, bool value)
		{
			return new GLToggle(renderer) { Checked = value, Text = "" };
		}

		/// <summary>Creates a numeric field.</summary>
		public static GLNumericUpDown Number(BaseRenderer renderer, float value, float minimum, float maximum, float increment, string format = "0.##")
		{
			return new GLNumericUpDown(renderer)
			{
				Value = value,
				Minimum = minimum,
				Maximum = maximum,
				Increment = increment,
				ValueFormat = format
			};
		}

		/// <summary>Creates a slider with a formatted value readout.</summary>
		public static GLSlider Slider(BaseRenderer renderer, double value, double minimum, double maximum, string format = "0.00")
		{
			return new GLSlider(renderer)
			{
				Value = value,
				Minimum = minimum,
				Maximum = maximum,
				ShowValue = true,
				ValueFormat = format
			};
		}

		/// <summary>Creates a dropdown over typed values. Unknown selections fall back to the given value.</summary>
		public static GLBoundDropdown<T> Dropdown<T>(BaseRenderer renderer, IEnumerable<T> values, T selected,
			Func<T, string> format = null, T fallback = default(T))
		{
			var dropdown = new GLBoundDropdown<T>(renderer, values, format);
			int fallbackIndex = dropdown.IndexOf(fallback);
			if (fallbackIndex >= 0) dropdown.SelectedIndex = fallbackIndex;
			dropdown.Value = selected;
			return dropdown;
		}

		/// <summary>Creates a plain dropdown from display strings.</summary>
		public static GLDropdown Dropdown(BaseRenderer renderer, IEnumerable<string> items, int selected)
		{
			var dropdown = new GLDropdown(renderer);
			if (items != null) dropdown.Items.AddRange(items);
			dropdown.SelectedIndex = selected;
			return dropdown;
		}

		/// <summary>Creates a styled button.</summary>
		public static GLButton Button(BaseRenderer renderer, string text, EventHandler onClick)
		{
			var button = new GLButton(renderer) { Text = text };
			button.OnClick += onClick;
			return button;
		}

		/// <summary>Creates a separator line.</summary>
		public static GLDivider Divider(BaseRenderer renderer)
		{
			return new GLDivider(renderer);
		}
	}
}
