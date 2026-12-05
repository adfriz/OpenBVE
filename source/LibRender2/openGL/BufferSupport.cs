namespace LibRender2
{
	/// <summary>
	/// Global feature flag for GL 4.4 persistent mapped buffers. Low-level buffer wrappers have no
	/// renderer reference, so this is set once from the detected capabilities in BaseRenderer.Initialize().
	/// </summary>
	public static class BufferSupport
	{
		private static bool persistentMapping;
		private static bool directStateAccess;

		public static bool PersistentMapping
		{
			get { return persistentMapping; }
		}

		/// <summary>True when named buffer operations (GL 4.5) are available.</summary>
		public static bool DirectStateAccess
		{
			get { return directStateAccess; }
		}

		public static void Configure(GlCapabilities capabilities)
		{
			persistentMapping = capabilities != null && capabilities.SupportsPersistentMapping;
			directStateAccess = capabilities != null && capabilities.SupportsDirectStateAccess;
		}
	}
}
