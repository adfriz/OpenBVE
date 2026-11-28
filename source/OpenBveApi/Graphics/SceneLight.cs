using System;
using OpenBveApi.Math;

namespace OpenBveApi.Graphics
{
	/// <summary>The type of a scene light</summary>
	public enum SceneLightType
	{
		/// <summary>An infinitely distant light with parallel rays (the sun)</summary>
		Directional = 0,
		/// <summary>An omnidirectional light at a point in space</summary>
		Point = 1,
		/// <summary>A light emitting into a cone around a direction</summary>
		Spot = 2
	}

	/// <summary>Renderer-independent light, using Filament / glTF units: cd, lux and metres.</summary>
	public struct SceneLight
	{
		/// <summary>Luminous efficacy of an ideal white source in lumens per watt</summary>
		public const float PhotopicLuminousEfficacy = 683.0f;

		/// <summary>The kind of light</summary>
		public SceneLightType Type;
		/// <summary>The position of a point or spot light in world space</summary>
		public Vector3 Position;
		/// <summary>The direction the light travels in world space (spot / directional)</summary>
		public Vector3 Direction;
		/// <summary>Linear RGB colour multiplier</summary>
		public Vector3 Color;
		/// <summary>Luminous intensity: candela for point / spot, lux for directional</summary>
		public float Intensity;
		/// <summary>Maximum influence radius in metres; zero means unlimited</summary>
		public float Range;
		/// <summary>Cosine of the spot inner half-angle; 1 for point and directional lights</summary>
		public float CosInner;
		/// <summary>Cosine of the spot outer half-angle; 1 for point and directional lights</summary>
		public float CosOuter;
		/// <summary>Whether this light contributes to shadow maps</summary>
		public bool CastsShadows;
		/// <summary>Whether this light is currently active</summary>
		public bool Enabled;

		/// <summary>Converts watts to lumens at photopic efficacy</summary>
		public static float WattsToLumens(float watts)
		{
			return watts * PhotopicLuminousEfficacy;
		}

		/// <summary>Converts lumens to candela (point / spot) or leaves illuminance (directional)</summary>
		public static float LumensToCandelas(SceneLightType type, float lumens, float outerHalfAngle)
		{
			if (type == SceneLightType.Point)
			{
				return lumens / (4.0f * (float)System.Math.PI);
			}
			if (type == SceneLightType.Spot)
			{
				double cos = System.Math.Cos(outerHalfAngle);
				double solidAngle = 2.0 * System.Math.PI * (1.0 - cos);
				if (solidAngle < 1e-6)
				{
					solidAngle = 1e-6;
				}
				return (float)(lumens / solidAngle);
			}
			return lumens;
		}

		/// <summary>
		/// Builds a light from a power rating, as used by Blender-style light objects and by
		/// PR 1328. When normalized is false the power value is treated as candela (or lux for
		/// a directional light) directly, which matches an unnormalised Blender light.
		/// </summary>
		public static SceneLight FromPower(SceneLightType type, Vector3 position, Vector3 direction,
			Vector3 color, float watts, float range, float innerHalfAngleDegrees,
			float outerHalfAngleDegrees, float exposure, bool normalized)
		{
			SceneLight light = new SceneLight();
			light.Type = type;
			light.Position = position;
			light.Direction = Normalize(direction);
			light.Color = color;
			light.Range = range;
			light.CastsShadows = false;
			light.Enabled = true;
			float outer = (float)(outerHalfAngleDegrees * System.Math.PI / 180.0);
			float inner = (float)(innerHalfAngleDegrees * System.Math.PI / 180.0);
			light.SetSpotCone(inner, outer);
			if (type == SceneLightType.Directional || !normalized)
			{
				light.Intensity = watts;
			}
			else
			{
				light.Intensity = LumensToCandelas(type, WattsToLumens(watts), outer) * exposure;
			}
			return light;
		}

		/// <summary>Sets the spot cone from half-angles in radians and caches their cosines</summary>
		public void SetSpotCone(float innerHalfAngle, float outerHalfAngle)
		{
			if (outerHalfAngle < 1e-5f)
			{
				outerHalfAngle = 1e-5f;
			}
			if (innerHalfAngle > outerHalfAngle)
			{
				innerHalfAngle = outerHalfAngle;
			}
			CosInner = (float)System.Math.Cos(innerHalfAngle);
			CosOuter = (float)System.Math.Cos(outerHalfAngle);
		}

		/// <summary>Normalizes a direction vector without relying on the vector type's mutators</summary>
		private static Vector3 Normalize(Vector3 value)
		{
			float length = (float)System.Math.Sqrt(value.X * value.X + value.Y * value.Y + value.Z * value.Z);
			if (length < 1e-8f)
			{
				return new Vector3(0.0f, 0.0f, -1.0f);
			}
			return new Vector3(value.X / length, value.Y / length, value.Z / length);
		}

		/// <summary>
		/// Packs the light into four vec4 columns (16 floats), matching the mat4-per-light
		/// layout used by Filament's light UBO. Exposure is applied to intensity here so the
		/// shader can work in limited precision, as in Filament's pre-exposed lights.
		/// </summary>
		public float[] ToShaderFloats(float exposure)
		{
			float[] data = new float[16];
			data[0] = (float)Position.X;
			data[1] = (float)Position.Y;
			data[2] = (float)Position.Z;
			data[3] = Range;
			data[4] = (float)Color.X;
			data[5] = (float)Color.Y;
			data[6] = (float)Color.Z;
			data[7] = Intensity * exposure;
			data[8] = (float)Direction.X;
			data[9] = (float)Direction.Y;
			data[10] = (float)Direction.Z;
			data[11] = (float)Type;
			data[12] = CosInner;
			data[13] = CosOuter;
			data[14] = CastsShadows ? 1.0f : 0.0f;
			data[15] = Enabled ? 1.0f : 0.0f;
			return data;
		}
	}
}
