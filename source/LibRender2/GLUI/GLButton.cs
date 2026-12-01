using System;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
        /// <summary>A themed GL button with Godot-style normal, hover, press, toggle and disabled states</summary>
        public class GLButton : GLControl
        {
                public string Text = "";
                /// <summary>Truncates the label with an ellipsis when the button is too narrow.</summary>
                public bool TruncateText = false;
                /// <summary>Minimum space kept on each side of a truncated label.</summary>
                public float TextPadding = 4f;

                private Color128? normalColor;
                private Color128? hoverColor;
                private Color128? pressColor;
                private Color128? checkedColor;
                private Color128? disabledColor;
                private Color128? borderColor;
                private Color128? textColor;

                /// <summary>Defaults to the active theme and follows palette changes until explicitly set.</summary>
                public Color128 NormalColor { get => normalColor ?? GLTheme.Accent; set => normalColor = value; }
                public Color128 HoverColor { get => hoverColor ?? GLTheme.AccentHover; set => hoverColor = value; }
                public Color128 PressColor { get => pressColor ?? GLTheme.AccentPress; set => pressColor = value; }
                public Color128 CheckedColor { get => checkedColor ?? GLTheme.AccentPress; set => checkedColor = value; }
                public Color128 DisabledColor { get => disabledColor ?? GLTheme.DisabledColor; set => disabledColor = value; }
                public Color128 BorderColor { get => borderColor ?? GLTheme.ControlBorder; set => borderColor = value; }
                public Color128 TextColor { get => textColor ?? GLTheme.Text; set => textColor = value; }
                public float BorderThickness = 1f;
                public bool Flat = false;

                /// <summary>Corner rounding. Zero keeps the classic square look.</summary>
                public float CornerRadius = 0f;

                /// <summary>Multiplies the background alpha. 0 makes the background fully transparent.</summary>
                public float BackgroundAlpha = 1f;

                /// <summary>Granular border control. Default draws only the top edge, matching the original style.</summary>
                public bool DrawBorder = true;
                public bool BorderTop = true;
                public bool BorderBottom;
                public bool BorderLeft;
                public bool BorderRight;

                /// <summary>Lightweight drop shadow: one offset quad, no blur.</summary>
                public bool DropShadow;
                public float ShadowOffsetX = 2f;
                public float ShadowOffsetY = 2f;
                public float ShadowAlpha = 0.35f;

                private Color128? shadowColor;
                public Color128 ShadowColor { get => shadowColor ?? GLTheme.ShadowColor; set => shadowColor = value; }

                /// <summary>When true, activation toggles Checked instead of firing once.</summary>
                public bool ToggleMode = false;
                /// <summary>Radio behaviour: activation always checks the button instead of unchecking it.</summary>
                public bool RadioMode = false;
                public bool Checked = false;

                /// <summary>Current visual state, recalculated on input and draw.</summary>
                public GLButtonState State { get; private set; } = GLButtonState.Normal;
                public GLSignal<GLButtonState> StateChanged { get; } = new GLSignal<GLButtonState>();
                public GLSignal<bool> Toggled { get; } = new GLSignal<bool>();

                public GLButton(BaseRenderer renderer) : base(renderer)
                {
                        IsVisible = true;
                        Size = new Vector2(100, 28);
                }

                /// <summary>Recalculates the state and notifies subscribers when it changes.</summary>
                public void UpdateState()
                {
                        GLButtonState next;
                        if (!Enabled) next = GLButtonState.Disabled;
                        else if (IsPressed && CurrentlySelected) next = GLButtonState.HoverPressed;
                        else if (IsPressed) next = GLButtonState.Pressed;
                        else if (ToggleMode && Checked) next = GLButtonState.Checked;
                        else if (CurrentlySelected) next = GLButtonState.Hover;
                        else next = GLButtonState.Normal;
                        if (next == State) return;
                        State = next;
                        StateChanged.Emit(this, State);
                }

                private Color128 StateColor()
                {
                        switch (State)
                        {
                                case GLButtonState.Disabled: return DisabledColor;
                                case GLButtonState.Hover: return HoverColor;
                                case GLButtonState.Pressed:
                                case GLButtonState.HoverPressed: return PressColor;
                                case GLButtonState.Checked: return CheckedColor;
                                default: return NormalColor;
                        }
                }

                public override void Draw()
                {
                        if (!IsVisible) return;
                        UpdateState();
                        if (State != GLButtonState.Disabled) DrawFocusRing();

                        Color128 background = StateColor();
                        if (BackgroundAlpha < 1f)
                        {
                                background = GLTheme.WithAlpha(background, background.A * System.Math.Max(0f, BackgroundAlpha));
                        }

                        if (DropShadow && ShadowAlpha > 0f)
                        {
                                Vector2 shadowLocation = new Vector2(Location.X + ShadowOffsetX, Location.Y + ShadowOffsetY);
                                Color128 shadow = GLTheme.WithAlpha(ShadowColor, ShadowAlpha);
                                if (CornerRadius > 0f) Renderer.Rectangle.DrawRounded(null, shadowLocation, Size, CornerRadius, shadow);
                                else Renderer.Rectangle.Draw(null, shadowLocation, Size, shadow);
                        }

                        if (CornerRadius > 0f) Renderer.Rectangle.DrawRounded(null, Location, Size, CornerRadius, background);
                        else Renderer.Rectangle.Draw(null, Location, Size, background);

                        if (DrawBorder && !Flat && State != GLButtonState.Disabled && BorderThickness > 0f)
                        {
                                if (BorderTop) Renderer.Rectangle.Draw(null, Location, new Vector2(Size.X, BorderThickness), BorderColor);
                                if (BorderBottom) Renderer.Rectangle.Draw(null, new Vector2(Location.X, Location.Y + Size.Y - BorderThickness), new Vector2(Size.X, BorderThickness), BorderColor);
                                if (BorderLeft) Renderer.Rectangle.Draw(null, Location, new Vector2(BorderThickness, Size.Y), BorderColor);
                                if (BorderRight) Renderer.Rectangle.Draw(null, new Vector2(Location.X + Size.X - BorderThickness, Location.Y), new Vector2(BorderThickness, Size.Y), BorderColor);
                        }

                        string label = TruncateText
                                ? GLTextUtils.Truncate(Renderer.Fonts.NormalFont, Text, (float)System.Math.Max(0.0, Size.X - TextPadding * 2f))
                                : Text;
                        Vector2 textSize = Renderer.Fonts.NormalFont.MeasureString(label);
                        Vector2 textPos = new Vector2(Location.X + (Size.X - textSize.X) / 2.0, Location.Y + (Size.Y - textSize.Y) / 2.0);
                        Color128 labelColor = State == GLButtonState.Disabled ? GLTheme.DimmedText : TextColor;
                        Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, label, textPos, TextAlignment.TopLeft, labelColor);
                }

                public override void MouseMove(int x, int y)
                {
                        if (!IsVisible) return;
                        CurrentlySelected = Enabled && x >= Location.X && x <= Location.X + Size.X && y >= Location.Y && y <= Location.Y + Size.Y;
                        UpdateState();
                }

                public override void MouseDown(int x, int y)
                {
                        if (!IsVisible || !Enabled) return;
                        if (x >= Location.X && x <= Location.X + Size.X && y >= Location.Y && y <= Location.Y + Size.Y)
                        {
                                IsPressed = true;
                                UpdateState();
                        }
                }

                public override void MouseUp(int x, int y)
                {
                        if (!IsVisible || !Enabled) return;
                        bool inside = IsPressed && x >= Location.X && x <= Location.X + Size.X && y >= Location.Y && y <= Location.Y + Size.Y;
                        IsPressed = false;
                        if (inside) Activate();
                        UpdateState();
                }

                private void Activate()
                {
                        if (!Enabled) return;
                        if (ToggleMode)
                        {
                                bool next = RadioMode || !Checked;
                                if (next != Checked)
                                {
                                        Checked = next;
                                        Toggled.Emit(this, Checked);
                                }
                        }
                        OnClick?.Invoke(this, EventArgs.Empty);
                }

                public override void OnActivate()
                {
                        Activate();
                        UpdateState();
                }
        }
}
