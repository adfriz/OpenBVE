using OpenTK.Input;

namespace LibRender2.Primitives
{
	/// <summary>Shared drag bookkeeping for sliders, scroll bars and splitters.</summary>
	public sealed class GLDragState
	{
		public bool Active;
		public int StartX;
		public int StartY;
		public double StartValue;

		public void Begin(int x, int y, double value)
		{
			Active = true;
			StartX = x;
			StartY = y;
			StartValue = value;
		}

		public void End()
		{
			Active = false;
		}

		/// <summary>
		/// Ends a drag whose mouse-up was missed, e.g. because the button was released
		/// outside the window. Call on each move while a drag may be in progress.
		/// </summary>
		public void SyncButton()
		{
			if (Active && !Mouse.GetState().IsButtonDown(MouseButton.Left)) End();
		}

		/// <summary>Returns the dragged value using pixel movement along one axis.</summary>
		public double ValueAt(int x, int y, double unitsPerPixel, bool horizontal)
		{
			double delta = horizontal ? x - StartX : y - StartY;
			return StartValue + delta * unitsPerPixel;
		}
	}
}
