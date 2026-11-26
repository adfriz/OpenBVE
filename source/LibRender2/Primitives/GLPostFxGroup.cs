using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
        /// <summary>
        /// Collapsible group for one post-processing pass. The header carries a drag grip, an
        /// expand chevron, a reset button and the enable switch. Dragging the grip up or down
        /// moves the pass in the compositor chain, so effect order is editable in the GL menu.
        /// </summary>
        public class GLPostFxGroup : GLContainer
        {
                /// <summary>Small clickable texture icon used for the grip and reset button</summary>
                private sealed class GLIconButton : GLControl
                {
                        public GLIconButton(BaseRenderer renderer, Texture texture) : base(renderer)
                        {
                                IsVisible = true;
                                Texture = texture;
                        }

                        public override void Draw()
                        {
                                if (!IsVisible) return;
                                if (Texture != null)
                                {
                                        Renderer.Rectangle.Draw(Texture, Location, Size, Color128.White);
                                }
                                DrawFocusRing();
                        }
                }

                /// <summary>
                /// Icon-only collapse button. The chevron artwork sits in a 24px target (the
                /// common minimum for pointer targets) and is optically centred with a 1px nudge
                /// toward the point, since a caret's visual weight is not its bounding-box centre.
                /// A neutral tint keeps it the same colour as the row text instead of a bright hue.
                /// </summary>
                private sealed class GLChevronButton : GLControl
                {
                        private readonly Texture collapsedIcon;
                        private readonly Texture expandedIcon;

                        public bool Expanded;

                        public GLChevronButton(BaseRenderer renderer, Texture collapsedIcon, Texture expandedIcon) : base(renderer)
                        {
                                IsVisible = true;
                                this.collapsedIcon = collapsedIcon;
                                this.expandedIcon = expandedIcon;
                        }

                        public override void Draw()
                        {
                                if (!IsVisible) return;
                                if (CurrentlySelected || IsPressed)
                                {
                                        Renderer.Rectangle.DrawRounded(null, Location, Size, 5f, new Color128(0.24f, 0.27f, 0.31f, 0.85f));
                                }
                                Texture icon = Expanded ? expandedIcon : collapsedIcon;
                                if (icon != null)
                                {
                                        const float iconSize = 22f;
                                        float x = (float)(Location.X + (Size.X - iconSize) * 0.5) + (Expanded ? 0f : 1f);
                                        float y = (float)(Location.Y + (Size.Y - iconSize) * 0.5) + (Expanded ? 1f : 0f);
                                        Renderer.Rectangle.Draw(icon, new Vector2(x, y), new Vector2(iconSize, iconSize), IconColor);
                                }
                                DrawFocusRing();
                        }

                        public override void MouseMove(int x, int y)
                        {
                                CurrentlySelected = Enabled && HitTest(x, y);
                        }

                        public override void MouseDown(int x, int y)
                        {
                                if (!IsVisible || !Enabled) return;
                                if (HitTest(x, y)) IsPressed = true;
                        }

                        public override void MouseUp(int x, int y)
                        {
                                bool clicked = IsPressed && HitTest(x, y);
                                IsPressed = false;
                                if (clicked) OnClick?.Invoke(this, EventArgs.Empty);
                        }
                }

                /// <summary>Header row which right-aligns its controls to the panel width</summary>
                private sealed class HeaderRow : GLHBoxContainer
                {
                        public HeaderRow(BaseRenderer renderer) : base(renderer)
                        {
                        }

                        public override void PerformLayout()
                        {
                                if (Children.Count < 5)
                                {
                                        base.PerformLayout();
                                        return;
                                }
                                Children[0].Location = new Vector2(Location.X + 2f, Location.Y + 3f);
                                Children[0].Size = new Vector2(18f, 18f);
                                Children[1].Location = new Vector2(Location.X + 22f, Location.Y);
                                Children[1].Size = new Vector2(24f, 24f);
                                Children[3].Location = new Vector2(Location.X + Size.X - 58f, Location.Y + 3f);
                                Children[3].Size = new Vector2(18f, 18f);
                                Children[4].Location = new Vector2(Location.X + Size.X - 38f, Location.Y + 2f);
                                Children[4].Size = new Vector2(36f, 20f);
                                Children[2].Location = new Vector2(Location.X + 50f, Location.Y);
                                Children[2].Size = new Vector2(System.Math.Max(20f, Size.X - 116f), 24f);
                                for (int i = 0; i < Children.Count; i++)
                                {
                                        Children[i].PerformLayout();
                                }
                        }
                }

                private readonly HeaderRow header;
                private readonly GLChevronButton chevron;
                private readonly GLIconButton grip;
                private readonly GLIconButton reset;
                private readonly GLToggle enable;

                /// <summary>Whether the tuning rows are hidden</summary>
                public bool Collapsed = true;
                /// <summary>Display name of the pass, used by the drag ghost</summary>
                public string Title { get; }

                /// <summary>Raised when the enable switch is flipped</summary>
                public EventHandler EnableChanged;
                /// <summary>Raised when the reset icon is clicked</summary>
                public EventHandler ResetRequested;

                public bool EnabledChecked
                {
                        get { return enable.Checked; }
                }

                public GLPostFxGroup(BaseRenderer renderer, string title, bool enabled) : base(renderer)
                {
                        IsVisible = true;
                        Title = title;
                        header = new HeaderRow(renderer) { Spacing = 8f, DrawBackground = true };
                        header.Size = new Vector2(300f, 24f);

                        grip = new GLIconButton(renderer, renderer.PassReorderTexture);
                        header.Children.Add(grip);

                        chevron = new GLChevronButton(renderer, renderer.SidebarExpandTexture, renderer.PassChevronDownTexture) { Size = new Vector2(24f, 24f) };
                        chevron.OnClick += (s, e) => SetCollapsed(!Collapsed);
                        header.Children.Add(chevron);

                        var name = new Label(renderer, title)
                        {
                                BackgroundColor = new Color128(0f, 0f, 0f, 0f),
                                Size = new Vector2(220f, 24f)
                        };
                        header.Children.Add(name);

                        reset = new GLIconButton(renderer, renderer.PassResetTexture);
                        reset.OnClick += (s, e) => ResetRequested?.Invoke(this, EventArgs.Empty);
                        header.Children.Add(reset);

                        enable = new GLToggle(renderer) { Checked = enabled, Text = "" };
                        enable.ValueChanged += (s, e) => EnableChanged?.Invoke(this, EventArgs.Empty);
                        header.Children.Add(enable);

                        Children.Add(header);
                }

                /// <summary>Adds a tuning row which is hidden while the group is collapsed</summary>
                public void AddRow(GLControl row)
                {
                        row.IsVisible = !Collapsed;
                        Children.Add(row);
                }

                public void SetCollapsed(bool value)
                {
                        Collapsed = value;
                        chevron.Expanded = !value;
                        for (int i = 1; i < Children.Count; i++)
                        {
                                Children[i].IsVisible = !value;
                        }
                        PerformLayout();
                }

                public override void PerformLayout()
                {
                        header.Location = Location;
                        header.Size = new Vector2(Size.X, 24f);
                        header.PerformLayout();
                        if (Collapsed)
                        {
                                Size = new Vector2(Size.X, 24f);
                                return;
                        }
                        double y = 24f + 4f;
                        for (int i = 1; i < Children.Count; i++)
                        {
                                GLControl row = Children[i];
                                row.Location = new Vector2(Location.X + 8f, Location.Y + y);
                                row.Size = new Vector2(System.Math.Max(40f, Size.X - 8f), row.Size.Y);
                                row.PerformLayout();
                                y += row.Size.Y + 4f;
                        }
                        Size = new Vector2(Size.X, (float)(y - 4f));
                }

                /// <summary>True when the pointer is on the grip or empty header space, not on a button</summary>
                public bool IsOnDragGrip(int x, int y)
                {
                        if (x < header.Location.X || x > header.Location.X + header.Size.X ||
                            y < header.Location.Y || y > header.Location.Y + header.Size.Y)
                        {
                                return false;
                        }
                        if (chevron.HitTest(x, y) || reset.HitTest(x, y) || enable.HitTest(x, y))
                        {
                                return false;
                        }
                        return true;
                }

                /// <summary>
                /// Pressing the grip marks the group as held so the parent list can start a drag.
                /// The reorder itself is handled by GLPostFxList and only committed on release.
                /// </summary>
                public override void MouseDown(int x, int y)
                {
                        if (!IsVisible || !Enabled) return;
                        if (IsOnDragGrip(x, y))
                        {
                                IsPressed = true;
                                CurrentlySelected = true;
                                return;
                        }
                        base.MouseDown(x, y);
                }
        }
}
