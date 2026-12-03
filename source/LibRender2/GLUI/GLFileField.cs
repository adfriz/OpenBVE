using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Reusable form row containing a label, a path text field and a Browse button. Without a
	/// BrowseRequested handler it opens a shared GLFileDialog on the nearest container root.
	/// </summary>
	public class GLFileField : GLHBoxContainer
	{
		private readonly GLLabel label;
		private readonly GLTextField textField;
		private readonly GLButton browseButton;
		private GLFileDialog dialog;
		private string labelText = string.Empty;
		private float labelWidth = 110f;

		/// <summary>Container which hosts the modal file dialog. Defaults to the outermost parent.</summary>
		public GLContainer DialogHost;

		/// <summary>Dialog mode used when Browse is pressed.</summary>
		public GLFileDialogMode Mode = GLFileDialogMode.OpenFile;

		/// <summary>Semicolon separated wildcard filter passed to the file dialog.</summary>
		public string Filter;

		/// <summary>Title used by the built-in file dialog.</summary>
		public string DialogTitle = "Select file";

		/// <summary>Raised instead of opening the built-in dialog when a host wants to handle Browse.</summary>
		public EventHandler BrowseRequested;

		/// <summary>Raised when the path changes through typing or the built-in dialog.</summary>
		public EventHandler PathChanged;

		public GLLabel Label => label;
		public GLTextField TextField => textField;
		public GLButton BrowseButton => browseButton;
		public GLFileDialog Dialog => dialog;

		public string LabelText
		{
			get => labelText;
			set
			{
				labelText = value ?? string.Empty;
				ApplyLabel();
			}
		}

		public float LabelWidth
		{
			get => labelWidth;
			set
			{
				labelWidth = Math.Max(20f, value);
				ApplyLabel();
			}
		}

		public string Path
		{
			get => textField.Text;
			set => textField.Text = value ?? string.Empty;
		}

		public string Text
		{
			get => Path;
			set => Path = value;
		}

		public string Placeholder
		{
			get => textField.Placeholder;
			set => textField.Placeholder = value ?? string.Empty;
		}

		public GLFileField(BaseRenderer renderer, string label, string path = "", float labelWidth = 110f, float width = 320f) : base(renderer)
		{
			Spacing = 6f;
			Size = new Vector2(width, GLTheme.RowHeight);
			this.labelWidth = Math.Max(20f, labelWidth);
			labelText = label ?? string.Empty;

			this.label = GLUI.Label(renderer, labelText);
			ApplyLabel();

			textField = GLUI.TextField(renderer, path ?? string.Empty, 160f);
			textField.ExpandHorizontal();
			textField.OnTextChanged += (sender, e) => PathChanged?.Invoke(this, EventArgs.Empty);

			browseButton = GLUI.Button(renderer, "Browse", OnBrowseClicked);
			browseButton.Size = new Vector2(76f, GLTheme.RowHeight);
			browseButton.SizeFlagVertical = GLSizeFlag.ShrinkCenter;

			AddChild(this.label);
			AddChild(textField);
			AddChild(browseButton);
		}

		/// <summary>Sets the dialog host and returns this row for chaining.</summary>
		public GLFileField HostedBy(GLContainer host)
		{
			DialogHost = host;
			return this;
		}

		private void ApplyLabel()
		{
			if (label == null) return;
			label.Text = labelText;
			label.AutoSize();
			label.Size = new Vector2(Math.Max(labelWidth, label.Size.X), GLTheme.RowHeight);
		}

		private void OnBrowseClicked(object sender, EventArgs e)
		{
			if (BrowseRequested != null)
			{
				BrowseRequested(this, EventArgs.Empty);
				return;
			}
			OpenDialog();
		}

		private void OpenDialog()
		{
			GLContainer host = DialogHost ?? FindRootContainer();
			if (host == null) return;

			if (dialog == null)
			{
				dialog = new GLFileDialog(Renderer);
				dialog.Result += OnDialogResult;
			}

			dialog.Size = new Vector2((float)Renderer.Screen.Width, (float)Renderer.Screen.Height);
			if (dialog.Parent == null) host.AddChild(dialog);
			dialog.Show(Path, DialogTitle, Mode, Filter);
		}

		private void OnDialogResult(object sender, GLDialogResultEventArgs e)
		{
			if (e.Result != GLDialogResult.Ok) return;
			Path = dialog.FileName;
			PathChanged?.Invoke(this, EventArgs.Empty);
		}

		private GLContainer FindRootContainer()
		{
			GLControl current = this;
			while (current.Parent != null) current = current.Parent;
			return current as GLContainer;
		}
	}
}
