namespace OpenBveApi.Graphics
{
	/// <summary>Ambient-occlusion method used by the compositor pass.</summary>
	public enum AmbientOcclusionMode
	{
		/// <summary>No ambient occlusion; the compositor pass is inactive.</summary>
		Off = 0,
		/// <summary>Scalable ambient occlusion (cheaper spiral sampling).</summary>
		Sao = 1,
		/// <summary>Ground-truth ambient occlusion (horizon-based sampling).</summary>
		Gtao = 2
	}
}
