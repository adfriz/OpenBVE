using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using LibRender2;
using LibRender2.Objects;
using LibRender2.Screens;
using OpenBveApi;
using OpenBveApi.Colors;
using OpenBveApi.FileSystem;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Objects;
using OpenBveApi.Routes;
using OpenBveApi.Runtime;
using OpenBveApi.Textures;
using RouteManager2.Events;
using RouteManager2.Stations;
using RouteManager2.Tracks;
using Vector2 = OpenBveApi.Math.Vector2;
using Vector3 = OpenBveApi.Math.Vector3;

namespace RouteViewer
{
	internal sealed class NewRenderer : BaseRenderer
	{
		// stats
		internal bool RenderStatsOverlay = true;
		internal double FrameTimeMs;

		// options
		internal bool OptionInterface = true;
		internal bool OptionEvents = false;
		/// <summary>The largest viewing distance the event markers are ever drawn at, in metres</summary>
		private const double MaximumEventMarkerDistance = 1000.0;
		internal bool OptionPaths = false;

		// Per-frame HUD state: reusable buffers instead of allocating every frame.
		private readonly List<FaceState> opaqueFaceSnapshot = new List<FaceState>();
		private int cachedStationIndex = -1;
		private string cachedStationText;
		private RouteManager2.CurrentRoute cachedStationRoute;
		private string cachedRendererLine;

		// Key layout tables are static: the HUD draws them every frame, they never change.
		private static readonly string[][] KeysMenuMac = { new[] { "esc" } };
		private static readonly string[][] KeysOpenRoute = { new[] { "F7" }, new[] { "F8" } };
		private static readonly string[][] KeysReloadMac = { new[] { "F5" }, new[] { "esc" } };
		private static readonly string[][] KeysReload = { new[] { "F5" }, new[] { "F7" }, new[] { "F8" } };
		private static readonly string[][] KeysToggles = { new[] { "F" }, new[] { "N" }, new[] { "E" }, new[] { "M" }, new[] { "I" } };
		private static readonly string[][] KeysPaths = { new[] { "P" } };
		private static readonly string[][] KeysStatistics = { new[] { "F10" } };
		private static readonly string[][] KeysMove = { new[] { null, "W", null }, new[] { "A", "S", "D" } };
		private static readonly string[][] KeysArrows = { new[] { null, "↑", null }, new[] { "←", "↓", "→" } };
		private static readonly string[][] KeysPage = { new[] { "PgUp" }, new[] { "PgDn" } };
		private static readonly string[][] KeysNumpad = { new[] { null, "/", "*" }, new[] { "7", "8", "9" }, new[] { "4", "5", "6" }, new[] { "1", "2", "3" }, new[] { null, "0", "." } };
		private static readonly string[][] KeysErrors = { new[] { "F9" } };
		private static readonly string[][] KeysStatsHeader = { new[] { "Renderer Statistics" } };

		// textures
		private Texture BrightnessChangeTexture;
		private Texture BackgroundChangeTexture;
		private Texture StationStartTexture;
		private Texture StationEndTexture;
		private Texture LimitTexture;
		private Texture SectionTexture;
		private Texture TransponderTexture;
		private Texture SoundTexture;
		private Texture BufferTexture;
		private Texture StopTexture;
		private Texture PointSoundTexture;
		private Texture RunSoundTexture;
		private Texture LightingEventTexture;
		private Texture WeatherEventTexture;

		public override void Initialize()
		{
			base.Initialize();

			// The compositor registers its passes in base.Initialize(), so restore the
			// saved order and switch state now, before the F8 dialog reads the chain.
			Interface.CurrentOptions.ApplyPostProcessingToCompositor();

			string Folder = Path.CombineDirectory(Program.FileSystem.GetDataFolder(), "RouteViewer");
			TextureManager.RegisterTexture(Path.CombineFile(Folder, "background.png"), out BackgroundChangeTexture);
			TextureManager.RegisterTexture(Path.CombineFile(Folder, "brightness.png"), out BrightnessChangeTexture);
			TextureManager.RegisterTexture(Path.CombineFile(Folder, "transponder.png"), out TransponderTexture);
			TextureManager.RegisterTexture(Path.CombineFile(Folder, "section.png"), out SectionTexture);
			TextureManager.RegisterTexture(Path.CombineFile(Folder, "limit.png"), out LimitTexture);
			TextureManager.RegisterTexture(Path.CombineFile(Folder, "station_start.png"), out StationStartTexture);
			TextureManager.RegisterTexture(Path.CombineFile(Folder, "station_end.png"), out StationEndTexture);
			TextureManager.RegisterTexture(Path.CombineFile(Folder, "stop.png"), out StopTexture);
			TextureManager.RegisterTexture(Path.CombineFile(Folder, "buffer.png"), out BufferTexture);
			TextureManager.RegisterTexture(Path.CombineFile(Folder, "sound.png"), out SoundTexture);
			TextureManager.RegisterTexture(Path.CombineFile(Folder, "switchsound.png"), out PointSoundTexture);
			TextureManager.RegisterTexture(Path.CombineFile(Folder, "runsound.png"), out RunSoundTexture);
			TextureManager.RegisterTexture(Path.CombineFile(Folder, "lighting.png"), out LightingEventTexture);
			TextureManager.RegisterTexture(Path.CombineFile(Folder, "weather.png"), out WeatherEventTexture);
		}

