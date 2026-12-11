namespace LibRender2.Primitives
{
	/// <summary>
	/// An invisible spacer for box container layouts (Godot's empty Control with
	/// custom_minimum_size). Its minimum comes from CustomMinimumSize only — never
	/// from the current Size, which is the allocated rect: an expanding spacer's
	/// minimum must stay at its configured size across layout passes.
	/// </summary>
	public class GLSpacer : GLControl
	{
		public GLSpacer(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
		}

		public override void Draw()
		{
		}

		public override bool HitTest(int x, int y)
		{
			return false;
		}
	}
}
