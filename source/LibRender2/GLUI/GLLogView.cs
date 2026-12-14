using System;
using System.Collections.Generic;
using System.Text;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using Key = OpenBveApi.Input.Key;

namespace LibRender2.Primitives
{
	/// <summary>A reusable read-only, scrollable log/list view with vertical and horizontal scrollbars.</summary>
	public class GLLogView : GLControl
	{
		public float Padding = 6f;
		public float ScrollbarWidth = 8f;
		public float HorizontalScrollbarHeight = 8f;
		/// <summary>Pointer target width for the vertical scrollbar; the drawn track stays ScrollbarWidth.</summary>
		public float ScrollbarHitWidth = 24f;
		/// <summary>Pointer target height for the horizontal scrollbar; the drawn track stays HorizontalScrollbarHeight.</summary>
		public float HorizontalScrollbarHitHeight = 24f;

		private readonly List<string> lines = new List<string>();
		private readonly List<Color128> lineColors = new List<Color128>();
		private int scroll;
		private int selected = -1;
		private float horizontalScroll;
		private readonly GLDragState verticalDrag = new GLDragState();
		private readonly GLDragState horizontalDrag = new GLDragState();
		private bool hoveringScrollbar;
		private bool hoveringHorizontalScrollbar;

		public override bool IsPointerCaptured => verticalDrag.Active || horizontalDrag.Active;
		private float maxLineWidth = -1f;

		public IList<string> Lines => lines;
		/// <summary>Optional per-line text colour. Lines added without a colour use the theme text colour.</summary>
		public IList<Color128> LineColors => lineColors;

		/// <summary>Whether the selected line is highlighted.</summary>
		public bool HighlightSelection = true;

		/// <summary>
		/// Optional per-line colour provider, evaluated at draw time. Lets a host resolve
		/// row colours from the active theme instead of freezing them when lines are added.
		/// </summary>
		public Func<int, Color128> LineColorResolver;

		/// <summary>Draws alternating row backgrounds, like a spreadsheet's zebra stripes.</summary>
		public bool ZebraStriping = false;
		/// <summary>Index parity of the first striped row.</summary>
		public int StripeStartIndex = 0;
		/// <summary>Tint for alternating rows; follows the active theme until overridden.</summary>
		public Color128 StripeColor
		{
			get => StyleColor(GLStyleKey.RowStripe, () => GLTheme.RowStripe);
			set => SetStyleColor(GLStyleKey.RowStripe, value);
		}

		public override bool HandlesMouseWheel => true;

		public GLLogView(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(300, 160);
			SetThemeBackground(() => GLTheme.ControlBackground);
		}

		public void Add(string line, Color128? color = null)
		{
			lines.Add(line ?? string.Empty);
			lineColors.Add(color ?? GLTheme.Text);
			maxLineWidth = -1f;
		}

		public void AddRange(IEnumerable<string> newLines, Color128? color = null)
		{
			if (newLines == null) return;
			foreach (string line in newLines) Add(line, color);
		}

		public void Clear()
		{
			lines.Clear();
			lineColors.Clear();
			scroll = 0;
			selected = -1;
			horizontalScroll = 0;
			maxLineWidth = -1f;
		}

		private float Measure(string text) => GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, text);
		private float LineHeight => Renderer.Fonts.NormalFont.FontSize + 2f;

		private float MaxLineWidth
		{
			get
			{
				if (maxLineWidth < 0f)
				{
					maxLineWidth = 0f;
					for (int i = 0; i < lines.Count; i++)
					{
						maxLineWidth = System.Math.Max(maxLineWidth, Measure(lines[i]));
					}
				}
				return maxLineWidth;
			}
		}

		private float InnerWidth => (float)System.Math.Max(0.0, Size.X - Padding * 2);

