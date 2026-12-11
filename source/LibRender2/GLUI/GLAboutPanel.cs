using System;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Modal About panel (library prefab, see <see cref="GLModalDialog"/>): product
	/// title, logo, description, scrollable open-source licences and a Close button.
	/// Only the content column is dialog-specific.
	/// </summary>
	public class GLAboutPanel : GLModalDialog
	{
		private readonly GLAspectRatioContainer logoAspect;
		private readonly GLTextureRect logo;
		private readonly GLLabel titleLabel;
		private readonly GLLabel descriptionLabel;
		private readonly GLLabel licensesHeaderLabel;
		private readonly GLLogView licensesView;
		private readonly GLButton closeButton;

		public string Title = string.Empty;
		public string Description = string.Empty;
		public string LicensesHeader = string.Empty;

		public GLAboutPanel(BaseRenderer renderer) : base(renderer)
		{
			GLHBoxContainer headerRow = GLUI.Row(renderer, 8f);
			headerRow.Name = "HeaderRow";
			Column.AddChild(headerRow);

			titleLabel = GLUI.Label(renderer, string.Empty);
			titleLabel.TextColor = GLTheme.Accent;
			titleLabel.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			GLUI.ExpandHorizontal(titleLabel);
			headerRow.AddChild(titleLabel);

			logoAspect = new GLAspectRatioContainer(renderer) { Mode = GLAspectMode.Fill, Name = "LogoAspect" };
			logoAspect.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			logoAspect.IsVisible = false;
			logo = new GLTextureRect(renderer) { ExpandMode = GLTextureExpandMode.IgnoreSize };
			logoAspect.AddChild(logo);
			headerRow.AddChild(logoAspect);

			descriptionLabel = GLUI.Label(renderer, string.Empty);
			descriptionLabel.AutowrapMode = GLTextAutowrapMode.Word;
			descriptionLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			Column.AddChild(descriptionLabel);

			licensesHeaderLabel = GLUI.Label(renderer, string.Empty);
			licensesHeaderLabel.TextColor = GLTheme.Accent;
			licensesHeaderLabel.AutowrapMode = GLTextAutowrapMode.Word;
			licensesHeaderLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			Column.AddChild(licensesHeaderLabel);

			licensesView = new GLLogView(renderer);
			licensesView.CustomMinimumSize = new Vector2(0.0, 80.0);
			licensesView.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(licensesView);
			Column.AddChild(licensesView);

			closeButton = new GLButton(renderer) { Text = "Close", Size = new Vector2(90f, 30f) };
			closeButton.OnClick += (sender, e) => ClosePanel();
			AddRightButtonRow(0f, closeButton);
		}

		public Texture LogoTexture
		{
			get => logo.Texture;
			set
			{
				logo.Texture = value;
				bool hasTexture = value != null && value.Width > 0 && value.Height > 0;
				logoAspect.IsVisible = hasTexture;
				if (!hasTexture)
				{
					logoAspect.Ratio = 0f;
					logoAspect.CustomMinimumSize = new Vector2(0.0, 0.0);
					return;
				}
				// Fit the logo into at most 180x44, preserving aspect (texture-driven sizing).
				float logoHeight = 44f;
				float logoWidth = logoHeight * value.Width / value.Height;
				if (logoWidth > 180f)
				{
					logoWidth = 180f;
					logoHeight = logoWidth * value.Height / value.Width;
				}
				logoAspect.Ratio = (float)value.Width / value.Height;
				logoAspect.CustomMinimumSize = new Vector2(logoWidth, logoHeight);
				logoAspect.Size = new Vector2(logoWidth, logoHeight);
				QueueSort();
			}
		}

		public void Show(string title, string description, string licensesHeader, string licensesText, string closeText)
		{
			Title = title ?? string.Empty;
			Description = description ?? string.Empty;
			LicensesHeader = licensesHeader ?? string.Empty;
			titleLabel.Text = Title;
			descriptionLabel.Text = Description;
			licensesHeaderLabel.Text = LicensesHeader;
			closeButton.Text = closeText ?? "Close";
			licensesView.Lines.Clear();
			licensesView.LineColors.Clear();
			if (!string.IsNullOrEmpty(licensesText)) {
				string normalized = licensesText.Replace("\r\n", "\n").Replace('\r', '\n');
				licensesView.AddRange(normalized.Split('\n'));
			}
			OpenModal();
		}

		public override void KeyDown(OpenTK.Input.Key key)
		{
			if (!IsVisible) return;
			if (key == OpenTK.Input.Key.Escape) {
				ClosePanel();
			} else {
				base.KeyDown(key);
			}
		}
	}
}
