// Simplified BSD License (BSD-2-Clause)
using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using LibRender2;
using LibRender2.Primitives;
using LibRender2.Viewports;
using OpenBveApi;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Textures;
using OpenBveApi.Trains;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.Windowing;
using FileSystem = OpenBveApi.FileSystem.FileSystem;
using Vector2 = OpenBveApi.Math.Vector2;
using Vector3 = OpenBveApi.Math.Vector3;

namespace GLUIEditor
{
	/// <summary>Minimal host: no plugins, no trains. Reports itself as the TrainEditor
	/// so <see cref="BaseRenderer.ScaleFactor"/> is one and GLUI coordinates equal client pixels.</summary>
	internal sealed class EditorHost : HostInterface
	{
		internal FileSystem FileSystemRef;
		internal EditorRenderer RendererRef;
		internal EditorOptions OptionsRef;

		internal EditorHost() : base(HostApplication.TrainEditor)
		{
		}

		public override AbstractTrain ParseTrackFollowingObject(string objectPath, string tfoFile)
		{
			return null;
		}

		// Texture registration delegates to the renderer's TextureManager (same pattern as ObjectViewer):
		// without this, font/image textures never register and text draws nothing.
		public override bool LoadTexture(ref Texture texture, OpenGlTextureWrapMode wrapMode)
		{
			if (RendererRef == null || RendererRef.TextureManager == null) return false;
			return RendererRef.TextureManager.LoadTexture(ref texture, wrapMode, 0, OptionsRef.Interpolation, OptionsRef.AnisotropicFilteringLevel);
		}

		// File decode through the loaded content plugins (same pattern as ObjectViewer): PathOrigin
		// texture loading calls this, and without it every path-registered texture decodes to nothing
		// (icons and scene images would draw as blank white quads).
		public override bool LoadTexture(string path, TextureParameters parameters, out Texture texture)
		{
			texture = null;
			if (!File.Exists(path) && !Directory.Exists(path)) return false;
			for (int i = 0; i < Plugins.Length; i++)
			{
				if (Plugins[i] == null || Plugins[i].Texture == null) continue;
				try
				{
					if (Plugins[i].Texture.CanLoadTexture(path) && Plugins[i].Texture.LoadTexture(path, out texture))
					{
						texture.CompatibleTransparencyMode = false;
						texture = texture.ApplyParameters(parameters);
						return true;
					}
				}
				catch
				{
				}
			}
			return false;
		}

		public override bool RegisterTexture(string path, TextureParameters parameters, out Texture handle, bool loadTexture = false, int timeout = 1000)
		{
			handle = null;
			if (RendererRef == null || RendererRef.TextureManager == null) return false;
			if (File.Exists(path) || Directory.Exists(path))
			{
				Texture data;
				if (RendererRef.TextureManager.RegisterTexture(path, parameters, out data))
				{
					handle = data;
					if (loadTexture) LoadTexture(ref data, OpenGlTextureWrapMode.ClampClamp);
					return true;
				}
			}
			return false;
		}

		public override bool RegisterTexture(Bitmap texture, TextureParameters parameters, out Texture handle)
		{
			handle = new Texture(texture, parameters);
			return true;
		}

		public override bool RegisterTexture(Texture texture, TextureParameters parameters, out Texture handle)
		{
			handle = null;
			if (RendererRef == null || RendererRef.TextureManager == null) return false;
			texture = texture.ApplyParameters(parameters);
			handle = RendererRef.TextureManager.RegisterTexture(texture);
			return true;
		}

		public override void AddMessage(MessageType type, bool fileNotFound, string text)
		{
			string line = type + ": " + text;
			Console.WriteLine(line);
			try
			{
				if (FileSystemRef != null)
				{
					FileSystemRef.AppendToLogFile(line);
				}
			}
			catch
			{
				// Logging must never throw.
			}
		}
	}

	/// <summary>Minimal options: sane defaults for the renderer, nothing persisted.</summary>
	internal sealed class EditorOptions : BaseOptions
	{
		internal EditorOptions()
		{
			ViewingDistance = 1000;
			WindowWidth = 1400;
			WindowHeight = 900;
			VerticalSynchronization = true;
			// Font stays null: LibRender2.Text.Fonts falls back to GenericSansSerif.
		}

