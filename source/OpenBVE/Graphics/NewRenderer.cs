using LibRender2;
using LibRender2.MotionBlurs;
using LibRender2.Objects;
using LibRender2.Overlays;
using LibRender2.Screens;
using LibRender2.Shaders;
using LibRender2.Viewports;
using OpenBve.Graphics.Renderers;
using OpenBveApi;
using OpenBveApi.Colors;
using OpenBveApi.FileSystem;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Math;
using OpenBveApi.Objects;
using OpenBveApi.Routes;
using OpenBveApi.Textures;

using System;
using System.Collections.Generic;
using System.Linq;
using TrainManager.Trains;
using Vector3 = OpenBveApi.Math.Vector3;

namespace OpenBve.Graphics
{
	internal class NewRenderer : BaseRenderer
	{
		internal bool OptionClock = false;
		internal GradientDisplayMode OptionGradient = GradientDisplayMode.None;
		internal SpeedDisplayMode OptionSpeed = SpeedDisplayMode.None;
		internal DistanceToNextStationDisplayMode OptionDistanceToNextStation = DistanceToNextStationDisplayMode.None;
		internal bool OptionFrameRates = false;
		internal bool OptionBrakeSystems = false;
		internal bool DebugTouchMode = false;

		internal Shader pickingShader;
		private Events events;
		private Overlays overlays;
		internal Touch Touch;

		public override void Initialize()
		{
			base.Initialize();
			if (pickingShader == null)
			{
				pickingShader = new Shader(this, "default", "picking", true);
			}

			pickingShader.Activate();
			pickingShader.Deactivate();

            events = new Events(this);
			overlays = new Overlays(this);
			Touch = new Touch(this);
			ObjectsSortedByStart = new int[] { };
			ObjectsSortedByEnd = new int[] { };
			
			
			Program.FileSystem.AppendToLogFile("Renderer initialised successfully.");
		}
		
		protected override void UpdateViewport(int width, int height)
		{
			Screen.Width = width;
			Screen.Height = height;
			UpdateGlViewport();

			Screen.AspectRatio = Screen.Width / (double)Screen.Height;
			Camera.HorizontalViewingAngle = 2.0 * Math.Atan(Math.Tan(0.5 * Camera.VerticalViewingAngle) * Screen.AspectRatio);

			switch (CurrentViewportMode)
			{
				case ViewportMode.Scenery:
					double cd = Program.CurrentRoute.CurrentBackground is BackgroundObject b ? Math.Max(Program.CurrentRoute.CurrentBackground.BackgroundImageDistance, b.ClipDistance) : Program.CurrentRoute.CurrentBackground.BackgroundImageDistance;
					double nearClipScenery = Math.Max(0.01, Interface.CurrentOptions.NearClipScenery);
					CurrentProjectionMatrix = Matrix4D.CreatePerspectiveFieldOfView(Camera.VerticalViewingAngle, Screen.AspectRatio, nearClipScenery, cd);
					break;
				case ViewportMode.Cab:
					double nearClipCab = Math.Max(0.01, Interface.CurrentOptions.NearClipCab);
					CurrentProjectionMatrix = Matrix4D.CreatePerspectiveFieldOfView(Camera.VerticalViewingAngle, Screen.AspectRatio, nearClipCab, 50.0);
					break;
			}

			Touch?.UpdateViewport();
		}

