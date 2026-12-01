using OpenBveApi.Math;
using OpenBveApi.Colors;

namespace LibRender2.Primitives
{
	/// <summary>A themed, reusable panel container with optional rounded corners and border.</summary>
	public class GLPanel : GLContainer
	{
		/// <summary>Corner rounding. Zero keeps the classic square panel.</summary>
		public float CornerRadius = 0f;

		/// <summary>Border thickness. Zero disables the border.</summary>
		public float BorderThickness = 0f;

		private Color128? borderColor;
		public Color128 BorderColor { get => borderColor ?? GLTheme.ControlBorder; set => borderColor = value; }

		public GLPanel(BaseRenderer renderer) : base(renderer)
		{
			SetThemeBackground(() => GLTheme.PanelBackground);
			IsVisible = true;
		}

		/// <summary>Draws only the panel background and border, without children.</summary>
		public void DrawBackground()
		{
			if (!IsVisible) return;
			if (CornerRadius > 0f) Renderer.Rectangle.DrawRounded(null, Location, Size, CornerRadius, BackgroundColor);
			else Renderer.Rectangle.Draw(Texture, Location, Size, BackgroundColor);

			if (BorderThickness > 0f)
			{
				Renderer.Rectangle.Draw(null, Location, new Vector2(Size.X, BorderThickness), BorderColor);
				Renderer.Rectangle.Draw(null, new Vector2(Location.X, Location.Y + Size.Y - BorderThickness), new Vector2(Size.X, BorderThickness), BorderColor);
				Renderer.Rectangle.Draw(null, Location, new Vector2(BorderThickness, Size.Y), BorderColor);
				Renderer.Rectangle.Draw(null, new Vector2(Location.X + Size.X - BorderThickness, Location.Y), new Vector2(BorderThickness, Size.Y), BorderColor);
			}
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			DrawBackground();
			base.Draw();
		}
	}
}
