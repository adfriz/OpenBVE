using System;
using LibRender2.Text;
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

                /// <summary>Defaults to the active theme and follows palette changes until overridden.</summary>
                public Color128 NormalColor
                {
                        get => StyleColor(GLStyleKey.ButtonNormal, () => GLTheme.Accent);
                        set => SetStyleColor(GLStyleKey.ButtonNormal, value);
                }

                public Color128 HoverColor
                {
                        get => StyleColor(GLStyleKey.ButtonHover, () => GLTheme.AccentHover);
                        set => SetStyleColor(GLStyleKey.ButtonHover, value);
                }

                public Color128 PressColor
                {
                        get => StyleColor(GLStyleKey.ButtonPress, () => GLTheme.AccentPress);
                        set => SetStyleColor(GLStyleKey.ButtonPress, value);
                }

                public Color128 CheckedColor
                {
                        get => StyleColor(GLStyleKey.ButtonChecked, () => GLTheme.AccentPress);
                        set => SetStyleColor(GLStyleKey.ButtonChecked, value);
                }

                public Color128 DisabledColor
                {
                        get => StyleColor(GLStyleKey.ButtonDisabled, () => GLTheme.DisabledColor);
                        set => SetStyleColor(GLStyleKey.ButtonDisabled, value);
                }

                public Color128 BorderColor
                {
                        get => StyleColor(GLStyleKey.ButtonBorder, () => GLTheme.ControlBorder);
                        set => SetStyleColor(GLStyleKey.ButtonBorder, value);
                }

                public Color128 TextColor
                {
                        get => StyleColor(GLStyleKey.ButtonText, () => GLTheme.Text);
                        set => SetStyleColor(GLStyleKey.ButtonText, value);
                }
                public float BorderThickness = 1f;
                public bool Flat = false;

                private float? cornerRadius;
                /// <summary>Corner rounding from the theme ("corner_radius" constant, else palette PanelRadius) unless set explicitly. Zero keeps the classic square look.</summary>
                public float CornerRadius
                {
                        get => cornerRadius ?? GetThemeCornerRadius();
                        set => cornerRadius = value;
                }

                /// <summary>Label font; null uses the theme normal font. Narrow hosts (sidebars) set a smaller font to avoid truncation.</summary>
                public OpenGlFont Font;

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
                /// <summary>Softness of the drop shadow, in pixels.</summary>
                public float ShadowBlur = 4f;

                public Color128 ShadowColor
                {
                        get => StyleColor(GLStyleKey.ButtonShadow, () => GLTheme.ShadowColor);
                        set => SetStyleColor(GLStyleKey.ButtonShadow, value);
                }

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

                /// <summary>Godot Button minimum size: label text plus style padding (same metrics as AutoSize()).</summary>
                public override Vector2 GetMinimumSize()
                {
                        if (Font == null && Renderer == null) return new Vector2(24.0, 28.0);
                        OpenGlFont font = Font ?? Renderer.Fonts.NormalFont;
                        Vector2 textSize = font.MeasureString(Text ?? string.Empty);
                        return new Vector2((float)textSize.X + 24f, (float)System.Math.Max(28.0, textSize.Y + 12.0));
                }

                /// <summary>Sizes the button to fit its label (text width plus padding).</summary>
                public void AutoSize()
                {
                        OpenGlFont font = Font ?? Renderer.Fonts.NormalFont;
                        Vector2 textSize = font.MeasureString(Text ?? string.Empty);
                        Size = new Vector2((float)textSize.X + 24f, (float)System.Math.Max(Size.Y, textSize.Y + 12.0));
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

                private static float RelativeLuminance(Color128 color)
                {
                        return 0.2126f * Linearize(color.R) + 0.7152f * Linearize(color.G) + 0.0722f * Linearize(color.B);
                }

                private static float Linearize(float channel)
                {
                        float c = System.Math.Max(0f, System.Math.Min(1f, channel));
                        return c <= 0.04045f ? c / 12.92f : (float)System.Math.Pow((c + 0.055) / 1.055, 2.4);
                }

                private static float ContrastRatio(Color128 a, Color128 b)
                {
                        float la = RelativeLuminance(a);
                        float lb = RelativeLuminance(b);
                        float lighter = System.Math.Max(la, lb);
                        float darker = System.Math.Min(la, lb);
                        return (lighter + 0.05f) / (darker + 0.05f);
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

                        Color128 background = StateColor();
                        if (BackgroundAlpha < 1f)
                        {
                                background = GLTheme.WithAlpha(background, background.A * System.Math.Max(0f, BackgroundAlpha));
                        }

                        if (DropShadow && ShadowAlpha > 0f)
                        {
                                Renderer.Rectangle.DrawShadow(GlobalLocation, Size, CornerRadius, ShadowColor,
                                        ShadowOffsetX, ShadowOffsetY, ShadowBlur, ShadowAlpha);
                        }

                        if (CornerRadius > 0f) Renderer.Rectangle.DrawRounded(null, GlobalLocation, Size, CornerRadius, background);
                        else Renderer.Rectangle.Draw(null, GlobalLocation, Size, background);

                        if (DrawBorder && !Flat && State != GLButtonState.Disabled && BorderThickness > 0f)
                        {
                                if (BorderTop) Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(Size.X, BorderThickness), BorderColor);
                                if (BorderBottom) Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, GlobalLocation.Y + Size.Y - BorderThickness), new Vector2(Size.X, BorderThickness), BorderColor);
                                if (BorderLeft) Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(BorderThickness, Size.Y), BorderColor);
                                if (BorderRight) Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X + Size.X - BorderThickness, GlobalLocation.Y), new Vector2(BorderThickness, Size.Y), BorderColor);
                        }

                        OpenGlFont font = Font ?? Renderer.Fonts.NormalFont;
                        string label = TruncateText
                                ? GLTextUtils.Truncate(font, Text, (float)System.Math.Max(0.0, Size.X - TextPadding * 2f))
                                : Text;
                        Vector2 textSize = font.MeasureString(label);
                        Vector2 textPos = new Vector2(GlobalLocation.X + (Size.X - textSize.X) / 2.0, GlobalLocation.Y + (Size.Y - textSize.Y) / 2.0);
                        Color128 labelColor = State == GLButtonState.Disabled ? StyleColor(GLStyleKey.DimmedText, () => GLTheme.DimmedText) : TextColor;
                        // On saturated accent backgrounds the theme text colour can
                        // clash (near-black on mid-blue in the light palette);
                        // fall back to white when it contrasts better.
                        if (State != GLButtonState.Disabled && ContrastRatio(Color128.White, background) > ContrastRatio(labelColor, background))
                        {
                                labelColor = new Color128(1f, 1f, 1f, labelColor.A);
                        }
                        Renderer.OpenGlString.Draw(font, label, textPos, TextAlignment.TopLeft, labelColor);
                        // Draw last so the ring is not covered by the button background
                        if (State != GLButtonState.Disabled) DrawFocusRing();
                }

                public override void MouseMove(int x, int y)
                {
                        if (!IsVisible) return;
                        CurrentlySelected = Enabled && x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y;
                        UpdateState();
                }

                public override void MouseDown(int x, int y)
                {
                        if (!IsVisible || !Enabled) return;
                        if (x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y)
                        {
                                IsPressed = true;
                                UpdateState();
                        }
                }

                public override void MouseUp(int x, int y)
                {
                        if (!IsVisible || !Enabled) return;
                        bool inside = IsPressed && x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y;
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