		public override void Save(string fileName)
		{
			// The standalone editor does not persist windowOptions.
		}
	}

	/// <summary>Plain <see cref="BaseRenderer"/>: the virtual Initialize() does all GL setup.</summary>
	internal sealed class EditorRenderer : BaseRenderer
	{
		internal EditorRenderer(HostInterface host, BaseOptions options, FileSystem fileSystem)
			: base(host, options, fileSystem)
		{
		}
	}

	/// <summary>Silk.NET (GLFW) window hosting a fullscreen <see cref="GLUIEditorPanel"/>.
	/// Phase 3 windowing pilot: this host no longer uses OpenTK; the renderer keeps its
	/// (null) OpenTK <c>GameWindow</c> field, and GL calls go through SilkGl bound over
	/// this window's context. Keyboard input is translated Silk.Key -> OpenTK.Input.Key
	/// by member name at this boundary until the GLUI signature retypes to OpenBveApi.Key.</summary>
	internal sealed class EditorWindow
	{
		private readonly IWindow window;
		private readonly EditorRenderer renderer;
		private readonly FileSystem fileSystem;
		private readonly string initialFile;
		private GLUIEditorPanel panel;
		private IInputContext input;
		private bool deinitialized;

		[DllImport("user32.dll", CharSet = CharSet.Unicode)]
		private static extern IntPtr FindWindow(string className, string windowName);
		[DllImport("user32.dll")]
		private static extern IntPtr GetForegroundWindow();
		[DllImport("user32.dll")]
		private static extern IntPtr LoadCursor(IntPtr instance, int cursorId);
		[DllImport("user32.dll")]
		private static extern IntPtr SetCursor(IntPtr cursor);

		internal EditorWindow(EditorRenderer renderer, FileSystem fileSystem, string initialFile, IWindow window)
		{
			this.renderer = renderer;
			this.fileSystem = fileSystem;
			this.initialFile = initialFile;
			this.window = window;
			// renderer.GameWindow deliberately stays null: there is no OpenTK window.
			// BaseRenderer's cursor/window-state helpers and the VAO context checks
			// are null-guarded for Silk hosts.
			window.Load += OnLoad;
			window.Render += OnRender;
			window.Resize += OnResize;
			window.Closing += OnClosing;
			window.FileDrop += OnFileDrop;
		}

		internal IWindow Window
		{
			get { return window; }
		}

		private void OnFileDrop(string[] files)
		{
			if (panel != null && files != null && files.Length > 0 && !string.IsNullOrEmpty(files[0]))
			{
				panel.OpenFile(files[0]);
			}
		}

		private void AttachInput()
		{
			input = window.CreateInput();
			if (input.Keyboards.Count > 0)
			{
				LibRender2.SilkNet.SilkInputState.SetKeyboard(input.Keyboards[0]);
				input.Keyboards[0].KeyDown += OnKeyDown;
			}
			if (input.Mice.Count > 0)
			{
				IMouse mouse = input.Mice[0];
				LibRender2.SilkNet.SilkInputState.SetMouse(mouse);
				mouse.MouseDown += OnMouseDown;
				mouse.MouseUp += OnMouseUp;
				mouse.MouseMove += OnMouseMove;
				mouse.Scroll += OnMouseScroll;
			}
		}

