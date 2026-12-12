using OpenBveApi.Math;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using System;

namespace LibRender2.Primitives
{
        /// <summary>Godot slider orientation (HSlider / VSlider).</summary>
        public enum GLSliderOrientation
        {
                Horizontal,
                Vertical
        }

        /// <summary>Godot HSlider/VSlider: a Range control with a draggable knob. Horizontal by default; set Orientation (or use GLVSlider) for the vertical form (fills from the bottom).</summary>
        public class GLSlider : GLRangeControl
        {
                /// <summary>Slider axis. Horizontal uses the width; Vertical uses the height, filling bottom-up.</summary>
                public GLSliderOrientation Orientation = GLSliderOrientation.Horizontal;
                /// <summary>True when the slider runs vertically.</summary>
                public bool IsVertical => Orientation == GLSliderOrientation.Vertical;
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
                        SetThemeBackground(() => StyleColor(GLStyleKey.ControlBackground, () => GLTheme.ControlBackground));
                }

                /// <summary>Sliders need enough length to drag precisely (vertical sliders reserve only the knob width plus the readout).</summary>
                public override float DesiredWidth => IsVertical
                        ? (ShowValue ? 20f + ValueTextWidth() + 8f : 20f)
                        : (ShowValue ? 120f + ValueTextWidth() + 8f : 120f);

                /// <summary>Vertical sliders need enough height to drag precisely; horizontal sliders report the default height measure.</summary>
                public override float DesiredHeight => IsVertical ? 120f : base.DesiredHeight;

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
                        if (ShowValue && !IsVertical)
                        {
                                trackWidth -= ValueTextWidth() + 8.0;
                        }
                        return System.Math.Max(20.0, trackWidth);
                }

                /// <summary>Track length along the slider axis</summary>
                private double TrackLength() => IsVertical ? System.Math.Max(20.0, Size.Y) : TrackWidth();

                /// <summary>Ratio (0..1) for a pointer coordinate along the slider axis (vertical: bottom = minimum).</summary>
                private double RatioAt(int x, int y)
                {
                        double trackLength = TrackLength();
                        double along = IsVertical
                                ? OpenTK.MathHelper.Clamp(GlobalLocation.Y + Size.Y - 6.0 - y, 0.0, trackLength - 12.0)
                                : OpenTK.MathHelper.Clamp(x - GlobalLocation.X - 6.0, 0.0, trackLength - 12.0);
                        return (along) / (trackLength - 12.0);
                }

                public override void Draw()
                {
                        if (!IsVisible) return;
                        bool dimmed = !Enabled;
                        double ratio = Ratio;
                        Color128 trackBg = dimmed ? StyleColor(GLStyleKey.PanelBackground, () => GLTheme.PanelBackground) : BackgroundColor;
                        Color128 fillColor = dimmed ? new Color128(0.4f, 0.4f, 0.4f, 1f) : StyleColor(GLStyleKey.Accent, () => GLTheme.Accent);
                        Color128 knobColor = dimmed ? new Color128(0.35f, 0.35f, 0.35f, 1f)
                                : drag.Active ? StyleColor(GLStyleKey.AccentHover, () => GLTheme.AccentHover) : StyleColor(GLStyleKey.AccentPress, () => GLTheme.AccentPress);
                        if (IsVertical)
                        {
                                double centerX = GlobalLocation.X + Size.X / 2.0 - 2.0;
                                double trackLength = TrackLength();
                                // Track (full height), fill from the bottom, knob as a horizontal bar.
                                Renderer.Rectangle.Draw(null, new Vector2(centerX, GlobalLocation.Y), new Vector2(4.0, trackLength), trackBg);
                                double fillHeight = ratio * trackLength;
                                Renderer.Rectangle.Draw(null, new Vector2(centerX, GlobalLocation.Y + trackLength - fillHeight), new Vector2(4.0, fillHeight), fillColor);
                                double knobY = GlobalLocation.Y + trackLength - 6.0 - ratio * (trackLength - 12.0);
                                Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X + 2.0, knobY), new Vector2(Size.X - 4.0, 12.0), knobColor);
                                if (ShowValue)
                                {
                                        Color128 valueColor = dimmed ? StyleColor(GLStyleKey.DimmedText, () => GLTheme.DimmedText) : StyleColor(GLStyleKey.Text, () => GLTheme.Text);
                                        Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Value.ToString(ValueFormat), new Vector2((float)(GlobalLocation.X + Size.X + 4.0), (float)(knobY - 2.0)), TextAlignment.TopLeft, valueColor);
                                }
                        }
                        else
                        {
                                double centerY = GlobalLocation.Y + Size.Y / 2.0 - 2.0;
                                double trackWidth = TrackWidth();
                                // Draw track background
                                Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, centerY), new Vector2(trackWidth, 4.0), trackBg);
                                // Draw filled portion
                                double fillWidth = ratio * trackWidth;
                                Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, centerY), new Vector2(fillWidth, 4.0), fillColor);
                                // Draw knob
                                double knobX = GlobalLocation.X + ratio * (trackWidth - 12.0);
                                Renderer.Rectangle.Draw(null, new Vector2(knobX, GlobalLocation.Y + 2.0), new Vector2(12.0, Size.Y - 4.0), knobColor);
                                if (ShowValue)
                                {
                                        Color128 valueColor = dimmed ? StyleColor(GLStyleKey.DimmedText, () => GLTheme.DimmedText) : StyleColor(GLStyleKey.Text, () => GLTheme.Text);
                                        Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Value.ToString(ValueFormat), new Vector2((float)(GlobalLocation.X + trackWidth + 4.0), GlobalLocation.Y + 2), TextAlignment.TopLeft, valueColor);
                                }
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
                                SetValue(MinValue + RatioAt(x, y) * Range);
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

        /// <summary>Godot HSlider.</summary>
        public class GLHSlider : GLSlider
        {
                public GLHSlider(BaseRenderer renderer) : base(renderer)
                {
                        Orientation = GLSliderOrientation.Horizontal;
                }
        }

        /// <summary>Godot VSlider.</summary>
        public class GLVSlider : GLSlider
        {
                public GLVSlider(BaseRenderer renderer) : base(renderer)
                {
                        Orientation = GLSliderOrientation.Vertical;
                }
        }
}
