using System;
using System.Collections.Generic;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Builds labelled option fields into an existing GL container. Modelled on Godot's
	/// inspector: each Add call returns a typed field with a Changed signal, so callers do
	/// not have to create rows, wire events or convert widget values themselves.
	/// </summary>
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
			GLHBoxContainer row = GLUi.Row(renderer, label);
			parent.Children.Add(row);
			return row;
		}

		/// <summary>Adds an on/off field.</summary>
		public GLBoolField AddBool(string label, bool value)
		{
			GLHBoxContainer row = NewRow(label);
			GLToggle toggle = GLUi.Toggle(renderer, value);
			row.Children.Add(toggle);
			return new GLBoolField(row, toggle);
		}

		/// <summary>Adds an integer field.</summary>
		public GLIntField AddInt(string label, int value, int minimum, int maximum, string format = "0")
		{
			GLHBoxContainer row = NewRow(label);
			GLNumericUpDown number = GLUi.Number(renderer, value, minimum, maximum, 1f, format);
			row.Children.Add(number);
			return new GLIntField(row, number);
		}

		/// <summary>Adds a floating point field.</summary>
		public GLFloatField AddFloat(string label, float value, float minimum, float maximum, float increment, string format = "0.00")
		{
			GLHBoxContainer row = NewRow(label);
			GLNumericUpDown number = GLUi.Number(renderer, value, minimum, maximum, increment, format);
			row.Children.Add(number);
			return new GLFloatField(row, number);
		}

		/// <summary>Adds a dropdown over typed values.</summary>
		public GLEnumField<T> AddEnum<T>(string label, IEnumerable<T> values, Func<T, string> format, T selected, T fallback = default(T))
		{
			GLHBoxContainer row = NewRow(label);
			GLBoundDropdown<T> dropdown = GLUi.Dropdown(renderer, values, selected, format, fallback);
			row.Children.Add(dropdown);
			return new GLEnumField<T>(row, dropdown);
		}

		/// <summary>Adds a dropdown over typed values using their default text.</summary>
		public GLEnumField<T> AddEnum<T>(string label, IEnumerable<T> values, T selected, T fallback = default(T))
		{
			return AddEnum(label, values, null, selected, fallback);
		}

		/// <summary>Adds a slider field.</summary>
		public GLSliderField AddSlider(string label, double value, double minimum, double maximum, string format = "0.00")
		{
			GLHBoxContainer row = NewRow(label);
			GLSlider slider = GLUi.Slider(renderer, value, minimum, maximum, format);
			row.Children.Add(slider);
			return new GLSliderField(row, slider);
		}

		/// <summary>Adds a separator between groups of fields.</summary>
		public GLDivider AddDivider()
		{
			GLDivider divider = GLUi.Divider(renderer);
			parent.Children.Add(divider);
			return divider;
		}

		/// <summary>Adds a button spanning the control column.</summary>
		public GLButton AddButton(string text, EventHandler onClick)
		{
			GLButton button = GLUi.Button(renderer, text, onClick);
			button.Size = new OpenBveApi.Math.Vector2(190f, GLTheme.RowHeight + 6f);
			parent.Children.Add(button);
			return button;
		}
	}
}
