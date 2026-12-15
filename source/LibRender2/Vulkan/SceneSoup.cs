using System;
using System.Collections.Generic;
using System.IO;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Objects;
using OpenBveApi.Textures;

namespace LibRender2.Vulkan
{
	/// <summary>Per-group draw classification, mirroring the GL renderer's material handling:
	/// Opaque = alpha-tested cutout, Blend = normal alpha blending (Normal with Color.A&lt;255),
	/// Additive = SrcAlpha/One glow blending at full brightness with no fog.</summary>
	public enum SoupGroupBlendMode : byte
	{
		Opaque = 0,
		Blend = 1,
		Additive = 2
	}

	/// <summary>Result of flattening placed object states into a textured triangle soup for <see cref="VulkanBackend.UploadMeshGroups"/>.</summary>
	public sealed class SceneSoupData
	{
		/// <summary>Interleaved position+color+uv floats (8 per vertex).</summary>
		public float[] Vertices;
		/// <summary>Total vertex count.</summary>
		public int VertexCount;
		/// <summary>Per-group first vertex.</summary>
		public int[] GroupStarts;
		/// <summary>Per-group vertex counts.</summary>
		public int[] GroupCounts;
		/// <summary>Per-group texture file paths (empty string = slot 0 placeholder).</summary>
		public string[] GroupTexturePaths;
		/// <summary>Per-group source textures (parameters applied via <see cref="Texture.Bytes"/>);
		/// null entries fall back to <see cref="GroupTexturePaths"/>. Same length/order as the other group arrays.</summary>
		public Texture[] GroupTextures;
		/// <summary>Per-group translucency: true groups are drawn after the opaque groups with
		/// alpha blending (soft shadows, glass). Mirrors the GL cutout rule inverted: GL alpha-tests
		/// Normal faces with Color.A==255 and blends Normal faces with Color.A&lt;255.</summary>
		public bool[] GroupBlend;
		/// <summary>Per-group blend classification (see <see cref="SoupGroupBlendMode"/>); same length/order
		/// as the other group arrays. Additive groups also have GroupBlend == true.</summary>
		public SoupGroupBlendMode[] GroupBlendModes;
		/// <summary>Bounds center of the soup (world space as placed).</summary>
		public Vector3 Center;
		/// <summary>Bounding radius around Center.</summary>
		public double Radius;
	}

	/// <summary>
	/// Builds a Vulkan-ready triangle soup from placed object states (the same
	/// CPU-side data the GL renderer draws from): each state's prototype mesh is
	/// transformed by its model matrix, triangulated per its FaceFlags topology,
	/// lambert-shaded by its face normals, and grouped by material daytime
	/// texture. Pure CPU — no GL context required, which is what makes GL-free
	/// route parsing usable here.
	/// </summary>
	public static class SceneSoup
	{
		/// <summary>Expands one face's vertex list into triangles honoring its FaceFlags topology
		/// (the GL renderer draws these natively as strips/quads/polygons; a blanket fan
		/// triangulation garbles strips into spikes converging on the first vertex).</summary>
		public static void ExpandFace(FaceFlags type, int count, Action<int, int, int> emit)
		{
			switch (type & FaceFlags.FaceTypeMask)
			{
				case FaceFlags.Triangles:
					for (int i = 0; i + 2 < count; i += 3)
					{
						emit(i, i + 1, i + 2);
					}
					break;
				case FaceFlags.TriangleStrip:
					for (int i = 0; i + 2 < count; i++)
					{
						emit(i, i + 1, i + 2);
					}
					break;
				case FaceFlags.Quads:
					for (int i = 0; i + 3 < count; i += 4)
					{
						emit(i, i + 1, i + 2);
						emit(i, i + 2, i + 3);
					}
					break;
				case FaceFlags.QuadStrip:
					for (int i = 0; i + 3 < count; i += 2)
					{
						emit(i, i + 1, i + 3);
						emit(i, i + 3, i + 2);
					}
					break;
				default: // Polygon / NotSet: fan
					for (int k = 1; k + 1 < count; k++)
					{
						emit(0, k, k + 1);
					}
					break;
			}
		}

