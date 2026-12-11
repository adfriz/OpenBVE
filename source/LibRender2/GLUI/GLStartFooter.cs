using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Composed start-page footer prefab: driving-mode label + dropdown on the
	/// left and the Start button at the right end. The host polls
	/// <see cref="ModeDropdown"/> and wires <see cref="StartButton"/>'s click.
	/// Layout is a plain HBoxContainer composition: bottom-aligned label/dropdown,
	/// an expanding spacer, and a full-height Start button. No custom layout code.
	/// </summary>
	public class GLStartFooter : GLHBoxContainer
	{
		public readonly GLLabel ModeLabel;
		public readonly GLDropdown ModeDropdown;
		public readonly GLButton StartButton;

		public GLStartFooter(BaseRenderer renderer) : base(renderer)
		{
			Spacing = 0f;
			Size = new Vector2(800, 34);

			ModeLabel = GLUI.Label(renderer, string.Empty);
			ModeLabel.Size = new Vector2(140, 24);
			ModeLabel.SizeFlagsVertical = GLSizeFlags.ShrinkEnd;
			AddChild(ModeLabel);
			AddChild(GLUI.Spacer(renderer, 8f, 24f));

			ModeDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			ModeDropdown.Size = new Vector2(180, 24);
			ModeDropdown.SizeFlagsVertical = GLSizeFlags.ShrinkEnd;
			AddChild(ModeDropdown);

			GLSpacer spacer = GLUI.Spacer(renderer, 1f, 1f);
			GLUI.ExpandHorizontal(spacer);
			AddChild(spacer);

			StartButton = GLUI.Button(renderer, string.Empty, null);
			StartButton.Size = new Vector2(150, 34);
			StartButton.SizeFlagsVertical = GLSizeFlags.Fill;
			AddChild(StartButton);
		}
	}
}
