using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Composed start-page toolbar prefab: Sort-by dropdown, View dropdown,
	/// library counts label and a Refresh button in one row. The host wires
	/// <see cref="RefreshClicked"/> and polls the dropdowns; layout is internal.
	/// </summary>
	public class GLStartToolbar : GLContainer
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
			IsVisible = true;
			Size = new Vector2(800, 26);

			SortLabel = GLUI.Label(renderer, "Sort by:");
			Children.Add(SortLabel);
			SortDropdown = GLUI.Dropdown(renderer, new[] {"Title", "File name"}, 0);
			SortDropdown.Size = new Vector2(120, 24);
			Children.Add(SortDropdown);

			ViewLabel = GLUI.Label(renderer, "View:");
			Children.Add(ViewLabel);
			ViewDropdown = GLUI.Dropdown(renderer, new[] {"Large thumbnails", "Small thumbnails"}, 0);
			ViewDropdown.Size = new Vector2(170, 24);
			Children.Add(ViewDropdown);

			CountsLabel = GLUI.Label(renderer, string.Empty);
			CountsLabel.TextColor = GLTheme.DimmedText;
			Children.Add(CountsLabel);

			RefreshButton = GLUI.Button(renderer, "Refresh", (s, e) => RefreshClicked?.Invoke(this, EventArgs.Empty));
			RefreshButton.Size = new Vector2(90, 26);
			Children.Add(RefreshButton);
		}

		public override void PerformLayout()
		{
			float x = (float)Location.X;
			float y = (float)Location.Y;
			SortLabel.Location = new Vector2(x, y + 3);
			SortLabel.Size = new Vector2(60, 20);
			SortDropdown.Location = new Vector2(x + 62, y);
			SortDropdown.Size = new Vector2(120, 24);
			ViewLabel.Location = new Vector2(x + 190, y + 3);
			ViewLabel.Size = new Vector2(44, 20);
			ViewDropdown.Location = new Vector2(x + 234, y);
			ViewDropdown.Size = new Vector2(170, 24);
			RefreshButton.Location = new Vector2((float)(Location.X + Size.X - 90), y);
			RefreshButton.Size = new Vector2(90, 26);
			CountsLabel.Location = new Vector2(x + 414, y + 3);
			CountsLabel.Size = new Vector2(Math.Max(0f, (float)(Location.X + Size.X - 90 - (x + 414))), 20);
			base.PerformLayout();
		}
	}
}