		private bool NeedsHorizontalScroll
		{
			get
			{
				// Estimate the vertical-bar presence first, then re-check with the horizontal bar shown.
				float height = (float)System.Math.Max(0.0, Size.Y - Padding * 2);
				int visible = System.Math.Max(1, (int)(height / LineHeight));
				float textWidth = (float)System.Math.Max(0.0, InnerWidth - (lines.Count > visible ? ScrollbarWidth : 0f));
				if (MaxLineWidth <= textWidth + 0.5f) return false;
				height = (float)System.Math.Max(0.0, height - HorizontalScrollbarHeight);
				visible = System.Math.Max(1, (int)(height / LineHeight));
				textWidth = (float)System.Math.Max(0.0, InnerWidth - (lines.Count > visible ? ScrollbarWidth : 0f));
				return MaxLineWidth > textWidth + 0.5f;
			}
		}

		private float ContentHeight => (float)System.Math.Max(0.0, Size.Y - Padding * 2 - (NeedsHorizontalScroll ? HorizontalScrollbarHeight : 0f));
		private int VisibleLines => System.Math.Max(1, (int)(ContentHeight / LineHeight));
		private bool HasVerticalScrollbar => lines.Count > VisibleLines;
		private float TextWidth => (float)System.Math.Max(0.0, InnerWidth - (HasVerticalScrollbar ? ScrollbarWidth : 0f));

		private void ClampHorizontal()
		{
			float maximum = System.Math.Max(0f, MaxLineWidth - TextWidth);
			if (horizontalScroll < 0f) horizontalScroll = 0f;
			if (horizontalScroll > maximum) horizontalScroll = maximum;
		}

		private void ClampScroll()
		{
			if (scroll < 0) scroll = 0;
			int maximum = System.Math.Max(0, lines.Count - VisibleLines);
			if (scroll > maximum) scroll = maximum;
			ClampHorizontal();
		}

		private void EnsureVisible(int index)
		{
			if (index < scroll) scroll = index;
			else if (index >= scroll + VisibleLines) scroll = index - VisibleLines + 1;
			ClampScroll();
		}

		/// <summary>Returns the slice of a line visible at the current horizontal offset.</summary>
		private string VisibleText(string text)
		{
			if (string.IsNullOrEmpty(text)) return string.Empty;
			float width = TextWidth;
			if (width <= 0f) return string.Empty;
			int start = 0;
			float skipped = 0f;
			while (start < text.Length)
			{
				float charWidth = Measure(text[start].ToString());
				if (skipped + charWidth > horizontalScroll) break;
				skipped += charWidth;
				start++;
			}
			// At the far right, reveal the full tail instead of clipping it again with an ellipsis.
			if (horizontalScroll >= MaxLineWidth - width - 0.5f)
			{
				float remaining = 0f;
				for (int i = start; i < text.Length; i++) remaining += Measure(text[i].ToString());
				while (start < text.Length && remaining > width)
				{
					remaining -= Measure(text[start].ToString());
					start++;
				}
				return text.Substring(start);
			}
			StringBuilder result = new StringBuilder();
			float used = 0f;
			const string ellipsis = "...";
			float ellipsisWidth = Measure(ellipsis);
			for (int i = start; i < text.Length; i++)
			{
				float charWidth = Measure(text[i].ToString());
				if (used + charWidth > width)
				{
					while (result.Length > 0 && used + ellipsisWidth > width)
					{
						used -= Measure(result[result.Length - 1].ToString());
						result.Length--;
					}
					if (used + ellipsisWidth <= width) result.Append(ellipsis);
					break;
				}
				used += charWidth;
				result.Append(text[i]);
			}
			return result.ToString();
		}

		private int IndexAt(int y)
		{
			float bottom = (float)(GlobalLocation.Y + Size.Y - Padding - (NeedsHorizontalScroll ? HorizontalScrollbarHeight : 0f));
			if (y < GlobalLocation.Y + Padding || y > bottom) return -1;
			int index = scroll + (int)((y - GlobalLocation.Y - Padding) / LineHeight);
			return index >= 0 && index < lines.Count && index < scroll + VisibleLines ? index : -1;
		}

		private bool IsOnScrollbar(int x, int y)
		{
			return HasVerticalScrollbar &&
			       x >= GlobalLocation.X + Size.X - ScrollbarHitWidth && x <= GlobalLocation.X + Size.X &&
			       y >= GlobalLocation.Y && y <= GlobalLocation.Y + ContentHeight;
		}

