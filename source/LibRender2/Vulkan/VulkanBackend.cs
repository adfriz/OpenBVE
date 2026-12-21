using System;
using System.Collections.Generic;
using Silk.NET.Core.Native;
using Silk.NET.Maths;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;
using Silk.NET.Windowing;
using Texture = OpenBveApi.Textures.Texture;
using PixelFormat = OpenBveApi.Textures.PixelFormat;
using SkiaSharp;

namespace LibRender2.Vulkan
{
	/// <summary>
	/// Minimal real Vulkan backend (Phase 5, first slice): instance, surface from the
	/// Silk window, physical/logical device, swapchain, renderpass and — when SPIR-V
	/// is available (<see cref="TriangleShaders.Available"/>) — a generated-vertex
	/// triangle pipeline. Presents clear-color (plus triangle) frames.
	/// This is deliberately NOT wired into BaseRenderer's scene rendering yet: the
	/// GL renderer remains active; this backend is exercised only behind the
	/// OPENBVE_VULKAN=1 flag / --vulkan-test until the full renderer lands.
	/// Any failure returns null from <see cref="TryCreate"/> (GL fallback), never throws.
	/// Pattern follows the Silk.NET Vulkan tutorial (dfkeenan/SilkVulkanTutorial).
	/// </summary>
	public sealed class VulkanBackend : IDisposable
	{
		private const string SwapchainExtensionName = "VK_KHR_swapchain";

		private readonly IWindow window;
		private readonly Action<string> log;
		private Vk vk;
		private Instance instance;
		private KhrSurface khrSurface;
		private KhrSwapchain khrSwapchain;
		private SurfaceKHR surface;
		private PhysicalDevice physicalDevice;
		private Device device;
		private Queue queue;
		private uint queueFamily;
		private SwapchainKHR swapchain;
		private Image[] swapchainImages;
		private ImageView[] swapchainViews;
		private Framebuffer[] framebuffers;
		private Format swapchainFormat;
		private Extent2D swapchainExtent;
		private RenderPass renderPass;
		private PipelineLayout pipelineLayout;
		private Pipeline graphicsPipeline;
		private Image depthImage;
		private DeviceMemory depthMemory;
		private ImageView depthView;
		private Format depthFormat;
		private sealed class TextureSlot
		{
			public Image Image;
			public DeviceMemory Memory;
			public ImageView View;
			public DescriptorSet Set;
		}

		private readonly System.Collections.Generic.List<TextureSlot> textureSlots = new System.Collections.Generic.List<TextureSlot>();
		private Sampler textureSampler;
		private DescriptorSetLayout descriptorLayout;
		private DescriptorPool descriptorPool;
		private int[] meshGroupStarts;
		private int[] meshGroupCounts;
		private int[] meshGroupSlots;
		private Silk.NET.Vulkan.Buffer dynamicBuffer;
		private DeviceMemory dynamicMemory;
		private int dynamicVertexCount;
		private int[] dynamicGroupStarts;
		private int[] dynamicGroupCounts;
		private int[] dynamicGroupSlots;
		private PipelineLayout meshLayout;
		private Pipeline meshPipeline;
		private Pipeline meshBlendPipeline;
		private Pipeline meshAddPipeline;
		private SoupGroupBlendMode[] meshGroupBlendModes;
		private SoupGroupBlendMode[] dynamicGroupBlendModes;
		private Silk.NET.Vulkan.Buffer vertexBuffer;
		private DeviceMemory vertexMemory;
		private int meshVertexCount;
		private readonly float[] mvpColumnMajor = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
		private readonly float[] pushData = new float[24];
		private CommandPool commandPool;
		private CommandBuffer commandBuffer;
		private Semaphore imageAvailableSemaphore;
		private Semaphore renderFinishedSemaphore;
		private Fence inFlightFence;
		private bool disposed;

		/// <summary>Physical device name in use, for logs.</summary>
		public string DeviceName { get; private set; }

		/// <summary>Whether the SPIR-V triangle pipeline was created.</summary>
		public bool TriangleAvailable { get; private set; }

		/// <summary>Whether the mesh pipeline (vertex attributes + push-constant MVP) was created.</summary>
		public bool MeshPipelineAvailable { get; private set; }

		/// <summary>Vertices in the currently uploaded mesh buffer (0 = none).</summary>
		public int MeshVertexCount
		{
			get { return meshVertexCount; }
		}

		/// <summary>Current MVP in column-major form (diagnostics).</summary>
		public float[] DebugMvpColumnMajor
		{
			get { return (float[])mvpColumnMajor.Clone(); }
		}

		/// <summary>Sets the MVP matrix (column-major, as GLSL push constants expect) pushed each frame.</summary>
		public void SetMvpColumnMajor(System.ReadOnlySpan<float> value)
		{
			if (value.Length != 16)
			{
				throw new ArgumentException("MVP must have exactly 16 floats.", nameof(value));
			}
			value.CopyTo(mvpColumnMajor);
		}

		// Fog push-constant state: camera position (soup/renderer space, matching the
		// world positions in the vertex buffer), fog RGB, and exponential density.
		private float fogColorR = 0.6f;
		private float fogColorG = 0.7f;
		private float fogColorB = 0.85f;
		private float fogDensity = 0.0002f;
		private float fogCamX;
		private float fogCamY;
		private float fogCamZ;

		/// <summary>Sets fog parameters pushed each frame. Density is exp-fog per meter;
		/// 0 disables. Camera position must be in the same space as the uploaded vertices.</summary>
		public void SetFog(float camX, float camY, float camZ, float r, float g, float b, float density)
		{
			fogCamX = camX;
			fogCamY = camY;
			fogCamZ = camZ;
			fogColorR = r;
			fogColorG = g;
			fogColorB = b;
			fogDensity = density;
		}

		private VulkanBackend(IWindow window, Action<string> log)
		{
			this.window = window;
			this.log = log;
		}

		/// <summary>Whether the caller asked for Vulkan via OPENBVE_VULKAN=1.</summary>
		public static bool IsRequested()
		{
			string value = Environment.GetEnvironmentVariable("OPENBVE_VULKAN");
			return value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
		}

		private void Log(string message)
		{
			try { log?.Invoke(message); } catch { }
		}

		/// <summary>Creates the backend over the window's VkSurface, or returns null (GL fallback) on any failure.</summary>
		public static VulkanBackend TryCreate(IWindow window, Action<string> log = null)
		{
			if (window == null || window.VkSurface == null)
			{
				log?.Invoke("[Vulkan] backend unavailable: window has no VkSurface (was it created with a Vulkan GraphicsAPI?).");
				return null;
			}
			VulkanBackend backend = new VulkanBackend(window, log);
			try
			{
				backend.CreateInstance();
				backend.CreateSurface();
				if (!backend.PickPhysicalDevice())
				{
					backend.Dispose();
					return null;
				}
				backend.CreateLogicalDevice();
				backend.CreateSyncObjects();
				backend.CreateCommandObjects();
				backend.CreateTextureResources();
				backend.CreateSwapchainResources();
				backend.Log("[Vulkan] backend ready on " + backend.DeviceName + ", swapchain " +
					backend.swapchainExtent.Width + "x" + backend.swapchainExtent.Height +
					(backend.TriangleAvailable ? ", triangle pipeline active." : ", clear-only (no SPIR-V)."));
				return backend;
			}
			catch (Exception ex)
			{
				backend.Log("[Vulkan] backend creation failed, falling back to GL: " + ex.GetType().Name + ": " + ex.Message);
				try { backend.Dispose(); } catch { }
				return null;
			}
		}

		private unsafe void CreateInstance()
		{
			vk = Vk.GetApi();
			if (vk == null)
			{
				throw new InvalidOperationException("Vk.GetApi returned null (no Vulkan loader).");
			}
			// Vulkan has no core/compatibility profile split like GL — the spec version
			// is the analogue. Request the newest core version the driver grants
			// (1.3 preferred), falling back down; feature use stays at the 1.0/1.1
			// core level either way, so older drivers keep working.
			ApplicationInfo appInfo = new ApplicationInfo
			{
				SType = StructureType.ApplicationInfo,
				ApiVersion = Vk.Version13
			};
			byte** extensionPtr = window.VkSurface.GetRequiredExtensions(out uint extensionCount);
			List<string> extensions = new List<string>(SilkMarshal.PtrToStringArray((nint)extensionPtr, (int)extensionCount));
			// macOS/MoltenVK: the loader hides portability drivers (MoltenVK) unless the
			// instance opts in. Harmless on Windows/Linux, where the extension is absent.
			bool portabilityEnumeration = HasInstanceExtension("VK_KHR_portability_enumeration");
			if (portabilityEnumeration)
			{
				extensions.Add("VK_KHR_portability_enumeration");
			}
			// Required alongside portability enumeration on Vulkan 1.0 drivers (MoltenVK).
			if (HasInstanceExtension("VK_KHR_get_physical_device_properties2"))
			{
				extensions.Add("VK_KHR_get_physical_device_properties2");
			}
			string[] extensionArray = extensions.ToArray();
			InstanceCreateInfo createInfo = new InstanceCreateInfo
			{
				SType = StructureType.InstanceCreateInfo,
				Flags = portabilityEnumeration ? InstanceCreateFlags.EnumeratePortabilityBitKhr : 0,
				PApplicationInfo = &appInfo,
				EnabledExtensionCount = (uint)extensionArray.Length,
				PpEnabledExtensionNames = extensionArray.Length > 0 ? (byte**)SilkMarshal.StringArrayToPtr(extensionArray) : null
			};
			try
			{
				if (portabilityEnumeration)
				{
					Log("[Vulkan] portability enumeration enabled (MoltenVK/macOS path).");
				}
				uint[] versions = { Vk.Version13, Vk.Version12, Vk.Version11, Vk.Version10 };
				uint granted = 0;
				foreach (uint version in versions)
				{
					appInfo.ApiVersion = version;
					if (vk.CreateInstance(in createInfo, null, out instance) == Result.Success)
					{
						granted = version;
						break;
					}
				}
				if (granted == 0)
				{
					throw new InvalidOperationException("CreateInstance failed at every API version (1.3-1.0).");
				}
				Log("[Vulkan] instance created at API " + (granted >> 22) + "." + ((granted >> 12) & 0x3ff) + "." + (granted & 0xfff) + ".");
			}
			finally
			{
				if (createInfo.PpEnabledExtensionNames != null)
				{
					SilkMarshal.Free((nint)createInfo.PpEnabledExtensionNames);
				}
			}
		}

		private unsafe void CreateSurface()
		{
			if (!vk.TryGetInstanceExtension(instance, out khrSurface))
			{
				throw new InvalidOperationException("VK_KHR_surface instance extension not found.");
			}
			surface = window.VkSurface.Create<AllocationCallbacks>(instance.ToHandle(), null).ToSurface();
			if (surface.Handle == 0)
			{
				throw new InvalidOperationException("VkSurface.Create returned a null surface.");
			}
		}

		private unsafe bool FindQueueFamily(PhysicalDevice candidate, out uint family)
		{
			uint count = 0;
			vk.GetPhysicalDeviceQueueFamilyProperties(candidate, &count, null);
			QueueFamilyProperties[] families = new QueueFamilyProperties[count];
			fixed (QueueFamilyProperties* ptr = families)
			{
				vk.GetPhysicalDeviceQueueFamilyProperties(candidate, &count, ptr);
			}
			for (uint i = 0; i < families.Length; i++)
			{
				if ((families[i].QueueFlags & QueueFlags.GraphicsBit) == 0)
				{
					continue;
				}
				Silk.NET.Core.Bool32 presentSupport = default(Silk.NET.Core.Bool32);
				khrSurface.GetPhysicalDeviceSurfaceSupport(candidate, i, surface, &presentSupport);
				if (presentSupport)
				{
					family = i;
					return true;
				}
			}
			family = 0;
			return false;
		}

