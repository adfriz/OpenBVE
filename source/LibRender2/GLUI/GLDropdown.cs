using OpenBveApi.Math;
using OpenBveApi.Colors;
using System;
using System.Collections.Generic;
using OpenBveApi.Graphics;

namespace LibRender2.Primitives
{
        public class GLDropdown : GLControl
        {
                public readonly List<string> Items = new List<string>();
                public int SelectedIndex = 0;
                public bool Expanded = false;
                public EventHandler SelectionChanged;
                private int hoveredIndex = -1;

                public GLDropdown(BaseRenderer renderer) : base(renderer)
                {
                        IsVisible = true;
                        Size = new Vector2(160, 24);
                        SetThemeBackground(() => StyleColor(GLStyleKey.ControlBackground, () => GLTheme.ControlBackground));
                }

                /// <summary>Godot minimum size: wide enough for the longest item plus the arrow, one row tall.</summary>
                public override Vector2 GetMinimumSize()
                {
                        if (Renderer == null) return new Vector2(160.0, 24.0);
                        return new Vector2(DesiredWidth, 24.0);
                }

                /// <summary>Wide enough for the longest item plus the arrow indicator</summary>
                public override float DesiredWidth
                {
                        get
                        {
                                float maxItem = 0f;
                                var font = Renderer.Fonts.NormalFont;
                                foreach (string item in Items)
                                {
                                        float w = GLTextUtils.MeasureWidth(font, item);
                                        if (w > maxItem) maxItem = w;
                                }
                                return 8f + maxItem + 22f;
                        }
                }

                /// <summary>Checks whether the dropdown should expand upward to avoid overflowing the screen</summary>
                private bool ShouldExpandUpward()
                {
                        float itemHeight = 24f;
                        float overlayHeight = Items.Count * itemHeight;
                        return (GlobalLocation.Y + Size.Y + overlayHeight) > Renderer.Screen.Height;
                }

                public override void Draw()
                {
                        if (!IsVisible) return;
                        bool dimmed = !Enabled;
                        // Draw main box
                        Color128 boxBg = dimmed ? StyleColor(GLStyleKey.PanelBackground, () => GLTheme.PanelBackground)
                                : Expanded ? StyleColor(GLStyleKey.ControlHover, () => GLTheme.ControlHover) : BackgroundColor;
                        Renderer.Rectangle.DrawRounded(null, GlobalLocation, Size, GetThemeCornerRadius(), boxBg);
                        // Draw border
                        Color128 border = dimmed ? StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder) : StyleColor(GLStyleKey.Accent, () => GLTheme.Accent);
                        Renderer.Rectangle.DrawRounded(null, GlobalLocation, new Vector2(Size.X, 1.0), 4f, border);
                        // Draw arrow indicator
                        Color128 arrowColor = dimmed ? StyleColor(GLStyleKey.DimmedText, () => GLTheme.DimmedText) : StyleColor(GLStyleKey.Text, () => GLTheme.Text);
                        float arrowX = (float)(GlobalLocation.X + Size.X - 18);
                        float arrowY = (float)(GlobalLocation.Y + (Size.Y - 5) / 2);
                        if (Expanded)
                        {
                                Renderer.Rectangle.Draw(null, new Vector2(arrowX + 4, arrowY), new Vector2(1, 1), arrowColor);
                                Renderer.Rectangle.Draw(null, new Vector2(arrowX + 3, arrowY + 1), new Vector2(3, 1), arrowColor);
                                Renderer.Rectangle.Draw(null, new Vector2(arrowX + 2, arrowY + 2), new Vector2(5, 1), arrowColor);
                                Renderer.Rectangle.Draw(null, new Vector2(arrowX + 1, arrowY + 3), new Vector2(7, 1), arrowColor);
                                Renderer.Rectangle.Draw(null, new Vector2(arrowX, arrowY + 4), new Vector2(9, 1), arrowColor);
                        }
                        else
                        {
                                Renderer.Rectangle.Draw(null, new Vector2(arrowX, arrowY), new Vector2(9, 1), arrowColor);
                                Renderer.Rectangle.Draw(null, new Vector2(arrowX + 1, arrowY + 1), new Vector2(7, 1), arrowColor);
                                Renderer.Rectangle.Draw(null, new Vector2(arrowX + 2, arrowY + 2), new Vector2(5, 1), arrowColor);
                                Renderer.Rectangle.Draw(null, new Vector2(arrowX + 3, arrowY + 3), new Vector2(3, 1), arrowColor);
                                Renderer.Rectangle.Draw(null, new Vector2(arrowX + 4, arrowY + 4), new Vector2(1, 1), arrowColor);
                        }

