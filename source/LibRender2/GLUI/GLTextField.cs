using System;
using LibRender2.Text;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using Key = OpenBveApi.Input.Key;

namespace LibRender2.Primitives
{
	/// <summary>A reusable single-line text field with caret, selection and character input.</summary>
	public class GLTextField : GLControl
	{
		public float Border = 6f;

		private string text = string.Empty;
		private int caret;
		private int selectionAnchor = -1;
		private float scrollX;

		/// <summary>Text shown when the field is empty.</summary>
		public string Placeholder = string.Empty;

		/// <summary>Maximum number of characters. Zero means no limit.</summary>
		public int MaxLength;

		/// <summary>Raised whenever the text changes.</summary>
		public EventHandler OnTextChanged;

		/// <summary>Raised when Enter is pressed while the field is focused.</summary>
		public EventHandler OnCommit;

		public string Text
		{
			get => text;
			set
			{
				text = value ?? string.Empty;
				caret = text.Length;
				selectionAnchor = -1;
				scrollX = 0f;
			}
		}

		public int Caret => caret;

		public bool HasSelection => selectionAnchor >= 0 && selectionAnchor != caret;

		public int SelectionMin => HasSelection ? System.Math.Min(selectionAnchor, caret) : caret;

		public int SelectionMax => HasSelection ? System.Math.Max(selectionAnchor, caret) : caret;

		public GLTextField(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(200, 28);
			SetThemeBackground(() => StyleColor(GLStyleKey.ControlBackground, () => GLTheme.ControlBackground));
		}

		private float MeasurePrefix(int length)
		{
			return length <= 0 ? 0f : GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, text.Substring(0, System.Math.Min(length, text.Length)));
		}

		private void UpdateScroll()
		{
			float available = (float)System.Math.Max(0.0, Size.X - Border * 2 - 2);
			float before = MeasurePrefix(caret);
			if (before - scrollX > available) scrollX = before - available;
			else if (before < scrollX) scrollX = before;
			if (scrollX < 0f) scrollX = 0f;
		}

		private int CaretAt(int x)
		{
			float local = (float)(x - GlobalLocation.X - Border) + scrollX;
			if (local <= 0f) return 0;
			for (int i = 1; i <= text.Length; i++)
			{
				if (MeasurePrefix(i) >= local) return i - 1;
			}
			return text.Length;
		}

		private void ReplaceSelection(string value)
		{
			if (MaxLength > 0 && text.Length - (SelectionMax - SelectionMin) + value.Length > MaxLength) return;
			string next = text.Remove(SelectionMin, SelectionMax - SelectionMin).Insert(SelectionMin, value);
			if (next == text) return;
			text = next;
			caret = SelectionMin + value.Length;
			selectionAnchor = -1;
			OnTextChanged?.Invoke(this, EventArgs.Empty);
		}

		public void SelectAll()
		{
			selectionAnchor = 0;
			caret = text.Length;
		}

		public void Clear()
		{
			Text = string.Empty;
			OnTextChanged?.Invoke(this, EventArgs.Empty);
		}

