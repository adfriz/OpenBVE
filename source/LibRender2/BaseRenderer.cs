using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using LibRender2.Backgrounds;
using LibRender2.Cameras;
using LibRender2.Fogs;
using LibRender2.Lightings;
using LibRender2.Loadings;
using LibRender2.MotionBlurs;
using LibRender2.Objects;
using LibRender2.Overlays;
using LibRender2.PostProcessing;
using LibRender2.Primitives;
using LibRender2.Screens;
using LibRender2.Shaders;
using LibRender2.ShadowMapping;
using LibRender2.Text;
using LibRender2.Textures;
using LibRender2.Upscaling;
using LibRender2.Viewports;
using OpenBveApi;
using OpenBveApi.Colors;
using OpenBveApi.FileSystem;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Objects;
using OpenBveApi.Routes;
using OpenBveApi.Textures;
using OpenBveApi.World;


using Path = OpenBveApi.Path;
using PixelFormat = OpenBveApi.Textures.PixelFormat;
using Vector2 = OpenBveApi.Math.Vector2;
using Vector3 = OpenBveApi.Math.Vector3;

namespace LibRender2
{
	public abstract class BaseRenderer
	{
		// constants
		protected const float inv255 = 1.0f / 255.0f;

		/// <summary>Holds the lock for GDI Plus functions</summary>
		public static readonly object GdiPlusLock = new object();

		/// <summary>The callback to the host application</summary>
		internal HostInterface currentHost;
		/// <summary>The host filesystem</summary>
		internal FileSystem fileSystem;

		/// <summary>Holds a reference to the current options</summary>
		internal BaseOptions currentOptions;

		public List<ObjectState> StaticObjectStates;
		public List<ObjectState> DynamicObjectStates;
		public VisibleObjectLibrary VisibleObjects;

		protected int[] ObjectsSortedByStart;
		protected int[] ObjectsSortedByEnd;
		protected int ObjectsSortedByStartPointer;
		protected int ObjectsSortedByEndPointer;
		protected internal double LastUpdatedTrackPosition;
		/// <summary>Whether ReShade is in use</summary>
		/// <remarks>Don't use OpenGL error checking with ReShade, as this breaks</remarks>
		public bool ReShadeInUse;
		/// <summary>A dummy VAO used when working with procedural data within the shader</summary>
		public VertexArrayObject dummyVao;

		public Screen Screen;

		/// <summary>The track follower for the main camera</summary>
		public TrackFollower CameraTrackFollower;

		public bool RenderThreadJobWaiting;

		/// <summary>Holds a reference to the current interface type of the game (Used by the renderer)</summary>
		public InterfaceType CurrentInterface
		{
			get => currentInterface;
			set
			{
				previousInterface = currentInterface;
				currentInterface = value;
			}
		}

		/// <summary>Gets the scale factor for the current display</summary>
		public Vector2 ScaleFactor
		{
			get
			{
				if (currentHost.Application == HostApplication.TrainEditor || currentHost.Application == HostApplication.TrainEditor2)
				{
					// accessing display device under SDL2 GLControl fails, scale not supported here anyways
					return Vector2.One;
				}
				if (_scaleFactor.X > 0)
				{
					return _scaleFactor;
				}
				// guard against the fact that some systems return a scale factor of zero
				double scale = SilkNet.DisplayMode.GetScaleFactor(SilkWindow);
				_scaleFactor = new Vector2(Math.Max(scale, 1), Math.Max(scale, 1));
				return _scaleFactor;
			}
		}

		private static Vector2 _scaleFactor = new Vector2(-1, -1);

		/// <summary>Holds a reference to the previous interface type of the game</summary>
		public InterfaceType PreviousInterface => previousInterface;

		//Backing properties for the interface values
		private InterfaceType currentInterface = InterfaceType.Normal;
		private InterfaceType previousInterface = InterfaceType.Normal;

		public CameraProperties Camera;
		public Lighting Lighting;
		public Background Background;

		/// <summary>Precomputed physically based sky (Nishita-style LUT), used instead of route backgrounds when enabled.</summary>
		public RealisticSky Sky;
		public Fog Fog;
		public Marker Marker;
		public OpenGlString OpenGlString;
		public TextureManager TextureManager;
		public Cube Cube;
		public Rectangle Rectangle;
		public Particle Particle;
		public Loading Loading;
		public Keys Keys;
		public MotionBlur MotionBlur;
		public Fonts Fonts;

		public Matrix4D CurrentProjectionMatrix;
		public Matrix4D CurrentViewMatrix;

		public Vector3 TransformedLightPosition;
		public Vector3 TransformedMoonPosition;

		protected List<Matrix4D> projectionMatrixList;
		protected List<Matrix4D> viewMatrixList;

		public List<int> usedTrackColors = new List<int>();
		public Dictionary<int, RailPath> trackColors = new Dictionary<int, RailPath>();
#if RELEASE
#pragma warning disable 0219, CS0169
#endif
		/// <summary>Holds the last openGL error</summary>
		/// <remarks>Is only used in debug builds, hence the pragma</remarks>
		private Silk.NET.OpenGL.GLEnum lastError;
		/// <summary>The last openGL error which was reported to the user / log</summary>
		private Silk.NET.OpenGL.GLEnum lastReportedError = Silk.NET.OpenGL.GLEnum.NoError;
#if RELEASE
#pragma warning restore 0219, CS0169
#endif

		/// <summary>The current shader in use</summary>
		public AbstractShader CurrentShader;

		public Shader DefaultShader;

		/// <summary>Image-based lighting environment (one shipped HDR). Null when unavailable.</summary>
		public EnvironmentMap IblEnvironment;

		/// <summary>Shader used by the rail path overlay, created on first use.</summary>
		public LineShader LineShader;
		/// <summary>Set if the rail path shader could not be created, to avoid retrying every frame.</summary>
		private bool lineShaderFailed;

		/// <summary>Manages the Cascaded Shadow Mapping (CSM) system.</summary>
		public Shadows Shadows;

		/// <summary>Post-processing compositor for the scene frame (off by default).</summary>
		public Compositor Compositor { get; private set; }

		/// <summary>Scene colour texture for UI backdrop effects, or zero when unavailable.</summary>
		public int SceneColorTexture => Compositor != null && Compositor.Available ? Compositor.SceneColorTexture : 0;

		/// <summary>
		/// Convenience switch for the internal colour format. HdrInternal is the default when
		/// RGBA16F targets are available; it renders the scene in 16-bit float and tone-maps it
		/// back down to SDR (there is no HDR display output). SDR remains a manual fallback.
		/// </summary>
		public CompositorColorMode ColorMode
		{
			get { return Compositor == null ? CompositorColorMode.Sdr : Compositor.ColorMode; }
			set { if (Compositor != null) Compositor.ColorMode = value; }
		}

		/// <summary>
		/// Whether shadows are enabled. With the realistic sky, a sun below the horizon has no
		/// direct light to shadow, and the moon has no shadow map yet, so CSM is skipped.
		/// </summary>
		public bool ShadowsEnabled => (Shadows?.Enabled ?? false) &&
			!(currentOptions.RealisticSky && Lighting.OptionLightPosition.Y < 0.0);

		/// <summary>Shadow strength: 0=invisible, 1=full darkness.</summary>
		public float ShadowStrength => Shadows?.Strength ?? 0.7f;

		/// <summary>Whether lighting is enabled in the debug options</summary>
		public bool OptionLighting = true;

		/// <summary>Whether normals rendering is enabled in the debug options</summary>
		private bool optionNormals = false;

		/// <summary>Whether normals rendering is enabled in the debug options</summary>
		/// <remarks>Disposing the normals VAO when disabled frees the duplicate vertex buffer held in RAM.</remarks>
		public bool OptionNormals
		{
			get => optionNormals;
			set
			{
				if (value == optionNormals)
				{
					return;
				}

				optionNormals = value;
				if (!value)
				{
					DisposeNormalsVAOs();
					// Force the GC so the freed normals buffers are gone from RAM immediately.
					GC.Collect();
					GC.WaitForPendingFinalizers();
				}
			}
		}

		private void DisposeNormalsVAOs()
		{
			if (StaticObjectStates != null)
			{
				foreach (var state in StaticObjectStates)
				{
					DisposeNormalsVAO(state);
				}
			}

			if (DynamicObjectStates != null)
			{
				foreach (var state in DynamicObjectStates)
				{
					DisposeNormalsVAO(state);
				}
			}
		}

		private static void DisposeNormalsVAO(ObjectState state)
		{
			if (state?.Prototype?.Mesh?.NormalsVAO is VertexArrayObject normalsVao)
			{
				normalsVao.UnBind();
				normalsVao.Dispose();
				state.Prototype.Mesh.NormalsVAO = null;
			}
		}

		/// <summary>Whether back face culling is enabled</summary>
		public bool OptionBackFaceCulling = true;

		/// <summary>Whether WireFrame rendering is enabled in the debug options</summary>
		public bool OptionWireFrame = false;

		// OpenGL polygon mode state tracked so it is only changed when needed instead of
		// twice per face. GL_FRONT_AND_BACK (0x0408) is required: GL_FRONT (0x0404) leaves
		// back faces filled, so back/double-sided faces were not wireframed.
		private const uint GlPolygonFaceFrontAndBack = 0x0408;
		private const uint GlPolygonLine = 0x1B01;
		private const uint GlPolygonFill = 0x1B02;
		private bool polygonModeLine;

		/// <summary>Switches the GL polygon mode between wireframe (line) and filled, updating GL only on change.</summary>
		public void SetWireFramePolygonMode(bool enabled)
		{
			if (polygonModeLine == enabled)
			{
				return;
			}
			polygonModeLine = enabled;
			SilkNet.SilkGl.Context?.PolygonMode((Silk.NET.OpenGL.GLEnum)GlPolygonFaceFrontAndBack, (Silk.NET.OpenGL.GLEnum)(enabled ? GlPolygonLine : GlPolygonFill));
		}

		/// <summary>The current viewport mode</summary>
		protected ViewportMode CurrentViewportMode = ViewportMode.Scenery;

		/// <summary>The current debug output mode</summary>
		public OutputMode CurrentOutputMode = OutputMode.Default;

		/// <summary>The previous debug output mode</summary>
		public OutputMode PreviousOutputMode = OutputMode.Default;

		/// <summary>The currently displayed timetable</summary>
		public DisplayedTimetable CurrentTimetable = DisplayedTimetable.None;

		/// <summary>The total number of OpenGL triangles in the current frame</summary>
		public int InfoTotalTriangles;

		/// <summary>The total number of OpenGL triangle strips in the current frame</summary>
		public int InfoTotalTriangleStrip;

		/// <summary>The total number of OpenGL quad strips in the current frame</summary>
		public int InfoTotalQuadStrip;

		/// <summary>The total number of OpenGL quads in the current frame</summary>
		public int InfoTotalQuads;

		/// <summary>The total number of OpenGL polygons in the current frame</summary>
		public int InfoTotalPolygon;

		/// <summary>The game's current framerate</summary>
		public double FrameRate = 1.0;

		/// <summary>Whether Blend is enabled in openGL</summary>
		private bool blendEnabled;

		private Silk.NET.OpenGL.BlendingFactor blendSrcFactor;

		private Silk.NET.OpenGL.BlendingFactor blendDestFactor;

		/// <summary>Sets the GL blend state for an instanced face without touching the caller's saved state</summary>
		private void ApplyBlendState(bool enabled, Silk.NET.OpenGL.BlendingFactor src, Silk.NET.OpenGL.BlendingFactor dst)
		{
			if (enabled)
			{
				SilkNet.SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.Blend);
				SilkNet.SilkGl.Context?.BlendFunc((Silk.NET.OpenGL.BlendingFactor)(int)src, (Silk.NET.OpenGL.BlendingFactor)(int)dst);
			}
			else
			{
				SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.Blend);
			}
		}

		/// <summary>Enables or disables back-face culling for an instanced face</summary>
		private void ApplyCullFace(bool enabled)
		{
			if (enabled)
			{
				SilkNet.SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.CullFace);
			}
			else
			{
				SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
			}
		}

		/// <summary>Whether Alpha Testing is enabled in openGL</summary>
		private bool alphaTestEnabled;

		/// <summary>The current AlphaFunc comparison</summary>
		private Silk.NET.OpenGL.AlphaFunction alphaFuncComparison;

		/// <summary>The current AlphaFunc comparison value</summary>
		private float alphaFuncValue;

		/// <summary>Whether SampleAlphaToCoverage is currently enabled between Begin/EndAlphaToCoverage</summary>
		private bool alphaToCoverageActive;

		/// <summary>Stores the alpha test state saved by BeginAlphaToCoverage</summary>
		private bool alphaToCoveragePreviousAlphaTestEnabled;
		private Silk.NET.OpenGL.AlphaFunction alphaToCoveragePreviousCompare;
		private float alphaToCoveragePreviousValue;

		/// <summary>Stores the most recently bound texture</summary>
		public OpenGlTexture LastBoundTexture;

		internal Color32 lastColor;

		/// <summary>Cached PBR tone-map ownership, so the uniform is only rewritten when it changes.</summary>
		private Shader lastTonemapShader;
		private bool lastTonemapInShader = true;

		/// <summary>Holds the handle of the last VAO bound by openGL</summary>
		public int lastVAO;

		protected internal Texture _programLogo;

		protected internal Texture whitePixel;
		/// <summary>A dummy 1x1 depth texture with comparison enabled, used when shadows are disabled to satisfy driver requirements.</summary>
		internal int nullDepthMap; 

		private bool logoError;

		/// <summary>Gets the current program logo</summary>
		public Texture ProgramLogo
		{
			get
			{
				if (_programLogo != null || logoError)
				{
					return _programLogo;
				}
				try
				{
					if (Screen.Width > 1024)
					{
						currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("In-game"), "logo_1024.png"), TextureParameters.NoChange, out _programLogo, true);
					}
					else if (Screen.Width > 512)
					{
						currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("In-game"), "logo_512.png"), TextureParameters.NoChange, out _programLogo, true);
					}
					else
					{
						currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("In-game"), "logo_256.png"), TextureParameters.NoChange, out _programLogo, true);
					}
				}
				catch
				{
					_programLogo = null;
					logoError = true;
				}
				return _programLogo;
			}
		}

		/// <summary>A joystick icon</summary>
		public Texture JoystickTexture;
		/// <summary>A keyboard icon</summary>
		public Texture KeyboardTexture;
		/// <summary>A generic gamepad icon</summary>
		public Texture GamepadTexture;
		/// <summary>An XInput gamepad icon</summary>
		public Texture XInputTexture;
		/// <summary>A Mascon 2-Handle controller icon</summary>
		public Texture MasconTexture;
		/// <summary>A raildriver icon</summary>
		public Texture RailDriverTexture;
		/// <summary>Sidebar collapse icon (chevron pointing into the panel)</summary>
		public Texture SidebarCollapseTexture;
		/// <summary>Sidebar expand icon (chevron pointing out of the panel)</summary>
		public Texture SidebarExpandTexture;
		/// <summary>Reset icon for one post-processing pass</summary>
		public Texture PassResetTexture;
		/// <summary>Drag handle icon for post-processing pass reordering</summary>
		public Texture PassReorderTexture;
		/// <summary>Down chevron used by expanded post-processing pass groups</summary>
		public Texture PassChevronDownTexture;
		/// <summary>The Silk.NET window, set by Silk hosts (Phase 3). Null only for
		/// pre-window/headless usage (e.g. TrainEditor2's GLControl preview).</summary>
		public Silk.NET.Windowing.IWindow SilkWindow;

		/// <summary>Whether the GL context is current on this thread (for VAO creation routing).</summary>
		public bool IsGLContextCurrent
		{
			get { return SilkWindow == null || SilkWindow.GLContext.IsCurrent; }
		}

		/// <summary>OpenGL capabilities of the active context, used to select feature paths.</summary>
		public GlCapabilities Capabilities { get; private set; }

		/// <summary>Projection depth range of the current scene, used to linearise depth in post effects.</summary>
		public float SceneNear { get; private set; }
		public float SceneFar { get; private set; }

		/// <summary>The spatial upscaler (FSR 1.0 / SGSR v1), dormant when set to Off</summary>
		public Upscaler Upscaler;
		public bool LoadLogo()
		{
			return currentHost.LoadTexture(ref _programLogo, OpenGlTextureWrapMode.ClampClamp);
		}

		/*
		 * List of VBO and IBO to delete on the next frame pass
		 * This needs to be done here as opposed to in the finalizer
		 */
		internal static readonly List<int> vaoToDelete = new List<int>();
		internal static readonly List<int> vboToDelete = new List<int>();
		internal static readonly List<int> iboToDelete = new List<int>();

		public Dictionary<Texture, HashSet<Vector3>> CubesToDraw = new Dictionary<Texture, HashSet<Vector3>>();
		
		protected BaseRenderer(HostInterface CurrentHost, BaseOptions CurrentOptions, FileSystem FileSystem)
		{
			currentHost = CurrentHost;
			currentOptions = CurrentOptions;
			fileSystem = FileSystem;
			OptionAlphaInstancing = currentOptions.InstancedAlpha;
			Screen = new Screen(this);
			Camera = new CameraProperties(this);
			Lighting = new Lighting(this);
			Marker = new Marker(this);
			Shadows = new Shadows(this);

			projectionMatrixList = new List<Matrix4D>();
			viewMatrixList = new List<Matrix4D>();
			Fonts = new Fonts(currentHost, this, CurrentOptions.Font);
			VisibilityThread = new Thread(RunVisibiliityThread);
			VisibilityThread.Start();
			RenderThreadJobs = new ConcurrentQueue<ThreadStart>();
		}


		/// <summary>Creates the CPU-side loading resources (texture manager, loading screen
		/// object, object-state lists) without GL initialization. For headless/Vulkan-first
		/// hosts that parse routes before any GL context exists (Phase 5 scene mode).</summary>
		public void EnsureHeadlessLoadingResources()
		{
			if (TextureManager == null)
			{
				TextureManager = new TextureManager(currentHost, this);
			}
			if (Loading == null)
			{
				Loading = new Loading(this);
			}
			if (StaticObjectStates == null)
			{
				StaticObjectStates = new System.Collections.Generic.List<ObjectState>();
			}
			if (DynamicObjectStates == null)
			{
				DynamicObjectStates = new System.Collections.Generic.List<ObjectState>();
			}
			// CPU-side visibility tracking for headless (Vulkan) hosts: Show/HideObject
			// calls from animated/train updates are recorded here instead of being
			// dropped by the Host null-guards, so the Vulkan dynamic soup can filter
			// to currently-visible states (inactive state variants must not draw).
			if (VisibleObjects == null)
			{
				VisibleObjects = new VisibleObjectLibrary(this);
			}
			if (Fog == null)
			{
				Fog = new Fogs.Fog(this);
			}
		}

		/// <summary>Call this once to initialise the renderer</summary>
		/// <remarks>A call to DeInitialize should be made when closing the program to release resources</remarks>
