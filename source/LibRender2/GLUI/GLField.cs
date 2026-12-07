using System;
using System.Collections.Generic;
using OpenBveApi.Math;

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
		public GLIconButton ResetButton { get; private set; }
		private T resetDefault;
		private bool hasResetDefault;

		/// <summary>Adds an icon button which restores this field to a default value.</summary>
		public GLField<T> WithReset(T defaultValue)
		{
			if (ResetButton != null) return this;
			resetDefault = defaultValue;
			hasResetDefault = true;
			var button = new GLIconButton(Control.Renderer, Control.Renderer.PassResetTexture)
			{
				Size = new Vector2(GLTheme.TargetSize, GLTheme.RowHeight),
				IconSize = GLTheme.IconSize,
				DrawHoverBackground = true,
				CornerRadius = 4f
			};
			button.OnClick += (s, e) =>
			{
				Value = defaultValue;
				// The underlying controls use public fields, so programmatic assignment does
				// not raise ValueChanged. Emit once here to push the default back to options.
				EmitChanged();
			};
			// Left gutter: label, reset, control. Keeping the gutter reserved stops the
			// control column from shifting when the icon appears or disappears.
			Row.Children.Insert(1, button);
			button.Parent = Row;
			ResetButton = button;
			Changed.Connect((s, v) => UpdateResetVisibility());
			UpdateResetVisibility();
			return this;
		}

		private void UpdateResetVisibility()
		{
			if (!hasResetDefault || ResetButton == null) return;
			// Keep the button in layout so the control column never shifts. Only the
			// artwork and hit target are hidden when the value is already the default.
			ResetButton.HideIcon = EqualityComparer<T>.Default.Equals(Value, resetDefault);
		}

		/// <summary>Re-evaluates the reset icon after a value was set without raising a change.</summary>
		public void RefreshReset()
		{
			UpdateResetVisibility();
		}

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

		/// <summary>Replaces the offered values and their labels, e.g. when another control narrows them.</summary>
		public void SetOptions(IEnumerable<T> values, IList<string> labels)
		{
			List<T> items = new List<T>(values);
			Dictionary<T, string> names = new Dictionary<T, string>();
			for (int i = 0; i < items.Count && i < labels.Count; i++)
			{
				names[items[i]] = labels[i];
			}
			dropdown.SetValues(items, v => names.TryGetValue(v, out string text) ? text : v.ToString());
		}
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
