using System;
using System.Collections.Generic;
using LibRender2.Text;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Godot StyleBox (flat variant): a rounded, optionally bordered rectangle used as a
	/// control's background. Theme items of kind "stylebox" hold these; controls may also
	/// set one directly with AddThemeStyleboxOverride.
	/// </summary>
	public class GLStyleBox
	{
		/// <summary>Fill colour of the box.</summary>
		public Color128 BgColor = new Color128(0f, 0f, 0f, 0f);
		/// <summary>Border colour (used when BorderWidth is positive).</summary>
		public Color128 BorderColor = new Color128(0f, 0f, 0f, 0f);
		/// <summary>Border thickness in pixels; 0 draws no border.</summary>
		public float BorderWidth;
		/// <summary>Corner radius in pixels.</summary>
		public float CornerRadius = 4f;
		/// <summary>Content margins (negative = unset).</summary>
		public float ContentMarginLeft = -1f;
		public float ContentMarginTop = -1f;
		public float ContentMarginRight = -1f;
		public float ContentMarginBottom = -1f;

		/// <summary>Effective content margin for a side (unset sides fall back to the border width, like Godot).</summary>
		public float GetContentMargin(GLSide side)
		{
			float margin;
			switch (side)
			{
				case GLSide.Top: margin = ContentMarginTop; break;
				case GLSide.Right: margin = ContentMarginRight; break;
				case GLSide.Bottom: margin = ContentMarginBottom; break;
				default: margin = ContentMarginLeft; break;
			}
			return margin >= 0f ? margin : BorderWidth;
		}

		/// <summary>Minimum size of the box content area: content margins plus border on both axes.</summary>
		public Vector2 GetMinimumSize()
		{
			return new Vector2(GetContentMargin(GLSide.Left) + GetContentMargin(GLSide.Right) + BorderWidth,
				GetContentMargin(GLSide.Top) + GetContentMargin(GLSide.Bottom) + BorderWidth);
		}

		/// <summary>Draws the stylebox at a global rect.</summary>
		public void Draw(BaseRenderer renderer, Vector2 location, Vector2 size)
		{
			if (renderer == null || renderer.Rectangle == null) return;
			if (BorderWidth > 0f)
			{
				renderer.Rectangle.DrawStyled(null, location, size, CornerRadius, BgColor,
					new Color128(0f, 0f, 0f, 0f), new Vector2(0f, 0f), BorderColor, BorderWidth);
			}
			else if (CornerRadius > 0.5f)
			{
				renderer.Rectangle.DrawRounded(null, location, size, CornerRadius, BgColor);
			}
			else
			{
				renderer.Rectangle.Draw(null, location, size, BgColor);
			}
		}

		public GLStyleBox Clone()
		{
			return new GLStyleBox
			{
				BgColor = BgColor,
				BorderColor = BorderColor,
				BorderWidth = BorderWidth,
				CornerRadius = CornerRadius,
				ContentMarginLeft = ContentMarginLeft,
				ContentMarginTop = ContentMarginTop,
				ContentMarginRight = ContentMarginRight,
				ContentMarginBottom = ContentMarginBottom
			};
		}
	}

	/// <summary>
	/// Godot Theme resource: per-type theme items (colors, constants, fonts, font sizes,
	/// icons, styleboxes) that a control — and its whole subtree — can share. Assign one
	/// with GLControl.Theme; per-control overrides (AddTheme*Override) take precedence,
	/// then the theme_type_variation in the control's own theme, then ancestor themes
	/// (nearest first), then <see cref="DefaultTheme"/>.
	/// Item lookup keys are ("type", "name"); an empty type is the fallback type, matching
	/// Godot's get_theme_*(name) with no explicit theme type.
	/// </summary>
	public class GLThemeResource
	{
		private readonly Dictionary<string, Color128> colors = new Dictionary<string, Color128>(StringComparer.OrdinalIgnoreCase);
		private readonly Dictionary<string, int> constants = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		private readonly Dictionary<string, OpenGlFont> fonts = new Dictionary<string, OpenGlFont>(StringComparer.OrdinalIgnoreCase);
		private readonly Dictionary<string, int> fontSizes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		private readonly Dictionary<string, Texture> icons = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);
		private readonly Dictionary<string, GLStyleBox> styleboxes = new Dictionary<string, GLStyleBox>(StringComparer.OrdinalIgnoreCase);

		private static GLThemeResource defaultTheme = new GLThemeResource();

		/// <summary>Project-wide fallback theme, consulted after every ancestor theme (Godot's default theme).</summary>
		public static GLThemeResource DefaultTheme
		{
			get => defaultTheme;
			set => defaultTheme = value ?? new GLThemeResource();
		}

		private static string Key(string type, string name) => (type ?? string.Empty) + "\n" + (name ?? string.Empty);

		// --- Colors ---
		public GLThemeResource SetColor(string name, string type, Color128 color) { if (!string.IsNullOrEmpty(name)) colors[Key(type, name)] = color; return this; }
		public GLThemeResource SetColor(string name, Color128 color) => SetColor(name, string.Empty, color);
		public bool HasColor(string name, string type = "") { Color128 c; return TryGetColor(name, type, out c, false); }
		public bool TryGetColor(string name, string type, out Color128 color)
		{
			return TryGetColor(name, type, out color, true);
		}
		private bool TryGetColor(string name, string type, out Color128 color, bool fallbackToEmptyType)
		{
			if (!string.IsNullOrEmpty(name))
			{
				if (colors.TryGetValue(Key(type, name), out color)) return true;
				if (fallbackToEmptyType && !string.IsNullOrEmpty(type) && colors.TryGetValue(Key(string.Empty, name), out color)) return true;
			}
			color = new Color128(0f, 0f, 0f, 0f);
			return false;
		}
		public Color128 GetColor(string name, string type = "") { Color128 c; return TryGetColor(name, type, out c) ? c : new Color128(0f, 0f, 0f, 0f); }
		public GLThemeResource RemoveColor(string name, string type = "") { colors.Remove(Key(type, name)); return this; }

		// --- Constants ---
		public GLThemeResource SetConstant(string name, string type, int value) { if (!string.IsNullOrEmpty(name)) constants[Key(type, name)] = value; return this; }
		public GLThemeResource SetConstant(string name, int value) => SetConstant(name, string.Empty, value);
		public bool HasConstant(string name, string type = "") { int v; return TryGetConstant(name, type, out v, false); }
		public bool TryGetConstant(string name, string type, out int value) => TryGetConstant(name, type, out value, true);
		private bool TryGetConstant(string name, string type, out int value, bool fallbackToEmptyType)
		{
			if (!string.IsNullOrEmpty(name))
			{
				if (constants.TryGetValue(Key(type, name), out value)) return true;
				if (fallbackToEmptyType && !string.IsNullOrEmpty(type) && constants.TryGetValue(Key(string.Empty, name), out value)) return true;
			}
			value = 0;
			return false;
		}
		public int GetConstant(string name, string type = "") { int v; return TryGetConstant(name, type, out v) ? v : 0; }
		public GLThemeResource RemoveConstant(string name, string type = "") { constants.Remove(Key(type, name)); return this; }

		// --- Fonts ---
		public GLThemeResource SetFont(string name, string type, OpenGlFont font) { if (!string.IsNullOrEmpty(name)) fonts[Key(type, name)] = font; return this; }
		public GLThemeResource SetFont(string name, OpenGlFont font) => SetFont(name, string.Empty, font);
		public bool HasFont(string name, string type = "") { OpenGlFont f; return TryGetFont(name, type, out f, false); }
		public bool TryGetFont(string name, string type, out OpenGlFont font) => TryGetFont(name, type, out font, true);
		private bool TryGetFont(string name, string type, out OpenGlFont font, bool fallbackToEmptyType)
		{
			if (!string.IsNullOrEmpty(name))
			{
				if (fonts.TryGetValue(Key(type, name), out font)) return true;
				if (fallbackToEmptyType && !string.IsNullOrEmpty(type) && fonts.TryGetValue(Key(string.Empty, name), out font)) return true;
			}
			font = null;
			return false;
		}
		public OpenGlFont GetFont(string name, string type = "") { OpenGlFont f; return TryGetFont(name, type, out f) ? f : null; }
		public GLThemeResource RemoveFont(string name, string type = "") { fonts.Remove(Key(type, name)); return this; }

		// --- Font sizes ---
		public GLThemeResource SetFontSize(string name, string type, int size) { if (!string.IsNullOrEmpty(name)) fontSizes[Key(type, name)] = size; return this; }
		public GLThemeResource SetFontSize(string name, int size) => SetFontSize(name, string.Empty, size);
		public bool HasFontSize(string name, string type = "") { int v; return TryGetFontSize(name, type, out v, false); }
		public bool TryGetFontSize(string name, string type, out int size) => TryGetFontSize(name, type, out size, true);
		private bool TryGetFontSize(string name, string type, out int size, bool fallbackToEmptyType)
		{
			if (!string.IsNullOrEmpty(name))
			{
				if (fontSizes.TryGetValue(Key(type, name), out size)) return true;
				if (fallbackToEmptyType && !string.IsNullOrEmpty(type) && fontSizes.TryGetValue(Key(string.Empty, name), out size)) return true;
			}
			size = 0;
			return false;
		}
		public int GetFontSize(string name, string type = "") { int v; return TryGetFontSize(name, type, out v) ? v : 0; }
		public GLThemeResource RemoveFontSize(string name, string type = "") { fontSizes.Remove(Key(type, name)); return this; }

		// --- Icons ---
		public GLThemeResource SetIcon(string name, string type, Texture icon) { if (!string.IsNullOrEmpty(name)) icons[Key(type, name)] = icon; return this; }
		public GLThemeResource SetIcon(string name, Texture icon) => SetIcon(name, string.Empty, icon);
		public bool HasIcon(string name, string type = "") { Texture t; return TryGetIcon(name, type, out t, false); }
		public bool TryGetIcon(string name, string type, out Texture icon) => TryGetIcon(name, type, out icon, true);
		private bool TryGetIcon(string name, string type, out Texture icon, bool fallbackToEmptyType)
		{
			if (!string.IsNullOrEmpty(name))
			{
				if (icons.TryGetValue(Key(type, name), out icon)) return true;
				if (fallbackToEmptyType && !string.IsNullOrEmpty(type) && icons.TryGetValue(Key(string.Empty, name), out icon)) return true;
			}
			icon = null;
			return false;
		}
		public Texture GetIcon(string name, string type = "") { Texture t; return TryGetIcon(name, type, out t) ? t : null; }
		public GLThemeResource RemoveIcon(string name, string type = "") { icons.Remove(Key(type, name)); return this; }

		// --- Styleboxes ---
		public GLThemeResource SetStylebox(string name, string type, GLStyleBox stylebox) { if (!string.IsNullOrEmpty(name)) styleboxes[Key(type, name)] = stylebox; return this; }
		public GLThemeResource SetStylebox(string name, GLStyleBox stylebox) => SetStylebox(name, string.Empty, stylebox);
		public bool HasStylebox(string name, string type = "") { GLStyleBox b; return TryGetStylebox(name, type, out b, false); }
		public bool TryGetStylebox(string name, string type, out GLStyleBox stylebox) => TryGetStylebox(name, type, out stylebox, true);
		private bool TryGetStylebox(string name, string type, out GLStyleBox stylebox, bool fallbackToEmptyType)
		{
			if (!string.IsNullOrEmpty(name))
			{
				if (styleboxes.TryGetValue(Key(type, name), out stylebox)) return true;
				if (fallbackToEmptyType && !string.IsNullOrEmpty(type) && styleboxes.TryGetValue(Key(string.Empty, name), out stylebox)) return true;
			}
			stylebox = null;
			return false;
		}
		public GLStyleBox GetStylebox(string name, string type = "") { GLStyleBox b; return TryGetStylebox(name, type, out b) ? b : null; }
		public GLThemeResource RemoveStylebox(string name, string type = "") { styleboxes.Remove(Key(type, name)); return this; }

		public GLThemeResource Clone()
		{
			var copy = new GLThemeResource();
			foreach (KeyValuePair<string, Color128> pair in colors) copy.colors[pair.Key] = pair.Value;
			foreach (KeyValuePair<string, int> pair in constants) copy.constants[pair.Key] = pair.Value;
			foreach (KeyValuePair<string, OpenGlFont> pair in fonts) copy.fonts[pair.Key] = pair.Value;
			foreach (KeyValuePair<string, int> pair in fontSizes) copy.fontSizes[pair.Key] = pair.Value;
			foreach (KeyValuePair<string, Texture> pair in icons) copy.icons[pair.Key] = pair.Value;
			foreach (KeyValuePair<string, GLStyleBox> pair in styleboxes) copy.styleboxes[pair.Key] = pair.Value.Clone();
			return copy;
		}
	}
}
