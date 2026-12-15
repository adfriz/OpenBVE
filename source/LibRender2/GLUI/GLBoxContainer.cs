using System.Collections.Generic;
using OpenBveApi.Math;
using OpenBveApi.Colors;

namespace LibRender2.Primitives
{
        public enum BoxDirection
        {
                Horizontal,
                Vertical
        }

        /// <summary>Godot-style size flags honoured by box containers. The main axis is the
        /// container's direction; the other axis is the cross axis.</summary>
        public enum GLSizeFlag
        {
                /// <summary>Keep the control's own size, aligned to the start of the cross axis.</summary>
                None,
                /// <summary>On the cross axis, fill the container's available space.</summary>
                Fill,
                /// <summary>On the main axis, take a share of the extra space.</summary>
                Expand,
                /// <summary>On the cross axis, keep the own size and align to the start.</summary>
                ShrinkBegin,
                /// <summary>On the cross axis, keep the own size and centre it.</summary>
                ShrinkCenter,
                /// <summary>On the cross axis, keep the own size and align to the end.</summary>
                ShrinkEnd
        }

        /// <summary>How a box container aligns the whole child block on the main axis when no child expands (Godot BoxContainer.alignment).</summary>
        public enum GLBoxAlignment
        {
                Begin,
                Center,
                End
        }

        public class GLBoxContainer : GLContainer
        {

		/// <summary>Sorting container: owns child rects (Godot Container).</summary>
		public override bool IsSortingContainer => true;
                public BoxDirection Direction = BoxDirection.Vertical;
                public float Spacing = 4f;
                /// <summary>Padding applied to all sides of the container before laying out children</summary>
                public float Padding = 0f;
                /// <summary>Main-axis alignment of the child block when no expanding child absorbs the spare space.</summary>
                public GLBoxAlignment Alignment = GLBoxAlignment.Begin;

                /// <summary>Whether to draw a background (and hover/focus highlight) behind the children</summary>
                public bool DrawBackground = false;
                /// <summary>Highlight color applied when the pointer is over this container</summary>
                public Color128 HoverColor = new Color128(1.0f, 1.0f, 1.0f, 0.06f);
                /// <summary>Highlight color applied when this container holds keyboard focus</summary>
                public Color128 FocusColor
                {
                        get => StyleColor(GLStyleKey.BoxFocus, () => GLTheme.WithAlpha(GLTheme.Accent, 0.18f));
                        set => SetStyleColor(GLStyleKey.BoxFocus, value);
                }

                public GLBoxContainer(BaseRenderer renderer) : base(renderer)
                {
                        IsVisible = true;
                }

                private static bool HasFlag(GLSizeFlags flags, GLSizeFlags flag) => (flags & flag) != 0;

                private bool MainExpand(GLControl child)
                {
                        GLSizeFlags flags = Direction == BoxDirection.Horizontal ? child.SizeFlagsHorizontal : child.SizeFlagsVertical;
                        return HasFlag(flags, GLSizeFlags.Expand);
                }

                /// <summary>Main-axis base size: the bound minimum size, or 0 for an expanding child without one (legacy MinSize base).</summary>
                private double MainBase(GLControl child, bool expand)
                {
                        bool horizontal = Direction == BoxDirection.Horizontal;
                        double bound = horizontal ? child.GetBoundMinimumSize().X : child.GetBoundMinimumSize().Y;
                        if (expand) return bound;
                        double own = horizontal ? child.Size.X : child.Size.Y;
                        return System.Math.Max(own, bound);
                }

                /// <summary>Cross-axis minimum size used by GetMinimumSize(): the bound minimum only. Falling back to the child's current Size made this container's intrinsic minimum depend on allocated size - a Fill child's cross size is parent-determined, so after a window restore the stale maximized width won over correct custom minimums and centred content shifted off-window.</summary>
                private double CrossMinimum(GLControl child)
                {
                        bool horizontal = Direction == BoxDirection.Horizontal;
                        return horizontal ? child.GetBoundMinimumSize().Y : child.GetBoundMinimumSize().X;
                }

                /// <summary>Godot BoxContainer minimum size: main axis sums child minimums (+spacing/padding), cross axis takes the largest child minimum.</summary>
                public override Vector2 GetMinimumSize()
                {
                        bool horizontal = Direction == BoxDirection.Horizontal;
                        double main = Padding * 2.0;
                        double cross = Padding * 2.0;
                        int visible = 0;
                        for (int i = 0; i < Children.Count; i++)
                        {
                                GLControl child = Children[i];
                                if (child == null || !child.IsVisible) continue;
                                bool expand = MainExpand(child);
                                double childMain = expand ? MainBase(child, true) : MainBase(child, false);
                                main += childMain + (visible > 0 ? Spacing : 0.0);
                                double childCross = CrossMinimum(child);
                                if (childCross + Padding * 2.0 > cross) cross = childCross + Padding * 2.0;
                                visible++;
                        }
                        return horizontal ? new Vector2((float)main, (float)cross) : new Vector2((float)cross, (float)main);
                }

