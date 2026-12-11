using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A primary action button with a small dropdown for secondary actions.
	/// Composite leaf: an HBox of the expanding main button and the fixed-width
	/// arrow button. The context menu is a popup (not a box child): it is drawn
	/// and routed directly, like a dropdown overlay.
	/// </summary>
	public class GLSplitButton : GLHBoxContainer
	{
		private float arrowWidth = 24f;
		/// <summary>Width of the arrow button.</summary>
		public float ArrowWidth
		{
			get => arrowWidth;
			set
			{
				if (arrowWidth == value) return;
				arrowWidth = value;
				arrow.CustomMinimumSize = new Vector2(value, 0.0);
				arrow.Size = new Vector2(value, arrow.Size.Y);
				QueueSort();
			}
		}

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
			Spacing = 0f;
			Size = new Vector2(160, 30);
			main = new GLButton(renderer);
			main.SizeFlagsVertical = GLSizeFlags.Fill;
			GLUI.ExpandHorizontal(main);
			main.MinSize = new Vector2(0.0, 0.0);
			AddChild(main);
			arrow = new GLButton(renderer) { Text = "v", Flat = true, Size = new Vector2(arrowWidth, 30), CustomMinimumSize = new Vector2(arrowWidth, 0.0) };
			arrow.SizeFlagsVertical = GLSizeFlags.Fill;
			arrow.OnClick += (sender, e) => menu.Show((int)(GlobalLocation.X + Size.X - ArrowWidth), (int)(GlobalLocation.Y + Size.Y));
			AddChild(arrow);
			menu = new GLContextMenu(renderer);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			base.Draw();
			if (menu.IsVisible) menu.Draw();
			DrawFocusRing();
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			if (menu.IsVisible)
			{
				if (menu.HitTest(x, y))
				{
					menu.MouseDown(x, y);
					return;
				}
				menu.Hide();
				if (!main.HitTest(x, y) && !arrow.HitTest(x, y)) return;
			}
			base.MouseDown(x, y);
		}

		public override void MouseMove(int x, int y)
		{
			if (menu.IsVisible && menu.HitTest(x, y))
			{
				menu.MouseMove(x, y);
				return;
			}
			base.MouseMove(x, y);
		}

		public override void MouseUp(int x, int y)
		{
			if (menu.IsVisible && menu.HitTest(x, y))
			{
				menu.MouseUp(x, y);
				return;
			}
			base.MouseUp(x, y);
		}
	}
}
