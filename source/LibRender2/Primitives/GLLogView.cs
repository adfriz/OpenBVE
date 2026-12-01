using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenTK.Input;

namespace LibRender2.Primitives
{
	/// <summary>A reusable read-only, scrollable log/list view with a scrollbar.</summary>
	public class GLLogView : GLControl
	{
		private const float Padding = 6f;
		private const float ScrollbarWidth = 8f;

		private readonly List<string> lines = new List<string>();
		private int scroll;
		private int selected = -1;

		public IList<string> Lines => lines;

		/// <summary>Whether the selected line is highlighted.</summary>
		public bool HighlightSelection = true;

		public override bool HandlesMouseWheel => true;

		public GLLogView(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(300, 160);
			SetThemeBackground(() => GLTheme.ControlBackground);
		}

		public void Add(string line)
		{
			lines.Add(line ?? string.Empty);
		}

		public void AddRange(IEnumerable<string> newLines)
		{
			if (newLines == null) return;
			foreach (string line in newLines) lines.Add(line ?? string.Empty);
		}

		public void Clear()
		{
			lines.Clear();
			scroll = 0;
			selected = -1;
		}

		private float LineHeight => Renderer.Fonts.NormalFont.FontSize + 2f;

		private int VisibleLines => System.Math.Max(1, (int)((Size.Y - Padding * 2) / LineHeight));

		private float TextWidth => (float)System.Math.Max(0.0, Size.X - Padding * 2 - ScrollbarWidth);

		private void ClampScroll()
		{
			if (scroll < 0) scroll = 0;
			int maximum = System.Math.Max(0, lines.Count - VisibleLines);
			if (scroll > maximum) scroll = maximum;
		}

		private void EnsureVisible(int index)
		{
			if (index < scroll) scroll = index;
			else if (index >= scroll + VisibleLines) scroll = index - VisibleLines + 1;
			ClampScroll();
		}

		private int IndexAt(int y)
		{
			if (y < Location.Y + Padding || y > Location.Y + Size.Y - Padding) return -1;
			int index = scroll + (int)((y - Location.Y - Padding) / LineHeight);
			return index >= 0 && index < lines.Count && index < scroll + VisibleLines ? index : -1;
		}

		private bool IsOnScrollbar(int x, int y)
		{
			return lines.Count > VisibleLines &&
			       x >= Location.X + Size.X - ScrollbarWidth && x <= Location.X + Size.X &&
			       y >= Location.Y && y <= Location.Y + Size.Y;
		}

		private string Truncate(string text)
		{
			if (string.IsNullOrEmpty(text)) return string.Empty;
			if (GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, text) <= TextWidth) return text;
			string result = text;
			while (result.Length > 1 && GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, result + "...") > TextWidth)
			{
				result = result.Substring(0, result.Length - 1);
			}
			return result + "...";
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Renderer.Rectangle.Draw(null, Location, Size, BackgroundColor);
			Renderer.Rectangle.Draw(null, Location, new Vector2(Size.X, 1f), GLTheme.ControlBorder);
			for (int i = scroll; i < lines.Count && i < scroll + VisibleLines; i++)
			{
				float y = (float)(Location.Y + Padding + (i - scroll) * LineHeight);
				if (HighlightSelection && i == selected)
				{
					Renderer.Rectangle.Draw(null, new Vector2(Location.X, y - 1f), new Vector2(Size.X - ScrollbarWidth, LineHeight), GLTheme.ControlHover);
				}
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Truncate(lines[i]),
					new Vector2(Location.X + Padding, y), TextAlignment.TopLeft, GLTheme.Text);
			}
			DrawScrollbar();
			DrawFocusRing();
		}

		private void DrawScrollbar()
		{
			if (lines.Count <= VisibleLines) return;
			float x = (float)(Location.X + Size.X - ScrollbarWidth);
			float height = (float)Size.Y;
			Renderer.Rectangle.Draw(null, new Vector2(x, Location.Y), new Vector2(ScrollbarWidth, height), GLTheme.ScrollbarTrack);
			float handleHeight = System.Math.Max(16f, height * VisibleLines / lines.Count);
			float handleY = (float)(Location.Y + scroll / (double)System.Math.Max(1, lines.Count - VisibleLines) * (height - handleHeight));
			Renderer.Rectangle.Draw(null, new Vector2(x, handleY), new Vector2(ScrollbarWidth, handleHeight), GLTheme.ScrollbarHandle);
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			FocusedControl = this;
			if (IsOnScrollbar(x, y)) return;
			int index = IndexAt(y);
			if (index >= 0)
			{
				selected = index;
				EnsureVisible(index);
			}
		}

		public override void MouseWheel(int delta)
		{
			scroll += delta > 0 ? -1 : 1;
			ClampScroll();
		}

		public override void KeyDown(Key key)
		{
			switch (key)
			{
				case Key.Up: scroll--; break;
				case Key.Down: scroll++; break;
				case Key.PageUp: scroll -= VisibleLines; break;
				case Key.PageDown: scroll += VisibleLines; break;
				case Key.Home: scroll = 0; break;
				case Key.End: scroll = lines.Count; break;
				default: return;
			}
			ClampScroll();
		}
	}
}
