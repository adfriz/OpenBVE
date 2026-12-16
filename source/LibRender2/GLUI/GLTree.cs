using System;
using System.Collections.Generic;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenBveApi.Textures;
using Key = OpenBveApi.Input.Key;

namespace LibRender2.Primitives
{
	/// <summary>
	/// One node of a GLTree hierarchy (Godot TreeItem): text, expansion state and
	/// children. Items are plain data owned by their GLTree; mutate them through the
	/// tree (AddItem/Clear) so selection and scrolling stay consistent.
	/// </summary>
	public sealed class GLTreeItem
	{
		/// <summary>Display text.</summary>
		public string Text = string.Empty;
		/// <summary>Parent item, or null for a root item.</summary>
		public GLTreeItem Parent;
		/// <summary>Child items, in display order.</summary>
		public readonly List<GLTreeItem> Children = new List<GLTreeItem>();
		/// <summary>Whether children are shown (expander state).</summary>
		public bool Expanded = true;
		/// <summary>Free-form host payload (Godot TreeItem metadata).</summary>
		public object Tag;
		/// <summary>Optional row icon (drawn at 16px before the text; null = no icon).</summary>
		public Texture Icon;
		/// <summary>Depth in the hierarchy (0 = root).</summary>
		public int Depth
		{
			get
			{
				int depth = 0;
				for (GLTreeItem current = Parent; current != null; current = current.Parent) depth++;
				return depth;
			}
		}
		/// <summary>Whether this item has no children.</summary>
		public bool IsLeaf => Children.Count == 0;
	}

	/// <summary>
	/// Godot Tree: a hierarchical item list with expand/collapse, selection, keyboard
	/// navigation and scrolling (the flat GLTableView patterns, extended with depth).
	/// Rows flatten depth-first; only descendants of expanded items are visible.
	/// </summary>
	public class GLTree : GLControl
	{
		/// <summary>Root items, in display order.</summary>
		public readonly List<GLTreeItem> Roots = new List<GLTreeItem>();
		/// <summary>Row height in pixels (theme constant "row_height" wins when set).</summary>
		public float RowHeight = 24f;
		/// <summary>Indentation per depth level.</summary>
		public float IndentWidth = 16f;
		/// <summary>Width reserved for the +/- expander glyph.</summary>
		public float ExpanderWidth = 14f;
		/// <summary>Scrollbar width (reserved at the right edge when content overflows).</summary>
		public float ScrollbarWidth = 8f;
		/// <summary>How long the overlay scrollbar stays visible after scrolling while the pointer is away (ms).</summary>
		public int ScrollbarAutoHideMs = 1200;
		/// <summary>Upper bound applied to the content-derived minimum size per axis (negative = uncapped). Lets hosts keep a tree pane resizable/scrollable instead of letting the widest row or full row count dictate layout size.</summary>
		public Vector2 MaximumMinimumSize = new Vector2(-1, -1);

		/// <summary>Emitted when the selected item changes (Godot item_selected).</summary>
		public EventHandler ItemSelected;
		/// <summary>Emitted when the selected item is activated by double-click or Space/Enter (Godot item_activated).</summary>
		public EventHandler ItemActivated;
		/// <summary>Emitted when an item is expanded (Godot item_expanded).</summary>
		public EventHandler ItemExpanded;
		/// <summary>Emitted when an item is collapsed (Godot item_collapsed).</summary>
		public EventHandler ItemCollapsed;

		private GLTreeItem selectedItem;
		private int scroll;
		private int lastClickRow = -1;
		private int lastClickTime;
		private int lastScrollActivity;
		private int lastPointerX = -1;
		private int lastPointerY = -1;
		private bool draggingScrollbar;
		private float scrollbarGrabOffset;

		/// <summary>Keeps pointer moves routed to the tree while its overlay scrollbar is being dragged, even if the pointer leaves the bounds.</summary>
		public override bool IsPointerCaptured => draggingScrollbar;

		/// <summary>Marks scroll activity so the auto-hiding overlay scrollbar shows briefly.</summary>
		private void TouchScrollbar()
		{
			lastScrollActivity = Environment.TickCount;
		}

		public override void MouseMove(int x, int y)
		{
			lastPointerX = x;
			lastPointerY = y;
			base.MouseMove(x, y);
			if (draggingScrollbar)
			{
				ScrollToHandleTop(y - scrollbarGrabOffset);
				TouchScrollbar();
			}
		}

