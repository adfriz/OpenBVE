using System;

namespace LibRender2
{
	/// <summary>Minimal clamp replacing ClampHelper.Clamp (kept dependency-free for net48).</summary>
	internal static class ClampHelper
	{
		public static T Clamp<T>(T value, T min, T max) where T : IComparable<T>
		{
			if (value.CompareTo(min) < 0) return min;
			if (value.CompareTo(max) > 0) return max;
			return value;
		}
	}
}

