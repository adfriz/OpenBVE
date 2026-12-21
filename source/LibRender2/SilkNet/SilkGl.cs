using GL = LibRender2.SilkNet.SilkGlFacade;
using System;
using System.Threading;
using OpenTK.Graphics;
using SilkGL = Silk.NET.OpenGL.GL;
using SilkLegacy = Silk.NET.OpenGL.Legacy.GL;

namespace LibRender2.SilkNet
{
	/// <summary>
	/// Lazily creates Silk.NET OpenGL bindings over the OpenTK-owned GL context.
	/// Hosts keep their OpenTK windows; LibRender2 calls Silk instead of OpenTK's GL binding.
	/// The binding is refreshed when the current context or render thread changes.
	/// </summary>
	public static class SilkGl
	{
		private static object boundContext;
		private static int boundThread;
		private static SilkGL context;
		private static SilkLegacy legacyContext;
		private static string initError;
		private static string versionString;

		/// <summary>The core Silk.NET OpenGL binding, or null when no GL context is current.</summary>
		public static SilkGL Context
		{
			get
			{
				Ensure();
				return context;
			}
		}

		/// <summary>The Silk.NET OpenGL Legacy binding for immediate-mode entry points.</summary>
		public static SilkLegacy LegacyContext
		{
			get
			{
				Ensure();
				return legacyContext;
			}
		}

		/// <summary>True when a Silk binding is available over the current GL context.</summary>
		public static bool Available
		{
			get
			{
				Ensure();
				return context != null;
			}
		}

		/// <summary>GL_VERSION read through Silk, or null when unavailable.</summary>
		public static string VersionString
		{
			get
			{
				Ensure();
				return versionString;
			}
		}

		/// <summary>Why binding failed, or null when it succeeded.</summary>
		public static string InitError
		{
			get
			{
				Ensure();
				return initError;
			}
		}

		/// <summary>Forces a rebind on the next access, e.g. after recreating a GL context.</summary>
		public static void Invalidate()
		{
			boundContext = null;
			boundThread = -1;
			context = null;
			legacyContext = null;
			initError = null;
			versionString = null;
		}

		private static void Ensure()
		{
			int thread = Thread.CurrentThread.ManagedThreadId;
			IGraphicsContextInternal otk = GraphicsContext.CurrentContext as IGraphicsContextInternal;
			if (otk == null)
			{
				if (!ReferenceEquals(boundContext, null) || boundThread != thread)
				{
					Invalidate();
					initError = "No current OpenTK GL context";
				}
				return;
			}

			if (context != null && ReferenceEquals(boundContext, otk) && boundThread == thread)
			{
				return;
			}

			Invalidate();
			boundContext = otk;
			boundThread = thread;
			try
			{
				Func<string, IntPtr> loader = otk.GetAddress;
				context = SilkGL.GetApi(loader);
				legacyContext = SilkLegacy.GetApi(loader);
				if (context == null)
				{
					initError = "Silk.NET.OpenGL.GL.GetApi returned null";
					return;
				}
				try
				{
					versionString = context.GetStringS(Silk.NET.OpenGL.StringName.Version);
				}
				catch
				{
					versionString = null;
				}
			}
			catch (Exception ex)
			{
				context = null;
				legacyContext = null;
				initError = ex.GetType().Name + ": " + ex.Message;
			}
		}
	}
}
