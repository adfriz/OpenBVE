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

        /// <summary>Shared clamp and notify logic for Range-style GLUI widgets.</summary>
        internal static class GLRange
        {
                internal static bool TrySet(ref double current, double next, double minimum, double maximum,
                        EventHandler changed, object sender)
                {
                        double clamped = OpenTK.MathHelper.Clamp(next, minimum, maximum);
                        if (System.Math.Abs(clamped - current) < 0.000001) return false;
                        current = clamped;
                        changed?.Invoke(sender, EventArgs.Empty);
                        return true;
                }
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
                                if (location == value) return;
                                location = value;
                                SyncOffsetsFromRect();
                                MarkLayoutDirty();
                        }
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
                                if (size == value) return;
                                size = value;
                                SyncOffsetsFromRect();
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

                /// <summary>Marks this control and every ancestor layout-dirty, so the next sort re-runs (Godot propagates minimum-size changes up the container chain).</summary>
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
                /// <summary>Whether this control can be reached by keyboard focus navigation.</summary>
                public virtual bool CanFocus => Enabled && IsVisible && FocusMode == GLFocusMode.All;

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
                        bool sizeChanged = size != newSize;
                        location = newLocation;
                        size = newSize;
                        if (sizeChanged) Resized?.Invoke(this, EventArgs.Empty);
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

                protected GLControl(BaseRenderer renderer)
                {
                        Renderer = renderer;
                        Name = GetType().Name;
                }

                /// <summary>Draws the control</summary>
                public abstract void Draw();

                /// <summary>Passes a keyboard key down event to the control</summary>
                public virtual void KeyDown(OpenTK.Input.Key key)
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
                        if (IsPressed && !OpenTK.Input.Mouse.GetState().IsButtonDown(OpenTK.Input.MouseButton.Left))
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
                        return IsVisible && Enabled && MouseFilter != GLMouseFilter.Ignore &&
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
