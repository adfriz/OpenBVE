using System.Globalization;
using System.Text;
using OpenBveApi;

namespace Formats.OpenBve
{
	/// <summary>Save and load the runtime sky and atmosphere tunings shared by all hosts.</summary>
	public static class AtmosphereOptions
	{
		/// <summary>Bumped when a saved value has to be rewritten once. See the migration in Load.</summary>
		private const int AtmosphereRevision = 4;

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
			builder.AppendLine("optionsrevision = " + AtmosphereRevision.ToString(culture));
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
			builder.AppendLine("cloudmode = " + ((int)options.CloudMode).ToString(culture));
			builder.AppendLine("cloudpreset = " + ((int)options.CloudPreset).ToString(culture));
			builder.AppendLine("cloudcoverage = " + options.CloudCoverage.ToString(culture));
			builder.AppendLine("cloudopacity = " + options.CloudOpacity.ToString(culture));
			builder.AppendLine("cloudaltitude = " + options.CloudAltitude.ToString(culture));
			builder.AppendLine("cloudscale = " + options.CloudScale.ToString(culture));
			builder.AppendLine("cloudsoftness = " + options.CloudSoftness.ToString(culture));
			builder.AppendLine("cloudthickness = " + options.CloudThickness.ToString(culture));
			builder.AppendLine("cloudsunshadow = " + options.CloudSunShadow.ToString(culture));
			builder.AppendLine("cloudspeed = " + options.CloudSpeed.ToString(culture));
			builder.AppendLine("clouddirection = " + options.CloudDirection.ToString(culture));
			builder.AppendLine("cloudfadedistance = " + options.CloudFadeDistance.ToString(culture));
			builder.AppendLine("cloudbrightness = " + options.CloudBrightness.ToString(culture));
			builder.AppendLine("cloudsecondlayer = " + (options.CloudSecondLayer ? "true" : "false"));
			builder.AppendLine("cloud2altitude = " + options.Cloud2Altitude.ToString(culture));
			builder.AppendLine("cloud2scale = " + options.Cloud2Scale.ToString(culture));
			builder.AppendLine("cloud2coverage = " + options.Cloud2Coverage.ToString(culture));
			builder.AppendLine("cloud2opacity = " + options.Cloud2Opacity.ToString(culture));
			builder.AppendLine("cloud2speed = " + options.Cloud2Speed.ToString(culture));
			builder.AppendLine("cloud2direction = " + options.Cloud2Direction.ToString(culture));
			builder.AppendLine("volumetriccloudcoverage = " + options.VolumetricCloudCoverage.ToString(culture));
			builder.AppendLine("volumetricclouddensity = " + options.VolumetricCloudDensity.ToString(culture));
			builder.AppendLine("volumetriccloudbase = " + options.VolumetricCloudBase.ToString(culture));
			builder.AppendLine("volumetriccloudtop = " + options.VolumetricCloudTop.ToString(culture));
			builder.AppendLine("volumetriccloudweatherscale = " + options.VolumetricCloudWeatherScale.ToString(culture));
			builder.AppendLine("volumetricviewsteps = " + options.VolumetricViewSteps.ToString(culture));
			builder.AppendLine("volumetriclightsteps = " + options.VolumetricLightSteps.ToString(culture));
			builder.AppendLine("volumetricsilver = " + options.VolumetricSilver.ToString(culture));
			builder.AppendLine("volumetricambienttint = " + options.VolumetricAmbientTint.ToString(culture));
			builder.AppendLine("volumetrichighlayer = " + (options.VolumetricHighLayer ? "true" : "false"));
			builder.AppendLine("volumetrichighbase = " + options.VolumetricHighBase.ToString(culture));
			builder.AppendLine("volumetrichightop = " + options.VolumetricHighTop.ToString(culture));
			builder.AppendLine("volumetrichighdensity = " + options.VolumetricHighDensity.ToString(culture));
			builder.AppendLine("volumetrichighcoverage = " + options.VolumetricHighCoverage.ToString(culture));
			builder.AppendLine("volumetrichighscale = " + options.VolumetricHighScale.ToString(culture));
			builder.AppendLine("volumetrichighopacity = " + options.VolumetricHighOpacity.ToString(culture));
			builder.AppendLine("cloudcirrus = " + (options.CloudCirrus ? "true" : "false"));
			builder.AppendLine("cloudcirrusopacity = " + options.CloudCirrusOpacity.ToString(culture));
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
			if (block.GetValue(OptionsKey.CloudMode, out int cloudMode))
			{
				// Clamp to the defined members: a file from a newer build must not leave the
				// renderer on a mode this build cannot draw.
				options.CloudMode = (CloudMode)System.Math.Max(0,
					System.Math.Min((int)CloudMode.Volumetric, cloudMode));
			}
			// Preset first, then the explicit sliders below can still override it. A file
			// that stored Custom skips this and keeps whatever the sliders say.
			if (block.GetValue(OptionsKey.CloudPreset, out int cloudPreset))
			{
				options.CloudPreset = (CloudPreset)System.Math.Max(0,
					System.Math.Min((int)CloudPreset.Storm, cloudPreset));
				options.ApplyCloudPreset();
			}
			block.TryGetValue(OptionsKey.CloudCoverage, ref options.CloudCoverage, NumberRange.Any);
			block.TryGetValue(OptionsKey.CloudOpacity, ref options.CloudOpacity, NumberRange.Any);
			block.TryGetValue(OptionsKey.CloudAltitude, ref options.CloudAltitude, NumberRange.Any);
			block.TryGetValue(OptionsKey.CloudScale, ref options.CloudScale, NumberRange.Any);
			block.TryGetValue(OptionsKey.CloudSoftness, ref options.CloudSoftness, NumberRange.Any);
			block.TryGetValue(OptionsKey.CloudThickness, ref options.CloudThickness, NumberRange.Any);
			block.TryGetValue(OptionsKey.CloudSunShadow, ref options.CloudSunShadow, NumberRange.Any);
			block.TryGetValue(OptionsKey.CloudSpeed, ref options.CloudSpeed, NumberRange.Any);
			block.TryGetValue(OptionsKey.CloudDirection, ref options.CloudDirection, NumberRange.Any);
			block.TryGetValue(OptionsKey.CloudFadeDistance, ref options.CloudFadeDistance, NumberRange.Any);
			block.TryGetValue(OptionsKey.CloudBrightness, ref options.CloudBrightness, NumberRange.Any);
			if (block.GetValue(OptionsKey.CloudSecondLayer, out bool cloudSecond))
			{
				options.CloudSecondLayer = cloudSecond;
			}
			block.TryGetValue(OptionsKey.Cloud2Altitude, ref options.Cloud2Altitude, NumberRange.Any);
			block.TryGetValue(OptionsKey.Cloud2Scale, ref options.Cloud2Scale, NumberRange.Any);
			block.TryGetValue(OptionsKey.Cloud2Coverage, ref options.Cloud2Coverage, NumberRange.Any);
			block.TryGetValue(OptionsKey.Cloud2Opacity, ref options.Cloud2Opacity, NumberRange.Any);
			block.TryGetValue(OptionsKey.Cloud2Speed, ref options.Cloud2Speed, NumberRange.Any);
			block.TryGetValue(OptionsKey.Cloud2Direction, ref options.Cloud2Direction, NumberRange.Any);
			block.TryGetValue(OptionsKey.VolumetricCloudCoverage, ref options.VolumetricCloudCoverage, NumberRange.Any);
			block.TryGetValue(OptionsKey.VolumetricCloudDensity, ref options.VolumetricCloudDensity, NumberRange.Any);
			block.TryGetValue(OptionsKey.VolumetricCloudBase, ref options.VolumetricCloudBase, NumberRange.Any);
			block.TryGetValue(OptionsKey.VolumetricCloudTop, ref options.VolumetricCloudTop, NumberRange.Any);
			block.TryGetValue(OptionsKey.VolumetricCloudWeatherScale, ref options.VolumetricCloudWeatherScale, NumberRange.Any);
			block.TryGetValue(OptionsKey.VolumetricViewSteps, ref options.VolumetricViewSteps, NumberRange.Any);
			block.TryGetValue(OptionsKey.VolumetricLightSteps, ref options.VolumetricLightSteps, NumberRange.Any);
			block.TryGetValue(OptionsKey.VolumetricSilver, ref options.VolumetricSilver, NumberRange.Any);
			block.TryGetValue(OptionsKey.VolumetricAmbientTint, ref options.VolumetricAmbientTint, NumberRange.Any);
			if (block.GetValue(OptionsKey.VolumetricHighLayer, out bool volumetricHighLayer))
			{
				options.VolumetricHighLayer = volumetricHighLayer;
			}
			block.TryGetValue(OptionsKey.VolumetricHighBase, ref options.VolumetricHighBase, NumberRange.Any);
			block.TryGetValue(OptionsKey.VolumetricHighTop, ref options.VolumetricHighTop, NumberRange.Any);
			block.TryGetValue(OptionsKey.VolumetricHighDensity, ref options.VolumetricHighDensity, NumberRange.Any);
			block.TryGetValue(OptionsKey.VolumetricHighCoverage, ref options.VolumetricHighCoverage, NumberRange.Any);
			block.TryGetValue(OptionsKey.VolumetricHighScale, ref options.VolumetricHighScale, NumberRange.Any);
			block.TryGetValue(OptionsKey.VolumetricHighOpacity, ref options.VolumetricHighOpacity, NumberRange.Any);
			if (block.GetValue(OptionsKey.CloudCirrus, out bool cloudCirrus))
			{
				options.CloudCirrus = cloudCirrus;
			}
			block.TryGetValue(OptionsKey.CloudCirrusOpacity, ref options.CloudCirrusOpacity, NumberRange.Any);

