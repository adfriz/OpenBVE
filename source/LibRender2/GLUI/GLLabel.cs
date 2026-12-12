using OpenBveApi.Math;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using LibRender2.Text;

namespace LibRender2.Primitives
{
        /// <summary>Godot Label autowrap modes.</summary>
        public enum GLTextAutowrapMode
        {
                Off = 0,
                Arbitrary = 1,
                Word = 2,
                WordSmart = 3
        }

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
                /// <summary>Label colour. An explicitly assigned colour wins; otherwise resolves through the theme chain (ancestor styles/theme resources, "font_color") before the palette text colour — so one Theme on a root restyles every label, and a local assignment overrides it.</summary>
                public Color128 TextColor
                {
                        get => textColor ?? StyleColor(GLStyleKey.FontColor, () => GLTheme.Text);
                        set => textColor = value;
                }
                /// <summary>The font used to measure and draw the text</summary>
                public OpenGlFont Font;
                /// <summary>Text alignment within the label's bounds</summary>
                public TextAlignment Alignment = TextAlignment.TopLeft;

                private GLTextAutowrapMode autowrapMode = GLTextAutowrapMode.Off;

                /// <summary>Godot Label.autowrap_mode: Off truncates to one line; Word/Arbitrary/WordSmart wrap at the label width (our wrapper hard-breaks over-long words for every mode).</summary>
                public GLTextAutowrapMode AutowrapMode
                {
                        get => autowrapMode;
                        set
                        {
                                if (autowrapMode == value) return;
                                autowrapMode = value;
                                wrappedForWidth = -1f;
                                UpdateMinimumSize();
                        }
                }

                /// <summary>Shortcut: true enables word wrapping, false truncates.</summary>
                public bool Autowrap
                {
                        get => autowrapMode != GLTextAutowrapMode.Off;
                        set => AutowrapMode = value ? GLTextAutowrapMode.Word : GLTextAutowrapMode.Off;
                }

                /// <summary>Extra pixels between wrapped lines (Godot Label line_spacing theme constant).</summary>
                public float LineSpacing = 4f;

                private string wrappedCache = string.Empty;
                private string wrappedCacheSource;
                private float wrappedForWidth = -1f;
                private GLTextAutowrapMode wrappedForMode = GLTextAutowrapMode.Off;

                /// <summary>Font line height including LineSpacing.</summary>
                private float LineHeight => Font == null ? 0f : GLTextUtils.MeasureHeight(Font, "Hg") + LineSpacing;

                /// <summary>Text wrapped for the current width (cached), or the raw text when autowrap is off.</summary>
                private string WrappedText(float width)
                {
                        if (autowrapMode == GLTextAutowrapMode.Off || width <= 0f) return Text;
                        if (wrappedForWidth == width && wrappedForMode == autowrapMode && wrappedCacheSource == Text) return wrappedCache;
                        wrappedCache = GLTextUtils.Wrap(Font, Text, width);
                        wrappedCacheSource = Text;
                        wrappedForWidth = width;
                        wrappedForMode = autowrapMode;
                        return wrappedCache;
                }

                private static int CountLines(string text)
                {
                        if (string.IsNullOrEmpty(text)) return 1;
                        int lines = 1;
                        for (int i = 0; i < text.Length; i++) if (text[i] == '\n') lines++;
                        return lines;
                }

                public GLLabel(BaseRenderer renderer) : base(renderer)
                {
                        IsVisible = true;
                        Font = Renderer == null ? null : Renderer.Fonts.NormalFont;
                        Size = new Vector2(100, 20);
                        BackgroundColor = new Color128(0, 0, 0, 0); // Transparent by default
                }

                public override void Draw()
                {
                        if (!IsVisible) return;
                        // Draw background only if it has opacity
                        if (BackgroundColor.A > 0.01f)
                        {
                                Renderer.Rectangle.Draw(null, GlobalLocation, Size, BackgroundColor);
                        }
                        if (autowrapMode != GLTextAutowrapMode.Off)
                        {
                                string wrapped = WrappedText((float)Size.X);
                                GLTextUtils.DrawMultiline(Renderer.OpenGlString, Font, wrapped, GlobalLocation, LineHeight, TextColor);
                                return;
                        }
                        string toDraw = GLTextUtils.Truncate(Font, Text, (float)Size.X);
                        float textY = (float)GlobalLocation.Y;
                        if (Alignment == TextAlignment.TopLeft)
                        {
                                textY += (float)(Size.Y - GLTextUtils.MeasureHeight(Font, toDraw)) * 0.5f;
                        }
                        Renderer.OpenGlString.Draw(Font, toDraw, new Vector2(GlobalLocation.X, textY), Alignment, TextColor);
                }

                /// <summary>Godot Label minimum size: measured text (stable line height for empty text) plus padding. With autowrap on, the width is the longest word and the height is the wrapped line count at the current width (falling back to the natural width), so containers can allocate wrapped height.</summary>
                public override Vector2 GetMinimumSize()
                {
                        if (Font == null) return new Vector2(0.0, 0.0);
                        string sample = string.IsNullOrEmpty(Text) ? "Hg" : Text;
                        float naturalW = GLTextUtils.MeasureWidth(Font, Text) + 10f;
                        float singleLineH = GLTextUtils.MeasureHeight(Font, sample) + 2f;
                        if (autowrapMode == GLTextAutowrapMode.Off) return new Vector2(naturalW, singleLineH);

                        float longestWord = 0f;
                        string[] words = (Text ?? string.Empty).Replace('\n', ' ').Split(' ');
                        for (int i = 0; i < words.Length; i++)
                        {
                                float w = GLTextUtils.MeasureWidth(Font, words[i]);
                                if (w > longestWord) longestWord = w;
                        }
                        float wrapWidth = Size.X > 0f ? (float)Size.X : naturalW;
                        int lines = CountLines(WrappedText(wrapWidth));
                        float wrappedH = lines <= 1 ? singleLineH : (lines - 1) * LineHeight + GLTextUtils.MeasureHeight(Font, sample) + 2f;
                        return new Vector2(longestWord + 10f, wrappedH);
                }

                /// <summary>Measures the text and updates Size to fit</summary>
                public void AutoSize()
                {
                        Size = new Vector2(GLTextUtils.MeasureWidth(Font, Text) + 4f, GLTextUtils.MeasureHeight(Font, Text) + 2f);
                }
        }
}
