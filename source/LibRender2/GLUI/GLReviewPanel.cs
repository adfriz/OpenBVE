using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Composed review-page prefab: last-game conditions (route/train/datetime),
	/// score rating, score log table and black-box export row. The host sets
	/// all texts/values and wires button/check events.
	/// Pure container composition: this panel is a MarginContainer whose single
	/// child is a VBox (headers, group PanelContainers, rating panel, expanding
	/// table, button rows). Column widths/heights come from size flags,
	/// custom minimum/maximum sizes and stretch ratios - no custom layout code.
	/// </summary>
	public class GLReviewPanel : GLMarginContainer
	{
		public readonly GLLabel Title;
		public readonly GLSectionHeader ConditionsHeader;
		public readonly GLPanelContainer RoutePanel;
		public readonly GLLabel RouteTitle;
		public readonly GLLabel RouteCaption;
		public readonly GLLabel RouteValue;
		public readonly GLPanelContainer TrainPanel;
		public readonly GLLabel TrainTitle;
		public readonly GLLabel TrainCaption;
		public readonly GLLabel TrainValue;
		public readonly GLPanelContainer DateTimePanel;
		public readonly GLLabel DateTimeTitle;
		public readonly GLLabel DateCaption;
		public readonly GLLabel DateValue;
		public readonly GLLabel TimeCaption;
		public readonly GLLabel TimeValue;
		public readonly GLSectionHeader ScoreHeader;
		public readonly GLPanelContainer RatingPanel;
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
			MarginLeft = 12f;
			MarginTop = 12f;
			MarginRight = 12f;
			MarginBottom = 12f;
			Size = new Vector2(800, 600);

			GLVBoxContainer column = GLUI.Column(renderer, 4f);
			column.Name = "Column";
			AddChild(column);

			Title = GLUI.Label(renderer, string.Empty);
			Title.TextColor = GLTheme.Accent;
			Title.Size = new Vector2(800, 26);
			Title.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(Title);

			ConditionsHeader = GLUI.Section(renderer, string.Empty);
			ConditionsHeader.Size = new Vector2(800, 22);
			ConditionsHeader.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(ConditionsHeader);

			GLHBoxContainer conditionsRow = GLUI.Row(renderer, 8f);
			conditionsRow.Name = "ConditionsRow";
			column.AddChild(conditionsRow);
			RoutePanel = GroupPanel(renderer, out RouteTitle, out RouteCaption, out RouteValue);
			conditionsRow.AddChild(RoutePanel);
			TrainPanel = GroupPanel(renderer, out TrainTitle, out TrainCaption, out TrainValue);
			conditionsRow.AddChild(TrainPanel);

			DateTimePanel = new GLPanelContainer(renderer) { BorderThickness = 1f, Padding = 0f, Name = "DateTimePanel" };
			DateTimePanel.CustomMinimumSize = new Vector2(0.0, 104.0);
			DateTimePanel.CustomMaximumSize = new Vector2(360.0, 104.0);
			GLUI.ExpandHorizontal(DateTimePanel);
			DateTimePanel.SizeFlagsVertical = GLSizeFlags.Fill;
			GLMarginContainer dateMargin = PanelMargin(renderer, 8f, 4f, 8f, 4f);
			DateTimePanel.AddChild(dateMargin);
			GLVBoxContainer dateColumn = GLUI.Column(renderer, 2f);
			dateMargin.AddChild(dateColumn);
			DateTimeTitle = CaptionLabel(renderer, true);
			DateCaption = CaptionLabel(renderer, false);
			DateValue = ValueLabel(renderer);
			TimeCaption = CaptionLabel(renderer, false);
			TimeValue = ValueLabel(renderer);
			foreach (GLLabel label in new[] { DateTimeTitle, DateCaption, DateValue, TimeCaption, TimeValue })
			{
				label.Size = new Vector2(300, 18);
				label.SizeFlagsHorizontal = GLSizeFlags.Fill;
				dateColumn.AddChild(label);
			}
			conditionsRow.AddChild(DateTimePanel);

			column.AddChild(GLUI.Spacer(renderer, 1f, 6f));

			ScoreHeader = GLUI.Section(renderer, string.Empty);
			ScoreHeader.Size = new Vector2(800, 22);
			ScoreHeader.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(ScoreHeader);

			RatingPanel = new GLPanelContainer(renderer) { BorderThickness = 1f, Padding = 0f, Name = "RatingPanel" };
			RatingPanel.CustomMinimumSize = new Vector2(0.0, 96.0);
			RatingPanel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLMarginContainer ratingMargin = PanelMargin(renderer, 8f, 9f, 8f, 9f);
			RatingPanel.AddChild(ratingMargin);
			GLHBoxContainer ratingRow = GLUI.Row(renderer, 16f);
			ratingMargin.AddChild(ratingRow);

			GLVBoxContainer ratingColumn = GLUI.Column(renderer, 2f);
			ratingColumn.CustomMinimumSize = new Vector2(328.0, 0.0);
			ratingColumn.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			ratingRow.AddChild(ratingColumn);
			ModeCaption = CaptionLabel(renderer, false);
			ModeValue = ValueLabel(renderer);
			AchievedCaption = CaptionLabel(renderer, false);
			AchievedValue = ValueLabel(renderer);
			MaximumCaption = CaptionLabel(renderer, false);
			MaximumValue = ValueLabel(renderer);
			RatioCaption = CaptionLabel(renderer, false);
			RatioValue = ValueLabel(renderer);
			AddRatingRow(ratingColumn, ModeCaption, ModeValue);
			AddRatingRow(ratingColumn, AchievedCaption, AchievedValue);
			AddRatingRow(ratingColumn, MaximumCaption, MaximumValue);
			AddRatingRow(ratingColumn, RatioCaption, RatioValue);

			RatingColor = GLUI.ColorSwatch(renderer, GLTheme.Accent);
			RatingColor.ShowLabel = false;
			RatingColor.Size = new Vector2(56, 32);
			RatingColor.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			ratingRow.AddChild(RatingColor);

			RatingDescription = new GLRichTextLabel(renderer) { BbCodeEnabled = false };
			RatingDescription.CustomMinimumSize = new Vector2(80.0, 80.0);
			RatingDescription.SizeFlagsVertical = GLSizeFlags.Fill;
			GLUI.ExpandHorizontal(RatingDescription);
			ratingRow.AddChild(RatingDescription);
			column.AddChild(RatingPanel);

		_nextColumnSpacer(column, 6f);

			ScoreLogTitle = CaptionLabel(renderer, true);
			ScoreLogTitle.Size = new Vector2(800, 20);
			ScoreLogTitle.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(ScoreLogTitle);

			ScoreTable = GLUI.Table(renderer, 600, 200);
			ScoreTable.CustomMinimumSize = new Vector2(0.0, 70.0);
			ScoreTable.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(ScoreTable);
			column.AddChild(ScoreTable);

			_nextColumnSpacer(column, 4f);

			GLHBoxContainer controlsRow = GLUI.Row(renderer, 8f);
			controlsRow.Name = "ControlsRow";
			column.AddChild(controlsRow);
			PenaltiesCheck = GLUI.CheckBox(renderer, string.Empty, false);
			PenaltiesCheck.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			controlsRow.AddChild(PenaltiesCheck);
			GLSpacer controlsSpacer = GLUI.Spacer(renderer, 1f, 1f);
			GLUI.ExpandHorizontal(controlsSpacer);
			controlsRow.AddChild(controlsSpacer);
			ScoreExportButton = GLUI.Button(renderer, string.Empty, null);
			ScoreExportButton.Size = new Vector2(150f, 28f);
			controlsRow.AddChild(ScoreExportButton);

			_nextColumnSpacer(column, 4f);

			BlackBoxHeader = GLUI.Section(renderer, string.Empty);
			BlackBoxHeader.Size = new Vector2(800, 22);
			BlackBoxHeader.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(BlackBoxHeader);

			GLHBoxContainer blackBoxRow = GLUI.Row(renderer, 8f);
			blackBoxRow.Name = "BlackBoxRow";
			column.AddChild(blackBoxRow);
			BlackBoxFormatLabel = CaptionLabel(renderer, false);
			BlackBoxFormatLabel.Size = new Vector2(130, 20);
			BlackBoxFormatLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			blackBoxRow.AddChild(BlackBoxFormatLabel);
			BlackBoxFormatDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			BlackBoxFormatDropdown.Size = new Vector2(180, 24);
			blackBoxRow.AddChild(BlackBoxFormatDropdown);
			BlackBoxExportButton = GLUI.Button(renderer, string.Empty, null);
			BlackBoxExportButton.Size = new Vector2(150f, 28f);
			blackBoxRow.AddChild(BlackBoxExportButton);
		}

		private static void _nextColumnSpacer(GLVBoxContainer column, float height)
		{
			column.AddChild(GLUI.Spacer(column.Renderer, 1f, height));
		}

		private static GLMarginContainer PanelMargin(BaseRenderer renderer, float left, float top, float right, float bottom)
		{
			return new GLMarginContainer(renderer)
			{
				MarginLeft = left, MarginTop = top, MarginRight = right, MarginBottom = bottom
			};
		}

		private static GLPanelContainer GroupPanel(BaseRenderer renderer, out GLLabel title, out GLLabel caption, out GLLabel value)
		{
			GLPanelContainer panel = new GLPanelContainer(renderer) { BorderThickness = 1f, Padding = 0f };
			panel.CustomMinimumSize = new Vector2(0.0, 104.0);
			panel.CustomMaximumSize = new Vector2(360.0, 104.0);
			GLUI.ExpandHorizontal(panel);
			panel.SizeFlagsVertical = GLSizeFlags.Fill;
			GLMarginContainer margin = PanelMargin(renderer, 8f, 4f, 8f, 4f);
			panel.AddChild(margin);
			GLVBoxContainer column = GLUI.Column(renderer, 4f);
			margin.AddChild(column);
			title = CaptionLabel(renderer, true);
			caption = CaptionLabel(renderer, false);
			value = ValueLabel(renderer);
			foreach (GLLabel label in new[] { title, caption, value })
			{
				label.Size = new Vector2(300, 18);
				label.SizeFlagsHorizontal = GLSizeFlags.Fill;
				column.AddChild(label);
			}
			return panel;
		}

		private static void AddRatingRow(GLVBoxContainer column, GLLabel caption, GLLabel value)
		{
			GLHBoxContainer row = GLUI.Row(column.Renderer, 8f);
			caption.Size = new Vector2(170, 18);
			row.AddChild(caption);
			value.Size = new Vector2(150, 18);
			row.AddChild(value);
			column.AddChild(row);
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
	}
}
