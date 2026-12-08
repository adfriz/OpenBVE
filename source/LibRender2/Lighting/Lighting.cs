using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Routes;

namespace LibRender2.Lightings
{
	public class Lighting
	{
		private readonly BaseRenderer renderer;

		/// <summary>Whether the lighting model should re-initialize this frame</summary>
		public bool ShouldInitialize = false;

		/// <summary>The current dynamic cab brightness</summary>
		public double DynamicCabBrightness = 255;

		/// <summary>The current ambient light color from the route or dynamic lighting</summary>
		public Color24 OptionAmbientColor = Color24.LightGrey;

		/// <summary>Ambient colour captured from the sky, filled by RealisticSky each frame.</summary>
		public Color24 SkyAmbientColor = Color24.LightGrey;
		/// <summary>Whether <see cref="SkyAmbientColor"/> was updated this frame.</summary>
		public bool SkyAmbientValid;

		/// <summary>
		/// Moon direction in OpenBVE world space, using the same convention as
		/// <see cref="OptionLightPosition"/>. The renderer flips Z before feeding a shader.
		/// </summary>
		public Vector3 MoonDirection
		{
			get
			{
				if (!renderer.currentOptions.RealisticSky || !renderer.currentOptions.MoonEnabled)
				{
					return Vector3.Zero;
				}
				Vector3 sun = new Vector3(OptionLightPosition.X, OptionLightPosition.Y, -OptionLightPosition.Z);
				double length = sun.Norm();
				if (length < 1e-6)
				{
					return Vector3.Zero;
				}
				sun *= 1.0 / length;
				Vector3 anti = new Vector3(-sun.X, -sun.Y, -sun.Z);
				double azimuth = System.Math.Atan2(anti.Z, anti.X) +
					renderer.currentOptions.MoonAzimuthOffset * System.Math.PI / 180.0;
				double elevation = System.Math.Asin(System.Math.Max(-1.0, System.Math.Min(1.0, anti.Y))) +
					renderer.currentOptions.MoonElevationOffset * System.Math.PI / 180.0;
				double cosElevation = System.Math.Cos(elevation);
				Vector3 rendererDir = new Vector3(
					(float)(cosElevation * System.Math.Cos(azimuth)),
					(float)System.Math.Sin(elevation),
					(float)(cosElevation * System.Math.Sin(azimuth)));
				return new Vector3(rendererDir.X, rendererDir.Y, -rendererDir.Z);
			}
		}

		/// <summary>
		/// Moonlight colour for the secondary directional light. Phase brightness follows the
		/// empirical p^3.5 law, so a quarter moon is about 8% of a full moon, not 50%.
		/// </summary>
		public Color24 MoonDiffuseColor
		{
			get
			{
				Vector3 moon = MoonDirection;
				if (moon.Norm() < 1e-6)
				{
					return Color24.Black;
				}
				double visibility = SmoothStep(-0.02, 0.04, moon.Y);
				double phase = System.Math.Pow(
					System.Math.Max(0.0, 1.0 - renderer.currentOptions.MoonPhase), 3.5);
				double strength = renderer.currentOptions.MoonBrightness *
					renderer.currentOptions.MoonLightIntensity * phase * visibility;
				if (strength <= 0.0)
				{
					return Color24.Black;
				}
				double scale = System.Math.Min(255.0, 255.0 * strength);
				return new Color24(
					(byte)System.Math.Round(scale * 0.62),
					(byte)System.Math.Round(scale * 0.72),
					(byte)System.Math.Round(scale));
			}
		}

		/// <summary>
		/// Ambient light actually used for rendering. When the sky-light option is on,
		/// the sky colour replaces the route's ambient colour; until the atmosphere LUT
		/// has produced one, the current diffuse (sun/sky) colour is used instead.
		/// </summary>
		public Color24 AmbientColor
		{
			get
			{
				if (!renderer.currentOptions.UseSkyAmbientLight)
				{
					return OptionAmbientColor;
				}
				// The atmosphere LUT is uploaded whether or not the dome is drawn, so the
				// sky ambient is just as valid with a route background. Gating this on
				// RealisticSky made "Sky light as ambient" fall back to the route's diffuse
				// colour -- which on modern routes is nearly black -- whenever the dome was
				// switched off.
				if (!SkyAmbientValid)
				{
					return OptionDiffuseColor;
				}
				// The sky LUT ends at astronomical twilight (-18 degrees of sun elevation).
				// Below that there is no scattered sunlight left, so the ambient has to go to
				// night as well. Falling back to the route's own ambient was wrong: that colour
				// is authored for the route's time of day, so overriding the sun direction to
				// below the horizon left a black sky over a fully day-lit scene. Hold a dim
				// moonlit blue-grey instead, which is what is left once the sun is gone.
				// OptionLightPosition.Y is sin(sun elevation).
				double night = 1.0 - SmoothStep(-0.30, -0.05, OptionLightPosition.Y);
				if (night <= 0.0)
				{
					return SkyAmbientColor;
				}
				double fill = System.Math.Max(0.0, renderer.currentOptions.NightAmbientFill);
				Color24 moonlit = new Color24(
					(byte)System.Math.Max(0.0, System.Math.Min(255.0, 22.0 * fill)),
					(byte)System.Math.Max(0.0, System.Math.Min(255.0, 27.0 * fill)),
					(byte)System.Math.Max(0.0, System.Math.Min(255.0, 40.0 * fill)));
				return new Color24(
					(byte)Math.Round(SkyAmbientColor.R + (moonlit.R - SkyAmbientColor.R) * night),
					(byte)Math.Round(SkyAmbientColor.G + (moonlit.G - SkyAmbientColor.G) * night),
					(byte)Math.Round(SkyAmbientColor.B + (moonlit.B - SkyAmbientColor.B) * night));
			}
		}

