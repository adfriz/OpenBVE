using LibRender2;
using LibRender2.Viewports;
using OpenBveApi;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.Windowing;
using SoundManager;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using Vector3 = OpenBveApi.Math.Vector3;

namespace RouteViewer
{
    /// <summary>Silk.NET (GLFW) window host (Phase 3; formerly the OpenTK GameWindow subclass).
    /// Same pattern as ObjectViewer, with two RouteViewer-specific adaptations:
    /// ShouldSwapAutomatically is OFF (presents stay explicit: the paused options
    /// preview and the loading-screen loop present on demand), and the loading
    /// close-veto is emulated by resetting IsClosing in the Closing callback.
    /// The .ico window icon is dropped for now (best-effort before; Silk needs RawImage).</summary>
    internal class RouteViewer
    {
        private readonly IWindow window;
        private IInputContext inputContext;

        private RouteViewer(IWindow window)
        {
            this.window = window;
            window.Load += OnLoad;
            window.Render += OnRender;
            window.Update += OnUpdate;
            window.Resize += OnResize;
            window.Closing += OnClosing;
            window.FileDrop += OnFileDrop;
        }

        /// <summary>The Silk window (for title/visibility/Run by the host).</summary>
        internal IWindow Window
        {
            get { return window; }
        }

        private static bool IsApple64 => Program.CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4;

        // Average a short window of recent frame times so the overlay shows a steady rate.
        private readonly Queue<double> frameTimes = new Queue<double>();
        private double frameTimeSum;

        // OS-X needs an explicit GL3 forward-compatible context, otherwise it falls back to GL 2.1 and the 410 shaders fail
        public static RouteViewer Create(int width, int height, string title)
        {
            bool forwardCompatible = IsApple64 || Interface.CurrentOptions.ForceForwardsCompatibleContext;
            if (IsApple64)
            {
                Interface.CurrentOptions.ForceForwardsCompatibleContext = true;
            }
            bool capAt41 = Program.CurrentHost.Platform == HostPlatform.AppleOSX;
            RouteViewer host = null;
            GlCapabilities.CreateSilkWindow((major, minor) =>
            {
                WindowOptions windowOptions = WindowOptions.Default;
                windowOptions.IsVisible = false;
                windowOptions.Size = new Vector2D<int>(width, height);
                windowOptions.Title = title;
                windowOptions.VSync = Interface.CurrentOptions.VerticalSynchronization;
                // FPS Limit is disabled when VSync is ON. On Apple64 the old 5fps idle workaround stands.
                windowOptions.FramesPerSecond = IsApple64 ? 5.0 : (Interface.CurrentOptions.VerticalSynchronization ? 0 : Interface.CurrentOptions.FPSLimit);
                windowOptions.UpdatesPerSecond = 0;
                windowOptions.ShouldSwapAutomatically = false;
                windowOptions.API = new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core,
                    forwardCompatible ? ContextFlags.ForwardCompatible : (ContextFlags)0,
                    new APIVersion(major, minor));
                windowOptions.PreferredBitDepth = new Vector4D<int>(8, 8, 8, 8);
                windowOptions.PreferredDepthBufferBits = 24;
                windowOptions.PreferredStencilBufferBits = 8;
                windowOptions.Samples = Interface.CurrentOptions.AntiAliasingLevel;
                IWindow created = Silk.NET.Windowing.Window.Create(windowOptions);
                host = new RouteViewer(created);
                return created;
            }, out GlCapabilities capabilities, message => Program.FileSystem.AppendToLogFile(message), capAt41: capAt41);
            return host;
        }

