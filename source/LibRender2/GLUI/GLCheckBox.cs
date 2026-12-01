using System;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenTK.Input;

namespace LibRender2.Primitives
{
	/// <summary>A reusable checkbox with a label.</summary>
	public class GLCheckBox : GLControl
	{
		/// <summary>Size of the check box. Change freely; text follows automatically.</summary>
		public float BoxSize = 14f;

		public string Text = string.Empty;
		public bool Checked;
		public EventHandler OnCheckedChanged;

		private Color128? boxColor;
		private Color128? checkColor;
		private Color128? borderColor;
		private Color128? textColor;

		public Color128 BoxColor { get => boxColor ?? GLTheme.ControlBackground; set => boxColor = value; }
		public Color128 CheckColor { get => checkColor ?? GLTheme.Accent; set => checkColor = value; }
		public Color128 BorderColor { get => borderColor ?? GLTheme.ControlBorder; set => borderColor = value; }
		public Color128 TextColor { get => textColor ?? GLTheme.Text; set => textColor = value; }

		/// <summary>Sets a width that fits the label without clipping.</summary>
		public void AutoSize()
		{
			Size = new Vector2(BoxSize + 6f + Renderer.Fonts.NormalFont.MeasureString(Text ?? string.Empty).X + 8f, BoxSize + 8f);
		}

		public GLCheckBox(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(160, 24);
		}

		public void Toggle()
		{
			Checked = !Checked;
			OnCheckedChanged?.Invoke(this, EventArgs.Empty);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			float x = (float)Location.X;
			float y = (float)Location.Y + (float)(Size.Y - BoxSize) / 2f;
			Renderer.Rectangle.DrawRounded(null, new Vector2(x, y), new Vector2(BoxSize, BoxSize), 2f, BoxColor);
			Renderer.Rectangle.Draw(null, new Vector2(x, y), new Vector2(BoxSize, 1f), BorderColor);
			if (Checked)
			{
				Renderer.Rectangle.Draw(null, new Vector2(x + 3f, y + 7f), new Vector2(3f, 2f), CheckColor);
				Renderer.Rectangle.Draw(null, new Vector2(x + 5f, y + 9f), new Vector2(3f, 2f), CheckColor);
				Renderer.Rectangle.Draw(null, new Vector2(x + 7f, y + 7f), new Vector2(4f, 2f), CheckColor);
			}
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Text,
				new Vector2(x + BoxSize + 6f, (float)Location.Y + 3f), TextAlignment.TopLeft,
				Enabled ? TextColor : GLTheme.DimmedText);
			DrawFocusRing();
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			FocusedControl = this;
			Toggle();
		}

		public override void KeyDown(Key key)
		{
			if (key == Key.Space) Toggle();
		}
	}
}
