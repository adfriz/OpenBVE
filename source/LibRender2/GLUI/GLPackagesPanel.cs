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
	/// </summary>
	public class GLPackagesPanel : GLContainer
	{
		public readonly GLLabel Title;

		public readonly GLContainer ListPanel;
		public readonly GLLabel InstalledLabel;
		public readonly GLLabel TypeLabel;
		public readonly GLDropdown TypeDropdown;
		public readonly GLTableView PackagesTable;
		public readonly GLButton InstallButton;
		public readonly GLButton UninstallButton;
		public readonly GLButton CreateButton;

		public readonly GLContainer InstallPanel;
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

		public readonly GLContainer PleaseWaitPanel;
		public readonly GLTextureRect ProcessingImage;
		public readonly GLLabel PleaseWaitLabel;
		public readonly GLLabel ProgressPercentLabel;
		public readonly GLLabel ProgressFileLabel;

		public readonly GLContainer SuccessPanel;
		public readonly GLLabel InstallSuccessHeader;
		public readonly GLLabel InstallSuccessLabel;
		public readonly GLLabel ListFilesInstalledLabel;
		public readonly GLMultilineTextbox FilesInstalledBox;
		public readonly GLButton InstallFinishButton;

		public readonly GLContainer DependencyErrorPanel;
		public readonly GLLabel DependencyErrorHeader;
		public readonly GLLabel MissingText1;
		public readonly GLLabel MissingText2;
		public readonly GLTableView DependenciesTable;
		public readonly GLButton ProceedAnywayButton;
		public readonly GLButton AbortButton;

		public readonly GLContainer VersionErrorPanel;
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

		public readonly GLContainer UninstallResultPanel;
		public readonly GLLabel UninstallSuccessHeader;
		public readonly GLLabel UninstallSuccessLabel;
		public readonly GLLabel UninstallLogLabel;
		public readonly GLMultilineTextbox UninstallResultBox;
		public readonly GLButton UninstallFinishButton;

		public readonly GLContainer DependsAddPanel;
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

		public readonly GLContainer CreatePanel;
		public readonly GLLabel CreationHeader;
		public readonly GLLabel PackageTypeLabel;
		public readonly GLRadioButton Q2RouteRadio;
		public readonly GLRadioButton Q2TrainRadio;
		public readonly GLRadioButton Q2OtherRadio;
		public readonly GLLabel ReplaceQuestionLabel;
		public readonly GLRadioButton Q1YesRadio;
		public readonly GLRadioButton Q1NoRadio;
		public readonly GLContainer ReplaceBox;
		public readonly GLLabel ReplaceLabel;
		public readonly GLTableView ReplaceTable;
		public readonly GLButton ReplaceSelectButton;
		public readonly GLContainer NewPackageBox;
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
			IsVisible = true;
			Size = new Vector2(800, 620);

			Title = GLUI.Label(renderer, string.Empty);
			Title.TextColor = GLTheme.Accent;
			Children.Add(Title);

			// List panel
			ListPanel = new GLPanel(renderer);
			InstalledLabel = Heading(renderer);
			TypeLabel = Caption(renderer);
			TypeDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			PackagesTable = GLUI.Table(renderer, 600, 300);
			InstallButton = GLUI.Button(renderer, string.Empty, null);
			UninstallButton = GLUI.Button(renderer, string.Empty, null);
			CreateButton = GLUI.Button(renderer, string.Empty, null);
			AddAll(ListPanel, InstalledLabel, TypeLabel, TypeDropdown, PackagesTable, InstallButton, UninstallButton, CreateButton);
			Children.Add(ListPanel);

			// Install panel
			InstallPanel = new GLPanel(renderer);
			InstallHeader = Heading(renderer);
			InstallText = ValueLabel(renderer);
			PackageImage = new GLTextureRect(renderer);
			NameLabel = Caption(renderer);
			NameField = GLUI.TextField(renderer, string.Empty, 260);
			AuthorLabel = Caption(renderer);
			AuthorField = GLUI.TextField(renderer, string.Empty, 260);
			VersionLabel = Caption(renderer);
			VersionField = GLUI.TextField(renderer, string.Empty, 260);
			WebsiteLabel = Caption(renderer);
			WebsiteButton = GLUI.Button(renderer, string.Empty, null);
			DescriptionLabel = Caption(renderer);
			DescriptionBox = new GLMultilineTextbox(renderer);
			SelectButton = GLUI.Button(renderer, string.Empty, null);
			Back2Button = GLUI.Button(renderer, string.Empty, null);
			NextButton = GLUI.Button(renderer, string.Empty, null);
			AddAll(InstallPanel, InstallHeader, InstallText, PackageImage, NameLabel, NameField, AuthorLabel, AuthorField, VersionLabel, VersionField, WebsiteLabel, WebsiteButton, DescriptionLabel, DescriptionBox, SelectButton, Back2Button, NextButton);
			Children.Add(InstallPanel);

			// Please-wait panel
			PleaseWaitPanel = new GLPanel(renderer);
			ProcessingImage = new GLTextureRect(renderer);
			PleaseWaitLabel = Heading(renderer);
			ProgressPercentLabel = ValueLabel(renderer);
			ProgressFileLabel = ValueLabel(renderer);
			AddAll(PleaseWaitPanel, ProcessingImage, PleaseWaitLabel, ProgressPercentLabel, ProgressFileLabel);
			Children.Add(PleaseWaitPanel);

			// Success panel
			SuccessPanel = new GLPanel(renderer);
			InstallSuccessHeader = Heading(renderer);
			InstallSuccessLabel = ValueLabel(renderer);
			ListFilesInstalledLabel = Caption(renderer);
			FilesInstalledBox = new GLMultilineTextbox(renderer) { ReadOnly = true };
			InstallFinishButton = GLUI.Button(renderer, string.Empty, null);
			AddAll(SuccessPanel, InstallSuccessHeader, InstallSuccessLabel, ListFilesInstalledLabel, FilesInstalledBox, InstallFinishButton);
			Children.Add(SuccessPanel);

			// Dependency error panel
			DependencyErrorPanel = new GLPanel(renderer);
			DependencyErrorHeader = Heading(renderer);
			MissingText1 = ValueLabel(renderer);
			MissingText2 = Caption(renderer);
			DependenciesTable = GLUI.Table(renderer, 600, 240);
			ProceedAnywayButton = GLUI.Button(renderer, string.Empty, null);
			AbortButton = GLUI.Button(renderer, string.Empty, null);
			AddAll(DependencyErrorPanel, DependencyErrorHeader, MissingText1, MissingText2, DependenciesTable, ProceedAnywayButton, AbortButton);
			Children.Add(DependencyErrorPanel);

			// Version error panel
			VersionErrorPanel = new GLPanel(renderer);
			VersionErrorHeader = Heading(renderer);
			VersionErrorLabel = ValueLabel(renderer);
			CurrentVersionLabel = Caption(renderer);
			CurrentVersionNumberLabel = ValueLabel(renderer);
			NewVersionLabel = Caption(renderer);
			NewVersionNumberLabel = ValueLabel(renderer);
			BrokenDependenciesLabel = Caption(renderer);
			BrokenTable = GLUI.Table(renderer, 600, 120);
			VersionActionTitle = Caption(renderer);
			OverwriteRadio = GLUI.RadioButton(renderer, string.Empty, "versionaction", false);
			ReplaceRadio = GLUI.RadioButton(renderer, string.Empty, "versionaction", false);
			ProceedAnyway1Button = GLUI.Button(renderer, string.Empty, null);
			CancelButton = GLUI.Button(renderer, string.Empty, null);
			AddAll(VersionErrorPanel, VersionErrorHeader, VersionErrorLabel, CurrentVersionLabel, CurrentVersionNumberLabel, NewVersionLabel, NewVersionNumberLabel, BrokenDependenciesLabel, BrokenTable, VersionActionTitle, OverwriteRadio, ReplaceRadio, ProceedAnyway1Button, CancelButton);
			Children.Add(VersionErrorPanel);

			// Uninstall result panel
			UninstallResultPanel = new GLPanel(renderer);
			UninstallSuccessHeader = Heading(renderer);
			UninstallSuccessLabel = ValueLabel(renderer);
			UninstallLogLabel = Caption(renderer);
			UninstallResultBox = new GLMultilineTextbox(renderer) { ReadOnly = true };
			UninstallFinishButton = GLUI.Button(renderer, string.Empty, null);
			AddAll(UninstallResultPanel, UninstallSuccessHeader, UninstallSuccessLabel, UninstallLogLabel, UninstallResultBox, UninstallFinishButton);
			Children.Add(UninstallResultPanel);

			// Dependency picker panel
			DependsAddPanel = new GLPanel(renderer);
			DependenciesHeader = Heading(renderer);
			NoDependencyReminderLabel = Caption(renderer);
			InstalledDependenciesLabel = Caption(renderer);
			DependencyTypeLabel = Caption(renderer);
			DependencyTypeDropdown = GLUI.Dropdown(renderer, Array.Empty<string>(), -1);
			AvailableTable = GLUI.Table(renderer, 300, 260);
			SelectedDependenciesLabel = Caption(renderer);
			SelectedTable = GLUI.Table(renderer, 300, 260);
			DependsButton = GLUI.Button(renderer, string.Empty, null);
			RecommendsButton = GLUI.Button(renderer, string.Empty, null);
			RemoveDependencyButton = GLUI.Button(renderer, string.Empty, null);
			BackButton = GLUI.Button(renderer, string.Empty, null);
			CreatePackageButton = GLUI.Button(renderer, string.Empty, null);
			AddAll(DependsAddPanel, DependenciesHeader, NoDependencyReminderLabel, InstalledDependenciesLabel, DependencyTypeLabel, DependencyTypeDropdown, AvailableTable, SelectedDependenciesLabel, SelectedTable, DependsButton, RecommendsButton, RemoveDependencyButton, BackButton, CreatePackageButton);
			Children.Add(DependsAddPanel);

			// Create panel
			CreatePanel = new GLPanel(renderer);
			CreationHeader = Heading(renderer);
			PackageTypeLabel = Caption(renderer);
			Q2RouteRadio = GLUI.RadioButton(renderer, string.Empty, "q2", false);
			Q2TrainRadio = GLUI.RadioButton(renderer, string.Empty, "q2", false);
			Q2OtherRadio = GLUI.RadioButton(renderer, string.Empty, "q2", false);
			ReplaceQuestionLabel = Caption(renderer);
			Q1YesRadio = GLUI.RadioButton(renderer, string.Empty, "q1", false);
			Q1NoRadio = GLUI.RadioButton(renderer, string.Empty, "q1", false);
			ReplaceBox = new GLPanel(renderer);
			ReplaceLabel = Caption(renderer);
			ReplaceTable = GLUI.Table(renderer, 600, 130);
			ReplaceSelectButton = GLUI.Button(renderer, string.Empty, null);
			AddAll(ReplaceBox, ReplaceLabel, ReplaceTable, ReplaceSelectButton);
			CreatePanel.Children.Add(ReplaceBox);
			NewPackageBox = new GLPanel(renderer);
			NewGUIDLabel = Caption(renderer);
			GUIDField = GLUI.TextField(renderer, string.Empty, 300);
			SelectFilesLabel = Caption(renderer);
			FilesToPackageBox = new GLMultilineTextbox(renderer) { ReadOnly = true };
			AddItemsButton = GLUI.Button(renderer, string.Empty, null);
			ClearSelectionButton = GLUI.Button(renderer, string.Empty, null);
			AddAll(NewPackageBox, NewGUIDLabel, GUIDField, SelectFilesLabel, FilesToPackageBox, AddItemsButton, ClearSelectionButton);
			CreatePanel.Children.Add(NewPackageBox);
			DependanciesNextStepLabel = Caption(renderer);
			SaveAsLabel = Caption(renderer);
			FileNameField = GLUI.TextField(renderer, string.Empty, 320);
			SaveFileButton = GLUI.Button(renderer, string.Empty, null);
			CreateProceedButton = GLUI.Button(renderer, string.Empty, null);
			Cancel2Button = GLUI.Button(renderer, string.Empty, null);
			AddAll(CreatePanel, CreationHeader, PackageTypeLabel, Q2RouteRadio, Q2TrainRadio, Q2OtherRadio, ReplaceQuestionLabel, Q1YesRadio, Q1NoRadio, DependanciesNextStepLabel, SaveAsLabel, FileNameField, SaveFileButton, CreateProceedButton, Cancel2Button);
			Children.Add(CreatePanel);

			panels = new[] { ListPanel, InstallPanel, PleaseWaitPanel, SuccessPanel, DependencyErrorPanel, VersionErrorPanel, UninstallResultPanel, DependsAddPanel, CreatePanel };
			ShowPanel(ListPanel);
		}

		private static void AddAll(GLContainer parent, params GLControl[] controls)
		{
			for (int i = 0; i < controls.Length; i++)
			{
				parent.Children.Add(controls[i]);
			}
		}

		private static GLLabel Heading(BaseRenderer renderer)
		{
			GLLabel label = GLUI.Label(renderer, string.Empty);
			label.TextColor = GLTheme.Accent;
			return label;
		}

		private static GLLabel Caption(BaseRenderer renderer)
		{
			GLLabel label = GLUI.Label(renderer, string.Empty);
			label.TextColor = GLTheme.DimmedText;
			return label;
		}

		private static GLLabel ValueLabel(BaseRenderer renderer)
		{
			GLLabel label = GLUI.Label(renderer, string.Empty);
			label.TextColor = GLTheme.Text;
			return label;
		}

		/// <summary>Hides every sub-panel except the given one (legacy HidePanels + Show).</summary>
		public void ShowPanel(GLContainer panel)
		{
			for (int i = 0; i < panels.Length; i++)
			{
				panels[i].IsVisible = panels[i] == panel;
			}
		}

		public void HideAllPanels()
		{
			for (int i = 0; i < panels.Length; i++)
			{
				panels[i].IsVisible = false;
			}
		}

		public override void PerformLayout()
		{
			const float margin = 12f;
			float x = (float)Location.X + margin;
			float y = (float)Location.Y + margin;
			float w = (float)Size.X - 2f * margin;
			float h = (float)Size.Y - 2f * margin;

			Title.Location = new Vector2(x, y);
			Title.Size = new Vector2(w, 26f);
			y += 32f;
			float panelH = Math.Max(200f, h - 32f);

			GLContainer active = null;
			for (int i = 0; i < panels.Length; i++)
			{
				if (panels[i].IsVisible)
				{
					active = panels[i];
					break;
				}
			}
			if (active != null)
			{
				active.Location = new Vector2(x, y);
				active.Size = new Vector2(w, panelH);
				if (active == ListPanel) LayoutList(x, y, w, panelH);
				else if (active == InstallPanel) LayoutInstall(x, y, w, panelH);
				else if (active == PleaseWaitPanel) LayoutPleaseWait(x, y, w, panelH);
				else if (active == SuccessPanel) LayoutSuccess(x, y, w, panelH);
				else if (active == DependencyErrorPanel) LayoutDependencyError(x, y, w, panelH);
				else if (active == VersionErrorPanel) LayoutVersionError(x, y, w, panelH);
				else if (active == UninstallResultPanel) LayoutUninstallResult(x, y, w, panelH);
				else if (active == DependsAddPanel) LayoutDependsAdd(x, y, w, panelH);
				else if (active == CreatePanel) LayoutCreate(x, y, w, panelH);
			}

			base.PerformLayout();
		}

		private static void Place(GLControl control, float x, float y, float w, float h)
		{
			control.Location = new Vector2(x, y);
			control.Size = new Vector2(w, h);
		}

		private void LayoutList(float x, float y, float w, float h)
		{
			InstalledLabel.Location = new Vector2(x, y + 3f);
			InstalledLabel.Size = new Vector2(220f, 20f);
			TypeLabel.Location = new Vector2(x + w - 290f, y + 3f);
			TypeLabel.Size = new Vector2(80f, 20f);
			Place(TypeDropdown, x + w - 204f, y, 204f, 26f);
			float tableY = y + 34f;
			float btnY = y + h - 34f;
			Place(PackagesTable, x, tableY, w, Math.Max(100f, btnY - tableY - 10f));
			Place(InstallButton, x, btnY, 150f, 30f);
			Place(UninstallButton, x + 162f, btnY, 150f, 30f);
			Place(CreateButton, x + w - 150f, btnY, 150f, 30f);
		}

		private void LayoutInstall(float x, float y, float w, float h)
		{
			InstallHeader.Location = new Vector2(x, y);
			InstallHeader.Size = new Vector2(w, 28f);
			InstallText.Location = new Vector2(x, y + 30f);
			InstallText.Size = new Vector2(w, 44f);
			float fieldsX = x + 168f;
			float fieldW = w - 168f;
			Place(PackageImage, x, y + 84f, 150f, 150f);
			float fy = y + 84f;
			fy = FieldRow(fieldsX, fy, fieldW, NameLabel, NameField);
			fy = FieldRow(fieldsX, fy, fieldW, AuthorLabel, AuthorField);
			fy = FieldRow(fieldsX, fy, fieldW, VersionLabel, VersionField);
			WebsiteLabel.Location = new Vector2(fieldsX + 8f, fy + 5f);
			WebsiteLabel.Size = new Vector2(80f, 20f);
			Place(WebsiteButton, fieldsX + 94f, fy, Math.Max(150f, fieldW - 102f), 28f);
			fy += 32f;
			DescriptionLabel.Location = new Vector2(x + 8f, fy + 2f);
			DescriptionLabel.Size = new Vector2(120f, 20f);
			float descY = fy + 26f;
			float btnY = y + h - 34f;
			Place(DescriptionBox, x + 8f, descY, w - 16f, Math.Max(60f, btnY - descY - 10f));
			Place(Back2Button, x, btnY, 130f, 30f);
			Place(SelectButton, x + 142f, btnY, 180f, 30f);
			Place(NextButton, x + w - 130f, btnY, 130f, 30f);
		}

		private static float FieldRow(float x, float y, float w, GLLabel label, GLTextField field)
		{
			label.Location = new Vector2(x + 8f, y + 5f);
			label.Size = new Vector2(80f, 20f);
			Place(field, x + 94f, y, Math.Max(120f, w - 102f), 26f);
			return y + 30f;
		}

		private void LayoutPleaseWait(float x, float y, float w, float h)
		{
			Place(ProcessingImage, x + (w - 120f) / 2f, y + 30f, 120f, 120f);
			PleaseWaitLabel.Location = new Vector2(x, y + 164f);
			PleaseWaitLabel.Size = new Vector2(w, 28f);
			PleaseWaitLabel.Alignment = TextAlignment.Center;
			ProgressPercentLabel.Location = new Vector2(x, y + 200f);
			ProgressPercentLabel.Size = new Vector2(w, 24f);
			ProgressPercentLabel.Alignment = TextAlignment.Center;
			ProgressFileLabel.Location = new Vector2(x, y + 230f);
			ProgressFileLabel.Size = new Vector2(w, 44f);
			ProgressFileLabel.Alignment = TextAlignment.Center;
		}

		private void LayoutSuccess(float x, float y, float w, float h)
		{
			InstallSuccessHeader.Location = new Vector2(x, y);
			InstallSuccessHeader.Size = new Vector2(w, 28f);
			InstallSuccessLabel.Location = new Vector2(x, y + 32f);
			InstallSuccessLabel.Size = new Vector2(w, 22f);
			ListFilesInstalledLabel.Location = new Vector2(x, y + 58f);
			ListFilesInstalledLabel.Size = new Vector2(w, 20f);
			float btnY = y + h - 34f;
			Place(FilesInstalledBox, x, y + 82f, w, Math.Max(80f, btnY - (y + 82f) - 10f));
			Place(InstallFinishButton, x + w - 150f, btnY, 150f, 30f);
		}

		private void LayoutDependencyError(float x, float y, float w, float h)
		{
			DependencyErrorHeader.Location = new Vector2(x, y);
			DependencyErrorHeader.Size = new Vector2(w, 28f);
			MissingText1.Location = new Vector2(x, y + 32f);
			MissingText1.Size = new Vector2(w, 40f);
			MissingText2.Location = new Vector2(x, y + 76f);
			MissingText2.Size = new Vector2(w, 20f);
			float btnY = y + h - 34f;
			Place(DependenciesTable, x, y + 102f, w, Math.Max(100f, btnY - (y + 102f) - 10f));
			Place(ProceedAnywayButton, x, btnY, 150f, 30f);
			Place(AbortButton, x + w - 150f, btnY, 150f, 30f);
		}

		private void LayoutVersionError(float x, float y, float w, float h)
		{
			VersionErrorHeader.Location = new Vector2(x, y);
			VersionErrorHeader.Size = new Vector2(w, 28f);
			VersionErrorLabel.Location = new Vector2(x, y + 32f);
			VersionErrorLabel.Size = new Vector2(w, 22f);
			CurrentVersionLabel.Location = new Vector2(x, y + 58f);
			CurrentVersionLabel.Size = new Vector2(170f, 20f);
			CurrentVersionNumberLabel.Location = new Vector2(x + 178f, y + 58f);
			CurrentVersionNumberLabel.Size = new Vector2(200f, 20f);
			NewVersionLabel.Location = new Vector2(x, y + 82f);
			NewVersionLabel.Size = new Vector2(170f, 20f);
			NewVersionNumberLabel.Location = new Vector2(x + 178f, y + 82f);
			NewVersionNumberLabel.Size = new Vector2(200f, 20f);
			BrokenDependenciesLabel.Location = new Vector2(x, y + 108f);
			BrokenDependenciesLabel.Size = new Vector2(w, 20f);
			float tableY = y + 132f;
			Place(BrokenTable, x, tableY, w, 110f);
			float ay = tableY + 120f;
			VersionActionTitle.Location = new Vector2(x, ay);
			VersionActionTitle.Size = new Vector2(w, 20f);
			Place(OverwriteRadio, x + 8f, ay + 24f, 220f, 24f);
			Place(ReplaceRadio, x + 236f, ay + 24f, 220f, 24f);
			float btnY = y + h - 34f;
			Place(ProceedAnyway1Button, x, btnY, 150f, 30f);
			Place(CancelButton, x + w - 150f, btnY, 150f, 30f);
		}

		private void LayoutUninstallResult(float x, float y, float w, float h)
		{
			UninstallSuccessHeader.Location = new Vector2(x, y);
			UninstallSuccessHeader.Size = new Vector2(w, 28f);
			UninstallSuccessLabel.Location = new Vector2(x, y + 32f);
			UninstallSuccessLabel.Size = new Vector2(w, 22f);
			UninstallLogLabel.Location = new Vector2(x, y + 58f);
			UninstallLogLabel.Size = new Vector2(w, 20f);
			float btnY = y + h - 34f;
			Place(UninstallResultBox, x, y + 82f, w, Math.Max(80f, btnY - (y + 82f) - 10f));
			Place(UninstallFinishButton, x + w - 150f, btnY, 150f, 30f);
		}

		private void LayoutDependsAdd(float x, float y, float w, float h)
		{
			DependenciesHeader.Location = new Vector2(x, y);
			DependenciesHeader.Size = new Vector2(w, 28f);
			NoDependencyReminderLabel.Location = new Vector2(x, y + 32f);
			NoDependencyReminderLabel.Size = new Vector2(w, 20f);
			float colY = y + 60f;
			float midW = 150f;
			float colW = (w - midW - 24f) / 2f;
			float rightX = x + colW + midW + 24f;

			InstalledDependenciesLabel.Location = new Vector2(x, colY);
			InstalledDependenciesLabel.Size = new Vector2(colW, 20f);
			DependencyTypeLabel.Location = new Vector2(x, colY + 24f);
			DependencyTypeLabel.Size = new Vector2(80f, 20f);
			Place(DependencyTypeDropdown, x + 86f, colY + 22f, Math.Max(120f, colW - 94f), 26f);
			float tableY = colY + 56f;
			float btnY = y + h - 34f;
			Place(AvailableTable, x, tableY, colW, Math.Max(100f, btnY - tableY - 10f));

			SelectedDependenciesLabel.Location = new Vector2(rightX, colY);
			SelectedDependenciesLabel.Size = new Vector2(colW, 20f);
			Place(SelectedTable, rightX, tableY - 24f, colW, Math.Max(100f, btnY - (tableY - 24f) - 10f));

			float midX = x + colW + 12f;
			float midY = colY + 60f;
			Place(DependsButton, midX, midY, midW, 30f);
			Place(RecommendsButton, midX, midY + 38f, midW, 30f);
			Place(RemoveDependencyButton, midX, midY + 76f, midW, 30f);

			Place(BackButton, x, btnY, 130f, 30f);
			Place(CreatePackageButton, x + w - 170f, btnY, 170f, 30f);
		}

		private void LayoutCreate(float x, float y, float w, float h)
		{
			CreationHeader.Location = new Vector2(x, y);
			CreationHeader.Size = new Vector2(w, 28f);
			float cy = y + 36f;
			PackageTypeLabel.Location = new Vector2(x, cy);
			PackageTypeLabel.Size = new Vector2(170f, 20f);
			Place(Q2RouteRadio, x + 178f, cy - 2f, 150f, 24f);
			Place(Q2TrainRadio, x + 336f, cy - 2f, 150f, 24f);
			Place(Q2OtherRadio, x + 494f, cy - 2f, 150f, 24f);
			cy += 30f;
			ReplaceQuestionLabel.Location = new Vector2(x, cy);
			ReplaceQuestionLabel.Size = new Vector2(260f, 20f);
			Place(Q1YesRadio, x + 268f, cy - 2f, 130f, 24f);
			Place(Q1NoRadio, x + 406f, cy - 2f, 130f, 24f);
			cy += 34f;

			const float boxH = 190f;
			if (ReplaceBox.IsVisible)
			{
				ReplaceBox.Location = new Vector2(x, cy);
				ReplaceBox.Size = new Vector2(w, boxH);
				ReplaceLabel.Location = new Vector2(x + 8f, cy + 2f);
				ReplaceLabel.Size = new Vector2(w - 16f, 20f);
				Place(ReplaceTable, x + 8f, cy + 26f, w - 16f, boxH - 66f);
				Place(ReplaceSelectButton, x + w - 158f, cy + boxH - 34f, 150f, 28f);
			}
			else if (NewPackageBox.IsVisible)
			{
				NewPackageBox.Location = new Vector2(x, cy);
				NewPackageBox.Size = new Vector2(w, boxH);
				NewGUIDLabel.Location = new Vector2(x + 8f, cy + 5f);
				NewGUIDLabel.Size = new Vector2(110f, 20f);
				Place(GUIDField, x + 124f, cy, 320f, 26f);
				SelectFilesLabel.Location = new Vector2(x + 8f, cy + 34f);
				SelectFilesLabel.Size = new Vector2(w - 16f, 20f);
				Place(FilesToPackageBox, x + 8f, cy + 58f, w - 16f, boxH - 104f);
				Place(AddItemsButton, x + 8f, cy + boxH - 34f, 170f, 28f);
				Place(ClearSelectionButton, x + 186f, cy + boxH - 34f, 190f, 28f);
			}
			cy += boxH + 10f;

			DependanciesNextStepLabel.Location = new Vector2(x, cy);
			DependanciesNextStepLabel.Size = new Vector2(w, 20f);
			cy += 26f;
			SaveAsLabel.Location = new Vector2(x, cy + 3f);
			SaveAsLabel.Size = new Vector2(90f, 20f);
			Place(FileNameField, x + 98f, cy, Math.Max(200f, w - 98f - 158f), 26f);
			Place(SaveFileButton, x + w - 150f, cy - 2f, 150f, 28f);
			float btnY = y + h - 34f;
			Place(Cancel2Button, x, btnY, 130f, 30f);
			Place(CreateProceedButton, x + w - 130f, btnY, 130f, 30f);
		}
	}
}
