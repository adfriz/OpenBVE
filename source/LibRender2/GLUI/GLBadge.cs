using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>A small pill-shaped label for statuses and tags.</summary>
	public class GLBadge : GLControl
	{
		public string Text = string.Empty;
		public float Padding = 6f;

		public Color128 BadgeColor
		{
			get => StyleColor(GLStyleKey.Badge, () => GLTheme.Accent);
			set => SetStyleColor(GLStyleKey.Badge, value);
		}

		public GLBadge(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(80, 20);
		}

		public void AutoSize()
		{
			float width = GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, Text ?? string.Empty) + Padding * 2f;
			Size = new Vector2(width, Renderer.Fonts.NormalFont.FontSize + Padding);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Renderer.Rectangle.DrawRounded(null, GlobalLocation, Size, (float)(Size.Y / 2.0), BadgeColor);
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Text,
				new Vector2(GlobalLocation.X + Padding, GlobalLocation.Y + (float)(Size.Y - Renderer.Fonts.NormalFont.FontSize) / 2f),
				TextAlignment.TopLeft, StyleColor(GLStyleKey.Text, () => GLTheme.Text));
			DrawFocusRing();
		}
	}
}
