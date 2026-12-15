//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2023, Christopher Lees, The OpenBVE Project
//
//Redistribution and use in source and binary forms, with or without
//modification, are permitted provided that the following conditions are met:
//
//1. Redistributions of source code must retain the above copyright notice, this
//   list of conditions and the following disclaimer.
//2. Redistributions in binary form must reproduce the above copyright notice,
//   this list of conditions and the following disclaimer in the documentation
//   and/or other materials provided with the distribution.
//
//THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
//ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
//WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
//DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
//ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
//(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
//LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
//ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
//(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
//SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
        /// <summary>How a control participates in keyboard focus navigation.</summary>
        public enum GLFocusMode
        {
                /// <summary>Not reachable by focus navigation.</summary>
                None,
                /// <summary>Can be focused by clicking, but not by tab/arrow navigation.</summary>
                Click,
                /// <summary>Can be focused by mouse and keyboard navigation.</summary>
                All
        }

        /// <summary>A side of a control, matching Godot's Side enum (left, top, right, bottom).</summary>
        public enum GLSide
        {
                Left,
                Top,
                Right,
                Bottom
        }

        /// <summary>Which direction a control grows when its minimum size exceeds the anchored rect, matching Godot's GrowDirection.</summary>
        public enum GLGrowDirection
        {
                /// <summary>Grow toward the begin (left/top): the end edge stays fixed.</summary>
                Begin = 0,
                /// <summary>Grow toward the end (right/bottom): the begin edge stays fixed.</summary>
                End = 1,
                /// <summary>Grow equally toward begin and end.</summary>
                Both = 2
        }

        /// <summary>Godot LayoutPreset values (order matches Godot 4 Control.LayoutPreset).</summary>
        public enum GLLayoutPreset
        {
                TopLeft,
                TopRight,
                BottomLeft,
                BottomRight,
                CenterLeft,
                CenterTop,
                CenterRight,
                CenterBottom,
                Center,
                LeftWide,
                TopWide,
                RightWide,
                BottomWide,
                VCenterWide,
                HCenterWide,
                FullRect
        }

        /// <summary>Godot LayoutPresetMode values: how SetOffsetsPreset determines the control size.</summary>
        public enum GLLayoutPresetMode
        {
                /// <summary>Use the combined minimum size.</summary>
                MinSize = 0,
                /// <summary>Keep the current width.</summary>
                KeepWidth = 1,
                /// <summary>Keep the current height.</summary>
                KeepHeight = 2,
                /// <summary>Keep the current size.</summary>
                KeepSize = 3
        }

        /// <summary>Godot SizeFlags bitfield (values match Godot 4 Control.SizeFlags). Fill and Expand combine into ExpandFill.</summary>
        [Flags]
        public enum GLSizeFlags
        {
                None = 0,
                ShrinkBegin = 0,
                Fill = 1,
                Expand = 2,
                ShrinkCenter = 4,
                ShrinkEnd = 8,
                ExpandFill = Expand | Fill
        }

        /// <summary>How a control handles mouse input, matching Godot's mouse_filter modes.</summary>
        public enum GLMouseFilter
        {
                /// <summary>Receives mouse input and stops propagation.</summary>
                Stop,
                /// <summary>Receives mouse input, but lets it propagate to controls behind it.</summary>
                Pass,
                /// <summary>Ignores mouse input entirely and never blocks other controls.</summary>
                Ignore
        }

        /// <summary>Godot LayoutMode values (order matches Godot 4 Control.LayoutMode): how the control's rect is determined.</summary>
        public enum GLLayoutMode
        {
                /// <summary>Directly positioned by offset/position properties (plain parent, point anchors).</summary>
                Position = 0,
                /// <summary>The parent rect drives the rect through anchors + offsets (plain parent).</summary>
                Anchors = 1,
                /// <summary>A parent Container owns the rect.</summary>
                Container = 2,
                /// <summary>Not yet assigned a layout by the editor/host (no parent, or no explicit mode).</summary>
                Uncontrolled = 3
        }

        /// <summary>Godot LayoutDirection values (order matches Godot 4 Control.LayoutDirection).</summary>
        public enum GLLayoutDirection
        {
                Ltr = 0,
                Rtl = 1,
                Locale = 2,
                Inherited = 3
        }

        /// <summary>Godot CursorShape values (order matches Godot 4 Control.CursorShape).</summary>
        public enum GLCursorShape
        {
                Arrow = 0,
                IBeam = 1,
                PointingHand = 2,
                Cross = 3,
                Wait = 4,
                Busy = 5,
                Drag = 6,
                CanDrop = 7,
                Forbidden = 8,
                VResize = 9,
                HResize = 10,
                BDiagSize = 11,
                FDiagSize = 12,
                Move = 13,
                VSplit = 14,
                HSplit = 15,
                Help = 16
        }

        /// <summary>Godot FocusBehaviorRecursive: whether focus behaviour is inherited from ancestors.</summary>
        public enum GLFocusBehaviorRecursive
        {
                Inherited = 0,
                Disabled = 1,
                Enabled = 2
        }

        /// <summary>Godot MouseBehaviorRecursive: whether mouse behaviour is inherited from ancestors.</summary>
        public enum GLMouseBehaviorRecursive
        {
                Inherited = 0,
                Disabled = 1,
                Enabled = 2
        }

        /// <summary>Godot Rect2 equivalent: a position + size pair (local or global space).</summary>
        public struct GLRect
        {
                public Vector2 Position;
                public Vector2 Size;

                public GLRect(Vector2 position, Vector2 size)
                {
                        Position = position;
                        Size = size;
                }

                public Vector2 End => new Vector2(Position.X + Size.X, Position.Y + Size.Y);
                public double X => Position.X;
                public double Y => Position.Y;
                public double Width => Size.X;
                public double Height => Size.Y;

                public bool HasPoint(Vector2 point)
                {
                        return point.X >= Position.X && point.X < Position.X + Size.X &&
                               point.Y >= Position.Y && point.Y < Position.Y + Size.Y;
                }
        }

        /// <summary>Shared clamp and notify logic for Range-style GLUI widgets.</summary>
        internal static class GLRange
        {
                internal static bool TrySet(ref double current, double next, double minimum, double maximum,
                        EventHandler changed, object sender)
                {
                        double clamped = ClampHelper.Clamp(next, minimum, maximum);
                        if (System.Math.Abs(clamped - current) < 0.000001) return false;
                        current = clamped;
                        changed?.Invoke(sender, EventArgs.Empty);
                        return true;
                }
        }

        /// <summary>
        /// A 2D affine transform (Godot Transform2D): x' = M00*x + M01*y + Tx, y' = M10*x + M11*y + Ty.
        /// GLUI draw transforms compose these exactly down the tree, so nested
        /// rotation/scale/pivot combinations (including shear from non-uniform
        /// scale inside a rotated parent) are represented faithfully.
        /// </summary>
        public struct GLAffineTransform
        {
                public double M00, M01, M10, M11, Tx, Ty;

                public static GLAffineTransform Identity => new GLAffineTransform { M00 = 1.0, M11 = 1.0 };

                /// <summary>Returns this ∘ other (other is applied to the point first).</summary>
                public GLAffineTransform Multiply(GLAffineTransform other)
                {
                        return new GLAffineTransform
                        {
                                M00 = M00 * other.M00 + M01 * other.M10,
                                M01 = M00 * other.M01 + M01 * other.M11,
                                M10 = M10 * other.M00 + M11 * other.M10,
                                M11 = M10 * other.M01 + M11 * other.M11,
                                Tx = M00 * other.Tx + M01 * other.Ty + Tx,
                                Ty = M10 * other.Tx + M11 * other.Ty + Ty,
                        };
                }

                public Vector2 TransformPoint(Vector2 point)
                {
                        return new Vector2(M00 * point.X + M01 * point.Y + Tx, M10 * point.X + M11 * point.Y + Ty);
                }

                /// <summary>Scale-then-rotate around a layout-space pivot, drawn at pivot+drawOffset (Godot pivot_offset + offset_transform_position).</summary>
                public static GLAffineTransform FromPivotRotationScale(Vector2 pivot, Vector2 drawOffset, float rotationRadians, Vector2 scale)
                {
                        double cos = System.Math.Cos(rotationRadians), sin = System.Math.Sin(rotationRadians);
                        double m00 = cos * scale.X, m01 = -sin * scale.Y, m10 = sin * scale.X, m11 = cos * scale.Y;
                        return new GLAffineTransform
                        {
                                M00 = m00, M01 = m01, M10 = m10, M11 = m11,
                                Tx = pivot.X + drawOffset.X - (m00 * pivot.X + m01 * pivot.Y),
                                Ty = pivot.Y + drawOffset.Y - (m10 * pivot.X + m11 * pivot.Y),
                        };
                }
        }

        /// <summary>One live signal connection (signal name + handler), for GLScene serialization.</summary>
        internal sealed class GLSignalConnectionInfo
        {
                public string Signal;
                public EventHandler Handler;
        }

        /// <summary>A connection wired from a GLScene <c>&lt;Connection&gt;</c> (target + method name), recorded so GLScene.Save can re-emit it even when the live handler is a closure.</summary>
        internal sealed class GLSceneConnectionRecord
        {
                public string Signal;
                public object Target;
                public string Method;
                /// <summary>Semicolon-joined bound arguments (Godot connection binds), or null.</summary>
                public string Binds;
        }

        /// <summary>An abstract OpenGL based control</summary>
        public abstract class GLControl
        {
                /// <summary>Holds a reference to the base renderer</summary>
                internal readonly BaseRenderer Renderer;
                private Color128? backgroundOverride;
                private Func<Color128> backgroundTheme;

                /// <summary>
                /// The background color for the control. If no explicit value was set, the
                /// colour is resolved from <see cref="GLTheme"/> on every read, so switching
                /// the active palette updates the control immediately.
                /// </summary>
                public Color128 BackgroundColor
                {
                        get => backgroundOverride ?? backgroundTheme?.Invoke() ?? new Color128(0f, 0f, 0f, 0f);
                        set => backgroundOverride = value;
                }

                /// <summary>Makes this control follow the given theme colour until overridden.</summary>
                public void SetThemeBackground(Func<Color128> selector)
                {
                        backgroundOverride = null;
                        backgroundTheme = selector;
                }
                /// <summary>The texture for the control</summary>
                public Texture Texture;

                private Vector2 location;
                private Vector2 size;
                private Vector2 customMinimumSize;
                private Vector2 customMaximumSize = new Vector2(-1.0, -1.0);
                // Godot defaults: size flags start at SIZE_FILL on both axes. Explicitly assigning
                // GLSizeFlag.None / GLSizeFlags.None (0) opts into ShrinkBegin instead.
                private GLSizeFlag legacyFlagHorizontal = GLSizeFlag.Fill;
                private GLSizeFlag legacyFlagVertical = GLSizeFlag.Fill;
                private GLSizeFlags sizeFlagsHorizontal = GLSizeFlags.Fill;
                private GLSizeFlags sizeFlagsVertical = GLSizeFlags.Fill;
                private float stretchRatio = 1f;
                private bool layoutDirty = true;
                private bool mouseInside;
                private bool offsetsSynced;

                /// <summary>Whether anchor offsets currently mirror the rect (synced by the Location/Size setters while parented, or at parenting time). Plain-container children with synced offsets are anchor-laid-out on parent resizes like Godot controls.</summary>
                internal bool HasSyncedOffsets => offsetsSynced;

                /// <summary>Emitted when the control's size changes (Godot resized signal).</summary>
                public EventHandler Resized;
                /// <summary>Emitted when visibility changes (Godot visibility_changed signal).</summary>
                public EventHandler VisibilityChanged;
                /// <summary>Emitted when the minimum size changes; ancestors re-sort (Godot minimum_size_changed signal).</summary>
                public EventHandler MinimumSizeChanged;
                /// <summary>Emitted when the maximum size changes (Godot maximum_size_changed signal).</summary>
                public EventHandler MaximumSizeChanged;
                /// <summary>Emitted when a size flag changes (Godot size_flags_changed signal).</summary>
                public EventHandler SizeFlagsChanged;
                /// <summary>Emitted when the pointer enters the control (Godot mouse_entered signal).</summary>
                public EventHandler MouseEntered;
                /// <summary>Emitted when the pointer leaves the control (Godot mouse_exited signal).</summary>
                public EventHandler MouseExited;
                /// <summary>Emitted when the control gains keyboard focus (Godot focus_entered signal).</summary>
                public EventHandler FocusEntered;
                /// <summary>Emitted when the control loses keyboard focus (Godot focus_exited signal).</summary>
                public EventHandler FocusExited;
                /// <summary>Emitted when the control's theme (resource, variation or any theme override) changes (Godot theme_changed signal).</summary>
                public EventHandler ThemeChanged;
                /// <summary>Emitted when the control enters the tree (Godot tree_entered signal).</summary>
                public EventHandler TreeEntered;
                /// <summary>Emitted when the control leaves the tree (Godot tree_exited signal).</summary>
                public EventHandler TreeExited;
                /// <summary>Emitted once, after the control and its children have entered the tree (Godot ready signal).</summary>
                public EventHandler Ready;

                /// <summary>Whether layout must re-sort for this subtree (set by rect/min/flag/visibility changes, cleared by PerformLayout).</summary>
                public bool IsLayoutDirty => layoutDirty;

                /// <summary>
                /// Top-left corner relative to the parent control (Godot's Control.position:
                /// storage is parent-relative). Setting it syncs anchor offsets (like Godot's
                /// position setter), so a plain (non-container) parent keeps the child glued
                /// to its anchors on resizes. For a root control this equals GlobalLocation.
                /// </summary>
                public Vector2 Location
                {
                        get => location;
                        set
                        {
                                if (EffectiveSnapLayoutToPixels) value = new Vector2(System.Math.Round(value.X, MidpointRounding.AwayFromZero), System.Math.Round(value.Y, MidpointRounding.AwayFromZero));
                                if (location == value) return;
                                location = value;
                                SyncOffsetsFromRect();
                                SyncUnitValuesFromRect();
                                MarkLayoutDirty();
                        }
                }

                /// <summary>Container-internal rect write that does not dirty layout. Used by hosts that apply a draw-only visual offset after their scroll container has sorted its children.</summary>
                internal void SetLocationNoLayout(Vector2 value)
                {
                        if (EffectiveSnapLayoutToPixels) value = new Vector2(System.Math.Round(value.X, MidpointRounding.AwayFromZero), System.Math.Round(value.Y, MidpointRounding.AwayFromZero));
                        location = value;
                        SyncOffsetsFromRect();
                        SyncUnitValuesFromRect();
                }

                /// <summary>Alias for <see cref="Location"/>, matching Godot's Control.position (parent-relative).</summary>
                public Vector2 Position
                {
                        get => Location;
                        set => Location = value;
                }

                /// <summary>Top-left corner in host-window (global) coordinates: the sum of local locations up the parent chain (Godot's global_position).</summary>
                public Vector2 GlobalLocation
                {
                        get
                        {
                                double x = location.X;
                                double y = location.Y;
                                for (GLControl ancestor = Parent; ancestor != null; ancestor = ancestor.Parent)
                                {
                                        x += ancestor.location.X;
                                        y += ancestor.location.Y;
                                }
                                return new Vector2(x, y);
                        }
                }

                /// <summary>Godot global_position: setting it places the control at the given global corner (local rect recomputed against the parent).</summary>
                public Vector2 GlobalPosition
                {
                        get => GlobalLocation;
                        set => SetGlobalLocation(value);
                }

                /// <summary>Moves the control so its global top-left corner lands at the given host-window coordinates (Godot set_global_position()).</summary>
                public void SetGlobalLocation(Vector2 globalLocation)
                {
                        if (Parent == null)
                        {
                                Location = globalLocation;
                                return;
                        }
                        Vector2 parentGlobal = Parent.GlobalLocation;
                        Location = new Vector2(globalLocation.X - parentGlobal.X, globalLocation.Y - parentGlobal.Y);
                }

                /// <summary>
                /// Top-left corner relative to the parent control. This is the storage form
                /// (identical to <see cref="Location"/>/<see cref="Position"/>); container sorts
                /// assign child rects through it. Kept as a named alias for migration clarity.
                /// </summary>
                public Vector2 LocalLocation
                {
                        get => Location;
                        set => Location = value;
                }

                /// <summary>
                /// Current rect size. Setting it syncs anchor offsets (like Godot's size setter).
                /// Fires <see cref="Resized"/> on change.
                /// </summary>
                public Vector2 Size
                {
                        get => size;
                        set
                        {
                                if (EffectiveSnapLayoutToPixels) value = new Vector2(System.Math.Round(value.X, MidpointRounding.AwayFromZero), System.Math.Round(value.Y, MidpointRounding.AwayFromZero));
                                if (size == value) return;
                                size = value;
                                SyncOffsetsFromRect();
                                SyncUnitValuesFromRect();
                                MarkLayoutDirty();
                                Resized?.Invoke(this, EventArgs.Empty);
                        }
                }

                /// <summary>Godot custom_minimum_size. Combined with the intrinsic minimum from GetMinimumSize().</summary>
                public Vector2 CustomMinimumSize
                {
                        get => customMinimumSize;
                        set
                        {
                                if (customMinimumSize == value) return;
                                customMinimumSize = value;
                                MarkLayoutDirty();
                                MinimumSizeChanged?.Invoke(this, EventArgs.Empty);
                        }
                }

                /// <summary>
                /// Legacy alias for <see cref="CustomMinimumSize"/> (the minimum size field used
                /// before the Godot minimum-size API). Box containers historically used this as
                /// the base size for Expand children so repeated layout passes do not accumulate.
                /// </summary>
                public Vector2 MinSize
                {
                        get => CustomMinimumSize;
                        set => CustomMinimumSize = value;
                }

                /// <summary>Godot custom_maximum_size; a negative component means unlimited on that axis.</summary>
                public Vector2 CustomMaximumSize
                {
                        get => customMaximumSize;
                        set
                        {
                                if (customMaximumSize == value) return;
                                customMaximumSize = value;
                                MarkLayoutDirty();
                                MaximumSizeChanged?.Invoke(this, EventArgs.Empty);
                        }
                }

                /// <summary>Intrinsic minimum size, like Godot's _get_minimum_size(). Leaf controls override this (text size, style padding, texture size); containers override it from their children. The default is zero.</summary>
                public virtual Vector2 GetMinimumSize() => new Vector2(0.0, 0.0);

                /// <summary>Intrinsic maximum size, like Godot's _get_maximum_size(). A negative component means unlimited.</summary>
                public virtual Vector2 GetMaximumSize() => new Vector2(-1.0, -1.0);

                /// <summary>max(custom_minimum_size, _get_minimum_size()) per component, like Godot's get_combined_minimum_size().</summary>
                public virtual Vector2 GetCombinedMinimumSize()
                {
                        Vector2 intrinsic = GetMinimumSize();
                        return new Vector2(System.Math.Max(customMinimumSize.X, intrinsic.X), System.Math.Max(customMinimumSize.Y, intrinsic.Y));
                }

                /// <summary>Combined maximum size, like Godot's get_combined_maximum_size(): the tighter of custom and intrinsic per component, negative components unlimited.</summary>
                public virtual Vector2 GetCombinedMaximumSize()
                {
                        Vector2 intrinsic = GetMaximumSize();
                        return new Vector2(CombineMaximum(customMaximumSize.X, intrinsic.X), CombineMaximum(customMaximumSize.Y, intrinsic.Y));
                }

                private static double CombineMaximum(double a, double b)
                {
                        if (a < 0.0) return b;
                        if (b < 0.0) return a;
                        return System.Math.Min(a, b);
                }

                /// <summary>Combined minimum size clamped by the combined maximum size, like Godot's get_bound_minimum_size().</summary>
                public Vector2 GetBoundMinimumSize()
                {
                        Vector2 min = GetCombinedMinimumSize();
                        Vector2 max = GetCombinedMaximumSize();
                        return new Vector2(max.X >= 0.0 ? System.Math.Min(min.X, max.X) : min.X,
                                max.Y >= 0.0 ? System.Math.Min(min.Y, max.Y) : min.Y);
                }

                /// <summary>Minimum size containers allocate for this control: the combined minimum, falling back to the current Size on axes where no minimum is defined (legacy bridge for controls that only set Size).</summary>
                public Vector2 GetEffectiveMinimumSize()
                {
                        Vector2 bound = GetBoundMinimumSize();
                        return new Vector2(bound.X > 0.0 ? bound.X : size.X, bound.Y > 0.0 ? bound.Y : size.Y);
                }

                /// <summary>Marks this control and every ancestor layout-dirty, so the next sort re-runs (Godot propagates minimum-size changes up the container chain). While layout is suspended the dirty flags simply stay queued.</summary>
                public void MarkLayoutDirty()
                {
                        layoutDirty = true;
                        GLControl ancestor = Parent;
                        while (ancestor != null)
                        {
                                ancestor.layoutDirty = true;
                                ancestor = ancestor.Parent;
                        }
                }

                /// <summary>Clears the layout-dirty flag; called by PerformLayout implementations after sorting.</summary>
                protected void ClearLayoutDirty() => layoutDirty = false;

                /// <summary>Recomputes the cached minimum size and notifies ancestors, like Godot's update_minimum_size(). Call after changing anything GetMinimumSize() depends on (text, items, children). Fires MinimumSizeChanged on this control and every ancestor, mirroring Godot's propagation up the container chain.</summary>
                public void UpdateMinimumSize()
                {
                        MarkLayoutDirty();
                        MinimumSizeChanged?.Invoke(this, EventArgs.Empty);
                        GLControl ancestor = Parent;
                        while (ancestor != null)
                        {
                                ancestor.MinimumSizeChanged?.Invoke(ancestor, EventArgs.Empty);
                                ancestor = ancestor.Parent;
                        }
                }

                /// <summary>Sets the size to the combined minimum size, like Godot's reset_size().</summary>
                public void ResetSize() => Size = GetCombinedMinimumSize();

                /// <summary>Recomputes the cached maximum size and notifies ancestors, like Godot's update_maximum_size(). Fires MaximumSizeChanged on this control and every ancestor.</summary>
                public void UpdateMaximumSize()
                {
                        MarkLayoutDirty();
                        MaximumSizeChanged?.Invoke(this, EventArgs.Empty);
                        GLControl ancestor = Parent;
                        while (ancestor != null)
                        {
                                ancestor.MaximumSizeChanged?.Invoke(ancestor, EventArgs.Empty);
                                ancestor = ancestor.Parent;
                        }
                }

                private static GLSizeFlags LegacyToFlags(GLSizeFlag flag)
                {
                        switch (flag)
                        {
                                case GLSizeFlag.Fill: return GLSizeFlags.Fill;
                                case GLSizeFlag.Expand: return GLSizeFlags.ExpandFill;
                                case GLSizeFlag.ShrinkCenter: return GLSizeFlags.ShrinkCenter;
                                case GLSizeFlag.ShrinkEnd: return GLSizeFlags.ShrinkEnd;
                                default: return GLSizeFlags.None;
                        }
                }

                private static GLSizeFlag FlagsToLegacy(GLSizeFlags flags)
                {
                        if ((flags & GLSizeFlags.ShrinkCenter) != 0) return GLSizeFlag.ShrinkCenter;
                        if ((flags & GLSizeFlags.ShrinkEnd) != 0) return GLSizeFlag.ShrinkEnd;
                        if ((flags & GLSizeFlags.Expand) != 0) return GLSizeFlag.Expand;
                        if ((flags & GLSizeFlags.Fill) != 0) return GLSizeFlag.Fill;
                        return GLSizeFlag.None;
                }

                private void NotifySizeFlagsChanged()
                {
                        MarkLayoutDirty();
                        SizeFlagsChanged?.Invoke(this, EventArgs.Empty);
                }

                /// <summary>Legacy size flag (child of a box container). Setting it updates the Godot SizeFlagsHorizontal bitfield and vice versa.</summary>
                public GLSizeFlag SizeFlagHorizontal
                {
                        get => legacyFlagHorizontal;
                        set
                        {
                                if (legacyFlagHorizontal == value) return;
                                legacyFlagHorizontal = value;
                                sizeFlagsHorizontal = LegacyToFlags(value);
                                NotifySizeFlagsChanged();
                        }
                }

                /// <summary>Legacy size flag (child of a box container). Setting it updates the Godot SizeFlagsVertical bitfield and vice versa.</summary>
                public GLSizeFlag SizeFlagVertical
                {
                        get => legacyFlagVertical;
                        set
                        {
                                if (legacyFlagVertical == value) return;
                                legacyFlagVertical = value;
                                sizeFlagsVertical = LegacyToFlags(value);
                                NotifySizeFlagsChanged();
                        }
                }

                /// <summary>Godot size_flags_horizontal bitfield: Fill, Expand, ShrinkCenter, ShrinkEnd (ExpandFill = Expand|Fill).</summary>
                public GLSizeFlags SizeFlagsHorizontal
                {
                        get => sizeFlagsHorizontal;
                        set
                        {
                                if (sizeFlagsHorizontal == value) return;
                                sizeFlagsHorizontal = value;
                                legacyFlagHorizontal = FlagsToLegacy(value);
                                NotifySizeFlagsChanged();
                        }
                }

                /// <summary>Godot size_flags_vertical bitfield.</summary>
                public GLSizeFlags SizeFlagsVertical
                {
                        get => sizeFlagsVertical;
                        set
                        {
                                if (sizeFlagsVertical == value) return;
                                sizeFlagsVertical = value;
                                legacyFlagVertical = FlagsToLegacy(value);
                                NotifySizeFlagsChanged();
                        }
                }

                /// <summary>Share of extra space this control takes when several siblings expand (Godot size_flags_stretch_ratio).</summary>
                public float StretchRatio
                {
                        get => stretchRatio;
                        set
                        {
                                if (System.Math.Abs(stretchRatio - value) < 0.000001f) return;
                                stretchRatio = value;
                                MarkLayoutDirty();
                        }
                }

                /// <summary>Godot size_flags_stretch_ratio alias.</summary>
                public float SizeFlagsStretchRatio
                {
                        get => StretchRatio;
                        set => StretchRatio = value;
                }

                /// <summary>Sets the size flags in Godot bitfield form in one call.</summary>
                public GLControl SetSizeFlags(GLSizeFlags horizontal, GLSizeFlags vertical)
                {
                        SizeFlagsHorizontal = horizontal;
                        SizeFlagsVertical = vertical;
                        return this;
                }

                /// <summary>Sets the box-container size flags in one call (legacy enum form).</summary>
                public GLControl SetSizeFlags(GLSizeFlag horizontal, GLSizeFlag vertical)
                {
                        SizeFlagHorizontal = horizontal;
                        SizeFlagVertical = vertical;
                        return this;
                }

                /// <summary>The width this control needs to display its content without clipping (effective minimum width).</summary>
                public virtual float DesiredWidth => (float)GetEffectiveMinimumSize().X;
                /// <summary>The height this control needs to display its content without clipping (effective minimum height).</summary>
                public virtual float DesiredHeight => (float)GetEffectiveMinimumSize().Y;
                /// <summary>Whether the control is currently selected by the mouse</summary>
                public bool CurrentlySelected;
                /// <summary>The event handler for the OnClick event</summary>
                public EventHandler OnClick;
                private bool isVisible;

                /// <summary>Whether the control is currently visible. Changing it re-sorts the parent container and fires VisibilityChanged.</summary>
                public bool IsVisible
                {
                        get => isVisible;
                        set
                        {
                                if (isVisible == value) return;
                                isVisible = value;
                                if (!value && mouseInside) SetMouseInside(false);
                                // Godot: a hidden control cannot hold focus.
                                if (!value && HasFocus) ReleaseFocus();
                                MarkLayoutDirty();
                                VisibilityChanged?.Invoke(this, EventArgs.Empty);
                        }
                }

                /// <summary>Alias for <see cref="IsVisible"/>, matching Godot's Control.visible.</summary>
                public bool Visible
                {
                        get => IsVisible;
                        set => IsVisible = value;
                }
                /// <summary>Whether the control is currently being pressed</summary>
                public bool IsPressed;
                /// <summary>Whether the control supports clipping to its parent bounds</summary>
                public bool ClipToParent = true;
                /// <summary>The currently globally focused control for keyboard input</summary>
                public static GLControl FocusedControl;
                /// <summary>The root container used by static focus navigation helpers.</summary>
                public static GLContainer FocusRoot;
                /// <summary>Moves focus to the next control (honoring the focused control's focus_next path, else the order in <see cref="FocusRoot"/>).</summary>
                public static GLControl FocusNext()
                {
                        GLControl next = FocusedControl != null ? FocusedControl.FindNextValidFocus() : (FocusRoot != null ? FocusRoot.FindNextFocus(null) : null);
                        if (next != null) next.GrabFocus();
                        return next;
                }
                /// <summary>Moves focus to the previous control (honoring focus_previous, else the order in <see cref="FocusRoot"/>).</summary>
                public static GLControl FocusPrevious()
                {
                        GLControl previous = FocusedControl != null ? FocusedControl.FindPrevValidFocus() : (FocusRoot != null ? FocusRoot.FindPreviousFocus(null) : null);
                        if (previous != null) previous.GrabFocus();
                        return previous;
                }
                /// <summary>Godot-style node name, useful for lookup and diagnostics.</summary>
                public string Name;
                /// <summary>The container which owns this control in the UI tree.</summary>
                public GLContainer Parent;
                /// <summary>The topmost control in this UI tree.</summary>
                public GLControl Root
                {
                        get
                        {
                                GLControl current = this;
                                while (current.Parent != null) current = current.Parent;
                                return current;
                        }
                }
                /// <summary>Optional style overrides for this control and its descendants.</summary>
                public GLStyle Style;

                /// <summary>Assigns a style and returns this control for chaining.</summary>
                public GLControl SetStyle(GLStyle value)
                {
                        Style = value;
                        return this;
                }

                /// <summary>Sets one style override on this control and returns it for chaining.</summary>
                public GLControl SetStyleColor(string key, Color128 color)
                {
                        if (Style == null) Style = new GLStyle();
                        Style.Set(key, color);
                        return this;
                }

                /// <summary>
                /// Resolves a colour from this control's style, ancestor styles, the global
                /// theme style, then the supplied theme fallback.
                /// </summary>
                protected Color128 StyleColor(string key, Func<Color128> fallback)
                {
                        Color128 color;
                        GLControl current = this;
                        while (current != null)
                        {
                                if (current.Style != null && current.Style.TryGet(key, out color)) return color;
                                current = current.Parent;
                        }
                        // Godot Theme resources sit between per-control colour overrides and the
                        // global style/palette fallbacks in the resolution chain.
                        if (TryResolveThemeColor(key, GetType().Name, out color)) return color;
                        if (GLTheme.Style != null && GLTheme.Style.TryGet(key, out color)) return color;
                        return fallback == null ? new Color128(0f, 0f, 0f, 0f) : fallback();
                }

                /// <summary>Public form of <see cref="StyleColor"/> for host code.</summary>
                public Color128 GetStyleColor(string key, Func<Color128> fallback) => StyleColor(key, fallback);

                /// <summary>Whether this control currently holds keyboard focus.</summary>
                public bool HasFocus => ReferenceEquals(FocusedControl, this);
                /// <summary>Makes this control the keyboard focus target (Godot grab_focus()).</summary>
                public GLControl GrabFocus()
                {
                        if (!CanFocus) return this;
                        if (ReferenceEquals(FocusedControl, this)) return this;
                        GLControl previous = FocusedControl;
                        FocusedControl = this;
                        KeyboardFocused = true;
                        if (previous != null)
                        {
                                previous.KeyboardFocused = false;
                                previous.FocusExited?.Invoke(previous, EventArgs.Empty);
                        }
                        FocusEntered?.Invoke(this, EventArgs.Empty);
                        return this;
                }
                /// <summary>Releases focus when this control owns it (Godot release_focus()).</summary>
                public void ReleaseFocus()
                {
                        if (!ReferenceEquals(FocusedControl, this)) return;
                        FocusedControl = null;
                        KeyboardFocused = false;
                        FocusExited?.Invoke(this, EventArgs.Empty);
                }

                /// <summary>Whether the pointer is currently over this control (maintained by mouse-move routing).</summary>
                public bool IsMouseInside => mouseInside;

                /// <summary>Updates hover-enter state and fires MouseEntered/MouseExited on transitions. Internal so container routing can maintain it for children whose MouseMove overrides don't call base.</summary>
                internal void SetMouseInside(bool inside)
                {
                        if (mouseInside == inside) return;
                        mouseInside = inside;
                        if (inside) MouseEntered?.Invoke(this, EventArgs.Empty);
                        else MouseExited?.Invoke(this, EventArgs.Empty);
                }

                /// <summary>Godot add_theme_color_override(): sets a style colour override on this control.</summary>
                public GLControl AddThemeColorOverride(string name, Color128 color) => SetStyleColor(name, color);

                /// <summary>Removes a theme colour override set with AddThemeColorOverride.</summary>
                public GLControl RemoveThemeColorOverride(string name)
                {
                        if (Style != null) Style.Remove(name);
                        return this;
                }

                /// <summary>Whether this control has a local theme colour override for the name.</summary>
                public bool HasThemeColorOverride(string name)
                {
                        Color128 color;
                        return Style != null && Style.TryGet(name, out color);
                }

                // --- Godot Theme resource + theme overrides (all kinds) ---
                // Resolution order (Godot): local override -> own Theme (theme_type_variation
                // first, then this control's theme type) -> ancestor Themes (nearest first,
                // by theme type) -> GLThemeResource.DefaultTheme. Colour overrides keep using
                // GLStyle storage (legacy); resource colours are consulted by StyleColor too.

                private GLThemeResource theme;
                private string themeTypeVariation = string.Empty;
                private int bulkThemeOverrideDepth;
                private readonly Dictionary<string, int> themeConstantOverrides = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                private readonly Dictionary<string, LibRender2.Text.OpenGlFont> themeFontOverrides = new Dictionary<string, LibRender2.Text.OpenGlFont>(StringComparer.OrdinalIgnoreCase);
                private readonly Dictionary<string, int> themeFontSizeOverrides = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                private readonly Dictionary<string, OpenBveApi.Textures.Texture> themeIconOverrides = new Dictionary<string, OpenBveApi.Textures.Texture>(StringComparer.OrdinalIgnoreCase);
                private readonly Dictionary<string, GLStyleBox> themeStyleboxOverrides = new Dictionary<string, GLStyleBox>(StringComparer.OrdinalIgnoreCase);

                /// <summary>Godot theme property: the Theme resource shared by this control and its subtree. Changing it fires ThemeChanged on this control (descendants resolve it through the ancestor chain).</summary>
                public GLThemeResource Theme
                {
                        get => theme;
                        set
                        {
                                if (ReferenceEquals(theme, value)) return;
                                theme = value;
                                NotifyThemeChanged();
                        }
                }

                /// <summary>Godot theme_type_variation: selects the variant items of this control's own Theme (checked before the plain theme type).</summary>
                public string ThemeTypeVariation
                {
                        get => themeTypeVariation;
                        set
                        {
                                string next = value ?? string.Empty;
                                if (themeTypeVariation == next) return;
                                themeTypeVariation = next;
                                NotifyThemeChanged();
                        }
                }

                internal void NotifyThemeChanged()
                {
                        if (bulkThemeOverrideDepth > 0) return;
                        ThemeChanged?.Invoke(this, EventArgs.Empty);
                }

                /// <summary>Suppresses ThemeChanged until EndBulkThemeOverride (Godot begin_bulk_theme_override).</summary>
                public void BeginBulkThemeOverride() => bulkThemeOverrideDepth++;

                /// <summary>Ends a bulk theme override batch and fires one ThemeChanged (Godot end_bulk_theme_override).</summary>
                public void EndBulkThemeOverride()
                {
                        if (bulkThemeOverrideDepth > 0) bulkThemeOverrideDepth--;
                        if (bulkThemeOverrideDepth == 0) ThemeChanged?.Invoke(this, EventArgs.Empty);
                }

                private string EffectiveThemeType(string type) => string.IsNullOrEmpty(type) ? GetType().Name : type;

                /// <summary>Resolves a theme colour through overrides/themes/default (resource kinds only; GLStyle colour overrides are consulted separately by StyleColor).</summary>
                internal bool TryResolveThemeColor(string name, string type, out Color128 color)
                {
                        string themeType = EffectiveThemeType(type);
                        for (GLControl node = this; node != null; node = node.Parent)
                        {
                                GLThemeResource nodeTheme = node.theme;
                                if (nodeTheme == null) continue;
                                if (ReferenceEquals(node, this) && !string.IsNullOrEmpty(node.themeTypeVariation) && nodeTheme.TryGetColor(name, node.themeTypeVariation, out color)) return true;
                                if (nodeTheme.TryGetColor(name, themeType, out color)) return true;
                        }
                        if (GLThemeResource.DefaultTheme != null && GLThemeResource.DefaultTheme.TryGetColor(name, themeType, out color)) return true;
                        color = new Color128(0f, 0f, 0f, 0f);
                        return false;
                }

                /// <summary>Godot get_theme_color(): resolves a colour from this control's theme chain (empty type = this control's class name).</summary>
                public Color128 GetThemeColor(string name, string type = "")
                {
                        Color128 color;
                        if (TryResolveThemeColor(name, type, out color)) return color;
                        return StyleColor(name, null);
                }

                /// <summary>Godot has_theme_color(): whether the theme chain defines the colour.</summary>
                public bool HasThemeColor(string name, string type = "")
                {
                        Color128 color;
                        return TryResolveThemeColor(name, type, out color);
                }

                /// <summary>Godot add_theme_constant_override().</summary>
                public GLControl AddThemeConstantOverride(string name, int constant)
                {
                        if (!string.IsNullOrEmpty(name)) themeConstantOverrides[name] = constant;
                        NotifyThemeChanged();
                        return this;
                }

                /// <summary>Godot remove_theme_constant_override().</summary>
                public GLControl RemoveThemeConstantOverride(string name)
                {
                        if (!string.IsNullOrEmpty(name) && themeConstantOverrides.Remove(name)) NotifyThemeChanged();
                        return this;
                }

                /// <summary>Godot has_theme_constant_override().</summary>
                public bool HasThemeConstantOverride(string name)
                {
                        return !string.IsNullOrEmpty(name) && themeConstantOverrides.ContainsKey(name);
                }

                /// <summary>Godot get_theme_constant(): local override, then variation/own theme, then ancestor themes, then the default theme.</summary>
                public int GetThemeConstant(string name, string type = "")
                {
                        int value;
                        return TryResolveThemeConstant(name, type, out value) ? value : 0;
                }

                /// <summary>Godot has_theme_constant().</summary>
                public bool HasThemeConstant(string name, string type = "")
                {
                        int value;
                        return TryResolveThemeConstant(name, type, out value);
                }

                /// <summary>Corner radius resolved through the theme chain: the "corner_radius" theme constant (local override, then this control's theme/variation, ancestor themes, default theme; type-specific or shared) when defined, otherwise the palette PanelRadius. Instance CornerRadius properties layer their own explicit value on top of this.</summary>
                public float GetThemeCornerRadius()
                {
                        int value;
                        return TryResolveThemeConstant("corner_radius", "", out value) ? value : GLTheme.PanelRadius;
                }

                internal bool TryResolveThemeConstant(string name, string type, out int value)
                {
                        string themeType = EffectiveThemeType(type);
                        if (!string.IsNullOrEmpty(name) && themeConstantOverrides.TryGetValue(name, out value)) return true;
                        for (GLControl node = this; node != null; node = node.Parent)
                        {
                                GLThemeResource nodeTheme = node.theme;
                                if (nodeTheme == null) continue;
                                if (ReferenceEquals(node, this) && !string.IsNullOrEmpty(node.themeTypeVariation) && nodeTheme.TryGetConstant(name, node.themeTypeVariation, out value)) return true;
                                if (nodeTheme.TryGetConstant(name, themeType, out value)) return true;
                        }
                        if (GLThemeResource.DefaultTheme != null && GLThemeResource.DefaultTheme.TryGetConstant(name, themeType, out value)) return true;
                        value = 0;
                        return false;
                }

                /// <summary>Godot add_theme_font_override().</summary>
                public GLControl AddThemeFontOverride(string name, LibRender2.Text.OpenGlFont font)
                {
                        if (!string.IsNullOrEmpty(name)) themeFontOverrides[name] = font;
                        NotifyThemeChanged();
                        return this;
                }

                /// <summary>Godot remove_theme_font_override().</summary>
                public GLControl RemoveThemeFontOverride(string name)
                {
                        if (!string.IsNullOrEmpty(name) && themeFontOverrides.Remove(name)) NotifyThemeChanged();
                        return this;
                }

                /// <summary>Godot has_theme_font_override().</summary>
                public bool HasThemeFontOverride(string name)
                {
                        return !string.IsNullOrEmpty(name) && themeFontOverrides.ContainsKey(name);
                }

                /// <summary>Godot get_theme_font().</summary>
                public LibRender2.Text.OpenGlFont GetThemeFont(string name, string type = "")
                {
                        LibRender2.Text.OpenGlFont font;
                        return TryResolveThemeFont(name, type, out font) ? font : null;
                }

                /// <summary>Godot has_theme_font().</summary>
                public bool HasThemeFont(string name, string type = "")
                {
                        LibRender2.Text.OpenGlFont font;
                        return TryResolveThemeFont(name, type, out font);
                }

                internal bool TryResolveThemeFont(string name, string type, out LibRender2.Text.OpenGlFont font)
                {
                        string themeType = EffectiveThemeType(type);
                        if (!string.IsNullOrEmpty(name) && themeFontOverrides.TryGetValue(name, out font)) return true;
                        for (GLControl node = this; node != null; node = node.Parent)
                        {
                                GLThemeResource nodeTheme = node.theme;
                                if (nodeTheme == null) continue;
                                if (ReferenceEquals(node, this) && !string.IsNullOrEmpty(node.themeTypeVariation) && nodeTheme.TryGetFont(name, node.themeTypeVariation, out font)) return true;
                                if (nodeTheme.TryGetFont(name, themeType, out font)) return true;
                        }
                        if (GLThemeResource.DefaultTheme != null && GLThemeResource.DefaultTheme.TryGetFont(name, themeType, out font)) return true;
                        font = null;
                        return false;
                }

                /// <summary>Godot add_theme_font_size_override().</summary>
                public GLControl AddThemeFontSizeOverride(string name, int fontSize)
                {
                        if (!string.IsNullOrEmpty(name)) themeFontSizeOverrides[name] = fontSize;
                        NotifyThemeChanged();
                        return this;
                }

                /// <summary>Godot remove_theme_font_size_override().</summary>
                public GLControl RemoveThemeFontSizeOverride(string name)
                {
                        if (!string.IsNullOrEmpty(name) && themeFontSizeOverrides.Remove(name)) NotifyThemeChanged();
                        return this;
                }

                /// <summary>Godot has_theme_font_size_override().</summary>
                public bool HasThemeFontSizeOverride(string name)
                {
                        return !string.IsNullOrEmpty(name) && themeFontSizeOverrides.ContainsKey(name);
                }

                /// <summary>Godot get_theme_font_size().</summary>
                public int GetThemeFontSize(string name, string type = "")
                {
                        int size;
                        return TryResolveThemeFontSize(name, type, out size) ? size : 0;
                }

                /// <summary>Godot has_theme_font_size().</summary>
                public bool HasThemeFontSize(string name, string type = "")
                {
                        int size;
                        return TryResolveThemeFontSize(name, type, out size);
                }

                internal bool TryResolveThemeFontSize(string name, string type, out int size)
                {
                        string themeType = EffectiveThemeType(type);
                        if (!string.IsNullOrEmpty(name) && themeFontSizeOverrides.TryGetValue(name, out size)) return true;
                        for (GLControl node = this; node != null; node = node.Parent)
                        {
                                GLThemeResource nodeTheme = node.theme;
                                if (nodeTheme == null) continue;
                                if (ReferenceEquals(node, this) && !string.IsNullOrEmpty(node.themeTypeVariation) && nodeTheme.TryGetFontSize(name, node.themeTypeVariation, out size)) return true;
                                if (nodeTheme.TryGetFontSize(name, themeType, out size)) return true;
                        }
                        if (GLThemeResource.DefaultTheme != null && GLThemeResource.DefaultTheme.TryGetFontSize(name, themeType, out size)) return true;
                        size = 0;
                        return false;
                }

                /// <summary>Godot add_theme_icon_override().</summary>
                public GLControl AddThemeIconOverride(string name, OpenBveApi.Textures.Texture icon)
                {
                        if (!string.IsNullOrEmpty(name)) themeIconOverrides[name] = icon;
                        NotifyThemeChanged();
                        return this;
                }

                /// <summary>Godot remove_theme_icon_override().</summary>
                public GLControl RemoveThemeIconOverride(string name)
                {
                        if (!string.IsNullOrEmpty(name) && themeIconOverrides.Remove(name)) NotifyThemeChanged();
                        return this;
                }

                /// <summary>Godot has_theme_icon_override().</summary>
                public bool HasThemeIconOverride(string name)
                {
                        return !string.IsNullOrEmpty(name) && themeIconOverrides.ContainsKey(name);
                }

                /// <summary>Godot get_theme_icon().</summary>
                public OpenBveApi.Textures.Texture GetThemeIcon(string name, string type = "")
                {
                        OpenBveApi.Textures.Texture icon;
                        return TryResolveThemeIcon(name, type, out icon) ? icon : null;
                }

                /// <summary>Godot has_theme_icon().</summary>
                public bool HasThemeIcon(string name, string type = "")
                {
                        OpenBveApi.Textures.Texture icon;
                        return TryResolveThemeIcon(name, type, out icon);
                }

                internal bool TryResolveThemeIcon(string name, string type, out OpenBveApi.Textures.Texture icon)
                {
                        string themeType = EffectiveThemeType(type);
                        if (!string.IsNullOrEmpty(name) && themeIconOverrides.TryGetValue(name, out icon)) return true;
                        for (GLControl node = this; node != null; node = node.Parent)
                        {
                                GLThemeResource nodeTheme = node.theme;
                                if (nodeTheme == null) continue;
                                if (ReferenceEquals(node, this) && !string.IsNullOrEmpty(node.themeTypeVariation) && nodeTheme.TryGetIcon(name, node.themeTypeVariation, out icon)) return true;
                                if (nodeTheme.TryGetIcon(name, themeType, out icon)) return true;
                        }
                        if (GLThemeResource.DefaultTheme != null && GLThemeResource.DefaultTheme.TryGetIcon(name, themeType, out icon)) return true;
                        icon = null;
                        return false;
                }

                /// <summary>Godot add_theme_stylebox_override().</summary>
                public GLControl AddThemeStyleboxOverride(string name, GLStyleBox stylebox)
                {
                        if (!string.IsNullOrEmpty(name)) themeStyleboxOverrides[name] = stylebox;
                        NotifyThemeChanged();
                        return this;
                }

                /// <summary>Godot remove_theme_stylebox_override().</summary>
                public GLControl RemoveThemeStyleboxOverride(string name)
                {
                        if (!string.IsNullOrEmpty(name) && themeStyleboxOverrides.Remove(name)) NotifyThemeChanged();
                        return this;
                }

                /// <summary>Godot has_theme_stylebox_override().</summary>
                public bool HasThemeStyleboxOverride(string name)
                {
                        return !string.IsNullOrEmpty(name) && themeStyleboxOverrides.ContainsKey(name);
                }

                /// <summary>Godot get_theme_stylebox().</summary>
                public GLStyleBox GetThemeStylebox(string name, string type = "")
                {
                        GLStyleBox stylebox;
                        return TryResolveThemeStylebox(name, type, out stylebox) ? stylebox : null;
                }

                /// <summary>Godot has_theme_stylebox().</summary>
                public bool HasThemeStylebox(string name, string type = "")
                {
                        GLStyleBox stylebox;
                        return TryResolveThemeStylebox(name, type, out stylebox);
                }

                internal bool TryResolveThemeStylebox(string name, string type, out GLStyleBox stylebox)
                {
                        string themeType = EffectiveThemeType(type);
                        if (!string.IsNullOrEmpty(name) && themeStyleboxOverrides.TryGetValue(name, out stylebox)) return true;
                        for (GLControl node = this; node != null; node = node.Parent)
                        {
                                GLThemeResource nodeTheme = node.theme;
                                if (nodeTheme == null) continue;
                                if (ReferenceEquals(node, this) && !string.IsNullOrEmpty(node.themeTypeVariation) && nodeTheme.TryGetStylebox(name, node.themeTypeVariation, out stylebox)) return true;
                                if (nodeTheme.TryGetStylebox(name, themeType, out stylebox)) return true;
                        }
                        if (GLThemeResource.DefaultTheme != null && GLThemeResource.DefaultTheme.TryGetStylebox(name, themeType, out stylebox)) return true;
                        stylebox = null;
                        return false;
                }

                /// <summary>Copies theme state (resource reference — Godot duplicates share resources — variation and all local overrides) onto another control. Used by GLScene.Duplicate.</summary>
                internal void CopyThemeStateFrom(GLControl other)
                {
                        themeConstantOverrides.Clear();
                        foreach (KeyValuePair<string, int> pair in other.themeConstantOverrides) themeConstantOverrides[pair.Key] = pair.Value;
                        themeFontOverrides.Clear();
                        foreach (KeyValuePair<string, LibRender2.Text.OpenGlFont> pair in other.themeFontOverrides) themeFontOverrides[pair.Key] = pair.Value;
                        themeFontSizeOverrides.Clear();
                        foreach (KeyValuePair<string, int> pair in other.themeFontSizeOverrides) themeFontSizeOverrides[pair.Key] = pair.Value;
                        themeIconOverrides.Clear();
                        foreach (KeyValuePair<string, OpenBveApi.Textures.Texture> pair in other.themeIconOverrides) themeIconOverrides[pair.Key] = pair.Value;
                        themeStyleboxOverrides.Clear();
                        foreach (KeyValuePair<string, GLStyleBox> pair in other.themeStyleboxOverrides) themeStyleboxOverrides[pair.Key] = pair.Value;
                        theme = other.theme;
                        themeTypeVariation = other.themeTypeVariation;
                }

                /// <summary>Local theme colour overrides (GLStyle storage, inherited entries excluded), for GLScene serialization.</summary>
                internal List<KeyValuePair<string, Color128>> GetLocalThemeColorOverrides()
                {
                        return Style != null ? Style.GetLocalColors() : new List<KeyValuePair<string, Color128>>();
                }

                internal List<KeyValuePair<string, int>> GetThemeConstantOverrides() => new List<KeyValuePair<string, int>>(themeConstantOverrides);

                internal List<KeyValuePair<string, int>> GetThemeFontSizeOverrides() => new List<KeyValuePair<string, int>>(themeFontSizeOverrides);

                internal List<KeyValuePair<string, GLStyleBox>> GetThemeStyleboxOverrides() => new List<KeyValuePair<string, GLStyleBox>>(themeStyleboxOverrides);

                /// <summary>Returns a Godot-style path from the root to this control.</summary>
                public string GetPath()
                {
                        var parts = new List<string>();
                        GLControl current = this;
                        while (current != null)
                        {
                                parts.Add(string.IsNullOrEmpty(current.Name) ? current.GetType().Name : current.Name);
                                current = current.Parent;
                        }
                        parts.Reverse();
                        return "/" + string.Join("/", parts);
                }

                private bool enabled = true;

                /// <summary>Whether the control is currently enabled for mouse and keyboard interaction. Disabling the focused control releases focus (Godot behaviour).</summary>
                public bool Enabled
                {
                        get => enabled;
                        set
                        {
                                if (enabled == value) return;
                                enabled = value;
                                if (!value && HasFocus) ReleaseFocus();
                        }
                }

                /// <summary>Godot focus_next: node path of the control Tab moves focus to (empty = automatic order).</summary>
                public string FocusNextPath = string.Empty;
                /// <summary>Godot focus_previous: node path of the control Shift+Tab moves focus to (empty = automatic order).</summary>
                public string FocusPreviousPath = string.Empty;
                /// <summary>Godot focus_neighbor_left: explicit focus target to the left (empty = geometric nearest).</summary>
                public string FocusNeighborLeft = string.Empty;
                /// <summary>Godot focus_neighbor_top.</summary>
                public string FocusNeighborTop = string.Empty;
                /// <summary>Godot focus_neighbor_right.</summary>
                public string FocusNeighborRight = string.Empty;
                /// <summary>Godot focus_neighbor_bottom.</summary>
                public string FocusNeighborBottom = string.Empty;

                /// <summary>Sets an explicit focus neighbor path (Godot set_focus_neighbor()).</summary>
                public void SetFocusNeighbor(GLSide side, string path)
                {
                        switch (side)
                        {
                                case GLSide.Top: FocusNeighborTop = path ?? string.Empty; break;
                                case GLSide.Right: FocusNeighborRight = path ?? string.Empty; break;
                                case GLSide.Bottom: FocusNeighborBottom = path ?? string.Empty; break;
                                default: FocusNeighborLeft = path ?? string.Empty; break;
                        }
                }

                /// <summary>Gets the explicit focus neighbor path for a side (Godot get_focus_neighbor()).</summary>
                public string GetFocusNeighbor(GLSide side)
                {
                        switch (side)
                        {
                                case GLSide.Top: return FocusNeighborTop;
                                case GLSide.Bottom: return FocusNeighborBottom;
                                case GLSide.Right: return FocusNeighborRight;
                                default: return FocusNeighborLeft;
                        }
                }

                /// <summary>
                /// Resolves a Godot-style node path from this control: ".", "..", child names,
                /// and absolute paths starting with "/" (from <see cref="Root"/>, first segment
                /// may be the root's own name). Returns null when any segment fails.
                /// </summary>
                public GLControl GetNode(string path)
                {
                        if (string.IsNullOrEmpty(path)) return this;
                        bool absolute = path[0] == '/';
                        GLControl current = absolute ? Root : this;
                        string[] segments = path.Split(new[] {'/'}, StringSplitOptions.RemoveEmptyEntries);
                        for (int i = 0; i < segments.Length; i++)
                        {
                                string segment = segments[i];
                                if (segment == ".") continue;
                                if (segment == "..")
                                {
                                        current = current.Parent;
                                        if (current == null) return null;
                                        continue;
                                }
                                if (absolute && i == 0 && segment == current.Name) continue;
                                if (segment.Length > 1 && segment[0] == '%')
                                {
                                        // Godot unique-name lookup (%Name): search the whole tree from the root.
                                        current = Root.FindUniqueNameNode(segment.Substring(1));
                                        if (current == null) return null;
                                        continue;
                                }
                                GLContainer container = current as GLContainer;
                                if (container == null) return null;
                                current = container.FindChild(segment, false);
                                if (current == null) return null;
                        }
                        return current;
                }

                /// <summary>Resolves a node path and casts it (Godot get_node with a typed return).</summary>
                public T GetNode<T>(string path) where T : GLControl => GetNode(path) as T;

                private GLContainer FocusSearchRoot()
                {
                        if (FocusRoot != null) return FocusRoot;
                        return Root as GLContainer;
                }

                /// <summary>Next valid focus target (Godot find_next_valid_focus()): the explicit focus_next path when set and valid, else the automatic order in the focus root.</summary>
                public GLControl FindNextValidFocus()
                {
                        if (!string.IsNullOrEmpty(FocusNextPath))
                        {
                                GLControl target = GetNode(FocusNextPath);
                                if (target != null && target.CanFocus) return target;
                        }
                        GLContainer root = FocusSearchRoot();
                        return root != null ? root.FindNextFocus(this) : null;
                }

                /// <summary>Previous valid focus target (Godot find_prev_valid_focus()).</summary>
                public GLControl FindPrevValidFocus()
                {
                        if (!string.IsNullOrEmpty(FocusPreviousPath))
                        {
                                GLControl target = GetNode(FocusPreviousPath);
                                if (target != null && target.CanFocus) return target;
                        }
                        GLContainer root = FocusSearchRoot();
                        return root != null ? root.FindPreviousFocus(this) : null;
                }

                /// <summary>
                /// Focus target in a direction (Godot find_valid_focus_neighbor()): the explicit
                /// neighbor path when set and valid, else the nearest focusable control whose
                /// centre lies in that direction (perpendicular distance weighted x4).
                /// </summary>
                public GLControl FindValidFocusNeighbor(GLSide side)
                {
                        string explicitPath = GetFocusNeighbor(side);
                        if (!string.IsNullOrEmpty(explicitPath))
                        {
                                GLControl target = GetNode(explicitPath);
                                if (target != null && target.CanFocus) return target;
                        }
                        GLContainer root = FocusSearchRoot();
                        if (root == null) return null;
                        double centerX = GlobalLocation.X + Size.X * 0.5;
                        double centerY = GlobalLocation.Y + Size.Y * 0.5;
                        GLControl best = null;
                        double bestScore = double.MaxValue;
                        List<GLControl> focusable = root.FocusableControls();
                        for (int i = 0; i < focusable.Count; i++)
                        {
                                GLControl candidate = focusable[i];
                                if (ReferenceEquals(candidate, this)) continue;
                                double dx = (candidate.GlobalLocation.X + candidate.Size.X * 0.5) - centerX;
                                double dy = (candidate.GlobalLocation.Y + candidate.Size.Y * 0.5) - centerY;
                                double primary, perpendicular;
                                switch (side)
                                {
                                        case GLSide.Right: primary = dx; perpendicular = System.Math.Abs(dy); break;
                                        case GLSide.Bottom: primary = dy; perpendicular = System.Math.Abs(dx); break;
                                        case GLSide.Top: primary = -dy; perpendicular = System.Math.Abs(dx); break;
                                        default: primary = -dx; perpendicular = System.Math.Abs(dy); break;
                                }
                                if (primary <= 0.0) continue;
                                double score = primary + perpendicular * 4.0;
                                if (score < bestScore)
                                {
                                        bestScore = score;
                                        best = candidate;
                                }
                        }
                        return best;
                }

                /// <summary>Whether the control currently holds keyboard focus (drawn as a highlight ring)</summary>
                public bool KeyboardFocused = false;
                /// <summary>Whether this control participates in focus navigation.</summary>
                public GLFocusMode FocusMode = GLFocusMode.None;
                /// <summary>How this control handles mouse input.</summary>
                public GLMouseFilter MouseFilter = GLMouseFilter.Stop;
                /// <summary>Godot focus_behavior_recursive: Inherited (default) defers to ancestors; Disabled blocks focus for this subtree; Enabled re-allows it.</summary>
                public GLFocusBehaviorRecursive FocusBehaviorRecursive = GLFocusBehaviorRecursive.Inherited;
                /// <summary>Godot mouse_behavior_recursive: Inherited (default) defers to ancestors; Disabled ignores mouse for this subtree; Enabled re-allows it.</summary>
                public GLMouseBehaviorRecursive MouseBehaviorRecursive = GLMouseBehaviorRecursive.Inherited;

                /// <summary>Effective focus mode with recursive behaviour applied (Godot get_focus_mode_with_override): the nearest non-Inherited behaviour wins; Disabled yields FocusMode.None.</summary>
                public GLFocusMode GetFocusModeWithOverride()
                {
                        for (GLControl node = this; node != null; node = node.Parent)
                        {
                                if (node.FocusBehaviorRecursive == GLFocusBehaviorRecursive.Disabled) return GLFocusMode.None;
                                if (node.FocusBehaviorRecursive == GLFocusBehaviorRecursive.Enabled) break;
                        }
                        return FocusMode;
                }

                /// <summary>Effective mouse filter with recursive behaviour applied (Godot get_mouse_filter_with_override): Disabled yields MouseFilter.Ignore.</summary>
                public GLMouseFilter GetMouseFilterWithOverride()
                {
                        for (GLControl node = this; node != null; node = node.Parent)
                        {
                                if (node.MouseBehaviorRecursive == GLMouseBehaviorRecursive.Disabled) return GLMouseFilter.Ignore;
                                if (node.MouseBehaviorRecursive == GLMouseBehaviorRecursive.Enabled) break;
                        }
                        return MouseFilter;
                }

                /// <summary>Whether this control can be reached by keyboard focus navigation (honouring focus_behavior_recursive).</summary>
                public virtual bool CanFocus => Enabled && IsVisible && GetFocusModeWithOverride() == GLFocusMode.All;

                // --- Anchoring (Godot-style) ---
                // Anchors are fractions of the parent bounds (0 = left/top, 1 = right/bottom);
                // offsets are pixel margins measured from the corresponding anchor edge.

                /// <summary>
                /// Whether anchors were explicitly configured (presets/SetAnchors/SetAnchor/SetOffset).
                /// Plain-container children are anchor-laid-out once their offsets are synced from
                /// their rect (Location/Size setters while parented, or at parenting time) — Godot
                /// always derives the rect from anchors+offsets. Explicitly anchored controls also
                /// get grow-direction and min/max clamping; auto-synced plain children follow their
                /// anchors without clamping (their rects stay authoritative). Container children
                /// ignore anchors entirely, exactly like Godot children of a Container.
                /// </summary>
                public bool UseAnchors;

                private float anchorLeft;
                private float anchorTop;
                private float anchorRight;
                private float anchorBottom;
                private float offsetLeft;
                private float offsetTop;
                private float offsetRight;
                private float offsetBottom;
                private GLGrowDirection growHorizontal = GLGrowDirection.End;
                private GLGrowDirection growVertical = GLGrowDirection.End;

                /// <summary>Godot anchor_left: fraction of the parent width the left offset is measured from.</summary>
                public float AnchorLeft
                {
                        get => anchorLeft;
                        set { if (anchorLeft == value) return; anchorLeft = value; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                }

                /// <summary>Godot anchor_top.</summary>
                public float AnchorTop
                {
                        get => anchorTop;
                        set { if (anchorTop == value) return; anchorTop = value; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                }

                /// <summary>Godot anchor_right.</summary>
                public float AnchorRight
                {
                        get => anchorRight;
                        set { if (anchorRight == value) return; anchorRight = value; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                }

                /// <summary>Godot anchor_bottom.</summary>
                public float AnchorBottom
                {
                        get => anchorBottom;
                        set { if (anchorBottom == value) return; anchorBottom = value; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                }

                /// <summary>Godot offset_left: pixels from the left anchor point to the control's left edge (negative extends left of the anchor).</summary>
                public float OffsetLeft
                {
                        get => offsetLeft;
                        set { if (offsetLeft == value) return; offsetLeft = value; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                }

                /// <summary>Godot offset_top.</summary>
                public float OffsetTop
                {
                        get => offsetTop;
                        set { if (offsetTop == value) return; offsetTop = value; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                }

                /// <summary>Godot offset_right.</summary>
                public float OffsetRight
                {
                        get => offsetRight;
                        set { if (offsetRight == value) return; offsetRight = value; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                }

                /// <summary>Godot offset_bottom.</summary>
                public float OffsetBottom
                {
                        get => offsetBottom;
                        set { if (offsetBottom == value) return; offsetBottom = value; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                }

                /// <summary>Godot grow_horizontal.</summary>
                public GLGrowDirection GrowHorizontal
                {
                        get => growHorizontal;
                        set { if (growHorizontal == value) return; growHorizontal = value; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                }

                /// <summary>Godot grow_vertical.</summary>
                public GLGrowDirection GrowVertical
                {
                        get => growVertical;
                        set { if (growVertical == value) return; growVertical = value; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                }

                // --- Gum-style position/dimension units (opt-in; defaults are the legacy pixel behaviour) ---
                // When any unit is non-default, the rect is resolved from the raw X/Y/Width/Height
                // values against the parent at anchor-layout time (see ApplyGumUnits) instead of
                // anchors+offsets. Container-managed children are unaffected: their container
                // sort owns their rect, exactly like Godot container children ignore anchors.
                private GLPositionUnit xUnits;
                private GLPositionUnit yUnits;
                private GLDimensionUnit widthUnits;
                private GLDimensionUnit heightUnits;
                private float unitX;
                private float unitY;
                private float unitWidth;
                private float unitHeight;
                private double unitAspectRatio = 1.0;
                private int layoutSuspendCount;
                private bool snapLayoutToPixels;

                /// <summary>Whether any Gum-style unit is non-default, i.e. this control's rect is unit-resolved rather than anchor-resolved.</summary>
                public bool HasGumUnits => xUnits != GLPositionUnit.PixelsFromSmall || yUnits != GLPositionUnit.PixelsFromSmall
                        || widthUnits != GLDimensionUnit.Absolute || heightUnits != GLDimensionUnit.Absolute;

                private void SyncUnitValuesFromRect()
                {
                        if (xUnits == GLPositionUnit.PixelsFromSmall) unitX = (float)location.X;
                        if (yUnits == GLPositionUnit.PixelsFromSmall) unitY = (float)location.Y;
                        if (widthUnits == GLDimensionUnit.Absolute) unitWidth = (float)size.X;
                        if (heightUnits == GLDimensionUnit.Absolute) unitHeight = (float)size.Y;
                }

                /// <summary>Gum-style X position unit (see <see cref="GLPositionUnit"/>).</summary>
                public GLPositionUnit XUnits
                {
                        get => xUnits;
                        set { if (xUnits == value) return; xUnits = value; if (HasGumUnits) UseAnchors = true; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                }

                /// <summary>Gum-style Y position unit (see <see cref="GLPositionUnit"/>).</summary>
                public GLPositionUnit YUnits
                {
                        get => yUnits;
                        set { if (yUnits == value) return; yUnits = value; if (HasGumUnits) UseAnchors = true; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                }

                /// <summary>Gum-style Width dimension unit (see <see cref="GLDimensionUnit"/>).</summary>
                public GLDimensionUnit WidthUnits
                {
                        get => widthUnits;
                        set { if (widthUnits == value) return; widthUnits = value; if (value == GLDimensionUnit.MaintainAspectRatio) CaptureAspectRatio(); if (HasGumUnits) UseAnchors = true; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                }

                /// <summary>Gum-style Height dimension unit (see <see cref="GLDimensionUnit"/>).</summary>
                public GLDimensionUnit HeightUnits
                {
                        get => heightUnits;
                        set { if (heightUnits == value) return; heightUnits = value; if (value == GLDimensionUnit.MaintainAspectRatio) CaptureAspectRatio(); if (HasGumUnits) UseAnchors = true; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                }

                /// <summary>Snapshots the current size ratio for <see cref="GLDimensionUnit.MaintainAspectRatio"/> resolution, so applying the other dimension afterwards does not degrade the aspect before it is captured.</summary>
                private void CaptureAspectRatio()
                {
                        if (size.X > 0.0 && size.Y > 0.0) unitAspectRatio = size.X / size.Y;
                }

                /// <summary>Gum-style X: pixels with the default unit, otherwise the raw value interpreted by <see cref="XUnits"/> against the parent.</summary>
                public float X
                {
                        get => xUnits == GLPositionUnit.PixelsFromSmall ? (float)location.X : unitX;
                        set
                        {
                                if (xUnits == GLPositionUnit.PixelsFromSmall) Location = new Vector2(value, location.Y);
                                else if (unitX != value) { unitX = value; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                        }
                }

                /// <summary>Gum-style Y: pixels with the default unit, otherwise the raw value interpreted by <see cref="YUnits"/> against the parent.</summary>
                public float Y
                {
                        get => yUnits == GLPositionUnit.PixelsFromSmall ? (float)location.Y : unitY;
                        set
                        {
                                if (yUnits == GLPositionUnit.PixelsFromSmall) Location = new Vector2(location.X, value);
                                else if (unitY != value) { unitY = value; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                        }
                }

                /// <summary>Gum-style Width: pixels with the default unit, otherwise the raw value interpreted by <see cref="WidthUnits"/> against the parent.</summary>
                public float Width
                {
                        get => widthUnits == GLDimensionUnit.Absolute ? (float)size.X : unitWidth;
                        set
                        {
                                if (widthUnits == GLDimensionUnit.Absolute) Size = new Vector2(value, size.Y);
                                else if (unitWidth != value) { unitWidth = value; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                        }
                }

                /// <summary>Gum-style Height: pixels with the default unit, otherwise the raw value interpreted by <see cref="HeightUnits"/> against the parent.</summary>
                public float Height
                {
                        get => heightUnits == GLDimensionUnit.Absolute ? (float)size.Y : unitHeight;
                        set
                        {
                                if (heightUnits == GLDimensionUnit.Absolute) Size = new Vector2(size.X, value);
                                else if (unitHeight != value) { unitHeight = value; RefreshRectFromAnchors(); MarkLayoutDirty(); }
                        }
                }

                /// <summary>Whole-pixel layout (Gum-style): when on for this control or any ancestor, container/anchor sorts round assigned rects to whole pixels, avoiding sub-pixel shimmer. Off by default.</summary>
                public bool SnapLayoutToPixels
                {
                        get => snapLayoutToPixels;
                        set { if (snapLayoutToPixels == value) return; snapLayoutToPixels = value; MarkLayoutDirty(); }
                }

                /// <summary>Whether whole-pixel snapping applies to this control (set on it or any ancestor).</summary>
                public bool EffectiveSnapLayoutToPixels
                {
                        get
                        {
                                for (GLControl current = this; current != null; current = current.Parent)
                                {
                                        if (current.snapLayoutToPixels) return true;
                                }
                                return false;
                        }
                }

                internal static void SnapRectToPixels(ref Vector2 rectLocation, ref Vector2 rectSize)
                {
                        rectLocation = new Vector2(System.Math.Round(rectLocation.X, MidpointRounding.AwayFromZero), System.Math.Round(rectLocation.Y, MidpointRounding.AwayFromZero));
                        rectSize = new Vector2(System.Math.Round(rectSize.X, MidpointRounding.AwayFromZero), System.Math.Round(rectSize.Y, MidpointRounding.AwayFromZero));
                }

                /// <summary>Whether layout passes for this control are currently suspended (see <see cref="SuspendLayout"/>).</summary>
                public bool IsLayoutSuspended => layoutSuspendCount > 0;

                /// <summary>Suspends layout for this control (Gum-style batching): PerformLayout becomes a no-op that leaves the subtree layout-dirty queued, so bulk property changes sort once on resume instead of per change. Nestable.</summary>
                public void SuspendLayout()
                {
                        layoutSuspendCount++;
                }

                /// <summary>Resumes layout suspended by <see cref="SuspendLayout"/>; when the last suspension lifts and <paramref name="performLayout"/> is true, runs the queued layout pass.</summary>
                public void ResumeLayout(bool performLayout = true)
                {
                        if (layoutSuspendCount == 0) return;
                        layoutSuspendCount--;
                        if (layoutSuspendCount == 0 && performLayout) PerformLayout();
                }

                // --- Gum-style named layout states, transitions, and variable references ---

                private sealed class LayoutStateTransition
                {
                        public GLLayoutState Start;
                        public GLLayoutState Target;
                        public double Duration;
                        public double Elapsed;
                        public GLEasing Easing;
                }

                private Dictionary<string, GLLayoutState> layoutStates;
                private LayoutStateTransition activeLayoutTransition;
                private Dictionary<string, Func<double>> variableReferences;
                private DateTime lastRootTickUtc = DateTime.MinValue;

                /// <summary>Names of the layout states defined on this control (Gum-style named states).</summary>
                public List<string> LayoutStateNames
                {
                        get { return layoutStates == null ? new List<string>() : new List<string>(layoutStates.Keys); }
                }

                /// <summary>Whether a timed transition to a layout state is currently running on this control.</summary>
                public bool HasActiveLayoutStateTransition => activeLayoutTransition != null;

                /// <summary>Captures the current rect/visuals as a named state on this control (redefining replaces it).</summary>
                public GLLayoutState DefineLayoutState(string name)
                {
                        if (string.IsNullOrEmpty(name)) throw new ArgumentException("Layout state name must not be empty.", nameof(name));
                        if (layoutStates == null) layoutStates = new Dictionary<string, GLLayoutState>(StringComparer.OrdinalIgnoreCase);
                        GLLayoutState state = GLLayoutState.Capture(this);
                        layoutStates[name] = state;
                        return state;
                }

                /// <summary>Looks up a named layout state defined on this control.</summary>
                public bool TryGetLayoutState(string name, out GLLayoutState state)
                {
                        state = null;
                        return name != null && layoutStates != null && layoutStates.TryGetValue(name, out state);
                }

                /// <summary>Applies a named layout state instantly. Returns false when the name is unknown.</summary>
                public bool ApplyLayoutState(string name)
                {
                        GLLayoutState state;
                        if (!TryGetLayoutState(name, out state)) return false;
                        CancelLayoutStateTransition();
                        state.ApplyTo(this);
                        return true;
                }

                /// <summary>Blends from the current state toward a named state by <paramref name="t"/> (0 = current, 1 = target) and applies the result.</summary>
                public bool BlendLayoutState(string name, double t)
                {
                        GLLayoutState target;
                        if (!TryGetLayoutState(name, out target)) return false;
                        GLLayoutState.Capture(this).BlendedTo(target, t).ApplyTo(this);
                        return true;
                }

                /// <summary>Starts (or replaces) a timed transition to a named layout state. Progress is driven by
                /// <see cref="UpdateLayoutStates"/> (root containers also tick automatically in Draw with real elapsed time).</summary>
                public bool TransitionToLayoutState(string name, double durationSeconds, GLEasing easing = GLEasing.Linear)
                {
                        GLLayoutState target;
                        if (!TryGetLayoutState(name, out target)) return false;
                        if (durationSeconds <= 0.0)
                        {
                                activeLayoutTransition = null;
                                target.ApplyTo(this);
                                return true;
                        }
                        activeLayoutTransition = new LayoutStateTransition
                        {
                                Start = GLLayoutState.Capture(this),
                                Target = target,
                                Duration = durationSeconds,
                                Elapsed = 0.0,
                                Easing = easing
                        };
                        return true;
                }

                /// <summary>Stops any running layout-state transition, leaving the control at its current blended values.</summary>
                public void CancelLayoutStateTransition()
                {
                        activeLayoutTransition = null;
                }

                /// <summary>
                /// Advances this control's layout-state transition by <paramref name="deltaSeconds"/> and evaluates
                /// variable references, recursing into children. Variable references evaluate first, then the
                /// transition applies (an active transition wins over references for the properties it drives).
                /// </summary>
                public void UpdateLayoutStates(double deltaSeconds)
                {
                        EvaluateVariableReferences();
                        if (activeLayoutTransition != null)
                        {
                                activeLayoutTransition.Elapsed += Math.Max(0.0, deltaSeconds);
                                double rawT = activeLayoutTransition.Duration > 0.0
                                        ? activeLayoutTransition.Elapsed / activeLayoutTransition.Duration
                                        : 1.0;
                                double t = GLEasingMath.Apply(activeLayoutTransition.Easing, rawT);
                                activeLayoutTransition.Start.BlendedTo(activeLayoutTransition.Target, t).ApplyTo(this);
                                if (rawT >= 1.0) activeLayoutTransition = null;
                        }
                        GLContainer container = this as GLContainer;
                        if (container != null)
                        {
                                foreach (GLControl child in container.GetChildren()) child.UpdateLayoutStates(deltaSeconds);
                        }
                }

                /// <summary>Root-container frame tick called from Draw: advances transitions and variable references with real elapsed time (clamped).</summary>
                internal void TickLayoutStatesAndReferences()
                {
                        DateTime now = DateTime.UtcNow;
                        double delta = lastRootTickUtc == DateTime.MinValue ? 0.0 : (now - lastRootTickUtc).TotalSeconds;
                        lastRootTickUtc = now;
                        if (delta > 0.25) delta = 0.25;
                        if (delta < 0.0) delta = 0.0;
                        UpdateLayoutStates(delta);
                }

                private static string NormalizeVariableName(string propertyName)
                {
                        return (propertyName ?? string.Empty).Trim().Replace("_", string.Empty).ToLowerInvariant();
                }

                /// <summary>
                /// Binds a numeric property to a live evaluation (Gum-style variable reference):
                /// "X", "Y", "Width", "Height" (Gum-unit aware), "Rotation", "RotationDegrees",
                /// "ScaleX", "ScaleY", or "Alpha" (0..1 modulate alpha). Evaluated by
                /// <see cref="UpdateLayoutStates"/>, at the start of PerformLayout, and by the root Draw tick.
                /// </summary>
                public void SetVariableReference(string propertyName, Func<double> evaluate)
                {
                        string key = NormalizeVariableName(propertyName);
                        switch (key)
                        {
                                case "x":
                                case "y":
                                case "width":
                                case "height":
                                case "rotation":
                                case "rotationdegrees":
                                case "scalex":
                                case "scaley":
                                case "alpha":
                                        break;
                                default:
                                        throw new ArgumentException("Unsupported variable-reference property \"" + propertyName + "\". Supported: X, Y, Width, Height, Rotation, RotationDegrees, ScaleX, ScaleY, Alpha.", nameof(propertyName));
                        }
                        if (evaluate == null) throw new ArgumentNullException(nameof(evaluate));
                        if (variableReferences == null) variableReferences = new Dictionary<string, Func<double>>();
                        variableReferences[key] = evaluate;
                }

                /// <summary>Removes a variable reference. Returns false when none was bound.</summary>
                public bool RemoveVariableReference(string propertyName)
                {
                        return variableReferences != null && variableReferences.Remove(NormalizeVariableName(propertyName));
                }

                /// <summary>Whether a variable reference is bound for the property.</summary>
                public bool HasVariableReference(string propertyName)
                {
                        return variableReferences != null && variableReferences.ContainsKey(NormalizeVariableName(propertyName));
                }

                /// <summary>Evaluates this control's variable references and recurses into children.</summary>
                public void UpdateVariableReferences()
                {
                        EvaluateVariableReferences();
                        GLContainer container = this as GLContainer;
                        if (container != null)
                        {
                                foreach (GLControl child in container.GetChildren()) child.UpdateVariableReferences();
                        }
                }

                private void EvaluateVariableReferences()
                {
                        if (variableReferences == null || variableReferences.Count == 0) return;
                        foreach (KeyValuePair<string, Func<double>> reference in variableReferences)
                        {
                                double value = reference.Value();
                                switch (reference.Key)
                                {
                                        case "x": X = (float)value; break;
                                        case "y": Y = (float)value; break;
                                        case "width": Width = (float)value; break;
                                        case "height": Height = (float)value; break;
                                        case "rotation": Rotation = (float)value; break;
                                        case "rotationdegrees": RotationDegrees = (float)value; break;
                                        case "scalex": Scale = new Vector2(value, Scale.Y); break;
                                        case "scaley": Scale = new Vector2(Scale.X, value); break;
                                        case "alpha":
                                                double a = Math.Max(0.0, Math.Min(1.0, value));
                                                Modulate = new Color128(Modulate.R, Modulate.G, Modulate.B, (float)a);
                                                break;
                                }
                        }
                }

                /// <summary>Top-left corner relative to the anchors (Godot get_begin()).</summary>
                public Vector2 Begin
                {
                        get => Location;
                        set => SetPosition(value);
                }

                /// <summary>Bottom-right corner relative to the anchors (Godot get_end()).</summary>
                public Vector2 End
                {
                        get => new Vector2(location.X + size.X, location.Y + size.Y);
                        set => SetSize(new Vector2(value.X - location.X, value.Y - location.Y));
                }

                /// <summary>Enables anchors with zero margins.</summary>
                public void SetAnchors(float left, float top, float right, float bottom)
                {
                        SetAnchors(left, top, right, bottom, 0f, 0f, 0f, 0f);
                }

                /// <summary>Enables anchors with explicit pixel margins from each anchor edge.</summary>
                public void SetAnchors(float left, float top, float right, float bottom,
                        float marginLeft, float marginTop, float marginRight, float marginBottom)
                {
                        UseAnchors = true;
                        anchorLeft = left;
                        anchorTop = top;
                        anchorRight = right;
                        anchorBottom = bottom;
                        offsetLeft = marginLeft;
                        offsetTop = marginTop;
                        offsetRight = marginRight;
                        offsetBottom = marginBottom;
                        RefreshRectFromAnchors();
                        MarkLayoutDirty();
                }

                /// <summary>Gets one anchor by side (Godot get_anchor()).</summary>
                public float GetAnchor(GLSide side)
                {
                        switch (side)
                        {
                                case GLSide.Top: return anchorTop;
                                case GLSide.Right: return anchorRight;
                                case GLSide.Bottom: return anchorBottom;
                                default: return anchorLeft;
                        }
                }

                /// <summary>Gets one offset by side (Godot get_offset()).</summary>
                public float GetOffset(GLSide side)
                {
                        switch (side)
                        {
                                case GLSide.Top: return offsetTop;
                                case GLSide.Right: return offsetRight;
                                case GLSide.Bottom: return offsetBottom;
                                default: return offsetLeft;
                        }
                }

                /// <summary>
                /// Sets one anchor (Godot set_anchor()). With keepOffsets the offsets are kept and
                /// the rect moves with the anchor; without it the offset is adjusted so the rect
                /// stays where it is (requires a parent rect to recompute against).
                /// </summary>
                public void SetAnchor(GLSide side, float anchor, bool keepOffsets = true, bool pushOppositeAnchor = true)
                {
                        // Rects are parent-local: anchor points are anchor * parentSize inside the parent.
                        Vector2 parentSize = Parent != null ? Parent.Size : new Vector2(0.0, 0.0);
                        double rectLeft = location.X, rectTop = location.Y;
                        double rectRight = location.X + size.X, rectBottom = location.Y + size.Y;
                        switch (side)
                        {
                                case GLSide.Left:
                                        anchorLeft = anchor;
                                        if (!keepOffsets) offsetLeft = (float)(rectLeft - anchor * parentSize.X);
                                        break;
                                case GLSide.Top:
                                        anchorTop = anchor;
                                        if (!keepOffsets) offsetTop = (float)(rectTop - anchor * parentSize.Y);
                                        break;
                                case GLSide.Right:
                                        anchorRight = anchor;
                                        if (!keepOffsets) offsetRight = (float)(rectRight - anchor * parentSize.X);
                                        break;
                                case GLSide.Bottom:
                                        anchorBottom = anchor;
                                        if (!keepOffsets) offsetBottom = (float)(rectBottom - anchor * parentSize.Y);
                                        break;
                        }
                        UseAnchors = true;
                        RefreshRectFromAnchors();
                        MarkLayoutDirty();
                }

                /// <summary>Sets one offset and recomputes the rect from the anchors (Godot set_offset()).</summary>
                public void SetOffset(GLSide side, float offset)
                {
                        switch (side)
                        {
                                case GLSide.Top: offsetTop = offset; break;
                                case GLSide.Right: offsetRight = offset; break;
                                case GLSide.Bottom: offsetBottom = offset; break;
                                default: offsetLeft = offset; break;
                        }
                        UseAnchors = true;
                        RefreshRectFromAnchors();
                        MarkLayoutDirty();
                }

                /// <summary>Sets one anchor and its offset together (Godot set_anchor_and_offset()).</summary>
                public void SetAnchorAndOffset(GLSide side, float anchor, float offset, bool pushOppositeAnchor = false)
                {
                        switch (side)
                        {
                                case GLSide.Top: anchorTop = anchor; offsetTop = offset; break;
                                case GLSide.Right: anchorRight = anchor; offsetRight = offset; break;
                                case GLSide.Bottom: anchorBottom = anchor; offsetBottom = offset; break;
                                default: anchorLeft = anchor; offsetLeft = offset; break;
                        }
                        UseAnchors = true;
                        RefreshRectFromAnchors();
                        MarkLayoutDirty();
                }

                /// <summary>Moves the control (Godot set_position()). With keepOffsets the far offsets shift along so the rect size is preserved in anchor terms.</summary>
                public void SetPosition(Vector2 position, bool keepOffsets = false)
                {
                        if (keepOffsets && UseAnchors && Parent != null)
                        {
                                double dx = position.X - location.X;
                                double dy = position.Y - location.Y;
                                offsetLeft += (float)dx;
                                offsetRight += (float)dx;
                                offsetTop += (float)dy;
                                offsetBottom += (float)dy;
                                RefreshRectFromAnchors();
                        }
                        else
                        {
                                Location = position;
                        }
                }

                /// <summary>
                /// Resizes the control (Godot set_size()): the size is clamped to the bound
                /// minimum/maximum size first. With keepOffsets the near offsets shift so the
                /// anchored edge stays put. (The raw Size property stays the rect access used
                /// by container sorts, which clamp at allocation time instead.)
                /// </summary>
                public void SetSize(Vector2 newSize, bool keepOffsets = false)
                {
                        Vector2 bound = GetBoundMinimumSize();
                        Vector2 max = GetCombinedMaximumSize();
                        double clampedW = System.Math.Max(newSize.X, bound.X);
                        double clampedH = System.Math.Max(newSize.Y, bound.Y);
                        if (max.X >= 0.0 && max.X >= bound.X) clampedW = System.Math.Min(clampedW, max.X);
                        if (max.Y >= 0.0 && max.Y >= bound.Y) clampedH = System.Math.Min(clampedH, max.Y);
                        newSize = new Vector2(clampedW, clampedH);
                        if (keepOffsets && UseAnchors && Parent != null)
                        {
                                offsetRight += (float)(newSize.X - size.X);
                                offsetBottom += (float)(newSize.Y - size.Y);
                                RefreshRectFromAnchors();
                        }
                        else
                        {
                                Size = newSize;
                        }
                }

                private void RefreshRectFromAnchors()
                {
                        if (Parent == null) return;
                        if (UseAnchors) ApplyAnchors(Parent.GlobalLocation, Parent.Size);
                        else if (offsetsSynced) ApplyAnchorsCore(Parent.GlobalLocation, Parent.Size, false);
                }

                /// <summary>Recomputes offsets from the current rect and anchors (used by the Location/Size setters while parented, so plain-container children follow Godot anchor behaviour). Rects are parent-relative, so offsets are measured from the anchor points inside the parent.</summary>
                private void SyncOffsetsFromRect()
                {
                        if (Parent == null) return;
                        offsetLeft = (float)(location.X - anchorLeft * Parent.Size.X);
                        offsetTop = (float)(location.Y - anchorTop * Parent.Size.Y);
                        offsetRight = (float)((location.X + size.X) - anchorRight * Parent.Size.X);
                        offsetBottom = (float)((location.Y + size.Y) - anchorBottom * Parent.Size.Y);
                        offsetsSynced = true;
                }

                /// <summary>Called by GLContainer when parenting a child: explicitly anchored children keep their preset offsets and derive their rect from anchors + parent size (Godot add_child behaviour — presets made before parenting must survive); plain children sync offsets from their current rect so legacy manual rects stay authoritative on parent resizes.</summary>
                internal void SyncOffsetsFromParent() { if (UseAnchors) RefreshRectFromAnchors(); else SyncOffsetsFromRect(); }

                /// <summary>
                /// Recomputes location and size from the given parent bounds. Explicitly anchored
                /// controls (<see cref="UseAnchors"/>) get full Godot behaviour (grow direction +
                /// combined min/max clamping); plain children whose offsets were synced from
                /// their rect follow their anchors without clamping (their rects are authoritative,
                /// as set by legacy manual layout code).
                /// </summary>
                public void ApplyAnchors(Vector2 parentLocation, Vector2 parentSize)
                {
                        if (UseAnchors) ApplyAnchorsCore(parentLocation, parentSize, true);
                        else if (offsetsSynced) ApplyAnchorsCore(parentLocation, parentSize, false);
                }

                private void ApplyAnchorsCore(Vector2 parentLocation, Vector2 parentSize, bool clampToMinMax)
                {
                        if (HasGumUnits)
                        {
                                ApplyGumUnits(parentSize, clampToMinMax);
                                return;
                        }
                        // parentLocation (the parent's global corner) is kept in the signature for
                        // API compatibility; the rect is computed in parent-local space directly:
                        // global = parentGlobal + (anchor * parentSize + offset).
                        double left = anchorLeft * parentSize.X + offsetLeft;
                        double top = anchorTop * parentSize.Y + offsetTop;
                        double right = anchorRight * parentSize.X + offsetRight;
                        double bottom = anchorBottom * parentSize.Y + offsetBottom;
                        double width = System.Math.Max(0.0, right - left);
                        double height = System.Math.Max(0.0, bottom - top);

                        Vector2 min = clampToMinMax ? GetBoundMinimumSize() : new Vector2(0.0, 0.0);
                        if (width < min.X)
                        {
                                double delta = min.X - width;
                                width = min.X;
                                if (growHorizontal == GLGrowDirection.Begin) left -= delta;
                                else if (growHorizontal == GLGrowDirection.Both) left -= delta * 0.5;
                        }
                        if (height < min.Y)
                        {
                                double delta = min.Y - height;
                                height = min.Y;
                                if (growVertical == GLGrowDirection.Begin) top -= delta;
                                else if (growVertical == GLGrowDirection.Both) top -= delta * 0.5;
                        }

                        Vector2 max = clampToMinMax ? GetCombinedMaximumSize() : new Vector2(-1.0, -1.0);
                        if (max.X >= 0.0 && width > max.X)
                        {
                                double delta = width - max.X;
                                width = max.X;
                                if (growHorizontal == GLGrowDirection.Begin) left += delta;
                                else if (growHorizontal == GLGrowDirection.Both) left += delta * 0.5;
                        }
                        if (max.Y >= 0.0 && height > max.Y)
                        {
                                double delta = height - max.Y;
                                height = max.Y;
                                if (growVertical == GLGrowDirection.Begin) top += delta;
                                else if (growVertical == GLGrowDirection.Both) top += delta * 0.5;
                        }

                        Vector2 newLocation = new Vector2((float)left, (float)top);
                        Vector2 newSize = new Vector2((float)width, (float)height);
                        if (EffectiveSnapLayoutToPixels) SnapRectToPixels(ref newLocation, ref newSize);
                        bool sizeChanged = size != newSize;
                        location = newLocation;
                        size = newSize;
                        if (sizeChanged) Resized?.Invoke(this, EventArgs.Empty);
                }

                /// <summary>Resolves the rect from the Gum-style raw X/Y/Width/Height values against the parent size (see <see cref="GLPositionUnit"/>/<see cref="GLDimensionUnit"/>). Runs in place of the anchor math when <see cref="HasGumUnits"/>.</summary>
                private void ApplyGumUnits(Vector2 parentSize, bool clampToMinMax)
                {
                        double oldWidth = size.X;
                        double oldHeight = size.Y;
                        double width = ResolveDimension(widthUnits, unitWidth, parentSize.X, parentSize.Y, true);
                        double height = ResolveDimension(heightUnits, unitHeight, parentSize.Y, parentSize.X, false);
                        if (widthUnits == GLDimensionUnit.MaintainAspectRatio || heightUnits == GLDimensionUnit.MaintainAspectRatio)
                        {
                                double aspect = unitAspectRatio > 0.0 ? unitAspectRatio : 1.0;
                                if (widthUnits == GLDimensionUnit.MaintainAspectRatio && heightUnits == GLDimensionUnit.MaintainAspectRatio)
                                {
                                        width = oldWidth;
                                        height = oldHeight;
                                }
                                else if (widthUnits == GLDimensionUnit.MaintainAspectRatio)
                                {
                                        width = height * aspect;
                                }
                                else if (aspect > 0.0)
                                {
                                        height = width / aspect;
                                }
                        }
                        width = System.Math.Max(0.0, width);
                        height = System.Math.Max(0.0, height);
                        if (clampToMinMax)
                        {
                                Vector2 min = GetBoundMinimumSize();
                                width = System.Math.Max(width, min.X);
                                height = System.Math.Max(height, min.Y);
                                Vector2 max = GetCombinedMaximumSize();
                                if (max.X >= 0.0) width = System.Math.Min(width, max.X);
                                if (max.Y >= 0.0) height = System.Math.Min(height, max.Y);
                        }
                        double left = ResolvePosition(xUnits, unitX, parentSize.X, width);
                        double top = ResolvePosition(yUnits, unitY, parentSize.Y, height);
                        Vector2 newLocation = new Vector2((float)left, (float)top);
                        Vector2 newSize = new Vector2((float)width, (float)height);
                        if (EffectiveSnapLayoutToPixels) SnapRectToPixels(ref newLocation, ref newSize);
                        bool sizeChanged = size != newSize;
                        location = newLocation;
                        size = newSize;
                        if (sizeChanged) Resized?.Invoke(this, EventArgs.Empty);
                        SyncOffsetsFromRect();
                }

                private double ResolveDimension(GLDimensionUnit unit, double raw, double parentDimension, double parentOtherDimension, bool isWidth)
                {
                        switch (unit)
                        {
                                case GLDimensionUnit.PercentageOfParent:
                                        return parentDimension * raw / 100.0;
                                case GLDimensionUnit.RelativeToParent:
                                        return parentDimension + raw;
                                case GLDimensionUnit.RelativeToChildren:
                                        Vector2 content = GetCombinedMinimumSize();
                                        return (isWidth ? content.X : content.Y) + raw;
                                case GLDimensionUnit.PercentageOfOtherDimension:
                                        return parentOtherDimension * raw / 100.0;
                                default:
                                        return raw;
                        }
                }

                private static double ResolvePosition(GLPositionUnit unit, double raw, double parentDimension, double controlDimension)
                {
                        switch (unit)
                        {
                                case GLPositionUnit.PixelsFromLarge:
                                        return parentDimension - raw - controlDimension;
                                case GLPositionUnit.PixelsFromMiddle:
                                        return parentDimension * 0.5 + raw - controlDimension * 0.5;
                                case GLPositionUnit.Percentage:
                                        return parentDimension * raw / 100.0;
                                default:
                                        return raw;
                        }
                }

                private static void PresetAnchors(GLLayoutPreset preset, out float left, out float top, out float right, out float bottom)
                {
                        switch (preset)
                        {
                                case GLLayoutPreset.TopRight: left = 1f; top = 0f; right = 1f; bottom = 0f; break;
                                case GLLayoutPreset.BottomLeft: left = 0f; top = 1f; right = 0f; bottom = 1f; break;
                                case GLLayoutPreset.BottomRight: left = 1f; top = 1f; right = 1f; bottom = 1f; break;
                                case GLLayoutPreset.CenterLeft: left = 0f; top = 0.5f; right = 0f; bottom = 0.5f; break;
                                case GLLayoutPreset.CenterTop: left = 0.5f; top = 0f; right = 0.5f; bottom = 0f; break;
                                case GLLayoutPreset.CenterRight: left = 1f; top = 0.5f; right = 1f; bottom = 0.5f; break;
                                case GLLayoutPreset.CenterBottom: left = 0.5f; top = 1f; right = 0.5f; bottom = 1f; break;
                                case GLLayoutPreset.Center: left = 0.5f; top = 0.5f; right = 0.5f; bottom = 0.5f; break;
                                case GLLayoutPreset.LeftWide: left = 0f; top = 0f; right = 0f; bottom = 1f; break;
                                case GLLayoutPreset.TopWide: left = 0f; top = 0f; right = 1f; bottom = 0f; break;
                                case GLLayoutPreset.RightWide: left = 1f; top = 0f; right = 1f; bottom = 1f; break;
                                case GLLayoutPreset.BottomWide: left = 0f; top = 1f; right = 1f; bottom = 1f; break;
                                case GLLayoutPreset.VCenterWide: left = 0f; top = 0.5f; right = 1f; bottom = 0.5f; break;
                                case GLLayoutPreset.HCenterWide: left = 0.5f; top = 0f; right = 0.5f; bottom = 1f; break;
                                case GLLayoutPreset.FullRect: left = 0f; top = 0f; right = 1f; bottom = 1f; break;
                                default: left = 0f; top = 0f; right = 0f; bottom = 0f; break;
                        }
                }

                /// <summary>Sets the anchors from a preset (Godot set_anchors_preset()). With keepOffsets the current offsets are kept; without it they are recomputed so the rect does not move.</summary>
                public void SetAnchorsPreset(GLLayoutPreset preset, bool keepOffsets = true)
                {
                        float left, top, right, bottom;
                        PresetAnchors(preset, out left, out top, out right, out bottom);
                        anchorLeft = left;
                        anchorTop = top;
                        anchorRight = right;
                        anchorBottom = bottom;
                        UseAnchors = true;
                        if (!keepOffsets) SyncOffsetsFromRect();
                        RefreshRectFromAnchors();
                        MarkLayoutDirty();
                }

                /// <summary>
                /// Sets offsets from a preset (Godot set_offsets_preset()). Wide axes inset by margin;
                /// point anchors place a target-sized rect (combined minimum, or the kept current
                /// width/height/size per resizeMode) ending at the anchor point. Also sets the
                /// preset's anchors so the rect follows parent resizes.
                /// </summary>
                public void SetOffsetsPreset(GLLayoutPreset preset, GLLayoutPresetMode resizeMode = GLLayoutPresetMode.MinSize, float margin = 0f)
                {
                        float left, top, right, bottom;
                        PresetAnchors(preset, out left, out top, out right, out bottom);
                        anchorLeft = left;
                        anchorTop = top;
                        anchorRight = right;
                        anchorBottom = bottom;
                        UseAnchors = true;

                        Vector2 min = GetCombinedMinimumSize();
                        double targetW = resizeMode == GLLayoutPresetMode.KeepWidth || resizeMode == GLLayoutPresetMode.KeepSize ? size.X : (min.X > 0.0 ? min.X : size.X);
                        double targetH = resizeMode == GLLayoutPresetMode.KeepHeight || resizeMode == GLLayoutPresetMode.KeepSize ? size.Y : (min.Y > 0.0 ? min.Y : size.Y);

                        if (left != right)
                        {
                                offsetLeft = margin;
                                offsetRight = -margin;
                        }
                        else
                        {
                                offsetLeft = (float)(-targetW * left + (left == 0f ? margin : left == 1f ? -margin : 0.0));
                                offsetRight = (float)(targetW * (1.0 - left) - (left == 1f ? margin : 0.0));
                                if (left == 0.5f)
                                {
                                        offsetLeft = (float)(-targetW * 0.5 + margin);
                                        offsetRight = (float)(targetW * 0.5 + margin);
                                }
                        }
                        if (top != bottom)
                        {
                                offsetTop = margin;
                                offsetBottom = -margin;
                        }
                        else
                        {
                                offsetTop = (float)(-targetH * top + (top == 0f ? margin : top == 1f ? -margin : 0.0));
                                offsetBottom = (float)(targetH * (1.0 - top) - (top == 1f ? margin : 0.0));
                                if (top == 0.5f)
                                {
                                        offsetTop = (float)(-targetH * 0.5 + margin);
                                        offsetBottom = (float)(targetH * 0.5 + margin);
                                }
                        }
                        RefreshRectFromAnchors();
                        MarkLayoutDirty();
                }

                /// <summary>Sets anchors and offsets from a preset (Godot set_anchors_and_offsets_preset()).</summary>
                public void SetAnchorsAndOffsetsPreset(GLLayoutPreset preset, GLLayoutPresetMode resizeMode = GLLayoutPresetMode.MinSize, float margin = 0f)
                {
                        SetOffsetsPreset(preset, resizeMode, margin);
                }

                /// <summary>Sets grow directions matching a preset (Godot set_grow_direction_preset()): point anchors at the end grow Begin, at the center Both, wide axes End.</summary>
                public void SetGrowDirectionPreset(GLLayoutPreset preset)
                {
                        float left, top, right, bottom;
                        PresetAnchors(preset, out left, out top, out right, out bottom);
                        growHorizontal = left != right ? GLGrowDirection.End : left == 0f ? GLGrowDirection.End : left == 1f ? GLGrowDirection.Begin : GLGrowDirection.Both;
                        growVertical = top != bottom ? GLGrowDirection.End : top == 0f ? GLGrowDirection.End : top == 1f ? GLGrowDirection.Begin : GLGrowDirection.Both;
                        RefreshRectFromAnchors();
                        MarkLayoutDirty();
                }

                // --- Godot LayoutMode / rect helpers / CanvasItem-ish state ---

                private GLLayoutMode layoutModePreference = GLLayoutMode.Uncontrolled;
                private bool layoutModePreferenceSet;
                private Vector2 pivotOffset;
                private Vector2 pivotOffsetRatio;
                private Color128 modulate = new Color128(1f, 1f, 1f, 1f);
                private Color128 selfModulate = new Color128(1f, 1f, 1f, 1f);
                private string tooltipText = string.Empty;
                private bool clipContents;

                /// <summary>The control that owns this node in a scene (Godot owner). Set by GLScene on instantiation; null for hand-built trees.</summary>
                public GLControl Owner;

                /// <summary>Whether this node is addressable by unique name (%Name) from anywhere in the tree (Godot unique_name_in_owner). Set in GLScene XML with unique_name="true".</summary>
                public bool UniqueNameInOwner;

                /// <summary>
                /// Godot layout_mode: Container when a sorting-container parent owns the rect,
                /// Anchors when anchors drive it, Position for plain point-anchored children and
                /// Uncontrolled for roots without a mode. Setting Anchors enables UseAnchors;
                /// setting Position disables it; Container/Uncontrolled record the preference the
                /// parent interprets (a plain parent ignores Container, exactly like Godot).
                /// </summary>
                public GLLayoutMode LayoutMode
                {
                        get
                        {
                                if (Parent != null && Parent.IsSortingContainer) return GLLayoutMode.Container;
                                if (UseAnchors) return GLLayoutMode.Anchors;
                                if (layoutModePreferenceSet && layoutModePreference != GLLayoutMode.Uncontrolled) return layoutModePreference;
                                if (Parent == null) return GLLayoutMode.Uncontrolled;
                                return anchorRight == anchorLeft && anchorBottom == anchorTop ? GLLayoutMode.Position : GLLayoutMode.Anchors;
                        }
                        set
                        {
                                layoutModePreference = value;
                                layoutModePreferenceSet = true;
                                if (value == GLLayoutMode.Anchors) UseAnchors = true;
                                else if (value == GLLayoutMode.Position) UseAnchors = false;
                                MarkLayoutDirty();
                        }
                }

                /// <summary>Godot get_anchors_preset(): the preset matching the current anchors (TopLeft when none matches exactly).</summary>
                public GLLayoutPreset GetAnchorsPreset()
                {
                        GLLayoutPreset[] presets = (GLLayoutPreset[])System.Enum.GetValues(typeof(GLLayoutPreset));
                        for (int i = 0; i < presets.Length; i++)
                        {
                                float left, top, right, bottom;
                                PresetAnchors(presets[i], out left, out top, out right, out bottom);
                                if (left == anchorLeft && top == anchorTop && right == anchorRight && bottom == anchorBottom) return presets[i];
                        }
                        return GLLayoutPreset.TopLeft;
                }

                /// <summary>Godot get_rect(): local rect (position + size).</summary>
                public GLRect GetRect() => new GLRect(Location, Size);

                /// <summary>Godot get_global_rect(): rect in host-window coordinates.</summary>
                public GLRect GetGlobalRect() => new GLRect(GlobalLocation, Size);

                /// <summary>Godot get_screen_position(): the control's top-left in screen coordinates (same value as global_position here, as there is a single host window).</summary>
                public Vector2 GetScreenPosition() => GlobalLocation;

                /// <summary>Godot get_parent_area_size(): the parent control's size (zero for a root).</summary>
                public Vector2 GetParentAreaSize() => Parent != null ? Parent.Size : new Vector2(0.0, 0.0);

                /// <summary>Godot get_parent_control().</summary>
                public GLControl GetParentControl() => Parent;

                /// <summary>Godot CanvasItem pivot_offset: the pivot point relative to the control's top-left.</summary>
                public Vector2 PivotOffset
                {
                        get => pivotOffset;
                        set => pivotOffset = value;
                }

                /// <summary>Godot pivot_offset_ratio: pivot as a fraction of the control size, added to pivot_offset by GetCombinedPivotOffset.</summary>
                public Vector2 PivotOffsetRatio
                {
                        get => pivotOffsetRatio;
                        set => pivotOffsetRatio = value;
                }

                /// <summary>Godot get_combined_pivot_offset(): pivot_offset plus pivot_offset_ratio * size (per component with a non-zero ratio).</summary>
                public Vector2 GetCombinedPivotOffset()
                {
                        double x = pivotOffset.X + (pivotOffsetRatio.X != 0f ? pivotOffsetRatio.X * size.X : 0.0);
                        double y = pivotOffset.Y + (pivotOffsetRatio.Y != 0f ? pivotOffsetRatio.Y * size.Y : 0.0);
                        return new Vector2(x, y);
                }

                private Vector2 scale = new Vector2(1.0, 1.0);
                private float rotation;

                /// <summary>Godot CanvasItem scale: visual scale around the pivot (layout rect and hit-testing are unaffected, like Godot's transform). Applied to rectangle and text draws via the container-scoped draw state.</summary>
                public Vector2 Scale
                {
                        get => scale;
                        set => scale = value;
                }

                /// <summary>Godot CanvasItem rotation in radians (positive = clockwise on screen, matching Godot's y-down screen space).</summary>
                public float Rotation
                {
                        get => rotation;
                        set => rotation = value;
                }

                /// <summary>Godot CanvasItem rotation_degrees.</summary>
                public float RotationDegrees
                {
                        get => (float)(rotation * 57.29577951308232);
                        set => rotation = (float)(value * 0.017453292519943295);
                }

                /// <summary>Effective rotation including ancestors (CanvasItem transforms accumulate down the tree). Ancestors with offset_transform enabled and visual_only do not pass their rotation to descendants.</summary>
                public float GetEffectiveRotation()
                {
                        float result = rotation;
                        for (GLControl ancestor = Parent; ancestor != null; ancestor = ancestor.Parent)
                        {
                                if (ancestor.offsetTransformEnabled && ancestor.offsetTransformVisualOnly) continue;
                                result += ancestor.rotation;
                        }
                        return result;
                }

                /// <summary>Effective scale including ancestors (component-wise product; visual-only offsettransform ancestors are skipped like rotation).</summary>
                public Vector2 GetEffectiveScale()
                {
                        double x = scale.X, y = scale.Y;
                        for (GLControl ancestor = Parent; ancestor != null; ancestor = ancestor.Parent)
                        {
                                if (ancestor.offsetTransformEnabled && ancestor.offsetTransformVisualOnly) continue;
                                x *= ancestor.scale.X;
                                y *= ancestor.scale.Y;
                        }
                        return new Vector2(x, y);
                }

                /// <summary>This control's own draw affine: scale-then-rotate around its layout-space pivot, shifted by its (gated) offset-transform position.</summary>
                private GLAffineTransform GetLocalAffine()
                {
                        Vector2 pivot = GlobalLocation + GetCombinedPivotOffset();
                        return GLAffineTransform.FromPivotRotationScale(pivot, GetOffsetTransformPosition(), rotation, scale);
                }

                /// <summary>Exact effective draw transform: ancestor affines composed as matrices (root outermost, this control innermost), so nested pivot/rotation/non-uniform-scale combinations are faithful — including shear, which an angle-sum/scale-product cannot represent. Visual-only offset-transform ancestors are skipped for descendants, as in Godot.</summary>
                public GLAffineTransform GetEffectiveAffine()
                {
                        GLAffineTransform result = GLAffineTransform.Identity;
                        for (GLControl node = this; node != null; node = node.Parent)
                        {
                                if (!ReferenceEquals(node, this) && node.offsetTransformEnabled && node.offsetTransformVisualOnly) continue;
                                result = node.GetLocalAffine().Multiply(result);
                        }
                        return result;
                }

                // --- Godot 4.8 offset_transform_* (aliases over the pivot/scale/rotation state above) ---

                private bool offsetTransformEnabled;
                private bool offsetTransformVisualOnly = true;
                private Vector2 offsetTransformPosition;
                private Vector2 offsetTransformPositionRatio;

                /// <summary>Godot offset_transform_enabled: gates the offset-position contribution (the CanvasItem scale/rotation/pivot always apply). Default false, as in Godot.</summary>
                public bool OffsetTransformEnabled
                {
                        get => offsetTransformEnabled;
                        set => offsetTransformEnabled = value;
                }

                /// <summary>Godot offset_transform_visual_only (default true): when enabled together with this, the transform applies only to this control's own drawing, not its children's.</summary>
                public bool OffsetTransformVisualOnly
                {
                        get => offsetTransformVisualOnly;
                        set => offsetTransformVisualOnly = value;
                }

                /// <summary>Godot offset_transform_pivot: alias for PivotOffset (same state).</summary>
                public Vector2 OffsetTransformPivot
                {
                        get => PivotOffset;
                        set => PivotOffset = value;
                }

                /// <summary>Godot offset_transform_pivot_ratio: alias for PivotOffsetRatio (same state).</summary>
                public Vector2 OffsetTransformPivotRatio
                {
                        get => PivotOffsetRatio;
                        set => PivotOffsetRatio = value;
                }

                /// <summary>Godot offset_transform_scale: alias for Scale (same state).</summary>
                public Vector2 OffsetTransformScale
                {
                        get => Scale;
                        set => Scale = value;
                }

                /// <summary>Godot offset_transform_rotation: alias for Rotation (same state, radians).</summary>
                public float OffsetTransformRotation
                {
                        get => Rotation;
                        set => Rotation = value;
                }

                /// <summary>Godot offset_transform_position: pixel offset added to the draw position (only while OffsetTransformEnabled).</summary>
                public Vector2 OffsetTransformPosition
                {
                        get => offsetTransformPosition;
                        set => offsetTransformPosition = value;
                }

                /// <summary>Godot offset_transform_position_ratio: fraction of the parent area size added to the draw position (only while enabled).</summary>
                public Vector2 OffsetTransformPositionRatio
                {
                        get => offsetTransformPositionRatio;
                        set => offsetTransformPositionRatio = value;
                }

                /// <summary>Effective offset-transform position contribution: position + ratio * parent area size, or zero while disabled.</summary>
                public Vector2 GetOffsetTransformPosition()
                {
                        if (!offsetTransformEnabled) return new Vector2(0.0, 0.0);
                        Vector2 parentSize = GetParentAreaSize();
                        return new Vector2(offsetTransformPosition.X + offsetTransformPositionRatio.X * parentSize.X,
                                offsetTransformPosition.Y + offsetTransformPositionRatio.Y * parentSize.Y);
                }

                /// <summary>Global pivot point (top-left + offset-transform position + combined pivot offset) in layout space. Exact nested transforms use <see cref="GetEffectiveAffine"/>; this is the single-level pivot kept for the legacy rotate/scale draw fields.</summary>
                public Vector2 GetGlobalPivot()
                {
                        Vector2 pivot = GetCombinedPivotOffset();
                        Vector2 offset = GetOffsetTransformPosition();
                        return new Vector2(GlobalLocation.X + offset.X + pivot.X, GlobalLocation.Y + offset.Y + pivot.Y);
                }

                /// <summary>Axis-aligned bounds of the visually transformed rect (the exact effective affine applied to the layout corners) — Godot's transformed draw rect, for hosts that need it (guides, drag previews).</summary>
                public GLRect GetDrawRect()
                {
                        GLAffineTransform affine = GetEffectiveAffine();
                        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
                        for (int i = 0; i < 4; i++)
                        {
                                Vector2 corner = new Vector2(GlobalLocation.X + (i == 1 || i == 2 ? size.X : 0.0),
                                        GlobalLocation.Y + (i >= 2 ? size.Y : 0.0));
                                Vector2 transformed = affine.TransformPoint(corner);
                                if (transformed.X < minX) minX = transformed.X;
                                if (transformed.Y < minY) minY = transformed.Y;
                                if (transformed.X > maxX) maxX = transformed.X;
                                if (transformed.Y > maxY) maxY = transformed.Y;
                        }
                        return new GLRect(new Vector2(minX, minY), new Vector2(maxX - minX, maxY - minY));
                }

                /// <summary>
                /// Pushes this control's effective CanvasItem draw state (modulate chain + exact affine)
                /// onto the rectangle/text draw state until disposed — for controls drawn directly by a
                /// host or composite outside a container loop (partial draws, top-level overlays), so
                /// they inherit ancestor modulate/transform exactly like container-loop draws.
                /// Orphan top-level overlays (context menus) are Window-like in Godot and normally
                /// push nothing. No-op when the renderer has no rectangle shader (headless tests).
                /// </summary>
                public GLDrawStateScope PushEffectiveDrawState() => new GLDrawStateScope(this);

                /// <summary>Disposable draw-state scope returned by <see cref="PushEffectiveDrawState"/>.</summary>
                public struct GLDrawStateScope : IDisposable
                {
                        private Rectangle rect;
                        private LibRender2.Text.OpenGlString text;
                        private Color128 savedModulate, savedTextModulate;
                        private Vector2 savedRotate, savedPivot, savedScale, savedMat0, savedMat1, savedOffset;
                        private Vector2 savedTextRotate, savedTextPivot, savedTextScale, savedTextMat0, savedTextMat1, savedTextOffset;
                        private bool active;

                        internal GLDrawStateScope(GLControl control)
                        {
                                rect = control.Renderer != null ? control.Renderer.Rectangle : null;
                                text = control.Renderer != null ? control.Renderer.OpenGlString : null;
                                savedModulate = savedTextModulate = default(Color128);
                                savedRotate = savedPivot = savedScale = savedMat0 = savedMat1 = savedOffset = default(Vector2);
                                savedTextRotate = savedTextPivot = savedTextScale = savedTextMat0 = savedTextMat1 = savedTextOffset = default(Vector2);
                                active = rect != null;
                                if (!active) return;
                                savedModulate = rect.UiModulate;
                                savedRotate = rect.UiRotate;
                                savedPivot = rect.UiPivot;
                                savedScale = rect.UiScale;
                                savedMat0 = rect.UiMatCol0;
                                savedMat1 = rect.UiMatCol1;
                                savedOffset = rect.UiOffset;
                                if (text != null)
                                {
                                        savedTextModulate = text.UiModulate;
                                        savedTextRotate = text.UiRotate;
                                        savedTextPivot = text.UiPivot;
                                        savedTextScale = text.UiScale;
                                        savedTextMat0 = text.UiMatCol0;
                                        savedTextMat1 = text.UiMatCol1;
                                        savedTextOffset = text.UiOffset;
                                }
                                Color128 modulate = control.GetEffectiveModulate();
                                Vector2 pivot = control.GetGlobalPivot();
                                float rotation = control.GetEffectiveRotation();
                                Vector2 scale = control.GetEffectiveScale();
                                GLAffineTransform affine = control.GetEffectiveAffine();
                                var mat0 = new Vector2(affine.M00, affine.M10);
                                var mat1 = new Vector2(affine.M01, affine.M11);
                                var offset = new Vector2(affine.Tx, affine.Ty);
                                rect.UiModulate = modulate;
                                rect.SetUiTransform(pivot, rotation, scale);
                                rect.SetUiAffine(mat0, mat1, offset);
                                if (text != null)
                                {
                                        text.UiModulate = modulate;
                                        text.SetUiTransform(pivot, rotation, scale);
                                        text.SetUiAffine(mat0, mat1, offset);
                                }
                        }

                        public void Dispose()
                        {
                                if (!active) return;
                                active = false;
                                rect.UiModulate = savedModulate;
                                rect.UiRotate = savedRotate;
                                rect.UiPivot = savedPivot;
                                rect.UiScale = savedScale;
                                rect.UiMatCol0 = savedMat0;
                                rect.UiMatCol1 = savedMat1;
                                rect.UiOffset = savedOffset;
                                if (text != null)
                                {
                                        text.UiModulate = savedTextModulate;
                                        text.UiRotate = savedTextRotate;
                                        text.UiPivot = savedTextPivot;
                                        text.UiScale = savedTextScale;
                                        text.UiMatCol0 = savedTextMat0;
                                        text.UiMatCol1 = savedTextMat1;
                                        text.UiOffset = savedTextOffset;
                                }
                        }
                }

                /// <summary>Godot layout_direction for this control (Inherited defers to ancestors; see IsLayoutRtl).</summary>
                public GLLayoutDirection LayoutDirection = GLLayoutDirection.Inherited;

                /// <summary>Whether layout runs right-to-left: nearest non-Inherited layout_direction wins; Locale consults the current culture; default LTR.</summary>
                public bool IsLayoutRtl()
                {
                        for (GLControl node = this; node != null; node = node.Parent)
                        {
                                switch (node.LayoutDirection)
                                {
                                        case GLLayoutDirection.Rtl: return true;
                                        case GLLayoutDirection.Ltr: return false;
                                        case GLLayoutDirection.Locale: return System.Globalization.CultureInfo.CurrentCulture.TextInfo.IsRightToLeft;
                                }
                        }
                        return false;
                }

                private static Color128 MultiplyColors(Color128 a, Color128 b)
                {
                        return new Color128(a.R * b.R, a.G * b.G, a.B * b.B, a.A * b.A);
                }

                /// <summary>Godot CanvasItem modulate: multiplies this control's and its children's colours (inherited down the chain).</summary>
                public Color128 Modulate
                {
                        get => modulate;
                        set => modulate = value;
                }

                /// <summary>Godot CanvasItem self_modulate: multiplies only this control's own drawing, not its children.</summary>
                public Color128 SelfModulate
                {
                        get => selfModulate;
                        set => selfModulate = value;
                }

                /// <summary>Effective modulate for drawing this control: ancestors' modulate × own modulate × own self_modulate.</summary>
                public Color128 GetEffectiveModulate()
                {
                        Color128 result = MultiplyColors(modulate, selfModulate);
                        for (GLControl ancestor = Parent; ancestor != null; ancestor = ancestor.Parent) result = MultiplyColors(result, ancestor.modulate);
                        return result;
                }

                /// <summary>Effective inherited modulate passed to children: ancestors' modulate × own modulate (self_modulate excluded).</summary>
                public Color128 GetInheritedModulate()
                {
                        Color128 result = modulate;
                        for (GLControl ancestor = Parent; ancestor != null; ancestor = ancestor.Parent) result = MultiplyColors(result, ancestor.modulate);
                        return result;
                }

                /// <summary>Godot tooltip_text: hover tooltip shown by hosts (see GLTooltip). Empty = no tooltip.</summary>
                public string TooltipText
                {
                        get => tooltipText;
                        set => tooltipText = value ?? string.Empty;
                }

                /// <summary>Godot _get_tooltip(at_position): the tooltip for a local point; defaults to tooltip_text.</summary>
                public virtual string GetTooltip(Vector2 atPosition) => tooltipText;

                /// <summary>Godot _make_custom_tooltip(for_text): build a custom tooltip control for the text, or null for the default bubble.</summary>
                public virtual GLControl MakeCustomTooltip(string forText) => null;

                /// <summary>Godot mouse_default_cursor_shape: cursor shown over this control when the host supports cursor shapes.</summary>
                public GLCursorShape MouseDefaultCursorShape = GLCursorShape.Arrow;

                /// <summary>Godot _get_cursor_shape(at_position): cursor shape for a local point; defaults to mouse_default_cursor_shape.</summary>
                public virtual GLCursorShape GetCursorShape(Vector2 atPosition) => MouseDefaultCursorShape;

                /// <summary>Godot clip_contents: when true, containers clip children that fall outside this control's rect (coarse per-child culling, as with ClipChildren). Supersedes the legacy ClipChildren flag when set.</summary>
                public bool ClipContents
                {
                        get => clipContents;
                        set => clipContents = value;
                }

                /// <summary>Godot propagate_maximum_size: when true, a parent Container folds this control's maximum size into its own _get_maximum_size().</summary>
                public bool PropagateMaximumSize;

                // --- Godot drag and drop (host-routed: hosts forward pointer events and call DragDrop) ---

                /// <summary>The data being dragged, if a drag is in progress (Godot get_drag_data source side).</summary>
                public static object ActiveDragData;
                /// <summary>The control that started the current drag.</summary>
                public static GLControl ActiveDragSource;
                private static bool dragDropCompleted;

                /// <summary>Godot _get_drag_data(at_position): data to drag from a local point, or null for no drag from here.</summary>
                public virtual object GetDragData(Vector2 atPosition) => null;

                /// <summary>Godot _can_drop_data(at_position, data): whether a drop at a local point is accepted.</summary>
                public virtual bool CanDropData(Vector2 atPosition, object data) => false;

                /// <summary>Godot _drop_data(at_position, data): receive a drop at a local point.</summary>
                public virtual void DropData(Vector2 atPosition, object data)
                {
                }

                /// <summary>Asks this control to accept a drop (Godot drop-at-point flow): runs CanDropData, then DropData on success. Returns whether the drop happened.</summary>
                public bool DragDrop(Vector2 atPosition, object data)
                {
                        if (data == null || !CanDropData(atPosition, data)) return false;
                        DropData(atPosition, data);
                        dragDropCompleted = true;
                        return true;
                }

                /// <summary>Godot force_drag(data): starts a drag carrying data from this control (host draws the preview; call DragDrop on the target at release).</summary>
                public void ForceDrag(object data)
                {
                        ActiveDragData = data;
                        ActiveDragSource = this;
                        dragDropCompleted = false;
                }

                private GLControl pendingDragPreview;

                /// <summary>Godot set_drag_preview(control): registers the control shown at the cursor during a drag. Call from _get_drag_data; the root container's drag session shows it while dragging and hides it at drop/cancel. The preview should be detached (not a tree child).</summary>
                public void SetDragPreview(GLControl preview) => pendingDragPreview = preview;

                /// <summary>The preview registered with SetDragPreview and not yet consumed by a session (null when none).</summary>
                internal GLControl ConsumeDragPreview()
                {
                        GLControl preview = pendingDragPreview;
                        pendingDragPreview = null;
                        return preview;
                }

                /// <summary>Emitted when a drag session starts from this control (GLUI extension mirroring Godot's viewport drag notifications).</summary>
                public EventHandler DragStarted;
                /// <summary>Emitted when a drag session from this control ends (at drop or cancel); query IsDragSuccessful() for the outcome.</summary>
                public EventHandler DragEnded;

                /// <summary>Godot is_drag_successful(): valid on the drag source after a drop — whether a target accepted the data.</summary>
                public bool IsDragSuccessful() => ReferenceEquals(ActiveDragSource, this) && dragDropCompleted;

                // --- Godot tree lifecycle: _enter_tree / _exit_tree / _ready + tree_entered/tree_exited/ready ---

                /// <summary>Whether this control is currently inside a tree (its root was entered). Hosts call EnterTree() on the root once per window.</summary>
                public bool IsInsideTree { get; private set; }
                private bool readyFired;

                /// <summary>Godot _enter_tree(): called when the control enters the tree (parent before children).</summary>
                public virtual void OnEnterTree()
                {
                }

                /// <summary>Godot _exit_tree(): called when the control leaves the tree (children before parent).</summary>
                public virtual void OnExitTree()
                {
                }

                /// <summary>Godot _ready(): called once, after this control and all its children have entered the tree (children before parent).</summary>
                public virtual void OnReady()
                {
                }

                /// <summary>Brings this subtree into the tree: fires _enter_tree/tree_entered top-down, then _ready/ready bottom-up (once ever). Called by hosts on the root, and automatically for children added under an in-tree parent.</summary>
                public void EnterTree()
                {
                        if (IsInsideTree) return;
                        IsInsideTree = true;
                        OnEnterTree();
                        TreeEntered?.Invoke(this, EventArgs.Empty);
                        GLContainer container = this as GLContainer;
                        if (container != null)
                        {
                                List<GLControl> children = container.GetChildren();
                                for (int i = 0; i < children.Count; i++) children[i].EnterTree();
                        }
                        if (!readyFired)
                        {
                                readyFired = true;
                                OnReady();
                                Ready?.Invoke(this, EventArgs.Empty);
                        }
                }

                /// <summary>Removes this subtree from the tree: fires _exit_tree/tree_exited bottom-up. Called automatically when a subtree is removed from an in-tree parent.</summary>
                public void ExitTree()
                {
                        if (!IsInsideTree) return;
                        GLContainer container = this as GLContainer;
                        if (container != null)
                        {
                                List<GLControl> children = container.GetChildren();
                                for (int i = 0; i < children.Count; i++) children[i].ExitTree();
                        }
                        IsInsideTree = false;
                        OnExitTree();
                        TreeExited?.Invoke(this, EventArgs.Empty);
                }

                internal void EnsureReadyIfNeeded()
                {
                        // Ready fires from EnterTree; this guard keeps a subtree added under an
                        // in-tree parent from missing its ready when EnterTree races with Add.
                        if (IsInsideTree && !readyFired)
                        {
                                GLContainer container = this as GLContainer;
                                if (container != null)
                                {
                                        List<GLControl> children = container.GetChildren();
                                        for (int i = 0; i < children.Count; i++) children[i].EnsureReadyIfNeeded();
                                }
                                readyFired = true;
                                OnReady();
                                Ready?.Invoke(this, EventArgs.Empty);
                        }
                }

                // --- Godot groups ---

                private readonly HashSet<string> groups = new HashSet<string>();

                /// <summary>Godot add_to_group(): tags this control for group queries from the root.</summary>
                public void AddToGroup(string group)
                {
                        if (!string.IsNullOrEmpty(group)) groups.Add(group);
                }

                /// <summary>Godot remove_from_group(). Returns whether the group was present.</summary>
                public bool RemoveFromGroup(string group)
                {
                        return !string.IsNullOrEmpty(group) && groups.Remove(group);
                }

                /// <summary>Godot is_in_group().</summary>
                public bool IsInGroup(string group)
                {
                        return !string.IsNullOrEmpty(group) && groups.Contains(group);
                }

                /// <summary>Copies group membership from another control (used by GLScene.Duplicate).</summary>
                internal void CopyGroupsFrom(GLControl other)
                {
                        groups.Clear();
                        foreach (string group in other.groups) groups.Add(group);
                }

                /// <summary>All groups this control belongs to (used by GLScene.Save).</summary>
                internal List<string> GetGroups() => new List<string>(groups);

                /// <summary>Finds the first descendant (or self) with UniqueNameInOwner set and the given name, depth-first. Backs %Name lookups.</summary>
                internal GLControl FindUniqueNameNode(string name)
                {
                        if (UniqueNameInOwner && Name == name) return this;
                        GLContainer container = this as GLContainer;
                        if (container == null) return null;
                        List<GLControl> children = container.GetChildren();
                        for (int i = 0; i < children.Count; i++)
                        {
                                GLControl found = children[i].FindUniqueNameNode(name);
                                if (found != null) return found;
                        }
                        return null;
                }

                // --- Godot named signals (connect/disconnect/emit_signal) ---
                // Known signal names bind to the matching EventHandler field (snake_case ->
                // PascalCase, plus common aliases like pressed -> OnClick); unknown names use
                // a per-control registry. EmitSignal fires both the field and the registry.

                private readonly Dictionary<string, List<EventHandler>> namedSignalHandlers =
                        new Dictionary<string, List<EventHandler>>(StringComparer.OrdinalIgnoreCase);

                private static readonly Dictionary<string, string[]> SignalAliases =
                        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                                { "pressed", new[] { "OnClick" } },
                                { "toggled", new[] { "OnCheckedChanged", "ValueChanged", "Toggled" } },
                                { "value_changed", new[] { "ValueChanged", "OnCheckedChanged" } },
                                { "item_selected", new[] { "SelectionChanged", "ItemSelected" } },
                                { "item_activated", new[] { "ItemActivated" } },
                                { "button_down", new[] { "ButtonDown" } },
                                { "button_up", new[] { "ButtonUp" } },
                        };

                private static string SignalToFieldName(string signal)
                {
                        if (string.IsNullOrEmpty(signal)) return string.Empty;
                        string[] parts = signal.Split('_');
                        System.Text.StringBuilder builder = new System.Text.StringBuilder();
                        for (int i = 0; i < parts.Length; i++)
                        {
                                if (parts[i].Length == 0) continue;
                                builder.Append(char.ToUpperInvariant(parts[i][0]));
                                if (parts[i].Length > 1) builder.Append(parts[i].Substring(1));
                        }
                        return builder.ToString();
                }

                private System.Reflection.FieldInfo FindSignalField(string signal)
                {
                        string fieldName = SignalToFieldName(signal);
                        System.Type type = GetType();
                        System.Reflection.FieldInfo field = type.GetField(fieldName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                        if (field != null && field.FieldType == typeof(EventHandler)) return field;
                        string[] aliases;
                        if (SignalAliases.TryGetValue(signal ?? string.Empty, out aliases))
                        {
                                for (int i = 0; i < aliases.Length; i++)
                                {
                                        field = type.GetField(aliases[i], System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                                        if (field != null && field.FieldType == typeof(EventHandler)) return field;
                                }
                        }
                        return null;
                }

                /// <summary>Godot connect(signal, callable): subscribes a handler to a named signal (core signals and common leaf signals bind to their EventHandler fields).</summary>
                public void Connect(string signal, EventHandler handler)
                {
                        if (string.IsNullOrEmpty(signal)) throw new ArgumentException("Signal name must not be empty.", nameof(signal));
                        if (handler == null) throw new ArgumentNullException(nameof(handler));
                        System.Reflection.FieldInfo field = FindSignalField(signal);
                        if (field != null)
                        {
                                EventHandler existing = field.GetValue(this) as EventHandler;
                                if (existing == null || System.Array.IndexOf(existing.GetInvocationList(), (Delegate)handler) < 0) field.SetValue(this, existing + handler);
                                return;
                        }
                        List<EventHandler> handlers;
                        if (!namedSignalHandlers.TryGetValue(signal, out handlers))
                        {
                                handlers = new List<EventHandler>();
                                namedSignalHandlers[signal] = handlers;
                        }
                        if (!handlers.Contains(handler)) handlers.Add(handler);
                }

                /// <summary>Godot disconnect(signal, callable). Returns whether a connection was removed.</summary>
                public bool Disconnect(string signal, EventHandler handler)
                {
                        if (string.IsNullOrEmpty(signal) || handler == null) return false;
                        System.Reflection.FieldInfo field = FindSignalField(signal);
                        if (field != null)
                        {
                                EventHandler existing = field.GetValue(this) as EventHandler;
                                if (existing == null) return false;
                                EventHandler updated = (EventHandler)Delegate.Remove(existing, handler);
                                if (updated == existing) return false;
                                field.SetValue(this, updated);
                                return true;
                        }
                        List<EventHandler> handlers;
                        return namedSignalHandlers.TryGetValue(signal, out handlers) && handlers.Remove(handler);
                }

                /// <summary>Whether a handler is connected to the named signal.</summary>
                public bool IsConnected(string signal, EventHandler handler)
                {
                        if (string.IsNullOrEmpty(signal) || handler == null) return false;
                        System.Reflection.FieldInfo field = FindSignalField(signal);
                        if (field != null)
                        {
                                EventHandler existing = field.GetValue(this) as EventHandler;
                                if (existing == null) return false;
                                Delegate[] list = existing.GetInvocationList();
                                for (int i = 0; i < list.Length; i++) if (list[i] == (Delegate)handler) return true;
                                return false;
                        }
                        List<EventHandler> handlers;
                        return namedSignalHandlers.TryGetValue(signal, out handlers) && handlers.Contains(handler);
                }

                /// <summary>Godot has_connections(signal).</summary>
                public bool HasConnections(string signal)
                {
                        if (string.IsNullOrEmpty(signal)) return false;
                        System.Reflection.FieldInfo field = FindSignalField(signal);
                        if (field != null)
                        {
                                EventHandler existing = field.GetValue(this) as EventHandler;
                                if (existing != null && existing.GetInvocationList().Length > 0) return true;
                        }
                        List<EventHandler> handlers;
                        return namedSignalHandlers.TryGetValue(signal, out handlers) && handlers.Count > 0;
                }

                /// <summary>Names of signals with at least one connection (field-bound or registry).</summary>
                public List<string> GetConnectedSignals()
                {
                        var result = new List<string>();
                        foreach (KeyValuePair<string, List<EventHandler>> pair in namedSignalHandlers)
                        {
                                if (pair.Value.Count > 0) result.Add(pair.Key);
                        }
                        return result;
                }

                /// <summary>Canonical field name for a signal name (aliases resolved), or the signal itself when registry-backed. Used to dedupe field/record representations of one connection during serialization.</summary>
                internal string GetCanonicalSignalName(string signal)
                {
                        System.Reflection.FieldInfo field = FindSignalField(signal);
                        return field != null ? field.Name : signal;
                }

                private static string FieldNameToSnake(string fieldName)
                {
                        var builder = new System.Text.StringBuilder();
                        for (int i = 0; i < fieldName.Length; i++)
                        {
                                char c = fieldName[i];
                                if (char.IsUpper(c))
                                {
                                        if (i > 0 && (char.IsLower(fieldName[i - 1]) || char.IsDigit(fieldName[i - 1]))) builder.Append('_');
                                        builder.Append(char.ToLowerInvariant(c));
                                }
                                else builder.Append(c);
                        }
                        return builder.ToString();
                }

                private readonly List<GLSceneConnectionRecord> sceneConnectionRecords = new List<GLSceneConnectionRecord>();

                /// <summary>Records a GLScene-wired connection (called by GLScene.WireConnection) so Save can serialize it back to a <c>&lt;Connection&gt;</c> element.</summary>
                internal void RecordSceneConnection(string signal, object target, string method, string binds = null)
                {
                        sceneConnectionRecords.Add(new GLSceneConnectionRecord { Signal = signal, Target = target, Method = method, Binds = binds });
                }

                internal List<GLSceneConnectionRecord> GetSceneConnectionRecords() => new List<GLSceneConnectionRecord>(sceneConnectionRecords);

                /// <summary>Every live connection on this control (EventHandler-field signals under their snake_case names, plus the named registry), for GLScene serialization/duplication.</summary>
                internal List<GLSignalConnectionInfo> GetAllSignalConnections()
                {
                        var result = new List<GLSignalConnectionInfo>();
                        foreach (System.Reflection.FieldInfo field in GetType().GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
                        {
                                if (field.FieldType != typeof(EventHandler)) continue;
                                EventHandler existing = field.GetValue(this) as EventHandler;
                                if (existing == null) continue;
                                string signal = FieldNameToSnake(field.Name);
                                foreach (Delegate handler in existing.GetInvocationList())
                                {
                                        result.Add(new GLSignalConnectionInfo { Signal = signal, Handler = (EventHandler)handler });
                                }
                        }
                        foreach (KeyValuePair<string, List<EventHandler>> pair in namedSignalHandlers)
                        {
                                foreach (EventHandler handler in pair.Value)
                                {
                                        result.Add(new GLSignalConnectionInfo { Signal = pair.Key, Handler = handler });
                                }
                        }
                        return result;
                }

                /// <summary>Godot emit_signal(signal): fires the signal's field handlers and any registry handlers.</summary>
                public void EmitSignal(string signal)
                {
                        if (string.IsNullOrEmpty(signal)) return;
                        System.Reflection.FieldInfo field = FindSignalField(signal);
                        if (field != null)
                        {
                                EventHandler existing = field.GetValue(this) as EventHandler;
                                if (existing != null) existing.Invoke(this, EventArgs.Empty);
                        }
                        List<EventHandler> handlers;
                        if (namedSignalHandlers.TryGetValue(signal, out handlers))
                        {
                                foreach (EventHandler handler in handlers.ToArray()) handler.Invoke(this, EventArgs.Empty);
                        }
                }

                protected GLControl(BaseRenderer renderer)
                {
                        Renderer = renderer;
                        Name = GetType().Name;
                }

                /// <summary>Draws the control</summary>
                public abstract void Draw();

                /// <summary>Passes a keyboard key down event to the control</summary>
                public virtual void KeyDown(OpenBveApi.Input.Key key)
                {
                }

                /// <summary>Passes a mouse move event to the control</summary>
                /// <param name="x">The absolute screen X co-ordinate</param>
                /// <param name="y">The absolute screen Y co-ordinate</param>
                public virtual void MouseMove(int x, int y)
                {
                        if (IsVisible && Enabled && MouseFilter != GLMouseFilter.Ignore)
                        {
                                SetMouseInside(HitTest(x, y));
                        }
                }

                /// <summary>Passes a mouse down event to the control</summary>
                /// <param name="x">The absolute screen X co-ordinate</param>
                /// <param name="y">The absolute screen Y co-ordinate</param>
                public virtual void MouseDown(int x, int y)
                {
                        MouseMove(x, y);
                }

                /// <summary>Passes a mouse up event to the control</summary>
                /// <param name="x">The absolute screen X co-ordinate</param>
                /// <param name="y">The absolute screen Y co-ordinate</param>
                public virtual void MouseUp(int x, int y)
                {
                        IsPressed = false;
                }

                /// <summary>
                /// Clears press and drag state when the mouse-up was missed, e.g. because the
                /// button was released outside the window. Containers call this on every move.
                /// </summary>
                public virtual void SyncPointer()
                {
                        // Silk hosts report button state via SilkInputState (OpenTK's global
                        // Mouse.GetState sees nothing on a Silk-owned window); OpenTK hosts
                        // never report and keep the poll below.
                        bool leftDown = SilkNet.SilkInputState.IsLeftButtonPressed();
                        if (IsPressed && !leftDown)
                        {
                                IsPressed = false;
                        }
                }

                /// <summary>
                /// True while this control is dragging something and must keep receiving mouse
                /// events even when the pointer leaves its bounds. Containers aggregate this
                /// from their children so hosts can route input to the right control.
                /// </summary>
                public virtual bool IsPointerCaptured => false;

                /// <summary>Whether this control consumes mouse wheel events when hovered.</summary>
                public virtual bool HandlesMouseWheel => false;

                /// <summary>Passes a mouse wheel event to the control</summary>
                /// <param name="delta">The scroll wheel delta</param>
                public virtual void MouseWheel(int delta)
                {

                }

                /// <summary>Tests whether a given screen point lies within this control's interactive bounds (input coordinates are global, so the test runs against GlobalLocation).</summary>
                public virtual bool HitTest(int x, int y)
                {
                        return IsVisible && Enabled && GetMouseFilterWithOverride() != GLMouseFilter.Ignore &&
                               x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y;
                }

                /// <summary>Clears transient hover (CurrentlySelected) state from this control</summary>
                public virtual void ClearHover()
                {
                        CurrentlySelected = false;
                        if (mouseInside) SetMouseInside(false);
                }

                /// <summary>Runs a layout pass for this control (and any children). The base implementation clears the layout-dirty flag; overrides that sort children should call it (or ClearLayoutDirty()) when done.</summary>
                public virtual void PerformLayout()
                {
                        if (IsLayoutSuspended) return;
                        EvaluateVariableReferences();
                        ClearLayoutDirty();
                }

                /// <summary>Invoked when this control is activated via keyboard navigation</summary>
                public virtual void OnActivate()
                {
                }

                /// <summary>Draws a rectangular outline with the given thickness.</summary>
                protected void DrawOutline(Vector2 location, Vector2 size, float thickness, Color128 color)
                {
                        if (thickness <= 0f) return;
                        Renderer.Rectangle.Draw(null, location, new Vector2(size.X, thickness), color);
                        Renderer.Rectangle.Draw(null, new Vector2(location.X, location.Y + size.Y - thickness), new Vector2(size.X, thickness), color);
                        Renderer.Rectangle.Draw(null, location, new Vector2(thickness, size.Y), color);
                        Renderer.Rectangle.Draw(null, new Vector2(location.X + size.X - thickness, location.Y), new Vector2(thickness, size.Y), color);
                }

                /// <summary>Draws a highlight ring around the control when it holds keyboard focus</summary>
                protected void DrawFocusRing()
                {
                        if (KeyboardFocused)
                                DrawOutline(GlobalLocation, Size, 2f, StyleColor(GLStyleKey.Focus, () => GLTheme.FocusRing));
                }

                /// <summary>Invoked when this control is adjusted via the keyboard; direction is -1 (decrease) or +1 (increase)</summary>
                /// <returns>True if the control handled the adjustment</returns>
                public virtual bool OnAdjust(int direction)
                {
                        return false;
                }
        }
}

