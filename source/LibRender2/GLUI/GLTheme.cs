using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Shared palette and metrics for the OpenGL UI. Colour members are backed by
	/// <see cref="Current"/>, so switching the palette restyles every control which
	/// resolves a theme colour at draw time. The registry and change event exist so a
	/// theme page can list and apply palettes without the controls knowing about it.
	/// </summary>
	public static class GLTheme
	{
		private static readonly GLThemePalette defaultPalette = GLThemePalette.Default;
		private static readonly GLThemePalette darkPalette = GLThemePalette.Dark;
		private static readonly GLThemePalette lightPalette = GLThemePalette.Light;
		private static readonly Dictionary<string, GLThemePalette> registered =
			new Dictionary<string, GLThemePalette>(StringComparer.OrdinalIgnoreCase);

		private static GLThemePalette current = lightPalette;
		private static GLStyle style = new GLStyle();

		static GLTheme()
		{
			Register("Default", defaultPalette);
			Register("Dark", darkPalette);
			Register("Light", lightPalette);
		}

		/// <summary>Raised whenever <see cref="Current"/> changes.</summary>
		public static event EventHandler ThemeChanged;

		/// <summary>The palette currently in use. Assigning null restores the light (startup) palette.</summary>
		public static GLThemePalette Current
		{
			get => current;
			set
			{
				GLThemePalette next = value ?? lightPalette;
				if (ReferenceEquals(current, next)) return;
				current = next;
				ThemeChanged?.Invoke(null, EventArgs.Empty);
			}
		}

		/// <summary>Global style overrides applied after the palette but before per-control overrides.</summary>
		public static GLStyle Style
		{
			get => style;
			set => style = value ?? new GLStyle();
		}

		/// <summary>Name of the active palette, or "Custom" for an unregistered palette.</summary>
		public static string CurrentName => current == null ? "Custom" : current.Name;

		/// <summary>Names of all registered palettes, suitable for a theme selector.</summary>
		public static string[] AvailableNames
		{
			get
			{
				string[] names = new string[registered.Count];
				registered.Keys.CopyTo(names, 0);
				return names;
			}
		}

		/// <summary>Registers (or replaces) a palette under the given name.</summary>
		public static void Register(string name, GLThemePalette palette)
		{
			if (string.IsNullOrEmpty(name) || palette == null) return;
			palette.Name = name;
			registered[name] = palette;
		}

		/// <summary>Returns a copy of a registered palette, or null when the name is unknown.</summary>
		public static GLThemePalette Get(string name)
		{
			GLThemePalette palette;
			return name != null && registered.TryGetValue(name, out palette) ? palette.Clone() : null;
		}

		/// <summary>Applies a registered palette by name. Returns false when unknown.</summary>
		public static bool TryUse(string name)
		{
			GLThemePalette palette = Get(name);
			if (palette == null) return false;
			Use(palette);
			return true;
		}

		/// <summary>The historical desaturated-blue palette.</summary>
		public static GLThemePalette Default => defaultPalette.Clone();

		/// <summary>A neutral dark palette with a warmer accent.</summary>
		public static GLThemePalette Dark => darkPalette.Clone();

		/// <summary>A light palette for bright environments.</summary>
		public static GLThemePalette Light => lightPalette.Clone();

		/// <summary>Switches to the given palette.</summary>
		public static void Use(GLThemePalette palette)
		{
			Current = palette;
		}

		/// <summary>Notifies listeners after a palette's fields were edited in place.</summary>
		public static void NotifyChanged()
		{
			ThemeChanged?.Invoke(null, EventArgs.Empty);
		}

		/// <summary>Restores the light palette (the startup default).</summary>
		public static void Reset()
		{
			Current = lightPalette;
		}

		public static Color128 Accent => current.Accent;
		public static Color128 AccentHover => current.AccentHover;
		public static Color128 AccentPress => current.AccentPress;
		public static Color128 Icon => current.Icon;
		public static Color128 IconHoverBackground => current.IconHoverBackground;
		public static Color128 GhostBackground => current.GhostBackground;
		public static Color128 PanelBackground => current.PanelBackground;
		public static Color128 ControlBackground => current.ControlBackground;
		public static Color128 ControlHover => current.ControlHover;
		public static Color128 ControlBorder => current.ControlBorder;
		public static Color128 RowStripe => current.RowStripe;
		public static Color128 SectionBar => current.SectionBar;
		public static Color128 SectionBarText => current.SectionBarText;
		public static Color128 CardBackground => current.CardBackground;
		public static Color128 CardHover => current.CardHover;
		public static Color128 Text => current.Text;
		public static Color128 DimmedText => current.DimmedText;
		public static Color128 DisabledColor => current.DisabledColor;
		public static Color128 ScrollbarTrack => current.ScrollbarTrack;
		public static Color128 ScrollbarHandle => current.ScrollbarHandle;
		public static Color128 ShadowColor => current.ShadowColor;
		public static Color128 FocusRing => current.FocusRing;

		public static Color128 LogSurface => current.LogSurface;
		public static Color128 LogCritical => current.LogCritical;
		public static Color128 LogError => current.LogError;
		public static Color128 LogWarning => current.LogWarning;
		public static Color128 LogInfo => current.LogInfo;
		public static Color128 LogSuccess => current.LogSuccess;
		public static Color128 LogSelection => current.LogSelection;
		public static Color128 LogSelectionMarker => current.LogSelectionMarker;
		public static Color128 ScrollbarHandleHover => current.ScrollbarHandleHover;
		public static Color128 ScrollbarHandlePress => current.ScrollbarHandlePress;
		public static float BackdropBlur => current.BackdropBlur;
		public static Color128 FrostTint => current.FrostTint;
		public static float FrostNoise => current.FrostNoise;
		public static float PanelRadius => current.PanelRadius;
		public static float PanelBorderWidth => current.PanelBorderWidth;
		public static float PanelOpacity => current.PanelOpacity;
		public static Color128 PanelGradient => current.PanelGradient;
		public static float GradientStrength => current.GradientStrength;
		public static float ShadowOffsetX => current.ShadowOffsetX;
		public static float ShadowOffsetY => current.ShadowOffsetY;
		public static float ShadowBlur => current.ShadowBlur;
		public static float ShadowAlpha => current.ShadowAlpha;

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
