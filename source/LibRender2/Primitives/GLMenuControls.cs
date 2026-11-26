using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using LibRender2.PostProcessing;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Small factory helpers for options rows. Used by the Post FX tab, but public so other
	/// tabs, menus and host applications can build the same looking controls without copying
	/// the label/spacing/format boilerplate.
	/// </summary>
	public static class GLMenuControls
	{
		/// <summary>Creates a labelled row with a transparent label and a stable height</summary>
		public static GLHBoxContainer CreateRow(BaseRenderer renderer, string label, float spacing = 12f)
		{
			var row = new GLHBoxContainer(renderer) { Spacing = spacing, DrawBackground = true };
			row.Size = new Vector2(300f, GLTheme.RowHeight);
			var text = new Label(renderer, label) { BackgroundColor = new Color128(0f, 0f, 0f, 0f) };
			// Keep the measured width so long labels never overflow
			text.Size = new Vector2(Math.Max(text.Size.X, 24f), GLTheme.RowHeight);
			row.Children.Add(text);
			return row;
		}

		/// <summary>Adds a switch to a row and returns it for further customisation</summary>
		public static GLToggle AddToggle(GLHBoxContainer row, BaseRenderer renderer, bool value, EventHandler changed)
		{
			var toggle = new GLToggle(renderer) { Checked = value, Text = "" };
			toggle.ValueChanged += changed;
			row.Children.Add(toggle);
			return toggle;
		}

		/// <summary>Adds a dropdown to a row and returns it for further customisation</summary>
		public static GLDropdown AddDropdown(GLHBoxContainer row, BaseRenderer renderer, IEnumerable<string> items, int selected, EventHandler changed)
		{
			var dropdown = new GLDropdown(renderer);
			if (items != null) dropdown.Items.AddRange(items);
			dropdown.SelectedIndex = selected;
			dropdown.SelectionChanged += changed;
			row.Children.Add(dropdown);
			return dropdown;
		}

		/// <summary>Adds a slider to a row and returns it for further customisation</summary>
		public static GLSlider AddSlider(GLHBoxContainer row, BaseRenderer renderer, double minimum, double maximum, double value, EventHandler changed, string format = "0.00")
		{
			var slider = new GLSlider(renderer)
			{
				Minimum = minimum,
				Maximum = maximum,
				Value = value,
				ShowValue = true,
				ValueFormat = format
			};
			slider.ValueChanged += changed;
			row.Children.Add(slider);
			return slider;
		}

		/// <summary>
		/// Builds one row for a post-processing tuning: switch, dropdown or slider depending on
		/// the tuning's type. The row writes straight back into the tuning when edited.
		/// </summary>
		public static GLHBoxContainer CreateTuningRow(BaseRenderer renderer, PostProcessTuning tuning, Action onChanged = null)
		{
			GLHBoxContainer row = CreateRow(renderer, tuning.Name);
			if (tuning.IsBoolean)
			{
				AddToggle(row, renderer, tuning.Get() > 0.5f, (s, e) =>
				{
					var toggle = (GLToggle)s;
					tuning.Set(toggle.Checked ? 1.0f : 0.0f);
					onChanged?.Invoke();
				});
			}
			else if (tuning.Options != null)
			{
				int selected = Math.Min(tuning.Options.Length - 1, Math.Max(0, (int)tuning.Get()));
				AddDropdown(row, renderer, tuning.Options, selected, (s, e) =>
				{
					tuning.Set(((GLDropdown)s).SelectedIndex);
					onChanged?.Invoke();
				});
			}
			else
			{
				string format = tuning.Max - tuning.Min < 1.0f ? "0.000" : "0.00";
				AddSlider(row, renderer, tuning.Min, tuning.Max, tuning.Get(), (s, e) =>
				{
					tuning.Set((float)((GLSlider)s).Value);
					onChanged?.Invoke();
				}, format);
			}
			return row;
		}

		/// <summary>
		/// Gives every row in a container the same label and control column, including rows
		/// nested inside collapsible groups. Applied to option tabs and to each group's details.
		/// </summary>
		public static void AlignRows(GLContainer container, float innerWidth, float rowHeight, float minLabelWidth = 40f)
		{
			float maxControlWidth = 0f;
			foreach (GLControl child in container.Children)
			{
				if (child is GLHBoxContainer row && row.Children.Count >= 2)
				{
					float need = Math.Min(row.Children[1].DesiredWidth, Math.Max(0f, innerWidth - row.Spacing - minLabelWidth));
					if (need > maxControlWidth) maxControlWidth = need;
				}
			}
			foreach (GLControl child in container.Children)
			{
				if (child is GLHBoxContainer row)
				{
					row.Size = new Vector2(innerWidth, rowHeight);
					if (row.Children.Count >= 2)
					{
						float labelWidth = Math.Max(0f, innerWidth - row.Spacing - maxControlWidth);
						row.Children[0].Size = new Vector2(labelWidth, rowHeight);
						row.Children[1].Size = new Vector2(maxControlWidth, rowHeight);
					}
				}
				else if (child is GLCollapsibleGroup group)
				{
					// Detail rows inside a group are inset, so they get a slightly narrower column.
					AlignRows(group, innerWidth - 8f, rowHeight, minLabelWidth);
				}
			}
		}
	}
}
