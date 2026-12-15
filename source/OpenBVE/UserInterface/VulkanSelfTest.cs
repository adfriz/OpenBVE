using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LibRender2.Vulkan;
using OpenBveApi.Objects;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.Windowing;

namespace OpenBve
{
	/// <summary>
	/// Hidden live Vulkan backend test (`--vulkan-test[=result.txt]`): creates a real
	/// Silk Vulkan window, brings up <see cref="VulkanBackend"/> (instance, VkSurface,
	/// device, swapchain, SPIR-V triangle pipeline when available) and presents
	/// frames (clear color + triangle). Writes PASS/FAIL lines to the result file
	/// (default: vulkan-test.result.txt in the working directory) and exits 0/1.
	/// The window stays up for the presented frames so an external screenshot can
	/// confirm the pixels; the in-process check is successful presents.
	/// </summary>
	internal static class VulkanSelfTest
	{
		// Orbit camera state shared by the scene/route/consist harnesses (drag to orbit, wheel to zoom).
		// Env overrides (OPENBVE_VK_AZIMUTH / _ELEVATION / _DISTSCALE) allow scripted framing for screenshots.
		private static readonly bool rendererCameraMode = Environment.GetEnvironmentVariable("OPENBVE_VK_RENDERERCAM") == "1";
		private static double camAzimuth = EnvDouble("OPENBVE_VK_AZIMUTH", 0.6);
		private static double camElevation = EnvDouble("OPENBVE_VK_ELEVATION", 0.32);
		private static double camDistScale = EnvDouble("OPENBVE_VK_DISTSCALE", 0.6);

