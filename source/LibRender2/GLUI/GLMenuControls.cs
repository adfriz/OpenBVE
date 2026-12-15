using System;
using System.Collections.Generic;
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
			var text = new GLLabel(renderer) { Text = label };
			// Keep the measured width so long labels never overflow
			text.Size = new Vector2(Math.Max(GLTextUtils.MeasureWidth(text.Font, label), 24f), GLTheme.RowHeight);
			row.AddChild(text);
			return row;
		}

		/// <summary>Adds a switch to a row and returns it for further customisation</summary>
		public static GLToggle AddToggle(GLHBoxContainer row, BaseRenderer renderer, bool value, EventHandler changed)
		{
			var toggle = GLUI.Toggle(renderer, value);
			toggle.ValueChanged += changed;
			row.AddChild(toggle);
			return toggle;
		}

		/// <summary>Adds a dropdown to a row and returns it for further customisation</summary>
		public static GLDropdown AddDropdown(GLHBoxContainer row, BaseRenderer renderer, IEnumerable<string> items, int selected, EventHandler changed)
		{
			var dropdown = GLUI.Dropdown(renderer, items, selected);
			dropdown.SelectionChanged += changed;
			row.AddChild(dropdown);
			return dropdown;
		}

		/// <summary>Adds a slider to a row and returns it for further customisation</summary>
		public static GLSlider AddSlider(GLHBoxContainer row, BaseRenderer renderer, double minimum, double maximum, double value, EventHandler changed, string format = "0.00")
		{
			var slider = GLUI.Slider(renderer, value, minimum, maximum, format);
			slider.ValueChanged += changed;
			row.AddChild(slider);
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
		/// nested inside collapsible sections and groups. One control width is shared across
		/// the whole tab, so expanding a section never shifts the column.
		/// This is a measuring pass only: it computes the shared control width and expresses
		/// the alignment as custom minimum sizes + an expanding label (Godot's
		/// custom_minimum_size idiom). The row box containers assign the actual rects.
		/// <paramref name="pinRowWidth"/> sets each row's minimum width to the full column;
		/// pass false from a preview host that derives its root size from the content
		/// minimum, so the pinned width cannot lock the root at its previous size (rows in
		/// a stretching container still span the column).
		/// </summary>
		public static void AlignRows(GLContainer container, float innerWidth, float rowHeight, float minLabelWidth = 40f, bool pinRowWidth = true)
		{
			var rows = new List<GLHBoxContainer>();
			var widths = new List<float>();
			CollectRows(container, innerWidth, rows, widths, 0);

			float maxControlWidth = 0f;
			for (int i = 0; i < rows.Count; i++)
			{
				GLHBoxContainer row = rows[i];
				bool hasReset = row.Children.Count >= 3 && row.Children[1] is GLIconButton;
				GLControl control = hasReset ? row.Children[2] : row.Children[1];
				float resetWidth = hasReset ? GLTheme.TargetSize + row.Spacing : 0f;
				float limit = Math.Max(0f, widths[i] - row.Spacing - resetWidth - minLabelWidth);
				float need = Math.Min(control.DesiredWidth, limit);
				if (need > maxControlWidth) maxControlWidth = need;
			}
			for (int i = 0; i < rows.Count; i++)
			{
				GLHBoxContainer row = rows[i];
				bool hasReset = row.Children.Count >= 3 && row.Children[1] is GLIconButton;
				row.CustomMinimumSize = new Vector2(pinRowWidth ? widths[i] : 0f, rowHeight);
				row.SizeFlagsHorizontal = GLSizeFlags.Fill;

				// Label takes whatever width the fixed control column leaves (expanding child).
				GLControl label = row.Children[0];
				label.CustomMinimumSize = new Vector2(0.0, rowHeight);
				label.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
				label.SizeFlagsVertical = GLSizeFlags.Fill;

				if (hasReset)
				{
					GLControl reset = row.Children[1];
					reset.CustomMinimumSize = new Vector2(GLTheme.TargetSize, rowHeight);
					reset.Size = new Vector2(GLTheme.TargetSize, rowHeight);
					AlignControl(row.Children[2], maxControlWidth, rowHeight);
				}
				else
				{
					AlignControl(row.Children[1], maxControlWidth, rowHeight);
				}
			}
		}

		private static void AlignControl(GLControl control, float width, float rowHeight)
		{
			control.CustomMinimumSize = new Vector2(width, rowHeight);
			control.Size = new Vector2(width, rowHeight);
			control.SizeFlagsVertical = GLSizeFlags.Fill;
		}

		private static void CollectRows(GLContainer container, float innerWidth,
			List<GLHBoxContainer> rows, List<float> widths, int startIndex)
		{
			for (int i = startIndex; i < container.Children.Count; i++)
			{
				GLControl child = container.Children[i];
				if (child is GLCollapsibleGroup group)
				{
					CollectRows(group, innerWidth, rows, widths, 1);
				}
				else if (child is GLCollapsibleSection section)
				{
					CollectRows(section, innerWidth, rows, widths, 1);
				}
				else if (child is GLHBoxContainer row && row.Children.Count >= 2)
				{
					rows.Add(row);
					widths.Add(innerWidth);
				}
			}
		}
	}
}
