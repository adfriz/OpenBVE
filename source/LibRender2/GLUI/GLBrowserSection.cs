using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A reusable browser section composed from GLUI prefabs: a section header
	/// (or filled header bar with search), a tab strip, a path dropdown and an
	/// icon/card list, with an optional details column on the right.
	/// Pure container composition: this panel is a PanelContainer whose content is
	/// a VBox (header row, tab strip, path row, body HBox). The tab strip is its
	/// own container sort (proportional shrink on overflow, like Godot's TabBar);
	/// everything else is flags, custom minimum sizes and stretch ratios.
	/// </summary>
	public class GLBrowserSection : GLPanelContainer
	{
		/// <summary>Tab strip sort: natural tab widths, scaled down proportionally when they overflow (Godot TabBar behaviour).</summary>
		private sealed class TabStrip : GLHBoxContainer
		{
			public readonly List<GLTabButton> Buttons = new List<GLTabButton>();
			public readonly List<float> NaturalWidths = new List<float>();

			public TabStrip(BaseRenderer renderer) : base(renderer)
			{
				Spacing = 4f;
			}

			public override void PerformLayout()
			{
				if (IsLayoutSuspended) return;
				double total = Spacing * Math.Max(0, Buttons.Count - 1);
				for (int i = 0; i < NaturalWidths.Count; i++) total += NaturalWidths[i];
				double scale = total > Size.X && total > 0.0 ? Size.X / total : 1.0;
				for (int i = 0; i < Buttons.Count; i++)
				{
					Buttons[i].Size = new Vector2((float)(NaturalWidths[i] * scale), Buttons[i].Size.Y);
				}
				base.PerformLayout();
			}
		}

		private readonly GLPanelContainer headerBarPanel;
		private readonly GLSectionHeader header;
		private readonly GLSearchBox searchBox;
		private readonly TabStrip tabRow;
		private int selectedTab = -1;
		private readonly GLDropdown pathDropdown;
		private readonly GLIconListBox list;
		private readonly GLCardListBox cardList;
		private readonly GLPanelContainer details;
		private readonly GLHBoxContainer headerRow;
		private readonly GLSpacer detailsTopSpacer;
		private readonly GLSpacer barSpacer;
		private readonly GLHBoxContainer bodyRow;
		private readonly GLVBoxContainer column;
		private int lastClickIndex = -1;
		private long lastClickTick;

		private float? cornerRadius;
		/// <summary>Section corner rounding from the theme palette unless set explicitly.</summary>
		public new float CornerRadius {
			get => cornerRadius ?? GetThemeCornerRadius();
			set { cornerRadius = value; base.CornerRadius = value; QueueSort(); }
		}
		// Padding is inherited from GLPanelContainer (the panel content inset) - same meaning here.

		private float headerHeight = 20f;
		/// <summary>Height of the header / header bar row.</summary>
		public float HeaderHeight
		{
			get => headerHeight;
			set
			{
				if (headerHeight == value) return;
				headerHeight = value;
				header.CustomMinimumSize = new Vector2(0.0, value);
				headerBarPanel.CustomMinimumSize = new Vector2(0.0, value);
				QueueSort();
			}
		}

		private float tabHeight = 24f;
		/// <summary>Height of the tab strip row.</summary>
		public float TabHeight
		{
			get => tabHeight;
			set
			{
				if (tabHeight == value) return;
				tabHeight = value;
				tabRow.CustomMinimumSize = new Vector2(0.0, value);
				QueueSort();
			}
		}
		public float TabMinWidth = 56f;

		private float pathHeight = 24f;
		/// <summary>Height of the path dropdown row.</summary>
		public float PathHeight
		{
			get => pathHeight;
			set
			{
				if (pathHeight == value) return;
				pathHeight = value;
				pathDropdown.CustomMinimumSize = new Vector2(0.0, value);
				QueueSort();
			}
		}

		private float spacing = 6f;
		/// <summary>Vertical/horizontal gap between section rows.</summary>
		public float Spacing
		{
			get => spacing;
			set
			{
				if (spacing == value) return;
				spacing = value;
				column.Spacing = value;
				bodyRow.Spacing = value;
				headerRow.Spacing = value;
				QueueSort();
			}
		}

		private float listWidthRatio = 0.6f;
		/// <summary>Fraction of the body width taken by the list when details are shown.</summary>
		public float ListWidthRatio
		{
			get => listWidthRatio;
			set
			{
				if (listWidthRatio == value) return;
				listWidthRatio = value;
				ApplyListRatio();
				QueueSort();
			}
		}

		private Color128? panelColor;
		public Color128 PanelColor { get => panelColor ?? StyleColor(GLStyleKey.PanelBackground, () => GLTheme.PanelBackground); set { panelColor = value; BackgroundColor = value; QueueSort(); } }

		private bool showHeaderBar;
		/// <summary>
		/// When true, the header is drawn as a filled bar (scenario-picker style)
		/// instead of a plain section header with a rule. The bar colour comes from
		/// <see cref="GLTheme.SectionBar"/> unless <see cref="HeaderBarColor"/> overrides it.
		/// </summary>
		public bool ShowHeaderBar
		{
			get => showHeaderBar;
			set { if (showHeaderBar == value) return; showHeaderBar = value; SyncHeaderMode(); }
		}

		private Color128? headerBarColor;
		/// <summary>Optional header-bar colour override; null uses the theme's section bar colour.</summary>
		public Color128? HeaderBarColor
		{
			get => headerBarColor;
			set { headerBarColor = value; SyncHeaderMode(); }
		}

		private bool searchVisible;
		/// <summary>Shows the search box at the right end of the header bar. Requires <see cref="ShowHeaderBar"/>.</summary>
		public bool SearchVisible
		{
			get => searchVisible;
			set { if (searchVisible == value) return; searchVisible = value; SyncHeaderMode(); }
		}

		private float searchWidth = 190f;
		/// <summary>Width of the header-bar search box.</summary>
		public float SearchWidth
		{
			get => searchWidth;
			set
			{
				if (searchWidth == value) return;
				searchWidth = value;
				searchBox.CustomMinimumSize = new Vector2(value, Math.Min(24.0, headerHeight - 4.0));
				QueueSort();
			}
		}

		private bool useCardList;
		/// <summary>Uses the card grid (<see cref="CardList"/>) instead of the plain icon list for the body.</summary>
		public bool UseCardList
		{
			get => useCardList;
			set { if (useCardList == value) return; useCardList = value; SyncBodyVisibility(); }
		}

		private bool bodyListVisible = true;
		/// <summary>Whether the body list (icon or card) is shown at all.</summary>
		public bool BodyListVisible
		{
			get => bodyListVisible;
			set { if (bodyListVisible == value) return; bodyListVisible = value; SyncBodyVisibility(); }
		}

		/// <summary>Raised when the selected tab changes, with the new index.</summary>
		public EventHandler<int> TabChanged;
		/// <summary>Raised when the selected list item changes, with the new index.</summary>
		public EventHandler<int> ItemSelected;
		/// <summary>Raised when a list item is double-clicked, with its index.</summary>
		public EventHandler<int> ItemActivated;

		public string HeaderText {
			get => header.Text;
			set => header.Text = value ?? string.Empty;
		}

		private bool hasDetails;
		public bool HasDetails
		{
			get => hasDetails;
			set
			{
				if (hasDetails == value) return;
				hasDetails = value;
				details.IsVisible = value;
				ApplyListRatio();
				SyncHeaderMode();
				QueueSort();
			}
		}

		/// <summary>Container for host-added detail controls (image, description, ...), filled by the panel container.</summary>
		public GLPanelContainer DetailsContainer => details;

		public GLIconListBox List => list;
		public GLCardListBox CardList => cardList;
		public GLSearchBox SearchBox => searchBox;
		public GLDropdown PathDropdown => pathDropdown;

		/// <summary>The list control currently shown in the body (card grid when <see cref="UseCardList"/>).</summary>
		public GLControl ActiveList => UseCardList ? (GLControl)cardList : list;

		public int SelectedTab {
			get => selectedTab;
			set {
				if (value < 0 || value >= tabRow.Buttons.Count) return;
				if (selectedTab == value) return;
				if (selectedTab >= 0 && selectedTab < tabRow.Buttons.Count) tabRow.Buttons[selectedTab].Selected = false;
				selectedTab = value;
				tabRow.Buttons[selectedTab].Selected = true;
				TabChanged?.Invoke(this, selectedTab);
			}
		}

		public int SelectedItemIndex {
			get => UseCardList ? cardList.SelectedIndex : list.SelectedIndex;
			set {
				if (UseCardList) cardList.SelectedIndex = value;
				else list.SelectedIndex = value;
			}
		}

		public bool PathVisible {
			get => pathDropdown.IsVisible;
			set => pathDropdown.IsVisible = value;
		}

		public GLBrowserSection(BaseRenderer renderer) : base(renderer)
		{
			Padding = 8f;
			Size = new Vector2(400, 300);

			column = GLUI.Column(renderer, spacing);
			column.Name = "Column";
			AddChild(column);

			headerRow = GLUI.Row(renderer, spacing);
			headerRow.Name = "HeaderRow";
			headerRow.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(headerRow);

			headerBarPanel = new GLPanelContainer(renderer) { Padding = 0f, CornerRadius = 0f, Name = "HeaderBar" };
			headerBarPanel.CustomMinimumSize = new Vector2(0.0, headerHeight);
			headerBarPanel.SizeFlagsVertical = GLSizeFlags.Fill;
			headerBarPanel.BorderThickness = 0f;
			GLHBoxContainer barRow = GLUI.Row(renderer, spacing);
			barRow.Name = "BarRow";
			headerBarPanel.AddChild(barRow);
			barSpacer = GLUI.Spacer(renderer, 10f, 1f);
			barSpacer.IsVisible = false;
			barRow.AddChild(barSpacer);

			header = GLUI.Section(renderer, string.Empty);
			header.CustomMinimumSize = new Vector2(0.0, headerHeight);
			header.SizeFlagsVertical = GLSizeFlags.Fill;
			GLUI.ExpandHorizontal(header);
			barRow.AddChild(header);

			searchBox = GLUI.SearchBox(renderer, 190f);
			searchBox.CustomMinimumSize = new Vector2(searchWidth, Math.Min(24.0, headerHeight - 4.0));
			searchBox.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			searchBox.IsVisible = false;
			barRow.AddChild(searchBox);
			headerRow.AddChild(headerBarPanel);

			detailsTopSpacer = GLUI.Spacer(renderer, 1f, 1f);
			detailsTopSpacer.IsVisible = false;
			headerRow.AddChild(detailsTopSpacer);

			tabRow = new TabStrip(renderer);
			tabRow.CustomMinimumSize = new Vector2(0.0, tabHeight);
			tabRow.SizeFlagsHorizontal = GLSizeFlags.Fill;
			tabRow.IsVisible = false;
			column.AddChild(tabRow);

			pathDropdown = new GLDropdown(renderer);
			pathDropdown.CustomMinimumSize = new Vector2(0.0, pathHeight);
			pathDropdown.Size = new Vector2(400f, pathHeight);
			pathDropdown.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(pathDropdown);

			bodyRow = GLUI.Row(renderer, spacing);
			bodyRow.Name = "BodyRow";
			bodyRow.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(bodyRow);
			column.AddChild(bodyRow);

			list = GLUI.IconList(renderer, 300, 200);
			list.OnSelectionChanged += (sender, e) => ItemSelected?.Invoke(this, list.SelectedIndex);
			GLUI.ExpandHorizontal(list);
			list.MinSize = new Vector2(0.0, 0.0);
			list.SizeFlagsVertical = GLSizeFlags.Fill;
			bodyRow.AddChild(list);

			cardList = GLUI.CardList(renderer, 300, 200);
			cardList.IsVisible = false;
			cardList.OnSelectionChanged += (sender, e) => ItemSelected?.Invoke(this, cardList.SelectedIndex);
			GLUI.ExpandHorizontal(cardList);
			cardList.MinSize = new Vector2(0.0, 0.0);
			cardList.SizeFlagsVertical = GLSizeFlags.Fill;
			bodyRow.AddChild(cardList);

			details = new GLPanelContainer(renderer) { Padding = 0f, CornerRadius = 0f, Name = "Details" };
			details.BackgroundColor = new Color128(0f, 0f, 0f, 0f);
			details.BorderThickness = 0f;
			details.IsVisible = false;
			GLUI.ExpandHorizontal(details);
			details.SizeFlagsVertical = GLSizeFlags.Fill;
			bodyRow.AddChild(details);

			ApplyListRatio();
			SyncHeaderMode();
			SyncBodyVisibility();
		}

		private void ApplyListRatio()
		{
			float listRatio = Math.Max(0.01f, listWidthRatio) * 100f;
			float detailsRatio = Math.Max(0.01f, 1f - listWidthRatio) * 100f;
			list.StretchRatio = listRatio;
			cardList.StretchRatio = listRatio;
			details.StretchRatio = detailsRatio;
			headerBarPanel.StretchRatio = listRatio;
			detailsTopSpacer.StretchRatio = detailsRatio;
		}

		private void SyncHeaderMode()
		{
			bool barMode = showHeaderBar;
			// The header lives inside the bar panel in both modes: plain mode makes the
			// panel transparent so the section header (with rule) shows through full-width.
			barSpacer.IsVisible = barMode;
			detailsTopSpacer.IsVisible = hasDetails && barMode;
			if (barMode)
			{
				headerBarPanel.BackgroundColor = headerBarColor ?? GLTheme.SectionBar;
				headerBarPanel.BorderThickness = 0f;
				header.TextColor = GLTheme.SectionBarText;
				header.RuleColor = new Color128(0f, 0f, 0f, 0f);
				searchBox.IsVisible = searchVisible;
			}
			else
			{
				headerBarPanel.BackgroundColor = new Color128(0f, 0f, 0f, 0f);
				headerBarPanel.BorderThickness = 0f;
				header.RuleColor = GLTheme.WithAlpha(GLTheme.Icon, 0.25f);
				searchBox.IsVisible = false;
			}
			if (barMode && hasDetails)
			{
				GLUI.ExpandHorizontal(headerBarPanel, Math.Max(0.01f, listWidthRatio) * 100f);
			}
			else
			{
				GLUI.ExpandHorizontal(headerBarPanel, 1f);
			}
			headerBarPanel.CustomMinimumSize = new Vector2(headerBarPanel.CustomMinimumSize.X, headerHeight);
			QueueSort();
		}

		private void SyncBodyVisibility()
		{
			list.IsVisible = bodyListVisible && !useCardList;
			cardList.IsVisible = bodyListVisible && useCardList;
			QueueSort();
		}

		public void SetTabs(string[] labels)
		{
			for (int i = tabRow.Children.Count - 1; i >= 0; i--) tabRow.RemoveChild(tabRow.Children[i]);
			tabRow.Buttons.Clear();
			tabRow.NaturalWidths.Clear();
			labels = labels ?? Array.Empty<string>();
			for (int i = 0; i < labels.Length; i++) {
				int index = i;
				string label = labels[i] ?? string.Empty;
				GLTabButton button = GLUI.TabButton(Renderer, label, (sender, e) => SelectedTab = index);
				float measured = (float)Renderer.Fonts.NormalFont.MeasureString(label).X;
				float width = Math.Max(TabMinWidth, measured + 20f);
				button.Size = new Vector2(width, TabHeight);
				button.CustomMinimumSize = new Vector2(0.0, TabHeight);
				tabRow.NaturalWidths.Add(width);
				tabRow.AddChild(button);
				tabRow.Buttons.Add(button);
			}
			tabRow.IsVisible = tabRow.Buttons.Count > 0;
			selectedTab = -1;
			if (tabRow.Buttons.Count > 0) {
				selectedTab = 0;
				tabRow.Buttons[0].Selected = true;
			}
			QueueSort();
		}

		public void SetPathItems(string[] items, int selectedIndex)
		{
			pathDropdown.Items.Clear();
			if (items != null) {
				pathDropdown.Items.AddRange(items);
			}
			pathDropdown.SelectedIndex = selectedIndex;
		}

		public void SetItems(IList<GLIconListBox.Item> items)
		{
			list.Clear();
			if (items == null) return;
			for (int i = 0; i < items.Count; i++) {
				list.Items.Add(items[i]);
			}
		}

		public void SetCardItems(IList<GLCardListBox.Item> items)
		{
			cardList.Clear();
			if (items == null) return;
			for (int i = 0; i < items.Count; i++) {
				cardList.Items.Add(items[i]);
			}
		}

		public override void MouseDown(int x, int y)
		{
			base.MouseDown(x, y);
			// Double-click detection for list activation
			GLControl active = ActiveList;
			int activeIndex = UseCardList ? cardList.SelectedIndex : list.SelectedIndex;
			if (active.IsVisible && active.HitTest(x, y) && activeIndex >= 0) {
				long now = Environment.TickCount;
				if (activeIndex == lastClickIndex && now - lastClickTick < 500) {
					ItemActivated?.Invoke(this, activeIndex);
				}
				lastClickIndex = activeIndex;
				lastClickTick = now;
			}
		}
	}
}
