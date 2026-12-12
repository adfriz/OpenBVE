using OpenBveApi.Math;
using OpenBveApi.Colors;
using System;
using OpenBveApi.Graphics;

namespace LibRender2.Primitives
{
        public class GLToggle : GLControl
        {
                public bool Checked;
                public string Text = "";
                public EventHandler ValueChanged;

                /// <summary>Tweakable dimensions of the switch.</summary>
                public float TrackWidth = 36f;
                public float TrackHeight = 18f;
                public float KnobSize = 14f;

                /// <summary>Color for the toggle track background</summary>
                public Color128 TrackColor
                {
                        get => StyleColor(GLStyleKey.ToggleTrack, () => GLTheme.ControlBorder);
                        set => SetStyleColor(GLStyleKey.ToggleTrack, value);
                }

                /// <summary>Color for the toggle knob when checked</summary>
                public Color128 KnobCheckedColor
                {
                        get => StyleColor(GLStyleKey.ToggleKnobChecked, () => GLTheme.Accent);
                        set => SetStyleColor(GLStyleKey.ToggleKnobChecked, value);
                }

                /// <summary>Color for the toggle knob when unchecked</summary>
                public Color128 KnobUncheckedColor
                {
                        get => StyleColor(GLStyleKey.ToggleKnobUnchecked, () => GLTheme.DimmedText);
                        set => SetStyleColor(GLStyleKey.ToggleKnobUnchecked, value);
                }

                public Color128 TextColor
                {
                        get => StyleColor(GLStyleKey.ToggleText, () => GLTheme.Text);
                        set => SetStyleColor(GLStyleKey.ToggleText, value);
                }

                public GLToggle(BaseRenderer renderer) : base(renderer)
                {
                        IsVisible = true;
                        Size = new Vector2(120, 24);
                        BackgroundColor = new Color128(0.1f, 0.1f, 0.1f, 1f);
                }

                /// <summary>Godot minimum size: track plus label text wide, track tall.</summary>
                public override Vector2 GetMinimumSize()
                {
                        float w = string.IsNullOrEmpty(Text) || Renderer == null
                                ? TrackWidth + 8f
                                : TrackWidth + 8f + (float)Renderer.Fonts.NormalFont.MeasureString(Text).X;
                        return new Vector2(w, System.Math.Max(TrackHeight, 24.0));
                }

                /// <summary>The toggle needs its 36px right-aligned track, plus any label text</summary>
                public override float DesiredWidth => string.IsNullOrEmpty(Text)
                        ? TrackWidth + 8f
                        : TrackWidth + 8f + (float)Renderer.Fonts.NormalFont.MeasureString(Text).X;

                public override void Draw()
                {
                        if (!IsVisible) return;
                        bool dimmed = !Enabled;
                        // Draw toggle switch track, right-aligned within the control's bounds
                        Color128 track = dimmed ? StyleColor(GLStyleKey.Disabled, () => GLTheme.DisabledColor)
                                : CurrentlySelected ? StyleColor(GLStyleKey.ControlHover, () => GLTheme.ControlHover) : TrackColor;
                        float trackX = (float)(GlobalLocation.X + Size.X - TrackWidth);
                        float trackY = (float)(GlobalLocation.Y + (Size.Y - TrackHeight) / 2.0);
                        Renderer.Rectangle.DrawRounded(null, new Vector2(trackX, trackY), new Vector2(TrackWidth, TrackHeight), TrackHeight / 2f, track);

                        // Draw knob
                        float knobX = Checked ? trackX + TrackWidth - KnobSize - 3f : trackX + 3f;
                        Color128 knobColor = dimmed ? StyleColor(GLStyleKey.Disabled, () => GLTheme.DisabledColor)
                                : Checked ? KnobCheckedColor : KnobUncheckedColor;
                        float knobY = trackY + (TrackHeight - KnobSize) / 2f;
                        Renderer.Rectangle.DrawRounded(null, new Vector2(knobX, knobY), new Vector2(KnobSize, KnobSize), KnobSize / 3f, knobColor);

                        // Draw label text
                        if (!string.IsNullOrEmpty(Text))
                        {
                                Color128 labelColor = dimmed ? StyleColor(GLStyleKey.DimmedText, () => GLTheme.DimmedText) : TextColor;
                                Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Text, new Vector2(GlobalLocation.X + TrackWidth + 8f, GlobalLocation.Y + 1), TextAlignment.TopLeft, labelColor);
                        }

                        if (!dimmed) DrawFocusRing();
                }

                public override void OnActivate()
                {
                        if (!Enabled) return;
                        Checked = !Checked;
                        ValueChanged?.Invoke(this, EventArgs.Empty);
                        OnClick?.Invoke(this, EventArgs.Empty);
                }

                public override bool OnAdjust(int direction)
                {
                        if (!Enabled) return false;
                        OnActivate();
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
                                Checked = !Checked;
                                ValueChanged?.Invoke(this, EventArgs.Empty);
                                OnClick?.Invoke(this, EventArgs.Empty);
                        }
                        IsPressed = false;
                }
        }
}