        private void AttachInput()
        {
            inputContext = window.CreateInput();
            if (inputContext.Keyboards.Count > 0)
            {
                IKeyboard keyboard = inputContext.Keyboards[0];
                LibRender2.SilkNet.SilkInputState.SetKeyboard(keyboard);
                keyboard.KeyDown += OnSilkKeyDown;
                keyboard.KeyUp += OnSilkKeyUp;
            }
            if (inputContext.Mice.Count > 0)
            {
                IMouse mouse = inputContext.Mice[0];
                Program.SilkMouse = mouse;
                LibRender2.SilkNet.SilkInputState.SetMouse(mouse);
                mouse.MouseDown += OnSilkMouseDown;
                mouse.MouseUp += OnSilkMouseUp;
                mouse.MouseMove += OnSilkMouseMove;
                mouse.Scroll += OnSilkMouseScroll;
            }
        }

private void OnSilkKeyDown(IKeyboard keyboard, Silk.NET.Input.Key key, int scancode)
        {
            OpenBveApi.Input.Key translated;
            if (LibRender2.SilkNet.SilkKeyMap.TryTranslate(key, out translated))
            {
                Program.KeyDownEvent(translated);
            }
        }

        private void OnSilkKeyUp(IKeyboard keyboard, Silk.NET.Input.Key key, int scancode)
        {
            OpenBveApi.Input.Key translated;
            if (LibRender2.SilkNet.SilkKeyMap.TryTranslate(key, out translated))
            {
                Program.KeyUpEvent(translated);
            }
        }

        // GLUI layout coordinates are client pixels * ScaleFactor (see GLPageHost); Silk mouse
        // positions are raw client pixels, so scale before forwarding or every hit test is
        // offset by (scale-1)*position on high-DPI displays (tabs feel unresponsive).
        private static int ScaleX(int x) => (int)(x * (float)Program.Renderer.ScaleFactor.X);
        private static int ScaleY(int y) => (int)(y * (float)Program.Renderer.ScaleFactor.Y);

        private void OnSilkMouseDown(IMouse mouse, Silk.NET.Input.MouseButton button)
        {
            TrackButton(button, true);
            Program.MouseEvent(ScaleX((int)mouse.Position.X), ScaleY((int)mouse.Position.Y), true, button);
        }

        private void OnSilkMouseUp(IMouse mouse, Silk.NET.Input.MouseButton button)
        {
            TrackButton(button, false);
            Program.MouseEvent(ScaleX((int)mouse.Position.X), ScaleY((int)mouse.Position.Y), false, button);
        }

        private void OnSilkMouseMove(IMouse mouse, System.Numerics.Vector2 position)
        {
            Program.CurrentMouseX = ScaleX((int)position.X);
            Program.CurrentMouseY = ScaleY((int)position.Y);
            Program.MouseMoveEvent(Program.CurrentMouseX, Program.CurrentMouseY);
        }

        private void OnSilkMouseScroll(IMouse mouse, ScrollWheel wheel)
        {
            Program.MouseWheelEvent((int)wheel.Y);
        }

        private static void TrackButton(Silk.NET.Input.MouseButton button, bool pressed)
        {
            switch (button)
            {
                case Silk.NET.Input.MouseButton.Left:
                    Program.MouseLeftDown = pressed;
                    LibRender2.SilkNet.SilkInputState.SetLeftButton(pressed);
                    break;
                case Silk.NET.Input.MouseButton.Right:
                    Program.MouseRightDown = pressed;
                    break;
                case Silk.NET.Input.MouseButton.Middle:
                    Program.MouseMiddleDown = pressed;
                    break;
            }
        }

        private void OnFileDrop(string[] files)
        {
            Program.FileDrop(files);
        }

        //Default Properties
        private static bool currentlyLoading;
        private bool pendingInitialRouteLoad;

        private void OnUpdate(double delta)
        {
	        // Modeless options dialog pump (cross-platform realtime preview):
	        // the dialog only writes plain memory. WinForms messages need
	        // explicit pumping while the window loop owns the thread
	        // (Mono/X11 has a separate event queue, so a modeless form would
	        // otherwise freeze), and GPU shadow reallocs run here on the GL
	        // thread, never inside a WinForms dispatch.
	        if (Program.OptionsDialog != null && !Program.OptionsDialog.IsDisposed)
	        {
		        try
		        {
			        System.Windows.Forms.Application.DoEvents();
		        }
		        catch
		        {
			        // Best-effort; the dialog may be mid-close
		        }
	        }
	        if (Program.PendingOptionsCommit)
	        {
		        Program.PendingOptionsCommit = false;
		        Program.ApplyOptionsCommit();
	        }
	        else if (Program.ShadowSettingsDirty && !Program.CurrentlyLoading)
	        {
		        Program.ShadowSettingsDirty = false;
		        Program.Renderer.ReloadShadowSettings();
		        Program.PreviewDirty = true;
	        }

	        if (Loading.Complete && currentlyLoading)
	        {
		        currentlyLoading = false;
	        }
	        
        }

