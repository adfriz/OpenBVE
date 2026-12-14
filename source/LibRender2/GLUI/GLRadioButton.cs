using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using Key = OpenBveApi.Input.Key;

namespace LibRender2.Primitives
{
	/// <summary>A reusable radio button. Buttons with the same GroupName are mutually exclusive.</summary>
	public class GLRadioButton : GLControl
	{
		public float CircleSize = 14f;
		private static readonly List<GLRadioButton> All = new List<GLRadioButton>();

		public string Text = string.Empty;
		public string GroupName = string.Empty;
		public bool Checked;
		public EventHandler OnCheckedChanged;

		public GLRadioButton(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(160, 24);
			All.Add(this);
		}

		/// <summary>Godot RadioButton minimum size: circle, gap and label text.</summary>
		public override Vector2 GetMinimumSize()
		{
			if (Renderer == null) return new Vector2(CircleSize + 14f, CircleSize + 8f);
			return new Vector2(CircleSize + 6f + (float)Renderer.Fonts.NormalFont.MeasureString(Text ?? string.Empty).X + 8f, CircleSize + 8f);
		}

		public void Select()
		{
			if (Checked) return;
			for (int i = 0; i < All.Count; i++)
			{
				GLRadioButton other = All[i];
				if (other == this || other.GroupName != GroupName) continue;
				other.Checked = false;
				other.OnCheckedChanged?.Invoke(other, EventArgs.Empty);
			}
			Checked = true;
			OnCheckedChanged?.Invoke(this, EventArgs.Empty);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			float x = (float)GlobalLocation.X;
			float y = (float)GlobalLocation.Y + (float)(Size.Y - CircleSize) / 2f;
			Renderer.Rectangle.DrawRounded(null, new Vector2(x, y), new Vector2(CircleSize, CircleSize), CircleSize / 2f, GLTheme.ControlBackground);
			Renderer.Rectangle.Draw(null, new Vector2(x, y), new Vector2(CircleSize, 1f), GLTheme.ControlBorder);
			if (Checked)
			{
				Renderer.Rectangle.DrawRounded(null, new Vector2(x + 4f, y + 4f), new Vector2(CircleSize - 8f, CircleSize - 8f), 3f, GLTheme.Accent);
			}
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Text,
				new Vector2(x + CircleSize + 6f, (float)GlobalLocation.Y + 3f), TextAlignment.TopLeft,
				Enabled ? GLTheme.Text : GLTheme.DimmedText);
			DrawFocusRing();
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			FocusedControl = this;
			Select();
		}

		public override void KeyDown(OpenBveApi.Input.Key key)
		{
			if (key == Key.Space) Select();
		}
	}
}
