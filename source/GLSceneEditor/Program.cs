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
using OpenTK;
using OpenTK.Graphics;
using OpenTK.Graphics.OpenGL;
using OpenTK.Input;
using FileSystem = OpenBveApi.FileSystem.FileSystem;
using Vector2 = OpenBveApi.Math.Vector2;
using Vector3 = OpenBveApi.Math.Vector3;

namespace GLSceneEditor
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
			// The standalone editor does not persist options.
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

	/// <summary>OpenTK window hosting a fullscreen <see cref="GLSceneEditorPanel"/>.</summary>
	internal sealed class EditorWindow : GameWindow
	{
		private const int DefaultWidth = 1400;
		private const int DefaultHeight = 900;

		private readonly EditorRenderer renderer;
		private readonly FileSystem fileSystem;
		private readonly string initialFile;
		private GLSceneEditorPanel panel;
		private bool deinitialized;

		internal EditorWindow(EditorRenderer renderer, FileSystem fileSystem, string initialFile, GraphicsMode mode)
			: base(DefaultWidth, DefaultHeight, mode, "GLScene Editor", GameWindowFlags.Default)
		{
			this.renderer = renderer;
			this.fileSystem = fileSystem;
			this.initialFile = initialFile;
			Init();
		}

		internal EditorWindow(EditorRenderer renderer, FileSystem fileSystem, string initialFile, GraphicsMode mode, int major, int minor)
			: base(DefaultWidth, DefaultHeight, mode, "GLScene Editor", GameWindowFlags.Default, DisplayDevice.Default, major, minor, GraphicsContextFlags.Default)
		{
			this.renderer = renderer;
			this.fileSystem = fileSystem;
			this.initialFile = initialFile;
			Init();
		}

		private void Init()
		{
			VSync = VSyncMode.On;
			renderer.GameWindow = this; // GLUI cursors (split dividers, edges) route through this
			FileDrop += HandleFileDrop;
		}

		private void HandleFileDrop(object sender, FileDropEventArgs e)
		{
			if (panel != null && !string.IsNullOrEmpty(e.FileName))
			{
				panel.OpenFile(e.FileName);
			}
		}

		protected override void OnLoad(EventArgs e)
		{
			base.OnLoad(e);
			VSync = VSyncMode.On;
			int width = Math.Max(1, ClientSize.Width);
			int height = Math.Max(1, ClientSize.Height);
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

			panel = new GLSceneEditorPanel(renderer);
			panel.Location = new Vector2(0, 0);
			panel.Size = new Vector2(width, height);
			panel.PerformLayout();
			panel.SceneLoaded += (s, args) =>
			{
				if (!string.IsNullOrEmpty(panel.FilePath))
				{
					Title = "GLScene Editor - " + System.IO.Path.GetFileName(panel.FilePath);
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

		protected override void OnRenderFrame(FrameEventArgs e)
		{
			base.OnRenderFrame(e);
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
						Monitor.Pulse(job);
					}
				}
				renderer.RenderThreadJobWaiting = false;
			}
			GL.ClearColor(0.25f, 0.25f, 0.25f, 1f);
			GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
			if (panel != null)
			{
				panel.Draw();
			}
			SwapBuffers();
		}

		protected override void OnResize(EventArgs e)
		{
			base.OnResize(e);
			int width = ClientSize.Width;
			int height = ClientSize.Height;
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

		protected override void OnMouseDown(MouseButtonEventArgs e)
		{
			base.OnMouseDown(e);
			if (panel == null)
			{
				return;
			}
			panel.SyncPointer();
			panel.MouseDown(e.X, e.Y);
		}

		protected override void OnMouseUp(MouseButtonEventArgs e)
		{
			base.OnMouseUp(e);
			if (panel != null)
			{
				panel.MouseUp(e.X, e.Y);
			}
		}

		protected override void OnMouseMove(MouseMoveEventArgs e)
		{
			base.OnMouseMove(e);
			if (panel != null)
			{
				panel.MouseMove(e.X, e.Y);
			}
		}

		protected override void OnMouseWheel(MouseWheelEventArgs e)
		{
			base.OnMouseWheel(e);
			if (panel != null)
			{
				panel.MouseWheel(e.Delta);
			}
		}

		protected override void OnKeyDown(KeyboardKeyEventArgs e)
		{
			base.OnKeyDown(e);
			if (panel == null)
			{
				return;
			}
			if (e.Key == Key.F5)
			{
				panel.Reload();
			}
			else
			{
				panel.KeyDown(e.Key);
			}
		}

		protected override void OnClosing(CancelEventArgs e)
		{
			DeInitializeOnce();
			base.OnClosing(e);
		}

		protected override void OnUnload(EventArgs e)
		{
			DeInitializeOnce();
			base.OnUnload(e);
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

			// Init the toolkit before the renderer/window (same as ObjectViewer).
			ToolkitOptions toolkitOptions = new ToolkitOptions
			{
				Backend = PlatformBackend.PreferX11
			};
			if (host.Platform == HostPlatform.MicrosoftWindows)
			{
				// We're managing our own DPI.
				toolkitOptions.EnableHighResolution = false;
				SetProcessDPIAware();
			}
			Toolkit.Init(toolkitOptions);

			EditorRenderer renderer = new EditorRenderer(host, options, fileSystem);
			host.RendererRef = renderer;
			host.OptionsRef = options;
			// Load content plugins (texture formats etc.) like ObjectViewer does, so fonts and
			// scene image textures register during renderer.Initialize(). Non-fatal if unavailable.
			string pluginError;
			if (!host.LoadPlugins(fileSystem, options, out pluginError, null, renderer))
			{
				try { fileSystem.AppendToLogFile("GLSceneEditor: plugin load failed: " + pluginError); } catch { }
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

			GraphicsMode mode = new GraphicsMode(new ColorFormat(8, 8, 8, 8), 24, 8, 0);
			// LibRender2's shaders need a GL 3.x/4.x context, so probe like ObjectViewer
			// does instead of taking OpenTK's legacy default context.
			GameWindow window = GlCapabilities.CreateWindow((major, minor) =>
			{
				if (major == 0)
				{
					return new EditorWindow(renderer, fileSystem, initialFile, mode);
				}
				return new EditorWindow(renderer, fileSystem, initialFile, mode, major, minor);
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
			// capabilities is only informational here; the renderer redetects on Initialize().
			window.Visible = true;
			window.Title = "GLScene Editor";
			try
			{
				window.Run();
			}
			catch (ObjectDisposedException)
			{
				// OpenTK 3.x dispatches one more ProcessEvents() after the close message
				// has disposed the native window. At that point shutdown is complete.
			}
		}
	}
}
