using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>Style options for <see cref="GLSidebarPanel"/>. Pass to GLUi.SidebarPanel.</summary>
	public sealed class GLSidebarPanelOptions
	{
		public float CornerRadius = 8f;
		public float Padding = 12f;
		public float TabRowTop = 36f;
		public float TabHeight = 24f;
		public float ArrowWidth = 22f;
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
	/// A reusable dark sidebar composed from a themed <see cref="GLPanel"/>, an anchored
	/// container for the tab strip, and <see cref="GLButton"/> children. The caller supplies
	/// bounds; children are laid out inside the panel automatically.
	/// </summary>
	public class GLSidebarPanel : GLContainer
	{
		private readonly GLPanel backgroundPanel;
		private readonly GLHBoxContainer tabStrip;
		private GLButton hideButton;
		private GLButton previousButton;
		private GLButton nextButton;
		private GLButton[] tabButtons = new GLButton[0];
		private string[] tabLabels = new string[0];

		public float CornerRadius = 8f;
		public float Padding = 12f;
		public float TabRowTop = 36f;
		public float TabHeight = 24f;
		public float ArrowWidth = 22f;
		public string HideButtonText = "< hide";
		public float ButtonBackgroundAlpha = 0.6f;
		public float TabBackgroundAlpha = 0.55f;

		private Color128? panelColor;
		public Color128 PanelColor { get => panelColor ?? GLTheme.PanelBackground; set => panelColor = value; }

		public EventHandler HideClicked;
		public EventHandler<int> TabChanged;

		private int selectedTab;
		public int SelectedTab
		{
			get => selectedTab;
			set
			{
				if (value < 0 || value >= tabButtons.Length) return;
				if (selectedTab == value) return;
				if (selectedTab >= 0 && selectedTab < tabButtons.Length) tabButtons[selectedTab].Checked = false;
				selectedTab = value;
				tabButtons[selectedTab].Checked = true;
				TabChanged?.Invoke(this, selectedTab);
			}
		}

		public GLSidebarPanel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(330, 720);

			backgroundPanel = new GLPanel(renderer);
			backgroundPanel.SetAnchors(0f, 0f, 1f, 1f);
			Children.Add(backgroundPanel);

			hideButton = new GLButton(renderer) { Text = HideButtonText, CornerRadius = 4f, BackgroundAlpha = ButtonBackgroundAlpha };
			hideButton.OnClick += (sender, e) => HideClicked?.Invoke(this, EventArgs.Empty);
			backgroundPanel.Children.Add(hideButton);

			previousButton = new GLButton(renderer) { Text = "<", CornerRadius = 3f, BackgroundAlpha = ButtonBackgroundAlpha };
			previousButton.OnClick += (sender, e) => SelectedTab = selectedTab - 1;
			backgroundPanel.Children.Add(previousButton);

			nextButton = new GLButton(renderer) { Text = ">", CornerRadius = 3f, BackgroundAlpha = ButtonBackgroundAlpha };
			nextButton.OnClick += (sender, e) => SelectedTab = selectedTab + 1;
			backgroundPanel.Children.Add(nextButton);

			tabStrip = new GLHBoxContainer(renderer) { Spacing = 4f };
			backgroundPanel.Children.Add(tabStrip);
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
			HideButtonText = options.HideButtonText ?? "< hide";
			ButtonBackgroundAlpha = options.ButtonBackgroundAlpha;
			TabBackgroundAlpha = options.TabBackgroundAlpha;
			if (options.PanelColor.HasValue) panelColor = options.PanelColor;
			SetTabs(options.Tabs);
		}

		/// <summary>Rebuilds the tab strip as buttons laid out by the inner HBox container.</summary>
		public void SetTabs(string[] labels)
		{
			for (int i = 0; i < tabButtons.Length; i++) tabStrip.Children.Remove(tabButtons[i]);
			tabLabels = labels ?? new string[0];
			tabButtons = new GLButton[tabLabels.Length];
			for (int i = 0; i < tabLabels.Length; i++)
			{
				GLButton tab = new GLButton(Renderer)
				{
					Text = tabLabels[i] ?? string.Empty,
					ToggleMode = true,
					CornerRadius = 3f,
					BackgroundAlpha = TabBackgroundAlpha,
					CheckedColor = GLTheme.ControlHover
				};
				tab.Size = new Vector2(80f, TabHeight);
				int index = i;
				tab.OnClick += (sender, e) => SelectedTab = index;
				tabButtons[i] = tab;
				tabStrip.Children.Add(tab);
			}
			selectedTab = -1;
			if (tabButtons.Length > 0)
			{
				selectedTab = 0;
				tabButtons[0].Checked = true;
			}
		}

		/// <summary>Refreshes the composed children and their anchors.</summary>
		public override void PerformLayout()
		{
			hideButton.Text = HideButtonText;
			backgroundPanel.CornerRadius = CornerRadius;
			if (panelColor.HasValue) backgroundPanel.BackgroundColor = panelColor.Value;

			hideButton.SetAnchors(0f, 0f, 0f, 0f, Padding, Padding, 72f, 22f);
			previousButton.SetAnchors(0f, 0f, 0f, 0f, Padding, TabRowTop, ArrowWidth, TabHeight);
			nextButton.SetAnchors(1f, 0f, 1f, 0f, -Padding - ArrowWidth, TabRowTop, -Padding, TabHeight);
			tabStrip.SetAnchors(0f, 0f, 1f, 0f, Padding + ArrowWidth + 4f, TabRowTop, -Padding - ArrowWidth - 4f, TabHeight);
			tabStrip.ApplyAnchors(Location, Size);
			if (tabButtons.Length > 0)
			{
				float width = (float)System.Math.Max(4.0, (tabStrip.Size.X - tabStrip.Spacing * (tabButtons.Length - 1)) / tabButtons.Length);
				for (int i = 0; i < tabButtons.Length; i++) tabButtons[i].Size = new Vector2(width, TabHeight);
			}
			base.PerformLayout();
		}

		/// <summary>Draws only the panel background, without the hide button or tab strip.</summary>
		public void DrawBackground()
		{
			if (!IsVisible) return;
			PerformLayout();
			backgroundPanel.DrawBackground();
		}
	}
}
