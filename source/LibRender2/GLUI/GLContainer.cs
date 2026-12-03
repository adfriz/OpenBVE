using System.Collections.Generic;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
        public abstract class GLContainer : GLControl
        {
                public readonly List<GLControl> Children = new List<GLControl>();

                protected GLContainer(BaseRenderer renderer) : base(renderer)
                {
                }

                /// <summary>Adds a child and returns it, so a UI tree can be built in one expression.</summary>
                public T Add<T>(T child) where T : GLControl
                {
                        if (child == null) throw new System.ArgumentNullException(nameof(child));
                        child.Parent = this;
                        Children.Add(child);
                        return child;
                }

                /// <summary>Godot-style alias for <see cref="Add{T}"/>.</summary>
                public T AddChild<T>(T child) where T : GLControl
                {
                        return Add(child);
                }

                /// <summary>Adds several children and returns this container for chaining.</summary>
                public GLContainer AddRange(params GLControl[] children)
                {
                        if (children == null) return this;
                        for (int i = 0; i < children.Length; i++) Add(children[i]);
                        return this;
                }

                /// <summary>Removes a child from this container.</summary>
                public bool Remove(GLControl child)
                {
                        if (child == null || !Children.Remove(child)) return false;
                        if (ReferenceEquals(child.Parent, this)) child.Parent = null;
                        return true;
                }

                private void BindChildren()
                {
                        for (int i = 0; i < Children.Count; i++)
                        {
                                GLControl child = Children[i];
                                if (child == null) continue;
                                if (!ReferenceEquals(child.Parent, this)) child.Parent = this;
                                GLContainer childContainer = child as GLContainer;
                                if (childContainer != null) childContainer.BindChildren();
                        }
                }

                /// <summary>Finds a named child, optionally searching the whole subtree.</summary>
                public GLControl FindChild(string name, bool recursive = true)
                {
                        if (string.IsNullOrEmpty(name)) return null;
                        BindChildren();
                        for (int i = 0; i < Children.Count; i++)
                        {
                                GLControl child = Children[i];
                                if (child != null && child.Name == name) return child;
                        }
                        if (!recursive) return null;
                        for (int i = 0; i < Children.Count; i++)
                        {
                                GLContainer childContainer = Children[i] as GLContainer;
                                if (childContainer == null) continue;
                                GLControl found = childContainer.FindChild(name, true);
                                if (found != null) return found;
                        }
                        return null;
                }

                /// <summary>Finds a named child of the given type.</summary>
                public T FindChild<T>(string name, bool recursive = true) where T : GLControl
                {
                        return FindChild(name, recursive) as T;
                }

                /// <summary>Try to find a named child of the given type.</summary>
                public bool TryFindChild<T>(string name, out T child, bool recursive = true) where T : GLControl
                {
                        child = FindChild<T>(name, recursive);
                        return child != null;
                }

                /// <summary>
                /// Applies a computed rect to a child, mirroring Godot's Container.fit_child_in_rect.
                /// Intended for custom container implementations.
                /// </summary>
                protected void FitChild(GLControl child, Vector2 location, Vector2 size)
                {
                        if (child == null) return;
                        child.Location = location;
                        child.Size = size;
                        child.PerformLayout();
                }

                private void CollectFocusable(List<GLControl> result)
                {
                        if (CanFocus) result.Add(this);
                        for (int i = 0; i < Children.Count; i++)
                        {
                                GLControl child = Children[i];
                                if (child == null || !child.IsVisible || !child.Enabled) continue;
                                GLContainer childContainer = child as GLContainer;
                                if (childContainer != null) childContainer.CollectFocusable(result);
                                else if (child.CanFocus) result.Add(child);
                        }
                }

                /// <summary>All focusable controls in this subtree, in visual order.</summary>
                public List<GLControl> FocusableControls()
                {
                        var result = new List<GLControl>();
                        CollectFocusable(result);
                        return result;
                }

                /// <summary>Finds the next focusable control after <paramref name="current"/>, wrapping at the end.</summary>
                public GLControl FindNextFocus(GLControl current = null)
                {
                        List<GLControl> focusable = FocusableControls();
                        if (focusable.Count == 0) return null;
                        int index = current == null ? -1 : focusable.IndexOf(current);
                        return focusable[(index + 1) % focusable.Count];
                }

                /// <summary>Finds the previous focusable control before <paramref name="current"/>, wrapping at the start.</summary>
                public GLControl FindPreviousFocus(GLControl current = null)
                {
                        List<GLControl> focusable = FocusableControls();
                        if (focusable.Count == 0) return null;
                        int index = current == null ? 0 : focusable.IndexOf(current);
                        if (index < 0) return focusable[focusable.Count - 1];
                        return focusable[(index - 1 + focusable.Count) % focusable.Count];
                }

                /// <summary>Moves keyboard focus to the next focusable control in this subtree.</summary>
                public GLControl MoveFocusNext()
                {
                        GLControl next = FindNextFocus(GLControl.FocusedControl);
                        if (next != null) next.GrabFocus();
                        return next;
                }

                /// <summary>Moves keyboard focus to the previous focusable control in this subtree.</summary>
                public GLControl MoveFocusPrevious()
                {
                        GLControl previous = FindPreviousFocus(GLControl.FocusedControl);
                        if (previous != null) previous.GrabFocus();
                        return previous;
                }

                /// <summary>Registers this container as the root used by static focus navigation.</summary>
                public GLContainer UseAsFocusRoot()
                {
                        GLControl.FocusRoot = this;
                        return this;
                }

                /// <summary>Whether this container should clip child rendering to its own bounds</summary>
                public bool ClipChildren = false;

                /// <summary>The last absolute screen position the pointer was seen at, used for wheel routing</summary>
                protected int LastPointerX = -1;
                protected int LastPointerY = -1;

                public override void Draw()
                {
                        if (!IsVisible) return;
                        BindChildren();
                        PerformLayout();
                        for (int i = 0; i < Children.Count; i++)
                        {
                                if (!Children[i].IsVisible) continue;
                                if (Children[i].ClipToParent && ClipChildren)
                                {
                                        // Skip drawing children which lie entirely outside this container's bounds
                                        if (Children[i].Location.X + Children[i].Size.X < Location.X ||
                                            Children[i].Location.X > Location.X + Size.X ||
                                            Children[i].Location.Y + Children[i].Size.Y < Location.Y ||
                                            Children[i].Location.Y > Location.Y + Size.Y)
                                        {
                                                continue;
                                        }
                                }
                                Children[i].Draw();
                        }
                }

                /// <summary>Runs a layout pass for this container and recursively for its children</summary>
                public override void PerformLayout()
                {
                        BindChildren();
                        for (int i = 0; i < Children.Count; i++)
                        {
                                if (!Children[i].IsVisible) continue;
                                if (Children[i].UseAnchors) Children[i].ApplyAnchors(Location, Size);
                                Children[i].PerformLayout();
                        }
                }

                /// <summary>Tests whether the given point lies within this container or any of its visible children</summary>
                public override bool HitTest(int x, int y)
                {
                        if (!IsVisible || !Enabled || MouseFilter == GLMouseFilter.Ignore) return false;
                        if (MouseFilter == GLMouseFilter.Stop &&
                            x >= Location.X && x <= Location.X + Size.X && y >= Location.Y && y <= Location.Y + Size.Y) return true;
                        for (int i = 0; i < Children.Count; i++)
                        {
                                if (Children[i].HitTest(x, y)) return true;
                        }
                        return false;
                }

                /// <summary>True when this container or any visible child is capturing a drag.</summary>
                public override bool IsPointerCaptured
                {
                        get
                        {
                                if (base.IsPointerCaptured) return true;
                                for (int i = 0; i < Children.Count; i++)
                                {
                                        if (Children[i].IsVisible && Children[i].IsPointerCaptured) return true;
                                }
                                return false;
                        }
                }

                /// <summary>Clears transient hover state from this container and its children</summary>
                public override void ClearHover()
                {
                        base.ClearHover();
                        for (int i = 0; i < Children.Count; i++)
                        {
                                Children[i].ClearHover();
                        }
                }

                /// <summary>Synchronises press and drag state for this container and its children.</summary>
                public override void SyncPointer()
                {
                        base.SyncPointer();
                        for (int i = 0; i < Children.Count; i++)
                        {
                                if (Children[i].IsVisible) Children[i].SyncPointer();
                        }
                }

                public override void MouseMove(int x, int y)
                {
                        SyncPointer();
                        if (!IsVisible || !Enabled) return;
                        LastPointerX = x;
                        LastPointerY = y;
                        if (MouseFilter != GLMouseFilter.Ignore) CurrentlySelected = true;
                        for (int i = 0; i < Children.Count; i++)
                        {
                                GLControl child = Children[i];
                                if (!child.IsVisible) continue;
                                // A control being dragged (e.g. a slider) keeps receiving moves even if the pointer leaves it
                                if (child.HitTest(x, y) || child.IsPressed || child.IsPointerCaptured)
                                {
                                        child.MouseMove(x, y);
                                }
                                else
                                {
                                        child.ClearHover();
                                }
                        }
                }

                public override void MouseDown(int x, int y)
                {
                        if (!IsVisible || !Enabled) return;
                        LastPointerX = x;
                        LastPointerY = y;
                        // An expanded dropdown captures input so clicks land on its overlay, not controls underneath
                        if (GLDropdown.ActiveDropdown != null)
                        {
                                GLDropdown dropdown = GLDropdown.ActiveDropdown;
                                if (dropdown.HitTest(x, y))
                                {
                                        dropdown.MouseDown(x, y);
                                        return;
                                }
                                // Clicking outside an expanded dropdown closes it
                                dropdown.Expanded = false;
                                GLDropdown.ActiveDropdown = null;
                        }
                        // Same capture for an expanded color picker popup
                        if (GLColorPicker.ActivePicker != null)
                        {
                                GLColorPicker picker = GLColorPicker.ActivePicker;
                                if (picker.HitTest(x, y))
                                {
                                        picker.MouseDown(x, y);
                                        return;
                                }
                                // Clicking outside an expanded picker closes it
                                picker.Expanded = false;
                                GLColorPicker.ActivePicker = null;
                        }
                        // Topmost child (last added) wins
                        for (int i = Children.Count - 1; i >= 0; i--)
                        {
                                GLControl child = Children[i];
                                if (!child.IsVisible) continue;
                                if (child.HitTest(x, y))
                                {
                                        child.MouseDown(x, y);
                                        return;
                                }
                        }
                }

                public override void MouseUp(int x, int y)
                {
                        if (!IsVisible || !Enabled) return;
                        LastPointerX = x;
                        LastPointerY = y;
                        for (int i = 0; i < Children.Count; i++)
                        {
                                GLControl child = Children[i];
                                if (child.IsVisible && (child.HitTest(x, y) || child.IsPressed || child.IsPointerCaptured))
                                {
                                        child.MouseUp(x, y);
                                }
                        }
                }

                public override void MouseWheel(int delta)
                {
                        if (!IsVisible || !Enabled) return;
                        if (LastPointerX < 0)
                        {
                                return;
                        }
                        for (int i = Children.Count - 1; i >= 0; i--)
                        {
                                GLControl child = Children[i];
                                if (child.IsVisible && child.HitTest(LastPointerX, LastPointerY))
                                {
                                        child.MouseWheel(delta);
                                        return;
                                }
                        }
                }
        }
}
