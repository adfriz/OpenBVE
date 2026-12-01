using OpenBveApi.Math;
using OpenBveApi.Colors;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Godot-style panel container: draws a themed background and expands its first visible
	/// child to fill the inside of the panel. Layout is owned by the container, so the child
	/// should not use anchors.
	/// </summary>
	public class GLPanelContainer : GLContainer
	{
		private readonly GLPanel background;

		/// <summary>Corner rounding of the themed background.</summary>
		public float CornerRadius { get => background.CornerRadius; set => background.CornerRadius = value; }
		/// <summary>Border thickness of the themed background.</summary>
		public float BorderThickness { get => background.BorderThickness; set => background.BorderThickness = value; }
		/// <summary>Border colour of the themed background.</summary>
		public Color128 BorderColor { get => background.BorderColor; set => background.BorderColor = value; }
		/// <summary>Inner margin around the child.</summary>
		public float Padding = 8f;

		public GLPanelContainer(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			background = new GLPanel(renderer) { CornerRadius = 6f };
			background.SetAnchors(0f, 0f, 1f, 1f);
			Children.Add(background);
		}

		public override void PerformLayout()
		{
			background.ApplyAnchors(Location, Size);

			GLControl content = null;
			for (int i = 0; i < Children.Count; i++)
			{
				if (Children[i] == background || !Children[i].IsVisible) continue;
				content = Children[i];
				break;
			}
			if (content != null)
			{
				double x = Location.X + Padding;
				double y = Location.Y + Padding;
				content.Location = new Vector2(x, y);
				content.Size = new Vector2(System.Math.Max(0.0, Size.X - Padding * 2f), System.Math.Max(0.0, Size.Y - Padding * 2f));
				content.PerformLayout();
			}
		}
	}
}