		private unsafe bool PickPhysicalDevice()
		{
			System.Collections.Generic.IReadOnlyCollection<PhysicalDevice> devices = vk.GetPhysicalDevices(instance);
			PhysicalDevice best = default(PhysicalDevice);
			uint bestFamily = 0;
			string bestName = null;
			foreach (PhysicalDevice candidate in devices)
			{
				uint family;
				if (!FindQueueFamily(candidate, out family))
				{
					continue;
				}
				if (!SupportsSwapchain(candidate))
				{
					continue;
				}
				PhysicalDeviceProperties props = vk.GetPhysicalDeviceProperties(candidate);
				string name = SilkMarshal.PtrToString((nint)props.DeviceName);
				// Prefer discrete GPUs, then integrated, then anything else.
				int score = props.DeviceType == PhysicalDeviceType.DiscreteGpu ? 2
					: props.DeviceType == PhysicalDeviceType.IntegratedGpu ? 1 : 0;
				int bestScore = bestName == null ? -1
					: vk.GetPhysicalDeviceProperties(best).DeviceType == PhysicalDeviceType.DiscreteGpu ? 2
					: vk.GetPhysicalDeviceProperties(best).DeviceType == PhysicalDeviceType.IntegratedGpu ? 1 : 0;
				if (score > bestScore)
				{
					best = candidate;
					bestFamily = family;
					bestName = name;
					if (score == 2)
					{
						break;
					}
				}
			}
			if (bestName == null)
			{
				Log("[Vulkan] backend unavailable: no physical device with a graphics+present queue and VK_KHR_swapchain.");
				return false;
			}
			physicalDevice = best;
			queueFamily = bestFamily;
			DeviceName = bestName;
			return true;
		}