		// render scene
		internal void RenderScene(double timeElapsed)
		{
			lastObjectState = null;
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

			// set up camera and lighting
			CurrentViewMatrix = Matrix4D.LookAt(Vector3.Zero, new Vector3(Camera.AbsoluteDirection.X, Camera.AbsoluteDirection.Y, -Camera.AbsoluteDirection.Z), new Vector3(Camera.AbsoluteUp.X, Camera.AbsoluteUp.Y, -Camera.AbsoluteUp.Z));
			if (Lighting.ShouldInitialize)
			{
				Lighting.Initialize();
				Lighting.ShouldInitialize = false;
			}
			TransformedLightPosition = new Vector3(Lighting.OptionLightPosition.X, Lighting.OptionLightPosition.Y, -Lighting.OptionLightPosition.Z);
			TransformedLightPosition.Transform(CurrentViewMatrix);
			Vector3 moonWorld = Lighting.MoonDirection;
			TransformedMoonPosition = new Vector3(moonWorld.X, moonWorld.Y, -moonWorld.Z);
			TransformedMoonPosition.Transform(CurrentViewMatrix);
			

			Lighting.OptionLightingResultingAmount = (Lighting.AmbientColor.R + Lighting.AmbientColor.G + Lighting.AmbientColor.B) / 480.0f;

			if (Lighting.OptionLightingResultingAmount > 1.0f)
			{
				Lighting.OptionLightingResultingAmount = 1.0f;
			}
			// fog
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

			PerformCSMShadowPass();

			// The shadow pass resets the framebuffer binding to the default;
			// restore the low-resolution scene target when the upscaler is active
			RebindSceneTarget();
			DefaultShader.Activate();
			BindCSMToDefaultShader();

            // render background
            LibRender2.SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
			DefaultShader.SetShadowEnabled(false);
			Program.CurrentRoute.UpdateBackground(timeElapsed, false);
			DefaultShader.SetShadowEnabled(ShadowsEnabled);

			// fog
			
			if (Program.CurrentRoute.CurrentFog.Start < Program.CurrentRoute.CurrentFog.End && Program.CurrentRoute.CurrentFog.Start < Program.CurrentRoute.CurrentBackground.BackgroundImageDistance)
			{
				Fog.Enabled = true;
				Fog.Start = Program.CurrentRoute.CurrentFog.Start;
				Fog.End = Program.CurrentRoute.CurrentFog.End;
				Fog.Color = Program.CurrentRoute.CurrentFog.Color;
				Fog.Density = Program.CurrentRoute.CurrentFog.Density;
				Fog.IsLinear = Program.CurrentRoute.CurrentFog.IsLinear;
				Fog.Set();
			}
			else
			{
				Fog.Enabled = false;
			}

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
            IList<FaceState> opaqueFaces;
            List<FaceState> alphaFaces;
            lock (VisibleObjects.LockObject)
            {
                opaqueFaces = VisibleObjects.GetOpaqueFacesSnapshot(opaqueFaceSnapshot);
                alphaFaces = VisibleObjects.GetSortedPolygons();
            }
            
			bool alphaToCoverage = BeginAlphaToCoverage();
			OpaqueDrawCalls = 0;
			RenderOpaqueFaces(opaqueFaces);
			EndAlphaToCoverage(alphaToCoverage);

			// alpha face
			ResetOpenGlState();
			AlphaDrawCalls = 0;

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

			if (OptionPaths)
			{
				DefaultShader.Deactivate();
				ResetOpenGlState();
				RenderRailPaths(Program.CurrentRoute.Tracks.Keys);
			}

			if (OptionEvents)
			{
				try
				{
					if (Math.Abs(CameraTrackFollower.TrackPosition - lastTrackPosition) > 50)
					{
						lastTrackPosition = CameraTrackFollower.TrackPosition;
						CubesToDraw.Clear();
						markerGrid.Clear();
						for (int i = 0; i < Program.CurrentRoute.Tracks.Count; i++)
						{
							int railIndex = Program.CurrentRoute.Tracks.ElementAt(i).Key;
							FindEvents(railIndex);
						}
						// Cache the markers grouped by texture, so that drawing them costs one
						// instanced call per texture instead of one call (and one full shader
						// reset) per marker
						markerBatches.Clear();
						foreach (KeyValuePair<Texture, HashSet<Vector3>> cubes in CubesToDraw)
						{
							if (cubes.Value.Count == 0)
							{
								continue;
							}

							Vector3[] positions = new Vector3[cubes.Value.Count];
							cubes.Value.CopyTo(positions);
							markerBatches.Add(new KeyValuePair<Texture, Vector3[]>(cubes.Key, positions));
						}
					}

					for (int i = 0; i < markerBatches.Count; i++)
					{
						DrawMarkerCubes(markerBatches[i].Value, Camera.AbsoluteDirection, Camera.AbsoluteUp, Camera.AbsoluteSide, 0.2, Camera.AbsolutePosition, markerBatches[i].Key);
					}
				}
				catch (Exception ex)
				{
					// Never allow the debug markers to take the renderer down: report
					// what happened, switch them off and carry on rendering
					OptionEvents = false;
					Interface.AddMessage(MessageType.Error, false, "Event markers have been disabled after an error: " + ex.Message);
				}
			}
		}

