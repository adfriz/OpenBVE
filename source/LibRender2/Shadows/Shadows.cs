using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using LibRender2.Objects;
using LibRender2.Shaders;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Objects;
using LibRender2.SilkNet;
using OpenBveApi.Textures;

namespace LibRender2.ShadowMapping
{
	/// <summary>
	/// Manages the Cascaded Shadow Mapping (CSM) system, including depth passes and shader binding.
	/// </summary>
	public class Shadows
	{
		private readonly BaseRenderer renderer;

		/// <summary>The shadow map textures and framebuffers.</summary>
		internal CascadedShadowMap Map;
		/// <summary>The math engine for computing cascade frustums and matrices.</summary>
		internal CascadedShadowCaster Caster;
		/// <summary>The shader used for rendering the shadow depth pass.</summary>
		internal ShadowDepthShader DepthShader;

		/// <summary>Optional GL 4.3 compute shader used to blur caster depth once per cascade.</summary>
		private ComputeShader filterShader;
		private bool computeValidated;
		private bool computeAvailable;
		private const int FilterImageUnit = 0;
		private const int FilterRadius = 1;

		/// <summary>Per-frame caster lists. Built once and reused for all cascades.</summary>
		private readonly List<FaceState>[] cascadeFaces = { new List<FaceState>(), new List<FaceState>(), new List<FaceState>(), new List<FaceState>() };
		/// <summary>Committed cache state. Shaders always sample the matrix that produced the stored depth.</summary>
		private readonly Matrix4D[] committedMatrices = new Matrix4D[4];
		private readonly Matrix4D[] committedLightViews = new Matrix4D[4];
		private readonly LightSpaceBounds[] committedBounds = new LightSpaceBounds[4];
		private readonly Vector3[] committedCenters = new Vector3[4];
		private readonly float[] committedRadii = new float[4];
		private readonly float[] committedSplits = new float[4];
		private readonly float[] committedBiases = new float[4];
		private readonly float[] committedTexelWorldSizes = new float[4];
		private readonly bool[] committedValid = new bool[4];
		private readonly bool[] cascadeEnabled = new bool[4];
		private readonly bool[] cascadeNeedsRender = new bool[4];
		private int frameIndex;
		private double lastCacheTime;
		private Vector3 lastCameraPosition;
		private Vector3 lastForward;
		private Vector3 lastLightDirection;
		private bool hasCameraHistory;
		private float cameraSpeed;
		private float cameraTurnRate;

		/// <summary>
		/// Manual PCF on a plain depth texture can only average binary comparisons, which gives
		/// visibly quantized (coverage-like) edges. Hardware sampler2DShadow filters the comparison
		/// results bilinearly, so it stays the shadow test until a prefilterable method (e.g. VSM)
		/// is implemented. The compute path is kept here for that future work.
		/// </summary>
		private const bool UseComputeFilter = false;

		/// <summary>Whether shadows are currently active.</summary>
		public bool Enabled;
		/// <summary>The current darkness of the shadows (0.0 to 1.0).</summary>
		public float Strength;

		// Reference tuning for ComputeEffectiveFilterRadius: Medium preset (300m / 3 cascades) with 2048px maps.
		private const double ReferenceDistPerCascade = 100.0;
		private const double ReferenceResolution = 2048.0;
		private const double MinDistFactor = 0.7;
		private const double MaxDistFactor = 1.8;
		private const double MinResFactor = 0.7;
		private const double MaxResFactor = 1.4;
		private const double MinFilterRadius = 0.5;
		private const double MaxFilterRadius = 3.0;
		private const float MinNormalBiasTexels = 0.0f;
		private const float MaxNormalBiasTexels = 4.0f;
		/// <summary>
		/// Strength of the receiver-plane depth bias. 1.0 means "use the exact depth of the
		/// receiving surface at every PCF tap", which is the geometrically correct value.
		/// </summary>
		private const float ReceiverPlaneBias = 1.0f;

		public Shadows(BaseRenderer renderer)
		{
			this.renderer = renderer;
		}

		// Rolling window used only to report a steady draw-call figure; see RenderPass.
		private readonly int[] drawCallHistory = new int[16];
		private int drawCallHistoryIndex;
		private int drawCallHistoryCount;

