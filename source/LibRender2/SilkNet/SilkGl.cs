using System;
using System.Runtime.InteropServices;
using Silk.NET.Core.Contexts;

namespace LibRender2.SilkNet
{
	/// <summary>
	/// Lazily created Silk.NET.OpenGL binding over the GL context that is already current
	/// (today that context is still owned by the OpenTK <c>GameWindow</c>). Both bindings
	/// resolve to the same native entry points, so migrated code can drive the live context
	/// through Silk.NET while the rest of the renderer keeps using OpenTK - that coexistence
	/// is the whole point of migrating incrementally, one leaf at a time.
	/// </summary>
	/// <remarks>
	/// Creation is attempted once, on whichever thread first asks (the render thread in
	/// practice, since every GL caller runs there). Failure is sticky: <see cref="Context"/>
	/// stays null and callers must keep their OpenTK path as a fallback until the windowing
	/// phase makes Silk.NET the only way a context is created. See
	/// <c>documentation/SilkNetMigration.md</c>.
	/// </remarks>
	/// <remarks>
	/// The upstream pattern this approximates is <c>window.CreateOpenGL()</c> from the
	/// Silk.NET OpenGL tutorial (https://dotnet.github.io/Silk.NET/docs/opengl/c1/1-hello-window),
	/// which resolves entry points through the windowing backend that owns the context.
	/// Until Phase 3 (Silk.NET windowing) the current context is OpenTK's, so
	/// <see cref="ResolveProcAddress"/> plays that loader role itself. Note Silk's enum
	/// names differ from OpenTK's in places (<c>MemoryBarrierMask</c>,
	/// <c>BufferTargetARB</c>, <c>BufferAccessARB</c>, <c>SizedInternalFormat</c> only where
	/// the overload asks for <c>InternalFormat</c>); check the 1:1 signature neighbours in
	/// the API docs before assuming an OpenTK enum name carries over.
	/// </remarks>
	public static class SilkGl
	{
		private static Silk.NET.OpenGL.GL context;
		private static Silk.NET.OpenGL.Legacy.GL legacyContext;
		private static bool tried;
		private static bool triedLegacy;
		private static DefaultNativeContext platformLibrary;
		private static string versionString;
		private static string initError;
		private static Silk.NET.Core.Contexts.IGLContextSource boundSource;

		/// <summary>
		/// Binds the Silk.NET GL binding over the given Silk windowing context
		/// (<c>window.GLContext</c>) instead of the hand-rolled resolver over whatever
		/// context happens to be current. This is the Phase 3 path: hosts that create
		/// their window through Silk.NET.Windowing call this once, before first GL use.
		/// Resets the sticky one-shot state so a previously attempted (or failed)
		/// resolver-based binding is replaced. OpenTK hosts never call this and keep
		/// the resolver path until their own windowing migration.
		/// </summary>
		public static void BindToWindow(Silk.NET.Core.Contexts.IGLContextSource source)
		{
			if (source == null)
			{
				return;
			}
			boundSource = source;
			context = null;
			legacyContext = null;
			versionString = null;
			initError = null;
			tried = false;
			triedLegacy = false;
			Ensure();
		}

		/// <summary>The Silk.NET GL binding, or null when it could not be created over the current context.</summary>
		public static Silk.NET.OpenGL.GL Context
		{
			get
			{
				Ensure();
				return context;
			}
		}

		/// <summary>
		/// The Silk.NET.OpenGL.Legacy binding (immediate-mode entry points like glColor4 that
		/// the core binding omits), over the same current context and resolver, or null on
		/// the same sticky-failure terms as <see cref="Context"/>. Only for the few remaining
		/// legacy-context call sites; new code must use the core binding.
		/// </summary>
		public static Silk.NET.OpenGL.Legacy.GL LegacyContext
		{
			get
			{
				if (!triedLegacy)
				{
					triedLegacy = true;
					try
					{
						legacyContext = boundSource != null
							? Silk.NET.OpenGL.Legacy.GL.GetApi(boundSource)
							: Silk.NET.OpenGL.Legacy.GL.GetApi(ResolveProcAddress);
					}
					catch
					{
						legacyContext = null;
					}
				}
				return legacyContext;
			}
		}

		/// <summary>Whether the Silk.NET binding is available over the current context.</summary>
		public static bool Available
		{
			get
			{
				Ensure();
				return context != null;
			}
		}

		/// <summary>GL_VERSION as reported through Silk.NET, or null when unavailable.</summary>
		public static string VersionString
		{
			get
			{
				Ensure();
				return versionString;
			}
		}

		/// <summary>Why creation failed, or null when it succeeded (or was not attempted yet).</summary>
		public static string InitError
		{
			get
			{
				Ensure();
				return initError;
			}
		}

		/// <summary>
		/// Marks the binding permanently unavailable (sticky, like a failed Ensure).
		/// For Vulkan-first windows (Phase 5 scene mode) where there is deliberately
		/// no GL context: without this, Ensure() would spuriously bind over the
		/// platform library's exports and GL calls would fault instead of taking
		/// the designed null-guarded degradation paths in migrated leaves.
		/// </summary>
		public static void MarkUnavailable(string reason)
		{
			tried = true;
			triedLegacy = true;
			context = null;
			legacyContext = null;
			versionString = null;
			initError = reason;
		}

		private static void TryWarmup(Action action)
		{
			try { action(); } catch { }
		}

