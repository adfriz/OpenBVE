using System;
using System.Collections.Generic;


using Silk.NET.OpenGL;
using Silk.NET.Windowing;

namespace LibRender2
{
	/// <summary>
	/// Snapshot of the OpenGL capabilities of the current context.
	/// Created once after a context is current; all feature selection reads this rather than
	/// assuming a fixed GL version. The safe baseline is 4.1 - the legacy shader target.
	/// </summary>
	public sealed class GlCapabilities
	{
		/// <summary>Hard minimum context OpenBVE still supports. Never raise this for a rendering optimization.</summary>
		public const int MinimumMajor = 4;
		public const int MinimumMinor = 1;

		/// <summary>Highest version requested first, descending to the established 4.1 baseline.</summary>
		private static readonly int[][] CandidateVersions =
		{
			new[] { 4, 6 },
			new[] { 4, 5 },
			new[] { 4, 4 },
			new[] { 4, 3 },
			new[] { 4, 2 },
			new[] { 4, 1 }
		};

		/// <summary>macOS never exposes a GL context above 4.1; asking for more there is pointless
		/// and can upset the driver. Keep the request list to the only version macOS can give.</summary>
		private static readonly int[][] AppleCandidateVersions =
		{
			new[] { 4, 1 }
		};

		public int Major { get; private set; }
		public int Minor { get; private set; }
		public string VersionString { get; private set; }
		public string GlslVersion { get; private set; }
		public string Vendor { get; private set; }
		public string Renderer { get; private set; }

		/// <summary>Extension names reported by the context; empty when string queries are disabled.</summary>
		public string[] Extensions { get; private set; }

		/// <summary>Highest GLSL version the context can compile, as an integer (4.6 => 460).</summary>
		public int TargetGlslVersion
		{
			get { return Major * 100 + Minor * 10; }
		}

		public int MaxTextureUnits { get; private set; }
		public int MaxCombinedTextureUnits { get; private set; }
		public int MaxVertexTextureUnits { get; private set; }
		public int MaxDrawBuffers { get; private set; }
		public int MaxColorAttachments { get; private set; }
		public int MaxUniformBlockSize { get; private set; }
		public int MaxShaderStorageBlockSize { get; private set; }
		public int MaxShaderStorageBufferBindings { get; private set; }
		public int MaxComputeWorkGroupSizeX { get; private set; }
		public int MaxComputeWorkGroupSizeY { get; private set; }
		public int MaxComputeWorkGroupSizeZ { get; private set; }
		public int MaxComputeWorkGroupInvocations { get; private set; }
		public int MaxArrayTextureLayers { get; private set; }
		public int MaxCubeMapTextureSize { get; private set; }
		public int MaxVertexAttribs { get; private set; }
		public uint MaxElementIndex { get; private set; }
		public int MaxSamples { get; private set; }

		public bool SupportsComputeShaders { get { return IsAtLeast(4, 3); } }
		public bool SupportsIndirectDraw { get { return IsAtLeast(4, 0); } }
		public bool SupportsMultiDrawIndirect { get { return IsAtLeast(4, 3); } }
		public bool SupportsShaderStorageBuffers { get { return IsAtLeast(4, 3); } }
		public bool SupportsAtomicCounters { get { return IsAtLeast(4, 3); } }
		public bool SupportsPersistentMapping { get { return IsAtLeast(4, 4) || HasExtension("GL_ARB_buffer_storage"); } }
		public bool SupportsDirectStateAccess { get { return IsAtLeast(4, 5) || HasExtension("GL_ARB_direct_state_access"); } }
		public bool SupportsImmutableTextures { get { return IsAtLeast(4, 2) || HasExtension("GL_ARB_texture_storage"); } }
		public bool SupportsClipControl { get { return IsAtLeast(4, 5) || HasExtension("GL_ARB_clip_control"); } }
		public bool SupportsTextureBarrier { get { return IsAtLeast(4, 5) || HasExtension("GL_ARB_texture_barrier"); } }
		public bool SupportsTextureGather { get { return IsAtLeast(4, 0); } }
		public bool SupportsTessellation { get { return IsAtLeast(4, 0); } }
		public bool SupportsIndirectParameters { get { return IsAtLeast(4, 6) || HasExtension("GL_ARB_indirect_parameters"); } }
		public bool SupportsShaderDrawParameters { get { return IsAtLeast(4, 6) || HasExtension("GL_ARB_shader_draw_parameters"); } }
		public bool SupportsDebugOutput { get { return IsAtLeast(4, 3) || HasExtension("GL_ARB_debug_output"); } }
		/// <summary>GL_ARB_parallel_shader_compile, core from 4.3. Lets link checks be polled instead of blocking.</summary>
		public bool SupportsParallelShaderCompile { get { return IsAtLeast(4, 3) || HasExtension("GL_ARB_parallel_shader_compile"); } }
		public bool SupportsSpirv { get { return IsAtLeast(4, 6) || HasExtension("GL_ARB_gl_spirv"); } }

