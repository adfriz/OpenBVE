using System;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Shared base for Range-style GLUI widgets: progress bars, sliders and scroll bars.
	/// Keeps one clamp/notify implementation and one normalised ratio for drawing.
	/// </summary>
	public abstract class GLRangeControl : GLControl
	{
		public double MinValue = 0.0;
		public double MaxValue = 1.0;
		public double Value = 0.0;
		public EventHandler ValueChanged;

		protected GLRangeControl(BaseRenderer renderer) : base(renderer)
		{
		}

		public double Range => Math.Max(0.0, MaxValue - MinValue);

		/// <summary>Value normalised to 0..1, or 0 when the range is empty.</summary>
		public double Ratio
		{
			get
			{
				double range = Range;
				if (range <= 0.0) return 0.0;
				return OpenTK.MathHelper.Clamp((Value - MinValue) / range, 0.0, 1.0);
			}
		}

		public void SetValue(double value)
		{
			GLRange.TrySet(ref Value, value, MinValue, MaxValue, ValueChanged, this);
		}
	}
}
