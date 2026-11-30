namespace OpenBveApi.Graphics
{
	/// <summary>Display transform applied to scene-linear HDR values.</summary>
	public enum ToneMappingOperator
	{
		/// <summary>ACES RRT+ODT fit.</summary>
		ACES = 0,
		/// <summary>Filmic toe-and-shoulder curve.</summary>
		Filmic = 1,
		/// <summary>AgX, as used by Blender (via Filament / three.js).</summary>
		AgX = 2
	}

	/// <summary>View look strength, in the style of Blender's Low/Medium/High contrast looks.</summary>
	public enum ToneMappingContrast
	{
		/// <summary>Flatter highlights and shadows (0.8 exponent around middle grey).</summary>
		Low = 0,
		/// <summary>No contrast look (1.0 exponent).</summary>
		Medium = 1,
		/// <summary>Deeper shadows and brighter highlights (1.25 exponent).</summary>
		High = 2
	}

	/// <summary>Shared mapping between the saved enum values and shader parameters.</summary>
	public static class ToneMapping
	{
		/// <summary>Contrast exponent around middle grey; 1.0 is no look.</summary>
		public static float ContrastValue(ToneMappingContrast contrast)
		{
			switch (contrast)
			{
				case ToneMappingContrast.Low: return 0.8f;
				case ToneMappingContrast.High: return 1.25f;
				default: return 1.0f;
			}
		}
	}
}
