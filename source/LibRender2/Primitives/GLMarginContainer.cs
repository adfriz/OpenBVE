using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>Godot-style container which insets its children by per-side margins.</summary>
	public class GLMarginContainer : GLContainer
	{
		public float MarginLeft;
		public float MarginTop;
		public float MarginRight;
		public float MarginBottom;

		public GLMarginContainer(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
		}

		/// <summary>Applies the same margin to all four sides.</summary>
		public void SetMargins(float margin)
		{
			MarginLeft = MarginTop = MarginRight = MarginBottom = margin;
		}

		public override void PerformLayout()
		{
			float width = (float)System.Math.Max(0.0, Size.X - MarginLeft - MarginRight);
			float height = (float)System.Math.Max(0.0, Size.Y - MarginTop - MarginBottom);
			for (int i = 0; i < Children.Count; i++)
			{
				if (!Children[i].IsVisible) continue;
				Children[i].Location = new Vector2(Location.X + MarginLeft, Location.Y + MarginTop);
				Children[i].Size = new Vector2(width, height);
				Children[i].PerformLayout();
			}
		}
	}
}
