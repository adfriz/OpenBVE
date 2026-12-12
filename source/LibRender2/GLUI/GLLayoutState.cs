//Simplified BSD License (BSD-2-Clause)
using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>Easing curves for layout-state transitions (Gum-style state animation).</summary>
	public enum GLEasing
	{
		Linear,
		EaseInQuad,
		EaseOutQuad,
		EaseInOutQuad,
		EaseInCubic,
		EaseOutCubic,
		EaseInOutCubic
	}

	/// <summary>Easing curve evaluation for <see cref="GLEasing"/>.</summary>
	public static class GLEasingMath
	{
		/// <summary>Applies an easing curve to a normalized time (clamped to 0..1).</summary>
		public static double Apply(GLEasing easing, double t)
		{
			t = Math.Max(0.0, Math.Min(1.0, t));
			switch (easing)
			{
				case GLEasing.EaseInQuad:
					return t * t;
				case GLEasing.EaseOutQuad:
					return 1.0 - (1.0 - t) * (1.0 - t);
				case GLEasing.EaseInOutQuad:
					return t < 0.5 ? 2.0 * t * t : 1.0 - Math.Pow(-2.0 * t + 2.0, 2.0) * 0.5;
				case GLEasing.EaseInCubic:
					return t * t * t;
				case GLEasing.EaseOutCubic:
					return 1.0 - Math.Pow(1.0 - t, 3.0);
				case GLEasing.EaseInOutCubic:
					return t < 0.5 ? 4.0 * t * t * t : 1.0 - Math.Pow(-2.0 * t + 2.0, 3.0) * 0.5;
				default:
					return t;
			}
		}
	}

	/// <summary>
	/// A Gum-style named-state snapshot of a control's layout/visual variables
	/// (location, size, rotation, scale, modulate, visibility, enabled state).
	/// Capture with <see cref="Capture"/>, blend with <see cref="BlendedTo"/>, write back
	/// with <see cref="ApplyTo"/>. Controls store named states and run timed transitions
	/// between them (see GLControl.DefineLayoutState / TransitionToLayoutState).
	/// </summary>
	public sealed class GLLayoutState
	{
		public Vector2 Location;
		public Vector2 Size;
		public Vector2 Scale;
		public float Rotation;
		public Color128 Modulate;
		public Color128 SelfModulate;
		public bool Visible;
		public bool Enabled;

		/// <summary>Captures the current layout/visual state of a control.</summary>
		public static GLLayoutState Capture(GLControl control)
		{
			if (control == null) throw new ArgumentNullException(nameof(control));
			return new GLLayoutState
			{
				Location = control.Location,
				Size = control.Size,
				Scale = control.Scale,
				Rotation = control.Rotation,
				Modulate = control.Modulate,
				SelfModulate = control.SelfModulate,
				Visible = control.IsVisible,
				Enabled = control.Enabled
			};
		}

		/// <summary>Writes this state back to a control through its normal properties (dirty marking and events included).</summary>
		public void ApplyTo(GLControl control)
		{
			if (control == null) throw new ArgumentNullException(nameof(control));
			control.Location = Location;
			control.Size = Size;
			control.Scale = Scale;
			control.Rotation = Rotation;
			control.Modulate = Modulate;
			control.SelfModulate = SelfModulate;
			control.IsVisible = Visible;
			control.Enabled = Enabled;
		}

		/// <summary>Interpolates toward another state. Numeric/vector/color channels lerp;
		/// discrete flags (Visible, Enabled) take the target value from the midpoint on.</summary>
		public GLLayoutState BlendedTo(GLLayoutState other, double t)
		{
			if (other == null) throw new ArgumentNullException(nameof(other));
			t = Math.Max(0.0, Math.Min(1.0, t));
			bool discrete = t >= 0.5;
			return new GLLayoutState
			{
				Location = Lerp(Location, other.Location, t),
				Size = Lerp(Size, other.Size, t),
				Scale = Lerp(Scale, other.Scale, t),
				Rotation = (float)Lerp(Rotation, other.Rotation, t),
				Modulate = Lerp(Modulate, other.Modulate, t),
				SelfModulate = Lerp(SelfModulate, other.SelfModulate, t),
				Visible = discrete ? other.Visible : Visible,
				Enabled = discrete ? other.Enabled : Enabled
			};
		}

		private static double Lerp(double a, double b, double t) => a + (b - a) * t;

		private static Vector2 Lerp(Vector2 a, Vector2 b, double t)
		{
			return new Vector2((float)Lerp(a.X, b.X, t), (float)Lerp(a.Y, b.Y, t));
		}

		private static Color128 Lerp(Color128 a, Color128 b, double t)
		{
			return new Color128(
				(float)Lerp(a.R, b.R, t),
				(float)Lerp(a.G, b.G, t),
				(float)Lerp(a.B, b.B, t),
				(float)Lerp(a.A, b.A, t));
		}
	}
}