        /// <summary>
        /// Renders one full frame (scene + HUD). All post-processing is suppressed until a
        /// route is loaded: with an empty scene the upscaler upscales an empty target to
        /// white and the AO debug composite paints the sky white, both hiding the overlay
        /// UI. Saved states are restored afterwards so the options toggles stay intact.
        /// </summary>
        private void RenderFrame(double elapsed)
        {
            var compositor = Program.Renderer.Compositor;
            var upscaler = Program.Renderer.Upscaler;
            bool suppress = compositor != null && (Program.CurrentRouteFile == null || Program.CurrentlyLoading);
            bool savedCompositor = false, savedAo = false, savedUpscaler = false;
            var ao = compositor == null ? null : compositor.AmbientOcclusion;
            if (suppress)
            {
                savedCompositor = compositor.Enabled;
                compositor.Enabled = false;
                if (ao != null)
                {
                    savedAo = ao.Enabled;
                    ao.Enabled = false;
                }
                if (upscaler != null)
                {
                    savedUpscaler = upscaler.Suppressed;
                    upscaler.Suppressed = true;
                }
            }
            try
            {
                Program.Renderer.BeginFrame();
                Program.Renderer.RenderScene(elapsed);
                Program.Renderer.EndFrame();
                // Capture the presented scene before UI draws so frosted panels have a backdrop.
                LibRender2.Primitives.GLBackdropBlur.Capture(Program.Renderer);
                // RenderOverlayUI also runs the upscaler's EndScene(); it must be
                // inside the guard or the empty scene still presents as white.
                Program.Renderer.RenderOverlayUI(elapsed);
            }
            finally
            {
                if (suppress)
                {
                    compositor.Enabled = savedCompositor;
                    if (ao != null)
                    {
                        ao.Enabled = savedAo;
                    }
                    if (upscaler != null)
                    {
                        upscaler.Suppressed = savedUpscaler;
                    }
                }
            }
        }

        //This renders the frame
        private void OnRender(double delta)
        {
	        // The run loop can dispatch one last frame after the window was closed.
	        if (window.IsClosing)
	        {
		        return;
	        }
	        Program.ApplyPendingTitle(window);
			Program.MouseMovement();
			if (delta > 0.0 && delta < 0.25)
			{
				frameTimes.Enqueue(delta);
				frameTimeSum += delta;
				if (frameTimes.Count > 30)
				{
					frameTimeSum -= frameTimes.Dequeue();
				}
				Program.Renderer.FrameRate = frameTimes.Count / frameTimeSum;
				Program.Renderer.FrameTimeMs = 1000.0 * frameTimeSum / frameTimes.Count;
			}

            if (Program.Renderer.RenderThreadJobWaiting)
            {
	            while (!Program.Renderer.RenderThreadJobs.IsEmpty)
	            {
		            Program.Renderer.RenderThreadJobs.TryDequeue(out ThreadStart currentJob);
		            currentJob();
		            lock (currentJob)
		            {
			            System.Threading.Monitor.Pulse(currentJob);
		            }
	            }
	            Program.Renderer.RenderThreadJobWaiting = false;
            }

            // Paused (options dialog open): freeze animations, camera, sounds
            // and route time; present a single frame only when the preview
            // state changed. Input events are still processed so the window
            // and dialog stay responsive.
            if (Program.OptionsPaused)
            {
	            // No ProcessEvents: the Silk loop dispatches input itself between frames.
	            double PausedElapsed = CPreciseTimer.GetElapsedTime();
	            MessageManager.UpdateMessages(PausedElapsed);
	            if (Program.ShadowSettingsDirty && !Program.CurrentlyLoading)
	            {
		            Program.ShadowSettingsDirty = false;
		            Program.Renderer.ReloadShadowSettings();
		            Program.PreviewDirty = true;
	            }
	            if (Program.PreviewDirty)
	            {
		            Program.PreviewDirty = false;
		            RenderFrame(PausedElapsed);
		            TrySwapBuffers();
	            }
	            return;
            }

            double TimeElapsed = CPreciseTimer.GetElapsedTime();

            if (Program.CurrentRouteFile != null)
            {
	            DateTime d = DateTime.Now;
	            Game.SecondsSinceMidnight = 3600 * d.Hour + 60 * d.Minute + d.Second + 0.001 * d.Millisecond;
	            ObjectManager.UpdateAnimatedWorldObjects(TimeElapsed, false);
	            World.UpdateAbsoluteCamera(TimeElapsed);
	            Program.Sounds.Update(TimeElapsed);
            }
            Program.Renderer.Lighting.UpdateLighting(Program.CurrentRoute.SecondsSinceMidnight, Program.CurrentRoute.LightDefinitions);
            RenderFrame(TimeElapsed);
            MessageManager.UpdateMessages(TimeElapsed);
            TrySwapBuffers();

            if (pendingInitialRouteLoad)
            {
                pendingInitialRouteLoad = false;
                Program.UpdateCaption();
                Program.LoadRoute();
                Program.UpdateCaption();
            }
        }

