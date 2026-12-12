using System;
using System.Collections.Generic;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>A clickable path trail, useful above directory or theme pages.</summary>
	public class GLBreadcrumb : GLControl
	{
		private readonly List<string> segments = new List<string>();
		private readonly List<float> offsets = new List<float>();

		/// <summary>Raised with the zero-based index of the clicked segment.</summary>
		public EventHandler<int> SegmentClicked;

		public string Separator = " > ";

		public GLBreadcrumb(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(320, GLTheme.RowHeight);
		}

		public IList<string> Segments => segments;

		public void SetPath(string path)
		{
			segments.Clear();
			if (!string.IsNullOrEmpty(path))
			{
				string[] parts = path.Replace('/', '\\').Split('\\');
				for (int i = 0; i < parts.Length; i++)
				{
					if (!string.IsNullOrEmpty(parts[i])) segments.Add(parts[i]);
				}
			}
		}

		private void Measure()
		{
			offsets.Clear();
			float x = 0f;
			for (int i = 0; i < segments.Count; i++)
			{
				offsets.Add(x);
				x += GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, segments[i]);
				x += GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, Separator);
			}
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Measure();
			float x = (float)GlobalLocation.X + 4f;
			float y = (float)GlobalLocation.Y + 4f;
			for (int i = 0; i < segments.Count; i++)
			{
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, segments[i], new Vector2(x, y),
					TextAlignment.TopLeft, i == segments.Count - 1 ? StyleColor(GLStyleKey.Text, () => GLTheme.Text) : StyleColor(GLStyleKey.Accent, () => GLTheme.Accent));
				x += GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, segments[i]);
				if (i < segments.Count - 1)
				{
					Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Separator, new Vector2(x, y),
						TextAlignment.TopLeft, StyleColor(GLStyleKey.DimmedText, () => GLTheme.DimmedText));
					x += GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, Separator);
				}
			}
			DrawFocusRing();
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			Measure();
			float local = (float)(x - GlobalLocation.X - 4f);
			for (int i = 0; i < segments.Count; i++)
			{
				float width = GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, segments[i]);
				if (local >= offsets[i] && local <= offsets[i] + width)
				{
					FocusedControl = this;
					SegmentClicked?.Invoke(this, i);
					return;
				}
			}
		}
	}
}
