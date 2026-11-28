using System.Collections.Generic;

namespace OpenBveApi.Graphics
{
	/// <summary>Content-authored lights shared with the host renderers.</summary>
	public static class SceneLightRegistry
	{
		private static readonly List<SceneLight> Lights = new List<SceneLight>();
		private static readonly object SyncRoot = new object();

		/// <summary>Registers a content light</summary>
		public static void Add(SceneLight light)
		{
			if (!light.Enabled)
			{
				return;
			}
			lock (SyncRoot)
			{
				Lights.Add(light);
			}
		}

		/// <summary>Removes all registered lights</summary>
		public static void Clear()
		{
			lock (SyncRoot)
			{
				Lights.Clear();
			}
		}

		/// <summary>Replaces the destination list with the registered lights</summary>
		public static void CopyTo(IList<SceneLight> destination)
		{
			if (destination == null)
			{
				return;
			}
			lock (SyncRoot)
			{
				destination.Clear();
				for (int i = 0; i < Lights.Count; i++)
				{
					destination.Add(Lights[i]);
				}
			}
		}
	}
}
