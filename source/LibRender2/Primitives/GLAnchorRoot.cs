namespace LibRender2.Primitives
{
	/// <summary>
	/// A full-screen root container. Its bounds follow the renderer viewport, so anchored
	/// children stay pinned to screen corners through window resizes without manual layout.
	/// </summary>
	public class GLAnchorRoot : GLContainer
	{
		public GLAnchorRoot(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
		}

		public override void PerformLayout()
		{
			Location = new OpenBveApi.Math.Vector2(0f, 0f);
			Size = new OpenBveApi.Math.Vector2((float)Renderer.Screen.Width, (float)Renderer.Screen.Height);
			base.PerformLayout();
		}
	}
}
