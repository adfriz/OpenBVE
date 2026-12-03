using System;
using System.Collections.Generic;
using System.Reflection;
using OpenBveApi.Colors;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Shows every field in a <see cref="GLThemePalette"/> as a labelled swatch or numeric
	/// control, and edits the active palette in place so the whole UI restyles immediately.
	/// </summary>
	public class GLPalettePreview : GLScrollContainer
	{
		private readonly Dictionary<string, GLColorSwatch> swatches = new Dictionary<string, GLColorSwatch>();
		private readonly Dictionary<string, GLNumericUpDown> numbers = new Dictionary<string, GLNumericUpDown>();
		private bool suppressRefresh;

		public GLPalettePreview(BaseRenderer renderer) : base(renderer)
		{
			Padding = 6f;
			Spacing = 4f;
			GLTheme.ThemeChanged += OnThemeChanged;
		}

		private void OnThemeChanged(object sender, EventArgs e)
		{
			Refresh(GLTheme.Current);
		}

		/// <summary>Rebuilds the preview for the given palette.</summary>
		public void SetPalette(GLThemePalette palette)
		{
			Children.Clear();
			swatches.Clear();
			numbers.Clear();
			if (palette == null)
			{
				PerformLayout();
				return;
			}

			FieldInfo[] fields = typeof(GLThemePalette).GetFields(BindingFlags.Public | BindingFlags.Instance);
			for (int i = 0; i < fields.Length; i++)
			{
				FieldInfo field = fields[i];
				if (field.Name == "Name") continue;
				string name = field.Name;
				GLHBoxContainer row = GLUI.Row(Renderer, name);
				if (field.FieldType == typeof(Color128))
				{
					var swatch = new GLColorSwatch(Renderer)
					{
						ShowLabel = false,
						Size = new OpenBveApi.Math.Vector2(64f, GLTheme.RowHeight)
					};
					swatch.Color = (Color128)field.GetValue(palette);
					row.Children.Add(swatch);
					swatches.Add(name, swatch);
				}
				else if (field.FieldType == typeof(float))
				{
					float value = (float)field.GetValue(palette);
					var number = GLUI.Number(Renderer, value, 0f, 64f, 0.05f, "0.00");
					number.ValueChanged += (s, e) =>
					{
						if (suppressRefresh) return;
						field.SetValue(GLTheme.Current, number.Value);
						GLTheme.NotifyChanged();
					};
					row.Children.Add(number);
					numbers.Add(name, number);
				}
				Children.Add(row);
			}
			PerformLayout();
		}

		/// <summary>Updates swatch colours and numeric values without rebuilding rows.</summary>
		public void Refresh(GLThemePalette palette)
		{
			if (palette == null) return;
			suppressRefresh = true;
			FieldInfo[] fields = typeof(GLThemePalette).GetFields(BindingFlags.Public | BindingFlags.Instance);
			for (int i = 0; i < fields.Length; i++)
			{
				FieldInfo field = fields[i];
				if (field.FieldType == typeof(Color128))
				{
					GLColorSwatch swatch;
					if (swatches.TryGetValue(field.Name, out swatch))
					{
						swatch.Color = (Color128)field.GetValue(palette);
					}
				}
				else if (field.FieldType == typeof(float))
				{
					GLNumericUpDown number;
					if (numbers.TryGetValue(field.Name, out number))
					{
						number.Value = (float)field.GetValue(palette);
					}
				}
			}
			suppressRefresh = false;
		}
	}
}