		/// <summary>
		/// Initializes (or reinitializes) shadow mapping from current options.
		/// </summary>
		public void Initialize()
		{
			var opts = renderer.currentOptions;

			// The caster sphere cache holds strong references to meshes, so drop it whenever
			// shadows are (re)initialised. Initialize runs on renderer setup, i.e. per route load.
			ShadowCulling.ClearCache();

			if (opts.ShadowResolution == ShadowMapResolution.Off)
			{
				Dispose();
				Enabled = false;
				renderer.fileSystem.AppendToLogFile("[CSM] Shadows disabled by user setting.");
				return;
			}

			int resolution = Math.Max(1, (int)opts.ShadowResolution);
			int cascadeCount = (int)opts.ShadowCascades;
			bool autoResolution = opts.ShadowAutoCascadeResolution;
			Silk.NET.OpenGL.InternalFormat depthFormat = opts.ShadowHighPrecision
				? Silk.NET.OpenGL.InternalFormat.DepthComponent24
				: Silk.NET.OpenGL.InternalFormat.DepthComponent16;
			double shadowDistance = opts.ShadowDrawDistance == ShadowDistance.ViewingDistance ? opts.ViewingDistance : (double)(int)opts.ShadowDrawDistance;
			shadowDistance = Math.Max(1.0, shadowDistance);
			Strength = (float)opts.ShadowStrength;

			try
			{
				if (Map == null)
				{
					Map = new CascadedShadowMap(cascadeCount, resolution, autoResolution, depthFormat);
				}
				else
				{
					Map.Resize(cascadeCount, resolution, autoResolution, depthFormat);
				}

				if (Caster == null || cascadeCount != Caster.CascadeCount)
				{
					Caster = new CascadedShadowCaster(cascadeCount);
				}

				Caster.ShadowDistance = shadowDistance;
				Caster.Resolution = resolution;
				Caster.Resolutions = Map.Resolutions;
				Caster.SplitLambda = 0.75;
				Caster.DepthMargin = 40.0;
				// Tallest occluder expected to cast into the visible receiver volume. Divided by
				// tan(sun elevation) it becomes the along-light pullback, which is what keeps the
				// shadows of buildings that are behind the camera from vanishing.
				Caster.ReferenceCasterHeight = 120.0;
				Caster.FilterRadius = ComputeEffectiveFilterRadius();
				Caster.UseFilterPadding = true;

				if (DepthShader == null)
				{
					DepthShader = new ShadowDepthShader(renderer, "shadow_depth", "shadow_depth", true);
				}

				// Hardware PCF is the shadow test until a prefilterable method is validated.
				bool supportsCompute = UseComputeFilter && renderer.Capabilities != null && renderer.Capabilities.IsAtLeast(4, 3);
				if (!computeValidated)
				{
					computeAvailable = supportsCompute && ValidateComputePath();
					computeValidated = true;
				}
				else
				{
					// A runtime failure may have disposed the compute program; keep it disabled
					// for the session, but restore it when shadows are simply toggled back on.
					computeAvailable = supportsCompute && filterShader != null;
				}

				if (computeAvailable)
				{
					Map.SetShadowCompareMode(false);
					Map.EnableFiltering();
					renderer.fileSystem.AppendToLogFile("[CSM] Using GL 4.3 compute depth filter.");
				}
				else
				{
					Map.SetShadowCompareMode(true);
					Map.DisableFiltering();
					renderer.fileSystem.AppendToLogFile("[CSM] Using GL 4.1 hardware PCF path.");
				}

				Enabled = true;
				string cascadeResolutions = string.Join(", ", Map.Resolutions);
				renderer.fileSystem.AppendToLogFile($"[CSM] Initialized: {cascadeCount} cascades [{cascadeResolutions}] in one {Map.AtlasWidth}x{Map.AtlasHeight} atlas, depth={(opts.ShadowHighPrecision ? 24 : 16)}bit, auto={autoResolution}, distance={shadowDistance}m, strength={Strength:P0}");
				renderer.fileSystem.AppendToLogFile("[CSM] Staggered cascade cache active (cascade 0 every frame, later cascades on a 2/4 frame cycle, invalidated early by camera speed and turn rate).");
			}
			catch (Exception ex)
			{
				renderer.fileSystem.AppendToLogFile($"[CSM] Init failed: {ex.Message}");
				Enabled = false;
				SilkGl.Context?.GetError();
			}
		}

