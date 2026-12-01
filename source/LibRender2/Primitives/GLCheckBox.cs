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
		private const float BoxSize = 14f;

		public string Text = string.Empty;
		public bool Checked;
		public EventHandler OnCheckedChanged;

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
			Renderer.Rectangle.DrawRounded(null, new Vector2(x, y), new Vector2(BoxSize, BoxSize), 2f, GLTheme.ControlBackground);
			Renderer.Rectangle.Draw(null, new Vector2(x, y), new Vector2(BoxSize, 1f), GLTheme.ControlBorder);
			if (Checked)
			{
				Renderer.Rectangle.Draw(null, new Vector2(x + 3f, y + 7f), new Vector2(3f, 2f), GLTheme.Accent);
				Renderer.Rectangle.Draw(null, new Vector2(x + 5f, y + 9f), new Vector2(3f, 2f), GLTheme.Accent);
				Renderer.Rectangle.Draw(null, new Vector2(x + 7f, y + 7f), new Vector2(4f, 2f), GLTheme.Accent);
			}
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Text,
				new Vector2(x + BoxSize + 6f, (float)Location.Y + 3f), TextAlignment.TopLeft,
				Enabled ? Color128.White : GLTheme.DimmedText);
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
