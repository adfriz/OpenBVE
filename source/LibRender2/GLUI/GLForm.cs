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
	private GLContainer target;

	public GLForm(BaseRenderer renderer, GLContainer parent)
	{
		if (renderer == null) throw new ArgumentNullException(nameof(renderer));
		if (parent == null) throw new ArgumentNullException(nameof(parent));
		this.renderer = renderer;
		this.parent = parent;
		target = parent;
	}

	/// <summary>Container which receives new fields. Defaults to the original parent.</summary>
	public GLContainer Target
	{
		get => target;
		set => target = value ?? parent;
	}

	/// <summary>Adds a collapsible section and makes it the target for subsequent fields.</summary>
	public GLCollapsibleSection AddCollapsibleSection(string title, bool expanded = true)
	{
		var section = new GLCollapsibleSection(renderer, title)
		{
			Size = new Vector2(300f, GLTheme.RowHeight)
		};
		parent.AddChild(section);
		if (expanded) section.SetCollapsed(false);
		target = section;
		return section;
	}

	/// <summary>Returns field insertion to the form's original parent.</summary>
	public void EndSection() => target = parent;

	private GLHBoxContainer NewRow(string label)
	{
		var row = GLUI.Row(renderer, label);
		target.AddChild(row);
		return row;
	}

		public GLBoolField AddBool(string label, bool value)
		{
			var row = NewRow(label);
			var toggle = GLUI.Toggle(renderer, value);
			row.AddChild(toggle);
			return new GLBoolField(row, toggle);
		}

		public GLIntField AddInt(string label, int value, int minimum, int maximum, string format = "0")
		{
			var row = NewRow(label);
			var number = GLUI.Number(renderer, value, minimum, maximum, 1f, format, true);
			row.AddChild(number);
			return new GLIntField(row, number);
		}

		public GLFloatField AddFloat(string label, float value, float minimum, float maximum, float increment, string format = "0.00")
		{
			var row = NewRow(label);
			var number = GLUI.Number(renderer, value, minimum, maximum, increment, format);
			row.AddChild(number);
			return new GLFloatField(row, number);
		}

		public GLEnumField<T> AddEnum<T>(string label, IEnumerable<T> values, Func<T, string> format, T selected, T fallback = default(T))
		{
			var row = NewRow(label);
			var dropdown = GLUI.Dropdown(renderer, values, selected, format, fallback);
			row.AddChild(dropdown);
			return new GLEnumField<T>(row, dropdown);
		}

		public GLEnumField<T> AddEnum<T>(string label, IEnumerable<T> values, IList<string> labels, T selected, T fallback = default(T))
		{
			var row = NewRow(label);
			var dropdown = GLUI.Dropdown(renderer, values, labels, selected, fallback);
			row.AddChild(dropdown);
			return new GLEnumField<T>(row, dropdown);
		}

		public GLEnumField<T> AddEnum<T>(string label, IEnumerable<T> values, T selected, T fallback = default(T))
		{
			return AddEnum(label, values, (Func<T, string>)null, selected, fallback);
		}

		public GLSliderField AddSlider(string label, double value, double minimum, double maximum, string format = "0.00")
		{
			var row = NewRow(label);
			var slider = GLUI.Slider(renderer, value, minimum, maximum, format);
			row.AddChild(slider);
			return new GLSliderField(row, slider);
		}

		public GLScrubField AddScrub(string label, float value, float minimum, float maximum, float increment, string format = "0.00", bool integerOnly = false)
		{
			var row = NewRow(label);
			var scrub = GLUI.Scrub(renderer, value, minimum, maximum, increment, format, integerOnly);
			row.AddChild(scrub);
			return new GLScrubField(row, scrub);
		}

		public GLDivider AddDivider()
		{
			var divider = GLUI.Divider(renderer);
			parent.AddChild(divider);
			return divider;
		}

		public GLSectionHeader AddSection(string title)
		{
			var header = GLUI.Section(renderer, title);
			parent.AddChild(header);
			return header;
		}

		public GLButton AddButton(string text, EventHandler onClick, bool toggleMode = false, bool checkedValue = false)
		{
			var button = GLUI.Button(renderer, text, onClick, toggleMode, checkedValue);
			button.Size = new Vector2(190f, GLTheme.RowHeight + 6f);
			parent.AddChild(button);
			return button;
		}
	}
}