		/// <summary>Group identity for a material daytime texture: file path plus the
		/// processing parameters that change the resulting pixels (color key, clip
		/// region, transparency texture), so differently-processed uses of one file
		/// stay in separate groups. Also yields the file path for fallback decoding.</summary>
		public static string TextureGroupKey(Texture texture, out string path)
		{
			path = "";
			if (texture == null)
			{
				return "";
			}
			if (texture.Origin is PathOrigin pathOrigin)
			{
				path = pathOrigin.Path;
				TextureParameters p = pathOrigin.Parameters;
				string transparent = p != null && p.TransparentColor != null
					? p.TransparentColor.Value.R + "," + p.TransparentColor.Value.G + "," + p.TransparentColor.Value.B
					: "-";
				string clip = p != null && p.ClipRegion != null
					? p.ClipRegion.Left + "," + p.ClipRegion.Top + "," + p.ClipRegion.Width + "," + p.ClipRegion.Height
					: "-";
				string firstColor = p != null && p.FirstColorTransparent ? "F" : "-";
				string transparency = p != null && p.TransparencyTexture != null && p.TransparencyTexture.Origin != null
					? p.TransparencyTexture.Origin.ToString()
					: "-";
				return path + "|" + transparent + "|" + clip + "|" + firstColor + "|" + transparency;
			}
			return "ref:" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(texture);
		}

