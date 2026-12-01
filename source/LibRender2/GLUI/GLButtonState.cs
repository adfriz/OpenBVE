namespace LibRender2.Primitives
{
	/// <summary>Visual states of a GL button, following Godot's button draw modes.</summary>
	public enum GLButtonState
	{
		Normal,
		Hover,
		Pressed,
		HoverPressed,
		/// <summary>Toggle button in its on position.</summary>
		Checked,
		Disabled
	}
}
