using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenBveApi.Textures;
using Key = OpenBveApi.Input.Key;

namespace LibRender2.Primitives
{
	/// <summary>A reusable single-selection list whose rows can display an icon.</summary>
	public class GLIconListBox : GLControl
	{
		/// <summary>One row of an <see cref="GLIconListBox"/>.</summary>
		public sealed class Item
		{
			public string Text;
			public Texture Icon;

			public Item(string text, Texture icon = null)
			{
				Text = text ?? string.Empty;
				Icon = icon;
			}
		}

		public float Padding = 6f;
		public float IconSize = 16f;
		public float ScrollbarWidth = 8f;

		private readonly List<Item> items = new List<Item>();
		private int scroll;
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

		public string SelectedText => selected >= 0 && selected < items.Count ? items[selected].Text : null;

		public EventHandler OnSelectionChanged;

		public override bool HandlesMouseWheel => true;

		public GLIconListBox(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(240, 200);
			SetThemeBackground(() => GLTheme.ControlBackground);
		}

		public void Add(string text, Texture icon = null)
		{
			items.Add(new Item(text, icon));
		}

		public void Clear()
		{
			items.Clear();
			scroll = 0;
			selected = -1;
			hovered = -1;
		}

		private float RowHeight => Renderer.Fonts.NormalFont.FontSize + 10f;

		private int VisibleRows => System.Math.Max(1, (int)((Size.Y - Padding * 2) / RowHeight));

		private float RowWidth => (float)System.Math.Max(0.0, Size.X - Padding * 2 - ScrollbarWidth);

		private void ClampScroll()
		{
			if (scroll < 0) scroll = 0;
			int maximum = System.Math.Max(0, items.Count - VisibleRows);
			if (scroll > maximum) scroll = maximum;
		}

		private void EnsureVisible(int index)
		{
			if (index < scroll) scroll = index;
			else if (index >= scroll + VisibleRows) scroll = index - VisibleRows + 1;
			ClampScroll();
		}

		private int IndexAt(int x, int y)
		{
			if (x < GlobalLocation.X || x > GlobalLocation.X + Size.X) return -1;
			if (y < GlobalLocation.Y + Padding || y > GlobalLocation.Y + Size.Y - Padding) return -1;
			int index = scroll + (int)((y - GlobalLocation.Y - Padding) / RowHeight);
			return index >= 0 && index < items.Count && index < scroll + VisibleRows ? index : -1;
		}

		private bool IsOnScrollbar(int x, int y)
		{
			return items.Count > VisibleRows &&
			       x >= GlobalLocation.X + Size.X - ScrollbarWidth && x <= GlobalLocation.X + Size.X &&
			       y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y;
		}

		private string Truncate(string text, float maxWidth)
		{
			if (string.IsNullOrEmpty(text)) return string.Empty;
			if (GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, text) <= maxWidth) return text;
			string result = text;
			while (result.Length > 1 && GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, result + "...") > maxWidth)
			{
				result = result.Substring(0, result.Length - 1);
			}
			return result + "...";
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Renderer.Rectangle.Draw(null, GlobalLocation, Size, BackgroundColor);
			Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(Size.X, 1f), GLTheme.ControlBorder);
			for (int i = scroll; i < items.Count && i < scroll + VisibleRows; i++)
			{
				float y = (float)(GlobalLocation.Y + Padding + (i - scroll) * RowHeight);
				Item item = items[i];
				if (i == selected)
				{
					Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, y - 1f), new Vector2(RowWidth, RowHeight), GLTheme.ControlHover);
				}
				else if (i == hovered)
				{
					Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, y - 1f), new Vector2(RowWidth, RowHeight), GLTheme.ControlBackground);
				}
				float textX = (float)(GlobalLocation.X + Padding);
				if (item.Icon != null)
				{
					Renderer.Rectangle.Draw(item.Icon, new Vector2(textX, y), new Vector2(IconSize, IconSize), Color128.White);
					textX += IconSize + 6f;
				}
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Truncate(item.Text, RowWidth - (textX - (float)(GlobalLocation.X + Padding))),
					new Vector2(textX, y), TextAlignment.TopLeft, GLTheme.Text);
			}
			DrawScrollbar();
			DrawFocusRing();
		}

		private void DrawScrollbar()
		{
			if (items.Count <= VisibleRows) return;
			float x = (float)(GlobalLocation.X + Size.X - ScrollbarWidth);
			float height = (float)Size.Y;
			Renderer.Rectangle.Draw(null, new Vector2(x, GlobalLocation.Y), new Vector2(ScrollbarWidth, height), GLTheme.ScrollbarTrack);
			float handleHeight = System.Math.Max(16f, height * VisibleRows / items.Count);
			float handleY = (float)(GlobalLocation.Y + scroll / (double)System.Math.Max(1, items.Count - VisibleRows) * (height - handleHeight));
			Renderer.Rectangle.Draw(null, new Vector2(x, handleY), new Vector2(ScrollbarWidth, handleHeight), GLTheme.ScrollbarHandle);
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
			scroll += delta > 0 ? -1 : 1;
			ClampScroll();
		}

		public override void KeyDown(OpenBveApi.Input.Key key)
		{
			switch (key)
			{
				case Key.Up: SelectedIndex = selected <= 0 ? 0 : selected - 1; break;
				case Key.Down: SelectedIndex = selected < 0 ? 0 : selected + 1; break;
				case Key.Home: SelectedIndex = 0; break;
				case Key.End: SelectedIndex = items.Count - 1; break;
				case Key.PageUp: SelectedIndex = selected - VisibleRows; break;
				case Key.PageDown: SelectedIndex = selected + VisibleRows; break;
				default: return;
			}
		}
	}
}
