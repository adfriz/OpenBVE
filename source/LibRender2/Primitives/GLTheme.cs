using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Shared palette and metrics for the OpenGL UI. Keeping these in one place lets every
	/// control (and every host application) use the same accent and sizing without duplicating
	/// magic numbers. The accent is deliberately desaturated: it clears the 3:1 non-text
	/// contrast minimum on the dark panel without the harsh neon-blue cast of #0078D4.
	/// </summary>
	public static class GLTheme
	{
		/// <summary>Normal accent (#7399B3), 5.7:1 on the panel background</summary>
		public static readonly Color128 Accent = new Color128(0.451f, 0.600f, 0.702f, 1f);
		/// <summary>Lighter accent (#8FB3C9) for hover and selected states</summary>
		public static readonly Color128 AccentHover = new Color128(0.561f, 0.702f, 0.788f, 1f);
		/// <summary>Deeper accent (#57788F) for pressed states</summary>
		public static readonly Color128 AccentPress = new Color128(0.341f, 0.471f, 0.561f, 1f);
		/// <summary>Neutral icon colour (#D6DEE4), matched to surrounding text</summary>
		public static readonly Color128 Icon = new Color128(0.839f, 0.871f, 0.894f, 1f);
		/// <summary>Subtle background drawn behind hovered icon buttons</summary>
		public static readonly Color128 IconHoverBackground = new Color128(0.24f, 0.27f, 0.31f, 0.85f);
		/// <summary>Body of the dragged ghost card</summary>
		public static readonly Color128 GhostBackground = new Color128(0.16f, 0.19f, 0.23f, 0.97f);
		/// <summary>Background of disabled or recessed areas</summary>
		public static readonly Color128 PanelBackground = new Color128(0.08f, 0.08f, 0.08f, 1f);
		/// <summary>Default background of editable controls</summary>
		public static readonly Color128 ControlBackground = new Color128(0.15f, 0.15f, 0.15f, 1f);
		/// <summary>Background of a hovered or pressed control</summary>
		public static readonly Color128 ControlHover = new Color128(0.22f, 0.22f, 0.26f, 1f);
		/// <summary>Border of a disabled control</summary>
		public static readonly Color128 ControlBorder = new Color128(0.25f, 0.25f, 0.25f, 1f);
		/// <summary>Text colour for disabled controls</summary>
		public static readonly Color128 DimmedText = new Color128(0.45f, 0.45f, 0.45f, 1f);

		/// <summary>Height of one list or options row</summary>
		public const float RowHeight = 24f;
		/// <summary>Minimum pointer target recommended for icon-only buttons</summary>
		public const float TargetSize = 24f;
		/// <summary>Size at which the grip and reset artwork is drawn</summary>
		public const float IconSize = 18f;
		/// <summary>Size at which the chevron artwork is drawn</summary>
		public const float ChevronSize = 22f;
		/// <summary>Half period of the text caret blink, in milliseconds</summary>
		public const int CaretBlinkMilliseconds = 500;

		/// <summary>Returns the accent with a custom alpha, for tinted lines and highlights</summary>
		public static Color128 WithAlpha(Color128 color, float alpha)
		{
			return new Color128(color.R, color.G, color.B, alpha);
		}

		/// <summary>Returns a colour scaled toward transparent without changing its hue</summary>
		public static Color128 Fade(Color128 color, float multiplier)
		{
			return new Color128(color.R * multiplier, color.G * multiplier, color.B * multiplier, color.A * multiplier);
		}

		/// <summary>Positions artwork inside a larger hit target, with an optional optical nudge</summary>
		public static Vector2 Centered(Vector2 location, Vector2 size, float contentWidth, float contentHeight, Vector2 offset)
		{
			return new Vector2(
				(float)(location.X + (size.X - contentWidth) * 0.5) + offset.X,
				(float)(location.Y + (size.Y - contentHeight) * 0.5) + offset.Y);
		}
	}
}