		/// <summary>
		/// Draws the HUD, statistics and menu. Called by the frame loop AFTER the compositor has
		/// presented the post-processed scene, so post-processing never affects the interface.
		/// </summary>
		internal void RenderOverlayUI(double timeElapsed)
		{
			// Upscale the low-resolution scene to the window and restore the native viewport
			// before drawing the HUD.
			if (Upscaler.Active)
			{
				Upscaler.EndScene();
			}

			DefaultShader.Deactivate();

			ResetOpenGlState();
			OptionLighting = false;
			Fog.Enabled = false;
			UnsetAlphaFunc();
			LibRender2.SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
			// Overlays use this as the ambient blend state, which they restore after drawing
			SetBlendFunc(Silk.NET.OpenGL.BlendingFactor.SrcAlpha, Silk.NET.OpenGL.BlendingFactor.OneMinusSrcAlpha);
			RenderOverlays(timeElapsed);
			OptionLighting = true;
		}

		private double lastTrackPosition;
		/// <summary>The event markers to draw, grouped by texture and cached when the markers are rebuilt</summary>
		private readonly List<KeyValuePair<Texture, Vector3[]>> markerBatches = new List<KeyValuePair<Texture, Vector3[]>>();
		/// <summary>The grid size, in metres, onto which markers of the same texture are collapsed</summary>
		/// <remarks>Map events are repeated on every automatically interpolated block (and often on every
		/// track), so without this the viewer would draw tens of thousands of cubes on top of each other.</remarks>
		private const double MarkerGridSize = 5.0;
		/// <summary>The grid cells already claimed by each marker texture in the current rebuild</summary>
		private readonly Dictionary<Texture, HashSet<long>> markerGrid = new Dictionary<Texture, HashSet<long>>();

		/// <summary>Gets the distance in metres in front of the camera that event markers are drawn at</summary>
		/// <remarks>The markers do not follow a long main draw distance: on a route viewed at several kilometres the
		/// overlay would otherwise have to build and draw tens of thousands of cubes. A shorter draw distance is
		/// simply followed, otherwise the markers stop at MaximumEventMarkerDistance.</remarks>
		private double EventMarkerDistance => System.Math.Min(Camera.ForwardViewingDistance + Camera.ExtraViewingDistance, MaximumEventMarkerDistance);

		/// <summary>Finds visible events on a rail index</summary>
		/// <param name="railIndex">The rail index</param>
		internal void FindEvents(int railIndex)
		{
			if (Program.CurrentRoute.Tracks[railIndex].Elements == null)
			{
				return;
			}

			LibRender2.SilkNet.SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.CullFace);
			LibRender2.SilkNet.SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.DepthTest);
			LibRender2.SilkNet.SilkGl.Context?.DepthMask(true);
			OptionLighting = false;

			double markerDistance = EventMarkerDistance;
			double da = -System.Math.Min(Camera.BackwardViewingDistance + Camera.ExtraViewingDistance, markerDistance);
			double db = markerDistance;
			bool[] sta = new bool[Program.CurrentRoute.Stations.Length];
			// A single follower is reused for every marker: creating a fresh one per event forces
			// UpdateAbsolute to walk the track from the start of the route every single time, which
			// makes the rebuild take tens of seconds on a long route
			TrackFollower markerFollower = new TrackFollower(Program.CurrentHost)
			{
				TriggerType = EventTriggerType.None,
				TrackIndex = railIndex
			};