#if NETFRAMEWORK
		[HandleProcessCorruptedStateExceptions] //As some graphics cards crash really nastily if we request unsupported features
#endif
		public virtual void Initialize()
		{
			// The context is current by this point, so this is the single place where the actual
			// GL version is queried. On Apple, GL.GetString is known to upset some drivers, so only
			// the integer version query is used there.
			Capabilities = GlCapabilities.Detect(currentHost.Platform != HostPlatform.AppleOSX);
			fileSystem?.AppendToLogFile("[GL] Active context: " + Capabilities);
			fileSystem?.AppendToLogFile("[GL] Limits: " + Capabilities.MaxTextureUnits + " texture units, " +
				Capabilities.MaxShaderStorageBufferBindings + " SSBO bindings, " +
				Capabilities.MaxComputeWorkGroupInvocations + " compute invocations/group, " +
				Capabilities.MaxDrawBuffers + " draw buffers");
			// Silk.NET migration (documentation/SilkNetMigration.md): bind Silk.NET.OpenGL over
			// the host's context and probe Vulkan, so both
			// backends' availability is visible in the log from day one. Neither may fail startup.
			SilkNet.SilkGl.Ensure();
			fileSystem?.AppendToLogFile(SilkNet.SilkGl.Available
				? "[Silk.NET.OpenGL] bound over current context: " + SilkNet.SilkGl.VersionString
				: "[Silk.NET.OpenGL] unavailable over current context (" + SilkNet.SilkGl.InitError + ")");
			try
			{
				SilkNet.VulkanProbeResult probe = SilkNet.VulkanProbe.Probe();
				fileSystem?.AppendToLogFile("[Vulkan] " + probe);
				if (Vulkan.VulkanBackend.IsRequested())
				{
					fileSystem?.AppendToLogFile(probe.Usable
						? "[Vulkan] OPENBVE_VULKAN=1 requested and probe usable: backend available (--vulkan-test); GL renderer remains active until the full Vulkan renderer lands."
						: "[Vulkan] OPENBVE_VULKAN=1 requested but probe unusable; GL renderer remains active.");
					if (probe.Usable && SilkWindow == null)
					{
						fileSystem?.AppendToLogFile("[Vulkan] gate skipped: no SilkWindow set on this renderer (host did not wire one).");
					}
					if (probe.Usable && SilkWindow != null)
					{
						// Gate check on the real game window: bring the backend up once
						// (surface + swapchain + one presented clear frame), then tear it
						// down. GL remains the active renderer; full scene wiring is pending.
						// Note: a GL-created GLFW window may have no usable VkSurface (or its
						// getter may throw) — that must log and fall back, never crash startup.
						try
						{
							using (Vulkan.VulkanBackend gateBackend = Vulkan.VulkanBackend.TryCreate(SilkWindow, message => fileSystem?.AppendToLogFile(message)))
							{
								if (gateBackend != null)
								{
									bool presented = gateBackend.DrawFrame(0.05f, 0.10f, 0.25f, 1.0f);
									fileSystem?.AppendToLogFile("[Vulkan] gate check on game window: device=" + gateBackend.DeviceName + ", presented=" + presented + " (GL remains active).");
								}
							}
						}
						catch (Exception gateEx)
						{
							fileSystem?.AppendToLogFile("[Vulkan] gate check failed (GL remains active): " + gateEx.GetType().Name + ": " + gateEx.Message);
						}
					}
				}
			}
			catch
			{
				// Probe() itself never throws; this guards only the logging call.
			}
			TextureBinder.Configure(Capabilities);
			AbstractShader.ConfigureParallelCompile(Capabilities);
			BufferSupport.Configure(Capabilities);
			GlCore.UseLegacyClipControl(Capabilities);

			try
			{
				if (DefaultShader == null)
				{
					DefaultShader = new Shader(this, "default", "default", true);
				}
				DefaultShader.Activate();
				DefaultShader.SetMaterialAmbient(Color32.White);
				DefaultShader.SetMaterialDiffuse(Color32.White);
				DefaultShader.SetMaterialSpecular(Color32.White);
				// PBR map samplers live on fixed units (0 is albedo, 4-7 shadows, 9 env)
				DefaultShader.SetPBRMapUnits(1, 2, 3, 8, 10, 11);
				DefaultShader.SetEnvMapUnit(9);
				// Aerial perspective reads the same sky table and UBO the sky pass uses.
				// Unit 15 is reserved for the sky LUT and binding point 6 for its parameters.
				DefaultShader.SetAerialSkyLutUnit(RealisticSky.SkyLutUnit);
				int skyBlock = SilkNet.SilkGl.Context != null ? (int)SilkNet.SilkGl.Context.GetUniformBlockIndex((uint)DefaultShader.Handle, "uSkyParams") : -1;
				if (skyBlock >= 0) SilkNet.SilkGl.Context?.UniformBlockBinding((uint)DefaultShader.Handle, (uint)skyBlock, RealisticSky.SkyBindingPoint);
				// Environment uploads lazily on the first PBR face: no PBR on screen,
				// no HDR decode, no VRAM spent.
				try
				{
					DefaultShader.SetHasEnv(false);
				}
				catch
				{
					// ignored
				}
				lastColor = Color32.White;
				DefaultShader.Deactivate();
				dummyVao = new VertexArrayObject();
			}
			catch (Exception ex)
			{
				currentHost.AddMessage(MessageType.Error, false, "Initializing the default shaders failed: " + ex.Message);
				SilkNet.SilkGl.Context?.GetError();
				try
				{
					/*
					 * Nasty little edge case with some Intel graphics- They create the shader OK
					 * but it crashes on use, but remains active
					 * Deactivate it, otherwise we get a grey screen
					 */
					DefaultShader?.Deactivate();
				}
				catch
				{
					// ignored
					SilkNet.SilkGl.Context?.GetError();
				}

			}

			if (DefaultShader == null)
			{
				// Shader failed to load, but no exception
				currentHost.AddMessage(MessageType.Error, false, "Initializing the default shaders failed.");
			}

            Background = new Background(this);
			Sky = new RealisticSky(this);
			Fog = new Fog(this);
			OpenGlString = new OpenGlString(this); //text shader shares the rectangle fragment shader
			TextureManager = new TextureManager(currentHost, this);
			Cube = new Cube(this);
			Rectangle = new Rectangle(this);
			Particle = new Particle(this);
			Loading = new Loading(this);
			Keys = new Keys(this);
			MotionBlur = new MotionBlur(this);
			Upscaler = new Upscaler(this);

			StaticObjectStates = new List<ObjectState>();
			DynamicObjectStates = new List<ObjectState>();
			VisibleObjects = new VisibleObjectLibrary(this);
			whitePixel = new Texture(new Texture(1, 1, PixelFormat.RGBAlpha, new byte[] {255, 255, 255, 255}, (Color24[])null));
			Silk.NET.OpenGL.GL glInit = SilkNet.SilkGl.Context;
			if (glInit != null)
			{
				nullDepthMap = (int)glInit.GenTexture();
				glInit.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)nullDepthMap);
				unsafe
				{
					glInit.TexImage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, 0, Silk.NET.OpenGL.InternalFormat.DepthComponent16, 1, 1, 0, Silk.NET.OpenGL.PixelFormat.DepthComponent, Silk.NET.OpenGL.PixelType.UnsignedShort, (void*)IntPtr.Zero);
				}
				glInit.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureCompareMode, (int)Silk.NET.OpenGL.TextureCompareMode.CompareRefToTexture);
				glInit.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)Silk.NET.OpenGL.TextureMinFilter.Nearest);
				glInit.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)Silk.NET.OpenGL.TextureMagFilter.Nearest);
				glInit.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, 0);
				glInit.ClearColor(currentOptions.ClearColor.R * inv255, currentOptions.ClearColor.G * inv255, currentOptions.ClearColor.B * inv255, 1.0f);
				glInit.Clear(Silk.NET.OpenGL.ClearBufferMask.ColorBufferBit | Silk.NET.OpenGL.ClearBufferMask.DepthBufferBit);
			}
			SilkNet.SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.DepthTest);
			SilkNet.SilkGl.Context?.DepthFunc(Silk.NET.OpenGL.DepthFunction.Lequal);
			SetBlendFunc(Silk.NET.OpenGL.BlendingFactor.SrcAlpha, Silk.NET.OpenGL.BlendingFactor.OneMinusSrcAlpha);
			if (currentOptions.ForceForwardsCompatibleContext == false)
			{
				// not valid with a forwards compatible context, so don't generate spurious error
				SilkNet.SilkGl.Context?.Hint((Silk.NET.OpenGL.GLEnum)0x0B65, (Silk.NET.OpenGL.GLEnum)0x1101); // GL_FOG_HINT / GL_FASTEST
				SilkNet.SilkGl.Context?.Hint((Silk.NET.OpenGL.GLEnum)0x0C50, (Silk.NET.OpenGL.GLEnum)0x1101); // GL_PERSPECTIVE_CORRECTION_HINT
				SilkNet.SilkGl.Context?.Hint((Silk.NET.OpenGL.GLEnum)0x8191, (Silk.NET.OpenGL.GLEnum)0x1102); // GL_GENERATE_MIPMAP_HINT / GL_NICEST
				SilkNet.SilkGl.Context?.Disable((Silk.NET.OpenGL.GLEnum)0x0B50); // GL_LIGHTING - no Silk EnableCap member
				SilkNet.SilkGl.Context?.Disable((Silk.NET.OpenGL.GLEnum)0x0BD6); // GL_FOG - no Silk EnableCap member
				SilkNet.SilkGl.Context?.Hint((Silk.NET.OpenGL.GLEnum)0x0C52, (Silk.NET.OpenGL.GLEnum)0x1101); // GL_LINE_SMOOTH_HINT
				SilkNet.SilkGl.Context?.Hint((Silk.NET.OpenGL.GLEnum)0x0C51, (Silk.NET.OpenGL.GLEnum)0x1101); // GL_POINT_SMOOTH_HINT
				SilkNet.SilkGl.Context?.Hint((Silk.NET.OpenGL.GLEnum)0x0C53, (Silk.NET.OpenGL.GLEnum)0x1101); // GL_POLYGON_SMOOTH_HINT
			}

			ApplyCullFace(true);
			SilkNet.SilkGl.Context?.CullFace(Silk.NET.OpenGL.GLEnum.Front);
			SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.Dither);

			if (currentHost.Platform == HostPlatform.MicrosoftWindows || currentHost.Platform == HostPlatform.WINE)
			{
				// n.b. ReShade only relevant on Windows / WINE
				// ReSharper disable once PossibleNullReferenceException
				string openGLdll = Path.CombineFile(Path.GetDirectoryName(Assembly.GetEntryAssembly().Location), "opengl32.dll");

				if (File.Exists(openGLdll))
				{
					FileVersionInfo glVersionInfo = FileVersionInfo.GetVersionInfo(openGLdll);
					if (glVersionInfo.ProductName == @"ReShade")
					{
						ReShadeInUse = true;
					}
				}
			}

			// icons for use in GL menus
			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("Menu"), "keyboard.png"), TextureParameters.NoChange, out KeyboardTexture);
			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("Menu"), "gamepad.png"), TextureParameters.NoChange, out GamepadTexture);
			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("Menu"), "xbox.png"), TextureParameters.NoChange, out XInputTexture);
			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("Menu"), "zuki.png"), TextureParameters.NoChange, out MasconTexture);
			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("Menu"), "joystick.png"), TextureParameters.NoChange, out JoystickTexture);
			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("Menu"), "raildriver.png"), TextureParameters.NoChange, out RailDriverTexture);
			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder(), "Cursors\\Symbols\\navigation_w.png"), TextureParameters.NoChange, out SidebarCollapseTexture);
			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder(), "Cursors\\Symbols\\navigation_e.png"), TextureParameters.NoChange, out SidebarExpandTexture);
			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder(), "Cursors\\Symbols\\rotate_ccw.png"), TextureParameters.NoChange, out PassResetTexture);
			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder(), "Cursors\\Symbols\\resize_horizontal.png"), TextureParameters.NoChange, out PassReorderTexture);
			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder(), "Cursors\\Symbols\\navigation_s.png"), TextureParameters.NoChange, out PassChevronDownTexture);

			Lighting.Initialize();
			Shadows.Initialize();

			Compositor = new Compositor(this);
			Compositor.Initialize();
        }

		/// <summary>
		/// Call this when the user changes shadow settings at runtime
		/// (e.g. from an in-game options menu). This will recreate
		/// GPU resources to match the new settings.
		/// </summary>
		public void ReloadShadowSettings()
		{
			fileSystem.AppendToLogFile("[CSM] Reloading shadow settings from options...");
			Shadows.Initialize();
		}

		/// <summary>Deinitializes the renderer</summary>
		public void DeInitialize()
		{
			// Release GL objects while the context is still alive.
			Compositor?.Dispose();
			pbrMaterialBuffer?.Dispose();
			pbrMaterialBuffer = null;
			UniformBufferStore.DisposeAll();
			// Flush caches while the GL context is alive. Don't dispose GameWindow here: this runs from
			// OnClosing inside Run(), and disposing it mid-loop throws ObjectDisposedException.
			try
			{
				TextureManager?.UnloadAllTextures(false);
			}
			catch
			{
				// Ignored - best effort cleanup during shutdown
			}
			try
			{
				currentHost?.ClearObjectCaches();
				currentHost?.ClearErrors();
			}
			catch
			{
				// Ignored - best effort cleanup during shutdown
			}
			if (nullDepthMap != 0)
			{
				SilkNet.SilkGl.Context?.DeleteTexture((uint)nullDepthMap);
				nullDepthMap = 0;
			}
			if (identityMatrixBuffer != 0)
			{
				SilkNet.SilkGl.Context?.DeleteBuffer((uint)identityMatrixBuffer);
				identityMatrixBuffer = 0;
			}
			Upscaler?.Dispose();
			// terminate spinning thread
			VisibilityThreadShouldRun = false;
		}
		
		/// <summary>Binds the compositor's offscreen target. Call before drawing the scene.</summary>
		public void BeginFrame()
		{
			// Poll shaders compiling in the background instead of blocking when they are
			// first used. Deferred programs simply skip their draw until LinkReady is true.
			AbstractShader.FlushPendingLinks();
			Compositor?.BeginFrame(Screen.Width, Screen.Height);
		}

		/// <summary>Runs the post-processing chain and presents to the window. Call before SwapBuffers.</summary>
		public void EndFrame()
		{
			Compositor?.EndFrame();
		}

		/// <summary>Performs the CSM shadow depth rendering pass for all geometry.</summary>
		protected void PerformCSMShadowPass() => Shadows.RenderPass();

		/// <summary>Binds cascading shadow data to the default shader.</summary>
		protected void BindCSMToDefaultShader() => Shadows.Bind(DefaultShader);

		internal Silk.NET.OpenGL.PrimitiveType GetPrimitiveType(FaceFlags flags)
		{
			switch (flags & FaceFlags.FaceTypeMask)
			{
				case FaceFlags.Triangles: return Silk.NET.OpenGL.PrimitiveType.Triangles;
				case FaceFlags.TriangleStrip: return Silk.NET.OpenGL.PrimitiveType.TriangleStrip;
				case FaceFlags.Quads: return Silk.NET.OpenGL.PrimitiveType.Quads;
				// Silk's PrimitiveType has no QuadStrip/Polygon members; use the GL constants.
				case FaceFlags.QuadStrip: return (Silk.NET.OpenGL.PrimitiveType)0x0008; // GL_QUAD_STRIP
				default: return (Silk.NET.OpenGL.PrimitiveType)0x0009; // GL_POLYGON
			}
		}

		/// <summary>Performs cleanup of disposed resources</summary>
		public void ReleaseResources()
		{
			//Must remember to lock on the lists as the destructor is in a different thread
			lock (vaoToDelete)
			{
				foreach (int VAO in vaoToDelete)
				{
					Silk.NET.OpenGL.GL gl = SilkNet.SilkGl.Context;
					if (gl != null)
					{
						uint vaHandle = (uint)VAO;
						gl.DeleteVertexArrays(1, ref vaHandle);
					}
				}
				vaoToDelete.Clear();
			}

			lock (vboToDelete)
			{
				foreach (int VBO in vboToDelete)
				{
					SilkNet.SilkGl.Context?.DeleteBuffer((uint)VBO);
				}
				vboToDelete.Clear();
			}

			lock (iboToDelete)
			{
				foreach (int IBO in iboToDelete)
				{
					SilkNet.SilkGl.Context?.DeleteBuffer((uint)IBO);
				}
				iboToDelete.Clear();
			}
		}

		/// <summary>
		/// Performs a reset of OpenGL to the default state
		/// </summary>
		public virtual void ResetOpenGlState()
		{
			ApplyCullFace(true);
			SilkNet.SilkGl.Context?.CullFace(Silk.NET.OpenGL.GLEnum.Front);
			SetBlendFunc(Silk.NET.OpenGL.BlendingFactor.SrcAlpha, Silk.NET.OpenGL.BlendingFactor.OneMinusSrcAlpha);
			UnsetBlendFunc();
			SilkNet.SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.DepthTest);
			SilkNet.SilkGl.Context?.DepthFunc(Silk.NET.OpenGL.DepthFunction.Lequal);
			SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthClamp);
			SilkNet.SilkGl.Context?.DepthMask(true);
			SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Greater, 0.9f);
		}

		public void PushMatrix(MatrixMode Mode)
		{
			switch (Mode)
			{
				case MatrixMode.Modelview:
					viewMatrixList.Add(CurrentViewMatrix);
					break;
				case MatrixMode.Projection:
					projectionMatrixList.Add(CurrentProjectionMatrix);
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(Mode), Mode, null);
			}
		}

		public void PopMatrix(MatrixMode Mode)
		{
			switch (Mode)
			{
				case MatrixMode.Modelview:
					CurrentViewMatrix = viewMatrixList.Last();
					viewMatrixList.RemoveAt(viewMatrixList.Count - 1);
					break;
				case MatrixMode.Projection:
					CurrentProjectionMatrix = projectionMatrixList.Last();
					projectionMatrixList.RemoveAt(projectionMatrixList.Count - 1);
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(Mode), Mode, null);
			}
		}

		public void Reset()
		{
			currentHost.ClearAnimatedObjectCache();
			currentHost.PruneStaleStaticObjects();
			TextureManager.UnloadAllTextures(true);
			VisibleObjects.Clear();
		}

		public int CreateStaticObject(StaticObject Prototype, Vector3 Position, Transformation WorldTransformation, Transformation LocalTransformation, ObjectDisposalMode AccurateObjectDisposal, ObjectCreationParameters Parameters, double BlockLength)
		{
			Matrix4D Rotate = (Matrix4D)new Transformation(LocalTransformation ?? Transformation.NullTransformation, WorldTransformation);
			return CreateStaticObject(Position, Prototype, LocalTransformation, Rotate, AccurateObjectDisposal, Parameters, BlockLength);
		}

		public int CreateStaticObject(Vector3 Position, StaticObject Prototype, Transformation LocalTransformation, Matrix4D Rotate, ObjectDisposalMode AccurateObjectDisposal, ObjectCreationParameters Parameters, double BlockLength)
		{
			if (Prototype == null)
			{
				return -1;
			}

			Matrix4D Translate = Matrix4D.CreateTranslation(Position.X, Position.Y, -Position.Z);

			if (Prototype.Mesh.Faces.Length == 0)
			{
				//Null object- Waste of time trying to calculate anything for these
				return -1;
			}

			float startingDistance = float.MaxValue;
			float endingDistance = float.MinValue;

			if (AccurateObjectDisposal == ObjectDisposalMode.Accurate)
			{
				foreach (VertexTemplate vertex in Prototype.Mesh.Vertices)
				{
					Vector3 Coordinates = new Vector3(vertex.Coordinates);
					Coordinates.Rotate(LocalTransformation ?? Transformation.NullTransformation);

					if (Coordinates.Z < startingDistance)
					{
						startingDistance = (float)Coordinates.Z;
					}

					if (Coordinates.Z > endingDistance)
					{
						endingDistance = (float)Coordinates.Z;
					}
				}

				startingDistance += (float)Parameters.AccurateObjectDisposalZOffset;
				endingDistance += (float)Parameters.AccurateObjectDisposalZOffset;
			}

			const double minBlockLength = 20.0;

			if (BlockLength < minBlockLength)
			{
				BlockLength *= Math.Ceiling(minBlockLength / BlockLength);
			}

			switch (AccurateObjectDisposal)
			{
				case ObjectDisposalMode.Accurate:
					startingDistance += (float)Parameters.TrackPosition;
					endingDistance += (float)Parameters.TrackPosition;
					double z = BlockLength * Math.Floor(Parameters.TrackPosition / BlockLength);
					Parameters.StartingDistance = Math.Min(z - BlockLength, startingDistance);
					Parameters.EndingDistance = Math.Max(z + 2.0 * BlockLength, endingDistance);
					startingDistance = (float)(BlockLength * Math.Floor(Parameters.StartingDistance / BlockLength));
					endingDistance = (float)(BlockLength * Math.Ceiling(Parameters.EndingDistance / BlockLength));
					break;
				case ObjectDisposalMode.Legacy:
					startingDistance = (float)Parameters.StartingDistance;
					endingDistance = (float)Parameters.EndingDistance;
					break;
				case ObjectDisposalMode.Mechanik:
					startingDistance = (float)Parameters.StartingDistance;
					endingDistance = (float)Parameters.EndingDistance + 1500;
					if (startingDistance < 0)
					{
						startingDistance = 0;
					}
					break;
			}
			StaticObjectStates.Add(new ObjectState
			{
				Prototype = Prototype,
				Translation = Translate,
				Rotate = Rotate,
				StartingDistance = startingDistance,
				EndingDistance = endingDistance,
				WorldPosition = Position,
				DisableShadowCasting = Parameters.DisableShadowCasting
			});
			
			foreach (MeshFace face in Prototype.Mesh.Faces)
			{
				switch (face.Flags & FaceFlags.FaceTypeMask)
				{
					case FaceFlags.Triangles:
						InfoTotalTriangles++;
						break;
					case FaceFlags.TriangleStrip:
						InfoTotalTriangleStrip++;
						break;
					case FaceFlags.Quads:
						InfoTotalQuads++;
						break;
					case FaceFlags.QuadStrip:
						InfoTotalQuadStrip++;
						break;
					case FaceFlags.Polygon:
						InfoTotalPolygon++;
						break;
				}
			}

			return StaticObjectStates.Count - 1;
		}

		public void CreateDynamicObject(ref ObjectState internalObject)
		{
			if (internalObject == null)
			{
				internalObject = new ObjectState( new StaticObject(currentHost));
			}

			internalObject.Prototype.Dynamic = true;

			DynamicObjectStates.Add(internalObject);
		}

		/// <summary>Initializes the visibility of all objects within the game world</summary>
		/// <remarks>If the new renderer is enabled, this must be run in a thread processing an openGL context in order to successfully create
		/// the required VAO objects</remarks>
		public void InitializeVisibility()
		{
			for (int i = 0; i < StaticObjectStates.Count; i++)
			{
				VAOExtensions.CreateOrUpdateVAO(StaticObjectStates[i].Prototype.Mesh, false, DefaultShader.VertexLayout, this);
				/*
				 * n.b.
				 * Only create the actual matrix buffer at first frame render time
				 * I can't find why at the minute, but Object Viewer otherwise doesn't show them, and attempting
				 * to retrieve previously set matricies from the shader shows all zeros
				 *
				 * Probably a timing issue, but it works doing it that way :/
				 */
			}
			for (int i = 0; i < DynamicObjectStates.Count; i++)
			{
				VAOExtensions.CreateOrUpdateVAO(DynamicObjectStates[i].Prototype.Mesh, false, DefaultShader.VertexLayout, this);
			}
            ObjectsSortedByStart = StaticObjectStates.Select((x, i) => new { Index = i, Distance = x.StartingDistance }).OrderBy(x => x.Distance).Select(x => x.Index).ToArray();
			ObjectsSortedByEnd = StaticObjectStates.Select((x, i) => new { Index = i, Distance = x.EndingDistance }).OrderBy(x => x.Distance).Select(x => x.Index).ToArray();
			ObjectsSortedByStartPointer = 0;
			ObjectsSortedByEndPointer = 0;
			
			if (currentOptions.ObjectDisposalMode == ObjectDisposalMode.QuadTree)
			{
				foreach (ObjectState state in StaticObjectStates)
				{
					VisibleObjects.quadTree.Add(state, Orientation3.Default);
				}
				VisibleObjects.quadTree.Initialize(currentOptions.QuadTreeLeafSize);
				UpdateQuadTreeVisibility();
			}
			else
			{
				double p = CameraTrackFollower.TrackPosition + Camera.Alignment.Position.Z;
				foreach (ObjectState state in StaticObjectStates.Where(recipe => recipe.StartingDistance <= p + Camera.ForwardViewingDistance && recipe.EndingDistance >= p - Camera.BackwardViewingDistance))
				{
					VisibleObjects.ShowObject(state, ObjectType.Static);
				}
			}
		}

		/// <summary>CPU-only half of <see cref="InitializeVisibility"/> for headless
		/// (Vulkan) hosts: sorts static states by track distance and performs the
		/// initial visibility pass, without creating any VAOs (no GL context).</summary>
		public void InitializeVisibilityCpuOnly()
		{
			if (VisibleObjects == null || StaticObjectStates == null)
			{
				return;
			}
			ObjectsSortedByStart = StaticObjectStates.Select((x, i) => new { Index = i, Distance = x.StartingDistance }).OrderBy(x => x.Distance).Select(x => x.Index).ToArray();
			ObjectsSortedByEnd = StaticObjectStates.Select((x, i) => new { Index = i, Distance = x.EndingDistance }).OrderBy(x => x.Distance).Select(x => x.Index).ToArray();
			ObjectsSortedByStartPointer = 0;
			ObjectsSortedByEndPointer = 0;

			if (currentOptions.ObjectDisposalMode == ObjectDisposalMode.QuadTree)
			{
				foreach (ObjectState state in StaticObjectStates)
				{
					VisibleObjects.quadTree.Add(state, Orientation3.Default);
				}
				VisibleObjects.quadTree.Initialize(currentOptions.QuadTreeLeafSize);
				UpdateQuadTreeVisibility();
			}
			else
			{
				double p = (CameraTrackFollower != null ? CameraTrackFollower.TrackPosition : 0.0) + Camera.Alignment.Position.Z;
				foreach (ObjectState state in StaticObjectStates.Where(recipe => recipe.StartingDistance <= p + Camera.ForwardViewingDistance && recipe.EndingDistance >= p - Camera.BackwardViewingDistance))
				{
					VisibleObjects.ShowObject(state, ObjectType.Static);
				}
			}
		}

		private VisibilityUpdate updateVisibility;
		/// <summary>The lock to be held whilst visibility updates or loading operations are in progress</summary>
		public object VisibilityUpdateLock = new object();
		
		public bool VisibilityThreadShouldRun = true;

		public Thread VisibilityThread;

		private void RunVisibiliityThread()
		{
			while (VisibilityThreadShouldRun)
			{
				lock (VisibilityUpdateLock)
				{
					if (updateVisibility != VisibilityUpdate.None && CameraTrackFollower != null)
					{
						UpdateVisibility(CameraTrackFollower.TrackPosition + Camera.Alignment.Position.Z);
					}
				}

				if (updateVisibility == VisibilityUpdate.None)
				{
					Thread.Sleep(100);
				}
			}
		}

		public void UpdateVisibility(bool force)
		{
			updateVisibility = force ? VisibilityUpdate.Force : VisibilityUpdate.Normal;
		}

		private void UpdateVisibility(double trackPosition)
		{
			if (currentOptions.ObjectDisposalMode == ObjectDisposalMode.QuadTree)
			{
				UpdateQuadTreeVisibility();
			}
			else
			{
				if (updateVisibility == VisibilityUpdate.Normal)
				{
					UpdateLegacyVisibility(trackPosition);
				}
				else
				{
					/*
					 * The original visibility algorithm fails to handle correctly cases where the
					 * camera angle is rotated, but the track position does not change
					 *
					 * Horrible kludge...
					 */
					UpdateLegacyVisibility(trackPosition + 0.01);
					UpdateLegacyVisibility(trackPosition - 0.01);
				}
				
			}

			updateVisibility = VisibilityUpdate.None;
		}

		private void UpdateQuadTreeVisibility()
		{
			if (VisibleObjects == null || VisibleObjects.quadTree == null)
			{
				Thread.Sleep(10);
				return;
			}
			Camera.UpdateQuadTreeLeaf();
		}

		private void UpdateLegacyVisibility(double trackPosition)
		{
			if (ObjectsSortedByStart == null || ObjectsSortedByStart.Length == 0 || StaticObjectStates.Count == 0)
			{
				return;
			}
			double d = trackPosition - LastUpdatedTrackPosition;
			int n = ObjectsSortedByStart.Length;
			double p = CameraTrackFollower.TrackPosition + Camera.Alignment.Position.Z;

			if (d < 0.0)
			{
				if (ObjectsSortedByStartPointer >= n)
				{
					ObjectsSortedByStartPointer = n - 1;
				}

				if (ObjectsSortedByEndPointer >= n)
				{
					ObjectsSortedByEndPointer = n - 1;
				}

				// dispose
				while (ObjectsSortedByStartPointer >= 0)
				{
					int o = ObjectsSortedByStart[ObjectsSortedByStartPointer];

					if (StaticObjectStates[o].StartingDistance > p + Camera.ForwardViewingDistance)
					{
						VisibleObjects.HideObject(StaticObjectStates[o]);
						ObjectsSortedByStartPointer--;
					}
					else
					{
						break;
					}
				}

				// introduce
				while (ObjectsSortedByEndPointer >= 0)
				{
					int o = ObjectsSortedByEnd[ObjectsSortedByEndPointer];

					if (StaticObjectStates[o].EndingDistance >= p - Camera.BackwardViewingDistance)
					{
						if (StaticObjectStates[o].StartingDistance <= p + Camera.ForwardViewingDistance)
						{
							VisibleObjects.ShowObject(StaticObjectStates[o], ObjectType.Static);
						}

						ObjectsSortedByEndPointer--;
					}
					else
					{
						break;
					}
				}
			}
			else if (d > 0.0)
			{
				if (ObjectsSortedByStartPointer < 0)
				{
					ObjectsSortedByStartPointer = 0;
				}

				if (ObjectsSortedByEndPointer < 0)
				{
					ObjectsSortedByEndPointer = 0;
				}

				// dispose
				while (ObjectsSortedByEndPointer < n)
				{
					int o = ObjectsSortedByEnd[ObjectsSortedByEndPointer];

					if (StaticObjectStates[o].EndingDistance < p - Camera.BackwardViewingDistance)
					{
						VisibleObjects.HideObject(StaticObjectStates[o]);
						ObjectsSortedByEndPointer++;
					}
					else
					{
						break;
					}
				}
				n = ObjectsSortedByStart.Length;

				// introduce
				while (ObjectsSortedByStartPointer < n)
				{
					int o = ObjectsSortedByStart[ObjectsSortedByStartPointer];

					if (StaticObjectStates[o].StartingDistance <= p + Camera.ForwardViewingDistance)
					{
						if (StaticObjectStates[o].EndingDistance >= p - Camera.BackwardViewingDistance)
						{
							VisibleObjects.ShowObject(StaticObjectStates[o], ObjectType.Static);
						}

						ObjectsSortedByStartPointer++;
					}
					else
					{
						break;
					}
				}
			}

			LastUpdatedTrackPosition = trackPosition;
		}

		public void UpdateViewingDistances(double backgroundImageDistance)
		{
			double f = Math.Atan2(CameraTrackFollower.WorldDirection.Z, CameraTrackFollower.WorldDirection.X);
			double c = Math.Atan2(Camera.AbsoluteDirection.Z, Camera.AbsoluteDirection.X) - f;
			if (c < -Math.PI)
			{
				c += 2.0 * Math.PI;
			}
			else if (c > Math.PI)
			{
				c -= 2.0 * Math.PI;
			}

			double a0 = c - 0.5 * Camera.HorizontalViewingAngle;
			double a1 = c + 0.5 * Camera.HorizontalViewingAngle;
			double max;
			if (a0 <= 0.0 && a1 >= 0.0)
			{
				max = 1.0;
			}
			else
			{
				double c0 = Math.Cos(a0);
				double c1 = Math.Cos(a1);
				max = c0 > c1 ? c0 : c1;
				if (max < 0.0) max = 0.0;
			}

			double min;
			if (a0 <= -Math.PI || a1 >= Math.PI)
			{
				min = -1.0;
			}
			else
			{
				double c0 = Math.Cos(a0);
				double c1 = Math.Cos(a1);
				min = c0 < c1 ? c0 : c1;
				if (min > 0.0) min = 0.0;
			}

			double d = backgroundImageDistance + Camera.ExtraViewingDistance;
			Camera.ForwardViewingDistance = d * max;
			Camera.BackwardViewingDistance = -d * min;
			updateVisibility = VisibilityUpdate.Force;
		}

		/// <summary>Determines the maximum Anisotropic filtering level the system supports</summary>
		public void DetermineMaxAFLevel()
		{
			if (currentHost.Platform == HostPlatform.AppleOSX)
			{
				// Calling GL.GetString in this manner seems to be crashing the OS-X driver (No idea, but probably OpenTK....)
				// As we only support newer Intel Macs, 16x AF is safe
				currentOptions.AnisotropicFilteringMaximum = 16;
				return;
			}
			
			string[] Extensions;
			try
			{
				// glGetString(GL_EXTENSIONS) returns null on core/forward-compatible
				// contexts (and when no context is current); the GL_INVALID_ENUM check
				// below handles the core case, so fall back to an empty list here
				// instead of dereferencing the null string.
				string extensionsString = SilkNet.SilkGl.Context?.GetStringS(Silk.NET.OpenGL.StringName.Extensions);
				Extensions = extensionsString != null
					? extensionsString.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
					: new string[0];
				Silk.NET.OpenGL.GLEnum error = SilkNet.SilkGl.Context?.GetError() ?? Silk.NET.OpenGL.GLEnum.NoError;
				if ((int)error == 0x0500) // GL_INVALID_ENUM
				{
					// Doing this on a forward compatible GL context fails with invalid enum
					currentOptions.AnisotropicFilteringMaximum = 16;
					return;
				}
			}
			catch
			{
				currentOptions.AnisotropicFilteringMaximum = 0;
				currentOptions.AnisotropicFilteringLevel = 0;
				return;
			}
			currentOptions.AnisotropicFilteringMaximum = 0;

			foreach (string extension in Extensions)
			{
				if (string.Compare(extension, "GL_EXT_texture_filter_anisotropic", StringComparison.OrdinalIgnoreCase) == 0)
				{
					// GL_MAX_TEXTURE_MAX_ANISOTROPHIC_EXT (0x84FE) - no Silk ExtTextureFilterAnisotropic type.
					float n = SilkNet.SilkGl.Context != null ? SilkNet.SilkGl.Context.GetFloat((Silk.NET.OpenGL.GLEnum)0x84FE) : 0f;
					int MaxAF = (int)Math.Round(n);

					if (MaxAF != currentOptions.AnisotropicFilteringMaximum)
					{
						currentOptions.AnisotropicFilteringMaximum = (int)Math.Round(n);
					}
					break;
				}
			}

			if (currentOptions.AnisotropicFilteringMaximum <= 0)
			{
				currentOptions.AnisotropicFilteringMaximum = 0;
				currentOptions.AnisotropicFilteringLevel = 0;
			}
			else if (currentOptions.AnisotropicFilteringLevel == 0 && currentOptions.AnisotropicFilteringMaximum > 0)
			{
				currentOptions.AnisotropicFilteringLevel = currentOptions.AnisotropicFilteringMaximum;
			}
			else if (currentOptions.AnisotropicFilteringLevel > currentOptions.AnisotropicFilteringMaximum)
			{
				currentOptions.AnisotropicFilteringLevel = currentOptions.AnisotropicFilteringMaximum;
			}
		}
		
		/// <summary>Updates the openGL viewport</summary>
		/// <param name="mode">The viewport change mode</param>
		public void UpdateViewport(ViewportChangeMode mode)
		{
			switch (mode)
			{
				case ViewportChangeMode.ChangeToScenery:
					CurrentViewportMode = ViewportMode.Scenery;
					break;
				case ViewportChangeMode.ChangeToCab:
					CurrentViewportMode = ViewportMode.Cab;
					break;
			}

			UpdateViewport(Screen.Width, Screen.Height);
		}

		/// <summary>
		/// Applies the GL viewport for the current rendering phase:
		/// the low-resolution scene size while the upscaler's scene pass is
		/// active, or the native window size otherwise.
		/// </summary>
		public void UpdateGlViewport()
		{
			if (Upscaler != null && Upscaler.ScenePhaseActive)
			{
				SilkNet.SilkGl.Context?.Viewport(0, 0, (uint)Upscaler.SceneWidth, (uint)Upscaler.SceneHeight);
			}
			else
			{
				SilkNet.SilkGl.Context?.Viewport(0, 0, (uint)Screen.Width, (uint)Screen.Height);
			}
		}

		/// <summary>
		/// Re-binds the active scene framebuffer when a subsystem (e.g. the shadow pass) has
		/// reset the framebuffer binding. This covers both the upscaler's low-resolution target
		/// and the compositor's offscreen target; otherwise depth-based effects such as AO read
		/// an empty depth texture whenever the spatial upscaler is off.
		/// </summary>
		public void RebindSceneTarget()
		{
			if (Upscaler != null)
			{
				Upscaler.RebindTarget();
			}
			Compositor?.RebindSceneTarget();
		}

		/// <summary>Whether the blend stage is currently enabled</summary>
		public bool IsBlendEnabled()
		{
			return blendEnabled;
		}

		/// <summary>The current blend source factor</summary>
		public Silk.NET.OpenGL.BlendingFactor GetBlendSrcFactor()
		{
			return blendSrcFactor;
		}

		/// <summary>The current blend destination factor</summary>
		public Silk.NET.OpenGL.BlendingFactor GetBlendDestFactor()
		{
			return blendDestFactor;
		}

		protected virtual void UpdateViewport(int Width, int Height)
		{
			Screen.Width = Width;
			Screen.Height = Height;
			UpdateGlViewport();

			Screen.AspectRatio = Screen.Width / (double)Screen.Height;
			Camera.HorizontalViewingAngle = 2.0 * Math.Atan(Math.Tan(0.5 * Camera.VerticalViewingAngle) * Screen.AspectRatio);
			double nearClip = Math.Max(0.01, currentOptions.NearClipBase);
			SceneNear = (float)nearClip;
			SceneFar = (float)currentOptions.ViewingDistance;
			CurrentProjectionMatrix = Matrix4D.CreatePerspectiveFieldOfView(Camera.VerticalViewingAngle, Screen.AspectRatio, nearClip, currentOptions.ViewingDistance);
		}

		public void ResetShader(Shader shader)
		{
#if DEBUG
			if (!ReShadeInUse)
			{
				lastError = SilkNet.SilkGl.Context?.GetError() ?? Silk.NET.OpenGL.GLEnum.NoError;

				if ((int)lastError != 0 && lastError != lastReportedError)
				{
					// Report the error once per distinct code instead of throwing:
					// throwing here killed the process with nothing at all written to
					// disk, which made GL state bugs impossible to diagnose from a
					// user report (see RouteViewer event markers hanging / vanishing)
					lastReportedError = lastError;
					const string message = "OpenGL error detected whilst resetting shader state: ";
					try
					{
						fileSystem?.AppendToLogFile(message + lastError);
					}
					catch
					{
						// ignored- logging must never be able to throw
					}
					currentHost.AddMessage(MessageType.Warning, false, message + lastError);
				}
			}
#endif

			shader.SetCurrentProjectionMatrix(Matrix4D.Identity);
			shader.SetCurrentModelViewMatrix(Matrix4D.Identity);
			shader.SetCurrentTextureMatrix(Matrix4D.Identity);
			shader.SetIsLight(false);
			shader.SetLightPosition(Vector3.Zero);
			shader.SetLightAmbient(Color24.White);
			shader.SetLightDiffuse(Color24.White);
			shader.SetLightSpecular(Color24.White);
			shader.SetLightModel(Lighting.LightModel);
			shader.SetMaterialAmbient(Color24.White);
			shader.SetMaterialDiffuse(Color24.White);
			shader.SetMaterialSpecular(Color24.White);
			shader.SetMaterialEmission(Color24.White);
			lastColor = Color32.White;
			shader.SetMaterialShininess(1.0f);
			shader.SetFog(false);
			shader.DisableTexturing();
			shader.SetTexture(0);
			shader.SetBrightness(1.0f);
			shader.SetOpacity(1.0f);
			shader.SetObjectIndex(0);
			shader.SetAlphaTest(false);
		}

		public void SetBlendFunc()
		{
			SetBlendFunc(blendSrcFactor, blendDestFactor);
		}

		public void SetBlendFunc(Silk.NET.OpenGL.BlendingFactor srcFactor, Silk.NET.OpenGL.BlendingFactor destFactor)
		{
			blendEnabled = true;
			blendSrcFactor = srcFactor;
			blendDestFactor = destFactor;
			ApplyBlendState(true, srcFactor, destFactor);
		}

		public void UnsetBlendFunc()
		{
			blendEnabled = false;
			ApplyBlendState(false, blendSrcFactor, blendDestFactor);
		}

		public void RestoreBlendFunc()
		{
			ApplyBlendState(blendEnabled, blendSrcFactor, blendDestFactor);
		}

		/// <summary>Specifies the OpenGL alpha function to perform</summary>
		public void SetAlphaFunc()
		{
			SetAlphaFunc(alphaFuncComparison, alphaFuncValue);
		}

		/// <summary>Specifies the OpenGL alpha function to perform</summary>
		/// <param name="comparison">The comparison to use</param>
		/// <param name="value">The value to compare</param>
		public void SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction comparison, float value)
		{
			alphaTestEnabled = true;
			alphaFuncComparison = comparison;
			alphaFuncValue = value;
			CurrentShader.SetAlphaTest(true);
			CurrentShader.SetAlphaFunction(comparison, value);
        }

		/// <summary>Disables OpenGL alpha testing</summary>
		public void UnsetAlphaFunc()
		{
			alphaTestEnabled = false;
			CurrentShader.SetAlphaTest(false);
        }

		/// <summary>Restores the OpenGL alpha function to it's previous state</summary>
		public void RestoreAlphaFunc()
		{
			if (alphaTestEnabled)
			{
				CurrentShader.SetAlphaTest(true);
				CurrentShader.SetAlphaFunction(alphaFuncComparison, alphaFuncValue);
            }
			else
			{
				CurrentShader.SetAlphaTest(false);
            }
		}

		/// <summary>Gets whether alpha-to-coverage may be used, i.e. multisampled rendering is active.</summary>
		/// <remarks>
		/// Alpha-to-coverage converts the fragment alpha into a per-sample coverage mask. This
		/// smooths the silhouettes of clipped (colour-keyed / binary alpha) textures without
		/// blending their colour against the transparent key colour. It has no effect when only
		/// one sample is present, which is harmless as nearest filtering already yields a
		/// strictly binary alpha there.
		/// </remarks>
		public bool AlphaToCoverageAvailable
		{
			get
			{
				int samples = 0;
				try
				{
					// GL_SAMPLES returns the sample count of the current draw framebuffer.
					// Queried every time rather than cached: the sample count changes when the
					// window is recreated or the antialiasing option is toggled, and a stale
					// value would permanently enable or disable alpha-to-coverage.
					samples = SilkNet.SilkGl.Context != null ? SilkNet.SilkGl.Context.GetInteger(Silk.NET.OpenGL.GetPName.Samples) : 0;
				}
				catch
				{
					samples = 0;
				}
				return samples > 1;
			}
		}

		/// <summary>
		/// Begins drawing clipped (alpha-tested) geometry with alpha-to-coverage enabled.
		/// </summary>
		/// <returns>
		/// A token to pass to <see cref="EndAlphaToCoverage"/>, or <c>false</c> if alpha-to-coverage
		/// is unavailable and nothing was changed.
		/// </returns>
		public bool BeginAlphaToCoverage()
		{
			if (!AlphaToCoverageAvailable)
			{
				return false;
			}

			alphaToCoveragePreviousAlphaTestEnabled = alphaTestEnabled;
			alphaToCoveragePreviousCompare = alphaFuncComparison;
			alphaToCoveragePreviousValue = alphaFuncValue;

			SilkNet.SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.SampleAlphaToCoverage);
			alphaToCoverageActive = true;
			CurrentShader.SetAlphaToCoverage(true);
			// With alpha-to-coverage, fragment alpha drives per-sample coverage directly, so the
			// hard alpha test must be removed: otherwise the bilinear-filtering ramp at the edge
			// of a clipped texture would be discarded before coverage is computed. Clipping of
			// fully clear texels is instead guaranteed by the discard in the sharpened
			// alpha-to-coverage path of the fragment shader.
			UnsetAlphaFunc();
			return true;
		}

		/// <summary>Ends alpha-to-coverage drawing started by <see cref="BeginAlphaToCoverage"/>.</summary>
		/// <param name="token">The token returned by <see cref="BeginAlphaToCoverage"/>.</param>
		public void EndAlphaToCoverage(bool token)
		{
			if (!token)
			{
				return;
			}

			SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.SampleAlphaToCoverage);
			alphaToCoverageActive = false;
			CurrentShader.SetAlphaToCoverage(false);

			if (alphaToCoveragePreviousAlphaTestEnabled)
			{
				SetAlphaFunc(alphaToCoveragePreviousCompare, alphaToCoveragePreviousValue);
			}
			else
			{
				UnsetAlphaFunc();
			}
		}

		/// <summary>
		/// Temporarily disables alpha-to-coverage for a draw that attenuates by blending rather
		/// than by coverage (e.g. cross-fading or nighttime textures). Applying coverage masking
		/// on top of blending would attenuate those fragments twice.
		/// </summary>
		/// <returns><c>true</c> if alpha-to-coverage was active and has been suspended; otherwise <c>false</c>.</returns>
		public bool SuspendAlphaToCoverage()
		{
			if (!alphaToCoverageActive)
			{
				return false;
			}

			SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.SampleAlphaToCoverage);
			alphaToCoverageActive = false;
			CurrentShader.SetAlphaToCoverage(false);
			return true;
		}

		/// <summary>Restores alpha-to-coverage after a call to <see cref="SuspendAlphaToCoverage"/> returned <c>true</c>.</summary>
		public void RestoreAlphaToCoverage()
		{
			SilkNet.SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.SampleAlphaToCoverage);
			alphaToCoverageActive = true;
			CurrentShader.SetAlphaToCoverage(true);
		}


		// Cached object state and matrices for shader drawing
		protected internal ObjectState lastObjectState;
		private Matrix4D lastModelMatrix;
		private Matrix4D lastModelViewMatrix;
		private bool sendToShader;

		/// <summary>Whether the environment upload has been attempted (success or failure)</summary>
		private bool environmentAttempted;

		/// <summary>Uniform buffer for PBR material data: persistent on GL 4.4+, BufferSubData on GL 4.1.</summary>
		private PersistentUniformBuffer pbrMaterialBuffer;
		// std140: 8 scalars at 0..7, padding 8..11, emissive vec3 at 12..14,
		// padding 15, specular vec3 at 16..18, padding 19.
		private readonly float[] pbrMaterialData = new float[20];

		/// <summary>Embedded HDR environments offered to PBR (resource names, same order as <see cref="IblEnvironmentNames"/>)</summary>
		public static readonly string[] IblEnvironmentResources =
		{
			"LibRender2.pine_picnic_1k.hdr",
			"LibRender2.studio_small_08_1k.hdr",
		};

		/// <summary>Display names for the embedded HDR environments (ObjectViewer lighting tab)</summary>
		public static readonly string[] IblEnvironmentNames =
		{
			"Pine Picnic (outdoor)",
			"Studio Small (indoor)",
		};

		/// <summary>Selected embedded HDR environment (index into <see cref="IblEnvironmentResources"/>). Session state, not persisted.</summary>
		public int IblEnvironmentIndex;

		/// <summary>Switches the IBL environment. The old GL texture is released and the new HDR loads lazily on the next PBR face.</summary>
		/// <remarks>Must be called from the UI thread: the GL work is marshalled to the render thread. Never throws.</remarks>
		/// <param name="index">Index into <see cref="IblEnvironmentResources"/></param>
		public void SwitchEnvironment(int index)
		{
			if (index < 0 || index >= IblEnvironmentResources.Length) return;
			if (index == IblEnvironmentIndex && IblEnvironment != null && IblEnvironment.IsReady) return;
			try
			{
				RunInRenderThread(() =>
				{
					IblEnvironmentIndex = index;
					if (IblEnvironment != null)
					{
						IblEnvironment.Dispose();
						IblEnvironment = null;
					}
					environmentAttempted = false;
				}, 2000);
			}
			catch
			{
				// Best-effort: worst case the old environment stays live
			}
		}

		/// <summary>Loads the selected HDR environment on first PBR use, then never again</summary>
		/// <remarks>Soft-fails to analytic-sun-only: IBL is garnish, never load-bearing.</remarks>
		private void EnsureIblEnvironment(Shader shader)
		{
			if (environmentAttempted) return;
			environmentAttempted = true;
			try
			{
				int index = IblEnvironmentIndex;
				if (index < 0 || index >= IblEnvironmentResources.Length) index = 0;
				Assembly assembly = Assembly.GetExecutingAssembly();
				using (Stream stream = assembly.GetManifestResourceStream(IblEnvironmentResources[index]))
				{
					if (stream == null) return;
					IblEnvironment = EnvironmentMap.TryLoad(stream);
				}
				if (IblEnvironment != null && IblEnvironment.IsReady)
				{
					shader.SetEnvMaxLod(IblEnvironment.MaxLod);
					shader.SetHasEnv(true);
				}
			}
			catch
			{
				IblEnvironment = null;
			}
		}

		/// <summary>Binds a PBR detail texture to a fixed unit, or white when absent (neutral for the BRDF)</summary>
		/// <returns>True when a real texture was bound</returns>
		private bool BindPBRTexture(Texture texture, Silk.NET.OpenGL.TextureUnit unit, OpenGlTextureWrapMode? wrapMode)
		{
			// TextureBinder uses glBindTextureUnit on GL 4.5+ and ActiveTexture+BindTexture on 4.1,
			// so the active unit is left alone on the fast path. It is reset once after the batch.
			int unitIndex = (int)unit - (int)Silk.NET.OpenGL.TextureUnit.Texture0;
			// On GL 4.1 LoadTextureInternal may bind the uploaded texture; make sure that
			// happens on the PBR unit rather than clobbering the albedo sampler on unit 0.
			if (!TextureBinder.DirectStateAccess)
			{
				SilkNet.SilkGl.Context?.ActiveTexture((Silk.NET.OpenGL.TextureUnit)(int)unit);
			}
			if (texture != null && currentHost.LoadTexture(ref texture, (OpenGlTextureWrapMode)wrapMode))
			{
				TextureBinder.Bind(unitIndex, texture.OpenGlTextures[(int)wrapMode].Name);
				return true;
			}
			currentHost.LoadTexture(ref whitePixel, OpenGlTextureWrapMode.ClampClamp);
			TextureBinder.Bind(unitIndex, whitePixel.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp].Name);
			return false;
		}

		/// <summary>Creates the shared PBR material UBO and pins it to binding point 2.</summary>
		private void EnsurePbrMaterialBuffer()
		{
			if (pbrMaterialBuffer != null)
			{
				return;
			}
			pbrMaterialBuffer = new PersistentUniformBuffer(Capabilities, pbrMaterialData.Length * sizeof(float), Silk.NET.OpenGL.BufferTargetARB.UniformBuffer);
			GlCore.BindBufferBase(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, 2, pbrMaterialBuffer.Handle);
		}

		/// <summary>
		/// Controls the batching of alpha (blended) faces:
		/// 0 - every alpha face is drawn individually,
		/// 1 - only faces whose blending cannot depend upon the draw order are batched,
		/// 2 - every batchable face is batched, at the cost of an approximate back to front order.
		/// </summary>
		public int OptionAlphaInstancing = 1;
		/// <summary>The number of primitive batches (draw calls) issued for opaque faces by the last call to RenderOpaqueFaces</summary>
		public int OpaqueDrawCalls;
		/// <summary>The number of primitive batches (draw calls) issued for alpha faces by the alpha pass of the current frame</summary>
		public int AlphaDrawCalls;
		/// <summary>The total number of draw calls issued by all shadow cascades of the current frame</summary>
		public int ShadowDrawCalls;
		/// <summary>
		/// Mean shadow draw calls over the last 16 frames. The staggered cascade cache redraws a
		/// different subset of cascades each frame, so the raw per-frame count alternates by design;
		/// this is the number to display when a steady figure is wanted.
		/// </summary>
		public int ShadowDrawCallsSmoothed;
		/// <summary>Shadow draw calls issued through the per-object fallback path</summary>
		public int ShadowFallbackDrawCalls;
		/// <summary>Shadow draw calls issued through the instanced batching path</summary>
		public int ShadowInstancedDrawCalls;
		/// <summary>The number of unique meshes contributing to the visible opaque faces</summary>
		public int OpaqueUniqueMeshes;
		/// <summary>The maximum number of instances drawn in a single instanced batch (must match the uInstanceMatricies array size in default.vert)</summary>
		private const int MaxInstancesPerBatch = 256;
		/// <summary>The OpenGL uniform buffer used to pass per-instance modelview matrices to the shader</summary>
		private int instanceMatrixBuffer;
		/// <summary>Scratch buffer holding the packed per-instance modelview matrices</summary>
		private readonly float[] instanceMatrixData = new float[MaxInstancesPerBatch * 16];

		// Reused scratch collections to avoid per-frame batching allocations.
		private readonly Dictionary<Mesh, List<ObjectState>> opaqueInstancesByMesh = new Dictionary<Mesh, List<ObjectState>>();
		private readonly Dictionary<Mesh, HashSet<ObjectState>> opaqueSeenByMesh = new Dictionary<Mesh, HashSet<ObjectState>>();
		private readonly Dictionary<Mesh, byte> opaqueBlendByMesh = new Dictionary<Mesh, byte>();
		private readonly HashSet<Mesh> opaqueIneligibleMeshes = new HashSet<Mesh>();
		private readonly Dictionary<Mesh, List<MeshFace>> opaqueBatchedFaces = new Dictionary<Mesh, List<MeshFace>>();
		private readonly Dictionary<Mesh, HashSet<int>> opaqueBatchedFaceIndices = new Dictionary<Mesh, HashSet<int>>();
		private readonly List<FaceState> opaqueFallbackFaces = new List<FaceState>();
		private readonly HashSet<Mesh> opaqueFallbackMeshes = new HashSet<Mesh>();

		private readonly Dictionary<Mesh, List<ObjectState>> alphaInstancesByMesh = new Dictionary<Mesh, List<ObjectState>>();
		private readonly Dictionary<Mesh, HashSet<ObjectState>> alphaSeenByMesh = new Dictionary<Mesh, HashSet<ObjectState>>();
		private readonly Dictionary<Mesh, byte> alphaBlendByMesh = new Dictionary<Mesh, byte>();
		private readonly HashSet<Mesh> alphaIneligibleMeshes = new HashSet<Mesh>();
		private readonly Dictionary<Mesh, AlphaBatch> alphaBatchesByMesh = new Dictionary<Mesh, AlphaBatch>();
		private readonly Dictionary<Mesh, HashSet<int>> alphaBatchedFaceIndices = new Dictionary<Mesh, HashSet<int>>();
		private readonly List<FaceState> alphaFallbackFaces = new List<FaceState>();
		private readonly List<AlphaBatch> alphaSortedBatches = new List<AlphaBatch>();
		// Batch objects and their instance buffers are reused across frames.
		private readonly List<AlphaBatch> alphaBatchPool = new List<AlphaBatch>();
		private int alphaBatchPoolUsed;

		private readonly Dictionary<Mesh, List<ObjectState>> shadowInstancesByMesh = new Dictionary<Mesh, List<ObjectState>>();
		private readonly Dictionary<Mesh, HashSet<ObjectState>> shadowSeenByMesh = new Dictionary<Mesh, HashSet<ObjectState>>();
		private readonly HashSet<ObjectState> shadowIneligibleInstances = new HashSet<ObjectState>();
		private readonly HashSet<ObjectState> shadowSeenInstances = new HashSet<ObjectState>();
		private readonly Dictionary<Mesh, List<MeshFace>> shadowBatchedFaces = new Dictionary<Mesh, List<MeshFace>>();
		private readonly Dictionary<Mesh, HashSet<int>> shadowBatchedFaceIndices = new Dictionary<Mesh, HashSet<int>>();
		private readonly List<FaceState> shadowFallbackFaces = new List<FaceState>();
		private readonly Dictionary<ObjectState, List<MeshFace>> shadowFallbackByObject = new Dictionary<ObjectState, List<MeshFace>>();
		private int identityMatrixBuffer;
		private readonly List<ShadowDrawRange> shadowDrawRanges = new List<ShadowDrawRange>();

		// Clear the contents of pooled per-mesh collections but keep the entries, so the List/HashSet
		// objects themselves are reused across frames instead of being reallocated every frame.
		private static void ClearValues<TKey, TValue>(Dictionary<TKey, List<TValue>> dict)
		{
			foreach (List<TValue> value in dict.Values)
			{
				value.Clear();
			}
		}

		private static void ClearValues<TKey, TValue>(Dictionary<TKey, HashSet<TValue>> dict)
		{
			foreach (HashSet<TValue> value in dict.Values)
			{
				value.Clear();
			}
		}

		private static readonly Comparison<AlphaBatch> AlphaBatchDistanceCompare = (a, b) => b.NearestDistance.CompareTo(a.NearestDistance);
		private static readonly Comparison<MeshFace> MeshFaceIboCompare = (a, b) => a.IboStartIndex.CompareTo(b.IboStartIndex);

		/// <summary>A contiguous run of faces in a mesh's index buffer which can be drawn in a single call.</summary>
		private struct ShadowDrawRange
		{
			public int Start;
			public int Count;
			public int Material;
			public FaceFlags Flags;
			// Depth-relevant material state; equal keys can share a draw call.
			public int Alpha;
			public MaterialFlags MaterialFlags;
			public object Texture;
			public OpenGlTextureWrapMode Wrap;
		}

		/// <summary>Merges faces into contiguous index ranges that share a draw call.</summary>
		private static void BuildShadowDrawRanges(Mesh mesh, List<MeshFace> faces, List<ShadowDrawRange> ranges)
		{
			ranges.Clear();
			if (faces == null || faces.Count == 0)
			{
				return;
			}
			faces.Sort(MeshFaceIboCompare);
			ShadowDrawRange current = default(ShadowDrawRange);
			bool haveCurrent = false;
			bool currentMergeable = false;
			for (int i = 0; i < faces.Count; i++)
			{
				MeshFace face = faces[i];
				if (face.Vertices.Length == 0)
				{
					continue;
				}
				// Only independent primitives (triangles/quads) can share a range.
				FaceFlags type = face.Flags & FaceFlags.FaceTypeMask;
				bool mergeable = type == FaceFlags.Triangles || type == FaceFlags.Quads;
				MeshMaterial material = mesh.Materials[face.Material];
				int alpha = material.Color.A;
				MaterialFlags matFlags = material.Flags & MaterialFlags.NoShadow;
				object tex = material.DaytimeTexture;
				OpenGlTextureWrapMode wrap = material.WrapMode ?? OpenGlTextureWrapMode.ClampClamp;
				int end = face.IboStartIndex + face.Vertices.Length;
				if (haveCurrent && currentMergeable && mergeable && current.Flags == face.Flags
					&& current.Alpha == alpha && current.MaterialFlags == matFlags
					&& current.Texture == tex && current.Wrap == wrap
					&& current.Start + current.Count == face.IboStartIndex)
				{
					current.Count = end - current.Start;
				}
				else
				{
					if (haveCurrent)
					{
						ranges.Add(current);
					}
					current = new ShadowDrawRange
					{
						Start = face.IboStartIndex,
						Count = face.Vertices.Length,
						Material = face.Material,
						Flags = face.Flags,
						Alpha = alpha,
						MaterialFlags = matFlags,
						Texture = tex,
						Wrap = wrap
					};
					currentMergeable = mergeable;
					haveCurrent = true;
				}
			}
			if (haveCurrent)
			{
				ranges.Add(current);
			}
		}

		/// <summary>Draws a face using the current shader</summary>
		/// <param name="state">The FaceState to draw</param>
		/// <param name="isDebugTouchMode">Whether debug touch mode</param>
		public void RenderFace(FaceState state, bool isDebugTouchMode = false)
		{
			RenderFace(CurrentShader as Shader, state.Object, state.Face, isDebugTouchMode);
		}

		/// <summary>Draws a face using the specified shader and matrices</summary>
		/// <param name="shader">The shader to use</param>
		/// <param name="state">The ObjectState to draw</param>
		/// <param name="face">The Face within the ObjectState</param>
		/// <param name="modelMatrix">The model matrix to use</param>
		/// <param name="modelViewMatrix">The model-view matrix to use</param>
		public void RenderFace(Shader shader, ObjectState state, MeshFace face, Matrix4D modelMatrix, Matrix4D modelViewMatrix)
		{
			lastModelMatrix = modelMatrix;
			lastModelViewMatrix = modelViewMatrix;
			sendToShader = true;
			RenderFace(shader, state, face, false, true);
		}

		/// <summary>Draws a face using the specified shader</summary>
		/// <param name="shader">The shader to use</param>
		/// <param name="state">The ObjectState to draw</param>
		/// <param name="face">The Face within the ObjectState</param>
		/// <param name="debugTouchMode">Whether debug touch mode</param>
		/// <param name="screenSpace">Used when a forced matrix, for items which are in screen space not camera space</param>
		public void RenderFace(Shader shader, ObjectState state, MeshFace face, bool debugTouchMode = false, bool screenSpace = false)
		{
			if ((state != lastObjectState || state.Prototype.Dynamic) && !screenSpace)
			{
				lastModelMatrix = state.ModelMatrix * Camera.TranslationMatrix;
				lastModelViewMatrix = lastModelMatrix * CurrentViewMatrix;
				sendToShader = true;
			}

			if (state.Prototype.Mesh.Vertices.Length < 1)
			{
				return;
			}

			MeshMaterial material = state.Prototype.Mesh.Materials[face.Material];
			VertexArrayObject VAO = (VertexArrayObject)state.Prototype.Mesh.VAO;

			if (lastVAO != VAO.handle)
			{
				VAO.Bind();
				lastVAO = VAO.handle;
			}

			ApplyCullFace(OptionBackFaceCulling && (face.Flags & FaceFlags.Face2Mask) == 0);

			// model matricies
			if (state.Matricies != null && state.Matricies.Length > 0 && state != lastObjectState)
			{
				// n.b. if buffer has no data in it (matricies are of zero length), attempting to bind generates an InvalidValue
				shader.SetCurrentAnimationMatricies(state);
#pragma warning disable CS0618
				GlCore.BindBufferBase(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, 0, state.MatrixBufferIndex);
#pragma warning restore CS0618
			}

			// matrix
			if (sendToShader)
			{
				shader.SetCurrentModelViewMatrix(lastModelViewMatrix);
				shader.SetCurrentTextureMatrix(state.TextureTranslation);
				sendToShader = false;
			}
			
			if (debugTouchMode)
			{
				SetWireFramePolygonMode(true);
			}
			
			// lighting
			shader.SetMaterialFlags(material.Flags);
			// When the compositor bypasses (no active effect) nothing tone-maps the HDR scene,
			// so the material shaders must display-encode themselves. Otherwise enabling an
			// effect suddenly adds a tone map and the whole image looks washed out.
			bool tonemapInShader = Compositor == null || !Compositor.Enabled || !Compositor.HasActivePass()
				|| (Upscaler != null && Upscaler.Active)
				|| Compositor.ColorMode != CompositorColorMode.HdrInternal;
			if (!ReferenceEquals(shader, lastTonemapShader) || tonemapInShader != lastTonemapInShader)
			{
				lastTonemapShader = shader;
				lastTonemapInShader = tonemapInShader;
				shader.SetTonemapInShader(tonemapInShader);
			}
			if (OptionLighting)
			{
				if (material.Color != lastColor)
				{
					shader.SetMaterialAmbient(material.Color);
					shader.SetMaterialDiffuse(material.Color);
					shader.SetMaterialSpecular((material.Flags & MaterialFlags.Specular) != 0 ? material.SpecularColor : material.Color);
				}
				if ((material.Flags & MaterialFlags.Emissive) != 0)
				{
					shader.SetMaterialEmission(material.EmissiveColor);
				}

				shader.SetMaterialShininess(1.0f);
			}
			else
			{
				if (material.Color != lastColor)
				{
					shader.SetMaterialAmbient(material.Color);
				}
			}

			lastColor = material.Color;
			Silk.NET.OpenGL.PrimitiveType drawMode;

			switch (face.Flags & FaceFlags.FaceTypeMask)
			{
				case FaceFlags.Triangles:
					drawMode = Silk.NET.OpenGL.PrimitiveType.Triangles;
					break;
				case FaceFlags.TriangleStrip:
					drawMode = Silk.NET.OpenGL.PrimitiveType.TriangleStrip;
					break;
				case FaceFlags.Quads:
					drawMode = Silk.NET.OpenGL.PrimitiveType.Quads;
					break;
				case FaceFlags.QuadStrip:
					drawMode = (Silk.NET.OpenGL.PrimitiveType)0x0008; // GL_QUAD_STRIP (no Silk member)
					break;
				default:
					drawMode = (Silk.NET.OpenGL.PrimitiveType)0x0009; // GL_POLYGON (no Silk member)
					break;
			}

			// blend factor
			float distanceFactor;
			if (material.GlowAttenuationData != 0)
			{
				distanceFactor = (float)Glow.GetDistanceFactor(lastModelMatrix, state.Prototype.Mesh.Vertices, ref face, material.GlowAttenuationData);
			}
			else
			{
				distanceFactor = 1.0f;
			}

			float blendFactor = inv255 * state.DaytimeNighttimeBlend + 1.0f - Lighting.OptionLightingResultingAmount;
			if (blendFactor > 1.0)
			{
				blendFactor = 1.0f;
			}

			// daytime polygon
			{
				// texture
				// ReSharper disable once PossibleInvalidOperationException
				if (material.DaytimeTexture != null && currentHost.LoadTexture(ref material.DaytimeTexture, (OpenGlTextureWrapMode)material.WrapMode))
				{
					if (LastBoundTexture != material.DaytimeTexture.OpenGlTextures[(int)material.WrapMode])
					{
						SilkNet.SilkGl.Context?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)
							material.DaytimeTexture.OpenGlTextures[(int)material.WrapMode].Name);
						LastBoundTexture = material.DaytimeTexture.OpenGlTextures[(int)material.WrapMode];
					}
				}
				else
				{
					shader.DisableTexturing();
				}
				// PBR detail maps on units 1-3 + 8/10/11 (missing map = white pixel = neutral).
				// All per-face factors go through one UBO: persistent memcpy on GL 4.4+,
				// BufferSubData on GL 4.1. No glProgramUniform calls per face.
				if ((material.Flags & MaterialFlags.PBR) != 0)
				{
					int pbrMaps = 0;
					if (OptionLighting)
					{
						if (BindPBRTexture(material.NormalTexture, Silk.NET.OpenGL.TextureUnit.Texture1, material.WrapMode)) pbrMaps |= 1;
						if (BindPBRTexture(material.OcclusionTexture, Silk.NET.OpenGL.TextureUnit.Texture2, material.WrapMode)) pbrMaps |= 2;
						if (BindPBRTexture(material.EmissiveTexture, Silk.NET.OpenGL.TextureUnit.Texture3, material.WrapMode)) pbrMaps |= 4;
						if (BindPBRTexture(material.MetallicRoughnessTexture, Silk.NET.OpenGL.TextureUnit.Texture8, material.WrapMode)) pbrMaps |= 8;
						if (BindPBRTexture(material.SpecularTexture, Silk.NET.OpenGL.TextureUnit.Texture10, material.WrapMode)) pbrMaps |= 16;
						if (BindPBRTexture(material.SpecularColorTexture, Silk.NET.OpenGL.TextureUnit.Texture11, material.WrapMode)) pbrMaps |= 32;
						EnsureIblEnvironment(shader);
						if (IblEnvironment != null && IblEnvironment.IsReady)
						{
							IblEnvironment.Bind(Silk.NET.OpenGL.TextureUnit.Texture9);
							shader.SetCameraWorldPos(Camera.AbsolutePosition);
							// uCurrentViewMatrix is otherwise only uploaded for shadows:
							// the IBL world reconstruction needs the real per-frame view.
							shader.SetCurrentViewMatrix(CurrentViewMatrix);
						}
						TextureBinder.ResetActiveUnit();
					}
					EnsurePbrMaterialBuffer();
					float[] data = pbrMaterialData;
					data[0] = material.MetallicFactor;
					data[1] = material.RoughnessFactor;
					data[2] = material.NormalScale;
					data[3] = material.OcclusionStrength;
					data[4] = material.SpecularFactor;
					data[5] = material.TransmissionFactor;
					data[6] = material.Ior;
					data[7] = pbrMaps;
					data[12] = material.EmissiveColor.R / 255.0f;
					data[13] = material.EmissiveColor.G / 255.0f;
					data[14] = material.EmissiveColor.B / 255.0f;
					data[16] = (float)material.SpecularColorFactor.X;
					data[17] = (float)material.SpecularColorFactor.Y;
					data[18] = (float)material.SpecularColorFactor.Z;
					pbrMaterialBuffer.Upload(data);
				}
				// Calculate the brightness of the poly to render
				float factor;
				if (material.BlendMode == MeshMaterialBlendMode.Additive)
				{
					//Additive blending- Full brightness
					factor = 1.0f;
					SilkNet.SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.Blend);
					SilkNet.SilkGl.Context?.BlendFunc(Silk.NET.OpenGL.BlendingFactor.SrcAlpha, Silk.NET.OpenGL.BlendingFactor.One);
					shader.SetFog(false);
				}
				else if (material.NighttimeTexture == null || material.NighttimeTexture == material.DaytimeTexture)
				{
					//No nighttime texture or both are identical- Darken the polygon to match the light conditions
					factor = 1.0f - 0.7f * blendFactor;
				}
				else
				{
					//Valid nighttime texture- Blend the two textures by DNB at max brightness
					factor = 1.0f;
				}
				shader.SetBrightness(factor);

				float alphaFactor = distanceFactor;
				if (material.NighttimeTexture != null && (material.Flags & MaterialFlags.CrossFadeTexture) != 0)
				{
					alphaFactor *= 1.0f - blendFactor;
				}

				shader.SetOpacity(inv255 * material.Color.A * alphaFactor);

				/*
				 * Cross-fading materials attenuate the daytime texture by opacity, which is
				 * meant to be resolved by blending, not by coverage masking. Alpha-to-coverage
				 * would turn the partial opacity into a dithered stipple, so suspend it and
				 * fall back to the hard clip for this draw. RestoreAlphaFunc returns the alpha
				 * test to the disabled state of the alpha-to-coverage window.
				 */
				bool crossFading = alphaFactor < 1.0f && material.NighttimeTexture != null && (material.Flags & MaterialFlags.CrossFadeTexture) != 0;
				bool a2cSuspended = false;
				if (crossFading)
				{
					a2cSuspended = SuspendAlphaToCoverage();
					if (a2cSuspended)
					{
						// Set directly on the shader (as the nighttime polygon below does) so
						// the saved alpha func state is untouched.
						shader.SetAlphaTest(true);
						shader.SetAlphaFunction(Silk.NET.OpenGL.AlphaFunction.Greater, 0.9f);
					}
				}

				// render polygon
				VAO.Draw(drawMode, face.IboStartIndex, face.Vertices.Length);

				if (a2cSuspended)
				{
					RestoreAlphaFunc();
					RestoreAlphaToCoverage();
				}
			}

			// nighttime polygon
			if (blendFactor != 0 && material.NighttimeTexture != null && material.NighttimeTexture != material.DaytimeTexture && currentHost.LoadTexture(ref material.NighttimeTexture, (OpenGlTextureWrapMode)material.WrapMode))
			{
				// texture
				if (LastBoundTexture != material.NighttimeTexture.OpenGlTextures[(int)material.WrapMode])
				{
					SilkNet.SilkGl.Context?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint) material.NighttimeTexture.OpenGlTextures[(int)material.WrapMode].Name);
					LastBoundTexture = material.NighttimeTexture.OpenGlTextures[(int)material.WrapMode];
				}


				SilkNet.SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.Blend);

				/*
				 * This draw attenuates by blending; coverage masking on top would darken and
				 * stipple the result, so suspend alpha-to-coverage for its duration. The
				 * alpha test set below provides the clip as before.
				 */
				bool a2cSuspendedNight = SuspendAlphaToCoverage();

				// alpha test
				shader.SetAlphaTest(true);
				shader.SetAlphaFunction(Silk.NET.OpenGL.AlphaFunction.Greater, 0.0f);
				
				// blend mode
				float alphaFactor = distanceFactor * blendFactor;

				shader.SetOpacity(inv255 * material.Color.A * alphaFactor);

				// render polygon
				VAO.Draw(drawMode, face.IboStartIndex, face.Vertices.Length);
				RestoreBlendFunc();
				RestoreAlphaFunc();
				if (a2cSuspendedNight)
				{
					RestoreAlphaToCoverage();
				}
			}


			// normals
			if (OptionNormals)
			{
				shader.DisableTexturing();
				shader.SetBrightness(1.0f);
				shader.SetOpacity(1.0f);
				Mesh normalsMesh = state.Prototype.Mesh;
				if (normalsMesh.NormalsVAO == null)
				{
					// Build the normals VAO lazily on first use to avoid holding a duplicate vertex buffer in RAM
					VAOExtensions.CreateNormalsVAO(normalsMesh, state.Prototype.Dynamic, DefaultShader.VertexLayout, this);
				}
				VertexArrayObject normalsVao = (VertexArrayObject)normalsMesh.NormalsVAO;
				if (normalsVao != null && face.IboStartIndex == 0)
				{
					// Draw all normals for this mesh in a single call (the normals VAO is a contiguous list of line pairs).
					// Solid purple overlay: disable lighting and force a white, emissive material so the shader
					// outputs the baked per-vertex purple colour unchanged (finalColor *= oLightResult == white).
					shader.SetIsLight(false);
					shader.SetMaterialAmbient(Color32.White);
					shader.SetMaterialFlags(MaterialFlags.Emissive);
					/*
					 * This draw runs inside the per-face loop, so it inherits whatever alpha test
					 * the current pass set up. Drop the test for the overlay draw and restore the
					 * exact previous state immediately afterwards, otherwise the fully opaque
					 * overlay can be discarded. UnsetAlphaFunc/RestoreAlphaFunc cannot be used
					 * here: RestoreAlphaFunc only re-applies the current (now disabled) state,
					 * so alpha testing would stay off for the rest of the frame and colour-key
					 * billboards would render their whole textured quad.
					 */
					bool previousAlphaTest = alphaTestEnabled;
					Silk.NET.OpenGL.AlphaFunction previousAlphaComparison = alphaFuncComparison;
					float previousAlphaValue = alphaFuncValue;
					UnsetAlphaFunc();
					normalsVao.Bind();
					lastVAO = normalsVao.handle;
					normalsVao.DrawArrays(Silk.NET.OpenGL.PrimitiveType.Lines, 0, normalsMesh.Vertices.Length > 0 ? normalsMesh.Faces.Sum(f => f.Vertices.Length) * 2 : 0);
					if (previousAlphaTest)
					{
						SetAlphaFunc(previousAlphaComparison, previousAlphaValue);
					}
					else
					{
						UnsetAlphaFunc();
					}
					shader.SetIsLight(OptionLighting);
					shader.SetMaterialFlags(material.Flags);
					shader.SetMaterialAmbient(material.Color);
				}
			}

			// finalize
			if (material.BlendMode == MeshMaterialBlendMode.Additive)
			{
				RestoreBlendFunc();
				shader.SetFog(Fog.Enabled);
			}
			if (debugTouchMode)
			{
				SetWireFramePolygonMode(false);
			}
			lastObjectState = state;
		}

		/// <summary>Renders the rail path overlay using the line shader.</summary>
		/// <param name="keys">The rail keys to render.</param>
		public void RenderRailPaths(IEnumerable<int> keys)
		{
			if (LineShader == null)
			{
				if (lineShaderFailed)
				{
					return;
				}

				try
				{
					LineShader = new LineShader(this);
				}
				catch (Exception ex)
				{
					// A broken rail path shader must not take the renderer down
					lineShaderFailed = true;
					fileSystem?.AppendToLogFile("ERROR: Disabling rail path rendering after the following exception: " + ex);
					currentHost.AddMessage(MessageType.Error, false, "Rail paths have been disabled after an error: " + ex.Message);
					return;
				}
			}

			LineShader.Activate();
			LineShader.SetCurrentProjectionMatrix(CurrentProjectionMatrix);
			/*
			 * Matches the fixed-function setup this replaces: load the view matrix, then
			 * multiply by the camera translation. The shader negates Z to match the
			 * convention used by the other world-space shaders.
			 */
			LineShader.SetCurrentModelViewMatrix(Camera.TranslationMatrix * CurrentViewMatrix);

			foreach (int key in keys)
			{
				if (trackColors.TryGetValue(key, out RailPath path))
				{
					path.Render();
				}
			}

			LineShader.Deactivate();
			/*
			 * Deactivate does not clear CurrentShader, and the rest of the frame expects
			 * the default shader to be current even while it is not bound (alpha
			 * functions and ResetOpenGlState are applied through it).
			 */
			CurrentShader = DefaultShader;
		}

		/// <summary>Draws the normals overlay for a whole instanced batch in a single call.</summary>
		/// <remarks>Batched meshes are never dynamic, so the lazily built normals VAO stays valid for the batch.</remarks>
		private void DrawNormalsInstanced(Mesh mesh, int instanceCount)
		{
			if (!OptionNormals || mesh == null || instanceCount <= 0 || mesh.Vertices.Length == 0)
			{
				return;
			}

			if (mesh.NormalsVAO == null)
			{
				VAOExtensions.CreateNormalsVAO(mesh, false, DefaultShader.VertexLayout, this);
			}

			if (!(mesh.NormalsVAO is VertexArrayObject normalsVao))
			{
				return;
			}

			Shader shader = DefaultShader;
			shader.DisableTexturing();
			shader.SetBrightness(1.0f);
			shader.SetOpacity(1.0f);
			shader.SetIsLight(false);
			shader.SetMaterialAmbient(Color32.White);
			shader.SetMaterialFlags(MaterialFlags.Emissive);

			normalsVao.Bind();
			lastVAO = normalsVao.handle;
			normalsVao.DrawArraysInstanced(Silk.NET.OpenGL.PrimitiveType.Lines, 0, mesh.Faces.Sum(f => f.Vertices.Length) * 2, instanceCount);

			shader.SetIsLight(OptionLighting);
			shader.SetMaterialFlags(MaterialFlags.None);
			shader.SetMaterialAmbient(Color32.White);
		}

		/// <summary>
		/// Draws the supplied opaque faces, batching all instances which share a mesh into a single instanced
		/// draw call per (mesh, face) where this is provably safe.
		/// </summary>
		/// <remarks>
		/// BVE5/BVE6 routes place thousands of copies of the same structure (rails, sleepers, ballast, catenary)
		/// along the track. Optimisation collapses each prototype to one face per material, but the renderer still
		/// issues one draw call per placed instance. This method collapses those instances into instanced draws.
		/// Faces which cannot be batched safely- glow attenuation, animation matrices, per-instance texture
		/// translation, mixed day/night blend, single instances or debug overlays- fall back to the original
		/// one-draw-per-face path, so output is identical when batching is not possible.
		/// </remarks>
		public void RenderOpaqueFaces(IList<FaceState> opaqueFaces)
		{
			if (opaqueFaces == null || opaqueFaces.Count == 0)
			{
				return;
			}

			// One polygon-mode switch per pass instead of two per face; instancing stays
			// enabled in wireframe mode because GL line mode applies to instanced draws too.
			bool previousWireFrame = polygonModeLine;
			SetWireFramePolygonMode(OptionWireFrame);
			try
			{
				RenderOpaqueFacesCore(opaqueFaces);
			}
			finally
			{
				SetWireFramePolygonMode(previousWireFrame);
			}
		}

		private void RenderOpaqueFacesCore(IList<FaceState> opaqueFaces)
		{
			if (opaqueFaces.Count < 2)
			{
				foreach (FaceState face in opaqueFaces)
				{
					OpaqueDrawCalls++;
					face.Draw();
				}

				return;
			}

			// Group the visible instances (one ObjectState per placed object) by the mesh they share.
			// Derived from the supplied opaque faces so that it stays consistent with the caller's snapshot.
			ClearValues(opaqueInstancesByMesh);
			ClearValues(opaqueSeenByMesh);
			opaqueIneligibleMeshes.Clear();
			Dictionary<Mesh, List<ObjectState>> instancesByMesh = opaqueInstancesByMesh;
			Dictionary<Mesh, HashSet<ObjectState>> seenByMesh = opaqueSeenByMesh;
			Dictionary<Mesh, byte> blendByMesh = opaqueBlendByMesh;
			HashSet<Mesh> ineligibleMeshes = opaqueIneligibleMeshes;

			foreach (FaceState face in opaqueFaces)
			{
				ObjectState state = face.Object;

				if (state?.Prototype?.Mesh == null || state.Prototype.Mesh.VAO == null)
				{
					continue;
				}

				Mesh mesh = state.Prototype.Mesh;

				if ((state.Matricies != null && state.Matricies.Length > 0) || !IsIdentityMatrix(state.TextureTranslation))
				{
					// The per-instance state which is not carried by the model matrix differs from the rest of the batch
					ineligibleMeshes.Add(mesh);
					continue;
				}

				if (!instancesByMesh.TryGetValue(mesh, out List<ObjectState> list))
				{
					list = new List<ObjectState>();
					instancesByMesh.Add(mesh, list);
					seenByMesh.Add(mesh, new HashSet<ObjectState>());
				}
				if (blendByMesh.TryGetValue(mesh, out byte prevBlend) && prevBlend != state.DaytimeNighttimeBlend)
				{
					// The day/night blend is a uniform, so a differing value cannot share a batch
					ineligibleMeshes.Add(mesh);
				}
				blendByMesh[mesh] = state.DaytimeNighttimeBlend;

				if (seenByMesh[mesh].Add(state))
				{
					list.Add(state);
				}
			}

			// Partition the visible opaque faces into batches (sharing a mesh) and the remainder.
			// Every placed instance contributes the same set of faces, so each face must only be
			// collected once per mesh- IboStartIndex uniquely identifies a face within its mesh.
			ClearValues(opaqueBatchedFaces);
			ClearValues(opaqueBatchedFaceIndices);
			opaqueFallbackFaces.Clear();
			opaqueFallbackMeshes.Clear();
			Dictionary<Mesh, List<MeshFace>> batchedFaces = opaqueBatchedFaces;
			Dictionary<Mesh, HashSet<int>> batchedFaceIndices = opaqueBatchedFaceIndices;
			List<FaceState> fallbackFaces = opaqueFallbackFaces;
			HashSet<Mesh> fallbackMeshes = opaqueFallbackMeshes;

			foreach (FaceState face in opaqueFaces)
			{
				Mesh mesh = face.Object?.Prototype?.Mesh;

				if (mesh == null || ineligibleMeshes.Contains(mesh) || !instancesByMesh.TryGetValue(mesh, out List<ObjectState> instances) || instances.Count < 2 || !CanBatchFace(mesh, face.Face))
				{
					fallbackFaces.Add(face);

					if (mesh != null)
					{
						fallbackMeshes.Add(mesh);
					}

					continue;
				}

				if (!batchedFaces.TryGetValue(mesh, out List<MeshFace> faces))
				{
					faces = new List<MeshFace>();
					batchedFaces.Add(mesh, faces);
					batchedFaceIndices.Add(mesh, new HashSet<int>());
				}

				if (batchedFaceIndices[mesh].Add(face.Face.IboStartIndex))
				{
					faces.Add(face.Face);
				}
			}

			foreach (FaceState face in fallbackFaces)
			{
				OpaqueDrawCalls++;
				face.Draw();
			}

			OpaqueUniqueMeshes = batchedFaces.Count + fallbackMeshes.Count;

			if (batchedFaces.Count == 0)
			{
				return;
			}

			EnsureInstanceMatrixBuffer();

			Shader shader = DefaultShader;
			shader.SetInstanced(true);
			// Batched faces only share a batch when their texture translation is identity
			shader.SetCurrentTextureMatrix(Matrix4D.Identity);
			// The uniform modelview matrices are unused while instancing, so ensure they are recomputed afterwards
			lastObjectState = null;

			try
			{
				foreach (KeyValuePair<Mesh, List<MeshFace>> batch in batchedFaces)
				{
					List<ObjectState> instances = instancesByMesh[batch.Key];
					byte daytimeNighttimeBlend = blendByMesh[batch.Key];

					for (int start = 0; start < instances.Count; start += MaxInstancesPerBatch)
					{
						int count = Math.Min(MaxInstancesPerBatch, instances.Count - start);
						UploadInstanceMatrices(instances, start, count);

						foreach (MeshFace face in batch.Value)
						{
							OpaqueDrawCalls += DrawFaceInstanced(shader, instances[start], face, count, daytimeNighttimeBlend);
						}

						DrawNormalsInstanced(batch.Key, count);
					}
				}
			}
			finally
			{
				shader.SetInstanced(false);
				lastObjectState = null;
			}
		}

		/// <summary>
		/// Renders the supplied faces into the shadow map, batching instances which share a mesh into
		/// instanced draw calls where this is provably safe. Visually equivalent to the per-face path.
		/// </summary>
		public void RenderShadowFaces(ShadowDepthShader shader, IEnumerable<FaceState> faces, double maxDistanceSquared, ref int lastVAO)
		{
			IList<FaceState> faceList = faces is IList<FaceState> list ? list : new List<FaceState>(faces);

			if (faceList.Count < 2)
			{
				RenderShadowFacesFallback(shader, faceList, maxDistanceSquared, ref lastVAO);
				return;
			}

			Vector3 cameraPos = Camera.AbsolutePosition;

			ClearValues(shadowInstancesByMesh);
			ClearValues(shadowSeenByMesh);
			shadowIneligibleInstances.Clear();
			shadowSeenInstances.Clear();
			Dictionary<Mesh, List<ObjectState>> instancesByMesh = shadowInstancesByMesh;
			Dictionary<Mesh, HashSet<ObjectState>> seenByMesh = shadowSeenByMesh;
			HashSet<ObjectState> ineligibleInstances = shadowIneligibleInstances;
			HashSet<ObjectState> seenInstances = shadowSeenInstances;

			// First pass: collect the instances which can be batched, applying the per-cascade distance cull.
			foreach (FaceState face in faceList)
			{
				ObjectState state = face?.Object;
				if (state?.Prototype?.Mesh == null || state.Prototype.Mesh.VAO == null || state.DisableShadowCasting)
				{
					continue;
				}

				// Faces that can never write depth (NoShadow flag, additive blending, empty
				// geometry) are dropped here so they neither create instance batches nor end
				// up in the per-object fallback grouping below.
				if (!IsShadowCasterFace(face, state.Prototype.Mesh))
				{
					continue;
				}

				if (maxDistanceSquared < double.MaxValue)
				{
					double dx = state.WorldPosition.X - cameraPos.X;
					double dy = state.WorldPosition.Y - cameraPos.Y;
					double dz = state.WorldPosition.Z - cameraPos.Z;
					if (dx * dx + dy * dy + dz * dz > maxDistanceSquared)
					{
						continue;
					}
				}

				Mesh mesh = state.Prototype.Mesh;

				if (seenInstances.Add(state))
				{
					// Only the animated object itself must fall back, not every object sharing its mesh.
					if (state.Matricies != null && state.Matricies.Length > 0 && !HasIdentityMatricies(state))
					{
						ineligibleInstances.Add(state);
					}
					else
					{
						if (!instancesByMesh.TryGetValue(mesh, out List<ObjectState> list2))
						{
							list2 = new List<ObjectState>();
							instancesByMesh.Add(mesh, list2);
							seenByMesh.Add(mesh, new HashSet<ObjectState>());
						}

						if (seenByMesh[mesh].Add(state))
						{
							list2.Add(state);
						}
					}
				}
			}

			// Partition the faces into batches (sharing a mesh) and the remainder.
			ClearValues(shadowBatchedFaces);
			ClearValues(shadowBatchedFaceIndices);
			shadowFallbackFaces.Clear();
			Dictionary<Mesh, List<MeshFace>> batchedFaces = shadowBatchedFaces;
			Dictionary<Mesh, HashSet<int>> batchedFaceIndices = shadowBatchedFaceIndices;
			List<FaceState> fallbackFaces = shadowFallbackFaces;

			foreach (FaceState face in faceList)
			{
				ObjectState state = face?.Object;
				Mesh mesh = state?.Prototype?.Mesh;

				if (mesh == null || !IsShadowCasterFace(face, mesh) || ineligibleInstances.Contains(state) || !instancesByMesh.TryGetValue(mesh, out List<ObjectState> instances) || instances.Count < 2)
				{
					if (mesh != null && IsShadowCasterFace(face, mesh))
					{
						fallbackFaces.Add(face);
					}
					continue;
				}

				if (!batchedFaces.TryGetValue(mesh, out List<MeshFace> faces2))
				{
					faces2 = new List<MeshFace>();
					batchedFaces.Add(mesh, faces2);
					batchedFaceIndices.Add(mesh, new HashSet<int>());
				}

				if (batchedFaceIndices[mesh].Add(face.Face.IboStartIndex))
				{
					faces2.Add(face.Face);
				}
			}

			// Draw the faces which cannot be batched individually, exactly as the original path.
			RenderShadowFacesFallback(shader, fallbackFaces, maxDistanceSquared, ref lastVAO);

			if (batchedFaces.Count == 0)
			{
				return;
			}

			EnsureInstanceMatrixBuffer();
			BindIdentityMatrixBuffer();

			shader.SetInstanced(true);
			shader.SetTextureMatrix(Matrix4D.Identity);
			lastObjectState = null;

			try
			{
				foreach (KeyValuePair<Mesh, List<MeshFace>> batch in batchedFaces)
				{
					Mesh mesh = batch.Key;
					List<ObjectState> instances = instancesByMesh[mesh];
					VertexArrayObject VAO = (VertexArrayObject)mesh.VAO;

					if (lastVAO != VAO.handle)
					{
						VAO.Bind();
						lastVAO = VAO.handle;
					}

					BuildShadowDrawRanges(mesh, batch.Value, shadowDrawRanges);

					for (int start = 0; start < instances.Count; start += MaxInstancesPerBatch)
					{
						int count = Math.Min(MaxInstancesPerBatch, instances.Count - start);
						UploadShadowInstanceMatrices(instances, start, count);

						foreach (ShadowDrawRange range in shadowDrawRanges)
						{
							MeshMaterial material = mesh.Materials[range.Material];

							if (OptionBackFaceCulling)
							{
								ApplyCullFace((range.Flags & FaceFlags.Face2Mask) == 0);
							}

							if (material.DaytimeTexture != null && currentHost.LoadTexture(ref material.DaytimeTexture, (OpenGlTextureWrapMode)(material.WrapMode ?? OpenGlTextureWrapMode.ClampClamp)))
							{
								SilkNet.SilkGl.Context?.ActiveTexture(Silk.NET.OpenGL.TextureUnit.Texture0);
								SilkNet.SilkGl.Context?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint) material.DaytimeTexture.OpenGlTextures[(int)(material.WrapMode ?? OpenGlTextureWrapMode.ClampClamp)].Name);
								shader.SetHasTexture(true);
							}
							else
							{
								shader.SetHasTexture(false);
							}

							shader.SetAlphaCutoff(0.5f);
							shader.SetMaterialAlpha(material.Color.A / 255.0f);
							shader.SetMaterialFlags(material.Flags);

							VAO.DrawInstanced(GetPrimitiveType(range.Flags), range.Start, range.Count, count);
							ShadowDrawCalls++;
							ShadowInstancedDrawCalls++;
						}
					}
				}
			}
			finally
			{
				shader.SetInstanced(false);
				lastObjectState = null;
			}
		}

		/// <summary>
		/// True when a face is able to contribute depth to the shadow map. Faces flagged
		/// <see cref="MaterialFlags.NoShadow"/>, additively blended materials and empty
		/// geometry are rejected up front so they never reach the depth pass at all.
		/// </summary>
		private static bool IsShadowCasterFace(FaceState face, Mesh mesh)
		{
			if (face == null || mesh == null)
			{
				return false;
			}
			if (face.Face.Material < 0 || face.Face.Material >= mesh.Materials.Length)
			{
				return false;
			}
			if (face.Face.Vertices.Length == 0)
			{
				return false;
			}
			MeshMaterial material = mesh.Materials[face.Face.Material];
			return (material.Flags & MaterialFlags.NoShadow) == 0 && material.BlendMode != MeshMaterialBlendMode.Additive;
		}

		/// <summary>Per-face fallback used by <see cref="RenderShadowFaces"/> when instancing is unavailable or unsafe.</summary>
		private void RenderShadowFacesFallback(ShadowDepthShader shader, IEnumerable<FaceState> faces, double maxDistanceSquared, ref int lastVAO)
		{
			Vector3 cameraPos = Camera.AbsolutePosition;

			// Group by object so per-object state is set once and faces merge into fewer draws.
			// ObjectState keys change every frame, so drop the old ones too.
			shadowFallbackByObject.Clear();
			foreach (FaceState faceState in faces)
			{
				FaceState face = faceState;
				if (face?.Object?.Prototype?.Mesh?.VAO == null || face.Object.DisableShadowCasting)
				{
					continue;
				}

				ObjectState st = face.Object;
				if (maxDistanceSquared < double.MaxValue)
				{
					double dx = st.WorldPosition.X - cameraPos.X;
					double dy = st.WorldPosition.Y - cameraPos.Y;
					double dz = st.WorldPosition.Z - cameraPos.Z;
					if (dx * dx + dy * dy + dz * dz > maxDistanceSquared)
					{
						continue;
					}
				}

				Mesh mesh = st.Prototype.Mesh;
				MeshMaterial material = mesh.Materials[face.Face.Material];
				if ((material.Flags & MaterialFlags.NoShadow) != 0 || material.BlendMode == MeshMaterialBlendMode.Additive || face.Face.Vertices.Length == 0)
				{
					continue;
				}

				if (!shadowFallbackByObject.TryGetValue(st, out List<MeshFace> objectFaces))
				{
					objectFaces = new List<MeshFace>();
					shadowFallbackByObject.Add(st, objectFaces);
				}
				objectFaces.Add(face.Face);
			}

			foreach (KeyValuePair<ObjectState, List<MeshFace>> entry in shadowFallbackByObject)
			{
				ObjectState st = entry.Key;
				Mesh mesh = st.Prototype.Mesh;

				shader.SetModelMatrix(st.ModelMatrix * Camera.TranslationMatrix);
				shader.SetTextureMatrix(st.TextureTranslation);

				if (st.Matricies != null && st.Matricies.Length > 0)
				{
					shader.SetCurrentAnimationMatricies(st);
					GlCore.BindBufferBase(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, 0, st.MatrixBufferIndex);
				}

				VertexArrayObject vao = (VertexArrayObject)mesh.VAO;
				if (vao.handle != lastVAO)
				{
					vao.Bind();
					lastVAO = vao.handle;
				}

				BuildShadowDrawRanges(mesh, entry.Value, shadowDrawRanges);
				foreach (ShadowDrawRange range in shadowDrawRanges)
				{
					MeshMaterial material = mesh.Materials[range.Material];

					if (material.DaytimeTexture != null && currentHost.LoadTexture(ref material.DaytimeTexture, (OpenGlTextureWrapMode)(material.WrapMode ?? OpenGlTextureWrapMode.ClampClamp)))
					{
						SilkNet.SilkGl.Context?.ActiveTexture(Silk.NET.OpenGL.TextureUnit.Texture0);
						SilkNet.SilkGl.Context?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint) material.DaytimeTexture.OpenGlTextures[(int)(material.WrapMode ?? OpenGlTextureWrapMode.ClampClamp)].Name);
						shader.SetHasTexture(true);
					}
					else
					{
						shader.SetHasTexture(false);
					}

					shader.SetAlphaCutoff(0.5f);
					shader.SetMaterialAlpha(material.Color.A / 255.0f);
					shader.SetMaterialFlags(material.Flags);

					if (OptionBackFaceCulling)
					{
						ApplyCullFace((range.Flags & FaceFlags.Face2Mask) == 0);
					}

					vao.Draw(GetPrimitiveType(range.Flags), range.Start, range.Count);
					ShadowDrawCalls++;
					ShadowFallbackDrawCalls++;
				}
			}
		}

		/// <summary>Packs and uploads world-space matrices for a range of shadow instances to the instance matrix buffer</summary>
		private void UploadShadowInstanceMatrices(IList<ObjectState> instances, int start, int count)
		{
			for (int i = 0; i < count; i++)
			{
				ObjectState state = instances[start + i];
				Matrix4D world = state.ModelMatrix * Camera.TranslationMatrix;
				int offset = i * 16;
				instanceMatrixData[offset] = (float)world.Row0.X;
				instanceMatrixData[offset + 1] = (float)world.Row0.Y;
				instanceMatrixData[offset + 2] = (float)world.Row0.Z;
				instanceMatrixData[offset + 3] = (float)world.Row0.W;
				instanceMatrixData[offset + 4] = (float)world.Row1.X;
				instanceMatrixData[offset + 5] = (float)world.Row1.Y;
				instanceMatrixData[offset + 6] = (float)world.Row1.Z;
				instanceMatrixData[offset + 7] = (float)world.Row1.W;
				instanceMatrixData[offset + 8] = (float)world.Row2.X;
				instanceMatrixData[offset + 9] = (float)world.Row2.Y;
				instanceMatrixData[offset + 10] = (float)world.Row2.Z;
				instanceMatrixData[offset + 11] = (float)world.Row2.W;
				instanceMatrixData[offset + 12] = (float)world.Row3.X;
				instanceMatrixData[offset + 13] = (float)world.Row3.Y;
				instanceMatrixData[offset + 14] = (float)world.Row3.Z;
				instanceMatrixData[offset + 15] = (float)world.Row3.W;
			}

			SilkNet.SilkGl.Context?.BindBuffer(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, (uint)instanceMatrixBuffer);
			if (SilkNet.SilkGl.Context != null)
			{
				unsafe
				{
					fixed (float* pin = instanceMatrixData)
					{
						SilkNet.SilkGl.Context.BufferSubData(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, IntPtr.Zero, (UIntPtr)(count * 16 * sizeof(float)), pin);
					}
				}
			}
			GlCore.BindBufferBase(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, 1, instanceMatrixBuffer);
		}

		/// <summary>Checks whether every animation matrix of an object is identity</summary>
		private static bool HasIdentityMatricies(ObjectState state)
		{
			for (int i = 0; i < state.Matricies.Length; i++)
			{
				if (!IsIdentityMatrix(state.Matricies[i]))
				{
					return false;
				}
			}
			return true;
		}

		/// <summary>Binds a shared all-identity animation matrix UBO to binding 0</summary>
		private void BindIdentityMatrixBuffer()
		{
			if (identityMatrixBuffer == 0)
			{
				// Raw float identity matrices (128 x mat4) — no OpenTK staging type needed.
				var identity = new float[128 * 16];
				for (int i = 0; i < 128; i++)
				{
					identity[i * 16 + 0] = 1.0f;
					identity[i * 16 + 5] = 1.0f;
					identity[i * 16 + 10] = 1.0f;
					identity[i * 16 + 15] = 1.0f;
				}
				Silk.NET.OpenGL.GL gl = SilkNet.SilkGl.Context;
				if (gl != null)
				{
					identityMatrixBuffer = (int)gl.GenBuffer();
					gl.BindBuffer(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, (uint)identityMatrixBuffer);
					unsafe
					{
						fixed (float* pin = identity)
						{
							gl.BufferData(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, (UIntPtr)(sizeof(float) * identity.Length), pin, Silk.NET.OpenGL.BufferUsageARB.StaticDraw);
						}
					}
				}
			}
			GlCore.BindBufferBase(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, 0, identityMatrixBuffer);
		}

		/// <summary>Checks whether a matrix is exactly the identity matrix</summary>
		private static bool IsIdentityMatrix(Matrix4D matrix)
		{
			return matrix.Row0.X == 1.0 && matrix.Row0.Y == 0.0 && matrix.Row0.Z == 0.0 && matrix.Row0.W == 0.0 &&
			       matrix.Row1.X == 0.0 && matrix.Row1.Y == 1.0 && matrix.Row1.Z == 0.0 && matrix.Row1.W == 0.0 &&
			       matrix.Row2.X == 0.0 && matrix.Row2.Y == 0.0 && matrix.Row2.Z == 1.0 && matrix.Row2.W == 0.0 &&
			       matrix.Row3.X == 0.0 && matrix.Row3.Y == 0.0 && matrix.Row3.Z == 0.0 && matrix.Row3.W == 1.0;
		}

		/// <summary>Checks whether a face can be drawn as part of an instanced batch</summary>
		private static bool CanBatchFace(Mesh mesh, MeshFace face)
		{
			if (face.Vertices.Length == 0 || face.Material < 0 || face.Material >= mesh.Materials.Length)
			{
				return false;
			}

			MeshMaterial material = mesh.Materials[face.Material];
			// Glow attenuation is derived per instance from the model matrix, so it cannot share a single batch
			return material.GlowAttenuationData == 0 && material.BlendMode != MeshMaterialBlendMode.Additive;
		}

		/// <summary>Creates the uniform buffer used to upload per-instance matrices, if it does not yet exist</summary>
		private void EnsureInstanceMatrixBuffer()
		{
			if (instanceMatrixBuffer != 0)
			{
				return;
			}

			Silk.NET.OpenGL.GL gl = SilkNet.SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			instanceMatrixBuffer = (int)gl.GenBuffer();
			gl.BindBuffer(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, (uint)instanceMatrixBuffer);
			unsafe
			{
				gl.BufferData(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, (UIntPtr)(MaxInstancesPerBatch * 16 * sizeof(float)), (void*)IntPtr.Zero, Silk.NET.OpenGL.BufferUsageARB.DynamicDraw);
			}
			gl.BindBuffer(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, 0);
		}

		/// <summary>Packs and uploads the modelview matrices for a range of instances to the instance matrix buffer</summary>
		private void UploadInstanceMatrices(IList<ObjectState> instances, int start, int count)
		{
			for (int i = 0; i < count; i++)
			{
				ObjectState state = instances[start + i];
				Matrix4D modelView = state.ModelMatrix * Camera.TranslationMatrix * CurrentViewMatrix;
				int offset = i * 16;
				instanceMatrixData[offset] = (float)modelView.Row0.X;
				instanceMatrixData[offset + 1] = (float)modelView.Row0.Y;
				instanceMatrixData[offset + 2] = (float)modelView.Row0.Z;
				instanceMatrixData[offset + 3] = (float)modelView.Row0.W;
				instanceMatrixData[offset + 4] = (float)modelView.Row1.X;
				instanceMatrixData[offset + 5] = (float)modelView.Row1.Y;
				instanceMatrixData[offset + 6] = (float)modelView.Row1.Z;
				instanceMatrixData[offset + 7] = (float)modelView.Row1.W;
				instanceMatrixData[offset + 8] = (float)modelView.Row2.X;
				instanceMatrixData[offset + 9] = (float)modelView.Row2.Y;
				instanceMatrixData[offset + 10] = (float)modelView.Row2.Z;
				instanceMatrixData[offset + 11] = (float)modelView.Row2.W;
				instanceMatrixData[offset + 12] = (float)modelView.Row3.X;
				instanceMatrixData[offset + 13] = (float)modelView.Row3.Y;
				instanceMatrixData[offset + 14] = (float)modelView.Row3.Z;
				instanceMatrixData[offset + 15] = (float)modelView.Row3.W;
			}

			UploadInstanceMatrices(count);
		}

		/// <summary>Uploads the instance matrices currently packed in the staging array to the instance matrix buffer</summary>
		/// <param name="count">The number of matrices to upload</param>
		private void UploadInstanceMatrices(int count)
		{
			SilkNet.SilkGl.Context?.BindBuffer(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, (uint)instanceMatrixBuffer);
			if (SilkNet.SilkGl.Context != null)
			{
				unsafe
				{
					fixed (float* pin = instanceMatrixData)
					{
						SilkNet.SilkGl.Context.BufferSubData(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, IntPtr.Zero, (UIntPtr)(count * 16 * sizeof(float)), pin);
					}
				}
			}
#pragma warning disable CS0618
			GlCore.BindBufferBase(Silk.NET.OpenGL.BufferTargetARB.UniformBuffer, 1, instanceMatrixBuffer);
#pragma warning restore CS0618
		}

		/// <summary>Draws a batch of marker cubes sharing a texture and an orientation in as few instanced calls as possible</summary>
		/// <param name="positions">The world-space positions of the markers</param>
		/// <param name="direction">The direction vector used for every marker</param>
		/// <param name="up">The up vector used for every marker</param>
		/// <param name="side">The side vector used for every marker</param>
		/// <param name="size">The size of every marker in metres</param>
		/// <param name="camera">The camera position</param>
		/// <param name="texture">The texture applied to every marker</param>
		/// <returns>The number of draw calls issued</returns>
		/// <remarks>Visually equivalent to calling Cube.Draw for every position (the positions are drawn in the same order), but the shader is
		/// reset and the texture loaded once per batch and the markers are drawn MaxInstancesPerBatch at a time.</remarks>
		public int DrawMarkerCubes(IList<Vector3> positions, Vector3 direction, Vector3 up, Vector3 side, double size, Vector3 camera, Texture texture)
		{
			if (positions == null || positions.Count == 0)
			{
				return 0;
			}

			DefaultShader.Activate();
			ResetShader(DefaultShader);
			DefaultShader.SetCurrentProjectionMatrix(CurrentProjectionMatrix);

			if (texture != null && currentHost.LoadTexture(ref texture, OpenGlTextureWrapMode.ClampClamp))
			{
				SilkNet.SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.Texture2D);
				SilkNet.SilkGl.Context?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint) texture.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp].Name);
			}
			else
			{
				SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.Texture2D);
			}

			EnsureInstanceMatrixBuffer();

			Shader shader = DefaultShader;
			Matrix4D orientation = Matrix4D.Scale(size) * (Matrix4D)new Transformation(direction, up, side);
			int drawCalls = 0;
			shader.SetInstanced(true);
			// The uniform modelview matrices are unused whilst instancing, so ensure they are recomputed afterwards
			lastObjectState = null;

			try
			{
				for (int start = 0; start < positions.Count; start += MaxInstancesPerBatch)
				{
					int count = Math.Min(MaxInstancesPerBatch, positions.Count - start);

					for (int i = 0; i < count; i++)
					{
						Vector3 p = positions[start + i];
						Matrix4D modelView = orientation * Matrix4D.CreateTranslation(p.X - camera.X, p.Y - camera.Y, -p.Z + camera.Z) * CurrentViewMatrix;
						int offset = i * 16;
						instanceMatrixData[offset] = (float)modelView.Row0.X;
						instanceMatrixData[offset + 1] = (float)modelView.Row0.Y;
						instanceMatrixData[offset + 2] = (float)modelView.Row0.Z;
						instanceMatrixData[offset + 3] = (float)modelView.Row0.W;
						instanceMatrixData[offset + 4] = (float)modelView.Row1.X;
						instanceMatrixData[offset + 5] = (float)modelView.Row1.Y;
						instanceMatrixData[offset + 6] = (float)modelView.Row1.Z;
						instanceMatrixData[offset + 7] = (float)modelView.Row1.W;
						instanceMatrixData[offset + 8] = (float)modelView.Row2.X;
						instanceMatrixData[offset + 9] = (float)modelView.Row2.Y;
						instanceMatrixData[offset + 10] = (float)modelView.Row2.Z;
						instanceMatrixData[offset + 11] = (float)modelView.Row2.W;
						instanceMatrixData[offset + 12] = (float)modelView.Row3.X;
						instanceMatrixData[offset + 13] = (float)modelView.Row3.Y;
						instanceMatrixData[offset + 14] = (float)modelView.Row3.Z;
						instanceMatrixData[offset + 15] = (float)modelView.Row3.W;
					}

					UploadInstanceMatrices(count);
					Cube.DrawInstanced(count);
					drawCalls++;
				}
			}
			finally
			{
				shader.SetInstanced(false);
				lastObjectState = null;
			}

			SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.Texture2D);

			return drawCalls;
		}

		/// <summary>Draws a single face for every instance in the currently uploaded batch</summary>
		/// <returns>The number of draw calls issued</returns>
		/// <remarks>Mirrors the per-face portion of RenderFace, minus the model matrix handling (supplied per instance) and glow/normals debug output (batched faces never use them).</remarks>
		private int DrawFaceInstanced(Shader shader, ObjectState representative, MeshFace face, int instanceCount, byte daytimeNighttimeBlend)
		{
			int drawCalls = 0;
			Mesh mesh = representative.Prototype.Mesh;
			MeshMaterial material = mesh.Materials[face.Material];
			VertexArrayObject VAO = (VertexArrayObject)mesh.VAO;

			if (lastVAO != VAO.handle)
			{
				VAO.Bind();
				lastVAO = VAO.handle;
			}

			ApplyCullFace(OptionBackFaceCulling && (face.Flags & FaceFlags.Face2Mask) == 0);

			// lighting
			shader.SetMaterialFlags(material.Flags);

			if (OptionLighting)
			{
				if (material.Color != lastColor)
				{
					shader.SetMaterialAmbient(material.Color);
					shader.SetMaterialDiffuse(material.Color);
					shader.SetMaterialSpecular((material.Flags & MaterialFlags.Specular) != 0 ? material.SpecularColor : material.Color);
				}

				if ((material.Flags & MaterialFlags.Emissive) != 0)
				{
					shader.SetMaterialEmission(material.EmissiveColor);
				}

				shader.SetMaterialShininess(1.0f);
			}
			else
			{
				if (material.Color != lastColor)
				{
					shader.SetMaterialAmbient(material.Color);
				}
			}

			lastColor = material.Color;
			Silk.NET.OpenGL.PrimitiveType drawMode;

			switch (face.Flags & FaceFlags.FaceTypeMask)
			{
				case FaceFlags.Triangles:
					drawMode = Silk.NET.OpenGL.PrimitiveType.Triangles;
					break;
				case FaceFlags.TriangleStrip:
					drawMode = Silk.NET.OpenGL.PrimitiveType.TriangleStrip;
					break;
				case FaceFlags.Quads:
					drawMode = Silk.NET.OpenGL.PrimitiveType.Quads;
					break;
				case FaceFlags.QuadStrip:
					drawMode = (Silk.NET.OpenGL.PrimitiveType)0x0008; // GL_QUAD_STRIP (no Silk member)
					break;
				default:
					drawMode = (Silk.NET.OpenGL.PrimitiveType)0x0009; // GL_POLYGON (no Silk member)
					break;
			}

			float blendFactor = inv255 * daytimeNighttimeBlend + 1.0f - Lighting.OptionLightingResultingAmount;

			if (blendFactor > 1.0)
			{
				blendFactor = 1.0f;
			}

			// daytime polygon
			{
				if (material.DaytimeTexture != null && currentHost.LoadTexture(ref material.DaytimeTexture, (OpenGlTextureWrapMode)material.WrapMode))
				{
					if (LastBoundTexture != material.DaytimeTexture.OpenGlTextures[(int)material.WrapMode])
					{
						SilkNet.SilkGl.Context?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint) material.DaytimeTexture.OpenGlTextures[(int)material.WrapMode].Name);
						LastBoundTexture = material.DaytimeTexture.OpenGlTextures[(int)material.WrapMode];
					}
				}
				else
				{
					shader.DisableTexturing();
				}

				float factor;

				if (material.BlendMode == MeshMaterialBlendMode.Additive)
				{
					factor = 1.0f;
					ApplyBlendState(true, Silk.NET.OpenGL.BlendingFactor.SrcAlpha, Silk.NET.OpenGL.BlendingFactor.One);
					shader.SetFog(false);
				}
				else if (material.NighttimeTexture == null || material.NighttimeTexture == material.DaytimeTexture)
				{
					factor = 1.0f - 0.7f * blendFactor;
				}
				else
				{
					factor = 1.0f;
				}

				shader.SetBrightness(factor);
				float alphaFactor = 1.0f;
				if (material.NighttimeTexture != null && (material.Flags & MaterialFlags.CrossFadeTexture) != 0)
				{
					alphaFactor = 1.0f - blendFactor;
				}
				shader.SetOpacity(inv255 * material.Color.A * alphaFactor);

				drawCalls++;
				VAO.DrawInstanced(drawMode, face.IboStartIndex, face.Vertices.Length, instanceCount);
			}

			// nighttime polygon
			if (blendFactor != 0 && material.NighttimeTexture != null && material.NighttimeTexture != material.DaytimeTexture && currentHost.LoadTexture(ref material.NighttimeTexture, (OpenGlTextureWrapMode)material.WrapMode))
			{
				if (LastBoundTexture != material.NighttimeTexture.OpenGlTextures[(int)material.WrapMode])
				{
					SilkNet.SilkGl.Context?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint) material.NighttimeTexture.OpenGlTextures[(int)material.WrapMode].Name);
					LastBoundTexture = material.NighttimeTexture.OpenGlTextures[(int)material.WrapMode];
				}

				SilkNet.SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.Blend);
				shader.SetAlphaTest(true);
				shader.SetAlphaFunction(Silk.NET.OpenGL.AlphaFunction.Greater, 0.0f);
				shader.SetOpacity(inv255 * material.Color.A * blendFactor);

				drawCalls++;
				VAO.DrawInstanced(drawMode, face.IboStartIndex, face.Vertices.Length, instanceCount);
				RestoreBlendFunc();
				RestoreAlphaFunc();
			}

			if (material.BlendMode == MeshMaterialBlendMode.Additive)
			{
				RestoreBlendFunc();
				shader.SetFog(Fog.Enabled);
			}

			return drawCalls;
		}

		/// <summary>Holds the state required to draw every instance of a mesh's faces within a single batched alpha pass</summary>
		private sealed class AlphaBatch
		{
			/// <summary>The mesh shared by every face and instance in the batch</summary>
			public Mesh Mesh;
			/// <summary>The distinct instances (placed objects) to draw, ordered from the farthest to the nearest</summary>
			public ObjectState[] Instances;
			/// <summary>Number of valid entries in <see cref="Instances"/></summary>
			public int InstanceCount;
			/// <summary>Reusable sort key buffer for <see cref="Instances"/></summary>
			public double[] Distances;
			/// <summary>The distinct faces of the mesh which are to be drawn</summary>
			public List<MeshFace> Faces;
			/// <summary>The distance of the nearest instance from the camera, used to order the batches themselves</summary>
			public double NearestDistance;
		}

		/// <summary>
		/// Draws the supplied alpha (blended) faces, batching every instance which shares a mesh into a single
		/// instanced draw call per (mesh, face).
		/// </summary>
		/// <param name="alphaFaces">The alpha faces to draw</param>
		/// <param name="opaqueCutoutPass">
		/// True when drawing the first pass of the intermediate / quality transparency modes, in which only fully
		/// opaque pixels are written and the draw order is therefore irrelevant.
		/// </param>
		/// <param name="qualityBlendPass">
		/// True when drawing the second pass of the intermediate / quality transparency modes, in which the alpha
		/// test is disabled for additively blended faces and the fully opaque pixels of every face are discarded.
		/// </param>
		/// <remarks>
		/// By default only faces whose blending cannot depend upon the draw order are batched (see
		/// <see cref="FaceState.AdditiveBlend"/> and <see cref="FaceState.BinaryAlpha"/>), so that the image is
		/// identical to the individual draw path. Everything else falls back to individual sorted draws.
		/// Batches are drawn back to front by their nearest instance, and the instances within a batch are
		/// themselves ordered back to front.
		/// </remarks>
		public void RenderAlphaFaces(List<FaceState> alphaFaces, bool opaqueCutoutPass = false, bool qualityBlendPass = false)
		{
			if (alphaFaces == null || alphaFaces.Count == 0)
			{
				return;
			}

			bool previousWireFrame = polygonModeLine;
			SetWireFramePolygonMode(OptionWireFrame);
			try
			{
				RenderAlphaFacesCore(alphaFaces, opaqueCutoutPass, qualityBlendPass);
			}
			finally
			{
				SetWireFramePolygonMode(previousWireFrame);
			}
		}

		private void RenderAlphaFacesCore(List<FaceState> alphaFaces, bool opaqueCutoutPass, bool qualityBlendPass)
		{
			if (OptionAlphaInstancing == 0 || alphaFaces.Count < 2)
			{
				foreach (FaceState face in alphaFaces)
				{
					if (opaqueCutoutPass && !IsAlphaCutoutFace(face.Object?.Prototype?.Mesh, face.Face))
					{
						// Not selected by this pass at all
						continue;
					}

					AlphaDrawCalls++;
					face.Draw();
				}

				return;
			}

			// Group the visible instances (one ObjectState per placed object) by the mesh they share
			ClearValues(alphaInstancesByMesh);
			ClearValues(alphaSeenByMesh);
			alphaIneligibleMeshes.Clear();
			Dictionary<Mesh, List<ObjectState>> instancesByMesh = alphaInstancesByMesh;
			Dictionary<Mesh, HashSet<ObjectState>> seenByMesh = alphaSeenByMesh;
			Dictionary<Mesh, byte> blendByMesh = alphaBlendByMesh;
			HashSet<Mesh> ineligibleMeshes = alphaIneligibleMeshes;

			foreach (FaceState face in alphaFaces)
			{
				ObjectState state = face.Object;

				if (state?.Prototype?.Mesh == null || state.Prototype.Mesh.VAO == null)
				{
					continue;
				}

				Mesh mesh = state.Prototype.Mesh;

				if ((state.Matricies != null && state.Matricies.Length > 0) || !IsIdentityMatrix(state.TextureTranslation))
				{
					ineligibleMeshes.Add(mesh);
					continue;
				}

				if (!instancesByMesh.TryGetValue(mesh, out List<ObjectState> list))
				{
					list = new List<ObjectState>();
					instancesByMesh.Add(mesh, list);
					seenByMesh.Add(mesh, new HashSet<ObjectState>());
				}
				if (blendByMesh.TryGetValue(mesh, out byte prevBlend) && prevBlend != state.DaytimeNighttimeBlend)
				{
					ineligibleMeshes.Add(mesh);
				}
				blendByMesh[mesh] = state.DaytimeNighttimeBlend;

				if (seenByMesh[mesh].Add(state))
				{
					list.Add(state);
				}
			}

			// Partition the alpha faces into batches (sharing a mesh) and the remainder
			double cameraX = Camera.AbsolutePosition.X;
			double cameraY = Camera.AbsolutePosition.Y;
			double cameraZ = Camera.AbsolutePosition.Z;
			alphaBatchesByMesh.Clear();
			alphaBatchPoolUsed = 0;
			ClearValues(alphaBatchedFaceIndices);
			alphaFallbackFaces.Clear();
			Dictionary<Mesh, AlphaBatch> batchesByMesh = alphaBatchesByMesh;
			Dictionary<Mesh, HashSet<int>> batchedFaceIndices = alphaBatchedFaceIndices;
			List<FaceState> fallbackFaces = alphaFallbackFaces;

			foreach (FaceState face in alphaFaces)
			{
				Mesh mesh = face.Object?.Prototype?.Mesh;

				// The first pass of the intermediate / quality modes only draws the fully opaque pixels of the
				// selected faces, so faces which it does not select are skipped entirely
				if (mesh == null || (opaqueCutoutPass && !IsAlphaCutoutFace(mesh, face.Face)))
				{
					continue;
				}

				if (!opaqueCutoutPass && !IsAlphaBatchingSafe(face, qualityBlendPass) && OptionAlphaInstancing < 2)
				{
					// Blended faces whose result depends upon the draw order must be drawn individually
					fallbackFaces.Add(face);
					continue;
				}

				if (ineligibleMeshes.Contains(mesh) || !instancesByMesh.TryGetValue(mesh, out List<ObjectState> instances) || instances.Count < 2 || !CanBatchAlphaFace(mesh, face.Face))
				{
					fallbackFaces.Add(face);
					continue;
				}

				if (!batchesByMesh.TryGetValue(mesh, out AlphaBatch batch))
				{
					// Build the ordered instance list for this mesh- instance order within a single draw call is
					// the order in which the GPU blends the instances, so the farthest must come first.
					// The batch and both arrays come from the per-renderer pool and only grow when necessary.
					if (alphaBatchPoolUsed == alphaBatchPool.Count)
					{
						alphaBatchPool.Add(new AlphaBatch { Faces = new List<MeshFace>() });
					}
					batch = alphaBatchPool[alphaBatchPoolUsed++];
					int instanceCount = instances.Count;
					if (batch.Instances == null || batch.Instances.Length < instanceCount)
					{
						batch.Instances = new ObjectState[instanceCount];
					}
					if (batch.Distances == null || batch.Distances.Length < instanceCount)
					{
						batch.Distances = new double[instanceCount];
					}
					batch.InstanceCount = instanceCount;
					batch.Faces.Clear();
					ObjectState[] batchInstances = batch.Instances;
					double[] distances = batch.Distances;
					double nearest = double.MaxValue;

					for (int i = 0; i < instanceCount; i++)
					{
						ObjectState instance = instances[i];
						batchInstances[i] = instance;
						double dx = instance.WorldPosition.X - cameraX;
						double dy = instance.WorldPosition.Y - cameraY;
						double dz = instance.WorldPosition.Z - cameraZ;
						double d = dx * dx + dy * dy + dz * dz;
						distances[i] = d;

						if (d < nearest)
						{
							nearest = d;
						}
					}

					Array.Sort(distances, batchInstances, 0, instanceCount);
					Array.Reverse(batchInstances, 0, instanceCount);

					batch.Mesh = mesh;
					batch.NearestDistance = nearest;
					batchesByMesh.Add(mesh, batch);
					if (!batchedFaceIndices.ContainsKey(mesh))
					{
						batchedFaceIndices.Add(mesh, new HashSet<int>());
					}
				}

				if (batchedFaceIndices[mesh].Add(face.Face.IboStartIndex))
				{
					batch.Faces.Add(face.Face);
				}
			}

			// Faces which cannot be batched (glow sprites, animated instances, meshes with a single instance)
			// are drawn individually, as before
			foreach (FaceState face in fallbackFaces)
			{
				if (qualityBlendPass)
				{
					// Mirrors the per-face handling of additively blended faces, which are drawn
					// without an alpha test. This also covers faces which could not be batched.
					Mesh mesh = face.Object?.Prototype?.Mesh;

					if (mesh != null && face.Face.Material >= 0 && face.Face.Material < mesh.Materials.Length && mesh.Materials[face.Face.Material].BlendMode == MeshMaterialBlendMode.Additive)
					{
						UnsetAlphaFunc();
					}
					else
					{
						SetAlphaFunc();
					}
				}

				AlphaDrawCalls++;
				face.Draw();
			}

			if (batchesByMesh.Count == 0)
			{
				return;
			}

			// Draw the batches themselves from the farthest to the nearest
			alphaSortedBatches.Clear();
			alphaSortedBatches.AddRange(batchesByMesh.Values);
			alphaSortedBatches.Sort(AlphaBatchDistanceCompare);
			List<AlphaBatch> sortedBatches = alphaSortedBatches;

			EnsureInstanceMatrixBuffer();

			Shader shader = DefaultShader;
			shader.SetInstanced(true);
			shader.SetCurrentTextureMatrix(Matrix4D.Identity);
			lastObjectState = null;

			try
			{
				for (int i = 0; i < sortedBatches.Count; i++)
				{
					AlphaBatch batch = sortedBatches[i];
					byte daytimeNighttimeBlend = blendByMesh[batch.Mesh];

					for (int start = 0; start < batch.InstanceCount; start += MaxInstancesPerBatch)
					{
						int count = Math.Min(MaxInstancesPerBatch, batch.InstanceCount - start);
						UploadInstanceMatrices(batch.Instances, start, count);

						foreach (MeshFace face in batch.Faces)
						{
							if (qualityBlendPass)
							{
								// Mirrors the caller's per-face handling of additively blended faces, which are
								// drawn without an alpha test. Set unconditionally, as drawing a nighttime polygon
								// restores the alpha function itself.
								if (batch.Mesh.Materials[face.Material].BlendMode == MeshMaterialBlendMode.Additive)
								{
									UnsetAlphaFunc();
								}
								else
								{
									SetAlphaFunc();
								}
							}

							AlphaDrawCalls += DrawFaceInstanced(shader, batch.Instances[start], face, count, daytimeNighttimeBlend);
						}

						DrawNormalsInstanced(batch.Mesh, count);
					}
				}
			}
			finally
			{
				shader.SetInstanced(false);
				lastObjectState = null;
			}
		}

		/// <summary>Checks whether batching an alpha face can be proven not to change the resulting image</summary>
		/// <param name="face">The face to check</param>
		/// <param name="qualityBlendPass">Whether the second pass of the intermediate / quality transparency modes is being drawn</param>
		private static bool IsAlphaBatchingSafe(FaceState face, bool qualityBlendPass)
		{
			if (face.AdditiveBlend)
			{
				// Additive blending is commutative, so the order never matters
				return true;
			}

			// A binary alpha contributes only fully opaque pixels, which the second pass of the intermediate /
			// quality modes discards, so the face cannot affect the image at all in that pass
			return qualityBlendPass && face.BinaryAlpha;
		}

		/// <summary>Checks whether an alpha face can be drawn as part of an instanced batch</summary>
		private static bool CanBatchAlphaFace(Mesh mesh, MeshFace face)
		{
			if (face.Vertices.Length == 0 || face.Material < 0 || face.Material >= mesh.Materials.Length)
			{
				return false;
			}

			// Glow attenuation is derived per instance from the model matrix, so it cannot share a batch
			return mesh.Materials[face.Material].GlowAttenuationData == 0;
		}

		/// <summary>Checks whether a face is drawn by the first pass of the intermediate / quality transparency modes</summary>
		/// <remarks>This must match the predicate used by the caller to select the faces for that pass</remarks>
		private static bool IsAlphaCutoutFace(Mesh mesh, MeshFace face)
		{
			if (mesh == null || face.Vertices.Length == 0 || face.Material < 0 || face.Material >= mesh.Materials.Length)
			{
				return false;
			}

			MeshMaterial material = mesh.Materials[face.Material];
			return material.BlendMode == MeshMaterialBlendMode.Normal && material.GlowAttenuationData == 0 && material.Color.A == 255;
		}

		/// <summary>Sets the current cursor (applied via the Silk mouse, when a Silk host is reporting one)</summary>
		/// <param name="newCursor">The new cursor; null resets to the OS default arrow</param>
		public void SetCursor(CursorImage newCursor)
		{
			SilkNet.SilkInputState.ApplyCursor(newCursor);
		}

		/// <summary>Sets the window state</summary>
		/// <param name="windowState">The new window state</param>
		public void SetWindowState(Silk.NET.Windowing.WindowState windowState)
		{
			if (SilkWindow != null)
			{
				SilkWindow.WindowState = windowState;
				if (windowState == Silk.NET.Windowing.WindowState.Fullscreen)
				{
					SilkWindow.Position = new Silk.NET.Maths.Vector2D<int>(0, 0);
				}
			}
		}

		/// <summary>All distinct resolutions offered by the Silk window's monitor (refresh rates collapsed)</summary>
		public System.Collections.Generic.List<Screens.ScreenResolution> GetAvailableResolutions()
		{
			System.Collections.Generic.List<Screens.ScreenResolution> resolutions = new System.Collections.Generic.List<Screens.ScreenResolution>();
			try
			{
				if (SilkWindow != null && SilkWindow.Monitor != null)
				{
					System.Collections.Generic.HashSet<long> seen = new System.Collections.Generic.HashSet<long>();
					foreach (Silk.NET.Windowing.VideoMode mode in SilkWindow.Monitor.GetAllVideoModes())
					{
						if (!mode.Resolution.HasValue)
						{
							continue;
						}
						Silk.NET.Maths.Vector2D<int> r = mode.Resolution.Value;
						long key = ((long)r.X << 32) | (uint)r.Y;
						if (seen.Add(key))
						{
							resolutions.Add(new Screens.ScreenResolution(r.X, r.Y));
						}
					}
				}
			}
			catch
			{
				// No monitor info (headless/GLControl hosts): empty list, as before.
			}
			return resolutions;
		}

		/// <summary>Switches the display mode to the given size (Win32; Silk has no runtime equivalent). False on failure.</summary>
		public bool TryChangeDisplayResolution(int width, int height)
		{
			return SilkNet.DisplayMode.TryChange(width, height);
		}

		/// <summary>Restores the display to its default mode</summary>
		public void RestoreDisplayResolution()
		{
			SilkNet.DisplayMode.Restore();
		}

		/// <summary>Sets the size of the window</summary>
		/// <param name="width">The new width</param>
		/// <param name="height">The new height</param>
		public void SetWindowSize(int width, int height)
		{
			if (SilkWindow != null)
			{
				SilkWindow.Size = new Silk.NET.Maths.Vector2D<int>(width, height);
			}
			Screen.Width = width;
			Screen.Height = height;

			if (SilkWindow != null)
			{
				try
				{
					Silk.NET.Windowing.VideoMode mode = SilkWindow.Monitor.VideoMode;
					if (mode.Resolution.HasValue && width == mode.Resolution.Value.X && height == mode.Resolution.Value.Y)
					{
						SetWindowState(Silk.NET.Windowing.WindowState.Maximized);
					}
				}
				catch
				{
					// No monitor info: windowed size stands.
				}
			}
		}

		public ConcurrentQueue<ThreadStart> RenderThreadJobs;

		/// <summary>This method is used during loading to run commands requiring an OpenGL context in the main render loop</summary>
		/// <param name="job">The OpenGL command</param>
		/// <param name="timeout">The timeout</param>
		public void RunInRenderThread(ThreadStart job, int timeout)
		{
			RenderThreadJobs.Enqueue(job);
			//Don't set the job to available until after it's been loaded into the queue
			RenderThreadJobWaiting = true;
			//Failsafe: If our job has taken more than the timeout, stop waiting for it
			//A missing texture is probably better than an infinite loadscreen
			lock (job)
			{
				Monitor.Wait(job, timeout);
			}
		}
	}
}




