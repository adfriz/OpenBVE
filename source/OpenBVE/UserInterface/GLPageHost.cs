using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using LibRender2;
using LibRender2.Primitives;
using LibRender2.Textures;
using OpenBve.Graphics;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Textures;
using OpenTK;
using OpenTK.Graphics;
using OpenTK.Graphics.OpenGL;
using OpenTK.Input;
using Vector2 = OpenBveApi.Math.Vector2;
using GLControl = LibRender2.Primitives.GLControl;

namespace OpenBve {
	/// <summary>
	/// Shared hosting scaffold for the GLUI launcher pages on the single
	/// OpenTK GameWindow (no WinForms hosting): one shared renderer/context,
	/// a composite root (sidebar region + active page root), modal overlays
	/// above the page root, mouse/keyboard forwarding in layout units, and
	/// dirty-only drawing driven by the launcher loop in formMain.
	/// Page hosts only supply a build callback (construct controls on the
	/// shared renderer), a root provider and optional hooks.
	/// </summary>
	internal sealed class GLPageHost {
		/// <summary>Width of the sidebar region, in window client pixels.</summary>
		internal const float SidebarWidth = 160f;

		private static GameWindow window;
		private static NewRenderer sharedRenderer;
		private static bool sharedReady;
		private static bool sharedFailed;
		private static readonly List<GLPageHost> registeredHosts = new List<GLPageHost>();
		private static GLHBoxContainer compositeRoot;
		private static GLContainer overlayRoot;
		private static GLPageHost activeHost;
		private static GLPageHost sidebarHost;
		private static GLControl currentPageChild;
		private static bool exitRequested;
		private static bool needsRedraw = true;
		private static Vector2 lastShaderProjectionSize;
		private static readonly Queue<Action> uiQueue = new Queue<Action>();
		private static readonly object uiQueueLock = new object();
		private static readonly Dictionary<Image, Texture> sharedTextureCache = new Dictionary<Image, Texture>();
		private static readonly List<Bitmap> sharedTextureBitmaps = new List<Bitmap>();

		internal static int UIManagedThreadId { get; private set; }

		internal static bool ExitRequested => exitRequested;

		internal static bool NeedsRedraw {
			get => needsRedraw;
			set => needsRedraw = value;
		}

		internal static GameWindow Window => window;

		internal static Vector2 WindowClientSizePx => window != null
			? new Vector2(window.ClientSize.Width, window.ClientSize.Height)
			: new Vector2(1, 1);

		/// <summary>Content-area size in layout units (window minus the sidebar strip).</summary>
		internal static Vector2 ContentLayoutSize {
			get {
				Vector2 client = WindowClientSizePx;
				Vector2 scale = sharedRenderer != null ? sharedRenderer.ScaleFactor : Vector2.One;
				return new Vector2(Math.Max(1.0, client.X - SidebarWidth) * scale.X, Math.Max(1.0, client.Y) * scale.Y);
			}
		}

		private static Vector2 FullLayoutSize {
			get {
				Vector2 client = WindowClientSizePx;
				Vector2 scale = sharedRenderer != null ? sharedRenderer.ScaleFactor : Vector2.One;
				return new Vector2(Math.Max(1.0, client.X) * scale.X, Math.Max(1.0, client.Y) * scale.Y);
			}
		}

		private readonly string logName;
		private readonly string failMessage;
		private readonly Action<BaseRenderer> build;
		private readonly Func<GLControl> rootProvider;
		private readonly Action ensurePlugins;
		private readonly Action beforeDraw;
		private readonly bool forwardKeyboard;
		private readonly bool isSidebar;
		private readonly Action<int, int> mouseDownHook;

		// Modal overlays (message/input/about/image-viewer dialogs) drawn and
		// hit-tested above the page root; the page receives no input while any
		// overlay is active. Focus is saved/restored around the stack.
		private readonly List<GLControl> overlayStack = new List<GLControl>();
		private readonly List<GLControl> overlayFocusStack = new List<GLControl>();

		private bool built;

		internal NewRenderer Renderer => sharedRenderer;
		/// <summary>The shared renderer without needing a host instance (self-test tooling).</summary>
		internal static NewRenderer SharedRenderer => sharedRenderer;
		/// <summary>When true, initialisation failure skips the modal error dialog (set by GLRenderSelfTest so automated runs cannot hang).</summary>
		internal static bool SuppressFailureDialog;
		internal bool Ready => sharedReady && built && !Failed;
		internal bool Failed { get; private set; }