			// events
			for (int i = 0; i < Program.CurrentRoute.Tracks[railIndex].Elements.Length; i++)
			{
				double p = Program.CurrentRoute.Tracks[railIndex].Elements[i].StartingTrackPosition;
				double d = p -CameraTrackFollower.TrackPosition;

				if (d >= da && d <= db)
				{
					foreach (GeneralEvent e in Program.CurrentRoute.Tracks[railIndex].Elements[i].Events)
					{
						double dy, dx = 0.0, dz = 0.0;
						Texture t;

						if (e is BrightnessChangeEvent)
						{
							dy = 4.0;
							t = BrightnessChangeTexture;
						}
						else if (e is BackgroundChangeEvent)
						{
							dy = 3.5;
							t = BackgroundChangeTexture;
						}
						else if (e is StationStartEvent startEvent)
						{
							dy = 1.6;
							t = StationStartTexture;
							sta[startEvent.StationIndex] = true;
						}
						else if (e is StationEndEvent endEvent)
						{
							dy = 1.6;
							t = StationEndTexture;
							sta[endEvent.StationIndex] = true;
						}
						else if (e is LimitChangeEvent)
						{
							dy = 1.1;
							t = LimitTexture;
						}
						else if (e is SectionChangeEvent)
						{
							dy = 0.8;
							t = SectionTexture;
						}
						else if (e is TransponderEvent transponderEvent)
						{
							dy = 0.4;
							// beacon type 21 is reserved for legacy weather events
							t = transponderEvent.Type == 21 ? WeatherEventTexture : TransponderTexture;

						}
						else if (e is SoundEvent soundEvent)
						{
							dx = soundEvent.Position.X;
							dy = soundEvent.Position.Y < 0.1 ? 0.1 : soundEvent.Position.Y;
							dz = soundEvent.Position.Z;
							t = SoundTexture;
						}
						else if (e is PointSoundEvent)
						{
							dx = 0;
							dy = 0.2;
							dz = 0;
							t = PointSoundTexture;
						}
						else if (e is RailSoundsChangeEvent)
						{
							dy = 0.8;
							t = RunSoundTexture;
						}
						else if (e is LightingChangeEvent)
						{
							dy = 1.5;
							t = LightingEventTexture;
						}
						else
						{
							dy = 1.0;
							t = null;
						}

						if (t != null)
						{
							// The format repeats an event on every automatically interpolated block (and
							// frequently on every track as well), so collapse the markers of a given type
							// onto a coarse grid: a cube for every single copy is neither readable nor
							// affordable to draw
							long cell = (long)System.Math.Floor((p + e.TrackPositionDelta) / MarkerGridSize);

							if (!markerGrid.TryGetValue(t, out HashSet<long> cells))
							{
								cells = new HashSet<long>();
								markerGrid.Add(t, cells);
							}

							if (!cells.Add(cell))
							{
								continue;
							}

							markerFollower.UpdateAbsolute(p + e.TrackPositionDelta, true, false);
							Vector3 cubePos = new Vector3(markerFollower.WorldPosition);
							cubePos.X += dx * markerFollower.WorldSide.X + dy * markerFollower.WorldUp.X + dz * markerFollower.WorldDirection.X;
							cubePos.Y += dx * markerFollower.WorldSide.Y + dy * markerFollower.WorldUp.Y + dz * markerFollower.WorldDirection.Y;
							cubePos.Z += dx * markerFollower.WorldSide.Z + dy * markerFollower.WorldUp.Z + dz * markerFollower.WorldDirection.Z;

							if (!CubesToDraw.ContainsKey(t))
							{
								CubesToDraw.Add(t, new HashSet<Vector3>());
							}
							CubesToDraw[t].Add(cubePos);
						}
					}
				}

				if (d > db)
				{
					break;
				}
			}

			if (railIndex != 0)
			{
				return;
			}

			// stops
			for (int i = 0; i < sta.Length; i++)
			{
				if (sta[i])
				{
					for (int j = 0; j < Program.CurrentRoute.Stations[i].Stops.Length; j++)
					{
						const double dy = 1.4;
						TrackFollower f = new TrackFollower(Program.CurrentHost)
						{
							TriggerType = EventTriggerType.None,
							TrackIndex = Program.CurrentRoute.Stations[i].Stops[j].RailIndex
						};
						f.UpdateAbsolute(Program.CurrentRoute.Stations[i].Stops[j].TrackPosition, true, false);
						Vector3 cubePos = new Vector3(f.WorldPosition);
						cubePos.X += dy * f.WorldUp.X;
						cubePos.Y += dy * f.WorldUp.Y;
						cubePos.Z += dy * f.WorldUp.Z;

						if (!CubesToDraw.ContainsKey(StopTexture))
						{
							CubesToDraw.Add(StopTexture, new HashSet<Vector3>());
						}
						CubesToDraw[StopTexture].Add(cubePos);
						
					}
				}
			}

