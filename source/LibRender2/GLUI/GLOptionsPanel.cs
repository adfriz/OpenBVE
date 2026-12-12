using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Composed options page prefab: title + language selector, a top
	/// category tab bar (Display/Graphics/Input/Simulation/Packages) and one scrollable
	/// page per category with its sections grouped under it.
	/// The host seeds every control from the current options, sets texts
	/// and wires events/write-through handlers. Page contents are single
	/// centred VBox columns (capped at MaxContentW) inside scroll containers;
	/// all rects come from the containers.
	/// </summary>
	public class GLOptionsPanel : GLContainer
	{
		public const int PageCount = 5;
		private const float RowH = 26f;
		/// <summary>Segmented tab bar height; matches the category pill track (36) so tabs are 28 high.</summary>
		private const float SegH = 36f;
		/// <summary>Widest page content width; wider viewports centre the content with side margins.</summary>
		private const float MaxContentW = 1150f;
		private const float CheckH = 24f;
		private const float SectionTitleH = 26f;
		private const float SectionPad = 8f;

		public readonly GLLabel Title;
		public readonly GLPanel LanguageSection;
		public readonly GLLabel LanguageTitle;
		public readonly GLDropdown LanguageDropdown;
		public readonly GLTextureRect LanguageFlag;
		public readonly GLPanel TabBar;
		public readonly GLTabBar CategoryTabs;
		private Texture[] tabIcons;

		// Container layout state: per-page roots/columns and per-section inner boxes.
		private readonly GLContainer[] pageRoots = new GLContainer[PageCount];
		private readonly GLVBoxContainer[] pageLeftCols = new GLVBoxContainer[PageCount];
		private readonly GLVBoxContainer[] pageRightCols = new GLVBoxContainer[PageCount];
		private readonly float[] pageHeights = new float[PageCount];
		private readonly Dictionary<GLPanel, GLVBoxContainer> sectionBoxes = new Dictionary<GLPanel, GLVBoxContainer>();

		/// <summary>Category tab buttons created by <see cref="SetCategoryTabs"/>.</summary>
		public GLTabButton[] TabButtons => CategoryTabs.Tabs;
		public readonly GLScrollContainer[] PageScrolls = new GLScrollContainer[PageCount];
		public readonly GLContainer[] PageContents = new GLContainer[PageCount];
		public int CurrentPage { get; private set; }

		// Page 1 left
		public readonly GLPanel DisplayModeSection;
		public readonly GLLabel DisplayModeTitle;
		public readonly GLTabBar DisplayModeTabs;
		public readonly GLLabel VSyncLabel;
		public readonly GLTabBar VSyncTabs;
		public readonly GLLabel FPSLimitLabel;
		public readonly GLTabBar FPSTabs;
		public readonly GLLabel HUDScaleLabel;
		public readonly GLTabBar HUDTabs;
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
		public readonly GLTabBar UpscalerTabs;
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

		/// <summary>Section card whose inner box container is anchored full-rect (the plain container base layout stretches it to the card, no custom sort).</summary>
		private sealed class SectionPanel : GLPanel
		{
			internal GLVBoxContainer InnerBox;

			public SectionPanel(BaseRenderer renderer) : base(renderer)
			{
				// Same corner radius as the category pill track (18), not the theme panel radius (6).
				CornerRadius = 18f;
			}

			public override float DesiredHeight => InnerBox != null ? InnerBox.DesiredHeight : (float)Size.Y;
		}

		/// <summary>
		/// Scrollable page surface: a CenterContainer that centres the page column at
		/// up to MaxContentW wide and its measured natural height. Its sort only sets
		/// the column's custom minimum size from the available width (Godot idiom for
		/// capped centred content); CenterContainer assigns the column rect.
		/// </summary>
		private sealed class PageContent : GLCenterContainer
		{
			internal new GLOptionsPanel Owner;
			internal int PageIndex;

			public PageContent(BaseRenderer renderer, GLOptionsPanel owner, int pageIndex) : base(renderer)
			{
				Owner = owner;
				PageIndex = pageIndex;
				IsVisible = true;
			}

			public override void PerformLayout()
			{
				if (IsLayoutSuspended) return;
				float naturalH = Owner.pageHeights[PageIndex];
				CustomMinimumSize = new Vector2(0.0, naturalH);
				if (Children.Count > 0)
				{
					GLControl root = Children[0];
					// Derive from the panel width (scroll insets 12+12 + scrollbar 8), not from our own Size: after a window restore our Size can still be clamped to the previous width by the scroll's stale minimum, which would crawl back only a few px per redraw.
					float available = Owner != null ? (float)Owner.Size.X - 32f : (float)Size.X;
					float w = System.Math.Min(System.Math.Max(0f, available), MaxContentW);
					root.CustomMinimumSize = new Vector2(w, naturalH);
					root.CustomMaximumSize = new Vector2(MaxContentW, -1.0);
				}
				base.PerformLayout();
			}
		}

		public GLOptionsPanel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(800, 620);

			Title = GLUI.Label(renderer, string.Empty);
			Title.TextColor = GLTheme.Accent;
			Title.IsVisible = false;
			Children.Add(Title);

			for (int i = 0; i < PageCount; i++)
			{
				GLScrollContainer scroll = new GLScrollContainer(renderer) { Padding = 0f, Spacing = 0f };
				PageContent content = new PageContent(renderer, this, i);
				scroll.Children.Add(content);
				PageScrolls[i] = scroll;
				PageContents[i] = content;
				scroll.SetAnchors(0f, 0f, 1f, 1f, 12f, 54f, -12f, -12f);
				Children.Add(scroll);
			}

			// Page roots: one vertical VBox column per tab; section cards stack
			// full-width in registration order (pageLeftCols references the
			// column itself, pageRightCols stays null).
			for (int i = 0; i < PageCount; i++)
			{
				GLVBoxContainer column = GLUI.Column(renderer, 12f);
				pageLeftCols[i] = column;
				pageRoots[i] = column;
				PageContents[i].AddChild(pageRoots[i]);
			}

			// Language selector is a normal settings section card (Display tab);
			// registered into the column after Fullscreen below so the stack
			// order stays display-related cards first.
			LanguageSection = Section(renderer, out LanguageTitle);
			LanguageDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			LanguageFlag = new GLTextureRect(renderer);
			{
				// Flag slot: aspect container clamped to 24..40px wide, 20px tall; the
				// texture ratio (from its minimum size) drives the fit inside the slot.
				GLAspectRatioContainer flagSlot = new GLAspectRatioContainer(renderer) { Mode = GLAspectMode.Fill };
				flagSlot.CustomMinimumSize = new Vector2(24.0, 20.0);
				flagSlot.CustomMaximumSize = new Vector2(40.0, 20.0);
				flagSlot.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
				flagSlot.AddChild(LanguageFlag);
				GLHBoxContainer languageRow = MakeRow(RowH, LanguageDropdown, flagSlot);
				LanguageDropdown.Size = new Vector2(200f, RowH);
				GLUI.ExpandHorizontal(LanguageDropdown);
				LanguageDropdown.MinSize = new Vector2(120f, RowH);
				LanguageDropdown.SizeFlagVertical = GLSizeFlag.Fill;
				AddRow(LanguageSection, languageRow, RowH);
				FinishSection(LanguageSection);
			}

			GLHBoxContainer tabRow = GLUI.Row(renderer, 0f);
			tabRow.SetAnchors(0f, 0f, 1f, 0f, 0f, 12f, 0f, 48f);
			Children.Add(tabRow);
			GLSpacer tabSpacerL = GLUI.Spacer(renderer, 1f, 1f);
			GLUI.ExpandHorizontal(tabSpacerL);
			tabRow.Children.Add(tabSpacerL);
			TabBar = new GLPanel(renderer) { BorderThickness = 0f, CornerRadius = 18f };
			TabBar.BackgroundColor = new Color128(0.13f, 0.14f, 0.16f, 1f);
			TabBar.SizeFlagVertical = GLSizeFlag.Fill;
			tabRow.Children.Add(TabBar);
			GLSpacer tabSpacerR = GLUI.Spacer(renderer, 1f, 1f);
			GLUI.ExpandHorizontal(tabSpacerR);
			tabRow.Children.Add(tabSpacerR);
			CategoryTabs = new GLTabBar(renderer) { ShowArrows = false, TabSizingMode = GLTabSizingMode.FitContent, TabBackgroundAlpha = 1f };
			TabBar.Children.Add(CategoryTabs);
			CategoryTabs.SetAnchors(0f, 0f, 1f, 1f, 8f, 4f, -8f, -4f);
			CategoryTabs.TabChanged += (s, e) => SetPage(CategoryTabs.SelectedTab);
			SetCategoryTabs(new[] {"Display", "Graphics", "Input", "Simulation", "Packages"});

			// Page 1 left
			DisplayModeSection = Section(renderer, out DisplayModeTitle);
			AddSectionLeft(0, DisplayModeSection);
			DisplayModeTabs = MakeSegmentedTabs(renderer, "Window mode", "Fullscreen mode");
			VSyncLabel = GLUI.Caption(renderer, string.Empty);
			VSyncTabs = MakeSegmentedTabs(renderer, "Off", "On");
			FPSLimitLabel = GLUI.Caption(renderer, string.Empty);
			FPSTabs = MakeSegmentedTabs(renderer, "Unlimited", "30", "60", "120", "240");
			HUDScaleLabel = GLUI.Caption(renderer, string.Empty);
			HUDTabs = MakeSegmentedTabs(renderer, "Small", "Normal", "Large");
			FontLabel = GLUI.Caption(renderer, string.Empty);
			FontDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			// All controls in this section share a 210px label column so the
			// segmented bars (and Font dropdown) start at the same x. The
			// display-mode bar's label is blank because the section title
			// above it already names it.
			GLLabel displayModeSpacer = GLUI.Caption(renderer, string.Empty);
			AddRow(DisplayModeSection, LabelRow(displayModeSpacer, DisplayModeTabs, 210f), SegH);
			AddRow(DisplayModeSection, LabelRow(VSyncLabel, VSyncTabs, 210f), SegH);
			AddRow(DisplayModeSection, LabelRow(FPSLimitLabel, FPSTabs, 210f), SegH);
			AddRow(DisplayModeSection, LabelRow(HUDScaleLabel, HUDTabs, 210f), SegH);
			AddRow(DisplayModeSection, LabelRow(FontLabel, FontDropdown, 210f), RowH);
			FinishSection(DisplayModeSection);

			WindowSection = Section(renderer, out WindowTitle);
			AddSectionLeft(0, WindowSection);
			WindowWidthLabel = GLUI.Caption(renderer, string.Empty);
			WindowWidthNumber = GLUI.Number(renderer, 0, 16, 1048575, 1, "0", true);
			WindowHeightLabel = GLUI.Caption(renderer, string.Empty);
			WindowHeightNumber = GLUI.Number(renderer, 0, 16, 1048575, 1, "0", true);
			AddRow(WindowSection, LabelRow(WindowWidthLabel, WindowWidthNumber, 210f, 110f), RowH);
			AddRow(WindowSection, LabelRow(WindowHeightLabel, WindowHeightNumber, 210f, 110f), RowH);
			FinishSection(WindowSection);

			FullscreenSection = Section(renderer, out FullscreenTitle);
			AddSectionLeft(0, FullscreenSection);
			FullscreenWidthLabel = GLUI.Caption(renderer, string.Empty);
			FullscreenWidthNumber = GLUI.Number(renderer, 0, 16, 1048575, 1, "0", true);
			FullscreenHeightLabel = GLUI.Caption(renderer, string.Empty);
			FullscreenHeightNumber = GLUI.Number(renderer, 0, 16, 1048575, 1, "0", true);
			FullscreenBitsLabel = GLUI.Caption(renderer, string.Empty);
			FullscreenBitsDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AddRow(FullscreenSection, LabelRow(FullscreenWidthLabel, FullscreenWidthNumber, 210f, 110f), RowH);
			AddRow(FullscreenSection, LabelRow(FullscreenHeightLabel, FullscreenHeightNumber, 210f, 110f), RowH);
			AddRow(FullscreenSection, LabelRow(FullscreenBitsLabel, FullscreenBitsDropdown, 210f, 110f), RowH);
			FinishSection(FullscreenSection);
			AddSectionRight(0, LanguageSection);

			// Page 1 right
			OtherSection = Section(renderer, out OtherTitle);
			AddSectionLeft(3, OtherSection);
			TimeTableLabel = GLUI.Caption(renderer, string.Empty);
			TimeTableDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AddRow(OtherSection, LabelRow(TimeTableLabel, TimeTableDropdown), RowH);
			FinishSection(OtherSection);

			RailDriverSection = Section(renderer, out RailDriverTitle);
			AddSectionLeft(2, RailDriverSection);
			RailDriverUnitsLabel = GLUI.Caption(renderer, string.Empty);
			RailDriverUnitsDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			RailDriverCalibrationLabel = GLUI.Caption(renderer, string.Empty);
			RailDriverCalibrationButton = GLUI.Button(renderer, string.Empty, null);
			AddRow(RailDriverSection, LabelRow(RailDriverUnitsLabel, RailDriverUnitsDropdown), RowH);
			AddRow(RailDriverSection, LabelRow(RailDriverCalibrationLabel, RailDriverCalibrationButton, 190f, 120f), RowH);
			FinishSection(RailDriverSection);

			ControlsSection = Section(renderer, out ControlsTitle);
			AddSectionRight(2, ControlsSection);
			JoysticksUsedCheck = GLUI.CheckBox(renderer, string.Empty, false);
			EBAxisCheck = GLUI.CheckBox(renderer, string.Empty, false);
			JoystickThresholdLabel = GLUI.Caption(renderer, string.Empty);
			JoystickThresholdSlider = GLUI.Slider(renderer, 0, 0, 100, "0");
			AddCheckRow(ControlsSection, JoysticksUsedCheck);
			AddCheckRow(ControlsSection, EBAxisCheck);
			AddRow(ControlsSection, SliderRow(JoystickThresholdLabel, JoystickThresholdSlider, null), RowH);
			FinishSection(ControlsSection);

			VerbositySection = Section(renderer, out VerbosityTitle);
			AddSectionRight(3, VerbositySection);
			WarningMessagesCheck = GLUI.CheckBox(renderer, string.Empty, false);
			ErrorMessagesCheck = GLUI.CheckBox(renderer, string.Empty, false);
			AccessibilityCheck = GLUI.CheckBox(renderer, string.Empty, false);
			AddCheckRow(VerbositySection, WarningMessagesCheck);
			AddCheckRow(VerbositySection, ErrorMessagesCheck);
			AddCheckRow(VerbositySection, AccessibilityCheck);
			FinishSection(VerbositySection);

			KioskSection = Section(renderer, out KioskTitle);
			AddSectionRight(3, KioskSection);
			EnableKioskCheck = GLUI.CheckBox(renderer, string.Empty, false);
			KioskTimeoutLabel = GLUI.Caption(renderer, string.Empty);
			KioskTimeoutNumber = GLUI.Number(renderer, 0, 0, 10000, 1, "0.00");
			AddCheckRow(KioskSection, EnableKioskCheck);
			AddRow(KioskSection, LabelRow(KioskTimeoutLabel, KioskTimeoutNumber, 170f, 110f), RowH);
			FinishSection(KioskSection);

			SoundSection = Section(renderer, out SoundTitle);
			AddSectionRight(3, SoundSection);
			SoundNumberLabel = GLUI.Caption(renderer, string.Empty);
			SoundNumberNumber = GLUI.Number(renderer, 0, 8, 128, 1, "0", true);
			AddRow(SoundSection, LabelRow(SoundNumberLabel, SoundNumberNumber, 170f, 110f), RowH);
			FinishSection(SoundSection);

			// Page 2 left
			UpscalerSection = SectionNoTitle(renderer);
			AddSectionRight(0, UpscalerSection);
			UpscalerLabel = GLUI.Caption(renderer, string.Empty);
			UpscalerTabs = MakeSegmentedTabs(renderer, "Off", "Qualcomm SGSR v1", "AMD FSR 1.0");
			UpscalerQualityLabel = GLUI.Caption(renderer, string.Empty);
			UpscalerQualityDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			UpscalerSharpnessLabel = GLUI.Caption(renderer, string.Empty);
			UpscalerSharpnessSlider = GLUI.Slider(renderer, 0, 0, 100, "0");
			UpscalerSharpnessValueLabel = GLUI.ValueLabel(renderer, string.Empty);
			UpscalerDenoiseCheck = GLUI.CheckBox(renderer, string.Empty, false);
			UpscalerInfoLabel = new GLRichTextLabel(renderer) { BbCodeEnabled = false };
			AddRow(UpscalerSection, LabelRow(UpscalerLabel, UpscalerTabs), SegH);
			AddRow(UpscalerSection, LabelRow(UpscalerQualityLabel, UpscalerQualityDropdown), RowH);
			AddRow(UpscalerSection, SliderRow(UpscalerSharpnessLabel, UpscalerSharpnessSlider, UpscalerSharpnessValueLabel), RowH);
			AddCheckRow(UpscalerSection, UpscalerDenoiseCheck);
			UpscalerInfoLabel.Size = new Vector2(400f, 52f);
			UpscalerInfoLabel.SizeFlagHorizontal = GLSizeFlag.Fill;
			AddRow(UpscalerSection, UpscalerInfoLabel, 52f);
			FinishSection(UpscalerSection);

			DistanceSection = Section(renderer, out DistanceTitle);
			AddSectionLeft(1, DistanceSection);
			ViewingDistanceLabel = GLUI.Caption(renderer, string.Empty);
			ViewingDistanceNumber = GLUI.Number(renderer, 0, 100, 100000, 10, "0", true);
			DistanceUnitLabel = GLUI.Caption(renderer, string.Empty);
			NearClipSceneryLabel = GLUI.Caption(renderer, string.Empty);
			NearClipSceneryNumber = GLUI.Number(renderer, 0, 0.01f, 100, 0.01f, "0.000");
			NearClipCabLabel = GLUI.Caption(renderer, string.Empty);
			NearClipCabNumber = GLUI.Number(renderer, 0, 0.01f, 1, 0.005f, "0.000");
			NearClipBaseLabel = GLUI.Caption(renderer, string.Empty);
			NearClipBaseNumber = GLUI.Number(renderer, 0, 0.01f, 10, 0.01f, "0.000");
			MotionBlurLabel = GLUI.Caption(renderer, string.Empty);
			MotionBlurDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			{
				GLHBoxContainer viewingRow = MakeRow(RowH, ViewingDistanceLabel, ViewingDistanceNumber, DistanceUnitLabel);
				ViewingDistanceLabel.Size = new Vector2(150f, 20f);
				ViewingDistanceLabel.SizeFlagVertical = GLSizeFlag.Fill;
				ViewingDistanceNumber.Size = new Vector2(110f, RowH);
				DistanceUnitLabel.Size = new Vector2(80f, 20f);
				DistanceUnitLabel.SizeFlagVertical = GLSizeFlag.Fill;
				AddRow(DistanceSection, viewingRow, RowH);
			}
			AddRow(DistanceSection, LabelRow(NearClipSceneryLabel, NearClipSceneryNumber, 170f, 110f), RowH);
			AddRow(DistanceSection, LabelRow(NearClipCabLabel, NearClipCabNumber, 170f, 110f), RowH);
			AddRow(DistanceSection, LabelRow(NearClipBaseLabel, NearClipBaseNumber, 170f, 110f), RowH);
			AddRow(DistanceSection, LabelRow(MotionBlurLabel, MotionBlurDropdown), RowH);
			FinishSection(DistanceSection);

			InterpolationSection = Section(renderer, out InterpolationTitle);
			AddSectionLeft(1, InterpolationSection);
			InterpolationLabel = GLUI.Caption(renderer, string.Empty);
			InterpolationDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AnisotropicLabel = GLUI.Caption(renderer, string.Empty);
			AnisotropicNumber = GLUI.Number(renderer, 0, 0, 16, 1, "0", true);
			AntiAliasingLabel = GLUI.Caption(renderer, string.Empty);
			AntiAliasingNumber = GLUI.Number(renderer, 0, 0, 16, 1, "0", true);
			TransparencyLabel = GLUI.Caption(renderer, string.Empty);
			TransparencyPerformanceLabel = GLUI.Caption(renderer, string.Empty);
			TransparencySlider = GLUI.Slider(renderer, 0, 0, 2, "0");
			TransparencyQualityLabel = GLUI.Caption(renderer, string.Empty);
			AddRow(InterpolationSection, LabelRow(InterpolationLabel, InterpolationDropdown), RowH);
			AddRow(InterpolationSection, LabelRow(AnisotropicLabel, AnisotropicNumber, 170f, 110f), RowH);
			AddRow(InterpolationSection, LabelRow(AntiAliasingLabel, AntiAliasingNumber, 170f, 110f), RowH);
			TransparencyLabel.Size = new Vector2(170f, 20f);
			TransparencyLabel.SizeFlagHorizontal = GLSizeFlag.Fill;
			AddRow(InterpolationSection, TransparencyLabel, 20f);
			{
				GLHBoxContainer transparencyRow = MakeRow(18f, TransparencyPerformanceLabel, TransparencyQualityLabel);
				TransparencyPerformanceLabel.Size = new Vector2(120f, 18f);
				TransparencyQualityLabel.Size = new Vector2(120f, 18f);
				GLUI.ExpandHorizontal(TransparencyQualityLabel);
				TransparencyQualityLabel.MinSize = new Vector2(120f, 18f);
				TransparencyQualityLabel.Alignment = TextAlignment.TopRight;
				AddRow(InterpolationSection, transparencyRow, 18f);
			}
			{
				GLHBoxContainer transparencySliderRow = MakeRow(RowH, TransparencySlider);
				TransparencySlider.Size = new Vector2(200f, 22f);
				GLUI.ExpandHorizontal(TransparencySlider);
				TransparencySlider.MinSize = new Vector2(80f, 22f);
				TransparencySlider.SizeFlagVertical = GLSizeFlag.Fill;
				AddRow(InterpolationSection, transparencySliderRow, RowH);
			}
			FinishSection(InterpolationSection);

			// Page 2 right
			ShadowsSection = Section(renderer, out ShadowsTitle);
			AddSectionRight(1, ShadowsSection);
			ShadowResolutionLabel = GLUI.Caption(renderer, string.Empty);
			ShadowResolutionDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			ShadowDistanceLabel = GLUI.Caption(renderer, string.Empty);
			ShadowDistanceDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			ShadowCascadesLabel = GLUI.Caption(renderer, string.Empty);
			ShadowCascadesDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			ShadowStrengthLabel = GLUI.Caption(renderer, string.Empty);
			ShadowStrengthSlider = GLUI.Slider(renderer, 0, 0, 100, "0");
			ShadowStrengthValueLabel = GLUI.ValueLabel(renderer, string.Empty);
			ShadowBiasLabel = GLUI.Caption(renderer, string.Empty);
			ShadowBiasNumber = GLUI.Number(renderer, 0, 0, 1, 0.000001f, "0.000000");
			ShadowNormalBiasLabel = GLUI.Caption(renderer, string.Empty);
			ShadowNormalBiasNumber = GLUI.Number(renderer, 0, 0, 10, 0.01f, "0.00");
			ShadowFilterCascadesCheck = GLUI.CheckBox(renderer, string.Empty, false);
			ShadowAutoCascadeCheck = GLUI.CheckBox(renderer, string.Empty, false);
			ShadowHighPrecisionCheck = GLUI.CheckBox(renderer, string.Empty, false);
			ShadowSmoothCheck = GLUI.CheckBox(renderer, string.Empty, false);
			ShadowSoftnessLabel = GLUI.Caption(renderer, string.Empty);
			ShadowFilterRadiusDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			ShadowLightAngleLabel = GLUI.Caption(renderer, string.Empty);
			ShadowLightAngleNumber = GLUI.Number(renderer, 0, 0, 10, 0.05f, "0.00");
			RealisticSkyCheck = GLUI.CheckBox(renderer, string.Empty, false);
			SkyAmbientCheck = GLUI.CheckBox(renderer, string.Empty, false);
			ToneMapLabel = GLUI.Caption(renderer, string.Empty);
			ToneMapDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			ToneMapLookLabel = GLUI.Caption(renderer, string.Empty);
			ToneMapLookDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AddRow(ShadowsSection, LabelRow(ShadowResolutionLabel, ShadowResolutionDropdown), RowH);
			AddRow(ShadowsSection, LabelRow(ShadowDistanceLabel, ShadowDistanceDropdown), RowH);
			AddRow(ShadowsSection, LabelRow(ShadowCascadesLabel, ShadowCascadesDropdown), RowH);
			AddRow(ShadowsSection, SliderRow(ShadowStrengthLabel, ShadowStrengthSlider, ShadowStrengthValueLabel), RowH);
			AddRow(ShadowsSection, LabelRow(ShadowBiasLabel, ShadowBiasNumber, 170f, 130f), RowH);
			AddRow(ShadowsSection, LabelRow(ShadowNormalBiasLabel, ShadowNormalBiasNumber, 170f, 130f), RowH);
			AddCheckRow(ShadowsSection, ShadowFilterCascadesCheck);
			AddCheckRow(ShadowsSection, ShadowAutoCascadeCheck);
			AddCheckRow(ShadowsSection, ShadowHighPrecisionCheck);
			AddCheckRow(ShadowsSection, ShadowSmoothCheck);
			AddRow(ShadowsSection, LabelRow(ShadowSoftnessLabel, ShadowFilterRadiusDropdown, 170f, 110f), RowH);
			AddRow(ShadowsSection, LabelRow(ShadowLightAngleLabel, ShadowLightAngleNumber, 170f, 110f), RowH);
			AddCheckRow(ShadowsSection, RealisticSkyCheck);
			AddCheckRow(ShadowsSection, SkyAmbientCheck);
			AddRow(ShadowsSection, LabelRow(ToneMapLabel, ToneMapDropdown), RowH);
			AddRow(ShadowsSection, LabelRow(ToneMapLookLabel, ToneMapLookDropdown), RowH);
			FinishSection(ShadowsSection);

			AdvancedSection = Section(renderer, out AdvancedTitle);
			AddSectionRight(1, AdvancedSection);
			Panel2ExtendedCheck = GLUI.CheckBox(renderer, string.Empty, false);
			CursorLabel = GLUI.Caption(renderer, string.Empty);
			CursorDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			CursorPreview = new GLTextureRect(renderer);
			HacksCheck = GLUI.CheckBox(renderer, string.Empty, false);
			TransparencyFixCheck = GLUI.CheckBox(renderer, string.Empty, false);
			UnloadTexturesCheck = GLUI.CheckBox(renderer, string.Empty, false);
			LoadInAdvanceCheck = GLUI.CheckBox(renderer, string.Empty, false);
			TimeAccelerationLabel = GLUI.Caption(renderer, string.Empty);
			TimeAccelerationNumber = GLUI.Number(renderer, 0, 0, 5, 1, "0", true);
			AddCheckRow(AdvancedSection, Panel2ExtendedCheck);
			{
				GLHBoxContainer cursorRow = MakeRow(RowH, CursorLabel, CursorDropdown, CursorPreview);
				CursorLabel.Size = new Vector2(90f, 20f);
				CursorLabel.SizeFlagVertical = GLSizeFlag.Fill;
				CursorDropdown.Size = new Vector2(200f, RowH);
				GLUI.ExpandHorizontal(CursorDropdown);
				CursorDropdown.MinSize = new Vector2(110f, RowH);
				CursorDropdown.SizeFlagVertical = GLSizeFlag.Fill;
				CursorPreview.Size = new Vector2(32f, RowH);
				AddRow(AdvancedSection, cursorRow, RowH);
			}
			AddCheckRow(AdvancedSection, HacksCheck);
			AddCheckRow(AdvancedSection, TransparencyFixCheck);
			AddCheckRow(AdvancedSection, UnloadTexturesCheck);
			AddCheckRow(AdvancedSection, LoadInAdvanceCheck);
			AddRow(AdvancedSection, LabelRow(TimeAccelerationLabel, TimeAccelerationNumber, 170f, 90f), RowH);
			FinishSection(AdvancedSection);

			// Page 3
			InputDeviceSection = Section(renderer, out InputDeviceTitle);
			AddSectionFullWidth(2, InputDeviceSection);
			InputDeviceWarningLabel = new GLRichTextLabel(renderer) { BbCodeEnabled = false };
			InputTable = GLUI.Table(renderer, 600, 150);
			InputDeviceEnableCheck = GLUI.CheckBox(renderer, string.Empty, false);
			InputDeviceConfigButton = GLUI.Button(renderer, string.Empty, null);
			InputDeviceWarningLabel.Size = new Vector2(400f, 36f);
			InputDeviceWarningLabel.SizeFlagHorizontal = GLSizeFlag.Fill;
			AddRow(InputDeviceSection, InputDeviceWarningLabel, 36f);
			InputTable.Size = new Vector2(600f, 150f);
			InputTable.SizeFlagHorizontal = GLSizeFlag.Fill;
			AddRow(InputDeviceSection, InputTable, 150f);
			{
				GLHBoxContainer inputBottomRow = MakeRow(28f, InputDeviceEnableCheck, InputDeviceConfigButton);
				InputDeviceEnableCheck.AutoSize();
				InputDeviceEnableCheck.Size = new Vector2(InputDeviceEnableCheck.Size.X, 26f);
				InputDeviceEnableCheck.SizeFlagVertical = GLSizeFlag.Fill;
				GLSpacer inputSpacer = GLUI.Spacer(renderer, 10f, 10f);
				GLUI.ExpandHorizontal(inputSpacer);
				inputSpacer.MinSize = new Vector2(0f, 10f);
				inputBottomRow.Children.Insert(1, inputSpacer);
				InputDeviceConfigButton.Size = new Vector2(150f, 28f);
				AddRow(InputDeviceSection, inputBottomRow, 28f);
			}
			FinishSection(InputDeviceSection);

			PackageOptionsSection = Section(renderer, out PackageOptionsTitle);
			AddSectionFullWidth(4, PackageOptionsSection);
			RouteDirectoryLabel = GLUI.Caption(renderer, string.Empty);
			RouteDirectoryField = GLUI.TextField(renderer, string.Empty, 300);
			RouteDirectoryButton = GLUI.Button(renderer, string.Empty, null);
			TrainDirectoryLabel = GLUI.Caption(renderer, string.Empty);
			TrainDirectoryField = GLUI.TextField(renderer, string.Empty, 300);
			TrainDirectoryButton = GLUI.Button(renderer, string.Empty, null);
			OtherDirectoryLabel = GLUI.Caption(renderer, string.Empty);
			OtherDirectoryField = GLUI.TextField(renderer, string.Empty, 300);
			OtherDirectoryButton = GLUI.Button(renderer, string.Empty, null);
			MSTSDirectoryLabel = GLUI.Caption(renderer, string.Empty);
			MSTSDirectoryField = GLUI.TextField(renderer, string.Empty, 300);
			MSTSDirectoryButton = GLUI.Button(renderer, string.Empty, null);
			CompressionLabel = GLUI.Caption(renderer, string.Empty);
			CompressionDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AddRow(PackageOptionsSection, DirectoryRow(RouteDirectoryLabel, RouteDirectoryField, RouteDirectoryButton), 30f);
			AddRow(PackageOptionsSection, DirectoryRow(TrainDirectoryLabel, TrainDirectoryField, TrainDirectoryButton), 30f);
			AddRow(PackageOptionsSection, DirectoryRow(OtherDirectoryLabel, OtherDirectoryField, OtherDirectoryButton), 30f);
			AddRow(PackageOptionsSection, DirectoryRow(MSTSDirectoryLabel, MSTSDirectoryField, MSTSDirectoryButton), 30f);
			AddRow(PackageOptionsSection, LabelRow(CompressionLabel, CompressionDropdown, 190f, 200f), RowH);
			FinishSection(PackageOptionsSection);

			// Page 4
			CameraSection = Section(renderer, out CameraTitle);
			AddSectionLeft(1, CameraSection);
			CameraInteriorCheck = GLUI.CheckBox(renderer, string.Empty, false);
			CameraExteriorCheck = GLUI.CheckBox(renderer, string.Empty, false);
			CameraTransitionSpeedLabel = GLUI.Caption(renderer, string.Empty);
			CameraTransitionSpeedNumber = GLUI.Number(renderer, 0, 0.1f, 5.0f, 0.1f, "0.0");
			AddCheckRow(CameraSection, CameraInteriorCheck);
			AddCheckRow(CameraSection, CameraExteriorCheck);
			AddRow(CameraSection, LabelRow(CameraTransitionSpeedLabel, CameraTransitionSpeedNumber, 190f, 110f), RowH);
			FinishSection(CameraSection);

			ObjectParserSection = Section(renderer, out ObjectParserTitle);
			AddSectionLeft(3, ObjectParserSection);
			XParserLabel = GLUI.Caption(renderer, string.Empty);
			XParserDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			ObjParserLabel = GLUI.Caption(renderer, string.Empty);
			ObjParserDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AddRow(ObjectParserSection, LabelRow(XParserLabel, XParserDropdown), RowH);
			AddRow(ObjectParserSection, LabelRow(ObjParserLabel, ObjParserDropdown), RowH);
			FinishSection(ObjectParserSection);

			SimulationSection = Section(renderer, out SimulationTitle);
			AddSectionLeft(3, SimulationSection);
			TopplingCheck = GLUI.CheckBox(renderer, string.Empty, false);
			CollisionsCheck = GLUI.CheckBox(renderer, string.Empty, false);
			DerailmentsCheck = GLUI.CheckBox(renderer, string.Empty, false);
			BlackBoxCheck = GLUI.CheckBox(renderer, string.Empty, false);
			LoadingSwayCheck = GLUI.CheckBox(renderer, string.Empty, false);
			AddCheckRow(SimulationSection, TopplingCheck);
			AddCheckRow(SimulationSection, CollisionsCheck);
			AddCheckRow(SimulationSection, DerailmentsCheck);
			AddCheckRow(SimulationSection, BlackBoxCheck);
			AddCheckRow(SimulationSection, LoadingSwayCheck);
			FinishSection(SimulationSection);

			FinalizePages();

			// Page heights are finalized by FinalizePages above; preset each page
			// surface's minimum height so its scroll container allocates the full
			// content height on the very first frame.
			for (int i = 0; i < PageCount; i++)
			{
				PageContents[i].CustomMinimumSize = new Vector2(0.0, pageHeights[i]);
				PageContents[i].Size = new Vector2(PageContents[i].Size.X, pageHeights[i]);
			}
			SetPage(0);
		}


		// Borderless cards: separation comes from the card fill and spacing.
		// Each section owns an inner VBox (padding 8, spacing 4); rows are
		// HBoxes built at construction time and section heights accumulate
		// from the rows added, so the box containers do all positioning.
		private GLPanel Section(BaseRenderer renderer, out GLLabel title)
		{
			SectionPanel panel = new SectionPanel(renderer) { BorderThickness = 0f };
			panel.SetThemeBackground(() => GLTheme.CardBackground);
			GLVBoxContainer box = GLUI.Column(renderer, 4f);
			box.Padding = 8f;
			box.SetAnchors(0f, 0f, 1f, 1f);
			panel.InnerBox = box;
			panel.Children.Add(box);
			sectionBoxes[panel] = box;
			title = GLUI.Label(renderer, string.Empty);
			title.TextColor = GLTheme.Accent;
			title.Size = new Vector2(200f, 20f);
			title.SizeFlagHorizontal = GLSizeFlag.Fill;
			box.Children.Add(title);
			return panel;
		}

		private GLPanel SectionNoTitle(BaseRenderer renderer)
		{
			SectionPanel panel = new SectionPanel(renderer) { BorderThickness = 0f };
			panel.SetThemeBackground(() => GLTheme.CardBackground);
			GLVBoxContainer box = GLUI.Column(renderer, 4f);
			box.Padding = 8f;
			box.SetAnchors(0f, 0f, 1f, 1f);
			panel.InnerBox = box;
			panel.Children.Add(box);
			sectionBoxes[panel] = box;
						return panel;
		}

		private void AddRow(GLPanel section, GLControl row, float height)
		{
			// height is retained for call-site readability; the section height
			// is measured from the inner box (see FinishSection).
			sectionBoxes[section].Children.Add(row);
		}

		private void FinishSection(GLPanel section)
		{
			section.Size = new Vector2(400f, section.DesiredHeight);
		}

		private void AddSectionLeft(int page, GLPanel section)
		{
			section.SizeFlagHorizontal = GLSizeFlag.Fill;
			pageLeftCols[page].Children.Add(section);
		}

		private void AddSectionRight(int page, GLPanel section)
		{
			section.SizeFlagHorizontal = GLSizeFlag.Fill;
			// Single-column pages have no right column; stack into the one column.
			GLVBoxContainer column = pageRightCols[page] ?? pageLeftCols[page];
			column.Children.Add(section);
		}

		private void AddSectionFullWidth(int page, GLPanel section)
		{
			section.SizeFlagHorizontal = GLSizeFlag.Fill;
			pageRoots[page].Children.Add(section);
		}

		private GLHBoxContainer MakeRow(float height, params GLControl[] children)
		{
			GLHBoxContainer row = GLUI.Row(Renderer, 6f);
			row.Size = new Vector2(400f, height);
			row.SizeFlagHorizontal = GLSizeFlag.Fill;
			for (int i = 0; i < children.Length; i++)
			{
				row.Children.Add(children[i]);
			}
			return row;
		}

		private GLHBoxContainer LabelRow(GLLabel label, GLControl control, float labelMinW = 170f, float controlW = -1f)
		{
			label.Size = new Vector2(labelMinW, 20f);
			label.MinSize = new Vector2(labelMinW, 20f);
			label.SizeFlagVertical = GLSizeFlag.Fill;
			if (controlW > 0)
			{
				control.Size = new Vector2(controlW, RowH);
			}
			else if (control is GLTabBar)
			{
				// Segmented bars wrap their tabs (category-pill style) and size
				// themselves to PreferredWidth in SetTabs (FitContent mode).
				control.Size = new Vector2(200f, SegH);
			}
			else
			{
				control.Size = new Vector2(200f, RowH);
				GLUI.ExpandHorizontal(control);
				control.MinSize = new Vector2(110f, RowH);
			}
			control.SizeFlagVertical = GLSizeFlag.Fill;
			return MakeRow(control is GLTabBar ? SegH : RowH, label, control);
		}

		private GLHBoxContainer SliderRow(GLLabel label, GLSlider slider, GLLabel valueLabel, float labelMinW = 170f)
		{
			label.Size = new Vector2(labelMinW, 20f);
			label.MinSize = new Vector2(labelMinW, 20f);
			label.SizeFlagVertical = GLSizeFlag.Fill;
			slider.Size = new Vector2(200f, 22f);
			GLUI.ExpandHorizontal(slider);
			slider.MinSize = new Vector2(80f, 22f);
			slider.SizeFlagVertical = GLSizeFlag.Fill;
			GLHBoxContainer row = valueLabel == null
				? MakeRow(RowH, label, slider)
				: MakeRow(RowH, label, slider, valueLabel);
			if (valueLabel != null)
			{
				valueLabel.Size = new Vector2(58f, 20f);
				valueLabel.SizeFlagVertical = GLSizeFlag.Fill;
			}
			return row;
		}

		private void AddCheckRow(GLPanel section, GLCheckBox check)
		{
			check.AutoSize();
			check.Size = new Vector2(check.Size.X, 26f);
			check.SizeFlagHorizontal = GLSizeFlag.Fill;
			AddRow(section, check, 26f);
		}

		private GLHBoxContainer DirectoryRow(GLLabel label, GLTextField field, GLButton button)
		{
			label.Size = new Vector2(170f, 20f);
			label.MinSize = new Vector2(170f, 20f);
			label.SizeFlagVertical = GLSizeFlag.Fill;
			field.Size = new Vector2(300f, RowH);
			GLUI.ExpandHorizontal(field);
			field.MinSize = new Vector2(120f, RowH);
			field.SizeFlagVertical = GLSizeFlag.Fill;
			button.Size = new Vector2(110f, 28f);
			button.TruncateText = true;
			return MakeRow(30f, label, field, button);
		}

		/// <summary>Computes width-independent page heights from the finished section heights.</summary>
		private void FinalizePages()
		{
			for (int i = 0; i < PageCount; i++)
			{
				pageHeights[i] = pageLeftCols[i].DesiredHeight;
			}
		}

		/// <summary>Creates a segmented tab bar styled like the category pill (dark track, inset tabs).</summary>
		private GLTabBar MakeSegmentedTabs(BaseRenderer renderer, params string[] labels)
		{
			GLTabBar bar = new GLTabBar(renderer) { ShowArrows = false, TabSizingMode = GLTabSizingMode.FitContent, TabBackgroundAlpha = 1f, BarPaddingX = 8f, BarPaddingY = 4f };
			// Same dark track as the category pill (instance-local, solid fill,
			// moderately rounded instead of the pill's full 18px radius).
			bar.BackgroundColor = new Color128(0.13f, 0.14f, 0.16f, 1f);
			bar.BarCornerRadius = 10f;
			bar.SetTabs(labels);
			StyleSegmentedTabs(bar);
			return bar;
		}

		private static void StyleSegmentedTabs(GLTabBar bar)
		{
			for (int i = 0; i < bar.Tabs.Length; i++)
			{
				GLTabButton tab = bar.Tabs[i];
				tab.SelectedColor = GLTheme.Accent;
				tab.UnselectedColor = new Color128(1f, 1f, 1f, 0f);
				tab.HoverColor = new Color128(1f, 1f, 1f, 0.14f);
				tab.UnderlineColor = new Color128(1f, 1f, 1f, 0f);
				tab.TextColor = new Color128(0.88f, 0.89f, 0.92f, 1f);
				tab.SelectedTextColor = new Color128(0.88f, 0.89f, 0.92f, 1f);
			}
		}

		public void SetDisplayModeLabels(string windowText, string fullscreenText)
		{
			DisplayModeTabs.SetTabs(new[] {windowText, fullscreenText});
			StyleSegmentedTabs(DisplayModeTabs);
		}

		public void SetVSyncLabels(string offText, string onText)
		{
			VSyncTabs.SetTabs(new[] {offText, onText});
			StyleSegmentedTabs(VSyncTabs);
		}

		public void SetFPSLimitLabels(string unlimitedText)
		{
			FPSTabs.SetTabs(new[] {unlimitedText, "30", "60", "120", "240"});
			StyleSegmentedTabs(FPSTabs);
		}

		public void SetHUDLabels(string smallText, string normalText, string largeText)
		{
			HUDTabs.SetTabs(new[] {smallText, normalText, largeText});
			StyleSegmentedTabs(HUDTabs);
		}

		public void SetUpscalerLabels(string offText, string sgsrText, string fsrText)
		{
			UpscalerTabs.SetTabs(new[] {offText, sgsrText, fsrText});
			StyleSegmentedTabs(UpscalerTabs);
		}

		/// <summary>Sizes the category pill background to the tabs it contains.</summary>
		private void FitTabBarWidth()
		{
			if (TabBar == null || CategoryTabs == null) return;
			float w = CategoryTabs.PreferredWidth() + 16f;
			TabBar.Size = new Vector2(w, TabBar.Size.Y);
			TabBar.MinSize = new Vector2(w, TabBar.Size.Y);
		}

		/// <summary>Creates the top category tabs for the given labels (one per page).</summary>
		public void SetCategoryTabs(string[] labels)
		{
			CategoryTabs.SetTabs(labels ?? Array.Empty<string>());
			// Per-instance theme overrides: this bar only is a dark pill with
			// light labels and an accent selected tab; the rest of the UI
			// keeps following the global theme. Applied per tab button
			// because GLTabBar.SetTabs stamps its own colours on each tab.
			for (int i = 0; i < CategoryTabs.Tabs.Length; i++)
			{
				GLTabButton tab = CategoryTabs.Tabs[i];
				tab.TextColor = new Color128(0.88f, 0.89f, 0.92f, 1f);
				tab.SelectedColor = GLTheme.Accent;
				tab.UnselectedColor = new Color128(1f, 1f, 1f, 0f);
				tab.HoverColor = new Color128(1f, 1f, 1f, 0.14f);
				tab.UnderlineColor = new Color128(1f, 1f, 1f, 0f);
			}
			if (tabIcons != null)
			{
				GLTabButton[] tabs = CategoryTabs.Tabs;
				for (int i = 0; i < tabs.Length && i < tabIcons.Length; i++)
				{
					tabs[i].Texture = tabIcons[i];
					tabs[i].IconSize = 18f;
				}
			}
			FitTabBarWidth();
			SetPage(CurrentPage);
		}

		/// <summary>Assigns PNG artwork to the category tabs by page index.</summary>
		public void SetCategoryIcons(Texture[] icons)
		{
			tabIcons = icons;
			if (icons == null || CategoryTabs == null) return;
			GLTabButton[] tabs = CategoryTabs.Tabs;
			for (int i = 0; i < tabs.Length && i < icons.Length; i++)
			{
				tabs[i].Texture = icons[i];
				tabs[i].IconSize = 18f;
			}
			FitTabBarWidth();
		}

		public void SetPage(int pageIndex)
		{
			CurrentPage = Math.Max(0, Math.Min(PageCount - 1, pageIndex));
			for (int i = 0; i < PageCount; i++)
			{
				PageScrolls[i].IsVisible = i == CurrentPage;
			}
			if (CategoryTabs != null && CategoryTabs.SelectedTab != CurrentPage)
			{
				CategoryTabs.SelectedTab = CurrentPage;
			}
		}

	}
}
