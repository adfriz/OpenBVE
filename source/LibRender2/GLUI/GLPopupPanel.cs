using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Godot-style PopupPanel: a hidden panel that can be shown at a position or centred,
	/// with outside-click handling supplied by the host. Children are laid out normally.
	/// </summary>
	public class GLPopupPanel : GLContainer
	{
		public float CornerRadius = 6f;
		public float BorderThickness = 1f;
		public EventHandler Closed;

		public Color128 BorderColor
		{
			get => StyleColor(GLStyleKey.PopupBorder, () => GLTheme.ControlBorder);
			set => SetStyleColor(GLStyleKey.PopupBorder, value);
		}

		public GLPopupPanel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;
			ClipChildren = true;
			SetThemeBackground(() => GLTheme.PanelBackground);
			Size = new Vector2(240f, 160f);
		}

		public void Show(int x, int y)
		{
			Location = new Vector2(x, y);
			IsVisible = true;
			PerformLayout();
		}

		public void Show(int x, int y, float width, float height)
		{
			Size = new Vector2(width, height);
			Show(x, y);
		}

		public void ShowCentered()
		{
			double x = (Renderer.Screen.Width - Size.X) * 0.5;
			double y = (Renderer.Screen.Height - Size.Y) * 0.5;
			Show((int)x, (int)y);
		}

		public void Hide()
		{
			if (!IsVisible) return;
			IsVisible = false;
			Closed?.Invoke(this, EventArgs.Empty);
		}

		/// <summary>Hides the popup when a click lands outside it. Returns true when handled.</summary>
		public bool HandleOutsideClick(int x, int y)
		{
			if (!IsVisible) return false;
			if (x >= Location.X && x <= Location.X + Size.X && y >= Location.Y && y <= Location.Y + Size.Y) return false;
			Hide();
			return true;
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			PerformLayout();
			if (CornerRadius > 0f || BorderThickness > 0f)
			{
				Renderer.Rectangle.DrawStyled(Texture, Location, Size, CornerRadius, BackgroundColor,
					GLTheme.PanelGradient, new Vector2(0f, GLTheme.GradientStrength), BorderColor, BorderThickness);
			}
			else
			{
				Renderer.Rectangle.Draw(null, Location, Size, BackgroundColor);
			}
			base.Draw();
		}
	}
}
