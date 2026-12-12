using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>A small reusable tooltip bubble. The caller controls when it is shown.</summary>
	public class GLTooltip : GLControl
	{
		/// <summary>Padding between the text and the bubble edge.</summary>
		public float Padding = 8f;

		public string Text = string.Empty;

		public GLTooltip(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;
			SetThemeBackground(() => StyleColor(GLStyleKey.PanelBackground, () => GLTheme.PanelBackground));
		}

		/// <summary>Shows the tooltip just below and to the right of the given screen point.</summary>
		public void Show(string text, int x, int y)
		{
			Text = text ?? string.Empty;
			GlobalPosition = new Vector2(x + 12, y + 12);
			IsVisible = true;
		}

		public void Hide()
		{
			IsVisible = false;
		}

		public override void Draw()
		{
			if (!IsVisible || string.IsNullOrEmpty(Text)) return;
			float width = GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, Text) + Padding * 2f;
			float height = Renderer.Fonts.NormalFont.FontSize + Padding * 2f;
			Renderer.Rectangle.DrawRounded(null, GlobalLocation, new Vector2(width, height), 4f, BackgroundColor);
			Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(width, 1f), StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder));
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Text,
				new Vector2(GlobalLocation.X + Padding, GlobalLocation.Y + Padding), TextAlignment.TopLeft, StyleColor(GLStyleKey.Text, () => GLTheme.Text));
		}
	}
}
