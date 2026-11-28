using System;
using System.Collections.Generic;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>Builds labelled option fields into an existing container.</summary>
	public sealed class GLForm
	{
		private readonly BaseRenderer renderer;
		private readonly GLContainer parent;

		public GLForm(BaseRenderer renderer, GLContainer parent)
		{
			if (renderer == null) throw new ArgumentNullException(nameof(renderer));
			if (parent == null) throw new ArgumentNullException(nameof(parent));
			this.renderer = renderer;
			this.parent = parent;
		}

		private GLHBoxContainer NewRow(string label)
		{
			var row = GLUi.Row(renderer, label);
			parent.Children.Add(row);
			return row;
		}

		public GLBoolField AddBool(string label, bool value)
		{
			var row = NewRow(label);
			var toggle = GLUi.Toggle(renderer, value);
			row.Children.Add(toggle);
			return new GLBoolField(row, toggle);
		}

		public GLIntField AddInt(string label, int value, int minimum, int maximum, string format = "0")
		{
			var row = NewRow(label);
			var number = GLUi.Number(renderer, value, minimum, maximum, 1f, format, true);
			row.Children.Add(number);
			return new GLIntField(row, number);
		}

		public GLFloatField AddFloat(string label, float value, float minimum, float maximum, float increment, string format = "0.00")
		{
			var row = NewRow(label);
			var number = GLUi.Number(renderer, value, minimum, maximum, increment, format);
			row.Children.Add(number);
			return new GLFloatField(row, number);
		}

		public GLEnumField<T> AddEnum<T>(string label, IEnumerable<T> values, Func<T, string> format, T selected, T fallback = default(T))
		{
			var row = NewRow(label);
			var dropdown = GLUi.Dropdown(renderer, values, selected, format, fallback);
			row.Children.Add(dropdown);
			return new GLEnumField<T>(row, dropdown);
		}

		public GLEnumField<T> AddEnum<T>(string label, IEnumerable<T> values, IList<string> labels, T selected, T fallback = default(T))
		{
			var row = NewRow(label);
			var dropdown = GLUi.Dropdown(renderer, values, labels, selected, fallback);
			row.Children.Add(dropdown);
			return new GLEnumField<T>(row, dropdown);
		}

		public GLEnumField<T> AddEnum<T>(string label, IEnumerable<T> values, T selected, T fallback = default(T))
		{
			return AddEnum(label, values, (Func<T, string>)null, selected, fallback);
		}

		public GLSliderField AddSlider(string label, double value, double minimum, double maximum, string format = "0.00")
		{
			var row = NewRow(label);
			var slider = GLUi.Slider(renderer, value, minimum, maximum, format);
			row.Children.Add(slider);
			return new GLSliderField(row, slider);
		}

		public GLScrubField AddScrub(string label, float value, float minimum, float maximum, float increment, string format = "0.00", bool integerOnly = false)
		{
			var row = NewRow(label);
			var scrub = GLUi.Scrub(renderer, value, minimum, maximum, increment, format, integerOnly);
			row.Children.Add(scrub);
			return new GLScrubField(row, scrub);
		}

		public GLDivider AddDivider()
		{
			var divider = GLUi.Divider(renderer);
			parent.Children.Add(divider);
			return divider;
		}

		public GLSectionHeader AddSection(string title)
		{
			var header = GLUi.Section(renderer, title);
			parent.Children.Add(header);
			return header;
		}

		public GLButton AddButton(string text, EventHandler onClick, bool toggleMode = false, bool checkedValue = false)
		{
			var button = GLUi.Button(renderer, text, onClick, toggleMode, checkedValue);
			button.Size = new Vector2(190f, GLTheme.RowHeight + 6f);
			parent.Children.Add(button);
			return button;
		}
	}
}
