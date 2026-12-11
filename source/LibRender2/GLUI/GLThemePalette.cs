using OpenBveApi.Colors;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A named set of colours used by the GL UI. Assign one to <see cref="GLTheme.Current"/>
	/// (or call <see cref="GLTheme.Use"/>) to restyle the controls which resolve colours at draw time.
	/// </summary>
	public sealed class GLThemePalette
	{
		public string Name = "Custom";

		public Color128 Accent;
		public Color128 AccentHover;
		public Color128 AccentPress;
		public Color128 Icon;
		public Color128 IconHoverBackground;
		public Color128 GhostBackground;
		public Color128 PanelBackground;
		public Color128 ControlBackground;
		public Color128 ControlHover;
		public Color128 ControlBorder;
		/// <summary>Alternating background tint for spreadsheet-style rows. Rendered with its own alpha.</summary>
		public Color128 RowStripe;
		/// <summary>Filled section header bar (for example the launcher Route/Train bars).</summary>
		public Color128 SectionBar;
		/// <summary>Text drawn on <see cref="SectionBar"/>.</summary>
		public Color128 SectionBarText;
		/// <summary>Raised card surface (browser cards, details panels) over the panel background.</summary>
		public Color128 CardBackground;
		/// <summary>Card surface on hover/selection.</summary>
		public Color128 CardHover;
		public Color128 Text;
		public Color128 DimmedText;
		public Color128 DisabledColor;
		public Color128 ScrollbarTrack;
		public Color128 ScrollbarHandle;
		public Color128 ShadowColor;
		/// <summary>High-contrast keyboard focus ring; deliberately distinct from the accent.</summary>
		public Color128 FocusRing;

		/// <summary>Translucent surface behind log rows and other reading areas.</summary>
		public Color128 LogSurface;
		/// <summary>Text colours for log severity levels. Always paired with a textual tag.</summary>
		public Color128 LogCritical;
		public Color128 LogError;
		public Color128 LogWarning;
		public Color128 LogInfo;
		/// <summary>Text colour for successful status feedback.</summary>
		public Color128 LogSuccess;
		/// <summary>Background tint for the selected log row, plus its non-colour marker bar.</summary>
		public Color128 LogSelection;
		public Color128 LogSelectionMarker;
		/// <summary>Interactive states for scrollbar handles.</summary>
		public Color128 ScrollbarHandleHover;
		public Color128 ScrollbarHandlePress;

		/// <summary>Corner radius of panels and windows, in pixels.</summary>
		public float PanelRadius;
		/// <summary>Width of the inner SDF panel border, in pixels (0 disables).</summary>
		public float PanelBorderWidth;
		/// <summary>Multiplier applied to panel background alpha.</summary>
		public float PanelOpacity;
		/// <summary>Second stop of the vertical panel gradient.</summary>
		public Color128 PanelGradient;
		/// <summary>Gradient amount: 0 disables, 1 is a full top-to-bottom blend.</summary>
		public float GradientStrength;
		/// <summary>Opacity of the blurred scene shown behind panels; 0 disables backdrop blur.</summary>
		public float BackdropBlur;
		/// <summary>Light glass tint drawn over the blurred backdrop.</summary>
		public Color128 FrostTint;
		/// <summary>Strength of the fine noise layer which gives frosted glass its texture.</summary>
		public float FrostNoise;
		/// <summary>Soft shadow offset, blur radius and intensity for panels and windows.</summary>
		public float ShadowOffsetX;
		public float ShadowOffsetY;
		public float ShadowBlur;
		public float ShadowAlpha;

		/// <summary>The desaturated blue palette historically used by the GL UI.</summary>
		public static GLThemePalette Default => new GLThemePalette
		{
			Name = "Default",
			Accent = new Color128(0.451f, 0.600f, 0.702f, 1f),
			AccentHover = new Color128(0.561f, 0.702f, 0.788f, 1f),
			AccentPress = new Color128(0.341f, 0.471f, 0.561f, 1f),
			Icon = new Color128(0.839f, 0.871f, 0.894f, 1f),
			IconHoverBackground = new Color128(0.24f, 0.27f, 0.31f, 0.85f),
			GhostBackground = new Color128(0.16f, 0.19f, 0.23f, 0.97f),
			PanelBackground = new Color128(0.08f, 0.08f, 0.08f, 1f),
			ControlBackground = new Color128(0.15f, 0.15f, 0.15f, 1f),
			ControlHover = new Color128(0.22f, 0.22f, 0.26f, 1f),
			ControlBorder = new Color128(0.25f, 0.25f, 0.25f, 1f),
			RowStripe = new Color128(1f, 1f, 1f, 0.05f),
			SectionBar = new Color128(0.451f, 0.600f, 0.702f, 1f),
			SectionBarText = Color128.White,
			CardBackground = new Color128(0.15f, 0.15f, 0.15f, 1f),
			CardHover = new Color128(0.22f, 0.22f, 0.22f, 1f),
			Text = Color128.White,
			DimmedText = new Color128(0.45f, 0.45f, 0.45f, 1f),
			DisabledColor = new Color128(0.20f, 0.20f, 0.20f, 1f),
			ScrollbarTrack = new Color128(0.08f, 0.08f, 0.08f, 1f),
			ScrollbarHandle = new Color128(0.451f, 0.600f, 0.702f, 1f),
			ShadowColor = new Color128(0f, 0f, 0f, 1f),
			FocusRing = new Color128(0.45f, 0.85f, 1f, 1f),
			LogSurface = new Color128(0.05f, 0.06f, 0.07f, 0.12f),
			LogCritical = new Color128(1f, 0.30f, 0.30f, 1f),
			LogError = new Color128(1f, 0.48f, 0.48f, 1f),
			LogWarning = new Color128(1f, 0.82f, 0.35f, 1f),
			LogInfo = new Color128(0.62f, 0.86f, 1f, 1f),
			LogSuccess = new Color128(0.50f, 0.90f, 0.62f, 1f),
			LogSelection = new Color128(0.451f, 0.600f, 0.702f, 0.28f),
			LogSelectionMarker = new Color128(0.451f, 0.600f, 0.702f, 1f),
			ScrollbarHandleHover = new Color128(0.561f, 0.702f, 0.788f, 1f),
			ScrollbarHandlePress = new Color128(0.341f, 0.471f, 0.561f, 1f),
			PanelRadius = 6f,
			PanelBorderWidth = 1f,
			PanelOpacity = 1f,
			PanelGradient = new Color128(0.11f, 0.12f, 0.14f, 1f),
			GradientStrength = 0.35f,
			BackdropBlur = 0.75f,
			FrostTint = new Color128(0.85f, 0.90f, 0.95f, 0.20f),
			FrostNoise = 0.05f,
			ShadowOffsetX = 2f,
			ShadowOffsetY = 3f,
			ShadowBlur = 8f,
			ShadowAlpha = 0.35f
		};

		/// <summary>A neutral dark palette with a warmer accent.</summary>
		public static GLThemePalette Dark => new GLThemePalette
		{
			Name = "Dark",
			Accent = new Color128(0.72f, 0.55f, 0.36f, 1f),
			AccentHover = new Color128(0.83f, 0.67f, 0.48f, 1f),
			AccentPress = new Color128(0.57f, 0.43f, 0.27f, 1f),
			Icon = new Color128(0.86f, 0.86f, 0.84f, 1f),
			IconHoverBackground = new Color128(0.25f, 0.24f, 0.22f, 0.85f),
			GhostBackground = new Color128(0.16f, 0.15f, 0.14f, 0.97f),
			PanelBackground = new Color128(0.07f, 0.07f, 0.07f, 1f),
			ControlBackground = new Color128(0.13f, 0.12f, 0.11f, 1f),
			ControlHover = new Color128(0.21f, 0.19f, 0.17f, 1f),
			ControlBorder = new Color128(0.27f, 0.25f, 0.22f, 1f),
			RowStripe = new Color128(1f, 0.94f, 0.86f, 0.055f),
			SectionBar = new Color128(0.72f, 0.55f, 0.36f, 1f),
			SectionBarText = Color128.White,
			CardBackground = new Color128(0.13f, 0.12f, 0.11f, 1f),
			CardHover = new Color128(0.21f, 0.19f, 0.17f, 1f),
			Text = new Color128(0.94f, 0.93f, 0.91f, 1f),
			DimmedText = new Color128(0.47f, 0.45f, 0.42f, 1f),
			DisabledColor = new Color128(0.19f, 0.18f, 0.17f, 1f),
			ScrollbarTrack = new Color128(0.07f, 0.07f, 0.07f, 1f),
			ScrollbarHandle = new Color128(0.72f, 0.55f, 0.36f, 1f),
			ShadowColor = new Color128(0f, 0f, 0f, 1f),
			FocusRing = new Color128(1f, 0.82f, 0.45f, 1f),
			// Bright, warm-tinted severities keep contrast against the near-black panel
			LogSurface = new Color128(0.10f, 0.09f, 0.08f, 0.18f),
			LogCritical = new Color128(1f, 0.38f, 0.34f, 1f),
			LogError = new Color128(1f, 0.56f, 0.50f, 1f),
			LogWarning = new Color128(1f, 0.83f, 0.40f, 1f),
			LogInfo = new Color128(0.55f, 0.84f, 1f, 1f),
			LogSuccess = new Color128(0.48f, 0.90f, 0.60f, 1f),
			LogSelection = new Color128(0.72f, 0.55f, 0.36f, 0.30f),
			LogSelectionMarker = new Color128(0.83f, 0.67f, 0.48f, 1f),
			ScrollbarHandleHover = new Color128(0.83f, 0.67f, 0.48f, 1f),
			ScrollbarHandlePress = new Color128(0.57f, 0.43f, 0.27f, 1f),
			PanelRadius = 6f,
			PanelBorderWidth = 1f,
			PanelOpacity = 1f,
			PanelGradient = new Color128(0.11f, 0.10f, 0.09f, 1f),
			GradientStrength = 0.35f,
			BackdropBlur = 0.75f,
			FrostTint = new Color128(0.85f, 0.90f, 0.95f, 0.20f),
			FrostNoise = 0.05f,
			ShadowOffsetX = 2f,
			ShadowOffsetY = 3f,
			ShadowBlur = 8f,
			ShadowAlpha = 0.35f
		};

		/// <summary>A light palette for bright environments.</summary>
		public static GLThemePalette Light => new GLThemePalette
		{
			Name = "Light",
			Accent = new Color128(0.18f, 0.42f, 0.62f, 1f),
			AccentHover = new Color128(0.28f, 0.54f, 0.74f, 1f),
			AccentPress = new Color128(0.12f, 0.32f, 0.50f, 1f),
			Icon = new Color128(0.20f, 0.22f, 0.24f, 1f),
			IconHoverBackground = new Color128(0.85f, 0.88f, 0.91f, 0.85f),
			GhostBackground = new Color128(0.94f, 0.95f, 0.96f, 0.97f),
			PanelBackground = new Color128(0.87f, 0.89f, 0.91f, 1f),
			ControlBackground = new Color128(0.86f, 0.88f, 0.90f, 1f),
			ControlHover = new Color128(0.78f, 0.82f, 0.86f, 1f),
			ControlBorder = new Color128(0.68f, 0.71f, 0.74f, 1f),
			// Dark stripes stay visible over the light panel background
			RowStripe = new Color128(0.08f, 0.11f, 0.15f, 0.055f),
			SectionBar = new Color128(0.18f, 0.42f, 0.62f, 1f),
			SectionBarText = Color128.White,
			CardBackground = new Color128(1f, 1f, 1f, 1f),
			CardHover = new Color128(0.86f, 0.88f, 0.90f, 1f),
			Text = new Color128(0.10f, 0.12f, 0.14f, 1f),
			DimmedText = new Color128(0.40f, 0.43f, 0.46f, 1f),
			DisabledColor = new Color128(0.62f, 0.65f, 0.68f, 1f),
			ScrollbarTrack = new Color128(0.82f, 0.84f, 0.86f, 1f),
			ScrollbarHandle = new Color128(0.18f, 0.42f, 0.62f, 1f),
			ShadowColor = new Color128(0.25f, 0.28f, 0.30f, 1f),
			FocusRing = new Color128(0.05f, 0.30f, 0.55f, 1f),
			// Dark severities stay legible over the light panel
			LogSurface = new Color128(0.82f, 0.85f, 0.88f, 0.20f),
			LogCritical = new Color128(0.62f, 0.08f, 0.08f, 1f),
			LogError = new Color128(0.72f, 0.18f, 0.14f, 1f),
			LogWarning = new Color128(0.52f, 0.33f, 0f, 1f),
			LogInfo = new Color128(0.05f, 0.34f, 0.54f, 1f),
			LogSuccess = new Color128(0.04f, 0.43f, 0.18f, 1f),
			LogSelection = new Color128(0.18f, 0.42f, 0.62f, 0.18f),
			LogSelectionMarker = new Color128(0.18f, 0.42f, 0.62f, 1f),
			ScrollbarHandleHover = new Color128(0.28f, 0.54f, 0.74f, 1f),
			ScrollbarHandlePress = new Color128(0.12f, 0.32f, 0.50f, 1f),
			PanelRadius = 6f,
			PanelBorderWidth = 1f,
			PanelOpacity = 1f,
			PanelGradient = new Color128(0.86f, 0.88f, 0.90f, 1f),
			GradientStrength = 0.25f,
			BackdropBlur = 0.65f,
			FrostTint = new Color128(1f, 1f, 1f, 0.24f),
			FrostNoise = 0.05f,
			ShadowOffsetX = 2f,
			ShadowOffsetY = 3f,
			ShadowBlur = 8f,
			ShadowAlpha = 0.30f
		};

		public GLThemePalette Clone()
		{
			return (GLThemePalette)MemberwiseClone();
		}
	}
}
