using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>How an aspect-ratio container fits its child into the available area.</summary>
	public enum GLAspectMode
	{
		/// <summary>Scale to fit inside the area, preserving the child's ratio.</summary>
		Fill,
		/// <summary>Use the full width and derive the height from the ratio.</summary>
		WidthControlsHeight,
		/// <summary>Use the full height and derive the width from the ratio.</summary>
		HeightControlsWidth,
		/// <summary>Scale to cover the area, preserving the ratio and cropping the overflow.</summary>
		Cover
	}

	/// <summary>
	/// Keeps its first visible child at a fixed aspect ratio while the container resizes,
	/// similar to Godot's AspectRatioContainer.
	/// </summary>
	public class GLAspectRatioContainer : GLContainer
	{

		/// <summary>Sorting container: owns child rects (Godot Container).</summary>
		public override bool IsSortingContainer => true;
		public GLAspectMode Mode = GLAspectMode.Fill;
		public float Padding = 0f;
		/// <summary>Explicit width/height ratio (Godot AspectRatioContainer.ratio). Zero or negative means "derive from the child's minimum size".</summary>
		public float Ratio = 0f;

		public GLAspectRatioContainer(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			ClipChildren = true;
		}

		/// <summary>Godot AspectRatioContainer minimum size: the child minimum plus padding.
		/// Uses the child's BOUND minimum, not its effective minimum: the effective
		/// minimum falls back to the child's current Size when no bound minimum is
		/// defined, which made this slot's minimum track the last fitted image size —
		/// selecting a route with a different preview image then resized the whole
		/// list/details split in the browser section.</summary>
		public override Vector2 GetMinimumSize()
		{
			for (int i = 0; i < Children.Count; i++)
			{
				GLControl child = Children[i];
				if (child != null && child.IsVisible)
				{
					Vector2 min = child.GetBoundMinimumSize();
					return new Vector2((float)(min.X + Padding * 2.0), (float)(min.Y + Padding * 2.0));
				}
			}
			return new Vector2(Padding * 2f, Padding * 2f);
		}

		public override void PerformLayout()
		{
			if (IsLayoutSuspended) return;
			BindChildren();
			GLControl child = null;
			for (int i = 0; i < Children.Count; i++)
			{
				if (Children[i].IsVisible)
				{
					child = Children[i];
					break;
				}
			}
			if (child == null) return;

			double availW = System.Math.Max(0.0, Size.X - Padding * 2f);
			double availH = System.Math.Max(0.0, Size.Y - Padding * 2f);
			Vector2 effMin = child.GetEffectiveMinimumSize();
			double ratio = Ratio > 0f ? Ratio : (effMin.Y > 0.0 ? effMin.X / effMin.Y : 1.0);
			if (ratio <= 0.0) ratio = 1.0;

			double width;
			double height;
			switch (Mode)
			{
				case GLAspectMode.WidthControlsHeight:
					width = availW;
					height = ratio > 0.0 ? width / ratio : availH;
					break;
				case GLAspectMode.HeightControlsWidth:
					height = availH;
					width = height * ratio;
					break;
				case GLAspectMode.Cover:
					if (availW / System.Math.Max(1.0, availH) > ratio)
					{
						width = availW;
						height = width / ratio;
					}
					else
					{
						height = availH;
						width = height * ratio;
					}
					break;
				default:
					if (availW / System.Math.Max(1.0, availH) > ratio)
					{
						height = availH;
						width = height * ratio;
					}
					else
					{
						width = availW;
						height = width / ratio;
					}
					break;
			}

			child.Size = new Vector2(System.Math.Max(0.0, width), System.Math.Max(0.0, height));
			// Local-space assignment (parent-relative migration).
			child.LocalLocation = new Vector2(
				Padding + (availW - child.Size.X) / 2.0,
				Padding + (availH - child.Size.Y) / 2.0);
			child.PerformLayout();
			ClearLayoutDirty();
		}
	}
}
