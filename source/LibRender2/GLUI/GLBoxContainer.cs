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

        public class GLBoxContainer : GLContainer
        {
                public BoxDirection Direction = BoxDirection.Vertical;
                public float Spacing = 4f;
                /// <summary>Padding applied to all sides of the container before laying out children</summary>
                public float Padding = 0f;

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

                /// <summary>Positions children along the container's layout direction and recurses into them</summary>
                public override void PerformLayout()
                {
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
                                bool expand = horizontal ? child.SizeFlagHorizontal == GLSizeFlag.Expand : child.SizeFlagVertical == GLSizeFlag.Expand;
                                if (expand)
                                {
                                        ratioTotal += System.Math.Max(0.0, child.StretchRatio);
                                        fixedMain += horizontal ? child.MinSize.X : child.MinSize.Y;
                                }
                                else
                                {
                                        fixedMain += horizontal ? child.Size.X : child.Size.Y;
                                }
                        }
                        double extra = innerMain - fixedMain;

                        double offset = Padding;
                        for (int i = 0; i < visible.Count; i++)
                        {
                                GLControl child = visible[i];
                                bool expand = horizontal ? child.SizeFlagHorizontal == GLSizeFlag.Expand : child.SizeFlagVertical == GLSizeFlag.Expand;
                                double main = expand ? (horizontal ? child.MinSize.X : child.MinSize.Y) : (horizontal ? child.Size.X : child.Size.Y);
                                if (expand && ratioTotal > 0.0 && extra > 0.0)
                                {
                                        main += extra * System.Math.Max(0.0, child.StretchRatio) / ratioTotal;
                                }
                                main = System.Math.Max(0.0, main);

                                GLSizeFlag crossFlag = horizontal ? child.SizeFlagVertical : child.SizeFlagHorizontal;
                                double cross = horizontal ? child.Size.Y : child.Size.X;
                                double crossStart = Padding;
                                if (crossFlag == GLSizeFlag.Fill)
                                {
                                        cross = innerCross;
                                }
                                else
                                {
                                        switch (crossFlag)
                                        {
                                                case GLSizeFlag.ShrinkCenter:
                                                        crossStart += (innerCross - cross) / 2.0;
                                                        break;
                                                case GLSizeFlag.ShrinkEnd:
                                                        crossStart += innerCross - cross;
                                                        break;
                                        }
                                }
                                cross = System.Math.Max(0.0, cross);

                                if (horizontal)
                                {
                                        child.Size = new Vector2(main, cross);
                                        child.Location = new Vector2(Location.X + offset, Location.Y + crossStart);
                                }
                                else
                                {
                                        child.Size = new Vector2(cross, main);
                                        child.Location = new Vector2(Location.X + crossStart, Location.Y + offset);
                                }
                                offset += main + Spacing;
                                child.PerformLayout();
                        }
                }

                /// <summary>Natural height: vertical boxes sum visible children (+spacing/padding); horizontal boxes take the tallest child.</summary>
                public override float DesiredHeight
                {
                        get
                        {
                                double result = Padding * 2.0;
                                bool horizontal = Direction == BoxDirection.Horizontal;
                                int visible = 0;
                                for (int i = 0; i < Children.Count; i++)
                                {
                                        if (!Children[i].IsVisible) continue;
                                        float childH = Children[i].DesiredHeight;
                                        result = horizontal ? System.Math.Max(result, Padding * 2.0 + childH) : result + childH + (visible > 0 ? Spacing : 0.0);
                                        visible++;
                                }
                                return (float)result;
                        }
                }

                public override void Draw()
                {
                        if (!IsVisible) return;
                        // Layout is deterministic and idempotent: run it each frame so input and draw agree
                        PerformLayout();
                        if (DrawBackground)
                        {
                                Color128 bg = KeyboardFocused ? FocusColor : (CurrentlySelected ? HoverColor : BackgroundColor);
                                if (bg.A > 0.001f)
                                {
                                        Renderer.Rectangle.DrawRounded(null, Location, Size, 6f, bg);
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
