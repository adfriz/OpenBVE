using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A reusable browser section composed from GLUI prefabs: a section header,
	/// a tab bar, a path dropdown and an icon list, with an optional details
	/// column on the right. Layout is explicit (like <see cref="GLSidebarPanel"/>)
	/// so nested box-container sizing cannot collapse the section.
	/// </summary>
	public class GLBrowserSection : GLContainer
	{
		private readonly GLPanel backgroundPanel;
		private readonly GLPanel headerBarPanel;
		private readonly GLSectionHeader header;
		private readonly GLSearchBox searchBox;
		private readonly GLHBoxContainer tabRow;
		private readonly List<GLTabButton> tabButtons = new List<GLTabButton>();
		private readonly List<float> tabNaturalWidths = new List<float>();
		private int selectedTab = -1;
		private readonly GLDropdown pathDropdown;
		private readonly GLIconListBox list;
		private readonly GLCardListBox cardList;
		private readonly GLPanel details;
		private int lastClickIndex = -1;
		private long lastClickTick;

		private float? cornerRadius;
		/// <summary>Section corner rounding from the theme palette unless set explicitly.</summary>
		public float CornerRadius {
			get => cornerRadius ?? GLTheme.PanelRadius;
			set => cornerRadius = value;
		}
		public float Padding = 8f;
		public float HeaderHeight = 20f;
		public float TabHeight = 24f;
		public float TabMinWidth = 56f;
		public float PathHeight = 24f;
		public float Spacing = 6f;
		/// <summary>Fraction of the body width taken by the list when details are shown.</summary>
		public float ListWidthRatio = 0.6f;

		private Color128? panelColor;
		public Color128 PanelColor { get => panelColor ?? GLTheme.PanelBackground; set => panelColor = value; }

		/// <summary>
		/// When true, the header is drawn as a filled bar (scenario-picker style)
		/// instead of a plain section header with a rule. The bar colour comes from
		/// <see cref="GLTheme.SectionBar"/> unless <see cref="HeaderBarColor"/> overrides it.
		/// </summary>
		public bool ShowHeaderBar { get; set; }
		/// <summary>Optional header-bar colour override; null uses the theme's section bar colour.</summary>
		public Color128? HeaderBarColor { get; set; }
		/// <summary>Shows the search box at the right end of the header bar. Requires <see cref="ShowHeaderBar"/>.</summary>
		public bool SearchVisible { get; set; }
		/// <summary>Width of the header-bar search box.</summary>
		public float SearchWidth = 190f;
		/// <summary>Uses the card grid (<see cref="CardList"/>) instead of the plain icon list for the body.</summary>
		public bool UseCardList { get; set; }
		/// <summary>Whether the body list (icon or card) is shown at all.</summary>
		public bool BodyListVisible = true;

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

		public bool HasDetails { get; set; }

		/// <summary>Container for host-added detail controls (image, description, ...), laid out manually by the host.</summary>
		public GLPanel DetailsContainer => details;

		public GLIconListBox List => list;
		public GLCardListBox CardList => cardList;
		public GLSearchBox SearchBox => searchBox;
		public GLDropdown PathDropdown => pathDropdown;

		/// <summary>The list control currently shown in the body (card grid when <see cref="UseCardList"/>).</summary>
		public GLControl ActiveList => UseCardList ? (GLControl)cardList : list;

		public int SelectedTab {
			get => selectedTab;
			set {
				if (value < 0 || value >= tabButtons.Count) return;
				if (selectedTab == value) return;
				if (selectedTab >= 0 && selectedTab < tabButtons.Count) tabButtons[selectedTab].Selected = false;
				selectedTab = value;
				tabButtons[selectedTab].Selected = true;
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
			IsVisible = true;
			Size = new Vector2(400, 300);

			backgroundPanel = GLUI.Panel(renderer, 400f, 300f);
			Children.Add(backgroundPanel);

			headerBarPanel = GLUI.Panel(renderer, 400f, 24f);
			headerBarPanel.IsVisible = false;
			Children.Add(headerBarPanel);

			header = GLUI.Section(renderer, string.Empty);
			Children.Add(header);

			searchBox = GLUI.SearchBox(renderer, 190f);
			searchBox.IsVisible = false;
			Children.Add(searchBox);

			tabRow = GLUI.Row(renderer, 4f);
			Children.Add(tabRow);

			pathDropdown = new GLDropdown(renderer);
			Children.Add(pathDropdown);

			list = GLUI.IconList(renderer, 300, 200);
			list.OnSelectionChanged += (sender, e) => ItemSelected?.Invoke(this, list.SelectedIndex);
			Children.Add(list);

			cardList = GLUI.CardList(renderer, 300, 200);
			cardList.IsVisible = false;
			cardList.OnSelectionChanged += (sender, e) => ItemSelected?.Invoke(this, cardList.SelectedIndex);
			Children.Add(cardList);

			details = GLUI.Panel(renderer, 200f, 200f);
			details.CornerRadius = 0f;
			details.BackgroundColor = new Color128(0f, 0f, 0f, 0f);
			Children.Add(details);
		}

		public void SetTabs(string[] labels)
		{
			tabRow.Children.Clear();
			tabButtons.Clear();
			tabNaturalWidths.Clear();
			labels = labels ?? Array.Empty<string>();
			for (int i = 0; i < labels.Length; i++) {
				int index = i;
				string label = labels[i] ?? string.Empty;
				GLTabButton button = GLUI.TabButton(Renderer, label, (sender, e) => SelectedTab = index);
				float measured = (float)Renderer.Fonts.NormalFont.MeasureString(label).X;
				float width = Math.Max(TabMinWidth, measured + 20f);
				button.Size = new Vector2(width, TabHeight);
				tabNaturalWidths.Add(width);
				tabRow.Children.Add(button);
				tabButtons.Add(button);
			}
			selectedTab = -1;
			if (tabButtons.Count > 0) {
				selectedTab = 0;
				tabButtons[0].Selected = true;
			}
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

		/// <summary>Refreshes the composed children from this section's own bounds.</summary>
		public override void PerformLayout()
		{
			backgroundPanel.CornerRadius = CornerRadius;
			if (panelColor.HasValue) backgroundPanel.BackgroundColor = panelColor.Value;
			backgroundPanel.Location = Location;
			backgroundPanel.Size = Size;

			float w = (float)Math.Max(0.0, Size.X - Padding * 2.0);
			float x = (float)Location.X + Padding;
			float y = (float)Location.Y + Padding;

			bool barMode = ShowHeaderBar;
			headerBarPanel.IsVisible = barMode;
			searchBox.IsVisible = barMode && SearchVisible;
			if (barMode) {
				// The bar spans the list column only; the details column beside it keeps its own top area.
				float barWidth = HasDetails ? (w - Spacing) * ListWidthRatio : w;
				headerBarPanel.BackgroundColor = HeaderBarColor ?? GLTheme.SectionBar;
				headerBarPanel.Location = new Vector2(x, y);
				headerBarPanel.Size = new Vector2(barWidth, HeaderHeight);
				header.TextColor = GLTheme.SectionBarText;
				header.RuleColor = new Color128(0f, 0f, 0f, 0f);
				float textWidth = barWidth - (searchBox.IsVisible ? SearchWidth + Spacing : 0f) - 20f;
				header.Location = new Vector2(x + 10f, y + (HeaderHeight - GLTheme.RowHeight) * 0.5f);
				header.Size = new Vector2(Math.Max(0f, textWidth), HeaderHeight);
				if (searchBox.IsVisible) {
					searchBox.Size = new Vector2(SearchWidth, Math.Min(24f, HeaderHeight - 4f));
					searchBox.Location = new Vector2(x + barWidth - SearchWidth - 6f, y + (HeaderHeight - searchBox.Size.Y) * 0.5f);
				}
			} else {
				header.Location = new Vector2(x, y);
				header.Size = new Vector2(w, HeaderHeight);
			}
			y += HeaderHeight + Spacing;

			if (tabButtons.Count > 0) {
				tabRow.Location = new Vector2(x, y);
				tabRow.Size = new Vector2(w, TabHeight);
				// Shrink natural tab widths proportionally if they would overflow
				float total = tabRow.Spacing * (tabButtons.Count - 1);
				for (int i = 0; i < tabNaturalWidths.Count; i++) {
					total += tabNaturalWidths[i];
				}
				float scale = total > w && total > 0f ? w / total : 1f;
				for (int i = 0; i < tabButtons.Count; i++) {
					tabButtons[i].Size = new Vector2(tabNaturalWidths[i] * scale, TabHeight);
				}
				tabRow.PerformLayout();
				y += TabHeight + Spacing;
			}

			if (pathDropdown.IsVisible) {
				pathDropdown.Location = new Vector2(x, y);
				pathDropdown.Size = new Vector2(w, PathHeight);
				y += PathHeight + Spacing;
			}

			float bodyHeight = Math.Max(0f, (float)Location.Y + (float)Size.Y - Padding - y);
			list.IsVisible = BodyListVisible && !UseCardList;
			cardList.IsVisible = BodyListVisible && UseCardList;
			GLControl body = ActiveList;
			if (HasDetails) {
				float listWidth = (w - Spacing) * ListWidthRatio;
				body.Location = new Vector2(x, y);
				body.Size = new Vector2(listWidth, bodyHeight);
				details.IsVisible = true;
				details.Location = new Vector2(x + listWidth + Spacing, y);
				details.Size = new Vector2(Math.Max(0f, w - listWidth - Spacing), bodyHeight);
			} else {
				body.Location = new Vector2(x, y);
				body.Size = new Vector2(w, bodyHeight);
				details.IsVisible = false;
			}

			base.PerformLayout();
		}
	}
}
