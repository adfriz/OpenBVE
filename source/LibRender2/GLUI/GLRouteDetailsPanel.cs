using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Composed route-details prefab for the start page: detail tabs, scenario
	/// label + variant row, preview image, description, map/gradient export row
	/// and the settings block (compatibility signals, route encoding). Designed
	/// to fill a <see cref="GLBrowserSection"/> details panel; layout (including
	/// which block is visible for the current tab) is handled internally, the
	/// host only sets <see cref="DetailTab"/>, feeds dropdown items and reacts
	/// to <see cref="DetailTabChanged"/>, <see cref="ExportClicked"/> and
	/// <see cref="EncodingShortcutClicked"/>.
	/// </summary>
	public class GLRouteDetailsPanel : GLPanel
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
		public readonly GLPanel SettingsPanel;
		public readonly GLLabel CompatLabel;
		public readonly GLDropdown CompatDropdown;
		public readonly GLLabel EncodingLabel;
		public readonly GLDropdown EncodingDropdown;
		public readonly GLHBoxContainer EncodingButtons;
		public readonly GLButton EncodingLatin1Button;
		public readonly GLButton EncodingBig5Button;
		public readonly GLButton EncodingShiftJisButton;
		public readonly GLLabel EncodingPreview;

		private readonly List<GLTabButton> tabButtons = new List<GLTabButton>();
		private int detailTab;

		/// <summary>Detail tab buttons created by <see cref="SetTabs"/>.</summary>
		public GLTabButton[] TabButtons => tabButtons.ToArray();
		/// <summary>0 = description, 1 = map, 2 = gradient, 3 = settings.</summary>
		public int DetailTab {
			get => detailTab;
			set => detailTab = value;
		}
		/// <summary>True when the scenario/variant block is shown (description tab with variants).</summary>
		public bool ShowVariant => detailTab == 0 && VariantDropdown.Items.Count > 1;
		/// <summary>Pixel size of the current detail image, used to letterbox-fit it; null when none.</summary>
		public Vector2? ImageTextureSize { get; set; }

		public EventHandler<int> DetailTabChanged;
		public EventHandler ExportClicked;
		/// <summary>Raised with a codepage (1252, 950 or 932) when an encoding shortcut button is clicked.</summary>
		public EventHandler<int> EncodingShortcutClicked;

		public GLRouteDetailsPanel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			SetThemeBackground(() => GLTheme.CardBackground);

			TabRow = GLUI.Row(renderer, 4f);
			Children.Add(TabRow);

			ScenarioLabel = GLUI.Label(renderer, "Scenario (timetable):");
			ScenarioLabel.TextColor = GLTheme.DimmedText;
			Children.Add(ScenarioLabel);

			VariantRow = GLUI.Row(renderer, 6f);
			VariantLabel = GLUI.Label(renderer, string.Empty);
			VariantRow.Children.Add(VariantLabel);
			VariantDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			VariantDropdown.Size = new Vector2(180, 24);
			GLUI.ExpandHorizontal(VariantDropdown);
			VariantRow.Children.Add(VariantDropdown);
			Children.Add(VariantRow);

			DetailImage = GLUI.TextureRect(renderer, 200, 140);
			Children.Add(DetailImage);

			Description = GLUI.RichTextLabel(renderer, 200, 100, string.Empty, bbCode: false);
			Children.Add(Description);

			ExportRow = GLUI.Row(renderer, 6f);
			GLSpacer exportSpacer = GLUI.Spacer(renderer, 10, 10);
			GLUI.ExpandHorizontal(exportSpacer);
			ExportRow.Children.Add(exportSpacer);
			ExportButton = GLUI.Button(renderer, "Export", (s, e) => ExportClicked?.Invoke(this, EventArgs.Empty));
			ExportButton.Size = new Vector2(90, 26);
			ExportRow.Children.Add(ExportButton);
			Children.Add(ExportRow);

			SettingsPanel = GLUI.Panel(renderer, 200, 100);
			SettingsPanel.CornerRadius = 0f;
			SettingsPanel.BackgroundColor = new Color128(0f, 0f, 0f, 0f);
			Children.Add(SettingsPanel);

			GLHBoxContainer compatRow = GLUI.Row(renderer, 6f);
			CompatLabel = GLUI.Label(renderer, string.Empty);
			compatRow.Children.Add(CompatLabel);
			CompatDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			CompatDropdown.Size = new Vector2(180, 24);
			GLUI.ExpandHorizontal(CompatDropdown);
			compatRow.Children.Add(CompatDropdown);
			SettingsPanel.Children.Add(compatRow);
			CompatRow = compatRow;

			GLHBoxContainer encodingRow = GLUI.Row(renderer, 6f);
			EncodingLabel = GLUI.Label(renderer, string.Empty);
			encodingRow.Children.Add(EncodingLabel);
			EncodingDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			EncodingDropdown.Size = new Vector2(180, 24);
			GLUI.ExpandHorizontal(EncodingDropdown);
			encodingRow.Children.Add(EncodingDropdown);
			SettingsPanel.Children.Add(encodingRow);
			EncodingRow = encodingRow;

			EncodingButtons = GLUI.Row(renderer, 6f);
			EncodingLatin1Button = MakeEncodingButton("Latin-1", 1252);
			EncodingBig5Button = MakeEncodingButton("Big5", 950);
			EncodingShiftJisButton = MakeEncodingButton("Shift_JIS", 932);
			SettingsPanel.Children.Add(EncodingButtons);

			EncodingPreview = GLUI.Label(renderer, string.Empty);
			SettingsPanel.Children.Add(EncodingPreview);
		}

		/// <summary>Compatibility-signals row inside the settings block.</summary>
		public readonly GLHBoxContainer CompatRow;
		/// <summary>Route-encoding row inside the settings block.</summary>
		public readonly GLHBoxContainer EncodingRow;

		private GLButton MakeEncodingButton(string text, int codepage)
		{
			GLButton button = GLUI.Button(Renderer, text, (s, e) => EncodingShortcutClicked?.Invoke(this, codepage));
			button.Size = new Vector2(110, 24);
			button.TruncateText = true;
			EncodingButtons.Children.Add(button);
			return button;
		}

		/// <summary>Creates the detail tab buttons for the given labels.</summary>
		public void SetTabs(string[] labels)
		{
			TabRow.Children.Clear();
			tabButtons.Clear();
			labels = labels ?? Array.Empty<string>();
			for (int i = 0; i < labels.Length; i++) {
				int index = i;
				GLTabButton button = GLUI.TabButton(Renderer, labels[i], (s, e) => {
					detailTab = index;
					DetailTabChanged?.Invoke(this, index);
				});
				button.Size = new Vector2(80, 24);
				GLUI.ExpandHorizontal(button);
				button.MinSize = new Vector2(0, 24);
				button.StretchRatio = Math.Max(1f, (float)Renderer.Fonts.NormalFont.MeasureString(labels[i]).X);
				TabRow.Children.Add(button);
				tabButtons.Add(button);
			}
		}

		public override void PerformLayout()
		{
			// Fill the host details panel this component was placed into.
			if (Parent != null) {
				Location = Parent.Location;
				Size = Parent.Size;
			}
			float x = (float)Location.X;
			float y = (float)Location.Y;
			float w = (float)Size.X;
			float h = (float)Size.Y;
			bool variantVisible = ShowVariant;

			TabRow.Location = new Vector2(x, y);
			TabRow.Size = new Vector2(w, 24);

			float cy = y + 30;
			ScenarioLabel.IsVisible = variantVisible;
			VariantRow.IsVisible = variantVisible;
			if (variantVisible) {
				ScenarioLabel.Location = new Vector2(x, cy);
				ScenarioLabel.Size = new Vector2(w, 18);
				cy += 22;
				VariantRow.Location = new Vector2(x, cy);
				VariantRow.Size = new Vector2(w, 24);
				cy += 30;
			}
			DetailImage.IsVisible = detailTab != 3;
			Description.IsVisible = detailTab == 0;
			if (detailTab == 0) {
				// Horizontal split: fitted preview image on the left,
				// description text on the right (same as the train panel).
				float availH = Math.Max(0f, y + h - cy);
				float imageWidth = w * 0.45f;
				DetailImage.Location = new Vector2(x, cy);
				DetailImage.Size = new Vector2(imageWidth, availH);
				FitImage(DetailImage, imageWidth, availH, x, cy);
				Description.Location = new Vector2(x + imageWidth + 8f, cy);
				Description.Size = new Vector2(Math.Max(0f, w - imageWidth - 8f), availH);
				cy += availH + 6;
			} else if (detailTab != 3) {
				float imageHeight = variantVisible ? 104 : 140;
				DetailImage.Location = new Vector2(x, cy);
				DetailImage.Size = new Vector2(w, imageHeight);
				FitImage(DetailImage, w, imageHeight, x, cy);
				cy += imageHeight + 6;
			}
			ExportRow.IsVisible = detailTab == 1 || detailTab == 2;
			if (ExportRow.IsVisible) {
				ExportRow.Location = new Vector2(x, cy);
				ExportRow.Size = new Vector2(w, 26);
			}
			SettingsPanel.IsVisible = detailTab == 3;
			if (SettingsPanel.IsVisible) {
				SettingsPanel.Location = new Vector2(x, cy);
				SettingsPanel.Size = new Vector2(w, Math.Max(0f, y + h - cy));
				CompatRow.Location = new Vector2(x, cy);
				CompatRow.Size = new Vector2(w, 24);
				EncodingRow.Location = new Vector2(x, cy + 30);
				EncodingRow.Size = new Vector2(w, 24);
				EncodingButtons.Location = new Vector2(x, cy + 60);
				EncodingButtons.Size = new Vector2(w, 24);
				EncodingPreview.Location = new Vector2(x, cy + 90);
				EncodingPreview.Size = new Vector2(w, 28);
			}
			base.PerformLayout();
		}

		private void FitImage(GLTextureRect rect, float availW, float availH, float x, float y)
		{
			if (rect.Texture == null || !ImageTextureSize.HasValue) return;
			Vector2 texSize = ImageTextureSize.Value;
			if (availW <= 0 || availH <= 0 || texSize.X <= 0 || texSize.Y <= 0) return;
			double scale = Math.Min(availW / texSize.X, availH / texSize.Y);
			double fitW = texSize.X * scale;
			double fitH = texSize.Y * scale;
			rect.Location = new Vector2(x + (availW - fitW) / 2.0, y + (availH - fitH) / 2.0);
			rect.Size = new Vector2(fitW, fitH);
		}
	}
}
