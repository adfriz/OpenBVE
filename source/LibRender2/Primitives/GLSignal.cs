using System;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A typed, subscribable signal. It follows Godot's connect/emit idea but uses plain C#
	/// delegates, so callers get type checking and IDE completion without generator code.
	/// </summary>
	public sealed class GLSignal<T>
	{
		private readonly System.Collections.Generic.List<Action<object, T>> handlers
			= new System.Collections.Generic.List<Action<object, T>>();

		/// <summary>Number of connected handlers.</summary>
		public int Count => handlers.Count;

		/// <summary>Adds a handler. Returns the signal so connections can be chained.</summary>
		public GLSignal<T> Connect(Action<object, T> handler)
		{
			if (handler == null) throw new ArgumentNullException(nameof(handler));
			if (!handlers.Contains(handler)) handlers.Add(handler);
			return this;
		}

		/// <summary>Removes a handler. Returns false when it was not connected.</summary>
		public bool Disconnect(Action<object, T> handler)
		{
			return handler != null && handlers.Remove(handler);
		}

		/// <summary>Calls every connected handler. Emitting may connect or disconnect safely.</summary>
		public void Emit(object sender, T value)
		{
			Action<object, T>[] snapshot = handlers.ToArray();
			foreach (Action<object, T> handler in snapshot)
			{
				handler(sender, value);
			}
		}
	}

	/// <summary>Parameterless version of <see cref="GLSignal{T}"/>, for plain notifications.</summary>
	public sealed class GLSignal
	{
		private readonly System.Collections.Generic.List<Action> handlers = new System.Collections.Generic.List<Action>();

		public int Count => handlers.Count;

		public GLSignal Connect(Action handler)
		{
			if (handler == null) throw new ArgumentNullException(nameof(handler));
			if (!handlers.Contains(handler)) handlers.Add(handler);
			return this;
		}

		public bool Disconnect(Action handler)
		{
			return handler != null && handlers.Remove(handler);
		}

		public void Emit()
		{
			Action[] snapshot = handlers.ToArray();
			foreach (Action handler in snapshot)
			{
				handler();
			}
		}
	}
}
