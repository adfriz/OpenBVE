//Simplified BSD License (BSD-2-Clause)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using LibRender2.SilkNet;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>Arguments for <see cref="GLUIEditorPanel.LoadFailed"/>.</summary>
	public sealed class GLUIEditorLoadFailedEventArgs : EventArgs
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
	public sealed class GLUIEditorPanel : GLPanelContainer
	{
		private readonly GLDropdown fileDropdown;
		private readonly List<string> fileDropdownPaths = new List<string>();
		private readonly GLLabel statusLabel;
		private readonly GLTree nodeTree;
		private readonly GLTree shelfTree;
		private readonly GLPanel shelfPreview;
		private readonly GLButton shelfInsertButton;
		private readonly GLButton undoButton;
		private readonly GLButton redoButton;
		private readonly GLButton duplicateButton;
		private readonly GLButton deleteButton;
		private readonly GLButton resetViewButton;
		private readonly GLButton snapButton;
		private readonly GLButton gridButton;
		private readonly GLIconButton themeButton;
		private bool showGrid = true;
		private readonly GLTextField propertySearch;
		private readonly GLContextMenu contextMenu;
		private string shelfPendingType;
		private bool shelfPendingIsComponent;
		private GLLabel shelfPreviewPlaceholder;
		private GLLabel shelfPreviewCaption;
		private GLControl shelfPreviewInstance;
		private readonly Dictionary<string, Texture> iconCache = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);
		private HashSet<string> availableIcons;
		private string iconsDirectory;
		private bool iconsProbed;
		private readonly GLScrollContainer previewScroll;
		private readonly GLPanel previewViewport;
		private readonly GLContainer previewZoomLayer;
		private float canvasZoom = 1f;
		private const float MinCanvasZoom = 0.25f;
		private const float MaxCanvasZoom = 4f;
		private const float ZoomStep = 1.1f;
		private readonly GLVBoxContainer propertiesList;
		private GLScrollContainer propertiesScroll;
		private int insertCounter;
		private Vector2 fitViewportSize;
		private bool fitViewportApplied;
		private Vector2 previewRootAuthoredSize;
		/// <summary>True once the user manually resizes the preview root (canvas handle or
		/// Properties), so FitPreviewViewport adopts that size instead of snapping back
		/// to the load-time authored size / 560x360 floor on the next layout pass.</summary>
		private bool previewRootSizeManual;
		/// <summary>Root size the in-game-style tab row alignment was last run for; -1 forces a pass on the next FitPreviewViewport.</summary>
		private Vector2 previewRowsAlignedSize = new Vector2(-1f, -1f);

		private string filePath;
		private long lastWriteTicks;
		private GLControl previewRoot;
		private string selectedIndexPath;
		private string nodeClipboard;
		private const int MaxHistory = 100;
		private readonly List<string> undoStack = new List<string>();
		private readonly List<string> redoStack = new List<string>();
		/// <summary>Snapshot taken at the start of a drag/rotate/resize gesture; pushed on mouse-up only if the tree actually changed.</summary>
		private string gestureSnapshot;
		private string cleanSnapshot;
		private bool isDirty;

		/// <summary>Emitted after a scene (re)loaded successfully into the preview.</summary>
		public EventHandler SceneLoaded;
		/// <summary>Emitted when loading/reloading fails; the previous preview (if any) stays on screen.</summary>
		public EventHandler<GLUIEditorLoadFailedEventArgs> LoadFailed;

		/// <summary>Optional connection owner for scene to="." connections. When null (default), preview instantiation tolerates missing owners/methods and those connections stay inert; previews are for layout/property editing.</summary>
		public object SceneOwner;

		/// <summary>The file currently being edited, or null.</summary>
		public string FilePath => filePath;

		/// <summary>The live preview tree root, or null when nothing loaded.</summary>
		public GLControl PreviewRoot => previewRoot;

		/// <summary>True when the preview differs from the last loaded/saved snapshot.</summary>
		public bool IsDirty => isDirty;

		/// <summary>True when there is an edit to undo.</summary>
		public bool CanUndo => undoStack.Count > 0;

		/// <summary>True when there is an undone edit to redo.</summary>
		public bool CanRedo => redoStack.Count > 0;

		/// <summary>The node currently selected in the tree inspector, or null.</summary>
		public GLControl SelectedNode { get; private set; }

		/// <summary>Whether canvas drags/resizes snap to the 10px grid (Gum-style snap-to-grid; canvas grid lines are every 20px).</summary>
		public bool SnapToGrid = true;

		/// <summary>Cursor shape requested by the editor at the last pointer position. The host maps these names to GLFW standard cursors; no cursor position is ever moved by the editor.</summary>
		public string CursorHint { get; private set; } = "arrow";

		public GLUIEditorPanel(BaseRenderer renderer) : base(renderer)
		{
			Padding = 8f;
			// The editor shell is itself a GLScene (GLUI/EditorScene.xml — dogfooding the format):
			// static layout lives in XML, this constructor only wires the named nodes and
			// configures editor-specific pieces. Dynamic content (shelf entries, tree items,
			// property rows) is still built in code.
			GLScene.RegisterType("CanvasViewport", r => new CanvasViewport(r));
			GLScene.RegisterType("ThemeButton", r => new ThemeToggleButton(r));
			string editorScenePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GLUI", "EditorScene.xml");
			GLControl root = GLScene.LoadFromFile(editorScenePath).Instantiate(Renderer, this, true);
			AddChild(root);

			// Scene picker: built-in shipped scenes (GLUI\Scenes) + the Settings panel file.
			fileDropdown = (GLDropdown)root.GetNode("%FileDropdown");
			fileDropdown.SelectionChanged += (s, e) =>
			{
				if (fileDropdown.SelectedIndex >= 0 && fileDropdown.SelectedIndex < fileDropdownPaths.Count)
				{
					string chosen = fileDropdownPaths[fileDropdown.SelectedIndex];
					if (!string.IsNullOrEmpty(chosen)) OpenFile(chosen);
				}
			};
			((GLButton)root.GetNode("%ReloadButton")).OnClick += (s, e) => Reload();
			((GLButton)root.GetNode("%SaveButton")).OnClick += (s, e) => Save();
			undoButton = (GLButton)root.GetNode("%UndoButton");
			undoButton.TooltipText = "Undo (Ctrl+Z)";
			undoButton.OnClick += (s, e) => Undo();
			redoButton = (GLButton)root.GetNode("%RedoButton");
			redoButton.TooltipText = "Redo (Ctrl+Y / Ctrl+Shift+Z)";
			redoButton.OnClick += (s, e) => Redo();
			duplicateButton = (GLButton)root.GetNode("%DuplicateButton");
			duplicateButton.TooltipText = "Duplicate selected node (Ctrl+D)";
			duplicateButton.OnClick += (s, e) => DuplicateSelected();
			deleteButton = (GLButton)root.GetNode("%DeleteButton");
			deleteButton.TooltipText = "Delete selected node (Delete)";
			deleteButton.OnClick += (s, e) => DeleteSelected();
			resetViewButton = (GLButton)root.GetNode("%ResetViewButton");
			resetViewButton.TooltipText = "Reset canvas pan and scroll";
			resetViewButton.OnClick += (s, e) => ResetView();
			snapButton = (GLButton)root.GetNode("%SnapButton");
			snapButton.TooltipText = "Toggle 10px drag snap (G)";
			snapButton.OnClick += (s, e) => ToggleSnap();
			UpdateSnapButton();
			gridButton = (GLButton)root.GetNode("%GridButton");
			gridButton.TooltipText = "Toggle canvas grid lines";
			gridButton.OnClick += (s, e) => ToggleGrid();
			UpdateGridButton();
			themeButton = (GLIconButton)root.GetNode("%ThemeButton");
			themeButton.OnClick += (s, e) => CycleTheme();
			statusLabel = (GLLabel)root.GetNode("%StatusLabel");
			// Unparented popup: drawn/hit-tested explicitly by this panel so the editor shell
			// layout never reflows it.
			contextMenu = new GLContextMenu(Renderer);

			// Component library wiring (layout in EditorScene.xml).
			shelfPreview = (GLPanel)root.GetNode("%ShelfPreview");
			shelfPreview.ClipChildren = true;
			shelfTree = (GLTree)root.GetNode("%ShelfTree");
			shelfTree.CustomMinimumSize = new Vector2(0f, 190f);
			shelfTree.MaximumMinimumSize = new Vector2(240f, 190f); // rows scroll inside instead of dictating pane size
			shelfTree.ItemSelected += (s, e) => OnShelfItemSelected();
			shelfTree.ItemActivated += (s, e) => InsertShelfSelection();
			shelfInsertButton = (GLButton)root.GetNode("%ShelfInsertButton");
			shelfInsertButton.OnClick += (s, e) => InsertShelfSelection();
			RefreshComponentShelf();

			nodeTree = (GLTree)root.GetNode("%NodeTree");
			nodeTree.MaximumMinimumSize = new Vector2(240f, 240f); // widest-row text must not floor the left column width; height capped so rows scroll inside the pane instead of dictating its size
			nodeTree.ItemSelected += (s, e) => OnNodeSelected();

			previewScroll = (GLScrollContainer)root.GetNode("%PreviewScroll");
			previewViewport = (CanvasViewport)root.GetNode("%PreviewViewport");
			((CanvasViewport)previewViewport).CanvasAreaProvider = GetCanvasAreaRect;
			((CanvasViewport)previewViewport).GridVisibleProvider = () => showGrid;
			((CanvasViewport)previewViewport).ZoomProvider = () => canvasZoom;
			previewZoomLayer = new PreviewZoomLayer(Renderer);
			previewViewport.AddChild(previewZoomLayer);

			propertiesScroll = (GLScrollContainer)root.GetNode("%PropertiesScroll");
			propertiesScroll.CustomMinimumSize = new Vector2(330f, 0f); // keep the pane usable (two-column rows need room for the caption and paired numeric editors); also set in EditorScene.xml, forced here so split clamps always see it
			propertiesList = (GLVBoxContainer)root.GetNode("%PropertiesList");
			propertySearch = (GLTextField)root.GetNode("%PropertySearch");
			propertySearch.OnTextChanged += (s, e) =>
			{
				if (SelectedNode != null) RebuildPropertyList(SelectedNode);
			};
			RefreshFileDropdown();
			UpdateToolbarState();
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
				ClearHistory();
				SetStatus("Loaded " + Path.GetFileName(filePath), false);
				SceneLoaded?.Invoke(this, EventArgs.Empty);
				return true;
			}
			catch (Exception ex)
			{
				// Remember the failing file's timestamp so Draw polling does not retry every frame.
				if (File.Exists(filePath)) lastWriteTicks = File.GetLastWriteTimeUtc(filePath).Ticks;
				SetStatus("Load failed: " + ex.Message, true);
				LoadFailed?.Invoke(this, new GLUIEditorLoadFailedEventArgs { Path = filePath, Error = ex });
				return false;
			}
		}

		/// <summary>Hot-reload check: reloads when the file's write time changed since the last load. Returns true when a reload happened.</summary>
		public bool PollHotReload()
		{
			if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;
			// Never discard unsaved edits because another program touched the file: F5 / Reload still forces it.
			if (isDirty) return false;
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
				CommitPendingEdit();
				string xml = GLScene.Save(previewRoot);
				File.WriteAllText(filePath, xml);
				lastWriteTicks = File.GetLastWriteTimeUtc(filePath).Ticks;
				cleanSnapshot = xml;
				isDirty = false;
				UpdateToolbarState();
				SetStatus("Saved " + Path.GetFileName(filePath), false);
				return true;
			}
			catch (Exception ex)
			{
				SetStatus("Save failed: " + ex.Message, true);
				return false;
			}
		}

		/// <summary>Commits the focused inline editor so shortcuts and Save see the value the user typed.</summary>
		public void CommitPendingEdit()
		{
			GLControl focused = FocusedControl;
			if (focused == null || ReferenceEquals(focused, this) || !focused.IsVisible) return;
			GLNumericUpDown numeric = focused as GLNumericUpDown;
			if (numeric != null)
			{
				numeric.CommitEdit();
				return;
			}
			GLTextField field = focused as GLTextField;
			if (field != null) field.Commit();
		}

		/// <summary>Restores the previous snapshot (Ctrl+Z / Undo button).</summary>
		public void Undo()
		{
			CommitPendingEdit();
			if (undoStack.Count == 0)
			{
				SetStatus("Nothing to undo.", false);
				return;
			}
			string current = CaptureSnapshot();
			string snapshot = undoStack[undoStack.Count - 1];
			undoStack.RemoveAt(undoStack.Count - 1);
			if (!string.IsNullOrEmpty(current)) redoStack.Add(current);
			if (RestoreSnapshot(snapshot)) SetStatus("Undo", false);
			UpdateToolbarState();
		}

		/// <summary>Re-applies the last undone snapshot (Ctrl+Y / Ctrl+Shift+Z / Redo button).</summary>
		public void Redo()
		{
			CommitPendingEdit();
			if (redoStack.Count == 0)
			{
				SetStatus("Nothing to redo.", false);
				return;
			}
			string current = CaptureSnapshot();
			string snapshot = redoStack[redoStack.Count - 1];
			redoStack.RemoveAt(redoStack.Count - 1);
			if (!string.IsNullOrEmpty(current)) undoStack.Add(current);
			if (RestoreSnapshot(snapshot)) SetStatus("Redo", false);
			UpdateToolbarState();
		}

		/// <summary>Deletes the selected non-root node (Delete key / Delete button).</summary>
		public bool DeleteSelected()
		{
			CommitPendingEdit();
			if (previewRoot == null) return false;
			GLControl node = SelectedNode;
			if (node == null || ReferenceEquals(node, previewRoot) || node.Parent == null)
			{
				SetStatus("Select a non-root node to delete.", true);
				return false;
			}
			GLContainer parent = node.Parent as GLContainer;
			if (parent == null) return false;
			string label = node.GetType().Name + (string.IsNullOrEmpty(node.Name) ? string.Empty : " \"" + node.Name + "\"");
			string before = CaptureSnapshot();
			string parentPath = GetIndexPath(parent);
			parent.RemoveChild(node);
			SelectedNode = null;
			selectedIndexPath = parentPath;
			RebuildNodeTree();
			SelectNode(ResolveIndexPath(parentPath) ?? previewRoot);
			PerformLayout();
			CommitDiscreteEdit(before);
			SetStatus("Deleted " + label, false);
			return true;
		}

		/// <summary>Deep-clones the selected non-root node as a sibling (Ctrl+D / Duplicate button).</summary>
		public bool DuplicateSelected()
		{
			CommitPendingEdit();
			if (previewRoot == null) return false;
			GLControl node = SelectedNode;
			if (node == null || ReferenceEquals(node, previewRoot) || node.Parent == null)
			{
				SetStatus("Select a non-root node to duplicate.", true);
				return false;
			}
			GLContainer parent = node.Parent as GLContainer;
			if (parent == null) return false;
			string before = CaptureSnapshot();
			GLControl clone;
			try
			{
				clone = GLScene.Duplicate(node, true);
			}
			catch (Exception ex)
			{
				SetStatus("Duplicate failed: " + ex.Message, true);
				return false;
			}
			if (clone == null)
			{
				SetStatus("Duplicate failed.", true);
				return false;
			}
			clone.Name = MakeUniqueName(node.GetType().Name);
			if (parent.IsSortingContainer)
			{
				// Offset the clone visually so it does not hide behind the original in a layout container.
				Vector2 originalOffset = node.GetOffsetTransformPosition();
				clone.OffsetTransformEnabled = true;
				clone.OffsetTransformVisualOnly = false;
				clone.OffsetTransformPosition = new Vector2(originalOffset.X + 20f, originalOffset.Y + 20f);
			}
			else
			{
				clone.Location = new Vector2(node.Location.X + 20f, node.Location.Y + 20f);
			}
			parent.AddChild(clone);
			RebuildNodeTree();
			SelectNode(clone);
			PerformLayout();
			CommitDiscreteEdit(before);
			SetStatus("Duplicated as \"" + clone.Name + "\"", false);
			return true;
		}

		/// <summary>Copies the selected subtree as editable scene XML (Ctrl+C / context menu).</summary>
		public bool CopySelected()
		{
			GLControl node = SelectedNode;
			if (node == null || ReferenceEquals(node, previewRoot))
			{
				SetStatus("Select a non-root node to copy.", true);
				return false;
			}
			try
			{
				nodeClipboard = GLScene.Save(node);
				SetStatus("Copied \"" + node.Name + "\"", false);
				return true;
			}
			catch (Exception ex)
			{
				SetStatus("Copy failed: " + ex.Message, true);
				return false;
			}
		}

		/// <summary>Copies then deletes the selected subtree (Ctrl+X / context menu).</summary>
		public bool CutSelected()
		{
			if (!CopySelected()) return false;
			return DeleteSelected();
		}

		/// <summary>Pastes the clipboard into the selected container, or as a sibling of the selected node (Ctrl+V / context menu).</summary>
		public bool Paste()
		{
			if (string.IsNullOrEmpty(nodeClipboard))
			{
				SetStatus("Clipboard is empty.", true);
				return false;
			}
			if (previewRoot == null)
			{
				SetStatus("Load a scene first.", true);
				return false;
			}
			GLControl target = SelectedNode ?? previewRoot;
			GLContainer parent = target as GLContainer;
			bool siblingPaste = parent == null;
			if (parent == null && target != null) parent = target.Parent as GLContainer;
			if (parent == null) parent = previewRoot as GLContainer;
			if (parent == null)
			{
				SetStatus("Select a container to paste into.", true);
				return false;
			}
			GLControl clone;
			try
			{
				clone = GLScene.Load(nodeClipboard).Instantiate(Renderer, SceneOwner, true);
			}
			catch (Exception ex)
			{
				SetStatus("Paste failed: " + ex.Message, true);
				return false;
			}
			if (clone == null)
			{
				SetStatus("Paste failed.", true);
				return false;
			}
			string before = CaptureSnapshot();
			clone.Name = MakeUniqueName(clone.GetType().Name);
			if (parent.IsSortingContainer)
			{
				Vector2 offset = clone.GetOffsetTransformPosition();
				clone.OffsetTransformEnabled = true;
				clone.OffsetTransformVisualOnly = false;
				clone.OffsetTransformPosition = new Vector2(offset.X + 20f, offset.Y + 20f);
			}
			else
			{
				Vector2 baseLocation = siblingPaste && target != null ? target.Location : new Vector2(0f, 0f);
				clone.Location = new Vector2(baseLocation.X + 20f, baseLocation.Y + 20f);
			}
			parent.AddChild(clone);
			RebuildNodeTree();
			SelectNode(clone);
			PerformLayout();
			CommitDiscreteEdit(before);
			SetStatus("Pasted \"" + clone.Name + "\"", false);
			return true;
		}

		/// <summary>Moves the selected node by a screen-space delta (arrow keys: 1px, Shift+arrows: 10px).</summary>
		public bool NudgeSelected(float dx, float dy)
		{
			if (previewRoot == null) return false;
			GLControl node = SelectedNode;
			if (node == null || ReferenceEquals(node, previewRoot) || node.Parent == null) return false;
			string before = CaptureSnapshot();
			Vector2 current = GetVisualPosition(node);
			SetVisualPosition(node, new Vector2(current.X + dx, current.Y + dy));
			GLContainer parent = node.Parent as GLContainer;
			if (parent != null) parent.PerformLayout();
			double scroll = propertiesScroll != null ? propertiesScroll.ScrollOffset : 0.0;
			RebuildPropertyList(node);
			if (propertiesScroll != null) propertiesScroll.ScrollOffset = scroll;
			CommitDiscreteEdit(before);
			SetStatus("Position = " + FormatValue(GetVisualPosition(node)), false);
			return true;
		}

		/// <summary>Resets canvas pan, zoom and scroll (Reset view button).</summary>
		public void ResetView()
		{
			canvasPan = new Vector2(0.0, 0.0);
			canvasZoom = 1f;
			ApplyCanvasZoom();
			if (previewScroll != null)
			{
				previewScroll.ScrollOffset = 0;
				previewScroll.MarkLayoutDirty();
			}
			ApplyCanvasPan();
			SetStatus("View reset", false);
		}

		/// <summary>Toggles 10px drag snap (toolbar button / G key).</summary>
		public void ToggleSnap()
		{
			SnapToGrid = !SnapToGrid;
			UpdateSnapButton();
			SetStatus("Grid snap " + (SnapToGrid ? "on" : "off"), false);
		}

		private void UpdateSnapButton()
		{
			if (snapButton != null) snapButton.Text = "Snap: " + (SnapToGrid ? "on" : "off");
		}

		/// <summary>Toggles canvas grid lines without touching drag snap (toolbar button).</summary>
		public void ToggleGrid()
		{
			showGrid = !showGrid;
			UpdateGridButton();
			SetStatus("Canvas grid " + (showGrid ? "on" : "off"), false);
		}

		private void UpdateGridButton()
		{
			if (gridButton != null) gridButton.Text = "Grid: " + (showGrid ? "on" : "off");
		}

		/// <summary>Cycles the registered UI palettes (toolbar theme icon).</summary>
		public void CycleTheme()
		{
			string[] names = GLTheme.AvailableNames;
			if (names.Length == 0) return;
			Array.Sort(names, StringComparer.OrdinalIgnoreCase);
			int current = Array.FindIndex(names, n => string.Equals(n, GLTheme.CurrentName, StringComparison.OrdinalIgnoreCase));
			string next = names[(current + 1) % names.Length];
			if (!GLTheme.TryUse(next)) return;
			SetStatus("Theme: " + GLTheme.CurrentName, false);
		}

		/// <summary>Hides or shows the selected node (H key / context menu).</summary>
		public bool ToggleVisibilitySelected()
		{
			GLControl node = SelectedNode;
			if (node == null || ReferenceEquals(node, previewRoot)) return false;
			string before = CaptureSnapshot();
			node.Visible = !node.Visible;
			GLContainer parent = node.Parent as GLContainer;
			if (parent != null) parent.PerformLayout();
			CommitDiscreteEdit(before);
			RebuildPropertyList(node);
			SetStatus((node.Visible ? "Shown " : "Hidden ") + "\"" + node.Name + "\"", false);
			return true;
		}

		/// <summary>Filters Properties to Name and focuses the Name field for a quick rename.</summary>
		public bool RenameSelected()
		{
			if (SelectedNode == null) return false;
			if (propertySearch == null) return false;
			propertySearch.Text = "Name";
			RebuildPropertyList(SelectedNode);
			GLTextField nameField = FindFirstTextField(propertiesList);
			if (nameField == null) return false;
			nameField.GrabFocus();
			nameField.SelectAll();
			SetStatus("Rename \"" + SelectedNode.Name + "\" (Enter to commit)", false);
			return true;
		}

		private static GLTextField FindFirstTextField(GLControl node)
		{
			GLTextField field = node as GLTextField;
			if (field != null) return field;
			GLContainer container = node as GLContainer;
			if (container == null) return null;
			List<GLControl> children = container.GetChildren();
			for (int i = 0; i < children.Count; i++)
			{
				field = FindFirstTextField(children[i]);
				if (field != null) return field;
			}
			return null;
		}

		/// <summary>Focuses the Properties filter field (Ctrl+F / F key).</summary>
		public void FocusPropertySearch()
		{
			if (propertySearch == null) return;
			propertySearch.GrabFocus();
			propertySearch.SelectAll();
			SetStatus("Filter properties by name or category", false);
		}

		/// <summary>Clears rotation, scale, pivot and offset transform on the selected node.</summary>
		public bool ResetTransformSelected()
		{
			GLControl node = SelectedNode;
			if (node == null || ReferenceEquals(node, previewRoot)) return false;
			string before = CaptureSnapshot();
			node.RotationDegrees = 0f;
			node.Scale = new Vector2(1f, 1f);
			node.PivotOffset = new Vector2(0f, 0f);
			node.OffsetTransformEnabled = false;
			node.OffsetTransformPosition = new Vector2(0f, 0f);
			node.OffsetTransformPivot = new Vector2(0f, 0f);
			node.MarkLayoutDirty();
			GLContainer parent = node.Parent as GLContainer;
			if (parent != null) parent.PerformLayout();
			CommitDiscreteEdit(before);
			RebuildPropertyList(node);
			SetStatus("Reset transform on \"" + node.Name + "\"", false);
			return true;
		}

		/// <summary>Right-click on a tree row or canvas node: select it and open the action popup.</summary>
		public void RightMouseDown(int x, int y)
		{
			if (contextMenu == null) return;
			ReleaseFocusForClick(x, y);
			if (contextMenu.IsVisible)
			{
				contextMenu.MouseMove(x, y);
				if (!contextMenu.HandleOutsideClick(x, y))
				{
					contextMenu.MouseDown(x, y);
					return;
				}
			}
			GLControl hit;
			if (nodeTree != null && nodeTree.IsVisible && x >= nodeTree.GlobalLocation.X && x <= nodeTree.GlobalLocation.X + nodeTree.Size.X
				&& y >= nodeTree.GlobalLocation.Y && y <= nodeTree.GlobalLocation.Y + nodeTree.Size.Y)
			{
				GLTreeItem item = nodeTree.ItemAt(x, y);
				if (item == null) return;
				if (!ReferenceEquals(nodeTree.SelectedItem, item)) nodeTree.SelectedItem = item;
			}
			else if (!TryHitPreview(x, y, out hit))
			{
				return;
			}
			else if (hit != null)
			{
				SelectNode(hit);
			}
			ShowContextMenu(x, y);
		}

		private void ShowContextMenu(int x, int y)
		{
			contextMenu.Clear();
			GLControl node = SelectedNode;
			if (node != null && !ReferenceEquals(node, previewRoot))
			{
				contextMenu.Add("Rename", (s, e) => RenameSelected());
				contextMenu.Add("Copy", (s, e) => CopySelected());
				contextMenu.Add("Cut", (s, e) => CutSelected());
				contextMenu.Add("Paste", (s, e) => Paste());
				contextMenu.Add("Duplicate", (s, e) => DuplicateSelected());
				contextMenu.Add("Delete", (s, e) => DeleteSelected());
				contextMenu.Add(node.Visible ? "Hide" : "Show", (s, e) => ToggleVisibilitySelected());
				contextMenu.Add("Reset transform", (s, e) => ResetTransformSelected());
				contextMenu.Add("Select parent", (s, e) =>
				{
					if (node.Parent != null) SelectNode(node.Parent);
				});
			}
			else
			{
				contextMenu.Add("Paste", (s, e) => Paste());
				contextMenu.Add("Reset view", (s, e) => ResetView());
			}
			contextMenu.Show(x, y);
			float maxX = (float)(GlobalLocation.X + Size.X);
			float maxY = (float)(GlobalLocation.Y + Size.Y);
			Vector2 pos = contextMenu.GlobalPosition;
			if (pos.X + contextMenu.Size.X > maxX) pos.X = Math.Max((float)GlobalLocation.X, maxX - (float)contextMenu.Size.X);
			if (pos.Y + contextMenu.Size.Y > maxY) pos.Y = Math.Max((float)GlobalLocation.Y, maxY - (float)contextMenu.Size.Y);
			contextMenu.GlobalPosition = pos;
		}

		public override void KeyDown(OpenBveApi.Input.Key key)
		{
			// Focused inline editors (text fields, numeric up-downs) own the keyboard while active.
			GLControl focused = FocusedControl;
			if (focused != null && !ReferenceEquals(focused, this) && focused.IsVisible)
			{
				// The scene tree uses arrows/Enter but has no Delete/Escape semantics: let the editor handle them.
				if (ReferenceEquals(focused, nodeTree) && key == OpenBveApi.Input.Key.Delete)
				{
					DeleteSelected();
					return;
				}
				if (ReferenceEquals(focused, nodeTree) && key == OpenBveApi.Input.Key.Escape)
				{
					focused.ReleaseFocus();
					if (previewRoot != null)
					{
						SelectNode(previewRoot);
						SetStatus("Selection cleared", false);
					}
					return;
				}
				focused.KeyDown(key);
				return;
			}
			bool shift = SilkInputState.IsShiftPressed();
			switch (key)
			{
				case OpenBveApi.Input.Key.F:
					FocusPropertySearch();
					return;
				case OpenBveApi.Input.Key.G:
					ToggleSnap();
					return;
				case OpenBveApi.Input.Key.H:
					ToggleVisibilitySelected();
					return;
				case OpenBveApi.Input.Key.Delete:
					DeleteSelected();
					return;
				case OpenBveApi.Input.Key.Escape:
					if (CancelGesture()) return;
					if (previewRoot != null)
					{
						SelectNode(previewRoot);
						SetStatus("Selection cleared", false);
					}
					return;
				case OpenBveApi.Input.Key.Up:
					NudgeSelected(0f, shift ? -10f : -1f);
					return;
				case OpenBveApi.Input.Key.Down:
					NudgeSelected(0f, shift ? 10f : 1f);
					return;
				case OpenBveApi.Input.Key.Left:
					NudgeSelected(shift ? -10f : -1f, 0f);
					return;
				case OpenBveApi.Input.Key.Right:
					NudgeSelected(shift ? 10f : 1f, 0f);
					return;
			}
		}

		private string CaptureSnapshot()
		{
			if (previewRoot == null) return null;
			try
			{
				return GLScene.Save(previewRoot);
			}
			catch
			{
				return null;
			}
		}

		private void PushUndoSnapshot(string snapshot)
		{
			if (string.IsNullOrEmpty(snapshot)) return;
			if (undoStack.Count > 0 && string.Equals(undoStack[undoStack.Count - 1], snapshot, StringComparison.Ordinal))
			{
				redoStack.Clear();
				return;
			}
			undoStack.Add(snapshot);
			if (undoStack.Count > MaxHistory) undoStack.RemoveAt(0);
			redoStack.Clear();
		}

		private void CommitDiscreteEdit(string before)
		{
			if (!string.IsNullOrEmpty(before))
			{
				string after = CaptureSnapshot();
				if (after != null && !string.Equals(before, after, StringComparison.Ordinal)) PushUndoSnapshot(before);
			}
			MarkDirty();
			UpdateToolbarState();
		}

		private void ClearHistory()
		{
			undoStack.Clear();
			redoStack.Clear();
			gestureSnapshot = null;
			cleanSnapshot = CaptureSnapshot();
			isDirty = false;
			UpdateToolbarState();
		}

		private void MarkDirty()
		{
			string current = CaptureSnapshot();
			isDirty = current != null && (cleanSnapshot == null || !string.Equals(current, cleanSnapshot, StringComparison.Ordinal));
		}

		private void BeginGestureHistory()
		{
			gestureSnapshot = CaptureSnapshot();
		}

		private void CommitGestureHistory()
		{
			if (string.IsNullOrEmpty(gestureSnapshot))
			{
				gestureSnapshot = null;
				return;
			}
			string start = gestureSnapshot;
			gestureSnapshot = null;
			string now = CaptureSnapshot();
			if (now != null && !string.Equals(now, start, StringComparison.Ordinal))
			{
				PushUndoSnapshot(start);
				MarkDirty();
			}
			UpdateToolbarState();
		}

		private bool CancelGesture()
		{
			bool gesture = rotatingNode != null || resizingNode != null || draggingPreviewNode || panningByButton || panningCanvas;
			if (!gesture) return false;
			bool wasPanningCanvas = panningCanvas;
			bool restore = (rotatingNode != null || resizingNode != null || draggingPreviewNode) && !string.IsNullOrEmpty(gestureSnapshot);
			string snapshot = gestureSnapshot;
			rotatingNode = null;
			resizingNode = null;
			resizePrepared = false;
			draggingPreviewNode = false;
			draggingByOffset = false;
			dragNode = null;
			panningByButton = false;
			panningCanvas = false;
			if (wasPanningCanvas) canvasPan = panStartCanvasPan;
			gestureSnapshot = null;
			if (restore) RestoreSnapshot(snapshot);
			SetStatus("Cancelled", false);
			return true;
		}

		private bool RestoreSnapshot(string xml)
		{
			if (string.IsNullOrEmpty(xml)) return false;
			Vector2 pan = canvasPan;
			try
			{
				GLControl loaded = GLScene.Load(xml).Instantiate(Renderer, SceneOwner, true);
				SetPreviewRoot(loaded);
				canvasPan = pan;
				if (previewScroll != null) previewScroll.MarkLayoutDirty();
				ApplyCanvasPan();
				PerformLayout();
				string current = CaptureSnapshot();
				isDirty = current != null && (cleanSnapshot == null || !string.Equals(current, cleanSnapshot, StringComparison.Ordinal));
				UpdateToolbarState();
				return true;
			}
			catch (Exception ex)
			{
				SetStatus("Restore failed: " + ex.Message, true);
				return false;
			}
		}

		private void UpdateToolbarState()
		{
			if (undoButton != null) undoButton.Enabled = undoStack.Count > 0;
			if (redoButton != null) redoButton.Enabled = redoStack.Count > 0;
			bool editable = previewRoot != null && SelectedNode != null && !ReferenceEquals(SelectedNode, previewRoot) && SelectedNode.Parent != null;
			if (duplicateButton != null) duplicateButton.Enabled = editable;
			if (deleteButton != null) deleteButton.Enabled = editable;
		}

		/// <summary>Hot reload polls on every draw so any host shows edits without timers.</summary>
		public override void Draw()
		{
			PollHotReload();
			base.Draw();
			// Re-check the fill after this frame's layout has settled, so a resize that
			// landed after PerformLayout still stretches the root on the next frame.
			FitPreviewViewport();
			LayoutShelfPreview();
			DrawSelectionOutline();
			DrawRulers();
			DrawCanvasOverlay();
			if (contextMenu != null) contextMenu.Draw();
		}

		/// <summary>After the normal layout, keeps the canvas surface sized to the visible scroll area.</summary>
		public override void PerformLayout()
		{
			base.PerformLayout();
			FitPreviewViewport();
			LayoutShelfPreview();
			ApplyCanvasPan();
		}

		/// <summary>Re-applies the pan to the scroll container's child after its sort resets child rects.
		/// Setting the rect without dirtying layout keeps this a one-shot offset per sort, not a per-frame drift.</summary>
		private void ApplyCanvasPan()
		{
			if (previewViewport == null || previewScroll == null) return;
			// Absolute target rect (scroll base + pan), so repeat calls cannot compound the offset.
			Vector2 location = new Vector2(
				(float)(previewScroll.Padding + canvasPan.X),
				(float)(previewScroll.Padding - previewScroll.ScrollOffset + canvasPan.Y));
			if (previewViewport.Location != location) previewViewport.SetLocationNoLayout(location);
			// The scroll container culled against the unpanned rect; the canvas itself stays visible.
			previewViewport.IsVisible = true;
		}

		public override void MouseWheel(int delta)
		{
			if (previewScroll != null && LastPointerX >= (int)previewScroll.GlobalLocation.X && LastPointerX <= (int)(previewScroll.GlobalLocation.X + previewScroll.Size.X)
				&& LastPointerY >= (int)previewScroll.GlobalLocation.Y && LastPointerY <= (int)(previewScroll.GlobalLocation.Y + previewScroll.Size.Y))
			{
				// Canvas wheel is viewport zoom, not document scroll. Keep the canvas point under
				// the pointer fixed while scaling so repeated notches feel like a normal editor.
				// Silk reports Win32 wheel-up as a negative delta; wheel-up must zoom in.
				ZoomCanvas(delta > 0 ? 1f / ZoomStep : ZoomStep);
				return;
			}
			base.MouseWheel(delta);
		}

		/// <summary>Zooms the preview around the last pointer position without touching scene data.</summary>
		public void ZoomCanvas(float factor)
		{
			if (previewScroll == null || previewViewport == null || previewZoomLayer == null || factor <= 0f) return;
			float next = Math.Max(MinCanvasZoom, Math.Min(MaxCanvasZoom, canvasZoom * factor));
			if (Math.Abs(next - canvasZoom) < 0.0001f) return;
			Vector2 pointer = new Vector2(LastPointerX, LastPointerY);
			Vector2 origin = previewZoomLayer.GlobalLocation;
			double canvasX = (pointer.X - origin.X) / canvasZoom;
			double canvasY = (pointer.Y - origin.Y) / canvasZoom;
			canvasZoom = next;
			// previewViewport's local rect is scroll padding plus pan; solve for the pan which
			// puts the same canvas coordinate back under the pointer after scaling.
			double baseX = previewScroll.Padding;
			double baseY = previewScroll.Padding - previewScroll.ScrollOffset;
			double localX = pointer.X - previewScroll.GlobalLocation.X - canvasX * canvasZoom;
			double localY = pointer.Y - previewScroll.GlobalLocation.Y - canvasY * canvasZoom;
			canvasPan = new Vector2((float)(localX - baseX), (float)(localY - baseY));
			ApplyCanvasZoom();
			ApplyCanvasPan();
			previewScroll.MarkLayoutDirty();
			SetStatus("Zoom " + Math.Round(canvasZoom * 100f, 0).ToString(CultureInfo.InvariantCulture) + "%", false);
		}

		private void ApplyCanvasZoom()
		{
			if (previewZoomLayer == null) return;
			Vector2 scale = new Vector2(canvasZoom, canvasZoom);
			if (previewZoomLayer.Scale != scale) previewZoomLayer.Scale = scale;
		}

		/// <summary>
		/// Sizes the preview: the scene root keeps its own size (authored XML size, manual
		/// resize or minimum, with a usable floor so fill layouts preview properly) and is
		/// never stretched to the pane. The canvas surface fills the canvas area (inside the
		/// top/left ruler bands, flush with the right/bottom pane edges) so the grid stays
		/// visible around a smaller root.
		/// </summary>
		private void FitPreviewViewport()
		{
			if (previewRoot == null || previewViewport == null || IsLayoutSuspended) return;
			Vector2 min = previewRoot.GetCombinedMinimumSize();
			// Authored size captured at load, not the live rect: layouts owned by ancestors
			// (scroll stretching, anchors) must not ratchet the preview root ever wider.
			var rootSize = new Vector2(
				Math.Max(Math.Max(previewRootAuthoredSize.X, min.X), previewRootSizeManual || previewRootAuthoredSize.X > 0 ? 0.0 : 560.0),
				Math.Max(Math.Max(previewRootAuthoredSize.Y, min.Y), previewRootSizeManual || previewRootAuthoredSize.Y > 0 ? 0.0 : 360.0));
			Vector2 size = rootSize;
			if (previewScroll != null)
			{
				// Canvas area (inside the top/left ruler bands, flush with the right/bottom
				// pane edges). The scroll container re-sizes the viewport child to its inner
				// width each layout, so the desired size must be compared against the cache
				// below, not the live rect: assigning every layout re-dirtied the whole tree
				// and fought the scroll sort.
				double availW = previewScroll.Size.X - previewScroll.Padding - previewScroll.EffectivePaddingRight;
				double availH = previewScroll.Size.Y - previewScroll.Padding - previewScroll.EffectivePaddingBottom;
				if (availW > 0) size.X = Math.Max(size.X, availW);
				if (availH > 0) size.Y = Math.Max(size.Y, availH);
			}
			if (fitViewportApplied && size == fitViewportSize && previewRoot.Size == rootSize)
			{
				AlignPreviewRows();
				return;
			}
			previewRoot.Size = rootSize;
			if (previewZoomLayer != null)
			{
				previewZoomLayer.Size = rootSize;
				previewZoomLayer.CustomMinimumSize = rootSize;
			}
			previewViewport.Size = size;
			previewViewport.CustomMinimumSize = size;
			fitViewportSize = size;
			fitViewportApplied = true;
			AlignPreviewRows();
		}

		/// <summary>
		/// Mirrors AbstractMenu.RepositionSidebarControls: every tab page gets the shared
		/// two-column row layout (expanding label, fixed control column, font-derived row
		/// height) so the preview matches the in-game options sidebar (WYSIWYG). Re-runs
		/// whenever the root size changes.
		/// </summary>
		private void AlignPreviewRows()
		{
			if (previewRoot == null || Renderer == null || Renderer.Fonts == null || Renderer.Fonts.NormalFont == null) return;
			if (previewRowsAlignedSize == previewRoot.Size) return;
			previewRowsAlignedSize = previewRoot.Size;
			float rowHeight = Renderer.Fonts.NormalFont.FontSize + 10f;
			AlignTabPages(previewRoot, rowHeight);
		}

		private static void AlignTabPages(GLControl node, float rowHeight)
		{
			if (node == null) return;
			GLTabContainer tabs = node as GLTabContainer;
			if (tabs != null)
			{
				// Same inner width the host computes: page padding (8+8) and the scrollbar gutter.
				float innerWidth = (float)tabs.Size.X - 16f - 8f;
				if (innerWidth > 0f)
				{
					foreach (GLControl tab in tabs.TabContents)
					{
						GLContainer page = tab as GLContainer;
						// pinRowWidth false: rows span the page via the scroll stretch, but the
						// aligned minimum width must not lock the preview root at its current size.
						if (page != null) GLMenuControls.AlignRows(page, innerWidth, rowHeight, 40f, false);
					}
				}
			}
			GLContainer container = node as GLContainer;
			if (container == null) return;
			foreach (GLControl child in container.GetChildren())
			{
				AlignTabPages(child, rowHeight);
			}
		}

		/// <summary>Canvas surface colour derived from the panel background: darker on light themes, lighter on dark themes.</summary>
		private static Color128 CanvasColor()
		{
			Color128 panel = GLTheme.PanelBackground;
			float luminance = 0.299f * panel.R + 0.587f * panel.G + 0.114f * panel.B;
			float factor = luminance > 0.5f ? 0.80f : 2.6f;
			return new Color128(Math.Min(1f, panel.R * factor), Math.Min(1f, panel.G * factor), Math.Min(1f, panel.B * factor), panel.A);
		}

		/// <summary>The visible canvas area in global coordinates: inside the top/left ruler bands, flush with the pane's right/bottom edges.</summary>
		private GLRect GetCanvasAreaRect()
		{
			Vector2 pos = previewScroll.GlobalLocation;
			float band = previewScroll.Padding;
			return new GLRect(
				new Vector2(pos.X + band, pos.Y + band),
				new Vector2(
					Math.Max(0.0, previewScroll.Size.X - band - previewScroll.EffectivePaddingRight),
					Math.Max(0.0, previewScroll.Size.Y - band - previewScroll.EffectivePaddingBottom)));
		}

		/// <summary>Toolbar icon which cycles the registered GLTheme palettes. A filled/outlined
		/// split disc reads as "contrast" at toolbar size and works for any palette, including
		/// custom ones.</summary>
		private sealed class ThemeToggleButton : GLIconButton
		{
			internal ThemeToggleButton(BaseRenderer renderer) : base(renderer)
			{
				DrawHoverBackground = true;
				MouseDefaultCursorShape = GLCursorShape.PointingHand;
			}

			public override string GetTooltip(Vector2 atPosition)
			{
				return "Theme: " + GLTheme.CurrentName + " (click to switch)";
			}

			public override void Draw()
			{
				if (!IsVisible || HideIcon || Renderer == null || Renderer.Rectangle == null) return;
				base.Draw();
				Vector2 center = GLTheme.Centered(GlobalLocation, Size, 16f, 16f, new Vector2(0f, 0f));
				float cx = (float)(center.X + 8f), cy = (float)(center.Y + 8f);
				Color128 color = Tint;
				const float radius = 7f;
				Renderer.Rectangle.DrawRounded(null, new Vector2(cx - radius, cy - radius), new Vector2(radius * 2f, radius * 2f), radius, color);
				// Hollow out the disc, then refill its left half: filled vs outlined halves are
				// the standard light/dark contrast glyph and stay legible without fine rays.
				const float inner = 5.5f;
				Color128 cutout = CurrentlySelected || IsPressed ? GLTheme.IconHoverBackground : GLTheme.PanelBackground;
				Renderer.Rectangle.DrawRounded(null, new Vector2(cx - inner, cy - inner), new Vector2(inner * 2f, inner * 2f), inner, cutout);
				for (float dy = -inner; dy <= inner; dy += 1f)
				{
					float half = (float)Math.Sqrt(Math.Max(0.0, inner * inner - dy * dy));
					Renderer.Rectangle.Draw(null, new Vector2(cx - half, cy + dy - 0.5f), new Vector2(half, 1f), color);
				}
			}
		}

		/// <summary>View-only transform parent for the loaded scene. Zoom lives here so the
		/// edited tree's Scale property and serialized XML stay untouched.</summary>
		private sealed class PreviewZoomLayer : GLContainer
		{
			internal PreviewZoomLayer(BaseRenderer renderer) : base(renderer)
			{
				IsVisible = true;
			}
		}

		/// <summary>The editor canvas surface: canvas colour plus a subtle measurement grid. Painted over the whole canvas area (anchored to the viewport origin) so panning slides the grid across the pane instead of uncovering the panel behind it.</summary>
		private sealed class CanvasViewport : GLPanel
		{
			/// <summary>Supplies the pane's canvas area (global rect); when null the viewport paints its own rect.</summary>
			internal Func<GLRect> CanvasAreaProvider;
			internal Func<bool> GridVisibleProvider;
			internal Func<float> ZoomProvider;

			internal CanvasViewport(BaseRenderer renderer) : base(renderer)
			{
			}

			public override void DrawBackground()
			{
				if (!IsVisible || Renderer == null || Renderer.Rectangle == null) return;
				GLRect area = CanvasAreaProvider != null ? CanvasAreaProvider() : new GLRect(GlobalLocation, Size);
				if (area.Size.X <= 1.0 || area.Size.Y <= 1.0) return;
				Renderer.Rectangle.Draw(null, area.Position, area.Size, CanvasColor());
				if (GridVisibleProvider != null && !GridVisibleProvider()) return;
				Vector2 origin = GlobalLocation;
				float zoom = ZoomProvider != null ? ZoomProvider() : 1f;
				if (zoom <= 0f) zoom = 1f;
				double gridStep = 20.0 / zoom;
				Color128 minor = GLTheme.WithAlpha(GLTheme.Text, 0.07f);
				Color128 major = GLTheme.WithAlpha(GLTheme.Text, 0.15f);
				int firstCol = (int)Math.Floor((area.Position.X - origin.X) / gridStep);
				for (int k = firstCol; ; k++)
				{
					double gx = origin.X + k * gridStep;
					if (gx >= area.Position.X + area.Size.X - 1.0) break;
					if (gx <= area.Position.X) continue;
					bool isMajor = ((k % 5) + 5) % 5 == 0;
					Renderer.Rectangle.Draw(null, new Vector2((float)gx, (float)area.Position.Y + 1f), new Vector2(1f, (float)area.Size.Y - 2f), isMajor ? major : minor);
				}
				int firstRow = (int)Math.Floor((area.Position.Y - origin.Y) / gridStep);
				for (int k = firstRow; ; k++)
				{
					double gy = origin.Y + k * gridStep;
					if (gy >= area.Position.Y + area.Size.Y - 1.0) break;
					if (gy <= area.Position.Y) continue;
					bool isMajor = ((k % 5) + 5) % 5 == 0;
					Renderer.Rectangle.Draw(null, new Vector2((float)area.Position.X + 1f, (float)gy), new Vector2((float)area.Size.X - 2f, 1f), isMajor ? major : minor);
				}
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

		/// <summary>Shows a live instance of the pending shelf entry in the preview strip (sample text filled in), with the type name as a caption; empty state shows a hint.</summary>
		private void UpdateShelfPreview()
		{
			while (shelfPreview.GetChildren().Count > 0) shelfPreview.RemoveChild(shelfPreview.GetChildren()[0]);
			shelfPreviewPlaceholder = null;
			shelfPreviewCaption = null;
			shelfPreviewInstance = null;
			if (string.IsNullOrEmpty(shelfPendingType))
			{
				shelfPreviewPlaceholder = new GLLabel(Renderer)
				{
					Text = "Select a component to preview",
					Alignment = OpenBveApi.Graphics.TextAlignment.Center,
					TextColor = GLTheme.DimmedText
				};
				shelfPreview.AddChild(shelfPreviewPlaceholder);
				LayoutShelfPreview();
				return;
			}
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
			shelfPreviewInstance = control;
			shelfPreviewCaption = new GLLabel(Renderer)
			{
				Text = "Preview: " + shelfPendingType,
				TextColor = GLTheme.DimmedText
			};
			shelfPreview.AddChild(control);
			shelfPreview.AddChild(shelfPreviewCaption);
			LayoutShelfPreview();
		}

		/// <summary>Sizes the shelf preview strip contents to the panel: placeholder fills the box, or caption on top with the live instance centred below it.</summary>
		private void LayoutShelfPreview()
		{
			float w = (float)shelfPreview.Size.X;
			float h = (float)shelfPreview.Size.Y;
			if (w <= 0f || h <= 0f) return;
			const float pad = 8f;
			if (shelfPreviewPlaceholder != null)
			{
				Vector2 size = new Vector2(Math.Max(0f, w - pad * 2f), h);
				Vector2 location = new Vector2(pad, 0f);
				if (shelfPreviewPlaceholder.Size != size) shelfPreviewPlaceholder.Size = size;
				if (shelfPreviewPlaceholder.Location != location) shelfPreviewPlaceholder.Location = location;
				return;
			}
			if (shelfPreviewCaption == null || shelfPreviewInstance == null) return;
			const float captionH = 14f;
			Vector2 captionSize = new Vector2(Math.Max(0f, w - pad * 2f), captionH);
			Vector2 captionLocation = new Vector2(pad, 4f);
			if (shelfPreviewCaption.Size != captionSize) shelfPreviewCaption.Size = captionSize;
			if (shelfPreviewCaption.Location != captionLocation) shelfPreviewCaption.Location = captionLocation;
			float areaTop = 4f + captionH + 2f;
			float areaH = Math.Max(0f, h - areaTop - 4f);
			Vector2 min = shelfPreviewInstance.GetCombinedMinimumSize();
			bool isContainer = shelfPreviewInstance is GLContainer;
			float cw = (float)Math.Min(Math.Max(min.X, isContainer ? 120.0 : 150.0), Math.Max(40.0, w - pad * 2f));
			float ch = (float)Math.Min(Math.Max(min.Y, isContainer ? 48.0 : 26.0), Math.Max(20.0, areaH));
			Vector2 instSize = new Vector2(cw, ch);
			Vector2 instLocation = new Vector2(pad, areaTop + Math.Max(0f, (areaH - ch) * 0.5f));
			if (shelfPreviewInstance.Size != instSize) shelfPreviewInstance.Size = instSize;
			if (shelfPreviewInstance.Location != instLocation) shelfPreviewInstance.Location = instLocation;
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
			string before = CaptureSnapshot();
			control.Name = MakeUniqueName(typeName);
			Vector2 min = control.GetCombinedMinimumSize();
			bool isContainer = control is GLContainer;
			control.Size = new Vector2(Math.Max(min.X, isContainer ? 200.0 : 160.0), Math.Max(min.Y, isContainer ? 120.0 : 24.0));
			if (!parent.IsSortingContainer) control.Location = new Vector2(20f, 20f);
			parent.AddChild(control);
			RebuildNodeTree();
			SelectNode(control);
			PerformLayout();
			CommitDiscreteEdit(before);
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
		private bool draggingByOffset;
		private Vector2 dragStartOffset;
		private GLControl rotatingNode;
		private Vector2 rotatePivot;
		private double rotateStartAngle;
		private float rotateStartDegrees;
		private GLControl resizingNode;
		private int resizeHandle;
		private bool resizePrepared;
		private Vector2 resizeStartPoint;
		private Vector2 resizeStartLocation;
		private Vector2 resizeStartSize;
		// Canvas pan: dragging non-draggable canvas area (or wheeling with no scroll
		// overflow) shifts the viewport by this offset. Applied once after each scroll
		// sort in ApplyCanvasPan, never inside Draw (that compounded every frame).
		private Vector2 canvasPan;
		private bool panningCanvas;
		private Vector2 panStartPoint;
		private Vector2 panStartCanvasPan;
		// Floating pan button: Blender-style overlay pinned to the canvas area's top-right
		// corner; press-drag it to pan the canvas.
		private const float PanButtonSize = 30f;
		private const float PanButtonInset = 10f;
		private static readonly Color128 SelectionColor = new Color128(1f, 0.58f, 0.15f, 1f);
		private const float ResizeHandleHitRadius = 14f;
		private const float RotateHandleHitRadius = 22f;
		private bool rotateHandleHover;
		private int resizeHandleHover;
		private bool panButtonHover;
		private bool panningByButton;

		/// <summary>Clicking outside the focused inline editor commits/releases it, so keys like arrows and Delete go back to the canvas/tree.</summary>
		private void ReleaseFocusForClick(int x, int y)
		{
			GLControl focused = FocusedControl;
			if (focused == null || ReferenceEquals(focused, this) || !focused.IsVisible) return;
			if (focused.HitTest(x, y)) return;
			GLNumericUpDown numeric = focused as GLNumericUpDown;
			if (numeric != null)
			{
				numeric.CommitEdit();
				return;
			}
			GLTextField field = focused as GLTextField;
			if (field != null)
			{
				field.Commit();
				field.ReleaseFocus();
				return;
			}
			focused.ReleaseFocus();
		}

		public override void MouseDown(int x, int y)
		{
			if (contextMenu != null && contextMenu.IsVisible)
			{
				contextMenu.MouseMove(x, y);
				if (!contextMenu.HandleOutsideClick(x, y))
				{
					contextMenu.MouseDown(x, y);
					return;
				}
			}
			ReleaseFocusForClick(x, y);
			if (IsOnPanButton(x, y))
			{
				panningByButton = true;
				panButtonHover = true;
				panStartPoint = new Vector2(x, y);
				panStartCanvasPan = canvasPan;
				return;
			}
			// Rotate gizmo wins over resize handles and selection.
			Vector2 rotateHandlePivot;
			double rotateHandleAngle;
			if (TryHitRotateHandle(x, y, out rotateHandlePivot, out rotateHandleAngle))
			{
				rotatingNode = SelectedNode;
				rotatePivot = rotateHandlePivot;
				rotateStartAngle = rotateHandleAngle;
				rotateStartDegrees = rotatingNode.RotationDegrees;
				BeginGestureHistory();
				return;
			}
			// Gum-style resize handles on the current selection win over click-select/drag-move.
			int handle;
			if (TryHitResizeHandle(x, y, out handle))
			{
				resizingNode = SelectedNode;
				resizeHandle = handle;
				resizePrepared = false;
				resizeStartPoint = new Vector2(x, y);
				BeginGestureHistory();
				resizeStartLocation = resizingNode.Location;
				resizeStartSize = resizingNode.Size;
				return;
			}
			GLControl hit;
			if (TryHitPreview(x, y, out hit))
			{
				SelectNode(hit);
				// Tab headers/bars switch pages in the preview instead of starting a drag.
				if (TryActivatePreviewTab(hit, x, y)) return;
				if (CanDragOnCanvas(hit))
				{
					// Every child can be moved. Container-managed nodes use offset_transform
					// so the parent sort cannot snap them back.
					draggingPreviewNode = true;
					dragNode = hit;
					dragStartPoint = new Vector2(x, y);
					dragStartLocation = hit.Location;
					draggingByOffset = IsContainerManaged(hit);
					dragStartOffset = hit.OffsetTransformPosition;
					BeginGestureHistory();
				}
				else
				{
					// Clicking the root / empty canvas pans; it must never move the scene root.
					panningCanvas = true;
					panStartPoint = new Vector2(x, y);
					panStartCanvasPan = canvasPan;
				}
				return;
			}
			base.MouseDown(x, y);
		}

		public override void MouseMove(int x, int y)
		{
			if (contextMenu != null) contextMenu.MouseMove(x, y);
			panButtonHover = !panningByButton && IsOnPanButton(x, y);
			if (rotatingNode != null) { CursorHint = "crosshair"; rotateHandleHover = true; resizeHandleHover = 0; }
			else if (panningByButton || panningCanvas || panButtonHover) { CursorHint = "hand"; rotateHandleHover = false; resizeHandleHover = 0; }
			else if (resizingNode != null) { CursorHint = ResizeCursorHint(resizeHandle); resizeHandleHover = resizeHandle; rotateHandleHover = false; }
			else if (draggingPreviewNode) { CursorHint = "hand"; rotateHandleHover = false; resizeHandleHover = 0; }
			else
			{
				Vector2 rotatePivot;
				double rotateAngle;
				int resizeHandleUnderPointer;
				GLControl hovered;
				rotateHandleHover = TryHitRotateHandle(x, y, out rotatePivot, out rotateAngle);
				bool resizeHover = TryHitResizeHandle(x, y, out resizeHandleUnderPointer);
				resizeHandleHover = resizeHover ? resizeHandleUnderPointer : 0;
				if (rotateHandleHover) CursorHint = "crosshair";
				else if (resizeHover) CursorHint = ResizeCursorHint(resizeHandleUnderPointer);
				else if (TryHitPreview(x, y, out hovered) && hovered != null && !ReferenceEquals(hovered, previewRoot)) CursorHint = "hand";
				else CursorHint = "arrow";
			}
			if (panningByButton)
			{
				canvasPan = new Vector2(
					panStartCanvasPan.X + (x - panStartPoint.X),
					panStartCanvasPan.Y + (y - panStartPoint.Y));
				if (previewScroll != null) previewScroll.MarkLayoutDirty();
				return;
			}
			if (rotatingNode != null)
			{
				double angle = System.Math.Atan2(y - rotatePivot.Y, x - rotatePivot.X);
				double delta = (angle - rotateStartAngle) * 180.0 / System.Math.PI;
				while (delta > 180.0) delta -= 360.0;
				while (delta < -180.0) delta += 360.0;
				float degrees = rotateStartDegrees + (float)delta;
				rotatingNode.OffsetTransformEnabled = true;
				rotatingNode.RotationDegrees = degrees;
				SetStatus("Rotating " + degrees.ToString("0", CultureInfo.InvariantCulture) + " deg", false);
				return;
			}
			if (resizingNode != null)
			{
				float dx = x - (float)resizeStartPoint.X;
				float dy = y - (float)resizeStartPoint.Y;
				// Snap the drag delta, not the absolute rect: a control that starts off-grid
				// (e.g. height 34) must not jump to 30 on the first pixel of a corner drag.
				if (SnapToGrid)
				{
					dx = (float)SnapValue(dx);
					dy = (float)SnapValue(dy);
				}
				bool horizontalDelta = (resizeHandle & 5) != 0 && dx != 0f;
				bool verticalDelta = (resizeHandle & 10) != 0 && dy != 0f;
				if (!horizontalDelta && !verticalDelta) return;
				if (IsContainerManaged(resizingNode) && !resizePrepared)
				{
					// Deferred until the first real movement so a click on a handle without
					// dragging never flips size flags or marks the scene dirty.
					PrepareContainerResize(resizingNode, resizeHandle);
					resizePrepared = true;
					resizeStartLocation = resizingNode.Location;
					resizeStartSize = resizingNode.Size;
				}
				Vector2 loc = resizeStartLocation;
				Vector2 size = resizeStartSize;
				if ((resizeHandle & 4) != 0) size.X = resizeStartSize.X + dx;
				if ((resizeHandle & 1) != 0) { loc.X = resizeStartLocation.X + dx; size.X = resizeStartSize.X - dx; }
				if ((resizeHandle & 8) != 0) size.Y = resizeStartSize.Y + dy;
				if ((resizeHandle & 2) != 0) { loc.Y = resizeStartLocation.Y + dy; size.Y = resizeStartSize.Y - dy; }
				size = new Vector2(Math.Max(8.0, size.X), Math.Max(8.0, size.Y));
				if (IsContainerManaged(resizingNode))
				{
					// Container owns the rect: update only the resized axes, and write both the
					// minimum and the current size so the parent sort can also shrink the main axis
					// (MainBase keeps max(current Size, bound)).
					Vector2 min = resizingNode.CustomMinimumSize;
					Vector2 cur = resizingNode.Size;
					if ((resizeHandle & 5) != 0) { min.X = size.X; cur.X = size.X; }
					if ((resizeHandle & 10) != 0) { min.Y = size.Y; cur.Y = size.Y; }
					resizingNode.CustomMinimumSize = min;
					resizingNode.Size = cur;
				}
				else
				{
					resizingNode.Location = loc;
					resizingNode.Size = size;
				}
				return;
			}
			if (panningCanvas)
			{
				canvasPan = new Vector2(
					panStartCanvasPan.X + (x - panStartPoint.X),
					panStartCanvasPan.Y + (y - panStartPoint.Y));
				if (previewScroll != null) previewScroll.MarkLayoutDirty();
				return;
			}
			if (draggingPreviewNode && dragNode != null)
			{
				float dx = x - (float)dragStartPoint.X;
				float dy = y - (float)dragStartPoint.Y;
				if (draggingByOffset)
				{
					Vector2 offset = new Vector2(dragStartOffset.X + dx, dragStartOffset.Y + dy);
					if (SnapToGrid) offset = new Vector2(SnapValue(offset.X), SnapValue(offset.Y));
					dragNode.OffsetTransformEnabled = true;
					dragNode.OffsetTransformVisualOnly = false;
					dragNode.OffsetTransformPosition = offset;
				}
				else
				{
					Vector2 loc = new Vector2(dragStartLocation.X + dx, dragStartLocation.Y + dy);
					if (SnapToGrid) loc = new Vector2(SnapValue(loc.X), SnapValue(loc.Y));
					dragNode.Location = loc;
				}
				return;
			}
			base.MouseMove(x, y);
		}

		public override void MouseUp(int x, int y)
		{
			if (rotatingNode != null)
			{
				rotatingNode = null;
				CommitGestureHistory();
				return;
			}
			if (panningByButton)
			{
				panningByButton = false;
				panButtonHover = IsOnPanButton(x, y);
				return;
			}
			if (resizingNode != null)
			{
				// Commit a manual root resize as the new authored size, or the next
				// FitPreviewViewport pass would snap it back to the load-time size.
				if (ReferenceEquals(resizingNode, previewRoot))
				{
					previewRootAuthoredSize = previewRoot.Size;
					previewRootSizeManual = true;
				}
				resizingNode = null;
				resizePrepared = false;
				CommitGestureHistory();
				return;
			}
			if (panningCanvas)
			{
				panningCanvas = false;
				return;
			}
			if (draggingPreviewNode)
			{
				draggingPreviewNode = false;
				draggingByOffset = false;
				dragNode = null;
				CommitGestureHistory();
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

		/// <summary>Offset transforms move the visual rect, so hit testing must use the drawn bounds too; a rotated/offset control stays selectable.</summary>
		private static bool VisualHit(GLControl node, int x, int y)
		{
			if (node == null || !node.IsVisible) return false;
			Vector2 point = new Vector2(x, y);
			GLRect drawn = node.GetDrawRect();
			if (point.X >= drawn.Position.X && point.X < drawn.Position.X + drawn.Size.X
				&& point.Y >= drawn.Position.Y && point.Y < drawn.Position.Y + drawn.Size.Y) return true;
			return node.HitTest(x, y);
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
					if (VisualHit(child, x, y))
					{
						return HitTestPreview(child, x, y) ?? child;
					}
				}
			}
			return VisualHit(node, x, y) ? node : null;
		}

		private static bool IsContainerManaged(GLControl node)
		{
			GLContainer parent = node != null ? node.Parent as GLContainer : null;
			return parent != null && parent.IsSortingContainer;
		}

		private bool CanDragOnCanvas(GLControl node)
		{
			// Only the scene root is excluded: dragging it is canvas panning. Child nodes move
			// through Location or offset_transform depending on who owns their rect.
			return node != null && !ReferenceEquals(node, previewRoot) && node.Parent != null;
		}

		private void DrawSelectionOutline()
		{
			if (previewRoot == null || previewScroll == null || Renderer == null || Renderer.Rectangle == null) return;
			// Clip to the canvas scroll rect: when the scene root is wider than the canvas pane,
			// the outline/handles must not draw over the neighbouring Properties pane.
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			bool wasScissored = gl != null && gl.IsEnabled(Silk.NET.OpenGL.EnableCap.ScissorTest);
			int[] previous = wasScissored ? new int[4] : null;
			if (wasScissored)
			{
				GCHandle pin = GCHandle.Alloc(previous, GCHandleType.Pinned);
				try
				{
					unsafe
					{
						gl.GetInteger(Silk.NET.OpenGL.GetPName.ScissorBox, (int*)pin.AddrOfPinnedObject().ToPointer());
					}
				}
				finally
				{
					pin.Free();
				}
			}
			try
			{
				gl?.Enable(Silk.NET.OpenGL.EnableCap.ScissorTest);
				gl?.Scissor((int)previewScroll.GlobalLocation.X, (int)(Renderer.Screen.Height - (previewScroll.GlobalLocation.Y + previewScroll.Size.Y)), (uint)(int)System.Math.Ceiling(previewScroll.Size.X), (uint)(int)System.Math.Ceiling(previewScroll.Size.Y));
				DrawSelectionOutlineClipped();
			}
			finally
			{
				if (wasScissored) gl.Scissor(previous[0], previous[1], (uint)previous[2], (uint)previous[3]);
				else gl?.Disable(Silk.NET.OpenGL.EnableCap.ScissorTest);
			}
		}

		private void DrawSelectionOutlineClipped()
		{
			if (previewRoot == null || Renderer == null || Renderer.Rectangle == null) return;
			// Gum-style dotted canvas boundary around the scene root, always visible.
			DrawDottedRect(previewRoot.GetDrawRect(), GLTheme.WithAlpha(GLTheme.DimmedText, 0.85f));
			if (SelectedNode == null) return;
			GLRect rect = SelectedNode.GetDrawRect();
			Vector2 origin = previewScroll.GlobalLocation;
			if (rect.Position.X + rect.Size.X < origin.X || rect.Position.X > origin.X + previewScroll.Size.X
				|| rect.Position.Y + rect.Size.Y < origin.Y || rect.Position.Y > origin.Y + previewScroll.Size.Y) return;
			Color128 color = SelectionColor;
			float t = 2f;
			Renderer.Rectangle.Draw(null, rect.Position, new Vector2(rect.Size.X, t), color);
			Renderer.Rectangle.Draw(null, new Vector2(rect.Position.X, rect.Position.Y + rect.Size.Y - t), new Vector2(rect.Size.X, t), color);
			Renderer.Rectangle.Draw(null, rect.Position, new Vector2(t, rect.Size.Y), color);
			Renderer.Rectangle.Draw(null, new Vector2(rect.Position.X + rect.Size.X - t, rect.Position.Y), new Vector2(t, rect.Size.Y), color);
			// Resize handles (Gum-style) for freely-positioned nodes.
			if (CanDragOnCanvas(SelectedNode))
			{
				Color128 hot = new Color128(1f, 0.82f, 0.35f, 1f);
				Vector2[] centers = GetHandleCenters(rect);
				for (int i = 0; i < centers.Length; i++)
				{
					Vector2 center = centers[i];
					// Exact handle match: corner flags share bits with their two edge handles.
					bool highlighted = resizeHandleHover != 0 && HandleFlags[i] == resizeHandleHover;
					Renderer.Rectangle.Draw(null, new Vector2(center.X - 8f, center.Y - 8f), new Vector2(16f, 16f), highlighted ? hot : Color128.White);
					Renderer.Rectangle.Draw(null, new Vector2(center.X - 6f, center.Y - 6f), new Vector2(12f, 12f), highlighted ? hot : color);
				}
				// Rotate gizmo: generous round knob above the top edge, plus a visible stem.
				Vector2 knob = GetRotateHandleCenter(rect);
				Color128 knobColor = rotateHandleHover ? hot : color;
				Renderer.Rectangle.Draw(null, new Vector2(knob.X - 1f, rect.Position.Y - 20f), new Vector2(2f, 20f), knobColor);
				Renderer.Rectangle.DrawRounded(null, new Vector2(knob.X - 12f, knob.Y - 12f), new Vector2(24f, 24f), 12f, knobColor);
				Renderer.Rectangle.DrawRounded(null, new Vector2(knob.X - 7f, knob.Y - 7f), new Vector2(14f, 14f), 7f, Color128.White);
			}
		}

		private static Vector2 GetRotateHandleCenter(GLRect rect)
		{
			return new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y - 32f);
		}

		private static string ResizeCursorHint(int handle)
		{
			bool west = (handle & 1) != 0, north = (handle & 2) != 0, east = (handle & 4) != 0, south = (handle & 8) != 0;
			if ((west && north) || (east && south)) return "nwse-resize";
			if ((east && north) || (west && south)) return "nesw-resize";
			if (west || east) return "h-resize";
			if (north || south) return "v-resize";
			return "hand";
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

		private bool TryHitRotateHandle(int x, int y, out Vector2 pivot, out double angle)
		{
			pivot = new Vector2(0f, 0f);
			angle = 0.0;
			if (SelectedNode == null || !CanDragOnCanvas(SelectedNode)) return false;
			Vector2 knob = GetRotateHandleCenter(SelectedNode.GetDrawRect());
			double dx = x - knob.X, dy = y - knob.Y;
			if (dx * dx + dy * dy > RotateHandleHitRadius * RotateHandleHitRadius) return false;
			pivot = SelectedNode.GetGlobalPivot();
			angle = System.Math.Atan2(y - pivot.Y, x - pivot.X);
			return true;
		}

		private bool TryHitResizeHandle(int x, int y, out int handle)
		{
			handle = 0;
			if (SelectedNode == null || !CanDragOnCanvas(SelectedNode)) return false;
			Vector2[] centers = GetHandleCenters(SelectedNode.GetDrawRect());
			// Pick the nearest handle inside the grab radius: on small controls the edge and
			// corner grab circles overlap, and corners must win when the pointer is on them.
			double best = ResizeHandleHitRadius * ResizeHandleHitRadius;
			int bestIndex = -1;
			for (int i = 0; i < centers.Length; i++)
			{
				double dx = x - centers[i].X, dy = y - centers[i].Y;
				double distance = dx * dx + dy * dy;
				if (distance <= best)
				{
					best = distance;
					bestIndex = i;
				}
			}
			if (bestIndex < 0) return false;
			handle = HandleFlags[bestIndex];
			return true;
		}

		/// <summary>Container children derive their rect from the parent sort: for the axes being
		/// resized, take ownership of the current visual size (stop cross-axis Fill / main-axis
		/// Expand and seed the minimum with the current rect) so dragging a corner or edge actually
		/// changes width/height instead of being overwritten on the next layout.</summary>
		private static void PrepareContainerResize(GLControl node, int handle)
		{
			GLContainer parent = node.Parent as GLContainer;
			if (parent == null || !parent.IsSortingContainer) return;
			bool horizontal = (handle & 5) != 0;
			bool vertical = (handle & 10) != 0;
			GLBoxContainer box = parent as GLBoxContainer;
			bool horizontalIsCross = box == null || box.Direction == BoxDirection.Vertical;
			bool verticalIsCross = box == null || box.Direction == BoxDirection.Horizontal;
			Vector2 min = node.CustomMinimumSize;
			Vector2 size = node.Size;
			if (horizontal)
			{
				GLSizeFlags flags = node.SizeFlagsHorizontal;
				if (horizontalIsCross)
				{
					if ((flags & GLSizeFlags.Fill) != 0) flags = GLSizeFlags.ShrinkBegin;
				}
				else if ((flags & GLSizeFlags.Expand) != 0)
				{
					flags &= ~GLSizeFlags.Expand;
				}
				node.SizeFlagsHorizontal = flags;
				min.X = Math.Max(min.X, (float)size.X);
			}
			if (vertical)
			{
				GLSizeFlags flags = node.SizeFlagsVertical;
				if (verticalIsCross)
				{
					if ((flags & GLSizeFlags.Fill) != 0) flags = GLSizeFlags.ShrinkBegin;
				}
				else if ((flags & GLSizeFlags.Expand) != 0)
				{
					flags &= ~GLSizeFlags.Expand;
				}
				node.SizeFlagsVertical = flags;
				min.Y = Math.Max(min.Y, (float)size.Y);
			}
			node.CustomMinimumSize = min;
			parent.PerformLayout();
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
			float originX = (float)previewZoomLayer.GlobalLocation.X, originY = (float)previewZoomLayer.GlobalLocation.Y;
			float zoom = canvasZoom > 0f ? canvasZoom : 1f;
			double stepUnits = 20.0 / zoom;
			bool hasFont = Renderer.Fonts != null && Renderer.Fonts.NormalFont != null;
			// Horizontal ruler: ticks every 20px of canvas at 100%, labels every five ticks.
			// Negative steps are allowed so the ruler keeps measuring when panned past 0.
			int firstStepX = (int)Math.Floor((tlx + band - originX) / stepUnits);
			for (int step = firstStepX; ; step++)
			{
				float sx = (float)(originX + step * stepUnits);
				if (sx > tlx + w - 1f) break;
				bool major = step % 5 == 0;
				float tickH = major ? 9f : 5f;
				Renderer.Rectangle.Draw(null, new Vector2(sx, tly + band - tickH), new Vector2(1f, tickH), tickColor);
				if (major && hasFont)
				{
					string label = Math.Round(step * stepUnits, 0).ToString(CultureInfo.InvariantCulture);
					float labelW = (float)Renderer.Fonts.NormalFont.MeasureString(label).X;
					// Skip labels that would spill past the pane's right edge.
					if (sx + 2f + labelW <= tlx + w - 2f)
						Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, label, new Vector2(sx + 2f, tly + 3f), OpenBveApi.Graphics.TextAlignment.TopLeft, tickColor);
				}
			}
			// Vertical ruler.
			int firstStepY = (int)Math.Floor((tly + band - originY) / stepUnits);
			for (int step = firstStepY; ; step++)
			{
				float sy = (float)(originY + step * stepUnits);
				if (sy > tly + h - 1f) break;
				bool major = step % 5 == 0;
				float tickW = major ? 9f : 5f;
				Renderer.Rectangle.Draw(null, new Vector2(tlx + band - tickW, sy), new Vector2(tickW, 1f), tickColor);
				if (major && hasFont)
				{
					// Right-align inside the band so multi-digit labels never spill into the canvas.
					string label = Math.Round(step * stepUnits, 0).ToString(CultureInfo.InvariantCulture);
					float labelW = (float)Renderer.Fonts.NormalFont.MeasureString(label).X;
					float labelX = Math.Max(tlx + 1f, tlx + band - 3f - labelW);
					Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, label, new Vector2(labelX, sy + 2f), OpenBveApi.Graphics.TextAlignment.TopLeft, tickColor);
				}
			}
		}

		// --- Floating canvas overlay (Blender-style viewport buttons) ---

		/// <summary>Location of the floating pan button: top-right corner of the visible canvas area, inset from the pane edges.</summary>
		private bool TryGetPanButtonRect(out Vector2 location)
		{
			location = default(Vector2);
			if (previewScroll == null) return false;
			GLRect area = GetCanvasAreaRect();
			if (area.Size.X < PanButtonSize + PanButtonInset * 2.0 || area.Size.Y < PanButtonSize + PanButtonInset * 2.0) return false;
			location = new Vector2(
				(float)(area.Position.X + area.Size.X - PanButtonInset - PanButtonSize),
				(float)(area.Position.Y + PanButtonInset));
			return true;
		}

		private bool IsOnPanButton(int x, int y)
		{
			Vector2 location;
			if (!TryGetPanButtonRect(out location)) return false;
			return x >= location.X && x <= location.X + PanButtonSize && y >= location.Y && y <= location.Y + PanButtonSize;
		}

		/// <summary>Draws the floating canvas overlay above the grid, rulers and preview root.</summary>
		private void DrawCanvasOverlay()
		{
			Vector2 location;
			if (!TryGetPanButtonRect(out location)) return;
			if (Renderer == null || Renderer.Rectangle == null) return;
			bool hot = panningByButton || panButtonHover;
			const float radius = 6f;
			Color128 fill = hot ? GLTheme.Accent : GLTheme.WithAlpha(GLTheme.PanelBackground, 0.82f);
			Color128 border = hot ? GLTheme.AccentPress : GLTheme.WithAlpha(GLTheme.ControlBorder, 0.9f);
			Vector2 size = new Vector2(PanButtonSize, PanButtonSize);
			if (!hot)
			{
				Renderer.Rectangle.DrawShadow(location, size, radius, GLTheme.ShadowColor, GLTheme.ShadowOffsetX, GLTheme.ShadowOffsetY, 6f, 0.35f);
			}
			Renderer.Rectangle.DrawStyled(null, location, size, radius, fill, fill, new Vector2(0f, 0f), border, 1f);
			DrawPanIcon(new Vector2((float)(location.X + PanButtonSize / 2.0 - 8.0), (float)(location.Y + PanButtonSize / 2.0 - 7.6)), hot ? Color128.White : GLTheme.Text);
		}

		/// <summary>Hand glyph for the pan button, drawn from rounded rects inside a 16x15 box at <paramref name="origin"/>.</summary>
		private void DrawPanIcon(Vector2 origin, Color128 color)
		{
			float x = (float)origin.X, y = (float)origin.Y;
			// Fingers.
			Renderer.Rectangle.DrawRounded(null, new Vector2(x + 2.4f, y + 3.2f), new Vector2(2.8f, 7.4f), 1.4f, color);
			Renderer.Rectangle.DrawRounded(null, new Vector2(x + 6.0f, y + 0.8f), new Vector2(2.8f, 9.8f), 1.4f, color);
			Renderer.Rectangle.DrawRounded(null, new Vector2(x + 9.6f, y + 1.8f), new Vector2(2.8f, 8.8f), 1.4f, color);
			Renderer.Rectangle.DrawRounded(null, new Vector2(x + 13.2f, y + 4.2f), new Vector2(2.8f, 6.4f), 1.4f, color);
			// Thumb and palm.
			Renderer.Rectangle.DrawRounded(null, new Vector2(x + 0.2f, y + 8.4f), new Vector2(3.4f, 5.4f), 1.6f, color);
			Renderer.Rectangle.DrawRounded(null, new Vector2(x + 2.4f, y + 7.6f), new Vector2(13.6f, 7.6f), 2.6f, color);
		}

		private void SetPreviewRoot(GLControl loaded)
		{
			while (previewZoomLayer.GetChildren().Count > 0) previewZoomLayer.RemoveChild(previewZoomLayer.GetChildren()[0]);
			previewRoot = loaded;
			if (previewRoot != null)
			{
				previewZoomLayer.AddChild(previewRoot);
				// Canvas sizing lives in FitPreviewViewport (also run from PerformLayout): the root
				// keeps its own size on a canvas surface filling the visible scroll area.
				previewRootAuthoredSize = previewRoot.Size;
				previewRootSizeManual = false;
				canvasPan = new Vector2(0.0, 0.0);
				panningCanvas = false;
				panningByButton = false;
				fitViewportApplied = false;
				previewRowsAlignedSize = new Vector2(-1f, -1f);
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
			RevealInTabContainers(node);
			// Reflect the selection in the tree without re-entering OnNodeSelected asymmetrically:
			// setting SelectedItem fires ItemSelected, which re-resolves the same node harmlessly.
			GLTreeItem item = FindTreeItem(nodeTree.Roots, selectedIndexPath);
			if (item != null && !ReferenceEquals(nodeTree.SelectedItem, item)) nodeTree.SelectedItem = item;
			RebuildPropertyList(node);
			UpdateToolbarState();
		}

		/// <summary>When the selection is a tab page (or anything inside one), switch every
		/// ancestor GLTabContainer to that page so its items are visible in the preview
		/// instead of staying hidden behind the container's selected tab.</summary>
		private static void RevealInTabContainers(GLControl node)
		{
			GLControl childOnPath = node;
			for (GLControl current = node != null ? node.Parent : null; current != null; current = current.Parent)
			{
				GLTabContainer tabs = current as GLTabContainer;
				if (tabs != null)
				{
					int index = tabs.TabContents.IndexOf(childOnPath);
					if (index >= 0) tabs.SelectTab(index);
				}
				childOnPath = current;
			}
		}

		/// <summary>Activates tab switching for a canvas click on a preview tab header/bar.
		/// Returns true when the click was consumed as a tab activation.</summary>
		private static bool TryActivatePreviewTab(GLControl hit, int x, int y)
		{
			// GLTabBar tab buttons and paging arrows.
			for (GLControl current = hit; current != null; current = current.Parent)
			{
				GLTabBar bar = current as GLTabBar;
				if (bar != null)
				{
					GLTabButton button = hit as GLTabButton;
					if (button != null)
					{
						int index = System.Array.IndexOf(bar.Tabs, button);
						if (index >= 0) bar.SelectedTab = index;
						return true;
					}
					GLButton arrow = hit as GLButton;
					if (arrow != null && arrow.Text == "<") { bar.SelectedTab = bar.SelectedTab - 1; return true; }
					if (arrow != null && arrow.Text == ">") { bar.SelectedTab = bar.SelectedTab + 1; return true; }
					return false;
				}
			}
			// GLTabContainer's own header row (drawn by the container, no child to hit).
			for (GLControl current = hit; current != null; current = current.Parent)
			{
				GLTabContainer tabs = current as GLTabContainer;
				if (tabs != null)
				{
					if (!tabs.ShowTabHeader) return false;
					float headerTop = (float)(tabs.GlobalLocation.Y + (tabs.ShowBackButton ? tabs.BackRowHeight + tabs.BackGap : 0f));
					if (y >= headerTop && y <= headerTop + tabs.TabHeaderHeight)
					{
						tabs.MouseDown(x, y);
						return true;
					}
					return false;
				}
			}
			return false;
		}

		private string GetNodePath(GLControl node)
		{
			var parts = new List<string>();
			for (GLControl current = node; current != null && !ReferenceEquals(current, previewRoot); current = current.Parent)
			{
				parts.Add(string.IsNullOrEmpty(current.Name) ? current.GetType().Name : current.Name);
			}
			if (previewRoot != null) parts.Add(string.IsNullOrEmpty(previewRoot.Name) ? previewRoot.GetType().Name : previewRoot.Name);
			parts.Reverse();
			return string.Join(" / ", parts.ToArray());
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
			UpdateToolbarState();
		}

		private void SetStatus(string text, bool isError)
		{
			statusLabel.Text = TruncateText(text, 120);
			statusLabel.Modulate = isError ? new Color128(1f, 0.55f, 0.55f, 1f) : new Color128(1f, 1f, 1f, 1f);
		}

		// --- Property grid ---

		private void RebuildPropertyList(GLControl node)
		{
			if (propertiesScroll != null) propertiesScroll.ScrollOffset = 0;
			while (propertiesList.GetChildren().Count > 0) propertiesList.RemoveChild(propertiesList.GetChildren()[0]);
			if (node == null)
			{
				propertiesList.AddChild(GLUI.Label(Renderer, "Nothing selected."));
				return;
			}
			// Truncated to the pane width: long type+name labels otherwise overflow the Properties pane.
			propertiesList.AddChild(GLUI.Label(Renderer, TruncateText(node.GetType().Name + (string.IsNullOrEmpty(node.Name) ? string.Empty : " \"" + node.Name + "\""), 36)));
			GLLabel path = GLUI.Label(Renderer, TruncateText(GetNodePath(node), 52));
			path.Modulate = GLTheme.WithAlpha(GLTheme.DimmedText, 0.85f);
			propertiesList.AddChild(path);
			List<EditableProperty> properties = GetEditableProperties(node.GetType());
			string filter = propertySearch != null ? (propertySearch.Text ?? string.Empty).Trim() : string.Empty;
			var visible = new List<EditableProperty>();
			foreach (EditableProperty property in properties)
			{
				if (filter.Length > 0
					&& property.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
					&& PropertyCategory(property.Name).IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
				visible.Add(property);
			}
			if (visible.Count == 0 && filter.Length > 0)
			{
				propertiesList.AddChild(GLUI.Label(Renderer, "No matching properties."));
				return;
			}
			// Two-column inspector: one shared caption width for the visible rows, so every value
			// editor (numeric, pair, dropdown, text field, toggle) starts on the same x.
			float labelWidth = GetPropertyLabelColumnWidth(visible);
			string currentCategory = null;
			foreach (EditableProperty property in visible)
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
				propertiesList.AddChild(CreatePropertyRow(node, property, labelWidth));
			}
		}

		/// <summary>Shared caption column width for one node's property rows: the widest caption (capped), never below the default slot.</summary>
		private float GetPropertyLabelColumnWidth(List<EditableProperty> properties)
		{
			float maxCaption = 0f;
			foreach (EditableProperty property in properties)
			{
				float w = 0f;
				try { w = GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, property.Name); } catch { }
				if (w <= 0f) w = property.Name.Length * 7f;
				if (w > maxCaption) maxCaption = w;
			}
			return Math.Min(170f, Math.Max(96f, maxCaption + 10f));
		}

		private GLControl CreatePropertyRow(GLControl node, EditableProperty property, float labelWidth)
		{
			var row = GLUI.Row(Renderer, 6f);
			var label = GLUI.Label(Renderer, property.Name);
			// Fixed caption column: the editor after it owns the rest of the row.
			label.CustomMinimumSize = new Vector2(labelWidth, 0f);
			label.Size = new Vector2(labelWidth, GLTheme.RowHeight);
			row.AddChild(label);
			object value = property.Getter(node);
			Type type = property.Type;
			if (type == typeof(bool))
			{
				var toggle = new GLToggle(Renderer);
				toggle.Checked = value is bool && (bool)value;
				// The track is drawn right-aligned inside the control's rect: size the rect to the
				// track so the switch sits at the start of the value column.
				toggle.Size = new Vector2(toggle.TrackWidth, GLTheme.RowHeight);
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
			else if (type == typeof(Color128))
			{
				// Colours are edited as hex (#RRGGBB or #AARRGGBB, matching GLScene's parser); r,g,b,a also works.
				Color128 color = value is Color128 ? (Color128)value : Color128.White;
				var field = new GLTextField(Renderer) { Text = FormatColorHex(color) };
				field.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
				field.OnCommit += (s, e) => ApplyProperty(node, property.Name, field.Text ?? string.Empty);
				row.AddChild(field);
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
				// Equal halves of the value column regardless of the two values' text widths.
				float halfMin = Math.Max(xEditor.DesiredWidth, yEditor.DesiredWidth);
				xEditor.CustomMinimumSize = new Vector2(halfMin, 0f);
				yEditor.CustomMinimumSize = new Vector2(halfMin, 0f);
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
				SizeFlagsHorizontal = GLSizeFlags.ExpandFill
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
				string before = CaptureSnapshot();
				GLContainer parent = node.Parent as GLContainer;
				if (string.Equals(propertyName, "Position", StringComparison.OrdinalIgnoreCase))
				{
					SetVisualPosition(node, ParseVector2Text(textValue));
					if (parent != null) parent.PerformLayout();
					CommitDiscreteEdit(before);
					SetStatus("Applied Position = " + textValue, false);
					return;
				}
				GLScene.SetProperty(node, propertyName, textValue, node.GetType().Name);
				// Editing an offset-transform field should turn the transform on by itself.
				if (string.Equals(propertyName, "OffsetTransformPosition", StringComparison.OrdinalIgnoreCase)
					|| string.Equals(propertyName, "RotationDegrees", StringComparison.OrdinalIgnoreCase))
					node.OffsetTransformEnabled = true;
				// A Properties edit on the root is a manual resize: adopt it as authored
				// so FitPreviewViewport does not snap the root back on the next layout.
				if (ReferenceEquals(node, previewRoot))
				{
					previewRootAuthoredSize = previewRoot.Size;
					previewRootSizeManual = true;
				}
				node.MarkLayoutDirty();
				if (parent != null) parent.PerformLayout();
				CommitDiscreteEdit(before);
				SetStatus("Applied " + propertyName + " = " + textValue, false);
			}
			catch (Exception ex)
			{
				SetStatus("Error applying " + propertyName + ": " + ex.Message, true);
				RebuildPropertyList(node);
			}
		}

		/// <summary>Visual position relative to the parent: layout rect plus offset_transform, so
		/// one inspector field stays truthful for free nodes and container-owned children alike.</summary>
		private static Vector2 GetVisualPosition(GLControl node)
		{
			if (node == null) return new Vector2(0f, 0f);
			Vector2 offset = node.GetOffsetTransformPosition();
			return new Vector2(node.Location.X + offset.X, node.Location.Y + offset.Y);
		}

		private static void SetVisualPosition(GLControl node, Vector2 requested)
		{
			if (node == null) return;
			GLContainer parent = node.Parent as GLContainer;
			if (parent != null && parent.IsSortingContainer)
			{
				parent.PerformLayout();
				node.OffsetTransformEnabled = true;
				node.OffsetTransformVisualOnly = false;
				node.OffsetTransformPosition = new Vector2(requested.X - node.Location.X, requested.Y - node.Location.Y);
			}
			else
			{
				if (node.OffsetTransformEnabled) node.OffsetTransformPosition = new Vector2(0f, 0f);
				node.Location = requested;
			}
			node.MarkLayoutDirty();
		}

		private static Vector2 ParseVector2Text(string text)
		{
			string[] parts = (text ?? string.Empty).Split(',');
			float x = parts.Length > 0 ? float.Parse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture) : 0f;
			float y = parts.Length > 1 ? float.Parse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture) : x;
			return new Vector2(x, y);
		}

		private static string FormatValue(object value)
		{
			if (value == null) return string.Empty;
			if (value is bool) return (bool)value ? "true" : "false";
			if (value is Color128) return FormatColorHex((Color128)value);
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

		private static string FormatColorHex(Color128 color)
		{
			int r = ClampColorByte(color.R);
			int g = ClampColorByte(color.G);
			int b = ClampColorByte(color.B);
			int a = ClampColorByte(color.A);
			if (a >= 255) return "#" + r.ToString("X2") + g.ToString("X2") + b.ToString("X2");
			// GLTextUtils.TryParseColorHex expects AARRGGBB.
			return "#" + a.ToString("X2") + r.ToString("X2") + g.ToString("X2") + b.ToString("X2");
		}

		private static int ClampColorByte(float value)
		{
			int rounded = (int)Math.Round(value * 255f);
			return Math.Max(0, Math.Min(255, rounded));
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
			"BackgroundColor", "BorderColor", "TextColor", "BorderThickness", "CornerRadius", "ClipChildren",
			"Size", "CustomMinimumSize", "CustomMaximumSize",
			"AnchorLeft", "AnchorTop", "AnchorRight", "AnchorBottom",
			"OffsetLeft", "OffsetTop", "OffsetRight", "OffsetBottom",
			"StretchRatio", "GrowHorizontal", "GrowVertical", "MouseFilter", "FocusMode", "LayoutDirection",
			"RotationDegrees", "Scale", "PivotOffset", "SnapLayoutToPixels",
			"OffsetTransformEnabled", "OffsetTransformPivot",
			"X", "Y", "Width", "Height", "XUnits", "YUnits", "WidthUnits", "HeightUnits",
			"Padding", "Spacing", "MarginLeft", "MarginTop", "MarginRight", "MarginBottom",
			"CurrentTab", "Checked", "Value", "Minimum", "Maximum", "MinValue", "MaxValue",
			"Increment", "IntegerOnly", "ShowValue", "ShowSlider", "ValueFormat"
		};

		// --- Gum Variables-tab-style property categories ---

		private static readonly HashSet<string> TransformPropertyNames = new HashSet<string> { "Position", "Rotation", "RotationDegrees", "Scale", "PivotOffset", "OffsetTransformEnabled", "OffsetTransformPivot" };
		private static readonly HashSet<string> AppearancePropertyNames = new HashSet<string> { "BackgroundColor", "BorderColor", "BorderThickness", "CornerRadius", "Modulate", "TextColor", "Opacity", "ClipChildren" };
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
			case "Transform": return 0;
			case "Layout": return 1;
				case "Appearance": return 2;
				case "Content": return 3;
				default: return 4;
			}
		}

		/// <summary>Reflecting the curated property set is pure per type; cache it so clicking around the tree does not re-enumerate PropertyInfo/FieldInfo every time.</summary>
		private static readonly Dictionary<Type, List<EditableProperty>> editablePropertyCache = new Dictionary<Type, List<EditableProperty>>();

		private static List<EditableProperty> GetEditableProperties(Type type)
		{
			List<EditableProperty> cached;
			if (editablePropertyCache.TryGetValue(type, out cached)) return cached;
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
			// One intuitive position editor for every node: reads/writes the visual position,
			// transparently using offset_transform when a container owns the layout rect.
			result.Add(new EditableProperty { Name = "Position", Type = typeof(Vector2), Getter = target => GetVisualPosition(target as GLControl) });
			result.Sort((a, b) =>
			{
				int byCategory = PropertyCategoryRank(PropertyCategory(a.Name)).CompareTo(PropertyCategoryRank(PropertyCategory(b.Name)));
				return byCategory != 0 ? byCategory : string.Compare(a.Name, b.Name, StringComparison.Ordinal);
			});
			editablePropertyCache[type] = result;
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