		private void OnLoad()
		{
			// Context is current during Load: bind before any GL work below.
			LibRender2.SilkNet.SilkGl.BindToWindow(window);
			AttachInput();
			int width = Math.Max(1, window.FramebufferSize.X);
			int height = Math.Max(1, window.FramebufferSize.Y);
			// Screen size must be set before Initialize(): the compositor and text
			// targets are sized from it.
			renderer.Screen.Width = width;
			renderer.Screen.Height = height;
			renderer.Screen.AspectRatio = width / (double)height;
			renderer.Initialize();
			// Camera.Reset seeds VerticalViewingAngle (45 degrees); without it
			// UpdateViewport builds a degenerate projection and throws (ObjectViewer does the same).
			renderer.Camera.Reset(new Vector3(-5.0, 2.5, -25.0));
			renderer.UpdateViewport(ViewportChangeMode.NoChange);

			panel = new GLUIEditorPanel(renderer);
			panel.Location = new Vector2(0, 0);
			panel.Size = new Vector2(width, height);
			panel.PerformLayout();
			panel.SceneLoaded += (s, args) =>
			{
				if (!string.IsNullOrEmpty(panel.FilePath))
				{
					window.Title = "GLUI Editor - " + System.IO.Path.GetFileName(panel.FilePath);
				}
			};

			// No-arg start opens the shipped built-in door panel (pick others from the toolbar
			// dropdown, including your Settings glui-actions.xml) instead of silently loading
			// the live game panel file.
			string file = initialFile;
			if (string.IsNullOrEmpty(file))
			{
				string builtIn = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GLUI", "Scenes", "door-panel.xml");
				if (File.Exists(builtIn))
				{
					file = builtIn;
				}
				else if (fileSystem != null && !string.IsNullOrEmpty(fileSystem.SettingsFolder))
				{
					string defaultFile = System.IO.Path.Combine(fileSystem.SettingsFolder, "glui-actions.xml");
					if (File.Exists(defaultFile))
					{
						file = defaultFile;
					}
				}
			}
			if (!string.IsNullOrEmpty(file))
			{
				panel.OpenFile(file);
			}
		}

		private void OnRender(double delta)
		{
			if (renderer.RenderThreadJobWaiting)
			{
				while (!renderer.RenderThreadJobs.IsEmpty)
				{
					ThreadStart job;
					if (!renderer.RenderThreadJobs.TryDequeue(out job))
					{
						break;
					}
					job();
					lock (job)
					{
						System.Threading.Monitor.Pulse(job);
					}
				}
				renderer.RenderThreadJobWaiting = false;
			}
			Silk.NET.OpenGL.GL gl = LibRender2.SilkNet.SilkGl.Context;
			if (gl != null)
			{
				gl.ClearColor(0.25f, 0.25f, 0.25f, 1f);
				gl.Clear(Silk.NET.OpenGL.ClearBufferMask.ColorBufferBit | Silk.NET.OpenGL.ClearBufferMask.DepthBufferBit);
			}
			if (panel != null)
			{
				panel.Draw();
				UpdateCursor();
				UpdateTitle();
			}
			// ShouldSwapAutomatically (WindowOptions.Default) swaps after Render.
		}

		/// <summary>Keeps the native title in sync with the edited file and its unsaved-changes marker.</summary>
		private void UpdateTitle()
		{
			if (panel == null) return;
			string title = string.IsNullOrEmpty(panel.FilePath)
				? "GLUI Editor"
				: "GLUI Editor - " + System.IO.Path.GetFileName(panel.FilePath) + (panel.IsDirty ? " *" : string.Empty);
			if (window.Title != title) window.Title = title;
		}

		/// <summary>Shape-only cursor feedback from the editor's hover state. No cursor position is
		/// ever changed, and the native cursor is left alone whenever this window is not foreground.</summary>
		private void UpdateCursor()
		{
			IntPtr hwnd = FindWindow(null, window.Title);
			if (hwnd == IntPtr.Zero || GetForegroundWindow() != hwnd) return;
			string hint = panel.CursorHint ?? "arrow";
			int idc;
			switch (hint)
			{
				case "crosshair": idc = 32515; break; // IDC_CROSS
				case "hand": idc = 32649; break; // IDC_HAND
				case "nwse-resize": idc = 32642; break;
				case "nesw-resize": idc = 32643; break;
				case "h-resize": idc = 32644; break;
				case "v-resize": idc = 32645; break;
				case "ibeam": idc = 32513; break;
				default: idc = 32512; break; // IDC_ARROW
			}
			// Re-apply every frame. Windows resets the cursor to the window class default
			// on WM_SETCURSOR after mouse moves; a one-shot SetCursor would not persist.
			// Only the shape changes, never the cursor position.
			SetCursor(LoadCursor(IntPtr.Zero, idc));
		}