			// buffers
			foreach (BufferStop stop in Program.CurrentRoute.BufferTrackPositions)
			{
				double d = stop.TrackPosition - Program.Renderer.CameraTrackFollower.TrackPosition;

				if (d >= da && d <= db)
				{
					const double dy = 2.5;
					TrackFollower f = new TrackFollower(Program.CurrentHost)
					{
						TriggerType = EventTriggerType.None,
						TrackPosition = stop.TrackPosition,
						TrackIndex = stop.TrackIndex
					};
					f.UpdateAbsolute(stop.TrackPosition, true, false);
					Vector3 cubePos = new Vector3(f.WorldPosition);
					cubePos.X += dy * f.WorldUp.X;
					cubePos.Y += dy * f.WorldUp.Y;
					cubePos.Z += dy * f.WorldUp.Z;

					if (!CubesToDraw.ContainsKey(BufferTexture))
					{
						CubesToDraw.Add(StopTexture, new HashSet<Vector3>());
					}
					CubesToDraw[BufferTexture].Add(cubePos);
				}
			}
		}
	

		private void RenderOverlays(double timeElapsed)
		{
			//Initialize openGL
			SetBlendFunc();
			PushMatrix(MatrixMode.Projection);
			Matrix4D.CreateOrthographicOffCenter(0.0f, Screen.Width, Screen.Height, 0.0f, -1.0f, 1.0f, out CurrentProjectionMatrix);
			PushMatrix(MatrixMode.Modelview);
			CurrentViewMatrix = Matrix4D.Identity;

			CultureInfo culture = CultureInfo.InvariantCulture;

			// marker
			if (OptionInterface)
			{
				Marker.Draw(150);
			}

			if (!Program.CurrentlyLoading)
			{
				int totalObjects = 0;
				lock (VisibleObjects.LockObject)
				{
					totalObjects += VisibleObjects.Objects.Count;
					totalObjects += ObjectManager.AnimatedWorldObjectsUsed;
				}

				double scaleFactor = Program.Renderer.ScaleFactor.X;

				if (totalObjects == 0)
				{
					if (Program.CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4)
					{
						Keys.Render(4, 4, 24, Fonts.SmallFont, KeysMenuMac);
						OpenGlString.Draw(Fonts.SmallFont, "Display the menu", new Vector2(32 * scaleFactor, 4), TextAlignment.TopLeft, Color128.White, true);
					}
					else
					{
						Keys.Render(4, 4, 20, Fonts.SmallFont, KeysOpenRoute);
						OpenGlString.Draw(Fonts.SmallFont, "Open route", new Vector2(32 * scaleFactor, 4), TextAlignment.TopLeft, Color128.White);
						OpenGlString.Draw(Fonts.SmallFont, "Display the options window", new Vector2(32 * scaleFactor, 24), TextAlignment.TopLeft, Color128.White);
						OpenGlString.Draw(Fonts.SmallFont, $"v{PlatformCompat.ProductVersion}", new Vector2(Screen.Width - 8, Screen.Height - 20), TextAlignment.TopLeft, Color128.White);
					}
					
				}
				else if (OptionInterface)
				{
					// keys
					if (Program.CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4)
					{
						Keys.Render(4, 4, 24, Fonts.SmallFont, KeysReloadMac);
						OpenGlString.Draw(Fonts.SmallFont, "Reload route", new Vector2(32 * scaleFactor, 4), TextAlignment.TopLeft, Color128.White, true);
						OpenGlString.Draw(Fonts.SmallFont, "Display the menu", new Vector2(32 * scaleFactor, 24), TextAlignment.TopLeft, Color128.White, true);
					}
					else
					{
						Keys.Render(4, 4, 24, Fonts.SmallFont, KeysReload);
						OpenGlString.Draw(Fonts.SmallFont, "Reload route", new Vector2(32 * scaleFactor, 4), TextAlignment.TopLeft, Color128.White, true);
						OpenGlString.Draw(Fonts.SmallFont, "Open route", new Vector2(32 * scaleFactor, 24), TextAlignment.TopLeft, Color128.White, true);
						OpenGlString.Draw(Fonts.SmallFont, "Display the options window", new Vector2(32 * scaleFactor, 44), TextAlignment.TopLeft, Color128.White, true);
					}
					

					Keys.Render(Screen.Width - (int)(20 * scaleFactor), 4, 16, Fonts.SmallFont, KeysToggles);
					OpenGlString.Draw(Fonts.SmallFont, "WireFrame:", new Vector2(Screen.Width - (32 * scaleFactor), 4), TextAlignment.TopRight, Color128.White, true);
					OpenGlString.Draw(Fonts.SmallFont, "Normals:", new Vector2(Screen.Width - (32 * scaleFactor), 24), TextAlignment.TopRight, Color128.White, true);
					OpenGlString.Draw(Fonts.SmallFont, "Events:", new Vector2(Screen.Width - (32 * scaleFactor), 44), TextAlignment.TopRight, Color128.White, true);
					OpenGlString.Draw(Fonts.SmallFont, $"Mute: {(Program.Sounds.GlobalMute ? "on" : "off")}", new Vector2(Screen.Width - (32 * scaleFactor), 64), TextAlignment.TopRight, Color128.White, true);
					OpenGlString.Draw(Fonts.SmallFont, "Hide interface:", new Vector2(Screen.Width - (32 * scaleFactor), 84), TextAlignment.TopRight, Color128.White, true);
					OpenGlString.Draw(Fonts.SmallFont, $"{(RenderStatsOverlay ? "Hide" : "Show")} renderer statistics", new Vector2(Screen.Width - 32, 104), TextAlignment.TopRight, Color128.White, true);
					if (Program.CurrentHost.Platform != HostPlatform.AppleOSX || IntPtr.Size == 4)
					{
						// only works on WinForms supporting systems
						OpenGlString.Draw(Fonts.SmallFont, "Rail Paths:", new Vector2(Screen.Width - (32 * scaleFactor), 124), TextAlignment.TopRight, Color128.White, true);
						Keys.Render(Screen.Width - (int)(20 * scaleFactor), 124, 16, Fonts.SmallFont, KeysPaths);
					}


					Keys.Render(Screen.Width - (int)(32 * scaleFactor), 104, 30, Fonts.SmallFont, KeysStatistics);
					
					Keys.Render(4, Screen.Height - 40, 16, Fonts.SmallFont, KeysMove);

					Keys.Render((int)(0.5 * Screen.Width - (48 * scaleFactor)), Screen.Height - 40, 16, Fonts.SmallFont, KeysArrows);

					Keys.Render((int)(0.5 * Screen.Width + 32 - 8 * scaleFactor), Screen.Height - 40, 40, Fonts.SmallFont, KeysPage);

					Keys.Render(Screen.Width - (int)(60 * scaleFactor), Screen.Height - 100, 16, Fonts.SmallFont, KeysNumpad);

					if (Program.JumpToPositionEnabled)
					{
						Vector2 jumpToPositionPos = new Vector2(4, Interface.GetLogCount() == 0 ? 80 : 100);
						OpenGlString.Draw(Fonts.SmallFont, "Jump to track position:", jumpToPositionPos, TextAlignment.TopLeft, Color128.White, true);
						jumpToPositionPos.Y += 20;

						if (double.TryParse(Program.JumpToPositionValue, out double distance))
						{
							if (distance < Program.MinimumJumpToPositionValue - 100)
							{
								OpenGlString.Draw(Fonts.SmallFont, (Environment.TickCount % 1000 <= 500 ? $"{Program.JumpToPositionValue}_" : Program.JumpToPositionValue), jumpToPositionPos, TextAlignment.TopLeft, Color128.Red, true);
							}
							else
							{
								OpenGlString.Draw(Fonts.SmallFont, (Environment.TickCount % 1000 <= 500 ? $"{Program.JumpToPositionValue}_" : Program.JumpToPositionValue), jumpToPositionPos, TextAlignment.TopLeft, distance > Program.CurrentRoute.Tracks[0].Elements[Program.CurrentRoute.Tracks[0].Elements.Length - 1].StartingTrackPosition + 100 ? Color128.Red : Color128.Yellow, true);
							}

						}
					}

					// info
					double x = 0.5 * Screen.Width - 256.0;
					double Yaw = Camera.Alignment.Yaw * 57.2957795130824;
					OpenGlString.Draw(Fonts.SmallFont, $"Position: {GetLengthString(Camera.Alignment.TrackPosition)} (X={GetLengthString(Camera.Alignment.Position.X)}, Y={GetLengthString(Camera.Alignment.Position.Y)}), Orientation: (Yaw={Yaw.ToString("0.00", culture)}°, Pitch={(Camera.Alignment.Pitch * 57.2957795130824).ToString("0.00", culture)}°, Roll={(Camera.Alignment.Roll * 57.2957795130824).ToString("0.00", culture)}°)", new Vector2((int)x, 4), TextAlignment.TopLeft, Color128.White, true);
					OpenGlString.Draw(Fonts.SmallFont, $"Radius: {GetLengthString(CameraTrackFollower.CurveRadius)}, Cant: {(1000.0 * CameraTrackFollower.CurveCant).ToString("0", culture)} mm, Pitch: {CameraTrackFollower.Pitch.ToString("0", culture)} ‰, Adhesion={(100.0 * CameraTrackFollower.AdhesionMultiplier).ToString("0", culture)}" + " , Rain intensity= " + CameraTrackFollower.RainIntensity +"%", new Vector2((int)x, 20), TextAlignment.TopLeft, Color128.White, true);
					if (cachedRendererLine == null)
					{
						string glVersion = Capabilities == null ? "unknown" : Capabilities.Major + "." + Capabilities.Minor;
						cachedRendererLine = "Renderer: New (GL " + glVersion + ")";
					}
					OpenGlString.Draw(Fonts.SmallFont, cachedRendererLine, new Vector2((int)x, 40), TextAlignment.TopLeft, Color128.White, true);


					int stationIndex = Program.Renderer.CameraTrackFollower.StationIndex;

					if (stationIndex >= 0)
					{
						// Station data is static per route: build the info line once per station
						// instead of concatenating a dozen strings every frame.
						RouteManager2.CurrentRoute currentRoute = Program.CurrentRoute;
						if (stationIndex != cachedStationIndex || cachedStationText == null || !ReferenceEquals(currentRoute, cachedStationRoute))
						{
							cachedStationIndex = stationIndex;
							cachedStationRoute = currentRoute;
							cachedStationText = BuildStationText(stationIndex, culture);
						}
						OpenGlString.Draw(Fonts.SmallFont, cachedStationText, new Vector2((int)x, 60), TextAlignment.TopLeft, Color128.White, true);
					}
					else
					{
						cachedStationIndex = -1;
						cachedStationText = null;
					}

					Interface.GetLogSummary(out int logCount, out bool logHasError, out MessageType firstLogType);
					if (logCount == 1)
					{
						Keys.Render(4, 72, 24, Fonts.SmallFont, KeysErrors);

						if (firstLogType != MessageType.Information)
						{
							OpenGlString.Draw(Fonts.SmallFont, "Display the 1 error message recently generated.", new Vector2(32 * scaleFactor, 72), TextAlignment.TopLeft, Color128.Red, true);
						}
						else
						{
							//If all of our messages are information, then print the message text in grey
							OpenGlString.Draw(Fonts.SmallFont, "Display the 1 message recently generated.", new Vector2(32 * scaleFactor, 72), TextAlignment.TopLeft, Color128.White, true);
						}
					}
					else if (logCount > 1)
					{
						Keys.Render(4, 72, 24, Fonts.SmallFont, KeysErrors);

						if (logHasError)
						{
							OpenGlString.Draw(Fonts.SmallFont, $"Display the {logCount} error messages recently generated.", new Vector2(32 * scaleFactor, 72), TextAlignment.TopLeft, Color128.Red, true);
						}
						else
						{
							OpenGlString.Draw(Fonts.SmallFont, $"Display the {logCount} messages recently generated.", new Vector2(32 * scaleFactor, 72), TextAlignment.TopLeft, Color128.White, true);
						}
					}

					if (RenderStatsOverlay)
					{
						string alphaInstancingMode = OptionAlphaInstancing == 0 ? "Off" : OptionAlphaInstancing == 1 ? "Order independent" : "All (approximate)";

						Keys.Render(4, Screen.Height - 142, 188, Fonts.SmallFont, KeysStatsHeader);
						lock (VisibleObjects.LockObject)
						{
							OpenGlString.Draw(Fonts.SmallFont, $"Total static objects: {VisibleObjects.Objects.Count}", new Vector2(4, Screen.Height - 128), TextAlignment.TopLeft, Color128.White, true);
							OpenGlString.Draw(Fonts.SmallFont, $"Total animated objects: {ObjectManager.AnimatedWorldObjectsUsed}", new Vector2(4, Screen.Height - 116), TextAlignment.TopLeft, Color128.White, true);
							OpenGlString.Draw(Fonts.SmallFont, $"Current frame rate: {FrameRate.ToString("0.0", culture)}fps ({FrameTimeMs.ToString("0.0", culture)}ms)", new Vector2(4, Screen.Height - 104), TextAlignment.TopLeft, Color128.White, true);
							OpenGlString.Draw(Fonts.SmallFont, $"Total faces: O {VisibleObjects.OpaqueFaces.Count} | A {VisibleObjects.AlphaFaces.Count}", new Vector2(4, Screen.Height - 92), TextAlignment.TopLeft, Color128.White, true);
							OpenGlString.Draw(Fonts.SmallFont, $"Unique meshes: {OpaqueUniqueMeshes}", new Vector2(4, Screen.Height - 80), TextAlignment.TopLeft, Color128.White, true);
							OpenGlString.Draw(Fonts.SmallFont, $"Draw calls: O {OpaqueDrawCalls} | A {AlphaDrawCalls} | S {ShadowDrawCallsSmoothed}", new Vector2(4, Screen.Height - 68), TextAlignment.TopLeft, Color128.White, true);
							OpenGlString.Draw(Fonts.SmallFont, $"Instanced alpha: {alphaInstancingMode} (F4)", new Vector2(4, Screen.Height - 56), TextAlignment.TopLeft, Color128.White, true);
						}
						
					}
				}
			}

			if (CurrentInterface == InterfaceType.Menu || Game.Menu.IsSidebarMode)
			{
				Game.Menu.Draw(timeElapsed);
			}
			// The message log is a modeless overlay, so it draws on top of both the scene and the menu.
			Program.MessageLog?.Draw();
			// The modal file picker is the topmost overlay.
			Program.FilePicker?.Draw();

			// finalize
			PopMatrix(MatrixMode.Projection);
			PopMatrix(MatrixMode.Modelview);
		}

		private static string BuildStationText(int stationIndex, CultureInfo culture)
		{
			RouteStation station = Program.CurrentRoute.Stations[stationIndex];
			StringBuilder builder = new StringBuilder(station.Name);

			if (station.ArrivalTime >= 0.0)
			{
				builder.Append(", Arrival: ").Append(GetTime(station.ArrivalTime));
			}

			if (station.DepartureTime >= 0.0)
			{
				builder.Append(", Departure: ").Append(GetTime(station.DepartureTime));
			}

			if (station.OpenLeftDoors & station.OpenRightDoors)
			{
				builder.Append(", [L][R]");
			}
			else if (station.OpenLeftDoors)
			{
				builder.Append(", [L][-]");
			}
			else if (station.OpenRightDoors)
			{
				builder.Append(", [-][R]");
			}
			else
			{
				builder.Append(", [-][-]");
			}

			switch (station.StopMode)
			{
				case StationStopMode.AllStop:
					builder.Append(", Stop");
					break;
				case StationStopMode.AllPass:
					builder.Append(", Pass");
					break;
				case StationStopMode.PlayerStop:
					builder.Append(", Player stops - others pass");
					break;
				case StationStopMode.PlayerPass:
					builder.Append(", Player passes - others stop");
					break;
			}

			switch (station.Type)
			{
				case StationType.ChangeEnds:
					builder.Append(", Change ends");
					break;
				case StationType.Jump:
					builder.Append(", then Jumps to ").Append(Program.CurrentRoute.Stations[station.JumpIndex].Name);
					break;
			}

			builder.Append(", Ratio=").Append((100.0 * station.PassengerRatio).ToString("0", culture)).Append('%');
			return builder.ToString();
		}

		private static string GetTime(double Time)
		{
			int h = (int)Math.Floor(Time / 3600.0);
			Time -= h * 3600.0;
			int m = (int)Math.Floor(Time / 60.0);
			Time -= m * 60.0;
			int s = (int)Math.Floor(Time);
			return $"{h:00}:{m:00}:{s:00}";
		}

		// get length string 
		private static string GetLengthString(double Value)
		{
			CultureInfo culture = CultureInfo.InvariantCulture;
			double[] unit = Program.CurrentRoute.UnitOfLength;

			if (unit.Length == 1 && unit[0] == 1.0)
			{
				return Value.ToString("0.00", culture);
			}

			// Stack buffer + TryFormat: no double[] allocation and no intermediate
			// concatenation strings per HUD line.
			Span<char> buffer = stackalloc char[128];
			int pos = 0;
			double remaining = Value;
			for (int i = 0; i < unit.Length - 1; i++)
			{
				double part = Math.Floor(remaining / unit[i]);
				remaining -= part * unit[i];
				if (!part.TryFormat(buffer.Slice(pos), out int written, default, culture) || pos + written + 1 >= buffer.Length)
				{
					return GetLengthStringFallback(Value, unit, culture);
				}
				pos += written;
				buffer[pos++] = ':';
			}

			double last = remaining / unit[unit.Length - 1];
			if (!last.TryFormat(buffer.Slice(pos), out int lastWritten, "0.00", culture))
			{
				return GetLengthStringFallback(Value, unit, culture);
			}
			pos += lastWritten;
			return new string(buffer.Slice(0, pos));
		}

		private static string GetLengthStringFallback(double Value, double[] unit, CultureInfo culture)
		{
			string s = string.Empty;
			for (int i = 0; i < unit.Length - 1; i++)
			{
				double part = Math.Floor(Value / unit[i]);
				Value -= part * unit[i];
				s += part.ToString(culture) + ":";
			}
			s += (Value / unit[unit.Length - 1]).ToString("0.00", culture);
			return s;
		}

		public NewRenderer(HostInterface currentHost, BaseOptions CurrentOptions, FileSystem fileSystem) : base(currentHost, CurrentOptions, fileSystem)
		{
			Screen.Width = Interface.CurrentOptions.WindowWidth;
			Screen.Height = Interface.CurrentOptions.WindowHeight;
		}
	}
}

