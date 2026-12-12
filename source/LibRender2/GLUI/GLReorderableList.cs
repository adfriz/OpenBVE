using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>A row which can be lifted by its grip and reordered inside a <see cref="GLReorderableList"/></summary>
	public interface IGLReorderableItem
	{
		/// <summary>Name shown on the dragged ghost card</summary>
		string DragTitle { get; }
		/// <summary>Whether the given point is a valid place to start a drag</summary>
		bool IsOnDragGrip(int x, int y);
	}

	/// <summary>Arguments for a completed drag-and-drop reorder</summary>
	public sealed class GLReorderEventArgs : EventArgs
	{
		/// <summary>Original index of the dragged item</summary>
		public int FromIndex { get; }
		/// <summary>Final index the item should occupy after the move</summary>
		public int ToIndex { get; }

		public GLReorderEventArgs(int fromIndex, int toIndex)
		{
			FromIndex = fromIndex;
			ToIndex = toIndex;
		}
	}

	/// <summary>
	/// Reusable scroll container which lets the user drag-reorder any child implementing
	/// <see cref="IGLReorderableItem"/>. A ghost card eases after the pointer, a drop line marks
	/// the target slot, and the caller commits the new order on <see cref="ReorderRequested"/>.
	/// </summary>
	public sealed class GLReorderableList : GLScrollContainer
	{
		/// <summary>Icon drawn on the ghost card next to the title</summary>
		public Texture DragIcon;
		/// <summary>Seconds for the ghost to catch up to the pointer</summary>
		public double FollowTime = 0.035;
		/// <summary>Seconds for the drop line to settle into its slot</summary>
		public double SettleTime = 0.045;
		/// <summary>Distance from the viewport edge which triggers auto-scroll</summary>
		public double AutoScrollZone = 40.0;
		/// <summary>Auto-scroll speed in pixels per second at the very edge</summary>
		public double AutoScrollSpeed = 260.0;

		private GLControl dragged;
		private int draggedIndex;
		private bool dragging;

		public override bool IsPointerCaptured => dragging;
		private double pointerX, pointerY;
		private double ghostX, ghostY;
		private double grabOffsetX, grabOffsetY;
		private int insertIndex;
		private double indicatorY;
		private double grabAlpha, indicatorAlpha;
		private double dropFlashY = -1.0;
		private double dropFlashAlpha;

		/// <summary>Raised once when a dragged item is released over a valid slot</summary>
		public event EventHandler<GLReorderEventArgs> ReorderRequested;

		public GLReorderableList(BaseRenderer renderer, Texture dragIcon = null) : base(renderer)
		{
			Spacing = 6f;
			Padding = 8f;
			DragIcon = dragIcon;
		}

		/// <summary>All children which opt in to reordering, in visual order</summary>
		private List<GLControl> Items()
		{
			List<GLControl> items = new List<GLControl>();
			for (int i = 0; i < Children.Count; i++)
			{
				if (Children[i] is IGLReorderableItem) items.Add(Children[i]);
			}
			return items;
		}

		private string DragTitle(GLControl item)
		{
			return ((IGLReorderableItem)item).DragTitle;
		}

		/// <summary>Whether the pointer is vertically inside the scrollable area</summary>
		private bool PointerInList => pointerY >= GlobalViewportTop && pointerY <= GlobalViewportTop + ViewportHeight;

		/// <summary>Y of the line separating the item above the slot from the one below it</summary>
		private double TargetIndicatorY()
		{
			List<GLControl> items = Items();
			if (items.Count == 0) return GlobalViewportTop;
			if (insertIndex < items.Count) return items[insertIndex].GlobalLocation.Y - Spacing * 0.5;
			GLControl last = items[items.Count - 1];
			return last.GlobalLocation.Y + last.Size.Y + Spacing * 0.5;
		}

		/// <summary>Finds the hovered slot by comparing the pointer with each item's middle</summary>
		private void UpdateInsertIndex()
		{
			List<GLControl> items = Items();
			int slot = items.Count;
			for (int i = 0; i < items.Count; i++)
			{
				if (pointerY < items[i].GlobalLocation.Y + items[i].Size.Y * 0.5)
				{
					slot = i;
					break;
				}
			}
			insertIndex = slot;
		}

		/// <summary>Discards any active drag, e.g. when the list is rebuilt or cleared</summary>
		public void CancelDrag()
		{
			if (dragged != null) dragged.IsPressed = false;
			dragging = false;
			dragged = null;
			IsPressed = false;
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			List<GLControl> items = Items();
			for (int i = 0; i < items.Count; i++)
			{
				GLControl item = items[i];
				if (!item.IsVisible || !((IGLReorderableItem)item).IsOnDragGrip(x, y)) continue;
				item.MouseDown(x, y); // claim the press on the item
				// Keep receiving moves and the final up even when the pointer leaves the tab.
				IsPressed = true;
				dragging = true;
				dragged = item;
				draggedIndex = i;
				pointerX = ghostX = x;
				pointerY = ghostY = y;
				grabOffsetX = x - item.GlobalLocation.X;
				grabOffsetY = y - item.GlobalLocation.Y;
				insertIndex = i;
				indicatorY = TargetIndicatorY();
				grabAlpha = 0.0;
				indicatorAlpha = 0.0;
				dropFlashAlpha = 0.0;
				return;
			}
			base.MouseDown(x, y);
		}

		public override void SyncPointer()
		{
			if (dragging && !OpenTK.Input.Mouse.GetState().IsButtonDown(OpenTK.Input.MouseButton.Left))
			{
				CancelDrag();
			}
			base.SyncPointer();
		}

		public override void MouseMove(int x, int y)
		{
			if (dragging)
			{
				pointerX = x;
				pointerY = y;
				UpdateInsertIndex();
			}
			base.MouseMove(x, y);
		}

		public override void MouseUp(int x, int y)
		{
			if (dragging)
			{
				pointerX = x;
				pointerY = y;
				UpdateInsertIndex();
				bool valid = PointerInList;
				int from = draggedIndex;
				int to = insertIndex > from ? insertIndex - 1 : insertIndex;
				dragged.IsPressed = false;
				IsPressed = false;
				dragging = false;
				dragged = null;
				base.MouseUp(x, y);
				if (valid && to != from)
				{
					dropFlashY = TargetIndicatorY();
					dropFlashAlpha = 1.0;
					ReorderRequested?.Invoke(this, new GLReorderEventArgs(from, to));
				}
				return;
			}
			base.MouseUp(x, y);
		}

		/// <summary>Advances the easing once per frame so movement is frame-rate independent</summary>
		public void UpdateAnimation(double timeElapsed)
		{
			double dt = timeElapsed > 0.0 && timeElapsed < 0.25 ? timeElapsed : 1.0 / 60.0;
			if (dragging)
			{
				double follow = 1.0 - Math.Exp(-dt / Math.Max(0.001, FollowTime));
				ghostX += (pointerX - ghostX) * follow;
				ghostY += (pointerY - ghostY) * follow;
				double settle = 1.0 - Math.Exp(-dt / Math.Max(0.001, SettleTime));
				indicatorY += (TargetIndicatorY() - indicatorY) * settle;
				grabAlpha = Math.Min(1.0, grabAlpha + dt / 0.09);
				indicatorAlpha = Math.Min(1.0, indicatorAlpha + dt / 0.09);

				double top = ViewportTop;
				double bottom = top + ViewportHeight;
				if (pointerY < top + AutoScrollZone && ScrollOffset > 0.0)
				{
					ScrollBy(-((top + AutoScrollZone - pointerY) / AutoScrollZone) * AutoScrollSpeed * dt);
				}
				else if (pointerY > bottom - AutoScrollZone && ScrollOffset < MaxScroll)
				{
					ScrollBy(((pointerY - (bottom - AutoScrollZone)) / AutoScrollZone) * AutoScrollSpeed * dt);
				}
			}
			else if (dropFlashAlpha > 0.0)
			{
				dropFlashAlpha = Math.Max(0.0, dropFlashAlpha - dt / 0.28);
			}
		}

		public override void Draw()
		{
			base.Draw(); // items and scrollbar first, drag overlay last

			float innerLeft = (float)(GlobalLocation.X + Padding);
			float innerWidth = (float)Math.Max(0.0, Size.X - Padding * 2f - ScrollbarWidth - 4f);

			if (dropFlashAlpha > 0.0)
			{
				Renderer.Rectangle.Draw(null, new Vector2(innerLeft, (float)dropFlashY - 1f), new Vector2(innerWidth, 3f), GLTheme.WithAlpha(StyleColor(GLStyleKey.Accent, () => GLTheme.Accent), 0.8f * (float)dropFlashAlpha));
			}
			if (!dragging || dragged == null) return;
			float ga = (float)grabAlpha;

			if (dragged.IsVisible)
			{
				Renderer.Rectangle.Draw(null, dragged.GlobalLocation, new Vector2(dragged.Size.X, GLTheme.RowHeight), GLTheme.WithAlpha(Color128.Black, 0.4f * ga));
			}

			float ia = (float)indicatorAlpha * (PointerInList ? 1f : 0.25f);
			Renderer.Rectangle.Draw(null, new Vector2(innerLeft, (float)indicatorY - 3f), new Vector2(innerWidth, 7f), GLTheme.WithAlpha(StyleColor(GLStyleKey.Accent, () => GLTheme.Accent), 0.2f * ia));
			Renderer.Rectangle.Draw(null, new Vector2(innerLeft, (float)indicatorY - 1f), new Vector2(innerWidth, 2f), GLTheme.WithAlpha(StyleColor(GLStyleKey.AccentHover, () => GLTheme.AccentHover), 0.95f * ia));

			float gx = (float)(ghostX - grabOffsetX);
			float gy = (float)(ghostY - grabOffsetY);
			Vector2 ghostPos = new Vector2(gx, gy);
			Vector2 ghostSize = new Vector2(innerWidth, GLTheme.RowHeight);
			Renderer.Rectangle.DrawRounded(null, new Vector2(gx + 3f, gy + 4f), ghostSize, 6f, GLTheme.WithAlpha(Color128.Black, 0.45f * ga));
			Renderer.Rectangle.DrawRounded(null, ghostPos, ghostSize, 6f, GLTheme.WithAlpha(StyleColor(GLStyleKey.GhostBackground, () => GLTheme.GhostBackground), ga));
			Renderer.Rectangle.Draw(null, ghostPos, new Vector2(ghostSize.X, 2f), GLTheme.WithAlpha(StyleColor(GLStyleKey.Accent, () => GLTheme.Accent), ga));
			if (DragIcon != null)
			{
				Renderer.Rectangle.Draw(DragIcon, new Vector2(gx + 4f, gy + 3f), new Vector2(GLTheme.IconSize, GLTheme.IconSize), GLTheme.WithAlpha(StyleColor(GLStyleKey.Icon, () => GLTheme.Icon), ga));
			}
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, DragTitle(dragged), new Vector2(gx + 28f, gy + 3f), TextAlignment.TopLeft, GLTheme.WithAlpha(StyleColor(GLStyleKey.Icon, () => GLTheme.Icon), ga));
		}
	}
}
