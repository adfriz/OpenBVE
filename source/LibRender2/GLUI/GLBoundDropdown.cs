using System;
using System.Collections.Generic;

namespace LibRender2.Primitives
{
	/// <summary>A dropdown bound to typed values instead of index/string parsing.</summary>
	public class GLBoundDropdown<T> : GLDropdown
	{
		private IList<T> values;
		private Func<T, string> format;

		public GLBoundDropdown(BaseRenderer renderer, IEnumerable<T> values, Func<T, string> format = null) : base(renderer)
		{
			if (values == null) throw new ArgumentNullException(nameof(values));
			this.values = values as IList<T> ?? new List<T>(values);
			this.format = format ?? (v => v == null ? string.Empty : v.ToString());
			foreach (T value in this.values)
			{
				Items.Add(this.format(value));
			}
		}

		/// <summary>
		/// Replaces the offered values, keeping the selection when the current value survives.
		/// Needed when one control decides which values another may take: the look list depends
		/// on the operator, so it cannot be fixed at construction.
		/// </summary>
		public void SetValues(IEnumerable<T> newValues, Func<T, string> newFormat = null)
		{
			if (newValues == null) throw new ArgumentNullException(nameof(newValues));
			T previous = Value;
			values = new List<T>(newValues);
			if (newFormat != null) format = newFormat;
			Items.Clear();
			foreach (T value in values)
			{
				Items.Add(format(value));
			}
			int index = IndexOf(previous);
			// Assigning the field directly: SelectionChanged must not fire here, or the
			// handler that caused the rebuild would run again.
			SelectedIndex = index >= 0 ? index : 0;
		}

		/// <summary>Index of a value in the bound list, or -1 when it is not offered.</summary>
		public int IndexOf(T value)
		{
			for (int i = 0; i < values.Count; i++)
			{
				if (EqualityComparer<T>.Default.Equals(values[i], value)) return i;
			}
			return -1;
		}

		/// <summary>Gets or sets the selected value. Unknown values leave the selection unchanged.</summary>
		public T Value
		{
			get => SelectedIndex >= 0 && SelectedIndex < values.Count ? values[SelectedIndex] : default(T);
			set
			{
				int index = IndexOf(value);
				if (index >= 0) SelectedIndex = index;
			}
		}
	}
}
