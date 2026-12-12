using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>Godot-style container which insets its children by per-side margins.</summary>
	public class GLMarginContainer : GLContainer
	{

		/// <summary>Sorting container: owns child rects (Godot Container).</summary>
		public override bool IsSortingContainer => true;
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

		// Godot MarginContainer margins come from theme constants (margin_left/top/right/bottom);
		// the fields above are the fallback used when no theme constant resolves.
		private float EffectiveMarginLeft => HasThemeConstant("margin_left") ? GetThemeConstant("margin_left") : MarginLeft;
		private float EffectiveMarginTop => HasThemeConstant("margin_top") ? GetThemeConstant("margin_top") : MarginTop;
		private float EffectiveMarginRight => HasThemeConstant("margin_right") ? GetThemeConstant("margin_right") : MarginRight;
		private float EffectiveMarginBottom => HasThemeConstant("margin_bottom") ? GetThemeConstant("margin_bottom") : MarginBottom;

		/// <summary>Godot MarginContainer minimum size: the largest child minimum plus the margins.</summary>
		public override Vector2 GetMinimumSize()
		{
			float marginLeft = EffectiveMarginLeft, marginRight = EffectiveMarginRight;
			float marginTop = EffectiveMarginTop, marginBottom = EffectiveMarginBottom;
			double width = marginLeft + marginRight;
			double height = marginTop + marginBottom;
			for (int i = 0; i < Children.Count; i++)
			{
				GLControl child = Children[i];
				if (child == null || !child.IsVisible) continue;
				Vector2 min = child.GetEffectiveMinimumSize();
				if (min.X + marginLeft + marginRight > width) width = min.X + marginLeft + marginRight;
				if (min.Y + marginTop + marginBottom > height) height = min.Y + marginTop + marginBottom;
			}
			return new Vector2((float)width, (float)height);
		}

		public override void PerformLayout()
		{
			if (IsLayoutSuspended) return;
			BindChildren();
			float marginLeft = EffectiveMarginLeft, marginRight = EffectiveMarginRight;
			float marginTop = EffectiveMarginTop, marginBottom = EffectiveMarginBottom;
			float width = (float)System.Math.Max(0.0, Size.X - marginLeft - marginRight);
			float height = (float)System.Math.Max(0.0, Size.Y - marginTop - marginBottom);
			for (int i = 0; i < Children.Count; i++)
			{
				GLControl child = Children[i];
				if (child == null || !child.IsVisible) continue;
				// Godot fits each child into the margin-inset rect. Fill fills it;
				// ShrinkCenter/End keep the minimum size aligned in the rect.
				double childW = width, childH = height;
				// Local-space assignment (parent-relative migration).
				double x = marginLeft, y = marginTop;
				bool fillH = (child.SizeFlagsHorizontal & GLSizeFlags.Fill) != 0;
				bool fillV = (child.SizeFlagsVertical & GLSizeFlags.Fill) != 0;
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
				child.LocalLocation = new Vector2(x, y);
				child.Size = new Vector2(childW, childH);
				child.PerformLayout();
			}
			ClearLayoutDirty();
		}
	}
}
