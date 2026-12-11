using System;
using System.IO;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using Path = OpenBveApi.Path;

namespace LibRender2.Primitives
{
	public enum GLFileDialogMode
	{
		OpenFile,
		SaveFile,
		SelectFolder
	}

	/// <summary>
	/// A reusable open/save/folder dialog built from a directory browser and a text field.
	/// Pure container composition: CenterContainer root -> PanelContainer card ->
	/// Margin -> VBox (title, name field, expanding browser, button row). The root sort
	/// only clamps the card's custom min/max size to the legacy modal size.
	/// </summary>
	public class GLFileDialog : GLCenterContainer
	{
		private readonly GLPanelContainer card;
		private readonly GLLabel titleLabel;
		private readonly GLTextField nameField;
		private readonly GLDirectoryBrowser browser;
		private readonly GLButton ok;
		private readonly GLButton cancel;

		public string Title = string.Empty;
		public string FileName = string.Empty;
		public EventHandler<GLDialogResultEventArgs> Result;

		public GLFileDialog(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;

			card = new GLPanelContainer(renderer) { Padding = 0f, Name = "Card" };
			AddChild(card);
			GLMarginContainer margin = new GLMarginContainer(renderer)
			{
				MarginLeft = 12f, MarginTop = 12f, MarginRight = 12f, MarginBottom = 12f, Name = "Margin"
			};
			card.AddChild(margin);
			GLVBoxContainer column = GLUI.Column(renderer, 8f);
			column.Name = "Column";
			margin.AddChild(column);

			titleLabel = GLUI.Label(renderer, string.Empty);
			titleLabel.TextColor = GLTheme.Accent;
			titleLabel.CustomMinimumSize = new Vector2(0.0, 20.0);
			titleLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(titleLabel);

			nameField = new GLTextField(renderer) { Placeholder = "File name" };
			nameField.Size = new Vector2(400, 28);
			nameField.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(nameField);

			browser = new GLDirectoryBrowser(renderer);
			browser.CustomMinimumSize = new Vector2(0.0, 120.0);
			browser.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(browser);
			column.AddChild(browser);

			GLHBoxContainer buttonRow = GLUI.Row(renderer, 10f);
			buttonRow.Name = "ButtonRow";
			buttonRow.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(buttonRow);
			GLSpacer spacer = GLUI.Spacer(renderer, 1, 1);
			GLUI.ExpandHorizontal(spacer);
			buttonRow.AddChild(spacer);
			ok = new GLButton(renderer) { Text = "OK", Size = new Vector2(84, 30) };
			ok.OnClick += (sender, e) => Finish(GLDialogResult.Ok);
			buttonRow.AddChild(ok);
			cancel = new GLButton(renderer) { Text = "Cancel", Size = new Vector2(84, 30) };
			cancel.OnClick += (sender, e) => Finish(GLDialogResult.Cancel);
			buttonRow.AddChild(cancel);

			browser.PathChanged += (sender, e) =>
			{
				if (Mode == GLFileDialogMode.SelectFolder) nameField.Text = browser.CurrentPath ?? string.Empty;
			};
			browser.SelectionChanged += (sender, e) =>
			{
				if (Mode == GLFileDialogMode.SelectFolder || string.IsNullOrEmpty(browser.SelectedPath)) return;
				if (!Directory.Exists(browser.SelectedPath)) nameField.Text = Path.GetFileName(browser.SelectedPath);
			};
		}

		public GLFileDialogMode Mode { get; private set; }

		/// <summary>The directory currently shown in the browser.</summary>
		public string CurrentDirectory => browser.CurrentPath;

		/// <summary>The filename field, exposed so a host can give it keyboard focus on open.</summary>
		public GLTextField NameField => nameField;

		/// <summary>Shows the dialog. Filter is a semicolon separated list of wildcards.</summary>
		public void Show(string initialPath, string title, GLFileDialogMode mode, string filter = null)
		{
			Mode = mode;
			Title = title ?? string.Empty;
			browser.ShowFiles = mode != GLFileDialogMode.SelectFolder;
			browser.FileFilter = filter;
			browser.Navigate(initialPath ?? string.Empty);
			nameField.Placeholder = mode == GLFileDialogMode.SaveFile ? "File name" : "Path";
			nameField.Text = mode == GLFileDialogMode.SelectFolder ? (browser.CurrentPath ?? string.Empty) : string.Empty;
			ok.Text = mode == GLFileDialogMode.SaveFile ? "Save" : "Open";
			IsVisible = true;
			QueueSort();
			PerformLayout();
		}

		public void Hide()
		{
			IsVisible = false;
		}

		/// <summary>Closes the dialog with a Cancel result.</summary>
		public void Cancel()
		{
			if (IsVisible) Finish(GLDialogResult.Cancel);
		}

		private void Finish(GLDialogResult result)
		{
			IsVisible = false;
			if (result == GLDialogResult.Ok)
			{
				if (Mode == GLFileDialogMode.SelectFolder)
				{
					FileName = browser.CurrentPath ?? string.Empty;
				}
				else
				{
					string entered = (nameField.Text ?? string.Empty).Trim();
					if (entered.Length == 0)
					{
						FileName = browser.SelectedPath ?? string.Empty;
					}
					else if (System.IO.Path.IsPathRooted(entered))
					{
						FileName = entered;
					}
					else if (!string.IsNullOrEmpty(browser.CurrentPath))
					{
						FileName = Path.CombineFile(browser.CurrentPath, entered);
					}
					else
					{
						FileName = entered;
					}
				}
			}
			Result?.Invoke(this, new GLDialogResultEventArgs(result));
		}

		public override void KeyDown(OpenTK.Input.Key key)
		{
			if (!IsVisible) return;
			if (key == OpenTK.Input.Key.Enter || key == OpenTK.Input.Key.KeypadEnter) {
				Finish(GLDialogResult.Ok);
			} else if (key == OpenTK.Input.Key.Escape) {
				Finish(GLDialogResult.Cancel);
			} else {
				base.KeyDown(key);
			}
		}

		/// <summary>Root sort: clamp the card to the legacy modal size, sync the title label, then let CenterContainer centre it.</summary>
		public override void PerformLayout()
		{
			if (!IsVisible) return;
			if (titleLabel.Text != Title) titleLabel.Text = Title;
			double width = System.Math.Min(Size.X - 80.0, 720.0);
			double height = System.Math.Min(Size.Y - 80.0, 460.0);
			if (width < 320.0) width = 320.0;
			if (height < 260.0) height = 260.0;
			card.CustomMinimumSize = new Vector2((float)width, (float)height);
			card.CustomMaximumSize = new Vector2((float)width, (float)height);
			base.PerformLayout();
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			PerformLayout();
			Renderer.Rectangle.Draw(null, Location, Size, new Color128(0f, 0f, 0f, 0.65f));
			base.Draw();
		}
	}
}
