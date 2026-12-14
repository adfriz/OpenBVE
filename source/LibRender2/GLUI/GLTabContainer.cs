using System;
using System.Collections.Generic;
using OpenBveApi.Math;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using Key = OpenBveApi.Input.Key;

namespace LibRender2.Primitives
{
        public class GLTabContainer : GLContainer
        {

		/// <summary>Sorting container: owns child rects (Godot Container).</summary>
		public override bool IsSortingContainer => true;
                public List<string> TabTitles = new List<string>();
                public List<GLControl> TabContents = new List<GLControl>();
                public int SelectedTab = 0;

                public float TabHeaderHeight = 30f;
                /// <summary>Whether this container draws its own tab bar. Set false when a host supplies the tab strip.</summary>
                public bool ShowTabHeader = true;
                public Color128 SelectedTabColor
                {
                        get => StyleColor(GLStyleKey.TabSelected, () => GLTheme.Accent);
                        set => SetStyleColor(GLStyleKey.TabSelected, value);
                }

                public Color128 InactiveTabColor
                {
                        get => StyleColor(GLStyleKey.TabUnselected, () => GLTheme.ControlBackground);
                        set => SetStyleColor(GLStyleKey.TabUnselected, value);
                }

                public Color128 HoverTabColor
                {
                        get => StyleColor(GLStyleKey.TabHover, () => new Color128(0.2f, 0.2f, 0.24f, 1.0f));
                        set => SetStyleColor(GLStyleKey.TabHover, value);
                }

                public Color128 ContentBackgroundColor
                {
                        get => StyleColor(GLStyleKey.TabContent, () => GLTheme.ControlBackground);
                        set => SetStyleColor(GLStyleKey.TabContent, value);
                }
                /// <summary>Horizontal padding on each side of a tab title (tabs are content-sized, Blender-style)</summary>
                public float TabPadding = 12f;
                /// <summary>Height of the back row above the tab bar</summary>
                public float BackRowHeight = 28f;
                /// <summary>Gap between the back row and the tab bar</summary>
                public float BackGap = 6f;
                /// <summary>Whether a back button is shown (when another menu sits below this panel)</summary>
                public bool ShowBackButton = false;
                /// <summary>Fired when the back button is activated</summary>
                public EventHandler BackClicked;

                private int hoveredTab = -1;
                private bool hoveredBack;

                public GLTabContainer(BaseRenderer renderer) : base(renderer)
                {
                        IsVisible = true;
                        ClipChildren = true;
                }

                /// <summary>Fired when the current tab changes (Godot tab_changed signal).</summary>
                public EventHandler TabChanged;

                public void AddTab(string title, GLControl content)
                {
                        TabTitles.Add(title);
                        TabContents.Add(content);
                        if (content != null) AddChild(content);
                        QueueSort();
                }

                /// <summary>
                /// Godot-style tab adoption: children added directly (XML scenes, AddChild)
                /// become tabs automatically — tab title = child Name — when they are not
                /// already registered through AddTab. This makes a purely markup TabContainer
                /// switch pages with no wiring code: children are the pages.
                /// </summary>
                private void SyncTabsFromChildren()
                {
                        foreach (GLControl child in GetChildren())
                        {
                                if (child == null || TabContents.Contains(child)) continue;
                                TabContents.Add(child);
                                TabTitles.Add(string.IsNullOrEmpty(child.Name) ? child.GetType().Name : child.Name);
                        }
                        if (TabContents.Count > 0 && SelectedTab >= TabContents.Count) SelectedTab = TabContents.Count - 1;
                        if (SelectedTab < 0) SelectedTab = 0;
                }

                /// <summary>Godot TabContainer minimum size: largest tab content minimum plus the header height.</summary>
                public override Vector2 GetMinimumSize()
                {
                        SyncTabsFromChildren();
                        double width = 0.0, height = 0.0;
                        for (int i = 0; i < TabContents.Count; i++)
                        {
                                GLControl content = TabContents[i];
                                if (content == null) continue;
                                Vector2 min = content.GetEffectiveMinimumSize();
                                if (min.X > width) width = min.X;
                                if (min.Y > height) height = min.Y;
                        }
                        float headerH = ShowTabHeader ? TabHeaderHeight + (ShowBackButton ? BackRowHeight + BackGap : 0f) : 0f;
                        return new Vector2((float)width, (float)(height + headerH));
                }

                /// <summary>The content control for the currently selected tab, if any</summary>
                public GLControl SelectedContent => SelectedTab >= 0 && SelectedTab < TabContents.Count ? TabContents[SelectedTab] : null;

                /// <summary>Godot current_tab alias for SelectedTab.</summary>
                public int CurrentTab
                {
                        get => SelectedTab;
                        set => SelectTab(value);
                }

