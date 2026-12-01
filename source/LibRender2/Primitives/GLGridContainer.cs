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

		public override void PerformLayout()
		{
			int columns = System.Math.Max(1, Columns);
			float cellWidth = (float)(Size.X - HorizontalSpacing * (columns - 1)) / columns;
			if (cellWidth < 0f) cellWidth = 0f;
			double y = 0.0;
			int column = 0;
			double rowHeight = 0.0;
			for (int i = 0; i < Children.Count; i++)
			{
				if (!Children[i].IsVisible) continue;
				if (column == columns)
				{
					column = 0;
					y += rowHeight + VerticalSpacing;
					rowHeight = 0.0;
				}
				if (StretchCellWidth) Children[i].Size = new Vector2(cellWidth, Children[i].Size.Y);
				Children[i].Location = new Vector2(Location.X + column * (cellWidth + HorizontalSpacing), Location.Y + y);
				if (Children[i].Size.Y > rowHeight) rowHeight = Children[i].Size.Y;
				Children[i].PerformLayout();
				column++;
			}
		}
	}
}
