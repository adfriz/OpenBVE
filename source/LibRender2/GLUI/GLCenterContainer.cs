using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>Godot-style container which centres each child inside its own bounds.</summary>
	public class GLCenterContainer : GLContainer
	{

		/// <summary>Sorting container: owns child rects (Godot Container).</summary>
		public override bool IsSortingContainer => true;
		public GLCenterContainer(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
		}

		/// <summary>Godot CenterContainer minimum size: the largest child minimum.</summary>
		public override Vector2 GetMinimumSize()
		{
			double width = 0.0, height = 0.0;
			for (int i = 0; i < Children.Count; i++)
			{
				GLControl child = Children[i];
				if (child == null || !child.IsVisible) continue;
				Vector2 min = child.GetEffectiveMinimumSize();
				if (min.X > width) width = min.X;
				if (min.Y > height) height = min.Y;
			}
			return new Vector2((float)width, (float)height);
		}

		public override void PerformLayout()
		{
			if (IsLayoutSuspended) return;
			BindChildren();
			for (int i = 0; i < Children.Count; i++)
			{
				GLControl child = Children[i];
				if (child == null || !child.IsVisible) continue;
				// Godot centres each child at its (combined) minimum size; GetEffectiveMinimumSize
				// falls back to the child's own size when it defines no intrinsic minimum.
				// The child rect is clamped by its combined maximum size, like fit_child_in_rect.
				Vector2 min = child.GetEffectiveMinimumSize();
				Vector2 max = child.GetCombinedMaximumSize();
				double childW = max.X >= 0.0 ? System.Math.Min(min.X, max.X) : min.X;
				double childH = max.Y >= 0.0 ? System.Math.Min(min.Y, max.Y) : min.Y;
				child.Size = new Vector2(childW, childH);
				// Local-space assignment (parent-relative migration): centre within (0,0,Size).
				child.LocalLocation = GLTheme.Centered(new Vector2(0f, 0f), Size, (float)child.Size.X, (float)child.Size.Y, new Vector2(0f, 0f));
				child.PerformLayout();
			}
			ClearLayoutDirty();
		}
	}
}
