namespace OpenBveApi.Graphics
{
	/// <summary>Ambient-occlusion method used by the compositor pass.</summary>
	public enum AmbientOcclusionMode
	{
		/// <summary>No ambient occlusion; the compositor pass is inactive.</summary>
		Off = 0,
		/// <summary>Ground-truth ambient occlusion (horizon-based sampling).</summary>
		/// <remarks>Kept as 2 so saved aomode values from the SAO/GTAO builds stay valid.</remarks>
		Gtao = 2,
		/// <summary>Ground-truth visibility bitmask ambient occlusion (32-sector masks).</summary>
		Vbao = 3
	}
}
