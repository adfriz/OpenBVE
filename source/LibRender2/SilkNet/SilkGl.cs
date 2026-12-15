using System;
using System.Runtime.InteropServices;
using Silk.NET.Core.Contexts;

namespace LibRender2.SilkNet
{
	/// <summary>
	/// Lazily created Silk.NET.OpenGL binding over the host's GL context. All hosts
	/// are Silk.NET windowing windows now and bind via <see cref="BindToWindow"/> over
	/// <c>window.GLContext</c>. Without a bound window there is no GL context to bind
	/// over, and <see cref="Context"/> stays null (callers degrade null-guarded).
	/// </summary>
	/// <remarks>
	/// Creation is attempted once, on whichever thread first asks (the render thread in
	/// practice, since every GL caller runs there). Failure is sticky: <see cref="Context"/>
	/// stays null and callers degrade (null-guarded) — there is no second GL binding anymore.
	/// See <c>documentation/SilkNetMigration.md</c>. Silk's enum names differ from the old
	/// OpenTK ones in places (<c>MemoryBarrierMask</c>, <c>BufferTargetARB</c>,
	/// <c>BufferAccessARB</c>, <c>InternalFormat</c>); check the 1:1 signature neighbours
	/// in the API docs before assuming a name carries over.
	/// </remarks>
	public static class SilkGl
	{
		private static Silk.NET.OpenGL.GL context;
		private static Silk.NET.OpenGL.Legacy.GL legacyContext;
		private static bool tried;
		private static bool triedLegacy;
		private static string versionString;
		private static string initError;
		private static Silk.NET.Core.Contexts.IGLContextSource boundSource;

		/// <summary>
		/// Binds the Silk.NET GL binding over the given Silk windowing context
		/// (<c>window.GLContext</c>). Hosts that create their window through
		/// Silk.NET.Windowing call this once, before first GL use. Resets the sticky
		/// one-shot state so a previously attempted (or failed) binding is replaced.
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
		/// the core binding omits), over the same bound window context, or null on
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
							: null;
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
				if (boundSource == null)
				{
					initError = "No Silk window bound (BindToWindow was not called)";
					return;
				}
				context = Silk.NET.OpenGL.GL.GetApi(boundSource);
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

	}
}