                private float HeaderY => (float)(GlobalLocation.Y + (ShowBackButton ? BackRowHeight + BackGap : 0f));
                private Vector2 ContentLocation => new Vector2(GlobalLocation.X, HeaderY + TabHeaderHeight);
                private Vector2 ContentSize => new Vector2(Size.X, Size.Y - TabHeaderHeight - (ShowBackButton ? BackRowHeight + BackGap : 0f));

                /// <summary>Measures each tab title for content-sized (Blender-style) header layout</summary>
                private float[] GetTabWidths()
                {
                        float[] widths = new float[TabTitles.Count];
                        float total = 0f;
                        for (int i = 0; i < TabTitles.Count; i++)
                        {
                                widths[i] = (float)Renderer.Fonts.NormalFont.MeasureString(TabTitles[i]).X + TabPadding * 2f;
                                total += widths[i];
                        }
                        // Shrink proportionally when the bar is narrower than the tabs (narrow sidebar)
                        float avail = (float)Size.X;
                        if (total > avail && total > 0f)
                        {
                                float scale = avail > 0f ? avail / total : 0f;
                                for (int i = 0; i < widths.Length; i++) widths[i] *= scale;
                        }
                        return widths;
                }

                /// <summary>Trims a tab title with an ellipsis so it fits the given tab width</summary>
                private string FitTitle(string title, float width)
                {
                        float avail = width - TabPadding * 2f;
                        if (avail <= 0f) return "";
                        return GLTextUtils.Truncate(Renderer.Fonts.NormalFont, title, avail);
                }

                /// <summary>Returns the tab index under the given x co-ordinate, or -1</summary>
                private int TabAtX(float x)
                {
                        float[] widths = GetTabWidths();
                        float cx = (float)GlobalLocation.X;
                        for (int i = 0; i < widths.Length; i++)
                        {
                                if (x >= cx && x <= cx + widths[i]) return i;
                                cx += widths[i];
                        }
                        return -1;
                }

                /// <summary>Draws the back row (chevron + label) above the tab bar</summary>
                private void DrawBackRow()
                {
                        float hitW = BackHitWidth();
                        Vector2 backLoc = new Vector2(GlobalLocation.X, GlobalLocation.Y);
                        if (hoveredBack)
                        {
                                Renderer.Rectangle.DrawRounded(null, backLoc, new Vector2(hitW, BackRowHeight), 6f, HoverTabColor);
                        }
                        var icon = Renderer.SidebarCollapseTexture;
                        float iconY = (float)(GlobalLocation.Y + (BackRowHeight - 16) / 2);
                        if (icon != null)
                        {
                                Renderer.Rectangle.Draw(icon, new Vector2(backLoc.X + 12, iconY), new Vector2(16.0, 16.0), Color128.White);
                        }
                        Vector2 textSize = Renderer.Fonts.NormalFont.MeasureString("Back");
                        Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, "Back", new Vector2(backLoc.X + 12 + 16 + 8, (float)(GlobalLocation.Y + (BackRowHeight - textSize.Y) / 2f)), TextAlignment.TopLeft, StyleColor(GLStyleKey.Text, () => GLTheme.Text));
                }

                /// <summary>Width of the clickable back row content (chevron + label + padding)</summary>
                private float BackHitWidth()
                {
                        return 12f + 16f + 8f + (float)Renderer.Fonts.NormalFont.MeasureString("Back").X + 12f;
                }

                public override void PerformLayout()
                {
			if (IsLayoutSuspended) return;
			BindChildren();
                        SyncTabsFromChildren();
                        Vector2 contentSize = ContentSize;
                        // Local-space assignment (parent-relative migration): content starts
                        // below the header row inside this container.
                        Vector2 contentLocalLoc = new Vector2(0f, (ShowBackButton ? BackRowHeight + BackGap : 0f) + TabHeaderHeight);
                        for (int i = 0; i < TabContents.Count; i++)
                        {
                                GLControl content = TabContents[i];
                                if (content == null) continue;
                                content.IsVisible = (i == SelectedTab);
                                if (content.IsVisible)
                                {
                                        content.LocalLocation = contentLocalLoc;
                                        content.Size = contentSize;
                                        content.PerformLayout();
                                }
                        }
                }

