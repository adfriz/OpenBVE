# GLUI is a Godot-style Control tree

GLUI follows Godot 4's UI model: a tree of `Control` nodes. A node either
places its children with **anchors + offsets** (when its parent is a plain
control) or gives that job to a **Container**, which owns its children's
rects during its sort. Leaf controls only draw themselves and report a
minimum size. Composite prefabs (the launcher pages and dialogs) are plain
container compositions built in their constructors — no prefab overrides
layout to place siblings by hand.

References (Godot 4 stable docs):

- Size and anchors: <https://docs.godotengine.org/en/stable/tutorials/ui/size_and_anchors.html>
- Containers: <https://docs.godotengine.org/en/stable/tutorials/ui/gui_containers.html>
- Control API: <https://docs.godotengine.org/en/stable/classes/class_control.html>

## Core (`GLControl` / `GLContainer`)

| Godot | GLUI |
| --- | --- |
| `anchor_left/top/right/bottom` | `AnchorLeft/Top/Right/Bottom` properties |
| `offset_left/top/right/bottom` | `OffsetLeft/Top/Right/Bottom` properties |
| `set_anchor/set_offset/set_anchor_and_offset` | `SetAnchor/SetOffset/SetAnchorAndOffset` (+ `GetAnchor/GetOffset`) |
| `set_anchors_preset` | `SetAnchorsPreset(preset, keepOffsets)` |
| `set_offsets_preset(preset, resize_mode, margin)` | `SetOffsetsPreset(preset, mode, margin)` |
| `set_anchors_and_offsets_preset` | `SetAnchorsAndOffsetsPreset` (also `GLUI.Preset(...)`) |
| `LayoutPreset` (16 values, same order) | `GLLayoutPreset` (same values/order) |
| `LayoutPresetMode` (MinSize/KeepWidth/KeepHeight/KeepSize) | `GLLayoutPresetMode` (same values) |
| `grow_horizontal/vertical` (`Begin=0, End=1, Both=2`) | `GrowHorizontal/GrowVertical : GLGrowDirection` |
| `set_grow_direction_preset` | `SetGrowDirectionPreset` |
| `position` / `size` setters sync offsets | `Location/Position`, `Size`, `SetPosition/SetSize`, `Begin/End` |
| `custom_minimum_size` | `CustomMinimumSize` (legacy `MinSize` is an alias for the same storage) |
| `custom_maximum_size` | `CustomMaximumSize` (negative axis = unlimited) |
| `_get_minimum_size()` virtual | `GetMinimumSize()` virtual (leaves: text/texture metrics; containers: computed from children) |
| `_get_maximum_size()` virtual | `GetMaximumSize()` virtual |
| `get_combined_minimum_size()` | `GetCombinedMinimumSize()` = max(custom, intrinsic) |
| `get_combined_maximum_size()` | `GetCombinedMaximumSize()` |
| `get_bound_minimum_size()` | `GetBoundMinimumSize()` (combined min clamped by combined max) |
| `update_minimum_size()` | `UpdateMinimumSize()` (marks ancestors dirty; fires `MinimumSizeChanged` on self and every ancestor) |
| `reset_size()` | `ResetSize()` |
| `size_flags_horizontal/vertical` bitfield | `SizeFlagsHorizontal/Vertical : GLSizeFlags` (`Fill=1, Expand=2, ShrinkCenter=4, ShrinkEnd=8, ExpandFill=3`, `ShrinkBegin=0`) |
| `size_flags_stretch_ratio` | `StretchRatio` / `SizeFlagsStretchRatio` |
| `visible` | `Visible` / `IsVisible` (property; fires `VisibilityChanged`, re-sorts parent) |
| signals `resized`, `minimum_size_changed`, `maximum_size_changed`, `size_flags_changed`, `mouse_entered/exited`, `focus_entered/exited` | same-named `EventHandler` fields |
| `grab_focus()` / `release_focus()` / `has_focus` | `GrabFocus()/ReleaseFocus()/HasFocus` (fires focus signals, syncs `KeyboardFocused`); hiding, disabling or removing the focused control releases focus |
| `focus_next/focus_previous` paths | `FocusNextPath/FocusPreviousPath` (honoured by `FocusNext()/FocusPrevious()` and `FindNextValidFocus()/FindPrevValidFocus()`) |
| `focus_neighbor_left/top/right/bottom`, `find_valid_focus_neighbor()` | `FocusNeighborLeft/Top/Right/Bottom`, `SetFocusNeighbor/GetFocusNeighbor`, `FindValidFocusNeighbor(side)` (explicit path, else geometric nearest) |
| `mouse_filter` Stop/Pass/Ignore | `MouseFilter : GLMouseFilter` (same semantics) |
| `add_theme_color_override(name, color)` + remove/has | `AddThemeColorOverride/RemoveThemeColorOverride/HasThemeColorOverride` (backed by `GLStyle`, resolved up the ancestor chain like a Godot theme) |
| `queue_sort()` / `NOTIFICATION_SORT_CHILDREN` | `GLContainer.QueueSort()` marks the subtree layout-dirty; sorts run in `PerformLayout` |
| `fit_child_in_rect()` | `FitChildInRect()` (custom container sorts) |
| `add_child/remove_child/get_child/get_children/get_child_count/move_child` | `AddChild/RemoveChild/GetChild/GetChildren/GetChildCount/MoveChild` (+ reparenting `Add`, `HasChild`, `FindChild`, `GLUI.GetNode(path)`) |
| `get_node()` paths | `GLControl.GetNode(path)` (+ typed generic and the `GLUI.GetNode` extension): child names, `.`, `..`, and absolute `/Root/...` paths |