		private bool PointerOnScrollbar()
		{
			if (!IsMouseInside || lastPointerX < 0) return false;
			float right = (float)(GlobalLocation.X + Size.X);
			return lastPointerX >= right - ScrollbarWidth - 4f && lastPointerX <= right + 2f
				&& lastPointerY >= GlobalLocation.Y && lastPointerY <= GlobalLocation.Y + Size.Y;
		}

		private bool ScrollbarVisible()
		{
			if (visibleItems.Count <= VisibleRows) return false;
			if (draggingScrollbar || PointerOnScrollbar()) return true;
			int elapsed = unchecked(Environment.TickCount - lastScrollActivity);
			return elapsed >= 0 && elapsed < ScrollbarAutoHideMs;
		}

		private float ScrollbarHandleHeight()
		{
			return System.Math.Max(16f, (float)Size.Y * VisibleRows / System.Math.Max(1, visibleItems.Count));
		}

		private float ScrollbarHandleTop(float handleHeight)
		{
			int max = System.Math.Max(1, visibleItems.Count - VisibleRows);
			return (float)(GlobalLocation.Y + scroll / (double)max * (Size.Y - handleHeight));
		}

		private void ScrollToHandleTop(float handleTop)
		{
			float handleHeight = ScrollbarHandleHeight();
			float range = (float)Size.Y - handleHeight;
			int max = System.Math.Max(0, visibleItems.Count - VisibleRows);
			if (range <= 0f || max <= 0) return;
			double t = (handleTop - GlobalLocation.Y) / range;
			t = System.Math.Max(0.0, System.Math.Min(1.0, t));
			scroll = (int)System.Math.Round(t * max);
			ClampScroll();
		}

		private readonly List<GLTreeItem> visibleItems = new List<GLTreeItem>();
		private readonly List<int> visibleDepths = new List<int>();
		private bool visibleDirty = true;
		private int itemsVersion;
		private int cachedMinimumVersion = -1;
		private Vector2 cachedMinimumSize;
		private float cachedRowHeight = -1f;
		private Vector2 cachedMaximumMinimumSize;

		public GLTree(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(420, 240);
			FocusMode = GLFocusMode.All;
			SetThemeBackground(() => StyleColor(GLStyleKey.ControlBackground, () => GLTheme.ControlBackground));
		}

		private float EffectiveRowHeight => HasThemeConstant("row_height") ? GetThemeConstant("row_height") : RowHeight;

		/// <summary>Gets/sets the selected item (null clears). Setting a non-null item expands its ancestors and scrolls it into view, then fires ItemSelected.</summary>
		public GLTreeItem SelectedItem
		{
			get => selectedItem;
			set
			{
				if (ReferenceEquals(selectedItem, value)) return;
				selectedItem = value;
				if (value != null)
				{
					for (GLTreeItem ancestor = value.Parent; ancestor != null; ancestor = ancestor.Parent) ancestor.Expanded = true;
					visibleDirty = true;
					RebuildVisible();
					int row = visibleItems.IndexOf(value);
					if (row >= 0) EnsureRowVisible(row);
				}
				ItemSelected?.Invoke(this, EventArgs.Empty);
			}
		}

		/// <summary>Row index of the selection in the visible flattening, or -1.</summary>
		public int SelectedRowIndex
		{
			get
			{
				RebuildVisible();
				return selectedItem == null ? -1 : visibleItems.IndexOf(selectedItem);
			}
		}

		/// <summary>Number of currently visible rows.</summary>
		public int VisibleItemCount
		{
			get { RebuildVisible(); return visibleItems.Count; }
		}

		/// <summary>Total items in the hierarchy (all depths, collapsed included).</summary>
		public int TotalItemCount
		{
			get
			{
				int count = 0;
				foreach (GLTreeItem root in Roots) count += CountRecursive(root);
				return count;
			}
		}

		private static int CountRecursive(GLTreeItem item)
		{
			int count = 1;
			foreach (GLTreeItem child in item.Children) count += CountRecursive(child);
			return count;
		}

		public override bool HandlesMouseWheel => true;

		/// <summary>Adds an item under a parent (null = root) and returns it.</summary>
		public GLTreeItem AddItem(string text, GLTreeItem parent = null)
		{
			var item = new GLTreeItem { Text = text ?? string.Empty, Parent = parent };
			if (parent == null) Roots.Add(item);
			else parent.Children.Add(item);
			visibleDirty = true;
			itemsVersion++;
			UpdateMinimumSize();
			return item;
		}

		/// <summary>Removes all items and clears the selection.</summary>
		public void Clear()
		{
			Roots.Clear();
			selectedItem = null;
			scroll = 0;
			visibleDirty = true;
			itemsVersion++;
			UpdateMinimumSize();
		}

