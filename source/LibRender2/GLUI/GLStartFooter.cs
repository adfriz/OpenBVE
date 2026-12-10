using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Composed start-page footer prefab: driving-mode label + dropdown on the
	/// left and the Start button at the right end. The host polls
	/// <see cref="ModeDropdown"/> and wires <see cref="StartButton"/>'s click.
	/// </summary>
	public class GLStartFooter : GLContainer
	{
		public readonly GLLabel ModeLabel;
		public readonly GLDropdown ModeDropdown;
		public readonly GLButton StartButton;

		public GLStartFooter(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(800, 34);

			ModeLabel = GLUI.Label(renderer, string.Empty);
			Children.Add(ModeLabel);
			ModeDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			ModeDropdown.Size = new Vector2(180, 24);
			Children.Add(ModeDropdown);
			StartButton = GLUI.Button(renderer, string.Empty, null);
			StartButton.Size = new Vector2(150, 34);
			Children.Add(StartButton);
		}

		public override void PerformLayout()
		{
			float x = (float)Location.X;
			float y = (float)Location.Y;
			float bottomY = y + (float)Size.Y - 28;
			ModeLabel.Location = new Vector2(x, bottomY + 2);
			ModeLabel.Size = new Vector2(140, 24);
			ModeDropdown.Location = new Vector2(x + 148, bottomY);
			ModeDropdown.Size = new Vector2(180, 24);
			StartButton.Location = new Vector2((float)(Location.X + Size.X - 150), y);
			StartButton.Size = new Vector2(150, 34);
			base.PerformLayout();
		}
	}
}
