using System.Collections.Generic;

namespace OpenBveApi.Graphics
{
	/// <summary>Display transform applied to scene-linear HDR values.</summary>
	public enum ToneMappingOperator
	{
		/// <summary>ACES 1.3, Blender's OCIO view transform.</summary>
		ACES = 0,
		/// <summary>Filmic, Blender's OCIO view transform.</summary>
		Filmic = 1,
		/// <summary>AgX, Blender's default view transform.</summary>
		AgX = 2,
		/// <summary>ACES 2.0, the 2025 output transform.</summary>
		ACES2 = 3,
		/// <summary>Khronos PBR Neutral, the glTF display transform.</summary>
		PBRNeutral = 4,
		/// <summary>No curve: the display clips. Useful as a reference.</summary>
		Standard = 5
	}

	/// <summary>
	/// A Blender view look. Not every look applies to every operator: the AgX looks are
	/// grading operations in AgX Log, the Filmic ones are curves in Filmic Log, and the
	/// ACES family only offers a gamut compressor.
	/// </summary>
	public enum ToneMappingLook
	{
		None = 0,
		Punchy = 1,
		Greyscale = 2,
		VeryHighContrast = 3,
		HighContrast = 4,
		MediumHighContrast = 5,
		MediumLowContrast = 6,
		LowContrast = 7,
		VeryLowContrast = 8,
		ReferenceGamutCompression = 9
	}

	/// <summary>Shared mapping between the saved enum values and shader parameters.</summary>
	public static class ToneMapping
	{
		/// <summary>Bottom of the log2 shaper domain the display LUTs were baked over.</summary>
		public const float LogMin = -12.0f;
		/// <summary>Top of the log2 shaper domain the display LUTs were baked over.</summary>
		public const float LogMax = 12.0f;

		private static readonly ToneMappingLook[] AgXLooks =
		{
			ToneMappingLook.None,
			ToneMappingLook.Punchy,
			ToneMappingLook.Greyscale,
			ToneMappingLook.VeryHighContrast,
			ToneMappingLook.HighContrast,
			ToneMappingLook.MediumHighContrast,
			ToneMappingLook.MediumLowContrast,
			ToneMappingLook.LowContrast,
			ToneMappingLook.VeryLowContrast
		};

		// Blender's "Medium Contrast" is an empty transform, so it is the same as None.
		private static readonly ToneMappingLook[] FilmicLooks =
		{
			ToneMappingLook.None,
			ToneMappingLook.VeryHighContrast,
			ToneMappingLook.HighContrast,
			ToneMappingLook.MediumHighContrast,
			ToneMappingLook.MediumLowContrast,
			ToneMappingLook.LowContrast,
			ToneMappingLook.VeryLowContrast
		};

		private static readonly ToneMappingLook[] AcesLooks =
		{
			ToneMappingLook.None,
			ToneMappingLook.ReferenceGamutCompression
		};

		private static readonly ToneMappingLook[] NoLooks =
		{
			ToneMappingLook.None
		};

		/// <summary>True when the operator is a baked LUT rather than a closed-form curve.</summary>
		public static bool UsesBakedLut(ToneMappingOperator op)
		{
			switch (op)
			{
				case ToneMappingOperator.ACES:
				case ToneMappingOperator.Filmic:
				case ToneMappingOperator.AgX:
				case ToneMappingOperator.ACES2:
					return true;
				default:
					return false;
			}
		}

		public static string OperatorName(ToneMappingOperator op)
		{
			switch (op)
			{
				case ToneMappingOperator.ACES: return "ACES 1.3";
				case ToneMappingOperator.Filmic: return "Filmic";
				case ToneMappingOperator.AgX: return "AgX";
				case ToneMappingOperator.ACES2: return "ACES 2.0";
				case ToneMappingOperator.PBRNeutral: return "PBR Neutral";
				default: return "Standard";
			}
		}

		public static string LookName(ToneMappingLook look)
		{
			switch (look)
			{
				case ToneMappingLook.Punchy: return "Punchy";
				case ToneMappingLook.Greyscale: return "Greyscale";
				case ToneMappingLook.VeryHighContrast: return "Very High Contrast";
				case ToneMappingLook.HighContrast: return "High Contrast";
				case ToneMappingLook.MediumHighContrast: return "Medium High Contrast";
				case ToneMappingLook.MediumLowContrast: return "Medium Low Contrast";
				case ToneMappingLook.LowContrast: return "Low Contrast";
				case ToneMappingLook.VeryLowContrast: return "Very Low Contrast";
				case ToneMappingLook.ReferenceGamutCompression: return "Gamut Compression";
				default: return "None";
			}
		}

		/// <summary>The looks this operator accepts, in menu order.</summary>
		public static ToneMappingLook[] AvailableLooks(ToneMappingOperator op)
		{
			switch (op)
			{
				case ToneMappingOperator.AgX: return AgXLooks;
				case ToneMappingOperator.Filmic: return FilmicLooks;
				case ToneMappingOperator.ACES:
				case ToneMappingOperator.ACES2:
					return AcesLooks;
				default: return NoLooks;
			}
		}

		public static bool SupportsLook(ToneMappingOperator op, ToneMappingLook look)
		{
			ToneMappingLook[] available = AvailableLooks(op);
			for (int i = 0; i < available.Length; i++)
			{
				if (available[i] == look)
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>Falls back to None when the look does not belong to the operator.</summary>
		public static ToneMappingLook SanitizeLook(ToneMappingOperator op, ToneMappingLook look)
		{
			return SupportsLook(op, look) ? look : ToneMappingLook.None;
		}
	}
}