		/// <summary>Copy of the currently visible items, depth-first.</summary>
		public List<GLTreeItem> GetVisibleItems()
		{
			RebuildVisible();
			return new List<GLTreeItem>(visibleItems);
		}

		/// <summary>Visible item at a row index, or null when out of range.</summary>
		public GLTreeItem GetItemAtRow(int row)
		{
			RebuildVisible();
			return row >= 0 && row < visibleItems.Count ? visibleItems[row] : null;
		}

		/// <summary>Slash-separated sibling indices from the root (Godot-style item path, e.g. "0/2/1"), or empty when the item is not in this tree.</summary>
		public string GetItemPath(GLTreeItem item)
		{
			if (item == null) return string.Empty;
			var parts = new List<string>();
			GLTreeItem current = item;
			while (current != null)
			{
				if (current.Parent == null)
				{
					int rootIndex = Roots.IndexOf(current);
					if (rootIndex < 0) return string.Empty;
					parts.Add(rootIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
					break;
				}
				int index = current.Parent.Children.IndexOf(current);
				if (index < 0) return string.Empty;
				parts.Add(index.ToString(System.Globalization.CultureInfo.InvariantCulture));
				current = current.Parent;
			}
			parts.Reverse();
			return string.Join("/", parts.ToArray());
		}

		/// <summary>Expands an item's ancestors and scrolls until the item is visible (selection unchanged).</summary>
		public void EnsureVisible(GLTreeItem item)
		{
			if (item == null) return;
			for (GLTreeItem ancestor = item.Parent; ancestor != null; ancestor = ancestor.Parent) ancestor.Expanded = true;
			visibleDirty = true;
			RebuildVisible();
			int row = visibleItems.IndexOf(item);
			if (row >= 0) EnsureRowVisible(row);
		}

		/// <summary>Sets expansion state, firing ItemExpanded/ItemCollapsed.</summary>
		public void SetExpanded(GLTreeItem item, bool expanded)
		{
			if (item == null || item.Expanded == expanded) return;
			item.Expanded = expanded;
			visibleDirty = true;
			itemsVersion++;
			if (expanded) ItemExpanded?.Invoke(this, EventArgs.Empty);
			else ItemCollapsed?.Invoke(this, EventArgs.Empty);
			UpdateMinimumSize();
		}

		private void RebuildVisible()
		{
			if (!visibleDirty) return;
			visibleItems.Clear();
			visibleDepths.Clear();
			foreach (GLTreeItem root in Roots) Flatten(root, 0);
			visibleDirty = false;
			ClampScroll();
		}

		private void Flatten(GLTreeItem item, int depth)
		{
			visibleItems.Add(item);
			visibleDepths.Add(depth);
			if (!item.Expanded) return;
			foreach (GLTreeItem child in item.Children) Flatten(child, depth + 1);
		}

		private int VisibleRows => System.Math.Max(1, (int)(Size.Y / EffectiveRowHeight));

		private void ClampScroll()
		{
			if (scroll < 0) scroll = 0;
			int max = System.Math.Max(0, visibleItems.Count - VisibleRows);
			if (scroll > max) scroll = max;
		}

		private void EnsureRowVisible(int row)
		{
			int before = scroll;
			if (row < scroll) scroll = row;
			if (row >= scroll + VisibleRows) scroll = row - VisibleRows + 1;
			ClampScroll();
			if (scroll != before) TouchScrollbar();
		}

		private int RowAt(int y)
		{
			if (y < GlobalLocation.Y || y > GlobalLocation.Y + Size.Y) return -1;
			int row = scroll + (int)((y - GlobalLocation.Y) / EffectiveRowHeight);
			return row >= 0 && row < visibleItems.Count && row < scroll + VisibleRows ? row : -1;
		}

		private float MeasureText(string text)
		{
			if (string.IsNullOrEmpty(text)) return 0f;
			if (Renderer == null || Renderer.Fonts == null || Renderer.Fonts.NormalFont == null) return text.Length * 7f;
			return GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, text);
		}

