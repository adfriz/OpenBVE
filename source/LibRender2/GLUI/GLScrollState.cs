using System;
using Key = OpenBveApi.Input.Key;

namespace LibRender2.Primitives
{
	/// <summary>Shared scroll offset, clamping and keyboard handling for GLUI widgets.</summary>
	public sealed class GLScrollState
	{
		public double Offset;
		public double Max;
		public double Step = 24.0;

		public void Clamp()
		{
			if (Offset < 0.0) Offset = 0.0;
			if (Offset > Max) Offset = Max;
		}

		public void ScrollBy(double delta)
		{
			Offset += delta;
			Clamp();
		}

		/// <summary>Applies a scroll key. Returns true when the key was handled.</summary>
		public bool HandleKey(OpenBveApi.Input.Key key, double pageSize)
		{
			switch (key)
			{
				case Key.Up:
					ScrollBy(-Step);
					return true;
				case Key.Down:
					ScrollBy(Step);
					return true;
				case Key.PageUp:
					ScrollBy(-pageSize);
					return true;
				case Key.PageDown:
					ScrollBy(pageSize);
					return true;
				case Key.Home:
					Offset = 0.0;
					Clamp();
					return true;
				case Key.End:
					Offset = Max;
					Clamp();
					return true;
				default:
					return false;
			}
		}
	}
}
