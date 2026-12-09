using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Formats.OpenBve;
using LibRender2.PostProcessing;
using OpenBveApi;
using OpenBveApi.Graphics;
using Path = OpenBveApi.Path;

namespace RouteViewer
{
	/// <summary>Holds the program specific options</summary>
	internal class Options : BaseOptions
	{
		private ObjectOptimizationMode objectOptimizationMode;

		internal string RouteSearchDirectory;
		internal int FPSLimit;

		// Post-processing chain state. Null arrays mean "not present in the cfg", so the
		// compositor's registered defaults are kept instead of forcing an empty chain.
		internal bool PostProcessingEnabled;
		internal bool PostProcessingEnabledSpecified;
		internal bool PostProcessingHdr = true;
		internal string[] PostProcessingPassOrder;
		internal string[] PostProcessingEnabledPasses;
		internal Dictionary<string, float> PostProcessingTunings;

		/// <summary>
		/// The mode of optimization to be performed on an object
		/// </summary>
		internal ObjectOptimizationMode ObjectOptimizationMode
		{
			get => objectOptimizationMode;
			set
			{
				objectOptimizationMode = value;

				switch (value)
				{
					case ObjectOptimizationMode.None:
						ObjectOptimizationBasicThreshold = 0;
						break;
					case ObjectOptimizationMode.Low:
						ObjectOptimizationBasicThreshold = 1000;
						break;
					case ObjectOptimizationMode.High:
						ObjectOptimizationBasicThreshold = 10000;
						break;
				}
			}
		}

		internal Options()
		{
			VerticalSynchronization = true;
			EnableBveTsHacks = true;
			FPSLimit = 0;
			ObjectOptimizationMode = ObjectOptimizationMode.Low;
			ViewingDistance = 600;
			SoundNumber = 16;
		}

