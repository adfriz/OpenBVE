using System;
using System.Collections.Generic;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Composed train-details prefab for the start page: detail tabs, the
	/// "Selected train" row with a Route-default button, an optional
	/// use-default checkbox, preview image + description side by side, and the
	/// settings block (reverse consist, train encoding). The host sets
	/// <see cref="DetailTab"/>, feeds dropdown items, toggles
	/// <see cref="DefaultCheckBox"/> visibility and reacts to
	/// <see cref="DetailTabChanged"/>, <see cref="DefaultTrainClicked"/> and
	/// <see cref="EncodingShortcutClicked"/>.
	/// </summary>
	public class GLTrainDetailsPanel : GLPanel
	{
		public readonly GLHBoxContainer TabRow;
		public readonly GLLabel SelectedLabel;
		public readonly GLButton DefaultButton;
		public readonly GLCheckBox DefaultCheckBox;
		public readonly GLTextureRect DetailImage;
		public readonly GLRichTextLabel Description;
		public readonly GLLabel ReverseLabel;
		public readonly GLCheckBox ReverseCheckBox;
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
		/// <summary>0 = description, 1 = settings.</summary>
		public int DetailTab {
			get => detailTab;
			set => detailTab = value;
		}
		/// <summary>Pixel size of the current detail image, used to letterbox-fit it; null when none.</summary>
		public Vector2? ImageTextureSize { get; set; }

		public EventHandler<int> DetailTabChanged;
		public EventHandler DefaultTrainClicked;
		/// <summary>Raised with a codepage (1252, 950 or 932) when an encoding shortcut button is clicked.</summary>
		public EventHandler<int> EncodingShortcutClicked;

		public GLTrainDetailsPanel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			SetThemeBackground(() => GLTheme.CardBackground);

			TabRow = GLUI.Row(renderer, 4f);
			Children.Add(TabRow);

			SelectedLabel = GLUI.Label(renderer, "Selected train:");
			Children.Add(SelectedLabel);
			DefaultButton = GLUI.Button(renderer, "Route default", (s, e) => DefaultTrainClicked?.Invoke(this, EventArgs.Empty));
			DefaultButton.Size = new Vector2(110, 24);
			Children.Add(DefaultButton);

			DefaultCheckBox = GLUI.CheckBox(renderer, string.Empty, false);
			Children.Add(DefaultCheckBox);

			DetailImage = GLUI.TextureRect(renderer, 150, 100);
			Children.Add(DetailImage);

			Description = GLUI.RichTextLabel(renderer, 150, 100, string.Empty, bbCode: false);
			Children.Add(Description);

			ReverseLabel = GLUI.Label(renderer, string.Empty);
			Children.Add(ReverseLabel);
			ReverseCheckBox = GLUI.CheckBox(renderer, string.Empty, false);
			Children.Add(ReverseCheckBox);

			EncodingLabel = GLUI.Label(renderer, string.Empty);
			Children.Add(EncodingLabel);
			EncodingDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			EncodingDropdown.Size = new Vector2(180, 24);
			Children.Add(EncodingDropdown);

			EncodingButtons = GLUI.Row(renderer, 6f);
			EncodingLatin1Button = MakeEncodingButton("Latin-1", 1252);
			EncodingBig5Button = MakeEncodingButton("Big5", 950);
			EncodingShiftJisButton = MakeEncodingButton("Shift_JIS", 932);
			Children.Add(EncodingButtons);

			EncodingPreview = GLUI.Label(renderer, string.Empty);
			Children.Add(EncodingPreview);
		}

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
			float x = (float)Location.X;
			float y = (float)Location.Y;
			float w = (float)Size.X;
			float h = (float)Size.Y;
			bool settings = detailTab == 1;

			TabRow.Location = new Vector2(x + 8, y + 8);
			TabRow.Size = new Vector2(Math.Max(0f, w - 16), 24);

			float innerY = y + 40;
			SelectedLabel.IsVisible = !settings;
			DefaultButton.IsVisible = !settings;
			SelectedLabel.Location = new Vector2(x + 8, innerY + 2);
			SelectedLabel.Size = new Vector2(Math.Max(0f, w - 130), 20);
			DefaultButton.Location = new Vector2(x + Math.Max(0f, w - 118), innerY - 2);
			DefaultButton.Size = new Vector2(110, 24);

			float contentY = innerY + 30;
			if (DefaultCheckBox.IsVisible) {
				DefaultCheckBox.Location = new Vector2(x + 8, contentY);
				DefaultCheckBox.Size = new Vector2(Math.Max(0f, w - 16), 20);
				contentY += 24;
			}

			DetailImage.IsVisible = !settings;
			Description.IsVisible = !settings;
			float imageWidth = w * 0.45f;
			float contentHeight = Math.Max(0f, y + h - contentY - 8);
			DetailImage.Location = new Vector2(x + 8, contentY);
			DetailImage.Size = new Vector2(imageWidth, contentHeight);
			FitImage(DetailImage, imageWidth, contentHeight, x + 8, contentY);
			Description.Location = new Vector2(x + 16 + imageWidth, contentY);
			Description.Size = new Vector2(Math.Max(0f, w - imageWidth - 24), contentHeight);

			ReverseLabel.IsVisible = settings;
			ReverseCheckBox.IsVisible = settings;
			EncodingLabel.IsVisible = settings;
			EncodingDropdown.IsVisible = settings;
			EncodingButtons.IsVisible = settings;
			EncodingPreview.IsVisible = settings;
			if (settings) {
				ReverseLabel.Location = new Vector2(x + 8, contentY);
				ReverseLabel.Size = new Vector2(180, 20);
				ReverseCheckBox.Location = new Vector2(x + 196, contentY);
				ReverseCheckBox.Size = new Vector2(20, 20);
				EncodingLabel.Location = new Vector2(x + 8, contentY + 28);
				EncodingLabel.Size = new Vector2(140, 24);
				EncodingDropdown.Location = new Vector2(x + 156, contentY + 28);
				EncodingDropdown.Size = new Vector2(180, 24);
				EncodingButtons.Location = new Vector2(x + 8, contentY + 60);
				EncodingButtons.Size = new Vector2(Math.Max(0f, w - 16), 24);
				EncodingPreview.Location = new Vector2(x + 8, contentY + 92);
				EncodingPreview.Size = new Vector2(Math.Max(0f, w - 16), 28);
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