		/// <summary>Attempts to create the binding once. Safe to call repeatedly and from any thread.</summary>
		public static void Ensure()
		{
			if (tried)
			{
				return;
			}
			tried = true;
			try
			{
				context = boundSource != null
					? Silk.NET.OpenGL.GL.GetApi(boundSource)
					: Silk.NET.OpenGL.GL.GetApi(ResolveProcAddress);
				if (context == null)
				{
					initError = "GL.GetApi returned null";
					return;
				}
				try
				{
					// GetStringS marshals the C string in one call; the raw GetString returns byte*.
					versionString = context.GetStringS(Silk.NET.OpenGL.StringName.Version);
				}
				catch
				{
					// A version string is a nicety for logs, never a reason to drop the binding.
					versionString = null;
				}
				try
				{
					// Warm up dispose-only entry points while the context is still
					// current: Silk resolves symbols lazily, and a first call after
					// window teardown (shutdown Dispose paths) would otherwise fail
					// symbol resolution. Deleting handle 0 is a GL no-op.
					uint zero = 0;
					TryWarmup(() => context.DeleteProgram(0));
					TryWarmup(() => context.DeleteShader(0));
					TryWarmup(() => context.DeleteBuffer(0));
					TryWarmup(() => context.DeleteBuffers(1, ref zero));
					TryWarmup(() => context.DeleteVertexArray(0));
					TryWarmup(() => context.DeleteVertexArrays(1, ref zero));
					TryWarmup(() => context.DeleteTexture(0));
					TryWarmup(() => context.DeleteFramebuffer(0));
					TryWarmup(() => context.DeleteRenderbuffer(0));
					TryWarmup(() => context.DeleteSampler(0));
					TryWarmup(() => context.DeleteSync(IntPtr.Zero));
				}
				catch
				{
					// Warmup is best-effort; missing entry points stay on the lazy path.
				}
			}
			catch (Exception ex)
			{
				context = null;
				initError = ex.GetType().Name + ": " + ex.Message;
			}
		}

		/// <summary>
		/// Resolves a GL entry point in the current context. The order matters: the loader of
		/// the backend that actually owns the context (SDL2 when OpenTK is configured for it,
		/// WGL on Windows, GLX on Linux) must win over the platform library, whose exports
		/// only cover GL 1.1 core entry points. Every candidate is best-effort - a backend
		/// that is not in use simply returns zero or throws, and the next one is tried.
		/// Known gap: a few legacy core entry points (glGetTexImage) are exported by neither
		/// opengl32 nor wglGetProcAddress - they resolve to zero and Silk.NET leaves those
		/// delegates null, so migrated code must avoid them (glGetTexSubImage covers reads).
		/// </summary>
		private static IntPtr ResolveProcAddress(string name)
		{
			IntPtr address = IntPtr.Zero;

			// The context-extension loaders know about the *current* context, whichever
			// backend created it (WGL directly, GLX/EGL under SDL2 on Linux, ...). OpenTK's
			// own loader types are internal to OpenTK.dll, hence the standard entry points.
			if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			{
				try
				{
					address = wglGetProcAddress(name);
				}
				catch
				{
					// opengl32 not loadable (should not happen on Windows); fall through.
				}
			}
			else if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
			{
				try
				{
					address = glXGetProcAddress(name);
				}
				catch
				{
					// No GLX (EGL-only system); fall through to EGL below.
				}
				if (address == IntPtr.Zero)
				{
					try
					{
						address = eglGetProcAddress(name);
					}
					catch
					{
						// No EGL either; fall through to the platform library.
					}
				}
			}

			if (address == IntPtr.Zero)
			{
				try
				{
					DefaultNativeContext library = EnsurePlatformLibrary();
					if (library != null)
					{
						address = library.GetProcAddress(name, null);
					}
				}
				catch
				{
					// Platform library unavailable; give up and let Silk.NET record a
					// missing entry point.
				}
			}

			return address;
		}

		/// <summary>
		/// Loads (once, via Silk.NET.Core's own <see cref="DefaultNativeContext"/> loader) the
		/// platform GL library for the exported-entry-point fallback.
		/// </summary>
		private static DefaultNativeContext EnsurePlatformLibrary()
		{
			if (platformLibrary != null)
			{
				return platformLibrary;
			}
			string[] candidates;
			if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			{
				candidates = new[] { "opengl32.dll" };
			}
			else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
			{
				candidates = new[]
				{
					"/System/Library/Frameworks/OpenGL.framework/OpenGL",
					"/System/Library/Frameworks/OpenGL.framework/Libraries/libGL.dylib"
				};
			}
			else
			{
				candidates = new[] { "libGL.so.1", "libOpenGL.so.0", "libGL.so" };
			}
			// DefaultNativeContext tries each name with Silk's platform LibraryLoader and
			// throws if none load; the caller treats that as "no fallback available".
			platformLibrary = new DefaultNativeContext(candidates);
			return platformLibrary;
		}

		// The two context-extension entry points have no managed home in the packages
		// (Silk.NET.Windowing would provide them once the windowing phase lands), so these
		// two P/Invokes - and only these - stay.
		[DllImport("opengl32.dll", EntryPoint = "wglGetProcAddress")]
		private static extern IntPtr wglGetProcAddress(string name);

		[DllImport("libGL.so.1", EntryPoint = "glXGetProcAddress")]
		private static extern IntPtr glXGetProcAddress(string name);

		[DllImport("libEGL.so.1", EntryPoint = "eglGetProcAddress")]
		private static extern IntPtr eglGetProcAddress(string name);
	}
}
