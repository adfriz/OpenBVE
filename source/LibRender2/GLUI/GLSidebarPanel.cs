using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>Style options for <see cref="GLSidebarPanel"/>. Pass to GLUI.SidebarPanel.</summary>
	public sealed class GLSidebarPanelOptions
	{
		public float CornerRadius = 8f;
		public float Padding = 12f;
		public float TabRowTop = 36f;
		public float TabHeight = 24f;
		public float ArrowWidth = 22f;
		public float TabStripSpacing = 4f;
		public float TabMinWidth = 56f;
		public float TabPreferredWidth = 84f;
		public string HideButtonText = "< hide";
		public float ButtonBackgroundAlpha = 0.6f;
		public float TabBackgroundAlpha = 0.55f;
		public string[] Tabs = { "", "", "" };
		public Color128? PanelColor;

		public static GLSidebarPanelOptions Default => new GLSidebarPanelOptions();

		public static GLSidebarPanelOptions RouteViewer => new GLSidebarPanelOptions
		{
			CornerRadius = 8f,
			Padding = 12f,
			TabRowTop = 36f,
			TabHeight = 24f,
			ArrowWidth = 22f,
			HideButtonText = "< hide",
			Tabs = new[] { "", "", "" }
		};
	}

	/// <summary>
	/// A reusable dark sidebar composed from a themed <see cref="GLPanel"/>, a hide-button row
	/// and a <see cref="GLTabBar"/>. The caller supplies bounds; children are laid out inside
	/// the panel automatically.
	/// </summary>
	public class GLSidebarPanel : GLContainer
	{
		private readonly GLPanel backgroundPanel;
		private readonly GLMarginContainer margin;
		private readonly GLVBoxContainer content;
		private readonly GLHBoxContainer topRow;
		private readonly GLTabBar tabBar;
		private GLButton hideButton;

		public float CornerRadius = 8f;
		public float Padding = 12f;
		public float TabRowTop = 36f;
		public float TabHeight = 24f;
		public float ArrowWidth = 22f;
		public float TabStripSpacing = 4f;
		public float TabMinWidth = 56f;
		public float TabPreferredWidth = 84f;
		/// <summary>Extra top margin for the content rows, e.g. to clear a host back row.</summary>
		public float ContentTopOffset = 0f;
		/// <summary>Whether the tab bar is shown. A host can use just the hide row and its own content.</summary>
		public bool ShowTabBar = true;
		public string HideButtonText = "< hide";
		public float ButtonBackgroundAlpha = 0.6f;
		public float TabBackgroundAlpha = 0.55f;

		private Color128? panelColor;
		public Color128 PanelColor { get => panelColor ?? GLTheme.PanelBackground; set => panelColor = value; }

		public EventHandler HideClicked;
		public EventHandler<int> TabChanged;

		/// <summary>The tab bar instance used by this sidebar, reusable outside it.</summary>
		public GLTabBar TabBar => tabBar;

		public int SelectedTab
		{
			get => tabBar.SelectedTab;
			set => tabBar.SelectedTab = value;
		}

		public GLSidebarPanel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(330, 720);

			backgroundPanel = GLUI.Anchor(GLUI.Panel(renderer, 330f, 720f), 0f, 0f, 1f, 1f);
			Children.Add(backgroundPanel);

			margin = GLUI.Anchor(new GLMarginContainer(renderer), 0f, 0f, 1f, 1f, Padding, Padding, -Padding, -Padding);
			backgroundPanel.Children.Add(margin);

			content = GLUI.Column(renderer, (float)System.Math.Max(0.0, TabRowTop - 22.0));
			margin.Children.Add(content);

			topRow = GLUI.Row(renderer, 3f);
			GLUI.FillVertical(topRow);
			content.Children.Add(topRow);

			hideButton = GLUI.Button(renderer, HideButtonText, (sender, e) => HideClicked?.Invoke(this, EventArgs.Empty));
			hideButton.CornerRadius = 4f;
			hideButton.BackgroundAlpha = ButtonBackgroundAlpha;
			topRow.Children.Add(hideButton);

			tabBar = new GLTabBar(renderer);
			GLUI.FillVertical(tabBar);
			tabBar.Size = new Vector2(0f, TabHeight);
			tabBar.TabChanged += (sender, index) => TabChanged?.Invoke(this, index);
			content.Children.Add(tabBar);
		}

		/// <summary>Applies a complete style in one call.</summary>
		public void Apply(GLSidebarPanelOptions options)
		{
			if (options == null) options = GLSidebarPanelOptions.Default;
			CornerRadius = options.CornerRadius;
			Padding = options.Padding;
			TabRowTop = options.TabRowTop;
			TabHeight = options.TabHeight;
			ArrowWidth = options.ArrowWidth;
			TabStripSpacing = options.TabStripSpacing;
			TabMinWidth = options.TabMinWidth;
			TabPreferredWidth = options.TabPreferredWidth;
			HideButtonText = options.HideButtonText ?? "< hide";
			ButtonBackgroundAlpha = options.ButtonBackgroundAlpha;
			TabBackgroundAlpha = options.TabBackgroundAlpha;
			if (options.PanelColor.HasValue) panelColor = options.PanelColor;
			SetTabs(options.Tabs);
		}

		public void SetTabs(string[] labels) => tabBar.SetTabs(labels);

		/// <summary>Refreshes the composed children and their anchors.</summary>
		public override void PerformLayout()
		{
			hideButton.Text = HideButtonText;
			backgroundPanel.CornerRadius = CornerRadius;
			if (panelColor.HasValue) backgroundPanel.BackgroundColor = panelColor.Value;

			backgroundPanel.ApplyAnchors(Location, Size);
			margin.SetAnchors(0f, 0f, 1f, 1f, Padding, Padding + ContentTopOffset, -Padding, -Padding);
			content.Spacing = (float)System.Math.Max(0.0, TabRowTop - 22.0);
			topRow.Size = new Vector2(topRow.Size.X, 22f);
			tabBar.Size = new Vector2(tabBar.Size.X, TabHeight);

			hideButton.Size = new Vector2(52f, 22f);
			hideButton.BackgroundAlpha = ButtonBackgroundAlpha;

			tabBar.IsVisible = ShowTabBar;
			tabBar.ArrowWidth = ArrowWidth;
			tabBar.Spacing = TabStripSpacing;
			tabBar.TabMinWidth = TabMinWidth;
			tabBar.TabPreferredWidth = TabPreferredWidth;
			tabBar.ButtonBackgroundAlpha = ButtonBackgroundAlpha;
			tabBar.TabBackgroundAlpha = TabBackgroundAlpha;

			base.PerformLayout();
		}

		/// <summary>Draws only the panel background, without the hide button or tab bar.</summary>
		public void DrawBackground()
		{
			if (!IsVisible) return;
			PerformLayout();
			backgroundPanel.DrawBackground();
		}

		/// <summary>Draws the composed hide row and tab bar without redrawing the panel background,
		/// so a host can place its content between them.</summary>
		public void DrawButtons()
		{
			if (!IsVisible) return;
			PerformLayout();
			hideButton.Draw();
			tabBar.Draw();
		}
	}
}