        private void TrySwapBuffers()
        {
	        // The window may be closed mid-frame; never let the final
	        // present take down the process. (Explicit swap: auto-swap is off.)
	        try
	        {
		        if (window.IsClosing)
		        {
			        return;
		        }
		        window.GLContext.SwapBuffers();
	        }
	        catch (ObjectDisposedException)
	        {
	        }
	        catch (InvalidOperationException)
	        {
	        }
        }

        private void OnResize(Vector2D<int> size)
        {
	        Program.Renderer.Screen.Width = size.X;
	        Program.Renderer.Screen.Height = size.Y;
	        Program.Renderer.UpdateViewport(ViewportChangeMode.NoChange);
			Game.Menu.ComputePosition();
			Program.Renderer.Rectangle.Update();
			Program.Renderer.OpenGlString.Update();
			// A resize behind an open dialog must present itself (paused loop renders on-demand only).
			Program.PreviewDirty = true;
		}

        private void OnLoad()
        {
            AttachInput();
			Program.Renderer.Camera.Reset(new Vector3(0.0, 2.5, -5.0));
            Program.CurrentRoute.CurrentBackground.BackgroundImageDistance = 600.0;
            Program.Renderer.Camera.ForwardViewingDistance = 600.0;
            Program.Renderer.Camera.BackwardViewingDistance = 0.0;
            Program.Renderer.Camera.ExtraViewingDistance = 50.0;

            Program.Renderer.Initialize();
            Program.Renderer.DetermineMaxAFLevel();
			try
			{
				Program.Sounds.Initialize(SoundRange.Low, false);
			}
			catch (DllNotFoundException ex)
			{
				// Missing native audio library: report plainly instead of
				// dying with a stack trace (mirrors OpenBVE/Program.cs).
				if (ex.Message == "libopenal.so.1")
				{
					System.Windows.Forms.MessageBox.Show(@"openAL was not found on this system." + Environment.NewLine + @"Please install libopenal1 via your distribution's package management system.", @"OpenBVE", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Error);
				}
				else
				{
					System.Windows.Forms.MessageBox.Show(@"The required system library " + ex.Message + @" was not found on this system.", @"OpenBVE", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Error);
				}
				window.Close();
				return;
			}
			Program.Renderer.UpdateViewport(ViewportChangeMode.NoChange);
            if (Program.processCommandLineArgs)
            {
                Program.processCommandLineArgs = false;
                // Paint the empty scene first, then parse the route on the first rendered frame.
                pendingInitialRouteLoad = true;
            }

            try
            {
	            Silk.NET.Windowing.VideoMode mode = window.Monitor.VideoMode;
	            if (mode.Resolution.HasValue && window.Size.X == mode.Resolution.Value.X && window.Size.Y == mode.Resolution.Value.Y)
	            {
		            window.WindowState = Silk.NET.Windowing.WindowState.Maximized;
	            }
            }
            catch
            {
	            // No monitor info (headless/odd driver): windowed size stands.
            }
        }