		public override void Save(string fileName)
		{
			try
			{
				// Save is called from both the OK button and the window-close handler, so the
				// live compositor state must be pulled in here rather than at one call site.
				SyncPostProcessingFromCompositor();
				CultureInfo Culture = CultureInfo.InvariantCulture;
				System.Text.StringBuilder Builder = new System.Text.StringBuilder();
				Builder.AppendLine("; Options");
				Builder.AppendLine("; =======");
				Builder.AppendLine("; This file was automatically generated. Please modify only if you know what you're doing.");
				Builder.AppendLine("; Route Viewer specific options file");
				Builder.AppendLine();
				Builder.AppendLine("[display]");
				Builder.AppendLine("vsync = " + (VerticalSynchronization ? "true" : "false"));
				Builder.AppendLine("fpslimit = " + FPSLimit.ToString(Culture));
				Builder.AppendLine("windowWidth = " + Program.Renderer.Screen.Width.ToString(Culture));
				Builder.AppendLine("windowHeight = " + Program.Renderer.Screen.Height.ToString(Culture));
				Builder.AppendLine("viewingdistance = " + ViewingDistance);
				Builder.AppendLine("nearclipbase = " + NearClipBase.ToString(Culture));
				Builder.AppendLine("quadleafsize = " + QuadTreeLeafSize);
				Builder.AppendLine();
				Builder.AppendLine("[quality]");
				Builder.AppendLine("interpolation = " + Interpolation);
				Builder.AppendLine("anisotropicfilteringlevel = " + AnisotropicFilteringLevel.ToString(Culture));
				Builder.AppendLine("antialiasinglevel = " + AntiAliasingLevel.ToString(Culture));
				Builder.AppendLine("transparencyMode = " + ((int)TransparencyMode).ToString(Culture));
				Builder.AppendLine("viewingdistance = " + ViewingDistance);
				Builder.AppendLine("nearclipbase = " + NearClipBase.ToString(Culture));
				Builder.AppendLine("quadleafsize = " + QuadTreeLeafSize);
				Builder.AppendLine("shadowresolution = " + (int)ShadowResolution);
				Builder.AppendLine("shadowdrawdistance = " + ShadowDrawDistance);
				Builder.AppendLine("shadowcascades = " + (int)ShadowCascades);
				Builder.AppendLine("shadowstrength = " + ShadowStrength.ToString("0.00", Culture));
				Builder.AppendLine("shadowbias = " + ShadowBias.ToString("0.000000", Culture));
				Builder.AppendLine("shadownormalbias = " + ShadowNormalBias.ToString("0.00", Culture));
				Builder.AppendLine("shadowfiltercascades = " + (ShadowFilterCascades ? "true" : "false"));
				Builder.AppendLine("shadowsmooth = " + (ShadowSmooth ? "true" : "false"));
				Builder.AppendLine("shadowautocascaderesolution = " + (ShadowAutoCascadeResolution ? "true" : "false"));
				Builder.AppendLine("shadowhighprecision = " + (ShadowHighPrecision ? "true" : "false"));
				Builder.AppendLine("shadowfilterradius = " + ShadowFilterRadius.ToString(Culture));
				Builder.AppendLine("shadowlightangle = " + ShadowLightAngle.ToString(Culture));
				Builder.AppendLine("realisticsky = " + (RealisticSky ? "true" : "false"));
				Builder.AppendLine("skyambientlight = " + (UseSkyAmbientLight ? "true" : "false"));
				Builder.AppendLine("tonemapoperator = " + (int)ToneMapOperator);
				Builder.AppendLine("tonemaplook = " + (int)ToneMapLook);
				AtmosphereOptions.Save(Builder, this, Culture);
				Builder.AppendLine("lightazimuth = " + LightAzimuth.ToString(Culture));
				Builder.AppendLine("lightelevation = " + LightElevation.ToString(Culture));
				Builder.AppendLine("upscalermode = " + (int)UpscalerMode);
				Builder.AppendLine("upscalerquality = " + (int)UpscalerQuality);
				Builder.AppendLine("upscalersharpnessfsr = " + UpscalerSharpnessFsr.ToString("0.00", Culture));
				Builder.AppendLine("upscalersharpnesssgsr = " + UpscalerSharpnessSgsr.ToString("0.00", Culture));
				Builder.AppendLine("upscalerdenoise = " + (UpscalerDenoise ? "true" : "false"));
				Builder.AppendLine("aomode = " + (int)AoMode);
				Builder.AppendLine("aointensity = " + AoIntensity.ToString("0.00", Culture));
				Builder.AppendLine("aoradius = " + AoRadius.ToString("0.00", Culture));
				Builder.AppendLine("aopower = " + AoPower.ToString("0.00", Culture));
				Builder.AppendLine("aoresolutionscale = " + AoResolutionScale.ToString("0.00", Culture));
				Builder.AppendLine("aoblurradius = " + AoBlurRadius.ToString(Culture));
				Builder.AppendLine("gtaoslices = " + GtaoSlices.ToString(Culture));
				Builder.AppendLine("gtaosteps = " + GtaoSteps.ToString(Culture));
				Builder.AppendLine("gtaofalloffrange = " + GtaoFalloffRange.ToString("0.00", Culture));
				Builder.AppendLine("gtaoradiusmultiplier = " + GtaoRadiusMultiplier.ToString("0.00", Culture));
				Builder.AppendLine("gtaothinoccluder = " + GtaoThinOccluder.ToString("0.00", Culture));
				Builder.AppendLine("gtaodepthmipoffset = " + GtaoDepthMipOffset.ToString("0.00", Culture));
				Builder.AppendLine("aofastmath = " + (AoFastMath ? "true" : "false"));
				Builder.AppendLine("aobentnormals = " + (AoBentNormals ? "true" : "false"));
				Builder.AppendLine("taaenabled = " + (TaaEnabled ? "true" : "false"));
				Builder.AppendLine("aodebugview = " + (AoDebugView ? "true" : "false"));
				Builder.AppendLine();
				Builder.AppendLine("[loading]");
				Builder.AppendLine("showlogo = " + (LoadingLogo ? "true" : "false"));
				Builder.AppendLine("showprogressbar = " + (LoadingProgressBar ? "true" : "false"));
				Builder.AppendLine("showbackground = " + (LoadingBackground ? "true" : "false"));
			Builder.AppendLine("[objectOptimization]");
			Builder.AppendLine($"mode = {ObjectOptimizationMode}");
			Builder.AppendLine();
			Builder.AppendLine("[parsers]");
			Builder.AppendLine("xObject = " + (int)CurrentXParser);
			Builder.AppendLine("objObject = " + (int)CurrentObjParser);
			Builder.AppendLine();
			Builder.AppendLine("[Folders]");
				Builder.AppendLine($"routesearch = {RouteSearchDirectory}");
				Builder.AppendLine();
				Builder.AppendLine("[postProcessing]");
				Builder.AppendLine("enabled = " + (PostProcessingEnabled ? "true" : "false"));
				Builder.AppendLine("hdr = " + (PostProcessingHdr ? "true" : "false"));
				Builder.AppendLine("order = " + string.Join(",", PostProcessingPassOrder ?? new string[0]));
				Builder.AppendLine("passes = " + string.Join(",", PostProcessingEnabledPasses ?? new string[0]));
				var tuningText = new List<string>();
				if (PostProcessingTunings != null)
				{
					foreach (var pair in PostProcessingTunings)
					{
						tuningText.Add(pair.Key + "=" + pair.Value.ToString(Culture));
					}
				}
				Builder.AppendLine("tunings = " + string.Join(";", tuningText.ToArray()));
				File.WriteAllText(fileName, Builder.ToString(), new System.Text.UTF8Encoding(true));
			}
			catch
			{
				MessageBox.Show("An error occured whilst saving the options to disk." + Environment.NewLine +
								"Please check you have write permission.");
			}
		}

