using System.Globalization;
using System.Text;
using OpenBveApi;

namespace Formats.OpenBve
{
	/// <summary>Save and load the runtime sky and atmosphere tunings shared by all hosts.</summary>
	public static class AtmosphereOptions
	{
		public static void Save(StringBuilder builder, BaseOptions options, CultureInfo culture)
		{
			builder.AppendLine("sundiscdiameter = " + options.SunDiscDiameter.ToString(culture));
			builder.AppendLine("sundiscbrightness = " + options.SunDiscBrightness.ToString(culture));
			builder.AppendLine("skyambientlevel = " + options.SkyAmbientLevel.ToString(culture));
			builder.AppendLine("skyambienttint = " + options.SkyAmbientTint.ToString(culture));
			builder.AppendLine("skyambientshoulder = " + options.SkyAmbientShoulder.ToString(culture));
			builder.AppendLine("hemisphereambient = " + (options.HemisphereAmbient ? "true" : "false"));
			builder.AppendLine("hemisphereskygain = " + options.HemisphereSkyGain.ToString(culture));
			builder.AppendLine("hemispheregroundgain = " + options.HemisphereGroundGain.ToString(culture));
			builder.AppendLine("hemispherebias = " + options.HemisphereBias.ToString(culture));
			builder.AppendLine("atmosphericfog = " + (options.AtmosphericFog ? "true" : "false"));
			builder.AppendLine("fogdensity = " + options.FogDensity.ToString(culture));
			builder.AppendLine("fogscaleheight = " + options.FogScaleHeight.ToString(culture));
			builder.AppendLine("fogoriginheight = " + options.FogOriginHeight.ToString(culture));
			builder.AppendLine("fogstartdistance = " + options.FogStartDistance.ToString(culture));
			builder.AppendLine("fogglowexponent = " + options.FogGlowExponent.ToString(culture));
			builder.AppendLine("fogglowstrength = " + options.FogGlowStrength.ToString(culture));
			builder.AppendLine("foginscatter = " + options.FogInscatter.ToString(culture));
			builder.AppendLine("nightskybrightness = " + options.NightSkyBrightness.ToString(culture));
			builder.AppendLine("nightairglowstrength = " + options.NightAirglowStrength.ToString(culture));
			builder.AppendLine("nightambientfill = " + options.NightAmbientFill.ToString(culture));
			builder.AppendLine("starintensity = " + options.StarIntensity.ToString(culture));
			builder.AppendLine("aerialperspective = " + (options.AerialPerspective ? "true" : "false"));
			builder.AppendLine("aerialstrength = " + options.AerialStrength.ToString(culture));
			builder.AppendLine("aerialstartdistance = " + options.AerialStartDistance.ToString(culture));
			builder.AppendLine("skyshoulder = " + options.SkyShoulder.ToString(culture));
			builder.AppendLine("sunlimbdarkening = " + options.SunLimbDarkening.ToString(culture));
			builder.AppendLine("nightfadestart = " + options.NightFadeStart.ToString(culture));
			builder.AppendLine("nightfadeend = " + options.NightFadeEnd.ToString(culture));
			builder.AppendLine("stardensity = " + options.StarDensity.ToString(culture));
			builder.AppendLine("hemispheregroundtint = " + options.HemisphereGroundTint.ToString(culture));
			builder.AppendLine("moonenabled = " + (options.MoonEnabled ? "true" : "false"));
			builder.AppendLine("moonbrightness = " + options.MoonBrightness.ToString(culture));
			builder.AppendLine("moonlightintensity = " + options.MoonLightIntensity.ToString(culture));
			builder.AppendLine("moondiameter = " + options.MoonAngularDiameter.ToString(culture));
			builder.AppendLine("moonphase = " + options.MoonPhase.ToString(culture));
			builder.AppendLine("moonglow = " + options.MoonGlow.ToString(culture));
			builder.AppendLine("moonazimuthoffset = " + options.MoonAzimuthOffset.ToString(culture));
			builder.AppendLine("moonelevationoffset = " + options.MoonElevationOffset.ToString(culture));
			builder.AppendLine("milkywaypreset = " + ((int)options.MilkyWayPreset).ToString(culture));
			builder.AppendLine("milkywaystrength = " + options.MilkyWayStrength.ToString(culture));
			builder.AppendLine("milkywayazimuth = " + options.MilkyWayAzimuth.ToString(culture));
			builder.AppendLine("milkywayelevation = " + options.MilkyWayElevation.ToString(culture));
			builder.AppendLine("milkywaywidth = " + options.MilkyWayWidth.ToString(culture));
			builder.AppendLine("nighthorizonglow = " + options.NightHorizonGlow.ToString(culture));
			builder.AppendLine("fogsunfadestart = " + options.FogSunFadeStart.ToString(culture));
			builder.AppendLine("fogsunfadeend = " + options.FogSunFadeEnd.ToString(culture));
		}