			options.SunDiscDiameter = Clamp(options.SunDiscDiameter, 0.05, 5.0, 0.5357);
			options.SunDiscBrightness = Clamp(options.SunDiscBrightness, 0.0, 3.0, 1.0);
			options.SkyAmbientLevel = Clamp(options.SkyAmbientLevel, 0.0, 600.0, 340.0);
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
			// The old range was 1..1000, which sat entirely above the sky's own radiance (peak
			// about 1.9) and so did nothing. Saved values above the new ceiling were no-ops,
			// so they migrate to off rather than to the top of the range, which would dim a
			// sky that was never dimmed before.
			if (options.SkyShoulder > 8.0)
			{
				options.SkyShoulder = 0.0;
			}
			options.SkyShoulder = Clamp(options.SkyShoulder, 0.0, 8.0, 0.0);
			// Revision 2 turns hemisphere ambient, atmospheric fog and aerial perspective off by
			// default. Configurations written before that stamp recorded them as true, so they
			// would keep overriding the new defaults for ever; clear them once here and let the
			// revision stop this from running again.
			int revision = 0;
			if (block.GetValue(OptionsKey.OptionsRevision, out int storedRevision))
			{
				revision = storedRevision;
			}
			if (revision < 2)
			{
				options.HemisphereAmbient = false;
				options.AtmosphericFog = false;
				options.AerialPerspective = false;
			}
			if (revision < 3)
			{
				// Calibrated against the multiple-scattering bake: 340 gives about 100 ambient
				// at noon, instead of the old 260 which produced roughly 78.
				options.SkyAmbientLevel = 340.0;
			}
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
			options.CloudCoverage = Clamp(options.CloudCoverage, 0.0, 1.0, 0.50);
			options.CloudOpacity = Clamp(options.CloudOpacity, 0.0, 1.0, 0.85);
			options.CloudAltitude = Clamp(options.CloudAltitude, 100.0, 12000.0, 1800.0);
			options.CloudScale = Clamp(options.CloudScale, 300.0, 60000.0, 3500.0);
			options.CloudSoftness = Clamp(options.CloudSoftness, 0.02, 0.6, 0.12);
			options.CloudThickness = Clamp(options.CloudThickness, 0.0, 3000.0, 500.0);
			options.CloudSunShadow = Clamp(options.CloudSunShadow, 0.0, 2.0, 0.6);
			options.CloudSpeed = Clamp(options.CloudSpeed, 0.0, 200.0, 12.0);
			options.CloudDirection = Clamp(options.CloudDirection, -180.0, 180.0, 35.0);
			options.CloudFadeDistance = Clamp(options.CloudFadeDistance, 0.0, 200000.0, 45000.0);
			options.CloudBrightness = Clamp(options.CloudBrightness, 0.0, 4.0, 1.0);
			options.Cloud2Altitude = Clamp(options.Cloud2Altitude, 100.0, 12000.0, 6500.0);
			options.Cloud2Scale = Clamp(options.Cloud2Scale, 300.0, 60000.0, 11000.0);
			options.Cloud2Coverage = Clamp(options.Cloud2Coverage, 0.0, 1.0, 0.30);
			options.Cloud2Opacity = Clamp(options.Cloud2Opacity, 0.0, 1.0, 0.55);
			options.Cloud2Speed = Clamp(options.Cloud2Speed, 0.0, 200.0, 30.0);
			options.Cloud2Direction = Clamp(options.Cloud2Direction, -180.0, 180.0, 70.0);
			options.VolumetricCloudCoverage = Clamp(options.VolumetricCloudCoverage, 0.0, 1.0, 0.12);
			// The density unit changed to extinction per metre when the march was rewritten.
			// A config saved before that still carries the old 0.04, which is a solid white
			// wall under the new scale, so the upper bound is the tuned storm value.
			options.VolumetricCloudDensity = Clamp(options.VolumetricCloudDensity, 0.0, 0.020, 0.007);
			options.VolumetricCloudBase = Clamp(options.VolumetricCloudBase, 200.0, 10000.0, 1500.0);
			options.VolumetricCloudTop = Clamp(options.VolumetricCloudTop, 400.0, 14000.0, 4000.0);
			if (options.VolumetricCloudTop <= options.VolumetricCloudBase + 100.0)
			{
				options.VolumetricCloudTop = options.VolumetricCloudBase + 100.0;
			}
			options.VolumetricCloudWeatherScale = Clamp(options.VolumetricCloudWeatherScale, 500.0, 30000.0, 12000.0);
			options.VolumetricViewSteps = (int)Clamp(options.VolumetricViewSteps, 8.0, 96.0, 32.0);
			options.VolumetricLightSteps = (int)Clamp(options.VolumetricLightSteps, 1.0, 8.0, 3.0);
			options.VolumetricSilver = Clamp(options.VolumetricSilver, 0.0, 1.0, 0.40);
			options.VolumetricAmbientTint = Clamp(options.VolumetricAmbientTint, 0.0, 2.0, 0.85);
			options.VolumetricHighBase = Clamp(options.VolumetricHighBase, 500.0, 16000.0, 8000.0);
			options.VolumetricHighTop = Clamp(options.VolumetricHighTop, 600.0, 20000.0, 9000.0);
			if (options.VolumetricHighTop <= options.VolumetricHighBase + 100.0)
			{
				options.VolumetricHighTop = options.VolumetricHighBase + 100.0;
			}
			options.VolumetricHighDensity = Clamp(options.VolumetricHighDensity, 0.0, 0.005, 0.0004);
			options.VolumetricHighCoverage = Clamp(options.VolumetricHighCoverage, 0.0, 1.0, 0.20);
			options.VolumetricHighScale = Clamp(options.VolumetricHighScale, 1000.0, 60000.0, 24000.0);
			options.VolumetricHighOpacity = Clamp(options.VolumetricHighOpacity, 0.0, 1.0, 0.50);
			// Legacy volumetric lanes are derived from the shared sliders now. Loading an
			// old config must not resurrect separate 2D and 3D values.
			options.SyncVolumetricFromShared();
			options.CloudCirrusOpacity = Clamp(options.CloudCirrusOpacity, 0.0, 1.0, 0.22);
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
