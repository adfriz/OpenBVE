using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>A non-interactive group title with a rule to its right, like a Godot section header.</summary>
	public class GLSectionHeader : GLControl
	{
		public string Text = "";
		public Color128 TextColor = GLTheme.Accent;
		public Color128 RuleColor = GLTheme.WithAlpha(GLTheme.Icon, 0.25f);

		public GLSectionHeader(BaseRenderer renderer, string text) : base(renderer)
		{
			IsVisible = true;
			Text = text;
			Size = new Vector2(300f, GLTheme.RowHeight);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Text,
				new Vector2(Location.X, Location.Y + 2f), TextAlignment.TopLeft, TextColor);
			float labelWidth = GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, Text);
			double lineY = Location.Y + Size.Y * 0.5;
			Renderer.Rectangle.Draw(null, new Vector2(Location.X + labelWidth + 10f, lineY),
				new Vector2(System.Math.Max(0f, Size.X - labelWidth - 10f), 1f), RuleColor);
		}

		public override bool HitTest(int x, int y)
		{
			return false;
		}
	}
}
