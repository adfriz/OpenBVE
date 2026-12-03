using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenTK.Input;

namespace LibRender2.Primitives
{
	/// <summary>Axis used by a first-class GLUI scroll bar.</summary>
	public enum GLScrollBarOrientation
	{
		Horizontal,
		Vertical
	}

	/// <summary>
	/// Godot-style ScrollBar range widget. The scroll container still draws its own compact
	/// bar, but this control can be placed and bound independently like HScrollBar/VScrollBar.
	/// </summary>
	public class GLScrollBar : GLControl
	{
		private Color128? trackColor;
		private Color128? handleColor;
		private Color128? hoverColor;
		private bool dragging;
		private double dragStartValue;
		private double dragStartCoord;

		public GLScrollBarOrientation Orientation = GLScrollBarOrientation.Vertical;
		public double MinValue = 0.0;
		public double MaxValue = 1.0;
		public double Value = 0.0;
		public double PageSize = 0.25;
		public double Step = 0.05;
		public float Thickness = 12f;
		public EventHandler ValueChanged;

		public Color128 TrackColor
		{
			get => trackColor ?? GLTheme.ScrollbarTrack;
			set => trackColor = value;
		}

		public Color128 HandleColor
		{
			get => handleColor ?? GLTheme.ScrollbarHandle;
			set => handleColor = value;
		}

		public Color128 HoverColor
		{
			get => hoverColor ?? GLTheme.ControlHover;
			set => hoverColor = value;
		}

		public override bool IsPointerCaptured => dragging;

		public GLScrollBar(BaseRenderer renderer) : this(renderer, GLScrollBarOrientation.Vertical)
		{
		}

		public GLScrollBar(BaseRenderer renderer, GLScrollBarOrientation orientation) : base(renderer)
		{
			IsVisible = true;
			Orientation = orientation;
			FocusMode = GLFocusMode.All;
			Size = orientation == GLScrollBarOrientation.Horizontal
				? new Vector2(160f, Thickness)
				: new Vector2(Thickness, 160f);
		}

		public void SetValue(double value)
		{
			double clamped = Math.Max(MinValue, Math.Min(MaxValue, value));
			if (Math.Abs(clamped - Value) < 0.000001) return;
			Value = clamped;
			ValueChanged?.Invoke(this, EventArgs.Empty);
		}

		private double Range => Math.Max(0.0, MaxValue - MinValue);

		private double TrackStart => Orientation == GLScrollBarOrientation.Horizontal
			? Location.X
			: Location.Y;

		private double TrackLength => Orientation == GLScrollBarOrientation.Horizontal ? Size.X : Size.Y;

		private Vector2 TrackLocation => Orientation == GLScrollBarOrientation.Horizontal
			? new Vector2(Location.X, Location.Y + (float)System.Math.Max(0.0, (Size.Y - Thickness) * 0.5))
			: new Vector2(Location.X + (float)System.Math.Max(0.0, (Size.X - Thickness) * 0.5), Location.Y);

		private Vector2 TrackSize => Orientation == GLScrollBarOrientation.Horizontal
			? new Vector2(Size.X, Thickness)
			: new Vector2(Thickness, Size.Y);

		private double HandleLength
		{
			get
			{
				double length = TrackLength;
				if (Range <= 0.0 || PageSize <= 0.0) return length;
				double ratio = Math.Max(0.05, Math.Min(1.0, PageSize / Range));
				length = System.Math.Max(12.0, length * ratio);
				return Math.Min(length, TrackLength);
			}
		}

		private double HandlePosition
		{
			get
			{
				double travel = TrackLength - HandleLength;
				if (Range <= 0.0 || travel <= 0.0) return 0.0;
				return ((Value - MinValue) / Range) * travel;
			}
		}

		private Vector2 HandleLocation
		{
			get
			{
				Vector2 track = TrackLocation;
				return Orientation == GLScrollBarOrientation.Horizontal
					? new Vector2((float)(track.X + HandlePosition), track.Y)
					: new Vector2(track.X, (float)(track.Y + HandlePosition));
			}
		}

		private Vector2 HandleSize => Orientation == GLScrollBarOrientation.Horizontal
			? new Vector2((float)HandleLength, Thickness)
			: new Vector2(Thickness, (float)HandleLength);

		private double CoordAt(int x, int y) => Orientation == GLScrollBarOrientation.Horizontal
			? x - TrackStart
			: y - TrackStart;

		private bool IsOnTrack(int x, int y)
		{
			Vector2 track = TrackLocation;
			Vector2 size = TrackSize;
			return x >= track.X && x <= track.X + size.X && y >= track.Y && y <= track.Y + size.Y;
		}

		private bool IsOnHandle(int x, int y)
		{
			Vector2 handle = HandleLocation;
			Vector2 size = HandleSize;
			return x >= handle.X && x <= handle.X + size.X && y >= handle.Y && y <= handle.Y + size.Y;
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Renderer.Rectangle.Draw(null, TrackLocation, TrackSize, TrackColor);
			Color128 handle = CurrentlySelected || HasFocus ? HoverColor : HandleColor;
			Renderer.Rectangle.Draw(null, HandleLocation, HandleSize, handle);
			DrawFocusRing();
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled || !IsOnTrack(x, y)) return;
			double coord = CoordAt(x, y);
			double position = HandlePosition;
			if (coord < position || coord > position + HandleLength)
			{
				SetValue(Value + (coord < position ? -PageSize : PageSize));
				return;
			}
			dragging = true;
			dragStartValue = Value;
			dragStartCoord = coord;
		}

		public override void MouseMove(int x, int y)
		{
			CurrentlySelected = IsOnTrack(x, y);
			if (!dragging) return;
			double travel = TrackLength - HandleLength;
			if (travel <= 0.0) return;
			SetValue(dragStartValue + (CoordAt(x, y) - dragStartCoord) / travel * Range);
		}

		public override void MouseUp(int x, int y)
		{
			dragging = false;
			base.MouseUp(x, y);
		}

		public override void MouseWheel(int delta)
		{
			SetValue(Value - delta * Step);
		}

		public override bool HandlesMouseWheel => true;

		public override void KeyDown(Key key)
		{
			if (Orientation == GLScrollBarOrientation.Horizontal)
			{
				if (key == Key.Left) SetValue(Value - Step);
				else if (key == Key.Right) SetValue(Value + Step);
			}
			else
			{
				if (key == Key.Up) SetValue(Value - Step);
				else if (key == Key.Down) SetValue(Value + Step);
			}

			if (key == Key.PageUp) SetValue(Value - PageSize);
			else if (key == Key.PageDown) SetValue(Value + PageSize);
			else if (key == Key.Home) SetValue(MinValue);
			else if (key == Key.End) SetValue(MaxValue);
		}

		public override bool OnAdjust(int direction)
		{
			SetValue(Value + direction * Step);
			return true;
		}
	}

	/// <summary>Horizontal GLScrollBar.</summary>
	public class GLHScrollBar : GLScrollBar
	{
		public GLHScrollBar(BaseRenderer renderer) : base(renderer, GLScrollBarOrientation.Horizontal)
		{
		}
	}

	/// <summary>Vertical GLScrollBar.</summary>
	public class GLVScrollBar : GLScrollBar
	{
		public GLVScrollBar(BaseRenderer renderer) : base(renderer, GLScrollBarOrientation.Vertical)
		{
		}
	}
}
