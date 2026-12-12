using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>One-line constructors for GL controls, with theme defaults applied.</summary>
	public static class GLUI
	{
		public static GLHBoxContainer Row(BaseRenderer renderer, string label, float spacing = 12f)
			=> GLMenuControls.CreateRow(renderer, label, spacing);

		/// <summary>Plain horizontal box without a label or background.</summary>
		public static GLHBoxContainer Row(BaseRenderer renderer, float spacing)
			=> new GLHBoxContainer(renderer) { Spacing = spacing };

		/// <summary>Vertical box that stacks its children with the given spacing.</summary>
		public static GLVBoxContainer Column(BaseRenderer renderer, float spacing = 4f)
			=> new GLVBoxContainer(renderer) { Spacing = spacing };

		/// <summary>Lets a child of a horizontal box take a share of the spare width (Godot SIZE_EXPAND_FILL). Stamps the current size as custom minimum only when the control defines no minimum yet.</summary>
		public static T ExpandHorizontal<T>(this T control, float ratio = 1f) where T : GLControl
		{
			if (control.GetCombinedMinimumSize().X <= 0.0) control.MinSize = new Vector2(control.Size.X, control.MinSize.Y);
			control.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
			control.StretchRatio = ratio;
			return control;
		}

		/// <summary>Lets a child of a vertical box take a share of the spare height (Godot SIZE_EXPAND_FILL).</summary>
		public static T ExpandVertical<T>(this T control, float ratio = 1f) where T : GLControl
		{
			if (control.GetCombinedMinimumSize().Y <= 0.0) control.MinSize = new Vector2(control.MinSize.X, control.Size.Y);
			control.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			control.StretchRatio = ratio;
			return control;
		}

		/// <summary>Makes a child of a horizontal box fill the available height.</summary>
		public static T FillHorizontal<T>(this T control) where T : GLControl
		{
			control.SizeFlagsVertical = GLSizeFlags.Fill;
			return control;
		}

		/// <summary>Makes a child of a vertical box fill the available width.</summary>
		public static T FillVertical<T>(this T control) where T : GLControl
		{
			control.SizeFlagsHorizontal = GLSizeFlags.Fill;
			return control;
		}

		public static GLLabel Label(BaseRenderer renderer, string text)
		{
			var label = new GLLabel(renderer) { Text = text };
			label.AutoSize();
			return label;
		}

		/// <summary>Accent-coloured heading label (section/dialog titles).</summary>
		public static GLLabel Heading(BaseRenderer renderer, string text)
		{
			GLLabel label = Label(renderer, text);
			label.TextColor = GLTheme.Accent;
			return label;
		}

		/// <summary>Dimmed caption label (field captions).</summary>
		public static GLLabel Caption(BaseRenderer renderer, string text)
		{
			GLLabel label = Label(renderer, text);
			label.TextColor = GLTheme.DimmedText;
			return label;
		}

		/// <summary>Plain value label (read-outs next to captions).</summary>
		public static GLLabel ValueLabel(BaseRenderer renderer, string text)
		{
			GLLabel label = Label(renderer, text);
			label.TextColor = GLTheme.Text;
			return label;
		}

		/// <summary>Horizontal spacer that expands to fill spare space (Godot's expanding empty Control).</summary>
		public static GLSpacer ExpandSpacer(BaseRenderer renderer, float height = 1f)
		{
			GLSpacer spacer = Spacer(renderer, 1f, height);
			ExpandHorizontal(spacer);
			return spacer;
		}

		/// <summary>Row with the given buttons pushed to the right end (expanding spacer first).</summary>
		public static GLHBoxContainer RightButtonRow(BaseRenderer renderer, float spacing, params GLButton[] buttons)
		{
			GLHBoxContainer row = Row(renderer, spacing);
			row.SizeFlagsHorizontal = GLSizeFlags.Fill;
			row.AddChild(ExpandSpacer(renderer));
			if (buttons != null)
			{
				for (int i = 0; i < buttons.Length; i++) row.AddChild(buttons[i]);
			}
			return row;
		}

		/// <summary>Row with the given buttons centred as a block (box alignment).</summary>
		public static GLHBoxContainer CenteredButtonRow(BaseRenderer renderer, float spacing, params GLButton[] buttons)
		{
			GLHBoxContainer row = Row(renderer, spacing);
			row.Alignment = GLBoxAlignment.Center;
			row.SizeFlagsHorizontal = GLSizeFlags.Fill;
			if (buttons != null)
			{
				for (int i = 0; i < buttons.Length; i++) row.AddChild(buttons[i]);
			}
			return row;
		}

		/// <summary>Godot-style solid colour rectangle.</summary>
		public static GLColorRect ColorRect(BaseRenderer renderer, Color128 color, float width, float height)
		{
			return new GLColorRect(renderer, color) { Size = new Vector2(width, height) };
		}

		/// <summary>Non-interactive layout guide outline.</summary>
		public static GLReferenceRect ReferenceRect(BaseRenderer renderer, float width, float height)
		{
			return new GLReferenceRect(renderer) { Size = new Vector2(width, height) };
		}

		/// <summary>Read-only rich text label with a small BBCode subset and scrolling.</summary>
		public static GLRichTextLabel RichTextLabel(BaseRenderer renderer, float width, float height, string text = null, bool bbCode = true)
		{
			var label = new GLRichTextLabel(renderer) { Size = new Vector2(width, height), BbCodeEnabled = bbCode };
			if (text != null) label.Text = text;
			return label;
		}

		public static GLToggle Toggle(BaseRenderer renderer, bool value)
			=> new GLToggle(renderer) { Checked = value, Text = "", FocusMode = GLFocusMode.All };

		public static GLNumericUpDown Number(BaseRenderer renderer, float value, float minimum, float maximum, float increment, string format = "0.##", bool integerOnly = false)
			=> new GLNumericUpDown(renderer)
			{
				Value = value,
				Minimum = minimum,
				Maximum = maximum,
				Increment = increment,
				ValueFormat = format,
				IntegerOnly = integerOnly,
				FocusMode = GLFocusMode.All
			};

		public static GLSlider Slider(BaseRenderer renderer, double value, double minimum, double maximum, string format = "0.00")
			=> new GLSlider(renderer)
			{
				Value = value,
				Minimum = minimum,
				Maximum = maximum,
				ShowValue = true,
				ValueFormat = format,
				FocusMode = GLFocusMode.All
			};

		/// <summary>First-class range scroll bar with an explicit axis.</summary>
		public static GLScrollBar ScrollBar(BaseRenderer renderer, GLScrollBarOrientation orientation,
			float width, float height, double minimum = 0.0, double maximum = 1.0,
			double value = 0.0, double pageSize = 0.25)
		{
			var bar = new GLScrollBar(renderer, orientation)
			{
				Size = new Vector2(width, height),
				MinValue = minimum,
				MaxValue = maximum,
				PageSize = pageSize
			};
			bar.SetValue(value);
			return bar;
		}

		public static GLHScrollBar HScrollBar(BaseRenderer renderer, float width,
			double minimum = 0.0, double maximum = 1.0, double value = 0.0, double pageSize = 0.25)
		{
			var bar = new GLHScrollBar(renderer)
			{
				Size = new Vector2(width, 12f),
				MinValue = minimum,
				MaxValue = maximum,
				PageSize = pageSize
			};
			bar.SetValue(value);
			return bar;
		}

		public static GLVScrollBar VScrollBar(BaseRenderer renderer, float height,
			double minimum = 0.0, double maximum = 1.0, double value = 0.0, double pageSize = 0.25)
		{
			var bar = new GLVScrollBar(renderer)
			{
				Size = new Vector2(12f, height),
				MinValue = minimum,
				MaxValue = maximum,
				PageSize = pageSize
			};
			bar.SetValue(value);
			return bar;
		}

		public static GLScrubControl Scrub(BaseRenderer renderer, float value, float minimum, float maximum, float increment, string format = "0.00", bool integerOnly = false)
			=> new GLScrubControl(renderer)
			{
				Value = value,
				Minimum = minimum,
				Maximum = maximum,
				Increment = increment,
				ValueFormat = format,
				IntegerOnly = integerOnly,
				FocusMode = GLFocusMode.All
			};

		/// <summary>Unknown selections fall back to the given value.</summary>
		public static GLBoundDropdown<T> Dropdown<T>(BaseRenderer renderer, IEnumerable<T> values, T selected,
			Func<T, string> format = null, T fallback = default(T))
		{
			var dropdown = new GLBoundDropdown<T>(renderer, values, format);
			dropdown.FocusMode = GLFocusMode.All;
			int fallbackIndex = dropdown.IndexOf(fallback);
			if (fallbackIndex >= 0) dropdown.SelectedIndex = fallbackIndex;
			dropdown.Value = selected;
			return dropdown;
		}

		/// <summary>Pairs values with display labels instead of formatting each value in a switch.</summary>
		public static GLBoundDropdown<T> Dropdown<T>(BaseRenderer renderer, IEnumerable<T> values, IList<string> labels,
			T selected, T fallback = default(T))
		{
			var items = new List<T>(values);
			var names = new Dictionary<T, string>();
			for (int i = 0; i < items.Count && i < labels.Count; i++)
			{
				names[items[i]] = labels[i];
			}
			return Dropdown(renderer, items, selected, v => names.TryGetValue(v, out string text) ? text : v.ToString(), fallback);
		}

		public static GLDropdown Dropdown(BaseRenderer renderer, IEnumerable<string> items, int selected)
		{
			var dropdown = new GLDropdown(renderer) { FocusMode = GLFocusMode.All };
			if (items != null) dropdown.Items.AddRange(items);
			dropdown.SelectedIndex = selected;
			return dropdown;
		}

		public static GLButton Button(BaseRenderer renderer, string text, EventHandler onClick, bool toggleMode = false, bool checkedValue = false)
		{
			var button = new GLButton(renderer) { Text = text, ToggleMode = toggleMode, Checked = checkedValue, FocusMode = GLFocusMode.All };
			button.OnClick += onClick;
			return button;
		}

		/// <summary>Reusable action row with standard button sizing and alignment.</summary>
		public static GLButtonRow ButtonRow(BaseRenderer renderer, GLButtonRowAlignment alignment = GLButtonRowAlignment.Right, float spacing = 8f)
		{
			return new GLButtonRow(renderer, spacing) { Alignment = alignment };
		}

		/// <summary>A Godot-style tab bar with offset arrows and paged tabs.</summary>
		public static GLTabBar TabBar(BaseRenderer renderer, float width, float height)
			=> new GLTabBar(renderer) { Size = new Vector2(width, height) };

		/// <summary>A tab which stays selected when clicked again, rather than toggling off.</summary>
		public static GLTabButton TabButton(BaseRenderer renderer, string text, EventHandler onClick)
		{
			var tab = new GLTabButton(renderer) { Text = text ?? string.Empty, FocusMode = GLFocusMode.All };
			tab.OnClick += onClick;
			return tab;
		}

		public static GLTextField TextField(BaseRenderer renderer, string text = "", float width = 200f)
		{
			var field = new GLTextField(renderer) { Size = new Vector2(width, 28f), FocusMode = GLFocusMode.All };
			field.Text = text;
			return field;
		}

		/// <summary>Reusable label, text field and Browse button row.</summary>
		public static GLFileField FileField(BaseRenderer renderer, string label, string path = "", float labelWidth = 110f, float width = 320f)
		{
			return new GLFileField(renderer, label, path, labelWidth, width);
		}

		public static GLSearchBox SearchBox(BaseRenderer renderer, float width = 200f)
		{
			return new GLSearchBox(renderer) { Size = new Vector2(width, 28f), FocusMode = GLFocusMode.All };
		}

		public static GLTooltip Tooltip(BaseRenderer renderer) => new GLTooltip(renderer);

		public static GLCheckBox CheckBox(BaseRenderer renderer, string text, bool value = false)
		{
			return new GLCheckBox(renderer) { Text = text ?? string.Empty, Checked = value, FocusMode = GLFocusMode.All };
		}

		public static GLRadioButton RadioButton(BaseRenderer renderer, string text, string group, bool value = false)
		{
			var button = new GLRadioButton(renderer) { Text = text ?? string.Empty, GroupName = group ?? string.Empty, FocusMode = GLFocusMode.All };
			if (value) button.Select();
			return button;
		}

		public static GLContextMenu ContextMenu(BaseRenderer renderer) => new GLContextMenu(renderer);

		public static GLSidebarPanel SidebarPanel(BaseRenderer renderer, string[] tabs = null)
		{
			var panel = new GLSidebarPanel(renderer);
			panel.SetTabs(tabs ?? new[] { "", "", "" });
			return panel;
		}

		public static GLSidebarPanel SidebarPanel(BaseRenderer renderer, GLSidebarPanelOptions options)
		{
			var panel = new GLSidebarPanel(renderer);
			panel.Apply(options);
			return panel;
		}

		/// <summary>Vertical navigation sidebar: logo, toggle items, expanding spacer, version, links and close button.</summary>
		public static GLNavigationSidebar NavigationSidebar(BaseRenderer renderer, float width, float height)
		{
			return new GLNavigationSidebar(renderer) {Size = new Vector2(width, height)};
		}

		/// <summary>Browser section: header, tab bar, path dropdown and icon list, with an optional details column.</summary>
		public static GLBrowserSection BrowserSection(BaseRenderer renderer, float width, float height)
		{
			return new GLBrowserSection(renderer) {Size = new Vector2(width, height)};
		}

		/// <summary>Full-screen root whose children can be anchored with GLUI.Anchor.</summary>
		public static GLAnchorRoot Root(BaseRenderer renderer)
		{
			var root = new GLAnchorRoot(renderer);
			root.UseAsFocusRoot();
			return root;
		}

		/// <summary>Pins a control to fractional parent edges with pixel margins.</summary>
		public static T Anchor<T>(this T control, float left, float top, float right, float bottom) where T : GLControl
		{
			control.SetAnchors(left, top, right, bottom);
			return control;
		}

		public static T Anchor<T>(this T control, float left, float top, float right, float bottom,
			float marginLeft, float marginTop, float marginRight, float marginBottom) where T : GLControl
		{
			control.SetAnchors(left, top, right, bottom, marginLeft, marginTop, marginRight, marginBottom);
			return control;
		}

		/// <summary>Fills the parent with an optional inset, like Godot's full-rect preset.</summary>
		public static T FullRect<T>(this T control, float margin = 0f) where T : GLControl
		{
			control.SetAnchors(0f, 0f, 1f, 1f, margin, margin, -margin, -margin);
			return control;
		}

		/// <summary>Centres the control in its parent while keeping its current size (Godot Center preset).</summary>
		public static T Center<T>(this T control) where T : GLControl
		{
			control.SetAnchorsAndOffsetsPreset(GLLayoutPreset.Center, GLLayoutPresetMode.KeepSize);
			return control;
		}

		/// <summary>Applies a Godot layout preset (anchors + offsets) and returns the control.</summary>
		public static T Preset<T>(this T control, GLLayoutPreset preset, GLLayoutPresetMode resizeMode = GLLayoutPresetMode.MinSize, float margin = 0f) where T : GLControl
		{
			control.SetAnchorsAndOffsetsPreset(preset, resizeMode, margin);
			return control;
		}

		/// <summary>Sets both box-container size flags in one call.</summary>
		public static T SizeFlags<T>(this T control, GLSizeFlag horizontal, GLSizeFlag vertical) where T : GLControl
		{
			control.SetSizeFlags(horizontal, vertical);
			return control;
		}

		/// <summary>Sets both size flags in Godot bitfield form in one call.</summary>
		public static T SizeFlags<T>(this T control, GLSizeFlags horizontal, GLSizeFlags vertical) where T : GLControl
		{
			control.SetSizeFlags(horizontal, vertical);
			return control;
		}

		/// <summary>Assigns a style resource and returns the control.</summary>
		public static T Styled<T>(this T control, GLStyle style) where T : GLControl
		{
			control.Style = style;
			return control;
		}

		/// <summary>Sets one style colour and returns the control.</summary>
		public static T Styled<T>(this T control, string key, Color128 color) where T : GLControl
		{
			control.SetStyleColor(key, color);
			return control;
		}

		/// <summary>Sets a Godot-style node name and returns the control.</summary>
		public static T Named<T>(this T control, string name) where T : GLControl
		{
			control.Name = name ?? string.Empty;
			return control;
		}

		/// <summary>Makes a control reachable by keyboard focus navigation.</summary>
		public static T Focusable<T>(this T control) where T : GLControl
		{
			control.FocusMode = GLFocusMode.All;
			return control;
		}

		/// <summary>Sets the mouse filter mode and returns the control.</summary>
		public static T SetMouseFilter<T>(this T control, GLMouseFilter filter) where T : GLControl
		{
			control.MouseFilter = filter;
			return control;
		}

		/// <summary>Finds a control by slash-separated node path, like Godot's get_node (delegates to GLControl.GetNode, which also handles ".", ".." and absolute paths).</summary>
		public static GLControl GetNode(this GLContainer root, string path)
		{
			if (root == null) return null;
			return root.GetNode(path);
		}

		/// <summary>Finds a control by node path and casts it to the requested type.</summary>
		public static T GetNode<T>(this GLContainer root, string path) where T : GLControl
		{
			return root == null ? null : root.GetNode<T>(path);
		}

		public static GLMarginContainer Margin(BaseRenderer renderer, float left, float top, float right, float bottom)
		{
			return new GLMarginContainer(renderer)
			{
				MarginLeft = left,
				MarginTop = top,
				MarginRight = right,
				MarginBottom = bottom
			};
		}

		public static GLCenterContainer Center(BaseRenderer renderer, float width, float height)
		{
			return new GLCenterContainer(renderer) { Size = new Vector2(width, height) };
		}

		public static GLGridContainer Grid(BaseRenderer renderer, int columns, float width, float height)
		{
			return new GLGridContainer(renderer) { Columns = columns, Size = new Vector2(width, height) };
		}

		public static GLSpacer Spacer(BaseRenderer renderer, float width, float height)
		{
			return new GLSpacer(renderer) { Size = new Vector2(width, height), CustomMinimumSize = new Vector2(width, height) };
		}

		/// <summary>Themed panel which expands its child to fill the available space.</summary>
		public static GLPanelContainer PanelContainer(BaseRenderer renderer, float width, float height, float padding = 8f)
		{
			return new GLPanelContainer(renderer) { Size = new Vector2(width, height), Padding = padding };
		}

		/// <summary>Row which wraps children onto new lines when it runs out of width.</summary>
		public static GLHFlowContainer HFlow(BaseRenderer renderer, float width, float height, float spacing = 4f)
		{
			return new GLHFlowContainer(renderer) { Size = new Vector2(width, height), Spacing = spacing };
		}

		/// <summary>Column which wraps children into new columns when it runs out of height.</summary>
		public static GLVFlowContainer VFlow(BaseRenderer renderer, float width, float height, float spacing = 4f)
		{
			return new GLVFlowContainer(renderer) { Size = new Vector2(width, height), Spacing = spacing };
		}

		/// <summary>Container which keeps its child's aspect ratio while resizing.</summary>
		public static GLAspectRatioContainer AspectRatio(BaseRenderer renderer, float width, float height, GLAspectMode mode = GLAspectMode.Fill)
		{
			return new GLAspectRatioContainer(renderer) { Size = new Vector2(width, height), Mode = mode };
		}

		public static GLBreadcrumb Breadcrumb(BaseRenderer renderer, string path)
		{
			var crumb = new GLBreadcrumb(renderer);
			crumb.SetPath(path);
			return crumb;
		}

		public static GLStatusBar StatusBar(BaseRenderer renderer, float width)
		{
			return new GLStatusBar(renderer) { Size = new Vector2(width, 26f) };
		}

		public static GLBadge Badge(BaseRenderer renderer, string text)
		{
			var badge = new GLBadge(renderer) { Text = text ?? string.Empty };
			badge.AutoSize();
			return badge;
		}

		public static GLSplitButton SplitButton(BaseRenderer renderer, string text, EventHandler onClick, float width = 160f)
		{
			var button = new GLSplitButton(renderer) { Size = new Vector2(width, 30f), Text = text };
			button.OnClick += onClick;
			return button;
		}

		public static GLMenuBar MenuBar(BaseRenderer renderer, float width)
		{
			return new GLMenuBar(renderer) { Size = new Vector2(width, 28f) };
		}

		public static GLColorSwatch ColorSwatch(BaseRenderer renderer, Color128 color, string label = "")
		{
			return new GLColorSwatch(renderer) { Color = color, Label = label ?? string.Empty, FocusMode = GLFocusMode.All };
		}

		public static GLPalettePreview PalettePreview(BaseRenderer renderer, float width, float height)
		{
			return new GLPalettePreview(renderer) { Size = new Vector2(width, height) };
		}

		public static GLPanel Panel(BaseRenderer renderer, float width, float height)
		{
			return new GLPanel(renderer) { Size = new Vector2(width, height) };
		}

		/// <summary>Godot-style nine-slice texture rectangle.</summary>
		public static GLNinePatchRect NinePatchRect(BaseRenderer renderer, OpenBveApi.Textures.Texture texture,
			float width, float height, float patchLeft = 8f, float patchTop = 8f,
			float patchRight = 8f, float patchBottom = 8f)
		{
			return new GLNinePatchRect(renderer)
			{
				Texture = texture,
				Size = new Vector2(width, height),
				PatchLeft = patchLeft,
				PatchTop = patchTop,
				PatchRight = patchRight,
				PatchBottom = patchBottom
			};
		}

		/// <summary>Texture-backed range bar.</summary>
		public static GLTextureProgressBar TextureProgressBar(BaseRenderer renderer, OpenBveApi.Textures.Texture texture,
			float width, float height, double value = 0.0, double minimum = 0.0, double maximum = 1.0)
		{
			var bar = new GLTextureProgressBar(renderer)
			{
				Texture = texture,
				Size = new Vector2(width, height),
				MinValue = minimum,
				MaxValue = maximum
			};
			bar.SetValue(value);
			return bar;
		}

		/// <summary>Circular progress indicator using a Range-style value.</summary>
		public static GLRadialProgressBar RadialProgressBar(BaseRenderer renderer, float size,
			double value = 0.0, double minimum = 0.0, double maximum = 1.0,
			float startAngle = -90f, float sweepAngle = 360f)
		{
			var bar = new GLRadialProgressBar(renderer)
			{
				Size = new Vector2(size, size),
				MinValue = minimum,
				MaxValue = maximum,
				StartAngle = startAngle,
				SweepAngle = sweepAngle
			};
			bar.SetValue(value);
			return bar;
		}

		/// <summary>Godot-style PopupPanel. Hidden until Show() is called.</summary>
		public static GLPopupPanel PopupPanel(BaseRenderer renderer, float width = 240f, float height = 160f)
		{
			return new GLPopupPanel(renderer) { Size = new Vector2(width, height) };
		}

		public static GLSplitContainer Splitter(BaseRenderer renderer, float width, float height,
			GLSplitOrientation orientation = GLSplitOrientation.Vertical)
		{
			return new GLSplitContainer(renderer) { Size = new Vector2(width, height), Orientation = orientation };
		}

		public static GLMultilineTextbox TextArea(BaseRenderer renderer, float width, float height, string text = null)
		{
			var area = new GLMultilineTextbox(renderer) { Size = new Vector2(width, height), FocusMode = GLFocusMode.All };
			if (text != null) area.Text = text;
			return area;
		}

		public static GLTableView Table(BaseRenderer renderer, float width, float height)
		{
			return new GLTableView(renderer) { Size = new Vector2(width, height), FocusMode = GLFocusMode.All };
		}

		public static GLFileDialog FileDialog(BaseRenderer renderer, float width, float height)
		{
			return new GLFileDialog(renderer) { Size = new Vector2(width, height) };
		}

		public static GLLogView LogView(BaseRenderer renderer, float width, float height)
		{
			return new GLLogView(renderer) { Size = new Vector2(width, height), FocusMode = GLFocusMode.All };
		}

		/// <summary>Generic movable/resizable window frame. Hidden until Show() or Toggle() is called.</summary>
		public static GLWindow Window(BaseRenderer renderer, float width = 560f, float height = 360f)
		{
			return new GLWindow(renderer) { Size = new Vector2(width, height) };
		}

		/// <summary>Modeless, movable message-log window. Hidden until Show() or Toggle() is called.</summary>
		public static GLMessageLog MessageLog(BaseRenderer renderer, float width = 560f, float height = 360f)
		{
			return new GLMessageLog(renderer) { Size = new Vector2(width, height) };
		}

		public static GLIconListBox IconList(BaseRenderer renderer, float width, float height)
		{
			return new GLIconListBox(renderer) { Size = new Vector2(width, height), FocusMode = GLFocusMode.All };
		}

		/// <summary>Card grid list: thumbnail, badge, title and detail lines per entry.</summary>
		public static GLCardListBox CardList(BaseRenderer renderer, float width, float height)
		{
			return new GLCardListBox(renderer) { Size = new Vector2(width, height), FocusMode = GLFocusMode.All };
		}

		/// <summary>Composed start-page toolbar: sort/view dropdowns, counts and refresh.</summary>
		public static GLStartToolbar StartToolbar(BaseRenderer renderer, float width)
		{
			return new GLStartToolbar(renderer) { Size = new Vector2(width, 26) };
		}

		/// <summary>Composed route-details panel: tabs, variant, image, description, export and settings.</summary>
		public static GLRouteDetailsPanel RouteDetails(BaseRenderer renderer)
		{
			return new GLRouteDetailsPanel(renderer);
		}

		/// <summary>Composed train-details panel: tabs, selected-train row, image/description and settings.</summary>
		public static GLTrainDetailsPanel TrainDetails(BaseRenderer renderer)
		{
			return new GLTrainDetailsPanel(renderer);
		}

		/// <summary>Composed start-page footer: mode dropdown and Start button.</summary>
		public static GLStartFooter StartFooter(BaseRenderer renderer, float width)
		{
			return new GLStartFooter(renderer) { Size = new Vector2(width, 34) };
		}

		/// <summary>Composed review page: conditions, score rating/log and black-box export.</summary>
		public static GLReviewPanel ReviewPanel(BaseRenderer renderer, float width, float height)
		{
			return new GLReviewPanel(renderer) { Size = new Vector2(width, height) };
		}

		/// <summary>Composed customize-controls page: table, editor and joystick view slot.</summary>
		public static GLControlsPanel ControlsPanel(BaseRenderer renderer, float width, float height)
		{
			return new GLControlsPanel(renderer) { Size = new Vector2(width, height) };
		}

		/// <summary>Composed options page: four scrollable sub-pages of settings sections.</summary>
		public static GLOptionsPanel OptionsPanel(BaseRenderer renderer, float width, float height)
		{
			return new GLOptionsPanel(renderer) { Size = new Vector2(width, height) };
		}

		/// <summary>Composed package-management page: list and install/create wizard panels.</summary>
		public static GLPackagesPanel PackagesPanel(BaseRenderer renderer, float width, float height)
		{
			return new GLPackagesPanel(renderer) { Size = new Vector2(width, height) };
		}

		/// <summary>Plain texture rectangle (for example a preview image).</summary>
		public static GLTextureRect TextureRect(BaseRenderer renderer, float width, float height)
		{
			return new GLTextureRect(renderer) { Size = new Vector2(width, height) };
		}

		public static GLDialog Dialog(BaseRenderer renderer, float width, float height)
		{
			return new GLDialog(renderer) { Size = new Vector2(width, height) };
		}

		public static GLEditableComboBox EditableDropdown(BaseRenderer renderer, IEnumerable<string> items, string text = "", float width = 200f)
		{
			var combo = new GLEditableComboBox(renderer) { Size = new Vector2(width, 28f) };
			if (items != null)
			{
				foreach (string item in items) combo.Items.Add(item);
			}
			combo.Text = text;
			return combo;
		}

		/// <summary>Ready-made folder picker, initialised to the given directory.</summary>
		public static GLDirectoryBrowser DirectoryBrowser(BaseRenderer renderer, string path, float width, float height)
		{
			var browser = new GLDirectoryBrowser(renderer) { Size = new Vector2(width, height) };
			browser.Navigate(path);
			return browser;
		}

		/// <summary>Transparent button with a full outline. Background follows the text colour on hover.</summary>
		public static GLButton GhostButton(BaseRenderer renderer, string text, EventHandler onClick, float width = 120f)
		{
			var button = Button(renderer, text, onClick);
			button.Size = new Vector2(width, 28f);
			button.BackgroundAlpha = 0f;
			button.DrawBorder = true;
			button.BorderTop = button.BorderBottom = button.BorderLeft = button.BorderRight = true;
			button.CornerRadius = 4f;
			return button;
		}

		/// <summary>Transparent, fully outlined button with rounded corners.</summary>
		public static GLButton OutlinedButton(BaseRenderer renderer, string text, EventHandler onClick, float width = 120f)
		{
			return GhostButton(renderer, text, onClick, width);
		}

		/// <summary>Solid button with a lightweight drop shadow.</summary>
		public static GLButton RaisedButton(BaseRenderer renderer, string text, EventHandler onClick, float width = 120f)
		{
			var button = Button(renderer, text, onClick);
			button.Size = new Vector2(width, 28f);
			button.DropShadow = true;
			button.CornerRadius = 4f;
			return button;
		}

		public static GLDivider Divider(BaseRenderer renderer) => new GLDivider(renderer);

		public static GLSectionHeader Section(BaseRenderer renderer, string text) => new GLSectionHeader(renderer, text);

		/// <summary>Godot HSeparator: horizontal dividing line.</summary>
		public static GLHSeparator HSeparator(BaseRenderer renderer) => new GLHSeparator(renderer);

		/// <summary>Godot VSeparator: vertical dividing line.</summary>
		public static GLVSeparator VSeparator(BaseRenderer renderer) => new GLVSeparator(renderer);

		/// <summary>Godot MenuButton: button with a popup menu (add items with AddItem).</summary>
		public static GLMenuButton MenuButton(BaseRenderer renderer, string text)
		{
			return new GLMenuButton(renderer) { Text = text ?? string.Empty };
		}

		/// <summary>Godot SpinBox: numeric edit field with steppers (GLNumericUpDown under its Godot name).</summary>
		public static GLSpinBox SpinBox(BaseRenderer renderer, float value, float minimum, float maximum, float increment, string format = "0.##")
		{
			return new GLSpinBox(renderer)
			{
				Value = value,
				Minimum = minimum,
				Maximum = maximum,
				Increment = increment,
				ValueFormat = format,
				FocusMode = GLFocusMode.All
			};
		}

		/// <summary>Godot OptionButton: button with a dropdown item list (GLDropdown under its Godot name).</summary>
		public static GLOptionButton OptionButton(BaseRenderer renderer, IEnumerable<string> items, int selected)
		{
			var option = new GLOptionButton(renderer) { FocusMode = GLFocusMode.All };
			if (items != null) option.Items.AddRange(items);
			option.SelectedIndex = selected;
			return option;
		}

		/// <summary>Godot CheckButton: button-style toggle checkbox.</summary>
		public static GLCheckButton CheckButton(BaseRenderer renderer, string text, bool value = false)
		{
			return new GLCheckButton(renderer) { Text = text ?? string.Empty, Checked = value, FocusMode = GLFocusMode.All };
		}

		/// <summary>Godot HSlider.</summary>
		public static GLHSlider HSlider(BaseRenderer renderer, double value, double minimum, double maximum, string format = "0.00")
		{
			var slider = new GLHSlider(renderer)
			{
				Minimum = minimum,
				Maximum = maximum,
				ShowValue = true,
				ValueFormat = format,
				FocusMode = GLFocusMode.All
			};
			slider.SetValue(value);
			return slider;
		}

		/// <summary>Godot VSlider.</summary>
		public static GLVSlider VSlider(BaseRenderer renderer, double value, double minimum, double maximum, string format = "0.00")
		{
			var slider = new GLVSlider(renderer)
			{
				Minimum = minimum,
				Maximum = maximum,
				ShowValue = true,
				ValueFormat = format,
				FocusMode = GLFocusMode.All
			};
			slider.SetValue(value);
			return slider;
		}

		/// <summary>Instantiates an editable XML GUI scene (see GLScene). The optional owner receives to="." connection callbacks.</summary>
		public static GLControl Scene(BaseRenderer renderer, string xml, object owner = null)
		{
			return GLScene.Load(xml).Instantiate(renderer, owner);
		}

		/// <summary>Instantiates a shipped premade XML component (ConfirmDialog, FieldRow, SectionCard, ToolbarRow).</summary>
		public static GLControl Premade(BaseRenderer renderer, string name, object owner = null)
		{
			return GLScene.InstantiatePremade(name, renderer, owner);
		}

		/// <summary>Deep-clones a control tree (Godot duplicate()). Events are not copied; rewire on the clone.</summary>
		public static GLControl Duplicate(GLControl source) => GLScene.Duplicate(source);

		/// <summary>Assigns a Godot Theme resource to this control's subtree and returns the control.</summary>
		public static T WithTheme<T>(this T control, GLThemeResource theme) where T : GLControl
		{
			control.Theme = theme;
			return control;
		}
	}
}
