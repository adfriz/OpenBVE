using System;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A labelled value row. Fields expose a typed Value and a Godot-style Changed signal,
	/// so option code reads and writes values instead of poking at widget internals.
	/// </summary>
	public abstract class GLField<T>
	{
		protected GLField(GLHBoxContainer row)
		{
			Row = row;
		}

		/// <summary>The row holding the caption and the control.</summary>
		public GLHBoxContainer Row { get; }

		/// <summary>The underlying widget, available for layout or styling tweaks.</summary>
		public abstract GLControl Control { get; }

		/// <summary>Raised when the user changes the value.</summary>
		public GLSignal<T> Changed { get; } = new GLSignal<T>();

		/// <summary>The current value of the field.</summary>
		public abstract T Value { get; set; }

		/// <summary>Connects a change handler and returns the field for chaining.</summary>
		public GLField<T> OnChanged(Action<object, T> handler)
		{
			Changed.Connect(handler);
			return this;
		}

		/// <summary>Notifies subscribers that the value changed.</summary>
		protected void EmitChanged()
		{
			Changed.Emit(this, Value);
		}
	}

	/// <summary>A boolean field backed by <see cref="GLToggle"/>.</summary>
	public sealed class GLBoolField : GLField<bool>
	{
		private readonly GLToggle toggle;

		public GLBoolField(GLHBoxContainer row, GLToggle toggle) : base(row)
		{
			this.toggle = toggle;
			toggle.ValueChanged += (s, e) => EmitChanged();
		}

		public override GLControl Control =>toggle;

		public override bool Value
		{
			get { return toggle.Checked; }
			set { toggle.Checked = value; }
		}
	}

	/// <summary>An integer field backed by <see cref="GLNumericUpDown"/>.</summary>
	public sealed class GLIntField : GLField<int>
	{
		private readonly GLNumericUpDown number;

		public GLIntField(GLHBoxContainer row, GLNumericUpDown number) : base(row)
		{
			this.number = number;
			number.ValueChanged += (s, e) => EmitChanged();
		}

		public override GLControl Control =>number;

		public override int Value
		{
			get { return (int)Math.Round(number.Value); }
			set { number.Value = value; }
		}
	}

	/// <summary>A floating point field backed by <see cref="GLNumericUpDown"/>.</summary>
	public sealed class GLFloatField : GLField<float>
	{
		private readonly GLNumericUpDown number;

		public GLFloatField(GLHBoxContainer row, GLNumericUpDown number) : base(row)
		{
			this.number = number;
			number.ValueChanged += (s, e) => EmitChanged();
		}

		public override GLControl Control =>number;

		public override float Value
		{
			get { return number.Value; }
			set { number.Value = value; }
		}
	}

	/// <summary>A dropdown bound to typed values.</summary>
	public sealed class GLEnumField<T> : GLField<T>
	{
		private readonly GLBoundDropdown<T> dropdown;

		public GLEnumField(GLHBoxContainer row, GLBoundDropdown<T> dropdown) : base(row)
		{
			this.dropdown = dropdown;
			dropdown.SelectionChanged += (s, e) => EmitChanged();
		}

		public override GLControl Control =>dropdown;

		public override T Value
		{
			get { return dropdown.Value; }
			set { dropdown.Value = value; }
		}
	}

	/// <summary>A slider field with a formatted readout.</summary>
	public sealed class GLSliderField : GLField<double>
	{
		private readonly GLSlider slider;

		public GLSliderField(GLHBoxContainer row, GLSlider slider) : base(row)
		{
			this.slider = slider;
			slider.ValueChanged += (s, e) => EmitChanged();
		}

		public override GLControl Control =>slider;

		public override double Value
		{
			get { return slider.Value; }
			set { slider.Value = value; }
		}
	}
}
