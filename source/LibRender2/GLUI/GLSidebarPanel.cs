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
	/// A reusable dark sidebar composed from a themed panel, a hide-button row
	/// and a <see cref="GLTabBar"/>. The caller supplies bounds.
	/// Pure container composition: this panel is a PanelContainer -> MarginContainer
	/// -> VBox (hide-button row, tab bar). Tuning properties sync the tab bar and
	/// containers they affect; no custom layout code.
	/// </summary>
	public class GLSidebarPanel : GLPanelContainer
	{
		private readonly GLMarginContainer margin;
		private readonly GLVBoxContainer content;
		private readonly GLHBoxContainer topRow;
		private readonly GLTabBar tabBar;
		private readonly GLButton hideButton;

		// CornerRadius is inherited from GLPanelContainer. Padding hides the inherited panel
		// padding (kept at 0): the MarginContainer child owns the content inset, as before.
		private float paddingValue = 12f;
		/// <summary>Content inset on all sides (plus ContentTopOffset on top).</summary>
		public new float Padding
		{
			get => paddingValue;
			set
			{
				paddingValue = value;
				if (margin != null)
				{
					margin.MarginLeft = margin.MarginRight = margin.MarginBottom = value;
					margin.MarginTop = value + contentTopOffset;
				}
				QueueSort();
			}
		}

		private float tabRowTop = 36f;
		/// <summary>Top offset of the tab row below the hide-button row (drives the column spacing).</summary>
		public float TabRowTop
		{
			get => tabRowTop;
			set
			{
				if (tabRowTop == value) return;
				tabRowTop = value;
				content.Spacing = (float)System.Math.Max(0.0, value - 22.0);
				QueueSort();
			}
		}

		private float tabHeight = 24f;
		/// <summary>Height of the tab bar row.</summary>
		public float TabHeight
		{
			get => tabHeight;
			set
			{
				if (tabHeight == value) return;
				tabHeight = value;
				tabBar.Size = new Vector2(tabBar.Size.X, value);
				tabBar.CustomMinimumSize = new Vector2(tabBar.CustomMinimumSize.X, value);
				QueueSort();
			}
		}

		private float arrowWidth = 22f;
		/// <summary>Width of the tab bar paging arrows.</summary>
		public float ArrowWidth
		{
			get => arrowWidth;
			set { if (arrowWidth == value) return; arrowWidth = value; tabBar.ArrowWidth = value; QueueSort(); }
		}

		private float tabStripSpacing = 4f;
		/// <summary>Gap between tabs in the tab bar.</summary>
		public float TabStripSpacing
		{
			get => tabStripSpacing;
			set { if (tabStripSpacing == value) return; tabStripSpacing = value; tabBar.Spacing = value; QueueSort(); }
		}

		private float tabMinWidth = 56f;
		/// <summary>Minimum tab width in the tab bar.</summary>
		public float TabMinWidth
		{
			get => tabMinWidth;
			set { if (tabMinWidth == value) return; tabMinWidth = value; tabBar.TabMinWidth = value; QueueSort(); }
		}

		private float tabPreferredWidth = 84f;
		/// <summary>Preferred tab width in the tab bar.</summary>
		public float TabPreferredWidth
		{
			get => tabPreferredWidth;
			set { if (tabPreferredWidth == value) return; tabPreferredWidth = value; tabBar.TabPreferredWidth = value; QueueSort(); }
		}

		private float contentTopOffset;
		/// <summary>Extra top margin for the content rows, e.g. to clear a host back row.</summary>
		public float ContentTopOffset
		{
			get => contentTopOffset;
			set
			{
				if (contentTopOffset == value) return;
				contentTopOffset = value;
				margin.MarginTop = Padding + value;
				QueueSort();
			}
		}

		private bool showTabBar = true;
		/// <summary>Whether the tab bar is shown. A host can use just the hide row and its own content.</summary>
		public bool ShowTabBar
		{
			get => showTabBar;
			set { if (showTabBar == value) return; showTabBar = value; tabBar.IsVisible = value; QueueSort(); }
		}

		private string hideButtonText = "< hide";
		public string HideButtonText
		{
			get => hideButtonText;
			set { hideButtonText = value ?? string.Empty; hideButton.Text = hideButtonText; }
		}

		private float buttonBackgroundAlpha = 0.6f;
		/// <summary>Background alpha of the hide button (and the tab bar buttons, as before).</summary>
		public float ButtonBackgroundAlpha
		{
			get => buttonBackgroundAlpha;
			set
			{
				if (buttonBackgroundAlpha == value) return;
				buttonBackgroundAlpha = value;
				hideButton.BackgroundAlpha = value;
				tabBar.ButtonBackgroundAlpha = value;
				QueueSort();
			}
		}

		private float tabBackgroundAlpha = 0.55f;
		/// <summary>Background alpha of unselected tabs.</summary>
		public float TabBackgroundAlpha
		{
			get => tabBackgroundAlpha;
			set { if (tabBackgroundAlpha == value) return; tabBackgroundAlpha = value; tabBar.TabBackgroundAlpha = value; QueueSort(); }
		}

		private Color128? panelColor;
		public Color128 PanelColor { get => panelColor ?? StyleColor(GLStyleKey.PanelBackground, () => GLTheme.PanelBackground); set { panelColor = value; BackgroundColor = value; QueueSort(); } }

		public EventHandler HideClicked;
		public EventHandler<int> TabChanged;

		/// <summary>The tab bar instance used by this sidebar, reusable outside it.</summary>
		public GLTabBar TabBar => tabBar;

		/// <summary>Global Y of the tab bar's bottom edge, from the last layout pass. Hosts that
		/// reserve room for (or hit-test) the chrome must use this rather than nominal metric
		/// sums: the composed hide row and tab buttons are taller than their nominal heights
		/// (button intrinsic minimums), so Padding + TabRowTop + TabHeight undershoots.</summary>
		public float TabBarBottomGlobal => (float)(tabBar.GlobalLocation.Y + tabBar.Size.Y);

		public int SelectedTab
		{
			get => tabBar.SelectedTab;
			set => tabBar.SelectedTab = value;
		}

		public GLSidebarPanel(BaseRenderer renderer) : base(renderer)
		{
			CornerRadius = 8f;
			base.Padding = 0f;
			Size = new Vector2(330, 720);

			// Content tree lives in editable XML (GLUI/Scenes/SidebarPanel.xml); this class
			// binds behaviour (HideClicked forwarding, TabChanged) onto the named nodes and
			// reads its initial metrics back from them, so XML values are the defaults
			// until a host applies GLSidebarPanelOptions.
			GLControl premade = GLScene.InstantiatePremade("SidebarPanel", renderer);
			margin = (GLMarginContainer)premade;
			AddChild(margin);

			content = (GLVBoxContainer)margin.GetNode("%Content");
			topRow = (GLHBoxContainer)margin.GetNode("%TopRow");

			hideButton = (GLButton)margin.GetNode("%HideButton");
			hideButton.OnClick += (sender, e) => HideClicked?.Invoke(this, EventArgs.Empty);
			hideButtonText = hideButton.Text ?? hideButtonText;

			tabBar = (GLTabBar)margin.GetNode("%TabBar");
			tabBar.TabChanged += (sender, index) => TabChanged?.Invoke(this, index);

			// Sync backing fields with the XML-authored metrics (the setters only run on change).
			paddingValue = margin.MarginLeft;
			arrowWidth = tabBar.ArrowWidth;
			tabStripSpacing = tabBar.Spacing;
			tabMinWidth = tabBar.TabMinWidth;
			tabPreferredWidth = tabBar.TabPreferredWidth;
			buttonBackgroundAlpha = hideButton.BackgroundAlpha;
			tabBackgroundAlpha = tabBar.TabBackgroundAlpha;
			if (tabBar.CustomMinimumSize.Y > 0f) tabHeight = (float)tabBar.CustomMinimumSize.Y;
			else if (tabBar.Size.Y > 0f) tabHeight = (float)tabBar.Size.Y;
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
			if (options.PanelColor.HasValue) PanelColor = options.PanelColor.Value;
			SetTabs(options.Tabs);
		}

		public void SetTabs(string[] labels) => tabBar.SetTabs(labels);

		/// <summary>Draws only the panel background, without the hide button or tab bar.</summary>
		public void DrawBackground()
		{
			DrawPanelBackground();
		}

		/// <summary>Draws the composed hide row and tab bar without redrawing the panel background,
		/// so a host can place its content between them.</summary>
		public void DrawButtons()
		{
			if (!IsVisible) return;
			PerformLayout();
			// Drawn by the host outside the container loop: push each child's effective draw state so ancestor modulate/transform still apply.
			using (hideButton.PushEffectiveDrawState()) hideButton.Draw();
			using (tabBar.PushEffectiveDrawState()) tabBar.Draw();
		}
	}
}