		/// <summary>True when the loader advertises the named instance extension.</summary>
		private unsafe bool HasInstanceExtension(string name)
		{
			uint count = 0;
			Result result = vk.EnumerateInstanceExtensionProperties((byte*)null, &count, null);
			if ((result != Result.Success && result != Result.Incomplete) || count == 0)
			{
				return false;
			}
			ExtensionProperties[] properties = new ExtensionProperties[count];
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
				if (SilkMarshal.PtrToString((nint)property.ExtensionName) == name)
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>True when the physical device advertises the named device extension.</summary>
		private unsafe bool HasDeviceExtension(PhysicalDevice candidate, string name)
		{
			uint count = 0;
			Result result = vk.EnumerateDeviceExtensionProperties(candidate, (byte*)null, &count, null);
			if ((result != Result.Success && result != Result.Incomplete) || count == 0)
			{
				return false;
			}
			ExtensionProperties[] extensions = new ExtensionProperties[count];
			fixed (ExtensionProperties* ptr = extensions)
			{
				result = vk.EnumerateDeviceExtensionProperties(candidate, (byte*)null, &count, ptr);
				if (result != Result.Success && result != Result.Incomplete)
				{
					return false;
				}
			}
			foreach (ExtensionProperties extension in extensions)
			{
				if (SilkMarshal.PtrToString((nint)extension.ExtensionName) == name)
				{
					return true;
				}
			}
			return false;
		}

		private unsafe bool SupportsSwapchain(PhysicalDevice candidate)
		{
			return HasDeviceExtension(candidate, SwapchainExtensionName);
		}

		private unsafe void CreateLogicalDevice()
		{
			// KhrSwapchain is acquired after device creation (TryGetDeviceExtension
			// on the logical device, per Silk 2.23 signatures).
			float priority = 1.0f;
			DeviceQueueCreateInfo queueInfo = new DeviceQueueCreateInfo
			{
				SType = StructureType.DeviceQueueCreateInfo,
				QueueFamilyIndex = queueFamily,
				QueueCount = 1,
				PQueuePriorities = &priority
			};
			PhysicalDeviceFeatures features = new PhysicalDeviceFeatures();
			List<string> extensionList = new List<string> { SwapchainExtensionName };
			// MoltenVK advertises portability_subset and requires it to be enabled when present.
			if (HasDeviceExtension(physicalDevice, "VK_KHR_portability_subset"))
			{
				extensionList.Add("VK_KHR_portability_subset");
			}
			string[] extensions = extensionList.ToArray();
			DeviceCreateInfo createInfo = new DeviceCreateInfo
			{
				SType = StructureType.DeviceCreateInfo,
				QueueCreateInfoCount = 1,
				PQueueCreateInfos = &queueInfo,
				PEnabledFeatures = &features,
				EnabledExtensionCount = (uint)extensions.Length,
				PpEnabledExtensionNames = (byte**)SilkMarshal.StringArrayToPtr(extensions)
			};
			try
			{
				if (vk.CreateDevice(physicalDevice, in createInfo, null, out device) != Result.Success)
				{
					throw new InvalidOperationException("CreateDevice failed.");
				}
			}
			finally
			{
				SilkMarshal.Free((nint)createInfo.PpEnabledExtensionNames);
			}
			if (!vk.TryGetDeviceExtension(instance, device, out khrSwapchain))
			{
				throw new InvalidOperationException("VK_KHR_swapchain device extension functions unavailable.");
			}
			queue = vk.GetDeviceQueue(device, queueFamily, 0);
		}

		private unsafe void CreateSyncObjects()
		{
			SemaphoreCreateInfo semaphoreInfo = new SemaphoreCreateInfo { SType = StructureType.SemaphoreCreateInfo };
			FenceCreateInfo fenceInfo = new FenceCreateInfo { SType = StructureType.FenceCreateInfo, Flags = FenceCreateFlags.SignaledBit };
			if (vk.CreateSemaphore(device, in semaphoreInfo, null, out imageAvailableSemaphore) != Result.Success ||
			    vk.CreateSemaphore(device, in semaphoreInfo, null, out renderFinishedSemaphore) != Result.Success ||
			    vk.CreateFence(device, in fenceInfo, null, out inFlightFence) != Result.Success)
			{
				throw new InvalidOperationException("CreateSemaphore/CreateFence failed.");
			}
		}

		private unsafe void CreateCommandObjects()
		{
			CommandPoolCreateInfo poolInfo = new CommandPoolCreateInfo
			{
				SType = StructureType.CommandPoolCreateInfo,
				Flags = CommandPoolCreateFlags.ResetCommandBufferBit,
				QueueFamilyIndex = queueFamily
			};
			if (vk.CreateCommandPool(device, in poolInfo, null, out commandPool) != Result.Success)
			{
				throw new InvalidOperationException("CreateCommandPool failed.");
			}
			CommandBufferAllocateInfo allocInfo = new CommandBufferAllocateInfo
			{
				SType = StructureType.CommandBufferAllocateInfo,
				CommandPool = commandPool,
				Level = CommandBufferLevel.Primary,
				CommandBufferCount = 1
			};
			if (vk.AllocateCommandBuffers(device, in allocInfo, out commandBuffer) != Result.Success)
			{
				throw new InvalidOperationException("AllocateCommandBuffers failed.");
			}
		}

		private SurfaceFormatKHR ChooseSurfaceFormat(SurfaceFormatKHR[] available)
		{
			foreach (SurfaceFormatKHR format in available)
			{
				if (format.Format == Format.B8G8R8A8Srgb && format.ColorSpace == ColorSpaceKHR.SpaceSrgbNonlinearKhr)
				{
					return format;
				}
			}
			return available[0];
		}

		private Extent2D ChooseExtent(SurfaceCapabilitiesKHR caps)
		{
			if (caps.CurrentExtent.Width != uint.MaxValue)
			{
				return caps.CurrentExtent;
			}
			Extent2D extent = new Extent2D
			{
				Width = (uint)Math.Max(caps.MinImageExtent.Width, Math.Min(caps.MaxImageExtent.Width, (uint)window.Size.X)),
				Height = (uint)Math.Max(caps.MinImageExtent.Height, Math.Min(caps.MaxImageExtent.Height, (uint)window.Size.Y))
			};
			return extent;
		}

		private unsafe void CreateSwapchainResources()
		{
			khrSurface.GetPhysicalDeviceSurfaceCapabilities(physicalDevice, surface, out SurfaceCapabilitiesKHR caps);
			uint formatCount = 0;
			khrSurface.GetPhysicalDeviceSurfaceFormats(physicalDevice, surface, ref formatCount, null);
			SurfaceFormatKHR[] formats = new SurfaceFormatKHR[formatCount];
			fixed (SurfaceFormatKHR* ptr = formats)
			{
				khrSurface.GetPhysicalDeviceSurfaceFormats(physicalDevice, surface, ref formatCount, ptr);
			}
			if (formats.Length == 0)
			{
				throw new InvalidOperationException("No surface formats advertised.");
			}
			SurfaceFormatKHR surfaceFormat = ChooseSurfaceFormat(formats);
			Extent2D extent = ChooseExtent(caps);
			uint imageCount = caps.MinImageCount + 1;
			if (caps.MaxImageCount > 0 && imageCount > caps.MaxImageCount)
			{
				imageCount = caps.MaxImageCount;
			}
			SwapchainCreateInfoKHR createInfo = new SwapchainCreateInfoKHR
			{
				SType = StructureType.SwapchainCreateInfoKhr,
				Surface = surface,
				MinImageCount = imageCount,
				ImageFormat = surfaceFormat.Format,
				ImageColorSpace = surfaceFormat.ColorSpace,
				ImageExtent = extent,
				ImageArrayLayers = 1,
				ImageUsage = ImageUsageFlags.ColorAttachmentBit,
				ImageSharingMode = SharingMode.Exclusive,
				PreTransform = caps.CurrentTransform,
				CompositeAlpha = CompositeAlphaFlagsKHR.OpaqueBitKhr,
				PresentMode = PresentModeKHR.FifoKhr,
				Clipped = true,
				OldSwapchain = default(SwapchainKHR)
			};
			if (khrSwapchain.CreateSwapchain(device, in createInfo, null, out swapchain) != Result.Success)
			{
				throw new InvalidOperationException("CreateSwapchain failed.");
			}
			swapchainFormat = surfaceFormat.Format;
			swapchainExtent = extent;
			uint actualCount = imageCount;
			khrSwapchain.GetSwapchainImages(device, swapchain, ref actualCount, null);
			swapchainImages = new Image[actualCount];
			fixed (Image* ptr = swapchainImages)
			{
				khrSwapchain.GetSwapchainImages(device, swapchain, ref actualCount, ptr);
			}
			CreateImageViews();
			CreateDepthResources();
			CreateRenderPass();
			CreateFramebuffers();
			TriangleAvailable = TriangleShaders.Available && CreateTrianglePipeline();
			MeshPipelineAvailable = MeshShaders.Available && CreateMeshPipeline(SoupGroupBlendMode.Opaque, out meshPipeline);
			if (MeshPipelineAvailable && MeshShaders.FragmentBlendSpv.Length > 0 && !CreateMeshPipeline(SoupGroupBlendMode.Blend, out meshBlendPipeline))
			{
				Log("[Vulkan] blend mesh pipeline failed (translucent groups fall back to opaque pipeline).");
				meshBlendPipeline = default(Pipeline);
			}
			if (MeshPipelineAvailable && MeshShaders.FragmentAddSpv.Length > 0 && !CreateMeshPipeline(SoupGroupBlendMode.Additive, out meshAddPipeline))
			{
				Log("[Vulkan] additive mesh pipeline failed (glow groups fall back to blend pipeline).");
				meshAddPipeline = default(Pipeline);
			}
			Log("[Vulkan] pipelines: triangle=" + TriangleAvailable + ", mesh=" + MeshPipelineAvailable +
				", blend=" + (meshBlendPipeline.Handle != 0) + ", additive=" + (meshAddPipeline.Handle != 0) + ".");
		}

		private unsafe void CreateImageViews()
		{
			swapchainViews = new ImageView[swapchainImages.Length];
			for (int i = 0; i < swapchainImages.Length; i++)
			{
				ImageViewCreateInfo info = new ImageViewCreateInfo
				{
					SType = StructureType.ImageViewCreateInfo,
					Image = swapchainImages[i],
					ViewType = ImageViewType.Type2D,
					Format = swapchainFormat,
					Components = new ComponentMapping
					{
						R = ComponentSwizzle.Identity,
						G = ComponentSwizzle.Identity,
						B = ComponentSwizzle.Identity,
						A = ComponentSwizzle.Identity
					},
					SubresourceRange = new ImageSubresourceRange
					{
						AspectMask = ImageAspectFlags.ColorBit,
						BaseMipLevel = 0,
						LevelCount = 1,
						BaseArrayLayer = 0,
						LayerCount = 1
					}
				};
				if (vk.CreateImageView(device, in info, null, out swapchainViews[i]) != Result.Success)
				{
					throw new InvalidOperationException("CreateImageView failed.");
				}
			}
		}

		private unsafe void CreateImage(uint width, uint height, Format format, ImageUsageFlags usage, out Image image, out DeviceMemory memory, uint mipLevels = 1)
		{
			ImageCreateInfo info = new ImageCreateInfo
			{
				SType = StructureType.ImageCreateInfo,
				ImageType = ImageType.Type2D,
				Format = format,
				Extent = new Extent3D { Width = width, Height = height, Depth = 1 },
				MipLevels = mipLevels,
				ArrayLayers = 1,
				Samples = SampleCountFlags.Count1Bit,
				Tiling = ImageTiling.Optimal,
				Usage = usage,
				SharingMode = SharingMode.Exclusive,
				InitialLayout = ImageLayout.Undefined
			};
			if (vk.CreateImage(device, in info, null, out image) != Result.Success)
			{
				throw new InvalidOperationException("CreateImage failed.");
			}
			MemoryRequirements requirements;
			vk.GetImageMemoryRequirements(device, image, out requirements);
			MemoryAllocateInfo memInfo = new MemoryAllocateInfo
			{
				SType = StructureType.MemoryAllocateInfo,
				AllocationSize = requirements.Size,
				MemoryTypeIndex = FindMemoryType(requirements.MemoryTypeBits, MemoryPropertyFlags.DeviceLocalBit)
			};
			if (vk.AllocateMemory(device, in memInfo, null, out memory) != Result.Success)
			{
				vk.DestroyImage(device, image, null);
				throw new InvalidOperationException("AllocateMemory (image) failed.");
			}
			vk.BindImageMemory(device, image, memory, 0);
		}

		private unsafe ImageView CreateImageView(Image image, Format format, ImageAspectFlags aspect, uint levelCount = 1)
		{
			ImageViewCreateInfo info = new ImageViewCreateInfo
			{
				SType = StructureType.ImageViewCreateInfo,
				Image = image,
				ViewType = ImageViewType.Type2D,
				Format = format,
				Components = new ComponentMapping
				{
					R = ComponentSwizzle.Identity,
					G = ComponentSwizzle.Identity,
					B = ComponentSwizzle.Identity,
					A = ComponentSwizzle.Identity
				},
				SubresourceRange = new ImageSubresourceRange
				{
					AspectMask = aspect,
					BaseMipLevel = 0,
					LevelCount = levelCount,
					BaseArrayLayer = 0,
					LayerCount = 1
				}
			};
			ImageView view;
			if (vk.CreateImageView(device, in info, null, out view) != Result.Success)
			{
				throw new InvalidOperationException("CreateImageView failed.");
			}
			return view;
		}

		private void CreateDepthResources()
		{
			Format[] candidates = { Format.D32Sfloat, Format.D24UnormS8Uint };
			depthFormat = Format.Undefined;
			foreach (Format candidate in candidates)
			{
				FormatProperties props = vk.GetPhysicalDeviceFormatProperties(physicalDevice, candidate);
				if ((props.OptimalTilingFeatures & FormatFeatureFlags.DepthStencilAttachmentBit) != 0)
				{
					depthFormat = candidate;
					break;
				}
			}
			if (depthFormat == Format.Undefined)
			{
				throw new InvalidOperationException("No supported depth format.");
			}
			CreateImage(swapchainExtent.Width, swapchainExtent.Height, depthFormat,
				ImageUsageFlags.DepthStencilAttachmentBit, out depthImage, out depthMemory);
			depthView = CreateImageView(depthImage, depthFormat, ImageAspectFlags.DepthBit);
		}

		private unsafe void CreateTextureResources()
		{
			DescriptorSetLayoutBinding binding = new DescriptorSetLayoutBinding
			{
				Binding = 0,
				DescriptorType = DescriptorType.CombinedImageSampler,
				DescriptorCount = 1,
				StageFlags = ShaderStageFlags.FragmentBit
			};
			DescriptorSetLayoutCreateInfo layoutInfo = new DescriptorSetLayoutCreateInfo
			{
				SType = StructureType.DescriptorSetLayoutCreateInfo,
				BindingCount = 1,
				PBindings = &binding
			};
			if (vk.CreateDescriptorSetLayout(device, in layoutInfo, null, out descriptorLayout) != Result.Success)
			{
				throw new InvalidOperationException("CreateDescriptorSetLayout failed.");
			}
			DescriptorPoolSize poolSize = new DescriptorPoolSize
			{
				Type = DescriptorType.CombinedImageSampler,
				DescriptorCount = 256
			};
			DescriptorPoolCreateInfo poolInfo = new DescriptorPoolCreateInfo
			{
				SType = StructureType.DescriptorPoolCreateInfo,
				PoolSizeCount = 1,
				PPoolSizes = &poolSize,
				MaxSets = 256
			};
			if (vk.CreateDescriptorPool(device, in poolInfo, null, out descriptorPool) != Result.Success)
			{
				throw new InvalidOperationException("CreateDescriptorPool failed.");
			}
			TextureSlot slot0 = new TextureSlot();
			slot0.Set = AllocateDescriptorSet();
			textureSlots.Add(slot0);
			SamplerCreateInfo samplerInfo = new SamplerCreateInfo
			{
				SType = StructureType.SamplerCreateInfo,
				MagFilter = Filter.Linear,
				MinFilter = Filter.Linear,
				MipmapMode = SamplerMipmapMode.Linear,
				// Repeat: ground/track/etc. materials tile with UVs far outside [0,1]
				// (GL WrapMode.Repeat); ClampToEdge smeared edge texels into streaks.
				// Materials with in-range UVs are unaffected. (Per-material MirroredRepeat
				// is not distinguished yet — soup groups by texture only.)
				AddressModeU = SamplerAddressMode.Repeat,
				AddressModeV = SamplerAddressMode.Repeat,
				AddressModeW = SamplerAddressMode.Repeat,
				MipLodBias = 0,
				AnisotropyEnable = false,
				MaxAnisotropy = 1,
				CompareEnable = false,
				MinLod = 0,
				// Clamped by each view's level count at sample time, so one shared
				// sampler serves both 1-level (placeholder) and mipmapped textures.
				MaxLod = 32,
				BorderColor = BorderColor.IntOpaqueBlack,
				UnnormalizedCoordinates = false
			};
			if (vk.CreateSampler(device, in samplerInfo, null, out textureSampler) != Result.Success)
			{
				throw new InvalidOperationException("CreateSampler failed.");
			}
			// 1x1 opaque white placeholder so the mesh pipeline is valid before UploadTexture.
			UploadTextureRgba(new byte[] { 255, 255, 255, 255 }, 1, 1, 0);
		}

		private unsafe DescriptorSet AllocateDescriptorSet()
		{
			DescriptorSetLayout layoutCopy = descriptorLayout;
			DescriptorSetAllocateInfo allocInfo = new DescriptorSetAllocateInfo
			{
				SType = StructureType.DescriptorSetAllocateInfo,
				DescriptorPool = descriptorPool,
				DescriptorSetCount = 1,
				PSetLayouts = &layoutCopy
			};
			DescriptorSet allocatedSet;
			Result result = vk.AllocateDescriptorSets(device, in allocInfo, &allocatedSet);
			if (result != Result.Success)
			{
				throw new InvalidOperationException("AllocateDescriptorSets failed.");
			}
			return allocatedSet;
		}

		/// <summary>Allocates a fresh texture slot (descriptor set), returning its index or -1 on failure.</summary>
		private int AllocateTextureSlot()
		{
			TextureSlot slot = new TextureSlot();
			try
			{
				slot.Set = AllocateDescriptorSet();
			}
			catch (Exception ex)
			{
				Log("[Vulkan] texture slot allocation failed: " + ex.Message);
				return -1;
			}
			textureSlots.Add(slot);
			return textureSlots.Count - 1;
		}

		/// <summary>Adds a new texture slot from encoded image bytes (PNG/BMP/JPG). Returns the slot index, or -1 on failure. Slot 0 is the placeholder/single-texture slot.</summary>
		public int AddTextureEncoded(byte[] encoded)
		{
			byte[] rgba;
			uint w;
			uint h;
			if (!DecodeRgba(encoded, out rgba, out w, out h))
			{
				return -1;
			}
			int index = AllocateTextureSlot();
			if (index < 0)
			{
				return -1;
			}
			return UploadTextureRgba(rgba, w, h, index) ? index : -1;
		}

		/// <summary>Adds a texture slot from an OpenBveApi texture's already-processed pixels
		/// (<see cref="Texture.Bytes"/>: parameters applied — clip region, color key to alpha,
		/// transparency texture — rows top-down, the same data the GL path uploads). Formats
		/// are expanded to RGBA here. Returns the slot index, or -1 on failure.</summary>
		public int AddTextureFromTexture(Texture texture)
		{
			byte[] rgba;
			uint w;
			uint h;
			if (!TryConvertTextureToRgba(texture, out rgba, out w, out h))
			{
				return -1;
			}
			int index = AllocateTextureSlot();
			if (index < 0)
			{
				return -1;
			}
			return UploadTextureRgba(rgba, w, h, index) ? index : -1;
		}

		private bool TryConvertTextureToRgba(Texture texture, out byte[] rgba, out uint width, out uint height)
		{
			rgba = null;
			width = 0;
			height = 0;
			if (texture == null)
			{
				return false;
			}
			// Path-registered texture handles carry no Size/Bytes of their own; the
			// decoded texture captured at registration (parameters already applied,
			// exactly what the GL TextureManager uploads) holds the real pixels.
			Texture source = texture.DecodedTexture ?? texture;
			int w = source.Width;
			int h = source.Height;
			if (w <= 0 || h <= 0)
			{
				return false;
			}
			width = (uint)w;
			height = (uint)h;
			byte[] src;
			try
			{
				src = source.Bytes;
			}
			catch
			{
				return false;
			}
			if (src == null)
			{
				return false;
			}
			int pixels = w * h;
			try
			{
				switch (source.PixelFormat)
				{
					case PixelFormat.RGBAlpha:
						if (src.Length < pixels * 4)
						{
							return false;
						}
						rgba = src.Length == pixels * 4 ? src : new byte[pixels * 4];
						if (rgba != src)
						{
							System.Array.Copy(src, rgba, pixels * 4);
						}
						return true;
					case PixelFormat.RGB:
						if (src.Length < pixels * 3)
						{
							return false;
						}
						rgba = new byte[pixels * 4];
						for (int i = 0, j = 0; i < pixels * 3; i += 3, j += 4)
						{
							rgba[j] = src[i];
							rgba[j + 1] = src[i + 1];
							rgba[j + 2] = src[i + 2];
							rgba[j + 3] = 255;
						}
						return true;
					case PixelFormat.GrayscaleAlpha:
						if (src.Length < pixels * 2)
						{
							return false;
						}
						rgba = new byte[pixels * 4];
						for (int i = 0, j = 0; i < pixels * 2; i += 2, j += 4)
						{
							rgba[j] = src[i];
							rgba[j + 1] = src[i];
							rgba[j + 2] = src[i];
							rgba[j + 3] = src[i + 1];
						}
						return true;
					case PixelFormat.Grayscale:
						if (src.Length < pixels)
						{
							return false;
						}
						rgba = new byte[pixels * 4];
						for (int i = 0, j = 0; i < pixels; i++, j += 4)
						{
							rgba[j] = src[i];
							rgba[j + 1] = src[i];
							rgba[j + 2] = src[i];
							rgba[j + 3] = 255;
						}
						return true;
					case PixelFormat.Paletted:
						rgba = new byte[pixels * 4];
						for (int i = 0, j = 0; i < pixels; i++, j += 4)
						{
							int idx = i < src.Length ? src[i] & 0xFF : 0;
							if (source.Palette32 != null && idx < source.Palette32.Length)
							{
								OpenBveApi.Colors.Color32 c = source.Palette32[idx];
								rgba[j] = c.R;
								rgba[j + 1] = c.G;
								rgba[j + 2] = c.B;
								rgba[j + 3] = c.A;
							}
							else if (source.Palette != null && idx < source.Palette.Length)
							{
								OpenBveApi.Colors.Color24 c = source.Palette[idx];
								rgba[j] = c.R;
								rgba[j + 1] = c.G;
								rgba[j + 2] = c.B;
								rgba[j + 3] = 255;
							}
							else
							{
								rgba[j + 3] = 255;
							}
						}
						return true;
					default:
						return false;
				}
			}
			catch (Exception ex)
			{
				Log("[Vulkan] texture conversion failed: " + ex.Message);
				return false;
			}
		}

		/// <summary>Decodes an encoded image (PNG/BMP/JPG via System.Drawing) and uploads it
		/// as the mesh pipeline texture (slot 0). Rows are uploaded top-down, exactly like
		/// the GL texture plugins (memory row 0 = image top sampled at v=0).</summary>
		public bool UploadTextureEncoded(byte[] encoded)
		{
			byte[] rgba;
			uint w;
			uint h;
			return DecodeRgba(encoded, out rgba, out w, out h) && UploadTextureRgba(rgba, w, h, 0);
		}

		private bool DecodeRgba(byte[] encoded, out byte[] rgba, out uint width, out uint height)
		{
			rgba = null;
			width = 0;
			height = 0;
			if (encoded == null || encoded.Length == 0)
			{
				return false;
			}
			try
			{
				using (var stream = new System.IO.MemoryStream(encoded))
				using (SKBitmap bitmap = SKBitmap.Decode(stream))
				{
					if (bitmap == null) return false;
					int w = bitmap.Width;
					int h = bitmap.Height;
					using (SKBitmap straight = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul))
					{
						using (SKCanvas canvas = new SKCanvas(straight))
					{
						canvas.DrawBitmap(bitmap, 0, 0, SKSamplingOptions.Default);
					}
					byte[] span = straight.GetPixelSpan().ToArray();
					byte[] decoded = new byte[w * h * 4];
					for (int y = 0; y < h; y++)
					{
						System.Buffer.BlockCopy(span, y * straight.RowBytes, decoded, y * w * 4, w * 4);
					}
					rgba = decoded;
					width = (uint)w;
					height = (uint)h;
					}
					return true;
				}
			}
			catch (Exception ex)
			{
				Log("[Vulkan] texture decode failed: " + ex.Message);
				return false;
			}
		}