		private void OnResize(Vector2D<int> size)
		{
			int width = size.X;
			int height = size.Y;
			if (width <= 0 || height <= 0)
			{
				return;
			}
			renderer.Screen.Width = width;
			renderer.Screen.Height = height;
			// Resize can fire before OnLoad has seeded the camera angle; skip the
			// projection rebuild until then (OnLoad/its own resize pass will run it).
			if (renderer.Camera.VerticalViewingAngle > 0)
			{
				renderer.UpdateViewport(ViewportChangeMode.NoChange);
			}
			if (renderer.Rectangle != null)
			{
				renderer.Rectangle.Update();
			}
			if (renderer.OpenGlString != null)
			{
				renderer.OpenGlString.Update();
			}
			if (panel != null)
			{
				panel.Location = new Vector2(0, 0);
				panel.Size = new Vector2(width, height);
				panel.PerformLayout();
			}
		}

		// Input coords are client pixels, which equal GLUI coords because the host
		// reports HostApplication.TrainEditor (ScaleFactor == Vector2.One).

		private void OnMouseDown(IMouse mouse, Silk.NET.Input.MouseButton button)
		{
			if (button == Silk.NET.Input.MouseButton.Left)
			{
				LibRender2.SilkNet.SilkInputState.SetLeftButton(true);
			}
			if (panel == null)
			{
				return;
			}
			if (button == Silk.NET.Input.MouseButton.Right)
			{
				// Context menus are editor chrome; never feed a right click through the left-button GLUI path.
				panel.RightMouseDown((int)mouse.Position.X, (int)mouse.Position.Y);
				return;
			}
			panel.SyncPointer();
			panel.MouseDown((int)mouse.Position.X, (int)mouse.Position.Y);
		}

		private void OnMouseUp(IMouse mouse, Silk.NET.Input.MouseButton button)
		{
			if (button == Silk.NET.Input.MouseButton.Left)
			{
				LibRender2.SilkNet.SilkInputState.SetLeftButton(false);
			}
			if (panel != null)
			{
				panel.MouseUp((int)mouse.Position.X, (int)mouse.Position.Y);
			}
		}

		private void OnMouseMove(IMouse mouse, System.Numerics.Vector2 position)
		{
			if (panel != null)
			{
				panel.MouseMove((int)position.X, (int)position.Y);
			}
		}

		private void OnMouseScroll(IMouse mouse, ScrollWheel wheel)
		{
			if (panel != null)
			{
				// Silk reports scroll in lines (float); GLUI expects OpenTK-style int ticks.
				panel.MouseWheel((int)wheel.Y);
			}
		}

		private void OnKeyDown(IKeyboard keyboard, Silk.NET.Input.Key key, int scancode)
		{
			if (panel == null)
			{
				return;
			}
			bool control = keyboard.IsKeyPressed(Silk.NET.Input.Key.ControlLeft) || keyboard.IsKeyPressed(Silk.NET.Input.Key.ControlRight);
			bool shift = keyboard.IsKeyPressed(Silk.NET.Input.Key.ShiftLeft) || keyboard.IsKeyPressed(Silk.NET.Input.Key.ShiftRight);
			if (key == Silk.NET.Input.Key.F5)
			{
				panel.Reload();
				return;
			}
			if (control)
			{
				if (key == Silk.NET.Input.Key.S)
				{
					panel.Save();
					return;
				}
				if (key == Silk.NET.Input.Key.Z)
				{
					panel.CommitPendingEdit();
					if (shift) panel.Redo();
					else panel.Undo();
					return;
				}
				if (key == Silk.NET.Input.Key.Y)
				{
					panel.CommitPendingEdit();
					panel.Redo();
					return;
				}
				bool inlineEdit = GLControl.FocusedControl is GLTextField || GLControl.FocusedControl is GLNumericUpDown;
				if (!inlineEdit)
				{
					if (key == Silk.NET.Input.Key.C)
					{
						panel.CopySelected();
						return;
					}
					if (key == Silk.NET.Input.Key.X)
					{
						panel.CutSelected();
						return;
					}
					if (key == Silk.NET.Input.Key.V)
					{
						panel.Paste();
						return;
					}
				}
				if (key == Silk.NET.Input.Key.D)
				{
					panel.DuplicateSelected();
					return;
				}
				if (key == Silk.NET.Input.Key.F)
				{
					panel.FocusPropertySearch();
					return;
				}
			}
			OpenBveApi.Input.Key apiKey;
			if (LibRender2.SilkNet.SilkKeyMap.TryTranslate(key, out apiKey))
			{
				// GLUIEditorPanel routes to the focused inline editor (text/numeric fields) first,
				// then handles canvas shortcuts such as Delete, arrows and Escape.
				panel.KeyDown(apiKey);
			}
		}

