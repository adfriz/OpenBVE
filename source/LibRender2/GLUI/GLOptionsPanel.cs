using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Composed options page prefab: title + language selector, four
	/// scrollable sub-pages (display/window, quality/shadows, input
	/// devices/packages, camera/parsers/simulation) and prev/next footer.
	/// The host seeds every control from the current options, sets texts
	/// and wires events/write-through handlers. Page contents lay out in
	/// two columns (capped like the legacy resize logic) relative to the
	/// scroll container's offset location.
	/// </summary>
	public class GLOptionsPanel : GLContainer
	{
		public const int PageCount = 4;
		private const float RowH = 26f;
		private const float CheckH = 24f;
		private const float SectionTitleH = 26f;
		private const float SectionPad = 8f;
		private const float ColGap = 12f;

		public readonly GLLabel Title;
		public readonly GLDropdown LanguageDropdown;
		public readonly GLTextureRect LanguageFlag;
		public readonly GLButton PreviousButton;
		public readonly GLButton NextButton;
		public readonly GLScrollContainer[] PageScrolls = new GLScrollContainer[PageCount];
		public readonly GLContainer[] PageContents = new GLContainer[PageCount];
		public int CurrentPage { get; private set; }

		// Page 1 left
		public readonly GLPanel DisplayModeSection;
		public readonly GLLabel DisplayModeTitle;
		public readonly GLRadioButton WindowRadio;
		public readonly GLRadioButton FullscreenRadio;
		public readonly GLLabel VSyncLabel;
		public readonly GLDropdown VSyncDropdown;
		public readonly GLLabel FPSLimitLabel;
		public readonly GLDropdown FPSLimitDropdown;
		public readonly GLLabel HUDScaleLabel;
		public readonly GLSlider HUDSlider;
		public readonly GLLabel HUDSmallLabel;
		public readonly GLLabel HUDNormalLabel;
		public readonly GLLabel HUDLargeLabel;
		public readonly GLLabel FontLabel;
		public readonly GLDropdown FontDropdown;
		public readonly GLPanel WindowSection;
		public readonly GLLabel WindowTitle;
		public readonly GLLabel WindowWidthLabel;
		public readonly GLNumericUpDown WindowWidthNumber;
		public readonly GLLabel WindowHeightLabel;
		public readonly GLNumericUpDown WindowHeightNumber;
		public readonly GLPanel FullscreenSection;
		public readonly GLLabel FullscreenTitle;
		public readonly GLLabel FullscreenWidthLabel;
		public readonly GLNumericUpDown FullscreenWidthNumber;
		public readonly GLLabel FullscreenHeightLabel;
		public readonly GLNumericUpDown FullscreenHeightNumber;
		public readonly GLLabel FullscreenBitsLabel;
		public readonly GLDropdown FullscreenBitsDropdown;

		// Page 1 right
		public readonly GLPanel OtherSection;
		public readonly GLLabel OtherTitle;
		public readonly GLLabel TimeTableLabel;
		public readonly GLDropdown TimeTableDropdown;
		public readonly GLPanel RailDriverSection;
		public readonly GLLabel RailDriverTitle;
		public readonly GLLabel RailDriverUnitsLabel;
		public readonly GLDropdown RailDriverUnitsDropdown;
		public readonly GLLabel RailDriverCalibrationLabel;
		public readonly GLButton RailDriverCalibrationButton;
		public readonly GLPanel ControlsSection;
		public readonly GLLabel ControlsTitle;
		public readonly GLCheckBox JoysticksUsedCheck;
		public readonly GLCheckBox EBAxisCheck;
		public readonly GLLabel JoystickThresholdLabel;
		public readonly GLSlider JoystickThresholdSlider;
		public readonly GLPanel VerbositySection;
		public readonly GLLabel VerbosityTitle;
		public readonly GLCheckBox WarningMessagesCheck;
		public readonly GLCheckBox ErrorMessagesCheck;
		public readonly GLCheckBox AccessibilityCheck;
		public readonly GLPanel KioskSection;
		public readonly GLLabel KioskTitle;
		public readonly GLCheckBox EnableKioskCheck;
		public readonly GLLabel KioskTimeoutLabel;
		public readonly GLNumericUpDown KioskTimeoutNumber;
		public readonly GLPanel SoundSection;
		public readonly GLLabel SoundTitle;
		public readonly GLLabel SoundNumberLabel;
		public readonly GLNumericUpDown SoundNumberNumber;

		// Page 2 left
		public readonly GLPanel UpscalerSection;
		public readonly GLLabel UpscalerLabel;
		public readonly GLDropdown UpscalerDropdown;
		public readonly GLLabel UpscalerQualityLabel;
		public readonly GLDropdown UpscalerQualityDropdown;
		public readonly GLLabel UpscalerSharpnessLabel;
		public readonly GLSlider UpscalerSharpnessSlider;
		public readonly GLLabel UpscalerSharpnessValueLabel;
		public readonly GLCheckBox UpscalerDenoiseCheck;
		public readonly GLRichTextLabel UpscalerInfoLabel;
		public readonly GLPanel DistanceSection;
		public readonly GLLabel DistanceTitle;
		public readonly GLLabel ViewingDistanceLabel;
		public readonly GLNumericUpDown ViewingDistanceNumber;
		public readonly GLLabel DistanceUnitLabel;
		public readonly GLLabel NearClipSceneryLabel;
		public readonly GLNumericUpDown NearClipSceneryNumber;
		public readonly GLLabel NearClipCabLabel;
		public readonly GLNumericUpDown NearClipCabNumber;
		public readonly GLLabel NearClipBaseLabel;
		public readonly GLNumericUpDown NearClipBaseNumber;
		public readonly GLLabel MotionBlurLabel;
		public readonly GLDropdown MotionBlurDropdown;
		public readonly GLPanel InterpolationSection;
		public readonly GLLabel InterpolationTitle;
		public readonly GLLabel InterpolationLabel;
		public readonly GLDropdown InterpolationDropdown;
		public readonly GLLabel AnisotropicLabel;
		public readonly GLNumericUpDown AnisotropicNumber;
		public readonly GLLabel AntiAliasingLabel;
		public readonly GLNumericUpDown AntiAliasingNumber;
		public readonly GLLabel TransparencyLabel;
		public readonly GLLabel TransparencyPerformanceLabel;
		public readonly GLSlider TransparencySlider;
		public readonly GLLabel TransparencyQualityLabel;

		// Page 2 right
		public readonly GLPanel ShadowsSection;
		public readonly GLLabel ShadowsTitle;
		public readonly GLLabel ShadowResolutionLabel;
		public readonly GLDropdown ShadowResolutionDropdown;
		public readonly GLLabel ShadowDistanceLabel;
		public readonly GLDropdown ShadowDistanceDropdown;
		public readonly GLLabel ShadowCascadesLabel;
		public readonly GLDropdown ShadowCascadesDropdown;
		public readonly GLLabel ShadowStrengthLabel;
		public readonly GLSlider ShadowStrengthSlider;
		public readonly GLLabel ShadowStrengthValueLabel;
		public readonly GLLabel ShadowBiasLabel;
		public readonly GLNumericUpDown ShadowBiasNumber;
		public readonly GLLabel ShadowNormalBiasLabel;
		public readonly GLNumericUpDown ShadowNormalBiasNumber;
		public readonly GLCheckBox ShadowFilterCascadesCheck;
		public readonly GLCheckBox ShadowAutoCascadeCheck;
		public readonly GLCheckBox ShadowHighPrecisionCheck;
		public readonly GLCheckBox ShadowSmoothCheck;
		public readonly GLLabel ShadowSoftnessLabel;
		public readonly GLDropdown ShadowFilterRadiusDropdown;
		public readonly GLLabel ShadowLightAngleLabel;
		public readonly GLNumericUpDown ShadowLightAngleNumber;
		public readonly GLCheckBox RealisticSkyCheck;
		public readonly GLCheckBox SkyAmbientCheck;
		public readonly GLLabel ToneMapLabel;
		public readonly GLDropdown ToneMapDropdown;
		public readonly GLLabel ToneMapLookLabel;
		public readonly GLDropdown ToneMapLookDropdown;
		public readonly GLPanel AdvancedSection;
		public readonly GLLabel AdvancedTitle;
		public readonly GLCheckBox Panel2ExtendedCheck;
		public readonly GLLabel CursorLabel;
		public readonly GLDropdown CursorDropdown;
		public readonly GLTextureRect CursorPreview;
		public readonly GLCheckBox HacksCheck;
		public readonly GLCheckBox TransparencyFixCheck;
		public readonly GLCheckBox UnloadTexturesCheck;
		public readonly GLCheckBox LoadInAdvanceCheck;
		public readonly GLLabel TimeAccelerationLabel;
		public readonly GLNumericUpDown TimeAccelerationNumber;

		// Page 3
		public readonly GLPanel InputDeviceSection;
		public readonly GLLabel InputDeviceTitle;
		public readonly GLRichTextLabel InputDeviceWarningLabel;
		public readonly GLTableView InputTable;
		public readonly GLCheckBox InputDeviceEnableCheck;
		public readonly GLButton InputDeviceConfigButton;
		public readonly GLPanel PackageOptionsSection;
		public readonly GLLabel PackageOptionsTitle;
		public readonly GLLabel RouteDirectoryLabel;
		public readonly GLTextField RouteDirectoryField;
		public readonly GLButton RouteDirectoryButton;
		public readonly GLLabel TrainDirectoryLabel;
		public readonly GLTextField TrainDirectoryField;
		public readonly GLButton TrainDirectoryButton;
		public readonly GLLabel OtherDirectoryLabel;
		public readonly GLTextField OtherDirectoryField;
		public readonly GLButton OtherDirectoryButton;
		public readonly GLLabel MSTSDirectoryLabel;
		public readonly GLTextField MSTSDirectoryField;
		public readonly GLButton MSTSDirectoryButton;
		public readonly GLLabel CompressionLabel;
		public readonly GLDropdown CompressionDropdown;

		// Page 4
		public readonly GLPanel CameraSection;
		public readonly GLLabel CameraTitle;
		public readonly GLCheckBox CameraInteriorCheck;
		public readonly GLCheckBox CameraExteriorCheck;
		public readonly GLLabel CameraTransitionSpeedLabel;
		public readonly GLNumericUpDown CameraTransitionSpeedNumber;
		public readonly GLPanel ObjectParserSection;
		public readonly GLLabel ObjectParserTitle;
		public readonly GLLabel XParserLabel;
		public readonly GLDropdown XParserDropdown;
		public readonly GLLabel ObjParserLabel;
		public readonly GLDropdown ObjParserDropdown;
		public readonly GLPanel SimulationSection;
		public readonly GLLabel SimulationTitle;
		public readonly GLCheckBox TopplingCheck;
		public readonly GLCheckBox CollisionsCheck;
		public readonly GLCheckBox DerailmentsCheck;
		public readonly GLCheckBox BlackBoxCheck;
		public readonly GLCheckBox LoadingSwayCheck;

		private sealed class PageContent : GLContainer
		{
			internal GLOptionsPanel Owner;
			internal int PageIndex;

			public PageContent(BaseRenderer renderer, GLOptionsPanel owner, int pageIndex) : base(renderer)
			{
				Owner = owner;
				PageIndex = pageIndex;
				IsVisible = true;
			}

			public override void PerformLayout()
			{
				Size = new Vector2(Size.X, Owner.LayoutPage(PageIndex, (float)Location.X, (float)Location.Y, (float)Size.X));
				base.PerformLayout();
			}
		}

		public GLOptionsPanel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(800, 620);

			Title = GLUI.Label(renderer, string.Empty);
			Title.TextColor = GLTheme.Accent;
			Children.Add(Title);
			LanguageDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			Children.Add(LanguageDropdown);
			LanguageFlag = new GLTextureRect(renderer);
			Children.Add(LanguageFlag);

			for (int i = 0; i < PageCount; i++)
			{
				GLScrollContainer scroll = new GLScrollContainer(renderer) { Padding = 0f, Spacing = 0f };
				PageContent content = new PageContent(renderer, this, i);
				scroll.Children.Add(content);
				PageScrolls[i] = scroll;
				PageContents[i] = content;
				Children.Add(scroll);
			}

			PreviousButton = GLUI.Button(renderer, string.Empty, null);
			Children.Add(PreviousButton);
			NextButton = GLUI.Button(renderer, string.Empty, null);
			Children.Add(NextButton);

			// Page 1 left
			DisplayModeSection = Section(renderer, out DisplayModeTitle);
			PageContents[0].Children.Add(DisplayModeSection);
			WindowRadio = GLUI.RadioButton(renderer, string.Empty, "displaymode", false);
			FullscreenRadio = GLUI.RadioButton(renderer, string.Empty, "displaymode", false);
			VSyncLabel = Caption(renderer);
			VSyncDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			FPSLimitLabel = Caption(renderer);
			FPSLimitDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			HUDScaleLabel = Caption(renderer);
			HUDSlider = GLUI.Slider(renderer, 1, 0, 2, "0");
			HUDSmallLabel = Caption(renderer);
			HUDNormalLabel = Caption(renderer);
			HUDLargeLabel = Caption(renderer);
			FontLabel = Caption(renderer);
			FontDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AddAll(DisplayModeSection, WindowRadio, FullscreenRadio, VSyncLabel, VSyncDropdown, FPSLimitLabel, FPSLimitDropdown, HUDScaleLabel, HUDSlider, HUDSmallLabel, HUDNormalLabel, HUDLargeLabel, FontLabel, FontDropdown);

			WindowSection = Section(renderer, out WindowTitle);
			PageContents[0].Children.Add(WindowSection);
			WindowWidthLabel = Caption(renderer);
			WindowWidthNumber = GLUI.Number(renderer, 0, 16, 1048575, 1, "0", true);
			WindowHeightLabel = Caption(renderer);
			WindowHeightNumber = GLUI.Number(renderer, 0, 16, 1048575, 1, "0", true);
			AddAll(WindowSection, WindowWidthLabel, WindowWidthNumber, WindowHeightLabel, WindowHeightNumber);

			FullscreenSection = Section(renderer, out FullscreenTitle);
			PageContents[0].Children.Add(FullscreenSection);
			FullscreenWidthLabel = Caption(renderer);
			FullscreenWidthNumber = GLUI.Number(renderer, 0, 16, 1048575, 1, "0", true);
			FullscreenHeightLabel = Caption(renderer);
			FullscreenHeightNumber = GLUI.Number(renderer, 0, 16, 1048575, 1, "0", true);
			FullscreenBitsLabel = Caption(renderer);
			FullscreenBitsDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AddAll(FullscreenSection, FullscreenWidthLabel, FullscreenWidthNumber, FullscreenHeightLabel, FullscreenHeightNumber, FullscreenBitsLabel, FullscreenBitsDropdown);

			// Page 1 right
			OtherSection = Section(renderer, out OtherTitle);
			PageContents[0].Children.Add(OtherSection);
			TimeTableLabel = Caption(renderer);
			TimeTableDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AddAll(OtherSection, TimeTableLabel, TimeTableDropdown);

			RailDriverSection = Section(renderer, out RailDriverTitle);
			PageContents[0].Children.Add(RailDriverSection);
			RailDriverUnitsLabel = Caption(renderer);
			RailDriverUnitsDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			RailDriverCalibrationLabel = Caption(renderer);
			RailDriverCalibrationButton = GLUI.Button(renderer, string.Empty, null);
			AddAll(RailDriverSection, RailDriverUnitsLabel, RailDriverUnitsDropdown, RailDriverCalibrationLabel, RailDriverCalibrationButton);

			ControlsSection = Section(renderer, out ControlsTitle);
			PageContents[0].Children.Add(ControlsSection);
			JoysticksUsedCheck = GLUI.CheckBox(renderer, string.Empty, false);
			EBAxisCheck = GLUI.CheckBox(renderer, string.Empty, false);
			JoystickThresholdLabel = Caption(renderer);
			JoystickThresholdSlider = GLUI.Slider(renderer, 0, 0, 100, "0");
			AddAll(ControlsSection, JoysticksUsedCheck, EBAxisCheck, JoystickThresholdLabel, JoystickThresholdSlider);

			VerbositySection = Section(renderer, out VerbosityTitle);
			PageContents[0].Children.Add(VerbositySection);
			WarningMessagesCheck = GLUI.CheckBox(renderer, string.Empty, false);
			ErrorMessagesCheck = GLUI.CheckBox(renderer, string.Empty, false);
			AccessibilityCheck = GLUI.CheckBox(renderer, string.Empty, false);
			AddAll(VerbositySection, WarningMessagesCheck, ErrorMessagesCheck, AccessibilityCheck);

			KioskSection = Section(renderer, out KioskTitle);
			PageContents[0].Children.Add(KioskSection);
			EnableKioskCheck = GLUI.CheckBox(renderer, string.Empty, false);
			KioskTimeoutLabel = Caption(renderer);
			KioskTimeoutNumber = GLUI.Number(renderer, 0, 0, 10000, 1, "0.00");
			AddAll(KioskSection, EnableKioskCheck, KioskTimeoutLabel, KioskTimeoutNumber);

			SoundSection = Section(renderer, out SoundTitle);
			PageContents[0].Children.Add(SoundSection);
			SoundNumberLabel = Caption(renderer);
			SoundNumberNumber = GLUI.Number(renderer, 0, 8, 128, 1, "0", true);
			AddAll(SoundSection, SoundNumberLabel, SoundNumberNumber);

			// Page 2 left
			UpscalerSection = SectionNoTitle(renderer);
			PageContents[1].Children.Add(UpscalerSection);
			UpscalerLabel = Caption(renderer);
			UpscalerDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			UpscalerQualityLabel = Caption(renderer);
			UpscalerQualityDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			UpscalerSharpnessLabel = Caption(renderer);
			UpscalerSharpnessSlider = GLUI.Slider(renderer, 0, 0, 100, "0");
			UpscalerSharpnessValueLabel = ValueLabel(renderer);
			UpscalerDenoiseCheck = GLUI.CheckBox(renderer, string.Empty, false);
			UpscalerInfoLabel = new GLRichTextLabel(renderer) { BbCodeEnabled = false };
			AddAll(UpscalerSection, UpscalerLabel, UpscalerDropdown, UpscalerQualityLabel, UpscalerQualityDropdown, UpscalerSharpnessLabel, UpscalerSharpnessSlider, UpscalerSharpnessValueLabel, UpscalerDenoiseCheck, UpscalerInfoLabel);

			DistanceSection = Section(renderer, out DistanceTitle);
			PageContents[1].Children.Add(DistanceSection);
			ViewingDistanceLabel = Caption(renderer);
			ViewingDistanceNumber = GLUI.Number(renderer, 0, 100, 100000, 10, "0", true);
			DistanceUnitLabel = Caption(renderer);
			NearClipSceneryLabel = Caption(renderer);
			NearClipSceneryNumber = GLUI.Number(renderer, 0, 0.01f, 100, 0.01f, "0.000");
			NearClipCabLabel = Caption(renderer);
			NearClipCabNumber = GLUI.Number(renderer, 0, 0.01f, 1, 0.005f, "0.000");
			NearClipBaseLabel = Caption(renderer);
			NearClipBaseNumber = GLUI.Number(renderer, 0, 0.01f, 10, 0.01f, "0.000");
			MotionBlurLabel = Caption(renderer);
			MotionBlurDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AddAll(DistanceSection, ViewingDistanceLabel, ViewingDistanceNumber, DistanceUnitLabel, NearClipSceneryLabel, NearClipSceneryNumber, NearClipCabLabel, NearClipCabNumber, NearClipBaseLabel, NearClipBaseNumber, MotionBlurLabel, MotionBlurDropdown);

			InterpolationSection = Section(renderer, out InterpolationTitle);
			PageContents[1].Children.Add(InterpolationSection);
			InterpolationLabel = Caption(renderer);
			InterpolationDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AnisotropicLabel = Caption(renderer);
			AnisotropicNumber = GLUI.Number(renderer, 0, 0, 16, 1, "0", true);
			AntiAliasingLabel = Caption(renderer);
			AntiAliasingNumber = GLUI.Number(renderer, 0, 0, 16, 1, "0", true);
			TransparencyLabel = Caption(renderer);
			TransparencyPerformanceLabel = Caption(renderer);
			TransparencySlider = GLUI.Slider(renderer, 0, 0, 2, "0");
			TransparencyQualityLabel = Caption(renderer);
			AddAll(InterpolationSection, InterpolationLabel, InterpolationDropdown, AnisotropicLabel, AnisotropicNumber, AntiAliasingLabel, AntiAliasingNumber, TransparencyLabel, TransparencyPerformanceLabel, TransparencySlider, TransparencyQualityLabel);

			// Page 2 right
			ShadowsSection = Section(renderer, out ShadowsTitle);
			PageContents[1].Children.Add(ShadowsSection);
			ShadowResolutionLabel = Caption(renderer);
			ShadowResolutionDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			ShadowDistanceLabel = Caption(renderer);
			ShadowDistanceDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			ShadowCascadesLabel = Caption(renderer);
			ShadowCascadesDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			ShadowStrengthLabel = Caption(renderer);
			ShadowStrengthSlider = GLUI.Slider(renderer, 0, 0, 100, "0");
			ShadowStrengthValueLabel = ValueLabel(renderer);
			ShadowBiasLabel = Caption(renderer);
			ShadowBiasNumber = GLUI.Number(renderer, 0, 0, 1, 0.000001f, "0.000000");
			ShadowNormalBiasLabel = Caption(renderer);
			ShadowNormalBiasNumber = GLUI.Number(renderer, 0, 0, 10, 0.01f, "0.00");
			ShadowFilterCascadesCheck = GLUI.CheckBox(renderer, string.Empty, false);
			ShadowAutoCascadeCheck = GLUI.CheckBox(renderer, string.Empty, false);
			ShadowHighPrecisionCheck = GLUI.CheckBox(renderer, string.Empty, false);
			ShadowSmoothCheck = GLUI.CheckBox(renderer, string.Empty, false);
			ShadowSoftnessLabel = Caption(renderer);
			ShadowFilterRadiusDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			ShadowLightAngleLabel = Caption(renderer);
			ShadowLightAngleNumber = GLUI.Number(renderer, 0, 0, 10, 0.05f, "0.00");
			RealisticSkyCheck = GLUI.CheckBox(renderer, string.Empty, false);
			SkyAmbientCheck = GLUI.CheckBox(renderer, string.Empty, false);
			ToneMapLabel = Caption(renderer);
			ToneMapDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			ToneMapLookLabel = Caption(renderer);
			ToneMapLookDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AddAll(ShadowsSection, ShadowResolutionLabel, ShadowResolutionDropdown, ShadowDistanceLabel, ShadowDistanceDropdown, ShadowCascadesLabel, ShadowCascadesDropdown, ShadowStrengthLabel, ShadowStrengthSlider, ShadowStrengthValueLabel, ShadowBiasLabel, ShadowBiasNumber, ShadowNormalBiasLabel, ShadowNormalBiasNumber, ShadowFilterCascadesCheck, ShadowAutoCascadeCheck, ShadowHighPrecisionCheck, ShadowSmoothCheck, ShadowSoftnessLabel, ShadowFilterRadiusDropdown, ShadowLightAngleLabel, ShadowLightAngleNumber, RealisticSkyCheck, SkyAmbientCheck, ToneMapLabel, ToneMapDropdown, ToneMapLookLabel, ToneMapLookDropdown);

			AdvancedSection = Section(renderer, out AdvancedTitle);
			PageContents[1].Children.Add(AdvancedSection);
			Panel2ExtendedCheck = GLUI.CheckBox(renderer, string.Empty, false);
			CursorLabel = Caption(renderer);
			CursorDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			CursorPreview = new GLTextureRect(renderer);
			HacksCheck = GLUI.CheckBox(renderer, string.Empty, false);
			TransparencyFixCheck = GLUI.CheckBox(renderer, string.Empty, false);
			UnloadTexturesCheck = GLUI.CheckBox(renderer, string.Empty, false);
			LoadInAdvanceCheck = GLUI.CheckBox(renderer, string.Empty, false);
			TimeAccelerationLabel = Caption(renderer);
			TimeAccelerationNumber = GLUI.Number(renderer, 0, 0, 5, 1, "0", true);
			AddAll(AdvancedSection, Panel2ExtendedCheck, CursorLabel, CursorDropdown, CursorPreview, HacksCheck, TransparencyFixCheck, UnloadTexturesCheck, LoadInAdvanceCheck, TimeAccelerationLabel, TimeAccelerationNumber);

			// Page 3
			InputDeviceSection = Section(renderer, out InputDeviceTitle);
			PageContents[2].Children.Add(InputDeviceSection);
			InputDeviceWarningLabel = new GLRichTextLabel(renderer) { BbCodeEnabled = false };
			InputTable = GLUI.Table(renderer, 600, 150);
			InputDeviceEnableCheck = GLUI.CheckBox(renderer, string.Empty, false);
			InputDeviceConfigButton = GLUI.Button(renderer, string.Empty, null);
			AddAll(InputDeviceSection, InputDeviceWarningLabel, InputTable, InputDeviceEnableCheck, InputDeviceConfigButton);

			PackageOptionsSection = Section(renderer, out PackageOptionsTitle);
			PageContents[2].Children.Add(PackageOptionsSection);
			RouteDirectoryLabel = Caption(renderer);
			RouteDirectoryField = GLUI.TextField(renderer, string.Empty, 300);
			RouteDirectoryButton = GLUI.Button(renderer, string.Empty, null);
			TrainDirectoryLabel = Caption(renderer);
			TrainDirectoryField = GLUI.TextField(renderer, string.Empty, 300);
			TrainDirectoryButton = GLUI.Button(renderer, string.Empty, null);
			OtherDirectoryLabel = Caption(renderer);
			OtherDirectoryField = GLUI.TextField(renderer, string.Empty, 300);
			OtherDirectoryButton = GLUI.Button(renderer, string.Empty, null);
			MSTSDirectoryLabel = Caption(renderer);
			MSTSDirectoryField = GLUI.TextField(renderer, string.Empty, 300);
			MSTSDirectoryButton = GLUI.Button(renderer, string.Empty, null);
			CompressionLabel = Caption(renderer);
			CompressionDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AddAll(PackageOptionsSection, RouteDirectoryLabel, RouteDirectoryField, RouteDirectoryButton, TrainDirectoryLabel, TrainDirectoryField, TrainDirectoryButton, OtherDirectoryLabel, OtherDirectoryField, OtherDirectoryButton, MSTSDirectoryLabel, MSTSDirectoryField, MSTSDirectoryButton, CompressionLabel, CompressionDropdown);

			// Page 4
			CameraSection = Section(renderer, out CameraTitle);
			PageContents[3].Children.Add(CameraSection);
			CameraInteriorCheck = GLUI.CheckBox(renderer, string.Empty, false);
			CameraExteriorCheck = GLUI.CheckBox(renderer, string.Empty, false);
			CameraTransitionSpeedLabel = Caption(renderer);
			CameraTransitionSpeedNumber = GLUI.Number(renderer, 0, 0.1f, 5.0f, 0.1f, "0.0");
			AddAll(CameraSection, CameraInteriorCheck, CameraExteriorCheck, CameraTransitionSpeedLabel, CameraTransitionSpeedNumber);

			ObjectParserSection = Section(renderer, out ObjectParserTitle);
			PageContents[3].Children.Add(ObjectParserSection);
			XParserLabel = Caption(renderer);
			XParserDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			ObjParserLabel = Caption(renderer);
			ObjParserDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AddAll(ObjectParserSection, XParserLabel, XParserDropdown, ObjParserLabel, ObjParserDropdown);

			SimulationSection = Section(renderer, out SimulationTitle);
			PageContents[3].Children.Add(SimulationSection);
			TopplingCheck = GLUI.CheckBox(renderer, string.Empty, false);
			CollisionsCheck = GLUI.CheckBox(renderer, string.Empty, false);
			DerailmentsCheck = GLUI.CheckBox(renderer, string.Empty, false);
			BlackBoxCheck = GLUI.CheckBox(renderer, string.Empty, false);
			LoadingSwayCheck = GLUI.CheckBox(renderer, string.Empty, false);
			AddAll(SimulationSection, TopplingCheck, CollisionsCheck, DerailmentsCheck, BlackBoxCheck, LoadingSwayCheck);

			// Seed content heights (width-independent) so first scroll layout is correct.
			for (int i = 0; i < PageCount; i++)
			{
				PageContents[i].Size = new Vector2(800, LayoutPage(i, 0, 0, 800));
			}
			SetPage(0);
		}

		private static void AddAll(GLContainer parent, params GLControl[] controls)
		{
			for (int i = 0; i < controls.Length; i++)
			{
				parent.Children.Add(controls[i]);
			}
		}

		private static GLPanel Section(BaseRenderer renderer, out GLLabel title)
		{
			GLPanel panel = new GLPanel(renderer) { BorderThickness = 1f };
			title = GLUI.Label(renderer, string.Empty);
			title.TextColor = GLTheme.Accent;
			panel.Children.Add(title);
			return panel;
		}

		private static GLPanel SectionNoTitle(BaseRenderer renderer)
		{
			return new GLPanel(renderer) { BorderThickness = 1f };
		}

		private static GLLabel Caption(BaseRenderer renderer)
		{
			GLLabel label = GLUI.Label(renderer, string.Empty);
			label.TextColor = GLTheme.DimmedText;
			return label;
		}

		private static GLLabel ValueLabel(BaseRenderer renderer)
		{
			GLLabel label = GLUI.Label(renderer, string.Empty);
			label.TextColor = GLTheme.Text;
			return label;
		}

		public void SetPage(int pageIndex)
		{
			CurrentPage = Math.Max(0, Math.Min(PageCount - 1, pageIndex));
			for (int i = 0; i < PageCount; i++)
			{
				PageScrolls[i].IsVisible = i == CurrentPage;
			}
			PreviousButton.Enabled = CurrentPage > 0;
			NextButton.Enabled = CurrentPage < PageCount - 1;
		}

		public override void PerformLayout()
		{
			const float margin = 12f;
			float x = (float)Location.X + margin;
			float y = (float)Location.Y + margin;
			float w = (float)Size.X - 2f * margin;

			Title.Location = new Vector2(x, y);
			Title.Size = new Vector2(Math.Max(120f, w - 330f), 26f);
			LanguageDropdown.Location = new Vector2(x + w - 280f, y);
			LanguageDropdown.Size = new Vector2(200f, RowH);
			LanguageFlag.Location = new Vector2(x + w - 72f, y);
			LanguageFlag.Size = new Vector2(64f, RowH);
			y += 34f;

			float pageH = Math.Max(200f, (float)Size.Y - (y - (float)Location.Y) - 38f - margin);
			for (int i = 0; i < PageCount; i++)
			{
				PageScrolls[i].Location = new Vector2(x, y);
				PageScrolls[i].Size = new Vector2(w, pageH);
			}

			PreviousButton.Location = new Vector2(x, (float)Location.Y + (float)Size.Y - margin - 30f);
			PreviousButton.Size = new Vector2(140f, 30f);
			NextButton.Location = new Vector2(x + w - 140f, (float)Location.Y + (float)Size.Y - margin - 30f);
			NextButton.Size = new Vector2(140f, 30f);

			base.PerformLayout();
		}

		// ===== per-page layout (origin = page content location, width = content width) =====

		private float LayoutPage(int page, float ox, float oy, float width)
		{
			switch (page)
			{
				case 0: return LayoutPage1(ox, oy, width);
				case 1: return LayoutPage2(ox, oy, width);
				case 2: return LayoutPage3(ox, oy, width);
				default: return LayoutPage4(ox, oy, width);
			}
		}

		private static float ColWidth(float width)
		{
			return Math.Min((width - ColGap) / 2f, 420f);
		}

		private static float StartSection(GLPanel section, GLLabel title, float x, float y, float w)
		{
			section.Location = new Vector2(x, y);
			section.Size = new Vector2(w, 10f);
			if (title != null)
			{
				title.Location = new Vector2(x + 8f, y + 4f);
				title.Size = new Vector2(w - 16f, 20f);
				return y + SectionTitleH;
			}
			return y + 6f;
		}

		private float EndSection(GLPanel section, float y)
		{
			float h = y - (float)section.Location.Y + SectionPad;
			section.Size = new Vector2(section.Size.X, h);
			return y + SectionPad + 8f;
		}

		private static float LabelRow(float x, float y, float w, GLLabel label, GLControl control, float labelW = 170f, float controlW = -1f)
		{
			label.Location = new Vector2(x + 8f, y + 3f);
			label.Size = new Vector2(labelW, 20f);
			float cw = controlW > 0 ? controlW : w - labelW - 24f;
			control.Location = new Vector2(x + 8f + labelW + 6f, y);
			control.Size = new Vector2(Math.Max(60f, cw), RowH);
			return y + RowH;
		}

		private static float CheckRow(float x, float y, GLCheckBox check)
		{
			check.AutoSize();
			check.Location = new Vector2(x + 8f, y);
			check.Size = new Vector2(Math.Max(check.Size.X, 40f), CheckH);
			if (check.Size.Y <= 0) check.Size = new Vector2(check.Size.X, CheckH);
			return y + CheckH + 2f;
		}

		private static float SliderRow(float x, float y, float w, GLLabel label, GLSlider slider, GLLabel valueLabel, float labelW = 170f)
		{
			label.Location = new Vector2(x + 8f, y + 3f);
			label.Size = new Vector2(labelW, 20f);
			float sx = x + 8f + labelW + 6f;
			float sw = w - labelW - 24f - (valueLabel != null ? 66f : 0f);
			slider.Location = new Vector2(sx, y + 2f);
			slider.Size = new Vector2(Math.Max(80f, sw), 22f);
			if (valueLabel != null)
			{
				valueLabel.Location = new Vector2(sx + Math.Max(80f, sw) + 8f, y + 3f);
				valueLabel.Size = new Vector2(58f, 20f);
			}
			return y + RowH;
		}

		private float LayoutPage1(float ox, float oy, float width)
		{
			float colW = ColWidth(width);
			float leftY = oy;
			float rightY = oy;

			// Display mode (left)
			float y = StartSection(DisplayModeSection, DisplayModeTitle, ox, leftY, colW);
			WindowRadio.Location = new Vector2(ox + 8f, y);
			WindowRadio.Size = new Vector2(colW / 2f - 12f, RowH);
			FullscreenRadio.Location = new Vector2(ox + colW / 2f + 4f, y);
			FullscreenRadio.Size = new Vector2(colW / 2f - 12f, RowH);
			y += RowH + 2f;
			y = LabelRow(ox, y, colW, VSyncLabel, VSyncDropdown);
			y = LabelRow(ox, y, colW, FPSLimitLabel, FPSLimitDropdown);
			HUDScaleLabel.Location = new Vector2(ox + 8f, y + 3f);
			HUDScaleLabel.Size = new Vector2(170f, 20f);
			y += RowH;
			HUDSmallLabel.Location = new Vector2(ox + 8f, y);
			HUDSmallLabel.Size = new Vector2(60f, 18f);
			HUDNormalLabel.Location = new Vector2(ox + (colW - 70f) / 2f, y);
			HUDNormalLabel.Size = new Vector2(70f, 18f);
			HUDLargeLabel.Location = new Vector2(ox + colW - 68f, y);
			HUDLargeLabel.Size = new Vector2(60f, 18f);
			y += 20f;
			HUDSlider.Location = new Vector2(ox + 8f, y + 2f);
			HUDSlider.Size = new Vector2(colW - 16f, 22f);
			y += RowH;
			y = LabelRow(ox, y, colW, FontLabel, FontDropdown);
			leftY = EndSection(DisplayModeSection, y);

			// Window (left)
			y = StartSection(WindowSection, WindowTitle, ox, leftY, colW);
			y = LabelRow(ox, y, colW, WindowWidthLabel, WindowWidthNumber, 170f, 110f);
			y = LabelRow(ox, y, colW, WindowHeightLabel, WindowHeightNumber, 170f, 110f);
			leftY = EndSection(WindowSection, y);

			// Fullscreen (left)
			y = StartSection(FullscreenSection, FullscreenTitle, ox, leftY, colW);
			y = LabelRow(ox, y, colW, FullscreenWidthLabel, FullscreenWidthNumber, 170f, 110f);
			y = LabelRow(ox, y, colW, FullscreenHeightLabel, FullscreenHeightNumber, 170f, 110f);
			y = LabelRow(ox, y, colW, FullscreenBitsLabel, FullscreenBitsDropdown, 170f, 110f);
			leftY = EndSection(FullscreenSection, y);

			float rx = ox + colW + ColGap;
			// Other (right)
			y = StartSection(OtherSection, OtherTitle, rx, rightY, colW);
			y = LabelRow(rx, y, colW, TimeTableLabel, TimeTableDropdown);
			rightY = EndSection(OtherSection, y);

			// RailDriver (right)
			y = StartSection(RailDriverSection, RailDriverTitle, rx, rightY, colW);
			y = LabelRow(rx, y, colW, RailDriverUnitsLabel, RailDriverUnitsDropdown);
			y = LabelRow(rx, y, colW, RailDriverCalibrationLabel, RailDriverCalibrationButton, 190f, 120f);
			rightY = EndSection(RailDriverSection, y);

			// Controls (right)
			y = StartSection(ControlsSection, ControlsTitle, rx, rightY, colW);
			y = CheckRow(rx, y, JoysticksUsedCheck);
			y = CheckRow(rx, y, EBAxisCheck);
			y = SliderRow(rx, y, colW, JoystickThresholdLabel, JoystickThresholdSlider, null);
			rightY = EndSection(ControlsSection, y);

			// Verbosity (right)
			y = StartSection(VerbositySection, VerbosityTitle, rx, rightY, colW);
			y = CheckRow(rx, y, WarningMessagesCheck);
			y = CheckRow(rx, y, ErrorMessagesCheck);
			y = CheckRow(rx, y, AccessibilityCheck);
			rightY = EndSection(VerbositySection, y);

			// Kiosk (right)
			y = StartSection(KioskSection, KioskTitle, rx, rightY, colW);
			y = CheckRow(rx, y, EnableKioskCheck);
			y = LabelRow(rx, y, colW, KioskTimeoutLabel, KioskTimeoutNumber, 170f, 110f);
			rightY = EndSection(KioskSection, y);

			// Sound (right)
			y = StartSection(SoundSection, SoundTitle, rx, rightY, colW);
			y = LabelRow(rx, y, colW, SoundNumberLabel, SoundNumberNumber, 170f, 110f);
			rightY = EndSection(SoundSection, y);

			return Math.Max(leftY, rightY) - oy + 8f;
		}

		private float LayoutPage2(float ox, float oy, float width)
		{
			float colW = ColWidth(width);
			float leftY = oy;
			float rightY = oy;

			// Upscaler (left, no section title)
			float y = StartSection(UpscalerSection, null, ox, leftY, colW);
			y = LabelRow(ox, y, colW, UpscalerLabel, UpscalerDropdown);
			y = LabelRow(ox, y, colW, UpscalerQualityLabel, UpscalerQualityDropdown);
			y = SliderRow(ox, y, colW, UpscalerSharpnessLabel, UpscalerSharpnessSlider, UpscalerSharpnessValueLabel);
			y = CheckRow(ox, y, UpscalerDenoiseCheck);
			UpscalerInfoLabel.Location = new Vector2(ox + 8f, y + 2f);
			UpscalerInfoLabel.Size = new Vector2(colW - 16f, 52f);
			y += 58f;
			leftY = EndSection(UpscalerSection, y);

			// Distance (left)
			y = StartSection(DistanceSection, DistanceTitle, ox, leftY, colW);
			ViewingDistanceLabel.Location = new Vector2(ox + 8f, y + 3f);
			ViewingDistanceLabel.Size = new Vector2(150f, 20f);
			ViewingDistanceNumber.Location = new Vector2(ox + 164f, y);
			ViewingDistanceNumber.Size = new Vector2(110f, RowH);
			DistanceUnitLabel.Location = new Vector2(ox + 282f, y + 3f);
			DistanceUnitLabel.Size = new Vector2(80f, 20f);
			y += RowH;
			y = LabelRow(ox, y, colW, NearClipSceneryLabel, NearClipSceneryNumber, 170f, 110f);
			y = LabelRow(ox, y, colW, NearClipCabLabel, NearClipCabNumber, 170f, 110f);
			y = LabelRow(ox, y, colW, NearClipBaseLabel, NearClipBaseNumber, 170f, 110f);
			y = LabelRow(ox, y, colW, MotionBlurLabel, MotionBlurDropdown);
			leftY = EndSection(DistanceSection, y);

			// Interpolation (left)
			y = StartSection(InterpolationSection, InterpolationTitle, ox, leftY, colW);
			y = LabelRow(ox, y, colW, InterpolationLabel, InterpolationDropdown);
			y = LabelRow(ox, y, colW, AnisotropicLabel, AnisotropicNumber, 170f, 110f);
			y = LabelRow(ox, y, colW, AntiAliasingLabel, AntiAliasingNumber, 170f, 110f);
			TransparencyLabel.Location = new Vector2(ox + 8f, y + 3f);
			TransparencyLabel.Size = new Vector2(170f, 20f);
			y += RowH;
			TransparencyPerformanceLabel.Location = new Vector2(ox + 8f, y);
			TransparencyPerformanceLabel.Size = new Vector2(120f, 18f);
			TransparencyQualityLabel.Location = new Vector2(ox + colW - 128f, y);
			TransparencyQualityLabel.Size = new Vector2(120f, 18f);
			y += 20f;
			TransparencySlider.Location = new Vector2(ox + 8f, y + 2f);
			TransparencySlider.Size = new Vector2(colW - 16f, 22f);
			y += RowH;
			leftY = EndSection(InterpolationSection, y);

			float rx = ox + colW + ColGap;
			// Shadows (right)
			y = StartSection(ShadowsSection, ShadowsTitle, rx, rightY, colW);
			y = LabelRow(rx, y, colW, ShadowResolutionLabel, ShadowResolutionDropdown);
			y = LabelRow(rx, y, colW, ShadowDistanceLabel, ShadowDistanceDropdown);
			y = LabelRow(rx, y, colW, ShadowCascadesLabel, ShadowCascadesDropdown);
			y = SliderRow(rx, y, colW, ShadowStrengthLabel, ShadowStrengthSlider, ShadowStrengthValueLabel);
			y = LabelRow(rx, y, colW, ShadowBiasLabel, ShadowBiasNumber, 170f, 130f);
			y = LabelRow(rx, y, colW, ShadowNormalBiasLabel, ShadowNormalBiasNumber, 170f, 130f);
			y = CheckRow(rx, y, ShadowFilterCascadesCheck);
			y = CheckRow(rx, y, ShadowAutoCascadeCheck);
			y = CheckRow(rx, y, ShadowHighPrecisionCheck);
			y = CheckRow(rx, y, ShadowSmoothCheck);
			y = LabelRow(rx, y, colW, ShadowSoftnessLabel, ShadowFilterRadiusDropdown, 170f, 110f);
			y = LabelRow(rx, y, colW, ShadowLightAngleLabel, ShadowLightAngleNumber, 170f, 110f);
			y = CheckRow(rx, y, RealisticSkyCheck);
			y = CheckRow(rx, y, SkyAmbientCheck);
			y = LabelRow(rx, y, colW, ToneMapLabel, ToneMapDropdown);
			y = LabelRow(rx, y, colW, ToneMapLookLabel, ToneMapLookDropdown);
			rightY = EndSection(ShadowsSection, y);

			// Advanced (right)
			y = StartSection(AdvancedSection, AdvancedTitle, rx, rightY, colW);
			y = CheckRow(rx, y, Panel2ExtendedCheck);
			CursorLabel.Location = new Vector2(rx + 8f, y + 3f);
			CursorLabel.Size = new Vector2(90f, 20f);
			CursorDropdown.Location = new Vector2(rx + 104f, y);
			CursorDropdown.Size = new Vector2(colW - 104f - 44f, RowH);
			CursorPreview.Location = new Vector2(rx + colW - 40f, y);
			CursorPreview.Size = new Vector2(32f, RowH);
			y += RowH;
			y = CheckRow(rx, y, HacksCheck);
			y = CheckRow(rx, y, TransparencyFixCheck);
			y = CheckRow(rx, y, UnloadTexturesCheck);
			y = CheckRow(rx, y, LoadInAdvanceCheck);
			y = LabelRow(rx, y, colW, TimeAccelerationLabel, TimeAccelerationNumber, 170f, 90f);
			rightY = EndSection(AdvancedSection, y);

			return Math.Max(leftY, rightY) - oy + 8f;
		}

		private float LayoutPage3(float ox, float oy, float width)
		{
			float y = StartSection(InputDeviceSection, InputDeviceTitle, ox, oy, width);
			InputDeviceWarningLabel.Location = new Vector2(ox + 8f, y + 2f);
			InputDeviceWarningLabel.Size = new Vector2(width - 16f, 36f);
			y += 42f;
			InputTable.Location = new Vector2(ox + 8f, y);
			InputTable.Size = new Vector2(width - 16f, 150f);
			y += 158f;
			InputDeviceEnableCheck.AutoSize();
			InputDeviceEnableCheck.Location = new Vector2(ox + 8f, y);
			InputDeviceConfigButton.Location = new Vector2(ox + width - 158f, y - 2f);
			InputDeviceConfigButton.Size = new Vector2(150f, 28f);
			y += 34f;
			float nextY = EndSection(InputDeviceSection, y);

			y = StartSection(PackageOptionsSection, PackageOptionsTitle, ox, nextY, width);
			y = DirectoryRow(ox, y, width, RouteDirectoryLabel, RouteDirectoryField, RouteDirectoryButton);
			y = DirectoryRow(ox, y, width, TrainDirectoryLabel, TrainDirectoryField, TrainDirectoryButton);
			y = DirectoryRow(ox, y, width, OtherDirectoryLabel, OtherDirectoryField, OtherDirectoryButton);
			y = DirectoryRow(ox, y, width, MSTSDirectoryLabel, MSTSDirectoryField, MSTSDirectoryButton);
			y = LabelRow(ox, y, width, CompressionLabel, CompressionDropdown, 190f, 200f);
			nextY = EndSection(PackageOptionsSection, y);
			return nextY - oy + 8f;
		}

		private static float DirectoryRow(float x, float y, float w, GLLabel label, GLTextField field, GLButton button)
		{
			label.Location = new Vector2(x + 8f, y + 3f);
			label.Size = new Vector2(170f, 20f);
			button.Location = new Vector2(x + w - 118f, y);
			button.Size = new Vector2(110f, 28f);
			field.Location = new Vector2(x + 184f, y);
			field.Size = new Vector2(Math.Max(120f, w - 184f - 126f), RowH);
			button.TruncateText = true;
			return y + 30f;
		}

		private float LayoutPage4(float ox, float oy, float width)
		{
			float colW = ColWidth(width);
			float leftY = oy;
			float rightY = oy;

			float y = StartSection(CameraSection, CameraTitle, ox, leftY, colW);
			y = CheckRow(ox, y, CameraInteriorCheck);
			y = CheckRow(ox, y, CameraExteriorCheck);
			y = LabelRow(ox, y, colW, CameraTransitionSpeedLabel, CameraTransitionSpeedNumber, 190f, 110f);
			leftY = EndSection(CameraSection, y);

			y = StartSection(SimulationSection, SimulationTitle, ox, leftY, colW);
			y = CheckRow(ox, y, TopplingCheck);
			y = CheckRow(ox, y, CollisionsCheck);
			y = CheckRow(ox, y, DerailmentsCheck);
			y = CheckRow(ox, y, BlackBoxCheck);
			y = CheckRow(ox, y, LoadingSwayCheck);
			leftY = EndSection(SimulationSection, y);

			float rx = ox + colW + ColGap;
			y = StartSection(ObjectParserSection, ObjectParserTitle, rx, rightY, colW);
			y = LabelRow(rx, y, colW, XParserLabel, XParserDropdown);
			y = LabelRow(rx, y, colW, ObjParserLabel, ObjParserDropdown);
			rightY = EndSection(ObjectParserSection, y);

			return Math.Max(leftY, rightY) - oy + 8f;
		}
	}
}
