namespace LibRender2.Primitives
{
	/// <summary>An invisible fixed-size spacer for box container layouts.</summary>
	public class GLSpacer : GLControl
	{
		public GLSpacer(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
		}

		/// <summary>A spacer's minimum size is its configured size (Godot uses an empty Control with custom_minimum_size for this).</summary>
		public override OpenBveApi.Math.Vector2 GetMinimumSize()
		{
			return new OpenBveApi.Math.Vector2((float)Size.X, (float)Size.Y);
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
