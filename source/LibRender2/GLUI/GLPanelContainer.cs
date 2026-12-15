using System;
using OpenBveApi.Math;
using OpenBveApi.Colors;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Godot-style panel container: draws a themed background (its StyleBox) and expands its
	/// first visible child to fill the inside of the panel, respecting the child's size flags.
	/// Layout is owned by the container, so the child should not use anchors.
	/// </summary>
	public class GLPanelContainer : GLContainer
	{

		/// <summary>Sorting container: owns child rects (Godot Container).</summary>
		public override bool IsSortingContainer => true;
		private readonly GLPanel background;

		private float? cornerRadiusOverride;

		/// <summary>Corner rounding of the themed background: explicit value if set, else the theme "corner_radius" constant (resolved through this container's theme chain — the background panel itself is not parented), else palette PanelRadius.</summary>
		public float CornerRadius
		{
			get => cornerRadiusOverride ?? GetThemeCornerRadius();
			set { cornerRadiusOverride = value; background.CornerRadius = value; }
		}
		/// <summary>Border thickness of the themed background.</summary>
		public float BorderThickness { get => background.BorderThickness; set => background.BorderThickness = value; }
		/// <summary>Border colour of the themed background.</summary>
		public Color128 BorderColor { get => background.BorderColor; set => background.BorderColor = value; }
		/// <summary>Background colour of the panel (StyleBox fill); follows the theme unless set explicitly.</summary>
		public new Color128 BackgroundColor { get => background.BackgroundColor; set => background.BackgroundColor = value; }
		/// <summary>Makes the panel background follow a theme colour (resolved through the inner background panel, so palette switches apply immediately).</summary>
		public void SetPanelThemeBackground(Func<Color128> selector) => background.SetThemeBackground(selector);
		/// <summary>Whether the themed background draws a soft drop shadow.</summary>
		public bool DropShadow { get => background.DropShadow; set => background.DropShadow = value; }
		/// <summary>Inner margin (StyleBox content margin) around the child.</summary>
		public float Padding = 8f;

		public GLPanelContainer(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			background = new GLPanel(renderer);
		}

		/// <summary>The content child: the first visible child.</summary>
		public GLControl ContentChild
		{
			get
			{
				for (int i = 0; i < Children.Count; i++)
				{
					if (Children[i] != null && Children[i].IsVisible) return Children[i];
				}
				return null;
			}
		}

		/// <summary>Godot PanelContainer minimum size: content minimum plus the background margins.</summary>
		public override Vector2 GetMinimumSize()
		{
			GLControl content = ContentChild;
			if (content == null) return new Vector2(Padding * 2f, Padding * 2f);
			// Bound (combined) minimum, not effective: the effective fallback-to-Size would turn the content's allocated size into this panel's minimum, so a parent box could never shrink the panel again after a window restore.
			Vector2 min = content.GetBoundMinimumSize();
			return new Vector2((float)(min.X + Padding * 2.0), (float)(min.Y + Padding * 2.0));
		}

		public override void PerformLayout()
		{
			if (IsLayoutSuspended) return;
			BindChildren();
			background.Location = GlobalLocation;
			background.Size = Size;
			// The background panel is not in the parent chain, so push the container-resolved radius into it.
			background.CornerRadius = CornerRadius;

			GLControl content = ContentChild;
			if (content != null)
			{
				double innerW = System.Math.Max(0.0, Size.X - Padding * 2f);
				double innerH = System.Math.Max(0.0, Size.Y - Padding * 2f);
				Vector2 min = content.GetEffectiveMinimumSize();
				double childW = innerW, childH = innerH;
				// Local-space assignment (parent-relative migration).
				double x = Padding, y = Padding;
				// Fill covers the inset rect; a shrink-flagged child keeps its minimum size,
				// aligned within the rect. (The default flags are Fill, as in Godot.)
				if ((content.SizeFlagsHorizontal & GLSizeFlags.Fill) == 0)
				{
					childW = System.Math.Max(min.X, 0.0);
					if ((content.SizeFlagsHorizontal & GLSizeFlags.ShrinkCenter) != 0) x += (innerW - childW) * 0.5;
					else if ((content.SizeFlagsHorizontal & GLSizeFlags.ShrinkEnd) != 0) x += innerW - childW;
				}
				if ((content.SizeFlagsVertical & GLSizeFlags.Fill) == 0)
				{
					childH = System.Math.Max(min.Y, 0.0);
					if ((content.SizeFlagsVertical & GLSizeFlags.ShrinkCenter) != 0) y += (innerH - childH) * 0.5;
					else if ((content.SizeFlagsVertical & GLSizeFlags.ShrinkEnd) != 0) y += innerH - childH;
				}
				content.LocalLocation = new Vector2(x, y);
				content.Size = new Vector2(childW, childH);
				content.PerformLayout();
			}
			ClearLayoutDirty();
		}

		/// <summary>Draws only the panel background (after a layout pass), without the content - for hosts that draw their own content over the panel.</summary>
		public void DrawPanelBackground()
		{
			if (!IsVisible) return;
			PerformLayout();
			background.DrawBackground();
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			// The themed background is deliberately unparented, so it does not inherit a host's
			// draw-time offsets (canvas pan). Re-sync it to this container's current global rect
			// right before painting; the no-layout setter keeps this from dirtying the tree.
			background.SetLocationNoLayout(GlobalLocation);
			background.DrawBackground();
			base.Draw();
		}
	}
}
