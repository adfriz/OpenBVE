using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Xml;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// An editable XML GUI scene (the GLUI equivalent of a Godot .tscn): a tree of named
	/// controls with properties, plus signal connections to a host "script" object.
	/// Scenes are plain XML so they can be hand-edited and diffed like the rest of
	/// OpenBVE's data files:
	/// <code>
	/// &lt;GLScene&gt;
	///   &lt;VBoxContainer name="Root" spacing="12"&gt;
	///     &lt;Label name="Title" text="Hello" unique="true"/&gt;
	///     &lt;Button name="OkButton" text="OK" expand_horizontal="true"/&gt;
	///   &lt;/VBoxContainer&gt;
	///   &lt;Connection signal="pressed" from="OkButton" to="." method="OnOk"/&gt;
	/// &lt;/GLScene&gt;
	/// &lt;/code&gt;
	/// The element tag is the control type (Godot name, GL-stripped name, or GL class
	/// name; the algebraic form &lt;Node type="..."&gt; is also accepted and is what Save
	/// writes). Shortcuts: &lt;Row&gt;/&lt;HBox&gt; and &lt;Column&gt;/&lt;VBox&gt;, <c>unique="true"</c>,
	/// <c>expand_horizontal</c>/<c>expand_vertical</c>/<c>expand</c> booleans for ExpandFill
	/// flags, and <c>margin</c>/<c>margin_horizontal</c>/<c>margin_vertical</c> on margin containers.
	/// Property attributes accept Godot snake_case (custom_minimum_size,
	/// size_flags_horizontal, anchor_right...) or the C# member name. Values are parsed
	/// by member type: numbers, booleans, enums (name or number), Vector2 as "x,y",
	/// "WxH" or a single uniform number, and Color128 as "r,g,b,a" (0..1) or
	/// "#RRGGBB"/"#AARRGGBB". Children of &lt;Property&gt;
	/// elements work too (&lt;Property name="text" value="Hi"/&gt;), and win over attributes.
	/// <para>
	/// Instantiating the same scene twice produces two fully independent trees (Godot
	/// instancing): hosts wire controls by name/unique name (%Title) and connect code
	/// signals either through &lt;Connection&gt; elements (target "." = the owner object
	/// passed to Instantiate) or directly in code.
	/// </para>
	/// </summary>
	public sealed class GLScene
	{
		private readonly XmlDocument document;
		private XmlElement rootNodeElement;
		private readonly List<XmlElement> connectionElements = new List<XmlElement>();

		private GLScene(XmlDocument document, XmlElement rootNodeElement)
		{
			this.document = document;
			this.rootNodeElement = rootNodeElement;
		}

		// --- Type registry (Godot class_name equivalent) ---

		private static readonly Dictionary<string, Func<BaseRenderer, GLControl>> typeRegistry =
			new Dictionary<string, Func<BaseRenderer, GLControl>>(StringComparer.OrdinalIgnoreCase);

		static GLScene()
		{
			RegisterBuiltins();
		}

		private static void Register(string name, Func<BaseRenderer, GLControl> factory)
		{
			typeRegistry[name] = factory;
		}

		private static void RegisterControl<T>(string godotAlias = null) where T : GLControl
		{
			string className = typeof(T).Name;
			Register(className, renderer => (GLControl)Activator.CreateInstance(typeof(T), renderer));
			if (className.StartsWith("GL")) Register(className.Substring(2), renderer => (GLControl)Activator.CreateInstance(typeof(T), renderer));
			if (!string.IsNullOrEmpty(godotAlias)) Register(godotAlias, renderer => (GLControl)Activator.CreateInstance(typeof(T), renderer));
		}

		private static void RegisterBuiltins()
		{
			RegisterControl<GLVBoxContainer>();
			RegisterControl<GLHBoxContainer>();
			// Friendly authoring aliases (Row/Column read like the tree they build).
			Register("Column", renderer => new GLVBoxContainer(renderer));
			Register("VBox", renderer => new GLVBoxContainer(renderer));
			Register("Row", renderer => new GLHBoxContainer(renderer));
			Register("HBox", renderer => new GLHBoxContainer(renderer));
			RegisterControl<GLBoxContainer>();
			RegisterControl<GLMarginContainer>();
			RegisterControl<GLCenterContainer>();
			RegisterControl<GLGridContainer>();
			RegisterControl<GLHFlowContainer>();
			RegisterControl<GLVFlowContainer>();
			RegisterControl<GLPanelContainer>();
			RegisterControl<GLAspectRatioContainer>();
			RegisterControl<GLScrollContainer>();
			RegisterControl<GLSplitContainer>();
			RegisterControl<GLHSplitContainer>();
			RegisterControl<GLVSplitContainer>();
			RegisterControl<GLTabContainer>();
			RegisterControl<GLAnchorRoot>();
			RegisterControl<GLLabel>();
			RegisterControl<GLButton>();
			RegisterControl<GLTabButton>();
			RegisterControl<GLCheckBox>();
			RegisterControl<GLRadioButton>();
			RegisterControl<GLCheckButton>();
			RegisterControl<GLToggle>();
			RegisterControl<GLLinkButton>();
			RegisterControl<GLIconButton>();
			RegisterControl<GLTextureRect>();
			RegisterControl<GLColorRect>();
			RegisterControl<GLNinePatchRect>();
			RegisterControl<GLReferenceRect>();
			RegisterControl<GLPanel>();
			RegisterControl<GLProgressBar>();
			RegisterControl<GLRadialProgressBar>();
			RegisterControl<GLTextureProgressBar>();
			RegisterControl<GLSlider>();
			RegisterControl<GLHSlider>();
			RegisterControl<GLVSlider>();
			RegisterControl<GLScrollBar>();
			RegisterControl<GLHScrollBar>();
			RegisterControl<GLVScrollBar>();
			RegisterControl<GLNumericUpDown>();
			RegisterControl<GLSpinBox>();
			RegisterControl<GLScrubControl>();
			RegisterControl<GLDropdown>();
			RegisterControl<GLOptionButton>();
			RegisterControl<GLEditableComboBox>();
			RegisterControl<GLTextField>("LineEdit");
			RegisterControl<GLMultilineTextbox>("TextEdit");
			RegisterControl<GLIconListBox>("ItemList");
			RegisterControl<GLSearchBox>();
			RegisterControl<GLDivider>();
			RegisterControl<GLSeparator>();
			RegisterControl<GLHSeparator>();
			RegisterControl<GLVSeparator>();
			RegisterControl<GLSpacer>();
			RegisterControl<GLBadge>();
			RegisterControl<GLRichTextLabel>();
			RegisterControl<GLTabBar>();
			RegisterControl<GLContextMenu>();
			RegisterControl<GLMenuButton>();
			RegisterControl<GLPopupPanel>();
			RegisterControl<GLColorPicker>();
			RegisterControl<GLColorSwatch>();
			RegisterControl<GLTree>();
			RegisterControl<GLTableView>();
			// Remaining GLUI library controls/panels, so every GLUI tree is XML-authorable.
			RegisterControl<GLLogView>();
			RegisterControl<GLWindow>();
			RegisterControl<GLModalDialog>();
			RegisterControl<GLDialog>();
			RegisterControl<GLAboutPanel>();
			RegisterControl<GLInputDialog>();
			RegisterControl<GLTextViewPanel>();
			RegisterControl<GLFileDialog>();
			RegisterControl<GLMenuBar>();
			RegisterControl<GLSplitButton>();
			RegisterControl<GLCollapsibleSection>();
			RegisterControl<GLCollapsibleGroup>();
			RegisterControl<GLButtonRow>();
			Register("GLSectionHeader", renderer => new GLSectionHeader(renderer, string.Empty));
			Register("SectionHeader", renderer => new GLSectionHeader(renderer, string.Empty));
			RegisterControl<GLStatusBar>();
			RegisterControl<GLBreadcrumb>();
			RegisterControl<GLNavigationSidebar>();
			RegisterControl<GLSidebarPanel>();
			RegisterControl<GLStartToolbar>();
			RegisterControl<GLStartFooter>();
			RegisterControl<GLControlsPanel>();
			RegisterControl<GLOptionsPanel>();
			RegisterControl<GLPackagesPanel>();
			RegisterControl<GLReviewPanel>();
			RegisterControl<GLRouteDetailsPanel>();
			RegisterControl<GLTrainDetailsPanel>();
			RegisterControl<GLImageViewerPanel>();
			RegisterControl<GLMessageLog>();
			RegisterControl<GLReorderableList>();
			RegisterControl<GLCardListBox>();
			RegisterControl<GLPalettePreview>();
			RegisterControl<GLDirectoryBrowser>();
			RegisterControl<GLFileField>();
			RegisterControl<GLBrowserSection>();
		}

		/// <summary>Registers a custom control type for scene instantiation (Godot class_name). The factory receives the scene's renderer.</summary>
		public static void RegisterType(string typeName, Func<BaseRenderer, GLControl> factory)
		{
			if (string.IsNullOrEmpty(typeName)) throw new ArgumentException("Type name must not be empty.", nameof(typeName));
			if (factory == null) throw new ArgumentNullException(nameof(factory));
			typeRegistry[typeName] = factory;
		}

		/// <summary>Whether a scene type name resolves (class name, GL-stripped name, or Godot alias).</summary>
		public static bool IsTypeRegistered(string typeName)
		{
			return !string.IsNullOrEmpty(typeName) && typeRegistry.ContainsKey(typeName);
		}

		/// <summary>Creates a control of a registered scene type (used by Duplicate for unregistered types as a fallback via this registry).</summary>
		internal static GLControl CreateRegistered(string typeName, BaseRenderer renderer)
		{
			Func<BaseRenderer, GLControl> factory;
			return typeName != null && typeRegistry.TryGetValue(typeName, out factory) ? factory(renderer) : null;
		}

		// --- Gum-style components: named definitions with default variables, variants inheriting a base ---

		private sealed class ComponentDefinition
		{
			public string BaseName;
			public Func<BaseRenderer, GLControl> Factory;
			public Dictionary<string, string> Defaults;
		}

		private static readonly Dictionary<string, ComponentDefinition> componentRegistry =
			new Dictionary<string, ComponentDefinition>(StringComparer.OrdinalIgnoreCase);

		/// <summary>
		/// Registers a reusable component (Gum-style): a factory plus default variable values
		/// (property name to string value, applied through the same property parsing as XML).
		/// Instances created from XML (<c>&lt;MyCard text="Hi"/&gt;</c>) or <see cref="InstantiateComponent"/>
		/// apply the defaults first, then instance attributes win.
		/// </summary>
		public static void RegisterComponent(string name, Func<BaseRenderer, GLControl> factory, IDictionary<string, string> defaults = null)
		{
			if (string.IsNullOrEmpty(name)) throw new ArgumentException("Component name must not be empty.", nameof(name));
			if (factory == null) throw new ArgumentNullException(nameof(factory));
			componentRegistry[name] = new ComponentDefinition
			{
				Factory = factory,
				Defaults = defaults != null ? new Dictionary<string, string>(defaults, StringComparer.OrdinalIgnoreCase) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
			};
			// Scene instantiation resolves the raw factory; BuildNode applies the merged defaults once.
			RegisterType(name, renderer => ResolveComponentFactory(name, new HashSet<string>(StringComparer.OrdinalIgnoreCase))(renderer));
		}

		/// <summary>
		/// Registers a component variant inheriting another component (Gum "is-a"): instances are
		/// created by the base component's factory, with defaults merged base-first, then
		/// <paramref name="defaults"/>, then any instance attributes.
		/// </summary>
		public static void RegisterComponentVariant(string name, string baseName, IDictionary<string, string> defaults = null)
		{
			if (string.IsNullOrEmpty(name)) throw new ArgumentException("Component name must not be empty.", nameof(name));
			if (string.IsNullOrEmpty(baseName)) throw new ArgumentException("Base component name must not be empty.", nameof(baseName));
			componentRegistry[name] = new ComponentDefinition
			{
				BaseName = baseName,
				Defaults = defaults != null ? new Dictionary<string, string>(defaults, StringComparer.OrdinalIgnoreCase) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
			};
			RegisterType(name, renderer => ResolveComponentFactory(name, new HashSet<string>(StringComparer.OrdinalIgnoreCase))(renderer));
		}

		/// <summary>Names of all registered components (for tooling such as the scene editor's component shelf), sorted.</summary>
		public static List<string> ComponentNames
		{
			get
			{
				var names = new List<string>(componentRegistry.Keys);
				names.Sort(StringComparer.OrdinalIgnoreCase);
				return names;
			}
		}

		/// <summary>Whether a name is a registered component.</summary>
		public static bool IsComponentRegistered(string name)
		{
			return !string.IsNullOrEmpty(name) && componentRegistry.ContainsKey(name);
		}

		/// <summary>
		/// Creates a component instance in code: raw factory from the (inherited) definition, then the
		/// merged default variables (base first) applied through normal property parsing.
		/// </summary>
		public static GLControl InstantiateComponent(string name, BaseRenderer renderer)
		{
			if (string.IsNullOrEmpty(name) || !componentRegistry.ContainsKey(name))
				throw new ArgumentException("No GLUI component named \"" + name + "\" is registered.", nameof(name));
			GLControl instance = ResolveComponentFactory(name, new HashSet<string>(StringComparer.OrdinalIgnoreCase))(renderer);
			Dictionary<string, string> defaults;
			if (TryGetMergedComponentDefaults(name, out defaults))
			{
				foreach (KeyValuePair<string, string> setting in defaults)
				{
					SetProperty(instance, setting.Key, setting.Value, name);
				}
			}
			return instance;
		}

		private static Func<BaseRenderer, GLControl> ResolveComponentFactory(string name, HashSet<string> seen)
		{
			ComponentDefinition definition;
			if (string.IsNullOrEmpty(name) || !componentRegistry.TryGetValue(name, out definition))
				throw new InvalidOperationException("No GLUI component named \"" + name + "\" is registered.");
			if (!seen.Add(name))
				throw new InvalidOperationException("GLUI component inheritance cycle detected at \"" + name + "\".");
			if (!string.IsNullOrEmpty(definition.BaseName))
			{
				return ResolveComponentFactory(definition.BaseName, seen);
			}
			return definition.Factory;
		}

		private static bool TryGetMergedComponentDefaults(string name, out Dictionary<string, string> merged)
		{
			merged = null;
			ComponentDefinition definition;
			if (string.IsNullOrEmpty(name) || !componentRegistry.TryGetValue(name, out definition)) return false;
			var chain = new List<ComponentDefinition>();
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			for (ComponentDefinition current = definition; current != null;)
			{
				string currentName = null;
				foreach (string key in componentRegistry.Keys)
				{
					if (ReferenceEquals(componentRegistry[key], current)) { currentName = key; break; }
				}
				if (currentName != null && !seen.Add(currentName))
					throw new InvalidOperationException("GLUI component inheritance cycle detected at \"" + currentName + "\".");
				chain.Add(current);
				if (string.IsNullOrEmpty(current.BaseName)) break;
				ComponentDefinition next;
				if (!componentRegistry.TryGetValue(current.BaseName, out next))
					throw new InvalidOperationException("GLUI component \"" + currentName + "\" inherits unknown base component \"" + current.BaseName + "\".");
				current = next;
			}
			chain.Reverse();
			merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (ComponentDefinition link in chain)
			{
				foreach (KeyValuePair<string, string> setting in link.Defaults) merged[setting.Key] = setting.Value;
			}
			return true;
		}

		// --- Loading ---

		/// <summary>Whether an element denotes a control node: algebraic &lt;Node&gt;, a premade &lt;Instance&gt;, or any registered type name used as the tag (&lt;Label&gt;, &lt;Column&gt;, ...).</summary>
		private static bool IsNodeElement(XmlElement element)
		{
			return element.LocalName == "Node" || element.LocalName == "Instance" || typeRegistry.ContainsKey(element.LocalName);
		}

		/// <summary>Parses a scene from XML text (a &lt;GLScene&gt; wrapper or a bare root element: &lt;Node&gt; or a control tag such as &lt;VBoxContainer&gt;).</summary>
		public static GLScene Load(string xml)
		{
			if (string.IsNullOrEmpty(xml)) throw new ArgumentException("Scene XML must not be empty.", nameof(xml));
			var doc = new XmlDocument { PreserveWhitespace = false };
			try
			{
				doc.LoadXml(xml);
			}
			catch (XmlException ex)
			{
				throw new FormatException("Invalid GL scene XML: " + ex.Message, ex);
			}
			XmlElement rootElement = doc.DocumentElement;
			if (rootElement == null) throw new FormatException("GL scene XML has no root element.");
			var scene = new GLScene(doc, null);
			XmlElement nodeRoot;
			if (rootElement.LocalName == "GLScene")
			{
				nodeRoot = null;
				foreach (XmlNode child in rootElement.ChildNodes)
				{
					XmlElement element = child as XmlElement;
					if (element == null) continue;
					if (element.LocalName == "Connection") scene.connectionElements.Add(element);
					else if (nodeRoot == null) nodeRoot = element;
				}
				if (nodeRoot == null) throw new FormatException("GL scene has no root element. Add a control element such as <VBoxContainer> (or <Node type=\"VBoxContainer\">).");
			}
			else
			{
				// Bare root: any element is the intended root; BuildNode validates its type
				// (so a typo like <Buton> gets the did-you-mean error, not a generic one).
				nodeRoot = rootElement;
			}
			scene.rootNodeElement = nodeRoot;
			return scene;
		}

		/// <summary>Loads a scene from an XML file.</summary>
		public static GLScene LoadFromFile(string path)
		{
			if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path must not be empty.", nameof(path));
			return Load(File.ReadAllText(path));
		}

		/// <summary>The declared root node type name (for diagnostics).</summary>
		public string RootTypeName
		{
			get
			{
				string type = rootNodeElement.GetAttribute("type");
				if (!string.IsNullOrEmpty(type)) return type;
				string premade = rootNodeElement.GetAttribute("premade");
				return !string.IsNullOrEmpty(premade) ? "Premade:" + premade : rootNodeElement.LocalName;
			}
		}

		private static string NodeDisplayName(XmlElement element)
		{
			string name = element.GetAttribute("name");
			if (!string.IsNullOrEmpty(name)) return name;
			string type = element.GetAttribute("type");
			if (!string.IsNullOrEmpty(type)) return type;
			string premade = element.GetAttribute("premade");
			return !string.IsNullOrEmpty(premade) ? "Premade:" + premade : element.LocalName;
		}

		/// <summary>
		/// Builds a fresh, independent tree from this scene (Godot instantiate()).
		/// The optional owner is the connection target for to="." and receives no other
		/// special treatment; every node's Owner is set to the scene root.
		/// </summary>
		private object instantiateOwner;
		private bool instantiateTolerant;

		/// <param name="tolerateMissingOwnerMethods">Preview/editor mode: to="." connections with no owner, or whose method does not exist on the owner, are skipped instead of throwing.</param>
		public GLControl Instantiate(BaseRenderer renderer, object owner = null, bool tolerateMissingOwnerMethods = false)
		{
			instantiateOwner = owner;
			instantiateTolerant = tolerateMissingOwnerMethods;
			GLControl root;
			try
			{
				root = BuildNode(rootNodeElement, renderer, "/" + NodeDisplayName(rootNodeElement));
			}
			finally
			{
				instantiateOwner = null;
			}
			// Godot scene ownership: every descendant is owned by the scene root.
			SetOwners(root, root);
			try
			{
				foreach (XmlElement connection in connectionElements) WireConnection(connection, root, owner);
			}
			finally
			{
				instantiateTolerant = false;
			}
			return root;
		}

		private static void SetOwners(GLControl node, GLControl sceneRoot)
		{
			if (!ReferenceEquals(node, sceneRoot)) node.Owner = sceneRoot;
			GLContainer container = node as GLContainer;
			if (container == null) return;
			foreach (GLControl child in container.GetChildren()) SetOwners(child, sceneRoot);
		}

		/// <summary>Resolves a connection node path: exact GetNode path first, then (for a bare name) a descendant search by node name — so authors can write from="OkButton" instead of the full Panel/VBox/OkButton path. Full paths and %unique names keep working as before.</summary>
		private static GLControl ResolveConnectionNode(GLControl sceneRoot, string path)
		{
			GLControl node = sceneRoot.GetNode(path);
			if (node != null) return node;
			if (string.IsNullOrEmpty(path) || path.Contains("/")) return null;
			return FindDescendantByName(sceneRoot, path);
		}

		private static GLControl FindDescendantByName(GLControl root, string name)
		{
			GLContainer container = root as GLContainer;
			if (container == null) return null;
			foreach (GLControl child in container.GetChildren())
			{
				if (child == null) continue;
				if (child.Name == name) return child;
				GLControl deeper = FindDescendantByName(child, name);
				if (deeper != null) return deeper;
			}
			return null;
		}

		private void WireConnection(XmlElement element, GLControl sceneRoot, object owner)
		{
			string signal = element.GetAttribute("signal");
			string from = element.GetAttribute("from");
			string to = element.GetAttribute("to");
			string method = element.GetAttribute("method");
			if (string.IsNullOrEmpty(signal) || string.IsNullOrEmpty(method))
				throw new FormatException("Scene <Connection> requires signal and method attributes.");
			GLControl source = string.IsNullOrEmpty(from) || from == "." ? sceneRoot : ResolveConnectionNode(sceneRoot, from);
			if (source == null) throw new FormatException("Scene connection source not found: \"" + from + "\".");
			object target;
			if (string.IsNullOrEmpty(to) || to == ".")
			{
				target = owner;
				if (target == null)
				{
					if (instantiateTolerant) return;
					throw new InvalidOperationException("Scene connection \"" + signal + "\" targets the scene owner (to=\".\") but no owner was passed to Instantiate.");
				}
			}
			else
			{
				target = ResolveConnectionNode(sceneRoot, to);
				if (target == null) throw new FormatException("Scene connection target not found: \"" + to + "\".");
			}
			string[] binds = ParseBinds(element.GetAttribute("binds"));
			MethodInfo methodInfo = ResolveCallable(target.GetType(), method, binds);
			if (methodInfo == null && instantiateTolerant) return;
			if (methodInfo == null)
			{
				var methodNames = new List<string>();
				foreach (MethodInfo candidate in target.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
				{
					if (candidate.ReturnType == typeof(void)) methodNames.Add(candidate.Name);
				}
				string suggestion = SuggestName(method, methodNames);
				throw new FormatException("Scene connection method \"" + method + "\" not found on " + target.GetType().Name + "." +
					(suggestion != null ? " Did you mean \"" + suggestion + "\"?" : "") +
					" Methods must be public void, with no parameters, (object, EventArgs), (object), or (GLControl)" +
					(binds != null ? ", optionally followed by one parameter per binds=\"a;b\" value (string/int/float/bool/enum)." : "."));
			}
			if (binds != null) ValidateBinds(methodInfo, binds, method);
			source.RecordSceneConnection(signal, target, method, binds != null ? string.Join(";", binds) : null);
			ParameterInfo[] parameters = methodInfo.GetParameters();
			if (binds == null && parameters.Length == 2 && parameters[0].ParameterType == typeof(object) && parameters[1].ParameterType == typeof(EventArgs))
			{
				// Bind directly so the live handler stays serializable (target + method) for GLScene.Save.
				source.Connect(signal, (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), target, methodInfo));
			}
			else
			{
				source.Connect(signal, (sender, args) => InvokeCallable(target, methodInfo, sender, binds));
			}
		}

		/// <summary>Splits a connection binds attribute ("a;b") into values, or null when absent/blank (Godot connect binds).</summary>
		private static string[] ParseBinds(string bindsAttribute)
		{
			if (string.IsNullOrWhiteSpace(bindsAttribute)) return null;
			string[] parts = bindsAttribute.Split(';');
			for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim();
			return parts;
		}

		private static int CallableBaseCount(ParameterInfo[] parameters, int bindsCount)
		{
			if (parameters.Length == bindsCount) return 0;
			if (parameters.Length == bindsCount + 2 && parameters[0].ParameterType == typeof(object) && parameters[1].ParameterType == typeof(EventArgs)) return 2;
			if (parameters.Length == bindsCount + 1 && (parameters[0].ParameterType == typeof(object) || parameters[0].ParameterType == typeof(GLControl))) return 1;
			return -1;
		}

		private static void ValidateBinds(MethodInfo method, string[] binds, string context)
		{
			ParameterInfo[] parameters = method.GetParameters();
			int baseCount = CallableBaseCount(parameters, binds.Length);
			try
			{
				for (int i = 0; i < binds.Length; i++) ParseValue(binds[i], parameters[baseCount + i].ParameterType, "binds", context);
			}
			catch (Exception ex) when (!(ex is FormatException))
			{
				throw new FormatException("Scene connection binds for method \"" + method.Name + "\" are invalid: " + ex.Message, ex);
			}
		}

		private static MethodInfo ResolveCallable(Type type, string method, string[] binds = null)
		{
			MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance);
			if (binds != null)
			{
				foreach (int baseCount in new[] { 2, 1, 0 })
				{
					foreach (MethodInfo candidate in methods)
					{
						if (candidate.Name != method || candidate.ReturnType != typeof(void)) continue;
						ParameterInfo[] parameters = candidate.GetParameters();
						if (CallableBaseCount(parameters, binds.Length) != baseCount) continue;
						bool convertible = true;
						for (int i = 0; i < binds.Length && convertible; i++)
						{
							try { ParseValue(binds[i], parameters[baseCount + i].ParameterType, "binds", method); }
							catch { convertible = false; }
						}
						if (convertible) return candidate;
					}
				}
				return null;
			}
			MethodInfo fallback = null;
			for (int i = 0; i < methods.Length; i++)
			{
				MethodInfo candidate = methods[i];
				if (candidate.Name != method || candidate.ReturnType != typeof(void)) continue;
				ParameterInfo[] parameters = candidate.GetParameters();
				if (parameters.Length == 2 && parameters[0].ParameterType == typeof(object) && parameters[1].ParameterType == typeof(EventArgs)) return candidate;
				if (parameters.Length == 0 && fallback == null) fallback = candidate;
				else if (parameters.Length == 1 && parameters[0].ParameterType == typeof(object) && fallback == null) fallback = candidate;
				else if (parameters.Length == 1 && parameters[0].ParameterType == typeof(GLControl) && fallback == null) fallback = candidate;
			}
			return fallback;
		}

		private static void InvokeCallable(object target, MethodInfo method, object sender, string[] binds = null)
		{
			ParameterInfo[] parameters = method.GetParameters();
			if (binds == null)
			{
				object[] args;
				if (parameters.Length == 0) args = new object[0];
				else if (parameters.Length == 2) args = new[] { sender, EventArgs.Empty };
				else if (parameters[0].ParameterType == typeof(GLControl)) args = new[] { sender as GLControl };
				else args = new[] { sender };
				method.Invoke(target, args);
				return;
			}
			int baseCount = CallableBaseCount(parameters, binds.Length);
			var boundArgs = new List<object>();
			if (baseCount == 2)
			{
				boundArgs.Add(sender);
				boundArgs.Add(EventArgs.Empty);
			}
			else if (baseCount == 1)
			{
				boundArgs.Add(parameters[0].ParameterType == typeof(GLControl) ? (object)(sender as GLControl) : sender);
			}
			for (int i = 0; i < binds.Length; i++) boundArgs.Add(ParseValue(binds[i], parameters[baseCount + i].ParameterType, "binds", method.Name));
			method.Invoke(target, boundArgs.ToArray());
		}

		private static void ApplyThemeOverride(GLControl control, XmlElement element, string path)
		{
			string name = element.GetAttribute("name");
			if (string.IsNullOrEmpty(name))
				throw new FormatException("Scene <" + element.LocalName + "> override at " + path + " has no name attribute.");
			try
			{
				switch (element.LocalName)
				{
					case "Color":
						control.AddThemeColorOverride(name, ParseColor(element.GetAttribute("value")));
						break;
					case "Constant":
						control.AddThemeConstantOverride(name, int.Parse(element.GetAttribute("value").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture));
						break;
					case "FontSize":
						control.AddThemeFontSizeOverride(name, int.Parse(element.GetAttribute("value").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture));
						break;
					case "Stylebox":
					{
						var stylebox = new GLStyleBox();
						if (element.HasAttribute("bg_color")) stylebox.BgColor = ParseColor(element.GetAttribute("bg_color"));
						if (element.HasAttribute("border_color")) stylebox.BorderColor = ParseColor(element.GetAttribute("border_color"));
						if (element.HasAttribute("border_width")) stylebox.BorderWidth = ParseFloatAttribute(element, "border_width");
						if (element.HasAttribute("corner_radius")) stylebox.CornerRadius = ParseFloatAttribute(element, "corner_radius");
						if (element.HasAttribute("content_margin_left")) stylebox.ContentMarginLeft = ParseFloatAttribute(element, "content_margin_left");
						if (element.HasAttribute("content_margin_top")) stylebox.ContentMarginTop = ParseFloatAttribute(element, "content_margin_top");
						if (element.HasAttribute("content_margin_right")) stylebox.ContentMarginRight = ParseFloatAttribute(element, "content_margin_right");
						if (element.HasAttribute("content_margin_bottom")) stylebox.ContentMarginBottom = ParseFloatAttribute(element, "content_margin_bottom");
						control.AddThemeStyleboxOverride(name, stylebox);
						break;
					}
					default:
						throw new FormatException("Unknown theme override kind <" + element.LocalName + "> at " + path + ".");
				}
			}
			catch (Exception ex) when (!(ex is FormatException))
			{
				throw new FormatException("Could not apply theme override <" + element.LocalName + " name=\"" + name + "\"> at " + path + ": " + ex.Message, ex);
			}
		}

		private static float ParseFloatAttribute(XmlElement element, string name)
		{
			return float.Parse(element.GetAttribute(name).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);
		}

		private GLControl BuildNode(XmlElement element, BaseRenderer renderer, string path)
		{
			// Premade instance: <Node premade="FieldRow"/> inserts another shipped
			// premade's tree (prefab composition); other attributes override the
			// instance root's properties, Godot inherited-scene style.
			string premadeName = element.GetAttribute("premade");
			if (!string.IsNullOrEmpty(premadeName))
			{
				foreach (XmlNode childNode in element.ChildNodes)
				{
					if (childNode is XmlElement)
						throw new FormatException("Scene premade instance \"" + premadeName + "\" at " + path + " cannot contain child elements.");
				}
				GLControl instance = InstantiatePremade(premadeName, renderer, instantiateOwner);
				string instanceName = element.GetAttribute("name");
				if (!string.IsNullOrEmpty(instanceName)) instance.Name = instanceName;
				if (ParseBoolAttribute(element, "unique_name") || ParseBoolAttribute(element, "unique")) instance.UniqueNameInOwner = true;
				string instanceGroups = element.GetAttribute("groups");
				if (!string.IsNullOrEmpty(instanceGroups))
				{
					foreach (string group in instanceGroups.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) instance.AddToGroup(group.Trim());
				}
				foreach (XmlAttribute attribute in element.Attributes)
				{
					string attributeName = attribute.Name;
					if (attributeName == "name" || attributeName == "type" || attributeName == "premade" || attributeName == "unique_name" || attributeName == "unique" || attributeName == "groups" || attributeName == "parent") continue;
					SetProperty(instance, attributeName, attribute.Value, path);
				}
				return instance;
			}
			string typeName = element.GetAttribute("type");
			if (string.IsNullOrEmpty(typeName) && element.LocalName != "Node" && element.LocalName != "Instance")
				typeName = element.LocalName;
			if (string.IsNullOrEmpty(typeName))
				throw new FormatException("Scene <Node> at " + path + " has no type attribute. Use type=\"Button\" or write the control as its own element (<Button>).");
			Func<BaseRenderer, GLControl> factory;
			if (!typeRegistry.TryGetValue(typeName, out factory))
			{
				string suggestion = SuggestName(typeName, typeRegistry.Keys);
				throw new FormatException("Unknown GL scene type \"" + typeName + "\" at " + path + "." +
					(suggestion != null ? " Did you mean \"" + suggestion + "\"?" : "") +
					" Types accept GL names (GLButton), Godot names (Button), shorthand (Row/Column), or customs registered with GLScene.RegisterType.");
			}
			GLControl control = factory(renderer);
			string name = element.GetAttribute("name");
			if (!string.IsNullOrEmpty(name)) control.Name = name;
			if (ParseBoolAttribute(element, "unique_name") || ParseBoolAttribute(element, "unique")) control.UniqueNameInOwner = true;
			string groupsAttr = element.GetAttribute("groups");
			if (!string.IsNullOrEmpty(groupsAttr))
			{
				foreach (string group in groupsAttr.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) control.AddToGroup(group.Trim());
			}

			// Component default variables (merged base-first) apply before instance attributes, so XML wins.
			Dictionary<string, string> componentDefaults;
			if (TryGetMergedComponentDefaults(typeName, out componentDefaults))
			{
				foreach (KeyValuePair<string, string> setting in componentDefaults)
				{
					SetProperty(control, setting.Key, setting.Value, path);
				}
			}

			// Attributes other than the reserved ones are properties (Godot writes them the same way).
			foreach (XmlAttribute attribute in element.Attributes)
			{
				string attributeName = attribute.Name;
				if (attributeName == "name" || attributeName == "type" || attributeName == "unique_name" || attributeName == "unique" || attributeName == "groups" || attributeName == "parent") continue;
				SetProperty(control, attributeName, attribute.Value, path);
			}
			// Nested child nodes and explicit <Property> elements (properties win over attributes).
			GLContainer container = control as GLContainer;
			foreach (XmlNode childNode in element.ChildNodes)
			{
				XmlElement child = childNode as XmlElement;
				if (child == null) continue;
				if (IsNodeElement(child))
				{
					if (container == null)
						throw new FormatException("Scene node " + path + " (" + typeName + ") has children but is not a container.");
					GLControl childControl = BuildNode(child, renderer, path + "/" + NodeDisplayName(child));
					GLSplitContainer split = container as GLSplitContainer;
					if (split != null)
					{
						// Scene children map onto the split's two panes in order (Godot
						// HSplit/VSplit semantics); the pane panels are internal layout
						// surface, not scene nodes, and pane content fills its pane.
						GLPanel pane;
						if (split.Panel1.GetChildren().Count == 0) pane = split.Panel1;
						else if (split.Panel2.GetChildren().Count == 0) pane = split.Panel2;
						else throw new FormatException("Scene split container at " + path + " (" + typeName + ") has more than two children; expected at most one node per pane.");
						pane.AddChild(childControl.FullRect());
					}
					else
					{
						container.AddChild(childControl);
					}
				}
				else if (child.LocalName == "Property")
				{
					string propertyName = child.GetAttribute("name");
					string value = child.HasAttribute("value") ? child.GetAttribute("value") : child.InnerText.Trim();
					if (string.IsNullOrEmpty(propertyName)) throw new FormatException("Scene <Property> at " + path + " has no name attribute.");
					SetProperty(control, propertyName, value, path);
				}
				else if (child.LocalName == "ThemeOverrides")
				{
					foreach (XmlNode overrideNode in child.ChildNodes)
					{
						XmlElement overrideElement = overrideNode as XmlElement;
						if (overrideElement != null) ApplyThemeOverride(control, overrideElement, path);
					}
				}
				else
				{
					throw new FormatException("Unknown element <" + child.LocalName + "> at " + path + ". Children are control elements (<Label>, <Column>, ...), <Node>, <Instance premade=\"...\"/>, <Property>, or <ThemeOverrides>; <Connection> belongs at the <GLScene> level.");
				}
			}
			return control;
		}

		private static bool ParseBoolAttribute(XmlElement element, string name)
		{
			if (!element.HasAttribute(name)) return false;
			return ParseBool(element.GetAttribute(name));
		}

		private static bool ParseBool(string value)
		{
			value = (value ?? string.Empty).Trim();
			return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || value == "1" ||
			       string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase);
		}

		// --- Property setting by member type ---

		private sealed class MemberAccessor
		{
			internal PropertyInfo Property;
			internal FieldInfo Field;
			internal Type MemberType => Property != null ? Property.PropertyType : Field.FieldType;
		}

		private static readonly Dictionary<string, MemberAccessor> memberCache =
			new Dictionary<string, MemberAccessor>(StringComparer.OrdinalIgnoreCase);

		private static string NormalizeMemberName(string name)
		{
			if (string.IsNullOrEmpty(name)) return string.Empty;
			if (name.IndexOf('_') < 0) return name;
			string[] parts = name.Split('_');
			var builder = new StringBuilder();
			for (int i = 0; i < parts.Length; i++)
			{
				if (parts[i].Length == 0) continue;
				builder.Append(char.ToUpperInvariant(parts[i][0]));
				if (parts[i].Length > 1) builder.Append(parts[i].Substring(1));
			}
			return builder.ToString();
		}

		private static MemberAccessor FindMember(Type type, string propertyName)
		{
			string cacheKey = type.FullName + "|" + propertyName;
			MemberAccessor cached;
			if (memberCache.TryGetValue(cacheKey, out cached)) return cached;
			string normalized = NormalizeMemberName(propertyName);
			MemberAccessor result = null;
			PropertyInfo[] properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
			for (int i = 0; i < properties.Length; i++)
			{
				PropertyInfo property = properties[i];
				if (!property.CanWrite || property.GetIndexParameters().Length > 0) continue;
				if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase) ||
				    string.Equals(property.Name, normalized, StringComparison.OrdinalIgnoreCase))
				{
					result = new MemberAccessor { Property = property };
					break;
				}
			}
			if (result == null)
			{
				FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
				for (int i = 0; i < fields.Length; i++)
				{
					FieldInfo field = fields[i];
					if (field.IsInitOnly) continue;
					if (string.Equals(field.Name, propertyName, StringComparison.OrdinalIgnoreCase) ||
					    string.Equals(field.Name, normalized, StringComparison.OrdinalIgnoreCase))
					{
						result = new MemberAccessor { Field = field };
						break;
					}
				}
			}
			memberCache[cacheKey] = result;
			return result;
		}

		/// <summary>Closest candidate name by edit distance (case/underscore-insensitive), or null when nothing is close.</summary>
		private static string SuggestName(string input, IEnumerable<string> candidates)
		{
			string needle = (input ?? string.Empty).Replace("_", string.Empty).ToLowerInvariant();
			string best = null;
			int bestDistance = int.MaxValue;
			foreach (string candidate in candidates)
			{
				string folded = candidate.Replace("_", string.Empty).ToLowerInvariant();
				int distance = EditDistance(needle, folded);
				if (distance < bestDistance)
				{
					bestDistance = distance;
					best = candidate;
				}
			}
			return bestDistance <= 2 || (best != null && best.Replace("_", string.Empty).ToLowerInvariant().StartsWith(needle) && needle.Length >= 3) ? best : null;
		}

		private static int EditDistance(string a, string b)
		{
			int[,] distance = new int[a.Length + 1, b.Length + 1];
			for (int i = 0; i <= a.Length; i++) distance[i, 0] = i;
			for (int j = 0; j <= b.Length; j++) distance[0, j] = j;
			for (int i = 1; i <= a.Length; i++)
			{
				for (int j = 1; j <= b.Length; j++)
				{
					int cost = a[i - 1] == b[j - 1] ? 0 : 1;
					distance[i, j] = System.Math.Min(System.Math.Min(distance[i - 1, j] + 1, distance[i, j - 1] + 1), distance[i - 1, j - 1] + cost);
				}
			}
			return distance[a.Length, b.Length];
		}

		private static string SuggestMember(Type type, string propertyName)
		{
			var candidates = new List<string>();
			foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
			{
				if (property.CanWrite) candidates.Add(property.Name);
			}
			foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
			{
				if (!field.IsInitOnly) candidates.Add(field.Name);
			}
			candidates.Add("expand_horizontal");
			candidates.Add("expand_vertical");
			candidates.Add("margin");
			return SuggestName(NormalizeMemberName(propertyName), candidates);
		}

		internal static void SetProperty(GLControl control, string propertyName, string value, string context = null)
		{
			string where = string.IsNullOrEmpty(context) ? control.GetType().Name : context;
			// Friendly authoring shorthands (checked before reflection members).
			string normalizedName = NormalizeMemberName(propertyName);
			if (string.Equals(normalizedName, "Expand", StringComparison.OrdinalIgnoreCase) ||
			    string.Equals(normalizedName, "ExpandHorizontal", StringComparison.OrdinalIgnoreCase) ||
			    string.Equals(normalizedName, "ExpandVertical", StringComparison.OrdinalIgnoreCase))
			{
				bool expand;
				try { expand = ParseBool(value); }
				catch (Exception ex) { throw new FormatException("Could not set property \"" + propertyName + "\" at " + where + ": " + ex.Message, ex); }
				if (string.Equals(normalizedName, "ExpandHorizontal", StringComparison.OrdinalIgnoreCase) || string.Equals(normalizedName, "Expand", StringComparison.OrdinalIgnoreCase))
					control.SizeFlagsHorizontal = expand ? GLSizeFlags.ExpandFill : GLSizeFlags.Fill;
				if (string.Equals(normalizedName, "ExpandVertical", StringComparison.OrdinalIgnoreCase) || string.Equals(normalizedName, "Expand", StringComparison.OrdinalIgnoreCase))
					control.SizeFlagsVertical = expand ? GLSizeFlags.ExpandFill : GLSizeFlags.Fill;
				return;
			}
			GLMarginContainer marginContainer = control as GLMarginContainer;
			if (marginContainer != null &&
			    (string.Equals(normalizedName, "Margin", StringComparison.OrdinalIgnoreCase) ||
			     string.Equals(normalizedName, "MarginHorizontal", StringComparison.OrdinalIgnoreCase) ||
			     string.Equals(normalizedName, "MarginVertical", StringComparison.OrdinalIgnoreCase)))
			{
				float marginValue;
				try { marginValue = float.Parse((value ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture); }
				catch (Exception ex) { throw new FormatException("Could not set property \"" + propertyName + "\" at " + where + ": margin values are plain numbers, got \"" + value + "\".", ex); }
				if (string.Equals(normalizedName, "MarginVertical", StringComparison.OrdinalIgnoreCase))
				{
					marginContainer.MarginTop = marginValue;
					marginContainer.MarginBottom = marginValue;
				}
				else if (string.Equals(normalizedName, "MarginHorizontal", StringComparison.OrdinalIgnoreCase))
				{
					marginContainer.MarginLeft = marginValue;
					marginContainer.MarginRight = marginValue;
				}
				else
				{
					marginContainer.MarginLeft = marginContainer.MarginTop = marginContainer.MarginRight = marginContainer.MarginBottom = marginValue;
				}
				return;
			}
			// GLTabBar tabs: comma-separated titles (editor previews have no host to call SetTabs).
			GLTabBar tabBarControl = control as GLTabBar;
			if (tabBarControl != null && string.Equals(normalizedName, "Tabs", StringComparison.OrdinalIgnoreCase))
			{
				List<string> titles = new List<string>();
				if (!string.IsNullOrEmpty(value))
				{
					foreach (string title in value.Split(','))
					{
						string trimmed = title.Trim();
						if (trimmed.Length > 0) titles.Add(trimmed);
					}
				}
				tabBarControl.SetTabs(titles.ToArray());
				return;
			}
			// List-valued members (e.g. GLDropdown.Items): semicolon-separated strings.
			MemberAccessor member = FindMember(control.GetType(), propertyName);
			if (member == null && string.Equals(NormalizeMemberName(propertyName), "Items", StringComparison.OrdinalIgnoreCase))
			{
				// Readonly List<string> fields are not settable members; fill them instead.
				FieldInfo itemsField = control.GetType().GetField("Items", BindingFlags.Public | BindingFlags.Instance);
				if (itemsField != null && itemsField.FieldType == typeof(List<string>))
				{
					var list = (List<string>)itemsField.GetValue(control);
					list.Clear();
					if (!string.IsNullOrEmpty(value))
					{
						foreach (string item in value.Split(';')) list.Add(item);
					}
					return;
				}
			}
			if (member == null)
			{
				string suggestion = SuggestMember(control.GetType(), propertyName);
				throw new FormatException("Unknown property \"" + propertyName + "\" on " + control.GetType().Name + " (scene node " + where + ")." +
					(suggestion != null ? " Did you mean \"" + suggestion + "\"?" : "") +
					" Properties use snake_case (custom_minimum_size, size_flags_horizontal) or the C# member name.");
			}
			object parsed = ParseValue(value, member.MemberType, propertyName, where);
			try
			{
				if (member.Property != null) member.Property.SetValue(control, parsed, null);
				else member.Field.SetValue(control, parsed);
			}
			catch (Exception ex)
			{
				throw new FormatException("Could not set property \"" + propertyName + "\" on " + control.GetType().Name + " (scene node " + where + "): " + ex.Message, ex);
			}
		}

		internal static object ParseValue(string value, Type targetType, string propertyName, string context)
		{
			Type type = Nullable.GetUnderlyingType(targetType) ?? targetType;
			string text = value ?? string.Empty;
			try
			{
				if (type == typeof(string)) return text;
				if (type == typeof(bool)) return ParseBool(text);
				if (type == typeof(int)) return int.Parse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
				if (type == typeof(long)) return long.Parse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
				if (type == typeof(float)) return float.Parse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);
				if (type == typeof(double)) return double.Parse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);
				if (type.IsEnum)
				{
					try { return Enum.Parse(type, text.Trim(), true); }
					catch (ArgumentException)
					{
						long numeric;
						if (long.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out numeric)) return Enum.ToObject(type, numeric);
						throw new FormatException("Invalid value \"" + text + "\" for enum " + type.Name + " at " + context + ". Valid values: " + string.Join(", ", Enum.GetNames(type)) + " (or a number).");
					}
				}
				if (type == typeof(Vector2)) return ParseVector2(text);
				if (type == typeof(Color128)) return ParseColor(text);
				if (type == typeof(List<string>))
				{
					var list = new List<string>();
					if (!string.IsNullOrEmpty(text)) list.AddRange(text.Split(';'));
					return list;
				}
				if (type == typeof(string[])) return string.IsNullOrEmpty(text) ? new string[0] : text.Split(';');
			}
			catch (Exception ex) when (!(ex is FormatException))
			{
				throw new FormatException("Invalid value \"" + text + "\" for property \"" + propertyName + "\" (" + type.Name + ") at " + context + ".", ex);
			}
			throw new FormatException("Property \"" + propertyName + "\" has unsupported type " + type.Name + " at " + context + ".");
		}

		private static Vector2 ParseVector2(string text)
		{
			string trimmed = (text ?? string.Empty).Trim();
			string[] parts = trimmed.Split(new[] { ',', ' ', '\t', 'x', 'X' }, StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length == 1)
			{
				double uniform = double.Parse(parts[0], CultureInfo.InvariantCulture);
				return new Vector2(uniform, uniform);
			}
			if (parts.Length != 2) throw new FormatException("Vector2 value must be \"x,y\", \"WxH\", or a single number, got \"" + text + "\".");
			return new Vector2(double.Parse(parts[0], CultureInfo.InvariantCulture), double.Parse(parts[1], CultureInfo.InvariantCulture));
		}

		private static Color128 ParseColor(string text)
		{
			string trimmed = (text ?? string.Empty).Trim();
			Color128 color;
			if (trimmed.StartsWith("#") && GLTextUtils.TryParseColorHex(trimmed, out color)) return color;
			string[] parts = trimmed.Split(',');
			if (parts.Length == 3 || parts.Length == 4)
			{
				float r = float.Parse(parts[0].Trim(), CultureInfo.InvariantCulture);
				float g = float.Parse(parts[1].Trim(), CultureInfo.InvariantCulture);
				float b = float.Parse(parts[2].Trim(), CultureInfo.InvariantCulture);
				float a = parts.Length == 4 ? float.Parse(parts[3].Trim(), CultureInfo.InvariantCulture) : 1f;
				return new Color128(r, g, b, a);
			}
			throw new FormatException("Color value must be \"r,g,b[,a]\" (0..1) or \"#RRGGBB\", got \"" + text + "\".");
		}

		// --- Saving (tree -> editable XML) ---

		private static readonly HashSet<string> SaveSkipMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"Parent", "Children", "Root", "Owner", "Renderer", "Style", "Theme", "Texture",
			"Location", "Position", "GlobalLocation", "GlobalPosition", "LocalLocation", "Begin", "End",
			"IsInsideTree", "CanFocus", "HasFocus", "DesiredWidth", "DesiredHeight", "LayoutMode",
			"Name", "Visible", "CustomMinimumSize", "CustomMaximumSize", "MinSize",
			"AnchorLeft", "AnchorTop", "AnchorRight", "AnchorBottom",
			"OffsetLeft", "OffsetTop", "OffsetRight", "OffsetBottom",
			"SizeFlagsHorizontal", "SizeFlagsVertical", "SizeFlagsStretchRatio", "StretchRatio",
			"PivotOffset", "PivotOffsetRatio", "Modulate", "SelfModulate", "TooltipText", "ClipContents",
			"PropagateMaximumSize", "FocusMode", "MouseFilter", "MouseDefaultCursorShape",
			"FocusBehaviorRecursive", "MouseBehaviorRecursive", "UniqueNameInOwner",
			"Scale", "Rotation", "RotationDegrees",
			"OffsetTransformEnabled", "OffsetTransformVisualOnly", "OffsetTransformPivot", "OffsetTransformPivotRatio",
			"OffsetTransformScale", "OffsetTransformRotation", "OffsetTransformPosition", "OffsetTransformPositionRatio"
		};

		/// <summary>Serializes a control tree to editable scene XML, including <c>&lt;Connection&gt;</c> elements for named-method handlers (in-tree targets by absolute node path, external owner-script targets as to="."). Lambda/closure handlers and static handlers cannot be named in XML and are skipped.</summary>
		public static string Save(GLControl root)
		{
			if (root == null) throw new ArgumentNullException(nameof(root));
			var doc = new XmlDocument();
			XmlElement sceneElement = doc.CreateElement("GLScene");
			doc.AppendChild(sceneElement);
			sceneElement.AppendChild(WriteNode(doc, root, root.Renderer));
			WriteConnections(doc, sceneElement, root);
			var settings = new XmlWriterSettings { Indent = true, OmitXmlDeclaration = true, NewLineChars = "\r\n" };
			var builder = new StringBuilder();
			using (XmlWriter writer = XmlWriter.Create(builder, settings)) doc.Save(writer);
			return builder.ToString();
		}

		private static void WriteConnections(XmlDocument doc, XmlElement sceneElement, GLControl root)
		{
			var paths = new Dictionary<GLControl, string>();
			var controls = new List<GLControl>();
			CollectPaths(root, "/" + (root.Name ?? string.Empty), paths, controls);
			var seen = new HashSet<string>();
			foreach (GLControl control in controls)
			{
				foreach (GLSignalConnectionInfo connection in control.GetAllSignalConnections())
				{
					object target = connection.Handler.Target;
					string methodName = connection.Handler.Method.Name;
					if (target == null || methodName.Contains("<")) continue;
					EmitConnection(doc, sceneElement, paths, seen, control, connection.Signal, target, methodName);
				}
				foreach (GLSceneConnectionRecord record in control.GetSceneConnectionRecords())
				{
					EmitConnection(doc, sceneElement, paths, seen, control, record.Signal, record.Target, record.Method, record.Binds);
				}
			}
		}

		private static void CollectPaths(GLControl control, string path, Dictionary<GLControl, string> paths, List<GLControl> controls)
		{
			paths[control] = path;
			controls.Add(control);
			GLContainer container = control as GLContainer;
			if (container == null) return;
			foreach (GLControl child in container.GetChildren())
			{
				if (child != null) CollectPaths(child, path + "/" + (child.Name ?? string.Empty), paths, controls);
			}
		}

		private static void EmitConnection(XmlDocument doc, XmlElement sceneElement, Dictionary<GLControl, string> paths, HashSet<string> seen,
			GLControl source, string signal, object target, string methodName, string binds = null)
		{
			if (string.IsNullOrEmpty(signal) || string.IsNullOrEmpty(methodName) || methodName.Contains("<") || target == null) return;
			string to;
			GLControl targetControl = target as GLControl;
			if (targetControl != null)
			{
				if (!paths.TryGetValue(targetControl, out to)) return;
			}
			else
			{
				to = ".";
			}
			string from;
			if (!paths.TryGetValue(source, out from)) return;
			string key = source.GetCanonicalSignalName(signal) + "\n" + from + "\n" + to + "\n" + methodName + "\n" + (binds ?? string.Empty);
			if (!seen.Add(key)) return;
			XmlElement element = doc.CreateElement("Connection");
			element.SetAttribute("signal", signal);
			element.SetAttribute("from", from);
			element.SetAttribute("to", to);
			element.SetAttribute("method", methodName);
			if (!string.IsNullOrEmpty(binds)) element.SetAttribute("binds", binds);
			sceneElement.AppendChild(element);
		}

		private static XmlElement WriteNode(XmlDocument doc, GLControl control, BaseRenderer renderer)
		{
			XmlElement element = doc.CreateElement("Node");
			element.SetAttribute("name", control.Name ?? string.Empty);
			element.SetAttribute("type", control.GetType().Name);
			if (control.UniqueNameInOwner) element.SetAttribute("unique_name", "true");
			List<string> groups = control.GetGroups();
			if (groups.Count > 0) element.SetAttribute("groups", string.Join(",", groups.ToArray()));

			// Core Godot properties first (only when non-default).
			// Plain-parented controls (root, or parent is not a sorting container) keep their
			// authored position; container-sorted children re-derive it on load. Written before
			// anchors/offsets so an anchored load ends with the offset-synced rect.
			GLContainer parentContainer = control.Parent as GLContainer;
			bool parentSorts = parentContainer != null && parentContainer.IsSortingContainer;
			if (!parentSorts && (control.Location.X != 0.0 || control.Location.Y != 0.0))
				element.SetAttribute("position", FormatVector2(control.Location));
			if (control.UseAnchors)
			{
				SetAttrIf(element, "anchor_left", FormatFloat(control.AnchorLeft), control.AnchorLeft != 0f);
				SetAttrIf(element, "anchor_top", FormatFloat(control.AnchorTop), control.AnchorTop != 0f);
				SetAttrIf(element, "anchor_right", FormatFloat(control.AnchorRight), control.AnchorRight != 0f);
				SetAttrIf(element, "anchor_bottom", FormatFloat(control.AnchorBottom), control.AnchorBottom != 0f);
				SetAttrIf(element, "offset_left", FormatFloat(control.OffsetLeft), control.OffsetLeft != 0f);
				SetAttrIf(element, "offset_top", FormatFloat(control.OffsetTop), control.OffsetTop != 0f);
				SetAttrIf(element, "offset_right", FormatFloat(control.OffsetRight), control.OffsetRight != 0f);
				SetAttrIf(element, "offset_bottom", FormatFloat(control.OffsetBottom), control.OffsetBottom != 0f);
			}
			Vector2 customMin = control.CustomMinimumSize;
			if (customMin.X != 0.0 || customMin.Y != 0.0) element.SetAttribute("custom_minimum_size", FormatVector2(customMin));
			Vector2 customMax = control.CustomMaximumSize;
			if (customMax.X != -1.0 || customMax.Y != -1.0) element.SetAttribute("custom_maximum_size", FormatVector2(customMax));
			if (control.SizeFlagsHorizontal != GLSizeFlags.Fill) element.SetAttribute("size_flags_horizontal", FormatEnum(control.SizeFlagsHorizontal));
			if (control.SizeFlagsVertical != GLSizeFlags.Fill) element.SetAttribute("size_flags_vertical", FormatEnum(control.SizeFlagsVertical));
			if (Math.Abs(control.StretchRatio - 1f) > 0.0001f) element.SetAttribute("size_flags_stretch_ratio", FormatFloat(control.StretchRatio));
			if (!control.IsVisible) element.SetAttribute("visible", "false");
			if (control.PivotOffset.X != 0.0 || control.PivotOffset.Y != 0.0) element.SetAttribute("pivot_offset", FormatVector2(control.PivotOffset));
			if (control.PivotOffsetRatio.X != 0f || control.PivotOffsetRatio.Y != 0f) element.SetAttribute("pivot_offset_ratio", FormatVector2(control.PivotOffsetRatio));
			if (Math.Abs(control.Scale.X - 1.0) > 0.0001 || Math.Abs(control.Scale.Y - 1.0) > 0.0001) element.SetAttribute("scale", FormatVector2(control.Scale));
			if (Math.Abs(control.Rotation) > 0.00001f) element.SetAttribute("rotation", FormatFloat(control.Rotation));
			if (control.OffsetTransformEnabled)
			{
				element.SetAttribute("offset_transform_enabled", "true");
				if (control.OffsetTransformPosition.X != 0f || control.OffsetTransformPosition.Y != 0f) element.SetAttribute("offset_transform_position", FormatVector2(control.OffsetTransformPosition));
				if (control.OffsetTransformPositionRatio.X != 0f || control.OffsetTransformPositionRatio.Y != 0f) element.SetAttribute("offset_transform_position_ratio", FormatVector2(control.OffsetTransformPositionRatio));
				if (!control.OffsetTransformVisualOnly) element.SetAttribute("offset_transform_visual_only", "false");
			}
			if (!IsWhite(control.Modulate)) element.SetAttribute("modulate", FormatColor(control.Modulate));
			if (!IsWhite(control.SelfModulate)) element.SetAttribute("self_modulate", FormatColor(control.SelfModulate));
			if (!string.IsNullOrEmpty(control.TooltipText)) element.SetAttribute("tooltip_text", control.TooltipText);
			if (control.ClipContents) element.SetAttribute("clip_contents", "true");
			if (control.PropagateMaximumSize) element.SetAttribute("propagate_maximum_size", "true");
			if (control.FocusMode != GLFocusMode.None) element.SetAttribute("focus_mode", FormatEnum(control.FocusMode));
			if (control.MouseFilter != GLMouseFilter.Stop) element.SetAttribute("mouse_filter", FormatEnum(control.MouseFilter));
			if (control.MouseDefaultCursorShape != GLCursorShape.Arrow) element.SetAttribute("mouse_default_cursor_shape", FormatEnum(control.MouseDefaultCursorShape));
			if (control.FocusBehaviorRecursive != GLFocusBehaviorRecursive.Inherited) element.SetAttribute("focus_behavior_recursive", FormatEnum(control.FocusBehaviorRecursive));
			if (control.MouseBehaviorRecursive != GLMouseBehaviorRecursive.Inherited) element.SetAttribute("mouse_behavior_recursive", FormatEnum(control.MouseBehaviorRecursive));

			WriteSerializableMembers(doc, element, control, renderer);
			WriteOverrides(doc, element, control);

			GLContainer container = control as GLContainer;
			if (container != null)
			{
				foreach (GLControl child in container.GetChildren())
				{
					if (child != null) element.AppendChild(WriteNode(doc, child, renderer));
				}
			}
			return element;
		}

		/// <summary>Writes local theme overrides (colours/constants/font sizes/styleboxes) as a <c>&lt;ThemeOverrides&gt;</c> element. Font/icon overrides hold resource references and stay code-side (like textures/themes), as do the shared Theme resource itself.</summary>
		private static void WriteOverrides(XmlDocument doc, XmlElement element, GLControl control)
		{
			List<KeyValuePair<string, Color128>> colors = control.GetLocalThemeColorOverrides();
			List<KeyValuePair<string, int>> constants = control.GetThemeConstantOverrides();
			List<KeyValuePair<string, int>> fontSizes = control.GetThemeFontSizeOverrides();
			List<KeyValuePair<string, GLStyleBox>> styleboxes = control.GetThemeStyleboxOverrides();
			if (colors.Count == 0 && constants.Count == 0 && fontSizes.Count == 0 && styleboxes.Count == 0) return;
			XmlElement overrides = doc.CreateElement("ThemeOverrides");
			foreach (KeyValuePair<string, Color128> pair in colors)
			{
				XmlElement item = doc.CreateElement("Color");
				item.SetAttribute("name", pair.Key);
				item.SetAttribute("value", FormatColor(pair.Value));
				overrides.AppendChild(item);
			}
			foreach (KeyValuePair<string, int> pair in constants)
			{
				XmlElement item = doc.CreateElement("Constant");
				item.SetAttribute("name", pair.Key);
				item.SetAttribute("value", pair.Value.ToString(CultureInfo.InvariantCulture));
				overrides.AppendChild(item);
			}
			foreach (KeyValuePair<string, int> pair in fontSizes)
			{
				XmlElement item = doc.CreateElement("FontSize");
				item.SetAttribute("name", pair.Key);
				item.SetAttribute("value", pair.Value.ToString(CultureInfo.InvariantCulture));
				overrides.AppendChild(item);
			}
			foreach (KeyValuePair<string, GLStyleBox> pair in styleboxes)
			{
				if (pair.Value == null) continue;
				GLStyleBox box = pair.Value;
				XmlElement item = doc.CreateElement("Stylebox");
				item.SetAttribute("name", pair.Key);
				if (!box.BgColor.Equals(new Color128(0f, 0f, 0f, 0f))) item.SetAttribute("bg_color", FormatColor(box.BgColor));
				if (!box.BorderColor.Equals(new Color128(0f, 0f, 0f, 0f))) item.SetAttribute("border_color", FormatColor(box.BorderColor));
				if (box.BorderWidth != 0f) item.SetAttribute("border_width", FormatFloat(box.BorderWidth));
				if (Math.Abs(box.CornerRadius - 4f) > 0.0001f) item.SetAttribute("corner_radius", FormatFloat(box.CornerRadius));
				if (box.ContentMarginLeft != -1f) item.SetAttribute("content_margin_left", FormatFloat(box.ContentMarginLeft));
				if (box.ContentMarginTop != -1f) item.SetAttribute("content_margin_top", FormatFloat(box.ContentMarginTop));
				if (box.ContentMarginRight != -1f) item.SetAttribute("content_margin_right", FormatFloat(box.ContentMarginRight));
				if (box.ContentMarginBottom != -1f) item.SetAttribute("content_margin_bottom", FormatFloat(box.ContentMarginBottom));
				overrides.AppendChild(item);
			}
			if (overrides.HasChildNodes) element.AppendChild(overrides);
		}

		private static void SetAttrIf(XmlElement element, string name, string value, bool condition)
		{
			if (condition) element.SetAttribute(name, value);
		}

		private static bool IsWhite(Color128 color)
		{
			return Math.Abs(color.R - 1f) < 0.0001f && Math.Abs(color.G - 1f) < 0.0001f && Math.Abs(color.B - 1f) < 0.0001f && Math.Abs(color.A - 1f) < 0.0001f;
		}

		private static void WriteSerializableMembers(XmlDocument doc, XmlElement element, GLControl control, BaseRenderer renderer)
		{
			// Default instance of the same type for diffing (only when creatable headlessly).
			GLControl defaults = null;
			try { defaults = CreateRegistered(control.GetType().Name, renderer); }
			catch { defaults = null; }

			Type type = control.GetType();
			foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
			{
				if (!property.CanWrite || !property.CanRead || property.GetIndexParameters().Length > 0) continue;
				WriteMemberIfChanged(element, control, defaults, property.Name, property.PropertyType,
					() => property.GetValue(control, null), defaults == null ? null : (Func<object>)(() => property.GetValue(defaults, null)));
			}
			foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
			{
				if (field.IsInitOnly) continue;
				if (typeof(Delegate).IsAssignableFrom(field.FieldType)) continue;
				FieldInfo captured = field;
				WriteMemberIfChanged(element, control, defaults, field.Name, field.FieldType,
					() => captured.GetValue(control), defaults == null ? null : (Func<object>)(() => captured.GetValue(defaults)));
			}
			// Readonly List<string> members (GLDropdown.Items): emit as items="a;b;c".
			foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
			{
				if (field.FieldType != typeof(List<string>) || SaveSkipMembers.Contains(field.Name)) continue;
				if (element.HasAttribute(field.Name)) continue;
				var list = field.GetValue(control) as List<string>;
				if (list == null || list.Count == 0) continue;
				bool usable = true;
				foreach (string item in list) if (item != null && item.Contains(";")) usable = false;
				if (usable) element.SetAttribute(field.Name.ToLowerInvariant(), string.Join(";", list.ToArray()));
			}
		}

		private static void WriteMemberIfChanged(XmlElement element, GLControl control, GLControl defaults, string memberName, Type memberType,
			Func<object> getValue, Func<object> getDefault)
		{
			if (SaveSkipMembers.Contains(memberName)) return;
			if (!IsSerializableType(memberType)) return;
			object value;
			try { value = getValue(); }
			catch { return; }
			if (getDefault != null)
			{
				object defaultValue;
				try { defaultValue = getDefault(); }
				catch { return; }
				if (ValuesEqual(value, defaultValue)) return;
			}
			string formatted = FormatValue(value, memberType);
			if (formatted == null) return;
			// Attribute names are XML-safe lower-camel forms of the member names.
			element.SetAttribute(ToAttributeName(memberName), formatted);
		}

		private static string ToAttributeName(string memberName)
		{
			// PascalCase -> snake_case (Text -> text, BoxSize -> box_size, ValueFormat -> value_format).
			var builder = new StringBuilder();
			for (int i = 0; i < memberName.Length; i++)
			{
				char c = memberName[i];
				if (char.IsUpper(c))
				{
					if (i > 0) builder.Append('_');
					builder.Append(char.ToLowerInvariant(c));
				}
				else builder.Append(c);
			}
			return builder.ToString();
		}

		private static bool IsSerializableType(Type type)
		{
			Type underlying = Nullable.GetUnderlyingType(type) ?? type;
			return underlying == typeof(string) || underlying == typeof(bool) || underlying == typeof(int) ||
			       underlying == typeof(long) || underlying == typeof(float) || underlying == typeof(double) ||
			       underlying == typeof(Vector2) || underlying == typeof(Color128) || underlying.IsEnum ||
			       underlying == typeof(List<string>) || underlying == typeof(string[]);
		}

		private static bool ValuesEqual(object a, object b)
		{
			if (ReferenceEquals(a, b)) return true;
			if (a == null || b == null) return false;
			if (a is Vector2 && b is Vector2) return (Vector2)a == (Vector2)b;
			if (a is Color128 && b is Color128)
			{
				Color128 ca = (Color128)a, cb = (Color128)b;
				return ca.R == cb.R && ca.G == cb.G && ca.B == cb.B && ca.A == cb.A;
			}
			if (a is float && b is float) return Math.Abs((float)a - (float)b) < 0.000001f;
			if (a is double && b is double) return Math.Abs((double)a - (double)b) < 0.0000001;
			if (a is List<string> && b is List<string>)
			{
				var la = (List<string>)a;
				var lb = (List<string>)b;
				if (la.Count != lb.Count) return false;
				for (int i = 0; i < la.Count; i++) if (la[i] != lb[i]) return false;
				return true;
			}
			return a.Equals(b);
		}

		private static string FormatValue(object value, Type memberType)
		{
			if (value == null) return null;
			Type type = Nullable.GetUnderlyingType(memberType) ?? memberType;
			if (type == typeof(string)) return (string)value;
			if (type == typeof(bool)) return (bool)value ? "true" : "false";
			if (type == typeof(int)) return ((int)value).ToString(CultureInfo.InvariantCulture);
			if (type == typeof(long)) return ((long)value).ToString(CultureInfo.InvariantCulture);
			if (type == typeof(float)) return FormatFloat((float)value);
			if (type == typeof(double)) return FormatDouble((double)value);
			if (type == typeof(Vector2)) return FormatVector2((Vector2)value);
			if (type == typeof(Color128)) return FormatColor((Color128)value);
			if (type.IsEnum) return FormatEnum(value);
			if (type == typeof(List<string>))
			{
				var list = (List<string>)value;
				foreach (string item in list) if (item != null && item.Contains(";")) return null;
				return string.Join(";", list.ToArray());
			}
			if (type == typeof(string[])) return string.Join(";", (string[])value);
			return null;
		}

		private static string FormatEnum(object value)
		{
			string name = Enum.GetName(value.GetType(), value);
			return name ?? Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
		}

		internal static string FormatFloat(float value) => FormatDouble(value);

		internal static string FormatDouble(double value)
		{
			if (Math.Abs(value - Math.Round(value)) < 0.0005) return ((long)Math.Round(value)).ToString(CultureInfo.InvariantCulture);
			return value.ToString("0.###", CultureInfo.InvariantCulture);
		}

		internal static string FormatVector2(Vector2 value) => FormatDouble(value.X) + "," + FormatDouble(value.Y);

		internal static string FormatColor(Color128 color)
		{
			return FormatFloat(color.R) + "," + FormatFloat(color.G) + "," + FormatFloat(color.B) + "," + FormatFloat(color.A);
		}

		// --- Duplicate (Godot Node.duplicate) ---

		/// <summary>
		/// Deep-clones a control tree (Godot duplicate()): structure, properties, style,
		/// theme state, groups and unique-name flags are copied; event handler fields are
		/// NOT copied by default (pass <paramref name="copySignalConnections"/> for Godot's
		/// DUPLICATE_SIGNALS behaviour: named-method handlers are rebound, in-tree targets
		/// remapped to the clone, external owner-script targets kept as-is).
		/// Resources (textures, fonts, the Theme resource) are shared by reference, as in Godot.
		/// </summary>
		public static GLControl Duplicate(GLControl source, bool copySignalConnections = false)
		{
			if (source == null) throw new ArgumentNullException(nameof(source));
			var map = new Dictionary<GLControl, GLControl>();
			GLControl clone = DuplicateNode(source, map);
			SetOwners(clone, clone);
			if (copySignalConnections) CopyConnections(map);
			return clone;
		}

		private static void CopyConnections(Dictionary<GLControl, GLControl> map)
		{
			var applied = new Dictionary<GLControl, HashSet<string>>();
			foreach (KeyValuePair<GLControl, GLControl> pair in map)
			{
				GLControl sourceControl = pair.Key;
				GLControl cloneControl = pair.Value;
				foreach (GLSignalConnectionInfo connection in sourceControl.GetAllSignalConnections())
				{
					object target = connection.Handler.Target;
					string methodName = connection.Handler.Method.Name;
					if (target == null || methodName.Contains("<")) continue;
					ApplyCopiedConnection(applied, cloneControl, connection.Signal, target, methodName, map);
				}
				foreach (GLSceneConnectionRecord record in sourceControl.GetSceneConnectionRecords())
				{
					ApplyCopiedConnection(applied, cloneControl, record.Signal, record.Target, record.Method, map, record.Binds);
				}
			}
		}

		private static void ApplyCopiedConnection(Dictionary<GLControl, HashSet<string>> applied, GLControl cloneControl, string signal, object target, string methodName, Dictionary<GLControl, GLControl> map, string bindsText = null)
		{
			string[] binds = ParseBinds(bindsText);
			object newTarget = target;
			GLControl targetControl = target as GLControl;
			GLControl mapped;
			if (targetControl != null && map.TryGetValue(targetControl, out mapped)) newTarget = mapped;
			HashSet<string> keys;
			if (!applied.TryGetValue(cloneControl, out keys))
			{
				keys = new HashSet<string>();
				applied[cloneControl] = keys;
			}
			string key = cloneControl.GetCanonicalSignalName(signal) + "\n" + methodName + "\n" + (bindsText ?? string.Empty) + "\n" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(newTarget);
			if (!keys.Add(key)) return;
			MethodInfo methodInfo = ResolveCallable(newTarget.GetType(), methodName, binds);
			if (methodInfo == null) return;
			ParameterInfo[] parameters = methodInfo.GetParameters();
			if (binds == null && parameters.Length == 2 && parameters[0].ParameterType == typeof(object) && parameters[1].ParameterType == typeof(EventArgs))
			{
				cloneControl.Connect(signal, (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), newTarget, methodInfo));
			}
			else
			{
				cloneControl.Connect(signal, (sender, args) => InvokeCallable(newTarget, methodInfo, sender, binds));
			}
			cloneControl.RecordSceneConnection(signal, newTarget, methodName, bindsText);
		}

		private static GLControl DuplicateNode(GLControl source, Dictionary<GLControl, GLControl> map)
		{
			GLControl clone = CreateRegistered(source.GetType().Name, source.Renderer);
			if (clone == null)
			{
				// Unregistered type: allocate without running the constructor and restore the renderer.
#if NETFRAMEWORK
				clone = (GLControl)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(source.GetType());
#else
				clone = (GLControl)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(source.GetType());
#endif
				SetRendererField(clone, source.Renderer);
			}
			map[source] = clone;
			CopyMembers(source, clone);
			GLSplitContainer sourceSplit = source as GLSplitContainer;
			GLSplitContainer cloneSplit = clone as GLSplitContainer;
			if (sourceSplit != null && cloneSplit != null)
			{
				map[sourceSplit.Panel1] = cloneSplit.Panel1;
				map[sourceSplit.Panel2] = cloneSplit.Panel2;
				foreach (GLControl child in sourceSplit.Panel1.GetChildren())
				{
					if (child != null) cloneSplit.Panel1.AddChild(DuplicateNode(child, map));
				}
				foreach (GLControl child in sourceSplit.Panel2.GetChildren())
				{
					if (child != null) cloneSplit.Panel2.AddChild(DuplicateNode(child, map));
				}
				return clone;
			}
			GLContainer sourceContainer = source as GLContainer;
			GLContainer cloneContainer = clone as GLContainer;
			if (sourceContainer != null && cloneContainer != null)
			{
				foreach (GLControl child in sourceContainer.GetChildren())
				{
					if (child != null) cloneContainer.AddChild(DuplicateNode(child, map));
				}
			}
			return clone;
		}

		private static void SetRendererField(GLControl clone, BaseRenderer renderer)
		{
			FieldInfo field = typeof(GLControl).GetField("Renderer", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
			if (field != null) field.SetValue(clone, renderer);
		}

		private static void CopyMembers(GLControl source, GLControl clone)
		{
			Type type = source.GetType();
			try
			{
				if (clone.Style == null && source.Style != null) clone.Style = source.Style.Clone();
				else if (source.Style != null) clone.Style = source.Style.Clone();
			}
			catch { }
			try { clone.CopyThemeStateFrom(source); } catch { }
			try { clone.CopyGroupsFrom(source); } catch { }
			try { clone.UniqueNameInOwner = source.UniqueNameInOwner; } catch { }

			foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
			{
				if (!property.CanWrite || !property.CanRead || property.GetIndexParameters().Length > 0) continue;
				if (SaveSkipMembers.Contains(property.Name) && !IsCopyableCoreProperty(property.Name)) continue;
				if (typeof(Delegate).IsAssignableFrom(property.PropertyType)) continue;
				try
				{
					object value = property.GetValue(source, null);
					property.SetValue(clone, value, null);
				}
				catch { }
			}
			foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
			{
				if (field.IsInitOnly) continue;
				if (typeof(Delegate).IsAssignableFrom(field.FieldType)) continue;
				if (field.Name == "Parent" || field.Name == "Children") continue;
				try
				{
					object value = field.GetValue(source);
					field.SetValue(clone, value);
				}
				catch { }
			}
		}

		private static bool IsCopyableCoreProperty(string name)
		{
			// Core properties that ARE plain state and must clone even though Save writes them itself.
			switch (name)
			{
				case "CustomMinimumSize":
				case "CustomMaximumSize":
				case "AnchorLeft":
				case "AnchorTop":
				case "AnchorRight":
				case "AnchorBottom":
				case "OffsetLeft":
				case "OffsetTop":
				case "OffsetRight":
				case "OffsetBottom":
				case "SizeFlagsHorizontal":
				case "SizeFlagsVertical":
				case "StretchRatio":
				case "SizeFlagsStretchRatio":
				case "PivotOffset":
				case "PivotOffsetRatio":
				case "Scale":
				case "Rotation":
				case "OffsetTransformEnabled":
				case "OffsetTransformVisualOnly":
				case "OffsetTransformPosition":
				case "OffsetTransformPositionRatio":
				case "Modulate":
				case "SelfModulate":
				case "TooltipText":
				case "ClipContents":
				case "PropagateMaximumSize":
				case "FocusMode":
				case "MouseFilter":
				case "MouseDefaultCursorShape":
				case "FocusBehaviorRecursive":
				case "MouseBehaviorRecursive":
				case "Visible":
				case "Location":
				case "Position":
					return true;
				default:
					return false;
			}
		}

		// --- Embedded premade scenes (GLUI/Scenes/*.xml) ---

		/// <summary>Names of the premade scenes shipped as embedded XML (ConfirmDialog, FieldRow, SectionCard, ToolbarRow, AboutPanel, CenteredButtons, MessageDialog, InputDialog, TextViewPanel, FileDialogContent).</summary>
		public static string[] AvailablePremades
		{
			get
			{
				var names = new List<string>();
				Assembly assembly = typeof(GLScene).Assembly;
				foreach (string resourceName in assembly.GetManifestResourceNames())
				{
					if (resourceName.StartsWith("LibRender2.GLUI.Scenes.") && resourceName.EndsWith(".xml"))
					{
						string shortName = resourceName.Substring("LibRender2.GLUI.Scenes.".Length, resourceName.Length - "LibRender2.GLUI.Scenes.".Length - ".xml".Length);
						names.Add(shortName);
					}
				}
				names.Sort(StringComparer.OrdinalIgnoreCase);
				return names.ToArray();
			}
		}

		/// <summary>Reads a premade scene's XML text (embedded resource).</summary>
		public static string LoadPremadeXml(string name)
		{
			if (string.IsNullOrEmpty(name)) throw new ArgumentException("Premade scene name must not be empty.", nameof(name));
			Assembly assembly = typeof(GLScene).Assembly;
			using (Stream stream = assembly.GetManifestResourceStream("LibRender2.GLUI.Scenes." + name + ".xml"))
			{
				if (stream == null)
					throw new ArgumentException("No premade GL scene named \"" + name + "\". Available: " + string.Join(", ", AvailablePremades) + ".", nameof(name));
				using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
			}
		}

		/// <summary>Instantiates a shipped premade scene by name (see AvailablePremades).</summary>
		public static GLControl InstantiatePremade(string name, BaseRenderer renderer, object owner = null)
		{
			return Load(LoadPremadeXml(name)).Instantiate(renderer, owner);
		}
	}
}