		private static double SmoothStep(double edge0, double edge1, double x)
		{
			double t = Math.Max(0.0, Math.Min(1.0, (x - edge0) / (edge1 - edge0)));
			return t * t * (3.0 - 2.0 * t);
		}

		/// <summary>
		/// Direct sunlight colour actually used for rendering. The route's diffuse colour is
		/// authored for the route's own time of day and knows nothing about the sun direction,
		/// so with the physically based sky it has to fade out as the sun sets. Without this,
		/// a sun below the horizon still lights every surface whose normal faces down - the
		/// underside of double-sided foliage in particular - and trees stay lit against a
		/// night sky.
		/// </summary>
		public Color24 DiffuseColor
		{
			get
			{
				if (!renderer.currentOptions.RealisticSky)
				{
					return OptionDiffuseColor;
				}
				double sunUp = SmoothStep(-0.035, 0.06, OptionLightPosition.Y);
				if (sunUp >= 1.0)
				{
					return OptionDiffuseColor;
				}
				return new Color24(
					(byte)Math.Round(OptionDiffuseColor.R * sunUp),
					(byte)Math.Round(OptionDiffuseColor.G * sunUp),
					(byte)Math.Round(OptionDiffuseColor.B * sunUp));
			}
		}

		/// <summary>The current diffuse light color</summary>
		public Color24 OptionDiffuseColor = Color24.LightGrey;

		public Color24 OptionSpecularColor = Color24.Black;  // TODO
		
		/// <summary>The current ambient light position</summary>
		public Vector3 OptionLightPosition = new Vector3(0.223606797749979f, 0.86602540378444f, -0.447213595499958f);

		/// <summary>The absolute current lighting value</summary>
		/// <remarks>0.0f represents no light, 1.0f represents full brightness</remarks>
		public float OptionLightingResultingAmount;

		/// <summary>The light model parameters to be passed to openGL</summary>
		/// <remarks>BEWARE: This is NOT the default set by GL1.2</remarks>
		public Vector4 LightModel = new Vector4(0.0, 0.0, 0.0, 1.0);

		internal Lighting(BaseRenderer Renderer)
		{
			renderer = Renderer;
		}

		/// <summary>Updates the lighting model on a per frame basis</summary>
		public void Initialize()
		{
			float x = OptionAmbientColor.R + (float)OptionAmbientColor.G + OptionAmbientColor.B;
			float y = OptionDiffuseColor.R + (float)OptionDiffuseColor.G + OptionDiffuseColor.B;

			if (x < y)
			{
				x = y;
			}

			OptionLightingResultingAmount = 0.00208333333333333f * x;

			if (OptionLightingResultingAmount > 1.0f)
			{
				OptionLightingResultingAmount = 1.0f;
			}
		}

		/// <summary>Updates the lighting model on a per frame basis</summary>
		public void UpdateLighting(double Time, LightDefinition[] LightDefinitions)
		{
			//Check that we have more than one light definition & that the array is not null
			if (LightDefinitions == null || LightDefinitions.Length < 2)
			{
				return;
			}

			//Convert to absolute time of day
			//Use a while loop as it's possible to run through two days
			while (Time > 86400)
			{
				Time -= 86400;
			}

			//Run through the array
			// Find the current time block index j and next time block index k.
			// Handled wrapping around midnight using modulo. Supports > 2 time blocks.
			int j = LightDefinitions.Length - 1;
			for (int i = 0; i < LightDefinitions.Length; i++)
			{
				if (Time < LightDefinitions[i].Time)
				{
					break;
				}
				j = i;
			}
			int k = (j + 1) % LightDefinitions.Length;

			double t1 = LightDefinitions[j].Time, t2 = LightDefinitions[k].Time;
			// Fixed typo: cb2 previously assigned LightDefinitions[k].Time instead of CabBrightness
			double cb1 = LightDefinitions[j].CabBrightness, cb2 = LightDefinitions[k].CabBrightness;

			double mu;
			// Calculate the interpolation factor mu (handles wrap-around when j > k)
			if (j > k)
			{
				double duration = 86400 - t1 + t2;
				double elapsed = Time >= t1 ? Time - t1 : 86400 - t1 + Time;
				mu = elapsed / duration;
			}
			else
			{
				mu = (Time - t1) / (t2 - t1);
			}

			//Calculate the final colors and positions
			OptionDiffuseColor = Color24.CosineInterpolate(LightDefinitions[j].DiffuseColor, LightDefinitions[k].DiffuseColor, mu);
			OptionAmbientColor = Color24.CosineInterpolate(LightDefinitions[j].AmbientColor, LightDefinitions[k].AmbientColor, mu);
			OptionLightPosition = Vector3.CosineInterpolate(LightDefinitions[j].LightPosition, LightDefinitions[k].LightPosition, mu);

			//Interpolate the cab brightness value
			double mu2 = (1 - Math.Cos(mu * Math.PI)) / 2;
			DynamicCabBrightness = (cb1 * (1 - mu2) + cb2 * mu2);

			//Reinitialize the lighting model with the new information
			Initialize();

			//NOTE: This does not refresh the display lists
			//If we sit in place with extreme time acceleration (1000x) lighting for faces may appear a little inconsistant
		}
	}
}
