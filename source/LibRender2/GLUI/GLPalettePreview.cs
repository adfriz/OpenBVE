using System.Collections.Generic;
using System.Reflection;
using OpenBveApi.Colors;

namespace LibRender2.Primitives
{
	/// <summary>Shows every colour in a <see cref="GLThemePalette"/> as a labelled swatch.</summary>
	public class GLPalettePreview : GLScrollContainer
	{
		private readonly Dictionary<string, GLColorSwatch> swatches = new Dictionary<string, GLColorSwatch>();

		public GLPalettePreview(BaseRenderer renderer) : base(renderer)
		{
			Padding = 6f;
			Spacing = 4f;
		}

		/// <summary>Rebuilds the preview for the given palette.</summary>
		public void SetPalette(GLThemePalette palette)
		{
			Children.Clear();
			swatches.Clear();
			if (palette == null)
			{
				PerformLayout();
				return;
			}

			FieldInfo[] fields = typeof(GLThemePalette).GetFields(BindingFlags.Public | BindingFlags.Instance);
			for (int i = 0; i < fields.Length; i++)
			{
				if (fields[i].FieldType != typeof(Color128)) continue;
				string name = fields[i].Name;
				GLHBoxContainer row = GLUI.Row(Renderer, name);
				var swatch = new GLColorSwatch(Renderer)
				{
					ShowLabel = false,
					Size = new OpenBveApi.Math.Vector2(64f, GLTheme.RowHeight)
				};
				row.Children.Add(swatch);
				Children.Add(row);
				swatches.Add(name, swatch);
			}
			PerformLayout();
		}

		/// <summary>Updates swatch colours without rebuilding rows.</summary>
		public void Refresh(GLThemePalette palette)
		{
			if (palette == null) return;
			FieldInfo[] fields = typeof(GLThemePalette).GetFields(BindingFlags.Public | BindingFlags.Instance);
			for (int i = 0; i < fields.Length; i++)
			{
				if (fields[i].FieldType != typeof(Color128)) continue;
				GLColorSwatch swatch;
				if (swatches.TryGetValue(fields[i].Name, out swatch))
				{
					swatch.Color = (Color128)fields[i].GetValue(palette);
				}
			}
		}
	}
}
