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

		/// <summary>Draws the themed soft shadow behind the panel.</summary>
		public bool DropShadow = false;

		public Color128 BorderColor
		{
			get => StyleColor(GLStyleKey.PanelBorder, () => GLTheme.ControlBorder);
			set => SetStyleColor(GLStyleKey.PanelBorder, value);
		}

		public GLPanel(BaseRenderer renderer) : base(renderer)
		{
			SetThemeBackground(() => GLTheme.PanelBackground);
			IsVisible = true;
		}

		/// <summary>Draws only the panel background and border, without children.</summary>
		public void DrawBackground()
		{
			if (!IsVisible) return;
			GLPanelPainter.Draw(Renderer, Texture, Location, Size, BackgroundColor, BorderColor,
				CornerRadius, BorderThickness, DropShadow ? 1f : 0f);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			DrawBackground();
			base.Draw();
		}
	}
}
