using System;
using System.Collections.Generic;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A dropdown bound to typed values instead of raw strings. Callers set and read Value,
	/// so option code no longer has to map between a selected index and a parsed string.
	/// </summary>
	public class GLBoundDropdown<T> : GLDropdown
	{
		private readonly IList<T> values;
		private readonly Func<T, string> format;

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
			get
			{
				int index = SelectedIndex;
				return index >= 0 && index < values.Count ? values[index] : default(T);
			}
			set
			{
				int index = IndexOf(value);
				if (index >= 0) SelectedIndex = index;
			}
		}
	}
}