		/// <summary>CPU-side scene state shared by the GL path (RenderScene) and the
		/// Vulkan path: view matrix + transformed light/moon positions, scenery
		/// viewport/projection, route fog interpolation by track position, and the
		/// renderer Fog fields. No GL calls are made here (Fog.Set() stays with the
		/// GL caller), so this is safe on a Vulkan-first window with no GL context,
		/// provided a route is loaded.</summary>
		internal void PrepareSceneState()
		{
			// set up camera and lighting early for shadows
			CurrentViewMatrix = Matrix4D.LookAt(Vector3.Zero, new Vector3(Camera.AbsoluteDirection.X, Camera.AbsoluteDirection.Y, -Camera.AbsoluteDirection.Z), new Vector3(Camera.AbsoluteUp.X, Camera.AbsoluteUp.Y, -Camera.AbsoluteUp.Z));
			TransformedLightPosition = new Vector3(Lighting.OptionLightPosition.X, Lighting.OptionLightPosition.Y, -Lighting.OptionLightPosition.Z);
			TransformedLightPosition.Transform(CurrentViewMatrix);
			Vector3 moonWorld = Lighting.MoonDirection;
			TransformedMoonPosition = new Vector3(moonWorld.X, moonWorld.Y, -moonWorld.Z);
			TransformedMoonPosition.Transform(CurrentViewMatrix);

			UpdateViewport(ViewportChangeMode.ChangeToScenery);

			// fog interpolation by track position
			double fd = Program.CurrentRoute.NextFog.TrackPosition - Program.CurrentRoute.PreviousFog.TrackPosition;

			if (fd != 0.0)
			{
				float fr = (float)((CameraTrackFollower.TrackPosition - Program.CurrentRoute.PreviousFog.TrackPosition) / fd);
				float frc = 1.0f - fr;
				Program.CurrentRoute.CurrentFog.Start = Program.CurrentRoute.PreviousFog.Start * frc + Program.CurrentRoute.NextFog.Start * fr;
				Program.CurrentRoute.CurrentFog.End = Program.CurrentRoute.PreviousFog.End * frc + Program.CurrentRoute.NextFog.End * fr;
				Program.CurrentRoute.CurrentFog.Color.R = (byte)(Program.CurrentRoute.PreviousFog.Color.R * frc + Program.CurrentRoute.NextFog.Color.R * fr);
				Program.CurrentRoute.CurrentFog.Color.G = (byte)(Program.CurrentRoute.PreviousFog.Color.G * frc + Program.CurrentRoute.NextFog.Color.G * fr);
				Program.CurrentRoute.CurrentFog.Color.B = (byte)(Program.CurrentRoute.PreviousFog.Color.B * frc + Program.CurrentRoute.NextFog.Color.B * fr);
				if (!Program.CurrentRoute.CurrentFog.IsLinear)
				{
					Program.CurrentRoute.CurrentFog.Density = Program.CurrentRoute.PreviousFog.Density * frc + Program.CurrentRoute.NextFog.Density * fr;
				}
			}
			else
			{
				Program.CurrentRoute.CurrentFog = Program.CurrentRoute.PreviousFog;
			}

			// renderer fog fields (GL uploads via Fog.Set(); Vulkan reads fields directly)
			float aa = Program.CurrentRoute.CurrentFog.Start;
			float bb = Program.CurrentRoute.CurrentFog.End;

			if (aa < bb & aa < Program.CurrentRoute.CurrentBackground.BackgroundImageDistance)
			{
				Fog.Enabled = true;
				Fog.Start = aa;
				Fog.End = bb;
				Fog.Color = Program.CurrentRoute.CurrentFog.Color;
				Fog.Density = Program.CurrentRoute.CurrentFog.Density;
				Fog.IsLinear = Program.CurrentRoute.CurrentFog.IsLinear;
			}
			else
			{
				Fog.Enabled = false;
			}
		}