		private unsafe bool UploadTextureRgba(byte[] rgba, uint width, uint height, int slotIndex)
		{
			if (disposed || vk == null || slotIndex < 0 || slotIndex >= textureSlots.Count)
			{
				return false;
			}
			TextureSlot slot = textureSlots[slotIndex];
			try
			{
				DestroySlotImage(slot);
				ulong size = (ulong)rgba.Length;
				Silk.NET.Vulkan.Buffer stagingBuffer;
				DeviceMemory stagingMemory;
				CreateBuffer(size, BufferUsageFlags.TransferSrcBit, MemoryPropertyFlags.HostVisibleBit | MemoryPropertyFlags.HostCoherentBit, out stagingBuffer, out stagingMemory);
				try
				{
					void* mapped;
					if (vk.MapMemory(device, stagingMemory, 0, size, default(MemoryMapFlags), &mapped) != Result.Success)
					{
						return false;
					}
					try
					{
						fixed (byte* src = rgba)
						{
							System.Buffer.MemoryCopy(src, mapped, size, size);
						}
					}
					finally
					{
						vk.UnmapMemory(device, stagingMemory);
					}
					uint mipLevels = ComputeMipLevels(width, height);
					CreateImage(width, height, Format.R8G8B8A8Unorm,
						ImageUsageFlags.TransferDstBit | ImageUsageFlags.TransferSrcBit | ImageUsageFlags.SampledBit, out slot.Image, out slot.Memory, mipLevels);
					CopyBufferToImage(stagingBuffer, slot.Image, width, height, mipLevels);
					slot.View = CreateImageView(slot.Image, Format.R8G8B8A8Unorm, ImageAspectFlags.ColorBit, mipLevels);
					DescriptorImageInfo imageInfo = new DescriptorImageInfo
					{
						ImageLayout = ImageLayout.ShaderReadOnlyOptimal,
						ImageView = slot.View,
						Sampler = textureSampler
					};
					WriteDescriptorSet write = new WriteDescriptorSet
					{
						SType = StructureType.WriteDescriptorSet,
						DstSet = slot.Set,
						DstBinding = 0,
						DstArrayElement = 0,
						DescriptorType = DescriptorType.CombinedImageSampler,
						DescriptorCount = 1,
						PImageInfo = &imageInfo
					};
					vk.UpdateDescriptorSets(device, 1, &write, 0, null);
					Log("[Vulkan] uploaded texture " + width + "x" + height + ".");
					return true;
				}
				finally
				{
					vk.DestroyBuffer(device, stagingBuffer, null);
					vk.FreeMemory(device, stagingMemory, null);
				}
			}
			catch (Exception ex)
			{
				Log("[Vulkan] texture upload failed: " + ex.Message);
				return false;
			}
		}

		private unsafe void DestroySlotImage(TextureSlot slot)
		{
			if (vk == null || slot == null)
			{
				return;
			}
			if (slot.View.Handle != 0)
			{
				vk.DestroyImageView(device, slot.View, null);
				slot.View = default(ImageView);
			}
			if (slot.Image.Handle != 0)
			{
				vk.DestroyImage(device, slot.Image, null);
				slot.Image = default(Image);
			}
			if (slot.Memory.Handle != 0)
			{
				vk.FreeMemory(device, slot.Memory, null);
				slot.Memory = default(DeviceMemory);
			}
		}

		private void DestroyAllTextureImages()
		{
			foreach (TextureSlot slot in textureSlots)
			{
				DestroySlotImage(slot);
			}
		}

		/// <summary>Full mip chain depth for a texture (1 for tiny/placeholder textures).</summary>
		private static uint ComputeMipLevels(uint width, uint height)
		{
			uint maxDim = Math.Max(width, height);
			uint levels = 1;
			while (maxDim > 1)
			{
				maxDim >>= 1;
				levels++;
			}
			return levels;
		}

		private unsafe void CopyBufferToImage(Silk.NET.Vulkan.Buffer srcBuffer, Image dstImage, uint width, uint height, uint mipLevels = 1)
		{
			CommandBufferAllocateInfo allocInfo = new CommandBufferAllocateInfo
			{
				SType = StructureType.CommandBufferAllocateInfo,
				CommandPool = commandPool,
				Level = CommandBufferLevel.Primary,
				CommandBufferCount = 1
			};
			CommandBuffer cmd;
			if (vk.AllocateCommandBuffers(device, in allocInfo, out cmd) != Result.Success)
			{
				throw new InvalidOperationException("AllocateCommandBuffers (image copy) failed.");
			}
			try
			{
				CommandBufferBeginInfo beginInfo = new CommandBufferBeginInfo
				{
					SType = StructureType.CommandBufferBeginInfo,
					Flags = CommandBufferUsageFlags.OneTimeSubmitBit
				};
				if (vk.BeginCommandBuffer(cmd, in beginInfo) != Result.Success)
				{
					throw new InvalidOperationException("BeginCommandBuffer (image copy) failed.");
				}
				ImageMemoryBarrier barrier = new ImageMemoryBarrier
				{
					SType = StructureType.ImageMemoryBarrier,
					OldLayout = ImageLayout.Undefined,
					NewLayout = ImageLayout.TransferDstOptimal,
					SrcQueueFamilyIndex = Vk.QueueFamilyIgnored,
					DstQueueFamilyIndex = Vk.QueueFamilyIgnored,
					Image = dstImage,
					SubresourceRange = new ImageSubresourceRange
					{
						AspectMask = ImageAspectFlags.ColorBit,
						BaseMipLevel = 0,
						LevelCount = mipLevels,
						BaseArrayLayer = 0,
						LayerCount = 1
					}
				};
				vk.CmdPipelineBarrier(cmd, PipelineStageFlags.TopOfPipeBit, PipelineStageFlags.TransferBit, 0, 0, null, 0, null, 1, &barrier);
				BufferImageCopy region = new BufferImageCopy
				{
					BufferOffset = 0,
					BufferRowLength = 0,
					BufferImageHeight = 0,
					ImageSubresource = new ImageSubresourceLayers
					{
						AspectMask = ImageAspectFlags.ColorBit,
						MipLevel = 0,
						BaseArrayLayer = 0,
						LayerCount = 1
					},
					ImageOffset = new Offset3D { X = 0, Y = 0, Z = 0 },
					ImageExtent = new Extent3D { Width = width, Height = height, Depth = 1 }
				};
				vk.CmdCopyBufferToImage(cmd, srcBuffer, dstImage, ImageLayout.TransferDstOptimal, 1, &region);
				if (mipLevels <= 1)
				{
					barrier.SubresourceRange.LevelCount = 1;
					barrier.OldLayout = ImageLayout.TransferDstOptimal;
					barrier.NewLayout = ImageLayout.ShaderReadOnlyOptimal;
					barrier.SrcAccessMask = AccessFlags.TransferWriteBit;
					barrier.DstAccessMask = AccessFlags.ShaderReadBit;
					vk.CmdPipelineBarrier(cmd, PipelineStageFlags.TransferBit, PipelineStageFlags.FragmentShaderBit, 0, 0, null, 0, null, 1, &barrier);
				}
				else
				{
					// Generate the mip chain by successive linear blits (standard Vulkan tutorial pattern).
					uint mipW = width;
					uint mipH = height;
					Offset3D* srcOffsets = stackalloc Offset3D[2];
					srcOffsets[0] = new Offset3D { X = 0, Y = 0, Z = 0 };
					Offset3D* dstOffsets = stackalloc Offset3D[2];
					dstOffsets[0] = new Offset3D { X = 0, Y = 0, Z = 0 };
					for (uint level = 1; level < mipLevels; level++)
					{
						barrier.SubresourceRange.BaseMipLevel = level - 1;
						barrier.SubresourceRange.LevelCount = 1;
						barrier.OldLayout = ImageLayout.TransferDstOptimal;
						barrier.NewLayout = ImageLayout.TransferSrcOptimal;
						barrier.SrcAccessMask = AccessFlags.TransferWriteBit;
						barrier.DstAccessMask = AccessFlags.TransferReadBit;
						vk.CmdPipelineBarrier(cmd, PipelineStageFlags.TransferBit, PipelineStageFlags.TransferBit, 0, 0, null, 0, null, 1, &barrier);
						srcOffsets[1] = new Offset3D { X = (int)mipW, Y = (int)mipH, Z = 1 };
						dstOffsets[1] = new Offset3D { X = (int)Math.Max(mipW / 2, 1), Y = (int)Math.Max(mipH / 2, 1), Z = 1 };
						ImageBlit blit = new ImageBlit
						{
							SrcSubresource = new ImageSubresourceLayers
							{
								AspectMask = ImageAspectFlags.ColorBit,
								MipLevel = level - 1,
								BaseArrayLayer = 0,
								LayerCount = 1
							},
							DstSubresource = new ImageSubresourceLayers
							{
								AspectMask = ImageAspectFlags.ColorBit,
								MipLevel = level,
								BaseArrayLayer = 0,
								LayerCount = 1
							}
						};
						// Silk's inline offset buffers have no pointer constructor; copy the pairs in.
						System.Buffer.MemoryCopy(srcOffsets, &blit.SrcOffsets, (long)sizeof(Offset3D) * 2, (long)sizeof(Offset3D) * 2);
						System.Buffer.MemoryCopy(dstOffsets, &blit.DstOffsets, (long)sizeof(Offset3D) * 2, (long)sizeof(Offset3D) * 2);
						vk.CmdBlitImage(cmd, dstImage, ImageLayout.TransferSrcOptimal, dstImage, ImageLayout.TransferDstOptimal, 1, in blit, Filter.Linear);
						barrier.OldLayout = ImageLayout.TransferSrcOptimal;
						barrier.NewLayout = ImageLayout.ShaderReadOnlyOptimal;
						barrier.SrcAccessMask = AccessFlags.TransferReadBit;
						barrier.DstAccessMask = AccessFlags.ShaderReadBit;
						vk.CmdPipelineBarrier(cmd, PipelineStageFlags.TransferBit, PipelineStageFlags.FragmentShaderBit, 0, 0, null, 0, null, 1, &barrier);
						if (mipW > 1) mipW /= 2;
						if (mipH > 1) mipH /= 2;
					}
					barrier.SubresourceRange.BaseMipLevel = mipLevels - 1;
					barrier.SubresourceRange.LevelCount = 1;
					barrier.OldLayout = ImageLayout.TransferDstOptimal;
					barrier.NewLayout = ImageLayout.ShaderReadOnlyOptimal;
					barrier.SrcAccessMask = AccessFlags.TransferWriteBit;
					barrier.DstAccessMask = AccessFlags.ShaderReadBit;
					vk.CmdPipelineBarrier(cmd, PipelineStageFlags.TransferBit, PipelineStageFlags.FragmentShaderBit, 0, 0, null, 0, null, 1, &barrier);
				}
				if (vk.EndCommandBuffer(cmd) != Result.Success)
				{
					throw new InvalidOperationException("EndCommandBuffer (image copy) failed.");
				}
				SubmitInfo submit = new SubmitInfo
				{
					SType = StructureType.SubmitInfo,
					CommandBufferCount = 1,
					PCommandBuffers = &cmd
				};
				if (vk.QueueSubmit(queue, 1, in submit, default(Fence)) != Result.Success)
				{
					throw new InvalidOperationException("QueueSubmit (image copy) failed.");
				}
				vk.QueueWaitIdle(queue);
			}
			finally
			{
				vk.FreeCommandBuffers(device, commandPool, 1, &cmd);
			}
		}