                /// <summary>Godot Container maximum size with propagate_maximum_size: main axis sums the propagating children's combined maximums, cross axis takes their largest; an unlimited child makes that axis unlimited. Returns unlimited when no child propagates.</summary>
                public override Vector2 GetMaximumSize()
                {
                        bool horizontal = Direction == BoxDirection.Horizontal;
                        double main = Padding * 2.0;
                        double cross = Padding * 2.0;
                        bool any = false;
                        bool mainUnlimited = false;
                        bool crossUnlimited = false;
                        int visible = 0;
                        for (int i = 0; i < Children.Count; i++)
                        {
                                GLControl child = Children[i];
                                if (child == null || !child.IsVisible) continue;
                                if (!child.PropagateMaximumSize) continue;
                                any = true;
                                Vector2 childMax = child.GetCombinedMaximumSize();
                                double childMain = horizontal ? childMax.X : childMax.Y;
                                double childCross = horizontal ? childMax.Y : childMax.X;
                                if (childMain < 0.0) mainUnlimited = true;
                                else main += childMain + (visible > 0 ? Spacing : 0.0);
                                if (childCross < 0.0) crossUnlimited = true;
                                else if (childCross + Padding * 2.0 > cross) cross = childCross + Padding * 2.0;
                                visible++;
                        }
                        if (!any) return new Vector2(-1.0, -1.0);
                        double w = horizontal ? (mainUnlimited ? -1.0 : main) : (crossUnlimited ? -1.0 : cross);
                        double h = horizontal ? (crossUnlimited ? -1.0 : cross) : (mainUnlimited ? -1.0 : main);
                        return new Vector2(w, h);
                }

