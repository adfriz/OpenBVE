namespace LibRender2.Primitives
{
	/// <summary>An invisible fixed-size spacer for box container layouts.</summary>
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
