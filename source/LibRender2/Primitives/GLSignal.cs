using System;
using System.Collections.Generic;

namespace LibRender2.Primitives
{
	/// <summary>Typed connect/disconnect/emit, using plain C# delegates.</summary>
	public sealed class GLSignal<T>
	{
		private readonly List<Action<object, T>> handlers = new List<Action<object, T>>();

		public int Count => handlers.Count;

		public GLSignal<T> Connect(Action<object, T> handler)
		{
			if (handler == null) throw new ArgumentNullException(nameof(handler));
			if (!handlers.Contains(handler)) handlers.Add(handler);
			return this;
		}

		public bool Disconnect(Action<object, T> handler)
		{
			return handler != null && handlers.Remove(handler);
		}

		public void Emit(object sender, T value)
		{
			foreach (Action<object, T> handler in handlers.ToArray())
			{
				handler(sender, value);
			}
		}
	}

	/// <summary>Parameterless signal for plain notifications.</summary>
	public sealed class GLSignal
	{
		private readonly List<Action> handlers = new List<Action>();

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
			foreach (Action handler in handlers.ToArray())
			{
				handler();
			}
		}
	}
}
