using System;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Composed package-management page prefab: installed-package list,
	/// install wizard, please-wait, success, dependency/version error,
	/// uninstall result, dependency-picker and package-creation panels.
	/// The host owns all state/flow and toggles sub-panels via
	/// <see cref="ShowPanel"/>; this prefab owns layout only.
	/// Pure container composition: MarginContainer root -> VBox (title + the
	/// active sub-panel, which is itself a VBox/HBox composition). Tables and
	/// text boxes expand; button rows are HBoxes with expanding spacers.
	/// </summary>
	public class GLPackagesPanel : GLMarginContainer
	{
		public readonly GLLabel Title;

		public readonly GLVBoxContainer ListPanel;
		public readonly GLLabel InstalledLabel;
		public readonly GLLabel TypeLabel;
		public readonly GLDropdown TypeDropdown;
		public readonly GLTableView PackagesTable;
		public readonly GLButton InstallButton;
		public readonly GLButton UninstallButton;
		public readonly GLButton CreateButton;

		public readonly GLVBoxContainer InstallPanel;
		public readonly GLLabel InstallHeader;
		public readonly GLLabel InstallText;
		public readonly GLTextureRect PackageImage;
		public readonly GLLabel NameLabel;
		public readonly GLTextField NameField;
		public readonly GLLabel AuthorLabel;
		public readonly GLTextField AuthorField;
		public readonly GLLabel VersionLabel;
		public readonly GLTextField VersionField;
		public readonly GLLabel WebsiteLabel;
		public readonly GLButton WebsiteButton;
		public readonly GLLabel DescriptionLabel;
		public readonly GLMultilineTextbox DescriptionBox;
		public readonly GLButton SelectButton;
		public readonly GLButton Back2Button;
		public readonly GLButton NextButton;

		public readonly GLVBoxContainer PleaseWaitPanel;
		public readonly GLTextureRect ProcessingImage;
		public readonly GLLabel PleaseWaitLabel;
		public readonly GLLabel ProgressPercentLabel;
		public readonly GLLabel ProgressFileLabel;

		public readonly GLVBoxContainer SuccessPanel;
		public readonly GLLabel InstallSuccessHeader;
		public readonly GLLabel InstallSuccessLabel;
		public readonly GLLabel ListFilesInstalledLabel;
		public readonly GLMultilineTextbox FilesInstalledBox;
		public readonly GLButton InstallFinishButton;

		public readonly GLVBoxContainer DependencyErrorPanel;
		public readonly GLLabel DependencyErrorHeader;
		public readonly GLLabel MissingText1;
		public readonly GLLabel MissingText2;
		public readonly GLTableView DependenciesTable;
		public readonly GLButton ProceedAnywayButton;
		public readonly GLButton AbortButton;

		public readonly GLVBoxContainer VersionErrorPanel;
		public readonly GLLabel VersionErrorHeader;
		public readonly GLLabel VersionErrorLabel;
		public readonly GLLabel CurrentVersionLabel;
		public readonly GLLabel CurrentVersionNumberLabel;
		public readonly GLLabel NewVersionLabel;
		public readonly GLLabel NewVersionNumberLabel;
		public readonly GLLabel BrokenDependenciesLabel;
		public readonly GLTableView BrokenTable;
		public readonly GLLabel VersionActionTitle;
		public readonly GLRadioButton OverwriteRadio;
		public readonly GLRadioButton ReplaceRadio;
		public readonly GLButton ProceedAnyway1Button;
		public readonly GLButton CancelButton;

		public readonly GLVBoxContainer UninstallResultPanel;
		public readonly GLLabel UninstallSuccessHeader;
		public readonly GLLabel UninstallSuccessLabel;
		public readonly GLLabel UninstallLogLabel;
		public readonly GLMultilineTextbox UninstallResultBox;
		public readonly GLButton UninstallFinishButton;

		public readonly GLVBoxContainer DependsAddPanel;
		public readonly GLLabel DependenciesHeader;
		public readonly GLLabel NoDependencyReminderLabel;
		public readonly GLLabel InstalledDependenciesLabel;
		public readonly GLLabel DependencyTypeLabel;
		public readonly GLDropdown DependencyTypeDropdown;
		public readonly GLTableView AvailableTable;
		public readonly GLLabel SelectedDependenciesLabel;
		public readonly GLTableView SelectedTable;
		public readonly GLButton DependsButton;
		public readonly GLButton RecommendsButton;
		public readonly GLButton RemoveDependencyButton;
		public readonly GLButton BackButton;
		public readonly GLButton CreatePackageButton;

		public readonly GLVBoxContainer CreatePanel;
		public readonly GLLabel CreationHeader;
		public readonly GLLabel PackageTypeLabel;
		public readonly GLRadioButton Q2RouteRadio;
		public readonly GLRadioButton Q2TrainRadio;
		public readonly GLRadioButton Q2OtherRadio;
		public readonly GLLabel ReplaceQuestionLabel;
		public readonly GLRadioButton Q1YesRadio;
		public readonly GLRadioButton Q1NoRadio;
		public readonly GLVBoxContainer ReplaceBox;
		public readonly GLLabel ReplaceLabel;
		public readonly GLTableView ReplaceTable;
		public readonly GLButton ReplaceSelectButton;
		public readonly GLVBoxContainer NewPackageBox;
		public readonly GLLabel NewGUIDLabel;
		public readonly GLTextField GUIDField;
		public readonly GLLabel SelectFilesLabel;
		public readonly GLMultilineTextbox FilesToPackageBox;
		public readonly GLButton AddItemsButton;
		public readonly GLButton ClearSelectionButton;
		public readonly GLLabel DependanciesNextStepLabel;
		public readonly GLLabel SaveAsLabel;
		public readonly GLTextField FileNameField;
		public readonly GLButton SaveFileButton;
		public readonly GLButton CreateProceedButton;
		public readonly GLButton Cancel2Button;

		private readonly GLContainer[] panels;

		public GLPackagesPanel(BaseRenderer renderer) : base(renderer)
		{
			MarginLeft = 12f;
			MarginTop = 12f;
			MarginRight = 12f;
			MarginBottom = 12f;
			Size = new Vector2(800, 620);

			GLVBoxContainer column = GLUI.Column(renderer, 6f);
			column.Name = "Column";
			AddChild(column);

			Title = GLUI.Label(renderer, string.Empty);
			Title.TextColor = GLTheme.Accent;
			Title.Size = new Vector2(800, 26);
			Title.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(Title);

			// List panel
			ListPanel = SubPanel(renderer, "ListPanel");
			column.AddChild(ListPanel);
			GLHBoxContainer listTop = GLUI.Row(renderer, 8f);
			ListPanel.AddChild(listTop);
			InstalledLabel = GLUI.Heading(renderer, string.Empty);
			InstalledLabel.Size = new Vector2(220, 20);
			InstalledLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			listTop.AddChild(InstalledLabel);
			listTop.AddChild(ExpandingSpacer(renderer));
			TypeLabel = GLUI.Caption(renderer, string.Empty);
			TypeLabel.Size = new Vector2(80, 20);
			TypeLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			listTop.AddChild(TypeLabel);
			TypeDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			TypeDropdown.Size = new Vector2(204, 26);
			listTop.AddChild(TypeDropdown);
			PackagesTable = GLUI.Table(renderer, 600, 300);
			PackagesTable.CustomMinimumSize = new Vector2(0.0, 100.0);
			PackagesTable.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(PackagesTable);
			ListPanel.AddChild(PackagesTable);
			GLHBoxContainer listBottom = GLUI.Row(renderer, 12f);
			ListPanel.AddChild(listBottom);
			InstallButton = FixedButton(renderer, listBottom, 150, 30);
			UninstallButton = FixedButton(renderer, listBottom, 150, 30);
			listBottom.AddChild(ExpandingSpacer(renderer));
			CreateButton = FixedButton(renderer, listBottom, 150, 30);

			// Install panel
			InstallPanel = SubPanel(renderer, "InstallPanel");
			column.AddChild(InstallPanel);
			InstallHeader = GLUI.Heading(renderer, string.Empty);
			HeaderLabel(InstallPanel, InstallHeader, 28);
			InstallText = GLUI.ValueLabel(renderer, string.Empty);
			InstallText.Size = new Vector2(800, 44);
			InstallText.SizeFlagsHorizontal = GLSizeFlags.Fill;
			InstallPanel.AddChild(InstallText);
			GLHBoxContainer installMiddle = GLUI.Row(renderer, 18f);
			installMiddle.SizeFlagsHorizontal = GLSizeFlags.Fill;
			InstallPanel.AddChild(installMiddle);
			PackageImage = new GLTextureRect(renderer) { Size = new Vector2(150, 150), ExpandMode = GLTextureExpandMode.IgnoreSize, CustomMinimumSize = new Vector2(150.0, 150.0) };
			installMiddle.AddChild(PackageImage);
			GLVBoxContainer fieldsColumn = GLUI.Column(renderer, 4f);
			GLUI.ExpandHorizontal(fieldsColumn);
			installMiddle.AddChild(fieldsColumn);
			NameLabel = GLUI.Caption(renderer, string.Empty);
			NameField = GLUI.TextField(renderer, string.Empty, 260);
			FieldRow(fieldsColumn, NameLabel, NameField);
			AuthorLabel = GLUI.Caption(renderer, string.Empty);
			AuthorField = GLUI.TextField(renderer, string.Empty, 260);
			FieldRow(fieldsColumn, AuthorLabel, AuthorField);
			VersionLabel = GLUI.Caption(renderer, string.Empty);
			VersionField = GLUI.TextField(renderer, string.Empty, 260);
			FieldRow(fieldsColumn, VersionLabel, VersionField);
			GLHBoxContainer websiteRow = GLUI.Row(renderer, 8f);
			fieldsColumn.AddChild(websiteRow);
			WebsiteLabel = GLUI.Caption(renderer, string.Empty);
			WebsiteLabel.Size = new Vector2(80, 20);
			WebsiteLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			websiteRow.AddChild(WebsiteLabel);
			WebsiteButton = GLUI.Button(renderer, string.Empty, null);
			WebsiteButton.Size = new Vector2(150, 28);
			GLUI.ExpandHorizontal(WebsiteButton);
			websiteRow.AddChild(WebsiteButton);
			DescriptionLabel = GLUI.Caption(renderer, string.Empty);
			DescriptionLabel.Size = new Vector2(120, 20);
			DescriptionLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			InstallPanel.AddChild(DescriptionLabel);
			DescriptionBox = new GLMultilineTextbox(renderer);
			DescriptionBox.CustomMinimumSize = new Vector2(0.0, 60.0);
			DescriptionBox.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(DescriptionBox);
			InstallPanel.AddChild(DescriptionBox);
			GLHBoxContainer installBottom = GLUI.Row(renderer, 12f);
			InstallPanel.AddChild(installBottom);
			Back2Button = FixedButton(renderer, installBottom, 130, 30);
			SelectButton = FixedButton(renderer, installBottom, 180, 30);
			installBottom.AddChild(ExpandingSpacer(renderer));
			NextButton = FixedButton(renderer, installBottom, 130, 30);

			// Please-wait panel
			PleaseWaitPanel = SubPanel(renderer, "PleaseWaitPanel");
			column.AddChild(PleaseWaitPanel);
			PleaseWaitPanel.AddChild(GLUI.Spacer(renderer, 1, 30));
			GLCenterContainer processingCenter = new GLCenterContainer(renderer);
			processingCenter.SizeFlagsHorizontal = GLSizeFlags.Fill;
			processingCenter.CustomMinimumSize = new Vector2(0.0, 120.0);
			PleaseWaitPanel.AddChild(processingCenter);
			ProcessingImage = new GLTextureRect(renderer) { Size = new Vector2(120, 120), ExpandMode = GLTextureExpandMode.IgnoreSize, CustomMinimumSize = new Vector2(120.0, 120.0) };
			processingCenter.AddChild(ProcessingImage);
			PleaseWaitLabel = GLUI.Heading(renderer, string.Empty);
			PleaseWaitLabel.Alignment = TextAlignment.Center;
			HeaderLabel(PleaseWaitPanel, PleaseWaitLabel, 28);
			ProgressPercentLabel = GLUI.ValueLabel(renderer, string.Empty);
			ProgressPercentLabel.Alignment = TextAlignment.Center;
			ProgressPercentLabel.Size = new Vector2(800, 24);
			ProgressPercentLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			PleaseWaitPanel.AddChild(ProgressPercentLabel);
			ProgressFileLabel = GLUI.ValueLabel(renderer, string.Empty);
			ProgressFileLabel.Alignment = TextAlignment.Center;
			ProgressFileLabel.Size = new Vector2(800, 44);
			ProgressFileLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			PleaseWaitPanel.AddChild(ProgressFileLabel);

			// Success panel
			SuccessPanel = SubPanel(renderer, "SuccessPanel");
			column.AddChild(SuccessPanel);
			InstallSuccessHeader = GLUI.Heading(renderer, string.Empty);
			HeaderLabel(SuccessPanel, InstallSuccessHeader, 28);
			InstallSuccessLabel = GLUI.ValueLabel(renderer, string.Empty);
			RowLabel(SuccessPanel, InstallSuccessLabel, 22);
			ListFilesInstalledLabel = GLUI.Caption(renderer, string.Empty);
			RowLabel(SuccessPanel, ListFilesInstalledLabel, 20);
			FilesInstalledBox = new GLMultilineTextbox(renderer) { ReadOnly = true };
			FilesInstalledBox.CustomMinimumSize = new Vector2(0.0, 80.0);
			FilesInstalledBox.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(FilesInstalledBox);
			SuccessPanel.AddChild(FilesInstalledBox);
			GLHBoxContainer successBottom = GLUI.Row(renderer, 12f);
			SuccessPanel.AddChild(successBottom);
			successBottom.AddChild(ExpandingSpacer(renderer));
			InstallFinishButton = FixedButton(renderer, successBottom, 150, 30);

			// Dependency error panel
			DependencyErrorPanel = SubPanel(renderer, "DependencyErrorPanel");
			column.AddChild(DependencyErrorPanel);
			DependencyErrorHeader = GLUI.Heading(renderer, string.Empty);
			HeaderLabel(DependencyErrorPanel, DependencyErrorHeader, 28);
			MissingText1 = GLUI.ValueLabel(renderer, string.Empty);
			MissingText1.Size = new Vector2(800, 40);
			MissingText1.SizeFlagsHorizontal = GLSizeFlags.Fill;
			DependencyErrorPanel.AddChild(MissingText1);
			MissingText2 = GLUI.Caption(renderer, string.Empty);
			RowLabel(DependencyErrorPanel, MissingText2, 20);
			DependenciesTable = GLUI.Table(renderer, 600, 240);
			DependenciesTable.CustomMinimumSize = new Vector2(0.0, 100.0);
			DependenciesTable.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(DependenciesTable);
			DependencyErrorPanel.AddChild(DependenciesTable);
			GLHBoxContainer depErrorBottom = GLUI.Row(renderer, 12f);
			DependencyErrorPanel.AddChild(depErrorBottom);
			ProceedAnywayButton = FixedButton(renderer, depErrorBottom, 150, 30);
			depErrorBottom.AddChild(ExpandingSpacer(renderer));
			AbortButton = FixedButton(renderer, depErrorBottom, 150, 30);

			// Version error panel
			VersionErrorPanel = SubPanel(renderer, "VersionErrorPanel");
			column.AddChild(VersionErrorPanel);
			VersionErrorHeader = GLUI.Heading(renderer, string.Empty);
			HeaderLabel(VersionErrorPanel, VersionErrorHeader, 28);
			VersionErrorLabel = GLUI.ValueLabel(renderer, string.Empty);
			RowLabel(VersionErrorPanel, VersionErrorLabel, 22);
			CurrentVersionLabel = GLUI.Caption(renderer, string.Empty);
			CurrentVersionNumberLabel = GLUI.ValueLabel(renderer, string.Empty);
			CaptionValueRow(VersionErrorPanel, CurrentVersionLabel, CurrentVersionNumberLabel);
			NewVersionLabel = GLUI.Caption(renderer, string.Empty);
			NewVersionNumberLabel = GLUI.ValueLabel(renderer, string.Empty);
			CaptionValueRow(VersionErrorPanel, NewVersionLabel, NewVersionNumberLabel);
			BrokenDependenciesLabel = GLUI.Caption(renderer, string.Empty);
			RowLabel(VersionErrorPanel, BrokenDependenciesLabel, 20);
			BrokenTable = GLUI.Table(renderer, 600, 120);
			BrokenTable.Size = new Vector2(600, 110);
			BrokenTable.CustomMinimumSize = new Vector2(0.0, 110.0);
			BrokenTable.SizeFlagsHorizontal = GLSizeFlags.Fill;
			VersionErrorPanel.AddChild(BrokenTable);
			VersionActionTitle = GLUI.Caption(renderer, string.Empty);
			RowLabel(VersionErrorPanel, VersionActionTitle, 20);
			GLHBoxContainer versionRadioRow = GLUI.Row(renderer, 8f);
			VersionErrorPanel.AddChild(versionRadioRow);
			OverwriteRadio = GLUI.RadioButton(renderer, string.Empty, "versionaction", false);
			OverwriteRadio.Size = new Vector2(220, 24);
			versionRadioRow.AddChild(OverwriteRadio);
			ReplaceRadio = GLUI.RadioButton(renderer, string.Empty, "versionaction", false);
			ReplaceRadio.Size = new Vector2(220, 24);
			versionRadioRow.AddChild(ReplaceRadio);
			GLSpacer versionSpacer = GLUI.Spacer(renderer, 1, 1);
			GLUI.ExpandVertical(versionSpacer);
			VersionErrorPanel.AddChild(versionSpacer);
			GLHBoxContainer versionBottom = GLUI.Row(renderer, 12f);
			VersionErrorPanel.AddChild(versionBottom);
			ProceedAnyway1Button = FixedButton(renderer, versionBottom, 150, 30);
			versionBottom.AddChild(ExpandingSpacer(renderer));
			CancelButton = FixedButton(renderer, versionBottom, 150, 30);

			// Uninstall result panel
			UninstallResultPanel = SubPanel(renderer, "UninstallResultPanel");
			column.AddChild(UninstallResultPanel);
			UninstallSuccessHeader = GLUI.Heading(renderer, string.Empty);
			HeaderLabel(UninstallResultPanel, UninstallSuccessHeader, 28);
			UninstallSuccessLabel = GLUI.ValueLabel(renderer, string.Empty);
			RowLabel(UninstallResultPanel, UninstallSuccessLabel, 22);
			UninstallLogLabel = GLUI.Caption(renderer, string.Empty);
			RowLabel(UninstallResultPanel, UninstallLogLabel, 20);
			UninstallResultBox = new GLMultilineTextbox(renderer) { ReadOnly = true };
			UninstallResultBox.CustomMinimumSize = new Vector2(0.0, 80.0);
			UninstallResultBox.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(UninstallResultBox);
			UninstallResultPanel.AddChild(UninstallResultBox);
			GLHBoxContainer uninstallBottom = GLUI.Row(renderer, 12f);
			UninstallResultPanel.AddChild(uninstallBottom);
			uninstallBottom.AddChild(ExpandingSpacer(renderer));
			UninstallFinishButton = FixedButton(renderer, uninstallBottom, 150, 30);

			// Dependency picker panel
			DependsAddPanel = SubPanel(renderer, "DependsAddPanel");
			column.AddChild(DependsAddPanel);
			DependenciesHeader = GLUI.Heading(renderer, string.Empty);
			HeaderLabel(DependsAddPanel, DependenciesHeader, 28);
			NoDependencyReminderLabel = GLUI.Caption(renderer, string.Empty);
			RowLabel(DependsAddPanel, NoDependencyReminderLabel, 20);
			GLHBoxContainer dependsColumns = GLUI.Row(renderer, 12f);
			dependsColumns.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(dependsColumns);
			DependsAddPanel.AddChild(dependsColumns);

			GLVBoxContainer leftColumn = GLUI.Column(renderer, 6f);
			leftColumn.SizeFlagsVertical = GLSizeFlags.Fill;
			GLUI.ExpandHorizontal(leftColumn);
			dependsColumns.AddChild(leftColumn);
			InstalledDependenciesLabel = GLUI.Caption(renderer, string.Empty);
			RowLabel(leftColumn, InstalledDependenciesLabel, 20);
			GLHBoxContainer typeRow = GLUI.Row(renderer, 6f);
			leftColumn.AddChild(typeRow);
			DependencyTypeLabel = GLUI.Caption(renderer, string.Empty);
			DependencyTypeLabel.Size = new Vector2(80, 20);
			DependencyTypeLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			typeRow.AddChild(DependencyTypeLabel);
			DependencyTypeDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			DependencyTypeDropdown.Size = new Vector2(120, 26);
			GLUI.ExpandHorizontal(DependencyTypeDropdown);
			typeRow.AddChild(DependencyTypeDropdown);
			AvailableTable = GLUI.Table(renderer, 300, 260);
			AvailableTable.CustomMinimumSize = new Vector2(0.0, 100.0);
			AvailableTable.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(AvailableTable);
			leftColumn.AddChild(AvailableTable);

			GLVBoxContainer midColumn = GLUI.Column(renderer, 8f);
			midColumn.CustomMinimumSize = new Vector2(150.0, 0.0);
			midColumn.Size = new Vector2(150, 300);
			midColumn.AddChild(GLUI.Spacer(renderer, 1, 54));
			DependsButton = GLUI.Button(renderer, string.Empty, null);
			DependsButton.Size = new Vector2(150, 30);
			midColumn.AddChild(DependsButton);
			RecommendsButton = GLUI.Button(renderer, string.Empty, null);
			RecommendsButton.Size = new Vector2(150, 30);
			midColumn.AddChild(RecommendsButton);
			RemoveDependencyButton = GLUI.Button(renderer, string.Empty, null);
			RemoveDependencyButton.Size = new Vector2(150, 30);
			midColumn.AddChild(RemoveDependencyButton);
			dependsColumns.AddChild(midColumn);

			GLVBoxContainer rightColumn = GLUI.Column(renderer, 6f);
			rightColumn.SizeFlagsVertical = GLSizeFlags.Fill;
			GLUI.ExpandHorizontal(rightColumn);
			dependsColumns.AddChild(rightColumn);
			SelectedDependenciesLabel = GLUI.Caption(renderer, string.Empty);
			RowLabel(rightColumn, SelectedDependenciesLabel, 20);
			SelectedTable = GLUI.Table(renderer, 300, 260);
			SelectedTable.CustomMinimumSize = new Vector2(0.0, 100.0);
			SelectedTable.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(SelectedTable);
			rightColumn.AddChild(SelectedTable);

			GLHBoxContainer dependsBottom = GLUI.Row(renderer, 12f);
			DependsAddPanel.AddChild(dependsBottom);
			BackButton = FixedButton(renderer, dependsBottom, 130, 30);
			dependsBottom.AddChild(ExpandingSpacer(renderer));
			CreatePackageButton = FixedButton(renderer, dependsBottom, 170, 30);

			// Create panel
			CreatePanel = SubPanel(renderer, "CreatePanel");
			column.AddChild(CreatePanel);
			CreationHeader = GLUI.Heading(renderer, string.Empty);
			HeaderLabel(CreatePanel, CreationHeader, 28);
			GLHBoxContainer packageTypeRow = GLUI.Row(renderer, 8f);
			CreatePanel.AddChild(packageTypeRow);
			PackageTypeLabel = GLUI.Caption(renderer, string.Empty);
			PackageTypeLabel.Size = new Vector2(170, 20);
			PackageTypeLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			packageTypeRow.AddChild(PackageTypeLabel);
			Q2RouteRadio = RadioWithSize(renderer, packageTypeRow, "q2", 150);
			Q2TrainRadio = RadioWithSize(renderer, packageTypeRow, "q2", 150);
			Q2OtherRadio = RadioWithSize(renderer, packageTypeRow, "q2", 150);
			GLHBoxContainer replaceQuestionRow = GLUI.Row(renderer, 8f);
			CreatePanel.AddChild(replaceQuestionRow);
			ReplaceQuestionLabel = GLUI.Caption(renderer, string.Empty);
			ReplaceQuestionLabel.Size = new Vector2(260, 20);
			ReplaceQuestionLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			replaceQuestionRow.AddChild(ReplaceQuestionLabel);
			Q1YesRadio = RadioWithSize(renderer, replaceQuestionRow, "q1", 130);
			Q1NoRadio = RadioWithSize(renderer, replaceQuestionRow, "q1", 130);

			ReplaceBox = SubBox(renderer, "ReplaceBox");
			CreatePanel.AddChild(ReplaceBox);
			ReplaceLabel = GLUI.Caption(renderer, string.Empty);
			RowLabel(ReplaceBox, ReplaceLabel, 20);
			ReplaceTable = GLUI.Table(renderer, 600, 130);
			ReplaceTable.CustomMinimumSize = new Vector2(0.0, 60.0);
			ReplaceTable.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(ReplaceTable);
			ReplaceBox.AddChild(ReplaceTable);
			GLHBoxContainer replaceBottom = GLUI.Row(renderer, 8f);
			ReplaceBox.AddChild(replaceBottom);
			replaceBottom.AddChild(ExpandingSpacer(renderer));
			ReplaceSelectButton = FixedButton(renderer, replaceBottom, 150, 28);

			NewPackageBox = SubBox(renderer, "NewPackageBox");
			NewPackageBox.IsVisible = false;
			CreatePanel.AddChild(NewPackageBox);
			GLHBoxContainer guidRow = GLUI.Row(renderer, 8f);
			NewPackageBox.AddChild(guidRow);
			NewGUIDLabel = GLUI.Caption(renderer, string.Empty);
			NewGUIDLabel.Size = new Vector2(110, 20);
			NewGUIDLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			guidRow.AddChild(NewGUIDLabel);
			GUIDField = GLUI.TextField(renderer, string.Empty, 300);
			GUIDField.Size = new Vector2(320, 26);
			guidRow.AddChild(GUIDField);
			SelectFilesLabel = GLUI.Caption(renderer, string.Empty);
			RowLabel(NewPackageBox, SelectFilesLabel, 20);
			FilesToPackageBox = new GLMultilineTextbox(renderer) { ReadOnly = true };
			FilesToPackageBox.CustomMinimumSize = new Vector2(0.0, 50.0);
			FilesToPackageBox.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(FilesToPackageBox);
			NewPackageBox.AddChild(FilesToPackageBox);
			GLHBoxContainer filesButtons = GLUI.Row(renderer, 8f);
			NewPackageBox.AddChild(filesButtons);
			AddItemsButton = FixedButton(renderer, filesButtons, 170, 28);
			ClearSelectionButton = FixedButton(renderer, filesButtons, 190, 28);

			DependanciesNextStepLabel = GLUI.Caption(renderer, string.Empty);
			RowLabel(CreatePanel, DependanciesNextStepLabel, 20);
			GLHBoxContainer saveAsRow = GLUI.Row(renderer, 8f);
			CreatePanel.AddChild(saveAsRow);
			SaveAsLabel = GLUI.Caption(renderer, string.Empty);
			SaveAsLabel.Size = new Vector2(90, 20);
			SaveAsLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			saveAsRow.AddChild(SaveAsLabel);
			FileNameField = GLUI.TextField(renderer, string.Empty, 320);
			FileNameField.Size = new Vector2(200, 26);
			GLUI.ExpandHorizontal(FileNameField);
			saveAsRow.AddChild(FileNameField);
			SaveFileButton = FixedButton(renderer, saveAsRow, 150, 28);
			GLSpacer createSpacer = GLUI.Spacer(renderer, 1, 1);
			GLUI.ExpandVertical(createSpacer);
			CreatePanel.AddChild(createSpacer);
			GLHBoxContainer createBottom = GLUI.Row(renderer, 12f);
			CreatePanel.AddChild(createBottom);
			Cancel2Button = FixedButton(renderer, createBottom, 130, 30);
			createBottom.AddChild(ExpandingSpacer(renderer));
			CreateProceedButton = FixedButton(renderer, createBottom, 130, 30);

			panels = new GLContainer[] { ListPanel, InstallPanel, PleaseWaitPanel, SuccessPanel, DependencyErrorPanel, VersionErrorPanel, UninstallResultPanel, DependsAddPanel, CreatePanel };
			ShowPanel(ListPanel);
		}

		/// <summary>A sub-panel: themed VBox filling the column area below the title.</summary>
		private static GLVBoxContainer SubPanel(BaseRenderer renderer, string name)
		{
			GLVBoxContainer panel = GLUI.Column(renderer, 6f);
			panel.Name = name;
			panel.DrawBackground = true;
			panel.SetThemeBackground(() => GLTheme.PanelBackground);
			panel.HoverColor = new OpenBveApi.Colors.Color128(0f, 0f, 0f, 0f);
			panel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(panel);
			return panel;
		}

		/// <summary>A fixed-height (190) inner box of the create panel, with padding.</summary>
		private static GLVBoxContainer SubBox(BaseRenderer renderer, string name)
		{
			GLVBoxContainer box = GLUI.Column(renderer, 4f);
			box.Name = name;
			box.Padding = 8f;
			box.CustomMinimumSize = new Vector2(0.0, 190.0);
			box.SizeFlagsHorizontal = GLSizeFlags.Fill;
			return box;
		}

		private static GLSpacer ExpandingSpacer(BaseRenderer renderer)
		{
			GLSpacer spacer = GLUI.Spacer(renderer, 1, 1);
			GLUI.ExpandHorizontal(spacer);
			return spacer;
		}

		private static GLButton FixedButton(BaseRenderer renderer, GLHBoxContainer row, float width, float height)
		{
			GLButton button = GLUI.Button(renderer, string.Empty, null);
			button.Size = new Vector2(width, height);
			row.AddChild(button);
			return button;
		}

		private static GLRadioButton RadioWithSize(BaseRenderer renderer, GLHBoxContainer row, string group, float width)
		{
			GLRadioButton radio = GLUI.RadioButton(renderer, string.Empty, group, false);
			radio.Size = new Vector2(width, 24);
			row.AddChild(radio);
			return radio;
		}

		private static void HeaderLabel(GLContainer parent, GLLabel label, float height)
		{
			label.Size = new Vector2(800, height);
			label.SizeFlagsHorizontal = GLSizeFlags.Fill;
			parent.AddChild(label);
		}

		private static void RowLabel(GLContainer parent, GLLabel label, float height)
		{
			label.Size = new Vector2(800, height);
			label.SizeFlagsHorizontal = GLSizeFlags.Fill;
			parent.AddChild(label);
		}

		private static void FieldRow(GLVBoxContainer column, GLLabel label, GLTextField field)
		{
			GLHBoxContainer row = GLUI.Row(column.Renderer, 8f);
			label.Size = new Vector2(80, 20);
			label.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			row.AddChild(label);
			field.Size = new Vector2(200, 26);
			GLUI.ExpandHorizontal(field);
			row.AddChild(field);
			column.AddChild(row);
		}

		private static void CaptionValueRow(GLVBoxContainer parent, GLLabel caption, GLLabel value)
		{
			GLHBoxContainer row = GLUI.Row(parent.Renderer, 8f);
			caption.Size = new Vector2(170, 20);
			row.AddChild(caption);
			value.Size = new Vector2(200, 20);
			row.AddChild(value);
			parent.AddChild(row);
		}

		/// <summary>Hides every sub-panel except the given one.</summary>
		public void ShowPanel(GLContainer panel)
		{
			for (int i = 0; i < panels.Length; i++)
			{
				panels[i].IsVisible = panels[i] == panel;
			}
			QueueSort();
		}

		public void HideAllPanels()
		{
			for (int i = 0; i < panels.Length; i++)
			{
				panels[i].IsVisible = false;
			}
			QueueSort();
		}
	}
}
