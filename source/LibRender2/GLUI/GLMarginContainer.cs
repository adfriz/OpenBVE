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

		/// <summary>Godot MarginContainer minimum size: the largest child minimum plus the margins.</summary>
		public override Vector2 GetMinimumSize()
		{
			double width = MarginLeft + MarginRight;
			double height = MarginTop + MarginBottom;
			for (int i = 0; i < Children.Count; i++)
			{
				GLControl child = Children[i];
				if (child == null || !child.IsVisible) continue;
				Vector2 min = child.GetEffectiveMinimumSize();
				if (min.X + MarginLeft + MarginRight > width) width = min.X + MarginLeft + MarginRight;
				if (min.Y + MarginTop + MarginBottom > height) height = min.Y + MarginTop + MarginBottom;
			}
			return new Vector2((float)width, (float)height);
		}

		public override void PerformLayout()
		{
			float width = (float)System.Math.Max(0.0, Size.X - MarginLeft - MarginRight);
			float height = (float)System.Math.Max(0.0, Size.Y - MarginTop - MarginBottom);
			for (int i = 0; i < Children.Count; i++)
			{
				GLControl child = Children[i];
				if (child == null || !child.IsVisible) continue;
				// Godot fits each child into the margin-inset rect. Fill (or no flags, the legacy
				// default) fills it; ShrinkCenter/End keep the minimum size aligned in the rect.
				double childW = width, childH = height;
				double x = Location.X + MarginLeft, y = Location.Y + MarginTop;
				bool fillH = (child.SizeFlagsHorizontal & GLSizeFlags.Fill) != 0 || child.SizeFlagsHorizontal == GLSizeFlags.None;
				bool fillV = (child.SizeFlagsVertical & GLSizeFlags.Fill) != 0 || child.SizeFlagsVertical == GLSizeFlags.None;
				Vector2 min = child.GetEffectiveMinimumSize();
				if (!fillH)
				{
					childW = System.Math.Max(0.0, System.Math.Min(width, min.X));
					if ((child.SizeFlagsHorizontal & GLSizeFlags.ShrinkCenter) != 0) x += (width - childW) * 0.5;
					else if ((child.SizeFlagsHorizontal & GLSizeFlags.ShrinkEnd) != 0) x += width - childW;
				}
				if (!fillV)
				{
					childH = System.Math.Max(0.0, System.Math.Min(height, min.Y));
					if ((child.SizeFlagsVertical & GLSizeFlags.ShrinkCenter) != 0) y += (height - childH) * 0.5;
					else if ((child.SizeFlagsVertical & GLSizeFlags.ShrinkEnd) != 0) y += height - childH;
				}
				child.Location = new Vector2(x, y);
				child.Size = new Vector2(childW, childH);
				child.PerformLayout();
			}
			ClearLayoutDirty();
		}
	}
}
