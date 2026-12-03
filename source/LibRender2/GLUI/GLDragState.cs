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

		/// <summary>Returns the dragged value using pixel movement along one axis.</summary>
		public double ValueAt(int x, int y, double unitsPerPixel, bool horizontal)
		{
			double delta = horizontal ? x - StartX : y - StartY;
			return StartValue + delta * unitsPerPixel;
		}
	}
}
