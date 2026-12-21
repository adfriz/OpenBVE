using System;
using System.Collections.Generic;
using Silk.NET.Vulkan;

namespace LibRender2.SilkNet
{
	/// <summary>One physical device found by <see cref="VulkanProbe"/>.</summary>
	public sealed class VulkanDeviceInfo
	{
		/// <summary>Device name reported by the driver (e.g. "NVIDIA GeForce RTX 4070").</summary>
		public string Name;
		/// <summary>Device class (discrete GPU, integrated GPU, CPU, ...).</summary>
		public PhysicalDeviceType DeviceType;
		/// <summary><c>apiVersion</c> from the device properties, decoded as "major.minor.patch".</summary>
		public string ApiVersion;
		/// <summary><c>driverVersion</c> from the device properties, decoded as "major.minor.patch".</summary>
		public string DriverVersion;
		/// <summary>Vendor id from the device properties.</summary>
		public uint VendorId;
	}

	/// <summary>
	/// Result of a headless Vulkan capability probe. Never null, never throws: every failure
	/// mode (no loader, no devices, instance creation refused) is reported through
	/// <see cref="Error"/> so callers can log it and carry on with the GL renderer.
	/// </summary>
	public sealed class VulkanProbeResult
	{
		/// <summary>Whether the Vulkan loader library could be loaded at all.</summary>
		public bool LoaderAvailable;
		/// <summary>Loader instance version ("1.x.y"), or null on pre-1.1 loaders.</summary>
		public string LoaderVersion;
		/// <summary>Physical devices, in the order the loader reported them.</summary>
		public readonly List<VulkanDeviceInfo> Devices = new List<VulkanDeviceInfo>();
		/// <summary>What went wrong, or null when the probe completed.</summary>
		public string Error;

		/// <summary>True when a Vulkan renderer could plausibly be attempted on this machine.</summary>
		public bool Usable
		{
			get { return LoaderAvailable && Devices.Count > 0; }
		}

		public override string ToString()
		{
			if (!LoaderAvailable)
			{
				return "unavailable (" + (Error ?? "loader not found") + ")";
			}
			if (Error != null)
			{
				return "loader " + (LoaderVersion ?? "?") + ", probe error: " + Error;
			}
			var parts = new List<string>();
			foreach (VulkanDeviceInfo device in Devices)
			{
				parts.Add(device.Name + " [" + device.DeviceType + ", Vulkan " + device.ApiVersion +
					", driver " + device.DriverVersion + "]");
			}
			return "loader " + (LoaderVersion ?? "?") + ", " + Devices.Count + " device(s): " +
				string.Join("; ", parts.ToArray());
		}
	}

	/// <summary>
	/// Headless Vulkan capability probe built on Silk.NET.Vulkan. This is the first step of
	/// the Vulkan renderer work: it proves the loader and enumerates devices without needing
	/// a window or surface, which keeps it safe to run at startup (and to run on machines
	/// with no Vulkan at all). The future Vulkan renderer gates on <see cref="VulkanProbeResult.Usable"/>.
	/// </summary>
	public static class VulkanProbe
	{
		/// <summary>Decodes a packed Vulkan version (major&lt;&lt;22 | minor&lt;&lt;12 | patch) to "major.minor.patch".</summary>
		public static string DecodeVersion(uint packed)
		{
			return (packed >> 22) + "." + ((packed >> 12) & 0x3FF) + "." + (packed & 0xFFF);
		}

		private static uint MakeVersion(uint major, uint minor, uint patch)
		{
			return (major << 22) | (minor << 12) | patch;
		}

