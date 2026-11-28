using LibRender2.Text;

namespace LibRender2.Primitives
{
	/// <summary>Text measurement shared by the GL controls.</summary>
	public static class GLTextUtils
	{
		/// <summary>Measures the width of a string in pixels.</summary>
		public static float MeasureWidth(OpenGlFont font, string text)
		{
			if (font == null || string.IsNullOrEmpty(text)) return 0f;
			return (float)font.MeasureString(text).X;
		}

		/// <summary>Measures the height of a string in pixels.</summary>
		public static float MeasureHeight(OpenGlFont font, string text)
		{
			if (font == null || string.IsNullOrEmpty(text)) return 0f;
			return (float)font.MeasureString(text).Y;
		}

		/// <summary>Accepts only digits, one leading minus and one decimal separator.</summary>
		public static bool IsValidNumber(string text, bool integerOnly)
		{
			if (string.IsNullOrEmpty(text)) return false;
			bool minus = false;
			bool separator = false;
			bool digit = false;
			for (int i = 0; i < text.Length; i++)
			{
				char c = text[i];
				if (c >= '0' && c <= '9')
				{
					digit = true;
					continue;
				}
				if (c == '-')
				{
					if (i != 0 || minus) return false;
					minus = true;
					continue;
				}
				if (!integerOnly && (c == '.' || c == ',') && !separator)
				{
					separator = true;
					continue;
				}
				return false;
			}
			return digit;
		}

		/// <summary>Shortens text to fit a width, appending an ellipsis when it does not fit.</summary>
		public static string Truncate(OpenGlFont font, string text, float maxWidth, string ellipsis = "...")
		{
			if (string.IsNullOrEmpty(text) || maxWidth <= 0f) return text;
			if (MeasureWidth(font, text) <= maxWidth) return text;
			if (MeasureWidth(font, ellipsis) > maxWidth) return string.Empty;
			for (int length = text.Length - 1; length > 0; length--)
			{
				string candidate = text.Substring(0, length) + ellipsis;
				if (MeasureWidth(font, candidate) <= maxWidth) return candidate;
			}
			return ellipsis;
		}
	}
}
