using System;
using LibRender2.SilkNet;
using OpenBveApi.Math;
using OpenBveApi.Colors;

namespace LibRender2.Primitives
{
        /// <summary>A vertically scrollable container which paginates its children.</summary>
        /// <remarks>
        /// Children are laid out top-to-bottom (baked with the current scroll offset, so draw
        /// and hit-testing always agree). Only children which fit entirely within the viewport
        /// are made visible, which keeps content from spilling outside the container without
        /// needing GL scissor clipping.
        /// </remarks>
        public class GLScrollContainer : GLContainer
        {

		/// <summary>Sorting container: owns child rects (Godot Container).</summary>
		public override bool IsSortingContainer => true;
                private readonly GLScrollState scroll = new GLScrollState();

                /// <summary>The current vertical scroll offset in pixels (0 = top)</summary>
                public double ScrollOffset
                {
                        get => scroll.Offset;
                        set { scroll.Offset = value; scroll.Clamp(); TouchScrollbar(); MarkLayoutDirty(); }
                }
                /// <summary>The maximum valid scroll offset</summary>
                public double MaxScroll
                {
                        get => scroll.Max;
                        set { scroll.Max = value; scroll.Clamp(); }
                }
                /// <summary>The measured total height of the content</summary>
                public double ContentHeight = 0.0;

                /// <summary>Padding applied inside the container before laying out children</summary>
                public float Padding = 0f;
                /// <summary>Right padding override; negative falls back to <see cref="Padding"/>. Zero keeps content flush with the right edge (e.g. a canvas pane with an overlay scrollbar).</summary>
                public float PaddingRight = -1f;
                /// <summary>Bottom padding override; negative falls back to <see cref="Padding"/>. Zero keeps content flush with the bottom edge.</summary>
                public float PaddingBottom = -1f;
                /// <summary>Effective right padding: <see cref="PaddingRight"/> when non-negative, else <see cref="Padding"/>.</summary>
                public float EffectivePaddingRight => PaddingRight >= 0f ? PaddingRight : Padding;
                /// <summary>Effective bottom padding: <see cref="PaddingBottom"/> when non-negative, else <see cref="Padding"/>.</summary>
                public float EffectivePaddingBottom => PaddingBottom >= 0f ? PaddingBottom : Padding;
                /// <summary>Vertical spacing between children</summary>
                public float Spacing = 4f;
                /// <summary>The width of the scrollbar</summary>
                public float ScrollbarWidth = 8f;
                /// <summary>How long the overlay scrollbar stays visible after scrolling while the pointer is away (ms).</summary>
                public int ScrollbarAutoHideMs = 1200;
                private int lastScrollActivity;
                private int lastPointerX = -1;
                private int lastPointerY = -1;

                /// <summary>Marks scroll activity so the auto-hiding overlay scrollbar shows briefly.</summary>
                private void TouchScrollbar()
                {
                        lastScrollActivity = Environment.TickCount;
                }
                /// <summary>How far one wheel notch / arrow key scrolls, in pixels</summary>
                public double Step
                {
                        get => scroll.Step;
                        set => scroll.Step = value;
                }

                /// <summary>Whether children are stretched to the container's inner width</summary>
                public bool StretchChildren = true;
                /// <summary>Whether a scrollbar gutter is reserved inside the right edge when stretching children. Disable for overlay scrollbars: children span the full inner width and the scrollbar draws over their right edge only while <see cref="MaxScroll"/> &gt; 0.</summary>
                public bool ReserveScrollbarGutter = true;

                /// <summary>Draws alternating row backgrounds, like a spreadsheet's zebra stripes.</summary>
                public bool ZebraStriping = false;
                /// <summary>Index of the first striped child (subsequent stripes skip one row each).</summary>
                public int StripeStartIndex = 0;
                /// <summary>Tint for alternating rows; follows the active theme until overridden.</summary>
                public Color128 StripeColor
                {
                        get => StyleColor(GLStyleKey.RowStripe, () => GLTheme.RowStripe);
                        set => SetStyleColor(GLStyleKey.RowStripe, value);
                }