		private GlCapabilities(int major, int minor, string versionString, string glslVersion)
		{
			Major = major;
			Minor = minor;
			VersionString = versionString ?? "unknown";
			GlslVersion = glslVersion ?? "unknown";
			Vendor = "unknown";
			Renderer = "unknown";
			Extensions = new string[0];
			MaxTextureUnits = 0;
			MaxCombinedTextureUnits = 0;
			MaxVertexTextureUnits = 0;
			MaxDrawBuffers = 0;
			MaxColorAttachments = 0;
			MaxUniformBlockSize = 0;
			MaxShaderStorageBlockSize = 0;
			MaxShaderStorageBufferBindings = 0;
			MaxComputeWorkGroupSizeX = 0;
			MaxComputeWorkGroupSizeY = 0;
			MaxComputeWorkGroupSizeZ = 0;
			MaxComputeWorkGroupInvocations = 0;
			MaxArrayTextureLayers = 0;
			MaxCubeMapTextureSize = 0;
			MaxVertexAttribs = 0;
			MaxElementIndex = 0;
			MaxSamples = 0;
		}

		public bool IsAtLeast(int major, int minor)
		{
			return Major > major || (Major == major && Minor >= minor);
		}

		/// <summary>Case-insensitive extension lookup. Safe on contexts where string queries are disabled.</summary>
		public bool HasExtension(string name)
		{
			if (string.IsNullOrEmpty(name))
			{
				return false;
			}
			for (int i = 0; i < Extensions.Length; i++)
			{
				if (string.Equals(Extensions[i], name, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>Compact feature line used by the renderer log.</summary>
		public string FeatureSummary()
		{
			List<string> features = new List<string>();
			if (SupportsComputeShaders) features.Add("compute");
			if (SupportsPersistentMapping) features.Add("persistent-map");
			if (SupportsDirectStateAccess) features.Add("DSA");
			if (SupportsMultiDrawIndirect) features.Add("multi-draw-indirect");
			if (SupportsIndirectParameters) features.Add("indirect-count");
			if (SupportsShaderDrawParameters) features.Add("draw-id");
			if (SupportsClipControl) features.Add("clip-control");
			if (SupportsTextureBarrier) features.Add("texture-barrier");
			if (SupportsDebugOutput) features.Add("debug-output");
			if (SupportsParallelShaderCompile) features.Add("parallel-compile");
			return features.Count == 0 ? "baseline" : string.Join(", ", features.ToArray());
		}

		public override string ToString()
		{
			return Major + "." + Minor + " (" + VersionString + ", GLSL " + GlslVersion + ") [" + FeatureSummary() + "]";
		}

		/// <summary>Reads the version and limits of the currently current context. Never throws.</summary>
		/// <param name="queryStrings">False on platforms where GL.GetString is known to be unsafe.</param>
		/// <remarks>Queries go through Silk.NET.OpenGL (Phase 1); when the binding is
		/// unavailable the safe 4.1 baseline with zeroed limits is returned. Only
		/// </remarks>
		public static GlCapabilities Detect(bool queryStrings = true)
		{
			int major = 4;
			int minor = 1;
			try
			{
				GL gl = SilkNet.SilkGl.Context;
				if (gl != null)
				{
					int detectedMajor;
					int detectedMinor;
					gl.GetInteger(GetPName.MajorVersion, out detectedMajor);
					gl.GetInteger(GetPName.MinorVersion, out detectedMinor);
					if ((int)gl.GetError() == 0 && detectedMajor > 0 && detectedMinor >= 0)
					{
						major = detectedMajor;
						minor = detectedMinor;
					}
				}
			}
			catch
			{
				// No usable context - stay on the safe baseline.
				major = 4;
				minor = 1;
			}

			GlCapabilities result = new GlCapabilities(major, minor, "unknown", "unknown");
			QueryLimits(result);
			if (queryStrings)
			{
				QueryStrings(result);
			}
			return result;
		}

		private static void QueryStrings(GlCapabilities result)
		{
			result.VersionString = SafeString(StringName.Version, "unknown");
			result.GlslVersion = SafeString(StringName.ShadingLanguageVersion, "unknown");
			result.Vendor = SafeString(StringName.Vendor, "unknown");
			result.Renderer = SafeString(StringName.Renderer, "unknown");
			string extensions = SafeString(StringName.Extensions, string.Empty);
			if (string.IsNullOrEmpty(extensions))
			{
				result.Extensions = new string[0];
				return;
			}
			result.Extensions = extensions.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		}

		private static string SafeString(StringName name, string fallback)
		{
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null)
			{
				return fallback;
			}
			try
			{
				return gl.GetStringS(name) ?? fallback;
			}
			catch
			{
				gl.GetError();
				return fallback;
			}
		}

		private static void QueryLimits(GlCapabilities result)
		{
			// MaxTextureUnits is GL_MAX_TEXTURE_UNITS, the legacy fixed-function limit.
			// Shader samplers are bounded by GL_MAX_TEXTURE_IMAGE_UNITS instead; the old
			// query reported 8 and sent three previous investigations down the wrong path.
			result.MaxTextureUnits = SafeInt(GetPName.MaxTextureImageUnits);
			result.MaxCombinedTextureUnits = SafeInt(GetPName.MaxCombinedTextureImageUnits);
			result.MaxVertexTextureUnits = SafeInt(GetPName.MaxVertexTextureImageUnits);
			result.MaxDrawBuffers = SafeInt(GetPName.MaxDrawBuffers);
			result.MaxColorAttachments = SafeInt(GetPName.MaxColorAttachments);
			result.MaxUniformBlockSize = SafeInt(GetPName.MaxUniformBlockSize);
			// Silk's GetPName lacks MaxShaderStorageBlockSize/MaxSamples members; cast the
			// exact GL constants OpenTK's enums carried (All.MaxShaderStorageBlockSize).
			result.MaxShaderStorageBlockSize = SafeInt((GetPName)0x90DE);
			result.MaxShaderStorageBufferBindings = SafeInt(GetPName.MaxShaderStorageBufferBindings);
			result.MaxComputeWorkGroupInvocations = SafeInt(GetPName.MaxComputeWorkGroupInvocations);
			int[] groupSize = SafeIntArray(GetPName.MaxComputeWorkGroupSize, 3);
			if (groupSize.Length == 3)
			{
				result.MaxComputeWorkGroupSizeX = groupSize[0];
				result.MaxComputeWorkGroupSizeY = groupSize[1];
				result.MaxComputeWorkGroupSizeZ = groupSize[2];
			}
			result.MaxArrayTextureLayers = SafeInt(GetPName.MaxArrayTextureLayers);
			result.MaxCubeMapTextureSize = SafeInt(GetPName.MaxCubeMapTextureSize);
			result.MaxVertexAttribs = SafeInt(GetPName.MaxVertexAttribs);
			result.MaxSamples = SafeInt((GetPName)0x8D57);
			result.MaxElementIndex = (uint)SafeInt(GetPName.MaxElementIndex);
		}

		private static int SafeInt(GetPName name)
		{
			int value;
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null)
			{
				return 0;
			}
			try
			{
				gl.GetInteger(name, out value);
				if ((int)gl.GetError() == 0)
				{
					return value;
				}
			}
			catch
			{
				gl.GetError();
			}
			return 0;
		}

		private static int[] SafeIntArray(GetPName name, int count)
		{
			int[] values = new int[count];
			GL gl = SilkNet.SilkGl.Context;
			if (gl == null)
			{
				return values;
			}
			try
			{
				gl.GetInteger(name, values.AsSpan());
				if ((int)gl.GetError() == 0)
				{
					return values;
				}
			}
			catch
			{
				gl.GetError();
			}
			return new int[count];
		}

		/// </summary>
		public static IWindow CreateSilkWindow(Func<int, int, IWindow> factory, out GlCapabilities capabilities, Action<string> log = null, bool capAt41 = false)
		{
			if (factory == null)
			{
				throw new ArgumentNullException(nameof(factory));
			}

			int[][] candidates = capAt41 ? AppleCandidateVersions : CandidateVersions;
			if (capAt41 && log != null)
			{
				log("[GL] macOS: limiting GL context requests to 4.1.");
			}

			Exception lastError = null;
			foreach (int[] version in candidates)
			{
				IWindow window = null;
				try
				{
					window = factory(version[0], version[1]);
					// Silk refuses GL entry points until the window is initialized
					// ("just before the Load callback"); Initialize fires Load, which is
					// where hosts do their renderer setup, and Run() will not re-fire it.
					// Hosts bind SilkGl at the top of their Load handlers (context is
					// current there); binding earlier would resolve entry points while
					// no context is current and poison the binding.
					if (!window.IsInitialized)
					{
						window.Initialize();
					}
					window.MakeCurrent();
					// Bind now that the context is current, before Detect() touches GL
					// (re-binding the same source the Load handler used is harmless).
					SilkNet.SilkGl.BindToWindow(window);
					capabilities = Detect(false);
					if (log != null)
					{
						log("[GL] Requested " + version[0] + "." + version[1] + ", got " + capabilities.Major + "." + capabilities.Minor + ".");
					}
					return window;
				}
				catch (Exception ex)
				{
					lastError = ex;
					if (log != null)
					{
						log("[GL] Requested " + version[0] + "." + version[1] + " failed: " + ex.GetType().Name + ": " + ex.Message);
					}
					IDisposable disposable = window as IDisposable;
					if (disposable != null)
					{
						try { disposable.Dispose(); } catch { }
					}
					// As in CreateWindow: do not touch GL after a failed creation.
				}
			}

			throw new InvalidOperationException("No Silk.NET GL 4.x context could be created.", lastError);
		}
	}
}


