using System;
using System.Collections.Generic;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Composed route-details prefab for the start page: detail tabs, scenario
	/// label + variant row, preview image, description, map/gradient export row
	/// and the settings block (compatibility signals, route encoding). Designed
	/// to fill a <see cref="GLBrowserSection"/> details panel; the host only sets
	/// <see cref="DetailTab"/>, feeds dropdown items and reacts to
	/// <see cref="DetailTabChanged"/>, <see cref="ExportClicked"/> and
	/// <see cref="EncodingShortcutClicked"/>.
	/// Pure container composition: this panel is a VBox whose blocks are shown/hidden
	/// by tab state (the preview image is reparented between the description-split slot
	/// and the map/gradient slot, like Godot's reparent()). No custom rect layout.
	/// </summary>
	public class GLRouteDetailsPanel : GLVBoxContainer
	{
		public readonly GLHBoxContainer TabRow;
		public readonly GLLabel ScenarioLabel;
		public readonly GLHBoxContainer VariantRow;
		public readonly GLLabel VariantLabel;
		public readonly GLDropdown VariantDropdown;
		public readonly GLTextureRect DetailImage;
		public readonly GLRichTextLabel Description;
		public readonly GLHBoxContainer ExportRow;
		public readonly GLButton ExportButton;
		public readonly GLVBoxContainer SettingsPanel;
		public readonly GLLabel CompatLabel;
		public readonly GLDropdown CompatDropdown;
		public readonly GLLabel EncodingLabel;
		public readonly GLDropdown EncodingDropdown;
		public readonly GLHBoxContainer EncodingButtons;
		public readonly GLButton EncodingLatin1Button;
		public readonly GLButton EncodingBig5Button;
		public readonly GLButton EncodingShiftJisButton;
		public readonly GLLabel EncodingPreview;

		/// <summary>Compatibility-signals row inside the settings block.</summary>
		public readonly GLHBoxContainer CompatRow;
		/// <summary>Route-encoding row inside the settings block.</summary>
		public readonly GLHBoxContainer EncodingRow;

		private readonly GLVBoxContainer variantBlock;
		private readonly GLHBoxContainer descriptionContent;
		private readonly GLAspectRatioContainer descriptionImageSlot;
		private readonly GLAspectRatioContainer mapImageSlot;
		private readonly List<GLTabButton> tabButtons = new List<GLTabButton>();
		private int detailTab;
		private Vector2? imageTextureSize;

		/// <summary>Detail tab buttons created by <see cref="SetTabs"/>.</summary>
		public GLTabButton[] TabButtons => tabButtons.ToArray();
		/// <summary>0 = description, 1 = map, 2 = gradient, 3 = settings.</summary>
		public int DetailTab {
			get => detailTab;
			set
			{
				if (detailTab == value) return;
				detailTab = value;
				SyncTabState();
				QueueSort();
			}
		}
		/// <summary>True when the scenario/variant block is shown (description tab with variants).</summary>
		public bool ShowVariant => detailTab == 0 && VariantDropdown.Items.Count > 1;
		/// <summary>Pixel size of the current detail image, used to letterbox-fit it; null when none.</summary>
		public Vector2? ImageTextureSize
		{
			get => imageTextureSize;
			set
			{
				imageTextureSize = value;
				float ratio = value.HasValue && value.Value.X > 0 && value.Value.Y > 0 ? (float)(value.Value.X / value.Value.Y) : 0f;
				descriptionImageSlot.Ratio = ratio;
				mapImageSlot.Ratio = ratio;
				QueueSort();
			}
		}

		public EventHandler<int> DetailTabChanged;
		public EventHandler ExportClicked;
		/// <summary>Raised with a codepage (1252, 950 or 932) when an encoding shortcut button is clicked.</summary>
		public EventHandler<int> EncodingShortcutClicked;

		public GLRouteDetailsPanel(BaseRenderer renderer) : base(renderer)
		{
			Spacing = 6f;
			DrawBackground = true;
			SetThemeBackground(() => GLTheme.CardBackground);
			HoverColor = new OpenBveApi.Colors.Color128(0f, 0f, 0f, 0f);

			TabRow = GLUI.Row(renderer, 4f);
			TabRow.CustomMinimumSize = new Vector2(0.0, 24.0);
			TabRow.SizeFlagsHorizontal = GLSizeFlags.Fill;
			AddChild(TabRow);

			variantBlock = GLUI.Column(renderer, 4f);
			variantBlock.SizeFlagsHorizontal = GLSizeFlags.Fill;
			AddChild(variantBlock);

			ScenarioLabel = GLUI.Label(renderer, "Scenario (timetable):");
			ScenarioLabel.TextColor = GLTheme.DimmedText;
			ScenarioLabel.Size = new Vector2(300, 18);
			ScenarioLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			variantBlock.AddChild(ScenarioLabel);

			VariantRow = GLUI.Row(renderer, 6f);
			VariantLabel = GLUI.Label(renderer, string.Empty);
			VariantRow.AddChild(VariantLabel);
			VariantDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			VariantDropdown.Size = new Vector2(180, 24);
			GLUI.ExpandHorizontal(VariantDropdown);
			VariantRow.AddChild(VariantDropdown);
			variantBlock.AddChild(VariantRow);

			descriptionContent = GLUI.Row(renderer, 8f);
			descriptionContent.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(descriptionContent);
			AddChild(descriptionContent);

			descriptionImageSlot = new GLAspectRatioContainer(renderer) { Mode = GLAspectMode.Fill, Name = "DescriptionImageSlot" };
			descriptionImageSlot.SizeFlagsVertical = GLSizeFlags.Fill;
			descriptionImageSlot.StretchRatio = 45f;
			GLUI.ExpandHorizontal(descriptionImageSlot, 45f);
			descriptionContent.AddChild(descriptionImageSlot);

			DetailImage = GLUI.TextureRect(renderer, 200, 140);
			DetailImage.ExpandMode = GLTextureExpandMode.IgnoreSize;
			descriptionImageSlot.AddChild(DetailImage);

			Description = GLUI.RichTextLabel(renderer, 200, 100, string.Empty, bbCode: false);
			Description.SizeFlagsVertical = GLSizeFlags.Fill;
			GLUI.ExpandHorizontal(Description, 55f);
			descriptionContent.AddChild(Description);

			mapImageSlot = new GLAspectRatioContainer(renderer) { Mode = GLAspectMode.Fill, Name = "MapImageSlot" };
			mapImageSlot.CustomMinimumSize = new Vector2(0.0, 140.0);
			mapImageSlot.SizeFlagsHorizontal = GLSizeFlags.Fill;
			AddChild(mapImageSlot);

			ExportRow = GLUI.Row(renderer, 6f);
			ExportRow.CustomMinimumSize = new Vector2(0.0, 26.0);
			ExportRow.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLSpacer exportSpacer = GLUI.Spacer(renderer, 10, 10);
			GLUI.ExpandHorizontal(exportSpacer);
			ExportRow.AddChild(exportSpacer);
			ExportButton = GLUI.Button(renderer, "Export", (s, e) => ExportClicked?.Invoke(this, EventArgs.Empty));
			ExportButton.Size = new Vector2(90, 26);
			ExportRow.AddChild(ExportButton);
			AddChild(ExportRow);

			SettingsPanel = GLUI.Column(renderer, 6f);
			SettingsPanel.Name = "SettingsPanel";
			SettingsPanel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(SettingsPanel);
			AddChild(SettingsPanel);

			GLHBoxContainer compatRow = GLUI.Row(renderer, 6f);
			CompatLabel = GLUI.Label(renderer, string.Empty);
			compatRow.AddChild(CompatLabel);
			CompatDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			CompatDropdown.Size = new Vector2(180, 24);
			GLUI.ExpandHorizontal(CompatDropdown);
			compatRow.AddChild(CompatDropdown);
			SettingsPanel.AddChild(compatRow);
			CompatRow = compatRow;

			GLHBoxContainer encodingRow = GLUI.Row(renderer, 6f);
			EncodingLabel = GLUI.Label(renderer, string.Empty);
			encodingRow.AddChild(EncodingLabel);
			EncodingDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			EncodingDropdown.Size = new Vector2(180, 24);
			GLUI.ExpandHorizontal(EncodingDropdown);
			encodingRow.AddChild(EncodingDropdown);
			SettingsPanel.AddChild(encodingRow);
			EncodingRow = encodingRow;

			EncodingButtons = GLUI.Row(renderer, 6f);
			EncodingLatin1Button = MakeEncodingButton("Latin-1", 1252);
			EncodingBig5Button = MakeEncodingButton("Big5", 950);
			EncodingShiftJisButton = MakeEncodingButton("Shift_JIS", 932);
			SettingsPanel.AddChild(EncodingButtons);

			EncodingPreview = GLUI.Label(renderer, string.Empty);
			EncodingPreview.Size = new Vector2(300, 28);
			EncodingPreview.SizeFlagsHorizontal = GLSizeFlags.Fill;
			SettingsPanel.AddChild(EncodingPreview);

			SyncTabState();
		}

		private GLButton MakeEncodingButton(string text, int codepage)
		{
			GLButton button = GLUI.Button(Renderer, text, (s, e) => EncodingShortcutClicked?.Invoke(this, codepage));
			button.Size = new Vector2(110, 24);
			button.TruncateText = true;
			EncodingButtons.AddChild(button);
			return button;
		}

		/// <summary>Creates the detail tab buttons for the given labels.</summary>
		public void SetTabs(string[] labels)
		{
			for (int i = TabRow.Children.Count - 1; i >= 0; i--) TabRow.RemoveChild(TabRow.Children[i]);
			tabButtons.Clear();
			labels = labels ?? Array.Empty<string>();
			for (int i = 0; i < labels.Length; i++) {
				int index = i;
				GLTabButton button = GLUI.TabButton(Renderer, labels[i], (s, e) => {
					DetailTab = index;
					DetailTabChanged?.Invoke(this, index);
				});
				button.Size = new Vector2(80, 24);
				GLUI.ExpandHorizontal(button);
				button.MinSize = new Vector2(0, 24);
				// Equal shares for all detail tabs (stretch proportional to label width
				// made "Gradient profile" widest and "Map" narrowest).
				button.StretchRatio = 1f;
				TabRow.AddChild(button);
				tabButtons.Add(button);
			}
			SyncTabState();
		}

		/// <summary>
		/// Applies tab state: block visibility and which slot owns the preview image.
		/// This is state, not rect layout - the VBox/HBox/Aspect containers assign all rects.
		/// Runs from the DetailTab setter and once per sort so variant count changes show up.
		/// </summary>
		private void SyncTabState()
		{
			bool variantVisible = ShowVariant;
			variantBlock.IsVisible = variantVisible;
			descriptionContent.IsVisible = detailTab == 0;
			mapImageSlot.IsVisible = detailTab == 1 || detailTab == 2;
			ExportRow.IsVisible = detailTab == 1 || detailTab == 2;
			SettingsPanel.IsVisible = detailTab == 3;

			if (detailTab == 0)
			{
				if (!ReferenceEquals(DetailImage.Parent, descriptionImageSlot)) descriptionImageSlot.AddChild(DetailImage);
			}
			else if (detailTab == 1 || detailTab == 2)
			{
				if (!ReferenceEquals(DetailImage.Parent, mapImageSlot)) mapImageSlot.AddChild(DetailImage);
				double height = variantVisible ? 104.0 : 140.0;
				if (System.Math.Abs(mapImageSlot.CustomMinimumSize.Y - height) > 0.01)
				{
					mapImageSlot.CustomMinimumSize = new Vector2(0.0, height);
				}
			}
		}

		public override void PerformLayout()
		{
			if (IsLayoutSuspended) return;
			SyncTabState();
			base.PerformLayout();
		}
	}
}
