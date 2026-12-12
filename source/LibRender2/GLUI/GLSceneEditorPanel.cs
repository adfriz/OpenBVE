//Simplified BSD License (BSD-2-Clause)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>Arguments for <see cref="GLSceneEditorPanel.LoadFailed"/>.</summary>
	public sealed class GLSceneEditorLoadFailedEventArgs : EventArgs
	{
		public string Path;
		public Exception Error;
	}

	/// <summary>
	/// Gum-tool-style scene editor host: live preview of a GLScene file, a node-tree inspector,
	/// a property grid for the selected node (applied through the same property parsing as XML),
	/// hot reload when the file changes on disk, and Save back to editable XML via
	/// <see cref="GLScene.Save"/>. Hosts call <see cref="OpenFile"/>; reloads also poll automatically
	/// on every Draw (plus <see cref="PollHotReload"/> for non-drawing hosts/tests).
	/// </summary>
	public sealed class GLSceneEditorPanel : GLPanelContainer
	{
		private readonly GLDropdown fileDropdown;
		private readonly List<string> fileDropdownPaths = new List<string>();
		private readonly GLLabel statusLabel;
		private readonly GLTree nodeTree;
		private readonly GLTree shelfTree;
		private readonly GLPanel shelfPreview;
		private readonly GLButton shelfInsertButton;
		private string shelfPendingType;
		private bool shelfPendingIsComponent;
		private readonly Dictionary<string, Texture> iconCache = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);
		private HashSet<string> availableIcons;
		private string iconsDirectory;
		private bool iconsProbed;
		private readonly GLScrollContainer previewScroll;
		private readonly GLPanel previewViewport;
		private readonly GLVBoxContainer propertiesList;
		private GLVBoxContainer leftColumn;
		private GLPanelContainer shelfPanel;
		private GLPanelContainer treePanel;
		private GLPanelContainer previewPanel;
		private GLPanelContainer propertiesPanel;
		private GLScrollContainer propertiesScroll;
		private int dragSplitter;
		private int hoverSplitter;
		private Vector2 splitterStartPoint;
		private Vector2 splitterStartMin;
		private int insertCounter;
		private Vector2 fitViewportSize;
		private bool fitViewportApplied;

		private string filePath;
		private long lastWriteTicks;
		private GLControl previewRoot;
		private string selectedIndexPath;

		/// <summary>Emitted after a scene (re)loaded successfully into the preview.</summary>
		public EventHandler SceneLoaded;
		/// <summary>Emitted when loading/reloading fails; the previous preview (if any) stays on screen.</summary>
		public EventHandler<GLSceneEditorLoadFailedEventArgs> LoadFailed;

		/// <summary>Optional connection owner for scene to="." connections. When null (default), preview instantiation tolerates missing owners/methods and those connections stay inert; previews are for layout/property editing.</summary>
		public object SceneOwner;

		/// <summary>The file currently being edited, or null.</summary>
		public string FilePath => filePath;

		/// <summary>The live preview tree root, or null when nothing loaded.</summary>
		public GLControl PreviewRoot => previewRoot;

		/// <summary>The node currently selected in the tree inspector, or null.</summary>
		public GLControl SelectedNode { get; private set; }

		/// <summary>Whether canvas drags/resizes snap to the 10px grid (Gum-style snap-to-grid; canvas grid lines are every 20px).</summary>
		public bool SnapToGrid = true;

		public GLSceneEditorPanel(BaseRenderer renderer) : base(renderer)
		{
			Padding = 8f;
			var column = new GLVBoxContainer(renderer) { Spacing = 6f };
			AddChild(column);

			var toolbar = GLUI.Row(renderer, 6f);
			// Scene picker: built-in shipped scenes (GLUI\Scenes) + the Settings panel file.
			// Replaces the old read-only path label; nothing is auto-loaded silently any more.
			fileDropdown = new GLDropdown(renderer);
			GLUI.ExpandHorizontal(fileDropdown);
			fileDropdown.SelectionChanged += (s, e) =>
			{
				if (fileDropdown.SelectedIndex >= 0 && fileDropdown.SelectedIndex < fileDropdownPaths.Count)
				{
					string chosen = fileDropdownPaths[fileDropdown.SelectedIndex];
					if (!string.IsNullOrEmpty(chosen)) OpenFile(chosen);
				}
			};
			toolbar.AddChild(fileDropdown);
			var reloadButton = new GLButton(renderer) { Text = "Reload" };
			reloadButton.OnClick += (s, e) => Reload();
			var saveButton = new GLButton(renderer) { Text = "Save" };
			saveButton.OnClick += (s, e) => Save();
			toolbar.AddChild(reloadButton);
			toolbar.AddChild(saveButton);
			column.AddChild(toolbar);

			statusLabel = GLUI.Label(renderer, "Open a scene file to preview and edit it.");
			column.AddChild(statusLabel);

			var mainRow = GLUI.Row(renderer, 6f);
			mainRow.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			column.AddChild(mainRow);

			leftColumn = new GLVBoxContainer(renderer) { Spacing = 6f };
			leftColumn.CustomMinimumSize = new Vector2(220f, 0f);
			leftColumn.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			mainRow.AddChild(leftColumn);

			// Component library (Gum-style element tree): grouped Components/Controls tree with a live
			// preview of the selected entry. Click selects + previews; double-click or Insert adds it
			// to the selected container (or the preview root). Sits in its own titled panel.
			var shelfColumn = new GLVBoxContainer(renderer) { Spacing = 4f };
			shelfPreview = new GLPanel(renderer) { CustomMinimumSize = new Vector2(0f, 72f), CornerRadius = 4f, BorderThickness = 1f };
			shelfPreview.ClipChildren = true;
			shelfColumn.AddChild(shelfPreview);
			shelfTree = new GLTree(renderer);
			shelfTree.CustomMinimumSize = new Vector2(0f, 168f);
			shelfTree.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			shelfTree.ItemSelected += (s, e) => OnShelfItemSelected();
			shelfTree.ItemActivated += (s, e) => InsertShelfSelection();
			shelfColumn.AddChild(shelfTree);
			shelfInsertButton = new GLButton(renderer) { Text = "Insert" };
			shelfInsertButton.OnClick += (s, e) => InsertShelfSelection();
			shelfColumn.AddChild(shelfInsertButton);
			shelfPanel = SectionPanel(renderer, "Components", shelfColumn);
			shelfPanel.CustomMinimumSize = new Vector2(0f, 150f);
			leftColumn.AddChild(shelfPanel);
			RefreshComponentShelf();

			nodeTree = new GLTree(renderer);
			nodeTree.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			nodeTree.ItemSelected += (s, e) => OnNodeSelected();
			treePanel = SectionPanel(renderer, "Scene tree", nodeTree);
			treePanel.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			leftColumn.AddChild(treePanel);

			previewScroll = new GLScrollContainer(renderer);
			previewScroll.Padding = 24f; // reserved top/left ruler bands (Gum-tool style)
			previewScroll.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
			previewScroll.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			previewViewport = new CanvasViewport(renderer);
			previewViewport.CornerRadius = 4f;
			previewViewport.BorderThickness = 1.5f;
			previewViewport.SetThemeBackground(CanvasColor);
			previewScroll.AddChild(previewViewport);
			previewPanel = SectionPanel(renderer, "Canvas", previewScroll);
			previewPanel.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
			previewPanel.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			mainRow.AddChild(previewPanel);

			propertiesScroll = new GLScrollContainer(renderer);
			propertiesScroll.CustomMinimumSize = new Vector2(290f, 0f);
			propertiesScroll.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			propertiesList = new GLVBoxContainer(renderer) { Spacing = 4f };
			propertiesScroll.AddChild(propertiesList);
			propertiesPanel = SectionPanel(renderer, "Properties", propertiesScroll);
			propertiesPanel.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			mainRow.AddChild(propertiesPanel);
			RefreshFileDropdown();
		}

		/// <summary>Wraps a region in a titled panel so editor areas (shelf, tree, canvas, properties) are visually separated.</summary>
		private static GLPanelContainer SectionPanel(BaseRenderer renderer, string title, GLControl content)
		{
			// Launcher-card treatment: card background, visible border, rounded corners and a soft
			// shadow so the pane separates from the window panel behind it (border defaults to 0 = invisible).
			var panel = new GLPanelContainer(renderer) { Padding = 8f, CornerRadius = 8f, BorderThickness = 1.5f, DropShadow = true };
			panel.SetPanelThemeBackground(() => GLTheme.CardBackground);
			var column = new GLVBoxContainer(renderer) { Spacing = 4f };
			// Same section-header treatment as the launcher's grouped sections.
			var header = new GLSectionHeader(renderer, title);
			header.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
			column.AddChild(header);
			content.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			column.AddChild(content);
			panel.AddChild(column);
			return panel;
		}

		/// <summary>Settings-folder glui-actions.xml path (the live game panel file), or null when no file system is attached.</summary>
		private string GetSettingsActionsPath()
		{
			try
			{
				string folder = Renderer != null && Renderer.fileSystem != null ? Renderer.fileSystem.SettingsFolder : null;
				return string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, "glui-actions.xml");
			}
			catch
			{
				return null;
			}
		}

		/// <summary>Rebuilds the toolbar scene dropdown: shipped built-in scenes first, then the Settings panel file when present.</summary>
		private void RefreshFileDropdown()
		{
			fileDropdown.Items.Clear();
			fileDropdownPaths.Clear();
			string scenesDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GLUI", "Scenes");
			if (Directory.Exists(scenesDir))
			{
				string[] files = Directory.GetFiles(scenesDir, "*.xml");
				Array.Sort(files, StringComparer.OrdinalIgnoreCase);
				foreach (string file in files)
				{
					fileDropdownPaths.Add(file);
					fileDropdown.Items.Add(Path.GetFileName(file) + " (built-in)");
				}
			}
			string settingsFile = GetSettingsActionsPath();
			if (settingsFile != null && File.Exists(settingsFile))
			{
				fileDropdownPaths.Add(settingsFile);
				fileDropdown.Items.Add("glui-actions.xml (Settings)");
			}
			if (fileDropdownPaths.Count == 0)
			{
				fileDropdownPaths.Add(null);
				fileDropdown.Items.Add("(no scenes)");
			}
			fileDropdown.SelectedIndex = 0;
		}

		private void SelectFileInDropdown(string path)
		{
			int index = fileDropdownPaths.FindIndex(p => p != null && string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
			if (index < 0)
			{
				fileDropdownPaths.Insert(0, path);
				fileDropdown.Items.Insert(0, Path.GetFileName(path));
				index = 0;
			}
			fileDropdown.SelectedIndex = index;
		}

		/// <summary>Opens (and previews) a scene file. Returns false and reports the error when loading fails.</summary>
		public bool OpenFile(string path)
		{
			if (string.IsNullOrEmpty(path)) return false;
			filePath = path;
			SelectFileInDropdown(path);
			return Reload();
		}

		/// <summary>Reloads the current file into the preview, preserving the tree selection. Keeps the last good preview on failure.</summary>
		public bool Reload()
		{
			if (string.IsNullOrEmpty(filePath)) return false;
			try
			{
				GLControl loaded = GLScene.LoadFromFile(filePath).Instantiate(Renderer, SceneOwner, true);
				lastWriteTicks = File.Exists(filePath) ? File.GetLastWriteTimeUtc(filePath).Ticks : 0;
				SetPreviewRoot(loaded);
				SetStatus("Loaded " + Path.GetFileName(filePath), false);
				SceneLoaded?.Invoke(this, EventArgs.Empty);
				return true;
			}
			catch (Exception ex)
			{
				// Remember the failing file's timestamp so Draw polling does not retry every frame.
				if (File.Exists(filePath)) lastWriteTicks = File.GetLastWriteTimeUtc(filePath).Ticks;
				SetStatus("Load failed: " + ex.Message, true);
				LoadFailed?.Invoke(this, new GLSceneEditorLoadFailedEventArgs { Path = filePath, Error = ex });
				return false;
			}
		}

		/// <summary>Hot-reload check: reloads when the file's write time changed since the last load. Returns true when a reload happened.</summary>
		public bool PollHotReload()
		{
			if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;
			long ticks = File.GetLastWriteTimeUtc(filePath).Ticks;
			if (ticks == lastWriteTicks) return false;
			return Reload();
		}

		/// <summary>Saves the live preview tree back to the current file as editable scene XML.</summary>
		public bool Save()
		{
			if (previewRoot == null || string.IsNullOrEmpty(filePath))
			{
				SetStatus("Nothing to save.", true);
				return false;
			}
			try
			{
				File.WriteAllText(filePath, GLScene.Save(previewRoot));
				lastWriteTicks = File.GetLastWriteTimeUtc(filePath).Ticks;
				SetStatus("Saved " + Path.GetFileName(filePath), false);
				return true;
			}
			catch (Exception ex)
			{
				SetStatus("Save failed: " + ex.Message, true);
				return false;
			}
		}

		/// <summary>Hot reload polls on every draw so any host shows edits without timers.</summary>
		public override void Draw()
		{
			PollHotReload();
			base.Draw();
			DrawSelectionOutline();
			DrawRulers();
			DrawSplitters();
		}

		/// <summary>After the normal layout, keeps the canvas surface sized to the visible scroll area.</summary>
		public override void PerformLayout()
		{
			base.PerformLayout();
			FitPreviewViewport();
		}

		/// <summary>
		/// Sizes the preview: the scene root keeps its own size (XML size / minimum, with a usable
		/// floor so fill layouts preview properly) on a canvas surface that fills the visible
		/// scroll area when the root is smaller, so the canvas grid stays visible around it.
		/// </summary>
		private void FitPreviewViewport()
		{
			if (previewRoot == null || previewViewport == null || IsLayoutSuspended) return;
			Vector2 min = previewRoot.GetCombinedMinimumSize();
			var rootSize = new Vector2(Math.Max(Math.Max(previewRoot.Size.X, min.X), 560.0), Math.Max(Math.Max(previewRoot.Size.Y, min.Y), 360.0));
			Vector2 size = rootSize;
			if (previewScroll != null)
			{
				// Visible canvas area (inside the ruler-band padding and scrollbar). The scroll
				// container re-sizes the viewport child to its inner width each layout, so the
				// desired size must be compared against the cache below, not the live rect:
				// assigning every layout re-dirtied the whole tree and fought the scroll sort.
				double availW = previewScroll.Size.X - previewScroll.Padding * 2.0 - previewScroll.ScrollbarWidth;
				double availH = previewScroll.Size.Y - previewScroll.Padding * 2.0;
				if (availW > 0) size.X = Math.Max(size.X, availW);
				if (availH > 0) size.Y = Math.Max(size.Y, availH);
			}
			if (fitViewportApplied && size == fitViewportSize && previewRoot.Size == rootSize) return;
			previewRoot.Size = rootSize;
			previewViewport.Size = size;
			previewViewport.CustomMinimumSize = size;
			fitViewportSize = size;
			fitViewportApplied = true;
		}

		/// <summary>Canvas surface colour derived from the panel background: darker on light themes, lighter on dark themes.</summary>
		private static Color128 CanvasColor()
		{
			Color128 panel = GLTheme.PanelBackground;
			float luminance = 0.299f * panel.R + 0.587f * panel.G + 0.114f * panel.B;
			float factor = luminance > 0.5f ? 0.80f : 2.6f;
			return new Color128(Math.Min(1f, panel.R * factor), Math.Min(1f, panel.G * factor), Math.Min(1f, panel.B * factor), panel.A);
		}

		/// <summary>The editor canvas surface: panel background plus a subtle measurement grid behind the preview root.</summary>
		private sealed class CanvasViewport : GLPanel
		{
			internal CanvasViewport(BaseRenderer renderer) : base(renderer)
			{
			}

			public override void DrawBackground()
			{
				base.DrawBackground();
				if (Renderer == null || Renderer.Rectangle == null) return;
				Vector2 origin = GlobalLocation;
				Color128 minor = GLTheme.WithAlpha(GLTheme.Text, 0.07f);
				Color128 major = GLTheme.WithAlpha(GLTheme.Text, 0.15f);
				for (int step = 1; step * 20f < Size.X - 1f; step++)
					Renderer.Rectangle.Draw(null, new Vector2(origin.X + step * 20f, origin.Y + 1f), new Vector2(1f, Size.Y - 2f), step % 5 == 0 ? major : minor);
				for (int step = 1; step * 20f < Size.Y - 1f; step++)
					Renderer.Rectangle.Draw(null, new Vector2(origin.X + 1f, origin.Y + step * 20f), new Vector2(Size.X - 2f, 1f), step % 5 == 0 ? major : minor);
			}
		}

		// --- Component shelf ---

		private static readonly string[] CommonControlTypes =
		{
			"Button", "Label", "TextField", "CheckBox", "Toggle", "Dropdown",
			"HSlider", "ScrubControl", "ProgressBar", "NumericUpDown",
			"PanelContainer", "VBoxContainer", "HBoxContainer", "ScrollContainer", "TextureRect"
		};

		// --- Godot editor icons (MIT licensed; see GLUI/Icons/ATTRIBUTION.txt) ---

		private string GetIconsDirectory()
		{
			if (!iconsProbed)
			{
				iconsProbed = true;
				string candidate = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GLUI", "Icons");
				if (Directory.Exists(candidate)) iconsDirectory = candidate;
			}
			return iconsDirectory;
		}

		private HashSet<string> GetAvailableIcons()
		{
			if (availableIcons == null)
			{
				availableIcons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				string dir = GetIconsDirectory();
				if (dir != null)
				{
					foreach (string file in Directory.GetFiles(dir, "*.png")) availableIcons.Add(Path.GetFileNameWithoutExtension(file));
				}
			}
			return availableIcons;
		}

		/// <summary>Maps a GLUI control name to its Godot icon name (alias first, then shipped file, else null).</summary>
		private string ResolveIconName(string rawName)
		{
			if (string.IsNullOrEmpty(rawName)) return null;
			string name = rawName.StartsWith("GL") ? rawName.Substring(2) : rawName;
			switch (name)
			{
				case "TextField": return "LineEdit";
				case "Toggle": return "CheckButton";
				case "Dropdown": return "OptionButton";
				case "ScrubControl": return "HSlider";
				case "NumericUpDown": return "SpinBox";
				case "MultilineTextbox": return "TextEdit";
				case "ImageViewerPanel": return "TextureRect";
			}
			return GetAvailableIcons().Contains(name) ? name : null;
		}

		/// <summary>Godot icon name for a control type: exact/alias match on the type or a base type, else the generic Control icon.</summary>
		private string GodotIconName(Type type)
		{
			for (Type current = type; current != null && current != typeof(object); current = current.BaseType)
			{
				string resolved = ResolveIconName(current.Name);
				if (resolved != null) return resolved;
			}
			return "Control";
		}

		private Texture GetIcon(string iconName)
		{
			if (string.IsNullOrEmpty(iconName)) return null;
			Texture cached;
			if (iconCache.TryGetValue(iconName, out cached)) return cached;
			Texture result = null;
			try
			{
				string dir = GetIconsDirectory();
				string path = dir != null ? Path.Combine(dir, iconName + ".png") : null;
				// Decode-only registration: icons are first requested from the panel constructor,
				// possibly before a GL context is current. Rectangle.Draw loads on first use.
				if (path != null && File.Exists(path) && Renderer != null && Renderer.currentHost != null)
					Renderer.currentHost.RegisterTexture(path, TextureParameters.NoChange, out result, false);
			}
			catch
			{
				result = null;
			}
			iconCache[iconName] = result;
			return result;
		}

		private sealed class ShelfEntry
		{
			public string TypeName;
			public bool IsComponent;
		}

		private void RefreshComponentShelf()
		{
			shelfTree.Clear();
			shelfPendingType = null;
			UpdateShelfPreview();
			var componentNames = GLScene.ComponentNames;
			if (componentNames.Count > 0)
			{
				GLTreeItem componentsRoot = shelfTree.AddItem("Components");
				componentsRoot.Icon = GetIcon("PackedScene");
				foreach (string componentName in componentNames)
				{
					GLTreeItem item = shelfTree.AddItem(componentName, componentsRoot);
					item.Tag = new ShelfEntry { TypeName = componentName, IsComponent = true };
					item.Icon = GetIcon("PackedScene");
				}
			}
			GLTreeItem controlsRoot = shelfTree.AddItem("Controls");
			controlsRoot.Icon = GetIcon("Control");
			foreach (string typeName in CommonControlTypes)
			{
				GLTreeItem item = shelfTree.AddItem(typeName, controlsRoot);
				item.Tag = new ShelfEntry { TypeName = typeName, IsComponent = false };
				item.Icon = GetIcon(ResolveIconName(typeName) ?? "Control");
			}
		}

		private void OnShelfItemSelected()
		{
			ShelfEntry entry = shelfTree.SelectedItem != null ? shelfTree.SelectedItem.Tag as ShelfEntry : null;
			shelfPendingType = entry != null ? entry.TypeName : null;
			shelfPendingIsComponent = entry != null && entry.IsComponent;
			UpdateShelfPreview();
		}

		private void InsertShelfSelection()
		{
			if (string.IsNullOrEmpty(shelfPendingType))
			{
				SetStatus("Select a component or control first.", true);
				return;
			}
			InsertControl(shelfPendingType, shelfPendingIsComponent);
		}

		/// <summary>Shows a live instance of the pending shelf entry in the preview strip (sample text filled in).</summary>
		private void UpdateShelfPreview()
		{
			while (shelfPreview.GetChildren().Count > 0) shelfPreview.RemoveChild(shelfPreview.GetChildren()[0]);
			if (string.IsNullOrEmpty(shelfPendingType)) return;
			GLControl control;
			try
			{
				control = shelfPendingIsComponent ? GLScene.InstantiateComponent(shelfPendingType, Renderer) : GLScene.CreateRegistered(shelfPendingType, Renderer);
			}
			catch
			{
				return;
			}
			if (control == null) return;
			SetSampleText(control, shelfPendingType);
			Vector2 min = control.GetCombinedMinimumSize();
			bool isContainer = control is GLContainer;
			double w = Math.Min(Math.Max(min.X, isContainer ? 120.0 : 150.0), 176.0);
			double h = Math.Min(Math.Max(min.Y, isContainer ? 48.0 : 26.0), 56.0);
			control.Size = new Vector2(w, h);
			control.Location = new Vector2(8f, 8f);
			shelfPreview.AddChild(control);
		}

		private static void SetSampleText(GLControl control, string text)
		{
			Type type = control.GetType();
			PropertyInfo property = type.GetProperty("Text", BindingFlags.Public | BindingFlags.Instance);
			if (property != null && property.CanWrite && property.PropertyType == typeof(string))
			{
				property.SetValue(control, text, null);
				return;
			}
			FieldInfo field = type.GetField("Text", BindingFlags.Public | BindingFlags.Instance);
			if (field != null && !field.IsInitOnly && field.FieldType == typeof(string)) field.SetValue(control, text);
		}

		private static string GetSampleText(GLControl node)
		{
			Type type = node.GetType();
			PropertyInfo property = type.GetProperty("Text", BindingFlags.Public | BindingFlags.Instance);
			if (property != null && property.CanRead && property.PropertyType == typeof(string)) return property.GetValue(node, null) as string;
			FieldInfo field = type.GetField("Text", BindingFlags.Public | BindingFlags.Instance);
			if (field != null && field.FieldType == typeof(string)) return field.GetValue(node) as string;
			return null;
		}

		private static string TruncateText(string text, int max) => text.Length <= max ? text : text.Substring(0, max - 3) + "...";

		private void InsertControl(string typeName, bool isComponent)
		{
			if (previewRoot == null)
			{
				SetStatus("Load a scene first.", true);
				return;
			}
			GLContainer parent = SelectedNode as GLContainer;
			if (parent == null) parent = previewRoot as GLContainer;
			if (parent == null)
			{
				SetStatus("Select a container node to insert into.", true);
				return;
			}
			GLControl control;
			try
			{
				control = isComponent ? GLScene.InstantiateComponent(typeName, Renderer) : GLScene.CreateRegistered(typeName, Renderer);
			}
			catch (Exception ex)
			{
				SetStatus("Insert failed for " + typeName + ": " + ex.Message, true);
				return;
			}
			if (control == null)
			{
				SetStatus("Could not create " + typeName + ".", true);
				return;
			}
			control.Name = MakeUniqueName(typeName);
			Vector2 min = control.GetCombinedMinimumSize();
			bool isContainer = control is GLContainer;
			control.Size = new Vector2(Math.Max(min.X, isContainer ? 200.0 : 160.0), Math.Max(min.Y, isContainer ? 120.0 : 24.0));
			if (!parent.IsSortingContainer) control.Location = new Vector2(20f, 20f);
			parent.AddChild(control);
			RebuildNodeTree();
			SelectNode(control);
			PerformLayout();
			SetStatus("Inserted " + typeName + " (\"" + control.Name + "\")", false);
		}

		private string MakeUniqueName(string typeName)
		{
			var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			CollectNames(previewRoot, used);
			string candidate;
			do
			{
				insertCounter++;
				candidate = typeName + insertCounter;
			}
			while (used.Contains(candidate));
			return candidate;
		}

		private static void CollectNames(GLControl node, HashSet<string> used)
		{
			if (node == null) return;
			if (!string.IsNullOrEmpty(node.Name)) used.Add(node.Name);
			GLContainer container = node as GLContainer;
			if (container == null) return;
			foreach (GLControl child in container.GetChildren()) CollectNames(child, used);
		}

		// --- Canvas direct manipulation: click to select, drag to move (plain-parented nodes) ---

		private GLControl dragNode;
		private Vector2 dragStartPoint;
		private Vector2 dragStartLocation;
		private bool draggingPreviewNode;
		private GLControl resizingNode;
		private int resizeHandle;
		private Vector2 resizeStartPoint;
		private Vector2 resizeStartLocation;
		private Vector2 resizeStartSize;

		public override void MouseDown(int x, int y)
		{
			// Panel splitters: drag the borders between shelf/tree/canvas/properties.
			int splitter;
			if (TryHitSplitter(x, y, out splitter))
			{
				dragSplitter = splitter;
				splitterStartPoint = new Vector2(x, y);
				splitterStartMin = splitter == 1 ? leftColumn.CustomMinimumSize : splitter == 2 ? propertiesScroll.CustomMinimumSize : shelfPanel.CustomMinimumSize;
				return;
			}
			// Gum-style resize handles on the current selection win over click-select/drag-move.
			int handle;
			if (TryHitResizeHandle(x, y, out handle))
			{
				resizingNode = SelectedNode;
				resizeHandle = handle;
				resizeStartPoint = new Vector2(x, y);
				resizeStartLocation = resizingNode.Location;
				resizeStartSize = resizingNode.Size;
				return;
			}
			GLControl hit;
			if (TryHitPreview(x, y, out hit))
			{
				SelectNode(hit);
				if (CanDragOnCanvas(hit))
				{
					draggingPreviewNode = true;
					dragNode = hit;
					dragStartPoint = new Vector2(x, y);
					dragStartLocation = hit.Location;
				}
				return;
			}
			base.MouseDown(x, y);
		}

		public override void MouseMove(int x, int y)
		{
			if (dragSplitter != 0)
			{
				if (dragSplitter == 1)
					leftColumn.CustomMinimumSize = new Vector2(Math.Max(140.0, splitterStartMin.X + (x - splitterStartPoint.X)), splitterStartMin.Y);
				else if (dragSplitter == 2)
					propertiesScroll.CustomMinimumSize = new Vector2(Math.Max(200.0, splitterStartMin.X - (x - splitterStartPoint.X)), splitterStartMin.Y);
				else
					shelfPanel.CustomMinimumSize = new Vector2(splitterStartMin.X, Math.Max(110.0, splitterStartMin.Y + (y - splitterStartPoint.Y)));
				PerformLayout();
				return;
			}
			if (!draggingPreviewNode && resizingNode == null)
			{
				int hover;
				hoverSplitter = TryHitSplitter(x, y, out hover) ? hover : 0;
			}
			if (resizingNode != null)
			{
				float dx = x - (float)resizeStartPoint.X;
				float dy = y - (float)resizeStartPoint.Y;
				Vector2 loc = resizeStartLocation;
				Vector2 size = resizeStartSize;
				if ((resizeHandle & 4) != 0) size.X = resizeStartSize.X + dx;
				if ((resizeHandle & 1) != 0) { loc.X = resizeStartLocation.X + dx; size.X = resizeStartSize.X - dx; }
				if ((resizeHandle & 8) != 0) size.Y = resizeStartSize.Y + dy;
				if ((resizeHandle & 2) != 0) { loc.Y = resizeStartLocation.Y + dy; size.Y = resizeStartSize.Y - dy; }
				size = new Vector2(Math.Max(8.0, size.X), Math.Max(8.0, size.Y));
				if (SnapToGrid)
				{
					loc = new Vector2(SnapValue(loc.X), SnapValue(loc.Y));
					size = new Vector2(Math.Max(8.0, SnapValue(size.X)), Math.Max(8.0, SnapValue(size.Y)));
				}
				resizingNode.Location = loc;
				resizingNode.Size = size;
				return;
			}
			if (draggingPreviewNode && dragNode != null)
			{
				Vector2 loc = new Vector2(
					dragStartLocation.X + (x - dragStartPoint.X),
					dragStartLocation.Y + (y - dragStartPoint.Y));
				if (SnapToGrid) loc = new Vector2(SnapValue(loc.X), SnapValue(loc.Y));
				dragNode.Location = loc;
				return;
			}
			base.MouseMove(x, y);
		}

		public override void MouseUp(int x, int y)
		{
			if (dragSplitter != 0)
			{
				dragSplitter = 0;
				return;
			}
			if (resizingNode != null)
			{
				resizingNode = null;
				return;
			}
			if (draggingPreviewNode)
			{
				draggingPreviewNode = false;
				dragNode = null;
				return;
			}
			base.MouseUp(x, y);
		}

		private bool TryHitPreview(int x, int y, out GLControl hit)
		{
			hit = null;
			if (previewRoot == null || previewScroll == null) return false;
			Vector2 origin = previewScroll.GlobalLocation;
			if (x < origin.X || x >= origin.X + previewScroll.Size.X || y < origin.Y || y >= origin.Y + previewScroll.Size.Y) return false;
			hit = HitTestPreview(previewRoot, x, y) ?? previewRoot;
			return true;
		}

		private static GLControl HitTestPreview(GLControl node, int x, int y)
		{
			GLContainer container = node as GLContainer;
			if (container != null)
			{
				var children = container.GetChildren();
				for (int i = children.Count - 1; i >= 0; i--)
				{
					GLControl child = children[i];
					if (child != null && child.IsVisible && child.HitTest(x, y))
					{
						return HitTestPreview(child, x, y);
					}
				}
			}
			return node;
		}

		private bool CanDragOnCanvas(GLControl node)
		{
			if (node == null || ReferenceEquals(node, previewRoot) || node.Parent == null) return false;
			GLContainer parent = node.Parent as GLContainer;
			// Container-managed children get their rect from the parent sort; dragging would fight it.
			return parent == null || !parent.IsSortingContainer;
		}

		private void DrawSelectionOutline()
		{
			if (previewRoot == null || Renderer == null || Renderer.Rectangle == null) return;
			// Gum-style dotted canvas boundary around the scene root, always visible.
			DrawDottedRect(previewRoot.GetGlobalRect(), GLTheme.WithAlpha(GLTheme.DimmedText, 0.85f));
			if (SelectedNode == null) return;
			GLRect rect = SelectedNode.GetGlobalRect();
			Vector2 origin = previewScroll.GlobalLocation;
			if (rect.Position.X + rect.Size.X < origin.X || rect.Position.X > origin.X + previewScroll.Size.X
				|| rect.Position.Y + rect.Size.Y < origin.Y || rect.Position.Y > origin.Y + previewScroll.Size.Y) return;
			Color128 color = GLTheme.Accent;
			float t = 2f;
			Renderer.Rectangle.Draw(null, rect.Position, new Vector2(rect.Size.X, t), color);
			Renderer.Rectangle.Draw(null, new Vector2(rect.Position.X, rect.Position.Y + rect.Size.Y - t), new Vector2(rect.Size.X, t), color);
			Renderer.Rectangle.Draw(null, rect.Position, new Vector2(t, rect.Size.Y), color);
			Renderer.Rectangle.Draw(null, new Vector2(rect.Position.X + rect.Size.X - t, rect.Position.Y), new Vector2(t, rect.Size.Y), color);
			// Resize handles (Gum-style) for freely-positioned nodes.
			if (CanDragOnCanvas(SelectedNode))
			{
				foreach (Vector2 center in GetHandleCenters(rect))
				{
					Renderer.Rectangle.Draw(null, new Vector2(center.X - 4f, center.Y - 4f), new Vector2(8f, 8f), Color128.White);
					Renderer.Rectangle.Draw(null, new Vector2(center.X - 3f, center.Y - 3f), new Vector2(6f, 6f), color);
				}
			}
		}

		// Handle flags: 1=West, 2=North, 4=East, 8=South. Centers in NW,N,NE,E,SE,S,SW,W order.
		private static readonly int[] HandleFlags = { 3, 2, 6, 4, 12, 8, 9, 1 };

		private static Vector2[] GetHandleCenters(GLRect rect)
		{
			float x = (float)rect.Position.X, y = (float)rect.Position.Y;
			float w = (float)rect.Size.X, h = (float)rect.Size.Y;
			return new[]
			{
				new Vector2(x, y), new Vector2(x + w / 2f, y), new Vector2(x + w, y),
				new Vector2(x + w, y + h / 2f), new Vector2(x + w, y + h), new Vector2(x + w / 2f, y + h),
				new Vector2(x, y + h), new Vector2(x, y + h / 2f)
			};
		}

		private bool TryHitResizeHandle(int x, int y, out int handle)
		{
			handle = 0;
			if (SelectedNode == null || !CanDragOnCanvas(SelectedNode)) return false;
			Vector2[] centers = GetHandleCenters(SelectedNode.GetGlobalRect());
			for (int i = 0; i < centers.Length; i++)
			{
				if (Math.Abs(x - centers[i].X) <= 6f && Math.Abs(y - centers[i].Y) <= 6f)
				{
					handle = HandleFlags[i];
					return true;
				}
			}
			return false;
		}

		private static double SnapValue(double value) => Math.Round(value / 10.0) * 10.0;

		private void DrawDottedRect(GLRect rect, Color128 color)
		{
			const float dash = 6f, gap = 5f, t = 1.5f;
			float x0 = (float)rect.Position.X, y0 = (float)rect.Position.Y;
			float x1 = x0 + (float)rect.Size.X, y1 = y0 + (float)rect.Size.Y;
			for (float x = x0; x < x1; x += dash + gap)
			{
				float len = Math.Min(dash, x1 - x);
				Renderer.Rectangle.Draw(null, new Vector2(x, y0), new Vector2(len, t), color);
				Renderer.Rectangle.Draw(null, new Vector2(x, y1 - t), new Vector2(len, t), color);
			}
			for (float y = y0; y < y1; y += dash + gap)
			{
				float len = Math.Min(dash, y1 - y);
				Renderer.Rectangle.Draw(null, new Vector2(x0, y), new Vector2(t, len), color);
				Renderer.Rectangle.Draw(null, new Vector2(x1 - t, y), new Vector2(t, len), color);
			}
		}

		/// <summary>Gum-style fixed rulers in the scroll padding bands (top/left), measuring canvas coordinates.</summary>
		private void DrawRulers()
		{
			if (previewScroll == null || previewViewport == null || Renderer == null || Renderer.Rectangle == null) return;
			float band = previewScroll.Padding;
			if (band <= 0) return;
			float tlx = (float)previewScroll.GlobalLocation.X, tly = (float)previewScroll.GlobalLocation.Y;
			float w = (float)previewScroll.Size.X, h = (float)previewScroll.Size.Y;
			if (w <= 0 || h <= 0) return;
			Color128 bandBg = GLTheme.PanelBackground;
			Renderer.Rectangle.Draw(null, new Vector2(tlx, tly), new Vector2(w, band), bandBg);
			Renderer.Rectangle.Draw(null, new Vector2(tlx, tly + band), new Vector2(band, h - band), bandBg);
			Color128 tickColor = GLTheme.WithAlpha(GLTheme.Text, 0.55f);
			Color128 sepColor = GLTheme.WithAlpha(GLTheme.Icon, 0.35f);
			Renderer.Rectangle.Draw(null, new Vector2(tlx, tly + band - 1f), new Vector2(w, 1f), sepColor);
			Renderer.Rectangle.Draw(null, new Vector2(tlx + band - 1f, tly + band), new Vector2(1f, h - band), sepColor);
			float originX = (float)previewViewport.GlobalLocation.X, originY = (float)previewViewport.GlobalLocation.Y;
			bool hasFont = Renderer.Fonts != null && Renderer.Fonts.NormalFont != null;
			// Horizontal ruler: ticks every 20px of canvas, labels every 100px.
			int firstStepX = Math.Max(0, (int)Math.Floor((tlx + band - originX) / 20.0));
			for (int step = firstStepX; ; step++)
			{
				float sx = originX + step * 20f;
				if (sx > tlx + w - 1f) break;
				bool major = step % 5 == 0;
				float tickH = major ? 9f : 5f;
				Renderer.Rectangle.Draw(null, new Vector2(sx, tly + band - tickH), new Vector2(1f, tickH), tickColor);
				if (major && hasFont)
					Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, (step * 20).ToString(), new Vector2(sx + 2f, tly + 3f), OpenBveApi.Graphics.TextAlignment.TopLeft, tickColor);
			}
			// Vertical ruler.
			int firstStepY = Math.Max(0, (int)Math.Floor((tly + band - originY) / 20.0));
			for (int step = firstStepY; ; step++)
			{
				float sy = originY + step * 20f;
				if (sy > tly + h - 1f) break;
				bool major = step % 5 == 0;
				float tickW = major ? 9f : 5f;
				Renderer.Rectangle.Draw(null, new Vector2(tlx + band - tickW, sy), new Vector2(tickW, 1f), tickColor);
				if (major && hasFont)
					Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, (step * 20).ToString(), new Vector2(tlx + 3f, sy + 2f), OpenBveApi.Graphics.TextAlignment.TopLeft, tickColor);
			}
		}

		// --- Panel splitters: drag borders to resize Components/Canvas/Properties and shelf/tree ---

		private bool TryHitSplitter(int x, int y, out int splitter)
		{
			splitter = 0;
			if (leftColumn != null && leftColumn.Size.X > 0)
			{
				float leftRight = (float)(leftColumn.GlobalLocation.X + leftColumn.Size.X);
				if (Math.Abs(x - leftRight) <= 4 && y >= leftColumn.GlobalLocation.Y && y <= leftColumn.GlobalLocation.Y + leftColumn.Size.Y) { splitter = 1; return true; }
			}
			if (previewPanel != null && previewPanel.Size.X > 0)
			{
				float midRight = (float)(previewPanel.GlobalLocation.X + previewPanel.Size.X);
				if (Math.Abs(x - midRight) <= 4 && y >= previewPanel.GlobalLocation.Y && y <= previewPanel.GlobalLocation.Y + previewPanel.Size.Y) { splitter = 2; return true; }
			}
			if (shelfPanel != null && shelfPanel.Size.Y > 0 && leftColumn != null)
			{
				float shelfBottom = (float)(shelfPanel.GlobalLocation.Y + shelfPanel.Size.Y);
				if (Math.Abs(y - shelfBottom) <= 4 && x >= leftColumn.GlobalLocation.X && x <= leftColumn.GlobalLocation.X + leftColumn.Size.X) { splitter = 3; return true; }
			}
			return false;
		}

		private void DrawSplitters()
		{
			if (Renderer == null || Renderer.Rectangle == null) return;
			Color128 normal = GLTheme.WithAlpha(GLTheme.Icon, 0.35f);
			if (leftColumn != null && leftColumn.Size.X > 0)
			{
				float x = (float)(leftColumn.GlobalLocation.X + leftColumn.Size.X) - 1f;
				Renderer.Rectangle.Draw(null, new Vector2(x, (float)leftColumn.GlobalLocation.Y), new Vector2(2f, (float)leftColumn.Size.Y), hoverSplitter == 1 || dragSplitter == 1 ? GLTheme.Accent : normal);
			}
			if (previewPanel != null && previewPanel.Size.X > 0)
			{
				float x = (float)(previewPanel.GlobalLocation.X + previewPanel.Size.X) - 1f;
				Renderer.Rectangle.Draw(null, new Vector2(x, (float)previewPanel.GlobalLocation.Y), new Vector2(2f, (float)previewPanel.Size.Y), hoverSplitter == 2 || dragSplitter == 2 ? GLTheme.Accent : normal);
			}
			if (shelfPanel != null && shelfPanel.Size.Y > 0 && leftColumn != null)
			{
				float y = (float)(shelfPanel.GlobalLocation.Y + shelfPanel.Size.Y) - 1f;
				Renderer.Rectangle.Draw(null, new Vector2((float)leftColumn.GlobalLocation.X, y), new Vector2((float)leftColumn.Size.X, 2f), hoverSplitter == 3 || dragSplitter == 3 ? GLTheme.Accent : normal);
			}
		}

		private void SetPreviewRoot(GLControl loaded)
		{
			while (previewViewport.GetChildren().Count > 0) previewViewport.RemoveChild(previewViewport.GetChildren()[0]);
			previewRoot = loaded;
			if (previewRoot != null)
			{
				previewViewport.AddChild(previewRoot);
				// Canvas sizing lives in FitPreviewViewport (also run from PerformLayout): the root
				// keeps its own size on a canvas surface filling the visible scroll area.
				fitViewportApplied = false;
				FitPreviewViewport();
			}
			RefreshComponentShelf();
			RebuildNodeTree();
			GLControl restore = ResolveIndexPath(selectedIndexPath);
			SelectNode(restore ?? previewRoot);
			PerformLayout();
		}

		private void RebuildNodeTree()
		{
			nodeTree.Clear();
			if (previewRoot == null) return;
			BuildTreeItems(previewRoot, string.Empty, null);
		}

		private void BuildTreeItems(GLControl node, string indexPath, GLTreeItem parentItem)
		{
			string typeName = node.GetType().Name;
			string text;
			if (!string.IsNullOrEmpty(node.Name) && node.Name != typeName)
			{
				text = node.Name + " (" + typeName + ")";
			}
			else
			{
				// Unnamed nodes (common in hand-written XML) read as just the type, plus a text snippet when carried.
				text = typeName;
				string sample = GetSampleText(node);
				if (!string.IsNullOrEmpty(sample)) text += " \"" + TruncateText(sample, 20) + "\"";
			}
			GLTreeItem item = nodeTree.AddItem(text, parentItem);
			item.Tag = indexPath;
			item.Icon = GetIcon(GodotIconName(node.GetType()));
			GLContainer container = node as GLContainer;
			if (container == null) return;
			var children = container.GetChildren();
			for (int i = 0; i < children.Count; i++)
			{
				BuildTreeItems(children[i], indexPath + "/" + i, item);
			}
		}

		private GLControl ResolveIndexPath(string indexPath)
		{
			if (previewRoot == null) return null;
			if (string.IsNullOrEmpty(indexPath)) return previewRoot;
			GLControl current = previewRoot;
			foreach (string segment in indexPath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
			{
				GLContainer container = current as GLContainer;
				if (container == null) return null;
				int index;
				if (!int.TryParse(segment, out index)) return null;
				var children = container.GetChildren();
				if (index < 0 || index >= children.Count) return null;
				current = children[index];
			}
			return current;
		}

		private void SelectNode(GLControl node)
		{
			SelectedNode = node;
			selectedIndexPath = GetIndexPath(node);
			// Reflect the selection in the tree without re-entering OnNodeSelected asymmetrically:
			// setting SelectedItem fires ItemSelected, which re-resolves the same node harmlessly.
			GLTreeItem item = FindTreeItem(nodeTree.Roots, selectedIndexPath);
			if (item != null && !ReferenceEquals(nodeTree.SelectedItem, item)) nodeTree.SelectedItem = item;
			RebuildPropertyList(node);
		}

		private string GetIndexPath(GLControl node)
		{
			if (node == null || ReferenceEquals(node, previewRoot)) return string.Empty;
			var segments = new List<string>();
			for (GLControl current = node; current != null && !ReferenceEquals(current, previewRoot); current = current.Parent)
			{
				GLContainer parent = current.Parent as GLContainer;
				if (parent == null) return string.Empty;
				segments.Add(parent.GetChildren().IndexOf(current).ToString(CultureInfo.InvariantCulture));
			}
			segments.Reverse();
			return "/" + string.Join("/", segments.ToArray());
		}

		private static GLTreeItem FindTreeItem(List<GLTreeItem> items, string indexPath)
		{
			foreach (GLTreeItem item in items)
			{
				if (string.Equals(item.Tag as string, indexPath, StringComparison.Ordinal)) return item;
				GLTreeItem found = FindTreeItem(item.Children, indexPath);
				if (found != null) return found;
			}
			return null;
		}

		private void OnNodeSelected()
		{
			GLTreeItem item = nodeTree.SelectedItem;
			if (item == null) return;
			GLControl node = ResolveIndexPath(item.Tag as string);
			SelectedNode = node;
			selectedIndexPath = item.Tag as string;
			RebuildPropertyList(node);
		}

		private void SetStatus(string text, bool isError)
		{
			statusLabel.Text = TruncateText(text, 120);
			statusLabel.Modulate = isError ? new Color128(1f, 0.55f, 0.55f, 1f) : new Color128(1f, 1f, 1f, 1f);
		}

		// --- Property grid ---

		private void RebuildPropertyList(GLControl node)
		{
			while (propertiesList.GetChildren().Count > 0) propertiesList.RemoveChild(propertiesList.GetChildren()[0]);
			if (node == null)
			{
				propertiesList.AddChild(GLUI.Label(Renderer, "Nothing selected."));
				return;
			}
			// Truncated to the pane width: long type+name labels otherwise overflow the Properties pane.
			propertiesList.AddChild(GLUI.Label(Renderer, TruncateText(node.GetType().Name + (string.IsNullOrEmpty(node.Name) ? string.Empty : " \"" + node.Name + "\""), 36)));
			string currentCategory = null;
			foreach (EditableProperty property in GetEditableProperties(node.GetType()))
			{
				// Gum Variables-tab-style category groups with section headers.
				string category = PropertyCategory(property.Name);
				if (category != currentCategory)
				{
					currentCategory = category;
					var header = new GLSectionHeader(Renderer, category);
					header.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
					propertiesList.AddChild(header);
				}
				propertiesList.AddChild(CreatePropertyRow(node, property));
			}
		}

		private GLControl CreatePropertyRow(GLControl node, EditableProperty property)
		{
			var row = GLUI.Row(Renderer, 6f);
			var label = GLUI.Label(Renderer, property.Name);
			label.CustomMinimumSize = new Vector2(110f, 0f);
			row.AddChild(label);
			object value = property.Getter(node);
			Type type = property.Type;
			if (type == typeof(bool))
			{
				var toggle = new GLToggle(Renderer);
				toggle.Checked = value is bool && (bool)value;
				toggle.ValueChanged += (s, e) => ApplyProperty(node, property.Name, toggle.Checked ? "true" : "false");
				row.AddChild(toggle);
			}
			else if (type == typeof(string))
			{
				var field = new GLTextField(Renderer) { Text = value as string ?? string.Empty };
				field.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
				field.OnCommit += (s, e) => ApplyProperty(node, property.Name, field.Text ?? string.Empty);
				row.AddChild(field);
			}
			else if (type.IsEnum)
			{
				var dropdown = new GLDropdown(Renderer);
				string[] names = Enum.GetNames(type);
				dropdown.Items.AddRange(names);
				int index = Array.IndexOf(names, value != null ? value.ToString() : null);
				dropdown.SelectedIndex = Math.Max(0, index);
				dropdown.SelectionChanged += (s, e) =>
				{
					if (dropdown.SelectedIndex >= 0 && dropdown.SelectedIndex < dropdown.Items.Count)
						ApplyProperty(node, property.Name, dropdown.Items[dropdown.SelectedIndex]);
				};
				dropdown.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
				row.AddChild(dropdown);
			}
			else if (IsNumeric(type))
			{
				row.AddChild(CreateNumericEditor(node, property.Name, value, type, null));
			}
			else if (type == typeof(Vector2))
			{
				Vector2 vector = value is Vector2 ? (Vector2)value : new Vector2(0, 0);
				var xEditor = CreateNumericEditor(node, property.Name, vector.X, typeof(float), component =>
				{
					object current = property.Getter(node);
					Vector2 cur = current is Vector2 ? (Vector2)current : new Vector2(0, 0);
					ApplyProperty(node, property.Name, FormatValue(new Vector2(component, cur.Y)));
				});
				var yEditor = CreateNumericEditor(node, property.Name, vector.Y, typeof(float), component =>
				{
					object current = property.Getter(node);
					Vector2 cur = current is Vector2 ? (Vector2)current : new Vector2(0, 0);
					ApplyProperty(node, property.Name, FormatValue(new Vector2(cur.X, component)));
				});
				var pair = GLUI.Row(Renderer, 4f);
				pair.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
				pair.AddChild(xEditor);
				pair.AddChild(yEditor);
				row.AddChild(pair);
			}
			else
			{
				var display = GLUI.Label(Renderer, value != null ? value.ToString() : "(null)");
				display.Modulate = new Color128(0.7f, 0.7f, 0.7f, 1f);
				row.AddChild(display);
			}
			return row;
		}

		private GLControl CreateNumericEditor(GLControl node, string propertyName, object rawValue, Type numericType, Action<double> onComponentChanged)
		{
			double current = rawValue != null ? Convert.ToDouble(rawValue, CultureInfo.InvariantCulture) : 0.0;
			var editor = new GLNumericUpDown(Renderer)
			{
				Minimum = -1000000f,
				Maximum = 1000000f,
				IntegerOnly = numericType == typeof(byte) || numericType == typeof(sbyte) || numericType == typeof(short) || numericType == typeof(ushort) || numericType == typeof(int) || numericType == typeof(uint) || numericType == typeof(long) || numericType == typeof(ulong),
				ValueFormat = numericType == typeof(float) || numericType == typeof(double) ? "0.####" : "0",
				SizeFlagsHorizontal = GLSizeFlags.Fill
			};
			editor.Value = (float)current;
			editor.ValueChanged += (s, e) =>
			{
				if (onComponentChanged != null) onComponentChanged(editor.Value);
				else ApplyProperty(node, propertyName, FormatValue(Convert.ChangeType(editor.Value, numericType, CultureInfo.InvariantCulture)));
			};
			return editor;
		}

		private void ApplyProperty(GLControl node, string propertyName, string textValue)
		{
			try
			{
				GLScene.SetProperty(node, propertyName, textValue, node.GetType().Name);
				node.MarkLayoutDirty();
				GLContainer parent = node.Parent as GLContainer;
				if (parent != null) parent.PerformLayout();
				SetStatus("Applied " + propertyName + " = " + textValue, false);
			}
			catch (Exception ex)
			{
				SetStatus("Error applying " + propertyName + ": " + ex.Message, true);
				RebuildPropertyList(node);
			}
		}

		private static string FormatValue(object value)
		{
			if (value == null) return string.Empty;
			if (value is bool) return (bool)value ? "true" : "false";
			Vector2 vector;
			if (value is Vector2)
			{
				vector = (Vector2)value;
				return FormatValue(vector.X) + "," + FormatValue(vector.Y);
			}
			IFormattable formattable = value as IFormattable;
			return formattable != null
				? formattable.ToString(null, CultureInfo.InvariantCulture)
				: Convert.ToString(value, CultureInfo.InvariantCulture);
		}

		private static bool IsNumeric(Type type)
		{
			return type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
				|| type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
				|| type == typeof(float) || type == typeof(double) || type == typeof(decimal);
		}

		private sealed class EditableProperty
		{
			public string Name;
			public Type Type;
			public Func<object, object> Getter;
		}

		private static readonly HashSet<string> ExcludedPropertyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"Renderer", "Parent", "Owner", "Children", "FocusedControl", "KeyboardFocused",
			"IsLayoutDirty", "IsLayoutSuspended", "HasGumUnits", "EffectiveSnapLayoutToPixels",
			"GlobalLocation", "GlobalPosition", "Position", "LocalLocation", "Begin", "End",
			"MinSize", "IsVisible", "DesiredWidth", "DesiredHeight", "ActiveDragSession"
		};

		/// <summary>Curated inspector properties (layout, common state, and the usual value/text knobs). Everything else stays hidden:
		/// enumerating every public member produced ~150 rows whose per-sort text measuring made the grid crawl.</summary>
		private static readonly HashSet<string> CuratedPropertyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"Name", "Text", "TooltipText", "Placeholder", "Visible", "Enabled",
			"Location", "Size", "CustomMinimumSize", "CustomMaximumSize",
			"AnchorLeft", "AnchorTop", "AnchorRight", "AnchorBottom",
			"OffsetLeft", "OffsetTop", "OffsetRight", "OffsetBottom",
			"StretchRatio", "GrowHorizontal", "GrowVertical", "MouseFilter", "FocusMode", "LayoutDirection",
			"Rotation", "Scale", "PivotOffset", "SnapLayoutToPixels",
			"X", "Y", "Width", "Height", "XUnits", "YUnits", "WidthUnits", "HeightUnits",
			"Padding", "Spacing", "MarginLeft", "MarginTop", "MarginRight", "MarginBottom",
			"CurrentTab", "Checked", "Value", "Minimum", "Maximum", "MinValue", "MaxValue",
			"Increment", "IntegerOnly", "ShowValue", "ShowSlider", "ValueFormat"
		};

		// --- Gum Variables-tab-style property categories ---

		private static readonly HashSet<string> TransformPropertyNames = new HashSet<string> { "Rotation", "Scale" };
		private static readonly HashSet<string> AppearancePropertyNames = new HashSet<string> { "BackgroundColor", "BorderColor", "BorderThickness", "CornerRadius", "Modulate", "TextColor", "Opacity" };
		private static readonly HashSet<string> ContentPropertyNames = new HashSet<string> { "Text", "Source", "Texture", "Icon" };

		private static string PropertyCategory(string name)
		{
			if (TransformPropertyNames.Contains(name)) return "Transform";
			if (AppearancePropertyNames.Contains(name)) return "Appearance";
			if (ContentPropertyNames.Contains(name)) return "Content";
			if (name.StartsWith("Anchor") || name.StartsWith("Offset") || name.StartsWith("Grow") || name.Contains("Units")
				|| name == "Location" || name == "Size" || name == "Width" || name == "Height" || name == "X" || name == "Y"
				|| name == "CustomMinimumSize" || name == "CustomMaximumSize" || name == "LayoutDirection"
				|| name == "StretchRatio" || name == "PivotOffset" || name == "SnapLayoutToPixels" || name == "Padding"
				|| name == "ClipChildren" || name == "ClipToParent")
				return "Layout";
			return "Behavior";
		}

		private static int PropertyCategoryRank(string category)
		{
			switch (category)
			{
				case "Layout": return 0;
				case "Transform": return 1;
				case "Appearance": return 2;
				case "Content": return 3;
				default: return 4;
			}
		}

		private static List<EditableProperty> GetEditableProperties(Type type)
		{
			var result = new List<EditableProperty>();
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
			{
				if (!property.CanWrite || property.GetIndexParameters().Length > 0) continue;
				if (!seen.Add(property.Name) || ExcludedPropertyNames.Contains(property.Name)) continue;
				if (!CuratedPropertyNames.Contains(property.Name)) continue;
				if (!IsEditableType(property.PropertyType)) continue;
				PropertyInfo captured = property;
				result.Add(new EditableProperty { Name = captured.Name, Type = captured.PropertyType, Getter = target => captured.GetValue(target, null) });
			}
			foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
			{
				if (field.IsInitOnly) continue;
				if (!seen.Add(field.Name) || ExcludedPropertyNames.Contains(field.Name)) continue;
				if (!CuratedPropertyNames.Contains(field.Name)) continue;
				if (!IsEditableType(field.FieldType)) continue;
				FieldInfo captured = field;
				result.Add(new EditableProperty { Name = captured.Name, Type = captured.FieldType, Getter = target => captured.GetValue(target) });
			}
			result.Sort((a, b) =>
			{
				int byCategory = PropertyCategoryRank(PropertyCategory(a.Name)).CompareTo(PropertyCategoryRank(PropertyCategory(b.Name)));
				return byCategory != 0 ? byCategory : string.Compare(a.Name, b.Name, StringComparison.Ordinal);
			});
			return result;
		}

		private static bool IsEditableType(Type type)
		{
			if (type == typeof(string) || type == typeof(bool) || type == typeof(Vector2) || type == typeof(Color128)) return true;
			if (IsNumeric(type)) return true;
			if (type.IsEnum) return !type.IsDefined(typeof(FlagsAttribute), false);
			return false;
		}
	}
}
