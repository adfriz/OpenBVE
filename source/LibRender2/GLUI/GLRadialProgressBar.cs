using System;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Circular progress indicator. Godot has no direct node for this, so it follows the
	/// Range pattern used by ProgressBar and Slider while drawing an arc instead of a bar.
	/// </summary>
	public class GLRadialProgressBar : GLControl
	{
		public double MinValue = 0.0;
		public double MaxValue = 1.0;
		public double Value = 0.0;

		/// <summary>Start of the arc in degrees. Zero is right, -90 is top.</summary>
		public float StartAngle = -90f;

		/// <summary>Total arc length in degrees. Negative values draw counter-clockwise.</summary>
		public float SweepAngle = 360f;

		public float Thickness = 8f;
		public bool ShowValue = false;
		public bool ShowPercent = false;
		public string ValueFormat = "0";
		public EventHandler ValueChanged;

		public Color128 TrackColor
		{
			get => StyleColor(GLStyleKey.RadialTrack, () => GLTheme.ScrollbarTrack);
			set => SetStyleColor(GLStyleKey.RadialTrack, value);
		}

		public Color128 FillColor
		{
			get => StyleColor(GLStyleKey.RadialFill, () => GLTheme.Accent);
			set => SetStyleColor(GLStyleKey.RadialFill, value);
		}

		public Color128 TextColor
		{
			get => StyleColor(GLStyleKey.RadialText, () => GLTheme.Text);
			set => SetStyleColor(GLStyleKey.RadialText, value);
		}

		private double Ratio
		{
			get
			{
				double range = MaxValue - MinValue;
				if (range <= 0.0) return 0.0;
				return System.Math.Max(0.0, System.Math.Min(1.0, (Value - MinValue) / range));
			}
		}

		private float Radius => System.Math.Max(0f, (float)System.Math.Min(Size.X, Size.Y) * 0.5f - Thickness * 0.5f);

		public GLRadialProgressBar(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			MouseFilter = GLMouseFilter.Ignore;
			Size = new Vector2(64f, 64f);
		}

		public void SetValue(double value) => GLRange.TrySet(ref Value, value, MinValue, MaxValue, ValueChanged, this);

		public override void Draw()
		{
			if (!IsVisible) return;
			float cx = (float)(Location.X + Size.X * 0.5);
			float cy = (float)(Location.Y + Size.Y * 0.5);
			float radius = Radius;
			if (radius <= 0f || Thickness <= 0f) return;

			DrawArc(cx, cy, radius, StartAngle, SweepAngle, TrackColor);
			if (Ratio > 0.0) DrawArc(cx, cy, radius, StartAngle, (float)(SweepAngle * Ratio), FillColor);

			if (!ShowValue) return;
			string text = ShowPercent
				? (Ratio * 100.0).ToString(ValueFormat, System.Globalization.CultureInfo.InvariantCulture) + "%"
				: Value.ToString(ValueFormat, System.Globalization.CultureInfo.InvariantCulture);
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, text, new Vector2(cx, cy), TextAlignment.CenterMiddle, TextColor);
		}

		/// <summary>
		/// Samples the arc into small square stamps. The step is tied to half the stroke
		/// thickness so the ring stays visually continuous without a custom mesh helper.
		/// </summary>
		private void DrawArc(float cx, float cy, float radius, float startAngle, float sweepAngle, Color128 color)
		{
			if (System.Math.Abs(sweepAngle) < 0.01f) return;
			double arcLength = System.Math.Abs(sweepAngle) * System.Math.PI / 180.0 * radius;
			int steps = (int)System.Math.Ceiling(arcLength / System.Math.Max(1.0, Thickness * 0.5));
			if (steps < 2) steps = 2;
			if (steps > 360) steps = 360;

			float half = Thickness * 0.5f;
			for (int i = 0; i <= steps; i++)
			{
				double angle = (startAngle + sweepAngle * i / steps) * System.Math.PI / 180.0;
				float x = cx + (float)(System.Math.Cos(angle) * radius);
				float y = cy + (float)(System.Math.Sin(angle) * radius);
				Renderer.Rectangle.Draw(null, new Vector2(x - half, y - half), new Vector2(Thickness, Thickness), color);
			}
		}
	}
}