                public Color128 ScrollbarTrackColor
                {
                        get => StyleColor(GLStyleKey.ScrollbarTrack, () => GLTheme.ScrollbarTrack);
                        set => SetStyleColor(GLStyleKey.ScrollbarTrack, value);
                }

                public Color128 ScrollbarHandleColor
                {
                        get => StyleColor(GLStyleKey.ScrollbarHandle, () => GLTheme.ScrollbarHandle);
                        set => SetStyleColor(GLStyleKey.ScrollbarHandle, value);
                }

                private readonly GLDragState drag = new GLDragState();

                public override bool IsPointerCaptured => drag.Active;

                public GLScrollContainer(BaseRenderer renderer) : base(renderer)
                {
                        IsVisible = true;
                        ClipChildren = true;
                }

                /// <summary>Viewport minimum size (Godot ScrollContainer): never the content size on either axis. The container is sized by its parent and scrolls when the content exceeds the viewport; reporting content size made anchored parents clamp the viewport to the previous content size - on height that left MaxScroll at 0 (no scrollbar at small windows), on width it pushed the scrollbar off-window after maximize/restore. Stretching containers report padding + scrollbar width; non-stretching ones keep the widest child's width. Parents wanting natural size set CustomMinimumSize explicitly.</summary>
                public override Vector2 GetMinimumSize()
                {
                        double width = Padding + EffectivePaddingRight;
                        if (StretchChildren)
                        {
                                if (ReserveScrollbarGutter)
                                {
                                        width += ScrollbarWidth;
                                }
                        }
                        else
                        {
                                for (int i = 0; i < Children.Count; i++)
                                {
                                        GLControl child = Children[i];
                                        if (child == null || !child.IsVisible) continue;
                                        Vector2 min = child.GetEffectiveMinimumSize();
                                        if (min.X + Padding + EffectivePaddingRight > width) width = min.X + Padding + EffectivePaddingRight;
                                }
                        }
                        return new Vector2((float)width, (float)(Padding + EffectivePaddingBottom));
                }

                /// <summary>The top of the scrollable viewport</summary>
                public double ViewportTop => Location.Y + Padding;
                /// <summary>Viewport top in global coordinates (for drawing/input; ViewportTop stays container-local for child culling).</summary>
                public double GlobalViewportTop => GlobalLocation.Y + Padding;
                /// <summary>The height of the scrollable viewport</summary>
                public double ViewportHeight => System.Math.Max(0.0, Size.Y - Padding - EffectivePaddingBottom);
                /// <summary>The X co-ordinate of the scrollbar</summary>
                private double ScrollbarX => GlobalLocation.X + Size.X - ScrollbarWidth;
                /// <summary>The height of the scrollbar handle</summary>
                private double HandleHeight => ContentHeight <= 0 ? ViewportHeight : System.Math.Max(24.0, ViewportHeight * (ViewportHeight / ContentHeight));

