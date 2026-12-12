//Simplified BSD License (BSD-2-Clause)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using OpenBveApi.Colors;
using OpenBveApi.Math;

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
		private readonly GLLabel fileLabel;
		private readonly GLLabel statusLabel;
		private readonly GLTree nodeTree;
		private readonly GLVBoxContainer componentShelf;
		private readonly GLScrollContainer previewScroll;
		private readonly GLPanel previewViewport;
		private readonly GLVBoxContainer propertiesList;
		private int insertCounter;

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

		public GLSceneEditorPanel(BaseRenderer renderer) : base(renderer)
		{
			Padding = 8f;
			var column = new GLVBoxContainer(renderer) { Spacing = 6f };
			AddChild(column);

			var toolbar = GLUI.Row(renderer, 6f);
			fileLabel = GLUI.Label(renderer, "(no file)");
			GLUI.ExpandHorizontal(fileLabel);
			toolbar.AddChild(fileLabel);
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

			var leftColumn = new GLVBoxContainer(renderer) { Spacing = 6f };
			leftColumn.CustomMinimumSize = new Vector2(220f, 0f);
			leftColumn.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			mainRow.AddChild(leftColumn);

			// Component shelf (Gum-style): registered components first, then common controls.
			// Clicking an entry inserts an instance into the selected container (or the preview root).
			// Each region sits in its own titled PanelContainer so the panes read as separate areas.
			var shelfScroll = new GLScrollContainer(renderer);
			shelfScroll.CustomMinimumSize = new Vector2(0f, 150f);
			shelfScroll.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
			componentShelf = new GLVBoxContainer(renderer) { Spacing = 4f };
			shelfScroll.AddChild(componentShelf);
			leftColumn.AddChild(SectionPanel(renderer, "Components", shelfScroll));
			RefreshComponentShelf();

			nodeTree = new GLTree(renderer);
			nodeTree.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			nodeTree.ItemSelected += (s, e) => OnNodeSelected();
			var treePanel = SectionPanel(renderer, "Scene tree", nodeTree);
			treePanel.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			leftColumn.AddChild(treePanel);

			previewScroll = new GLScrollContainer(renderer);
			previewScroll.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
			previewScroll.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			previewViewport = new GLPanel(renderer);
			previewScroll.AddChild(previewViewport);
			var previewPanel = SectionPanel(renderer, "Canvas", previewScroll);
			previewPanel.SizeFlagsHorizontal = GLSizeFlags.ExpandFill;
			previewPanel.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			mainRow.AddChild(previewPanel);

			var propertiesScroll = new GLScrollContainer(renderer);
			propertiesScroll.CustomMinimumSize = new Vector2(290f, 0f);
			propertiesScroll.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			propertiesList = new GLVBoxContainer(renderer) { Spacing = 4f };
			propertiesScroll.AddChild(propertiesList);
			var propertiesPanel = SectionPanel(renderer, "Properties", propertiesScroll);
			propertiesPanel.SizeFlagsVertical = GLSizeFlags.ExpandFill;
			mainRow.AddChild(propertiesPanel);
		}

		/// <summary>Wraps a region in a titled panel so editor areas (shelf, tree, canvas, properties) are visually separated.</summary>
		private static GLPanelContainer SectionPanel(BaseRenderer renderer, string title, GLControl content)
		{
			var panel = new GLPanelContainer(renderer) { Padding = 6f };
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

		/// <summary>Opens (and previews) a scene file. Returns false and reports the error when loading fails.</summary>
		public bool OpenFile(string path)
		{
			if (string.IsNullOrEmpty(path)) return false;
			filePath = path;
			fileLabel.Text = path;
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
		}

		// --- Component shelf ---

		private static readonly string[] CommonControlTypes =
		{
			"Button", "Label", "TextField", "CheckBox", "Toggle", "Dropdown",
			"HSlider", "ScrubControl", "ProgressBar", "NumericUpDown",
			"PanelContainer", "VBoxContainer", "HBoxContainer", "ScrollContainer", "TextureRect"
		};

		private void RefreshComponentShelf()
		{
			while (componentShelf.GetChildren().Count > 0) componentShelf.RemoveChild(componentShelf.GetChildren()[0]);
			componentShelf.AddChild(GLUI.Label(Renderer, "Components"));
			foreach (string componentName in GLScene.ComponentNames)
			{
				string captured = componentName;
				var button = new GLButton(Renderer) { Text = captured };
				button.OnClick += (s, e) => InsertControl(captured, true);
				componentShelf.AddChild(button);
			}
			componentShelf.AddChild(GLUI.Label(Renderer, "Controls"));
			foreach (string typeName in CommonControlTypes)
			{
				string captured = typeName;
				var button = new GLButton(Renderer) { Text = captured };
				button.OnClick += (s, e) => InsertControl(captured, false);
				componentShelf.AddChild(button);
			}
		}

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

		public override void MouseDown(int x, int y)
		{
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
			if (draggingPreviewNode && dragNode != null)
			{
				dragNode.Location = new Vector2(
					dragStartLocation.X + (x - dragStartPoint.X),
					dragStartLocation.Y + (y - dragStartPoint.Y));
				return;
			}
			base.MouseMove(x, y);
		}

		public override void MouseUp(int x, int y)
		{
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
			if (SelectedNode == null || previewRoot == null || Renderer == null || Renderer.Rectangle == null) return;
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
		}

		private void SetPreviewRoot(GLControl loaded)
		{
			while (previewViewport.GetChildren().Count > 0) previewViewport.RemoveChild(previewViewport.GetChildren()[0]);
			previewRoot = loaded;
			if (previewRoot != null)
			{
				previewViewport.AddChild(previewRoot);
				Vector2 size = previewRoot.Size;
				Vector2 min = previewRoot.GetCombinedMinimumSize();
				size = new Vector2(Math.Max(Math.Max(size.X, min.X), 560.0), Math.Max(Math.Max(size.Y, min.Y), 360.0));
				previewViewport.Size = size;
				previewViewport.CustomMinimumSize = size;
				// Stretch the preview root to the viewport so fill/expand layouts preview at a usable width.
				previewRoot.Size = size;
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
			string text = string.IsNullOrEmpty(node.Name) ? typeName : node.Name + " (" + typeName + ")";
			GLTreeItem item = nodeTree.AddItem(text, parentItem);
			item.Tag = indexPath;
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
			statusLabel.Text = text;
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
			propertiesList.AddChild(GLUI.Label(Renderer, node.GetType().Name + (string.IsNullOrEmpty(node.Name) ? string.Empty : " \"" + node.Name + "\"")));
			foreach (EditableProperty property in GetEditableProperties(node.GetType()))
			{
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
			result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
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