	    private void OnClosing()
	    {
			Interface.CurrentOptions.Save(Path.CombineFile(Program.FileSystem.SettingsFolder, "1.5.0/options_rv.cfg"));
			// Minor hack:
			// If we are currently loading, catch the close event, and terminate the loader threads
			// before actually closing the window. DeInitialize (which flushes caches)
			// must only run on the final close, otherwise GL resources are disposed
			// while the window / loader is still alive. Silk Closing has no veto:
			// resetting IsClosing keeps the run loop alive (the OpenTK e.Cancel equivalent).
			if (!Loading.Complete && Program.CurrentRouteFile != null)
			{
				Loading.Cancel = true;
				window.IsClosing = false;
				return;
			}
			Program.Renderer.VisibilityThreadShouldRun = false;
			Program.Renderer.DeInitialize();
			if (Program.CurrentHost.MonoRuntime)
			{
				// Mono often fails to close the main window properly
				// give it a brief pause (to the visibility thread terminate cleanly)
				// then issue forceful closure
				Thread.Sleep(100);
				Environment.Exit(0);
			}
		}

		public static void LoadingScreenLoop()
		{
			currentlyLoading = true;

			Program.Renderer.PushMatrix(MatrixMode.Projection);
			Matrix4D.CreateOrthographicOffCenter(0.0f, Program.Renderer.Screen.Width, Program.Renderer.Screen.Height, 0.0f, -1.0f, 1.0f, out Program.Renderer.CurrentProjectionMatrix);
			Program.Renderer.PushMatrix(MatrixMode.Modelview);
			Program.Renderer.CurrentViewMatrix = Matrix4D.Identity;

			while (!Loading.Complete && !Loading.Cancel)
			{
				CPreciseTimer.GetElapsedTime();
				// Nested event pump on the window thread (this loop runs inside a
				// Render/FileDrop dispatch): GLFW poll reentry is not officially
				// blessed, but it is what the OpenTK ProcessEvents did here.
				Program.MainWindow.Window.DoEvents();
				if (Program.MainWindow.Window.IsClosing)
					Loading.Cancel = true;
				double routeProgress = 1.0;
				for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
				{
					if (Program.CurrentHost.Plugins[i].Route != null && Program.CurrentHost.Plugins[i].Route.IsLoading)
					{
						routeProgress = Program.CurrentHost.Plugins[i].Route.CurrentProgress;
					}
				}
				Program.Renderer.Loading.DrawLoadingScreen(Program.Renderer.Fonts.SmallFont, routeProgress);
				Program.SwapBuffers();

				if (Program.Renderer.RenderThreadJobWaiting)
				{
					while (!Program.Renderer.RenderThreadJobs.IsEmpty)
					{
						Program.Renderer.RenderThreadJobs.TryDequeue(out ThreadStart currentJob);
						currentJob();
						lock (currentJob)
						{
							System.Threading.Monitor.Pulse(currentJob);
						}

					}
					Program.Renderer.RenderThreadJobWaiting = false;
				}
				double time = CPreciseTimer.GetElapsedTime();
				double wait = 1000.0 / 60.0 - time * 1000 - 50;
				if (wait > 0)
					Thread.Sleep((int)wait);
			}
			Program.Renderer.Loading.CompleteLoading();
			if (!Loading.Cancel)
			{
				Program.Renderer.PopMatrix(MatrixMode.Modelview);
				Program.Renderer.PopMatrix(MatrixMode.Projection);
				// Reinitialize shadows after route loading completes
				Program.Renderer.ReloadShadowSettings();
				Program.ShadowSettingsDirty = false;
			}
			else
			{
				Game.Reset();
				currentlyLoading = false;
				Program.CurrentRouteFile = null;
			}
		}
	}
}