		private unsafe void CreateRenderPass()
		{
			AttachmentDescription attachment = new AttachmentDescription
			{
				Format = swapchainFormat,
				Samples = SampleCountFlags.Count1Bit,
				LoadOp = AttachmentLoadOp.Clear,
				StoreOp = AttachmentStoreOp.Store,
				StencilLoadOp = AttachmentLoadOp.DontCare,
				StencilStoreOp = AttachmentStoreOp.DontCare,
				InitialLayout = ImageLayout.Undefined,
				FinalLayout = ImageLayout.PresentSrcKhr
			};
			AttachmentDescription depthAttachment = new AttachmentDescription
			{
				Format = depthFormat,
				Samples = SampleCountFlags.Count1Bit,
				LoadOp = AttachmentLoadOp.Clear,
				StoreOp = AttachmentStoreOp.DontCare,
				StencilLoadOp = AttachmentLoadOp.DontCare,
				StencilStoreOp = AttachmentStoreOp.DontCare,
				InitialLayout = ImageLayout.Undefined,
				FinalLayout = ImageLayout.DepthStencilAttachmentOptimal
			};
			AttachmentDescription[] attachments = { attachment, depthAttachment };
			AttachmentReference colorRef = new AttachmentReference
			{
				Attachment = 0,
				Layout = ImageLayout.ColorAttachmentOptimal
			};
			AttachmentReference depthRef = new AttachmentReference
			{
				Attachment = 1,
				Layout = ImageLayout.DepthStencilAttachmentOptimal
			};
			SubpassDescription subpass = new SubpassDescription
			{
				PipelineBindPoint = PipelineBindPoint.Graphics,
				ColorAttachmentCount = 1,
				PColorAttachments = &colorRef,
				PDepthStencilAttachment = &depthRef
			};
			SubpassDependency dependency = new SubpassDependency
			{
				SrcSubpass = Vk.SubpassExternal,
				DstSubpass = 0,
				SrcStageMask = PipelineStageFlags.ColorAttachmentOutputBit,
				SrcAccessMask = 0,
				DstStageMask = PipelineStageFlags.ColorAttachmentOutputBit,
				DstAccessMask = AccessFlags.ColorAttachmentWriteBit
			};
			SubpassDependency depthDependency = new SubpassDependency
			{
				SrcSubpass = Vk.SubpassExternal,
				DstSubpass = 0,
				SrcStageMask = PipelineStageFlags.LateFragmentTestsBit,
				SrcAccessMask = AccessFlags.DepthStencilAttachmentWriteBit,
				DstStageMask = PipelineStageFlags.EarlyFragmentTestsBit,
				DstAccessMask = AccessFlags.DepthStencilAttachmentWriteBit
			};
			SubpassDependency[] dependencies = { dependency, depthDependency };
			fixed (AttachmentDescription* attachmentsPtr = attachments)
			fixed (SubpassDependency* dependenciesPtr = dependencies)
			{
				RenderPassCreateInfo info = new RenderPassCreateInfo
				{
					SType = StructureType.RenderPassCreateInfo,
					AttachmentCount = (uint)attachments.Length,
					PAttachments = attachmentsPtr,
					SubpassCount = 1,
					PSubpasses = &subpass,
					DependencyCount = (uint)dependencies.Length,
					PDependencies = dependenciesPtr
				};
				if (vk.CreateRenderPass(device, in info, null, out renderPass) != Result.Success)
				{
					throw new InvalidOperationException("CreateRenderPass failed.");
				}
			}
		}

		private unsafe void CreateFramebuffers()
		{
			framebuffers = new Framebuffer[swapchainViews.Length];
			for (int i = 0; i < swapchainViews.Length; i++)
			{
				ImageView[] attachments = { swapchainViews[i], depthView };
				FramebufferCreateInfo info = new FramebufferCreateInfo
				{
					SType = StructureType.FramebufferCreateInfo,
					RenderPass = renderPass,
					AttachmentCount = (uint)attachments.Length,
					Width = swapchainExtent.Width,
					Height = swapchainExtent.Height,
					Layers = 1
				};
				fixed (ImageView* attachmentsPtr = attachments)
				{
					info.PAttachments = attachmentsPtr;
					if (vk.CreateFramebuffer(device, in info, null, out framebuffers[i]) != Result.Success)
					{
						throw new InvalidOperationException("CreateFramebuffer failed.");
					}
				}
			}
		}

		private unsafe ShaderModule CreateShaderModule(byte[] code)
		{
			ShaderModuleCreateInfo info = new ShaderModuleCreateInfo
			{
				SType = StructureType.ShaderModuleCreateInfo,
				CodeSize = (UIntPtr)code.Length
			};
			ShaderModule module;
			fixed (byte* ptr = code)
			{
				info.PCode = (uint*)ptr;
				if (vk.CreateShaderModule(device, in info, null, out module) != Result.Success)
				{
					throw new InvalidOperationException("CreateShaderModule failed.");
				}
			}
			return module;
		}

		private unsafe bool CreateTrianglePipeline()
		{
			try
			{
				ShaderModule vertModule = CreateShaderModule(TriangleShaders.VertexSpv);
				ShaderModule fragModule = CreateShaderModule(TriangleShaders.FragmentSpv);
				try
				{
					PipelineShaderStageCreateInfo vertStage = new PipelineShaderStageCreateInfo
					{
						SType = StructureType.PipelineShaderStageCreateInfo,
						Stage = ShaderStageFlags.VertexBit,
						Module = vertModule,
						PName = (byte*)SilkMarshal.StringToPtr("main")
					};
					PipelineShaderStageCreateInfo fragStage = new PipelineShaderStageCreateInfo
					{
						SType = StructureType.PipelineShaderStageCreateInfo,
						Stage = ShaderStageFlags.FragmentBit,
						Module = fragModule,
						PName = (byte*)SilkMarshal.StringToPtr("main")
					};
					PipelineShaderStageCreateInfo[] stages = { vertStage, fragStage };
					PipelineVertexInputStateCreateInfo vertexInput = new PipelineVertexInputStateCreateInfo
					{
						SType = StructureType.PipelineVertexInputStateCreateInfo
					};
					PipelineInputAssemblyStateCreateInfo inputAssembly = new PipelineInputAssemblyStateCreateInfo
					{
						SType = StructureType.PipelineInputAssemblyStateCreateInfo,
						Topology = PrimitiveTopology.TriangleList,
						PrimitiveRestartEnable = false
					};
					Viewport viewport = new Viewport
					{
						X = 0,
						Y = 0,
						Width = swapchainExtent.Width,
						Height = swapchainExtent.Height,
						MinDepth = 0,
						MaxDepth = 1
					};
					Rect2D scissor = new Rect2D
					{
						Offset = new Offset2D { X = 0, Y = 0 },
						Extent = swapchainExtent
					};
					PipelineViewportStateCreateInfo viewportState = new PipelineViewportStateCreateInfo
					{
						SType = StructureType.PipelineViewportStateCreateInfo,
						ViewportCount = 1,
						PViewports = &viewport,
						ScissorCount = 1,
						PScissors = &scissor
					};
					PipelineRasterizationStateCreateInfo rasterizer = new PipelineRasterizationStateCreateInfo
					{
						SType = StructureType.PipelineRasterizationStateCreateInfo,
						DepthClampEnable = false,
						RasterizerDiscardEnable = false,
						PolygonMode = PolygonMode.Fill,
						LineWidth = 1,
						CullMode = CullModeFlags.None,
						FrontFace = FrontFace.CounterClockwise,
						DepthBiasEnable = false
					};
										PipelineDepthStencilStateCreateInfo depthState = new PipelineDepthStencilStateCreateInfo
					{
						SType = StructureType.PipelineDepthStencilStateCreateInfo,
						DepthTestEnable = true,
						DepthWriteEnable = true,
						DepthCompareOp = CompareOp.LessOrEqual,
						DepthBoundsTestEnable = false,
						StencilTestEnable = false
					};
				PipelineMultisampleStateCreateInfo multisample = new PipelineMultisampleStateCreateInfo
					{
						SType = StructureType.PipelineMultisampleStateCreateInfo,
						RasterizationSamples = SampleCountFlags.Count1Bit,
						SampleShadingEnable = false
					};
					PipelineColorBlendAttachmentState blendAttachment = new PipelineColorBlendAttachmentState
					{
						ColorWriteMask = ColorComponentFlags.RBit | ColorComponentFlags.GBit | ColorComponentFlags.BBit | ColorComponentFlags.ABit,
						BlendEnable = false
					};
					PipelineColorBlendStateCreateInfo colorBlend = new PipelineColorBlendStateCreateInfo
					{
						SType = StructureType.PipelineColorBlendStateCreateInfo,
						LogicOpEnable = false,
						LogicOp = LogicOp.Copy,
						AttachmentCount = 1,
						PAttachments = &blendAttachment
					};
					PipelineLayoutCreateInfo layoutInfo = new PipelineLayoutCreateInfo
					{
						SType = StructureType.PipelineLayoutCreateInfo
					};
					if (vk.CreatePipelineLayout(device, in layoutInfo, null, out pipelineLayout) != Result.Success)
					{
						return false;
					}
					fixed (PipelineShaderStageCreateInfo* stagePtr = stages)
					{
						GraphicsPipelineCreateInfo info = new GraphicsPipelineCreateInfo
						{
							SType = StructureType.GraphicsPipelineCreateInfo,
							StageCount = 2,
							PStages = stagePtr,
							PVertexInputState = &vertexInput,
							PInputAssemblyState = &inputAssembly,
							PViewportState = &viewportState,
							PRasterizationState = &rasterizer,
							PMultisampleState = &multisample,
							PDepthStencilState = &depthState,
							PColorBlendState = &colorBlend,
							Layout = pipelineLayout,
							RenderPass = renderPass,
							Subpass = 0
						};
						if (vk.CreateGraphicsPipelines(device, default, 1, in info, null, out graphicsPipeline) != Result.Success)
						{
							return false;
						}
					}
					return true;
				}
				finally
				{
					vk.DestroyShaderModule(device, vertModule, null);
					vk.DestroyShaderModule(device, fragModule, null);
				}
			}
			catch (Exception ex)
			{
				Log("[Vulkan] triangle pipeline failed (clear-only): " + ex.Message);
				return false;
			}
		}

