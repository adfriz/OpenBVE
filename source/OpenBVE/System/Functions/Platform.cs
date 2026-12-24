using System.Runtime.InteropServices;

namespace OpenBve
{
	/// <summary>Platform detection for the Silk.NET/GLFW host (replaces OpenTK.Configuration).</summary>
	internal static class Platform
	{
		internal static bool RunningOnWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
		internal static bool RunningOnLinux => RuntimeInformation.IsOSPlatform(OSPlatform.Linux);
		internal static bool RunningOnMacOS => RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
	}
}
