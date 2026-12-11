using OpenBveApi.Math;
using OpenBveApi.Colors;

namespace LibRender2.Primitives
{
        public class GLProgressBar : GLRangeControl
        {
                public Color128 FillColor = Color128.Orange;
                public Color128 TrackColor;

                public GLProgressBar(BaseRenderer renderer) : base(renderer)
                {
                        IsVisible = true;
                        BackgroundColor = new Color128(0.2f, 0.2f, 0.2f, 1f);
                        TrackColor = BackgroundColor;
                }

                public override void Draw()
                {
                        if (!IsVisible) return;
                        // Draw track background
                        Renderer.Rectangle.Draw(null, GlobalLocation, Size, TrackColor);
                        // Draw fill
                        double fillWidth = Size.X * Ratio;
                        if (fillWidth > 0)
                        {
                                Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(fillWidth, Size.Y), FillColor);
                        }
                }
        }
}