                public override void PerformLayout()
                {
			if (IsLayoutSuspended) return;
			BindChildren();
                        double y = 0.0;
                        double innerWidth = System.Math.Max(0.0, Size.X - Padding - EffectivePaddingRight - (StretchChildren && ReserveScrollbarGutter ? ScrollbarWidth : 0));
                        for (int i = 0; i < Children.Count; i++)
                        {
                                GLControl child = Children[i];
                                if (child == null) continue;
                                if (StretchChildren)
                                {
                                        // Godot ScrollContainer fits its child to its minimum size; the
                                        // height never drops below the child's effective minimum height.
                                        double childH = System.Math.Max(child.Size.Y, child.GetEffectiveMinimumSize().Y);
                                        child.Size = new Vector2((float)innerWidth, (float)childH);
                                }
                                child.LocalLocation = new Vector2(Padding, Padding + y - ScrollOffset);
                                y += child.Size.Y + Spacing;
                                child.PerformLayout();
                        }
                        ContentHeight = y > 0 ? y - Spacing : 0.0;
                        double offsetBeforeClamp = scroll.Offset;
                        MaxScroll = System.Math.Max(0.0, ContentHeight - ViewportHeight);
                        ClampScroll();
                        // Stay dirty if clamping moved the offset after child rects were baked with the old offset, so Draw re-sorts once more this frame; otherwise clear (Draw gates its sort on IsLayoutDirty).
                        if (scroll.Offset == offsetBeforeClamp) ClearLayoutDirty();

					// A child only needs to intersect the viewport. Tall children such as expanded
					// sections are clipped by Draw() below instead of vanishing as soon as one edge
					// crosses the boundary. Child locations are container-local here, so the
					// viewport window must be local too (ViewportTop is parent-space and culled
					// the wrong children once the container sat below other controls).
					double top = Padding;
					double bottom = Padding + ViewportHeight;
					for (int i = 0; i < Children.Count; i++)
					{
						GLControl child = Children[i];
						if (child == null) continue;
						child.IsVisible = child.Location.Y + child.Size.Y > top + 0.5 &&
							child.Location.Y < bottom - 0.5;
					}
                }

		public override void Draw()
		{
			if (!IsVisible) return;
			if (IsLayoutDirty) PerformLayout();
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			bool wasScissored = gl != null && gl.IsEnabled(Silk.NET.OpenGL.EnableCap.ScissorTest);
			int[] previous = new int[4];
			if (wasScissored)
			{
				unsafe
				{
					fixed (int* pin = previous)
					{
						gl.GetInteger(Silk.NET.OpenGL.GetPName.ScissorBox, pin);
					}
				}
			}
			try
			{
				int x = (int)System.Math.Floor(GlobalLocation.X);
				int y = (int)System.Math.Floor(Renderer.Screen.Height - (GlobalLocation.Y + Padding + ViewportHeight));
				int w = (int)System.Math.Ceiling(Size.X);
				int h = (int)System.Math.Ceiling(ViewportHeight);
				if (wasScissored)
				{
					int right = System.Math.Min(x + w, previous[0] + previous[2]);
					int top = System.Math.Min(y + h, previous[1] + previous[3]);
					x = System.Math.Max(x, previous[0]);
					y = System.Math.Max(y, previous[1]);
					w = System.Math.Max(0, right - x);
					h = System.Math.Max(0, top - y);
				}
				gl?.Enable(Silk.NET.OpenGL.EnableCap.ScissorTest);
				gl?.Scissor(x, y, (uint)w, (uint)h);
				DrawZebraStripes();
				base.Draw();
				DrawScrollbar();
			}
			finally
			{
				if (wasScissored) gl.Scissor(previous[0], previous[1], (uint)previous[2], (uint)previous[3]);
				else gl?.Disable(Silk.NET.OpenGL.EnableCap.ScissorTest);
			}
		}

                /// <summary>Draws subtle alternating backgrounds behind every other row.</summary>
                private void DrawZebraStripes()
                {
                        if (!ZebraStriping || StripeColor.A <= 0.001f) return;
                        for (int i = System.Math.Max(0, StripeStartIndex); i < Children.Count; i += 2)
                        {
                                GLControl child = Children[i];
                                if (child == null || !child.IsVisible) continue;
                                Renderer.Rectangle.Draw(null,
                                        new Vector2((float)(GlobalLocation.X + Padding), (float)child.GlobalLocation.Y),
                                        new Vector2(child.Size.X, child.Size.Y), StripeColor);
                        }
                }

