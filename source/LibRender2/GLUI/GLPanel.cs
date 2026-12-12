using OpenBveApi.Colors;

namespace LibRender2.Primitives
{
	/// <summary>A themed, reusable panel container with optional rounded corners and border.</summary>
	public class GLPanel : GLContainer
	{
		private float? cornerRadius;
		/// <summary>Corner rounding from the theme ("corner_radius" constant, else palette PanelRadius) unless set explicitly. Zero keeps the classic square panel.</summary>
		public float CornerRadius {
			get => cornerRadius ?? GetThemeCornerRadius();
			set => cornerRadius = value;
		}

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
			SetThemeBackground(() => StyleColor(GLStyleKey.PanelBackground, () => GLTheme.PanelBackground));
			IsVisible = true;
		}

		/// <summary>Draws only the panel background and border, without children.</summary>
		public virtual void DrawBackground()
		{
			if (!IsVisible) return;
			GLPanelPainter.Draw(Renderer, Texture, GlobalLocation, Size, BackgroundColor, BorderColor,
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
