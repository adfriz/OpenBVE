using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>Godot-style container which centres each child inside its own bounds.</summary>
	public class GLCenterContainer : GLContainer
	{
		public GLCenterContainer(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
		}

		public override void PerformLayout()
		{
			for (int i = 0; i < Children.Count; i++)
			{
				if (!Children[i].IsVisible) continue;
				Children[i].Location = GLTheme.Centered(Location, Size, (float)Children[i].Size.X, (float)Children[i].Size.Y, new Vector2(0f, 0f));
				Children[i].PerformLayout();
			}
		}
	}
}
