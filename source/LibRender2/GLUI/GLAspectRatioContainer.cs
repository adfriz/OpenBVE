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
		public GLAspectMode Mode = GLAspectMode.Fill;
		public float Padding = 0f;

		public GLAspectRatioContainer(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			ClipChildren = true;
		}

		public override void PerformLayout()
		{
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
			double sourceW = child.MinSize.X > 0.0 ? child.MinSize.X : child.Size.X;
			double sourceH = child.MinSize.Y > 0.0 ? child.MinSize.Y : child.Size.Y;
			double ratio = sourceH > 0.0 ? sourceW / sourceH : 1.0;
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
			child.Location = new Vector2(
				Location.X + Padding + (availW - child.Size.X) / 2.0,
				Location.Y + Padding + (availH - child.Size.Y) / 2.0);
			child.PerformLayout();
		}
	}
}
