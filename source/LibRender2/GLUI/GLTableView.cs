using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using Key = OpenBveApi.Input.Key;

namespace LibRender2.Primitives
{
	/// <summary>A reusable read-only table with headers, row selection and scrolling.</summary>
	public class GLTableView : GLControl
	{
		private sealed class Column
		{
			internal string Title;
			internal float Width;
		}

		private readonly List<Column> columns = new List<Column>();
		private readonly List<string[]> rows = new List<string[]>();
		public float RowHeight = 24f;
		public float ScrollbarWidth = 8f;

		private int scroll;
		private int selected = -1;

		/// <summary>Raised when <see cref="SelectedIndex"/> changes.</summary>
		public EventHandler SelectionChanged;

		/// <summary>Raised when the already-selected row is clicked again quickly (double-click).</summary>
		public EventHandler ItemActivated;

		private int lastClickIndex = -1;
		private int lastClickTime;

		/// <summary>Selected row index, or -1 for none. Setting it scrolls the row into view.</summary>
		public int SelectedIndex
		{
			get => selected;
			set
			{
				int v = System.Math.Max(-1, System.Math.Min(rows.Count - 1, value));
				if (v == selected) return;
				selected = v;
				if (v >= 0)
				{
					if (v < scroll) scroll = v;
					if (v >= scroll + VisibleRows) scroll = v - VisibleRows + 1;
					ClampScroll();
				}
				SelectionChanged?.Invoke(this, EventArgs.Empty);
			}
		}

		public IList<string[]> Rows => rows;

		public override bool HandlesMouseWheel => true;

		public GLTableView(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(420, 240);
			SetThemeBackground(() => StyleColor(GLStyleKey.ControlBackground, () => GLTheme.ControlBackground));
		}

		public void AddColumn(string title, float width)
		{
			columns.Add(new Column { Title = title ?? string.Empty, Width = width });
		}

		public void AddRow(params string[] values)
		{
			rows.Add(values ?? new string[0]);
		}

		public void Clear()
		{
			columns.Clear();
			rows.Clear();
			scroll = 0;
			selected = -1;
		}

		private int VisibleRows => System.Math.Max(1, (int)((Size.Y - RowHeight) / RowHeight));

		private void ClampScroll()
		{
			if (scroll < 0) scroll = 0;
			int max = System.Math.Max(0, rows.Count - VisibleRows);
			if (scroll > max) scroll = max;
		}

		private int IndexAt(int y)
		{
			if (y < GlobalLocation.Y + RowHeight || y > GlobalLocation.Y + Size.Y) return -1;
			int index = scroll + (int)((y - GlobalLocation.Y - RowHeight) / RowHeight);
			return index >= 0 && index < rows.Count && index < scroll + VisibleRows ? index : -1;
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
			Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(Size.X, 1f), StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder));

			float x = (float)GlobalLocation.X;
			float headerY = (float)GlobalLocation.Y;
			for (int i = 0; i < columns.Count; i++)
			{
				Renderer.Rectangle.Draw(null, new Vector2(x + columns[i].Width - 1f, headerY), new Vector2(1f, Size.Y), StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder));
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Truncate(columns[i].Title, columns[i].Width - 8f),
					new Vector2(x + 4f, headerY + 4f), TextAlignment.TopLeft, StyleColor(GLStyleKey.Accent, () => GLTheme.Accent));
				x += columns[i].Width;
			}

			for (int row = scroll; row < rows.Count && row < scroll + VisibleRows; row++)
			{
				float y = (float)(GlobalLocation.Y + RowHeight + (row - scroll) * RowHeight);
				if (row == selected)
				{
					Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, y), new Vector2(Size.X - ScrollbarWidth, RowHeight), StyleColor(GLStyleKey.ControlHover, () => GLTheme.ControlHover));
				}
				float cellX = (float)GlobalLocation.X;
				string[] values = rows[row];
				for (int col = 0; col < columns.Count; col++)
				{
					string value = col < values.Length ? values[col] : string.Empty;
					Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Truncate(value, columns[col].Width - 8f),
						new Vector2(cellX + 4f, y + 4f), TextAlignment.TopLeft, StyleColor(GLStyleKey.Text, () => GLTheme.Text));
					cellX += columns[col].Width;
				}
			}
			DrawScrollbar();
			DrawFocusRing();
		}

		private void DrawScrollbar()
		{
			if (rows.Count <= VisibleRows) return;
			float sx = (float)(GlobalLocation.X + Size.X - ScrollbarWidth);
			float height = (float)Size.Y - RowHeight;
			Renderer.Rectangle.Draw(null, new Vector2(sx, (float)GlobalLocation.Y + RowHeight), new Vector2(ScrollbarWidth, height), StyleColor(GLStyleKey.ScrollbarTrack, () => GLTheme.ScrollbarTrack));
			float handleHeight = System.Math.Max(16f, height * VisibleRows / rows.Count);
			float handleY = (float)(GlobalLocation.Y + RowHeight + scroll / (double)System.Math.Max(1, rows.Count - VisibleRows) * (height - handleHeight));
			Renderer.Rectangle.Draw(null, new Vector2(sx, handleY), new Vector2(ScrollbarWidth, handleHeight), StyleColor(GLStyleKey.ScrollbarHandle, () => GLTheme.ScrollbarHandle));
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			FocusedControl = this;
			int index = IndexAt(y);
			if (index >= 0)
			{
				int now = Environment.TickCount;
				if (index == lastClickIndex && index == selected && now - lastClickTime < 600)
				{
					ItemActivated?.Invoke(this, EventArgs.Empty);
				}
				lastClickIndex = index;
				lastClickTime = now;
				SelectedIndex = index;
			}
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
				case Key.Up:
					if (rows.Count > 0) SelectedIndex = System.Math.Max(0, (selected < 0 ? 0 : selected) - 1);
					else scroll--;
					break;
				case Key.Down:
					if (rows.Count > 0) SelectedIndex = selected < 0 ? 0 : System.Math.Min(rows.Count - 1, selected + 1);
					else scroll++;
					break;
				case Key.PageUp:
					if (rows.Count > 0) SelectedIndex = System.Math.Max(0, (selected < 0 ? 0 : selected) - VisibleRows);
					else scroll -= VisibleRows;
					break;
				case Key.PageDown:
					if (rows.Count > 0) SelectedIndex = selected < 0 ? 0 : System.Math.Min(rows.Count - 1, selected + VisibleRows);
					else scroll += VisibleRows;
					break;
				case Key.Home:
					if (rows.Count > 0) SelectedIndex = 0;
					else scroll = 0;
					break;
				case Key.End:
					if (rows.Count > 0) SelectedIndex = rows.Count - 1;
					else scroll = rows.Count;
					break;
				default: return;
			}
			ClampScroll();
		}
	}
}