		internal GLPageHost(
			string logName,
			string failMessage,
			Action<BaseRenderer> build,
			Func<GLControl> rootProvider,
			Action ensurePlugins = null,
			Action beforeDraw = null,
			bool forwardKeyboard = true,
			Action<int, int> mouseDownHook = null,
			bool isSidebar = false) {
			this.logName = logName;
			this.failMessage = failMessage;
			this.build = build;
			this.rootProvider = rootProvider;
			this.ensurePlugins = ensurePlugins;
			this.beforeDraw = beforeDraw;
			this.forwardKeyboard = forwardKeyboard;
			this.mouseDownHook = mouseDownHook;
			this.isSidebar = isSidebar;
		}

		/// <summary>Registers this host with the shared window. Building is lazy (first Activate).</summary>
		internal void Setup() {
			registeredHosts.Add(this);
			if (isSidebar) {
				sidebarHost = this;
			}
		}

		/// <summary>Makes this host's page the active composite child (building it on first use).</summary>
		internal void Activate() {
			activeHost = this;
			if (Failed || !sharedReady) {
				return;
			}
			EnsureBuilt();
			SwapCompositeChild();
			needsRedraw = true;
		}

		private void EnsureBuilt() {
			if (built || Failed || sharedRenderer == null) {
				return;
			}
			try {
				build?.Invoke(sharedRenderer);
				built = true;
			} catch (Exception ex) {
				Fail(ex);
			}
		}

		/// <summary>
		/// Overlay root: a plain container sized to the content area (window rect assignment
		/// by the host adapter, like the composite root). Overlays are anchored full-rect
		/// children; only the active host's top overlay is drawn (legacy semantics), the
		/// container sort assigns rects to all of them.
		/// </summary>
		private sealed class OverlayRoot : GLContainer {
			public OverlayRoot(BaseRenderer renderer) : base(renderer) {
			}

			public override void Draw() {
				if (!IsVisible) return;
				PerformLayout();
				GLControl top = activeHost != null ? activeHost.TopOverlay : null;
				for (int i = 0; i < Children.Count; i++) {
					GLControl child = Children[i];
					if (child != null && child.IsVisible && ReferenceEquals(child, top)) {
						// Drawn outside the container loop (only the top overlay): push the child's effective draw state so ancestor modulate/transform apply.
						using (child.PushEffectiveDrawState()) {
							child.Draw();
						}
					}
				}
			}
		}

		/// <summary>Sizes the sidebar slot in the composite HBox: fixed width (SidebarWidth at the current DPI scale), full height.</summary>
		private static void ApplySidebarSizing(GLControl sidebarRootControl, Vector2 scale) {
			double width = SidebarWidth * scale.X;
			sidebarRootControl.CustomMinimumSize = new Vector2(width, sidebarRootControl.CustomMinimumSize.Y);
			sidebarRootControl.CustomMaximumSize = new Vector2(width, sidebarRootControl.CustomMaximumSize.Y);
			sidebarRootControl.SizeFlagsVertical = GLSizeFlags.Fill;
		}

		private void SwapCompositeChild() {
			if (compositeRoot == null) {
				return;
			}
			GLControl root = Root;
			if (ReferenceEquals(currentPageChild, root)) {
				return;
			}
			if (currentPageChild != null) {
				compositeRoot.RemoveChild(currentPageChild);
			}
			currentPageChild = root;
			if (root != null) {
				GLUI.ExpandHorizontal(root);
				root.MinSize = new Vector2(0.0, 0.0);
				root.SizeFlagsVertical = GLSizeFlags.Fill;
				compositeRoot.AddChild(root);
			}
			needsRedraw = true;
		}

