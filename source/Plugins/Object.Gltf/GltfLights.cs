using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace Object.Gltf
{
	/// <summary>Reads KHR_lights_punctual into SceneLight (glTF units: cd / lux).</summary>
	internal static class GltfLights
	{
		/// <summary>Parses all punctual lights and their node attachments</summary>
		internal static void Parse(JObject root, IList<SceneLight> destination, IGltfParserLogger logger)
		{
			JObject extensions = root["extensions"] as JObject;
			JObject punctual = extensions?["KHR_lights_punctual"] as JObject;
			if (punctual == null)
			{
				return;
			}
			JArray definitions = punctual["lights"] as JArray;
			if (definitions == null)
			{
				return;
			}
			List<SceneLight> templates = new List<SceneLight>();
			foreach (JToken token in definitions)
			{
				JObject definition = token as JObject;
				if (definition == null)
				{
					continue;
				}
				SceneLight light = ParseDefinition(definition);
				if (light.Enabled)
				{
					templates.Add(light);
				}
				else if (logger != null)
				{
					logger.Warning("KHR_lights_punctual: unsupported light type skipped.");
				}
			}
			if (templates.Count == 0)
			{
				return;
			}

			bool[] attached = new bool[templates.Count];
			JArray nodes = root["nodes"] as JArray;
			if (nodes != null)
			{
				foreach (JToken token in nodes)
				{
					JObject node = token as JObject;
					JObject nodeExtensions = node?["extensions"] as JObject;
					JObject nodePunctual = nodeExtensions?["KHR_lights_punctual"] as JObject;
					JToken indexToken = nodePunctual?["light"];
					if (indexToken == null)
					{
						continue;
					}
					int index = Convert.ToInt32(indexToken.Type == JTokenType.Integer ? (int)indexToken : -1);
					if (index < 0 || index >= templates.Count)
					{
						continue;
					}
					SceneLight light = templates[index];
					Vector3 position = VectorOf(node["translation"], light.Position);
					light.Position = position;
					if (light.Type != SceneLightType.Point)
					{
						light.Direction = DirectionOf(node["rotation"]);
					}
					destination.Add(light);
					attached[index] = true;
				}
			}
			for (int i = 0; i < templates.Count; i++)
			{
				if (!attached[i])
				{
					destination.Add(templates[i]);
				}
			}
		}

		private static SceneLight ParseDefinition(JObject definition)
		{
			SceneLight light = new SceneLight();
			string type = (string)definition["type"];
			switch (type)
			{
				case "point":
					light.Type = SceneLightType.Point;
					break;
				case "spot":
					light.Type = SceneLightType.Spot;
					break;
				case "directional":
					light.Type = SceneLightType.Directional;
					break;
				default:
					return light;
			}
			light.Color = VectorOf(definition["color"], new Vector3(1.0, 1.0, 1.0));
			light.Intensity = FloatOf(definition["intensity"], 1.0f);
			light.Range = FloatOf(definition["range"], 0.0f);
			light.CastsShadows = false;
			light.Enabled = true;
			if (light.Type == SceneLightType.Spot)
			{
				float inner = FloatOf(definition["spot"]["innerConeAngle"], 0.0f);
				float outer = FloatOf(definition["spot"]["outerConeAngle"], (float)(System.Math.PI / 4.0));
				light.SetSpotCone(inner, outer);
			}
			else
			{
				light.SetSpotCone(0.0f, 0.0f);
			}
			return light;
		}

		private static float FloatOf(JToken token, float fallback)
		{
			if (token == null || token.Type != JTokenType.Float && token.Type != JTokenType.Integer)
			{
				return fallback;
			}
			return (float)Convert.ToDouble(token, System.Globalization.CultureInfo.InvariantCulture);
		}

		private static Vector3 VectorOf(JToken token, Vector3 fallback)
		{
			JArray array = token as JArray;
			if (array == null || array.Count < 3)
			{
				return fallback;
			}
			return new Vector3(
				Convert.ToDouble(array[0], System.Globalization.CultureInfo.InvariantCulture),
				Convert.ToDouble(array[1], System.Globalization.CultureInfo.InvariantCulture),
				Convert.ToDouble(array[2], System.Globalization.CultureInfo.InvariantCulture));
		}

		/// <summary>glTF lights illuminate along node -Z; applies the node rotation quaternion</summary>
		private static Vector3 DirectionOf(JToken token)
		{
			JArray q = token as JArray;
			if (q == null || q.Count < 4)
			{
				return new Vector3(0.0, 0.0, -1.0);
			}
			double x = Convert.ToDouble(q[0], System.Globalization.CultureInfo.InvariantCulture);
			double y = Convert.ToDouble(q[1], System.Globalization.CultureInfo.InvariantCulture);
			double z = Convert.ToDouble(q[2], System.Globalization.CultureInfo.InvariantCulture);
			double w = Convert.ToDouble(q[3], System.Globalization.CultureInfo.InvariantCulture);
			// Rotate (0, 0, -1) by the node quaternion.
			double cx = -y;
			double cy = x;
			double cz = -w;
			double tx = 2.0 * (y * cz - z * cy);
			double ty = 2.0 * (z * cx - x * cz);
			double tz = 2.0 * (x * cy - y * cx);
			return new Vector3(tx, ty, -1.0 + tz);
		}
	}
}
