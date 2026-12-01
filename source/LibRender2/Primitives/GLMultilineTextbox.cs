using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenTK.Input;

namespace LibRender2.Primitives
{
	/// <summary>A reusable multiline text area with scrolling; can also be used read-only as a log.</summary>
	public class GLMultilineTextbox : GLControl
	{
		private const float Padding = 6f;
		private const float ScrollbarWidth = 8f;

		private readonly List<string> lines = new List<string>();
		private int caretLine;
		private int caretColumn;
		private int scroll;

		public bool ReadOnly;
		public EventHandler OnTextChanged;

		public override bool HandlesMouseWheel => true;

		public GLMultilineTextbox(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(320, 180);
			SetThemeBackground(() => GLTheme.ControlBackground);
			lines.Add(string.Empty);
		}

		public string Text
		{
			get => string.Join("\n", lines.ToArray());
			set
			{
				lines.Clear();
				if (string.IsNullOrEmpty(value)) lines.Add(string.Empty);
				else lines.AddRange(value.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'));
				caretLine = 0;
				caretColumn = 0;
				scroll = 0;
			}
		}

		public IList<string> Lines => lines;

		public void AppendLine(string line)
		{
			lines.Add(line ?? string.Empty);
			scroll = System.Math.Max(0, lines.Count - VisibleLines);
		}

		private float LineHeight => Renderer.Fonts.NormalFont.FontSize + 2f;

		private int VisibleLines => System.Math.Max(1, (int)((Size.Y - Padding * 2) / LineHeight));

		private float TextWidth => (float)System.Math.Max(0.0, Size.X - Padding * 2 - ScrollbarWidth);

		private void ClampCaret()
		{
			if (caretLine < 0) caretLine = 0;
			if (caretLine >= lines.Count) caretLine = lines.Count - 1;
			string current = lines[caretLine];
			if (caretColumn < 0) caretColumn = 0;
			if (caretColumn > current.Length) caretColumn = current.Length;
		}

		private void ClampScroll()
		{
			if (scroll < 0) scroll = 0;
			int max = System.Math.Max(0, lines.Count - VisibleLines);
			if (scroll > max) scroll = max;
		}

		private void EnsureCaretVisible()
		{
			if (caretLine < scroll) scroll = caretLine;
			else if (caretLine >= scroll + VisibleLines) scroll = caretLine - VisibleLines + 1;
			ClampScroll();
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
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Truncate(lines[i]),
					new Vector2(Location.X + Padding, y), TextAlignment.TopLeft, GLTheme.Text);
			}
			if (FocusedControl == this && !ReadOnly)
			{
				ClampCaret();
				float caretX = GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, lines[caretLine].Substring(0, caretColumn));
				float caretY = (float)(Location.Y + Padding + (caretLine - scroll) * LineHeight);
				Renderer.Rectangle.Draw(null, new Vector2(Location.X + Padding + caretX, caretY), new Vector2(1.5f, LineHeight), GLTheme.Accent);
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
			if (ReadOnly) return;
			caretLine = System.Math.Max(0, System.Math.Min(lines.Count - 1, scroll + (int)((y - Location.Y - Padding) / LineHeight)));
			string current = lines[caretLine];
			float target = (float)(x - Location.X - Padding);
			caretColumn = current.Length;
			for (int i = 1; i <= current.Length; i++)
			{
				if (GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, current.Substring(0, i)) >= target)
				{
					caretColumn = i - 1;
					break;
				}
			}
			EnsureCaretVisible();
		}

		public override void MouseWheel(int delta)
		{
			scroll += delta > 0 ? -1 : 1;
			ClampScroll();
		}

		public override void KeyDown(Key key)
		{
			if (ReadOnly || !Enabled) return;
			KeyboardState keys = Keyboard.GetState();
			bool shift = keys.IsKeyDown(Key.LShift) || keys.IsKeyDown(Key.RShift);
			ClampCaret();

			if (key == Key.Up) { caretLine--; EnsureCaretVisible(); return; }
			if (key == Key.Down) { caretLine++; EnsureCaretVisible(); return; }
			if (key == Key.Left) { if (caretColumn > 0) caretColumn--; else if (caretLine > 0) { caretLine--; caretColumn = lines[caretLine].Length; } return; }
			if (key == Key.Right) { if (caretColumn < lines[caretLine].Length) caretColumn++; else if (caretLine < lines.Count - 1) { caretLine++; caretColumn = 0; } return; }
			if (key == Key.Home) { caretColumn = 0; return; }
			if (key == Key.End) { caretColumn = lines[caretLine].Length; return; }
			if (key == Key.PageUp) { caretLine -= VisibleLines; EnsureCaretVisible(); return; }
			if (key == Key.PageDown) { caretLine += VisibleLines; EnsureCaretVisible(); return; }
			if (key == Key.BackSpace || key == Key.Delete)
			{
				string current = lines[caretLine];
				if (key == Key.BackSpace && caretColumn > 0)
				{
					lines[caretLine] = current.Remove(caretColumn - 1, 1);
					caretColumn--;
				}
				else if (key == Key.BackSpace && caretLine > 0)
				{
					string previous = lines[caretLine - 1];
					int joinAt = previous.Length;
					lines[caretLine - 1] = previous + current;
					lines.RemoveAt(caretLine);
					caretLine--;
					caretColumn = joinAt;
				}
				else if (key == Key.Delete && caretColumn < current.Length)
				{
					lines[caretLine] = current.Remove(caretColumn, 1);
				}
				else if (key == Key.Delete && caretLine < lines.Count - 1)
				{
					lines[caretLine] = current + lines[caretLine + 1];
					lines.RemoveAt(caretLine + 1);
				}
				else return;
				OnTextChanged?.Invoke(this, EventArgs.Empty);
				EnsureCaretVisible();
				return;
			}
			if (key == Key.Enter || key == Key.KeypadEnter)
			{
				string current = lines[caretLine];
				lines[caretLine] = current.Substring(0, caretColumn);
				lines.Insert(caretLine + 1, current.Substring(caretColumn));
				caretLine++;
				caretColumn = 0;
				EnsureCaretVisible();
				OnTextChanged?.Invoke(this, EventArgs.Empty);
				return;
			}
			if (key == Key.Escape)
			{
				if (FocusedControl == this) FocusedControl = null;
				return;
			}
			string character = GLTextField.KeyToCharacter(key, shift);
			if (character.Length == 0) return;
			string line = lines[caretLine];
			lines[caretLine] = line.Insert(caretColumn, character);
			caretColumn += character.Length;
			EnsureCaretVisible();
			OnTextChanged?.Invoke(this, EventArgs.Empty);
		}
	}
}
