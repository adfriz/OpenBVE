using System;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>A small colour preview with an optional label, useful for theme editors.</summary>
	public class GLColorSwatch : GLControl
	{
		public Color128 Color;
		public string Label = string.Empty;
		public bool ShowLabel = true;
		public float SwatchWidth = 48f;

		public GLColorSwatch(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(160, GLTheme.RowHeight);
		}

		private string Truncate(string text, float maxWidth)
		{
			if (string.IsNullOrEmpty(text)) return string.Empty;
			if (GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, text) <= maxWidth) return text;
			string result = text;
			while (result.Length > 1 && GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, result + "...") > maxWidth)
			{
				result = result.Substring(0, result.Length - 1);
			}
			return result + "...";
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			float width = System.Math.Min(SwatchWidth, (float)Size.X);
			Renderer.Rectangle.DrawRounded(null, GlobalLocation, new Vector2(width, (float)Size.Y), 3f, Color);
			Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(width, 1f), StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder));
			if (ShowLabel && width + 8f < Size.X && !string.IsNullOrEmpty(Label))
			{
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Truncate(Label, (float)(Size.X - width - 8f)),
					new Vector2(GlobalLocation.X + width + 8f, GlobalLocation.Y + 4f), TextAlignment.TopLeft, StyleColor(GLStyleKey.Text, () => GLTheme.Text));
			}
			if (CurrentlySelected) DrawFocusRing();
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			FocusedControl = this;
			OnClick?.Invoke(this, EventArgs.Empty);
		}
	}
}
