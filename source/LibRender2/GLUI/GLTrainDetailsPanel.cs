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
	/// Pure container composition: this panel is a padded VBox with a description
	/// block and a settings block shown/hidden by tab state. No custom rect layout.
	/// </summary>
	public class GLTrainDetailsPanel : GLVBoxContainer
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

		private readonly GLVBoxContainer descriptionBlock;
		private readonly GLVBoxContainer settingsBlock;
		private readonly GLAspectRatioContainer imageSlot;
		private readonly List<GLTabButton> tabButtons = new List<GLTabButton>();
		private int detailTab;
		private Vector2? imageTextureSize;

		/// <summary>Detail tab buttons created by <see cref="SetTabs"/>.</summary>
		public GLTabButton[] TabButtons => tabButtons.ToArray();
		/// <summary>0 = description, 1 = settings.</summary>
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
		/// <summary>Pixel size of the current detail image, used to letterbox-fit it; null when none.</summary>
		public Vector2? ImageTextureSize
		{
			get => imageTextureSize;
			set
			{
				imageTextureSize = value;
				imageSlot.Ratio = value.HasValue && value.Value.X > 0 && value.Value.Y > 0 ? (float)(value.Value.X / value.Value.Y) : 0f;
				QueueSort();
			}
		}

		public EventHandler<int> DetailTabChanged;
		public EventHandler DefaultTrainClicked;
		/// <summary>Raised with a codepage (1252, 950 or 932) when an encoding shortcut button is clicked.</summary>
		public EventHandler<int> EncodingShortcutClicked;

		public GLTrainDetailsPanel(BaseRenderer renderer) : base(renderer)
		{
			Spacing = 6f;
			Padding = 8f;
			DrawBackground = true;
			SetThemeBackground(() => GLTheme.CardBackground);
			HoverColor = new OpenBveApi.Colors.Color128(0f, 0f, 0f, 0f);

			TabRow = GLUI.Row(renderer, 4f);
			TabRow.CustomMinimumSize = new Vector2(0.0, 24.0);
			TabRow.SizeFlagsHorizontal = GLSizeFlags.Fill;
			AddChild(TabRow);

			descriptionBlock = GLUI.Column(renderer, 6f);
			descriptionBlock.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(descriptionBlock);
			AddChild(descriptionBlock);

			GLHBoxContainer selectedRow = GLUI.Row(renderer, 8f);
			descriptionBlock.AddChild(selectedRow);
			SelectedLabel = GLUI.Label(renderer, "Selected train:");
			SelectedLabel.Size = new Vector2(200, 20);
			SelectedLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			GLUI.ExpandHorizontal(SelectedLabel);
			selectedRow.AddChild(SelectedLabel);
			DefaultButton = GLUI.Button(renderer, "Route default", (s, e) => DefaultTrainClicked?.Invoke(this, EventArgs.Empty));
			DefaultButton.Size = new Vector2(110, 24);
			selectedRow.AddChild(DefaultButton);

			DefaultCheckBox = GLUI.CheckBox(renderer, string.Empty, false);
			DefaultCheckBox.Size = new Vector2(300, 20);
			DefaultCheckBox.SizeFlagsHorizontal = GLSizeFlags.Fill;
			descriptionBlock.AddChild(DefaultCheckBox);

			GLHBoxContainer contentRow = GLUI.Row(renderer, 8f);
			contentRow.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(contentRow);
			descriptionBlock.AddChild(contentRow);

			imageSlot = new GLAspectRatioContainer(renderer) { Mode = GLAspectMode.Fill, Name = "ImageSlot" };
			imageSlot.SizeFlagsVertical = GLSizeFlags.Fill;
			GLUI.ExpandHorizontal(imageSlot, 45f);
			contentRow.AddChild(imageSlot);
			DetailImage = GLUI.TextureRect(renderer, 150, 100);
			DetailImage.ExpandMode = GLTextureExpandMode.IgnoreSize;
			imageSlot.AddChild(DetailImage);

			Description = GLUI.RichTextLabel(renderer, 150, 100, string.Empty, bbCode: false);
			Description.SizeFlagsVertical = GLSizeFlags.Fill;
			GLUI.ExpandHorizontal(Description, 55f);
			contentRow.AddChild(Description);

			settingsBlock = GLUI.Column(renderer, 6f);
			settingsBlock.SizeFlagsHorizontal = GLSizeFlags.Fill;
			AddChild(settingsBlock);

			GLHBoxContainer reverseRow = GLUI.Row(renderer, 8f);
			settingsBlock.AddChild(reverseRow);
			ReverseLabel = GLUI.Label(renderer, string.Empty);
			ReverseLabel.Size = new Vector2(180, 20);
			reverseRow.AddChild(ReverseLabel);
			ReverseCheckBox = GLUI.CheckBox(renderer, string.Empty, false);
			ReverseCheckBox.Size = new Vector2(20, 20);
			reverseRow.AddChild(ReverseCheckBox);

			GLHBoxContainer encodingRow = GLUI.Row(renderer, 8f);
			settingsBlock.AddChild(encodingRow);
			EncodingLabel = GLUI.Label(renderer, string.Empty);
			EncodingLabel.Size = new Vector2(140, 24);
			encodingRow.AddChild(EncodingLabel);
			EncodingDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			EncodingDropdown.Size = new Vector2(180, 24);
			encodingRow.AddChild(EncodingDropdown);

			EncodingButtons = GLUI.Row(renderer, 6f);
			EncodingButtons.SizeFlagsHorizontal = GLSizeFlags.Fill;
			settingsBlock.AddChild(EncodingButtons);
			EncodingLatin1Button = MakeEncodingButton("Latin-1", 1252);
			EncodingBig5Button = MakeEncodingButton("Big5", 950);
			EncodingShiftJisButton = MakeEncodingButton("Shift_JIS", 932);

			EncodingPreview = GLUI.Label(renderer, string.Empty);
			EncodingPreview.Size = new Vector2(300, 28);
			EncodingPreview.SizeFlagsHorizontal = GLSizeFlags.Fill;
			settingsBlock.AddChild(EncodingPreview);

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
				// Equal shares for all detail tabs (see GLRouteDetailsPanel.SetTabs).
				button.StretchRatio = 1f;
				TabRow.AddChild(button);
				tabButtons.Add(button);
			}
		}

		/// <summary>Applies tab state: description/settings block visibility. State only - containers assign rects.</summary>
		private void SyncTabState()
		{
			bool settings = detailTab == 1;
			descriptionBlock.IsVisible = !settings;
			settingsBlock.IsVisible = settings;
		}

		public override void PerformLayout()
		{
			if (IsLayoutSuspended) return;
			SyncTabState();
			base.PerformLayout();
		}
	}
}
