using OpenBveApi.Math;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using LibRender2.Text;

namespace LibRender2.Primitives
{
        /// <summary>A text label widget for the GL control system</summary>
        public class GLLabel : GLControl
        {
                private string text = "";
        /// <summary>Caption text. Setting it grows MinSize (and Size, when the size follows the minimum) to fit the text.</summary>
        public string Text
        {
            get => text;
            set
            {
                text = value ?? string.Empty;
                if (Font != null)
                {
                    float w = GLTextUtils.MeasureWidth(Font, text) + 10f;
                    bool growSize = Size.X <= MinSize.X;
                    if (w > MinSize.X) MinSize = new Vector2(w, MinSize.Y);
                    if (growSize && w > Size.X) Size = new Vector2(w, Size.Y);
                }
            }
        }
                private Color128? textColor;
                /// <summary>Label colour; defaults to the theme text colour when not set explicitly.</summary>
                public Color128 TextColor
                {
                        get => textColor ?? GLTheme.Text;
                        set => textColor = value;
                }
                /// <summary>The font used to measure and draw the text</summary>
                public OpenGlFont Font;
                /// <summary>Text alignment within the label's bounds</summary>
                public TextAlignment Alignment = TextAlignment.TopLeft;

                public GLLabel(BaseRenderer renderer) : base(renderer)
                {
                        IsVisible = true;
                        Font = Renderer.Fonts.NormalFont;
                        Size = new Vector2(100, 20);
                        BackgroundColor = new Color128(0, 0, 0, 0); // Transparent by default
                }

                public override void Draw()
                {
                        if (!IsVisible) return;
                        // Draw background only if it has opacity
                        if (BackgroundColor.A > 0.01f)
                        {
                                Renderer.Rectangle.Draw(null, Location, Size, BackgroundColor);
                        }
                        string toDraw = GLTextUtils.Truncate(Font, Text, (float)Size.X);
                        float textY = (float)Location.Y;
                        if (Alignment == TextAlignment.TopLeft)
                        {
                                textY += (float)(Size.Y - GLTextUtils.MeasureHeight(Font, toDraw)) * 0.5f;
                        }
                        Renderer.OpenGlString.Draw(Font, toDraw, new Vector2(Location.X, textY), Alignment, TextColor);
                }

                /// <summary>Godot Label minimum size: measured text (stable line height for empty text) plus padding.</summary>
                public override Vector2 GetMinimumSize()
                {
                        if (Font == null) return new Vector2(0.0, 0.0);
                        string sample = string.IsNullOrEmpty(Text) ? "Hg" : Text;
                        return new Vector2(GLTextUtils.MeasureWidth(Font, Text) + 10f, GLTextUtils.MeasureHeight(Font, sample) + 2f);
                }

                /// <summary>Measures the text and updates Size to fit</summary>
                public void AutoSize()
                {
                        Size = new Vector2(GLTextUtils.MeasureWidth(Font, Text) + 4f, GLTextUtils.MeasureHeight(Font, Text) + 2f);
                }
        }
}
