using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
        public abstract class GLContainer : GLControl
        {
                public readonly List<GLControl> Children = new List<GLControl>();

                /// <summary>
                /// True from the press that hit an open dropdown or color-picker popup until its
                /// release. The whole click then belongs to the popup layer, so the control that
                /// the popup was covering cannot also react to it.
                /// </summary>
                private bool popupOwnsPointer;

                /// <summary>Whether this container owns its children's rects during its sort (Godot Container vs plain Control parent). Sorting-container children report LayoutMode.Container and ignore anchors.</summary>
                public virtual bool IsSortingContainer => false;

                /// <summary>All descendants (and self) in the named group, depth-first (Godot SceneTree.get_nodes_in_group, rooted at this subtree).</summary>
                public List<GLControl> GetNodesInGroup(string group)
                {
                        var result = new List<GLControl>();
                        CollectGroup(group, result);
                        return result;
                }

                private void CollectGroup(string group, List<GLControl> result)
                {
                        if (IsInGroup(group)) result.Add(this);
                        for (int i = 0; i < Children.Count; i++)
                        {
                                GLControl child = Children[i];
                                if (child == null) continue;
                                GLContainer childContainer = child as GLContainer;
                                if (childContainer != null) childContainer.CollectGroup(group, result);
                                else if (child.IsInGroup(group)) result.Add(child);
                        }
                }

                protected GLContainer(BaseRenderer renderer) : base(renderer)
                {
                }

                /// <summary>Adds a child and returns it, so a UI tree can be built in one expression. A child that already belongs to another container is reparented; adding the same child twice is a no-op.</summary>
                public T Add<T>(T child) where T : GLControl
                {
                        if (child == null) throw new System.ArgumentNullException(nameof(child));
                        if (Children.Contains(child))
                        {
                                child.Parent = this;
                                return child;
                        }
                        if (child.Parent != null && !ReferenceEquals(child.Parent, this))
                        {
                                GLContainer oldParent = child.Parent as GLContainer;
                                if (oldParent != null) oldParent.Remove(child);
                        }
                        child.Parent = this;
                        child.SyncOffsetsFromParent();
                        Children.Add(child);
                        // Godot: a node added under an in-tree parent enters the tree immediately.
                        if (IsInsideTree) child.EnterTree();
                        QueueSort();
                        return child;
                }

                /// <summary>Godot-style alias for <see cref="Add{T}"/>.</summary>
                public T AddChild<T>(T child) where T : GLControl
                {
                        return Add(child);
                }

                /// <summary>Removes a child and re-sorts (Godot remove_child()).</summary>
                public void RemoveChild(GLControl child) => Remove(child);

                /// <summary>Number of direct children (Godot get_child_count()).</summary>
                public int GetChildCount() => Children.Count;

                /// <summary>Direct child at index (Godot get_child()).</summary>
                public GLControl GetChild(int index) => Children[index];

                /// <summary>Copy of the direct child list (Godot get_children()).</summary>
                public List<GLControl> GetChildren() => new List<GLControl>(Children);

                /// <summary>Whether the control is a direct child of this container.</summary>
                public bool HasChild(GLControl child) => child != null && Children.Contains(child);

                /// <summary>Moves a direct child to a new index and re-sorts (Godot move_child()).</summary>
                public void MoveChild(GLControl child, int toIndex)
                {
                        if (child == null || !Children.Contains(child)) return;
                        if (toIndex < 0) toIndex = 0;
                        if (toIndex >= Children.Count) toIndex = Children.Count - 1;
                        Children.Remove(child);
                        Children.Insert(toIndex, child);
                        QueueSort();
                }

                /// <summary>
                /// Requests a re-sort of this container and all ancestors on the next layout pass
                /// (Godot queue_sort() / NOTIFICATION_SORT_CHILDREN). GLUI sorting is pull-based:
                /// hosts call PerformLayout during draw/input, so the sort happens at the next pass.
                /// </summary>
                public void QueueSort() => MarkLayoutDirty();

                /// <summary>Adds several children and returns this container for chaining.</summary>
                public GLContainer AddRange(params GLControl[] children)
                {
                        if (children == null) return this;
                        for (int i = 0; i < children.Length; i++) Add(children[i]);
                        return this;
                }

                /// <summary>Removes a child from this container. If the focused control was inside the removed subtree, focus is released (Godot behaviour).</summary>
                public bool Remove(GLControl child)
                {
                        if (child == null || !Children.Remove(child)) return false;
                        GLControl focused = GLControl.FocusedControl;
                        if (focused != null)
                        {
                                for (GLControl current = focused; current != null; current = current.Parent)
                                {
                                        if (ReferenceEquals(current, child))
                                        {
                                                focused.ReleaseFocus();
                                                break;
                                        }
                                }
                        }
                        // Godot: a node removed from the tree exits it (before detaching).
                        if (child.IsInsideTree) child.ExitTree();
                        if (ReferenceEquals(child.Parent, this)) child.Parent = null;
                        QueueSort();
                        return true;
                }

                /// <summary>Assigns Parent (and syncs anchor offsets) for children added via the raw Children list, recursing into child containers. Sorts call this first so LocalLocation assignments resolve against the right parent.</summary>
                protected bool BindChildren()
                {
                        bool boundAny = false;
                        for (int i = 0; i < Children.Count; i++)
                        {
                                GLControl child = Children[i];
                                if (child == null) continue;
                                if (!ReferenceEquals(child.Parent, this))
                                {
                                        boundAny = true;
                                        child.Parent = this;
                                        child.SyncOffsetsFromParent();
                                }
                                GLContainer childContainer = child as GLContainer;
                                if (childContainer != null && childContainer.BindChildren()) boundAny = true;
                        }
                        return boundAny;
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
                /// Applies a computed rect to a child, mirroring Godot's Container.fit_child_in_rect:
                /// the rect is in this container's local space. Intended for custom container sorts.
                /// </summary>
                protected void FitChild(GLControl child, Vector2 location, Vector2 size)
                {
                        if (child == null) return;
                        child.LocalLocation = location;
                        child.Size = size;
                        child.PerformLayout();
                }

                /// <summary>Godot fit_child_in_rect(): assigns a container-local rect to a child during a custom container sort.</summary>
                public void FitChildInRect(GLControl child, Vector2 location, Vector2 size) => FitChild(child, location, size);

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
                        // Hosts never call EnterTree() by hand: a root container enters the tree
                        // (firing _enter_tree/_ready bottom-up) on its first draw, like a Godot
                        // viewport entering the scene root. Children added later under an
                        // in-tree parent enter immediately via Add.
                        if (!IsInsideTree && Parent == null) EnterTree();
                        // Sort only when dirty or children were just bound: ancestor sorts already recursed into this subtree this frame, and re-sorting at every Draw level multiplied frame cost by tree depth (visible as lag on mouse-move/resize frames).
                        bool boundAny = BindChildren();
                        if (boundAny || IsLayoutDirty) PerformLayout();
                        for (int i = 0; i < Children.Count; i++)
                        {
                                if (!Children[i].IsVisible) continue;
                                if (Children[i].ClipToParent && (ClipChildren || ClipContents))
                                {
                                        // Skip drawing children which lie entirely outside this container's bounds
                                        if (Children[i].GlobalLocation.X + Children[i].Size.X < GlobalLocation.X ||
                                            Children[i].GlobalLocation.X > GlobalLocation.X + Size.X ||
                                            Children[i].GlobalLocation.Y + Children[i].Size.Y < GlobalLocation.Y ||
                                            Children[i].GlobalLocation.Y > GlobalLocation.Y + Size.Y)
                                        {
                                                continue;
                                        }
                                }
                                DrawChildWithState(Children[i]);
                        }
                        // A drag session's preview is top-level: the root draws it last, above everything.
                        if (Parent == null && ActiveDragSession != null && ActiveDragSession.Preview != null && ActiveDragSession.Preview.IsVisible)
                        {
                                ActiveDragSession.Preview.Draw();
                        }
                }

                /// <summary>Draws a child with its CanvasItem draw state pushed onto the renderer (modulate chain + pivot/rotation/scale transform), restoring the previous state afterwards — Godot's inherited canvas modulate/transform, scoped to the subtree draw.</summary>
                private void DrawChildWithState(GLControl child)
                {
                        if (Renderer == null || Renderer.Rectangle == null)
                        {
                                child.Draw();
                                return;
                        }
                        var rect = Renderer.Rectangle;
                        Color128 savedModulate = rect.UiModulate;
                        Vector2 savedRotate = rect.UiRotate;
                        Vector2 savedPivot = rect.UiPivot;
                        Vector2 savedScale = rect.UiScale;
                        var textShader = Renderer.OpenGlString;
                        Color128 savedTextModulate = textShader != null ? textShader.UiModulate : default(Color128);
                        Vector2 savedTextRotate = textShader != null ? textShader.UiRotate : default(Vector2);
                        Vector2 savedTextPivot = textShader != null ? textShader.UiPivot : default(Vector2);
                        Vector2 savedTextScale = textShader != null ? textShader.UiScale : default(Vector2);

                        Color128 modulate = child.GetEffectiveModulate();
                        Vector2 pivot = child.GetGlobalPivot();
                        float rotation = child.GetEffectiveRotation();
                        Vector2 effectiveScale = child.GetEffectiveScale();
                        rect.UiModulate = modulate;
                        rect.SetUiTransform(pivot, rotation, effectiveScale);
                        if (textShader != null)
                        {
                                textShader.UiModulate = modulate;
                                textShader.SetUiTransform(pivot, rotation, effectiveScale);
                        }
                        try
                        {
                                child.Draw();
                        }
                        finally
                        {
                                rect.UiModulate = savedModulate;
                                rect.UiRotate = savedRotate;
                                rect.UiPivot = savedPivot;
                                rect.UiScale = savedScale;
                                if (textShader != null)
                                {
                                        textShader.UiModulate = savedTextModulate;
                                        textShader.UiRotate = savedTextRotate;
                                        textShader.UiPivot = savedTextPivot;
                                        textShader.UiScale = savedTextScale;
                                }
                        }
                }

                // --- Godot-style drag session (root container owns pointer routing) ---

                /// <summary>The active drag session, if any (exactly one at a time, like Godot's viewport drag state).</summary>
                public static GLDragSession ActiveDragSession { get; private set; }
                private GLControl dragPressTarget;
                private Vector2 dragPressPoint;
                private const float DragThresholdPixels = 4f;

                /// <summary>Cancels the active drag session (no drop): hides the preview, fires DragEnded on the source. Hosts call this on Escape.</summary>
                public void CancelDrag()
                {
                        dragPressTarget = null;
                        if (ActiveDragSession != null) EndDragSession(false);
                }

                private static Vector2 LocalPoint(GLControl control, int x, int y)
                {
                        return new Vector2(x - control.GlobalLocation.X, y - control.GlobalLocation.Y);
                }

                /// <summary>Topmost visible control at a global point (deepest child wins, then self), optionally excluding a subtree. Used for drag source/drop-target resolution.</summary>
                public GLControl FindControlAt(int x, int y)
                {
                        return FindControlAt(x, y, null);
                }

                private GLControl FindControlAt(int x, int y, GLControl exclude)
                {
                        for (int i = Children.Count - 1; i >= 0; i--)
                        {
                                GLControl child = Children[i];
                                if (child == null || !child.IsVisible || ReferenceEquals(child, exclude)) continue;
                                if (!child.HitTest(x, y)) continue;
                                GLContainer childContainer = child as GLContainer;
                                if (childContainer != null)
                                {
                                        GLControl found = childContainer.FindControlAt(x, y, exclude);
                                        if (found != null) return found;
                                }
                                return child;
                        }
                        if (!ReferenceEquals(this, exclude) && HitTest(x, y)) return this;
                        return null;
                }

                private bool TryBeginDrag(int x, int y)
                {
                        GLControl source = dragPressTarget;
                        if (source == null) return false;
                        object data = source.GetDragData(LocalPoint(source, x, y));
                        if (data == null)
                        {
                                dragPressTarget = null;
                                return false;
                        }
                        source.ForceDrag(data);
                        GLControl preview = source.ConsumeDragPreview();
                        var session = new GLDragSession
                        {
                                Source = source,
                                Data = data,
                                Preview = preview,
                                Pointer = new Vector2(x, y)
                        };
                        ActiveDragSession = session;
                        if (preview != null)
                        {
                                preview.IsVisible = true;
                                preview.GlobalPosition = new Vector2(x, y);
                        }
                        UpdateDragSession(x, y);
                        source.DragStarted?.Invoke(source, System.EventArgs.Empty);
                        return true;
                }

                private void UpdateDragSession(int x, int y)
                {
                        GLDragSession session = ActiveDragSession;
                        if (session == null) return;
                        session.Pointer = new Vector2(x, y);
                        if (session.Preview != null) session.Preview.GlobalPosition = new Vector2(x, y);
                        GLControl candidate = FindControlAt(x, y, session.Source);
                        session.DropTarget = candidate != null && candidate.CanDropData(LocalPoint(candidate, x, y), session.Data) ? candidate : null;
                }

                private void EndDragSession(bool successful)
                {
                        GLDragSession session = ActiveDragSession;
                        if (session == null) return;
                        ActiveDragSession = null;
                        dragPressTarget = null;
                        if (session.Preview != null) session.Preview.IsVisible = false;
                        GLControl.ActiveDragData = null;
                        session.Source?.DragEnded?.Invoke(session.Source, System.EventArgs.Empty);
                }

                /// <summary>Runs a layout pass for this container and recursively for its children. A plain container applies anchors to anchored and offset-synced children (Godot always derives a plain child's rect from anchors+offsets); sorting containers (Box, Grid, ...) override this with their own sort and must not let base apply anchors to container-managed children.</summary>
                public override void PerformLayout()
                {
                        BindChildren();
                        for (int i = 0; i < Children.Count; i++)
                        {
                                if (!Children[i].IsVisible) continue;
                                if (Children[i].UseAnchors || Children[i].HasSyncedOffsets) Children[i].ApplyAnchors(GlobalLocation, Size);
                                Children[i].PerformLayout();
                        }
                        ClearLayoutDirty();
                }

                /// <summary>Tests whether the given point lies within this container or any of its visible children</summary>
                public override bool HitTest(int x, int y)
                {
                        if (!IsVisible || !Enabled || GetMouseFilterWithOverride() == GLMouseFilter.Ignore) return false;
                        if (GetMouseFilterWithOverride() == GLMouseFilter.Stop &&
                            x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y) return true;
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

                /// <summary>True when <paramref name="candidate"/> is on the parent chain of <paramref name="node"/>.</summary>
                private static bool IsAncestorOf(GLControl candidate, GLControl node)
                {
                        for (GLControl parent = node?.Parent; parent != null; parent = parent.Parent)
                        {
                                if (parent == candidate) return true;
                        }
                        return false;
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
                        // Drag session (root only): once dragging, pointer moves feed the session
                        // (preview follows, drop target updates) instead of normal hover routing.
                        // Before a session starts, crossing the threshold asks the press target
                        // for drag data (Godot _get_drag_data timing).
                        if (Parent == null && ActiveDragSession != null)
                        {
                                UpdateDragSession(x, y);
                                return;
                        }
                        if (Parent == null && dragPressTarget != null)
                        {
                                double dx = x - dragPressPoint.X;
                                double dy = y - dragPressPoint.Y;
                                if (dx * dx + dy * dy > DragThresholdPixels * DragThresholdPixels && TryBeginDrag(x, y)) return;
                        }
                        if (MouseFilter != GLMouseFilter.Ignore)
                        {
                                CurrentlySelected = true;
                                // Maintain hover-enter state for this container and routed
                                // children (their MouseMove overrides may not call base).
                                SetMouseInside(HitTest(x, y));
                        }
                        // An open popup owns the pointer: it is the only control under the cursor
                        // that may hover, and everything it covers is cleared. Without this the
                        // control behind the list highlighted while the cursor was on an item.
                        GLControl popup = null;
                        if (GLDropdown.ActiveDropdown != null && GLDropdown.ActiveDropdown.Expanded)
                        {
                                popup = GLDropdown.ActiveDropdown;
                        }
                        else if (GLColorPicker.ActivePicker != null && GLColorPicker.ActivePicker.Expanded)
                        {
                                popup = GLColorPicker.ActivePicker;
                        }
                        if (popup != null && popup.IsVisible && popup.HitTest(x, y))
                        {
                                popup.MouseMove(x, y);
                                for (int i = 0; i < Children.Count; i++)
                                {
                                        GLControl child = Children[i];
                                        if (child.IsVisible && !IsAncestorOf(child, popup))
                                        {
                                                child.ClearHover();
                                        }
                                }
                                return;
                        }
                        for (int i = 0; i < Children.Count; i++)
                        {
                                GLControl child = Children[i];
                                if (!child.IsVisible) continue;
                                // A control being dragged (e.g. a slider) keeps receiving moves even if the pointer leaves it
                                if (child.HitTest(x, y) || child.IsPressed || child.IsPointerCaptured)
                                {
                                        child.SetMouseInside(child.HitTest(x, y));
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
                        // An open popup owns the pointer for the whole click. A press on the popup is
                        // forwarded to it; a press anywhere else dismisses it and is consumed. Falling
                        // through to the child list here was what let a covered control fire as well.
                        if (GLDropdown.ActiveDropdown != null)
                        {
                                GLDropdown dropdown = GLDropdown.ActiveDropdown;
                                if (dropdown.IsVisible && dropdown.Expanded)
                                {
                                        popupOwnsPointer = true;
                                        if (dropdown.HitTest(x, y))
                                        {
                                                dropdown.MouseDown(x, y);
                                        }
                                        else
                                        {
                                                dropdown.Expanded = false;
                                                GLDropdown.ActiveDropdown = null;
                                        }
                                        return;
                                }
                                // A stale registration (panel rebuilt, control gone) must not swallow
                                // clicks meant for the visible tree.
                                dropdown.Expanded = false;
                                GLDropdown.ActiveDropdown = null;
                        }
                        // Same capture for an expanded color picker popup
                        if (GLColorPicker.ActivePicker != null)
                        {
                                GLColorPicker picker = GLColorPicker.ActivePicker;
                                if (picker.IsVisible && picker.Expanded)
                                {
                                        popupOwnsPointer = true;
                                        if (picker.HitTest(x, y))
                                        {
                                                picker.MouseDown(x, y);
                                        }
                                        else
                                        {
                                                picker.Expanded = false;
                                                GLColorPicker.ActivePicker = null;
                                        }
                                        return;
                                }
                                picker.Expanded = false;
                                GLColorPicker.ActivePicker = null;
                        }
                        popupOwnsPointer = false;
                        // Remember the press target for a possible drag (root only; the session
                        // itself starts on threshold-crossing move via GetDragData).
                        if (Parent == null)
                        {
                                dragPressTarget = FindControlAt(x, y, null);
                                dragPressPoint = new Vector2(x, y);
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
                        // Drag session (root only): release resolves the drop on the current
                        // target (if any) and ends the session; the release is consumed.
                        if (Parent == null && ActiveDragSession != null)
                        {
                                GLDragSession session = ActiveDragSession;
                                bool dropped = false;
                                if (session.DropTarget != null)
                                {
                                        dropped = session.DropTarget.DragDrop(LocalPoint(session.DropTarget, x, y), session.Data);
                                }
                                EndDragSession(dropped);
                                return;
                        }
                        if (Parent == null) dragPressTarget = null;
                        // The release belongs to the popup layer that claimed the press, even when the
                        // press already dismissed the popup. Swallowing it is what stops the control
                        // under the list from flipping when an item is picked.
                        if (popupOwnsPointer)
                        {
                                popupOwnsPointer = false;
                                return;
                        }
                        // A control that is dragging or still pressed keeps the release even when the
                        // pointer has left its bounds.
                        for (int i = 0; i < Children.Count; i++)
                        {
                                GLControl child = Children[i];
                                if (child.IsVisible && (child.IsPressed || child.IsPointerCaptured))
                                {
                                        child.MouseUp(x, y);
                                        return;
                                }
                        }
                        // Otherwise only the topmost control under the pointer, so two overlapping
                        // controls cannot both react to one click.
                        for (int i = Children.Count - 1; i >= 0; i--)
                        {
                                GLControl child = Children[i];
                                if (child.IsVisible && child.HitTest(x, y))
                                {
                                        child.MouseUp(x, y);
                                        return;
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