		/// <summary>Builds the soup, optionally baking real lighting: <paramref name="lightDirSoup"/>
		/// is the direction TO the light in soup/renderer space (callers pass
		/// (OptionLightPosition.X, Y, -Z) like GL's TransformedLightPosition);
		/// <paramref name="ambientColor"/>/<paramref name="diffuseColor"/> are the route's
		/// Lighting colors; <paramref name="lightingAmount"/> is
		/// Lighting.OptionLightingResultingAmount (day/night brightness). Null/defaults
		/// reproduce the previous hardcoded lambert (0.35 ambient + 0.65 diffuse, amount 1).</summary>
		public static SceneSoupData Build(IList<ObjectState> states, Vector3 focusCenter, double focusRadius, int vertexCap = 400000,
			Vector3? lightDirSoup = null, Color24? ambientColor = null, Color24? diffuseColor = null, float lightingAmount = 1.0f,
			Vector3? cameraPosSoup = null)
		{
			var groups = new Dictionary<string, List<float>>();
			var groupOrder = new List<string>();
			var groupTextures = new List<Texture>();
			var groupPaths = new List<string>();
			var groupBlendList = new List<SoupGroupBlendMode>();
			Vector3 min = new Vector3(double.MaxValue, double.MaxValue, double.MaxValue);
			Vector3 max = new Vector3(double.MinValue, double.MinValue, double.MinValue);
			Vector3 lightDir = lightDirSoup ?? new Vector3(0.35, 0.75, 0.55);
			lightDir.Normalize();
			Color24 ambient = ambientColor ?? new Color24(89, 89, 89);
			Color24 diffuseCol = diffuseColor ?? new Color24(166, 166, 166);
			// Camera proxy for glow attenuation distance (GL uses the real camera per
			// frame; callers pass the current eye when known, else the focus center).
			Vector3 camProxy = cameraPosSoup ?? focusCenter;
			int totalVertices = 0;

			List<float> GroupFor(string key, Texture texture, string path, SoupGroupBlendMode blendMode)
			{
				List<float> list;
				if (!groups.TryGetValue(key, out list))
				{
					list = new List<float>();
					groups[key] = list;
					groupOrder.Add(key);
					groupTextures.Add(texture);
					groupPaths.Add(path);
					groupBlendList.Add(blendMode);
				}
				return list;
			}

			void AppendState(ObjectState state)
			{
				if (state.Prototype == null || state.Prototype.Mesh == null)
				{
					return;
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
					Color32 color = new Color32(255, 255, 255, 255);
					Texture faceTexture = null;
					SoupGroupBlendMode blendMode = SoupGroupBlendMode.Opaque;
					bool unshaded = false;
					bool disableLighting = false;
					double brightness = 1.0;
					double glowFactor = 1.0;
					if (mesh.Materials != null && face.Material >= 0 && face.Material < mesh.Materials.Length)
					{
						MeshMaterial material = mesh.Materials[face.Material];
						color = material.Color;
						faceTexture = material.DaytimeTexture;
						// GL (BaseRenderer): Additive => BlendFunc(SrcAlpha, One), full
						// brightness (factor 1.0), fog off. Normal+Color.A==255 => alpha
						// cutout; Normal+Color.A<255 => normal alpha blending.
						if (material.BlendMode == MeshMaterialBlendMode.Additive)
						{
							blendMode = SoupGroupBlendMode.Additive;
							unshaded = true;
						}
						else if (color.A < 255)
						{
							blendMode = SoupGroupBlendMode.Blend;
						}
						// Day/night brightness (GL RenderFace): faces without a distinct
						// nighttime texture darken toward 0.3 at full night; faces with
						// one keep factor 1.0 (the night texture itself is not baked yet).
						if (!unshaded && (material.Flags & MaterialFlags.Emissive) != 0)
						{
							// Stopgap: GL lights emissive faces by their EmissiveColor;
							// full emissive plumbing is a later slice, so render unshaded.
							unshaded = true;
						}
						else if (!unshaded && (material.NighttimeTexture == null || material.NighttimeTexture == material.DaytimeTexture))
						{
							double blendFactor = state.DaytimeNighttimeBlend / 255.0 + 1.0 - lightingAmount;
							if (blendFactor < 0.0) blendFactor = 0.0;
							else if (blendFactor > 1.0) blendFactor = 1.0;
							brightness = 1.0 - 0.7 * blendFactor;
						}
						disableLighting = (material.Flags & MaterialFlags.DisableLighting) != 0;
						if (material.GlowAttenuationData != 0)
						{
							// GL: Glow.GetDistanceFactor(modelView-incl-camera, ...) per frame.
							// Bake with the camera proxy: state.ModelMatrix * T(-camProxy).
							Matrix4D camTranslation = Matrix4D.CreateTranslation(-camProxy.X, -camProxy.Y, -camProxy.Z);
							MeshFace faceCopy = face;
							glowFactor = Glow.GetDistanceFactor(state.ModelMatrix * camTranslation, mesh.Vertices, ref faceCopy, material.GlowAttenuationData);
						}
					}
					string texturePath;
					string textureKey = TextureGroupKey(faceTexture, out texturePath) + (blendMode == SoupGroupBlendMode.Additive ? "|add" : blendMode == SoupGroupBlendMode.Blend ? "|blend" : "");
					List<float> soup = GroupFor(textureKey, faceTexture, texturePath, blendMode);
					ExpandFace(face.Flags, face.Vertices.Length, (a, b, c) =>
					{
						AppendVertex(mesh, state, face.Vertices[a], color, lightDir, ambient, diffuseCol, brightness, glowFactor, disableLighting, soup, ref min, ref max, unshaded);
						AppendVertex(mesh, state, face.Vertices[b], color, lightDir, ambient, diffuseCol, brightness, glowFactor, disableLighting, soup, ref min, ref max, unshaded);
						AppendVertex(mesh, state, face.Vertices[c], color, lightDir, ambient, diffuseCol, brightness, glowFactor, disableLighting, soup, ref min, ref max, unshaded);
						totalVertices += 3;
					});
				}
			}

			foreach (ObjectState state in states)
			{
				if (state.Prototype == null)
				{
					continue;
				}
				Vector3 wp = state.WorldPosition;
				double dx = wp.X - focusCenter.X;
				double dy = wp.Y - focusCenter.Y;
				double dz = wp.Z - focusCenter.Z;
				if (dx * dx + dy * dy + dz * dz > focusRadius * focusRadius)
				{
					continue;
				}
				AppendState(state);
			}

			var result = new SceneSoupData();
			var all = new List<float>();
			result.GroupTexturePaths = groupPaths.ToArray();
			result.GroupTextures = groupTextures.ToArray();
			result.GroupBlendModes = groupBlendList.ToArray();
			result.GroupBlend = new bool[groupBlendList.Count];
			for (int gi = 0; gi < groupBlendList.Count; gi++)
			{
				result.GroupBlend[gi] = groupBlendList[gi] != SoupGroupBlendMode.Opaque;
			}
			result.GroupStarts = new int[groupOrder.Count];
			result.GroupCounts = new int[groupOrder.Count];
			for (int gi = 0; gi < groupOrder.Count; gi++)
			{
				List<float> list = groups[groupOrder[gi]];
				result.GroupStarts[gi] = all.Count / 8;
				result.GroupCounts[gi] = list.Count / 8;
				all.AddRange(list);
			}
			result.Vertices = all.ToArray();
			result.VertexCount = all.Count / 8;
			result.Center = new Vector3((min.X + max.X) * 0.5, (min.Y + max.Y) * 0.5, (min.Z + max.Z) * 0.5);
			Vector3 diag = max - min;
			result.Radius = Math.Max(0.1, Math.Sqrt(diag.X * diag.X + diag.Y * diag.Y + diag.Z * diag.Z) * 0.5);
			return result;
		}