                        if (SelectedIndex >= 0 && SelectedIndex < Items.Count)
                        {
                                Color128 textColor = dimmed ? StyleColor(GLStyleKey.DimmedText, () => GLTheme.DimmedText) : StyleColor(GLStyleKey.Text, () => GLTheme.Text);
                                Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Items[SelectedIndex], new Vector2(GlobalLocation.X + 8, GlobalLocation.Y + 2), TextAlignment.TopLeft, textColor);
                        }

                        if (!dimmed) DrawFocusRing();
                }

                public override bool HitTest(int x, int y)
                {
                        if (!IsVisible || !Enabled) return false;
                        if (x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y) return true;
                        if (Expanded && Items.Count > 0)
                        {
                                float itemHeight = 24f;
                                float overlayHeight = Items.Count * itemHeight;
                                bool expandUp = ShouldExpandUpward();
                                Vector2 overlayLoc = expandUp ? new Vector2(GlobalLocation.X, GlobalLocation.Y - overlayHeight) : new Vector2(GlobalLocation.X, GlobalLocation.Y + Size.Y);
                                if (x >= overlayLoc.X && x <= overlayLoc.X + Size.X && y >= overlayLoc.Y && y <= overlayLoc.Y + overlayHeight) return true;
                        }
                        return false;
                }

                public override void OnActivate()
                {
                        if (!Enabled) return;
                        Expanded = !Expanded;
                        if (Expanded)
                        {
                                if (ActiveDropdown != null && ActiveDropdown != this) ActiveDropdown.Expanded = false;
                                ActiveDropdown = this;
                        }
                        else if (ActiveDropdown == this)
                        {
                                ActiveDropdown = null;
                        }
                }

                public override bool OnAdjust(int direction)
                {
                        if (!Enabled) return false;
                        if (Items.Count == 0) return false;
                        int newIndex = SelectedIndex + direction;
                        if (newIndex < 0) newIndex = 0;
                        if (newIndex > Items.Count - 1) newIndex = Items.Count - 1;
                        if (newIndex != SelectedIndex)
                        {
                                SelectedIndex = newIndex;
                                SelectionChanged?.Invoke(this, EventArgs.Empty);
                        }
                        return true;
                }

                public void DrawOverlay()
                {
                        if (!IsVisible || !Expanded || Items.Count == 0) return;

                        float itemHeight = 24f;
                        float overlayHeight = Items.Count * itemHeight;
                        bool expandUp = ShouldExpandUpward();

                        Vector2 overlayLoc = expandUp
                                ? new Vector2(GlobalLocation.X, GlobalLocation.Y - overlayHeight)
                                : new Vector2(GlobalLocation.X, GlobalLocation.Y + Size.Y);

                        // Draw overlay background
                        Renderer.Rectangle.DrawRounded(null, overlayLoc, new Vector2(Size.X, overlayHeight), GetThemeCornerRadius(), GLTheme.WithAlpha(StyleColor(GLStyleKey.ControlBackground, () => GLTheme.ControlBackground), 0.95f));
                        // Draw overlay border
                        Renderer.Rectangle.DrawRounded(null, overlayLoc, new Vector2(Size.X, overlayHeight), GetThemeCornerRadius(), StyleColor(GLStyleKey.AccentPress, () => GLTheme.AccentPress));

                        for (int i = 0; i < Items.Count; i++)
                        {
                                Vector2 itemLoc = expandUp
                                        ? new Vector2(GlobalLocation.X, GlobalLocation.Y - overlayHeight + i * itemHeight)
                                        : new Vector2(GlobalLocation.X, GlobalLocation.Y + Size.Y + i * itemHeight);
                                if (i == SelectedIndex)
                                {
                                        Renderer.Rectangle.Draw(null, itemLoc, new Vector2(Size.X, itemHeight), StyleColor(GLStyleKey.AccentPress, () => GLTheme.AccentPress));
                                }
                                else if (i == hoveredIndex)
                                {
                                        Renderer.Rectangle.Draw(null, itemLoc, new Vector2(Size.X, itemHeight), StyleColor(GLStyleKey.ControlHover, () => GLTheme.ControlHover));
                                }
                                Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Items[i], new Vector2(itemLoc.X + 8, itemLoc.Y + 2), TextAlignment.TopLeft, StyleColor(GLStyleKey.Text, () => GLTheme.Text));
                        }
                }

                public override void MouseMove(int x, int y)
                {
                        if (!IsVisible) return;
                        CurrentlySelected = (x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y);

                        if (Expanded)
                        {
                                float itemHeight = 24f;
                                float overlayHeight = Items.Count * itemHeight;
                                bool expandUp = ShouldExpandUpward();
                                Vector2 overlayLoc = expandUp
                                        ? new Vector2(GlobalLocation.X, GlobalLocation.Y - overlayHeight)
                                        : new Vector2(GlobalLocation.X, GlobalLocation.Y + Size.Y);

                                if (x >= overlayLoc.X && x <= overlayLoc.X + Size.X && y >= overlayLoc.Y && y <= overlayLoc.Y + overlayHeight)
                                {
                                        hoveredIndex = (int)((y - overlayLoc.Y) / itemHeight);
                                        if (hoveredIndex < 0 || hoveredIndex >= Items.Count) hoveredIndex = -1;
                                }
                                else
                                {
                                        hoveredIndex = -1;
                                }
                        }
                        else
                        {
                                hoveredIndex = -1;
                        }
                }

                public override void MouseDown(int x, int y)
                {
                        if (!IsVisible || !Enabled) return;
                        bool onHeader = x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y;

                        if (onHeader)
                        {
                                // Toggle on the header, open or closed. This is checked before the
                                // item list so the list can never swallow the click that should
                                // close it, which is why the dropdown appeared impossible to close.
                                Expanded = !Expanded;
                                if (Expanded)
                                {
                                        if (ActiveDropdown != null && ActiveDropdown != this)
                                        {
                                                ActiveDropdown.Expanded = false;
                                        }
                                        ActiveDropdown = this;
                                        if (GLColorPicker.ActivePicker != null)
                                        {
                                                GLColorPicker.ActivePicker.Expanded = false;
                                                GLColorPicker.ActivePicker = null;
                                        }
                                }
                                else
                                {
                                        if (ActiveDropdown == this) ActiveDropdown = null;
                                        hoveredIndex = -1;
                                }
                                return;
                        }

                        if (!Expanded) return;

                        float itemHeight = 24f;
                        float overlayHeight = Items.Count * itemHeight;
                        bool expandUp = ShouldExpandUpward();
                        Vector2 overlayLoc = expandUp
                                ? new Vector2(GlobalLocation.X, GlobalLocation.Y - overlayHeight)
                                : new Vector2(GlobalLocation.X, GlobalLocation.Y + Size.Y);

                        if (x >= overlayLoc.X && x <= overlayLoc.X + Size.X && y >= overlayLoc.Y && y <= overlayLoc.Y + overlayHeight)
                        {
                                int item = (int)((y - overlayLoc.Y) / itemHeight);
                                if (item >= 0 && item < Items.Count)
                                {
                                        SelectedIndex = item;
                                        SelectionChanged?.Invoke(this, EventArgs.Empty);
                                        OnClick?.Invoke(this, EventArgs.Empty);
                                }
                        }

                        Expanded = false;
                        if (ActiveDropdown == this) ActiveDropdown = null;
                        hoveredIndex = -1;
                }

                public static GLDropdown ActiveDropdown;
        }
}
