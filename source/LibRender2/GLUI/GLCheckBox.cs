using System;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using Key = OpenBveApi.Input.Key;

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

		public Color128 BoxColor
		{
			get => StyleColor(GLStyleKey.CheckBoxBox, () => GLTheme.ControlBackground);
			set => SetStyleColor(GLStyleKey.CheckBoxBox, value);
		}

		public Color128 CheckColor
		{
			get => StyleColor(GLStyleKey.CheckBoxCheck, () => GLTheme.Accent);
			set => SetStyleColor(GLStyleKey.CheckBoxCheck, value);
		}

		public Color128 BorderColor
		{
			get => StyleColor(GLStyleKey.CheckBoxBorder, () => GLTheme.ControlBorder);
			set => SetStyleColor(GLStyleKey.CheckBoxBorder, value);
		}

		public Color128 TextColor
		{
			get => StyleColor(GLStyleKey.CheckBoxText, () => GLTheme.Text);
			set => SetStyleColor(GLStyleKey.CheckBoxText, value);
		}

		/// <summary>Godot CheckBox minimum size: box, gap and label text (same metrics as AutoSize()).</summary>
		public override Vector2 GetMinimumSize()
		{
			if (Renderer == null) return new Vector2(BoxSize + 14f, BoxSize + 8f);
			return new Vector2(BoxSize + 6f + (float)Renderer.Fonts.NormalFont.MeasureString(Text ?? string.Empty).X + 8f, BoxSize + 8f);
		}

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

		/// <summary>Flips Checked and fires OnCheckedChanged (virtual so GLCheckButton can add its toggled signal).</summary>
		public virtual void Toggle()
		{
			Checked = !Checked;
			OnCheckedChanged?.Invoke(this, EventArgs.Empty);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			float x = (float)GlobalLocation.X;
			float y = (float)GlobalLocation.Y + (float)(Size.Y - BoxSize) / 2f;
			Renderer.Rectangle.DrawRounded(null, new Vector2(x, y), new Vector2(BoxSize, BoxSize), 2f, BoxColor);
			Renderer.Rectangle.Draw(null, new Vector2(x, y), new Vector2(BoxSize, 1f), BorderColor);
			if (Checked)
			{
				Renderer.Rectangle.Draw(null, new Vector2(x + 3f, y + 7f), new Vector2(3f, 2f), CheckColor);
				Renderer.Rectangle.Draw(null, new Vector2(x + 5f, y + 9f), new Vector2(3f, 2f), CheckColor);
				Renderer.Rectangle.Draw(null, new Vector2(x + 7f, y + 7f), new Vector2(4f, 2f), CheckColor);
			}
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Text,
				new Vector2(x + BoxSize + 6f, (float)GlobalLocation.Y + 3f), TextAlignment.TopLeft,
				Enabled ? TextColor : StyleColor(GLStyleKey.DimmedText, () => GLTheme.DimmedText));
			DrawFocusRing();
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			FocusedControl = this;
			Toggle();
		}

		public override void KeyDown(OpenBveApi.Input.Key key)
		{
			if (key == Key.Space) Toggle();
		}
	}
}
