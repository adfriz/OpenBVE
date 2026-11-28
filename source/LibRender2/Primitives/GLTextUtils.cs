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
