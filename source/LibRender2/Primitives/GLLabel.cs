using OpenBveApi.Math;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using LibRender2.Text;

namespace LibRender2.Primitives
{
        /// <summary>A text label widget for the GL control system</summary>
        public class GLLabel : GLControl
        {
                public string Text = "";
                public Color128 TextColor = Color128.White;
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

                /// <summary>Measures the text and updates Size to fit</summary>
                public void AutoSize()
                {
                        Size = new Vector2(GLTextUtils.MeasureWidth(Font, Text) + 4f, GLTextUtils.MeasureHeight(Font, Text) + 2f);
                }
        }
}