		private static double EnvDouble(string name, double fallback)
		{
			double value;
			return double.TryParse(Environment.GetEnvironmentVariable(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value) ? value : fallback;
		}
		private static bool camDragging;
		private static bool camUserControl;
		private static int camLastX;
		private static int camLastY;
		private static Silk.NET.Input.IInputContext orbitInput;

		private static void AttachOrbitInput(IWindow window)
		{
			orbitInput = window.CreateInput();
			if (orbitInput.Mice.Count == 0)
			{
				return;
			}
			Silk.NET.Input.IMouse mouse = orbitInput.Mice[0];
			mouse.MouseDown += (m, button) =>
			{
				camDragging = button == Silk.NET.Input.MouseButton.Left;
				camUserControl = true;
				camLastX = (int)m.Position.X;
				camLastY = (int)m.Position.Y;
			};
			mouse.MouseUp += (m, button) => { camDragging = false; };
			mouse.MouseMove += (m, pos) =>
			{
				int x = (int)pos.X;
				int y = (int)pos.Y;
				if (camDragging)
				{
					camAzimuth += (x - camLastX) * 0.01;
					camElevation = Math.Max(-0.2, Math.Min(1.2, camElevation + (y - camLastY) * 0.005));
				}
				camLastX = x;
				camLastY = y;
			};
			mouse.Scroll += (m, wheel) =>
			{
				camUserControl = true;
				camDistScale = Math.Max(0.12, Math.Min(2.5, camDistScale * (wheel.Y > 0 ? 0.9 : 1.11)));
			};
		}

		internal static bool IsRequested(string[] args)
		{
			foreach (string arg in args)
			{
				if (arg == "--vulkan-test" || arg.StartsWith("--vulkan-test=", StringComparison.Ordinal)) return true;
				if (arg == "--vulkan-scene-test" || arg.StartsWith("--vulkan-scene-test=", StringComparison.Ordinal)) return true;
				if (arg == "--vulkan-route-test" || arg.StartsWith("--vulkan-route-test=", StringComparison.Ordinal)) return true;
				if (arg == "--vulkan-consist-test" || arg.StartsWith("--vulkan-consist-test=", StringComparison.Ordinal)) return true;
			}
			return false;
		}

		private static bool IsConsistMode(string[] args)
		{
			foreach (string arg in args)
			{
				if (arg.StartsWith("--vulkan-consist-test", StringComparison.Ordinal)) return true;
			}
			return false;
		}

		private static string ConsistDir(string[] args)
		{
			foreach (string arg in args)
			{
				if (arg.StartsWith("--vulkan-consist-test=", StringComparison.Ordinal))
				{
					string path = arg.Substring("--vulkan-consist-test=".Length);
					if (!string.IsNullOrEmpty(path)) return path;
				}
			}
			return null;
		}

		private static bool IsRouteMode(string[] args)
		{
			foreach (string arg in args)
			{
				if (arg.StartsWith("--vulkan-route-test", StringComparison.Ordinal)) return true;
			}
			return false;
		}

		private static string RoutePath(string[] args)
		{
			foreach (string arg in args)
			{
				if (arg.StartsWith("--vulkan-route-test=", StringComparison.Ordinal))
				{
					string path = arg.Substring("--vulkan-route-test=".Length);
					if (!string.IsNullOrEmpty(path)) return path;
				}
			}
			return null;
		}

		private static bool IsSceneMode(string[] args)
		{
			foreach (string arg in args)
			{
				if (arg.StartsWith("--vulkan-scene-test", StringComparison.Ordinal)) return true;
			}
			return false;
		}

		private static string SceneObjectPath(string[] args)
		{
			foreach (string arg in args)
			{
				if (arg.StartsWith("--vulkan-scene-test=", StringComparison.Ordinal))
				{
					string path = arg.Substring("--vulkan-scene-test=".Length);
					if (!string.IsNullOrEmpty(path)) return path;
				}
			}
			return null;
		}

		private static string OutputPath(string[] args)
		{
			foreach (string arg in args)
			{
				if (arg.StartsWith("--vulkan-test=", StringComparison.Ordinal))
				{
					string path = arg.Substring("--vulkan-test=".Length);
					if (!string.IsNullOrEmpty(path)) return path;
				}
			}
			return Path.Combine(Directory.GetCurrentDirectory(), "vulkan-test.result.txt");
		}

		internal static void Run(string[] args)
		{
			if (IsConsistMode(args))
			{
				RunConsist(args);
				return;
			}
			if (IsRouteMode(args))
			{
				RunRoute(args);
				return;
			}
			if (IsSceneMode(args))
			{
				RunScene(args);
				return;
			}
			string resultPath = OutputPath(args);
			var results = new List<string>();
			bool ok = false;
			IWindow window = null;
			VulkanBackend backend = null;
			try
			{
				Silk.NET.Windowing.Window.PrioritizeGlfw();
				WindowOptions options = WindowOptions.DefaultVulkan;
				options.Size = new Vector2D<int>(800, 600);
				options.Title = "OpenBVE Vulkan test";
				options.IsVisible = true;
				window = Silk.NET.Windowing.Window.Create(options);
				window.Initialize();
				AttachOrbitInput(window);
				results.Add("window created, VkSurface=" + (window.VkSurface != null));

				backend = VulkanBackend.TryCreate(window, message =>
				{
					results.Add(message);
					try { Program.FileSystem?.AppendToLogFile(message); } catch { }
					Console.WriteLine(message);
				});
				if (backend == null)
				{
					results.Add("FAIL backend unavailable (see log lines above)");
				}
				else
				{
					int presented = 0;
					for (int frame = 0; frame < 150; frame++)
					{
						window.DoEvents();
						if (backend.DrawFrame(0.05f, 0.10f, 0.25f, 1.0f))
						{
							presented++;
						}
					}
					results.Add("frames presented: " + presented + "/150, device: " + backend.DeviceName + ", triangle: " + backend.TriangleAvailable);
					ok = presented >= 100;
					results.Add(ok ? "PASS vulkan backend presented frames" : "FAIL too few presented frames");
					// Hold the presented image up until the window is closed, so an
					// external screenshot can verify the pixels actually landed.
					while (!window.IsClosing)
					{
						window.DoEvents();
						backend.DrawFrame(0.05f, 0.10f, 0.25f, 1.0f);
					}
				}
			}
			catch (Exception ex)
			{
				results.Add("FAIL exception: " + ex);
			}
			finally
			{
				try { backend?.Dispose(); } catch { }
				try { ((IDisposable)window)?.Dispose(); } catch { }
			}
			results.Add(ok ? "RESULT PASS" : "RESULT FAIL");
			try
			{
				string directory = Path.GetDirectoryName(Path.GetFullPath(resultPath));
				if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
				File.WriteAllLines(resultPath, results.ToArray());
			}
			catch { }
			foreach (string line in results) Console.WriteLine(line);
			Environment.Exit(ok ? 0 : 1);
		}

		/// <summary>
		/// Parallel Vulkan scene path proof: parse a real object file with the normal
		/// plugin pipeline (CPU meshes), flatten it to a triangle soup, upload it to a
		/// Vulkan vertex buffer, and present it rotating slowly (push-constant MVP).
		/// Local (untransformed) object space only — no world placement, textures or
		/// animation states beyond each mesh's first state.
		/// </summary>
		private static void RunScene(string[] args)
		{
			string resultPath = Path.Combine(Directory.GetCurrentDirectory(), "vulkan-scene-test.result.txt");
			var results = new List<string>();
			bool ok = false;
			IWindow window = null;
			VulkanBackend backend = null;
			try
			{
				string objectPath = SceneObjectPath(args);
				if (string.IsNullOrEmpty(objectPath))
				{
					objectPath = OpenBveApi.Path.CombineFile(Program.FileSystem.GetDataFolder("Compatibility"), "Limits/limit_2_digits.csv");
				}
				results.Add("object: " + objectPath + " exists=" + File.Exists(objectPath));

				// Object parsing registers textures through the renderer; ensure the
				// TextureManager exists (same lazy construction as GLPageHost.InitializeShared).
				if (Program.Renderer.TextureManager == null)
				{
					var ctor = typeof(LibRender2.Textures.TextureManager).GetConstructor(
						System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null,
						new[] { typeof(OpenBveApi.Hosts.HostInterface), typeof(LibRender2.BaseRenderer) }, null);
					Program.Renderer.TextureManager = (LibRender2.Textures.TextureManager)ctor.Invoke(new object[] { Program.CurrentHost, Program.Renderer });
					results.Add("texture manager ensured");
				}

				string pluginError;
				bool pluginsOk = Program.CurrentHost.LoadPlugins(Program.FileSystem, Interface.CurrentOptions, out pluginError, null, Program.Renderer);
				results.Add("plugins loaded: " + pluginsOk + (pluginsOk ? "" : " (" + pluginError + ")"));
				if (!pluginsOk)
				{
					throw new InvalidOperationException("plugin load failed: " + pluginError);
				}

				if (!Program.CurrentHost.LoadObject(objectPath, Encoding.UTF8, out UnifiedObject unified))
				{
					throw new InvalidOperationException("LoadObject failed for " + objectPath);
				}
				List<Mesh> meshes = CollectMeshes(unified);
				results.Add("meshes collected: " + meshes.Count);
				float[] soup;
				int vertexCount;
				OpenBveApi.Math.Vector3 center;
				double radius;
				string texturePath;
				BuildSoup(meshes, objectPath, out soup, out vertexCount, out center, out radius, out texturePath);
				results.Add("texture: " + (texturePath ?? "(none)"));
				results.Add("soup vertices: " + vertexCount + ", center=" + center + ", radius=" + radius);
				if (vertexCount == 0)
				{
					throw new InvalidOperationException("object produced no geometry");
				}

				Silk.NET.Windowing.Window.PrioritizeGlfw();
				WindowOptions options = WindowOptions.DefaultVulkan;
				options.Size = new Vector2D<int>(800, 600);
				options.Title = "OpenBVE Vulkan scene test";
				options.IsVisible = true;
				window = Silk.NET.Windowing.Window.Create(options);
				window.Initialize();
				AttachOrbitInput(window);
				backend = VulkanBackend.TryCreate(window, message =>
				{
					results.Add(message);
					try { Program.FileSystem?.AppendToLogFile(message); } catch { }
					Console.WriteLine(message);
				});
				if (backend == null)
				{
					throw new InvalidOperationException("VulkanBackend.TryCreate returned null");
				}
				if (!backend.UploadMesh(soup, vertexCount))
				{
					throw new InvalidOperationException("UploadMesh failed");
				}
				if (!string.IsNullOrEmpty(texturePath) && File.Exists(texturePath))
				{
					backend.UploadTextureEncoded(File.ReadAllBytes(texturePath));
				}
				int presented = 0;
				for (int frame = 0; frame < 150; frame++)
				{
					window.DoEvents();
					SetCameraMvp(backend, center, radius);
					if (frame == 10)
					{
						results.Add("frame10 clip-center: " + ClipOf(center, backend));
					}
					if (backend.DrawFrame(0.05f, 0.10f, 0.25f, 1.0f))
					{
						presented++;
					}
				}
				results.Add("frames presented: " + presented + "/150, mesh pipeline: " + backend.MeshPipelineAvailable + ", vertices: " + backend.MeshVertexCount);
				ok = presented >= 100 && backend.MeshPipelineAvailable && backend.MeshVertexCount == vertexCount;
				results.Add(ok ? "PASS vulkan scene presented" : "FAIL scene presentation incomplete");
				// Park at a fixed three-quarter view for deterministic external capture.
				while (!window.IsClosing)
				{
					window.DoEvents();
					SetCameraMvp(backend, center, radius);
					backend.DrawFrame(0.05f, 0.10f, 0.25f, 1.0f);
				}
			}
			catch (Exception ex)
			{
				results.Add("FAIL exception: " + ex);
			}
			finally
			{
				try { backend?.Dispose(); } catch { }
				try { ((IDisposable)window)?.Dispose(); } catch { }
			}
			results.Add(ok ? "RESULT PASS" : "RESULT FAIL");
			try
			{
				File.WriteAllLines(resultPath, results.ToArray());
			}
			catch { }
			foreach (string line in results) Console.WriteLine(line);
			Environment.Exit(ok ? 0 : 1);
		}

		private static List<Mesh> CollectMeshes(UnifiedObject unified)
		{
			var meshes = new List<Mesh>();
			if (unified is StaticObject staticObject)
			{
				if (staticObject.Mesh != null) meshes.Add(staticObject.Mesh);
			}
			else if (unified is AnimatedObjectCollection collection && collection.Objects != null)
			{
				foreach (AnimatedObject animated in collection.Objects)
				{
					AddAnimatedMesh(animated, meshes);
				}
			}
			// (A bare AnimatedObject is not a UnifiedObject; collections carry them.)
			return meshes;
		}

		private static void AddAnimatedMesh(AnimatedObject animated, List<Mesh> meshes)
		{
			if (animated != null && animated.States != null && animated.States.Length > 0 && animated.States[0].Prototype != null && animated.States[0].Prototype.Mesh != null)
			{
				meshes.Add(animated.States[0].Prototype.Mesh);
			}
		}

		private static void BuildSoup(List<Mesh> meshes, string objectPath, out float[] data, out int vertexCount, out OpenBveApi.Math.Vector3 center, out double radius, out string texturePath)
		{
			var soup = new List<float>();
			texturePath = null;
			OpenBveApi.Math.Vector3 min = new OpenBveApi.Math.Vector3(double.MaxValue, double.MaxValue, double.MaxValue);
			OpenBveApi.Math.Vector3 max = new OpenBveApi.Math.Vector3(double.MinValue, double.MinValue, double.MinValue);
			OpenBveApi.Math.Vector3 lightDir = new OpenBveApi.Math.Vector3(0.35, 0.75, 0.55);
			lightDir.Normalize();
			string objectDir = Path.GetDirectoryName(objectPath);
			foreach (Mesh mesh in meshes)
			{
				if (mesh.Vertices == null || mesh.Faces == null)
				{
					continue;
				}
				if (texturePath == null && mesh.Materials != null)
				{
					foreach (MeshMaterial material in mesh.Materials)
					{
						if (material.DaytimeTexture != null && material.DaytimeTexture.Origin is OpenBveApi.Textures.PathOrigin pathOrigin)
						{
							string candidate = pathOrigin.Path;
							if (!File.Exists(candidate) && !Path.IsPathRooted(candidate))
							{
								candidate = Path.Combine(objectDir, candidate);
							}
							if (File.Exists(candidate))
							{
								texturePath = candidate;
								break;
							}
						}
					}
				}
				foreach (MeshFace face in mesh.Faces)
				{
					if (face.Vertices == null || face.Vertices.Length < 3)
					{
						continue;
					}
					OpenBveApi.Colors.Color32 color = new OpenBveApi.Colors.Color32(255, 255, 255, 255);
					if (mesh.Materials != null && face.Material >= 0 && face.Material < mesh.Materials.Length)
					{
						color = mesh.Materials[face.Material].Color;
					}
					SceneSoup.ExpandFace(face.Flags, face.Vertices.Length, (a, b, c) =>
					{
						AppendSoupVertex(mesh, face.Vertices[a], color, lightDir, soup, ref min, ref max);
						AppendSoupVertex(mesh, face.Vertices[b], color, lightDir, soup, ref min, ref max);
						AppendSoupVertex(mesh, face.Vertices[c], color, lightDir, soup, ref min, ref max);
					});
				}
			}
			data = soup.ToArray();
			vertexCount = soup.Count / 8;
			center = new OpenBveApi.Math.Vector3((min.X + max.X) * 0.5, (min.Y + max.Y) * 0.5, (min.Z + max.Z) * 0.5);
			OpenBveApi.Math.Vector3 diag = max - min;
			radius = Math.Max(0.1, Math.Sqrt(diag.X * diag.X + diag.Y * diag.Y + diag.Z * diag.Z) * 0.5);
		}

		private static void AppendSoupVertex(Mesh mesh, MeshFaceVertex faceVertex, OpenBveApi.Colors.Color32 color, OpenBveApi.Math.Vector3 lightDir, List<float> soup, ref OpenBveApi.Math.Vector3 min, ref OpenBveApi.Math.Vector3 max)
		{
			VertexTemplate vertex = mesh.Vertices[faceVertex.Index];
			OpenBveApi.Math.Vector3 p = vertex.Coordinates;
			// Match GL default.vert (pos.z = -pos.z before modelview). Identity placement here.
			p.Z = -p.Z;
			OpenBveApi.Math.Vector3 n = faceVertex.Normal;
			n.Z = -n.Z;
			double len2 = n.X * n.X + n.Y * n.Y + n.Z * n.Z;
			if (len2 < 1e-12)
			{
				n = new OpenBveApi.Math.Vector3(0.0, 1.0, 0.0);
			}
			else
			{
				n = n / Math.Sqrt(len2);
			}
			double diffuse = Math.Max(0.0, n.X * lightDir.X + n.Y * lightDir.Y + n.Z * lightDir.Z);
			double shade = 0.35 + 0.65 * diffuse;
			soup.Add((float)p.X);
			soup.Add((float)p.Y);
			soup.Add((float)p.Z);
			soup.Add((float)(color.R / 255.0 * shade));
			soup.Add((float)(color.G / 255.0 * shade));
			soup.Add((float)(color.B / 255.0 * shade));
			soup.Add((float)vertex.TextureCoordinates.X);
			soup.Add((float)vertex.TextureCoordinates.Y);
			if (p.X < min.X) min.X = p.X;
			if (p.Y < min.Y) min.Y = p.Y;
			if (p.Z < min.Z) min.Z = p.Z;
			if (p.X > max.X) max.X = p.X;
			if (p.Y > max.Y) max.Y = p.Y;
			if (p.Z > max.Z) max.Z = p.Z;
		}

		/// <summary>
		/// Live route-load exercise for the Vulkan path: parse a real route file through
		/// the normal route plugin (objects register CPU-side only at this stage — VAOs
		/// are deferred to render time, so no GL context is needed), then flatten the
		/// placed static objects near the first station through their model matrices
		/// and present them with the Vulkan backend. Dynamic/animated placed objects
		/// and trains are not included in this slice.
		/// </summary>
		/// <summary>
		/// Train consist exercise for the Vulkan path: loads the three Fujikyu 6000 car
		/// animated objects, transforms each by yaw + track-spacing translation (the
		/// same CPU-side placement route objects use), and presents the consist with
		/// per-car texture groups. Cars are static snapshots (no bogie/animation
		/// functions, no TrainManager-managed trains) — geometry/transform proof.
		/// </summary>
		private static void RunConsist(string[] args)
		{
			string resultPath = Path.Combine(Directory.GetCurrentDirectory(), "vulkan-consist-test.result.txt");
			var results = new List<string>();
			bool ok = false;
			IWindow window = null;
			VulkanBackend backend = null;
			try
			{
				string dir = ConsistDir(args);
				if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
				{
					throw new InvalidOperationException("consist folder not found: " + dir);
				}
				string[] carFiles = { "6501.Animated", "6551.Animated", "6601.Animated" };
				double[] carZ = { -21.0, 0.0, 21.0 };
				double[] carYaw = { 0.0, 0.06, -0.04 };

				if (Program.Renderer.TextureManager == null)
				{
					var ctor = typeof(LibRender2.Textures.TextureManager).GetConstructor(
						System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null,
						new[] { typeof(OpenBveApi.Hosts.HostInterface), typeof(LibRender2.BaseRenderer) }, null);
					Program.Renderer.TextureManager = (LibRender2.Textures.TextureManager)ctor.Invoke(new object[] { Program.CurrentHost, Program.Renderer });
				}
				string pluginError;
				bool pluginsOk = Program.CurrentHost.LoadPlugins(Program.FileSystem, Interface.CurrentOptions, out pluginError, Program.TrainManager, Program.Renderer);
				results.Add("plugins loaded: " + pluginsOk + (pluginsOk ? "" : " (" + pluginError + ")"));
				if (!pluginsOk)
				{
					throw new InvalidOperationException("plugin load failed: " + pluginError);
				}

				var combined = new List<float>();
				var groupTextures = new List<string>();
				var groupStarts = new List<int>();
				var groupCounts = new List<int>();
				OpenBveApi.Math.Vector3 min = new OpenBveApi.Math.Vector3(double.MaxValue, double.MaxValue, double.MaxValue);
				OpenBveApi.Math.Vector3 max = new OpenBveApi.Math.Vector3(double.MinValue, double.MinValue, double.MinValue);
				for (int ci = 0; ci < carFiles.Length; ci++)
				{
					string carPath = Path.Combine(dir, carFiles[ci]);
					if (!File.Exists(carPath))
					{
						results.Add("car missing (skipped): " + carPath);
						continue;
					}
					if (!Program.CurrentHost.LoadObject(carPath, Encoding.UTF8, out UnifiedObject unified))
					{
						throw new InvalidOperationException("LoadObject failed for " + carPath);
					}
					List<Mesh> meshes = CollectMeshes(unified);
					float[] soup;
					int carVertices;
					OpenBveApi.Math.Vector3 ignoredCenter;
					double ignoredRadius;
					string texturePath;
					BuildSoup(meshes, carPath, out soup, out carVertices, out ignoredCenter, out ignoredRadius, out texturePath);
					double cos = Math.Cos(carYaw[ci]);
					double sin = Math.Sin(carYaw[ci]);
					for (int v = 0; v < carVertices; v++)
					{
						int o = v * 8;
						double x = soup[o];
						double z = soup[o + 2];
						double rx = x * cos + z * sin;
						double rz = -x * sin + z * cos + carZ[ci];
						soup[o] = (float)rx;
						soup[o + 2] = (float)rz;
						if (rx < min.X) min.X = rx;
						if (rx > max.X) max.X = rx;
						double py = soup[o + 1];
						if (py < min.Y) min.Y = py;
						if (py > max.Y) max.Y = py;
						if (rz < min.Z) min.Z = rz;
						if (rz > max.Z) max.Z = rz;
					}
					groupTextures.Add(texturePath ?? "");
					groupStarts.Add(combined.Count / 8);
					groupCounts.Add(carVertices);
					combined.AddRange(soup);
					results.Add("car " + carFiles[ci] + ": " + carVertices + " vertices, texture=" + (texturePath ?? "(none)"));
				}
				float[] allSoup = combined.ToArray();
				int vertexCount = allSoup.Length / 8;
				OpenBveApi.Math.Vector3 center = new OpenBveApi.Math.Vector3((min.X + max.X) * 0.5, (min.Y + max.Y) * 0.5, (min.Z + max.Z) * 0.5);
				OpenBveApi.Math.Vector3 diag = max - min;
				double radius = Math.Max(0.1, Math.Sqrt(diag.X * diag.X + diag.Y * diag.Y + diag.Z * diag.Z) * 0.5);
				results.Add("consist soup vertices: " + vertexCount + ", center=" + center + ", radius=" + radius);
				if (vertexCount == 0)
				{
					throw new InvalidOperationException("no car geometry loaded");
				}

				Silk.NET.Windowing.Window.PrioritizeGlfw();
				WindowOptions options = WindowOptions.DefaultVulkan;
				options.Size = new Vector2D<int>(800, 600);
				options.Title = "OpenBVE Vulkan consist test";
				options.IsVisible = true;
				window = Silk.NET.Windowing.Window.Create(options);
				window.Initialize();
				AttachOrbitInput(window);
				backend = VulkanBackend.TryCreate(window, message =>
				{
					results.Add(message);
					try { Program.FileSystem?.AppendToLogFile(message); } catch { }
					Console.WriteLine(message);
				});
				if (backend == null)
				{
					throw new InvalidOperationException("VulkanBackend.TryCreate returned null");
				}
				int[] groupSlots = new int[groupTextures.Count];
				for (int gi = 0; gi < groupTextures.Count; gi++)
				{
					groupSlots[gi] = 0;
					string path = groupTextures[gi];
					if (!string.IsNullOrEmpty(path) && File.Exists(path))
					{
						int slot = backend.AddTextureEncoded(File.ReadAllBytes(path));
						if (slot > 0)
						{
							groupSlots[gi] = slot;
						}
					}
				}
				if (!backend.UploadMeshGroups(allSoup, vertexCount, groupStarts.ToArray(), groupCounts.ToArray(), groupSlots))
				{
					throw new InvalidOperationException("UploadMeshGroups failed");
				}
				int presented = 0;
				for (int frame = 0; frame < 150; frame++)
				{
					window.DoEvents();
					SetCameraMvp(backend, center, radius);
					if (backend.DrawFrame(0.05f, 0.10f, 0.25f, 1.0f))
					{
						presented++;
					}
				}
				results.Add("frames presented: " + presented + "/150, mesh pipeline: " + backend.MeshPipelineAvailable + ", vertices: " + backend.MeshVertexCount);
				ok = presented >= 100 && backend.MeshPipelineAvailable && backend.MeshVertexCount == vertexCount;
				results.Add(ok ? "PASS vulkan consist presented" : "FAIL consist presentation incomplete");
				while (!window.IsClosing)
				{
					window.DoEvents();
					SetCameraMvp(backend, center, radius);
					backend.DrawFrame(0.05f, 0.10f, 0.25f, 1.0f);
				}
			}
			catch (Exception ex)
			{
				results.Add("FAIL exception: " + ex);
			}
			finally
			{
				try { backend?.Dispose(); } catch { }
				try { ((IDisposable)window)?.Dispose(); } catch { }
			}
			results.Add(ok ? "RESULT PASS" : "RESULT FAIL");
			try { File.WriteAllLines(resultPath, results.ToArray()); } catch { }
			foreach (string line in results) Console.WriteLine(line);
			Environment.Exit(ok ? 0 : 1);
		}

		private static void RunRoute(string[] args)
		{
			string resultPath = Path.Combine(Directory.GetCurrentDirectory(), "vulkan-route-test.result.txt");
			var results = new List<string>();
			bool ok = false;
			IWindow window = null;
			VulkanBackend backend = null;
			try
			{
				string routeFile = RoutePath(args);
				if (string.IsNullOrEmpty(routeFile) || !File.Exists(routeFile))
				{
					throw new InvalidOperationException("route file not found: " + routeFile);
				}
				results.Add("route: " + routeFile);

				if (Program.Renderer.TextureManager == null)
				{
					var ctor = typeof(LibRender2.Textures.TextureManager).GetConstructor(
						System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null,
						new[] { typeof(OpenBveApi.Hosts.HostInterface), typeof(LibRender2.BaseRenderer) }, null);
					Program.Renderer.TextureManager = (LibRender2.Textures.TextureManager)ctor.Invoke(new object[] { Program.CurrentHost, Program.Renderer });
				}
				if (Program.Renderer.StaticObjectStates == null)
				{
					Program.Renderer.StaticObjectStates = new List<ObjectState>();
				}
				if (Program.Renderer.DynamicObjectStates == null)
				{
					Program.Renderer.DynamicObjectStates = new List<ObjectState>();
				}

				string pluginError;
				// Route parser expects the train manager reference (scripted trains at apply time).
				bool pluginsOk = Program.CurrentHost.LoadPlugins(Program.FileSystem, Interface.CurrentOptions, out pluginError, Program.TrainManager, Program.Renderer);
				results.Add("plugins loaded: " + pluginsOk + (pluginsOk ? "" : " (" + pluginError + ")"));
				if (!pluginsOk)
				{
					throw new InvalidOperationException("plugin load failed: " + pluginError);
				}

				string railwayFolder = Program.FileSystem.GetRailwayFolder(routeFile, AppDomain.CurrentDomain.BaseDirectory);
				string objectFolder = OpenBveApi.Path.CombineDirectory(railwayFolder, "Object");
				string soundFolder = OpenBveApi.Path.CombineDirectory(railwayFolder, "Sound");
				Encoding encoding = OpenBveApi.TextEncoding.GetSystemEncodingFromFile(routeFile);
				bool loaded = false;
				object routeObject = Program.CurrentRoute;
				for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
				{
					if (Program.CurrentHost.Plugins[i].Route != null && Program.CurrentHost.Plugins[i].Route.CanLoadRoute(routeFile))
					{
						if (Program.CurrentHost.Plugins[i].Route.LoadRoute(routeFile, encoding, null, objectFolder, soundFolder, false, ref routeObject))
						{
							Program.CurrentRoute = (RouteManager2.CurrentRoute)routeObject;
							loaded = true;
							break;
						}
						Exception routeException = Program.CurrentHost.Plugins[i].Route.LastException;
						if (routeException != null)
						{
							results.Add("route plugin exception: " + routeException);
						}
					}
				}
				if (!loaded)
				{
					throw new InvalidOperationException("route plugin failed to load " + routeFile);
				}
				results.Add("route loaded: static states=" + Program.Renderer.StaticObjectStates.Count + ", dynamic=" + Program.Renderer.DynamicObjectStates.Count);
				{
					var flagCounts = new Dictionary<string, int>();
					foreach (ObjectState st in Program.Renderer.StaticObjectStates)
					{
						if (st.Prototype == null || st.Prototype.Mesh == null || st.Prototype.Mesh.Faces == null) continue;
						foreach (MeshFace f in st.Prototype.Mesh.Faces)
						{
							string key = (f.Flags & FaceFlags.FaceTypeMask).ToString();
							int c;
							flagCounts[key] = flagCounts.TryGetValue(key, out c) ? c + 1 : 1;
						}
					}
					foreach (var kv in flagCounts)
					{
						results.Add("face flags " + kv.Key + ": " + kv.Value);
					}
				}

				double firstStationPosition = 0.0;
				if (Program.CurrentRoute.Stations != null)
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
				results.Add("first station track position: " + firstStationPosition);

				float[] soup;
				int vertexCount;
				OpenBveApi.Math.Vector3 center;
				double radius;
				string[] groupTextures;
				OpenBveApi.Textures.Texture[] groupTextureObjs;
				LibRender2.Vulkan.SoupGroupBlendMode[] groupBlend;
				int[] groupStarts;
				int[] groupCounts;
				BuildRouteSoup(firstStationPosition, out soup, out vertexCount, out center, out radius, out groupTextures, out groupStarts, out groupCounts, out groupTextureObjs, out groupBlend);
				results.Add("route soup vertices: " + vertexCount + ", texture groups: " + groupTextures.Length);
				int blendGroups = 0, additiveGroups = 0;
				foreach (LibRender2.Vulkan.SoupGroupBlendMode m in groupBlend)
				{
					if (m == LibRender2.Vulkan.SoupGroupBlendMode.Blend) blendGroups++;
					else if (m == LibRender2.Vulkan.SoupGroupBlendMode.Additive) additiveGroups++;
				}
				results.Add("route soup groups by mode: blend=" + blendGroups + ", additive=" + additiveGroups + ", opaque=" + (groupBlend.Length - blendGroups - additiveGroups));
				if (vertexCount == 0)
				{
					throw new InvalidOperationException("route produced no static geometry in window");
				}

				Silk.NET.Windowing.Window.PrioritizeGlfw();
				WindowOptions options = WindowOptions.DefaultVulkan;
				options.Size = new Vector2D<int>(800, 600);
				options.Title = "OpenBVE Vulkan route test";
				options.IsVisible = true;
				window = Silk.NET.Windowing.Window.Create(options);
				window.Initialize();
				AttachOrbitInput(window);
				backend = VulkanBackend.TryCreate(window, message =>
				{
					results.Add(message);
					try { Program.FileSystem?.AppendToLogFile(message); } catch { }
					Console.WriteLine(message);
				});
				if (backend == null)
				{
					throw new InvalidOperationException("VulkanBackend.TryCreate returned null");
				}
				int[] groupSlots = new int[groupTextures.Length];
				for (int gi = 0; gi < groupTextures.Length; gi++)
				{
					groupSlots[gi] = 0;
					int slot = groupTextureObjs != null && gi < groupTextureObjs.Length && groupTextureObjs[gi] != null
						? backend.AddTextureFromTexture(groupTextureObjs[gi])
						: -1;
					if (slot <= 0)
					{
						string path = groupTextures[gi];
						if (!string.IsNullOrEmpty(path) && File.Exists(path))
						{
							slot = backend.AddTextureEncoded(File.ReadAllBytes(path));
						}
					}
					if (slot > 0)
					{
						groupSlots[gi] = slot;
					}
				}
				if (!backend.UploadMeshGroups(soup, vertexCount, groupStarts, groupCounts, groupSlots, groupBlend))
				{
					throw new InvalidOperationException("UploadMeshGroups failed");
				}
				int presented = 0;
				for (int frame = 0; frame < 150; frame++)
				{
					window.DoEvents();
					SetCameraMvp(backend, center, radius);
					if (backend.DrawFrame(0.6f, 0.7f, 0.85f, 1.0f))
					{
						presented++;
					}
				}
				results.Add("frames presented: " + presented + "/150, mesh pipeline: " + backend.MeshPipelineAvailable + ", vertices: " + backend.MeshVertexCount);
				ok = presented >= 100 && backend.MeshPipelineAvailable && backend.MeshVertexCount == vertexCount;
				results.Add(ok ? "PASS vulkan route presented" : "FAIL route presentation incomplete");
				while (!window.IsClosing)
				{
					window.DoEvents();
					SetCameraMvp(backend, center, radius);
					backend.DrawFrame(0.6f, 0.7f, 0.85f, 1.0f);
				}
			}
			catch (Exception ex)
			{
				results.Add("FAIL exception: " + ex);
			}
			finally
			{
				try { backend?.Dispose(); } catch { }
				try { ((IDisposable)window)?.Dispose(); } catch { }
			}
			results.Add(ok ? "RESULT PASS" : "RESULT FAIL");
			try { File.WriteAllLines(resultPath, results.ToArray()); } catch { }
			foreach (string line in results) Console.WriteLine(line);
			Environment.Exit(ok ? 0 : 1);
		}

		private static void BuildRouteSoup(double firstStationPosition, out float[] data, out int vertexCount, out OpenBveApi.Math.Vector3 center, out double radius, out string[] groupTextures, out int[] groupStarts, out int[] groupCounts, out OpenBveApi.Textures.Texture[] groupTextureObjs, out LibRender2.Vulkan.SoupGroupBlendMode[] groupBlend)
		{
			var groups = new Dictionary<string, List<float>>();
			var groupOrder = new List<string>();
			var groupTextureList = new List<OpenBveApi.Textures.Texture>();
			var groupPathList = new List<string>();
			var groupBlendList = new List<LibRender2.Vulkan.SoupGroupBlendMode>();
			OpenBveApi.Math.Vector3 min = new OpenBveApi.Math.Vector3(double.MaxValue, double.MaxValue, double.MaxValue);
			OpenBveApi.Math.Vector3 max = new OpenBveApi.Math.Vector3(double.MinValue, double.MinValue, double.MinValue);
			// Real route lighting when available (mirrors GameWindow.GetVulkanLighting).
			OpenBveApi.Math.Vector3 lightDir = new OpenBveApi.Math.Vector3(0.35, 0.75, 0.55);
			OpenBveApi.Colors.Color24 ambientCol = new OpenBveApi.Colors.Color24(89, 89, 89);
			OpenBveApi.Colors.Color24 diffuseCol = new OpenBveApi.Colors.Color24(166, 166, 166);
			float lightingAmount = 1.0f;
			try
			{
				LibRender2.Lightings.Lighting lighting = Program.Renderer?.Lighting;
				if (lighting != null)
				{
					lightDir = new OpenBveApi.Math.Vector3(lighting.OptionLightPosition.X, lighting.OptionLightPosition.Y, -lighting.OptionLightPosition.Z);
					ambientCol = lighting.AmbientColor;
					diffuseCol = lighting.DiffuseColor;
					lightingAmount = Math.Min(1.0f, (ambientCol.R + ambientCol.G + ambientCol.B) / 480.0f);
				}
			}
			catch { }
			lightDir.Normalize();
			double windowStart = double.MinValue; // whole route (vertex cap still applies)
			double windowEnd = double.MaxValue;
			const int vertexCap = 400000;
			int totalVertices = 0;

			List<float> GroupFor(string key, OpenBveApi.Textures.Texture texture, string path, LibRender2.Vulkan.SoupGroupBlendMode blend)
			{
				List<float> list;
				if (!groups.TryGetValue(key, out list))
				{
					list = new List<float>();
					groups[key] = list;
					groupOrder.Add(key);
					groupTextureList.Add(texture);
					groupPathList.Add(path);
					groupBlendList.Add(blend);
				}
				return list;
			}

			int diagCount = 0;
			void AppendState(ObjectState state)
			{
				if (state.Prototype == null || state.Prototype.Mesh == null)
				{
					return;
				}
				if (diagCount < 8 && state.Prototype.Mesh.Vertices != null && state.Prototype.Mesh.Vertices.Length > 0)
				{
					diagCount++;
					double cx = 0, cy = 0, cz = 0;
					foreach (VertexTemplate v in state.Prototype.Mesh.Vertices)
					{
						OpenBveApi.Math.Vector3 tp = v.Coordinates;
						tp.Z = -tp.Z;
						tp.Transform(state.ModelMatrix, ignoreW: false);
						cx += tp.X; cy += tp.Y; cz += tp.Z;
					}
					int n = state.Prototype.Mesh.Vertices.Length;
					Console.WriteLine("[diag] state dist=" + state.StartingDistance + " worldPos=" + state.WorldPosition + " centroid=" + (cx / n) + "," + (cy / n) + "," + (cz / n));
				}
				Mesh mesh = state.Prototype.Mesh;
				if (mesh.Vertices == null || mesh.Faces == null)
				{
					return;
				}
				foreach (MeshFace face in mesh.Faces)
				{
					if (face.Vertices == null || face.Vertices.Length < 3)
					{
						continue;
					}
					if (totalVertices >= vertexCap)
					{
						return;
					}
					OpenBveApi.Colors.Color32 color = new OpenBveApi.Colors.Color32(255, 255, 255, 255);
					OpenBveApi.Textures.Texture faceTexture = null;
					LibRender2.Vulkan.SoupGroupBlendMode blend = LibRender2.Vulkan.SoupGroupBlendMode.Opaque;
					bool unshaded = false;
					bool disableLighting = false;
					double brightness = 1.0;
					double glowFactor = 1.0;
					if (mesh.Materials != null && face.Material >= 0 && face.Material < mesh.Materials.Length)
					{
						MeshMaterial material = mesh.Materials[face.Material];
						color = material.Color;
						faceTexture = material.DaytimeTexture;
						if (material.BlendMode == OpenBveApi.Objects.MeshMaterialBlendMode.Additive)
						{
							blend = LibRender2.Vulkan.SoupGroupBlendMode.Additive;
							unshaded = true;
						}
						else if (color.A < 255)
						{
							blend = LibRender2.Vulkan.SoupGroupBlendMode.Blend;
						}
						if (!unshaded && (material.Flags & OpenBveApi.Objects.MaterialFlags.Emissive) != 0)
						{
							unshaded = true;
						}
						else if (!unshaded && (material.NighttimeTexture == null || material.NighttimeTexture == material.DaytimeTexture))
						{
							double bf = state.DaytimeNighttimeBlend / 255.0 + 1.0 - lightingAmount;
							bf = bf < 0.0 ? 0.0 : bf > 1.0 ? 1.0 : bf;
							brightness = 1.0 - 0.7 * bf;
						}
						disableLighting = (material.Flags & OpenBveApi.Objects.MaterialFlags.DisableLighting) != 0;
						if (material.GlowAttenuationData != 0)
						{
							// Camera proxy = soup origin (route start); harness approximation.
							MeshFace glowFace = face;
							glowFactor = OpenBveApi.Objects.Glow.GetDistanceFactor(state.ModelMatrix, mesh.Vertices, ref glowFace, material.GlowAttenuationData);
						}
					}
					string texturePath;
					string textureKey = LibRender2.Vulkan.SceneSoup.TextureGroupKey(faceTexture, out texturePath) + (blend == LibRender2.Vulkan.SoupGroupBlendMode.Additive ? "|add" : blend == LibRender2.Vulkan.SoupGroupBlendMode.Blend ? "|blend" : "");
					List<float> soup = GroupFor(textureKey, faceTexture, texturePath, blend);
					SceneSoup.ExpandFace(face.Flags, face.Vertices.Length, (a, b, c) =>
					{
						AppendRouteVertex(mesh, state, face.Vertices[a], color, lightDir, ambientCol, diffuseCol, brightness, glowFactor, disableLighting, soup, ref min, ref max, unshaded);
						AppendRouteVertex(mesh, state, face.Vertices[b], color, lightDir, ambientCol, diffuseCol, brightness, glowFactor, disableLighting, soup, ref min, ref max, unshaded);
						AppendRouteVertex(mesh, state, face.Vertices[c], color, lightDir, ambientCol, diffuseCol, brightness, glowFactor, disableLighting, soup, ref min, ref max, unshaded);
						totalVertices += 3;
					});
				}
			}

			var states = new List<ObjectState>(Program.Renderer.StaticObjectStates);
			states.Sort((a, b) => a.StartingDistance.CompareTo(b.StartingDistance));
			foreach (ObjectState state in states)
			{
				if (state.EndingDistance < windowStart || state.StartingDistance > windowEnd)
				{
					continue;
				}
				AppendState(state);
			}

			// Dynamic (animated) placed objects: include those inside the static bounds
			// (expanded a little), at their current-state prototype meshes.
			if (Program.Renderer.DynamicObjectStates != null && groups.Count > 0)
			{
				double expand = 100.0;
				foreach (ObjectState state in Program.Renderer.DynamicObjectStates)
				{
					OpenBveApi.Math.Vector3 wp = state.WorldPosition;
					if (wp.X < min.X - expand || wp.X > max.X + expand || wp.Y < min.Y - expand || wp.Y > max.Y + expand || wp.Z < min.Z - expand || wp.Z > max.Z + expand)
					{
						continue;
					}
					AppendState(state);
				}
			}

			var all = new List<float>();
			groupTextures = groupPathList.ToArray();
			groupTextureObjs = groupTextureList.ToArray();
			groupBlend = groupBlendList.ToArray();
			groupStarts = new int[groupOrder.Count];
			groupCounts = new int[groupOrder.Count];
			for (int gi = 0; gi < groupOrder.Count; gi++)
			{
				List<float> list = groups[groupOrder[gi]];
				groupStarts[gi] = all.Count / 8;
				groupCounts[gi] = list.Count / 8;
				all.AddRange(list);
			}
			data = all.ToArray();
			vertexCount = all.Count / 8;
			center = new OpenBveApi.Math.Vector3((min.X + max.X) * 0.5, (min.Y + max.Y) * 0.5, (min.Z + max.Z) * 0.5);
			OpenBveApi.Math.Vector3 diag = max - min;
			radius = Math.Max(0.1, Math.Sqrt(diag.X * diag.X + diag.Y * diag.Y + diag.Z * diag.Z) * 0.5);
		}


		private static void AppendRouteVertex(Mesh mesh, ObjectState state, MeshFaceVertex faceVertex, OpenBveApi.Colors.Color32 color, OpenBveApi.Math.Vector3 lightDir, OpenBveApi.Colors.Color24 ambient, OpenBveApi.Colors.Color24 diffuseColor, double brightness, double glowFactor, bool disableLighting, List<float> soup, ref OpenBveApi.Math.Vector3 min, ref OpenBveApi.Math.Vector3 max, bool unshaded = false)
		{
			VertexTemplate vertex = mesh.Vertices[faceVertex.Index];
			OpenBveApi.Math.Vector3 p = vertex.Coordinates;
			if (vertex is OpenBveApi.Objects.AnimatedVertex animatedVertex && state.Matricies != null && animatedVertex.MatrixChain != null)
			{
				foreach (int matrixIndex in animatedVertex.MatrixChain)
				{
					if (matrixIndex >= 0 && matrixIndex < state.Matricies.Length)
					{
						p.Transform(state.Matricies[matrixIndex], ignoreW: false);
					}
				}
			}
			// Match GL default.vert (pos.z = -pos.z before modelview; SceneSoup does the same).
			p.Z = -p.Z;
			p.Transform(state.ModelMatrix, ignoreW: false);
			OpenBveApi.Math.Vector3 n = faceVertex.Normal;
			n.Z = -n.Z;
			n.Transform(state.ModelMatrix);
			double len2 = n.X * n.X + n.Y * n.Y + n.Z * n.Z;
			if (len2 < 1e-12)
			{
				n = new OpenBveApi.Math.Vector3(0.0, 1.0, 0.0);
			}
			else
			{
				n = n / Math.Sqrt(len2);
			}
			double diffuse = Math.Max(0.0, n.X * lightDir.X + n.Y * lightDir.Y + n.Z * lightDir.Z);
			double shadeR, shadeG, shadeB;
			if (disableLighting)
			{
				shadeR = color.R / 255.0 * glowFactor;
				shadeG = color.G / 255.0 * glowFactor;
				shadeB = color.B / 255.0 * glowFactor;
			}
			else if (unshaded)
			{
				shadeR = shadeG = shadeB = glowFactor;
			}
			else
			{
				shadeR = (ambient.R / 255.0 + diffuseColor.R / 255.0 * diffuse) * brightness * glowFactor;
				shadeG = (ambient.G / 255.0 + diffuseColor.G / 255.0 * diffuse) * brightness * glowFactor;
				shadeB = (ambient.B / 255.0 + diffuseColor.B / 255.0 * diffuse) * brightness * glowFactor;
			}
			soup.Add((float)p.X);
			soup.Add((float)p.Y);
			soup.Add((float)p.Z);
			soup.Add((float)(color.R / 255.0 * shadeR));
			soup.Add((float)(color.G / 255.0 * shadeG));
			soup.Add((float)(color.B / 255.0 * shadeB));
			OpenBveApi.Math.Vector3 uv = new OpenBveApi.Math.Vector3(vertex.TextureCoordinates.X, vertex.TextureCoordinates.Y, 1.0);
			uv.Transform(state.TextureTranslation, ignoreW: false);
			soup.Add((float)uv.X);
			soup.Add((float)uv.Y);
			if (p.X < min.X) min.X = p.X;
			if (p.Y < min.Y) min.Y = p.Y;
			if (p.Z < min.Z) min.Z = p.Z;
			if (p.X > max.X) max.X = p.X;
			if (p.Y > max.Y) max.Y = p.Y;
			if (p.Z > max.Z) max.Z = p.Z;
		}

		// Diagnostics: transform a point by the last computed MVP (column-major) the way GLSL does.
		private static string ClipOf(OpenBveApi.Math.Vector3 p, VulkanBackend backend)
		{
			float[] cm = backend.DebugMvpColumnMajor;
			double x = cm[0] * p.X + cm[4] * p.Y + cm[8] * p.Z + cm[12];
			double y = cm[1] * p.X + cm[5] * p.Y + cm[9] * p.Z + cm[13];
			double z = cm[2] * p.X + cm[6] * p.Y + cm[10] * p.Z + cm[14];
			double w = cm[3] * p.X + cm[7] * p.Y + cm[11] * p.Z + cm[15];
			if (Math.Abs(w) < 1e-9) return "w~0 (clip " + x + "," + y + "," + z + "," + w + ")";
			return "ndc=" + (x / w).ToString("F2") + "," + (y / w).ToString("F2") + "," + (z / w).ToString("F2") + " w=" + w.ToString("F2");
		}

		private static void SetCameraMvp(VulkanBackend backend, OpenBveApi.Math.Vector3 center, double radius)
		{
			// Silk RH pair (look-at forward -Z matches), then remap GL depth [-w,w] to Vulkan [0,w].
			// (System.Numerics mixes LH projection with RH look-at, giving negative clip-w.)
			double dist = radius * 1.35 * camDistScale;
			// Soup vertices are in OpenBVE renderer space (world Z negated, RH like GL).
			// Build the camera in renderer space with an RH look-at, exactly like the GL
			// renderer: screen-right = +X there. A world-space RH look-at along +Z world
			// puts screen-right at world -X, mirroring the scene left-right (a right-side
			// pole shows on the left with its arm flipped). The azimuth is kept in world
			// terms, hence the negated Z offset in renderer space.
			var target = new Silk.NET.Maths.Vector3D<float>((float)center.X, (float)center.Y, (float)center.Z);
			var eye = new Silk.NET.Maths.Vector3D<float>(
				(float)(target.X + Math.Sin(camAzimuth) * dist * 0.85),
				(float)(target.Y + dist * camElevation),
				(float)(target.Z - Math.Cos(camAzimuth) * dist * 0.85));
			float[] rowMajor;
			if (rendererCameraMode)
			{
				// Debug branch (OPENBVE_VK_RENDERERCAM=1): pose the real renderer camera
				// at the orbit viewpoint (world space: Z negated from renderer space),
				// run PrepareSceneState, and drive the backend from renderer matrices —
				// must produce the same frame as the orbit branch at the same pose.
				try
				{
					LibRender2.Cameras.CameraProperties cam = Program.Renderer.Camera;
					cam.AbsolutePosition = new OpenBveApi.Math.Vector3(eye.X, eye.Y, -eye.Z);
					OpenBveApi.Math.Vector3 dir = new OpenBveApi.Math.Vector3(target.X - eye.X, target.Y - eye.Y, -(target.Z - eye.Z));
					dir.Normalize();
					cam.AbsoluteDirection = dir;
					cam.AbsoluteUp = new OpenBveApi.Math.Vector3(0.0, 1.0, 0.0);
					Program.Renderer.Screen.Width = 800;
					Program.Renderer.Screen.Height = 600;
					if (cam.VerticalViewingAngle <= 0.0 || cam.VerticalViewingAngle >= Math.PI)
					{
						cam.VerticalViewingAngle = 45.0 * Math.PI / 180.0;
						cam.HorizontalViewingAngle = 2.0 * Math.Atan(Math.Tan(0.5 * cam.VerticalViewingAngle) * (800.0 / 600.0));
					}
					Program.Renderer.PrepareSceneState();
					OpenBveApi.Math.Matrix4D mvp = cam.TranslationMatrix * Program.Renderer.CurrentViewMatrix * Program.Renderer.CurrentProjectionMatrix;
					var silk = LibRender2.SilkNet.SilkMathConversions.ToSilk(mvp);
					rowMajor = new float[]
					{
						silk.M11, silk.M12, silk.M13, silk.M14,
						silk.M21, silk.M22, silk.M23, silk.M24,
						silk.M31, silk.M32, silk.M33, silk.M34,
						silk.M41, silk.M42, silk.M43, silk.M44
					};
				}
				catch (Exception ex)
				{
					Console.WriteLine("[renderercam] failed, falling back to orbit matrices: " + ex.GetType().Name + ": " + ex.Message);
					rowMajor = null;
				}
			}
			else
			{
				rowMajor = null;
			}
			if (rowMajor == null)
			{
				Silk.NET.Maths.Matrix4X4<float> proj = Silk.NET.Maths.Matrix4X4.CreatePerspectiveFieldOfView((float)(45.0 * Math.PI / 180.0), 800f / 600f, 0.05f, (float)(radius * 20.0 + 100.0));
				Silk.NET.Maths.Matrix4X4<float> view = Silk.NET.Maths.Matrix4X4.CreateLookAt(eye, target, new Silk.NET.Maths.Vector3D<float>(0.0f, 1.0f, 0.0f));
				Silk.NET.Maths.Matrix4X4<float> m = Silk.NET.Maths.Matrix4X4.Multiply(view, proj);
				rowMajor = new float[]
				{
					m.M11, m.M12, m.M13, m.M14,
					m.M21, m.M22, m.M23, m.M24,
					m.M31, m.M32, m.M33, m.M34,
					m.M41, m.M42, m.M43, m.M44
				};
			}
			// Silk.NET.Maths matrix storage is already in the layout GLSL push constants
			// expect (verified numerically: center lands at NDC 0,0 untransposed) — upload as-is.
			float[] columnMajor = rowMajor;
			// GL clip z in [-w, w] -> Vulkan [0, w]: z' = 0.5*z + 0.5*w (z row indices 2,6,10,14; w row: 3,7,11,15)
			columnMajor[2] = columnMajor[2] * 0.5f + columnMajor[3] * 0.5f;
			columnMajor[6] = columnMajor[6] * 0.5f + columnMajor[7] * 0.5f;
			columnMajor[10] = columnMajor[10] * 0.5f + columnMajor[11] * 0.5f;
			columnMajor[14] = columnMajor[14] * 0.5f + columnMajor[15] * 0.5f;
			// Vulkan NDC Y is down: negate the Y row so world-up appears up (standard Vulkan Y-flip).
			columnMajor[1] = -columnMajor[1];
			columnMajor[5] = -columnMajor[5];
			columnMajor[9] = -columnMajor[9];
			columnMajor[13] = -columnMajor[13];
			backend.SetMvpColumnMajor(columnMajor);
			// Fog camera position in soup (renderer) space to match the vertex positions.
			// Real route fog when a route is loaded (mirrors GameWindow.GetVulkanFog);
			// hardcoded fallback for scene/consist modes.
			float fogR = 0.6f, fogG = 0.7f, fogB = 0.85f, fogDensity = 0.0002f;
			try
			{
				if (Program.CurrentRoute != null)
				{
					RouteManager2.Climate.Fog fog = Program.CurrentRoute.CurrentFog;
					if (fog.Start < fog.End && fog.Start < 600.0f)
					{
						fogR = fog.Color.R / 255.0f;
						fogG = fog.Color.G / 255.0f;
						fogB = fog.Color.B / 255.0f;
						double mid = (fog.Start + fog.End) * 0.5;
						fogDensity = fog.IsLinear ? (float)(Math.Log(2.0) / mid) : fog.Density * fog.Density * (float)mid;
					}
					else
					{
						fogDensity = 0.0f;
					}
				}
			}
			catch { }
			backend.SetFog(eye.X, eye.Y, eye.Z, fogR, fogG, fogB, fogDensity);
		}
	}
}







