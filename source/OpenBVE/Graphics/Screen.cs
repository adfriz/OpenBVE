using System;
using LibRender2;
using LibRender2.Viewports;
using OpenBveApi.Hosts;
using Silk.NET.Maths;
using Silk.NET.Windowing;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Runtime;

namespace OpenBve
{
	/// <summary>Silk windowing screen management (Phase 3): window creation via the
	/// version ladder, exclusive fullscreen requested at creation time via
	/// WindowOptions.VideoMode (Silk exposes VideoMode only creation-side and
	/// matching is by resolution — Silk modes carry no bits-per-pixel), runtime
	/// fullscreen toggles are borderless at the current monitor mode.</summary>
	internal static class Screen
	{
		private static bool ForwardCompatibleContext()
		{
			/*
			 * OS-X is a fickle beast
			 * In order to get a functioning GL3 context, we appear to need to be running as 64-bit & explicitly specify the forwards compatible flag
			 */
			return Program.CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4 || Interface.CurrentOptions.ForceForwardsCompatibleContext;
		}

		private static OpenBVEGame CreateGameWindow(int width, int height, bool forwardCompatible, VideoMode? videoMode = null)
		{
			// Vulkan-first window when requested and the probe passes (Phase 5):
			// the window is created for Vulkan (no GL context), and the game renders
			// through VulkanBackend's scene path instead of BaseRenderer GL.
			// Any failure here falls back to the normal GL window below.
			// macOS has no GL compatibility profile and its GL is capped at 4.1 core,
			// so the legacy GL renderer cannot run there: default to Vulkan (MoltenVK).
			bool preferVulkan = LibRender2.Vulkan.VulkanBackend.IsRequested()
				|| Program.CurrentHost.Platform == HostPlatform.AppleOSX;
			if (preferVulkan)
			{
				LibRender2.SilkNet.VulkanProbeResult probe = LibRender2.SilkNet.VulkanProbe.Probe();
				if (probe.Usable)
				{
					try
					{
						OpenBVEGame vulkanHost = OpenBVEGame.CreateVulkan(width, height, videoMode);
						Program.MainWindow = vulkanHost;
						Program.Renderer.SilkWindow = vulkanHost.Window;
						Program.VulkanSceneMode = true;
						Program.FileSystem.AppendToLogFile("[Vulkan] game window created Vulkan-first ("
							+ (Program.CurrentHost.Platform == HostPlatform.AppleOSX ? "macOS default" : "OPENBVE_VULKAN=1") + ", probe usable).");
						return vulkanHost;
					}
					catch (Exception ex)
					{
						Program.FileSystem.AppendToLogFile("[Vulkan] Vulkan-first window creation failed, falling back to GL: " + ex.GetType().Name + ": " + ex.Message);
					}
				}
			}
			OpenBVEGame host = OpenBVEGame.Create(width, height, forwardCompatible, videoMode);
			Program.MainWindow = host;
			Program.Renderer.SilkWindow = host.Window;
			return host;
		}

		/// <summary>Initializes the default values of the screen.</summary>
		internal static void Initialize()
		{
			//Initialize the values used by the renderer
			Program.Renderer.Screen.Width = Interface.CurrentOptions.FullscreenMode ? Interface.CurrentOptions.FullscreenWidth : Interface.CurrentOptions.WindowWidth;
			Program.Renderer.Screen.Height = Interface.CurrentOptions.FullscreenMode ? Interface.CurrentOptions.FullscreenHeight : Interface.CurrentOptions.WindowHeight;
			Program.Renderer.Screen.Fullscreen = Interface.CurrentOptions.FullscreenMode;
			if (Interface.CurrentOptions.FullscreenMode)
			{
				try
				{
					VideoMode mode = new VideoMode(new Vector2D<int>(Interface.CurrentOptions.FullscreenWidth, Interface.CurrentOptions.FullscreenHeight), null);
					CreateGameWindow(Interface.CurrentOptions.FullscreenWidth, Interface.CurrentOptions.FullscreenHeight, ForwardCompatibleContext(), mode);
				}
				catch
				{
					//The requested fullscreen mode could not be created
					Program.ShowMessageBox(
						"The graphics card driver reported that the selected resolution was not supported:" + Environment.NewLine +
						Interface.CurrentOptions.FullscreenWidth + @" x " + Interface.CurrentOptions.FullscreenHeight + " " +
						Interface.CurrentOptions.FullscreenBits + "bit color" + Environment.NewLine +
						"Please check your resolution settings.", PlatformCompat.ProductName);
					Program.RestartArguments = " ";
					return;
				}
			}
			else
			{
				try
				{
					CreateGameWindow(Interface.CurrentOptions.WindowWidth, Interface.CurrentOptions.WindowHeight, ForwardCompatibleContext());
				}
				catch
				{
					//Windowed mode failed to launch
					Program.ShowMessageBox("An error occured whilst trying to launch in windowed mode at resolution:" + Environment.NewLine +
									Interface.CurrentOptions.WindowWidth + @" x " + Interface.CurrentOptions.WindowHeight + @" " +
									Environment.NewLine +
									"Please check your resolution settings.", PlatformCompat.ProductName);
					Program.RestartArguments = " ";
					return;
				}
			}
			if (Program.MainWindow == null)
			{
				//We should never really get an unspecified error here, but it's good manners to handle all cases
				Program.ShowMessageBox("An unspecified error occured whilst attempting to launch the graphics subsystem.",
					PlatformCompat.ProductName);
				Program.RestartArguments = " ";
				return;
			}
			Program.Renderer.SilkWindow.IsVisible = true;

			// Cap the render rate only, leaving the update rate uncapped.
			// Setting the update rate too caused train shaking and dropped input device plugin events (issue #957)
			// FPS Limit is disabled when VSync is ON (monitor refresh rate is used instead)
			Program.MainWindow.Window.UpdatesPerSecond = 0;
			Program.MainWindow.Window.FramesPerSecond = !Interface.CurrentOptions.VerticalSynchronization && Interface.CurrentOptions.FPSLimit > 0 ? Interface.CurrentOptions.FPSLimit : 0;
			Program.MainWindow.Window.VSync = Interface.CurrentOptions.VerticalSynchronization;
		}

