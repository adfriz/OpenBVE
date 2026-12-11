using OpenBveApi.Math;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using System;

namespace LibRender2.Primitives
{
        public class GLSlider : GLRangeControl
        {
                /// <summary>Legacy alias for <see cref="MinValue"/>.</summary>
                public double Minimum { get => MinValue; set => MinValue = value; }

                /// <summary>Legacy alias for <see cref="MaxValue"/>.</summary>
                public double Maximum { get => MaxValue; set => MaxValue = value; }

                /// <summary>When true, the current value is drawn right-aligned inside the control</summary>
                public bool ShowValue = false;
                /// <summary>Numeric format string for the value readout</summary>
                public string ValueFormat = "0";

                private readonly GLDragState drag = new GLDragState();

                public override bool IsPointerCaptured => drag.Active;

                public GLSlider(BaseRenderer renderer) : base(renderer)
                {
                        IsVisible = true;
                        MaxValue = 100.0;
                        Size = new Vector2(160, 20);
                        SetThemeBackground(() => GLTheme.ControlBackground);
                }

                /// <summary>Sliders need enough length to drag precisely</summary>
                public override float DesiredWidth => ShowValue ? 120f + ValueTextWidth() + 8f : 120f;

                /// <summary>Width reserved for the readout, measured from the range ends so the track never jitters while dragging</summary>
                private float ValueTextWidth()
                {
                        var font = Renderer.Fonts.NormalFont;
                        float w = GLTextUtils.MeasureWidth(font, Maximum.ToString(ValueFormat));
                        return System.Math.Max(w, GLTextUtils.MeasureWidth(font, Minimum.ToString(ValueFormat)));
                }

                /// <summary>Track length after reserving the readout area</summary>
                private double TrackWidth()
                {
                        double trackWidth = Size.X;
                        if (ShowValue)
                        {
                                trackWidth -= ValueTextWidth() + 8.0;
                        }
                        return System.Math.Max(20.0, trackWidth);
                }

                public override void Draw()
                {
                        if (!IsVisible) return;
                        bool dimmed = !Enabled;
                        double centerY = GlobalLocation.Y + Size.Y / 2.0 - 2.0;
                        double trackWidth = TrackWidth();
                        // Draw track background
                        Color128 trackBg = dimmed ? GLTheme.PanelBackground : BackgroundColor;
                        Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, centerY), new Vector2(trackWidth, 4.0), trackBg);
                        // Draw filled portion
                        double ratio = Ratio;
                        double fillWidth = ratio * trackWidth;
                        Color128 fillColor = dimmed ? new Color128(0.4f, 0.4f, 0.4f, 1f) : GLTheme.Accent;
                        Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, centerY), new Vector2(fillWidth, 4.0), fillColor);
                        // Draw knob
                        double knobX = GlobalLocation.X + ratio * (trackWidth - 12.0);
                        Color128 knobColor = dimmed ? new Color128(0.35f, 0.35f, 0.35f, 1f)
                                : drag.Active ? GLTheme.AccentHover : GLTheme.AccentPress;
                        Renderer.Rectangle.Draw(null, new Vector2(knobX, GlobalLocation.Y + 2.0), new Vector2(12.0, Size.Y - 4.0), knobColor);
                        if (ShowValue)
                        {
                                Color128 valueColor = dimmed ? GLTheme.DimmedText : GLTheme.Text;
                                Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Value.ToString(ValueFormat), new Vector2((float)(GlobalLocation.X + trackWidth + 4.0), GlobalLocation.Y + 2), TextAlignment.TopLeft, valueColor);
                        }

                        if (!dimmed) DrawFocusRing();
                }

                public override bool OnAdjust(int direction)
                {
                        if (!Enabled) return false;
                        double step = Range / 100.0;
                        if (step <= 0.0) step = 1.0;
                        SetValue(Value + direction * step);
                        return true;
                }

                public override void SyncPointer()
                {
                        drag.SyncButton();
                        if (!drag.Active) IsPressed = false;
                        base.SyncPointer();
                }

                public override void MouseMove(int x, int y)
                {
                        if (!IsVisible) return;
                        CurrentlySelected = (x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y);
                        drag.SyncButton();
                        if (!drag.Active) IsPressed = false;
                        if (drag.Active)
                        {
                                double trackWidth = TrackWidth();
                                double localX = OpenTK.MathHelper.Clamp(x - GlobalLocation.X - 6.0, 0.0, trackWidth - 12.0);
                                double r = localX / (trackWidth - 12.0);
                                SetValue(MinValue + r * Range);
                        }
                }

                public override void MouseDown(int x, int y)
                {
                        if (!IsVisible || !Enabled) return;
                        if (x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y)
                        {
                                drag.Begin(x, y, Value);
                                IsPressed = true;
                                MouseMove(x, y);
                        }
                }

                public override void MouseUp(int x, int y)
                {
                        drag.End();
                        IsPressed = false;
                }
        }
}