Rects are **absolute layout coordinates** (the host window space), where
Godot's `position` is parent-relative. Anchor math is identical (fractions
of the parent rect plus pixel offsets); only the origin convention differs,
because every GLUI container computes absolute rects for the single host
window. `GlobalPosition` therefore equals `Position`.

Layout invalidation follows Godot: changing size, visibility, minimum size,
maximum size, size flags, anchors or offsets marks the control and every
ancestor layout-dirty (`IsLayoutDirty`); containers re-sort on the next
`PerformLayout` (hosts call it during draw/input, so the launcher stays
dirty-only with no idle repaint loop).

## Containers (all override `_get_minimum_size` and sort children by flags)

| Godot | GLUI | Notes |
| --- | --- | --- |
| `HBoxContainer`/`VBoxContainer` (+`BoxContainer.alignment`) | `GLHBoxContainer`/`GLVBoxContainer`/`GLBoxContainer.Alignment` | main-axis expand by stretch ratio; expand-without-fill keeps base size aligned by shrink flags; rects clamped to combined maximum size |
| `MarginContainer` | `GLMarginContainer` | theme-constant margins are fields here; fill/shrink flags honoured per child |
| `CenterContainer` | `GLCenterContainer` | centres each child at its effective minimum, clamped by maximum |
| `GridContainer` | `GLGridContainer` | per-column/row minimums; spare width to expanding columns (else equal shares when `StretchCellWidth`) |
| `HFlowContainer`/`VFlowContainer` | `GLHFlowContainer`/`GLVFlowContainer` (`GLFlowContainer`) | wraps at the flow-axis limit |
| `PanelContainer` | `GLPanelContainer` | draws its background StyleBox itself; content fills the inset rect respecting flags/minimum |
| `AspectRatioContainer` | `GLAspectRatioContainer` | `Mode` Fill/WidthControlsHeight/HeightControlsWidth/Cover + explicit `Ratio` (0 = derive from child minimum) |
| `ScrollContainer` | `GLScrollContainer` | single-child Godot usage is the norm; this implementation also stacks multiple legacy children. Child height fits its effective minimum. |
| `HSplitContainer`/`VSplitContainer` | `GLHSplitContainer`/`GLVSplitContainer` (`GLSplitContainer`) | draggable divider, `SplitPosition` fraction |
| `TabContainer` | `GLTabContainer` | children are tab contents; `CurrentTab`, `TabChanged` |
| — (viewport root) | `GLAnchorRoot` | root rect follows the renderer screen; anchored children follow resizes |

