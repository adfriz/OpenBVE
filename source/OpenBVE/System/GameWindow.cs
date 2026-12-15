using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using LibRender2;
using LibRender2.Cameras;
using LibRender2.Menu;
using LibRender2.Overlays;
using LibRender2.Screens;
using LibRender2.Trains;
using LibRender2.Viewports;
using OpenBve.Graphics;
using OpenBve.Input;
using OpenBveApi.Colors;
using OpenBveApi.Runtime;
using OpenBveApi.Interface;
using OpenBveApi.Trains;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.Windowing;
using OpenBveApi;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Math;
using OpenBveApi.Routes;
using RouteManager2.MessageManager;
using SoundManager;
using TrainManager.Car;
using TrainManager.Trains;
using Path = System.IO.Path;
using Control = OpenBveApi.Interface.Control;
using MouseCursor = LibRender2.MouseCursor;

namespace OpenBve
{
	/// <summary>Silk.NET (GLFW) game window host (Phase 3; formerly the OpenTK GameWindow
	/// subclass). The renderer keeps its null OpenTK GameWindow field and gains
	/// SilkWindow; GL goes through SilkGl bound over this window's context.
	/// Input handlers keep the OpenTK override ordering: the GL in-game panel
	/// intercepts keys/buttons first, touch-cursor logic runs after mouse-move
	/// forwarding. The .ico window icon is dropped for now (Silk needs RawImage).</summary>
	internal class OpenBVEGame
	{
		private readonly IWindow window;
		private IInputContext inputContext;
		private double lastRenderDelta;
		/// <summary>The current time acceleration factor</summary>
		private int TimeFactor = 1;
		private double TotalTimeElapsedForInfo;
		private double TotalTimeElapsedForSectionUpdate;
		private bool loadComplete;
		private bool firstFrame;
		private double RenderTimeElapsed;
		private double RenderRealTimeElapsed;
		private OpenBVEGame(IWindow window)
		{
			this.window = window;
			// Wire the renderer now: the version ladder calls Initialize() on the
			// returned window, which fires Load (renderer init) before Screen's
			// CreateGameWindow assignment would run.
			if (Program.Renderer != null)
			{
				Program.Renderer.SilkWindow = window;
			}
			window.Load += OnLoad;
			window.Render += OnRender;
			window.Update += OnUpdate;
			window.Resize += OnResize;
			window.Closing += OnClosing;
			window.FileDrop += OnFileDrop;
		}

		/// <summary>The Silk window.</summary>
		internal IWindow Window
		{
			get { return window; }
		}

