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

Rects are **parent-relative** (`Location`/`Position`/`LocalLocation` =
Godot's `position`); `GlobalLocation`/`GlobalPosition` give host-window
coordinates by summing/setting through the parent chain. Container sorts
assign local rects; leaf drawing and input hit-testing use global rects,
exactly as in Godot.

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

## Theme resources, lifecycle, groups, named signals

Beyond colours, GLUI now has Godot's full theme model:

| Godot | GLUI |
| --- | --- |
| `Theme` resource (per-type colors/constants/fonts/font sizes/icons/styleboxes) | `GLThemeResource` (+ `GLStyleBox` for styleboxes), `GLThemeResource.DefaultTheme` as project fallback |
| `Control.theme`, `theme_type_variation`, `theme_changed` | `Theme`, `ThemeTypeVariation`, `ThemeChanged` event (fires on any local theme change; `BeginBulkThemeOverride`/`EndBulkThemeOverride` batch it) |
| `add_theme_*_override` for **all** kinds | `AddThemeConstantOverride`/`AddThemeFontOverride`/`AddThemeFontSizeOverride`/`AddThemeIconOverride`/`AddThemeStyleboxOverride` (+ remove/has), colours keep the existing GLStyle storage |
| `get_theme_constant/font/font_size/icon/stylebox/color(name, type)` | same names; resolution: local override → own theme (variation, then class-name type) → ancestor themes (nearest first) → `DefaultTheme`; `StyleColor` consults theme-resource colours between GLStyle and the global palette. Generic draw roles (`Text`, `DimmedText`, `Border`, `Accent`/`AccentHover`/`AccentPress`, `ControlBackground`, `PanelBackground`, `ControlHover`, `ScrollbarTrack`/`ScrollbarHandle`, `Icon`, `Disabled`, `Shadow`, and `font_color` for `GLLabel`) resolve through the same chain in custom-drawn controls too, so assigning one Theme to a root restyles the whole subtree while a local property/`ThemeOverrides` value wins for that one control. Palette metrics (`PanelRadius`, `IconSize`, ...) still come from `GLTheme` |
| `MarginContainer` margins from theme constants | `margin_left/top/right/bottom` constants win over the margin fields |
| corner radius (StyleBox `corner_radius` per item; no global in Godot) | StyleBox items carry `CornerRadius` (theme-resource/XML `<Stylebox corner_radius>`); additionally the `corner_radius` theme constant (shared or per-type, int pixels) drives `CornerRadius` fallbacks on Button/Panel/PanelContainer/TabButton/IconButton and direct rounded draws (Dropdown/TextField/CardListBox/Window) via `GetThemeCornerRadius()`, falling back to palette `PanelRadius`. An explicit per-control radius always wins |
| `_enter_tree`/`_exit_tree`/`_ready`, `tree_entered`/`tree_exited`/`ready` | `OnEnterTree`/`OnExitTree`/`OnReady` + `TreeEntered`/`TreeExited`/`Ready`; a root container enters on its first `Draw`, children added under an in-tree parent enter immediately, removal exits |
| `add_to_group`/`is_in_group`/`get_nodes_in_group` | `AddToGroup`/`RemoveFromGroup`/`IsInGroup` + `GLContainer.GetNodesInGroup` |
| `%UniqueName` lookup | `UniqueNameInOwner` flag + `%Name` segments in `GetNode` |
| `connect(signal, callable)`, `emit_signal`, `has_connections` | `Connect`/`Disconnect`/`IsConnected`/`HasConnections`/`EmitSignal`: known names bind to the EventHandler fields (`resized`, `pressed`→`OnClick`, ...), others use a per-control registry |
| `layout_mode` | `LayoutMode` (Container under sorting parents, Anchors/Position/Uncontrolled otherwise; setting Anchors/Position toggles `UseAnchors`) |
| `get_anchors_preset()`, `get_rect()`, `get_global_rect()`, `get_screen_position()`, `get_parent_area_size()`, `get_parent_control()` | same names |
| `pivot_offset(+ratio)`, `get_combined_pivot_offset()` | same names |
| CanvasItem `rotation`/`rotation_degrees`/`scale` | `Rotation`/`RotationDegrees`/`Scale` + `GetEffectiveAffine()` (`GLAffineTransform`: ancestor affines composed as matrices, innermost control first — nested pivot/rotation/non-uniform-scale, including shear, is exact), `GetEffectiveRotation()`/`GetEffectiveScale()` (legacy single-level components), `GetGlobalPivot()`, `GetDrawRect()` (AABB of the exact affine applied to the layout corners). Applied to rectangle **and text** draws: `GLContainer.Draw` pushes the child's effective modulate + affine onto `Rectangle`/`OpenGlString` draw state (restored after; legacy pivot/rotate/scale fields are kept in sync for single-level transforms), and `rectangle.vert` applies `uTransformMat0/Mat1/Offset` with identity defaults, so non-GLUI draws are untouched. Positive rotation is clockwise on screen. Controls drawn directly outside a container loop (host partial draws, the launcher overlay root, drag previews) call `PushEffectiveDrawState()` (a disposable scope) to inherit the same state. Layout/hit-testing always use the untransformed rect, as in Godot. |
| CanvasItem `modulate`/`self_modulate` | wired into every draw (see above; `DrawWithShader` multiplies colour/gradient/border/shadow by `UiModulate`, text via `OpenGlString.UiModulate`); `GetEffectiveModulate()`/`GetInheritedModulate()` expose the chain |
| `layout_direction`, `is_layout_rtl()` | `LayoutDirection` (Ltr/Rtl/Locale/Inherited), `IsLayoutRtl()` (nearest explicit ancestor; Locale = current culture). Box, Grid and Flow containers mirror under RTL (first child/column at the right edge) |
| `tooltip_text`, `_get_tooltip`, `_make_custom_tooltip` | `TooltipText`, `GetTooltip(at)`, `MakeCustomTooltip(text)`; hosts poll the hovered control (GLTooltip is the bubble) |
| `mouse_default_cursor_shape`, `_get_cursor_shape` | `MouseDefaultCursorShape`, `GetCursorShape(at)` (hosts apply the shape) |
| `focus_behavior_recursive` / `mouse_behavior_recursive` | `FocusBehaviorRecursive`/`MouseBehaviorRecursive` + `GetFocusModeWithOverride()`/`GetMouseFilterWithOverride()`; `CanFocus`/`HitTest` honour them |
| `clip_contents` | `ClipContents` (containers cull fully-outside children when set, like `ClipChildren`) |
| `propagate_maximum_size` | `PropagateMaximumSize`; `GLBoxContainer.GetMaximumSize()` folds propagating children's maximums |
| `update_maximum_size()` | `UpdateMaximumSize()` (self + ancestors fire `MaximumSizeChanged`) |
| `_get_drag_data`/`_can_drop_data`/`_drop_data`, `force_drag`, `is_drag_successful`, `set_drag_preview` | virtuals + `ForceDrag(data)`/`DragDrop(at, data)`/`IsDragSuccessful()`/`SetDragPreview(control)`, **plus an automatic viewport-style session**: the root container remembers the press target, starts a `GLDragSession` when the pointer crosses the drag threshold and `GetDragData` returns data, shows the preview at the cursor (drawn last), tracks the topmost `CanDropData` target on every move, and resolves `DropData` + `DragStarted`/`DragEnded` on release (`CancelDrag()` for Escape). `GLContainer.ActiveDragSession` is the live session |

## XML scenes and premade components (`GLScene`)

Reusable GUI trees are not only C# classes: a scene is an editable XML document
(the GLUI equivalent of a Godot `.tscn`, in OpenBVE's XML idiom), so component trees
can be hand-edited, diffed and shipped as data files:

```xml
<GLScene>
  <Node name="Root" type="VBoxContainer" spacing="12">
    <Node name="Title" type="Label" text="Hello" unique_name="true"/>
    <Node name="OkButton" type="Button" text="OK"/>
  </Node>
  <Connection signal="pressed" from="OkButton" to="." method="OnOk"/>
</GLScene>
```

- `GLScene.Load(xml)` / `LoadFromFile(path)`, then `Instantiate(renderer, owner)` —
  each call builds a fully independent tree (Godot instancing). `to="."` connections
  call methods on the owner object (`(object, EventArgs)` or parameterless);
  node-to-node connections use the same resolution. Hosts wire the rest by name/%unique.
- Types resolve by GL class name, GL-stripped name, or Godot name (`VBoxContainer`,
  `Label`, `LineEdit`→`GLTextField`, ...), plus the `Row`/`HBox` and `Column`/`VBox`
  aliases; custom nodes register with `GLScene.RegisterType(name, factory)`
  (Godot `class_name`). The element tag itself may be the type (see the quick guide
  below); the algebraic `<Node type="...">` form is equally accepted.
- Properties are attributes (or `<Property name value>` children, which win): numbers,
  booleans, enums by name/number, `Vector2` as `x,y`, `WxH`, or one uniform number,
  colours as `r,g,b,a` or `#RRGGBB`, lists as `a;b;c`. Names accept Godot snake_case
  (`custom_minimum_size`, `size_flags_horizontal`, `anchor_right`) or the C# member
  name. Unknown types/properties/elements fail fast with the scene path and a
  "did you mean" suggestion when something similar exists.
- `groups="a,b"`, `unique_name="true"`, and non-default core properties (anchors,
  offsets, size flags, pivot, modulate, tooltip, clip, focus/mouse behaviour) round-trip.
- `GLScene.Save(root)` writes any built tree back to editable XML (non-default members
  only, diffed against a fresh instance), including `<Connection>` elements for
  named-method handlers (in-tree targets by absolute node path, external owner-script
  targets as `to="."`; lambdas/closures and static handlers are skipped);
  `Load(Save(x)).Instantiate(renderer, owner)` rebuilds tree **and** connections.
- `GLScene.Duplicate(root)` is Godot `duplicate()`: deep-clones structure, properties,
  style, theme state and groups — event handlers are not copied by default; pass
  `copySignalConnections: true` for Godot's `DUPLICATE_SIGNALS` behaviour (named-method
  handlers rebound, in-tree targets remapped to the clone). Textures/fonts/Theme
  resources stay shared references.
- Authoring workflow (XML instead of tree-building code): write/edit the `<Node>`
  tree in XML, wire behaviour with `<Connection>` to owner methods (or `%unique`
  lookups), and load with `InstantiatePremade`/`LoadFromFile`. C# classes remain only
  for behaviour/state (the Godot scene + script split); pure composition trees never
  need a constructor.
- Shipped premades live in `GLUI/Scenes/*.xml` (embedded resources, editable copies can
  be overridden next to your data): **ConfirmDialog** (title/message/OK+Cancel),
  **FieldRow** (caption + expanding text field), **SectionCard** (heading + body slot),
  **ToolbarRow** (title + spacer + action button), **AboutPanel** (GLAboutPanel tree),
  **CenteredButtons** (shared centred OK/Cancel row), **MessageDialog** (GLDialog tree,
  composes CenteredButtons), **InputDialog** (GLInputDialog tree, composes
  CenteredButtons), **TextViewPanel** (GLTextViewPanel tree), **FileDialogContent**
  (GLFileDialog tree). Instantiate with
  `GLScene.InstantiatePremade(name, renderer)` / `GLUI.Premade(...)` / `GLUI.Scene(...)`.
  Premades compose: `<Instance premade="CenteredButtons"/>` (or
  `<Node premade="CenteredButtons"/>`) inside a scene inserts that premade's tree
  (other attributes override the instance root's properties).
- **Component classification (double-check):** Godot's engine classes (containers,
  buttons, ranges, leaves — including custom-drawn ones like `GLSectionHeader`,
  `GLStatusBar`, `GLLogView`, `GLDirectoryBrowser`, `GLContextMenu`) stay C# primitives.
  Reusable composite *prefabs* are XML: the whole `GLModalDialog` content family
  (`GLAboutPanel`, `GLDialog`, `GLInputDialog`, `GLTextViewPanel`, `GLFileDialog`) is
  thin behaviour wrappers over the premades above. Behaviour composites whose layout
  is a custom class rather than a tree (`GLModalDialog` frame itself, `GLWindow`,
  `GLMenuButton`, `GLSplitButton`, `GLCollapsibleSection`'s header row, `GLMenuBar`,
  `GLTabBar`, `GLReorderableList`, `GLSidebarPanel`) stay code, with hosts/panels
  composing children/prefabs into them. OpenBVE application panels (`GLOptionsPanel`,
  `GLPackagesPanel`, `GLControlsPanel`, route/train/review/image panels, start
  toolbar/footer) are application compositions over data-driven rows, not library
  prefabs; their static shells can move to premades panel-by-panel using the same
  pattern, while row generation stays in code (as Godot scene scripts generate rows).
- **Settings coverage:** Save/Load round-trips the full setting surface — anchors/
  offsets (+ authored `position` for plain-parented controls), size-flag bitfields
  (including unnamed combinations, written numerically), custom min/max, pivot/
  scale/rotation, offset_transform, modulate/self_modulate, tooltip, clip, focus/
  mouse/cursor behaviour, groups, `%unique`, connection elements, public member
  state (diffed against a fresh instance), and local theme overrides as
  `<ThemeOverrides>` (`Color`/`Constant`/`FontSize`/`Stylebox` elements; stylebox
  primitive fields as attributes). Font/icon overrides, the shared Theme resource,
  textures and GLStyle parent chains are object references and stay code-side.

New Godot-named nodes: `GLHSeparator`/`GLVSeparator` (theme stylebox "separator"),
`GLMenuButton` (button + popup, `IdPressed` GLSignal<int>), `GLSpinBox`
(GLNumericUpDown under its Godot name), `GLOptionButton` (GLDropdown), `GLCheckButton`
(button-style checkbox with `ButtonPressed`/`Toggled`), `GLHSlider`/`GLVSlider`
(`GLSlider.Orientation`; vertical fills bottom-up, horizontal math unchanged).

### Writing GLUI XML quickly

Start from the tree shape — the tag is the control:

```xml
<GLScene>
  <Column name="Root" spacing="8">
    <Label name="Title" text="Settings" unique="true"/>
    <Row spacing="8">
      <Label name="Caption" text="Speed" custom_minimum_size="90,0"/>
      <LineEdit name="SpeedField" expand_horizontal="true" unique="true"/>
    </Row>
    <MarginContainer margin="12">
      <PanelContainer padding="10">
        <Label text="Body" autowrap_mode="Word"/>
      </PanelContainer>
    </MarginContainer>
    <Instance name="Buttons" premade="CenteredButtons"/>
  </Column>
  <Connection signal="pressed" from="Buttons/OkButton" to="." method="OnOk"/>
</GLScene>
```

- **Tags:** Godot names (`VBoxContainer`, `Label`, `Button`, `LineEdit`), `Row`/`Column`
  for the boxes, or GL names — all identical. `<GLScene>` wrapper optional for a single
  root. `<Node type="Button">` still works (and is what `Save` writes).
- **Identity:** `name="..."` for `GetNode("...")`, `unique="true"` (or `unique_name`) for
  `%Name` lookups, `groups="a,b"`.
- **Sizing that covers 90% of cases:** let the parent container place children; set
  `custom_minimum_size="w,h"` (also `90x30` or one number for square), and flags with
  `expand_horizontal="true"` / `expand_vertical="true"` / `expand="true"` (= ExpandFill,
  the usual "take a share"). Full control stays available:
  `size_flags_horizontal="Fill|Expand|ShrinkCenter|ShrinkEnd"` (names or numbers like
  `size_flags_vertical="3"`), `size_flags_stretch_ratio="2"`, anchors/offsets as in Godot.
- **Values:** numbers plain (`spacing="8"`); booleans `true/false`; enums by name
  (`autowrap_mode="Word"`, `alignment="Center"`); sizes `90,30` / `90x30` / `12`;
  colours `#RRGGBB` or `r,g,b,a` (0..1); lists `a;b;c` (e.g. dropdown `items`).
- **Margins/padding:** `margin="12"`, `margin_horizontal`, `margin_vertical` on
  `MarginContainer`; `padding="10"` on `PanelContainer`.
- **Theme overrides** stay explicit and local:

  ```xml
  <Label text="Hi">
    <ThemeOverrides>
      <Color name="font_color" value="#FF0000"/>
      <Constant name="margin_left" value="12"/>
      <FontSize name="font_size" value="16"/>
      <Stylebox name="normal" bg_color="#101820" corner_radius="6"/>
    </ThemeOverrides>
  </Label>
  ```

- **Wiring:** `<Connection signal="pressed" from="OkButton" to="." method="OnOk"/>`
  (`to="."` = the owner passed to `Instantiate`; methods are public void with
  `(object, EventArgs)`, no args, `(object)`, or `(GLControl)`, optionally followed by
  one parameter per `binds="a;b"` value — Godot-style binds, parsed by parameter type
  (string/int/float/bool/enum) and validated at load; this is how one generic handler
  serves many buttons, e.g. `method="TriggerCommand" binds="DoorsLeft"`), or wire in code via
  `%unique` names. Inside C# code, prefer typed events (`button.OnClick += ...`) over
  string `Connect` — the string form exists for XML/dynamic hosts.
- **Switching pages (logic stays tiny):** two zero/low-code patterns. (1) Tabs:
  `<TabContainer>` children *are* the pages (tab titles = node names, `selected_tab`/
  `current_tab` picks the first shown) — clicking a tab header switches with no wiring
  at all; listen to `TabChanged` in code only if data must refresh. (2) Buttons/sidebar:
  connect in XML to one owner method and let the owner (the scene's "script") hold the
  page references:
  ```xml
  <Connection signal="pressed" from="SettingsButton" to="." method="OnSettings"/>
  ```
  ```csharp
  public void OnSettings(object sender, EventArgs e) { home.Visible = false; settings.Visible = true; }
  ```
  For one-off wiring that needs captured locals, `%unique` lookup + `OnClick +=` in
  host code is equally fine. Rule: XML owns structure and signal connections; one small
  owner/controller class per screen owns behaviour. Runtime-editable example (OpenBVE
  host): the in-game action panel (F9) reloads `glui-actions.xml` from the Settings
  folder on every open and instantiates it with the host panel class as owner, so a
  player can edit buttons/layout in a text editor and drive baked-in actions (e.g.
  toggle doors) with no recompile; a malformed file logs the error and stays closed.
- **Errors teach the fix:** unknown type/property/enum/element errors include the scene
  path (`/Root/Panel/OkButton`) and a closest-match suggestion; invalid XML reports the
  parser's line/position. Fix that one line and reload.
- **Copy a premade, then edit:** start from `GLUI/Scenes/*.xml`, keep the `%unique`
  names your code wires to, and load with `InstantiatePremade` / `LoadFromFile`.
  `GLScene.Save(tree)` writes the algebraic long form — both forms load identically.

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

## Gum-inspired layout additions

GLUI's model stays Godot's, but a few ideas from Gum
(<https://github.com/vchelaru/Gum>) complement it well. All are opt-in with
legacy defaults, so existing layouts are unchanged:

| Gum | GLUI |
| --- | --- |
| `XUnits`/`YUnits` (PixelsFromSmall/Large/Middle, Percentage) | `GLPositionUnit` + raw-value `X`/`Y` properties; any non-default unit switches that control to unit resolution against its parent at anchor-layout time (`ApplyGumUnits`). `PixelsFromMiddle` measures centre-to-centre; `Percentage` is 0-100 to the near edge. |
| `WidthUnits`/`HeightUnits` (Absolute, PercentageOfParent, RelativeToParent, RelativeToChildren, PercentageOfOtherDimension, MaintainAspectRatio, ...) | `GLDimensionUnit` + raw `Width`/`Height`. `RelativeToChildren` = combined minimum size (containers derive it from children) + raw padding; `MaintainAspectRatio` captures the size ratio when the unit is assigned. Container-managed children are unaffected (their sort owns the rect, as with Godot anchors). XML: `x_units`, `width_units`, ... |
| `SuspendLayout`/`ResumeLayout` (batching, dirty queueing) | Same names on `GLControl`: nestable; `PerformLayout` no-ops while suspended in every container/panel override and the dirty flags stay queued; the final `ResumeLayout` runs the pass. |
| Whole-pixel layout | `SnapLayoutToPixels` (self or any ancestor): rect assignments round to whole pixels in the `Location`/`Size` setters (the choke point every sort assigns through), anchor sorts, and `FitChild`. |
| `LayoutExporter` (absolute layout as JSON) | `GLLayoutExporter.ToLayoutJson(root)` / `ExportLayoutJson(root, path)`: `type`, `name`, absolute `x/y/width/height`, effective `visible`, `text` for labels/buttons, recursive `children`. Diagnostics/tooling only — scenes stay XML. |
| Named states + animated transitions between them | `GLLayoutState` snapshots (location/size/rotation/scale/modulate/visibility/enabled) with `BlendedTo` interpolation; per-control named store via `DefineLayoutState`/`ApplyLayoutState`/`BlendLayoutState`, timed `TransitionToLayoutState(name, seconds, GLEasing)` driven by `UpdateLayoutStates(dt)` (root containers also tick in `Draw`). Discrete flags switch at the midpoint. |
| Variable references (values driven by other variables/formulas) | `SetVariableReference("Width", () => other.Width * 0.5)` for `X/Y/Width/Height` (unit-aware), `Rotation`, `RotationDegrees`, `ScaleX/ScaleY`, `Alpha`; evaluated on `UpdateLayoutStates`, in root `Draw`, and at the start of `PerformLayout`. |
| Components with defaults, inheritance ("is-a"), instances | `GLScene.RegisterComponent(name, factory, defaults)` and `RegisterComponentVariant(name, baseName, defaults)`: defaults merge base-first through normal property parsing, then XML instance attributes win. `GLScene.InstantiateComponent(name, renderer)` for code. |
| Visual editor with live preview + hot reload | `GLSceneEditorPanel` hosted by the standalone `GLSceneEditor` app (`bin_debug\GLSceneEditor.exe [scene.xml]`, drag-and-drop opens files, defaults to the shared `glui-actions.xml`): canvas preview on a gridded canvas surface with fixed top/left rulers, dotted scene-root boundary, click-select/drag-move with 10px snap-to-grid (`SnapToGrid`), Gum-style 8-point resize handles and selection outline, GLTree node inspector (selection preserved by index path across reloads), component library tree (grouped Components/Controls `GLTree` with a live preview instance of the selection; double-click or Insert adds it to the selected container), categorized property grid (Layout/Transform/Appearance/Content/Behavior groups; bool/string/enum/numeric/Vector2 editors applied through `GLScene.SetProperty`), hot reload on file change (polls in Draw; last-good preview kept on errors; preview instantiation tolerates missing owner connections), and `Save` via `GLScene.Save`. |

## Verified behaviour

Headless harness (null renderer, no window) exercising the built
`LibRender2.dll`: 453 checks covering presets (FullRect/Center/TopRight +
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
preserved), local/global location conversion (round-trips, nested
parents, every container sort under an offset parent assigning local
rects with identical globals, and the storage flip itself: local storage
with parent-chain global sums), `LayoutMode` derivation, rect helpers,
pivot combining, modulate chain math, tooltip/cursor virtuals,
drag-and-drop virtuals + `ForceDrag`/`DragDrop`, `UpdateMaximumSize`
ancestor propagation, theme-resource resolution (override > variation >
type > ancestor > default; bulk `theme_changed`; MarginContainer theme
margins; separator stylebox minimums), recursive focus/mouse behaviour,
tree lifecycle ordering (enter top-down, ready bottom-up once, late-add
enter+ready, remove exit, first-Draw root entry), groups, `%unique`
lookup, named signals (field-bound, registry, disconnect), box
`propagate_maximum_size`, separator/menu-button/check-button/spin-box/
option-button factories, H/V slider axis math, XML scenes (load,
instantiate-twice independence, property forms incl. `<Property>`,
enum/Vector2/colour parsing, unknown type/property errors, Save→Load
round-trip, connection wiring to owner methods, Duplicate semantics)
and the ten shipped premade scenes — plus draw-state proof through a
recording `Rectangle` subclass (modulated colours and rotation/scale/pivot
snapshots captured during real `Draw()` calls, state restored afterwards),
`GetDrawRect` scale/rotation math, effective transform accumulation, RTL
box mirroring (explicit, inherited, and Locale/ar-EG), and the full drag
session lifecycle (below-threshold no-start, preview shown/following,
drop-target resolution, drop delivery, cancel, stray-release safety) —
all passing, plus offset_transform alias/gating/visual-only checks, Grid/
Flow RTL mirroring, GLTree hierarchy/selection/expansion/keyboard/mouse
checks, exact nested-affine composition (hand-computed corners + draw-rect
AABB), `PushEffectiveDrawState` direct-draw inheritance through a recording
`Rectangle`, XML `<Connection>` save/load round-trip to a new owner (exactly
one connection after re-save), `Duplicate(copySignalConnections)` on/off,
full settings round-trip (theme colour/constant/font-size/stylebox overrides
via `<ThemeOverrides>` incl. hand-authored XML, `theme_type_variation`,
size-flag bitfield combinations, plain-parent position), full type-registry
coverage, the AboutPanel XML premade bound by `GLAboutPanel` (structure,
hidden logo, `Show(...)` data binding), premade-instance composition with
root-property overrides, easy-authoring shorthand (element-as-type tags,
`Row`/`Column`, `unique`, `expand_*`, `margin` shorthands, `WxH`/uniform
sizes, did-you-mean errors for unknown type/property/element/enum values),
one-Theme-tree influence with local override winning (button/label colours,
margin constant, live theme change, XML tree + assigned Theme),
`corner_radius` theme constant (shared/per-type/explicit-wins, PanelContainer
under a themed root), XML TabContainer children-as-pages
(`current_tab` from markup, titles from node names, AddTab non-duplication),
connection binds (per-button arguments, Save round-trip, load-time validation),
.animated Emit custom variables (parser instruction, case-insensitive
set/get/toggle/clear), and the
converted modal family (`GLDialog` Yes/No
result flow, `GLInputDialog` one-field form + cancel, `GLTextViewPanel` log
binding, `GLFileDialog` browser/name-field nodes) constructed headlessly.
Gum-style units (code + XML), suspend/resume layout queueing, whole-pixel
snapping, the layout JSON exporter, named layout states with eased
transitions, variable references, component defaults/variants, and the
scene editor host (open/tree-select/property edits/hot reload/save) are
covered too.
Full `OpenBve` and `RouteViewer` Debug builds pass against the new
core. Live proof: hidden `--glui-render-test` mode in the OpenBVE host
(`GLRenderSelfTest`) renders this tree on the real shared renderer, reads the
framebuffer back and pixel-checks it (modulated red = exactly (255,0,0),
45° bar extends down-right with the unrotated corner empty, scaled coverage,
ancestor-chain dark red, green modulated label) and saves a PNG screenshot —
all passing, exit 0.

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

## Deviations: resolved

- **Parent-relative coordinates (storage flip complete).** `Location`/
  `Position`/`LocalLocation` are parent-relative storage (Godot's
  `position`); `GlobalLocation`/`GlobalPosition` compute/set the global
  corner through the parent chain. Conversion happened in three verified
  steps: (1) `GlobalLocation`/`LocalLocation` API over absolute storage;
  (2) every container sort converted to assign local rects via
  `LocalLocation` (each sort binds parents first via `BindChildren()`);
  (3) core + leaf/host global-intent reads pre-converted to
  `GlobalLocation`, absolute assignments converted to `GlobalPosition`,
  then the storage flip in `GLControl` (local anchor math, parent-chain
  global sum). The headless harness verifies identical global rects
  before/after at every step (102→103 checks).

## Deviations: explicitly accepted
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
- **Transformed drawing is exact for nested transforms.** Modulate and the
  full accumulated affine (matrix composition down the tree, including shear)
  are applied in the rectangle/text vertex shader (identity by default).
  In-tree controls drawn outside a container loop use
  `PushEffectiveDrawState()` (container loop, drag preview, sidebar partial
  draws, the launcher overlay root all do). Orphan top-level overlays
  (context menus) do not inherit opener state — in Godot they are `Window`s,
  whose canvas transform is their own, so this matches. Layout and
  hit-testing intentionally ignore the transform, like Godot.
- **`offset_transform_*` (Godot 4.8) are aliases over the CanvasItem state**
  (`OffsetTransformPivot/PivotRatio/Scale/Rotation` ↔ `PivotOffset(+Ratio)`/
  `Scale`/`Rotation`); `OffsetTransformPosition(+Ratio)` adds a gated draw
  offset (`OffsetTransformEnabled`, default false like Godot), and
  `OffsetTransformVisualOnly` stops an enabled ancestor's scale/rotation
  from propagating to descendants. GLScene round-trips them.
- **Theme sounds are not implemented.** There is no audio-stream resource in
  the GLUI theme model (`GLThemeResource` holds colours/constants/fonts/
  icons/styleboxes); `play_theme_sound` has no GLUI counterpart to play.
  Accepted until a UI sound resource exists.
- **`GLTree`/`GLTreeItem` follow Godot's Tree/TreeItem data model** (items are
  data objects owned by the tree — expanders, selection, keyboard navigation,
  double-click activation, scrolling), not per-row Controls, exactly like
  Godot's runtime Tree. Remaining subset: single-column text (Godot Tree
  multi-column item text is not implemented).
- **RTL mirroring covers Box, Grid and Flow containers.** `IsLayoutRtl()`
  resolves everywhere; Grid mirrors columns, HFlow rows and VFlow columns.
- **XML scenes serialize connections for named-method handlers** (in-tree by
  absolute path, owner-script as `to="."`) and local theme overrides
  (colours/constants/font sizes/styleboxes via `<ThemeOverrides>`), but not
  lambda/closure or static handlers, and not resources: textures, fonts,
  icons, the shared Theme resource and GLStyle parent chains are object
  references held by host code, not embedded. This matches the "editable data
  file + host script" split of the C# prefabs.
