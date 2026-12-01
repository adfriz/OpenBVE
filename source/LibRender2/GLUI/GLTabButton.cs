using System;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A reusable tab control. Unlike a toggle button, a tab is always in exactly one of two
	/// states: selected or not. Clicking an already selected tab keeps it selected.
	/// </summary>
	public class GLTabButton : GLControl
	{
		public string Text = "";
		public bool Selected = false;

		public float CornerRadius = 3f;
		public float BackgroundAlpha = 0.55f;
		public float TextPadding = 4f;
		public bool TruncateText = true;

		private Color128? unselectedColor;
		public Color128 UnselectedColor { get => unselectedColor ?? GLTheme.ControlBackground; set => unselectedColor = value; }
		private Color128? selectedColor;
		public Color128 SelectedColor { get => selectedColor ?? GLTheme.ControlHover; set => selectedColor = value; }
		private Color128? hoverColor;
		public Color128 HoverColor { get => hoverColor ?? GLTheme.AccentHover; set => hoverColor = value; }
		private Color128? underlineColor;
		public Color128 UnderlineColor { get => underlineColor ?? GLTheme.Accent; set => underlineColor = value; }
		private Color128? textColor;
		public Color128 TextColor { get => textColor ?? GLTheme.Text; set => textColor = value; }

		public GLTabButton(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(80, 24);
		}

		public override void Draw()
		{
			if (!IsVisible) return;

			Color128 background = UnselectedColor;
			if (Selected) background = SelectedColor;
			else if (CurrentlySelected) background = HoverColor;
			if (background.A > 0.001f)
			{
				background = GLTheme.WithAlpha(background, background.A * System.Math.Max(0f, BackgroundAlpha));
				Renderer.Rectangle.DrawRounded(null, Location, Size, CornerRadius, background);
			}
			if (Selected)
			{
				Renderer.Rectangle.Draw(null,
					new Vector2(Location.X, Location.Y + Size.Y - 3f),
					new Vector2(Size.X, 3f), UnderlineColor);
			}

			string label = TruncateText
				? GLTextUtils.Truncate(Renderer.Fonts.NormalFont, Text, (float)System.Math.Max(0.0, Size.X - TextPadding * 2f))
				: Text;
			Vector2 textSize = Renderer.Fonts.NormalFont.MeasureString(label);
			Vector2 textPos = new Vector2(Location.X + (Size.X - textSize.X) / 2.0, Location.Y + (Size.Y - textSize.Y) / 2.0);
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, label, textPos, TextAlignment.TopLeft, TextColor);
		}

		public override void MouseMove(int x, int y)
		{
			if (!IsVisible) return;
			CurrentlySelected = Enabled && x >= Location.X && x <= Location.X + Size.X && y >= Location.Y && y <= Location.Y + Size.Y;
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			if (x >= Location.X && x <= Location.X + Size.X && y >= Location.Y && y <= Location.Y + Size.Y)
			{
				IsPressed = true;
			}
		}

		public override void MouseUp(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			bool inside = IsPressed && x >= Location.X && x <= Location.X + Size.X && y >= Location.Y && y <= Location.Y + Size.Y;
			IsPressed = false;
			if (inside) Activate();
		}

		private void Activate()
		{
			if (!Enabled) return;
			Selected = true;
			OnClick?.Invoke(this, EventArgs.Empty);
		}

		public override void OnActivate()
		{
			Activate();
		}
	}
}