		private static void AppendVertex(Mesh mesh, ObjectState state, MeshFaceVertex faceVertex, Color32 color, Vector3 lightDir, Color24 ambient, Color24 diffuseColor, double brightness, double glowFactor, bool disableLighting, List<float> soup, ref Vector3 min, ref Vector3 max, bool unshaded = false)
		{
			VertexTemplate vertex = mesh.Vertices[faceVertex.Index];
			Vector3 p = vertex.Coordinates;
			// Keyframe deformation: GL applies the vertex's matrix chain (state.Matricies)
			// in the vertex shader before the Z-negation below. Replicate on CPU.
			if (vertex is AnimatedVertex animatedVertex && state.Matricies != null && animatedVertex.MatrixChain != null)
			{
				foreach (int matrixIndex in animatedVertex.MatrixChain)
				{
					if (matrixIndex >= 0 && matrixIndex < state.Matricies.Length)
					{
						p.Transform(state.Matricies[matrixIndex], ignoreW: false);
					}
				}
			}
			// GL's default vertex shader negates local Z before the modelview
			// (default.vert: pos.z = -pos.z; normals likewise). Replicate it here:
			// without it, geometry extending in local +Z (e.g. a pole's 20 m ground
			// shadow plane, authored with a Rotate about Y) extends toward the
			// camera instead of away from it. Local Z~0 geometry (pole, arm, trees)
			// is unaffected, which is why only the shadow appeared flipped.
			p.Z = -p.Z;
			// Full point transform including translation (ignoreW:false) — with the
			// default ignoreW:true the translation row is skipped and every object
			// stays rotated around the world origin (visible pinch toward origin).
			p.Transform(state.ModelMatrix, ignoreW: false);
			Vector3 n = faceVertex.Normal;
			n.Z = -n.Z;
			n.Transform(state.ModelMatrix);
			double len2 = n.X * n.X + n.Y * n.Y + n.Z * n.Z;
			if (len2 < 1e-12)
			{
				n = new Vector3(0.0, 1.0, 0.0);
			}
			else
			{
				n = n / Math.Sqrt(len2);
			}
			double diffuse = Math.Max(0.0, n.X * lightDir.X + n.Y * lightDir.Y + n.Z * lightDir.Z);
			// Per-channel GL vertex lighting: ambient + diffuse*max(0,n.L), times the
			// per-face day/night brightness and glow-attenuation distance factor.
			// Additive faces render at full brightness in GL (factor = 1.0): no lambert
			// shade, but glow attenuation still applies. DisableLighting faces take
			// only the material ambient (their own color) in GL's shader.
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
			// Animated UV scrolling: GL applies state.TextureTranslation in the vertex
			// shader (oUv = (uCurrentTextureMatrix * vec4(iUv,1,1)).xy).
			Vector3 uv = new Vector3(vertex.TextureCoordinates.X, vertex.TextureCoordinates.Y, 1.0);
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
	}
}