		/// <summary>Creates the shared renderer on the window context and builds sidebar + active page.</summary>
		internal static void InitializeShared() {
			if (sharedReady || sharedFailed || window == null) {
				return;
			}
			try {
				window.MakeCurrent();
				sharedRenderer = new NewRenderer(Program.CurrentHost, Interface.CurrentOptions, Program.FileSystem);
				Vector2 content = ContentLayoutSize;
				sharedRenderer.Screen.Width = Math.Max(1, (int)content.X);
				sharedRenderer.Screen.Height = Math.Max(1, (int)content.Y);
				if (Program.Renderer.TextureManager == null) {
					var ctor = typeof(TextureManager).GetConstructor(
						System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null,
						new[] {typeof(HostInterface), typeof(BaseRenderer)}, null);
					Program.Renderer.TextureManager = (TextureManager)ctor.Invoke(new object[] {Program.CurrentHost, Program.Renderer});
				}
				// Texture plugins must be loaded before the renderer registers textures.
				foreach (GLPageHost host in registeredHosts) {
					host.ensurePlugins?.Invoke();
				}
				sharedRenderer.Initialize();
				sharedReady = true;
				// Composite root is an HBox: fixed-width sidebar slot + expanding page slot
				// (Godot window-root layout; the coordinator no longer assigns child rects).
				compositeRoot = new GLHBoxContainer(sharedRenderer) { Spacing = 0f };
				compositeRoot.IsVisible = true;
				overlayRoot = new OverlayRoot(sharedRenderer);
				overlayRoot.IsVisible = true;
				if (sidebarHost != null) {
					sidebarHost.EnsureBuilt();
					GLControl sidebarRootControl = sidebarHost.Root;
					if (sidebarRootControl != null && !sidebarHost.Failed) {
						ApplySidebarSizing(sidebarRootControl, sharedRenderer.ScaleFactor);
						compositeRoot.AddChild(sidebarRootControl);
					}
				}
				if (activeHost != null) {
					activeHost.EnsureBuilt();
					activeHost.SwapCompositeChild();
				}
				needsRedraw = true;
			} catch (Exception ex) {
				sharedFailed = true;
				sharedReady = false;
				foreach (GLPageHost host in registeredHosts) {
					host.Failed = true;
				}
				try {
					Program.FileSystem.AppendToLogFile($"GLUI launcher initialisation failed: {ex}");
				} catch {
					// ignored
				}
				try {
					// Self-test/automation runs must never block on a modal dialog.
					if (!SuppressFailureDialog) {
						MessageBox.Show($"The OpenGL launcher could not be initialised.\n\n{ex.Message}", "OpenBVE", MessageBoxButtons.OK, MessageBoxIcon.Error);
					}
				} catch {
					// ignored
				}
			}
		}

