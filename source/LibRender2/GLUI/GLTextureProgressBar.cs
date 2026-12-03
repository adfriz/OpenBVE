using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>Direction in which a texture progress bar reveals its texture.</summary>
	public enum GLTextureProgressFillMode
	{
		LeftToRight,
		TopToBottom
	}

	/// <summary>
	/// Godot-style TextureProgressBar. Draws a solid track, then reveals the assigned texture
	/// from its top-left corner according to the current value.
	/// </summary>
	public class GLTextureProgressBar : GLControl
	{
		private Color128? trackColor;

		public double MinValue = 0.0;
		public double MaxValue = 1.0;
		public double Value = 0.0;
		public GLTextureProgressFillMode FillMode = GLTextureProgressFillMode.LeftToRight;
		public EventHandler ValueChanged;

		public Color128 TrackColor
		{
			get => trackColor ?? GLTheme.ControlBackground;
			set => trackColor = value;
		}

		public GLTextureProgressBar(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			MouseFilter = GLMouseFilter.Ignore;
			BackgroundColor = Color128.White;
			Size = new Vector2(120f, 16f);
		}

		/// <summary>Sets the value, clamps it to range and notifies subscribers when it changes.</summary>
		public void SetValue(double value)
		{
			double clamped = Math.Max(MinValue, Math.Min(MaxValue, value));
			if (Math.Abs(clamped - Value) < 0.000001) return;
			Value = clamped;
			ValueChanged?.Invoke(this, EventArgs.Empty);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Renderer.Rectangle.Draw(null, Location, Size, TrackColor);

			double range = MaxValue - MinValue;
			if (range <= 0.0 || Texture == null) return;
			double ratio = Math.Max(0.0, Math.Min(1.0, (Value - MinValue) / range));
			if (ratio <= 0.0) return;

			Vector2 uvScale = FillMode == GLTextureProgressFillMode.TopToBottom
				? new Vector2(1f, (float)ratio)
				: new Vector2((float)ratio, 1f);
			Renderer.Rectangle.Draw(Texture, Location, Size, BackgroundColor, uvScale);
		}
	}
}
