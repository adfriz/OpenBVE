using OpenBveApi.Math;
using OpenBveApi.Colors;
using System;
using OpenBveApi.Graphics;

namespace LibRender2.Primitives
{
        public class GLNumericUpDown : GLControl
        {
                public float Value = 0f;
                public float Minimum = 0f;
                public float Maximum = 100f;
                public float Increment = 1f;
                /// <summary>Numeric format string for the displayed and edited value</summary>
                public string ValueFormat = "0.##";
                /// <summary>Rejects decimal input and rounds committed values to whole numbers.</summary>
                public bool IntegerOnly = false;
                public EventHandler ValueChanged;

                private bool upPressed = false;
                private bool downPressed = false;
                public bool IsEditing = false;
                private string currentInputString = "";

                public GLNumericUpDown(BaseRenderer renderer) : base(renderer)
                {
                        IsVisible = true;
                        Size = new Vector2(120, 24);
                        SetThemeBackground(() => GLTheme.ControlBackground);
                }

                /// <summary>Godot minimum size: value text plus the +/- buttons, one row tall.</summary>
                public override Vector2 GetMinimumSize()
                {
                        if (Renderer == null) return new Vector2(120.0, 24.0);
                        return new Vector2(DesiredWidth, 24.0);
                }

                /// <summary>Wide enough for the value text plus the +/- buttons</summary>
                public override float DesiredWidth
                {
                        get
                        {
                                var font = Renderer.Fonts.NormalFont;
                                float w = GLTextUtils.MeasureWidth(font, Value.ToString(ValueFormat));
                                w = System.Math.Max(w, GLTextUtils.MeasureWidth(font, Minimum.ToString(ValueFormat)));
                                w = System.Math.Max(w, GLTextUtils.MeasureWidth(font, Maximum.ToString(ValueFormat)));
                                return 8f + w + 8f + 34f;
                        }
                }

                public override void Draw()
                {
                        if (!IsVisible) return;
                        bool dimmed = !Enabled;
                        Color128 fieldBg = dimmed ? GLTheme.PanelBackground
                                : IsPressed ? GLTheme.ControlHover : BackgroundColor;
                        Renderer.Rectangle.DrawRounded(null, GlobalLocation, new Vector2(Size.X - 34, Size.Y), 6f, fieldBg);

                        // Draw active/edit border
                        Color128 borderColor = dimmed ? GLTheme.ControlBorder
                                : IsEditing ? Color128.Orange : GLTheme.Accent;
                        Renderer.Rectangle.DrawRounded(null, GlobalLocation, new Vector2(Size.X - 34, 1.0), 4f, borderColor);

                        string textToDraw = IsEditing ? currentInputString + "|" : Value.ToString(ValueFormat);
                        Color128 numTextColor = dimmed ? GLTheme.DimmedText : GLTheme.Text;
                        Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, textToDraw, new Vector2(GlobalLocation.X + 8, GlobalLocation.Y + 2), TextAlignment.TopLeft, numTextColor);

                        Vector2 upLoc = new Vector2(GlobalLocation.X + Size.X - 32, GlobalLocation.Y);
                        Vector2 downLoc = new Vector2(GlobalLocation.X + Size.X - 16, GlobalLocation.Y);

                        // Draw Up (+) button
                        Color128 upBg = dimmed ? GLTheme.PanelBackground : upPressed ? Color128.Orange : GLTheme.ControlHover;
                        Renderer.Rectangle.Draw(null, upLoc, new Vector2(15, Size.Y), upBg);
                        float plusX = (float)(upLoc.X + (15 - 7) / 2);
                        float plusY = (float)(upLoc.Y + (Size.Y - 7) / 2);
                        Renderer.Rectangle.Draw(null, new Vector2(plusX, plusY + 3), new Vector2(7, 1), numTextColor);
                        Renderer.Rectangle.Draw(null, new Vector2(plusX + 3, plusY), new Vector2(1, 7), numTextColor);

                        // Draw Down (-) button
                        Color128 downBg = dimmed ? GLTheme.PanelBackground : downPressed ? Color128.Orange : GLTheme.ControlHover;
                        Renderer.Rectangle.Draw(null, downLoc, new Vector2(15, Size.Y), downBg);
                        float minusX = (float)(downLoc.X + (15 - 7) / 2);
                        float minusY = (float)(downLoc.Y + (Size.Y - 1) / 2);
                        Renderer.Rectangle.Draw(null, new Vector2(minusX, minusY), new Vector2(7, 1), numTextColor);

                        if (!dimmed) DrawFocusRing();
                }

                public override void OnActivate()
                {
                        if (!Enabled) return;
                        if (!IsEditing)
                        {
                                IsEditing = true;
                                currentInputString = Value.ToString(ValueFormat, System.Globalization.CultureInfo.CurrentCulture);
                                FocusedControl = this;
                        }
                }