		private unsafe bool CreateMeshPipeline(SoupGroupBlendMode mode, out Pipeline pipeline)
		{
			pipeline = default(Pipeline);
			bool blend = mode != SoupGroupBlendMode.Opaque;
			try
			{
				ShaderModule vertModule = CreateShaderModule(MeshShaders.VertexSpv);
				ShaderModule fragModule = CreateShaderModule(mode == SoupGroupBlendMode.Additive ? MeshShaders.FragmentAddSpv
					: mode == SoupGroupBlendMode.Blend ? MeshShaders.FragmentBlendSpv : MeshShaders.FragmentSpv);
				try
				{
					PipelineShaderStageCreateInfo vertStage = new PipelineShaderStageCreateInfo
					{
						SType = StructureType.PipelineShaderStageCreateInfo,
						Stage = ShaderStageFlags.VertexBit,
						Module = vertModule,
						PName = (byte*)SilkMarshal.StringToPtr("main")
					};
					PipelineShaderStageCreateInfo fragStage = new PipelineShaderStageCreateInfo
					{
						SType = StructureType.PipelineShaderStageCreateInfo,
						Stage = ShaderStageFlags.FragmentBit,
						Module = fragModule,
						PName = (byte*)SilkMarshal.StringToPtr("main")
					};
					PipelineShaderStageCreateInfo[] stages = { vertStage, fragStage };
					VertexInputBindingDescription binding = new VertexInputBindingDescription
					{
						Binding = 0,
						Stride = 32,
						InputRate = VertexInputRate.Vertex
					};
					VertexInputAttributeDescription[] attributes =
					{
						new VertexInputAttributeDescription { Location = 0, Binding = 0, Format = Format.R32G32B32Sfloat, Offset = 0 },
						new VertexInputAttributeDescription { Location = 1, Binding = 0, Format = Format.R32G32B32Sfloat, Offset = 12 },
						new VertexInputAttributeDescription { Location = 2, Binding = 0, Format = Format.R32G32Sfloat, Offset = 24 }
					};
					PipelineVertexInputStateCreateInfo vertexInput = new PipelineVertexInputStateCreateInfo
					{
						SType = StructureType.PipelineVertexInputStateCreateInfo,
						VertexBindingDescriptionCount = 1,
						PVertexBindingDescriptions = &binding,
						VertexAttributeDescriptionCount = (uint)attributes.Length
					};
					PipelineInputAssemblyStateCreateInfo inputAssembly = new PipelineInputAssemblyStateCreateInfo
					{
						SType = StructureType.PipelineInputAssemblyStateCreateInfo,
						Topology = PrimitiveTopology.TriangleList,
						PrimitiveRestartEnable = false
					};
					Viewport viewport = new Viewport
					{
						X = 0,
						Y = 0,
						Width = swapchainExtent.Width,
						Height = swapchainExtent.Height,
						MinDepth = 0,
						MaxDepth = 1
					};
					Rect2D scissor = new Rect2D
					{
						Offset = new Offset2D { X = 0, Y = 0 },
						Extent = swapchainExtent
					};
					PipelineViewportStateCreateInfo viewportState = new PipelineViewportStateCreateInfo
					{
						SType = StructureType.PipelineViewportStateCreateInfo,
						ViewportCount = 1,
						PViewports = &viewport,
						ScissorCount = 1,
						PScissors = &scissor
					};
					PipelineRasterizationStateCreateInfo rasterizer = new PipelineRasterizationStateCreateInfo
					{
						SType = StructureType.PipelineRasterizationStateCreateInfo,
						DepthClampEnable = false,
						RasterizerDiscardEnable = false,
						PolygonMode = PolygonMode.Fill,
						LineWidth = 1,
						CullMode = CullModeFlags.None,
						FrontFace = FrontFace.CounterClockwise,
						DepthBiasEnable = false
					};
										PipelineDepthStencilStateCreateInfo depthState = new PipelineDepthStencilStateCreateInfo
					{
						SType = StructureType.PipelineDepthStencilStateCreateInfo,
						DepthTestEnable = true,
						DepthWriteEnable = !blend,
						DepthCompareOp = CompareOp.LessOrEqual,
						DepthBoundsTestEnable = false,
						StencilTestEnable = false
					};
				PipelineMultisampleStateCreateInfo multisample = new PipelineMultisampleStateCreateInfo
					{
						SType = StructureType.PipelineMultisampleStateCreateInfo,
						RasterizationSamples = SampleCountFlags.Count1Bit,
						SampleShadingEnable = false
					};
					// Blend: SrcAlpha/OneMinusSrcAlpha (GL normal alpha).
					// Additive: SrcAlpha/One (GL BlendFunc(SrcAlpha, One) for Additive materials).
					bool additive = mode == SoupGroupBlendMode.Additive;
					PipelineColorBlendAttachmentState blendAttachment = new PipelineColorBlendAttachmentState
					{
						ColorWriteMask = ColorComponentFlags.RBit | ColorComponentFlags.GBit | ColorComponentFlags.BBit | ColorComponentFlags.ABit,
						BlendEnable = blend,
						SrcColorBlendFactor = blend ? BlendFactor.SrcAlpha : BlendFactor.One,
						DstColorBlendFactor = additive ? BlendFactor.One : blend ? BlendFactor.OneMinusSrcAlpha : BlendFactor.Zero,
						ColorBlendOp = BlendOp.Add,
						SrcAlphaBlendFactor = additive ? BlendFactor.SrcAlpha : BlendFactor.One,
						DstAlphaBlendFactor = additive ? BlendFactor.One : BlendFactor.Zero,
						AlphaBlendOp = BlendOp.Add
					};
					PipelineColorBlendStateCreateInfo colorBlend = new PipelineColorBlendStateCreateInfo
					{
						SType = StructureType.PipelineColorBlendStateCreateInfo,
						LogicOpEnable = false,
						LogicOp = LogicOp.Copy,
						AttachmentCount = 1,
						PAttachments = &blendAttachment
					};
					PushConstantRange pushRange = new PushConstantRange
					{
						StageFlags = ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit,
						Offset = 0,
						Size = 96
					};
					DescriptorSetLayout descriptorLayoutCopy = descriptorLayout;
					PipelineLayoutCreateInfo layoutInfo = new PipelineLayoutCreateInfo
					{
						SType = StructureType.PipelineLayoutCreateInfo,
						SetLayoutCount = 1,
						PSetLayouts = &descriptorLayoutCopy,
						PushConstantRangeCount = 1,
						PPushConstantRanges = &pushRange
					};
					// Shared by the opaque and blend pipelines (created on the first call only).
					if (meshLayout.Handle == 0 && vk.CreatePipelineLayout(device, in layoutInfo, null, out meshLayout) != Result.Success)
					{
						return false;
					}
					fixed (PipelineShaderStageCreateInfo* stagePtr = stages)
					fixed (VertexInputAttributeDescription* attrPtr = attributes)
					{
						vertexInput.PVertexAttributeDescriptions = attrPtr;
						GraphicsPipelineCreateInfo info = new GraphicsPipelineCreateInfo
						{
							SType = StructureType.GraphicsPipelineCreateInfo,
							StageCount = 2,
							PStages = stagePtr,
							PVertexInputState = &vertexInput,
							PInputAssemblyState = &inputAssembly,
							PViewportState = &viewportState,
							PRasterizationState = &rasterizer,
							PMultisampleState = &multisample,
							PDepthStencilState = &depthState,
							PColorBlendState = &colorBlend,
							Layout = meshLayout,
							RenderPass = renderPass,
							Subpass = 0
						};
						if (vk.CreateGraphicsPipelines(device, default, 1, in info, null, out pipeline) != Result.Success)
						{
							return false;
						}
					}
					return true;
				}
				finally
				{
					vk.DestroyShaderModule(device, vertModule, null);
					vk.DestroyShaderModule(device, fragModule, null);
				}
			}
			catch (Exception ex)
			{
				Log("[Vulkan] mesh pipeline failed (mode=" + mode + "): " + ex.Message);
				return false;
			}
		}

		private uint FindMemoryType(uint typeFilter, MemoryPropertyFlags flags)
		{
			PhysicalDeviceMemoryProperties memProps = vk.GetPhysicalDeviceMemoryProperties(physicalDevice);
			for (uint i = 0; i < memProps.MemoryTypeCount; i++)
			{
				if ((typeFilter & (1u << (int)i)) != 0 && (memProps.MemoryTypes[(int)i].PropertyFlags & flags) == flags)
				{
					return i;
				}
			}
			throw new InvalidOperationException("No suitable memory type found.");
		}

		private unsafe void CreateBuffer(ulong size, BufferUsageFlags usage, MemoryPropertyFlags props, out Silk.NET.Vulkan.Buffer buffer, out DeviceMemory memory)
		{
			BufferCreateInfo info = new BufferCreateInfo
			{
				SType = StructureType.BufferCreateInfo,
				Size = size,
				Usage = usage,
				SharingMode = SharingMode.Exclusive
			};
			if (vk.CreateBuffer(device, in info, null, out buffer) != Result.Success)
			{
				throw new InvalidOperationException("CreateBuffer failed.");
			}
			MemoryRequirements requirements;
			vk.GetBufferMemoryRequirements(device, buffer, out requirements);
			MemoryAllocateInfo memInfo = new MemoryAllocateInfo
			{
				SType = StructureType.MemoryAllocateInfo,
				AllocationSize = requirements.Size,
				MemoryTypeIndex = FindMemoryType(requirements.MemoryTypeBits, props)
			};
			if (vk.AllocateMemory(device, in memInfo, null, out memory) != Result.Success)
			{
				vk.DestroyBuffer(device, buffer, null);
				throw new InvalidOperationException("AllocateMemory failed.");
			}
			vk.BindBufferMemory(device, buffer, memory, 0);
		}

		/// <summary>Uploads interleaved position+color+uv vertices (8 floats per vertex) through a staging buffer as a single slot-0 group. Replaces any previous mesh.</summary>
		public unsafe bool UploadMesh(float[] interleavedPosColor, int vertexCount)
		{
			DestroyVertexBuffer();
			if (!UploadMeshInternal(interleavedPosColor, vertexCount, out vertexBuffer, out vertexMemory))
			{
				return false;
			}
			meshVertexCount = vertexCount;
			meshGroupStarts = new[] { 0 };
			meshGroupCounts = new[] { vertexCount };
			meshGroupSlots = new[] { 0 };
			meshGroupBlendModes = null;
			return true;
		}

		/// <summary>Uploads one vertex buffer drawn as several consecutive ranges, each bound to a texture slot (slot 0 = white placeholder/single texture).</summary>
		public unsafe bool UploadMeshGroups(float[] interleavedPosColor, int vertexCount, int[] groupStarts, int[] groupCounts, int[] groupSlots)
		{
			return UploadMeshGroups(interleavedPosColor, vertexCount, groupStarts, groupCounts, groupSlots, (SoupGroupBlendMode[])null);
		}

		/// <summary>As UploadMeshGroups, with per-group translucency flags: flagged groups draw after the
		/// opaque groups with the alpha-blend pipeline (soft shadows, glass, ...). Null = all opaque.</summary>
		public unsafe bool UploadMeshGroups(float[] interleavedPosColor, int vertexCount, int[] groupStarts, int[] groupCounts, int[] groupSlots, bool[] groupBlend)
		{
			return UploadMeshGroups(interleavedPosColor, vertexCount, groupStarts, groupCounts, groupSlots,
				ModesFromBools(groupBlend, groupStarts));
		}

