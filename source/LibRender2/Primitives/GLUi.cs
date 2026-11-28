using System;
using System.Collections.Generic;

namespace LibRender2.Primitives
{
	/// <summary>One-line constructors for GL controls, with theme defaults applied.</summary>
	public static class GLUi
	{
		public static GLHBoxContainer Row(BaseRenderer renderer, string label, float spacing = 12f)
			=> GLMenuControls.CreateRow(renderer, label, spacing);

		public static GLLabel Label(BaseRenderer renderer, string text)
		{
			var label = new GLLabel(renderer) { Text = text };
			label.AutoSize();
			return label;
		}

		public static GLToggle Toggle(BaseRenderer renderer, bool value)
			=> new GLToggle(renderer) { Checked = value, Text = "" };

		public static GLNumericUpDown Number(BaseRenderer renderer, float value, float minimum, float maximum, float increment, string format = "0.##", bool integerOnly = false)
			=> new GLNumericUpDown(renderer)
			{
				Value = value,
				Minimum = minimum,
				Maximum = maximum,
				Increment = increment,
				ValueFormat = format,
				IntegerOnly = integerOnly
			};

		public static GLSlider Slider(BaseRenderer renderer, double value, double minimum, double maximum, string format = "0.00")
			=> new GLSlider(renderer)
			{
				Value = value,
				Minimum = minimum,
				Maximum = maximum,
				ShowValue = true,
				ValueFormat = format
			};

		public static GLScrubControl Scrub(BaseRenderer renderer, float value, float minimum, float maximum, float increment, string format = "0.00", bool integerOnly = false)
			=> new GLScrubControl(renderer)
			{
				Value = value,
				Minimum = minimum,
				Maximum = maximum,
				Increment = increment,
				ValueFormat = format,
				IntegerOnly = integerOnly
			};

		/// <summary>Unknown selections fall back to the given value.</summary>
		public static GLBoundDropdown<T> Dropdown<T>(BaseRenderer renderer, IEnumerable<T> values, T selected,
			Func<T, string> format = null, T fallback = default(T))
		{
			var dropdown = new GLBoundDropdown<T>(renderer, values, format);
			int fallbackIndex = dropdown.IndexOf(fallback);
			if (fallbackIndex >= 0) dropdown.SelectedIndex = fallbackIndex;
			dropdown.Value = selected;
			return dropdown;
		}

		/// <summary>Pairs values with display labels instead of formatting each value in a switch.</summary>
		public static GLBoundDropdown<T> Dropdown<T>(BaseRenderer renderer, IEnumerable<T> values, IList<string> labels,
			T selected, T fallback = default(T))
		{
			var items = new List<T>(values);
			var names = new Dictionary<T, string>();
			for (int i = 0; i < items.Count && i < labels.Count; i++)
			{
				names[items[i]] = labels[i];
			}
			return Dropdown(renderer, items, selected, v => names.TryGetValue(v, out string text) ? text : v.ToString(), fallback);
		}

		public static GLDropdown Dropdown(BaseRenderer renderer, IEnumerable<string> items, int selected)
		{
			var dropdown = new GLDropdown(renderer);
			if (items != null) dropdown.Items.AddRange(items);
			dropdown.SelectedIndex = selected;
			return dropdown;
		}

		public static GLButton Button(BaseRenderer renderer, string text, EventHandler onClick, bool toggleMode = false, bool checkedValue = false)
		{
			var button = new GLButton(renderer) { Text = text, ToggleMode = toggleMode, Checked = checkedValue };
			button.OnClick += onClick;
			return button;
		}

		public static GLDivider Divider(BaseRenderer renderer) => new GLDivider(renderer);

		public static GLSectionHeader Section(BaseRenderer renderer, string text) => new GLSectionHeader(renderer, text);
	}
}
