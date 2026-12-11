using OpenBveApi.Math;
using OpenBveApi.Colors;
using System;
using LibRender2.Text;
using OpenBveApi.Graphics;

namespace LibRender2.Primitives
{
        public class GLLinkButton : GLControl
        {
                public string Text = "";
                /// <summary>Label font; null uses the theme normal font.</summary>
                public OpenGlFont Font;
                private Color128? normalColor;
                private Color128? hoverColor;
                private Color128? pressColor;
                /// <summary>Link colours from the theme accent shades unless set explicitly.</summary>
                public Color128 NormalColor { get => normalColor ?? GLTheme.Accent; set => normalColor = value; }
                public Color128 HoverColor { get => hoverColor ?? GLTheme.AccentHover; set => hoverColor = value; }
                public Color128 PressColor { get => pressColor ?? GLTheme.AccentPress; set => pressColor = value; }

                public GLLinkButton(BaseRenderer renderer) : base(renderer)
                {
                        IsVisible = true;
                        Size = new Vector2(100, 20);
                }

                public override void Draw()
                {
                        if (!IsVisible) return;
                        Color128 color = NormalColor;
                        if (IsPressed && CurrentlySelected)
                        {
                                color = PressColor;
                        }
                        else if (CurrentlySelected)
                        {
                                color = HoverColor;
                        }
                        OpenGlFont font = Font ?? Renderer.Fonts.NormalFont;
                        Renderer.OpenGlString.Draw(font, Text, GlobalLocation, TextAlignment.TopLeft, color);
                        Vector2 textSize = font.MeasureString(Text);
                        Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, GlobalLocation.Y + textSize.Y), new Vector2(textSize.X, 1f), color);
                }

                public override void MouseMove(int x, int y)
                {
                        if (!IsVisible) return;
                        CurrentlySelected = (x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y);
                }

                public override void MouseDown(int x, int y)
                {
                        if (!IsVisible) return;
                        if (x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y)
                        {
                                IsPressed = true;
                        }
                }

                public override void MouseUp(int x, int y)
                {
                        if (!IsVisible) return;
                        if (IsPressed && x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y)
                        {
                                OnClick?.Invoke(this, EventArgs.Empty);
                        }
                        IsPressed = false;
                }
        }
}
