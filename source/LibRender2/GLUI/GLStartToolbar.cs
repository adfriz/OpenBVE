using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Composed start-page toolbar prefab: Sort-by dropdown, View dropdown,
	/// library counts label and a Refresh button in one row. The host wires
	/// <see cref="RefreshClicked"/> and polls the dropdowns.
	/// Layout is a plain HBoxContainer composition (Godot prefab style): fixed-size
	/// children, gap spacers and one expanding counts label. No custom layout code.
	/// </summary>
	public class GLStartToolbar : GLHBoxContainer
	{
		public readonly GLLabel SortLabel;
		public readonly GLDropdown SortDropdown;
		public readonly GLLabel ViewLabel;
		public readonly GLDropdown ViewDropdown;
		public readonly GLLabel CountsLabel;
		public readonly GLButton RefreshButton;

		/// <summary>Raised when the Refresh button is clicked.</summary>
		public EventHandler RefreshClicked;

		public GLStartToolbar(BaseRenderer renderer) : base(renderer)
		{
			Spacing = 0f;
			Size = new Vector2(800, 26);

			SortLabel = GLUI.Label(renderer, "Sort by:");
			SortLabel.Size = new Vector2(60, 20);
			SortLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			AddChild(SortLabel);
			AddChild(GLUI.Spacer(renderer, 2f, 20f));

			SortDropdown = GLUI.Dropdown(renderer, new[] {"Title", "File name"}, 0);
			SortDropdown.Size = new Vector2(120, 24);
			AddChild(SortDropdown);
			AddChild(GLUI.Spacer(renderer, 8f, 20f));

			ViewLabel = GLUI.Label(renderer, "View:");
			ViewLabel.Size = new Vector2(44, 20);
			ViewLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			AddChild(ViewLabel);

			ViewDropdown = GLUI.Dropdown(renderer, new[] {"Large thumbnails", "Small thumbnails"}, 0);
			ViewDropdown.Size = new Vector2(170, 24);
			AddChild(ViewDropdown);
			AddChild(GLUI.Spacer(renderer, 10f, 20f));

			CountsLabel = GLUI.Label(renderer, string.Empty);
			CountsLabel.TextColor = GLTheme.DimmedText;
			CountsLabel.Size = new Vector2(200, 20);
			CountsLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			GLUI.ExpandHorizontal(CountsLabel);
			AddChild(CountsLabel);

			RefreshButton = GLUI.Button(renderer, "Refresh", (s, e) => RefreshClicked?.Invoke(this, EventArgs.Empty));
			RefreshButton.Size = new Vector2(90, 26);
			AddChild(RefreshButton);
		}
	}
}