		/// <summary>Creates the game window down the GL version ladder (see GlCapabilities.CreateSilkWindow).
		/// A non-null <paramref name="videoMode"/> requests exclusive fullscreen at that mode at creation
		/// (Silk exposes VideoMode only creation-side; runtime toggles are borderless).</summary>
		internal static OpenBVEGame Create(int width, int height, bool forwardCompatible, Silk.NET.Windowing.VideoMode? videoMode = null)
		{
			Program.FileSystem.AppendToLogFile(forwardCompatible ? "Creating game window with forwards-compatible context." : "Creating game window with standard context.");
			if (Program.CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4)
			{
				Interface.CurrentOptions.ForceForwardsCompatibleContext = true;
				forwardCompatible = true;
			}
			bool apple = Program.CurrentHost.Platform == HostPlatform.AppleOSX;
			OpenBVEGame host = null;
			GlCapabilities.CreateSilkWindow((major, minor) =>
			{
				WindowOptions windowOptions = WindowOptions.Default;
				windowOptions.IsVisible = false;
				windowOptions.Size = new Vector2D<int>(width, height);
				windowOptions.Title = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"program", "title"});
				windowOptions.VSync = Interface.CurrentOptions.VerticalSynchronization;
				windowOptions.FramesPerSecond = !Interface.CurrentOptions.VerticalSynchronization && Interface.CurrentOptions.FPSLimit > 0 ? Interface.CurrentOptions.FPSLimit : 0;
				windowOptions.UpdatesPerSecond = 0;
				// Explicit presents at the original SwapBuffers sites (menu branch, main
				// branch, loading loop); auto-swap would double-present the cleared
				// back buffer as black frames between real frames (visible flicker).
				windowOptions.ShouldSwapAutomatically = false;
				windowOptions.API = new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core,
					forwardCompatible ? ContextFlags.ForwardCompatible : (ContextFlags)0,
					new APIVersion(major, minor));
				windowOptions.PreferredBitDepth = new Vector4D<int>(8, 8, 8, 8);
				windowOptions.PreferredDepthBufferBits = 24;
				windowOptions.PreferredStencilBufferBits = 8;
				windowOptions.Samples = Interface.CurrentOptions.AntiAliasingLevel;
				if (videoMode.HasValue)
				{
					windowOptions.VideoMode = videoMode.Value;
					windowOptions.WindowState = Silk.NET.Windowing.WindowState.Fullscreen;
				}
				IWindow created = Silk.NET.Windowing.Window.Create(windowOptions);
				host = new OpenBVEGame(created);
				return created;
			}, out GlCapabilities capabilities, message => Program.FileSystem.AppendToLogFile(message), capAt41: apple);
			return host;
		}

		/// <summary>Creates the game window Vulkan-first (no GL context) for the OPENBVE_VULKAN scene path.</summary>
		internal static OpenBVEGame CreateVulkan(int width, int height, Silk.NET.Windowing.VideoMode? videoMode)
		{
			Silk.NET.Windowing.Window.PrioritizeGlfw();
			WindowOptions windowOptions = WindowOptions.DefaultVulkan;
			windowOptions.IsVisible = false;
			windowOptions.Size = new Vector2D<int>(width, height);
			windowOptions.Title = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"program", "title"});
			windowOptions.VSync = Interface.CurrentOptions.VerticalSynchronization;
			windowOptions.FramesPerSecond = !Interface.CurrentOptions.VerticalSynchronization && Interface.CurrentOptions.FPSLimit > 0 ? Interface.CurrentOptions.FPSLimit : 0;
			windowOptions.UpdatesPerSecond = 0;
			if (videoMode.HasValue)
			{
				windowOptions.VideoMode = videoMode.Value;
				windowOptions.WindowState = Silk.NET.Windowing.WindowState.Fullscreen;
			}
			IWindow created = Silk.NET.Windowing.Window.Create(windowOptions);
			return new OpenBVEGame(created);
		}

		private LibRender2.Vulkan.VulkanBackend vulkanBackend;
		private LibRender2.Vulkan.SceneSoupData vulkanSoup;
		/// <summary>Last orbit camera position in soup (renderer) space — proxy for glow attenuation distance.</summary>
		private OpenBveApi.Math.Vector3 vulkanLastEye;
		private double vulkanAzimuth;
		private double vulkanElevation = 0.32;
		private double vulkanDistScale = 0.6;
		private bool vulkanDragging;
		private bool vulkanUserControl;
		private int vulkanLastX;
		private int vulkanLastY;

		private void AttachInput()
		{
			inputContext = window.CreateInput();
			Program.SilkInput = inputContext;
			Program.SilkJoysticks = inputContext.Joysticks;
			if (inputContext.Keyboards.Count > 0)
			{
				Program.SilkKeyboard = inputContext.Keyboards[0];
				LibRender2.SilkNet.SilkInputState.SetKeyboard(Program.SilkKeyboard);
				Program.SilkKeyboard.KeyDown += OnSilkKeyDown;
				Program.SilkKeyboard.KeyUp += OnSilkKeyUp;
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
			// Joysticks enumerate from the live input context (was OpenTK-global).
			try { Program.Joysticks?.RefreshJoysticks(); } catch { }
		}

		private void OnSilkKeyDown(IKeyboard keyboard, Silk.NET.Input.Key key, int scancode)
		{
			// Vulkan scene mode: GL menu/panel/touch input is inert (no GL renderer initialized).
			if (Program.VulkanSceneMode) return;
			// GL in-game panel intercepts first (was the OnKeyDown override).
			if (key == Silk.NET.Input.Key.F9)
			{
				GLInGamePanel.Instance.Toggle(Program.Renderer);
				return;
			}
			OpenBveApi.Input.Key apiKey;
			if (!SilkKeyTranslation.TryTranslate(key, out apiKey))
			{
				return;
			}
			if (GLInGamePanel.Instance.IsOpen)
			{
				GLInGamePanel.Instance.KeyDown(apiKey);
				return;
			}
			bool shift = keyboard.IsKeyPressed(Silk.NET.Input.Key.ShiftLeft) || keyboard.IsKeyPressed(Silk.NET.Input.Key.ShiftRight);
			bool control = keyboard.IsKeyPressed(Silk.NET.Input.Key.ControlLeft) || keyboard.IsKeyPressed(Silk.NET.Input.Key.ControlRight);
			bool alt = keyboard.IsKeyPressed(Silk.NET.Input.Key.AltLeft) || keyboard.IsKeyPressed(Silk.NET.Input.Key.AltRight);
			MainLoop.KeyDownEvent(apiKey, shift, control, alt);
		}

		private void OnSilkKeyUp(IKeyboard keyboard, Silk.NET.Input.Key key, int scancode)
		{
			// Vulkan scene mode: GL menu/panel/touch input is inert (no GL renderer initialized).
			if (Program.VulkanSceneMode) return;
			OpenBveApi.Input.Key apiKey;
			if (SilkKeyTranslation.TryTranslate(key, out apiKey))
			{
				MainLoop.KeyUpEvent(apiKey);
			}
		}

		private void OnSilkMouseDown(IMouse mouse, Silk.NET.Input.MouseButton button)
		{
			if (Program.VulkanSceneMode)
			{
				vulkanDragging = button == Silk.NET.Input.MouseButton.Left;
				vulkanUserControl = true;
				vulkanLastX = (int)mouse.Position.X;
				vulkanLastY = (int)mouse.Position.Y;
				return;
			}
			TrackButton(button, true);
			int x = (int)mouse.Position.X, y = (int)mouse.Position.Y;
			MainLoop.CurrentMouseX = x;
			MainLoop.CurrentMouseY = y;
			if (GLInGamePanel.Instance.IsOpen)
			{
				GLInGamePanel.Instance.MouseDown(x, y);
				return;
			}
			MainLoop.mouseDownEvent(button, x, y);
		}

		private void OnSilkMouseUp(IMouse mouse, Silk.NET.Input.MouseButton button)
		{
			if (Program.VulkanSceneMode)
			{
				vulkanDragging = false;
				return;
			}
			TrackButton(button, false);
			int x = (int)mouse.Position.X, y = (int)mouse.Position.Y;
			MainLoop.CurrentMouseX = x;
			MainLoop.CurrentMouseY = y;
			if (GLInGamePanel.Instance.IsOpen)
			{
				GLInGamePanel.Instance.MouseUp(x, y);
				return;
			}
			MainLoop.mouseUpEvent(button, x, y);
		}

		private void OnSilkMouseMove(IMouse mouse, System.Numerics.Vector2 position)
		{
			int x = (int)position.X, y = (int)position.Y;
			if (Program.VulkanSceneMode)
			{
				// Orbit camera by dragging; wheel zooms (see OnSilkMouseScroll).
				if (vulkanDragging)
				{
					vulkanAzimuth += (x - vulkanLastX) * 0.01;
					vulkanElevation = Math.Max(-0.2, Math.Min(1.2, vulkanElevation + (y - vulkanLastY) * 0.005));
				}
				vulkanLastX = x;
				vulkanLastY = y;
				MainLoop.CurrentMouseX = x;
				MainLoop.CurrentMouseY = y;
				return;
			}
			MainLoop.CurrentMouseX = x;
			MainLoop.CurrentMouseY = y;
			// Forwarding first (was base.OnMouseMove raising the event), then panel, then touch cursors.
			MainLoop.mouseMoveEvent(x, y);
			if (GLInGamePanel.Instance.IsOpen)
			{
				GLInGamePanel.Instance.MouseMove(x, y);
				return;
			}
			if (Program.Renderer.CurrentInterface == InterfaceType.Normal)
			{
				if (Program.Renderer.Touch.MoveCheck(new Vector2(x, y), out MouseCursor.Status status, out MouseCursor newCursor))
				{
					if (newCursor != null)
					{
						switch (status)
						{
							case MouseCursor.Status.Default:
								Program.Renderer.SetCursor(newCursor.MyCursor);
								break;
							case MouseCursor.Status.Plus:
								Program.Renderer.SetCursor(newCursor.MyCursorPlus);
								break;
							case MouseCursor.Status.Minus:
								Program.Renderer.SetCursor(newCursor.MyCursorMinus);
								break;
						}
					}
					else if (AvailableCursors.CurrentCursor != null)
					{
						switch (status)
						{
							case MouseCursor.Status.Default:
								Program.Renderer.SetCursor(AvailableCursors.CurrentCursor);
								break;
							case MouseCursor.Status.Plus:
								Program.Renderer.SetCursor(AvailableCursors.CurrentCursorPlus);
								break;
							case MouseCursor.Status.Minus:
								Program.Renderer.SetCursor(AvailableCursors.CurrentCursorMinus);
								break;
						}
					}
				}
				else
				{
					Program.Renderer.SetCursor(CursorImage.Default);
				}
			}
		}

		private void OnSilkMouseScroll(IMouse mouse, ScrollWheel wheel)
		{
			if (Program.VulkanSceneMode)
			{
				vulkanUserControl = true;
				vulkanDistScale = Math.Max(0.12, Math.Min(2.5, vulkanDistScale * (wheel.Y > 0 ? 0.9 : 1.11)));
				return;
			}
			MainLoop.mouseWheelEvent((int)wheel.Y);
		}

		private static void TrackButton(Silk.NET.Input.MouseButton button, bool pressed)
		{
			switch (button)
			{
				case Silk.NET.Input.MouseButton.Left:
					LibRender2.SilkNet.SilkInputState.SetLeftButton(pressed);
					break;
			}
		}

		private void OnFileDrop(string[] files)
		{
			if (files != null && files.Length > 0 && GameMenu.Instance != null)
			{
				GameMenu.Instance.DragFile(this, files);
			}
		}


		//This renders the frame
		private void OnRender(double delta)
		{
			lastRenderDelta = delta;

			if (!firstFrame)
			{
				//If the load is not complete, then we shouldn't be running the mainloop
				return;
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
			}
			
			Program.Renderer.RenderThreadJobWaiting = false;
			double TimeElapsed = RenderTimeElapsed;
			double RealTimeElapsed = RenderRealTimeElapsed;

			if (Program.VulkanSceneMode)
			{
				DrawVulkanFrame(delta);
				RenderRealTimeElapsed = 0.0;
				RenderTimeElapsed = 0.0;
				return;
			}

			//Next, check if we're in paused/ in a menu
			if(Program.Renderer.CurrentInterface != InterfaceType.Normal)
			{
				MainLoop.UpdateControlRepeats(0.0);
				if (!GLInGamePanel.Instance.IsOpen)
				{
					MainLoop.ProcessKeyboard();
					MainLoop.ProcessControls(0.0);
				}
				if (Program.Renderer.CurrentInterface == InterfaceType.Pause)
				{
					Thread.Sleep(10);
				}
				Program.Renderer.BeginFrame();
				// RenderScene presents the composed scene before drawing the HUD/menu.
				Program.Renderer.RenderScene(TimeElapsed, RealTimeElapsed);
				GLInGamePanel.Instance.Draw();
				Program.SwapBuffers();
				if (MainLoop.Quit != QuitMode.ContinueGame)
				{
					window.Close();
					if (Program.CurrentHost.MonoRuntime && MainLoop.Quit == QuitMode.QuitProgram)
					{
						Environment.Exit(0);
					}
				}
				//If the menu state has not changed, don't update the rendered simulation
				return;
			}
			
			if (TotalTimeElapsedForInfo >= 0.2)
			{
				Program.Renderer.FrameRate = lastRenderDelta > 0.0 ? 1.0 / lastRenderDelta : 0.0;
				TotalTimeElapsedForInfo = 0.0;
			}
			
			
			if (Program.Renderer.PreviousInterface != InterfaceType.Normal)
			{
				// Update animated objects with zero elapsed time (NOT time elapsed in menu)
				// and set again to avoid glitching
				ObjectManager.UpdateAnimatedWorldObjects(0.0, false);
				Program.Renderer.CurrentInterface = InterfaceType.Normal;
			}
			else
			{
				ObjectManager.UpdateAnimatedWorldObjects(TimeElapsed, false);
			}

			//We need to update the camera position in the render sequence
			//Not doing this means that the camera doesn't move
			// update in one piece
			CameraViewMode cameraMode = Program.Renderer.Camera.CurrentMode;
			if (cameraMode == CameraViewMode.Interior || cameraMode == CameraViewMode.InteriorLookAhead || cameraMode == CameraViewMode.Exterior)
			{
				CameraProperties cameraProperties = Program.Renderer.Camera;
				TrackFollower trackFollower = Program.Renderer.CameraTrackFollower;

				if (cameraProperties.IsTransitioning) cameraProperties.CameraCarTransitionTimer += RealTimeElapsed;
				if (cameraProperties.ModeTransitionTimer < 1.0) cameraProperties.ModeTransitionTimer += RealTimeElapsed / Interface.CurrentOptions.CameraTransitionSpeed;
				double carTransitionProgress = Math.Min(1.0, cameraProperties.CameraCarTransitionTimer / Interface.CurrentOptions.CameraTransitionSpeed);
				if ((cameraMode == CameraViewMode.Exterior && Interface.CurrentOptions.CameraExteriorTransition == false) || (cameraMode != CameraViewMode.Exterior && Interface.CurrentOptions.CameraInteriorTransition == false) || cameraMode == CameraViewMode.Interior)
				{
					// disabled transition
					carTransitionProgress = 1.0;
					cameraProperties.ModeTransitionTimer = 1.0;
				}
				if (carTransitionProgress >= 1.0)
				{
					cameraProperties.IsTransitioning = false;
					if (cameraProperties.TargetCameraCar != -1)
					{
						cameraProperties.PreviousCameraCar = TrainManager.PlayerTrain.CameraCar;
						TrainManager.PlayerTrain.CameraCar = cameraProperties.TargetCameraCar;
						cameraProperties.TargetCameraCar = -1;
						cameraProperties.IsTransitioning = true;
						cameraProperties.CameraCarTransitionTimer = 0.0;
						carTransitionProgress = 0.0;
					}
				}

				CarBase previousCar = (cameraProperties.IsTransitioning && cameraProperties.PreviousCameraCar != -1) ? TrainManager.PlayerTrain.Cars[cameraProperties.PreviousCameraCar] : null;
				//Update the in-car camera based upon the current driver car (Cabview or passenger view)
				TrainManager.PlayerTrain.Cars[TrainManager.PlayerTrain.CameraCar].UpdateCamera(previousCar, carTransitionProgress);

				if (cameraProperties.ModeTransitionTimer < 1.0)
				{
					double modeTransitionLinear = Math.Min(1.0, cameraProperties.ModeTransitionTimer);
					double modeTransitionCosine = (1.0 - Math.Cos(modeTransitionLinear * Math.PI)) / 2.0;
					var startAnchor = cameraProperties.ModeTransitionStart;

					trackFollower.WorldPosition = OpenBveApi.Math.Vector3.CosineInterpolate(startAnchor.Position, trackFollower.WorldPosition, modeTransitionLinear);
					trackFollower.WorldDirection = OpenBveApi.Math.Vector3.CosineInterpolate(startAnchor.Direction, trackFollower.WorldDirection, modeTransitionLinear);
					trackFollower.WorldDirection.Normalize();
					trackFollower.WorldUp = OpenBveApi.Math.Vector3.CosineInterpolate(startAnchor.Up, trackFollower.WorldUp, modeTransitionLinear);
					trackFollower.WorldUp.Normalize();
					trackFollower.WorldSide = OpenBveApi.Math.Vector3.CosineInterpolate(startAnchor.Side, trackFollower.WorldSide, modeTransitionLinear);
					trackFollower.WorldSide.Normalize();
					trackFollower.UpdateAbsolute(
						startAnchor.TrackPosition + (trackFollower.TrackPosition - startAnchor.TrackPosition) * modeTransitionCosine,
						false,
						false);

					// Smoothly decay alignment back to zero
					cameraProperties.AlignmentDirection.Yaw = startAnchor.Alignment.Yaw * (1.0 - modeTransitionCosine);
					cameraProperties.AlignmentDirection.Pitch = startAnchor.Alignment.Pitch * (1.0 - modeTransitionCosine);
					cameraProperties.AlignmentDirection.Roll = startAnchor.Alignment.Roll * (1.0 - modeTransitionCosine);
					cameraProperties.AlignmentDirection.Position = startAnchor.Alignment.Position * (1.0 - modeTransitionCosine);
					cameraProperties.AlignmentDirection.Zoom = startAnchor.Alignment.Zoom + (0.0 - startAnchor.Alignment.Zoom) * modeTransitionCosine;
				}
			}
			
			if (Program.Renderer.Camera.CurrentRestriction == CameraRestrictionMode.NotAvailable || Program.Renderer.Camera.CurrentRestriction == CameraRestrictionMode.Restricted3D)
			{
				TrainManager.PlayerTrain.DriverBody.Update(TimeElapsed);
			}
			//Check if we are running at an accelerated time factor-
			//Camera motion speed should be the same whatever the game speed is
			if (TimeFactor != 1)
			{
				World.UpdateAbsoluteCamera(TimeElapsed / TimeFactor);
			}
			else
			{
				World.UpdateAbsoluteCamera(TimeElapsed);
			}
			Program.TrainManager.UpdateTrainObjects(TimeElapsed, false);
			if (Program.Renderer.Camera.CurrentMode == CameraViewMode.Interior | Program.Renderer.Camera.CurrentMode == CameraViewMode.InteriorLookAhead | Program.Renderer.Camera.CurrentMode == CameraViewMode.Exterior)
			{
				int d = TrainManager.PlayerTrain.DriverCar;
				Program.Renderer.Camera.CurrentSpeed = TrainManager.PlayerTrain.Cars[d].CurrentSpeed;
			}
			else
			{
				Program.Renderer.Camera.CurrentSpeed = 0.0;
			}

			Program.Renderer.Camera.AlignmentDirection = new CameraAlignment();
			if (MainLoop.Quit != QuitMode.ContinueGame)
			{
				window.Close();
				if (Program.CurrentHost.MonoRuntime && MainLoop.Quit == QuitMode.QuitProgram)
				{
					Environment.Exit(0);
				}				
			}

			if (Program.CurrentRoute.DynamicLighting)
			{
				Program.Renderer.Lighting.UpdateLighting(Program.CurrentRoute.SecondsSinceMidnight, Program.CurrentRoute.LightDefinitions);
			}
			Program.Renderer.BeginFrame();
			// RenderScene presents the composed scene before drawing the HUD/menu.
			Program.Renderer.RenderScene(TimeElapsed, RealTimeElapsed);
			GLInGamePanel.Instance.Draw();
			Program.Sounds.Update(TimeElapsed);
			Program.SwapBuffers();
			Game.UpdateBlackBox();
			// pause/menu

			if (GLInGamePanel.Instance.IsOpen)
			{
				// The XML action panel owns input while open (simulation keeps running).
				MainLoop.UpdateControlRepeats(0.0);
			}
			else
			{
				MainLoop.UpdateControlRepeats(RealTimeElapsed);
				MainLoop.ProcessKeyboard();
				MainLoop.UpdateMouse(RealTimeElapsed);
				MainLoop.ProcessControls(TimeElapsed);
			}
			if (Program.Joysticks.AttachedJoysticks.TryGetTypedValue(AbstractRailDriver.Guid, out AbstractRailDriver railDriver))
			{
				if (Interface.CurrentOptions.RailDriverMPH)
				{
					railDriver.SetDisplay((int)(TrainManager.PlayerTrain.Cars[TrainManager.PlayerTrain.DriverCar].Specs.PerceivedSpeed * 2.23694));
				}
				else
				{
					railDriver.SetDisplay((int)(TrainManager.PlayerTrain.Cars[TrainManager.PlayerTrain.DriverCar].Specs.PerceivedSpeed * 3.6));
				}
			}
			
			RenderRealTimeElapsed = 0.0;
			RenderTimeElapsed = 0.0;
				
				

#if DEBUG
			MainLoop.CheckForOpenGlError("MainLoop");
			 
#endif
			if (Interface.CurrentOptions.UnloadUnusedTextures)
			{
				Program.Renderer.TextureManager.UnloadUnusedTextures(TimeElapsed);
			}
			if (!textureStatsLogged && simulationSetup && Environment.TickCount - setupTickCount > 10000)
			{
				textureStatsLogged = true;
				Program.FileSystem.AppendToLogFile("Texture stats @10s: decodes " + Program.CurrentHost.TextureDecodeCalls + " calls / " + Program.CurrentHost.TextureDecodeMs + " ms | uploads " + LibRender2.Textures.TextureManager.UploadCount + " calls / " + LibRender2.Textures.TextureManager.UploadMs + " ms | GC gen0/1/2: " + GC.CollectionCount(0) + "/" + GC.CollectionCount(1) + "/" + GC.CollectionCount(2));
			}
			// finish
			try
			{
				Interface.SaveLogs();
			}
			catch
			{
				Interface.CurrentOptions.BlackBox = false;
			}
		}

		private void OnUpdate(double delta)
		{
			TimeFactor = MainLoop.TimeFactor;
			// timer
			double RealTimeElapsed;
			double TimeElapsed;
			if (Program.CurrentRoute.SecondsSinceMidnight >= Game.StartupTime)
			{
				
				RealTimeElapsed = CPreciseTimer.GetElapsedTime();
				TimeElapsed = RealTimeElapsed * TimeFactor;
				if (loadComplete && !firstFrame)
				{
					/*
					 * Our current in-game time is equal to or greater than the startup time, but the first frame has not yet been processed
					 * Therefore, reset the timer to zero as time consuming texture loads may cause us to be late at the first station
					 *
					 * Also update the viewing distances in case of jumps etc.
					 */
					Program.Renderer.UpdateViewingDistances(Program.CurrentRoute.CurrentBackground.BackgroundImageDistance);
					RealTimeElapsed = 0.0;
					TimeElapsed = 0.0;
					firstFrame = true;
				}
			}
			else
			{
				RealTimeElapsed = 0.0;
				TimeElapsed = Game.StartupTime - Program.CurrentRoute.SecondsSinceMidnight;
			}

			//We only want to update the simulation if we aren't in a menu
			if (Program.Renderer.CurrentInterface == InterfaceType.Normal)
			{
#if DEBUG
				//If we're in debug mode and a frame takes greater than a second to render, we can safely assume that VS has hit a breakpoint
				//Check this and the sim no longer barfs because the update time was too great
				if (RealTimeElapsed > 1)
				{
					RealTimeElapsed = 0.0;
					TimeElapsed = 0.0;
				}
#endif
				TotalTimeElapsedForInfo += RealTimeElapsed;
				TotalTimeElapsedForSectionUpdate += TimeElapsed;


				if (TotalTimeElapsedForSectionUpdate >= 1.0)
				{
					if (Program.CurrentRoute.Sections.Length != 0)
					{
						Program.CurrentRoute.UpdateAllSections();
					}
					TotalTimeElapsedForSectionUpdate = 0.0;
				}

				// events

				// update simulation in chunks
				{
					const double chunkTime = 1.0/2.0;
					if (TimeElapsed <= chunkTime)
					{
						Program.CurrentRoute.SecondsSinceMidnight += TimeElapsed;
						Program.TrainManager.UpdateTrains(TimeElapsed);
					}
					else
					{
						const int maxChunks = 2;
						int chunks = Math.Min((int) Math.Round(TimeElapsed/chunkTime), maxChunks);
						double time = TimeElapsed/chunks;
						for (int i = 0; i < chunks; i++)
						{
							Program.CurrentRoute.SecondsSinceMidnight += time;
							Program.TrainManager.UpdateTrains(time);
						}
					}
				}
				Game.CurrentScore.Update(TimeElapsed);
				MessageManager.UpdateMessages(Program.Renderer.CurrentInterface != InterfaceType.Menu ? RealTimeElapsed : 0); // n.b. don't update message timeouts when in menu
				Game.UpdateScoreMessages(Program.Renderer.CurrentInterface != InterfaceType.Menu ? RealTimeElapsed : 0);

				for (int i = 0; i < InputDevicePlugin.AvailablePluginInfos.Count; i++)
				{
					if (InputDevicePlugin.AvailablePluginInfos[i].Status == InputDevicePlugin.PluginInfo.PluginStatus.Enable)
					{
						InputDevicePlugin.AvailablePlugins[i].OnUpdateFrame();
					}
				}
			}
			RenderTimeElapsed += TimeElapsed;
			RenderRealTimeElapsed += RealTimeElapsed;
		}

		private void OnResize(Silk.NET.Maths.Vector2D<int> size)
		{
			if(size.X == 0 && size.Y == 0)
			{
				/*
				 * HACK: Don't resize if minimized
				 * 
				 * Unsure if this is an openTK bug, Windows or what
				 * but setting our width / height to zero breaks 
				 * stuff.....
				 */
				Program.Renderer.Screen.Minimized = true;
				return;
			}
			Program.Renderer.Screen.Minimized = false;
			if (Program.VulkanSceneMode)
			{
				// Vulkan-first window: no GL viewport/menu objects exist. Track the
				// renderer screen size only; the backend recreates its swapchain on
				// OutOfDate/Suboptimal presents, and SetVulkanCamera reads the live
				// window aspect each frame.
				Program.Renderer.Screen.Width = size.X;
				Program.Renderer.Screen.Height = size.Y;
				return;
			}
			Screen.WindowResize(size.X, size.Y);
			// Refresh menu layout on every resize, not just in menu interfaces:
			// the sidebar panel stays visible while driving
			Game.Menu?.OnResize();
			switch (Program.Renderer.CurrentInterface)
			{
				case InterfaceType.SwitchChangeMap:
					// call the show method again to trigger resize
					Game.SwitchChangeDialog.Show();
					break;
			}

			Program.Renderer.Rectangle?.Update();
			Program.Renderer.OpenGlString?.Update();
		}

		[DllImport("user32.dll")]
		private static extern int FindWindow(string className, string windowText);
		[DllImport("user32.dll")]
		public static extern int FindWindowEx(int parentHandle, int childAfter, string className, int windowTitle);

		[DllImport("user32.dll")]
		private static extern int ShowWindow(int hwnd, int command);
		[DllImport("user32.dll")]
		private static extern int GetDesktopWindow();
		/// <summary>Vulkan scene mode load: no GL renderer initialization (there is no GL
		/// context on a Vulkan-first window); the route still parses CPU-side, placed
		/// objects flatten into the Vulkan soup, and frames present via VulkanBackend.
		/// Simulation update (OnUpdate) still runs; GL-only features (menu overlays,
		/// loading screen art, timetable textures, train rendering) are skipped.</summary>
		private void OnLoadVulkan()
		{
			Program.FileSystem.AppendToLogFile("Game window initialised successfully (Vulkan scene mode).");
			// No GL context exists on a Vulkan-first window: pin SilkGl unavailable so
			// loader texture jobs take the designed degradation paths instead of
			// faulting on dead entry points.
			LibRender2.SilkNet.SilkGl.MarkUnavailable("Vulkan-first window: no GL context by design");
			Program.Renderer.EnsureHeadlessLoadingResources();
			vulkanBackend = LibRender2.Vulkan.VulkanBackend.TryCreate(window, message => Program.FileSystem.AppendToLogFile(message));
			if (vulkanBackend == null)
			{
				Program.FileSystem.AppendToLogFile("[Vulkan] backend unavailable on Vulkan window; frames will be clear-only.");
			}
			Program.Renderer.Camera.Reset(new OpenBveApi.Math.Vector3(0.0, 2.5, 0.0));
			if (string.IsNullOrEmpty(MainLoop.currentResult.RouteFile))
			{
				// Menu is GL-drawn; in this slice it does not render in Vulkan mode.
				Program.FileSystem.AppendToLogFile("[Vulkan] no route supplied: editor/menu rendering is GL-only in this slice.");
				Loading.Complete = true;
				loadComplete = true;
			}
			else
			{
				Loading.LoadAsynchronously(MainLoop.currentResult.RouteFile, MainLoop.currentResult.RouteEncoding, MainLoop.currentResult.TrainFolder, MainLoop.currentResult.TrainEncoding, MainLoop.currentResult.RouteVariant);
				VulkanLoadingLoop();
			}
			AttachInput();
		}

		private void VulkanLoadingLoop()
		{
			while (!Loading.Complete && !Loading.Cancel && !simulationSetup)
			{
				CPreciseTimer.GetElapsedTime();
				window.DoEvents();
				if (window.IsClosing)
				{
					Loading.Cancel = true;
				}
				vulkanBackend?.DrawFrame(0.05f, 0.10f, 0.25f, 1.0f);
				PumpRenderJobs();
				double time = CPreciseTimer.GetElapsedTime();
				double wait = 1000.0 / 60.0 - time * 1000 - 50;
				if (wait > 0)
				{
					Thread.Sleep((int)wait);
				}
			}
			if (Loading.Cancel)
			{
				window.Close();
				return;
			}
			Program.Renderer.InitializeVisibilityCpuOnly();
			BuildVulkanSoup();
			loadComplete = true;
			simulationSetup = true;
			Program.Renderer.CurrentInterface = InterfaceType.Normal;
			Program.FileSystem.AppendToLogFile("[Vulkan] route scene ready (static+dynamic soup).");
		}

		private void PumpRenderJobs()
		{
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
		}

		/// <summary>Real route fog for the Vulkan path: clear/fog color from
		/// <see cref="RouteManager2.CurrentRoute.CurrentFog"/> (enabled iff Start&lt;End and
		/// Start&lt;600, mirroring the GL check), mapped onto the backend's single exp density
		/// by midpoint matching (linear: ln2/mid; exp: density²·mid, since GL's exp fog is
		/// squared and ours is not — exact shapes are a later shader slice). Falls back to
		/// the options clear color with no fog when disabled/no route.</summary>
		private void GetVulkanFog(out float r, out float g, out float b, out float density)
		{
			r = 0.6f;
			g = 0.7f;
			b = 0.85f;
			density = 0.0002f;
			if (Program.CurrentRoute == null)
			{
				return;
			}
			RouteManager2.Climate.Fog fog = Program.CurrentRoute.CurrentFog;
			if (fog.Start < fog.End && fog.Start < 600.0f)
			{
				r = fog.Color.R / 255.0f;
				g = fog.Color.G / 255.0f;
				b = fog.Color.B / 255.0f;
				double mid = (fog.Start + fog.End) * 0.5;
				density = fog.IsLinear
					? (float)(Math.Log(2.0) / mid)
					: fog.Density * fog.Density * (float)mid;
			}
			else
			{
				OpenBveApi.Colors.Color24 clear = Interface.CurrentOptions.ClearColor;
				r = clear.R / 255.0f;
				g = clear.G / 255.0f;
				b = clear.B / 255.0f;
				density = 0.0f;
			}
		}

		/// <summary>Lighting parameters for soup baking, mirroring GL: light direction in
		/// soup space is (OptionLightPosition.X, Y, -Z) (GL's TransformedLightPosition),
		/// ambient/diffuse from the Lighting getters, amount = ambient sum/480 clamped
		/// (NewRenderer's per-frame formula).</summary>
		private void GetVulkanLighting(out OpenBveApi.Math.Vector3 lightDirSoup, out OpenBveApi.Colors.Color24 ambient, out OpenBveApi.Colors.Color24 diffuse, out float lightingAmount)
		{
			LibRender2.Lightings.Lighting lighting = Program.Renderer.Lighting;
			lightDirSoup = new OpenBveApi.Math.Vector3(lighting.OptionLightPosition.X, lighting.OptionLightPosition.Y, -lighting.OptionLightPosition.Z);
			ambient = lighting.AmbientColor;
			diffuse = lighting.DiffuseColor;
			lightingAmount = (ambient.R + ambient.G + ambient.B) / 480.0f;
			if (lightingAmount > 1.0f)
			{
				lightingAmount = 1.0f;
			}
			else if (lightingAmount < 0.0f)
			{
				lightingAmount = 0.0f;
			}
		}

		private void BuildVulkanSoup()
		{
			if (vulkanBackend == null)
			{
				return;
			}
			double firstStationPosition = 0.0;
			if (Program.CurrentRoute != null && Program.CurrentRoute.Stations != null)
			{
				for (int i = 0; i < Program.CurrentRoute.Stations.Length; i++)
				{
					if (Program.CurrentRoute.Stations[i].Stops.Length != 0)
					{
						firstStationPosition = Program.CurrentRoute.Stations[i].Stops[Program.CurrentRoute.Stations[i].Stops.Length - 1].TrackPosition;
						break;
					}
				}
			}
			var states = new System.Collections.Generic.List<OpenBveApi.Objects.ObjectState>();
			foreach (OpenBveApi.Objects.ObjectState state in Program.Renderer.StaticObjectStates)
			{
				if (true) // whole route (vertex cap in SceneSoup.Build still applies)
				{
					states.Add(state);
				}
			}
			// Focus point: average world position of selected static states.
			OpenBveApi.Math.Vector3 focus = OpenBveApi.Math.Vector3.Zero;
			if (states.Count > 0)
			{
				foreach (OpenBveApi.Objects.ObjectState state in states)
				{
					focus += state.WorldPosition;
				}
				focus = new OpenBveApi.Math.Vector3(focus.X / states.Count, focus.Y / states.Count, focus.Z / states.Count);
			}
			// Dynamic states are NOT baked into the static soup: they are rebuilt
			// per frame in UpdateVulkanDynamics (animated objects, trains).
			GetVulkanLighting(out OpenBveApi.Math.Vector3 lightDirSoup, out OpenBveApi.Colors.Color24 ambient, out OpenBveApi.Colors.Color24 diffuse, out float lightingAmount);
			vulkanSoup = LibRender2.Vulkan.SceneSoup.Build(states, focus, 1e9, 400000, lightDirSoup, ambient, diffuse, lightingAmount);
			int[] groupSlots = new int[vulkanSoup.GroupTexturePaths.Length];
			for (int gi = 0; gi < groupSlots.Length; gi++)
			{
				groupSlots[gi] = 0;
				int slot = vulkanSoup.GroupTextures != null && gi < vulkanSoup.GroupTextures.Length && vulkanSoup.GroupTextures[gi] != null
					? vulkanBackend.AddTextureFromTexture(vulkanSoup.GroupTextures[gi])
					: -1;
				if (slot <= 0)
				{
					string path = vulkanSoup.GroupTexturePaths[gi];
					if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path))
					{
						slot = vulkanBackend.AddTextureEncoded(System.IO.File.ReadAllBytes(path));
					}
				}
				if (slot > 0)
				{
					groupSlots[gi] = slot;
				}
			}
			bool uploaded = vulkanBackend.UploadMeshGroups(vulkanSoup.Vertices, vulkanSoup.VertexCount, vulkanSoup.GroupStarts, vulkanSoup.GroupCounts, groupSlots, vulkanSoup.GroupBlendModes);
			Program.FileSystem.AppendToLogFile("[Vulkan] scene soup: " + vulkanSoup.VertexCount + " vertices in " + groupSlots.Length + " texture groups, uploaded=" + uploaded + ".");
		}

		private readonly System.Collections.Generic.Dictionary<string, int> vulkanTextureSlotCache = new System.Collections.Generic.Dictionary<string, int>();
		private bool vulkanDynamicLogDone;
		private bool vulkanVisibilityFilterLogged;
		private bool vulkanDynamicErrorLogged;

		private int vulkanDynamicLastTick;
		private long vulkanDynamicFingerprint = long.MinValue;

		/// <summary>Advances animated objects/trains (CPU update, same calls as the GL
		/// render path) and re-uploads their current prototypes as the dynamic buffer.
		/// Throttled to ~5 Hz with a cheap change fingerprint — rebuilding and
		/// re-uploading every frame (with a queue-idle wait) starved the UI thread.</summary>
		private void UpdateVulkanDynamics(double simElapsed)
		{
			try
			{
				ObjectManager.UpdateAnimatedWorldObjects(simElapsed, false);
				Program.TrainManager?.UpdateTrainObjects(simElapsed, false);
			}
			catch (Exception ex)
			{
				if (!vulkanDynamicErrorLogged)
				{
					vulkanDynamicErrorLogged = true;
					Program.FileSystem.AppendToLogFile("[Vulkan] dynamic object update failed (continuing statics only): " + ex.GetType().Name + ": " + ex.Message);
				}
				return;
			}
			if (Program.Renderer.DynamicObjectStates == null || Program.Renderer.DynamicObjectStates.Count == 0)
			{
				return;
			}
			int now = Environment.TickCount;
			if (now - vulkanDynamicLastTick < 200)
			{
				return;
			}
			vulkanDynamicLastTick = now;
			double fingerprintD = 0;
			foreach (OpenBveApi.Objects.ObjectState state in Program.Renderer.DynamicObjectStates)
			{
				fingerprintD += state.WorldPosition.X * 17.0 + state.WorldPosition.Y * 31.0 + state.WorldPosition.Z * 7.0;
				fingerprintD += state.Prototype != null ? state.Prototype.GetHashCode() : 0;
				// Pure translation/rotation animation (door slides, wipers) may not move
				// WorldPosition or change Prototype: include the model translation.
				OpenBveApi.Math.Vector3 modelTranslation = state.Translation.ExtractTranslation();
				fingerprintD += modelTranslation.X * 13.0 + modelTranslation.Y * 29.0 + modelTranslation.Z * 3.0;
			}
			// Visibility changes (Show/Hide) must also invalidate the fingerprint.
			fingerprintD += (Program.Renderer.VisibleObjects?.Objects.Count ?? 0) * 131.0;
			long fp = (long)(fingerprintD * 1000.0);
			if (fp == vulkanDynamicFingerprint)
			{
				return;
			}
			vulkanDynamicFingerprint = fp;
			// Visibility filter: animated/train updates above call Show/HideObject into
			// VisibleObjects (now created headlessly); inactive state variants must not
			// be baked. Fall back to all states if nothing has been shown yet.
			System.Collections.Generic.List<OpenBveApi.Objects.ObjectState> dynStates = Program.Renderer.DynamicObjectStates;
			if (Program.Renderer.VisibleObjects != null && Program.Renderer.VisibleObjects.Objects.Count > 0)
			{
				var filtered = new System.Collections.Generic.List<OpenBveApi.Objects.ObjectState>();
				foreach (OpenBveApi.Objects.ObjectState dynState in Program.Renderer.DynamicObjectStates)
				{
					if (Program.Renderer.VisibleObjects.Objects.ContainsKey(dynState))
					{
						filtered.Add(dynState);
					}
				}
				dynStates = filtered;
				if (!vulkanVisibilityFilterLogged)
				{
					vulkanVisibilityFilterLogged = true;
					Program.FileSystem.AppendToLogFile("[Vulkan] dynamic visibility filter: " + filtered.Count + " of " + Program.Renderer.DynamicObjectStates.Count + " dynamic states visible.");
				}
			}
			OpenBveApi.Math.Vector3 focus = vulkanSoup != null ? vulkanSoup.Center : OpenBveApi.Math.Vector3.Zero;
			GetVulkanLighting(out OpenBveApi.Math.Vector3 dynLightDir, out OpenBveApi.Colors.Color24 dynAmbient, out OpenBveApi.Colors.Color24 dynDiffuse, out float dynAmount);
			LibRender2.Vulkan.SceneSoupData dyn = LibRender2.Vulkan.SceneSoup.Build(dynStates, focus, 1e9, 400000, dynLightDir, dynAmbient, dynDiffuse, dynAmount, vulkanLastEye);
			int[] groupSlots = new int[dyn.GroupTexturePaths.Length];
			for (int gi = 0; gi < groupSlots.Length; gi++)
			{
				groupSlots[gi] = 0;
				OpenBveApi.Textures.Texture texture = dyn.GroupTextures != null && gi < dyn.GroupTextures.Length ? dyn.GroupTextures[gi] : null;
				string path = dyn.GroupTexturePaths[gi];
				if (texture == null && (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)))
				{
					continue;
				}
				string cacheKey = LibRender2.Vulkan.SceneSoup.TextureGroupKey(texture, out string keyPath);
				if (string.IsNullOrEmpty(cacheKey))
				{
					cacheKey = path;
				}
				int slot;
				if (!vulkanTextureSlotCache.TryGetValue(cacheKey, out slot))
				{
					slot = texture != null
						? vulkanBackend.AddTextureFromTexture(texture)
						: vulkanBackend.AddTextureEncoded(System.IO.File.ReadAllBytes(keyPath));
					if (slot > 0)
					{
						vulkanTextureSlotCache[cacheKey] = slot;
					}
				}
				if (slot > 0)
				{
					groupSlots[gi] = slot;
				}
			}
			vulkanBackend.UploadDynamicMeshGroups(dyn.Vertices, dyn.VertexCount, dyn.GroupStarts, dyn.GroupCounts, groupSlots, dyn.GroupBlendModes);
			if (!vulkanDynamicLogDone)
			{
				vulkanDynamicLogDone = true;
				Program.FileSystem.AppendToLogFile("[Vulkan] dynamic soup live: " + dyn.VertexCount + " vertices in " + groupSlots.Length + " groups from " + Program.Renderer.DynamicObjectStates.Count + " dynamic states.");
			}
		}

		private bool vulkanRendererCameraFailed;
		private bool vulkanRendererCameraLogged;
		private float vulkanClearR = 0.6f, vulkanClearG = 0.7f, vulkanClearB = 0.85f;

		/// <summary>Opt-in renderer-camera driving for the Vulkan path
		/// (OPENBVE_VULKAN_CAMERA=renderer): uses the real renderer camera/fog
		/// matrices instead of the orbit camera. Default remains orbit.</summary>
		private static bool VulkanRendererCameraRequested()
		{
			string value = Environment.GetEnvironmentVariable("OPENBVE_VULKAN_CAMERA");
			return string.Equals(value, "renderer", StringComparison.OrdinalIgnoreCase);
		}

		private bool TryPrepareRendererCamera(double delta)
		{
			try
			{
				if (Program.CurrentRoute == null || Program.CurrentRoute.CurrentBackground == null ||
					Program.Renderer.CameraTrackFollower == null ||
					TrainManager.PlayerTrain == null || TrainManager.PlayerTrain.Cars == null || TrainManager.PlayerTrain.Cars.Length == 0)
				{
					if (!vulkanRendererCameraLogged)
					{
						vulkanRendererCameraLogged = true;
						Program.FileSystem.AppendToLogFile("[Vulkan] renderer camera requested but player/train camera state is unavailable; using orbit camera.");
					}
					return false;
				}
				World.UpdateAbsoluteCamera(delta);
				Program.Renderer.PrepareSceneState();
				return true;
			}
			catch (Exception ex)
			{
				vulkanRendererCameraFailed = true;
				Program.FileSystem.AppendToLogFile("[Vulkan] renderer camera preparation failed (" + ex.GetType().Name + ": " + ex.Message + "); falling back to orbit camera.");
				return false;
			}
		}

		private void DrawVulkanFrame(double delta)
		{
			if (vulkanBackend == null)
			{
				window.DoEvents();
				return;
			}
			bool useRendererCamera = VulkanRendererCameraRequested() && !vulkanRendererCameraFailed && vulkanSoup != null && TryPrepareRendererCamera(delta);
			// Dynamic lighting tracks sim time like the GL path (GameWindow OnRender):
			// baked soup lighting then follows via the throttled dynamic rebuilds.
			if (Program.CurrentRoute != null && Program.CurrentRoute.DynamicLighting)
			{
				Program.Renderer.Lighting.UpdateLighting(Program.CurrentRoute.SecondsSinceMidnight, Program.CurrentRoute.LightDefinitions);
			}
			UpdateVulkanDynamics(delta);
			if (useRendererCamera)
			{
				SetVulkanRendererCamera();
				vulkanBackend.DrawFrame(vulkanClearR, vulkanClearG, vulkanClearB, 1.0f);
				return;
			}
			if (!vulkanUserControl)
			{
				vulkanAzimuth += delta * 0.15;
			}
			if (vulkanSoup != null)
			{
				SetVulkanCamera();
			}
			GetVulkanFog(out float clearR, out float clearG, out float clearB, out float fogDensity);
			vulkanBackend.DrawFrame(clearR, clearG, clearB, 1.0f);
		}

		/// <summary>GL clip space -> Vulkan clip space on the row-major-as-uploaded MVP
		/// array (shared by the orbit and renderer cameras): remap depth to [0,w] and
		/// negate the Y row (Vulkan NDC Y is down).</summary>
		private static void ApplyVulkanClipFixups(float[] columnMajor)
		{
			columnMajor[2] = columnMajor[2] * 0.5f + columnMajor[3] * 0.5f;
			columnMajor[6] = columnMajor[6] * 0.5f + columnMajor[7] * 0.5f;
			columnMajor[10] = columnMajor[10] * 0.5f + columnMajor[11] * 0.5f;
			columnMajor[14] = columnMajor[14] * 0.5f + columnMajor[15] * 0.5f;
			columnMajor[1] = -columnMajor[1];
			columnMajor[5] = -columnMajor[5];
			columnMajor[9] = -columnMajor[9];
			columnMajor[13] = -columnMajor[13];
		}

		/// <summary>Drives the backend from the real renderer camera: MVP =
		/// TranslationMatrix * View * Projection (the GL modelview tail; the soup
		/// already contains ModelMatrix, including the default.vert local-Z negation),
		/// fog from the Fog fields populated by PrepareSceneState.</summary>
		private void SetVulkanRendererCamera()
		{
			OpenBveApi.Math.Matrix4D mvp = Program.Renderer.Camera.TranslationMatrix * Program.Renderer.CurrentViewMatrix * Program.Renderer.CurrentProjectionMatrix;
			var silk = LibRender2.SilkNet.SilkMathConversions.ToSilk(mvp);
			float[] columnMajor =
			{
				silk.M11, silk.M12, silk.M13, silk.M14,
				silk.M21, silk.M22, silk.M23, silk.M24,
				silk.M31, silk.M32, silk.M33, silk.M34,
				silk.M41, silk.M42, silk.M43, silk.M44
			};
			ApplyVulkanClipFixups(columnMajor);
			vulkanBackend.SetMvpColumnMajor(columnMajor);

			OpenBveApi.Math.Vector3 absPos = Program.Renderer.Camera.AbsolutePosition;
			vulkanLastEye = new OpenBveApi.Math.Vector3(absPos.X, absPos.Y, -absPos.Z);

			LibRender2.Fogs.Fog fog = Program.Renderer.Fog;
			if (fog != null && fog.Enabled)
			{
				vulkanClearR = fog.Color.R / 255.0f;
				vulkanClearG = fog.Color.G / 255.0f;
				vulkanClearB = fog.Color.B / 255.0f;
				double mid = (fog.Start + fog.End) * 0.5;
				float density = fog.IsLinear
					? (float)(Math.Log(2.0) / mid)
					: fog.Density * fog.Density * (float)mid;
				vulkanBackend.SetFog((float)vulkanLastEye.X, (float)vulkanLastEye.Y, (float)vulkanLastEye.Z, vulkanClearR, vulkanClearG, vulkanClearB, density);
			}
			else
			{
				OpenBveApi.Colors.Color24 clear = Interface.CurrentOptions.ClearColor;
				vulkanClearR = clear.R / 255.0f;
				vulkanClearG = clear.G / 255.0f;
				vulkanClearB = clear.B / 255.0f;
				vulkanBackend.SetFog((float)vulkanLastEye.X, (float)vulkanLastEye.Y, (float)vulkanLastEye.Z, vulkanClearR, vulkanClearG, vulkanClearB, 0.0f);
			}
		}

		private void SetVulkanCamera()
		{
			OpenBveApi.Math.Vector3 center = vulkanSoup.Center;
			double radius = vulkanSoup.Radius;
			double dist = radius * 1.35 * vulkanDistScale;
			// Soup vertices are in renderer space (world Z negated, RH like GL). Build the
			// camera in renderer space (RH look-at, like the GL renderer): screen-right
			// is +X there. A world-space RH look-at along +Z world mirrors left-right
			// (right-side poles show on the left, arms flipped). Azimuth stays in world
			// terms, hence the negated Z offset in renderer space.
			var target = new Silk.NET.Maths.Vector3D<float>((float)center.X, (float)center.Y, (float)center.Z);
			var eye = new Silk.NET.Maths.Vector3D<float>(
				(float)(target.X + Math.Sin(vulkanAzimuth) * dist * 0.85),
				(float)(target.Y + dist * vulkanElevation),
				(float)(target.Z - Math.Cos(vulkanAzimuth) * dist * 0.85));
			float aspect = window.Size.Y > 0 ? (float)window.Size.X / window.Size.Y : 800f / 600f;
			Silk.NET.Maths.Matrix4X4<float> proj = Silk.NET.Maths.Matrix4X4.CreatePerspectiveFieldOfView((float)(45.0 * Math.PI / 180.0), aspect, 0.05f, (float)(radius * 20.0 + 100.0));
			Silk.NET.Maths.Matrix4X4<float> view = Silk.NET.Maths.Matrix4X4.CreateLookAt(eye, target, new Silk.NET.Maths.Vector3D<float>(0.0f, 1.0f, 0.0f));
			Silk.NET.Maths.Matrix4X4<float> m = Silk.NET.Maths.Matrix4X4.Multiply(view, proj);
			float[] columnMajor =
			{
				m.M11, m.M12, m.M13, m.M14,
				m.M21, m.M22, m.M23, m.M24,
				m.M31, m.M32, m.M33, m.M34,
				m.M41, m.M42, m.M43, m.M44
			};
			ApplyVulkanClipFixups(columnMajor);
			vulkanBackend.SetMvpColumnMajor(columnMajor);
			// Fog camera position in soup (renderer) space to match the vertex positions.
			vulkanLastEye = new OpenBveApi.Math.Vector3(eye.X, eye.Y, eye.Z);
			GetVulkanFog(out float fogR, out float fogG, out float fogB, out float fogDensity);
			vulkanBackend.SetFog(eye.X, eye.Y, eye.Z, fogR, fogG, fogB, fogDensity);
		}

		private void OnLoad()
		{
			if (Program.VulkanSceneMode)
			{
				OnLoadVulkan();
				return;
			}
			if (Program.CurrentHost.Platform == HostPlatform.MicrosoftWindows && window.WindowState != Silk.NET.Windowing.WindowState.Fullscreen)
			{
				Silk.NET.Windowing.VideoMode mode = window.Monitor.VideoMode;
				int w = mode.Resolution.HasValue ? mode.Resolution.Value.X : 0;
				int h = mode.Resolution.HasValue ? mode.Resolution.Value.Y : 0;
				if (w == Interface.CurrentOptions.WindowWidth && h == Interface.CurrentOptions.WindowHeight)
				{
					// If we are not in full-screen, but height and width are equal to resolution, hide taskbar
					// e.g. Borderless windowed full-screen
					int hwnd = FindWindow("Shell_TrayWnd","");
					ShowWindow(hwnd,0);
					int hstart = FindWindowEx(GetDesktopWindow(), 0, "button", 0);
					ShowWindow(hstart,0);
					window.WindowBorder = Silk.NET.Windowing.WindowBorder.Hidden;
					window.Position = new Vector2D<int>(0, 0);
					window.Size = new Vector2D<int>(w, h);
				}
			}
			Program.FileSystem.AppendToLogFile("Game window initialised successfully.");
			// Context is current during Load: bind before any GL work below.
			LibRender2.SilkNet.SilkGl.BindToWindow(window);
			//Initialise the loader thread queues
			Program.Renderer.Initialize();
			int afMaxBefore = Interface.CurrentOptions.AnisotropicFilteringMaximum;
			int afLevelBefore = Interface.CurrentOptions.AnisotropicFilteringLevel;
			Program.Renderer.DetermineMaxAFLevel();
			string optionsFile = OpenBveApi.Path.CombineFile(Program.FileSystem.SettingsFolder, "1.5.0/options.cfg");
			if (!System.IO.File.Exists(optionsFile) ||
			    afMaxBefore != Interface.CurrentOptions.AnisotropicFilteringMaximum ||
			    afLevelBefore != Interface.CurrentOptions.AnisotropicFilteringLevel)
			{
				Interface.CurrentOptions.Save(optionsFile);
			}
			Program.Renderer.UpdateViewport(ViewportChangeMode.NoChange);
			Program.Renderer.MotionBlur.Initialize(Interface.CurrentOptions.MotionBlur);
			if (string.IsNullOrEmpty(MainLoop.currentResult.RouteFile))
			{
				GameMenu.LogoPictureBox.Texture = Program.Renderer.ProgramLogo;
				Game.Menu.PushMenu(MenuType.GameStart);
				Loading.Complete = true;
				Program.Renderer.CameraTrackFollower = new TrackFollower(Program.CurrentHost);
				loadComplete = true;
			}
			else
			{
				Loading.LoadAsynchronously(MainLoop.currentResult.RouteFile, MainLoop.currentResult.RouteEncoding, MainLoop.currentResult.TrainFolder, MainLoop.currentResult.TrainEncoding, MainLoop.currentResult.RouteVariant);
				LoadingScreenLoop();
			}
			//Hook up keyboard and mouse input after the renderer has init and the loop has started to prevent timing issues
			AttachInput();

			for (int i = 0; i < InputDevicePlugin.AvailablePluginInfos.Count; i++)
			{
				if (InputDevicePlugin.AvailablePluginInfos[i].Status == InputDevicePlugin.PluginInfo.PluginStatus.Enable)
				{
					int AddControlsLength = InputDevicePlugin.AvailablePlugins[i].Controls.Length;
					Control[] AddControls = new Control[AddControlsLength];
					for (int j = 0; j < AddControlsLength; j++)
					{
						AddControls[j].Command = InputDevicePlugin.AvailablePlugins[i].Controls[j].Command;
						AddControls[j].Method = ControlMethod.InputDevicePlugin;
						AddControls[j].Option = InputDevicePlugin.AvailablePlugins[i].Controls[j].Option;
					}
					Interface.CurrentControls = Interface.CurrentControls.Concat(AddControls).ToArray();
					foreach (var Train in Program.TrainManager.Trains)
					{
						if (Train.State != TrainState.Bogus)
						{
							if (Train.IsPlayerTrain)
							{
								InputDevicePlugin.AvailablePlugins[i].SetMaxNotch(Train.Handles.Power.MaximumDriverNotch, Train.Handles.Brake.MaximumDriverNotch);
							}
						}
					}
					InputDevicePlugin.AvailablePlugins[i].KeyDown += MainLoop.InputDevicePluginKeyDown;
					InputDevicePlugin.AvailablePlugins[i].KeyUp += MainLoop.InputDevicePluginKeyUp;
				}
			}
		}
		private void OnClosing()
		{
			// Minor hack:
			// If we are currently loading, catch the first close event, and terminate the loader threads
			// before actually closing the window. Silk Closing has no veto: resetting
			// IsClosing is the e.Cancel equivalent (cleanup below still runs once,
			// exactly as the OpenTK version did before its cancel took effect).
			if (Loading.Cancel)
			{
				return;
			}
			if (!Loading.Complete)
			{
				window.IsClosing = false;
				Loading.Cancel = true;
			}

			if (vulkanBackend != null)
			{
				try { vulkanBackend.Dispose(); } catch { }
				vulkanBackend = null;
			}

			try
			{
				//Force-save the black-box log, as otherwise we may be missing upto 30s of data
				Interface.SaveLogs(true);
			}
			catch
			{
				//Saving black-box failed, not really important
			}
			for (int i = 0; i < Program.TrainManager.Trains.Count; i++)
			{
				if (Program.TrainManager.Trains[i].State != TrainState.Bogus)
				{
					Program.TrainManager.Trains[i].UnloadPlugin();
				}
			}
			Program.Renderer.TextureManager.UnloadAllTextures(false);
			Program.Renderer.VisibilityThreadShouldRun = false;
			for (int i = 0; i < InputDevicePlugin.AvailablePluginInfos.Count; i++)
			{
				InputDevicePlugin.CallPluginUnload(i);
			}
			if (MainLoop.Quit == QuitMode.ContinueGame && Program.CurrentHost.MonoRuntime)
			{
				//More forcefully close under Mono, stuff *still* hanging around....
				Environment.Exit(0);
			}

			if (Program.CurrentHost.Platform == HostPlatform.MicrosoftWindows)
			{
				//Restore taskbar visibility if hidden
				int hwnd = FindWindow("Shell_TrayWnd","");
				ShowWindow(hwnd,1);
				int hstart = FindWindowEx(GetDesktopWindow(), 0, "button", 0);
				ShowWindow(hstart,1);
			}
		}

