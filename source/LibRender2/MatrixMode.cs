namespace LibRender2
{
	/// <summary>Which matrix stack <see cref="BaseRenderer.PushMatrix"/> / <see cref="BaseRenderer.PopMatrix"/> operate on.
	/// Formerly OpenTK's MatrixMode; the renderer keeps its own matrix stacks (no GL fixed-function state).</summary>
	public enum MatrixMode
	{
		/// <summary>The model-view matrix stack (also used for the texture-scroll stack).</summary>
		Modelview,
		/// <summary>The projection matrix stack.</summary>
		Projection
	}
}
