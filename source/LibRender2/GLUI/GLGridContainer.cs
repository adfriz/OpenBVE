using System.Collections.Generic;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>Godot-style container which arranges visible children in a fixed-column grid.</summary>
	public class GLGridContainer : GLContainer
	{
		public int Columns = 2;
		public float HorizontalSpacing = 4f;
		public float VerticalSpacing = 4f;

		/// <summary>Whether children are stretched to the cell width.</summary>
		public bool StretchCellWidth = true;

		public GLGridContainer(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
		}

		private List<GLControl> VisibleChildren()
		{
			var visible = new List<GLControl>();
			for (int i = 0; i < Children.Count; i++)
			{
				if (Children[i] != null && Children[i].IsVisible) visible.Add(Children[i]);
			}
			return visible;
		}

		/// <summary>Per-column minimum widths and per-row minimum heights from the visible children.</summary>
		private void MeasureCells(List<GLControl> visible, int columns, out double[] columnWidths, out double[] rowHeights)
		{
			int rows = visible.Count == 0 ? 0 : (visible.Count + columns - 1) / columns;
			columnWidths = new double[columns];
			rowHeights = new double[rows];
			for (int i = 0; i < visible.Count; i++)
			{
				Vector2 min = visible[i].GetEffectiveMinimumSize();
				int col = i % columns;
				int row = i / columns;
				if (min.X > columnWidths[col]) columnWidths[col] = min.X;
				if (min.Y > rowHeights[row]) rowHeights[row] = min.Y;
			}
		}

		/// <summary>Godot GridContainer minimum size: column minimums plus spacing, row minimums plus spacing.</summary>
		public override Vector2 GetMinimumSize()
		{
			int columns = System.Math.Max(1, Columns);
			List<GLControl> visible = VisibleChildren();
			if (visible.Count == 0) return new Vector2(0f, 0f);
			double[] columnWidths, rowHeights;
			MeasureCells(visible, columns, out columnWidths, out rowHeights);
			double width = HorizontalSpacing * (columns - 1);
			for (int i = 0; i < columnWidths.Length; i++) width += columnWidths[i];
			double height = rowHeights.Length > 0 ? VerticalSpacing * (rowHeights.Length - 1) : 0.0;
			for (int i = 0; i < rowHeights.Length; i++) height += rowHeights[i];
			return new Vector2((float)width, (float)height);
		}

		public override void PerformLayout()
		{
			int columns = System.Math.Max(1, Columns);
			List<GLControl> visible = VisibleChildren();
			if (visible.Count == 0) { ClearLayoutDirty(); return; }
			double[] columnWidths, rowHeights;
			MeasureCells(visible, columns, out columnWidths, out rowHeights);

			// Spare width goes to columns whose children expand (by stretch ratio); with no
			// expanding column each column takes an equal share, like the legacy equal cells.
			double usedWidth = HorizontalSpacing * (columns - 1);
			for (int i = 0; i < columnWidths.Length; i++) usedWidth += columnWidths[i];
			double extra = System.Math.Max(0.0, Size.X - usedWidth);
			double[] columnWeights = new double[columns];
			double weightTotal = 0.0;
			for (int i = 0; i < visible.Count; i++)
			{
				GLControl child = visible[i];
				if ((child.SizeFlagsHorizontal & GLSizeFlags.Expand) == 0) continue;
				int col = i % columns;
				double weight = System.Math.Max(0.0, child.StretchRatio);
				if (weight > columnWeights[col]) columnWeights[col] = weight;
			}
			for (int i = 0; i < columnWeights.Length; i++) weightTotal += columnWeights[i];
			for (int i = 0; i < columnWidths.Length; i++)
			{
				if (weightTotal > 0.0) columnWidths[i] += extra * columnWeights[i] / weightTotal;
				else if (StretchCellWidth) columnWidths[i] += extra / columns;
			}

			double y = Location.Y;
			for (int row = 0; row < rowHeights.Length; row++)
			{
				double x = Location.X;
				for (int col = 0; col < columns; col++)
				{
					int index = row * columns + col;
					if (index < visible.Count)
					{
						GLControl child = visible[index];
						Vector2 min = child.GetEffectiveMinimumSize();
						double childW, childX = x;
						if (!StretchCellWidth || (child.SizeFlagsHorizontal & GLSizeFlags.Fill) != 0 || child.SizeFlagsHorizontal == GLSizeFlags.None)
						{
							if (StretchCellWidth && ((child.SizeFlagsHorizontal & GLSizeFlags.Fill) != 0 || child.SizeFlagsHorizontal == GLSizeFlags.None))
							{
								childW = columnWidths[col];
							}
							else
							{
								childW = System.Math.Min(columnWidths[col], min.X);
								if ((child.SizeFlagsHorizontal & GLSizeFlags.ShrinkCenter) != 0) childX += (columnWidths[col] - childW) * 0.5;
								else if ((child.SizeFlagsHorizontal & GLSizeFlags.ShrinkEnd) != 0) childX += columnWidths[col] - childW;
							}
						}
						else
						{
							childW = System.Math.Min(columnWidths[col], min.X);
							if ((child.SizeFlagsHorizontal & GLSizeFlags.ShrinkCenter) != 0) childX += (columnWidths[col] - childW) * 0.5;
							else if ((child.SizeFlagsHorizontal & GLSizeFlags.ShrinkEnd) != 0) childX += columnWidths[col] - childW;
						}
						double childH = (child.SizeFlagsVertical & GLSizeFlags.Fill) != 0 || child.SizeFlagsVertical == GLSizeFlags.None
							? rowHeights[row]
							: System.Math.Min(rowHeights[row], min.Y);
						child.Size = new Vector2((float)System.Math.Max(0.0, childW), (float)System.Math.Max(0.0, childH));
						child.Location = new Vector2((float)childX, (float)y);
						child.PerformLayout();
					}
					x += columnWidths[col] + HorizontalSpacing;
				}
				y += rowHeights[row] + VerticalSpacing;
			}
			ClearLayoutDirty();
		}
	}
}