		/// <summary>Fires the commit handler (same as pressing Enter) without requiring the field to be focused.</summary>
		public void Commit()
		{
			OnCommit?.Invoke(this, EventArgs.Empty);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Renderer.Rectangle.DrawRounded(null, GlobalLocation, Size, GetThemeCornerRadius(), BackgroundColor);
			Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(Size.X, 1f), StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder));

			bool empty = string.IsNullOrEmpty(text);
			float x = (float)(GlobalLocation.X + Border) - scrollX;
			float y = (float)(GlobalLocation.Y + 4f);
			if (HasSelection && !empty)
			{
				float start = MeasurePrefix(SelectionMin);
				float width = MeasurePrefix(SelectionMax) - start;
				Renderer.Rectangle.Draw(null, new Vector2(x + start, y), new Vector2(width, Size.Y - 8f), StyleColor(GLStyleKey.AccentPress, () => GLTheme.AccentPress));
			}
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, empty ? Placeholder : text,
				new Vector2(x, y), TextAlignment.TopLeft, empty ? StyleColor(GLStyleKey.DimmedText, () => GLTheme.DimmedText) : StyleColor(GLStyleKey.Text, () => GLTheme.Text));

			if (FocusedControl == this)
			{
				Renderer.Rectangle.Draw(null, new Vector2(x + MeasurePrefix(caret), y), new Vector2(1.5f, Size.Y - 8f), StyleColor(GLStyleKey.Accent, () => GLTheme.Accent));
			}
			DrawFocusRing();
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			FocusedControl = this;
			int target = CaretAt(x);
			if (SilkNet.SilkInputState.IsShiftPressed())
			{
				if (selectionAnchor < 0) selectionAnchor = caret;
				caret = target;
			}
			else
			{
				selectionAnchor = -1;
				caret = target;
			}
		}

		public override void KeyDown(OpenBveApi.Input.Key key)
		{
			if (!IsVisible || !Enabled) return;
			bool shift = SilkNet.SilkInputState.IsShiftPressed();
			bool control = SilkNet.SilkInputState.IsControlPressed();

			if (control && key == Key.A)
			{
				SelectAll();
				return;
			}
			if (key == Key.Left || key == Key.Right)
			{
				if (HasSelection)
				{
					caret = key == Key.Left ? SelectionMin : SelectionMax;
					selectionAnchor = -1;
				}
				else
				{
					caret = ClampHelper.Clamp(caret + (key == Key.Left ? -1 : 1), 0, text.Length);
				}
				UpdateScroll();
				return;
			}
			if (key == Key.Home || key == Key.End)
			{
				int previous = caret;
				caret = key == Key.Home ? 0 : text.Length;
				if (shift)
				{
					if (selectionAnchor < 0) selectionAnchor = previous;
				}
				else
				{
					selectionAnchor = -1;
				}
				UpdateScroll();
				return;
			}
			if (key == Key.BackSpace || key == Key.Delete)
			{
				int start = HasSelection ? SelectionMin : (key == Key.BackSpace ? caret - 1 : caret);
				int count = HasSelection ? SelectionMax - SelectionMin : 1;
				if (start < 0 || start >= text.Length || count <= 0) return;
				text = text.Remove(start, count);
				caret = start;
				selectionAnchor = -1;
				UpdateScroll();
				OnTextChanged?.Invoke(this, EventArgs.Empty);
				return;
			}
			if (key == Key.Enter || key == Key.KeypadEnter)
			{
				OnCommit?.Invoke(this, EventArgs.Empty);
				return;
			}
			if (key == Key.Escape)
			{
				if (FocusedControl == this) FocusedControl = null;
				return;
			}
			string character = KeyToCharacter(key, shift);
			if (character.Length > 0) ReplaceSelection(character);
			UpdateScroll();
		}

		internal static string KeyToCharacter(OpenBveApi.Input.Key key, bool shift)
		{
			if (key >= Key.A && key <= Key.Z)
			{
				char letter = (char)('a' + (int)(key - Key.A));
				return shift ? char.ToUpperInvariant(letter).ToString() : letter.ToString();
			}
			if (key >= Key.Number0 && key <= Key.Number9)
			{
				int digit = (int)(key - Key.Number0);
				return shift ? ")!@#$%^&*(".Substring(digit, 1) : digit.ToString();
			}
			if (key >= Key.Keypad0 && key <= Key.Keypad9) return ((int)(key - Key.Keypad0)).ToString();
			switch (key)
			{
				case Key.Space: return " ";
				case Key.Minus: return shift ? "_" : "-";
				case Key.Plus: return "+";
				case Key.Period: return shift ? ">" : ".";
				case Key.Comma: return shift ? "<" : ",";
				case Key.Slash: return shift ? "?" : "/";
				case Key.BackSlash: return shift ? "|" : "\\";
				case Key.Semicolon: return shift ? ":" : ";";
				case Key.Quote: return shift ? "\"" : "'";
				case Key.KeypadDivide: return "/";
				case Key.KeypadMultiply: return "*";
				case Key.KeypadPlus: return "+";
				case Key.KeypadMinus: return "-";
				case Key.KeypadPeriod: return ".";
				default: return string.Empty;
			}
		}
	}
}