		internal void RenderScene(double TimeElapsed, double RealTimeElapsed)
		{
			ReleaseResources();
			// initialize
			ResetOpenGlState();

			// With the upscaler active, the world is rendered into the
			// low-resolution scene framebuffer; the HUD is drawn at native
			// resolution after the upscale pass in EndScene()
			if (Upscaler.Active)
			{
				Upscaler.BeginScene();
			}

			if (OptionWireFrame)
			{
				if (Program.CurrentRoute.CurrentFog.Start < Program.CurrentRoute.CurrentFog.End)
				{
					const float fogDistance = 600.0f;
					float n = (fogDistance - Program.CurrentRoute.CurrentFog.Start) / (Program.CurrentRoute.CurrentFog.End - Program.CurrentRoute.CurrentFog.Start);
					float cr = n * inv255 * Program.CurrentRoute.CurrentFog.Color.R;
					float cg = n * inv255 * Program.CurrentRoute.CurrentFog.Color.G;
					float cb = n * inv255 * Program.CurrentRoute.CurrentFog.Color.B;
					LibRender2.SilkNet.SilkGl.Context?.ClearColor(cr, cg, cb, 1.0f);
				}
				else
				{
					LibRender2.SilkNet.SilkGl.Context?.ClearColor(0.0f, 0.0f, 0.0f, 1.0f);
				}
			}
			else
			{
				LibRender2.SilkNet.SilkGl.Context?.ClearColor(Interface.CurrentOptions.ClearColor.R * inv255, Interface.CurrentOptions.ClearColor.G * inv255, Interface.CurrentOptions.ClearColor.B * inv255, 1.0f);
			}

			LibRender2.SilkNet.SilkGl.Context?.Clear(Silk.NET.OpenGL.ClearBufferMask.ColorBufferBit | Silk.NET.OpenGL.ClearBufferMask.DepthBufferBit);

			// set up camera and lighting early for shadows (shared with the Vulkan path)
			PrepareSceneState();
			// NB: Fog.Set() must wait until DefaultShader is activated below
			// (it dereferences CurrentShader); see the call after the background pass.

			PerformCSMShadowPass();

			// The shadow pass resets the framebuffer binding to the default;
			// restore the low-resolution scene target when the upscaler is active
			RebindSceneTarget();

            if (Lighting.ShouldInitialize)
			{
				Lighting.Initialize();
				Lighting.ShouldInitialize = false;
			}
			
			Lighting.OptionLightingResultingAmount = (Lighting.AmbientColor.R + Lighting.AmbientColor.G + Lighting.AmbientColor.B) / 480.0f;

			if (Lighting.OptionLightingResultingAmount > 1.0f)
			{
				Lighting.OptionLightingResultingAmount = 1.0f;
			}
			// fog interpolation + renderer fog fields: done in PrepareSceneState above

			DefaultShader.Activate();
			BindCSMToDefaultShader();

            // render background
            // n.b. must disable shadows
            LibRender2.SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
			DefaultShader.SetShadowEnabled(false);
			Program.CurrentRoute.UpdateBackground(TimeElapsed, Program.Renderer.CurrentInterface != InterfaceType.Normal);
			DefaultShader.SetShadowEnabled(ShadowsEnabled);
			Fog.Set();

            // world layer
            // opaque face
            //Setup the shader for rendering the scene
            if (OptionLighting)
            {
	            DefaultShader.SetIsLight(true);
	            DefaultShader.SetLightPosition(TransformedLightPosition);
	            DefaultShader.SetMoonLight(TransformedMoonPosition, Lighting.MoonDiffuseColor);
	            DefaultShader.SetLightAmbient(Lighting.AmbientColor);
	            DefaultShader.SetLightDiffuse(Lighting.DiffuseColor);
	            DefaultShader.SetLightSpecular(Lighting.OptionSpecularColor);
	            DefaultShader.SetLightModel(Lighting.LightModel);
            }
            Fog.Set();
            DefaultShader.SetTexture(0);
            DefaultShader.SetCurrentProjectionMatrix(CurrentProjectionMatrix);

            ResetOpenGlState();
			List<FaceState> opaqueFaces, alphaFaces, overlayOpaqueFaces, overlayAlphaFaces;
			lock (VisibleObjects.LockObject)
			{
				opaqueFaces = VisibleObjects.OpaqueFaces.ToList();
				alphaFaces = VisibleObjects.GetSortedPolygons();
				overlayOpaqueFaces = VisibleObjects.OverlayOpaqueFaces.ToList();
				overlayAlphaFaces = VisibleObjects.GetSortedPolygons(true);
			}

			bool alphaToCoverage = BeginAlphaToCoverage();
			OpaqueDrawCalls = 0;
			AlphaDrawCalls = 0;
			RenderOpaqueFaces(opaqueFaces);
			EndAlphaToCoverage(alphaToCoverage);

			// alpha face
			ResetOpenGlState();

			if (Interface.CurrentOptions.TransparencyMode == TransparencyMode.Performance)
			{
				SetBlendFunc();
				SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Greater, 0.0f);
				LibRender2.SilkNet.SilkGl.Context?.DepthMask(false);

				RenderAlphaFaces(alphaFaces);
			}
			else
			{
				UnsetBlendFunc();
				SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Equal, 1.0f);
				LibRender2.SilkNet.SilkGl.Context?.DepthMask(true);