		/// <summary>Resizes the OpenGL viewport if the window is resized</summary>
		internal static void WindowResize(int newWidth, int newHeight)
		{
			Program.Renderer.Screen.Width = newWidth;
			Program.Renderer.Screen.Height = newHeight;
			if (Loading.Complete)
			{
				Program.Renderer.UpdateViewport(ViewportChangeMode.NoChange);
				World.InitializeCameraRestriction();
				if (Program.Renderer.OptionBackFaceCulling)
				{
					LibRender2.SilkNet.SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.CullFace);
				}
				else
				{
					LibRender2.SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
				}
			}
			else
			{
				LibRender2.SilkNet.SilkGl.Context?.Viewport(0, 0, (uint)Program.Renderer.Screen.Width, (uint)Program.Renderer.Screen.Height);
				Program.Renderer.PopMatrix(MatrixMode.Modelview);
				Matrix4D.CreateOrthographicOffCenter(0.0f, Program.Renderer.Screen.Width, Program.Renderer.Screen.Height, 0.0f, -1.0f, 1.0f, out Program.Renderer.CurrentProjectionMatrix);
				Program.Renderer.PushMatrix(MatrixMode.Modelview);
				Program.Renderer.CurrentViewMatrix = Matrix4D.Identity;
				Program.Renderer.ResetOpenGlState();
			}
		}

		/// <summary>Changes to or from fullscreen mode. Runtime toggles are borderless at the
		/// current monitor mode (Silk cannot switch video modes on a live window);
		/// exclusive mode is only requested at creation from the saved settings.</summary>
		internal static void ToggleFullscreen()
		{
			Program.Renderer.Screen.Fullscreen = !Program.Renderer.Screen.Fullscreen;

			// begin HACK //
			Program.Renderer.Fog.Enabled = false;
			Program.Renderer.OptionLighting = false;

			if (Program.Renderer.Screen.Fullscreen)
			{
				Program.Renderer.SetWindowState(Silk.NET.Windowing.WindowState.Fullscreen);
				Program.Renderer.Screen.Width = Program.MainWindow.Window.Size.X;
				Program.Renderer.Screen.Height = Program.MainWindow.Window.Size.Y;
			}
			else
			{
				Program.Renderer.SetWindowState(Silk.NET.Windowing.WindowState.Normal);
				Program.Renderer.SetWindowSize(Interface.CurrentOptions.WindowWidth, Interface.CurrentOptions.WindowHeight);
			}
			Program.Renderer.Lighting.Initialize();
			Program.Renderer.UpdateViewport(ViewportChangeMode.NoChange);
			Program.Renderer.MotionBlur.Initialize(Interface.CurrentOptions.MotionBlur);
			lock (BaseRenderer.GdiPlusLock)
			{
				Timetable.CreateTimetable();
			}
			Timetable.UpdateCustomTimetable(null, null);

			World.InitializeCameraRestriction();
			if (Program.Renderer.OptionBackFaceCulling)
			{
				LibRender2.SilkNet.SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.CullFace);
			}
			else
			{
				LibRender2.SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
			}
			// end HACK //

			//Reset the camera when switching between fullscreen and windowed mode
			//Otherwise, if the aspect ratio changes distortion will occur until the view is changed or the camera reset
			if (Program.Renderer.Camera.CurrentMode == CameraViewMode.Interior | Program.Renderer.Camera.CurrentMode == CameraViewMode.InteriorLookAhead)
			{
				Program.Renderer.Camera.Alignment.Position = OpenBveApi.Math.Vector3.Zero;
			}
			Program.Renderer.Camera.Alignment.Yaw = 0.0;
			Program.Renderer.Camera.Alignment.Pitch = 0.0;
			Program.Renderer.Camera.Alignment.Roll = 0.0;
		}
	}
}