		internal static void LoadOptions()
		{
			Interface.CurrentOptions = new Options();
			string optionsFolder = Path.CombineDirectory(Program.FileSystem.SettingsFolder, "1.5.0");
			if (!Directory.Exists(optionsFolder))
			{
				Directory.CreateDirectory(optionsFolder);
			}
			string configFile = Path.CombineFile(optionsFolder, "options_rv.cfg");
			if (!File.Exists(configFile))
			{
				//Attempt to load and upgrade a prior configuration file
				string assemblyFolder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
				configFile = Path.CombineFile(Path.CombineDirectory(Path.CombineDirectory(assemblyFolder, "UserData"), "Settings"), "options_rv.cfg");

				if (!File.Exists(configFile))
				{
					//If no route viewer specific configuration file exists, then try the main OpenBVE configuration file
					//Write out to a new Route Viewer specific file though
					configFile = Path.CombineFile(Program.FileSystem.SettingsFolder, "1.5.0/options.cfg");
				}
			}

			if (File.Exists(configFile))
			{
				ConfigFile<OptionsSection, OptionsKey> cfg = new ConfigFile<OptionsSection, OptionsKey>(File.ReadAllLines(configFile, new System.Text.UTF8Encoding()), configFile, Program.CurrentHost);

				while (cfg.RemainingSubBlocks > 0)
				{
					Block<OptionsSection, OptionsKey> block = cfg.ReadNextBlock();
					switch (block.Key)
					{
						case OptionsSection.Display:
							block.TryGetValue(OptionsKey.WindowWidth, ref Interface.CurrentOptions.WindowWidth, NumberRange.Positive);
							block.TryGetValue(OptionsKey.WindowHeight, ref Interface.CurrentOptions.WindowHeight, NumberRange.Positive);
							block.GetValue(OptionsKey.VSync, out Interface.CurrentOptions.VerticalSynchronization);
							block.GetValue(OptionsKey.FPSLimit, out Interface.CurrentOptions.FPSLimit);
							if (Interface.CurrentOptions.FPSLimit < 0)
							{
								Interface.CurrentOptions.FPSLimit = 0;
							}
							block.TryGetValue(OptionsKey.ViewingDistance, ref Interface.CurrentOptions.ViewingDistance, NumberRange.Positive);
							block.TryGetValue(OptionsKey.QuadLeafSize, ref Interface.CurrentOptions.QuadTreeLeafSize, NumberRange.Positive);
							block.TryGetValue(OptionsKey.NearClipBase, ref Interface.CurrentOptions.NearClipBase, NumberRange.Positive);
							// ensure viewing distance is greater than the near clipping plane to avoid rendering issues
							if (Interface.CurrentOptions.ViewingDistance <= Interface.CurrentOptions.NearClipBase)

							{
								Interface.CurrentOptions.ViewingDistance = (int)Math.Ceiling(Interface.CurrentOptions.NearClipBase) + 1;
							}

							break;
						case OptionsSection.Quality:
							block.GetEnumValue(OptionsKey.Interpolation, out Interface.CurrentOptions.Interpolation);
							block.TryGetValue(OptionsKey.AnisotropicFilteringLevel, ref Interface.CurrentOptions.AnisotropicFilteringLevel);
							block.TryGetValue(OptionsKey.AntiAliasingLevel, ref Interface.CurrentOptions.AntiAliasingLevel);
							block.GetEnumValue(OptionsKey.TransparencyMode, out Interface.CurrentOptions.TransparencyMode);
							block.TryGetValue(OptionsKey.ViewingDistance, ref Interface.CurrentOptions.ViewingDistance, NumberRange.Positive);
							block.TryGetValue(OptionsKey.QuadLeafSize, ref Interface.CurrentOptions.QuadTreeLeafSize, NumberRange.Positive);
							block.TryGetValue(OptionsKey.NearClipBase, ref Interface.CurrentOptions.NearClipBase, NumberRange.Positive);
							// ensure viewing distance is greater than the near clipping plane to avoid rendering issues
							if (Interface.CurrentOptions.ViewingDistance <= Interface.CurrentOptions.NearClipBase)

							{
								Interface.CurrentOptions.ViewingDistance = (int)Math.Ceiling(Interface.CurrentOptions.NearClipBase) + 1;
							}
							block.TryGetEnumValue(OptionsKey.ShadowResolution, ref Interface.CurrentOptions.ShadowResolution);
							block.TryGetEnumValue(OptionsKey.ShadowDrawDistance, ref Interface.CurrentOptions.ShadowDrawDistance);
							block.TryGetEnumValue(OptionsKey.ShadowCascades, ref Interface.CurrentOptions.ShadowCascades);
							block.TryGetValue(OptionsKey.ShadowStrength, ref Interface.CurrentOptions.ShadowStrength, NumberRange.Positive);
							block.TryGetValue(OptionsKey.ShadowBias, ref Interface.CurrentOptions.ShadowBias);
							block.TryGetValue(OptionsKey.ShadowNormalBias, ref Interface.CurrentOptions.ShadowNormalBias);
							if (Interface.CurrentOptions.ShadowNormalBias < 0.0) Interface.CurrentOptions.ShadowNormalBias = 0.0;
							if (Interface.CurrentOptions.ShadowNormalBias > 4.0) Interface.CurrentOptions.ShadowNormalBias = 4.0;
							if (block.GetValue(OptionsKey.ShadowFilterCascades, out string sfcVal))
							{
								Interface.CurrentOptions.ShadowFilterCascades = sfcVal.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || sfcVal.Trim() == "1";
							}
							if (block.GetValue(OptionsKey.ShadowSmooth, out string smoothVal))
							{
								Interface.CurrentOptions.ShadowSmooth = smoothVal.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || smoothVal.Trim() == "1";
							}
							if (block.GetValue(OptionsKey.ShadowAutoCascadeResolution, out string autoResVal))
							{
								Interface.CurrentOptions.ShadowAutoCascadeResolution = autoResVal.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || autoResVal.Trim() == "1";
							}
							if (block.GetValue(OptionsKey.ShadowHighPrecision, out string highPrecisionVal))
							{
								Interface.CurrentOptions.ShadowHighPrecision = highPrecisionVal.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || highPrecisionVal.Trim() == "1";
							}
							block.TryGetValue(OptionsKey.ShadowFilterRadius, ref Interface.CurrentOptions.ShadowFilterRadius);
							if (Interface.CurrentOptions.ShadowFilterRadius < 0.5) Interface.CurrentOptions.ShadowFilterRadius = 0.5;
							if (Interface.CurrentOptions.ShadowFilterRadius > 3.0) Interface.CurrentOptions.ShadowFilterRadius = 3.0;
							block.TryGetValue(OptionsKey.ShadowLightAngle, ref Interface.CurrentOptions.ShadowLightAngle);
							if (Interface.CurrentOptions.ShadowLightAngle < 0.0) Interface.CurrentOptions.ShadowLightAngle = 0.0;
							if (Interface.CurrentOptions.ShadowLightAngle > 10.0) Interface.CurrentOptions.ShadowLightAngle = 10.0;
							if (block.GetValue(OptionsKey.RealisticSky, out string realisticSkyVal))
							{
								Interface.CurrentOptions.RealisticSky = realisticSkyVal.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || realisticSkyVal.Trim() == "1";
							}
							if (block.GetValue(OptionsKey.SkyAmbientLight, out string skyAmbientVal))
							{
								Interface.CurrentOptions.UseSkyAmbientLight = skyAmbientVal.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || skyAmbientVal.Trim() == "1";
							}
							if (block.GetValue(OptionsKey.ToneMapOperator, out int toneMapOperator))
							{
								if (toneMapOperator >= 0 && Enum.IsDefined(typeof(ToneMappingOperator), toneMapOperator))
								{
									Interface.CurrentOptions.ToneMapOperator = (ToneMappingOperator)toneMapOperator;
								}
							}
							if (block.GetValue(OptionsKey.ToneMapLook, out int toneMapLook))
							{
								if (Enum.IsDefined(typeof(ToneMappingLook), toneMapLook))
								{
									// Not every look belongs to every operator, and the saved pair can
									// disagree if the file was edited by hand.
									Interface.CurrentOptions.ToneMapLook = ToneMapping.SanitizeLook(Interface.CurrentOptions.ToneMapOperator, (ToneMappingLook)toneMapLook);
								}
							}
							AtmosphereOptions.Load(block, Interface.CurrentOptions);
							block.TryGetValue(OptionsKey.LightAzimuth, ref Interface.CurrentOptions.LightAzimuth);
							block.TryGetValue(OptionsKey.LightElevation, ref Interface.CurrentOptions.LightElevation);
							// Upscaler
							if (block.GetValue(OptionsKey.UpscalerMode, out int upscalerMode))
							{
								if (upscalerMode == 3)
								{
									upscalerMode = (int)UpscalerMode.Sgsr1; // old SGSR id before NIS was removed
								}
								if (upscalerMode >= 0 && Enum.IsDefined(typeof(UpscalerMode), upscalerMode))
								{
									Interface.CurrentOptions.UpscalerMode = (UpscalerMode)upscalerMode;
								}
							}
							if (block.GetValue(OptionsKey.UpscalerQuality, out int upscalerQuality))
							{
								if (upscalerQuality >= 0 && Enum.IsDefined(typeof(UpscalerQuality), upscalerQuality))
								{
									Interface.CurrentOptions.UpscalerQuality = (UpscalerQuality)upscalerQuality;
								}
							}
							block.TryGetValue(OptionsKey.UpscalerSharpnessFsr, ref Interface.CurrentOptions.UpscalerSharpnessFsr);
							if (Interface.CurrentOptions.UpscalerSharpnessFsr < 0.0)
							{
								Interface.CurrentOptions.UpscalerSharpnessFsr = 0.0;
							}
							if (Interface.CurrentOptions.UpscalerSharpnessFsr > 1.0)
							{
								Interface.CurrentOptions.UpscalerSharpnessFsr = 1.0;
							}
							block.TryGetValue(OptionsKey.UpscalerSharpnessSgsr, ref Interface.CurrentOptions.UpscalerSharpnessSgsr);
							if (Interface.CurrentOptions.UpscalerSharpnessSgsr < 0.0)
							{
								Interface.CurrentOptions.UpscalerSharpnessSgsr = 0.0;
							}
							if (Interface.CurrentOptions.UpscalerSharpnessSgsr > 1.0)
							{
								Interface.CurrentOptions.UpscalerSharpnessSgsr = 1.0;
							}
							block.GetValue(OptionsKey.UpscalerDenoise, out Interface.CurrentOptions.UpscalerDenoise);
							// Ambient occlusion (compositor pass)
							{
								if (block.GetValue(OptionsKey.AoMode, out int aoMode) && Enum.IsDefined(typeof(AmbientOcclusionMode), aoMode))
								{
									Interface.CurrentOptions.AoMode = (AmbientOcclusionMode)aoMode;
								}
								if (block.GetValue(OptionsKey.AoIntensity, out double aoIntensity)) Interface.CurrentOptions.AoIntensity = (float)Math.Min(2.0, Math.Max(0.0, aoIntensity));
								if (block.GetValue(OptionsKey.AoRadius, out double aoRadius)) Interface.CurrentOptions.AoRadius = (float)Math.Min(5.0, Math.Max(0.1, aoRadius));
								if (block.GetValue(OptionsKey.AoPower, out double aoPower)) Interface.CurrentOptions.AoPower = (float)Math.Min(3.0, Math.Max(0.5, aoPower));
								if (block.GetValue(OptionsKey.AoResolutionScale, out double aoScale))
								{
									Interface.CurrentOptions.AoResolutionScale = aoScale <= 0.3 ? 0.25f : aoScale >= 0.9 ? 1.0f : 0.5f;
								}
								if (block.GetValue(OptionsKey.AoBlurRadius, out int aoBlur)) Interface.CurrentOptions.AoBlurRadius = (int)Math.Min(8, Math.Max(0, aoBlur));
								if (block.GetValue(OptionsKey.GtaoSlices, out int gtaoSlices)) Interface.CurrentOptions.GtaoSlices = (int)Math.Min(8, Math.Max(1, gtaoSlices));
								if (block.GetValue(OptionsKey.GtaoSteps, out int gtaoSteps)) Interface.CurrentOptions.GtaoSteps = (int)Math.Min(8, Math.Max(1, gtaoSteps));
								if (block.GetValue(OptionsKey.GtaoFalloffRange, out double falloff)) Interface.CurrentOptions.GtaoFalloffRange = (float)Math.Min(1.0, Math.Max(0.05, falloff));
								if (block.GetValue(OptionsKey.GtaoRadiusMultiplier, out double radiusMul)) Interface.CurrentOptions.GtaoRadiusMultiplier = (float)Math.Min(3.0, Math.Max(0.3, radiusMul));
								if (block.GetValue(OptionsKey.GtaoThinOccluder, out double thin)) Interface.CurrentOptions.GtaoThinOccluder = (float)Math.Min(0.7, Math.Max(0.0, thin));
								if (block.GetValue(OptionsKey.GtaoDepthMipOffset, out double mipOffset)) Interface.CurrentOptions.GtaoDepthMipOffset = (float)Math.Min(6.0, Math.Max(0.0, mipOffset));
								if (block.GetValue(OptionsKey.AoFastMath, out bool fastMath)) Interface.CurrentOptions.AoFastMath = fastMath;
								if (block.GetValue(OptionsKey.AoBentNormals, out bool bentNormals)) Interface.CurrentOptions.AoBentNormals = bentNormals;
								if (block.GetValue(OptionsKey.TaaEnabled, out bool taaEnabled)) Interface.CurrentOptions.TaaEnabled = taaEnabled;
								block.GetValue(OptionsKey.AoDebugView, out Interface.CurrentOptions.AoDebugView);
							}
							break;
						case OptionsSection.Loading:
							block.GetValue(OptionsKey.ShowLogo, out Interface.CurrentOptions.LoadingLogo);
							block.GetValue(OptionsKey.ShowProgressBar, out Interface.CurrentOptions.LoadingProgressBar);
							block.GetValue(OptionsKey.ShowBackground, out Interface.CurrentOptions.LoadingBackground);
							break;
					case OptionsSection.Parsers:
						block.GetEnumValue(OptionsKey.XObject, out Interface.CurrentOptions.CurrentXParser);
						block.GetEnumValue(OptionsKey.ObjObject, out Interface.CurrentOptions.CurrentObjParser);
						block.GetValue(OptionsKey.GDIPlus, out Interface.CurrentOptions.UseGDIDecoders);
						break;
					case OptionsSection.ObjectOptimization:
						block.GetEnumValue(OptionsKey.Mode, out ObjectOptimizationMode mode);
						Interface.CurrentOptions.ObjectOptimizationMode = mode;
						break;
					case OptionsSection.Folders:
							block.GetValue(OptionsKey.RouteSearch, out string folder);
							if (Directory.Exists(folder))
							{
								Interface.CurrentOptions.RouteSearchDirectory = folder;
							}
							break;
					case OptionsSection.PostProcessing:
							if (block.GetValue(OptionsKey.Enabled, out string ppEnabled))
							{
								Interface.CurrentOptions.PostProcessingEnabled = ppEnabled.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || ppEnabled.Trim() == "1";
								Interface.CurrentOptions.PostProcessingEnabledSpecified = true;
							}
							if (block.GetValue(OptionsKey.Hdr, out string ppHdr))
							{
								Interface.CurrentOptions.PostProcessingHdr = ppHdr.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || ppHdr.Trim() == "1";
							}
							string[] order = null;
							if (block.TryGetStringArray(OptionsKey.Order, ',', ref order))
							{
								Interface.CurrentOptions.PostProcessingPassOrder = order;
							}
							string[] enabledPasses = null;
							if (block.TryGetStringArray(OptionsKey.Passes, ',', ref enabledPasses))
							{
								Interface.CurrentOptions.PostProcessingEnabledPasses = enabledPasses;
							}
							if (block.GetValue(OptionsKey.Tunings, out string tuningText))
							{
								var tunings = new Dictionary<string, float>(StringComparer.Ordinal);
								foreach (string entry in tuningText.Split(';'))
								{
									int equals = entry.IndexOf('=');
									if (equals < 1)
									{
										continue;
									}
									float value;
									if (float.TryParse(entry.Substring(equals + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
									{
										tunings[entry.Substring(0, equals)] = value;
									}
								}
								Interface.CurrentOptions.PostProcessingTunings = tunings;
							}
							break;
					}
				}
			}
		}

		/// <summary>Copies the live post-processing chain into this options instance before saving.</summary>
		internal void SyncPostProcessingFromCompositor()
		{
			try
			{
				Compositor compositor = Program.Renderer?.Compositor;
				if (compositor == null || !compositor.Available)
				{
					return;
				}
				PostProcessingEnabled = compositor.Enabled;
				PostProcessingHdr = compositor.ColorMode == CompositorColorMode.HdrInternal;
				var order = new List<string>();
				var enabled = new List<string>();
				var tunings = new Dictionary<string, float>(StringComparer.Ordinal);
				foreach (PostProcessPass pass in compositor.Passes)
				{
					order.Add(pass.Name);
					if (pass.Enabled)
					{
						enabled.Add(pass.Name);
					}
					IList<PostProcessTuning> passTunings = pass.Tunings;
					if (passTunings == null)
					{
						continue;
					}
					foreach (PostProcessTuning tuning in passTunings)
					{
						float value = tuning.Get();
						if (!float.IsNaN(value) && !float.IsInfinity(value))
						{
							tunings[pass.Name + "." + tuning.Name] = value;
						}
					}
				}
				PostProcessingPassOrder = order.ToArray();
				PostProcessingEnabledPasses = enabled.ToArray();
				PostProcessingTunings = tunings;
			}
			catch
			{
				// Never let a shutdown-time options write fail because of the renderer.
			}
		}

		/// <summary>Applies the saved chain after the compositor has registered its passes.</summary>
		internal void ApplyPostProcessingToCompositor()
		{
			try
			{
				Compositor compositor = Program.Renderer?.Compositor;
				if (compositor == null || !compositor.Available)
				{
					return;
				}
				if (PostProcessingPassOrder != null && PostProcessingPassOrder.Length > 0)
				{
					var byName = new Dictionary<string, PostProcessPass>(StringComparer.OrdinalIgnoreCase);
					foreach (PostProcessPass pass in compositor.Passes)
					{
						byName[pass.Name] = pass;
					}
					var ordered = new List<PostProcessPass>();
					foreach (string name in PostProcessingPassOrder)
					{
						if (!string.IsNullOrEmpty(name) && byName.TryGetValue(name, out PostProcessPass pass) && !ordered.Contains(pass))
						{
							ordered.Add(pass);
						}
					}
					// Passes added by a newer build but absent from the cfg go to the end.
					foreach (PostProcessPass pass in compositor.Passes)
					{
						if (!ordered.Contains(pass))
						{
							ordered.Add(pass);
						}
					}
					compositor.Passes.Clear();
					for (int i = 0; i < ordered.Count; i++)
					{
						compositor.Passes.Add(ordered[i]);
					}
				}
				bool hasEnabledPassList = PostProcessingEnabledPasses != null;
				if (PostProcessingTunings != null)
				{
					foreach (PostProcessPass pass in compositor.Passes)
					{
						IList<PostProcessTuning> passTunings = pass.Tunings;
						if (passTunings == null)
						{
							continue;
						}
						foreach (PostProcessTuning tuning in passTunings)
						{
							float value;
							if (!PostProcessingTunings.TryGetValue(pass.Name + "." + tuning.Name, out value))
							{
								continue;
							}
							if (float.IsNaN(value) || float.IsInfinity(value))
							{
								continue;
							}
							tuning.Set(Math.Min(tuning.Max, Math.Max(tuning.Min, value)));
						}
					}
				}
				// Apply the saved pass list last: AO's "Method" tuning writes AoMode, so
				// applying tunings afterwards used to switch a saved-off AO pass back on.
				if (hasEnabledPassList)
				{
					var enabled = new HashSet<string>(PostProcessingEnabledPasses, StringComparer.OrdinalIgnoreCase);
					foreach (PostProcessPass pass in compositor.Passes)
					{
						pass.Enabled = enabled.Contains(pass.Name);
					}
				}
				compositor.ColorMode = PostProcessingHdr && compositor.HdrSupported
					? CompositorColorMode.HdrInternal
					: CompositorColorMode.Sdr;
				// Only configs predating the pass list need aomode to decide AO state.
				if (!hasEnabledPassList && AoMode != OpenBveApi.Graphics.AmbientOcclusionMode.Off)
				{
					for (int i = 0; i < compositor.Passes.Count; i++)
					{
						if (compositor.Passes[i].Name == "AmbientOcclusion")
						{
							compositor.Passes[i].Enabled = true;
						}
					}
					compositor.Enabled = true;
				}
				else if (PostProcessingEnabledSpecified)
				{
					compositor.Enabled = PostProcessingEnabled;
				}
			}
			catch
			{
				// Keep the registered defaults if a stored chain is malformed.
			}
		}
	}
}
