using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>A primary action button with a small dropdown for secondary actions.</summary>
	public class GLSplitButton : GLContainer
	{
		public float ArrowWidth = 24f;

		private readonly GLButton main;
		private readonly GLButton arrow;
		private readonly GLContextMenu menu;

		public string Text
		{
			get => main.Text;
			set => main.Text = value;
		}

		public new EventHandler OnClick
		{
			get => main.OnClick;
			set => main.OnClick = value;
		}

		public GLContextMenu Menu => menu;

		public GLSplitButton(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(160, 30);
			main = new GLButton(renderer);
			arrow = new GLButton(renderer) { Text = "v", Flat = true };
			menu = new GLContextMenu(renderer);
			arrow.OnClick += (sender, e) => menu.Show((int)(Location.X + Size.X - ArrowWidth), (int)(Location.Y + Size.Y));
			Children.Add(main);
			Children.Add(arrow);
			Children.Add(menu);
		}

		public override void PerformLayout()
		{
			main.Location = Location;
			main.Size = new Vector2((float)System.Math.Max(0.0, Size.X - ArrowWidth), (float)Size.Y);
			arrow.Location = new Vector2((float)(Location.X + Size.X - ArrowWidth), (float)Location.Y);
			arrow.Size = new Vector2(ArrowWidth, (float)Size.Y);
			base.PerformLayout();
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			PerformLayout();
			base.Draw();
			DrawFocusRing();
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			if (menu.HitTest(x, y) || main.HitTest(x, y) || arrow.HitTest(x, y))
			{
				base.MouseDown(x, y);
				return;
			}
			menu.Hide();
		}
	}
}