		private void OnClosing()
		{
			DeInitializeOnce();
		}

		/// <summary>Idempotent renderer shutdown; also called after Run() returns.</summary>
		internal void Shutdown()
		{
			DeInitializeOnce();
		}

		private void DeInitializeOnce()
		{
			if (deinitialized)
			{
				return;
			}
			deinitialized = true;
			try
			{
				renderer.DeInitialize();
			}
			catch
			{
				// Best-effort cleanup during shutdown.
			}
		}
	}

	internal static class Program
	{
		[DllImport("user32.dll")]
		private static extern bool SetProcessDPIAware();

		[STAThread]
		private static void Main(string[] args)
		{
			EditorHost host = new EditorHost();
			FileSystem fileSystem = FileSystem.FromCommandLineArgs(args, host);
			host.FileSystemRef = fileSystem;
			fileSystem.CreateFileSystem();

			EditorOptions options = new EditorOptions();

			if (host.Platform == HostPlatform.MicrosoftWindows)
			{
				// We're managing our own DPI.
				SetProcessDPIAware();
			}

			EditorRenderer renderer = new EditorRenderer(host, options, fileSystem);
			host.RendererRef = renderer;
			host.OptionsRef = options;
			// Load content plugins (texture formats etc.) like ObjectViewer does, so fonts and
			// scene image textures register during renderer.Initialize(). Non-fatal if unavailable.
			string pluginError;
			if (!host.LoadPlugins(fileSystem, options, out pluginError, null, renderer))
			{
				try { fileSystem.AppendToLogFile("GLUIEditor: plugin load failed: " + pluginError); } catch { }
			}

			string initialFile = null;
			foreach (string arg in args)
			{
				if (!string.IsNullOrEmpty(arg)
					&& (arg.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
						|| arg.EndsWith(".glscene", StringComparison.OrdinalIgnoreCase)))
				{
					initialFile = arg;
					break;
				}
			}

			// LibRender2's shaders need a GL 3.x/4.x context, so probe down the version
			// ladder like the OpenTK hosts do (GlCapabilities.CreateSilkWindow).
			Silk.NET.Windowing.Window.PrioritizeGlfw();
			EditorWindow editor = null;
			IWindow window;
			try
			{
				window = GlCapabilities.CreateSilkWindow((major, minor) =>
			{
				WindowOptions windowOptions = WindowOptions.Default;
				windowOptions.IsVisible = false;
				windowOptions.Size = new Vector2D<int>(1400, 900);
				windowOptions.Title = "GLUI Editor";
				windowOptions.VSync = true;
				windowOptions.FramesPerSecond = 0;
				windowOptions.UpdatesPerSecond = 0;
				windowOptions.API = new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.ForwardCompatible, new APIVersion(major, minor));
				windowOptions.PreferredBitDepth = new Vector4D<int>(8, 8, 8, 8);
				windowOptions.PreferredDepthBufferBits = 24;
				windowOptions.PreferredStencilBufferBits = 8;
				windowOptions.Samples = 0;
				IWindow created = Silk.NET.Windowing.Window.Create(windowOptions);
				editor = new EditorWindow(renderer, fileSystem, initialFile, created);
				return created;
			}, out GlCapabilities capabilities, message =>
			{
				try
				{
					fileSystem.AppendToLogFile(message);
				}
				catch
				{
					// Logging must never throw.
				}
				}, capAt41: host.Platform == HostPlatform.AppleOSX);
			}
			catch (Exception ex)
			{
				try { fileSystem.AppendToLogFile("GLUIEditor: could not create a Silk.NET GL window: " + ex); } catch { }
				return;
			}
			// capabilities is only informational here; the renderer redetects on Initialize().
			// Bind Silk.NET.OpenGL over this window's context (the Phase 3 path in SilkGl).
			LibRender2.SilkNet.SilkGl.BindToWindow(window);
			window.IsVisible = true;
			try
			{
				window.Run();
			}
			catch (ObjectDisposedException)
			{
				// A close racing the event loop can dispose the native window mid-dispatch.
				// At that point shutdown is complete.
			}
			if (editor != null)
			{
				editor.Shutdown();
			}
		}
	}
}