		public static void Load<T1>(Block<T1, OptionsKey> block, BaseOptions options) where T1 : struct, System.Enum
		{
			// Preset first, then explicit sliders below can still override it.
			if (block.GetValue(OptionsKey.MilkyWayPreset, out int preset, NumberRange.Any))
			{
				options.MilkyWayPreset = (MilkyWayPreset)System.Math.Max(0, System.Math.Min(4, preset));
				options.ApplyMilkyWayPreset();
			}
			block.TryGetValue(OptionsKey.SunDiscDiameter, ref options.SunDiscDiameter, NumberRange.Any);
			block.TryGetValue(OptionsKey.SunDiscBrightness, ref options.SunDiscBrightness, NumberRange.Any);
			block.TryGetValue(OptionsKey.SkyAmbientLevel, ref options.SkyAmbientLevel, NumberRange.Any);
			block.TryGetValue(OptionsKey.SkyAmbientTint, ref options.SkyAmbientTint, NumberRange.Any);
			block.TryGetValue(OptionsKey.SkyAmbientShoulder, ref options.SkyAmbientShoulder, NumberRange.Any);
			if (block.GetValue(OptionsKey.HemisphereAmbient, out bool hemisphere))
			{
				options.HemisphereAmbient = hemisphere;
			}
			block.TryGetValue(OptionsKey.HemisphereSkyGain, ref options.HemisphereSkyGain, NumberRange.Any);
			block.TryGetValue(OptionsKey.HemisphereGroundGain, ref options.HemisphereGroundGain, NumberRange.Any);
			block.TryGetValue(OptionsKey.HemisphereBias, ref options.HemisphereBias, NumberRange.Any);
			if (block.GetValue(OptionsKey.AtmosphericFog, out bool fog))
			{
				options.AtmosphericFog = fog;
			}
			block.TryGetValue(OptionsKey.FogDensity, ref options.FogDensity, NumberRange.Any);
			block.TryGetValue(OptionsKey.FogScaleHeight, ref options.FogScaleHeight, NumberRange.Any);
			block.TryGetValue(OptionsKey.FogOriginHeight, ref options.FogOriginHeight, NumberRange.Any);
			block.TryGetValue(OptionsKey.FogStartDistance, ref options.FogStartDistance, NumberRange.Any);
			block.TryGetValue(OptionsKey.FogGlowExponent, ref options.FogGlowExponent, NumberRange.Any);
			block.TryGetValue(OptionsKey.FogGlowStrength, ref options.FogGlowStrength, NumberRange.Any);
			block.TryGetValue(OptionsKey.FogInscatter, ref options.FogInscatter, NumberRange.Any);
			block.TryGetValue(OptionsKey.NightSkyBrightness, ref options.NightSkyBrightness, NumberRange.Any);
			block.TryGetValue(OptionsKey.NightAirglowStrength, ref options.NightAirglowStrength, NumberRange.Any);
			block.TryGetValue(OptionsKey.NightAmbientFill, ref options.NightAmbientFill, NumberRange.Any);
			block.TryGetValue(OptionsKey.StarIntensity, ref options.StarIntensity, NumberRange.Any);
			if (block.GetValue(OptionsKey.AerialPerspective, out bool aerial))
			{
				options.AerialPerspective = aerial;
			}
			block.TryGetValue(OptionsKey.AerialStrength, ref options.AerialStrength, NumberRange.Any);
			block.TryGetValue(OptionsKey.AerialStartDistance, ref options.AerialStartDistance, NumberRange.Any);
			block.TryGetValue(OptionsKey.SkyShoulder, ref options.SkyShoulder, NumberRange.Any);
			block.TryGetValue(OptionsKey.SunLimbDarkening, ref options.SunLimbDarkening, NumberRange.Any);
			block.TryGetValue(OptionsKey.NightFadeStart, ref options.NightFadeStart, NumberRange.Any);
			block.TryGetValue(OptionsKey.NightFadeEnd, ref options.NightFadeEnd, NumberRange.Any);
			block.TryGetValue(OptionsKey.StarDensity, ref options.StarDensity, NumberRange.Any);
			block.TryGetValue(OptionsKey.HemisphereGroundTint, ref options.HemisphereGroundTint, NumberRange.Any);
			if (block.GetValue(OptionsKey.MoonEnabled, out bool moon))
			{
				options.MoonEnabled = moon;
			}
			block.TryGetValue(OptionsKey.MoonBrightness, ref options.MoonBrightness, NumberRange.Any);
			block.TryGetValue(OptionsKey.MoonLightIntensity, ref options.MoonLightIntensity, NumberRange.Any);
			block.TryGetValue(OptionsKey.MoonAngularDiameter, ref options.MoonAngularDiameter, NumberRange.Any);
			block.TryGetValue(OptionsKey.MoonPhase, ref options.MoonPhase, NumberRange.Any);
			block.TryGetValue(OptionsKey.MoonGlow, ref options.MoonGlow, NumberRange.Any);
			block.TryGetValue(OptionsKey.MoonAzimuthOffset, ref options.MoonAzimuthOffset, NumberRange.Any);
			block.TryGetValue(OptionsKey.MoonElevationOffset, ref options.MoonElevationOffset, NumberRange.Any);
			block.TryGetValue(OptionsKey.MilkyWayStrength, ref options.MilkyWayStrength, NumberRange.Any);
			block.TryGetValue(OptionsKey.MilkyWayAzimuth, ref options.MilkyWayAzimuth, NumberRange.Any);
			block.TryGetValue(OptionsKey.MilkyWayElevation, ref options.MilkyWayElevation, NumberRange.Any);
			block.TryGetValue(OptionsKey.MilkyWayWidth, ref options.MilkyWayWidth, NumberRange.Any);
			block.TryGetValue(OptionsKey.NightHorizonGlow, ref options.NightHorizonGlow, NumberRange.Any);
			block.TryGetValue(OptionsKey.FogSunFadeStart, ref options.FogSunFadeStart, NumberRange.Any);
			block.TryGetValue(OptionsKey.FogSunFadeEnd, ref options.FogSunFadeEnd, NumberRange.Any);

			options.SunDiscDiameter = Clamp(options.SunDiscDiameter, 0.05, 5.0, 0.5357);
			options.SunDiscBrightness = Clamp(options.SunDiscBrightness, 0.0, 3.0, 1.0);
			options.SkyAmbientLevel = Clamp(options.SkyAmbientLevel, 0.0, 600.0, 260.0);
			options.SkyAmbientTint = Clamp(options.SkyAmbientTint, 0.0, 1.0, 0.2);
			options.SkyAmbientShoulder = Clamp(options.SkyAmbientShoulder, 0.0, 2.0, 0.8);
			options.HemisphereSkyGain = Clamp(options.HemisphereSkyGain, 0.0, 3.0, 1.6);
			options.HemisphereGroundGain = Clamp(options.HemisphereGroundGain, 0.0, 2.0, 0.5);
			options.HemisphereBias = Clamp(options.HemisphereBias, 0.0, 1.0, 0.68);
			options.FogDensity = Clamp(options.FogDensity, 0.0, 0.002, 0.00018);
			options.FogScaleHeight = Clamp(options.FogScaleHeight, 1.0, 1000.0, 120.0);
			options.FogOriginHeight = Clamp(options.FogOriginHeight, -100.0, 1000.0, 3.0);
			options.FogStartDistance = Clamp(options.FogStartDistance, 0.0, 500.0, 4.0);
			options.FogGlowExponent = Clamp(options.FogGlowExponent, 1.0, 128.0, 22.0);
			options.FogGlowStrength = Clamp(options.FogGlowStrength, 0.0, 3.0, 0.55);
			options.FogInscatter = Clamp(options.FogInscatter, 0.0, 2.0, 0.75);
			options.NightSkyBrightness = Clamp(options.NightSkyBrightness, 0.0, 3.0, 1.0);
			options.NightAirglowStrength = Clamp(options.NightAirglowStrength, 0.0, 3.0, 1.0);
			options.NightAmbientFill = Clamp(options.NightAmbientFill, 0.0, 3.0, 1.0);
			options.StarIntensity = Clamp(options.StarIntensity, 0.0, 3.0, 1.0);
			options.AerialStrength = Clamp(options.AerialStrength, 0.0, 3.0, 1.0);
			options.AerialStartDistance = Clamp(options.AerialStartDistance, 0.0, 5000.0, 250.0);
			options.SkyShoulder = Clamp(options.SkyShoulder, 1.0, 1000.0, 48.0);
			options.SunLimbDarkening = Clamp(options.SunLimbDarkening, 0.0, 1.0, 0.6);
			options.NightFadeStart = Clamp(options.NightFadeStart, -30.0, 0.0, -6.0);
			options.NightFadeEnd = Clamp(options.NightFadeEnd, -30.0, 0.0, -18.0);
			if (options.NightFadeEnd > options.NightFadeStart)
			{
				options.NightFadeEnd = options.NightFadeStart;
			}
			options.StarDensity = Clamp(options.StarDensity, 0.0, 0.02, 0.0035);
			options.HemisphereGroundTint = Clamp(options.HemisphereGroundTint, 0.0, 1.0, 0.3);
			options.MoonBrightness = Clamp(options.MoonBrightness, 0.0, 5.0, 1.0);
			options.MoonLightIntensity = Clamp(options.MoonLightIntensity, 0.0, 3.0, 1.0);
			options.MoonAngularDiameter = Clamp(options.MoonAngularDiameter, 0.1, 5.0, 0.52);
			options.MoonPhase = Clamp(options.MoonPhase, 0.0, 1.0, 0.12);
			options.MoonGlow = Clamp(options.MoonGlow, 0.0, 3.0, 0.18);
			options.MoonAzimuthOffset = Clamp(options.MoonAzimuthOffset, -180.0, 180.0, 0.0);
			options.MoonElevationOffset = Clamp(options.MoonElevationOffset, -90.0, 90.0, 0.0);
			options.MilkyWayStrength = Clamp(options.MilkyWayStrength, 0.0, 2.0, 0.35);
			options.MilkyWayAzimuth = Clamp(options.MilkyWayAzimuth, -180.0, 180.0, -41.0);
			options.MilkyWayElevation = Clamp(options.MilkyWayElevation, -89.0, 89.0, 65.3);
			options.MilkyWayWidth = Clamp(options.MilkyWayWidth, 0.3, 3.0, 1.0);
			options.NightHorizonGlow = Clamp(options.NightHorizonGlow, 0.0, 2.0, 0.35);
			options.FogSunFadeStart = Clamp(options.FogSunFadeStart, -30.0, 10.0, -5.0);
			options.FogSunFadeEnd = Clamp(options.FogSunFadeEnd, -30.0, 20.0, 2.0);
			if (options.FogSunFadeEnd < options.FogSunFadeStart)
			{
				options.FogSunFadeEnd = options.FogSunFadeStart + 1.0;
			}
		}

		private static double Clamp(double value, double min, double max, double fallback)
		{
			if (double.IsNaN(value))
			{
				return fallback;
			}
			if (value < min) return min;
			if (value > max) return max;
			return value;
		}
	}
}
