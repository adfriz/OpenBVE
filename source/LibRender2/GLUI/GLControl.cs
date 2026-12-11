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
                /// <summary>The stored location for the control</summary>
                public Vector2 Location;
                /// <summary>The stored size for the control</summary>
                public Vector2 Size;
                /// <summary>Minimum size. Box containers use this as the base for Expand children,
                /// so repeated layout passes do not accumulate extra space.</summary>
                public Vector2 MinSize;
                /// <summary>Size flag used when this control is a child of a box container (main or cross axis).</summary>
                public GLSizeFlag SizeFlagHorizontal = GLSizeFlag.None;
                public GLSizeFlag SizeFlagVertical = GLSizeFlag.None;
                /// <summary>Share of extra space this control takes when several siblings expand.</summary>
                public float StretchRatio = 1f;
                /// <summary>Sets the box-container size flags in one call.</summary>
                public GLControl SetSizeFlags(GLSizeFlag horizontal, GLSizeFlag vertical)
                {
                        SizeFlagHorizontal = horizontal;
                        SizeFlagVertical = vertical;
                        return this;
                }
                /// <summary>The width this control needs to display its content without clipping</summary>
                public virtual float DesiredWidth => (float)Size.X;
                /// <summary>The height this control needs to display its content without clipping</summary>
                public virtual float DesiredHeight => (float)Size.Y;
                /// <summary>Whether the control is currently selected by the mouse</summary>
                public bool CurrentlySelected;
                /// <summary>The event handler for the OnClick event</summary>
                public EventHandler OnClick;
                /// <summary>Whether the control is currently visible</summary>
                public bool IsVisible;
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
                /// <summary>Moves focus to the next control in <see cref="FocusRoot"/>.</summary>
                public static GLControl FocusNext() => FocusRoot == null ? null : FocusRoot.MoveFocusNext();
                /// <summary>Moves focus to the previous control in <see cref="FocusRoot"/>.</summary>
                public static GLControl FocusPrevious() => FocusRoot == null ? null : FocusRoot.MoveFocusPrevious();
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
                /// <summary>Makes this control the keyboard focus target.</summary>
                public GLControl GrabFocus()
                {
                        if (!CanFocus) return this;
                        FocusedControl = this;
                        return this;
                }
                /// <summary>Releases focus when this control owns it.</summary>
                public void ReleaseFocus()
                {
                        if (ReferenceEquals(FocusedControl, this)) FocusedControl = null;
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

                /// <summary>Whether the control is currently enabled for mouse and keyboard interaction</summary>
                public bool Enabled = true;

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

                /// <summary>Whether this control's layout is driven by anchors.</summary>
                public bool UseAnchors;
                public float AnchorLeft;
                public float AnchorTop;
                public float AnchorRight;
                public float AnchorBottom;
                public float OffsetLeft;
                public float OffsetTop;
                public float OffsetRight;
                public float OffsetBottom;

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
                        AnchorLeft = left;
                        AnchorTop = top;
                        AnchorRight = right;
                        AnchorBottom = bottom;
                        OffsetLeft = marginLeft;
                        OffsetTop = marginTop;
                        OffsetRight = marginRight;
                        OffsetBottom = marginBottom;
                }

                /// <summary>Recomputes location and size from the given parent bounds.</summary>
                public void ApplyAnchors(Vector2 parentLocation, Vector2 parentSize)
                {
                        if (!UseAnchors) return;
                        double left = parentLocation.X + AnchorLeft * parentSize.X + OffsetLeft;
                        double top = parentLocation.Y + AnchorTop * parentSize.Y + OffsetTop;
                        double right = parentLocation.X + AnchorRight * parentSize.X + OffsetRight;
                        double bottom = parentLocation.Y + AnchorBottom * parentSize.Y + OffsetBottom;
                        Location = new Vector2((float)left, (float)top);
                        Size = new Vector2((float)System.Math.Max(0.0, right - left), (float)System.Math.Max(0.0, bottom - top));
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

                /// <summary>Tests whether a given screen point lies within this control's interactive bounds</summary>
                public virtual bool HitTest(int x, int y)
                {
                        return IsVisible && Enabled && MouseFilter != GLMouseFilter.Ignore &&
                               x >= Location.X && x <= Location.X + Size.X && y >= Location.Y && y <= Location.Y + Size.Y;
                }

                /// <summary>Clears transient hover (CurrentlySelected) state from this control</summary>
                public virtual void ClearHover()
                {
                        CurrentlySelected = false;
                }

                /// <summary>Runs a layout pass for this control (and any children)</summary>
                public virtual void PerformLayout()
                {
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
                                DrawOutline(Location, Size, 2f, StyleColor(GLStyleKey.Focus, () => GLTheme.FocusRing));
                }

                /// <summary>Invoked when this control is adjusted via the keyboard; direction is -1 (decrease) or +1 (increase)</summary>
                /// <returns>True if the control handled the adjustment</returns>
                public virtual bool OnAdjust(int direction)
                {
                        return false;
                }
        }
}