		private bool IsOnHorizontalScrollbar(int x, int y)
		{
			return NeedsHorizontalScroll &&
			       y >= GlobalLocation.Y + Size.Y - HorizontalScrollbarHitHeight && y <= GlobalLocation.Y + Size.Y &&
			       x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X - (HasVerticalScrollbar ? ScrollbarWidth : 0f);
		}

		private void SetVerticalFromPointer(int y)
		{
			float height = ContentHeight;
			float handleHeight = System.Math.Max(16f, height * VisibleLines / System.Math.Max(1, lines.Count));
			float usable = System.Math.Max(1f, height - handleHeight);
			float ratio = (float)((y - GlobalLocation.Y - handleHeight / 2f) / usable);
			ratio = ClampHelper.Clamp(ratio, 0f, 1f);
			scroll = (int)(ratio * System.Math.Max(0, lines.Count - VisibleLines));
			ClampScroll();
		}

		private void SetHorizontalFromPointer(int x)
		{
			float trackWidth = (float)(Size.X - (HasVerticalScrollbar ? ScrollbarWidth : 0f));
			float handleWidth = System.Math.Max(24f, trackWidth * TextWidth / System.Math.Max(1f, MaxLineWidth));
			float usable = System.Math.Max(1f, trackWidth - handleWidth);
			float ratio = (float)((x - GlobalLocation.X - handleWidth / 2f) / usable);
			ratio = ClampHelper.Clamp(ratio, 0f, 1f);
			horizontalScroll = (float)(ratio * System.Math.Max(0f, MaxLineWidth - TextWidth));
			ClampHorizontal();
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			ClampScroll();
			Renderer.Rectangle.Draw(null, GlobalLocation, Size, BackgroundColor);
			Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(Size.X, 1f), StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder));
			for (int i = scroll; i < lines.Count && i < scroll + VisibleLines; i++)
			{
				float y = (float)(GlobalLocation.Y + Padding + (i - scroll) * LineHeight);
				if (ZebraStriping && StripeColor.A > 0.001f && (i % 2) == (System.Math.Abs(StripeStartIndex) % 2))
				{
					Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, y - 1f),
						new Vector2((float)(Size.X - (HasVerticalScrollbar ? ScrollbarWidth : 0f)), LineHeight), StripeColor);
				}
				if (HighlightSelection && i == selected)
				{
					// Selection keeps its own token and a shape marker, so it never reads as hover
					float rowWidth = (float)(Size.X - (HasVerticalScrollbar ? ScrollbarWidth : 0));
					Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, y - 1f), new Vector2(rowWidth, LineHeight),
						StyleColor(GLStyleKey.LogSelection, () => GLTheme.LogSelection));
					Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, y - 1f), new Vector2(3f, LineHeight),
						StyleColor(GLStyleKey.LogSelectionMarker, () => GLTheme.LogSelectionMarker));
				}
				Color128 textColor = LineColorResolver != null
					? LineColorResolver(i)
					: (i < lineColors.Count ? lineColors[i] : GLTheme.Text);
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, VisibleText(lines[i]),
					new Vector2(GlobalLocation.X + Padding, y), TextAlignment.TopLeft, textColor);
			}
			DrawScrollbar();
			DrawHorizontalScrollbar();
			DrawFocusRing();
		}

		private Color128 ScrollbarHandleColor(bool vertical)
		{
			bool pressed = vertical ? verticalDrag.Active : horizontalDrag.Active;
			bool hovered = vertical ? hoveringScrollbar : hoveringHorizontalScrollbar;
			if (pressed) return StyleColor(GLStyleKey.ScrollBarPress, () => GLTheme.ScrollbarHandlePress);
			if (hovered) return StyleColor(GLStyleKey.ScrollBarHover, () => GLTheme.ScrollbarHandleHover);
			return StyleColor(GLStyleKey.ScrollbarHandle, () => GLTheme.ScrollbarHandle);
		}

		private void DrawScrollbar()
		{
			if (lines.Count <= VisibleLines) return;
			float x = (float)(GlobalLocation.X + Size.X - ScrollbarWidth);
			float height = ContentHeight;
			Renderer.Rectangle.Draw(null, new Vector2(x, GlobalLocation.Y), new Vector2(ScrollbarWidth, height), StyleColor(GLStyleKey.ScrollbarTrack, () => GLTheme.ScrollbarTrack));
			float handleHeight = System.Math.Max(16f, height * VisibleLines / lines.Count);
			float handleY = (float)(GlobalLocation.Y + scroll / (double)System.Math.Max(1, lines.Count - VisibleLines) * (height - handleHeight));
			Renderer.Rectangle.Draw(null, new Vector2(x, handleY), new Vector2(ScrollbarWidth, handleHeight), ScrollbarHandleColor(true));
		}

		private void DrawHorizontalScrollbar()
		{
			if (!NeedsHorizontalScroll) return;
			float y = (float)(GlobalLocation.Y + Size.Y - HorizontalScrollbarHeight);
			float trackWidth = (float)(Size.X - (HasVerticalScrollbar ? ScrollbarWidth : 0f));
			Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, y), new Vector2(trackWidth, HorizontalScrollbarHeight), StyleColor(GLStyleKey.ScrollbarTrack, () => GLTheme.ScrollbarTrack));
			float handleWidth = System.Math.Max(24f, trackWidth * TextWidth / System.Math.Max(1f, MaxLineWidth));
			float handleX = (float)(GlobalLocation.X + horizontalScroll / System.Math.Max(1f, MaxLineWidth - TextWidth) * (trackWidth - handleWidth));
			Renderer.Rectangle.Draw(null, new Vector2(handleX, y), new Vector2(handleWidth, HorizontalScrollbarHeight), ScrollbarHandleColor(false));
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			FocusedControl = this;
			if (IsOnHorizontalScrollbar(x, y))
			{
				horizontalDrag.Begin(x, y, 0.0);
				SetHorizontalFromPointer(x);
				return;
			}
			if (IsOnScrollbar(x, y))
			{
				verticalDrag.Begin(x, y, 0.0);
				SetVerticalFromPointer(y);
				return;
			}
			int index = IndexAt(y);
			if (index >= 0)
			{
				selected = index;
				EnsureVisible(index);
			}
		}

		public override void SyncPointer()
		{
			horizontalDrag.SyncButton();
			verticalDrag.SyncButton();
			base.SyncPointer();
		}

		public override void MouseMove(int x, int y)
		{
			// A release outside the window never reaches MouseUp, so check the real button state.
			horizontalDrag.SyncButton();
			verticalDrag.SyncButton();
			if (!IsVisible || !Enabled) return;
			hoveringHorizontalScrollbar = IsOnHorizontalScrollbar(x, y);
			hoveringScrollbar = IsOnScrollbar(x, y);
			if (horizontalDrag.Active)
			{
				SetHorizontalFromPointer(x);
				return;
			}
			if (verticalDrag.Active)
			{
				SetVerticalFromPointer(y);
			}
		}

		public override void MouseUp(int x, int y)
		{
			horizontalDrag.End();
			verticalDrag.End();
		}

		public override void ClearHover()
		{
			base.ClearHover();
			hoveringScrollbar = false;
			hoveringHorizontalScrollbar = false;
		}

		public override void MouseWheel(int delta)
		{
			scroll += delta > 0 ? -1 : 1;
			ClampScroll();
		}

		public override void KeyDown(OpenBveApi.Input.Key key)
		{
			switch (key)
			{
				case Key.Up: scroll--; break;
				case Key.Down: scroll++; break;
				case Key.PageUp: scroll -= VisibleLines; break;
				case Key.PageDown: scroll += VisibleLines; break;
				case Key.Home: scroll = 0; break;
				case Key.End: scroll = lines.Count; break;
				case Key.Left: horizontalScroll -= 40; break;
				case Key.Right: horizontalScroll += 40; break;
				default: return;
			}
			ClampScroll();
		}
	}
}