		/// <summary>
		/// Compiles and dispatches the compute shader once against a 1x1 texture before it is used
		/// in production. Drivers that report 4.3 but fail here are silently routed to 4.1.
		/// </summary>
#if NETFRAMEWORK
		[HandleProcessCorruptedStateExceptions]
#endif
		private bool ValidateComputePath()
		{
			try
			{
				ComputeShader shader = new ComputeShader("shadow_filter");
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				if (gl == null)
				{
					throw new InvalidOperationException("Silk.NET.OpenGL unavailable");
				}
				int canary = (int)gl.GenTexture();
				gl.ActiveTexture(Silk.NET.OpenGL.TextureUnit.Texture0);
				gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)canary);
				unsafe
				{
					gl.TexImage2D(Silk.NET.OpenGL.TextureTarget.Texture2D, 0, Silk.NET.OpenGL.InternalFormat.R32f, 1, 1, 0,
						Silk.NET.OpenGL.PixelFormat.Red, Silk.NET.OpenGL.PixelType.Float, (void*)IntPtr.Zero);
				}
				gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMinFilter, (int)Silk.NET.OpenGL.TextureMinFilter.Nearest);
				gl.TexParameter(Silk.NET.OpenGL.TextureTarget.Texture2D, Silk.NET.OpenGL.TextureParameterName.TextureMagFilter, (int)Silk.NET.OpenGL.TextureMagFilter.Nearest);
				gl.BindImageTexture(FilterImageUnit, (uint)canary, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, Silk.NET.OpenGL.InternalFormat.R32f);

				shader.Activate();
				shader.SetInt("uRadius", FilterRadius);
				shader.Dispatch(1, 1, 1);
				gl.MemoryBarrier(Silk.NET.OpenGL.MemoryBarrierMask.ShaderImageAccessBarrierBit | Silk.NET.OpenGL.MemoryBarrierMask.TextureFetchBarrierBit);
				ComputeShader.Deactivate();