                public override bool OnAdjust(int direction)
                {
                        if (!Enabled) return false;
                        CommitEdit();
                        Value = ClampHelper.Clamp(Value + direction * Increment, Minimum, Maximum);
                        ValueChanged?.Invoke(this, EventArgs.Empty);
                        return true;
                }

                public override void MouseMove(int x, int y)
                {
                        if (!IsVisible) return;
                        CurrentlySelected = (x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y);
                }

                public override void MouseDown(int x, int y)
                {
                        if (!IsVisible || !Enabled) return;
                        Vector2 upLoc = new Vector2(GlobalLocation.X + Size.X - 32, GlobalLocation.Y);
                        Vector2 downLoc = new Vector2(GlobalLocation.X + Size.X - 16, GlobalLocation.Y);

                        if (x >= upLoc.X && x <= upLoc.X + 15 && y >= upLoc.Y && y <= upLoc.Y + Size.Y)
                        {
                                CommitEdit();
                                upPressed = true;
                                IsPressed = true;
                                Value = System.Math.Min(Maximum, Value + Increment);
                                ValueChanged?.Invoke(this, EventArgs.Empty);
                                OnClick?.Invoke(this, EventArgs.Empty);
                        }
                        else if (x >= downLoc.X && x <= downLoc.X + 15 && y >= downLoc.Y && y <= downLoc.Y + Size.Y)
                        {
                                CommitEdit();
                                downPressed = true;
                                IsPressed = true;
                                Value = System.Math.Max(Minimum, Value - Increment);
                                ValueChanged?.Invoke(this, EventArgs.Empty);
                                OnClick?.Invoke(this, EventArgs.Empty);
                        }
                        else if (x >= GlobalLocation.X && x < GlobalLocation.X + Size.X - 32 && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y)
                        {
                                if (!IsEditing)
                                {
                                        if (FocusedControl != null && FocusedControl != this && FocusedControl is GLNumericUpDown otherNum)
                                        {
                                                otherNum.CommitEdit();
                                        }
                                        IsEditing = true;
                                        currentInputString = Value.ToString(ValueFormat, System.Globalization.CultureInfo.CurrentCulture);
                                        FocusedControl = this;
                                }
                        }
                        else
                        {
                                CommitEdit();
                        }
                }

                public override void MouseUp(int x, int y)
                {
                        upPressed = false;
                        downPressed = false;
                        IsPressed = false;
                }

                public void CommitEdit()
                {
                        if (!IsEditing) return;
                        string text = currentInputString.Replace(',', '.');
                        float parsed;
                        if (GLTextUtils.IsValidNumber(text, IntegerOnly) &&
                            float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out parsed))
                        {
                                if (IntegerOnly) parsed = (float)System.Math.Round(parsed);
                                Value = ClampHelper.Clamp(parsed, Minimum, Maximum);
                                ValueChanged?.Invoke(this, EventArgs.Empty);
                                OnClick?.Invoke(this, EventArgs.Empty);
                        }
                        IsEditing = false;
                        if (FocusedControl == this)
                        {
                                FocusedControl = null;
                        }
                }

                public override void KeyDown(OpenBveApi.Input.Key key)
                {
                        if (!IsEditing) return;

                        if (key == OpenBveApi.Input.Key.Escape)
                        {
                                IsEditing = false;
                                if (FocusedControl == this) FocusedControl = null;
                                return;
                        }

                        if (key == OpenBveApi.Input.Key.Enter || key == OpenBveApi.Input.Key.KeypadEnter)
                        {
                                CommitEdit();
                                return;
                        }

                        if (key == OpenBveApi.Input.Key.BackSpace)
                        {
                                if (currentInputString.Length > 0)
                                {
                                        currentInputString = currentInputString.Substring(0, currentInputString.Length - 1);
                                }
                                return;
                        }

                        string charToAdd = "";
                        if (key >= OpenBveApi.Input.Key.Number0 && key <= OpenBveApi.Input.Key.Number9)
                        {
                                charToAdd = ((int)(key - OpenBveApi.Input.Key.Number0)).ToString();
                        }
                        else if (key >= OpenBveApi.Input.Key.Keypad0 && key <= OpenBveApi.Input.Key.Keypad9)
                        {
                                charToAdd = ((int)(key - OpenBveApi.Input.Key.Keypad0)).ToString();
                        }
                        else if (key == OpenBveApi.Input.Key.Period || key == OpenBveApi.Input.Key.KeypadPeriod || key == OpenBveApi.Input.Key.Comma)
                        {
                                charToAdd = System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
                        }
                        else if (key == OpenBveApi.Input.Key.Minus || key == OpenBveApi.Input.Key.KeypadMinus)
                        {
                                charToAdd = "-";
                        }

                        if (charToAdd.Length == 0) return;
                        string candidate = currentInputString + charToAdd;
                        if (GLTextUtils.IsValidNumber(candidate, IntegerOnly)) currentInputString = candidate;
                }
        }
}