		/// <summary>Creates the launcher window at the highest GL version the driver accepts (game fallback ladder).</summary>
		internal static GameWindow CreateLauncherWindow(int width, int height) {
			UIManagedThreadId = Thread.CurrentThread.ManagedThreadId;
			bool apple = Program.CurrentHost.Platform == HostPlatform.AppleOSX;
			bool forwardCompatible = (apple && IntPtr.Size != 4) || Interface.CurrentOptions.ForceForwardsCompatibleContext;
			GraphicsMode mode = new GraphicsMode(new ColorFormat(8, 8, 8, 8), 24, 8, 0);
			string title = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"program", "title"});
			window = GlCapabilities.CreateWindow((major, minor) => {
				if (major == 0) {
					return forwardCompatible
						? new GameWindow(width, height, mode, title, GameWindowFlags.Default, DisplayDevice.Default, 3, 3, GraphicsContextFlags.ForwardCompatible)
						: new GameWindow(width, height, mode, title, GameWindowFlags.Default);
				}
				return new GameWindow(width, height, mode, title, GameWindowFlags.Default, DisplayDevice.Default, major, minor,
					forwardCompatible ? GraphicsContextFlags.ForwardCompatible : GraphicsContextFlags.Default);
			}, out _, message => Program.FileSystem.AppendToLogFile(message), capAt41: apple);
			window.VSync = VSyncMode.On;
			window.MouseDown += OnWindowMouseDown;
			window.MouseMove += OnWindowMouseMove;
			window.MouseUp += OnWindowMouseUp;
			window.MouseWheel += OnWindowMouseWheel;
			window.KeyDown += OnWindowKeyDown;
			window.Resize += OnWindowResize;
			return window;
		}

		internal static void RequestExit() {
			exitRequested = true;
			needsRedraw = true;
		}

		internal static void PostToUI(Action action) {
			if (action == null) {
				return;
			}
			lock (uiQueueLock) {
				uiQueue.Enqueue(action);
			}
			needsRedraw = true;
		}

		internal static void DrainUIQueue() {
			while (true) {
				Action action;
				lock (uiQueueLock) {
					if (uiQueue.Count == 0) {
						return;
					}
					action = uiQueue.Dequeue();
				}
				try {
					action();
				} catch (Exception ex) {
					try {
						Program.FileSystem.AppendToLogFile($"GLUI launcher UI callback failed: {ex}");
					} catch {
						// ignored
					}
				}
			}
		}

		internal static void Shutdown() {
			try {
				if (sharedReady && sharedRenderer != null && window != null) {
					window.MakeCurrent();
					sharedRenderer.VisibilityThreadShouldRun = false;
					sharedRenderer.DeInitialize();
				}
			} catch {
				// The GL context may already be gone; nothing useful to do.
			}
			sharedReady = false;
			sharedRenderer = null;
			compositeRoot = null;
			overlayRoot = null;
			activeHost = null;
			sidebarHost = null;
			currentPageChild = null;
			registeredHosts.Clear();
			exitRequested = false;
			needsRedraw = true;
			try {
				window?.Dispose();
			} catch {
				// ignored
			}
			window = null;
		}

		/// <summary>Creates (or returns the cached) GL texture for an image on the shared renderer.</summary>
		internal Texture GetTexture(Image image) {
			if (image == null || sharedRenderer == null) {
				return null;
			}
			if (sharedTextureCache.TryGetValue(image, out Texture cached)) {
				return cached;
			}
			try {
				Bitmap bmp = new Bitmap(image);
				sharedTextureBitmaps.Add(bmp);
				Texture tex = sharedRenderer.TextureManager.RegisterTexture(bmp);
				sharedRenderer.TextureManager.LoadTexture(ref tex, OpenGlTextureWrapMode.ClampClamp, 0, Interface.CurrentOptions.Interpolation, Interface.CurrentOptions.AnisotropicFilteringLevel);
				sharedTextureCache[image] = tex;
				return tex;
			} catch {
				return null;
			}
		}

		internal void Invalidate() {
			// Drawing is window-global and dirty-driven by the launcher loop.
			needsRedraw = true;
		}

		internal void Focus() {
			// The single OT window takes OS focus by being shown/clicked;
			// there is no per-control focus to move.
		}

		internal bool HasOverlay => overlayStack.Count > 0;

		internal GLControl TopOverlay => overlayStack.Count > 0 ? overlayStack[overlayStack.Count - 1] : null;

		internal void ShowOverlay(GLControl overlay) {
			if (overlay == null || sharedRenderer == null) {
				return;
			}
			overlayFocusStack.Add(GLControl.FocusedControl);
			GLControl.FocusedControl = null;
			overlayStack.Add(overlay);
			// Overlays are anchored full-rect children of the overlay root (whose rect
			// is the content area); the container assigns their rects, like Godot windows
			// parented under a viewport-sized root control.
			if (overlayRoot != null) {
				overlayRoot.AddChild(overlay);
				overlay.SetAnchorsAndOffsetsPreset(GLLayoutPreset.FullRect);
				overlayRoot.PerformLayout();
			} else {
				overlay.Location = OverlayLocation();
				overlay.Size = ContentLayoutSize;
				overlay.PerformLayout();
			}
			needsRedraw = true;
		}

		internal void HideOverlay(GLControl overlay) {
			int index = overlayStack.IndexOf(overlay);
			if (index < 0) {
				return;
			}
			overlayStack.RemoveAt(index);
			if (overlayRoot != null) {
				overlayRoot.RemoveChild(overlay);
			}
			if (overlayFocusStack.Count > index) {
				GLControl previousFocus = overlayFocusStack[index];
				overlayFocusStack.RemoveAt(index);
				if (overlayStack.Count == 0) {
					GLControl.FocusedControl = previousFocus;
				}
			}
			overlay.IsVisible = false;
			needsRedraw = true;
		}

		internal void HideTopOverlay() {
			if (TopOverlay != null) {
				HideOverlay(TopOverlay);
			}
		}

		private GLControl Root => rootProvider?.Invoke();

		private static Vector2 OverlayLocation() {
			Vector2 scale = sharedRenderer != null ? sharedRenderer.ScaleFactor : Vector2.One;
			return new Vector2(SidebarWidth * scale.X, 0.0);
		}

		private static int ScaleX(int x) {
			Vector2 scale = sharedRenderer != null ? sharedRenderer.ScaleFactor : Vector2.One;
			return (int)(x * (float)scale.X);
		}

		private static int ScaleY(int y) {
			Vector2 scale = sharedRenderer != null ? sharedRenderer.ScaleFactor : Vector2.One;
			return (int)(y * (float)scale.Y);
		}

		/// <summary>Draws one frame (sidebar + active page + overlay). Called by the launcher loop when dirty.</summary>
		internal static void DrawFrame() {
			if (!sharedReady || window == null || compositeRoot == null) {
				return;
			}
			try {
				window.MakeCurrent();
				int pw = window.ClientSize.Width;
				int ph = window.ClientSize.Height;
				if (pw <= 0 || ph <= 0) {
					return;
				}
				Vector2 fullLayout = FullLayoutSize;
				Vector2 contentLayout = ContentLayoutSize;

				int layoutWidth = (int)contentLayout.X;
				int layoutHeight = (int)contentLayout.Y;
				if (sharedRenderer.Screen.Width != layoutWidth || sharedRenderer.Screen.Height != layoutHeight) {
					sharedRenderer.Screen.Width = layoutWidth;
					sharedRenderer.Screen.Height = layoutHeight;
				}
				// Screen stays at the content size for layout logic (dialogs
				// size themselves from it), but frames are drawn in
				// full-window layout coordinates over a full-window viewport.
				// The rectangle/text shaders take their projection from Screen,
				// so point them at the full size whenever it changes;
				// otherwise shader-drawn geometry stretches horizontally by
				// fullWidth/contentWidth.
				if (fullLayout.X != lastShaderProjectionSize.X || fullLayout.Y != lastShaderProjectionSize.Y) {
					lastShaderProjectionSize = fullLayout;
					sharedRenderer.Rectangle.Update(fullLayout);
					sharedRenderer.OpenGlString.Update(fullLayout);
				}
				GL.Viewport(0, 0, pw, ph);
				Color128 bg = GLTheme.PanelBackground;
				GL.ClearColor(bg.R, bg.G, bg.B, bg.A);
				GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

				sharedRenderer.PushMatrix(MatrixMode.Projection);
				Matrix4D.CreateOrthographicOffCenter(0.0f, (int)fullLayout.X, (int)fullLayout.Y, 0.0f, -1.0f, 1.0f, out sharedRenderer.CurrentProjectionMatrix);
				sharedRenderer.PushMatrix(MatrixMode.Modelview);
				sharedRenderer.CurrentViewMatrix = Matrix4D.Identity;

				Vector2 scale = sharedRenderer.ScaleFactor;
				if (sidebarHost != null) {
					sidebarHost.beforeDraw?.Invoke();
					GLControl sidebarRootControl = sidebarHost.Root;
					if (sidebarRootControl != null && sidebarRootControl.IsVisible) {
						// Sidebar slot width follows the DPI scale; the HBox assigns the rect.
						ApplySidebarSizing(sidebarRootControl, scale);
					}
				}
				if (activeHost != null && !ReferenceEquals(activeHost, sidebarHost)) {
					activeHost.beforeDraw?.Invoke();
				}
				compositeRoot.Location = new Vector2(0.0, 0.0);
				compositeRoot.Size = fullLayout;
				compositeRoot.Draw();

				if (overlayRoot != null && activeHost != null && activeHost.HasOverlay) {
					// Top-level overlay root sized to the content area (like the composite
					// root rect above); anchored overlay children fill it via the container sort.
					overlayRoot.Location = OverlayLocation();
					overlayRoot.Size = contentLayout;
					overlayRoot.Draw();
				}

				// Dropdown/colour-picker popups draw last, above pages and
				// modal overlays (same order as the in-game menus).
				GLDropdown.ActiveDropdown?.DrawOverlay();
				GLColorPicker.ActivePicker?.DrawOverlay();

				sharedRenderer.PopMatrix(MatrixMode.Modelview);
				sharedRenderer.PopMatrix(MatrixMode.Projection);
				window.SwapBuffers();
			} catch (Exception ex) {
				// Surface once through the active host's failure path.
				GLPageHost host = activeHost ?? sidebarHost;
				if (host != null) {
					host.Fail(ex);
				}
			}
		}

		private void Fail(Exception ex) {
			if (Failed) {
				return;
			}
			Failed = true;
			built = false;
			try {
				Program.FileSystem.AppendToLogFile($"GLUI {logName} failed: {ex}");
			} catch {
				// ignored
			}
			// No WinForms fallback for pages: surface the failure. The GL
			// surface itself failed, so the native dialog is the last resort.
			try {
				MessageBox.Show($"{failMessage}\n\n{ex.Message}", "OpenBVE", MessageBoxButtons.OK, MessageBoxIcon.Error);
			} catch {
				// ignored
			}
		}

		// ===== window input (single OT window; layout-unit routing) =====

		// OT3 button-event coordinates come from its polled mouse state, which
		// only updates on move events (a click without a preceding move
		// reports 0,0). Track the last move position and prefer it then.
		private static int lastMouseX;
		private static int lastMouseY;
		private static bool hasLastMousePos;

		private static void EventCoords(MouseButtonEventArgs e, out int x, out int y) {
			// Prefer the last tracked move position: OT3 button args carry
			// polled state that unrelated move messages can overwrite
			// between a press and its release.
			if (hasLastMousePos) {
				x = lastMouseX;
				y = lastMouseY;
			} else {
				x = e.X;
				y = e.Y;
			}
		}

		private static void OnWindowMouseDown(object sender, MouseButtonEventArgs e) {
			if (activeHost == null || !sharedReady || e.Button != MouseButton.Left) {
				return;
			}
			needsRedraw = true;
			EventCoords(e, out int ex, out int ey);
			int mx = ScaleX(ex);
			int my = ScaleY(ey);
			if (activeHost.HasOverlay) {
				activeHost.TopOverlay.MouseDown(mx, my);
			} else {
				activeHost.mouseDownHook?.Invoke(mx, my);
				compositeRoot?.MouseDown(mx, my);
			}
		}

		private static void OnWindowMouseMove(object sender, MouseMoveEventArgs e) {
			lastMouseX = e.X;
			lastMouseY = e.Y;
			hasLastMousePos = true;
			if (activeHost == null || !sharedReady) {
				return;
			}
			needsRedraw = true;
			GLControl target = activeHost.HasOverlay ? activeHost.TopOverlay : compositeRoot;
			target?.MouseMove(ScaleX(e.X), ScaleY(e.Y));
		}

		private static void OnWindowMouseUp(object sender, MouseButtonEventArgs e) {
			if (activeHost == null || !sharedReady || e.Button != MouseButton.Left) {
				return;
			}
			needsRedraw = true;
			EventCoords(e, out int ex, out int ey);
			GLControl target = activeHost.HasOverlay ? activeHost.TopOverlay : compositeRoot;
			target?.MouseUp(ScaleX(ex), ScaleY(ey));
		}

		private static void OnWindowMouseWheel(object sender, MouseWheelEventArgs e) {
			if (activeHost == null || !sharedReady) {
				return;
			}
			needsRedraw = true;
			GLControl target = activeHost.HasOverlay ? activeHost.TopOverlay : compositeRoot;
			target?.MouseWheel(e.Delta);
		}

		private static void OnWindowKeyDown(object sender, KeyboardKeyEventArgs e) {
			if (activeHost == null || !sharedReady) {
				return;
			}
			needsRedraw = true;
			if (e.Key == Key.Tab) {
				GLContainer container = (activeHost.HasOverlay ? activeHost.TopOverlay : activeHost.Root) as GLContainer;
				if (e.Shift) {
					container?.MoveFocusPrevious();
				} else {
					container?.MoveFocusNext();
				}
				return;
			}
			if (!activeHost.forwardKeyboard && !activeHost.HasOverlay) {
				return;
			}
			if (activeHost.HasOverlay) {
				// Overlay first (Enter/Escape semantics), then the focused
				// control inside it (text entry); skip the latter if the
				// overlay dismissed itself during handling.
				activeHost.TopOverlay.KeyDown(e.Key);
				if (activeHost.HasOverlay) {
					GLControl.FocusedControl?.KeyDown(e.Key);
				}
			} else {
				GLControl.FocusedControl?.KeyDown(e.Key);
			}
		}

		private static void OnWindowResize(object sender, EventArgs e) {
			needsRedraw = true;
		}
	}
}