		/// <summary>Godot Tree minimum size: widest item (indent + expander + text) by visible rows tall.</summary>
		public override Vector2 GetMinimumSize()
		{
			RebuildVisible();
			// Cached: layout passes query this constantly (every splitter-drag frame), and the
			// widest-row walk re-measures every item text each time. Invalidated on structural
			// changes (AddItem/Clear/SetExpanded) and row-height/cap changes.
			float rowHeight = EffectiveRowHeight;
			if (cachedMinimumVersion == itemsVersion && cachedRowHeight == rowHeight && cachedMaximumMinimumSize == MaximumMinimumSize) return cachedMinimumSize;
			float width = 0f;
			foreach (GLTreeItem root in Roots) width = System.Math.Max(width, WidestInSubtree(root));
			float height = System.Math.Max(1, visibleItems.Count) * rowHeight;
			if (MaximumMinimumSize.X >= 0) width = System.Math.Min(width, (float)MaximumMinimumSize.X);
			if (MaximumMinimumSize.Y >= 0) height = System.Math.Min(height, (float)MaximumMinimumSize.Y);
			cachedMinimumSize = new Vector2(width, height);
			cachedMinimumVersion = itemsVersion;
			cachedRowHeight = rowHeight;
			cachedMaximumMinimumSize = MaximumMinimumSize;
			return cachedMinimumSize;
		}

		private float WidestInSubtree(GLTreeItem item)
		{
			float w = item.Depth * IndentWidth + ExpanderWidth + MeasureText(item.Text) + 8f;
			foreach (GLTreeItem child in item.Children) w = System.Math.Max(w, WidestInSubtree(child));
			return w;
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			RebuildVisible();
			float rowHeight = EffectiveRowHeight;
			Renderer.Rectangle.Draw(null, GlobalLocation, Size, BackgroundColor);
			Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(Size.X, 1f), StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder));