				RenderAlphaFaces(alphaFaces, true);

				SetBlendFunc();
				SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Less, 1.0f);
				LibRender2.SilkNet.SilkGl.Context?.DepthMask(false);

				RenderAlphaFaces(alphaFaces, qualityBlendPass: true);
			}

			// motion blur
			ResetOpenGlState();
			SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Greater, 0.0f);
			LibRender2.SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
			LibRender2.SilkNet.SilkGl.Context?.DepthMask(false);
			OptionLighting = false;

			if (Interface.CurrentOptions.MotionBlur != MotionBlurMode.None)
			{
				DefaultShader.Deactivate();
                MotionBlur.RenderFullscreen(Interface.CurrentOptions.MotionBlur, FrameRate, Math.Abs(Camera.CurrentSpeed));
			}

			// particle sources
			SetBlendFunc();
			SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Greater, 0.0f);
			if(CurrentInterface != InterfaceType.GLMainMenu)
			{
				foreach (TrainBase train in Program.TrainManager.Trains)
				{
					train.UpdateParticleSources(TimeElapsed);
				}

				// ReSharper disable once PossibleInvalidCastExceptionInForeachLoop
				foreach (ScriptedTrain scriptedTrain in Program.TrainManager.TFOs)
				{
					scriptedTrain.UpdateParticleSources(TimeElapsed);
				}
				
			}

			if (Interface.CurrentOptions.ShowEvents)
			{
				if (Math.Abs(CameraTrackFollower.TrackPosition - events.LastTrackPosition) > 50)
				{
					events.LastTrackPosition = CameraTrackFollower.TrackPosition;
					CubesToDraw.Clear();
					for (int i = 0; i < Program.CurrentRoute.Tracks.Count; i++)
					{
						int railIndex = Program.CurrentRoute.Tracks.ElementAt(i).Key;
						events.FindEvents(railIndex);
					}
				}

				foreach (KeyValuePair<Texture, HashSet<Vector3>> cubes in CubesToDraw)
				{
					if (cubes.Value.Count == 0)
					{
						continue;
					}

					Vector3[] positions = new Vector3[cubes.Value.Count];
					cubes.Value.CopyTo(positions);
					DrawMarkerCubes(positions, Camera.AbsoluteDirection, Camera.AbsoluteUp, Camera.AbsoluteSide, 0.2, Camera.AbsolutePosition, cubes.Key);
				}
			}

			// overlay (cab / interior) layer
			Fog.Enabled = false;
			UpdateViewport(ViewportChangeMode.ChangeToCab);

			/*
			 * We must reset the shader between overlay and world layers for correct lighting results.
			 * Additionally, the viewport change updates the projection matrix
			 */
			DefaultShader.Activate();
			ResetShader(DefaultShader);
			DefaultShader.SetCurrentProjectionMatrix(CurrentProjectionMatrix);

            CurrentViewMatrix = Matrix4D.LookAt(Vector3.Zero, new Vector3(Camera.AbsoluteDirection.X, Camera.AbsoluteDirection.Y, -Camera.AbsoluteDirection.Z), new Vector3(Camera.AbsoluteUp.X, Camera.AbsoluteUp.Y, -Camera.AbsoluteUp.Z));
			
			if (Camera.CurrentRestriction == CameraRestrictionMode.NotAvailable || Camera.CurrentRestriction == CameraRestrictionMode.Restricted3D)
			{
				ResetOpenGlState(); // TODO: inserted
				LibRender2.SilkNet.SilkGl.Context?.Clear(Silk.NET.OpenGL.ClearBufferMask.DepthBufferBit);
				OptionLighting = true;
				Color24 prevOptionAmbientColor = Lighting.OptionAmbientColor;
				Color24 prevOptionDiffuseColor = Lighting.OptionDiffuseColor;
				Lighting.OptionAmbientColor = Color24.LightGrey;
				Lighting.OptionDiffuseColor = Color24.LightGrey;

				DefaultShader.SetIsLight(true);
				TransformedLightPosition = new Vector3(Lighting.OptionLightPosition.X, Lighting.OptionLightPosition.Y, -Lighting.OptionLightPosition.Z);
				DefaultShader.SetLightPosition(TransformedLightPosition);
				DefaultShader.SetMoonLight(Vector3.Zero, Color24.Black);
				DefaultShader.SetLightAmbient(Lighting.OptionAmbientColor);
				DefaultShader.SetLightDiffuse(Lighting.OptionDiffuseColor);
				DefaultShader.SetLightSpecular(Lighting.OptionSpecularColor);
				DefaultShader.SetLightModel(Lighting.LightModel);

                // overlay opaque face
                bool overlayAlphaToCoverage = BeginAlphaToCoverage();
                RenderOpaqueFaces(overlayOpaqueFaces);
                EndAlphaToCoverage(overlayAlphaToCoverage);

				// overlay alpha face
				ResetOpenGlState();
				if (Interface.CurrentOptions.TransparencyMode == TransparencyMode.Performance)
				{
					SetBlendFunc();
					SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Greater, 0.0f);
					LibRender2.SilkNet.SilkGl.Context?.DepthMask(false);

					RenderAlphaFaces(overlayAlphaFaces);
				}
				else
				{
					UnsetBlendFunc();
					SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Equal, 1.0f);
					LibRender2.SilkNet.SilkGl.Context?.DepthMask(true);

					RenderAlphaFaces(overlayAlphaFaces, true);

					SetBlendFunc();
					SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Less, 1.0f);
					LibRender2.SilkNet.SilkGl.Context?.DepthMask(false);

					RenderAlphaFaces(overlayAlphaFaces, qualityBlendPass: true);
				}

				Lighting.OptionAmbientColor = prevOptionAmbientColor;
				Lighting.OptionDiffuseColor = prevOptionDiffuseColor;
				Lighting.Initialize();
			}
			else
			{
				/*
                 * Render 2D Cab
                 * This is actually an animated object generated on the fly and held in memory
                 */
				ResetOpenGlState();
				OptionLighting = false;
				DefaultShader.SetIsLight(false);

                SetBlendFunc();
				UnsetAlphaFunc();
				LibRender2.SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
				LibRender2.SilkNet.SilkGl.Context?.DepthMask(false);
				RenderAlphaFaces(overlayAlphaFaces);
			}
			// render touch
			OptionLighting = false;
			Touch.RenderScene();

			// Upscale the low-resolution scene to the window and restore the
			// native viewport. HUD, overlays and menus render at native res.
			if (Upscaler.Active)
			{
				Upscaler.EndScene();
			}

			// Present the composed scene before the HUD/menu. Post-processing must never
			// distort the interface, including effects that cover the whole screen.
			EndFrame();
			// Capture the presented scene before the HUD/menu so frosted panels have a backdrop.
			LibRender2.Primitives.GLBackdropBlur.Capture(this);

			// render overlays
			ResetOpenGlState();
			UnsetAlphaFunc();
			SetBlendFunc(Silk.NET.OpenGL.BlendingFactor.SrcAlpha, Silk.NET.OpenGL.BlendingFactor.OneMinusSrcAlpha); //FIXME: Remove when text switches between two renderer types
			LibRender2.SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
			overlays.Render(RealTimeElapsed);
			if (CurrentInterface == InterfaceType.Menu || CurrentInterface == InterfaceType.GLMainMenu || Game.Menu.IsSidebarMode)
			{
				Game.Menu.Draw(TimeElapsed);
			}
			else if (CurrentInterface == InterfaceType.SwitchChangeMap)
			{
				Game.SwitchChangeDialog.Draw();
			}
			OptionLighting = true;
		}

		public NewRenderer(HostInterface currentHost, BaseOptions CurrentOptions, FileSystem fileSystem) : base(currentHost, CurrentOptions, fileSystem)
		{
		}
	}
}




