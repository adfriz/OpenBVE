using System.Collections.Generic;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Container which lays children out in a row (or column) and wraps to the next line
	/// (or column) when the available space runs out, like Godot's HFlow/VFlowContainer.
	/// Children keep their own size.
	/// </summary>
	public class GLFlowContainer : GLContainer
	{
		public BoxDirection Direction = BoxDirection.Horizontal;
		public float Spacing = 4f;
		public float Padding = 0f;

		public GLFlowContainer(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
		}

		public override void PerformLayout()
		{
			var visible = new List<GLControl>();
			for (int i = 0; i < Children.Count; i++)
			{
				if (Children[i].IsVisible) visible.Add(Children[i]);
			}
			if (visible.Count == 0) return;

			double mainStart = Location.X + Padding;
			double crossStart = Location.Y + Padding;
			double mainLimit = Location.X + Size.X - Padding;
			double main = mainStart;
			double cross = crossStart;
			double lineCross = 0.0;

			if (Direction == BoxDirection.Vertical)
			{
				mainStart = Location.Y + Padding;
				crossStart = Location.X + Padding;
				mainLimit = Location.Y + Size.Y - Padding;
				main = mainStart;
				cross = crossStart;
			}

			for (int i = 0; i < visible.Count; i++)
			{
				GLControl child = visible[i];
				double ownMain = Direction == BoxDirection.Horizontal ? child.Size.X : child.Size.Y;
				double ownCross = Direction == BoxDirection.Horizontal ? child.Size.Y : child.Size.X;
				double baseMain = Direction == BoxDirection.Horizontal ? child.MinSize.X : child.MinSize.Y;
				double baseCross = Direction == BoxDirection.Horizontal ? child.MinSize.Y : child.MinSize.X;
				double mainSize = ownMain > 0.0 ? ownMain : baseMain;
				double crossSize = ownCross > 0.0 ? ownCross : baseCross;

				if (main > mainStart && main + mainSize > mainLimit)
				{
					main = mainStart;
					cross += lineCross + Spacing;
					lineCross = 0.0;
				}

				if (Direction == BoxDirection.Horizontal)
				{
					child.Location = new Vector2(main, cross);
				}
				else
				{
					child.Location = new Vector2(cross, main);
				}
				main += mainSize + Spacing;
				if (crossSize > lineCross) lineCross = crossSize;
				child.PerformLayout();
			}
		}
	}

	/// <summary>Flows children left to right, wrapping to the next row.</summary>
	public class GLHFlowContainer : GLFlowContainer
	{
		public GLHFlowContainer(BaseRenderer renderer) : base(renderer)
		{
			Direction = BoxDirection.Horizontal;
		}
	}

	/// <summary>Flows children top to bottom, wrapping to the next column.</summary>
	public class GLVFlowContainer : GLFlowContainer
	{
		public GLVFlowContainer(BaseRenderer renderer) : base(renderer)
		{
			Direction = BoxDirection.Vertical;
		}
	}
}
