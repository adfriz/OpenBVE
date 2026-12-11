using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A reusable vertical navigation sidebar composed from GLUI prefabs: a themed
	/// panel background, a logo, toggle navigation buttons, an expanding spacer,
	/// a version label, link buttons and a close button at the bottom.
	/// The caller supplies bounds and item/link labels; selection is reported via
	/// <see cref="ItemClicked"/> and can be driven externally via <see cref="SelectedIndex"/>.
	/// </summary>
	public class GLNavigationSidebar : GLContainer
	{
		private readonly GLPanel backgroundPanel;
		private readonly GLMarginContainer margin;
		private readonly GLVBoxContainer content;
		private readonly GLCenterContainer logoCenter;
		private readonly GLTextureRect logoRect;
		private readonly GLSpacer spacer;
		private readonly GLLabel versionLabel;
		private readonly GLButton closeButton;
		private readonly List<GLButton> navButtons = new List<GLButton>();
		private readonly List<GLLinkButton> links = new List<GLLinkButton>();
		private int selectedIndex = -1;

		public float CornerRadius = 0f;
		public float Padding = 8f;
		public float ItemHeight = 26f;
		public float ItemSpacing = 6f;
		public float LogoSize = 116f;
		public float CloseHeight = 26f;

		private Color128? panelColor;
		public Color128 PanelColor { get => panelColor ?? GLTheme.PanelBackground; set => panelColor = value; }

		/// <summary>Raised when a navigation item is clicked, with its index.</summary>
		public EventHandler<int> ItemClicked;
		/// <summary>Raised when a link is clicked, with its index.</summary>
		public EventHandler<int> LinkClicked;
		/// <summary>Raised when the close button is clicked.</summary>
		public EventHandler CloseClicked;

		/// <summary>The texture drawn in the logo area, if any.</summary>
		public Texture LogoTexture {
			get => logoRect.Texture;
			set => logoRect.Texture = value;
		}

		/// <summary>Text of the version label above the links.</summary>
		public string VersionText {
			get => versionLabel.Text;
			set => versionLabel.Text = value ?? string.Empty;
		}

		/// <summary>Text of the close button at the bottom.</summary>
		public string CloseText {
			get => closeButton.Text;
			set => closeButton.Text = value ?? string.Empty;
		}

		private bool[] itemEnabled;

		/// <summary>Per-item enabled state (null = all enabled). Disabled items are dimmed and unclickable.</summary>
		public bool[] ItemEnabled {
			get => itemEnabled;
			set {
				itemEnabled = value;
				ApplyItemEnabled();
			}
		}

		private void ApplyItemEnabled()
		{
			for (int i = 0; i < navButtons.Count; i++) {
				navButtons[i].Enabled = itemEnabled == null || i >= itemEnabled.Length || itemEnabled[i];
			}
		}

		/// <summary>The currently selected navigation item, or -1 for none.</summary>
		public int SelectedIndex {
			get => selectedIndex;
			set {
				selectedIndex = value;
				for (int i = 0; i < navButtons.Count; i++) {
					navButtons[i].Checked = i == value;
				}
			}
		}

		public GLNavigationSidebar(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(160, 661);

			backgroundPanel = GLUI.Anchor(GLUI.Panel(renderer, 160f, 661f), 0f, 0f, 1f, 1f);
			Children.Add(backgroundPanel);

			margin = GLUI.Anchor(new GLMarginContainer(renderer), 0f, 0f, 1f, 1f, Padding, Padding, -Padding, -Padding);
			backgroundPanel.Children.Add(margin);

			content = GLUI.Column(renderer, ItemSpacing);
			margin.Children.Add(content);

			logoCenter = GLUI.Center(renderer, 144f, LogoSize);
			logoRect = new GLTextureRect(renderer);
			logoCenter.Children.Add(logoRect);
			content.Children.Add(logoCenter);

			spacer = GLUI.Spacer(renderer, 144f, 10f);
			GLUI.ExpandVertical(spacer);

			versionLabel = GLUI.Label(renderer, string.Empty);
			versionLabel.Font = renderer.Fonts.SmallFont;
			versionLabel.TextColor = GLTheme.DimmedText;
			versionLabel.Size = new Vector2(144, 16);

			closeButton = GLUI.Button(renderer, "Close", (sender, e) => CloseClicked?.Invoke(this, EventArgs.Empty));
			closeButton.TruncateText = true;
			closeButton.Font = renderer.Fonts.SmallFont;

			ReorderContent();
		}

		/// <summary>Rebuilds the navigation items. Keeps the current selection where possible.</summary>
		public void SetItems(string[] labels)
		{
			labels = labels ?? Array.Empty<string>();
			for (int i = navButtons.Count - 1; i >= 0; i--) {
				content.Children.Remove(navButtons[i]);
			}
			navButtons.Clear();
			for (int i = 0; i < labels.Length; i++) {
				int index = i;
				GLButton button = GLUI.Button(Renderer, labels[i] ?? string.Empty, (sender, e) => {
					SelectedIndex = index;
					ItemClicked?.Invoke(this, index);
				}, toggleMode: true);
				button.RadioMode = true;
				button.TruncateText = true;
				button.Font = Renderer.Fonts.SmallFont;
				button.Size = new Vector2(144, ItemHeight);
				navButtons.Add(button);
			}
			ApplyItemEnabled();
			SelectedIndex = selectedIndex;
			ReorderContent();
		}

		/// <summary>Updates navigation item texts in place, for language changes.</summary>
		public void SetItemLabels(string[] labels)
		{
			if (labels == null) return;
			for (int i = 0; i < navButtons.Count && i < labels.Length; i++) {
				navButtons[i].Text = labels[i] ?? string.Empty;
			}
		}

		/// <summary>Rebuilds the link buttons below the version label.</summary>
		public void SetLinks(string[] labels)
		{
			labels = labels ?? Array.Empty<string>();
			for (int i = links.Count - 1; i >= 0; i--) {
				content.Children.Remove(links[i]);
			}
			links.Clear();
			for (int i = 0; i < labels.Length; i++) {
				int index = i;
				GLLinkButton link = new GLLinkButton(Renderer) {Text = labels[i] ?? string.Empty, Size = new Vector2(144, 18), Font = Renderer.Fonts.SmallFont};
				link.OnClick += (sender, e) => LinkClicked?.Invoke(this, index);
				links.Add(link);
			}
			ReorderContent();
		}

		/// <summary>Updates link texts in place, for language changes.</summary>
		public void SetLinkLabels(string[] labels)
		{
			if (labels == null) return;
			for (int i = 0; i < links.Count && i < labels.Length; i++) {
				links[i].Text = labels[i] ?? string.Empty;
			}
		}

		private void ReorderContent()
		{
			content.Children.Clear();
			content.Children.Add(logoCenter);
			for (int i = 0; i < navButtons.Count; i++) {
				content.Children.Add(navButtons[i]);
			}
			content.Children.Add(spacer);
			content.Children.Add(versionLabel);
			for (int i = 0; i < links.Count; i++) {
				content.Children.Add(links[i]);
			}
			content.Children.Add(closeButton);
		}

		/// <summary>Refreshes the composed children and their anchors.</summary>
		public override void PerformLayout()
		{
			backgroundPanel.CornerRadius = CornerRadius;
			if (panelColor.HasValue) backgroundPanel.BackgroundColor = panelColor.Value;

			backgroundPanel.ApplyAnchors(Location, Size);
			margin.SetAnchors(0f, 0f, 1f, 1f, Padding, Padding, -Padding, -Padding);
			content.Spacing = ItemSpacing;

			float contentWidth = (float)Math.Max(0.0, Size.X - Padding * 2.0);
			logoCenter.Size = new Vector2(contentWidth, LogoSize);
			logoRect.Size = new Vector2(LogoSize, LogoSize);
			for (int i = 0; i < navButtons.Count; i++) {
				navButtons[i].Size = new Vector2(contentWidth, ItemHeight);
			}
			versionLabel.Size = new Vector2(contentWidth, 16);
			for (int i = 0; i < links.Count; i++) {
				links[i].Size = new Vector2(contentWidth, 18);
			}
			closeButton.Size = new Vector2(contentWidth, CloseHeight);

			base.PerformLayout();
		}
	}
}