// (Input overrides removed: panel interception + touch cursors now live in the Silk handlers at the top of this class.)
		private void SetupSimulation()
		{
			if (Loading.Cancel)
			{
				window.Close();
			}

			lock (BaseRenderer.GdiPlusLock)
			{
				Timetable.CreateTimetable();
			}
			//Check if any critical errors have occured during the route or train loading
			foreach (LogMessage logMessage in Interface.GetLogSnapshot())
			{
				if (logMessage.Type == MessageType.Critical)
				{
					string currentError = Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "errors", "critical_loading" });
					currentError = currentError.Replace("[error]", logMessage.Text);
					MessageBox.Show(currentError, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "program", "title" }), MessageBoxButtons.OK, MessageBoxIcon.Hand);
					window.Close();
				}
			}
			Program.Renderer.Lighting.Initialize();
			Game.LogRouteName = Path.GetFileName(MainLoop.currentResult.RouteFile);
			Game.LogTrainName = Path.GetFileName(MainLoop.currentResult.TrainFolder);
			Game.LogDateTime = DateTime.Now;

			if (Interface.CurrentOptions.LoadInAdvance)
			{
				Program.Renderer.TextureManager.LoadAllTextures();
			}
			else
			{
				Program.Renderer.TextureManager.UnloadAllTextures(false);
			}
			// camera
			Program.Renderer.InitializeVisibility();
			Program.Renderer.CameraTrackFollower.UpdateAbsolute(0.0, true, false);
			Program.Renderer.CameraTrackFollower.UpdateAbsolute(-0.1, true, false);
			Program.Renderer.CameraTrackFollower.UpdateAbsolute(0.1, true, false);
			Program.Renderer.CameraTrackFollower.TriggerType = EventTriggerType.Camera;
			// starting time and track position
			Program.CurrentRoute.SecondsSinceMidnight = 0.0;
			Game.StartupTime = 0.0;
			int PlayerFirstStationIndex = Program.CurrentRoute.PlayerFirstStationIndex;
			double PlayerFirstStationPosition;
			
			{
				int s = Program.CurrentRoute.Stations[PlayerFirstStationIndex].GetStopIndex(TrainManager.PlayerTrain);
				if (s >= 0)
				{
					PlayerFirstStationPosition = Program.CurrentRoute.Stations[PlayerFirstStationIndex].Stops[s].TrackPosition;

					double TrainLength = 0.0;
					for (int c = 0; c < TrainManager.PlayerTrain.Cars.Length; c++)
					{
						TrainLength += TrainManager.PlayerTrain.Cars[c].Length;
					}

					for (int j = 0; j < Program.CurrentRoute.BufferTrackPositions.Count; j++)
					{
						if (Program.CurrentRoute.BufferTrackPositions[j].TrackIndex != 0)
						{
							// Player currently always starts on Rail0
							continue;
						}
						if (PlayerFirstStationPosition > Program.CurrentRoute.BufferTrackPositions[j].TrackPosition && PlayerFirstStationPosition - TrainLength < Program.CurrentRoute.BufferTrackPositions[j].TrackPosition)
						{
							/*
							 * HACK: The initial start position for the player train is stuck on a set of buffers
							 * This means we have to make some one the fly adjustments to the first station stop position
							 */

							//Set the start position to be the buffer position plus the train length plus 1m
							PlayerFirstStationPosition = Program.CurrentRoute.BufferTrackPositions[j].TrackPosition + TrainLength + 1;
							//Update the station stop location
							Program.CurrentRoute.Stations[PlayerFirstStationIndex].Stops[s].TrackPosition = PlayerFirstStationPosition;
							break;
						}
					}
				}
				else
				{
					PlayerFirstStationPosition = Program.CurrentRoute.Stations[PlayerFirstStationIndex].DefaultTrackPosition;
				}
				if (Program.CurrentRoute.InitialStationTime != -1)
				{
					Program.CurrentRoute.SecondsSinceMidnight = Program.CurrentRoute.InitialStationTime;
					Game.StartupTime = Program.CurrentRoute.InitialStationTime;
				}
				else
				{
					if (Program.CurrentRoute.Stations[PlayerFirstStationIndex].ArrivalTime < 0.0)
					{
						if (Program.CurrentRoute.Stations[PlayerFirstStationIndex].DepartureTime < 0.0)
						{
							Program.CurrentRoute.SecondsSinceMidnight = 0.0;
							Game.StartupTime = 0.0;
						}
						else
						{
							Program.CurrentRoute.SecondsSinceMidnight = Program.CurrentRoute.Stations[PlayerFirstStationIndex].DepartureTime -
							                            Program.CurrentRoute.Stations[PlayerFirstStationIndex].StopTime;
							Game.StartupTime = Program.CurrentRoute.Stations[PlayerFirstStationIndex].DepartureTime -
							                   Program.CurrentRoute.Stations[PlayerFirstStationIndex].StopTime;
						}
					}
					else
					{
						Program.CurrentRoute.SecondsSinceMidnight = Program.CurrentRoute.Stations[PlayerFirstStationIndex].ArrivalTime;
						Game.StartupTime = Program.CurrentRoute.Stations[PlayerFirstStationIndex].ArrivalTime;
					}
				}
			}
			int OtherFirstStationIndex = -1;
			double OtherFirstStationPosition = 0.0;
			double OtherFirstStationTime = 0.0;
			for (int i = 0; i < Program.CurrentRoute.Stations.Length; i++)
			{
				if (Program.CurrentRoute.Stations[i].StopMode == StationStopMode.AllStop | Program.CurrentRoute.Stations[i].StopMode == StationStopMode.PlayerPass & Program.CurrentRoute.Stations[i].Stops.Length != 0)
				{
					OtherFirstStationIndex = i;
					int s = Program.CurrentRoute.Stations[i].GetStopIndex(TrainManager.PlayerTrain);
					OtherFirstStationPosition = s >= 0 ? Program.CurrentRoute.Stations[i].Stops[s].TrackPosition : Program.CurrentRoute.Stations[i].DefaultTrackPosition;
					if (Program.CurrentRoute.Stations[i].ArrivalTime < 0.0)
					{
						if (Program.CurrentRoute.Stations[i].DepartureTime < 0.0)
						{
							OtherFirstStationTime = 0.0;
						}
						else
						{
							OtherFirstStationTime = Program.CurrentRoute.Stations[i].DepartureTime - Program.CurrentRoute.Stations[i].StopTime;
						}
					}
					else
					{
						OtherFirstStationTime = Program.CurrentRoute.Stations[i].ArrivalTime;
					}
					break;
				}
			}
			if (Program.CurrentRoute.PrecedingTrainTimeDeltas.Length != 0)
			{
				OtherFirstStationTime -= Program.CurrentRoute.PrecedingTrainTimeDeltas[Program.CurrentRoute.PrecedingTrainTimeDeltas.Length - 1];
				if (OtherFirstStationTime < Program.CurrentRoute.SecondsSinceMidnight)
				{
					Program.CurrentRoute.SecondsSinceMidnight = OtherFirstStationTime;
				}
			}
			// initialize trains
			for (int i = 0; i <  Program.TrainManager.Trains.Count; i++)
			{
				Program.TrainManager.Trains[i].Initialize();
				int s = Program.TrainManager.Trains[i].IsPlayerTrain ? PlayerFirstStationIndex : OtherFirstStationIndex;
				if (s >= 0)
				{
					if (Program.CurrentRoute.Stations[s].OpenLeftDoors)
					{
						for (int j = 0; j < Program.TrainManager.Trains[i].Cars.Length; j++)
						{
							Program.TrainManager.Trains[i].Cars[j].Doors[0].AnticipatedOpen = true;
						}
					}
					if (Program.CurrentRoute.Stations[s].OpenRightDoors)
					{
						for (int j = 0; j < Program.TrainManager.Trains[i].Cars.Length; j++)
						{
							Program.TrainManager.Trains[i].Cars[j].Doors[1].AnticipatedOpen = true;
						}
					}
				}
				if (Program.CurrentRoute.Sections.Length != 0)
				{
					Program.CurrentRoute.Sections[0].Enter(Program.TrainManager.Trains[i]);
				}
				for (int j = 0; j < Program.TrainManager.Trains[i].Cars.Length; j++)
				{
					double length = Program.TrainManager.Trains[i].Cars[0].Length;
					Program.TrainManager.Trains[i].Cars[j].Move(-length);
					Program.TrainManager.Trains[i].Cars[j].Move(length);
				}
			}

			// ReSharper disable once PossibleInvalidCastExceptionInForeachLoop
			foreach (ScriptedTrain Train in Program.TrainManager.TFOs)  //Must not use var, as otherwise the wrong inferred type
			{
				Train.Initialize();

				foreach (var Car in Train.Cars)
				{
					double length = Train.Cars[0].Length;
					Car.Move(-length);
					Car.Move(length);
				}
			}

			// score
			Game.CurrentScore.ArrivalStation = PlayerFirstStationIndex + 1;
			Game.CurrentScore.DepartureStation = PlayerFirstStationIndex;
			Game.CurrentScore.Maximum = 0;
			for (int i = 0; i < Program.CurrentRoute.Stations.Length; i++)
			{
				if (i != PlayerFirstStationIndex & Program.CurrentRoute.Stations[i].PlayerStops())
				{
					if (i == 0 || Program.CurrentRoute.Stations[i - 1].Type != StationType.ChangeEnds && Program.CurrentRoute.Stations[i - 1].Type != StationType.Jump)
					{
						Game.CurrentScore.Maximum += Game.ScoreValueStationArrival;
					}
				}
			}
			if (Game.CurrentScore.Maximum <= 0)
			{
				Game.CurrentScore.Maximum = Game.ScoreValueStationArrival;
			}
			// signals
			if (Program.CurrentRoute.Sections.Length > 0)
			{
				Program.CurrentRoute.UpdateAllSections();
			}
			// move train in position
			for (int i = 0; i < Program.TrainManager.Trains.Count; i++)
			{
				double p;
				if (Program.TrainManager.Trains[i].IsPlayerTrain)
				{
					p = PlayerFirstStationPosition;
				}
				else if (Program.TrainManager.Trains[i].State == TrainState.Bogus)
				{
					p = Program.CurrentRoute.BogusPreTrainInstructions[0].TrackPosition;
					Program.TrainManager.Trains[i].AI = new Game.BogusPretrainAI(Program.TrainManager.Trains[i]);
				}
				else
				{
					p = OtherFirstStationPosition;
				}
				if (TrainManager.PlayerTrain.CurrentDirection == TrackDirection.Reverse)
				{
					/*
					 * Flip the train if running in reverse direction
					 * We also need to add the length of the train so that the driver car is actually positioned on the platform
					 *
					 * Position on routes not specifically designed for reverse running may well be wrong, but that's life
					 *
					 * We should also suppress any sound events triggered by moving the train into the 'new' position
					 */
					SoundsBase.SuppressSoundEvents = true;
					Program.TrainManager.Trains[i].Reverse(true, true);
					p += Program.TrainManager.Trains[i].Length;
					if (Program.TrainManager.Trains[i].IsPlayerTrain)
					{
						// HACK!
						Program.TrainManager.Trains[i].Station = PlayerFirstStationIndex;
					}
				}

				
				for (int j = 0; j < Program.TrainManager.Trains[i].Cars.Length; j++)
				{
					Program.TrainManager.Trains[i].Cars[j].Move(p);
				}
				SoundsBase.SuppressSoundEvents = false;
			}
			// timetable
			if (Program.CurrentRoute.Information.DefaultTimetableDescription.Length == 0)
			{
				Program.CurrentRoute.Information.DefaultTimetableDescription = Game.LogTrainName;
			}

			// initialize camera
			if (Program.Renderer.Camera.CurrentRestriction == CameraRestrictionMode.NotAvailable || Program.Renderer.Camera.CurrentRestriction == CameraRestrictionMode.Restricted3D)
			{
				Program.Renderer.Camera.CurrentMode = CameraViewMode.InteriorLookAhead;
			}
			//Place the initial camera in the driver car
			TrainManager.PlayerTrain.Cars[TrainManager.PlayerTrain.DriverCar].UpdateCamera();
			Program.Renderer.CameraTrackFollower.UpdateAbsolute(-1.0, true, false);
			Program.Renderer.UpdateVisibility(true);
			if (TrainManager.PlayerTrain.CurrentDirection == TrackDirection.Reverse)
			{
				double reverse = 180 / 57.2957795130824;
				Program.Renderer.Camera.SavedExterior = new CameraAlignment(new OpenBveApi.Math.Vector3(2.5, 1.5, 15), 0.3 + reverse, -0.2, 0.0, PlayerFirstStationPosition, 1.0);
				Program.Renderer.Camera.SavedTrack = new CameraAlignment(new OpenBveApi.Math.Vector3(3.0, 2.5, 0.0), 0.3 + reverse, 0.0, 0.0, TrainManager.PlayerTrain.Cars[TrainManager.PlayerTrain.Cars.Length - 1].TrackPosition, 1.0);
			}
			else
			{
				Program.Renderer.Camera.SavedExterior = new CameraAlignment(new OpenBveApi.Math.Vector3(-2.5, 1.5, -15.0), 0.3, -0.2, 0.0, PlayerFirstStationPosition, 1.0);
				Program.Renderer.Camera.SavedTrack = new CameraAlignment(new OpenBveApi.Math.Vector3(-3.0, 2.5, 0.0), 0.3, 0.0, 0.0, TrainManager.PlayerTrain.Cars[0].TrackPosition - 10.0, 1.0);
			}
			Program.Renderer.Camera.SavedExterior.CameraCar = TrainManager.PlayerTrain.DriverCar; // otherwise non-default driver car jumps to Car0 when first switching to exterior

			// signalling sections
			for (int i = 0; i < Program.TrainManager.Trains.Count; i++)
			{
				int s = Program.TrainManager.Trains[i].CurrentSectionIndex;
				if (Program.CurrentRoute.Sections.Length > Program.TrainManager.Trains[i].CurrentSectionIndex)
				{
					Program.CurrentRoute.Sections[s].Enter(Program.TrainManager.Trains[i]);
				}
			}
			if (Program.CurrentRoute.Sections.Length > 0)
			{
				Program.CurrentRoute.UpdateAllSections();
			}
			// fast-forward until start time
			{
				Game.MinimalisticSimulation = true;
				const double w = 0.25;
				double u = Game.StartupTime - Program.CurrentRoute.SecondsSinceMidnight;
				if (u > 0)
				{
					while (true)
					{
						double v = u < w ? u : w; u -= v;
						Program.CurrentRoute.SecondsSinceMidnight += v;
						Program.TrainManager.UpdateTrains(v);
						if (u <= 0.0) break;
						TotalTimeElapsedForSectionUpdate += v;
						if (TotalTimeElapsedForSectionUpdate >= 1.0)
						{
							if (Program.CurrentRoute.Sections.Length > 0)
							{
								Program.CurrentRoute.UpdateAllSections();
							}
							TotalTimeElapsedForSectionUpdate = 0.0;
						}
					}
				}
				Game.MinimalisticSimulation = false;
			}
			// animated objects
			ObjectManager.UpdateAnimatedWorldObjects(0.0, true);
			Program.TrainManager.UpdateTrainObjects(0.0, true);
			//HACK: This function calls a single update on all objects attached to the player's train
			//      but ignores any specified damping so that all needles etc. are in the correct place
			//      for the first frame, rather than spinning wildly to get to the starting point.
			TrainManager.PlayerTrain.UpdateCabObjects();
			// timetable
			if (TrainManager.PlayerTrain.Station >= 0)
			{
				Timetable.UpdateCustomTimetable(Program.CurrentRoute.Stations[TrainManager.PlayerTrain.Station].TimetableDaytimeTexture, Program.CurrentRoute.Stations[TrainManager.PlayerTrain.Station].TimetableNighttimeTexture);
				if (Timetable.CustomObjectsUsed != 0 & Timetable.CustomTimetableAvailable && Interface.CurrentOptions.TimeTableStyle != TimeTableMode.AutoGenerated && Interface.CurrentOptions.TimeTableStyle != TimeTableMode.None)
				{
					Program.Renderer.CurrentTimetable = DisplayedTimetable.Custom;
				}
			}
			//Create AI driver for the player train if specified via the command line
			if (Game.InitialAIDriver)
			{
				TrainManager.PlayerTrain.AI = new Game.SimpleHumanDriverAI(TrainManager.PlayerTrain, double.PositiveInfinity);
				if (TrainManager.PlayerTrain.Plugin != null && TrainManager.PlayerTrain.Plugin.SupportsAI == AISupport.None)
				{
					MessageManager.AddMessage(Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"notification","aiunable"}),MessageDependency.None, GameMode.Expert,
						MessageColor.White, 10, null);
				}
			}
			
			// warnings / errors
			List<LogMessage> logSnapshot = Interface.GetLogSnapshot();
			if (logSnapshot.Count != 0)
			{
				int filesNotFound = 0;
				int errors = 0;
				int warnings = 0;
				for (int i = 0; i < logSnapshot.Count; i++)
				{
					if (logSnapshot[i].FileNotFound)
					{
						filesNotFound++;
					}
					else if (logSnapshot[i].Type == MessageType.Error)
					{
						errors++;
					}
					else if (logSnapshot[i].Type == MessageType.Warning)
					{
						warnings++;
					}
				}
				string NotFound = null;
				string Messages;
				if (filesNotFound != 0)
				{
					NotFound = filesNotFound + " file(s) not found";
					MessageManager.AddMessage(NotFound, MessageDependency.None, GameMode.Expert, MessageColor.Magenta, 10, null);
				}
				if (errors != 0 & warnings != 0)
				{
					Messages = errors + " error(s), " + warnings + " warning(s)";
					
				}
				else if (errors != 0)
				{
					Messages = errors + " error(s)";
				}
				else
				{
					Messages = warnings + " warning(s)";
				}
				MessageManager.AddMessage(Messages, MessageDependency.None, GameMode.Expert, MessageColor.Magenta, 10, null);
				Program.CurrentRoute.Information.FilesNotFound = NotFound;
				Program.CurrentRoute.Information.ErrorsAndWarnings = Messages;
				//Print the plugin error encountered (If any) for 10s
				//This must be done after the simulation has init, as otherwise the timeout doesn't work
				if (TrainManager.PluginError != null)
				{
					MessageManager.AddMessage(TrainManager.PluginError, MessageDependency.None, GameMode.Expert, MessageColor.Red, 5, null);
					MessageManager.AddMessage(Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"errors","plugin_failure2"}), MessageDependency.None, GameMode.Expert, MessageColor.Red, 5, null);
				}
			}
			loadComplete = true;
			RenderRealTimeElapsed = 0.0;
			RenderTimeElapsed = 0.0;
			World.InitializeCameraRestriction();
			Loading.SimulationSetup = true;
			Program.Renderer.CurrentInterface = InterfaceType.Normal;
			TrainManager.PlayerTrain.PreloadTextures();
			if (TrainManager.PlayerTrain.CurrentDirection == TrackDirection.Reverse)
			{
				Program.Renderer.Camera.Alignment.Yaw = 180 / 57.2957795130824;
			}
			switch (Interface.CurrentOptions.InitialViewpoint)
			{
				case 0:
					if (Game.InitialReversedConsist)
					{
						/*
						 * HACK: The cab view has been created using the position of the initial driver car.
						 * Trigger a forced change to ensure that it is now correctly positioned in the consist
						 */
						TrainManager.PlayerTrain.Cars[TrainManager.PlayerTrain.DriverCar].ChangeCarSection(CarSectionType.Interior);
					}
					break;
				case 1:
					//Switch camera to exterior
					MainLoop.SaveCameraSettings();
					Program.Renderer.Camera.CurrentMode = CameraViewMode.Exterior;
					MainLoop.RestoreCameraSettings();
					for (int j = 0; j < TrainManager.PlayerTrain.Cars.Length; j++)
					{
						TrainManager.PlayerTrain.Cars[j].ChangeCarSection(CarSectionType.Exterior);
					}
					Program.Renderer.Camera.AlignmentDirection = new CameraAlignment();
					Program.Renderer.Camera.AlignmentSpeed = new CameraAlignment();
					Program.Renderer.UpdateViewport(ViewportChangeMode.NoChange);
					World.UpdateAbsoluteCamera();
					Program.Renderer.UpdateViewingDistances(Program.CurrentRoute.CurrentBackground.BackgroundImageDistance);
					break;
				case 2:
					//Switch camera to track
					MainLoop.SaveCameraSettings();
					Program.Renderer.Camera.CurrentMode = CameraViewMode.Track;
					MainLoop.RestoreCameraSettings();
					for (int j = 0; j < TrainManager.PlayerTrain.Cars.Length; j++)
					{
						TrainManager.PlayerTrain.Cars[j].ChangeCarSection(CarSectionType.Exterior);
					}

					Program.Renderer.Camera.AlignmentDirection = new CameraAlignment();
					Program.Renderer.Camera.AlignmentSpeed = new CameraAlignment();
					Program.Renderer.UpdateViewport(ViewportChangeMode.NoChange);
					World.UpdateAbsoluteCamera();
					Program.Renderer.UpdateViewingDistances(Program.CurrentRoute.CurrentBackground.BackgroundImageDistance);
					break;
				case 3:
					//Switch camera to flyby
					MainLoop.SaveCameraSettings();
					Program.Renderer.Camera.CurrentMode = CameraViewMode.FlyBy;
					MainLoop.RestoreCameraSettings();
					for (int j = 0; j < TrainManager.PlayerTrain.Cars.Length; j++)
					{
						TrainManager.PlayerTrain.Cars[j].ChangeCarSection(CarSectionType.Exterior);
					}

					Program.Renderer.Camera.AlignmentDirection = new CameraAlignment();
					Program.Renderer.Camera.AlignmentSpeed = new CameraAlignment();
					Program.Renderer.UpdateViewport(ViewportChangeMode.NoChange);
					World.UpdateAbsoluteCamera();
					Program.Renderer.UpdateViewingDistances(Program.CurrentRoute.CurrentBackground.BackgroundImageDistance);
					break;
				case 4:
					//Switch camera to flyby
					MainLoop.SaveCameraSettings();
					Program.Renderer.Camera.CurrentMode = CameraViewMode.FlyByZooming;
					MainLoop.RestoreCameraSettings();
					for (int j = 0; j < TrainManager.PlayerTrain.Cars.Length; j++)
					{
						TrainManager.PlayerTrain.Cars[j].ChangeCarSection(CarSectionType.Exterior);
					}

					Program.Renderer.Camera.AlignmentDirection = new CameraAlignment();
					Program.Renderer.Camera.AlignmentSpeed = new CameraAlignment();
					Program.Renderer.UpdateViewport(ViewportChangeMode.NoChange);
					World.UpdateAbsoluteCamera();
					Program.Renderer.UpdateViewingDistances(Program.CurrentRoute.CurrentBackground.BackgroundImageDistance);
					break;
			}
			
			if (IntPtr.Size == 4)
			{
				using (Process proc = Process.GetCurrentProcess())
				{
					long memoryUsed = proc.PrivateMemorySize64;
					if ((memoryUsed > 900000000 && !Interface.CurrentOptions.LoadInAdvance) || memoryUsed > 1600000000)
					{
						// Either using ~900mb at the first station or 1.5gb + with all textures loaded is likely to cause critical OOM errors with the 32-bit process memory limit
						// Turn on UnloadUnusedTextures to try and mitigate
						Program.FileSystem.AppendToLogFile("Automatically enabling UnloadUnusedTextures due to memory pressure.");
						Interface.CurrentOptions.UnloadUnusedTextures = true;
					}
				}
			}

			simulationSetup = true;
			Program.FileSystem.AppendToLogFile(@"--------------------", false);
			Program.FileSystem.AppendToLogFile(@"Loading complete, starting simulation.");
			Program.FileSystem.AppendToLogFile("Texture stats @load: decodes " + Program.CurrentHost.TextureDecodeCalls + " calls / " + Program.CurrentHost.TextureDecodeMs + " ms | uploads " + LibRender2.Textures.TextureManager.UploadCount + " calls / " + LibRender2.Textures.TextureManager.UploadMs + " ms | GC gen0/1/2: " + GC.CollectionCount(0) + "/" + GC.CollectionCount(1) + "/" + GC.CollectionCount(2));
			setupTickCount = Environment.TickCount;
			Program.FileSystem.AppendToLogFile(@"--------------------", false);
		}

		private bool simulationSetup = false;
		private int setupTickCount;
		private bool textureStatsLogged;

		public void LoadingScreenLoop()
		{
			Program.Renderer.PushMatrix(MatrixMode.Projection);
			Matrix4D.CreateOrthographicOffCenter(0.0f, Program.Renderer.Screen.Width, Program.Renderer.Screen.Height, 0.0f, -1.0f, 1.0f, out Program.Renderer.CurrentProjectionMatrix);
			Program.Renderer.PushMatrix(MatrixMode.Modelview);
			Program.Renderer.CurrentViewMatrix = Matrix4D.Identity;

			while (!Loading.Complete && !Loading.Cancel && !simulationSetup)
			{
				CPreciseTimer.GetElapsedTime();
				// Nested pump (this loop runs inside OnLoad): GLFW poll reentry, same
				// documented pattern as RouteViewer's loading loop.
				window.DoEvents();
				if (window.IsClosing)
				{
					Loading.Cancel = true;
				}
				double routeProgress = 1.0, trainProgress = 0.0;
				for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
				{
					if (Program.CurrentHost.Plugins[i].Route != null && Program.CurrentHost.Plugins[i].Route.IsLoading)
					{
						routeProgress = Program.CurrentHost.Plugins[i].Route.CurrentProgress;
						trainProgress = 0.0;
						break;
					}

					if (Program.CurrentHost.Plugins[i].Train != null && Program.CurrentHost.Plugins[i].Train.IsLoading)
					{
						trainProgress = Program.CurrentHost.Plugins[i].Train.CurrentProgress;
					}
				}
				double trainProgressWeight = 1.0 / Program.TrainManager.Trains.Count;
				double finalTrainProgress;
				if (Program.TrainManager.Trains.Count != 0)
				{
					//Trains are not loaded until after the route
					finalTrainProgress = (Loading.LoadedTrain * trainProgressWeight) + trainProgressWeight * trainProgress;
				}
				else
				{
					finalTrainProgress = 0.0;
				}

				Program.Renderer.Loading.SetLoadingBkg(Program.CurrentRoute.Information.LoadingScreenBackground);
				Program.Renderer.Loading.DrawLoadingScreen(Program.Renderer.Fonts.SmallFont, routeProgress, finalTrainProgress);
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
					Thread.Sleep((int)(wait));
			}
			if(Loading.Cancel)
			{
				window.Close();
				return;
			}
			Program.Renderer.PopMatrix(MatrixMode.Modelview);
			Program.Renderer.PopMatrix(MatrixMode.Projection);
			SetupSimulation();
		}
	}
}












