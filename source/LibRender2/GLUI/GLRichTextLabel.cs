using System;
using System.Collections.Generic;
using System.Globalization;
using LibRender2.Text;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenTK.Input;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Read-only rich text label with a small Godot BBCode subset: color tags and simple
	/// style tags which are accepted but ignored because GLUI has one font per label.
	/// Supports word wrapping and wheel/keyboard scrolling.
	/// </summary>
	public class GLRichTextLabel : GLControl
	{
		private sealed class Span
		{
			internal string Text;
			internal Color128 Color;
		}

		private sealed class VisualLine
		{
			internal readonly List<Span> Spans = new List<Span>();
		}

		private string text = string.Empty;
		private readonly List<VisualLine> visualLines = new List<VisualLine>();
		private bool layoutDirty = true;
		private float lastWidth = -1f;

		public OpenGlFont Font;
		public Color128 DefaultColor = GLTheme.Text;
		public bool BbCodeEnabled = true;
		public float Padding = 4f;
		public float LineGap = 2f;
		public double Step = 24.0;
		public double ScrollOffset;

		public string Text
		{
			get => text;
			set
			{
				text = value ?? string.Empty;
				ScrollOffset = 0.0;
				layoutDirty = true;
			}
		}

		public override bool HandlesMouseWheel => true;

		public GLRichTextLabel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Font = Renderer.Fonts.NormalFont;
			Size = new Vector2(240f, 120f);
			BackgroundColor = new Color128(0f, 0f, 0f, 0f);
		}

		public void Clear() => Text = string.Empty;

		public void AppendText(string value) => Text += value ?? string.Empty;

		private double LineHeight => System.Math.Max(1.0, GLTextUtils.MeasureHeight(Font, "Hg") + LineGap);

		private double MaxScroll => System.Math.Max(0.0, visualLines.Count * LineHeight - Size.Y);

		public void ScrollBy(double delta)
		{
			ScrollOffset += delta;
			ClampScroll();
		}

		private void ClampScroll()
		{
			if (ScrollOffset < 0.0) ScrollOffset = 0.0;
			double max = MaxScroll;
			if (ScrollOffset > max) ScrollOffset = max;
		}

		/// <summary>Rebuilds wrapped lines from the current text and control width.</summary>
		public void Rebuild()
		{
			visualLines.Clear();
			string normalized = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
			string[] rawLines = normalized.Split('\n');
			float available = System.Math.Max(0f, (float)Size.X - Padding * 2f);
			for (int i = 0; i < rawLines.Length; i++)
			{
				List<Span> parsed = ParseMarkup(rawLines[i], DefaultColor);
				WrapSpans(parsed, available);
			}
			if (visualLines.Count == 0) visualLines.Add(new VisualLine());
			lastWidth = (float)Size.X;
			layoutDirty = false;
			ClampScroll();
		}

		private void WrapSpans(List<Span> parsed, float maxWidth)
		{
			if (parsed.Count == 0)
			{
				visualLines.Add(new VisualLine());
				return;
			}

			VisualLine current = new VisualLine();
			float width = 0f;
			for (int i = 0; i < parsed.Count; i++)
			{
				string[] words = parsed[i].Text.Split(' ');
				for (int j = 0; j < words.Length; j++)
				{
					string token = words[j];
					if (j < words.Length - 1) token += " ";
					if (token.Length == 0) continue;

					float tokenWidth = GLTextUtils.MeasureWidth(Font, token);
					if (maxWidth > 0f && tokenWidth > maxWidth)
					{
						token = GLTextUtils.Truncate(Font, token, maxWidth);
						tokenWidth = GLTextUtils.MeasureWidth(Font, token);
					}

					if (current.Spans.Count > 0 && maxWidth > 0f && width + tokenWidth > maxWidth)
					{
						visualLines.Add(current);
						current = new VisualLine();
						width = 0f;
					}

					current.Spans.Add(new Span { Text = token, Color = parsed[i].Color });
					width += tokenWidth;
				}
			}
			visualLines.Add(current);
		}

		private List<Span> ParseMarkup(string line, Color128 baseColor)
		{
			var result = new List<Span>();
			var colors = new Stack<Color128>();
			Color128 currentColor = baseColor;
			int index = 0;

			while (index < line.Length)
			{
				int open = line.IndexOf('[', index);
				if (open < 0)
				{
					AddSpan(result, line.Substring(index), currentColor);
					break;
				}
				if (open > index) AddSpan(result, line.Substring(index, open - index), currentColor);

				int close = line.IndexOf(']', open + 1);
				if (close < 0)
				{
					AddSpan(result, line.Substring(open), currentColor);
					break;
				}

				if (BbCodeEnabled)
				{
					string tag = line.Substring(open + 1, close - open - 1).Trim();
					string lower = tag.ToLowerInvariant();
					if (lower.StartsWith("color=", StringComparison.Ordinal))
					{
						Color128 parsedColor;
						if (TryParseColor(tag.Substring(6), out parsedColor))
						{
							colors.Push(currentColor);
							currentColor = parsedColor;
						}
					}
					else if (lower == "/color")
					{
						if (colors.Count > 0) currentColor = colors.Pop();
					}
				}
				index = close + 1;
			}
			return result;
		}

		private static void AddSpan(List<Span> target, string value, Color128 color)
		{
			if (string.IsNullOrEmpty(value)) return;
			target.Add(new Span { Text = value, Color = color });
		}

		private static bool TryParseColor(string value, out Color128 color)
		{
			color = Color128.White;
			string hex = (value ?? string.Empty).Trim();
			if (hex.StartsWith("#", StringComparison.Ordinal)) hex = hex.Substring(1);
			if (hex.Length == 6) hex = "FF" + hex;
			if (hex.Length != 8) return false;

			byte a, r, g, b;
			if (!byte.TryParse(hex.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out a)) return false;
			if (!byte.TryParse(hex.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)) return false;
			if (!byte.TryParse(hex.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)) return false;
			if (!byte.TryParse(hex.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b)) return false;
			color = new Color128(r / 255f, g / 255f, b / 255f, a / 255f);
			return true;
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			if (layoutDirty || System.Math.Abs(lastWidth - Size.X) > 0.5f) Rebuild();
			ClampScroll();

			double lineHeight = LineHeight;
			int first = System.Math.Max(0, (int)(ScrollOffset / lineHeight));
			double firstOffset = ScrollOffset - first * lineHeight;
			double bottom = Location.Y + Size.Y;

			for (int i = first; i < visualLines.Count; i++)
			{
				float y = (float)(Location.Y + Padding - firstOffset + (i - first) * lineHeight);
				if (y > bottom) break;
				float x = (float)Location.X + Padding;
				List<Span> spans = visualLines[i].Spans;
				for (int j = 0; j < spans.Count; j++)
				{
					Renderer.OpenGlString.Draw(Font, spans[j].Text, new Vector2(x, y), TextAlignment.TopLeft, spans[j].Color);
					x += GLTextUtils.MeasureWidth(Font, spans[j].Text);
				}
			}
		}

		public override void MouseWheel(int delta)
		{
			ScrollBy(-delta * Step);
		}

		public override void KeyDown(Key key)
		{
			switch (key)
			{
				case Key.Up:
					ScrollBy(-Step);
					break;
				case Key.Down:
					ScrollBy(Step);
					break;
				case Key.PageUp:
					ScrollBy(-Size.Y);
					break;
				case Key.PageDown:
					ScrollBy(Size.Y);
					break;
				case Key.Home:
					ScrollOffset = 0.0;
					ClampScroll();
					break;
				case Key.End:
					ScrollOffset = MaxScroll;
					ClampScroll();
					break;
			}
		}
	}
}
