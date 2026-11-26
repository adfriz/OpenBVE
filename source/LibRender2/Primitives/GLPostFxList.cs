using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
        /// <summary>Arguments for a completed pass-stack drag</summary>
        public sealed class PostFxReorderEventArgs : EventArgs
        {
                /// <summary>Index of the pass which was dragged</summary>
                public int FromIndex { get; }
                /// <summary>Final index the pass should occupy in the chain</summary>
                public int ToIndex { get; }

                public PostFxReorderEventArgs(int fromIndex, int toIndex)
                {
                        FromIndex = fromIndex;
                        ToIndex = toIndex;
                }
        }

        /// <summary>
        /// Scroll container holding the post-processing pass groups. It owns the whole drag
        /// interaction: a lifted copy of the grabbed header follows the pointer, a drop line
        /// shows the slot the pass will land in, and the chain is only reordered on release.
        /// </summary>
        public sealed class GLPostFxList : GLScrollContainer
        {
                private GLPostFxGroup dragged;
                private int draggedIndex;
                private bool dragging;
                private double pointerX, pointerY;
                private double ghostX, ghostY;
                private double grabOffsetX, grabOffsetY;
                private int insertIndex;
                private double indicatorY;
                private double grabAlpha, indicatorAlpha;
                private double dropFlashY = -1.0;
                private double dropFlashAlpha;

                /// <summary>Raised once when a dragged pass is released over a valid slot</summary>
                public event EventHandler<PostFxReorderEventArgs> ReorderRequested;

                public GLPostFxList(BaseRenderer renderer) : base(renderer)
                {
                        Spacing = 6f;
                        Padding = 8f;
                }

                private List<GLPostFxGroup> Groups()
                {
                        List<GLPostFxGroup> groups = new List<GLPostFxGroup>();
                        for (int i = 0; i < Children.Count; i++)
                        {
                                if (Children[i] is GLPostFxGroup group)
                                {
                                        groups.Add(group);
                                }
                        }
                        return groups;
                }

                /// <summary>Whether the pointer is vertically inside the scrollable pass area</summary>
                private bool PointerInList => pointerY >= ViewportTop && pointerY <= ViewportTop + ViewportHeight;

                /// <summary>The Y of the line separating the pass above the insertion slot from the one below</summary>
                private double TargetIndicatorY()
                {
                        List<GLPostFxGroup> groups = Groups();
                        if (groups.Count == 0) return ViewportTop;
                        if (insertIndex < groups.Count)
                        {
                                return groups[insertIndex].Location.Y - Spacing * 0.5;
                        }
                        GLPostFxGroup last = groups[groups.Count - 1];
                        return last.Location.Y + last.Size.Y + Spacing * 0.5;
                }

                /// <summary>Finds the slot the pointer currently hovers, by comparing against each header's middle</summary>
                private void UpdateInsertIndex()
                {
                        List<GLPostFxGroup> groups = Groups();
                        int slot = groups.Count;
                        for (int i = 0; i < groups.Count; i++)
                        {
                                if (pointerY < groups[i].Location.Y + groups[i].Size.Y * 0.5)
                                {
                                        slot = i;
                                        break;
                                }
                        }
                        insertIndex = slot;
                }

                /// <summary>Discards any active drag, e.g. when the list is rebuilt after a reset</summary>
                public void CancelDrag()
                {
                        if (dragged != null)
                        {
                                dragged.IsPressed = false;
                        }
                        dragging = false;
                        dragged = null;
                        IsPressed = false;
                }

                public override void MouseDown(int x, int y)
                {
                        if (!IsVisible || !Enabled) return;
                        List<GLPostFxGroup> groups = Groups();
                        for (int i = 0; i < groups.Count; i++)
                        {
                                GLPostFxGroup group = groups[i];
                                if (!group.IsVisible || !group.IsOnDragGrip(x, y)) continue;
                                group.MouseDown(x, y); // claim the press (also sets IsPressed)
                                // Keep receiving moves and the final up even when the pointer
                                // leaves the tab area; otherwise the drag would never commit.
                                IsPressed = true;
                                dragging = true;
                                dragged = group;
                                draggedIndex = i;
                                pointerX = ghostX = x;
                                pointerY = ghostY = y;
                                grabOffsetX = x - group.Location.X;
                                grabOffsetY = y - group.Location.Y;
                                insertIndex = i;
                                indicatorY = TargetIndicatorY();
                                grabAlpha = 0.0;
                                indicatorAlpha = 0.0;
                                dropFlashAlpha = 0.0;
                                return;
                        }
                        base.MouseDown(x, y);
                }

                public override void MouseMove(int x, int y)
                {
                        if (dragging)
                        {
                                pointerX = x;
                                pointerY = y;
                                UpdateInsertIndex();
                        }
                        base.MouseMove(x, y);
                }

                public override void MouseUp(int x, int y)
                {
                        if (dragging)
                        {
                                pointerX = x;
                                pointerY = y;
                                UpdateInsertIndex();
                                bool valid = PointerInList;
                                int from = draggedIndex;
                                int to = insertIndex > from ? insertIndex - 1 : insertIndex;
                                dragged.IsPressed = false;
                                IsPressed = false;
                                dragging = false;
                                dragged = null;
                                base.MouseUp(x, y);
                                if (valid && to != from)
                                {
                                        dropFlashY = TargetIndicatorY();
                                        dropFlashAlpha = 1.0;
                                        ReorderRequested?.Invoke(this, new PostFxReorderEventArgs(from, to));
                                }
                                return;
                        }
                        base.MouseUp(x, y);
                }

                /// <summary>
                /// Advances the time-based easing once per frame. Called from the menu's draw
                /// loop so the ghost and drop line stay smooth independently of frame rate.
                /// </summary>
                public void UpdateAnimation(double timeElapsed)
                {
                        double dt = timeElapsed > 0.0 && timeElapsed < 0.25 ? timeElapsed : 1.0 / 60.0;
                        if (dragging)
                        {
                                // Exponential smoothing: the lifted card trails the pointer slightly
                                // instead of snapping to every raw mouse sample.
                                double follow = 1.0 - System.Math.Exp(-dt / 0.035);
                                ghostX += (pointerX - ghostX) * follow;
                                ghostY += (pointerY - ghostY) * follow;
                                double settle = 1.0 - System.Math.Exp(-dt / 0.045);
                                indicatorY += (TargetIndicatorY() - indicatorY) * settle;
                                grabAlpha = System.Math.Min(1.0, grabAlpha + dt / 0.09);
                                indicatorAlpha = System.Math.Min(1.0, indicatorAlpha + dt / 0.09);

                                // Near the top/bottom edge, scroll so passes outside the viewport
                                // can still be reached without dropping the drag.
                                double top = ViewportTop;
                                double bottom = top + ViewportHeight;
                                const double zone = 40.0;
                                if (pointerY < top + zone && ScrollOffset > 0.0)
                                {
                                        ScrollBy(-((top + zone - pointerY) / zone) * 260.0 * dt);
                                }
                                else if (pointerY > bottom - zone && ScrollOffset < MaxScroll)
                                {
                                        ScrollBy(((pointerY - (bottom - zone)) / zone) * 260.0 * dt);
                                }
                        }
                        else if (dropFlashAlpha > 0.0)
                        {
                                dropFlashAlpha = System.Math.Max(0.0, dropFlashAlpha - dt / 0.28);
                        }
                }

                public override void Draw()
                {
                        base.Draw(); // groups + scrollbar first, drag overlay last so it stays on top

                        float innerLeft = (float)(Location.X + Padding);
                        float innerWidth = (float)System.Math.Max(0.0, Size.X - Padding * 2f - ScrollbarWidth - 4f);

                        if (dropFlashAlpha > 0.0)
                        {
                                float a = (float)dropFlashAlpha;
                                Renderer.Rectangle.Draw(null, new Vector2(innerLeft, (float)dropFlashY - 1f), new Vector2(innerWidth, 3f), new Color128(AccentColor.R, AccentColor.G, AccentColor.B, 0.8f * a));
                        }

                        if (!dragging || dragged == null) return;
                        float ga = (float)grabAlpha;

                        // The lifted row stays in place but is dimmed to show it is the one being moved.
                        if (dragged.IsVisible)
                        {
                                Renderer.Rectangle.Draw(null, new Vector2(dragged.Location.X, dragged.Location.Y), new Vector2(dragged.Size.X, 24f), new Color128(0.0f, 0.0f, 0.0f, 0.4f * ga));
                        }

                        // Drop line: bright when the pointer is over a valid slot, faint otherwise.
                        float ia = (float)indicatorAlpha * (PointerInList ? 1f : 0.25f);
                        Renderer.Rectangle.Draw(null, new Vector2(innerLeft, (float)indicatorY - 3f), new Vector2(innerWidth, 7f), new Color128(AccentColor.R, AccentColor.G, AccentColor.B, 0.2f * ia));
                        Renderer.Rectangle.Draw(null, new Vector2(innerLeft, (float)indicatorY - 1f), new Vector2(innerWidth, 2f), new Color128(AccentHoverColor.R, AccentHoverColor.G, AccentHoverColor.B, 0.95f * ia));

                        // Ghost card: a copy of the header which follows the pointer with easing.
                        float gx = (float)(ghostX - grabOffsetX);
                        float gy = (float)(ghostY - grabOffsetY);
                        Vector2 ghostPos = new Vector2(gx, gy);
                        Vector2 ghostSize = new Vector2(innerWidth, 24f);
                        Renderer.Rectangle.DrawRounded(null, new Vector2(gx + 3f, gy + 4f), ghostSize, 6f, new Color128(0.0f, 0.0f, 0.0f, 0.45f * ga));
                        Renderer.Rectangle.DrawRounded(null, ghostPos, ghostSize, 6f, new Color128(0.16f, 0.19f, 0.23f, 0.97f * ga));
                        Renderer.Rectangle.Draw(null, ghostPos, new Vector2(ghostSize.X, 2f), AccentColor);
                        if (Renderer.PassReorderTexture != null)
                        {
                                Renderer.Rectangle.Draw(Renderer.PassReorderTexture, new Vector2(gx + 4f, gy + 3f), new Vector2(18f, 18f), new Color128(1f, 1f, 1f, ga));
                        }
                        Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, dragged.Title, new Vector2(gx + 28f, gy + 3f), TextAlignment.TopLeft, new Color128(1f, 1f, 1f, ga));
                }
        }
}