		/// <summary>As UploadMeshGroups, with per-group blend modes: Blend groups draw after the opaque
		/// groups with the alpha-blend pipeline, Additive groups last with the SrcAlpha/One glow pipeline
		/// (no fog, matching GL). Null = all opaque.</summary>
		public unsafe bool UploadMeshGroups(float[] interleavedPosColor, int vertexCount, int[] groupStarts, int[] groupCounts, int[] groupSlots, SoupGroupBlendMode[] groupBlendModes)
		{
			if (groupStarts == null || groupCounts == null || groupSlots == null || groupStarts.Length != groupCounts.Length || groupStarts.Length != groupSlots.Length)
			{
				return false;
			}
			if (groupBlendModes != null && groupBlendModes.Length != groupStarts.Length)
			{
				return false;
			}
			DestroyVertexBuffer();
			if (!UploadMeshInternal(interleavedPosColor, vertexCount, out vertexBuffer, out vertexMemory))
			{
				return false;
			}
			meshVertexCount = vertexCount;
			meshGroupStarts = groupStarts;
			meshGroupCounts = groupCounts;
			meshGroupSlots = groupSlots;
			meshGroupBlendModes = groupBlendModes;
			return true;
		}

		private static SoupGroupBlendMode[] ModesFromBools(bool[] groupBlend, int[] groupStarts)
		{
			if (groupBlend == null)
			{
				return null;
			}
			SoupGroupBlendMode[] modes = new SoupGroupBlendMode[groupBlend.Length];
			for (int i = 0; i < groupBlend.Length; i++)
			{
				modes[i] = groupBlend[i] ? SoupGroupBlendMode.Blend : SoupGroupBlendMode.Opaque;
			}
			return modes;
		}

		/// <summary>Uploads (replacing) the dynamic vertex buffer drawn after the static mesh each frame — for animated objects/trains rebuilt per frame. Same group/slot layout as UploadMeshGroups.</summary>
		public unsafe bool UploadDynamicMeshGroups(float[] interleavedPosColor, int vertexCount, int[] groupStarts, int[] groupCounts, int[] groupSlots)
		{
			return UploadDynamicMeshGroups(interleavedPosColor, vertexCount, groupStarts, groupCounts, groupSlots, (SoupGroupBlendMode[])null);
		}

		/// <summary>As UploadDynamicMeshGroups, with per-group translucency flags (see UploadMeshGroups).</summary>
		public unsafe bool UploadDynamicMeshGroups(float[] interleavedPosColor, int vertexCount, int[] groupStarts, int[] groupCounts, int[] groupSlots, bool[] groupBlend)
		{
			return UploadDynamicMeshGroups(interleavedPosColor, vertexCount, groupStarts, groupCounts, groupSlots,
				ModesFromBools(groupBlend, groupStarts));
		}

		/// <summary>As UploadDynamicMeshGroups, with per-group blend modes (see UploadMeshGroups).</summary>
		public unsafe bool UploadDynamicMeshGroups(float[] interleavedPosColor, int vertexCount, int[] groupStarts, int[] groupCounts, int[] groupSlots, SoupGroupBlendMode[] groupBlendModes)
		{
			DestroyDynamicBuffer();
			if (vertexCount <= 0)
			{
				dynamicGroupStarts = null;
				dynamicGroupCounts = null;
				dynamicGroupSlots = null;
				dynamicGroupBlendModes = null;
				return true;
			}
			if (groupStarts == null || groupCounts == null || groupSlots == null || groupStarts.Length != groupCounts.Length || groupStarts.Length != groupSlots.Length)
			{
				return false;
			}
			if (groupBlendModes != null && groupBlendModes.Length != groupStarts.Length)
			{
				return false;
			}
			if (!UploadMeshInternal(interleavedPosColor, vertexCount, out dynamicBuffer, out dynamicMemory))
			{
				return false;
			}
			dynamicVertexCount = vertexCount;
			dynamicGroupStarts = groupStarts;
			dynamicGroupCounts = groupCounts;
			dynamicGroupSlots = groupSlots;
			dynamicGroupBlendModes = groupBlendModes;
			return true;
		}

		private unsafe bool UploadMeshInternal(float[] interleavedPosColor, int vertexCount, out Silk.NET.Vulkan.Buffer buffer, out DeviceMemory memory)
		{
			buffer = default(Silk.NET.Vulkan.Buffer);
			memory = default(DeviceMemory);
			if (disposed || vk == null || interleavedPosColor == null || vertexCount <= 0)
			{
				return false;
			}
			try
			{
				ulong size = (ulong)interleavedPosColor.Length * sizeof(float);
				Silk.NET.Vulkan.Buffer stagingBuffer;
				DeviceMemory stagingMemory;
				CreateBuffer(size, BufferUsageFlags.TransferSrcBit, MemoryPropertyFlags.HostVisibleBit | MemoryPropertyFlags.HostCoherentBit, out stagingBuffer, out stagingMemory);
				try
				{
					void* mapped;
					if (vk.MapMemory(device, stagingMemory, 0, size, default(MemoryMapFlags), &mapped) != Result.Success)
					{
						return false;
					}
					try
					{
						fixed (float* src = interleavedPosColor)
						{
							System.Buffer.MemoryCopy(src, mapped, size, size);
						}
					}
					finally
					{
						vk.UnmapMemory(device, stagingMemory);
					}
					CreateBuffer(size, BufferUsageFlags.TransferDstBit | BufferUsageFlags.VertexBufferBit, MemoryPropertyFlags.DeviceLocalBit, out buffer, out memory);
					CopyBuffer(stagingBuffer, buffer, size);
				}
				finally
				{
					vk.DestroyBuffer(device, stagingBuffer, null);
					vk.FreeMemory(device, stagingMemory, null);
				}
				Log("[Vulkan] uploaded mesh: " + vertexCount + " vertices (" + size + " bytes).");
				return true;
			}
			catch (Exception ex)
			{
				Log("[Vulkan] mesh upload failed: " + ex.Message);
				return false;
			}
		}

		private unsafe void CopyBuffer(Silk.NET.Vulkan.Buffer src, Silk.NET.Vulkan.Buffer dst, ulong size)
		{
			CommandBufferAllocateInfo allocInfo = new CommandBufferAllocateInfo
			{
				SType = StructureType.CommandBufferAllocateInfo,
				CommandPool = commandPool,
				Level = CommandBufferLevel.Primary,
				CommandBufferCount = 1
			};
			CommandBuffer cmd;
			if (vk.AllocateCommandBuffers(device, in allocInfo, out cmd) != Result.Success)
			{
				throw new InvalidOperationException("AllocateCommandBuffers (copy) failed.");
			}
			try
			{
				CommandBufferBeginInfo beginInfo = new CommandBufferBeginInfo
				{
					SType = StructureType.CommandBufferBeginInfo,
					Flags = CommandBufferUsageFlags.OneTimeSubmitBit
				};
				if (vk.BeginCommandBuffer(cmd, in beginInfo) != Result.Success)
				{
					throw new InvalidOperationException("BeginCommandBuffer (copy) failed.");
				}
				BufferCopy region = new BufferCopy { SrcOffset = 0, DstOffset = 0, Size = size };
				vk.CmdCopyBuffer(cmd, src, dst, 1, &region);
				if (vk.EndCommandBuffer(cmd) != Result.Success)
				{
					throw new InvalidOperationException("EndCommandBuffer (copy) failed.");
				}
				SubmitInfo submit = new SubmitInfo
				{
					SType = StructureType.SubmitInfo,
					CommandBufferCount = 1,
					PCommandBuffers = &cmd
				};
				if (vk.QueueSubmit(queue, 1, in submit, default(Fence)) != Result.Success)
				{
					throw new InvalidOperationException("QueueSubmit (copy) failed.");
				}
				vk.QueueWaitIdle(queue);
			}
			finally
			{
				vk.FreeCommandBuffers(device, commandPool, 1, &cmd);
			}
		}

		private unsafe void DestroyDynamicBuffer()
		{
			if (vk != null && dynamicBuffer.Handle != 0)
			{
				vk.DestroyBuffer(device, dynamicBuffer, null);
				dynamicBuffer = default(Silk.NET.Vulkan.Buffer);
			}
			if (vk != null && dynamicMemory.Handle != 0)
			{
				vk.FreeMemory(device, dynamicMemory, null);
				dynamicMemory = default(DeviceMemory);
			}
			dynamicVertexCount = 0;
			dynamicGroupStarts = null;
			dynamicGroupCounts = null;
			dynamicGroupSlots = null;
			dynamicGroupBlendModes = null;
		}

		private unsafe void DestroyVertexBuffer()
		{
			if (vk != null && vertexBuffer.Handle != 0)
			{
				vk.DestroyBuffer(device, vertexBuffer, null);
				vertexBuffer = default(Silk.NET.Vulkan.Buffer);
			}
			if (vk != null && vertexMemory.Handle != 0)
			{
				vk.FreeMemory(device, vertexMemory, null);
				vertexMemory = default(DeviceMemory);
			}
			meshVertexCount = 0;
		}

		private unsafe void DestroySwapchainResources()
		{
			if (meshPipeline.Handle != 0)
			{
				vk.DestroyPipeline(device, meshPipeline, null);
				meshPipeline = default(Pipeline);
			}
			if (meshBlendPipeline.Handle != 0)
			{
				vk.DestroyPipeline(device, meshBlendPipeline, null);
				meshBlendPipeline = default(Pipeline);
			}
			if (meshAddPipeline.Handle != 0)
			{
				vk.DestroyPipeline(device, meshAddPipeline, null);
				meshAddPipeline = default(Pipeline);
			}
			if (meshLayout.Handle != 0)
			{
				vk.DestroyPipelineLayout(device, meshLayout, null);
				meshLayout = default(PipelineLayout);
			}
			MeshPipelineAvailable = false;
			if (graphicsPipeline.Handle != 0)
			{
				vk.DestroyPipeline(device, graphicsPipeline, null);
				graphicsPipeline = default(Pipeline);
			}
			if (pipelineLayout.Handle != 0)
			{
				vk.DestroyPipelineLayout(device, pipelineLayout, null);
				pipelineLayout = default(PipelineLayout);
			}
			if (framebuffers != null)
			{
				foreach (Framebuffer fb in framebuffers) vk.DestroyFramebuffer(device, fb, null);
				framebuffers = null;
			}
			if (renderPass.Handle != 0)
			{
				vk.DestroyRenderPass(device, renderPass, null);
				renderPass = default(RenderPass);
			}
			if (depthView.Handle != 0)
			{
				vk.DestroyImageView(device, depthView, null);
				depthView = default(ImageView);
			}
			if (depthImage.Handle != 0)
			{
				vk.DestroyImage(device, depthImage, null);
				depthImage = default(Image);
			}
			if (depthMemory.Handle != 0)
			{
				vk.FreeMemory(device, depthMemory, null);
				depthMemory = default(DeviceMemory);
			}
			if (swapchainViews != null)
			{
				foreach (ImageView view in swapchainViews) vk.DestroyImageView(device, view, null);
				swapchainViews = null;
			}
			if (swapchain.Handle != 0)
			{
				khrSwapchain.DestroySwapchain(device, swapchain, null);
				swapchain = default(SwapchainKHR);
			}
			TriangleAvailable = false;
		}