                private void DrawScrollbar()
                {
                        // Overlay scrollbar: shown while dragging the handle, while the pointer is
                        // over the scrollbar strip, or right after scrolling; hidden otherwise.
                        if (MaxScroll <= 0) return;
                        int elapsed = unchecked(Environment.TickCount - lastScrollActivity);
                        bool onStrip = IsMouseInside && IsOnScrollbar(lastPointerX, lastPointerY);
                        if (!drag.Active && !onStrip && !(elapsed >= 0 && elapsed < ScrollbarAutoHideMs)) return;
                        float sx = (float)ScrollbarX;
                        Renderer.Rectangle.Draw(null, new Vector2(sx, (float)GlobalViewportTop), new Vector2(ScrollbarWidth, (float)ViewportHeight), ScrollbarTrackColor);
                        float handleHeight = (float)HandleHeight;
                        float handleY = (float)(GlobalViewportTop + (ScrollOffset / MaxScroll) * (ViewportHeight - HandleHeight));
                        Renderer.Rectangle.Draw(null, new Vector2(sx, handleY), new Vector2(ScrollbarWidth, handleHeight), ScrollbarHandleColor);
                }

                private void ClampScroll() => scroll.Clamp();

                /// <summary>Scrolls by the given number of pixels (positive scrolls down)</summary>
                public void ScrollBy(double delta)
                {
                        scroll.ScrollBy(delta);
                        TouchScrollbar();
                        PerformLayout();
                }

                /// <summary>Scrolls the container so that the given child is fully visible</summary>
                public void EnsureVisible(GLControl child)
                {
                        if (child == null) return;
                        double offset = 0.0;
                        for (int i = 0; i < Children.Count; i++)
                        {
                                GLControl c = Children[i];
                                if (c == null) continue;
                                if (c == child) break;
                                offset += c.Size.Y + Spacing;
                        }
                        if (offset - ScrollOffset < 0.0)
                        {
                                ScrollOffset = offset;
                        }
                        else if (offset + child.Size.Y - ScrollOffset > ViewportHeight)
                        {
                                ScrollOffset = offset + child.Size.Y - ViewportHeight;
                        }
                        ClampScroll();
                        TouchScrollbar();
                        PerformLayout();
                }

                public override bool HandlesMouseWheel => true;

                public override void MouseWheel(int delta)
                {
                        ScrollBy(-delta * Step);
                }

                public override void KeyDown(OpenBveApi.Input.Key key)
                {
                        if (scroll.HandleKey(key, ViewportHeight)) PerformLayout();
                }

                private bool IsOnScrollbar(int x, int y)
                {
                        return MaxScroll > 0 && x >= ScrollbarX && x <= ScrollbarX + ScrollbarWidth && y >= GlobalViewportTop && y <= GlobalViewportTop + ViewportHeight;
                }

                public override void MouseDown(int x, int y)
                {
                        if (!IsVisible || !Enabled) return;
                        if (IsOnScrollbar(x, y))
                        {
                                TouchScrollbar();
                                drag.Begin(x, y, ScrollOffset);
                                return;
                        }
                        base.MouseDown(x, y);
                }

                public override void SyncPointer()
                {
                        drag.SyncButton();
                        base.SyncPointer();
                }

                public override void MouseMove(int x, int y)
                {
                        if (!IsVisible || !Enabled) return;
                        lastPointerX = x;
                        lastPointerY = y;
                        drag.SyncButton();
                        if (drag.Active)
                        {
                                double range = ViewportHeight - HandleHeight;
                                if (range > 0.0)
                                {
                                        scroll.Offset = drag.ValueAt(x, y, MaxScroll / range, false);
                                        scroll.Clamp();
                                        TouchScrollbar();
                                        PerformLayout();
                                }
                                return;
                        }
                        base.MouseMove(x, y);
                }

                public override void MouseUp(int x, int y)
                {
                        if (drag.Active)
                        {
                                drag.End();
                                return;
                        }
                        base.MouseUp(x, y);
                }
        }
}