				gl.BindImageTexture(FilterImageUnit, 0, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, Silk.NET.OpenGL.InternalFormat.R32f);
				gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, 0);
				Silk.NET.OpenGL.GLEnum error = gl.GetError();
				gl.DeleteTexture((uint)canary);
				if ((int)error != 0)
				{
					shader.Dispose();
					renderer.fileSystem.AppendToLogFile("[CSM] Compute canary failed with GL error: " + error);
					return false;
				}
				filterShader = shader;
				return true;
			}
			catch (Exception ex)
			{
				SilkGl.Context?.GetError();
				renderer.fileSystem.AppendToLogFile("[CSM] Compute canary unavailable: " + ex.Message);
				return false;
			}
		}

		/// <summary>Blurs each cascade's raw depth on the GPU after the depth pass.</summary>
		private void RunComputeFilter()
		{
			try
			{
				renderer.dummyVao?.Bind();
				filterShader.Activate();
				// Radius 0: copy raw caster depth into the float target. Blurring depth here and
				// comparing once is invalid (average(d<z) != average(d)<z) and produced blobby,
				// displaced edges. The fragment shader now filters the comparison results instead.
				filterShader.SetInt("uRadius", 0);
				int groups = (Map.Resolution + 7) / 8;
				// Legacy path: the input is now one atlas texture shared by all cascades.
				// This path is disabled by UseComputeFilter; tile-aware filtering is future work.
				TextureBinder.Bind(0, Map.AtlasTexture);

				for (int i = 0; i < Map.CascadeCount; i++)
				{
					Map.BindFilteredForWriting(i, FilterImageUnit);
					filterShader.Dispatch(groups, groups, 1);
				}
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				if (gl != null)
				{
					gl.MemoryBarrier(Silk.NET.OpenGL.MemoryBarrierMask.ShaderImageAccessBarrierBit | Silk.NET.OpenGL.MemoryBarrierMask.TextureFetchBarrierBit);
					gl.BindImageTexture(FilterImageUnit, 0, 0, false, 0, Silk.NET.OpenGL.BufferAccessARB.WriteOnly, Silk.NET.OpenGL.InternalFormat.R32f);
				}
				ComputeShader.Deactivate();

				Silk.NET.OpenGL.GLEnum error = gl != null ? gl.GetError() : (Silk.NET.OpenGL.GLEnum)0;
				if ((int)error != 0)
				{
					throw new InvalidOperationException("Compute filter reported GL error " + error);
				}
			}
			catch (Exception ex)
			{
				renderer.fileSystem.AppendToLogFile("[CSM] Compute filter failed, reverting to GL 4.1: " + ex.Message);
				DisableComputePath();
			}
		}

		/// <summary>Permanently disables compute for this session and restores hardware PCF state.</summary>
		private void DisableComputePath()
		{
			computeAvailable = false;
			Map?.SetShadowCompareMode(true);
			Map?.DisableFiltering();
			filterShader?.Dispose();
			filterShader = null;
		}

		/// <summary>
		/// Performs the shadow depth pass for all cascades that need updating.
		/// </summary>
		public void RenderPass()
		{
			// Fold the previous frame's count into the rolling mean before it is reset. A
			// 16-frame window spans exactly four cascade-cache cycles, so a steady scene
			// reports one steady number even though the per-frame work alternates.
			drawCallHistory[drawCallHistoryIndex] = renderer.ShadowDrawCalls;
			drawCallHistoryIndex = (drawCallHistoryIndex + 1) % drawCallHistory.Length;
			if (drawCallHistoryCount < drawCallHistory.Length)
			{
				drawCallHistoryCount++;
			}
			int drawCallTotal = 0;
			for (int i = 0; i < drawCallHistoryCount; i++)
			{
				drawCallTotal += drawCallHistory[i];
			}
			renderer.ShadowDrawCallsSmoothed = drawCallTotal / drawCallHistoryCount;

			renderer.ShadowDrawCalls = 0;
			renderer.ShadowFallbackDrawCalls = 0;
			renderer.ShadowInstancedDrawCalls = 0;

			if (!Enabled || Map == null || Caster == null || DepthShader == null ||
				(renderer.currentOptions.RealisticSky && renderer.Lighting.OptionLightPosition.Y < 0.0))
			{
				return;
			}

			Vector3 lightDir = new Vector3(
				-renderer.Lighting.OptionLightPosition.X,
				-renderer.Lighting.OptionLightPosition.Y,
				renderer.Lighting.OptionLightPosition.Z
			);
			if (lightDir.IsNullVector())
			{
				return;
			}

			Caster.Resolutions = Map.Resolutions;
			Caster.FilterRadius = ComputeEffectiveFilterRadius();
			if (renderer.currentOptions.ShadowDrawDistance == ShadowDistance.ViewingDistance)
			{
				Caster.ShadowDistance = renderer.currentOptions.ViewingDistance;
			}
			Caster.Update(lightDir, renderer.CurrentViewMatrix, renderer.CurrentProjectionMatrix, 0.1,
				renderer.Camera.VerticalViewingAngle, renderer.Screen.AspectRatio);
			UpdateCache(lightDir);

			for (int i = 0; i < Caster.CascadeCount; i++)
			{
				// A cascade that is currently disabled has no trustworthy tile (it either had
				// no casters or was never built), so the cache interval must not keep it off:
				// force a rebuild so casters appearing in it are picked up immediately.
				if (!cascadeEnabled[i])
				{
					cascadeNeedsRender[i] = true;
				}
			}

			for (int i = 0; i < cascadeFaces.Length; i++)
			{
				// A cached cascade keeps last frame's list and its previous enable flag.
				if (i < Caster.CascadeCount && cascadeNeedsRender[i])
				{
					cascadeFaces[i].Clear();
				}
			}
			CollectCasterFaces();

			bool anyRendered = false;
			for (int i = 0; i < Caster.CascadeCount; i++)
			{
				if (!cascadeNeedsRender[i])
				{
					continue;
				}
				cascadeEnabled[i] = committedValid[i] && cascadeFaces[i].Count > 0 &&
					(committedSplits[i] > 0.0f || i == 0);
			}

			renderer.CurrentShader?.Deactivate();
			DepthShader.Activate();
			SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.DepthTest);
			SilkGl.Context?.DepthFunc(Silk.NET.OpenGL.DepthFunction.Less);
			if (renderer.OptionBackFaceCulling)
			{
				SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.CullFace);
				SilkGl.Context?.CullFace(Silk.NET.OpenGL.TriangleFace.Front);
			}
			else
			{
				SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
			}
			SilkGl.Context?.DepthMask(true);
			DepthShader.SetTexture(0);

			// Pancake off-screen casters instead of clipping them away. This is essential
			// for long shadows from buildings that are outside the camera view.
			bool depthClampWasEnabled = SilkGl.Context != null && SilkGl.Context.IsEnabled(Silk.NET.OpenGL.EnableCap.DepthClamp);
			SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.DepthClamp);

			Map.BindAtlasForWriting();
			// glClearBuffer ignores the scissor test, so the per-tile clear below must go
			// through GL.Clear. That means setting the clear value explicitly first.
			SilkGl.Context?.ClearDepth(1.0);
			SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.ScissorTest);
			for (int i = 0; i < Caster.CascadeCount; i++)
			{
				if (!cascadeEnabled[i] || !cascadeNeedsRender[i])
				{
					continue;
				}
				ShadowTile tile = Map.Tiles[i];
				SilkGl.Context?.Scissor(tile.X, tile.Y, (uint)tile.Size, (uint)tile.Size);
				// Only this cascade's tile is cleared; cached tiles must survive.
				SilkGl.Context?.Clear(Silk.NET.OpenGL.ClearBufferMask.DepthBufferBit);
				Map.SetCascadeViewport(i);
				DepthShader.SetLightSpaceMatrix(committedMatrices[i]);
				int lastVAO = -1;
				// Culling already happened against the swept light-space receiver volume.
				renderer.RenderShadowFaces(DepthShader, cascadeFaces[i], double.MaxValue, ref lastVAO);
				anyRendered = true;
			}
			SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.ScissorTest);
			Map.Unbind();

			if (depthClampWasEnabled == false)
			{
				SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthClamp);
			}

			if (anyRendered && computeAvailable && Map.FilteringEnabled && filterShader != null)
			{
				RunComputeFilter();
			}

			SilkGl.Context?.DepthFunc(Silk.NET.OpenGL.DepthFunction.Lequal);
			SilkGl.Context?.CullFace(Silk.NET.OpenGL.TriangleFace.Front);
			renderer.UpdateGlViewport();
			renderer.LastBoundTexture = null;
		}

		/// <summary>Builds one caster list per cascade using conservative light-space bounds.</summary>
		private void CollectCasterFaces()
		{
			lock (renderer.VisibleObjects.LockObject)
			{
				AddCasterFaces(renderer.VisibleObjects.OpaqueFaces);
				AddCasterFaces(renderer.VisibleObjects.AlphaFaces);
			}
		}

		private void AddCasterFaces(IList<FaceState> faces)
		{
			if (faces == null)
			{
				return;
			}
			for (int f = 0; f < faces.Count; f++)
			{
				FaceState face = faces[f];
				ObjectState state = face?.Object;
				Mesh mesh = state?.Prototype?.Mesh;
				if (mesh == null || mesh.VAO == null || state.DisableShadowCasting ||
					face.Face.Material < 0 || face.Face.Material >= mesh.Materials.Length ||
					face.Face.Vertices.Length == 0)
				{
					continue;
				}
				MeshMaterial material = mesh.Materials[face.Face.Material];
				if ((material.Flags & MaterialFlags.NoShadow) != 0 ||
					material.BlendMode == MeshMaterialBlendMode.Additive)
				{
					continue;
				}

				Vector3 center;
				double radius;
				if (!ShadowCulling.TryGetWorldSphere(state, renderer.Camera.TranslationMatrix, out center, out radius))
				{
					continue;
				}
				for (int i = 0; i < Caster.CascadeCount; i++)
				{
					// Cascades served from the cache this frame are not redrawn, so they need
					// no caster list at all. Skipping them here is the single biggest saving
					// on dense city routes: the sphere transform and box test below run once
					// per visible face per cascade.
					if (!cascadeNeedsRender[i])
					{
						continue;
					}
					if (!committedValid[i] || !committedBounds[i].IsValid)
					{
						continue;
					}
					Vector3 lightCenter = TransformPoint(center, committedLightViews[i]);
					if (committedBounds[i].IntersectsSphere(lightCenter, radius))
					{
						cascadeFaces[i].Add(face);
					}
				}
			}
		}

		/// <summary>
		/// Updates staggered cascade caching. Fast camera motion and light changes invalidate
		/// cached cascades immediately rather than letting shadows lag behind the train.
		/// </summary>
		private void UpdateCache(Vector3 lightDirection)
		{
			frameIndex++;
			double now = DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond;
			double dt = hasCameraHistory && now > lastCacheTime ? Math.Min(0.25, now - lastCacheTime) : 1.0 / 60.0;
			Vector3 cameraPosition = renderer.Camera.AbsolutePosition;
			Vector3 forward = GetCameraForward();
			if (hasCameraHistory && dt > 0.0)
			{
				double dx = cameraPosition.X - lastCameraPosition.X;
				double dy = cameraPosition.Y - lastCameraPosition.Y;
				double dz = cameraPosition.Z - lastCameraPosition.Z;
				cameraSpeed = (float)(Math.Sqrt(dx * dx + dy * dy + dz * dz) / dt);
				double dot = Math.Max(-1.0, Math.Min(1.0, Vector3.Dot(lastForward, forward)));
				cameraTurnRate = (float)(Math.Acos(dot) / dt);
			}
			else
			{
				cameraSpeed = 0.0f;
				cameraTurnRate = 0.0f;
			}
			lastCameraPosition = cameraPosition;
			lastForward = forward;
			lastCacheTime = now;
			hasCameraHistory = true;

			double lightDot = Math.Max(-1.0, Math.Min(1.0, Vector3.Dot(lastLightDirection, lightDirection)));
			bool lightChanged = frameIndex == 1 || Math.Acos(lightDot) > 0.00174533;

			for (int i = 0; i < Caster.CascadeCount; i++)
			{
				// Round-robin the cache so exactly one far cascade is redrawn per frame:
				// cascade 1 on even frames, cascades 2 and 3 on alternating 4-frame slots.
				// An interval/phase pair that lets several fall due on the same frame (or
				// none at all) makes the per-frame draw-call count swing wildly.
				int interval = i == 0 ? 1 : (i == 1 ? 2 : 4);
				int phase = i == 0 ? 0 : (i == 1 ? 0 : (i == 2 ? 1 : 3));
				bool due = frameIndex % interval == phase % interval || lightChanged || !committedValid[i];

				if (!due && committedValid[i])
				{
					double dx = Caster.CascadeCenters[i].X - committedCenters[i].X;
					double dy = Caster.CascadeCenters[i].Y - committedCenters[i].Y;
					double dz = Caster.CascadeCenters[i].Z - committedCenters[i].Z;
					double moved = Math.Sqrt(dx * dx + dy * dy + dz * dz);
					double radiusDelta = Math.Abs(Caster.CascadeRadii[i] - committedRadii[i]);
					double margin = Caster.TexelWorldSizes[i] * 2.0 +
						cameraSpeed * interval * dt +
						cameraTurnRate * interval * Caster.CascadeRadii[i];
					margin = Math.Max(1.0, Math.Min(250.0, margin));
					if (moved + radiusDelta > margin)
					{
						due = true;
					}
				}

				cascadeNeedsRender[i] = due;
				if (!due)
				{
					continue;
				}
				committedMatrices[i] = Caster.LightSpaceMatrices[i];
				committedLightViews[i] = Caster.LightViewMatrices[i];
				committedBounds[i] = Caster.ReceiverBounds[i];
				committedCenters[i] = Caster.CascadeCenters[i];
				committedRadii[i] = Caster.CascadeRadii[i];
				committedSplits[i] = Caster.SplitDistances[i];
				committedBiases[i] = Caster.CascadeBiases[i];
				committedTexelWorldSizes[i] = Caster.TexelWorldSizes[i];
				committedValid[i] = true;
			}
			lastLightDirection = lightDirection;
		}

		private Vector3 GetCameraForward()
		{
			Matrix4D invView = Matrix4D.Inverse(renderer.CurrentViewMatrix);
			Vector4 direction = Vector4.Transform(new Vector4(0.0, 0.0, -1.0, 0.0), invView);
			Vector3 result = new Vector3(direction.X, direction.Y, direction.Z);
			if (result.NormSquared() < 1e-8)
			{
				return new Vector3(0.0, 0.0, -1.0);
			}
			result.Normalize();
			return result;
		}

		private static Vector3 TransformPoint(Vector3 p, Matrix4D m)
		{
			double x = p.X * m.Row0.X + p.Y * m.Row1.X + p.Z * m.Row2.X + m.Row3.X;
			double y = p.X * m.Row0.Y + p.Y * m.Row1.Y + p.Z * m.Row2.Y + m.Row3.Y;
			double z = p.X * m.Row0.Z + p.Y * m.Row1.Z + p.Z * m.Row2.Z + m.Row3.Z;
			double w = p.X * m.Row0.W + p.Y * m.Row1.W + p.Z * m.Row2.W + m.Row3.W;
			if (Math.Abs(w) > 1e-10)
			{
				return new Vector3(x / w, y / w, z / w);
			}
			return new Vector3(x, y, z);
		}

		/// <summary>
		/// Renders a collection of faces while minimizing VAO and texture state switches.
		/// </summary>
		/// <param name="faces">The faces to render.</param>
		/// <param name="lastVAO">A reference to the last bound VAO handle, to avoid redundant binds.</param>
		private void RenderFaces(IEnumerable<FaceState> faces, ref int lastVAO)
		{
			RenderFacesFiltered(faces, ref lastVAO, double.MaxValue);
		}

		/// <summary>
		/// Renders a collection of faces filtered by distance to optimize per-cascade draw calls.
		/// </summary>
		/// <param name="faces">The faces to render.</param>
		/// <param name="lastVAO">A reference to the last bound VAO handle, to avoid redundant binds.</param>
		/// <param name="maxDistanceSquared">The squared maximum distance from camera for an object to cast shadows into this cascade.</param>
		private void RenderFacesFiltered(IEnumerable<FaceState> faces, ref int lastVAO, double maxDistanceSquared)
		{
			Vector3 cameraPos = renderer.Camera.AbsolutePosition;

			foreach (var face in faces)
			{
				if (face.Object.Prototype.Mesh.VAO == null || face.Object.DisableShadowCasting)
				{
					continue;
				}

				ObjectState state = face.Object;

				// Per-cascade distance culling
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

				DepthShader.SetModelMatrix(state.ModelMatrix * renderer.Camera.TranslationMatrix);
				DepthShader.SetTextureMatrix(state.TextureTranslation);

				var material = face.Object.Prototype.Mesh.Materials[face.Face.Material];
				if ((material.Flags & MaterialFlags.NoShadow) != 0 || material.BlendMode == MeshMaterialBlendMode.Additive)
				{
					continue;
				}
				if (material.DaytimeTexture != null && renderer.currentHost.LoadTexture(ref material.DaytimeTexture, (OpenGlTextureWrapMode)(material.WrapMode ?? OpenGlTextureWrapMode.ClampClamp)))
				{
					TextureBinder.Bind(0, material.DaytimeTexture.OpenGlTextures[(int)(material.WrapMode ?? OpenGlTextureWrapMode.ClampClamp)].Name);
					DepthShader.SetHasTexture(true);
				}
				else
				{
					DepthShader.SetHasTexture(false);
				}

				DepthShader.SetAlphaCutoff(0.5f);
				DepthShader.SetMaterialAlpha(material.Color.A / 255.0f);
				DepthShader.SetMaterialFlags(material.Flags);
				
				if (state.Matricies != null && state.Matricies.Length > 0)
				{
					DepthShader.SetCurrentAnimationMatricies(state);
					UniformBufferStore.Bind(0, state.MatrixBufferIndex);
				}

				VertexArrayObject vao = (VertexArrayObject)face.Object.Prototype.Mesh.VAO;
				if (vao.handle != lastVAO)
				{
					vao.Bind();
					lastVAO = vao.handle;
				}
				if (renderer.OptionBackFaceCulling)
				{
					if ((face.Face.Flags & FaceFlags.Face2Mask) != 0)
					{
						// Double-sided faces (Face2) must not be culled to ensure they cast shadows from both sides
						SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
					}
					else
					{
						SilkGl.Context?.Enable(Silk.NET.OpenGL.EnableCap.CullFace);
					}
				}
				Silk.NET.OpenGL.PrimitiveType drawMode = renderer.GetPrimitiveType(face.Face.Flags);
				vao.Draw(drawMode, face.Face.IboStartIndex, face.Face.Vertices.Length);
			}
		}

		/// <summary>
		/// Passes the atlas tile rectangles to the shader. Each cascade keeps its own light-space
		/// matrix but shares one depth texture, so the shader needs the UV transform per cascade.
		/// </summary>
		private void SetTileUniforms(Shader shader)
		{
			double texelX = 1.0 / Map.AtlasWidth;
			double texelY = 1.0 / Map.AtlasHeight;
			Vector2 texelSize = new Vector2(texelX, texelY);
			for (int i = 0; i < Caster.CascadeCount && i < Map.Tiles.Length; i++)
			{
				ShadowTile tile = Map.Tiles[i];
				Vector4 rect = new Vector4(
					tile.X * texelX,
					tile.Y * texelY,
					tile.Size * texelX,
					tile.Size * texelY);
				shader.SetShadowTile(i, rect, texelSize);
			}
		}

		/// <summary>
		/// Binds shadow data to the main scene shader.
		/// </summary>
		public void Bind(Shader shader)
		{
			if (!Enabled || Map == null || Caster == null ||
				(renderer.currentOptions.RealisticSky && renderer.Lighting.OptionLightPosition.Y < 0.0))
			{
				shader.SetShadowEnabled(false);
				shader.SetShadowFiltered(false);
				// To satisfy strict OpenGL drivers, always bind something to the shadow map units
				// even if shadow is disabled, to avoid "sampler collision" errors.
				for (int i = 0; i < 4; i++)
				{
					TextureBinder.Bind(4 + i, renderer.nullDepthMap);
					TextureBinder.Bind(8 + i, 0);
				}
				TextureBinder.ResetActiveUnit();
				return;
			}

			shader.Activate();
			shader.SetShadowEnabled(true);
			shader.SetShadowStrength((float)renderer.currentOptions.ShadowStrength);
			shader.SetShadowSmooth(renderer.currentOptions.ShadowSmooth);
			shader.SetShadowFilterRadius(ComputeEffectiveFilterRadius());
			// Blender-style angular size: degrees in options, radians in the shader.
			shader.SetShadowLightAngle((float)(Math.Max(0.0, renderer.currentOptions.ShadowLightAngle) * Math.PI / 180.0));
			shader.SetCurrentViewMatrix(renderer.CurrentViewMatrix);

			if (computeAvailable && Map.FilteringEnabled)
			{
				// The depth textures have compare mode disabled for raw reads in the compute pass,
				// so the legacy sampler2DShadow uniforms must not reference them.
				for (int i = 0; i < 4; i++)
				{
					TextureBinder.Bind(4 + i, renderer.nullDepthMap);
				}
				TextureBinder.ResetActiveUnit();
				shader.SetShadowFiltered(true);
				Map.BindFilteredForReading(Silk.NET.OpenGL.TextureUnit.Texture8);
			}
			else
			{
				Map.BindAtlasForReading(Silk.NET.OpenGL.TextureUnit.Texture4);
				shader.SetShadowFiltered(false);
				for (int i = 0; i < 4; i++)
				{
					TextureBinder.Bind(8 + i, 0);
				}
				TextureBinder.ResetActiveUnit();
			}

			// Every cascade samples the same atlas sampler; the tile transform selects the region.
			shader.SetCascadeShadowMapUnit(0, 4);
			SetTileUniforms(shader);

			int cascadeCount = Caster.CascadeCount;
			// Normal bias is in Unity-style texel units (typical 0.3-1.0). Clamp so a stale
			// config (old 2.0x multiplier default) can't detach shadows catastrophically.
			float normalBiasTexels = Math.Max(MinNormalBiasTexels, Math.Min(MaxNormalBiasTexels, (float)renderer.currentOptions.ShadowNormalBias));
			for (int i = 0; i < cascadeCount; i++)
			{
				shader.SetCascadeLightSpaceMatrix(i, committedValid[i] ? committedMatrices[i] : Caster.LightSpaceMatrices[i]);
				// Split distance = the view-space Z where this cascade ends.
				shader.SetShadowSplitDistance(i, committedValid[i] ? committedSplits[i] : Caster.SplitDistances[i]);
				shader.SetCascadeBias(i, (committedValid[i] ? committedBiases[i] : Caster.CascadeBiases[i]) + (float)renderer.currentOptions.ShadowBias);
				shader.SetNormalBias(i, normalBiasTexels);
				shader.SetTexelWorldSize(i, committedValid[i] ? committedTexelWorldSizes[i] : Caster.TexelWorldSizes[i]);
				shader.SetShadowCascadeEnabled(i, cascadeEnabled[i] && committedValid[i]);
			}

			for (int i = cascadeCount; i < 4; i++)
			{
				shader.SetShadowSplitDistance(i, 0.0f);
				shader.SetTexelWorldSize(i, cascadeCount > 0 ? Caster.TexelWorldSizes[cascadeCount - 1] : 0.05f);
				shader.SetShadowCascadeEnabled(i, false);
			}
			shader.SetShadowCascadeCount(cascadeCount);
			// Receiver-plane bias is geometrically exact, so it is safe at full strength:
			// it only predicts where the receiving plane sits at each PCF tap and never
			// inflates the caster, so it cannot detach a contact shadow the way a large
			// constant depth bias would.
			shader.SetShadowReceiverBias(ReceiverPlaneBias);
		}

		/// <summary>
		/// Auto-scales the filter radius by cascade count, shadow distance and resolution
		/// so softness stays perceptually consistent: far distance / few cascades / high res → slightly larger texel radius.
		/// </summary>
		private float ComputeEffectiveFilterRadius()
		{
			double baseRadius = renderer.currentOptions.ShadowFilterRadius;

			double shadowDist = renderer.currentOptions.ShadowDrawDistance == ShadowDistance.ViewingDistance
				? renderer.currentOptions.ViewingDistance
				: (double)(int)renderer.currentOptions.ShadowDrawDistance;
			int optCascadeCount = Math.Max(1, (int)renderer.currentOptions.ShadowCascades);
			int res = Math.Max(512, (int)renderer.currentOptions.ShadowResolution);

			double actualDistPerCascade = shadowDist / optCascadeCount;
			double distFactor = Math.Sqrt(actualDistPerCascade / ReferenceDistPerCascade);
			distFactor = Math.Max(MinDistFactor, Math.Min(MaxDistFactor, distFactor));

			double resFactor = Math.Sqrt((double)res / ReferenceResolution);
			resFactor = Math.Max(MinResFactor, Math.Min(MaxResFactor, resFactor));

			double effectiveRadius = baseRadius * distFactor * resFactor;
			effectiveRadius = Math.Max(MinFilterRadius, Math.Min(MaxFilterRadius, effectiveRadius));
			return (float)effectiveRadius;
		}

		/// <summary>
		/// Disposes shadow resources.
		/// </summary>
		public void Dispose()
		{
			filterShader?.Dispose();
			filterShader = null;
			computeAvailable = false;
			Map?.Dispose();
			Map = null;
			DepthShader?.Dispose();
			DepthShader = null;
			Caster = null;
			ShadowCulling.ClearCache();
			for (int i = 0; i < cascadeFaces.Length; i++)
			{
				cascadeFaces[i].Clear();
				committedValid[i] = false;
				cascadeEnabled[i] = false;
				cascadeNeedsRender[i] = false;
			}
			hasCameraHistory = false;
			lastLightDirection = Vector3.Zero;
			Enabled = false;
		}
	}
}
