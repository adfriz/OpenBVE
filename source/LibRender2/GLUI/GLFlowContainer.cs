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

		/// <summary>Sorting container: owns child rects (Godot Container).</summary>
		public override bool IsSortingContainer => true;
		public BoxDirection Direction = BoxDirection.Horizontal;
		public float Spacing = 4f;
		public float Padding = 0f;

		public GLFlowContainer(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
		}

		/// <summary>Godot FlowContainer minimum size: the flow axis fits the largest child (everything wraps), the cross axis fits one line/column of children.</summary>
		public override Vector2 GetMinimumSize()
		{
			bool horizontal = Direction == BoxDirection.Horizontal;
			double main = Padding * 2.0;
			double cross = Padding * 2.0;
			bool any = false;
			for (int i = 0; i < Children.Count; i++)
			{
				GLControl child = Children[i];
				if (child == null || !child.IsVisible) continue;
				Vector2 min = child.GetEffectiveMinimumSize();
				double childMain = horizontal ? min.X : min.Y;
				double childCross = horizontal ? min.Y : min.X;
				if (childMain + Padding * 2.0 > main) main = childMain + Padding * 2.0;
				cross += childCross + (any ? Spacing : 0.0);
				any = true;
			}
			return horizontal ? new Vector2((float)main, (float)cross) : new Vector2((float)cross, (float)main);
		}

		public override void PerformLayout()
		{
			if (IsLayoutSuspended) return;
			BindChildren();
			var visible = new List<GLControl>();
			for (int i = 0; i < Children.Count; i++)
			{
				if (Children[i].IsVisible) visible.Add(Children[i]);
			}
			if (visible.Count == 0) return;

			// Local-space assignment (parent-relative migration): flow coords start at Padding.
			double mainStart = Padding;
			double crossStart = Padding;
			double mainLimit = Size.X - Padding;
			double main = mainStart;
			double cross = crossStart;
			double lineCross = 0.0;

			if (Direction == BoxDirection.Vertical)
			{
				mainStart = Padding;
				crossStart = Padding;
				mainLimit = Size.Y - Padding;
				main = mainStart;
				cross = crossStart;
			}

			for (int i = 0; i < visible.Count; i++)
			{
				GLControl child = visible[i];
				// Godot flow children take their minimum size; an explicitly set larger Size wins (legacy bridge).
				Vector2 effMin = child.GetEffectiveMinimumSize();
				double mainSize = Direction == BoxDirection.Horizontal ? System.Math.Max(child.Size.X, effMin.X) : System.Math.Max(child.Size.Y, effMin.Y);
				double crossSize = Direction == BoxDirection.Horizontal ? System.Math.Max(child.Size.Y, effMin.Y) : System.Math.Max(child.Size.X, effMin.X);
				if (Direction == BoxDirection.Horizontal)
				{
					child.Size = new Vector2((float)mainSize, (float)crossSize);
				}
				else
				{
					child.Size = new Vector2((float)crossSize, (float)mainSize);
				}

				if (main > mainStart && main + mainSize > mainLimit)
				{
					main = mainStart;
					cross += lineCross + Spacing;
					lineCross = 0.0;
				}

				if (Direction == BoxDirection.Horizontal)
				{
					// Godot RTL: rows run right-to-left (first child at the right edge, wrapping lines still stack top-down).
					if (IsLayoutRtl())
					{
						double innerMain = Size.X - Padding * 2.0;
						double mirroredMain = Padding + (innerMain - (main - Padding) - mainSize);
						child.LocalLocation = new Vector2(mirroredMain, cross);
					}
					else
					{
						child.LocalLocation = new Vector2(main, cross);
					}
				}
				else
				{
					// Godot RTL: flow columns run right-to-left (first column at the right edge).
					if (IsLayoutRtl())
					{
						double innerCross = Size.X - Padding * 2.0;
						double mirroredCross = Padding + (innerCross - (cross - Padding) - crossSize);
						child.LocalLocation = new Vector2(mirroredCross, main);
					}
					else
					{
						child.LocalLocation = new Vector2(cross, main);
					}
				}
				main += mainSize + Spacing;
				if (crossSize > lineCross) lineCross = crossSize;
				child.PerformLayout();
			}
			ClearLayoutDirty();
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
