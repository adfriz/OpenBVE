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
	/// Pure container composition: this panel is a PanelContainer whose content is a
	/// VBox (logo center, nav buttons, expanding spacer, version, links, close).
	/// Tuning properties sync the containers/children they affect.
	/// </summary>
	public class GLNavigationSidebar : GLPanelContainer
	{
		private readonly GLVBoxContainer content;
		private readonly GLCenterContainer logoCenter;
		private readonly GLTextureRect logoRect;
		private readonly GLSpacer spacer;
		private readonly GLLabel versionLabel;
		private readonly GLButton closeButton;
		private readonly List<GLButton> navButtons = new List<GLButton>();
		private readonly List<GLLinkButton> links = new List<GLLinkButton>();
		private int selectedIndex = -1;

		// CornerRadius and Padding are inherited from GLPanelContainer (panel background
		// radius and content inset) - same names and meanings as the old fields.

		private float itemHeight = 26f;
		/// <summary>Height of each navigation button row.</summary>
		public float ItemHeight
		{
			get => itemHeight;
			set
			{
				if (itemHeight == value) return;
				itemHeight = value;
				for (int i = 0; i < navButtons.Count; i++) navButtons[i].CustomMinimumSize = new Vector2(0.0, value);
				QueueSort();
			}
		}

		private float itemSpacing = 6f;
		/// <summary>Vertical gap between content rows.</summary>
		public float ItemSpacing
		{
			get => itemSpacing;
			set
			{
				if (itemSpacing == value) return;
				itemSpacing = value;
				content.Spacing = value;
				QueueSort();
			}
		}

		private float logoSize = 116f;
		/// <summary>Size of the square logo area and logo.</summary>
		public float LogoSize
		{
			get => logoSize;
			set
			{
				if (logoSize == value) return;
				logoSize = value;
				logoCenter.CustomMinimumSize = new Vector2(0.0, value);
				logoRect.CustomMinimumSize = new Vector2(value, value);
				QueueSort();
			}
		}

		private float closeHeight = 26f;
		/// <summary>Height of the bottom close button.</summary>
		public float CloseHeight
		{
			get => closeHeight;
			set
			{
				if (closeHeight == value) return;
				closeHeight = value;
				closeButton.CustomMinimumSize = new Vector2(0.0, value);
				QueueSort();
			}
		}

		private Color128? panelColor;
		public Color128 PanelColor { get => panelColor ?? StyleColor(GLStyleKey.PanelBackground, () => GLTheme.PanelBackground); set { panelColor = value; BackgroundColor = value; QueueSort(); } }

		/// <summary>Raised when a navigation item is clicked, with its index.</summary>
		public EventHandler<int> ItemClicked;
		/// <summary>Raised when a link is clicked, with its index.</summary>
		public EventHandler<int> LinkClicked;
		/// <summary>Raised when the close button is clicked.</summary>
		public EventHandler CloseClicked;

		/// <summary>The texture drawn in the logo area, if any.</summary>
		public Texture LogoTexture {
			get => logoRect.Texture;
			set { logoRect.Texture = value; QueueSort(); }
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
			CornerRadius = 0f;
			Padding = 8f;
			Size = new Vector2(160, 661);

			content = GLUI.Column(renderer, itemSpacing);
			content.Name = "Content";
			AddChild(content);

			logoCenter = GLUI.Center(renderer, 144f, logoSize);
			logoCenter.CustomMinimumSize = new Vector2(0.0, logoSize);
			logoCenter.SizeFlagsHorizontal = GLSizeFlags.Fill;
			logoRect = new GLTextureRect(renderer) { ExpandMode = GLTextureExpandMode.IgnoreSize, CustomMinimumSize = new Vector2(logoSize, logoSize) };
			logoCenter.AddChild(logoRect);
			content.AddChild(logoCenter);

			spacer = GLUI.Spacer(renderer, 144f, 10f);
			GLUI.ExpandVertical(spacer);
			content.AddChild(spacer);

			versionLabel = GLUI.Label(renderer, string.Empty);
			versionLabel.Font = renderer.Fonts.SmallFont;
			versionLabel.TextColor = GLTheme.DimmedText;
			versionLabel.CustomMinimumSize = new Vector2(0.0, 16.0);
			versionLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			content.AddChild(versionLabel);

			closeButton = GLUI.Button(renderer, "Close", (sender, e) => CloseClicked?.Invoke(this, EventArgs.Empty));
			closeButton.TruncateText = true;
			closeButton.Font = renderer.Fonts.SmallFont;
			closeButton.CustomMinimumSize = new Vector2(0.0, closeHeight);
			closeButton.SizeFlagsHorizontal = GLSizeFlags.Fill;
			content.AddChild(closeButton);
		}

		/// <summary>Rebuilds the navigation items. Keeps the current selection where possible.</summary>
		public void SetItems(string[] labels)
		{
			labels = labels ?? Array.Empty<string>();
			for (int i = navButtons.Count - 1; i >= 0; i--) {
				content.RemoveChild(navButtons[i]);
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
				button.CustomMinimumSize = new Vector2(0.0, itemHeight);
				button.SizeFlagsHorizontal = GLSizeFlags.Fill;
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
				content.RemoveChild(links[i]);
			}
			links.Clear();
			for (int i = 0; i < labels.Length; i++) {
				int index = i;
				GLLinkButton link = new GLLinkButton(Renderer) {Text = labels[i] ?? string.Empty, Font = Renderer.Fonts.SmallFont};
				link.CustomMinimumSize = new Vector2(0.0, 18.0);
				link.SizeFlagsHorizontal = GLSizeFlags.Fill;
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
			var ordered = new List<GLControl>();
			ordered.Add(logoCenter);
			ordered.AddRange(navButtons);
			ordered.Add(spacer);
			ordered.Add(versionLabel);
			ordered.AddRange(links);
			ordered.Add(closeButton);
			for (int i = 0; i < ordered.Count; i++)
			{
				if (!content.HasChild(ordered[i])) content.AddChild(ordered[i]);
				content.MoveChild(ordered[i], i);
			}
			QueueSort();
		}
	}
}