                /// <summary>Positions children along the container's layout direction and recurses into them (Godot BoxContainer sort).</summary>
                public override void PerformLayout()
                {
			if (IsLayoutSuspended) return;
			BindChildren();
                        bool horizontal = Direction == BoxDirection.Horizontal;
                        double innerMain = System.Math.Max(0.0, (horizontal ? Size.X : Size.Y) - Padding * 2.0);
                        double innerCross = System.Math.Max(0.0, (horizontal ? Size.Y : Size.X) - Padding * 2.0);

                        var visible = new List<GLControl>();
                        for (int i = 0; i < Children.Count; i++)
                        {
                                if (Children[i].IsVisible) visible.Add(Children[i]);
                        }

                        double fixedMain = System.Math.Max(0, visible.Count - 1) * Spacing;
                        double ratioTotal = 0.0;
                        for (int i = 0; i < visible.Count; i++)
                        {
                                GLControl child = visible[i];
                                bool expand = MainExpand(child);
                                if (expand)
                                {
                                        ratioTotal += System.Math.Max(0.0, child.StretchRatio);
                                        fixedMain += MainBase(child, true);
                                }
                                else
                                {
                                        fixedMain += MainBase(child, false);
                                }
                        }
                        double extra = innerMain - fixedMain;

                        double offset = Padding;
                        if (extra > 0.0 && ratioTotal <= 0.0)
                        {
                                if (Alignment == GLBoxAlignment.Center) offset += extra * 0.5;
                                else if (Alignment == GLBoxAlignment.End) offset += extra;
                        }

                        for (int i = 0; i < visible.Count; i++)
                        {
                                GLControl child = visible[i];
                                GLSizeFlags mainFlags = horizontal ? child.SizeFlagsHorizontal : child.SizeFlagsVertical;
                                bool expand = HasFlag(mainFlags, GLSizeFlags.Expand);
                                double baseMain = MainBase(child, expand);
                                double allocation = baseMain;
                                if (expand && ratioTotal > 0.0 && extra > 0.0)
                                {
                                        allocation += extra * System.Math.Max(0.0, child.StretchRatio) / ratioTotal;
                                }
                                allocation = System.Math.Max(0.0, allocation);

                                double main;
                                double mainOffset = 0.0;
                                if (!expand || HasFlag(mainFlags, GLSizeFlags.Fill))
                                {
                                        main = allocation;
                                }
                                else
                                {
                                        // Expand without Fill: the allocation grows but the rect keeps the base
                                        // size, aligned by the shrink flags (Godot behaviour).
                                        main = baseMain;
                                        if (HasFlag(mainFlags, GLSizeFlags.ShrinkCenter)) mainOffset = (allocation - main) * 0.5;
                                        else if (HasFlag(mainFlags, GLSizeFlags.ShrinkEnd)) mainOffset = allocation - main;
                                }
                                main = System.Math.Max(0.0, main);

                                GLSizeFlags crossFlags = horizontal ? child.SizeFlagsVertical : child.SizeFlagsHorizontal;
                                double crossBound = horizontal ? child.GetBoundMinimumSize().Y : child.GetBoundMinimumSize().X;
                                double cross = horizontal ? child.Size.Y : child.Size.X;
                                if (crossBound > cross) cross = crossBound;
                                double crossStart = Padding;
                                if (HasFlag(crossFlags, GLSizeFlags.Fill))
                                {
                                        cross = innerCross;
                                }
                                else if (HasFlag(crossFlags, GLSizeFlags.ShrinkCenter))
                                {
                                        crossStart += (innerCross - cross) * 0.5;
                                }
                                else if (HasFlag(crossFlags, GLSizeFlags.ShrinkEnd))
                                {
                                        crossStart += innerCross - cross;
                                }
                                cross = System.Math.Max(0.0, cross);
                                if (crossStart < Padding) crossStart = Padding;

                                // Godot fit_child_in_rect clamps the child rect to its combined maximum
                                // size; the slot advance below still uses the full allocation.
                                Vector2 childMax = child.GetCombinedMaximumSize();
                                if (horizontal)
                                {
                                        if (childMax.X >= 0.0) main = System.Math.Min(main, childMax.X);
                                        if (childMax.Y >= 0.0) cross = System.Math.Min(cross, childMax.Y);
                                }
                                else
                                {
                                        if (childMax.X >= 0.0) cross = System.Math.Min(cross, childMax.X);
                                        if (childMax.Y >= 0.0) main = System.Math.Min(main, childMax.Y);
                                }
                                main = System.Math.Max(0.0, main);
                                cross = System.Math.Max(0.0, cross);

                                // Local-space assignment (parent-relative migration): offset/crossStart
                                // are already coordinates inside this container; LocalLocation
                                // translates them to the child's global rect.
                                if (horizontal)
                                {
                                        child.Size = new Vector2(main, cross);
                                        double mainPosition = offset + mainOffset;
                                        // Godot RTL: the main axis runs right-to-left (first child at the
                                        // right edge, allocation mirrored within the inner rect).
                                        if (IsLayoutRtl())
                                        {
                                                mainPosition = Padding + innerMain - (offset - Padding) - mainOffset - main;
                                        }
                                        child.LocalLocation = new Vector2(mainPosition, crossStart);
                                }
                                else
                                {
                                        child.Size = new Vector2(cross, main);
                                        child.LocalLocation = new Vector2(crossStart, offset + mainOffset);
                                }
                                offset += allocation + Spacing;
                                child.PerformLayout();
                        }
                        ClearLayoutDirty();
                }

                /// <summary>Natural width from the box minimum size, falling back to the current size when no child defines one.</summary>
                public override float DesiredWidth
                {
                        get
                        {
                                float w = (float)GetMinimumSize().X;
                                return w > 0f ? w : (float)Size.X;
                        }
                }

                /// <summary>Natural height: vertical boxes sum visible children (+spacing/padding); horizontal boxes take the tallest child.</summary>
                public override float DesiredHeight
                {
                        get
                        {
                                float h = (float)GetMinimumSize().Y;
                                return h > 0f ? h : (float)Size.Y;
                        }
                }

                public override void Draw()
                {
                        if (!IsVisible) return;
                        // Sorting happens in base.Draw, gated on IsLayoutDirty/newly bound children (ancestor sorts already recursed this frame); the background below uses this box's own rect.
                        if (DrawBackground)
                        {
                                // A fully transparent hover/focus colour means "no highlight" (the details
				// and packages panels set it that way): keep BackgroundColor then, instead
				// of drawing nothing and letting the opaque panel turn transparent on hover.
				Color128 bg = BackgroundColor;
				if (KeyboardFocused && FocusColor.A > 0.001f) bg = FocusColor;
				else if (CurrentlySelected && HoverColor.A > 0.001f) bg = HoverColor;
                                if (bg.A > 0.001f)
                                {
                                        Renderer.Rectangle.DrawRounded(null, GlobalLocation, Size, 6f, bg);
                                }
                        }
                        base.Draw();
                }
        }

        public class GLHBoxContainer : GLBoxContainer
        {
                public GLHBoxContainer(BaseRenderer renderer) : base(renderer)
                {
                        Direction = BoxDirection.Horizontal;
                }
        }

        public class GLVBoxContainer : GLBoxContainer
        {
                public GLVBoxContainer(BaseRenderer renderer) : base(renderer)
                {
                        Direction = BoxDirection.Vertical;
                }
        }
}
