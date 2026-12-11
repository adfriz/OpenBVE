using System;
using System.IO;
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
	/// A reusable open/save/folder dialog built from a directory browser and a text field
	/// (library prefab, see <see cref="GLModalDialog"/>).
	/// </summary>
	public class GLFileDialog : GLModalDialog
	{
		private readonly GLLabel titleLabel;
		private readonly GLTextField nameField;
		private readonly GLDirectoryBrowser browser;
		private readonly GLButton ok;
		private readonly GLButton cancel;

		public string Title = string.Empty;
		public string FileName = string.Empty;
		public EventHandler<GLDialogResultEventArgs> Result;

		protected override float ModalMaxWidth => 720f;
		protected override float ModalMaxHeight => 460f;
		protected override float ModalMinWidth => 320f;
		protected override float ModalMinHeight => 260f;
		protected override float ModalFloorWidth => 320f;
		protected override float ModalFloorHeight => 260f;
		protected override float ModalMargin => 12f;
		protected override float ModalMarginTop => 12f;
		protected override float ModalMarginBottom => 12f;

		public GLFileDialog(BaseRenderer renderer) : base(renderer)
		{
			titleLabel = AddTitle(string.Empty);

			nameField = new GLTextField(renderer) { Placeholder = "File name" };
			nameField.Size = new Vector2(400, 28);
			nameField.SizeFlagsHorizontal = GLSizeFlags.Fill;
			Column.AddChild(nameField);

			browser = new GLDirectoryBrowser(renderer);
			browser.CustomMinimumSize = new Vector2(0.0, 120.0);
			browser.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(browser);
			Column.AddChild(browser);

			ok = new GLButton(renderer) { Text = "OK", Size = new Vector2(84, 30) };
			ok.OnClick += (sender, e) => Finish(GLDialogResult.Ok);
			cancel = new GLButton(renderer) { Text = "Cancel", Size = new Vector2(84, 30) };
			cancel.OnClick += (sender, e) => Finish(GLDialogResult.Cancel);
			AddRightButtonRow(10f, ok, cancel);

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
			OpenModal();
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

		/// <summary>Keeps the title label in sync with the public Title field, then applies the standard card clamp.</summary>
		protected override void ApplyCardSize()
		{
			if (titleLabel.Text != Title) titleLabel.Text = Title;
			base.ApplyCardSize();
		}
	}
}
