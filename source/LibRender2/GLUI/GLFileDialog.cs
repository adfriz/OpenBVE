using System;
using System.IO;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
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

	/// <summary>A reusable open/save/folder dialog built from a directory browser and a text field.</summary>
	public class GLFileDialog : GLContainer
	{
		private readonly GLTextField nameField;
		private readonly GLDirectoryBrowser browser;
		private readonly GLButton ok;
		private readonly GLButton cancel;

		public string Title = string.Empty;
		public string FileName = string.Empty;
		public EventHandler<GLDialogResultEventArgs> Result;

		private Vector2 panelLocation;
		private Vector2 panelSize;

		public GLFileDialog(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;
			nameField = new GLTextField(renderer) { Placeholder = "File name" };
			browser = new GLDirectoryBrowser(renderer);
			ok = new GLButton(renderer) { Text = "OK" };
			cancel = new GLButton(renderer) { Text = "Cancel" };
			Children.Add(nameField);
			Children.Add(browser);
			Children.Add(ok);
			Children.Add(cancel);

			browser.PathChanged += (sender, e) =>
			{
				if (Mode == GLFileDialogMode.SelectFolder) nameField.Text = browser.CurrentPath ?? string.Empty;
			};
			browser.SelectionChanged += (sender, e) =>
			{
				if (Mode == GLFileDialogMode.SelectFolder || string.IsNullOrEmpty(browser.SelectedPath)) return;
				if (!Directory.Exists(browser.SelectedPath)) nameField.Text = Path.GetFileName(browser.SelectedPath);
			};
			ok.OnClick += (sender, e) => Finish(GLDialogResult.Ok);
			cancel.OnClick += (sender, e) => Finish(GLDialogResult.Cancel);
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

		public override void PerformLayout()
		{
			if (!IsVisible) return;
			double width = System.Math.Min(Size.X - 80.0, 720.0);
			double height = System.Math.Min(Size.Y - 80.0, 460.0);
			if (width < 320.0) width = 320.0;
			if (height < 260.0) height = 260.0;
			panelSize = new Vector2((float)width, (float)height);
			panelLocation = new Vector2((float)((Size.X - width) / 2.0), (float)((Size.Y - height) / 2.0));

			nameField.Location = new Vector2(panelLocation.X + 12f, panelLocation.Y + 44f);
			nameField.Size = new Vector2((float)(width - 24), 28f);
			browser.Location = new Vector2(panelLocation.X + 12f, panelLocation.Y + 80f);
			browser.Size = new Vector2((float)(width - 24), (float)(height - 134));
			float buttonY = (float)(panelLocation.Y + height - 42f);
			ok.Location = new Vector2((float)(panelLocation.X + width - 186), buttonY);
			cancel.Location = new Vector2((float)(panelLocation.X + width - 92), buttonY);
			ok.Size = cancel.Size = new Vector2(84f, 30f);
			base.PerformLayout();
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			PerformLayout();
			Renderer.Rectangle.Draw(null, Location, Size, new Color128(0f, 0f, 0f, 0.65f));
			float radius = GLTheme.PanelRadius;
			Color128 panel = GLTheme.PanelBackground;
			panel.A *= GLTheme.PanelOpacity;
			Renderer.Rectangle.DrawShadow(panelLocation, panelSize, radius, GLTheme.ShadowColor,
				GLTheme.ShadowOffsetX, GLTheme.ShadowOffsetY, GLTheme.ShadowBlur, GLTheme.ShadowAlpha);
			Renderer.Rectangle.DrawStyled(null, panelLocation, panelSize, radius, panel, GLTheme.PanelGradient,
				new Vector2(0f, GLTheme.GradientStrength), GLTheme.ControlBorder, GLTheme.PanelBorderWidth);
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Title,
				new Vector2(panelLocation.X + 12f, panelLocation.Y + 14f), TextAlignment.TopLeft, GLTheme.Accent);
			base.Draw();
			DrawFocusRing();
		}
	}
}
