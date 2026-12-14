using System;
using System.Collections.Generic;
using LibRender2.Text;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenBveApi.Textures;
using Key = OpenBveApi.Input.Key;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A single-selection grid of cards: thumbnail on the left, optional coloured
	/// badge ribbon over the thumbnail, a title line and up to three dimmed
	/// detail lines. Used by the launcher start page (route/train browsing) in
	/// the scenario-picker style, where each entry is a card rather than a row.
	/// </summary>
	public class GLCardListBox : GLControl
	{
		/// <summary>One card in a <see cref="GLCardListBox"/>.</summary>
		public sealed class Item
		{
			public string Text;
			public Texture Icon;
			/// <summary>Optional ribbon label drawn over the thumbnail (for example a file-type badge).</summary>
			public string Badge;
			/// <summary>Ribbon colour; the theme accent is used when null.</summary>
			public Color128? BadgeColor;
			/// <summary>Dimmed detail lines under the title (at most three are drawn).</summary>
			public string[] Lines;

			public Item(string text, Texture icon = null, string badge = null, Color128? badgeColor = null, string[] lines = null)
			{
				Text = text ?? string.Empty;
				Icon = icon;
				Badge = badge;
				BadgeColor = badgeColor;
				Lines = lines ?? Array.Empty<string>();
			}
		}

		public float Padding = 6f;
		public float CardSpacing = 8f;
		/// <summary>Target card width used to derive the column count from the available width.</summary>
		public float PreferredCardWidth = 260f;
		public float CardHeight = 78f;
		/// <summary>Width of the square thumbnail area at the left of each card.</summary>
		public float ThumbnailWidth = 58f;
		public float ScrollbarWidth = 8f;

		private readonly List<Item> items = new List<Item>();
		private int scrollRow;
		private int selected = -1;
		private int hovered = -1;

		public IList<Item> Items => items;

		public int SelectedIndex
		{
			get => selected;
			set
			{
				if (value < 0 || value >= items.Count) return;
				if (value == selected) return;
				selected = value;
				EnsureVisible(value);
				OnSelectionChanged?.Invoke(this, EventArgs.Empty);
			}
		}

		public Item SelectedItem => selected >= 0 && selected < items.Count ? items[selected] : null;

		public EventHandler OnSelectionChanged;

		public override bool HandlesMouseWheel => true;

		public GLCardListBox(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(480, 200);
			SetThemeBackground(() => StyleColor(GLStyleKey.PanelBackground, () => GLTheme.PanelBackground));
		}

		public void Add(string text, Texture icon = null, string badge = null, Color128? badgeColor = null, string[] lines = null)
		{
			items.Add(new Item(text, icon, badge, badgeColor, lines));
		}

		public void Clear()
		{
			items.Clear();
			scrollRow = 0;
			selected = -1;
			hovered = -1;
		}

		private float AvailableWidth => (float)System.Math.Max(0.0, Size.X - Padding * 2 - ScrollbarWidth);

		private int Columns
		{
			get
			{
				float step = PreferredCardWidth + CardSpacing;
				if (step <= 0f) return 1;
				int columns = (int)System.Math.Floor((AvailableWidth + CardSpacing) / step);
				return System.Math.Max(1, System.Math.Min(6, columns));
			}
		}

		private float CardWidthActual
		{
			get
			{
				int columns = Columns;
				return (float)System.Math.Max(0.0, (AvailableWidth - CardSpacing * (columns - 1)) / columns);
			}
		}

		private int VisibleRows => System.Math.Max(1, (int)((Size.Y - Padding * 2 + CardSpacing) / (CardHeight + CardSpacing)));

		private int TotalRows => items.Count == 0 ? 0 : (items.Count + Columns - 1) / Columns;

		private void ClampScroll()
		{
			if (scrollRow < 0) scrollRow = 0;
			int maximum = System.Math.Max(0, TotalRows - VisibleRows);
			if (scrollRow > maximum) scrollRow = maximum;
		}

		private void EnsureVisible(int index)
		{
			if (index < 0) return;
			int row = index / Columns;
			if (row < scrollRow) scrollRow = row;
			else if (row >= scrollRow + VisibleRows) scrollRow = row - VisibleRows + 1;
			ClampScroll();
		}

		private void CardRect(int index, out Vector2 point, out Vector2 size)
		{
			int columns = Columns;
			int row = index / columns - scrollRow;
			int column = index % columns;
			float cardWidth = CardWidthActual;
			point = new Vector2(
				(float)(GlobalLocation.X + Padding + column * (cardWidth + CardSpacing)),
				(float)(GlobalLocation.Y + Padding + row * (CardHeight + CardSpacing)));
			size = new Vector2(cardWidth, CardHeight);
		}

		private int IndexAt(int x, int y)
		{
			if (x < GlobalLocation.X || x > GlobalLocation.X + Size.X) return -1;
			if (y < GlobalLocation.Y + Padding || y > GlobalLocation.Y + Size.Y - Padding) return -1;
			int columns = Columns;
			float cardWidth = CardWidthActual;
			float localX = x - (float)(GlobalLocation.X + Padding);
			float localY = y - (float)(GlobalLocation.Y + Padding);
			int column = (int)(localX / (cardWidth + CardSpacing));
			int rowOffset = (int)(localY / (CardHeight + CardSpacing));
			if (column < 0 || column >= columns) return -1;
			// Clicks in the gaps between cards hit nothing.
			if (localX - column * (cardWidth + CardSpacing) > cardWidth) return -1;
			if (localY - rowOffset * (CardHeight + CardSpacing) > CardHeight) return -1;
			int index = (scrollRow + rowOffset) * columns + column;
			return index >= 0 && index < items.Count ? index : -1;
		}

		private bool IsOnScrollbar(int x, int y)
		{
			return TotalRows > VisibleRows &&
			       x >= GlobalLocation.X + Size.X - ScrollbarWidth && x <= GlobalLocation.X + Size.X &&
			       y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y;
		}

		private string Truncate(string text, OpenGlFont font, float maxWidth)
		{
			if (string.IsNullOrEmpty(text)) return string.Empty;
			if (GLTextUtils.MeasureWidth(font, text) <= maxWidth) return text;
			string result = text;
			while (result.Length > 1 && GLTextUtils.MeasureWidth(font, result + "...") > maxWidth)
			{
				result = result.Substring(0, result.Length - 1);
			}
			return result + "...";
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Renderer.Rectangle.Draw(null, GlobalLocation, Size, BackgroundColor);
			Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(Size.X, 1f), StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder));
			OpenGlFont titleFont = Renderer.Fonts.NormalFont;
			OpenGlFont lineFont = Renderer.Fonts.SmallFont;
			float cardWidth = CardWidthActual;
			for (int r = scrollRow; r < TotalRows && r < scrollRow + VisibleRows; r++)
			{
				for (int c = 0; c < Columns; c++)
				{
					int i = r * Columns + c;
					if (i >= items.Count) break;
					Item item = items[i];
					CardRect(i, out Vector2 point, out Vector2 size);
					// Cards have no fill or outline at rest; the card surface
					// appears only on hover (and for the selected item).
					bool isSelected = i == selected;
					bool isHovered = i == hovered;
					if (isSelected || isHovered)
					{
						Renderer.Rectangle.DrawRounded(null, point, size, GetThemeCornerRadius(), GLTheme.CardHover);
					}
					if (isSelected)
					{
						Color128 border = StyleColor(GLStyleKey.Accent, () => GLTheme.Accent);
						float borderWidth = 2f;
						Renderer.Rectangle.Draw(null, point, new Vector2(size.X, borderWidth), border);
						Renderer.Rectangle.Draw(null, new Vector2(point.X, point.Y + size.Y - borderWidth), new Vector2(size.X, borderWidth), border);
						Renderer.Rectangle.Draw(null, point, new Vector2(borderWidth, size.Y), border);
						Renderer.Rectangle.Draw(null, new Vector2(point.X + size.X - borderWidth, point.Y), new Vector2(borderWidth, size.Y), border);
					}

					float textX = (float)(point.X + 8f);
					if (item.Icon != null)
					{
						float thumbSize = (float)System.Math.Min(ThumbnailWidth, size.Y - 12f);
						if (thumbSize > 0f)
						{
							Vector2 thumbPoint = new Vector2(point.X + 6f, point.Y + (size.Y - thumbSize) * 0.5f);
							// Item icons are full-colour images; draw untinted.
							Renderer.Rectangle.Draw(item.Icon, thumbPoint, new Vector2(thumbSize, thumbSize), Color128.White);
							if (!string.IsNullOrEmpty(item.Badge))
							{
								Color128 badgeColor = item.BadgeColor ?? StyleColor(GLStyleKey.Accent, () => GLTheme.Accent);
								float badgeWidth = (float)System.Math.Min(thumbSize + 14f,
									GLTextUtils.MeasureWidth(lineFont, item.Badge) + 10f);
								Renderer.Rectangle.DrawRounded(null, thumbPoint, new Vector2(badgeWidth, lineFont.FontSize + 5f), GetThemeCornerRadius() * 0.5f, badgeColor);
								Renderer.OpenGlString.Draw(lineFont, Truncate(item.Badge, lineFont, badgeWidth - 8f),
									new Vector2(thumbPoint.X + 4f, thumbPoint.Y + 2f), TextAlignment.TopLeft, Color128.White);
							}
						}
						textX = (float)(point.X + 14f + ThumbnailWidth);
					}
					float textWidth = (float)System.Math.Max(0.0, point.X + size.X - textX - 8f);
					float textY = (float)(point.Y + 6f);
					Renderer.OpenGlString.Draw(titleFont, Truncate(item.Text, titleFont, textWidth),
						new Vector2(textX, textY), TextAlignment.TopLeft, StyleColor(GLStyleKey.Text, () => GLTheme.Text));
					textY += titleFont.FontSize + 3f;
					int lines = System.Math.Min(3, item.Lines.Length);
					for (int l = 0; l < lines; l++)
					{
						if (string.IsNullOrEmpty(item.Lines[l])) continue;
						Renderer.OpenGlString.Draw(lineFont, Truncate(item.Lines[l], lineFont, textWidth),
							new Vector2(textX, textY), TextAlignment.TopLeft, StyleColor(GLStyleKey.DimmedText, () => GLTheme.DimmedText));
						textY += lineFont.FontSize + 2f;
					}
				}
			}
			DrawScrollbar();
			DrawFocusRing();
		}

		private void DrawScrollbar()
		{
			if (TotalRows <= VisibleRows) return;
			float x = (float)(GlobalLocation.X + Size.X - ScrollbarWidth);
			float height = (float)Size.Y;
			Renderer.Rectangle.Draw(null, new Vector2(x, GlobalLocation.Y), new Vector2(ScrollbarWidth, height), StyleColor(GLStyleKey.ScrollbarTrack, () => GLTheme.ScrollbarTrack));
			float handleHeight = System.Math.Max(16f, height * VisibleRows / TotalRows);
			float handleY = (float)(GlobalLocation.Y + scrollRow / (double)System.Math.Max(1, TotalRows - VisibleRows) * (height - handleHeight));
			Renderer.Rectangle.Draw(null, new Vector2(x, GlobalLocation.Y + handleY - GlobalLocation.Y), new Vector2(ScrollbarWidth, handleHeight), StyleColor(GLStyleKey.ScrollbarHandle, () => GLTheme.ScrollbarHandle));
		}

		public override void MouseMove(int x, int y)
		{
			hovered = IndexAt(x, y);
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			FocusedControl = this;
			if (IsOnScrollbar(x, y)) return;
			int index = IndexAt(x, y);
			if (index >= 0) SelectedIndex = index;
		}

		public override void MouseWheel(int delta)
		{
			scrollRow += delta > 0 ? -1 : 1;
			ClampScroll();
		}

		public override void KeyDown(OpenBveApi.Input.Key key)
		{
			int last = items.Count - 1;
			switch (key)
			{
				case Key.Left: SelectedIndex = selected <= 0 ? 0 : selected - 1; break;
				case Key.Right: SelectedIndex = selected < 0 ? 0 : System.Math.Min(last, selected + 1); break;
				case Key.Up: SelectedIndex = selected <= 0 ? 0 : selected - Columns; break;
				case Key.Down: SelectedIndex = selected < 0 ? 0 : System.Math.Min(last, selected + Columns); break;
				case Key.Home: SelectedIndex = 0; break;
				case Key.End: SelectedIndex = last; break;
				case Key.PageUp: SelectedIndex = selected - VisibleRows * Columns; break;
				case Key.PageDown: SelectedIndex = selected + VisibleRows * Columns; break;
				default: return;
			}
		}
	}
}