Size flags work the Godot way on both axes: **Fill** takes the allocated
rect, **Expand** shares spare space by stretch ratio, **ShrinkBegin/Center/End**
aligns a minimum-size rect inside the allocation. The default flags are
**Fill** on both axes (Godot's default); assigning 0 (`None`) explicitly
opts into ShrinkBegin. The legacy
`GLSizeFlag` enum (`None/Fill/Expand/ShrinkCenter/ShrinkEnd`) is kept in
sync both ways (`Expand` ⇄ `ExpandFill`), so existing prefab code keeps
working — new code should prefer the bitfield forms (`GLSizeFlags`,
`GLUI.ExpandHorizontal/ExpandVertical/FillHorizontal/FillVertical`,
`control.SetSizeFlags(...)`).

## Leaves report intrinsic minimum sizes

`GetMinimumSize()` overrides: `GLLabel` (measured text; with
`AutowrapMode` the wrapped height at the current width — Godot
`Label.autowrap_mode`), `GLButton` (text + padding), `GLCheckBox`/
`GLRadioButton` (box + gap + text), `GLToggle`, `GLDropdown`,
`GLNumericUpDown`, `GLColorPicker`, `GLScrubControl` (their former
`DesiredWidth` formulas), `GLTextureRect` (texture size, per-axis under
`ExpandMode` like Godot's `expand_mode`), `GLSpacer` (its configured size —
Godot's empty-Control-with-custom-minimum idiom). `DesiredWidth/Height`
remain as the effective-minimum accessors containers measure with.

## Library prefabs and factories

GLUI ships reusable nodes/factories so prefabs don't re-implement boilerplate
(each still allows manual override via virtuals/properties):

- `GLModalDialog` — modal base (dim backdrop + centred clamped card + margin
  column): sizing via virtuals (`ModalMaxWidth/Height`, `ModalMinWidth/Height`,
  floors, `ModalInset`, `ModalCardHeight`, `ModalHeightMode`, margins, spacing,
  `DimColor`), behaviour via `OpenModal()/Hide()/ClosePanel()` (virtual),
  `ApplyCardSize()` (virtual), `AddTitle/AddRightButtonRow/AddCenteredButtonRow`.
  All seven launcher modals (About, Dialog, InputDialog, TextView, FileDialog,
  BugReport, Raildriver) are thin content-only subclasses of it.
- `GLUI.Heading/Caption/ValueLabel` — the three standard label styles
  (accent/dimmed/plain), replacing per-panel label helper copies.
- `GLUI.RightButtonRow/CenteredButtonRow/ExpandSpacer` — standard button rows
  and expanding spacers.
- `GLUI.Row/Column/Margin/Center/Grid/PanelContainer/HFlow/VFlow/AspectRatio/
  Splitter/Window/...` — one-line constructors for the container nodes above,
  plus chainable `ExpandHorizontal/ExpandVertical/FillHorizontal/FillVertical/
  Anchor/FullRect/Center/Preset/SizeFlags/Named/Focusable` helpers.

## Building a reusable prefab (the rules)

1. Pick a root container node for the prefab (`GLVBoxContainer`,
   `GLPanelContainer`, `GLMarginContainer`, …) and build the child tree in
   the constructor with `AddChild`. Expose the interesting children as
   fields/properties for the host to wire.
2. Size children with **custom minimum sizes** and **size flags**
   (`GLUI.ExpandHorizontal`, `SizeFlagsHorizontal = GLSizeFlags.Fill`, …).
   Data-dependent sizes (from a texture, a window size) are set on the
   control (`CustomMinimumSize`, `Ratio`) when the data changes — never by
   assigning sibling rects in a layout override.
3. A container's own `PerformLayout` (sort) is the only place child rects
   are assigned. Composite prefabs must not override it to place siblings;
   modal prefabs inherit the card clamp from `GLModalDialog` (override its
   sizing virtuals, or `ApplyCardSize` entirely, when a dialog needs manual
   control), and tabbed panels only sync visibility state in theirs.
4. Popups (dropdown lists, menus, the save overlay) are top-level windows:
   they are positioned by the host/viewport, drawn last, and routed input
   first — they are not box-container children.

## Verified behaviour

Headless harness (null renderer, no window) exercising the built
`LibRender2.dll`: 102 checks covering presets (FullRect/Center/TopRight +
resizes), grow directions, combined/bound minimums, Godot-default Fill
flags vs explicit ShrinkBegin, `SetSize` min/max clamping, legacy↔bitfield
flag sync, HBox expand ratios + expand-without-fill shrink alignment, VBox
alignment, box/margin/center/grid/flow/panel minimum sizes and sorts,
aspect-ratio fitting, event firing + dirty propagation, reparenting,
`MoveChild`, `SetAnchor/SetOffset` semantics, node-path resolution
(`.`, `..`, absolute), focus neighbors (geometric + explicit paths,
`focus_next` honoured), focus loss on hide/disable/remove,
`minimum_size_changed` ancestor propagation, container
mouse-entered/exited routing, always-on anchors for plain-container
children (offset-synced rects, right-anchor growth, pre-parented rects
preserved), and local/global location conversion (round-trips, nested
parents, and every container sort under an offset parent assigning local
rects with identical globals) — all passing.

## Deviations: resolved

- **Default size flags** are now Godot's `Fill` on both axes; assigning
  `GLSizeFlag.None`/`GLSizeFlags.None` (0) explicitly opts into
  ShrinkBegin. Container sorts no longer special-case "unset" flags.
- **`SetSize()` clamps** to the bound minimum/maximum size like Godot's
  `set_size`. The raw `Size` property remains the internal rect access:
  container sorts assign rects directly and clamp at allocation time
  (Godot's `fit_child_in_rect` behaviour), which is where clamping matters.
- **`GLMenuControls.AlignRows`** is now a measuring pass only: it computes
  the shared control-column width and expresses alignment as custom
  minimum sizes plus an expanding label; the row box containers assign
  the rects. No fitting pass stamps child sizes any more.
- **Launcher overlays** are anchored full-rect children of an overlay-root
  container sized to the content area (see `GLPageHost`); the host no
  longer assigns per-overlay rects each frame.
- **Anchors are always on for plain-container children.** Location/Size
  setters sync offsets while parented (and parenting syncs a pre-set rect),
  and plain sorts apply anchors to every synced child — Godot always
  derives a plain child's rect from anchors+offsets. Explicitly anchored
  controls (`UseAnchors`, presets) additionally get grow-direction and
  min/max clamping; auto-synced plain children follow their anchors
  without clamping so legacy manual rects stay authoritative. Container
  children ignore anchors, exactly as in Godot.

## Deviations: explicitly accepted

- **Absolute coordinates (deferred conversion).** GLUI rects are
  host-window units, not parent-relative. Anchor math (fractions of the
  parent rect + pixel offsets) and container sorts are identical to
  Godot's; only the origin convention differs. Converting storage to
  parent-relative would require rewriting every container sort, draw
  call and input-routing path to translate through the parent chain, and
  can only be validated with visual iteration on the live launcher.
  Deferred deliberately: behaviour (resizes, anchoring, container layout)
  is already Godot-equivalent; the remaining difference is coordinate
  bookkeeping. Conversion is underway incrementally:
  (1) `GlobalLocation`/`LocalLocation` computed over the absolute storage
  — done; (2) container sorts converted to assign local rects via
  `LocalLocation` — Box, Margin, Center, Grid, Flow, Panel, Aspect,
  Scroll, Split and TabContainer sorts all converted (each sort binds
  parents first via `BindChildren()` so local assignment resolves against
  the right parent; verified by the headless harness under offset parents
  with global rects unchanged); core global-intent reads (hit testing,
  focus-neighbour centres, plain-sort anchor parent rect, TabContainer
  header/draw reads, ScrollContainer draw/input viewport math, GLWindow
  frame/drag reads) pre-converted to `GlobalLocation` — identical today,
  correct after the flip; (3) storage flip:
  `Location` becomes the local rect, `GlobalLocation` sums the parent
  chain, leaf `Draw()` code switches to `GlobalLocation`, input routing
  converts at the root only. Step (3) is a single mechanical pass that
  needs a live visual pass immediately afterwards.
- **`GLScrollContainer` stacks multiple children** (Godot allows one).
  Accepted as a legacy extension; all GLUI prefabs use the single-child
  Godot form (options page surfaces, menu tab pages).
- **Modal card clamping** lives in the shared `GLModalDialog` library
  prefab (card custom min/max from the window size); individual dialogs
  only override sizing virtuals (`ModalMaxWidth`, `ModalCardHeight`,
  `ModalHeightMode`, margins) or `ApplyCardSize`/`ClosePanel` when they
  need manual control. Accepted: there is no Godot node that derives a
  maximum content size from the viewport size by itself.
- **Top-level roots are sized by the host adapter** (composite root,
  overlay root, the message-log save overlay escaping its window). In
  Godot these are `Window` nodes owned by the viewport; here the single
  host window owns them. Accepted as the window-system boundary.
