using System;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenTK.Input;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A Blender-style number field: drag to scrub, click to type, hover arrows to step.
	/// The fill bar doubles as a slider, so one control covers both input styles.
	/// </summary>
	public class GLScrubControl : GLControl
	{
		public float Value = 0f;
		public float Minimum = 0f;
		public float Maximum = 100f;
		public float Increment = 1f;
		public string ValueFormat = "0.00";
		/// <summary>Rejects decimal input and rounds scrubbed values to whole numbers.</summary>
		public bool IntegerOnly = false;
		public bool ShowSlider = true;
		public bool IsEditing = false;
		/// <summary>Insertion point inside the edited text.</summary>
		public int Caret { get; private set; }
		public EventHandler ValueChanged;

		private const float ArrowWidth = 14f;
		private const float DragThreshold = 3f;
		private string input = "";
		private bool dragging;
		private bool moved;
		private bool replaceOnNextKey;
		private int hoveredArrow = -1;
		private int pressedArrow = -1;
		private float pressX;
		private float startValue;

		public GLScrubControl(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(160f, 24f);
			BackgroundColor = GLTheme.ControlBackground;
		}

		public override float DesiredWidth => 140f;

		/// <summary>True once a press has turned into a real scrub drag.</summary>
		public bool IsScrubbing => dragging && moved;

		/// <summary>Step arrows are only shown while hovering and not scrubbing or typing.</summary>
		public bool ShowStepArrows => CurrentlySelected && Enabled && !IsEditing && !IsScrubbing;

		private void SetValue(float value, bool notify = true)
		{
			if (IntegerOnly) value = (float)Math.Round(value);
			float clamped = Math.Max(Minimum, Math.Min(Maximum, value));
			if (clamped == Value) return;
			Value = clamped;
			if (notify)
			{
				ValueChanged?.Invoke(this, EventArgs.Empty);
				OnClick?.Invoke(this, EventArgs.Empty);
			}
		}

		private void Step(float direction)
		{
			CommitEdit();
			SetValue(Value + direction * Increment);
		}

		public void CommitEdit()
		{
			if (!IsEditing) return;
			string text = input.Replace(',', '.');
			float parsed;
			if (GLTextUtils.IsValidNumber(text, IntegerOnly) &&
				float.TryParse(text, System.Globalization.NumberStyles.Float,
					System.Globalization.CultureInfo.InvariantCulture, out parsed))
			{
				SetValue(parsed);
			}
			IsEditing = false;
			if (FocusedControl == this) FocusedControl = null;
		}

		private void BeginEdit()
		{
			CommitOtherField();
			IsEditing = true;
			input = Value.ToString(ValueFormat, System.Globalization.CultureInfo.CurrentCulture);
			Caret = input.Length;
			replaceOnNextKey = true;
			FocusedControl = this;
		}

		private void CommitOtherField()
		{
			GLControl focused = FocusedControl;
			if (focused == null || focused == this) return;
			GLNumericUpDown number = focused as GLNumericUpDown;
			if (number != null) number.CommitEdit();
			GLScrubControl scrub = focused as GLScrubControl;
			if (scrub != null) scrub.CommitEdit();
		}

		private float TextWidth(string text)
		{
			if (Renderer == null || Renderer.Fonts == null) return 0f;
			return GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, text);
		}

		private float TextStartX(string text)
		{
			return (float)System.Math.Max(Location.X, Location.X + (Size.X - TextWidth(text)) * 0.5);
		}

		/// <summary>Closest insertion point to a screen X, measured per glyph when a font is available.</summary>
		private int CaretFromX(int x)
		{
			if (string.IsNullOrEmpty(input)) return 0;
			float start = TextStartX(input);
			if (Renderer == null || Renderer.Fonts == null)
			{
				float step = (float)(Size.X / (input.Length + 1f));
				int rough = (int)System.Math.Round((x - start) / step);
				return System.Math.Max(0, System.Math.Min(input.Length, rough));
			}
			float cursor = start;
			float bestDistance = float.MaxValue;
			int best = input.Length;
			for (int i = 0; i <= input.Length; i++)
			{
				float distance = System.Math.Abs(x - cursor);
				if (distance < bestDistance)
				{
					bestDistance = distance;
					best = i;
				}
				if (i < input.Length) cursor += GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, input[i].ToString());
			}
			return best;
		}

		private bool InArrowZone(int x, bool left, bool hovered)
		{
			if (!hovered) return false;
			return left
				? x >= Location.X && x < Location.X + ArrowWidth
				: x > Location.X + Size.X - ArrowWidth && x <= Location.X + Size.X;
		}

		public override void MouseMove(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			CurrentlySelected = x >= Location.X && x <= Location.X + Size.X && y >= Location.Y && y <= Location.Y + Size.Y;
			hoveredArrow = InArrowZone(x, true, CurrentlySelected) ? 0 : InArrowZone(x, false, CurrentlySelected) ? 1 : -1;
			if (!dragging) return;

			float delta = x - pressX;
			if (!moved && Math.Abs(delta) < DragThreshold) return;
			moved = true;

			double track = Math.Max(1.0, Size.X - ArrowWidth * 2);
			float perPixel = (float)((Maximum - Minimum) / track);
			float next = startValue + delta * perPixel;
			var keys = Keyboard.GetState();
			if (keys.IsKeyDown(Key.LShift) || keys.IsKeyDown(Key.RShift)) next = startValue + delta * perPixel * 0.1f;
			if (keys.IsKeyDown(Key.LControl) || keys.IsKeyDown(Key.RControl))
			{
				next = (float)Math.Round(next / Increment) * Increment;
			}
			SetValue(next);
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			bool hovered = x >= Location.X && x <= Location.X + Size.X && y >= Location.Y && y <= Location.Y + Size.Y;
			if (!hovered)
			{
				CommitEdit();
				return;
			}
			if (InArrowZone(x, true, hovered))
			{
				pressedArrow = 0;
				Step(-1f);
				return;
			}
			if (InArrowZone(x, false, hovered))
			{
				pressedArrow = 1;
				Step(1f);
				return;
			}
			if (IsEditing)
			{
				Caret = CaretFromX(x);
				replaceOnNextKey = false;
				FocusedControl = this;
				return;
			}
			CommitEdit();
			hoveredArrow = -1;
			pressedArrow = -1;
			dragging = true;
			moved = false;
			pressX = x;
			startValue = Value;
			IsPressed = true;
		}

		public override void MouseUp(int x, int y)
		{
			if (dragging && !moved) BeginEdit();
			dragging = false;
			moved = false;
			pressedArrow = -1;
			IsPressed = false;
		}

		public override void ClearHover()
		{
			base.ClearHover();
			hoveredArrow = -1;
			pressedArrow = -1;
		}

		public override void KeyDown(Key key)
		{
			if (!IsEditing) return;
			if (key == Key.Escape)
			{
				IsEditing = false;
				if (FocusedControl == this) FocusedControl = null;
				return;
			}
			if (key == Key.Enter || key == Key.KeypadEnter)
			{
				CommitEdit();
				return;
			}
			if (key == Key.Left) { replaceOnNextKey = false; if (Caret > 0) Caret--; return; }
			if (key == Key.Right) { replaceOnNextKey = false; if (Caret < input.Length) Caret++; return; }
			if (key == Key.Home) { replaceOnNextKey = false; Caret = 0; return; }
			if (key == Key.End) { replaceOnNextKey = false; Caret = input.Length; return; }
			if (key == Key.BackSpace)
			{
				if (Caret > 0)
				{
					input = input.Remove(Caret - 1, 1);
					Caret--;
				}
				replaceOnNextKey = false;
				return;
			}
			if (key == Key.Delete)
			{
				if (Caret < input.Length) input = input.Remove(Caret, 1);
				replaceOnNextKey = false;
				return;
			}
			string character = "";
			if (key >= Key.Number0 && key <= Key.Number9)
			{
				character = ((int)(key - Key.Number0)).ToString();
			}
			else if (key >= Key.Keypad0 && key <= Key.Keypad9)
			{
				character = ((int)(key - Key.Keypad0)).ToString();
			}
			else if (key == Key.Period || key == Key.KeypadPeriod || key == Key.Comma)
			{
				character = System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
			}
			else if (key == Key.Minus || key == Key.KeypadMinus)
			{
				character = "-";
			}
			if (character.Length == 0) return;
			if (replaceOnNextKey)
			{
				input = "";
				Caret = 0;
				replaceOnNextKey = false;
			}
			string candidate = input.Insert(Caret, character);
			if (!GLTextUtils.IsValidNumber(candidate, IntegerOnly)) return;
			input = candidate;
			Caret++;
		}

		private static void DrawArrow(BaseRenderer renderer, bool left, double x, double y, Color128 color)
		{
			int[] widths = { 1, 3, 5, 7, 5, 3, 1 };
			for (int row = 0; row < widths.Length; row++)
			{
				double px = left ? x + (7 - widths[row]) : x;
				renderer.Rectangle.Draw(null, new Vector2(px, y + row), new Vector2(widths[row], 1f), color);
			}
		}

		private GLButtonState ArrowState(int index)
		{
			if (!Enabled) return GLButtonState.Disabled;
			if (pressedArrow == index) return hoveredArrow == index ? GLButtonState.HoverPressed : GLButtonState.Pressed;
			if (hoveredArrow == index) return GLButtonState.Hover;
			return GLButtonState.Normal;
		}

		private void DrawArrowButton(bool left, GLButtonState state)
		{
			double x = left ? Location.X : Location.X + Size.X - ArrowWidth;
			Color128 background = GLTheme.WithAlpha(GLTheme.Icon, 0.12f);
			Color128 border = GLTheme.ControlBorder;
			Color128 arrow = GLTheme.Icon;
			switch (state)
			{
				case GLButtonState.Disabled:
					background = GLTheme.WithAlpha(GLTheme.Icon, 0.04f);
					arrow = GLTheme.DimmedText;
					break;
				case GLButtonState.Hover:
					background = GLTheme.WithAlpha(GLTheme.Accent, 0.45f);
					border = GLTheme.AccentHover;
					arrow = Color128.White;
					break;
				case GLButtonState.Pressed:
					background = GLTheme.WithAlpha(GLTheme.AccentPress, 0.5f);
					arrow = Color128.White;
					break;
				case GLButtonState.HoverPressed:
					background = GLTheme.WithAlpha(GLTheme.AccentPress, 0.65f);
					border = GLTheme.AccentHover;
					arrow = Color128.White;
					break;
			}
			Renderer.Rectangle.DrawRounded(null, new Vector2(x, Location.Y), new Vector2(ArrowWidth, Size.Y), 4f, background);
			Renderer.Rectangle.DrawRounded(null, new Vector2(x, Location.Y + Size.Y - 1f), new Vector2(ArrowWidth, 1f), 3f, border);
			DrawArrow(Renderer, left, x + (left ? 4 : 5), Location.Y + (Size.Y - 7) * 0.5, arrow);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			bool dimmed = !Enabled;
			Color128 background = dimmed ? GLTheme.PanelBackground : CurrentlySelected ? GLTheme.ControlHover : BackgroundColor;
			Renderer.Rectangle.DrawRounded(null, Location, Size, 6f, background);

			if (ShowSlider && !dimmed && Maximum > Minimum)
			{
				float ratio = (Value - Minimum) / (Maximum - Minimum);
				Renderer.Rectangle.DrawRounded(null, Location, new Vector2(Size.X * ratio, Size.Y), 6f,
					GLTheme.WithAlpha(GLTheme.Accent, CurrentlySelected ? 0.45f : 0.35f));
			}

			Color128 border = dimmed ? GLTheme.ControlBorder
				: IsEditing ? Color128.Orange
				: CurrentlySelected ? GLTheme.AccentHover : GLTheme.Accent;
			Renderer.Rectangle.DrawRounded(null, Location, new Vector2(Size.X, 1f), 4f, border);

			string text = IsEditing ? input.Insert(Caret, "|") : Value.ToString(ValueFormat, System.Globalization.CultureInfo.CurrentCulture);
			Color128 textColor = dimmed ? GLTheme.DimmedText : Color128.White;
			float textX = TextStartX(text);
			float textY = (float)(Location.Y + (Size.Y - GLTextUtils.MeasureHeight(Renderer.Fonts.NormalFont, text)) * 0.5);
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, text,
				new Vector2(textX, textY), TextAlignment.TopLeft, textColor);

			if (ShowStepArrows)
			{
				DrawArrowButton(true, ArrowState(0));
				DrawArrowButton(false, ArrowState(1));
			}
			if (!dimmed) DrawFocusRing();
		}
	}
}