		/// <summary>Draws one frame: clears to the given color and, when available, draws the triangle. Returns false when the frame could not be presented (caller may retry next tick).</summary>
		public unsafe bool DrawFrame(float r, float g, float b, float a)
		{
			if (disposed || vk == null)
			{
				return false;
			}
			try
			{
				if (vk.WaitForFences(device, 1, in inFlightFence, true, ulong.MaxValue) != Result.Success)
				{
					return false;
				}
				uint imageIndex = 0;
				Result acquire = khrSwapchain.AcquireNextImage(device, swapchain, ulong.MaxValue, imageAvailableSemaphore, default, ref imageIndex);
				if (acquire == Result.ErrorOutOfDateKhr)
				{
					RecreateSwapchain();
					return false;
				}
				if (acquire != Result.Success && acquire != Result.SuboptimalKhr)
				{
					Log("[Vulkan] AcquireNextImage failed: " + acquire);
					return false;
				}
				if (vk.ResetFences(device, 1, in inFlightFence) != Result.Success ||
				    vk.ResetCommandBuffer(commandBuffer, 0) != Result.Success)
				{
					return false;
				}
				RecordFrame(imageIndex, r, g, b, a);
				Semaphore waitSemaphore = imageAvailableSemaphore;
				Semaphore signalSemaphore = renderFinishedSemaphore;
				CommandBuffer buffer = commandBuffer;
				PipelineStageFlags waitStage = PipelineStageFlags.ColorAttachmentOutputBit;
				SubmitInfo submit = new SubmitInfo
				{
					SType = StructureType.SubmitInfo,
					WaitSemaphoreCount = 1,
					PWaitSemaphores = &waitSemaphore,
					PWaitDstStageMask = &waitStage,
					CommandBufferCount = 1,
					PCommandBuffers = &buffer,
					SignalSemaphoreCount = 1,
					PSignalSemaphores = &signalSemaphore
				};
				if (vk.QueueSubmit(queue, 1, in submit, inFlightFence) != Result.Success)
				{
					Log("[Vulkan] QueueSubmit failed.");
					return false;
				}
				SwapchainKHR presentSwapchain = swapchain;
				PresentInfoKHR present = new PresentInfoKHR
				{
					SType = StructureType.PresentInfoKhr,
					WaitSemaphoreCount = 1,
					PWaitSemaphores = &signalSemaphore,
					SwapchainCount = 1,
					PSwapchains = &presentSwapchain,
					PImageIndices = &imageIndex
				};
				Result presentResult = khrSwapchain.QueuePresent(queue, in present);
				if (presentResult == Result.ErrorOutOfDateKhr || presentResult == Result.SuboptimalKhr)
				{
					RecreateSwapchain();
					return presentResult == Result.SuboptimalKhr;
				}
				if (presentResult != Result.Success)
				{
					Log("[Vulkan] QueuePresent failed: " + presentResult);
					return false;
				}
				return true;
			}
			catch (Exception ex)
			{
				Log("[Vulkan] DrawFrame failed: " + ex.GetType().Name + ": " + ex.Message);
				return false;
			}
		}

		/// <summary>Binds the group's texture slot and draws its vertex range (caller has bound the pipeline).</summary>
		private unsafe void DrawMeshGroup(CommandBuffer commandBuffer, int[] groupSlots, int[] groupCounts, int[] groupStarts, int gi)
		{
			int slotIndex = groupSlots[gi];
			if (slotIndex < 0 || slotIndex >= textureSlots.Count)
			{
				slotIndex = 0;
			}
			DescriptorSet boundSet = textureSlots[slotIndex].Set;
			vk.CmdBindDescriptorSets(commandBuffer, PipelineBindPoint.Graphics, meshLayout, 0, 1, &boundSet, 0, null);
			vk.CmdDraw(commandBuffer, (uint)groupCounts[gi], 1, (uint)groupStarts[gi], 0);
		}

		/// <summary>Draws the translucent groups after the opaque pass: Blend groups with the
		/// alpha-blend pipeline, then Additive (glow) groups with the SrcAlpha/One pipeline.
		/// Fallback chain when a pipeline failed to build: additive -&gt; blend -&gt; opaque, so
		/// geometry is never lost. No-op when no group is flagged.</summary>
		private unsafe void DrawTranslucentGroups(CommandBuffer commandBuffer, int[] groupSlots, int[] groupCounts, int[] groupStarts, SoupGroupBlendMode[] groupBlendModes)
		{
			if (groupBlendModes == null)
			{
				return;
			}
			DrawModeGroups(commandBuffer, groupSlots, groupCounts, groupStarts, groupBlendModes, SoupGroupBlendMode.Blend,
				meshBlendPipeline.Handle != 0 ? meshBlendPipeline : meshPipeline);
			Pipeline addPipeline = meshAddPipeline.Handle != 0 ? meshAddPipeline
				: meshBlendPipeline.Handle != 0 ? meshBlendPipeline : meshPipeline;
			DrawModeGroups(commandBuffer, groupSlots, groupCounts, groupStarts, groupBlendModes, SoupGroupBlendMode.Additive, addPipeline);
		}

		private unsafe void DrawModeGroups(CommandBuffer commandBuffer, int[] groupSlots, int[] groupCounts, int[] groupStarts, SoupGroupBlendMode[] groupBlendModes, SoupGroupBlendMode mode, Pipeline pipeline)
		{
			bool any = false;
			for (int gi = 0; gi < groupBlendModes.Length; gi++)
			{
				if (groupBlendModes[gi] == mode) { any = true; break; }
			}
			if (!any)
			{
				return;
			}
			vk.CmdBindPipeline(commandBuffer, PipelineBindPoint.Graphics, pipeline);
			for (int gi = 0; gi < groupStarts.Length; gi++)
			{
				if (groupBlendModes[gi] != mode)
				{
					continue;
				}
				DrawMeshGroup(commandBuffer, groupSlots, groupCounts, groupStarts, gi);
			}
		}

		private unsafe void RecordFrame(uint imageIndex, float r, float g, float b, float a)
		{
			CommandBufferBeginInfo beginInfo = new CommandBufferBeginInfo { SType = StructureType.CommandBufferBeginInfo };
			if (vk.BeginCommandBuffer(commandBuffer, in beginInfo) != Result.Success)
			{
				throw new InvalidOperationException("BeginCommandBuffer failed.");
			}
			ClearValue[] clearValues =
			{
				new ClearValue { Color = new ClearColorValue { Float32_0 = r, Float32_1 = g, Float32_2 = b, Float32_3 = a } },
				new ClearValue { DepthStencil = new ClearDepthStencilValue { Depth = 1.0f, Stencil = 0 } }
			};
			RenderPassBeginInfo renderPassInfo = new RenderPassBeginInfo
			{
				SType = StructureType.RenderPassBeginInfo,
				RenderPass = renderPass,
				Framebuffer = framebuffers[imageIndex],
				RenderArea = new Rect2D
				{
					Offset = new Offset2D { X = 0, Y = 0 },
					Extent = swapchainExtent
				},
				ClearValueCount = (uint)clearValues.Length
			};
			fixed (ClearValue* clearPtr = clearValues)
			{
				renderPassInfo.PClearValues = clearPtr;
				vk.CmdBeginRenderPass(commandBuffer, &renderPassInfo, SubpassContents.Inline);
			}
			if (MeshPipelineAvailable && vertexBuffer.Handle != 0 && meshVertexCount > 0)
			{
				Silk.NET.Vulkan.Buffer vb = vertexBuffer;
				ulong offset = 0;
				vk.CmdBindPipeline(commandBuffer, PipelineBindPoint.Graphics, meshPipeline);
				vk.CmdBindVertexBuffers(commandBuffer, 0, 1, &vb, &offset);
				System.Array.Copy(mvpColumnMajor, pushData, 16);
				pushData[16] = fogColorR;
				pushData[17] = fogColorG;
				pushData[18] = fogColorB;
				pushData[19] = fogDensity;
				pushData[20] = fogCamX;
				pushData[21] = fogCamY;
				pushData[22] = fogCamZ;
				pushData[23] = 0f;
				fixed (float* m = pushData)
				{
					vk.CmdPushConstants(commandBuffer, meshLayout, ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit, 0, 96, m);
				}
				if (meshGroupStarts != null && meshGroupStarts.Length > 0)
				{
					// Opaque groups first (pipeline already bound), then translucent groups:
					// normal-alpha blend, then additive glow (both depth-write off, no discard).
					for (int gi = 0; gi < meshGroupStarts.Length; gi++)
					{
						if (meshGroupBlendModes != null && meshGroupBlendModes[gi] != SoupGroupBlendMode.Opaque)
						{
							continue;
						}
						DrawMeshGroup(commandBuffer, meshGroupSlots, meshGroupCounts, meshGroupStarts, gi);
					}
					DrawTranslucentGroups(commandBuffer, meshGroupSlots, meshGroupCounts, meshGroupStarts, meshGroupBlendModes);
				}
				else
				{
					DescriptorSet boundSet = textureSlots[0].Set;
					vk.CmdBindDescriptorSets(commandBuffer, PipelineBindPoint.Graphics, meshLayout, 0, 1, &boundSet, 0, null);
					vk.CmdDraw(commandBuffer, (uint)meshVertexCount, 1, 0, 0);
				}
				if (dynamicBuffer.Handle != 0 && dynamicVertexCount > 0 && dynamicGroupStarts != null)
				{
					Silk.NET.Vulkan.Buffer dynVb = dynamicBuffer;
					ulong dynOffset = 0;
					vk.CmdBindVertexBuffers(commandBuffer, 0, 1, &dynVb, &dynOffset);
					vk.CmdBindPipeline(commandBuffer, PipelineBindPoint.Graphics, meshPipeline);
					for (int gi = 0; gi < dynamicGroupStarts.Length; gi++)
					{
						if (dynamicGroupBlendModes != null && dynamicGroupBlendModes[gi] != SoupGroupBlendMode.Opaque)
						{
							continue;
						}
						DrawMeshGroup(commandBuffer, dynamicGroupSlots, dynamicGroupCounts, dynamicGroupStarts, gi);
					}
					DrawTranslucentGroups(commandBuffer, dynamicGroupSlots, dynamicGroupCounts, dynamicGroupStarts, dynamicGroupBlendModes);
				}
			}
			else if (TriangleAvailable)
			{
				vk.CmdBindPipeline(commandBuffer, PipelineBindPoint.Graphics, graphicsPipeline);
				vk.CmdDraw(commandBuffer, 3, 1, 0, 0);
			}
			vk.CmdEndRenderPass(commandBuffer);
			if (vk.EndCommandBuffer(commandBuffer) != Result.Success)
			{
				throw new InvalidOperationException("EndCommandBuffer failed.");
			}
		}

		private void RecreateSwapchain()
		{
			try
			{
				vk.DeviceWaitIdle(device);
				DestroySwapchainResources();
				CreateSwapchainResources();
			}
			catch (Exception ex)
			{
				Log("[Vulkan] swapchain recreation failed: " + ex.Message);
			}
		}

		public unsafe void Dispose()
		{
			if (disposed)
			{
				return;
			}
			disposed = true;
			try
			{
				if (vk != null && device.Handle != 0)
				{
					vk.DeviceWaitIdle(device);
				}
				DestroySwapchainResources();
				DestroyVertexBuffer();
				DestroyDynamicBuffer();
				DestroyAllTextureImages();
				if (vk != null)
				{
					if (textureSampler.Handle != 0) vk.DestroySampler(device, textureSampler, null);
					if (descriptorPool.Handle != 0) vk.DestroyDescriptorPool(device, descriptorPool, null);
					if (descriptorLayout.Handle != 0) vk.DestroyDescriptorSetLayout(device, descriptorLayout, null);
					if (commandPool.Handle != 0)
					{
						vk.DestroyCommandPool(device, commandPool, null);
					}
					if (imageAvailableSemaphore.Handle != 0) vk.DestroySemaphore(device, imageAvailableSemaphore, null);
					if (renderFinishedSemaphore.Handle != 0) vk.DestroySemaphore(device, renderFinishedSemaphore, null);
					if (inFlightFence.Handle != 0) vk.DestroyFence(device, inFlightFence, null);
					if (device.Handle != 0) vk.DestroyDevice(device, null);
					if (surface.Handle != 0 && khrSurface != null) khrSurface.DestroySurface(instance, surface, null);
					if (instance.Handle != 0) vk.DestroyInstance(instance, null);
					vk.Dispose();
					vk = null;
				}
			}
			catch
			{
				// Best-effort teardown.
			}
		}
	}
}