                public override void Draw()
                {
                        SyncTabsFromChildren();
                        if (!IsVisible || TabTitles.Count == 0) return;
                        PerformLayout();

                        // Blender-style headers: content-sized tabs aligned left; only the
                        // active tab gets a rounded background with an accent underline
                        if (ShowBackButton)
                        {
                                DrawBackRow();
                        }
                        if (ShowTabHeader)
                        {
                                float[] tabWidths = GetTabWidths();
                                float tabX = (float)GlobalLocation.X;
                                for (int i = 0; i < TabTitles.Count; i++)
                                {
                                        Vector2 headerLoc = new Vector2(tabX, HeaderY);
                                        Vector2 headerSize = new Vector2(tabWidths[i], TabHeaderHeight);

                                        bool isSelected = (i == SelectedTab);
                                        bool isHovered = (i == hoveredTab);
                                        if (isSelected)
                                        {
                                                Color128 tabBg = SelectedTabColor;
                                                tabBg.A = 0.9f;
                                                Renderer.Rectangle.DrawRounded(null, headerLoc, headerSize, 6f, tabBg);
                                                // Square off the bottom corners so the tab merges into the content below
                                                Renderer.Rectangle.Draw(null, new Vector2(headerLoc.X, headerLoc.Y + TabHeaderHeight - 6f), new Vector2(headerSize.X, 6f), tabBg);
                                                // Draw active underline
                                                Renderer.Rectangle.Draw(null, new Vector2(headerLoc.X, headerLoc.Y + TabHeaderHeight - 3f), new Vector2(headerSize.X, 3f), SelectedTabColor);
                                        }
                                        else if (isHovered)
                                        {
                                                Renderer.Rectangle.DrawRounded(null, headerLoc, headerSize, 6f, HoverTabColor);
                                        }

                                        // Draw text title left-aligned with padding (trimmed on narrow bars)
                                        string title = FitTitle(TabTitles[i], tabWidths[i]);
                                        Vector2 textSize = Renderer.Fonts.NormalFont.MeasureString(title);
                                        Vector2 textPos = new Vector2(headerLoc.X + TabPadding, headerLoc.Y + (TabHeaderHeight - textSize.Y) / 2f);
                                        Color128 titleColor = isSelected ? Color128.White
                                                : Enabled ? StyleColor(GLStyleKey.Text, () => GLTheme.Text)
                                                : StyleColor(GLStyleKey.DimmedText, () => GLTheme.DimmedText);
                                        Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, title, textPos, TextAlignment.TopLeft, titleColor);
                                        tabX += tabWidths[i];
                                }
                        }

                        // Draw content area background
                        Renderer.Rectangle.DrawRounded(null, ContentLocation, ContentSize, 10f, ContentBackgroundColor);

                        // Children hold the tab contents; only the selected one is visible
                        base.Draw();
                }

                public void SelectTab(int index)
                {
                        SyncTabsFromChildren();
                        if (index < 0) return;
                        if (TabTitles.Count == 0) { SelectedTab = index; return; }
                        if (index >= TabTitles.Count) return;
                        bool changed = SelectedTab != index;
                        SelectedTab = index;
                        QueueSort();
                        PerformLayout();
                        if (changed) TabChanged?.Invoke(this, EventArgs.Empty);
                }

                public override void MouseMove(int x, int y)
                {
                        SyncTabsFromChildren();
                        if (!IsVisible || TabTitles.Count == 0) return;

                        hoveredTab = -1;
                        hoveredBack = false;
                        if (ShowBackButton && x >= GlobalLocation.X && x <= GlobalLocation.X + BackHitWidth() && y >= GlobalLocation.Y && y <= GlobalLocation.Y + BackRowHeight)
                        {
                                hoveredBack = true;
                        }
                        else if (ShowTabHeader && x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= HeaderY && y <= HeaderY + TabHeaderHeight)
                        {
                                hoveredTab = TabAtX(x);
                        }

                        base.MouseMove(x, y);
                }

                public override void MouseDown(int x, int y)
                {
                        SyncTabsFromChildren();
                        if (!IsVisible || TabTitles.Count == 0) return;

                        if (ShowBackButton && x >= GlobalLocation.X && x <= GlobalLocation.X + BackHitWidth() && y >= GlobalLocation.Y && y <= GlobalLocation.Y + BackRowHeight)
                        {
                                BackClicked?.Invoke(this, EventArgs.Empty);
                                return;
                        }
                        if (ShowTabHeader && x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= HeaderY && y <= HeaderY + TabHeaderHeight)
                        {
                                int clickedTab = TabAtX(x);
                                if (clickedTab >= 0 && clickedTab < TabTitles.Count)
                                {
                                        SelectTab(clickedTab);
                                        return;
                                }
                        }

                        base.MouseDown(x, y);
                }

                public override void MouseWheel(int delta)
                {
                        GLControl content = SelectedContent;
                        if (content != null)
                        {
                                content.MouseWheel(delta);
                        }
                }

                public override void KeyDown(OpenBveApi.Input.Key key)
                {
                        if (key == Key.BackSpace)
                        {
                                if (ShowBackButton) BackClicked?.Invoke(this, EventArgs.Empty);
                                return;
                        }
                        if (key == Key.Left)
                        {
                                SelectTab(SelectedTab - 1);
                                return;
                        }
                        if (key == Key.Right)
                        {
                                SelectTab(SelectedTab + 1);
                                return;
                        }
                        GLControl content = SelectedContent;
                        if (content != null)
                        {
                                content.KeyDown(key);
                        }
                }
        }
}