			int end = System.Math.Min(visibleItems.Count, scroll + VisibleRows);
			for (int row = scroll; row < end; row++)
			{
				GLTreeItem item = visibleItems[row];
				int depth = visibleDepths[row];
				float y = (float)(GlobalLocation.Y + (row - scroll) * rowHeight);
				if (ReferenceEquals(item, selectedItem))
				{
					Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, y), new Vector2((float)Size.X, rowHeight), StyleColor(GLStyleKey.ControlHover, () => GLTheme.ControlHover));
				}
				float x = (float)(GlobalLocation.X + depth * IndentWidth);
				if (!item.IsLeaf)
				{
					Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, item.Expanded ? "-" : "+",
						new Vector2(x + 2f, y + 3f), TextAlignment.TopLeft, StyleColor(GLStyleKey.DimmedText, () => GLTheme.DimmedText));
				}
				float textX = x + ExpanderWidth;
				if (item.Icon != null)
				{
					float iconSize = System.Math.Min(16f, rowHeight - 4f);
					if (iconSize > 0)
					{
						// Tint by the theme icon colour (Godot remaps icon colours for light themes the same way):
						// raw Godot glyphs are pale green, near-invisible on light row backgrounds (WCAG contrast).
						var iconTint = item == selectedItem
							? StyleColor(GLStyleKey.Text, () => GLTheme.Text)
							: StyleColor(GLStyleKey.Icon, () => GLTheme.Icon);
						Renderer.Rectangle.Draw(item.Icon, new Vector2(textX + 2f, y + (rowHeight - iconSize) * 0.5f), new Vector2(iconSize, iconSize), iconTint);
						textX += iconSize + 4f;
					}
				}
				// Keep row text inside the tree: truncate with an ellipsis at the right edge
				// instead of letting long labels run past the scrollbar and out of the pane.
				float maxTextWidth = (float)(GlobalLocation.X + Size.X - textX) - 6f;
				string rowText = maxTextWidth > 0f ? GLTextUtils.Truncate(Renderer.Fonts.NormalFont, item.Text, maxTextWidth) : string.Empty;
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, rowText,
					new Vector2(textX, y + 3f), TextAlignment.TopLeft,
					Enabled ? StyleColor(GLStyleKey.Text, () => GLTheme.Text) : StyleColor(GLStyleKey.DimmedText, () => GLTheme.DimmedText));
			}
			DrawScrollbar();
			DrawFocusRing();
		}

		private void DrawScrollbar()
		{
			// Overlay scrollbar: shown while the pointer is over the tree or right after scrolling, hidden otherwise.
			if (!ScrollbarVisible()) return;
			float sx = (float)(GlobalLocation.X + Size.X - ScrollbarWidth);
			float height = (float)Size.Y;
			Renderer.Rectangle.Draw(null, new Vector2(sx, (float)GlobalLocation.Y), new Vector2(ScrollbarWidth, height), StyleColor(GLStyleKey.ScrollbarTrack, () => GLTheme.ScrollbarTrack));
			float handleHeight = ScrollbarHandleHeight();
			float handleY = ScrollbarHandleTop(handleHeight);
			Renderer.Rectangle.Draw(null, new Vector2(sx, handleY), new Vector2(ScrollbarWidth, handleHeight), StyleColor(GLStyleKey.ScrollbarHandle, () => GLTheme.ScrollbarHandle));
		}

		/// <summary>Starts a scrollbar drag when the press lands on the overlay scrollbar strip; clicking the track jumps the handle to the pointer.</summary>
		private bool TryGrabScrollbar(int x, int y)
		{
			if (visibleItems.Count <= VisibleRows) return false;
			float right = (float)(GlobalLocation.X + Size.X);
			float sx = right - ScrollbarWidth;
			if (x < sx - 2f || x > right + 2f || y < GlobalLocation.Y || y > GlobalLocation.Y + Size.Y) return false;
			float handleHeight = ScrollbarHandleHeight();
			float handleY = ScrollbarHandleTop(handleHeight);
			if (y >= handleY && y <= handleY + handleHeight)
			{
				scrollbarGrabOffset = y - handleY;
			}
			else
			{
				scrollbarGrabOffset = handleHeight * 0.5f;
				ScrollToHandleTop(y - scrollbarGrabOffset);
			}
			draggingScrollbar = true;
			TouchScrollbar();
			return true;
		}

		/// <summary>Item under a client-space point, used by hosts for right-click context menus.</summary>
		public GLTreeItem ItemAt(int x, int y)
		{
			if (!IsVisible || !Enabled) return null;
			RebuildVisible();
			int row = RowAt(y);
			return row < 0 || row >= visibleItems.Count ? null : visibleItems[row];
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			FocusedControl = this;
			RebuildVisible();
			if (TryGrabScrollbar(x, y)) return;
			int row = RowAt(y);
			if (row < 0) return;
			GLTreeItem item = visibleItems[row];
			int depth = visibleDepths[row];
			float expanderX = (float)(GlobalLocation.X + depth * IndentWidth);
			bool onExpander = !item.IsLeaf && x >= expanderX && x < expanderX + ExpanderWidth;
			int now = Environment.TickCount;
			bool doubleClick = row == lastClickRow && ReferenceEquals(item, selectedItem) && now - lastClickTime < 600;
			lastClickRow = row;
			lastClickTime = now;
			SelectedItem = item;
			if (onExpander)
			{
				SetExpanded(item, !item.Expanded);
			}
			else if (doubleClick)
			{
				ItemActivated?.Invoke(this, EventArgs.Empty);
			}
		}

		public override void MouseUp(int x, int y)
		{
			if (draggingScrollbar)
			{
				draggingScrollbar = false;
				return;
			}
			base.MouseUp(x, y);
		}

		public override void MouseWheel(int delta)
		{
			scroll += delta > 0 ? -3 : 3;
			ClampScroll();
			TouchScrollbar();
		}

		public override void KeyDown(OpenBveApi.Input.Key key)
		{
			RebuildVisible();
			switch (key)
			{
				case Key.Up:
					SelectRowStep(-1);
					break;
				case Key.Down:
					SelectRowStep(1);
					break;
				case Key.PageUp:
					SelectRowStep(-VisibleRows);
					break;
				case Key.PageDown:
					SelectRowStep(VisibleRows);
					break;
				case Key.Home:
					if (visibleItems.Count > 0) SelectedItem = visibleItems[0];
					break;
				case Key.End:
					if (visibleItems.Count > 0) SelectedItem = visibleItems[visibleItems.Count - 1];
					break;
				case Key.Left:
					if (selectedItem != null && !selectedItem.IsLeaf && selectedItem.Expanded) SetExpanded(selectedItem, false);
					else if (selectedItem != null && selectedItem.Parent != null) SelectedItem = selectedItem.Parent;
					break;
				case Key.Right:
					if (selectedItem != null && !selectedItem.IsLeaf && !selectedItem.Expanded) SetExpanded(selectedItem, true);
					else if (selectedItem != null && selectedItem.Children.Count > 0) SelectedItem = selectedItem.Children[0];
					break;
				case Key.Space:
				case Key.Enter:
					if (selectedItem != null) ItemActivated?.Invoke(this, EventArgs.Empty);
					break;
				default:
					return;
			}
		}

		private void SelectRowStep(int delta)
		{
			if (visibleItems.Count == 0) return;
			int row = SelectedRowIndex;
			int next = row < 0 ? (delta >= 0 ? 0 : visibleItems.Count - 1) : row + delta;
			next = System.Math.Max(0, System.Math.Min(visibleItems.Count - 1, next));
			SelectedItem = visibleItems[next];
		}
	}
}