		/// <summary>Runs the probe. Creates and destroys one instance; leaves no state behind.</summary>
		public static VulkanProbeResult Probe()
		{
			var result = new VulkanProbeResult();
			Vk vk = null;
			try
			{
				vk = Vk.GetApi();
				if (vk == null)
				{
					result.Error = "Vk.GetApi returned null";
					return result;
				}
				result.LoaderAvailable = true;

				uint loaderVersion = 0;
				if (vk.EnumerateInstanceVersion(ref loaderVersion) == Result.Success)
				{
					result.LoaderVersion = DecodeVersion(loaderVersion);
				}
				// Pre-1.1 loaders have no vkEnumerateInstanceVersion; they still speak Vulkan 1.0.

				// Ask for 1.1 when the loader supports it, 1.0 otherwise - either is enough
				// to enumerate devices. No layers, extensions, or surface: purely headless.
				uint requestedApi = loaderVersion != 0 && loaderVersion >= MakeVersion(1, 1, 0)
					? MakeVersion(1, 1, 0)
					: MakeVersion(1, 0, 0);

				unsafe
				{
					var applicationInfo = new ApplicationInfo
					{
						SType = StructureType.ApplicationInfo,
						ApiVersion = requestedApi
					};
					// macOS/MoltenVK: portability drivers only enumerate when the instance
					// opts in; the extension is absent on Windows/Linux so this is a no-op there.
					var instanceExtensions = new List<string>();
					bool portabilityEnumeration = HasInstanceExtension(vk, "VK_KHR_portability_enumeration");
					if (portabilityEnumeration)
					{
						instanceExtensions.Add("VK_KHR_portability_enumeration");
					}
					if (HasInstanceExtension(vk, "VK_KHR_get_physical_device_properties2"))
					{
						instanceExtensions.Add("VK_KHR_get_physical_device_properties2");
					}
					string[] extensionArray = instanceExtensions.ToArray();
					byte** extensionNames = extensionArray.Length > 0
						? (byte**)Silk.NET.Core.Native.SilkMarshal.StringArrayToPtr(extensionArray)
						: null;
					var createInfo = new InstanceCreateInfo
					{
						SType = StructureType.InstanceCreateInfo,
						Flags = portabilityEnumeration ? InstanceCreateFlags.EnumeratePortabilityBitKhr : 0,
						PApplicationInfo = &applicationInfo,
						EnabledExtensionCount = (uint)extensionArray.Length,
						PpEnabledExtensionNames = extensionNames
					};
					Instance instance;
					Result createResult = vk.CreateInstance(&createInfo, null, &instance);
					if (extensionNames != null)
					{
						Silk.NET.Core.Native.SilkMarshal.Free((nint)extensionNames);
					}
					if (createResult != Result.Success)
					{
						result.Error = "CreateInstance failed: " + createResult;
						return result;
					}
					try
					{
						EnumerateDevices(vk, instance, result);
					}
					finally
					{
						vk.DestroyInstance(instance, null);
					}
				}
			}
			catch (Exception ex)
			{
				// DllNotFoundException/TypeInitializationException here just means "no Vulkan
				// loader on this machine", which is a normal state to report, not a crash.
				result.Error = ex.GetType().Name + ": " + ex.Message;
			}
			finally
			{
				try
				{
					if (vk != null)
					{
						vk.Dispose();
					}
				}
				catch
				{
					// Disposal must never mask the probe result.
				}
			}
			return result;
		}

		/// <summary>True when the loader advertises the named instance extension.</summary>
		private static unsafe bool HasInstanceExtension(Vk vk, string name)
		{
			uint count = 0;
			Result result = vk.EnumerateInstanceExtensionProperties((byte*)null, &count, null);
			if ((result != Result.Success && result != Result.Incomplete) || count == 0)
			{
				return false;
			}
			var properties = new ExtensionProperties[count];
			fixed (ExtensionProperties* ptr = properties)
			{
				result = vk.EnumerateInstanceExtensionProperties((byte*)null, &count, ptr);
				if (result != Result.Success && result != Result.Incomplete)
				{
					return false;
				}
			}
			foreach (ExtensionProperties property in properties)
			{
				if (Silk.NET.Core.Native.SilkMarshal.PtrToString((IntPtr)property.ExtensionName) == name)
				{
					return true;
				}
			}
			return false;
		}

		private static unsafe void EnumerateDevices(Vk vk, Instance instance, VulkanProbeResult result)
		{
			uint count = 0;
			Result enumResult = vk.EnumeratePhysicalDevices(instance, &count, null);
			if (enumResult != Result.Success || count == 0)
			{
				if (enumResult != Result.Success)
				{
					result.Error = "EnumeratePhysicalDevices failed: " + enumResult;
				}
				return;
			}
			var devices = new PhysicalDevice[count];
			fixed (PhysicalDevice* devicePtr = devices)
			{
				enumResult = vk.EnumeratePhysicalDevices(instance, &count, devicePtr);
				if (enumResult != Result.Success && enumResult != Result.Incomplete)
				{
					result.Error = "EnumeratePhysicalDevices failed: " + enumResult;
					return;
				}
				for (int i = 0; i < count; i++)
				{
					PhysicalDeviceProperties properties = vk.GetPhysicalDeviceProperties(devices[i]);
					result.Devices.Add(new VulkanDeviceInfo
					{
						Name = Silk.NET.Core.Native.SilkMarshal.PtrToString((IntPtr)properties.DeviceName),
						DeviceType = properties.DeviceType,
						ApiVersion = DecodeVersion(properties.ApiVersion),
						DriverVersion = DecodeVersion(properties.DriverVersion),
						VendorId = properties.VendorID
					});
				}
			}
		}
	}
}
