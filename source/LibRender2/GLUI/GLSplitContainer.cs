using System;
using OpenBveApi.Colors;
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
		private bool pointerOnDivider;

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

		/// <summary>Pane minimum: the pane's own bound minimum widened by its direct children's bound minimums (plain GLPanels report (0,0) themselves, so content minimums would otherwise never reach the split clamp).</summary>
		private static Vector2 PaneBoundMinimum(GLPanel pane)
		{
			if (pane == null) return new Vector2(0f, 0f);
			Vector2 result = pane.GetBoundMinimumSize();
			foreach (GLControl child in pane.GetChildren())
			{
				if (child == null || !child.IsVisible) continue;
				Vector2 childMin = child.GetBoundMinimumSize();
				if (childMin.X > result.X) result.X = childMin.X;
				if (childMin.Y > result.Y) result.Y = childMin.Y;
			}
			return result;
		}

		/// <summary>Godot SplitContainer minimum size: pane minimums plus the divider on the split axis. Uses bound minimums, not effective ones: the effective fallback (current size when no minimum is defined) would ratchet the split's minimum to its first allocation, so panes could never shrink and anchored content overflowed the window.</summary>
		public override Vector2 GetMinimumSize()
		{
			Vector2 first = Panel1 != null ? PaneBoundMinimum(Panel1) : new Vector2(0f, 0f);
			Vector2 second = Panel2 != null ? PaneBoundMinimum(Panel2) : new Vector2(0f, 0f);
			if (Orientation == GLSplitOrientation.Vertical)
			{
				return new Vector2((float)(first.X + second.X + DividerThickness), (float)System.Math.Max(first.Y, second.Y));
			}
			return new Vector2((float)System.Math.Max(first.X, second.X), (float)(first.Y + second.Y + DividerThickness));
		}

		private float DividerExtent => Orientation == GLSplitOrientation.Vertical ? (float)Size.X : (float)Size.Y;

		// Clamped first-pane extent from the last layout. The divider bar and hit zone must use
		// this, not the raw fraction: when a pane is clamped to its minimum, fraction*extent
		// would float the bar inside the neighbouring pane, away from the real edge.
		private double clampedFirstExtent;

		private float DividerOffset => (float)clampedFirstExtent;

		private bool IsOnDivider(int x, int y)
		{
			// Hit zone is wider than the drawn divider bar: aiming at the neighbouring pane
			// borders (the visible edges users actually target) must still grab the split.
			float half = Math.Max(DividerThickness / 2f, 10f);
			// Hit zone centered in the gap between panes (DividerOffset is Panel1's far edge).
			if (Orientation == GLSplitOrientation.Vertical)
			{
				float center = (float)GlobalLocation.X + DividerOffset + DividerThickness / 2f;
				return y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y &&
				       x >= center - half && x <= center + half;
			}
			{
				float center = (float)GlobalLocation.Y + DividerOffset + DividerThickness / 2f;
				return x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X &&
				       y >= center - half && y <= center + half;
			}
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
			double minFirst = Orientation == GLSplitOrientation.Vertical ? PaneBoundMinimum(Panel1).X : PaneBoundMinimum(Panel1).Y;
			double minSecond = Orientation == GLSplitOrientation.Vertical ? PaneBoundMinimum(Panel2).X : PaneBoundMinimum(Panel2).Y;
			double maxFirst = extent - DividerThickness - minSecond;
			if (maxFirst >= minFirst) first = OpenTK.MathHelper.Clamp(first, minFirst, maxFirst);
			clampedFirstExtent = first;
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
			// Affordance: a grip pill in the divider's midpoint (darker track at idle, accent +
			// white pill when hot), so the bar reads as draggable at a glance.
			bool hot = dragging || pointerOnDivider;
			float thick = hot ? DividerThickness + 4f : DividerThickness;
			Color128 barColor = hot ? GLTheme.Accent : GLTheme.WithAlpha(GLTheme.Icon, 0.55f);
			Color128 gripColor = hot ? Color128.White : GLTheme.WithAlpha(GLTheme.Icon, 0.75f);
			// Bar centered in the gap between panes so it never paints over pane content.
			if (Orientation == GLSplitOrientation.Vertical)
			{
				float cx = (float)GlobalLocation.X + DividerOffset + DividerThickness / 2f;
				Renderer.Rectangle.Draw(null, new Vector2(cx - thick / 2f, GlobalLocation.Y),
					new Vector2(thick, (float)Size.Y), barColor);
				float cy = (float)(GlobalLocation.Y + Size.Y * 0.5);
				Renderer.Rectangle.DrawRounded(null, new Vector2(cx - 3f, cy - 16f), new Vector2(6f, 32f), 3f, gripColor);
			}
			else
			{
				float cy = (float)GlobalLocation.Y + DividerOffset + DividerThickness / 2f;
				Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, cy - thick / 2f),
					new Vector2((float)Size.X, thick), barColor);
				float cx = (float)(GlobalLocation.X + Size.X * 0.5);
				Renderer.Rectangle.DrawRounded(null, new Vector2(cx - 16f, cy - 3f), new Vector2(32f, 6f), 3f, gripColor);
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
			// Nested splits: an inner split must not reset the cursor to Default when an ancestor
			// split is hovered/dragging (routing reaches inner splits after outer ones).
			pointerOnDivider = IsOnDivider(x, y);
			bool onDivider = dragging || pointerOnDivider;
			GLSplitOrientation cursorOrientation = Orientation;
			if (!onDivider)
			{
				for (GLControl ancestor = Parent; ancestor != null; ancestor = ancestor.Parent)
				{
					GLSplitContainer ancestorSplit = ancestor as GLSplitContainer;
					if (ancestorSplit != null && (ancestorSplit.dragging || ancestorSplit.IsOnDivider(x, y)))
					{
						onDivider = true;
						cursorOrientation = ancestorSplit.Orientation;
						break;
					}
				}
			}
			try
			{
				Renderer.SetCursor(onDivider
					? cursorOrientation == GLSplitOrientation.Vertical ? AvailableCursors.GetResizeCursor() : AvailableCursors.GetVerticalResizeCursor()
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
