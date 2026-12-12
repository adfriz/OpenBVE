using OpenBveApi.Math;
using OpenTK.Input;

namespace LibRender2.Primitives
{
	public enum GLSplitOrientation
	{
		/// <summary>Vertical divider, giving a left and a right pane.</summary>
		Vertical,
		/// <summary>Horizontal divider, giving a top and a bottom pane.</summary>
		Horizontal
	}

	/// <summary>A reusable container with two panes separated by a draggable divider.</summary>
	public class GLSplitContainer : GLContainer
	{

		/// <summary>Sorting container: owns child rects (Godot Container).</summary>
		public override bool IsSortingContainer => true;
		public float DividerThickness = 8f;

		public readonly GLPanel Panel1;
		public readonly GLPanel Panel2;

		public GLSplitOrientation Orientation = GLSplitOrientation.Vertical;

		/// <summary>Divider position as a fraction of the available extent (0..1).</summary>
		public double SplitPosition = 0.5;

		private bool dragging;

		public override bool IsPointerCaptured => dragging;

		public GLSplitContainer(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(400, 300);
			Panel1 = new GLPanel(renderer) { IsVisible = true };
			Panel2 = new GLPanel(renderer) { IsVisible = true };
			Panel1.SetThemeBackground(() => GLTheme.ControlBackground);
			Panel2.SetThemeBackground(() => GLTheme.ControlBackground);
			Children.Add(Panel1);
			Children.Add(Panel2);
		}

		/// <summary>Godot SplitContainer minimum size: pane minimums plus the divider on the split axis. Uses bound minimums, not effective ones: the effective fallback (current size when no minimum is defined) would ratchet the split's minimum to its first allocation, so panes could never shrink and anchored content overflowed the window.</summary>
		public override Vector2 GetMinimumSize()
		{
			Vector2 first = Panel1 != null ? Panel1.GetBoundMinimumSize() : new Vector2(0f, 0f);
			Vector2 second = Panel2 != null ? Panel2.GetBoundMinimumSize() : new Vector2(0f, 0f);
			if (Orientation == GLSplitOrientation.Vertical)
			{
				return new Vector2((float)(first.X + second.X + DividerThickness), (float)System.Math.Max(first.Y, second.Y));
			}
			return new Vector2((float)System.Math.Max(first.X, second.X), (float)(first.Y + second.Y + DividerThickness));
		}

		private float DividerExtent => Orientation == GLSplitOrientation.Vertical ? (float)Size.X : (float)Size.Y;

		private float DividerOffset => (float)(DividerExtent * SplitPosition);

		private bool IsOnDivider(int x, int y)
		{
			if (Orientation == GLSplitOrientation.Vertical)
			{
				return y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y &&
				       x >= GlobalLocation.X + DividerOffset - DividerThickness / 2f &&
				       x <= GlobalLocation.X + DividerOffset + DividerThickness / 2f;
			}
			return x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X &&
			       y >= GlobalLocation.Y + DividerOffset - DividerThickness / 2f &&
			       y <= GlobalLocation.Y + DividerOffset + DividerThickness / 2f;
		}

