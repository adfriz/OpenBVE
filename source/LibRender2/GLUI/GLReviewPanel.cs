using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Composed review-page prefab: last-game conditions (route/train/datetime),
	/// score rating, score log table and black-box export row. The host sets
	/// all texts/values and wires button/check events; layout lives here.
	/// </summary>
	public class GLReviewPanel : GLContainer
	{
		public readonly GLLabel Title;
		public readonly GLSectionHeader ConditionsHeader;
		public readonly GLPanel RoutePanel;
		public readonly GLLabel RouteTitle;
		public readonly GLLabel RouteCaption;
		public readonly GLLabel RouteValue;
		public readonly GLPanel TrainPanel;
		public readonly GLLabel TrainTitle;
		public readonly GLLabel TrainCaption;
		public readonly GLLabel TrainValue;
		public readonly GLPanel DateTimePanel;
		public readonly GLLabel DateTimeTitle;
		public readonly GLLabel DateCaption;
		public readonly GLLabel DateValue;
		public readonly GLLabel TimeCaption;
		public readonly GLLabel TimeValue;
		public readonly GLSectionHeader ScoreHeader;
		public readonly GLPanel RatingPanel;
		public readonly GLLabel ModeCaption;
		public readonly GLLabel ModeValue;
		public readonly GLLabel AchievedCaption;
		public readonly GLLabel AchievedValue;
		public readonly GLLabel MaximumCaption;
		public readonly GLLabel MaximumValue;
		public readonly GLLabel RatioCaption;
		public readonly GLLabel RatioValue;
		public readonly GLColorSwatch RatingColor;
		public readonly GLRichTextLabel RatingDescription;
		public readonly GLLabel ScoreLogTitle;
		public readonly GLTableView ScoreTable;
		public readonly GLCheckBox PenaltiesCheck;
		public readonly GLButton ScoreExportButton;
		public readonly GLSectionHeader BlackBoxHeader;
		public readonly GLLabel BlackBoxFormatLabel;
		public readonly GLDropdown BlackBoxFormatDropdown;
		public readonly GLButton BlackBoxExportButton;

		public GLReviewPanel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(800, 600);

			Title = GLUI.Label(renderer, string.Empty);
			Title.TextColor = GLTheme.Accent;
			Children.Add(Title);

			ConditionsHeader = GLUI.Section(renderer, string.Empty);
			Children.Add(ConditionsHeader);

			RoutePanel = GroupPanel(renderer, out RouteTitle, out RouteCaption, out RouteValue);
			Children.Add(RoutePanel);
			TrainPanel = GroupPanel(renderer, out TrainTitle, out TrainCaption, out TrainValue);
			Children.Add(TrainPanel);

			DateTimePanel = new GLPanel(renderer) { BorderThickness = 1f };
			DateTimeTitle = CaptionLabel(renderer, true);
			DateCaption = CaptionLabel(renderer, false);
			DateValue = ValueLabel(renderer);
			TimeCaption = CaptionLabel(renderer, false);
			TimeValue = ValueLabel(renderer);
			DateTimePanel.Children.Add(DateTimeTitle);
			DateTimePanel.Children.Add(DateCaption);
			DateTimePanel.Children.Add(DateValue);
			DateTimePanel.Children.Add(TimeCaption);
			DateTimePanel.Children.Add(TimeValue);
			Children.Add(DateTimePanel);

			ScoreHeader = GLUI.Section(renderer, string.Empty);
			Children.Add(ScoreHeader);

			RatingPanel = new GLPanel(renderer) { BorderThickness = 1f };
			ModeCaption = CaptionLabel(renderer, false);
			ModeValue = ValueLabel(renderer);
			AchievedCaption = CaptionLabel(renderer, false);
			AchievedValue = ValueLabel(renderer);
			MaximumCaption = CaptionLabel(renderer, false);
			MaximumValue = ValueLabel(renderer);
			RatioCaption = CaptionLabel(renderer, false);
			RatioValue = ValueLabel(renderer);
			RatingPanel.Children.Add(ModeCaption);
			RatingPanel.Children.Add(ModeValue);
			RatingPanel.Children.Add(AchievedCaption);
			RatingPanel.Children.Add(AchievedValue);
			RatingPanel.Children.Add(MaximumCaption);
			RatingPanel.Children.Add(MaximumValue);
			RatingPanel.Children.Add(RatioCaption);
			RatingPanel.Children.Add(RatioValue);
			RatingColor = GLUI.ColorSwatch(renderer, GLTheme.Accent);
			RatingColor.ShowLabel = false;
			RatingPanel.Children.Add(RatingColor);
			RatingDescription = new GLRichTextLabel(renderer) { BbCodeEnabled = false };
			RatingPanel.Children.Add(RatingDescription);
			Children.Add(RatingPanel);

			ScoreLogTitle = CaptionLabel(renderer, true);
			Children.Add(ScoreLogTitle);
			ScoreTable = GLUI.Table(renderer, 600, 200);
			Children.Add(ScoreTable);
			PenaltiesCheck = GLUI.CheckBox(renderer, string.Empty, false);
			Children.Add(PenaltiesCheck);
			ScoreExportButton = GLUI.Button(renderer, string.Empty, null);
			Children.Add(ScoreExportButton);

			BlackBoxHeader = GLUI.Section(renderer, string.Empty);
			Children.Add(BlackBoxHeader);
			BlackBoxFormatLabel = CaptionLabel(renderer, false);
			Children.Add(BlackBoxFormatLabel);
			BlackBoxFormatDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			BlackBoxFormatDropdown.Size = new Vector2(180, 24);
			Children.Add(BlackBoxFormatDropdown);
			BlackBoxExportButton = GLUI.Button(renderer, string.Empty, null);
			Children.Add(BlackBoxExportButton);
		}

		private static GLPanel GroupPanel(BaseRenderer renderer, out GLLabel title, out GLLabel caption, out GLLabel value)
		{
			GLPanel panel = new GLPanel(renderer) { BorderThickness = 1f };
			title = CaptionLabel(renderer, true);
			caption = CaptionLabel(renderer, false);
			value = ValueLabel(renderer);
			panel.Children.Add(title);
			panel.Children.Add(caption);
			panel.Children.Add(value);
			return panel;
		}

		private static GLLabel CaptionLabel(BaseRenderer renderer, bool heading)
		{
			GLLabel label = GLUI.Label(renderer, string.Empty);
			label.TextColor = heading ? GLTheme.Accent : GLTheme.DimmedText;
			return label;
		}

		private static GLLabel ValueLabel(BaseRenderer renderer)
		{
			GLLabel label = GLUI.Label(renderer, string.Empty);
			label.TextColor = GLTheme.Text;
			return label;
		}

		public override void PerformLayout()
		{
			const float margin = 12f;
			const float gap = 8f;
			float x = (float)Location.X + margin;
			float y = (float)Location.Y + margin;
			float w = (float)Size.X - 2f * margin;

			Title.Location = new Vector2(x, y);
			Title.Size = new Vector2(w, 26f);
			y += 30f;

			ConditionsHeader.Location = new Vector2(x, y);
			ConditionsHeader.Size = new Vector2(w, 22f);
			y += 26f;

			// Conditions row: three group panels, capped like the legacy resize logic.
			float colW = Math.Min((w - 2f * gap) / 3f, 360f);
			const float conditionsH = 104f;
			PlaceGroup(RoutePanel, RouteTitle, RouteCaption, RouteValue, x, y, colW, conditionsH);
			PlaceGroup(TrainPanel, TrainTitle, TrainCaption, TrainValue, x + colW + gap, y, colW, conditionsH);
			float dateX = x + 2f * (colW + gap);
			DateTimePanel.Location = new Vector2(dateX, y);
			DateTimePanel.Size = new Vector2(colW, conditionsH);
			DateTimeTitle.Location = new Vector2(dateX + 8f, y + 4f);
			DateTimeTitle.Size = new Vector2(colW - 16f, 18f);
			DateCaption.Location = new Vector2(dateX + 8f, y + 26f);
			DateCaption.Size = new Vector2(colW - 16f, 18f);
			DateValue.Location = new Vector2(dateX + 8f, y + 44f);
			DateValue.Size = new Vector2(colW - 16f, 18f);
			TimeCaption.Location = new Vector2(dateX + 8f, y + 64f);
			TimeCaption.Size = new Vector2(colW - 16f, 18f);
			// Second value row shares the panel bottom inset.
			TimeValue.Location = new Vector2(dateX + 8f, y + 82f);
			TimeValue.Size = new Vector2(colW - 16f, 18f);
			y += conditionsH + 10f;

			ScoreHeader.Location = new Vector2(x, y);
			ScoreHeader.Size = new Vector2(w, 22f);
			y += 26f;

			// Rating panel: caption/value rows left, colour swatch + description right.
			const float ratingH = 96f;
			RatingPanel.Location = new Vector2(x, y);
			RatingPanel.Size = new Vector2(w, ratingH);
			PlaceRow(ModeCaption, ModeValue, x, y, 8f);
			PlaceRow(AchievedCaption, AchievedValue, x, y, 28f);
			PlaceRow(MaximumCaption, MaximumValue, x, y, 48f);
			PlaceRow(RatioCaption, RatioValue, x, y, 68f);
			RatingColor.Location = new Vector2(x + 348f, y + 8f);
			RatingColor.Size = new Vector2(56f, 32f);
			RatingDescription.Location = new Vector2(x + 412f, y + 8f);
			RatingDescription.Size = new Vector2(Math.Max(80f, w - 424f), ratingH - 16f);
			y += ratingH + 10f;

			ScoreLogTitle.Location = new Vector2(x, y);
			ScoreLogTitle.Size = new Vector2(w, 20f);
			y += 24f;

			const float controlsH = 30f;
			const float blackBoxH = 22f + 8f + 30f;
			float tableH = Math.Max(70f, (float)Size.Y - margin - y - controlsH - 8f - blackBoxH);
			ScoreTable.Location = new Vector2(x, y);
			ScoreTable.Size = new Vector2(w, tableH);
			y += tableH + 8f;

			PenaltiesCheck.AutoSize();
			PenaltiesCheck.Location = new Vector2(x, y + 3f);
			ScoreExportButton.Location = new Vector2(x + w - 150f, y);
			ScoreExportButton.Size = new Vector2(150f, 28f);
			y += controlsH + 8f;

			BlackBoxHeader.Location = new Vector2(x, y);
			BlackBoxHeader.Size = new Vector2(w, 22f);
			y += 30f;
			BlackBoxFormatLabel.Location = new Vector2(x, y + 4f);
			BlackBoxFormatLabel.Size = new Vector2(130f, 20f);
			BlackBoxFormatDropdown.Location = new Vector2(x + 138f, y);
			BlackBoxFormatDropdown.Size = new Vector2(180f, 24f);
			BlackBoxExportButton.Location = new Vector2(x + 326f, y);
			BlackBoxExportButton.Size = new Vector2(150f, 28f);

			base.PerformLayout();
		}

		private static void PlaceGroup(GLPanel panel, GLLabel title, GLLabel caption, GLLabel value, float x, float y, float w, float h)
		{
			panel.Location = new Vector2(x, y);
			panel.Size = new Vector2(w, h);
			title.Location = new Vector2(x + 8f, y + 4f);
			title.Size = new Vector2(w - 16f, 18f);
			caption.Location = new Vector2(x + 8f, y + 26f);
			caption.Size = new Vector2(w - 16f, 18f);
			value.Location = new Vector2(x + 8f, y + 44f);
			value.Size = new Vector2(w - 16f, 18f);
		}

		private static void PlaceRow(GLLabel caption, GLLabel value, float panelX, float panelY, float rowY)
		{
			caption.Location = new Vector2(panelX + 8f, panelY + rowY);
			caption.Size = new Vector2(170f, 18f);
			value.Location = new Vector2(panelX + 186f, panelY + rowY);
			value.Size = new Vector2(150f, 18f);
		}
	}
}
