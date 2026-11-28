using System;

namespace LibRender2.Primitives
{
	/// <summary>A labelled row with a typed value and a change signal.</summary>
	public abstract class GLField<T>
	{
		protected GLField(GLHBoxContainer row)
		{
			Row = row;
		}

		public GLHBoxContainer Row { get; }
		public abstract GLControl Control { get; }
		public GLSignal<T> Changed { get; } = new GLSignal<T>();
		public abstract T Value { get; set; }

		/// <summary>Connects a handler and returns this field for chaining.</summary>
		public GLField<T> OnChanged(Action<object, T> handler)
		{
			Changed.Connect(handler);
			return this;
		}

		protected void EmitChanged()
		{
			Changed.Emit(this, Value);
		}
	}

	public sealed class GLBoolField : GLField<bool>
	{
		private readonly GLToggle toggle;

		public GLBoolField(GLHBoxContainer row, GLToggle toggle) : base(row)
		{
			this.toggle = toggle;
			toggle.ValueChanged += (s, e) => EmitChanged();
		}

		public override GLControl Control => toggle;
		public override bool Value { get => toggle.Checked; set => toggle.Checked = value; }
	}

	public sealed class GLIntField : GLField<int>
	{
		private readonly GLNumericUpDown number;

		public GLIntField(GLHBoxContainer row, GLNumericUpDown number) : base(row)
		{
			this.number = number;
			number.ValueChanged += (s, e) => EmitChanged();
		}

		public override GLControl Control => number;
		public override int Value { get => (int)Math.Round(number.Value); set => number.Value = value; }
	}

	public sealed class GLFloatField : GLField<float>
	{
		private readonly GLNumericUpDown number;

		public GLFloatField(GLHBoxContainer row, GLNumericUpDown number) : base(row)
		{
			this.number = number;
			number.ValueChanged += (s, e) => EmitChanged();
		}

		public override GLControl Control => number;
		public override float Value { get => number.Value; set => number.Value = value; }
	}

	public sealed class GLEnumField<T> : GLField<T>
	{
		private readonly GLBoundDropdown<T> dropdown;

		public GLEnumField(GLHBoxContainer row, GLBoundDropdown<T> dropdown) : base(row)
		{
			this.dropdown = dropdown;
			dropdown.SelectionChanged += (s, e) => EmitChanged();
		}

		public override GLControl Control => dropdown;
		public override T Value { get => dropdown.Value; set => dropdown.Value = value; }
	}

	public sealed class GLScrubField : GLField<float>
	{
		private readonly GLScrubControl scrub;

		public GLScrubField(GLHBoxContainer row, GLScrubControl scrub) : base(row)
		{
			this.scrub = scrub;
			scrub.ValueChanged += (s, e) => EmitChanged();
		}

		public override GLControl Control => scrub;
		public override float Value { get => scrub.Value; set => scrub.Value = value; }
	}

	public sealed class GLSliderField : GLField<double>
	{
		private readonly GLSlider slider;

		public GLSliderField(GLHBoxContainer row, GLSlider slider) : base(row)
		{
			this.slider = slider;
			slider.ValueChanged += (s, e) => EmitChanged();
		}

		public override GLControl Control => slider;
		public override double Value { get => slider.Value; set => slider.Value = value; }
	}
}