		public override void PerformLayout()
		{
			if (IsLayoutSuspended) return;
			BindChildren();
			double extent = Orientation == GLSplitOrientation.Vertical ? Size.X : Size.Y;
			double cross = Orientation == GLSplitOrientation.Vertical ? Size.Y : Size.X;
			double first = OpenTK.MathHelper.Clamp(extent * SplitPosition, 0.0, extent - DividerThickness);
			// Respect pane bound minimums (Godot behaviour): a pane can be dragged small but never
			// crushed to nothing / pushed off-window, and the other pane keeps its own minimum.
			double minFirst = Orientation == GLSplitOrientation.Vertical ? Panel1.GetBoundMinimumSize().X : Panel1.GetBoundMinimumSize().Y;
			double minSecond = Orientation == GLSplitOrientation.Vertical ? Panel2.GetBoundMinimumSize().X : Panel2.GetBoundMinimumSize().Y;
			double maxFirst = extent - DividerThickness - minSecond;
			if (maxFirst >= minFirst) first = OpenTK.MathHelper.Clamp(first, minFirst, maxFirst);
			double second = System.Math.Max(0.0, extent - first - DividerThickness);
			// Local-space assignment (parent-relative migration).
			if (Orientation == GLSplitOrientation.Vertical)
			{
				Panel1.LocalLocation = new Vector2(0f, 0f);
				Panel1.Size = new Vector2((float)first, (float)cross);
				Panel2.LocalLocation = new Vector2(first + DividerThickness, 0f);
				Panel2.Size = new Vector2((float)second, (float)cross);
			}
			else
			{
				Panel1.LocalLocation = new Vector2(0f, 0f);
				Panel1.Size = new Vector2((float)cross, (float)first);
				Panel2.LocalLocation = new Vector2(0f, first + DividerThickness);
				Panel2.Size = new Vector2((float)cross, (float)second);
			}
			base.PerformLayout();
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			// Gate like GLContainer.Draw: unconditional layout here re-sorted both panes every
			// frame (full subtree), which made split-hosting editors laggy even when idle.
			// SplitPosition changes via drag/keyboard call PerformLayout() themselves.
			if (IsLayoutDirty) PerformLayout();
			base.Draw();
			if (Orientation == GLSplitOrientation.Vertical)
			{
				Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X + DividerOffset - DividerThickness / 2f, GlobalLocation.Y),
					new Vector2(DividerThickness, (float)Size.Y), GLTheme.ControlBorder);
			}
			else
			{
				Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, GlobalLocation.Y + DividerOffset - DividerThickness / 2f),
					new Vector2((float)Size.X, DividerThickness), GLTheme.ControlBorder);
			}
			DrawFocusRing();
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			if (IsOnDivider(x, y))
			{
				dragging = true;
				FocusedControl = this;
				return;
			}
			base.MouseDown(x, y);
		}

		public override void SyncPointer()
		{
			if (dragging && !OpenTK.Input.Mouse.GetState().IsButtonDown(OpenTK.Input.MouseButton.Left))
			{
				dragging = false;
			}
			base.SyncPointer();
		}

		public override void MouseMove(int x, int y)
		{
			// Resize cursor over the divider (and while dragging it), like GLWindow's edge cursors.
			try
			{
				Renderer.SetCursor(dragging || IsOnDivider(x, y)
					? Orientation == GLSplitOrientation.Vertical ? AvailableCursors.GetResizeCursor() : AvailableCursors.GetVerticalResizeCursor()
					: OpenTK.MouseCursor.Default);
			}
			catch
			{
			}
			if (dragging)
			{
				double extent = Orientation == GLSplitOrientation.Vertical ? Size.X : Size.Y;
				double pointer = Orientation == GLSplitOrientation.Vertical ? x - GlobalLocation.X : y - GlobalLocation.Y;
				if (extent > DividerThickness)
				{
					SplitPosition = OpenTK.MathHelper.Clamp(pointer / extent, 0.0, 1.0);
				}
				PerformLayout();
				return;
			}
			base.MouseMove(x, y);
		}

		public override void MouseUp(int x, int y)
		{
			dragging = false;
			base.MouseUp(x, y);
		}

		public override void KeyDown(Key key)
		{
			double step = 0.02;
			if (key == Key.Left || key == Key.Up) SplitPosition = System.Math.Max(0.0, SplitPosition - step);
			else if (key == Key.Right || key == Key.Down) SplitPosition = System.Math.Min(1.0, SplitPosition + step);
			else return;
			PerformLayout();
		}
	}

	/// <summary>Horizontal split container: vertical divider, left and right panes (Godot HSplitContainer).</summary>
	public class GLHSplitContainer : GLSplitContainer
	{
		public GLHSplitContainer(BaseRenderer renderer) : base(renderer)
		{
			Orientation = GLSplitOrientation.Vertical;
		}
	}

	/// <summary>Vertical split container: horizontal divider, top and bottom panes (Godot VSplitContainer).</summary>
	public class GLVSplitContainer : GLSplitContainer
	{
		public GLVSplitContainer(BaseRenderer renderer) : base(renderer)
		{
			Orientation = GLSplitOrientation.Horizontal;
		}
	}
}
