using System;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Modal About panel (library prefab, see <see cref="GLModalDialog"/>): product
	/// title, logo, description, scrollable open-source licences and a Close button.
	/// The content tree is the editable XML premade <c>AboutPanel</c>
	/// (<c>GLUI/Scenes/AboutPanel.xml</c>, loaded below); this class keeps only
	/// behaviour and data binding (Show/LogoTexture).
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
			// Content tree lives in editable XML (GLUI/Scenes/AboutPanel.xml); this
			// class only binds data/behaviour onto the instantiated nodes.
			GLControl content = GLScene.InstantiatePremade("AboutPanel", renderer);
			Column.AddChild(content);

			titleLabel = (GLLabel)content.GetNode("%TitleLabel");
			titleLabel.TextColor = GLTheme.Accent;

			logoAspect = (GLAspectRatioContainer)content.GetNode("%LogoAspect");
			logo = (GLTextureRect)content.GetNode("%Logo");

			descriptionLabel = (GLLabel)content.GetNode("%DescriptionLabel");

			licensesHeaderLabel = (GLLabel)content.GetNode("%LicensesHeaderLabel");
			licensesHeaderLabel.TextColor = GLTheme.Accent;

			licensesView = (GLLogView)content.GetNode("%LicensesView");

			closeButton = (GLButton)content.GetNode("%CloseButton");
			closeButton.OnClick += (sender, e) => ClosePanel();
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

		public override void KeyDown(OpenBveApi.Input.Key key)
		{
			if (!IsVisible) return;
			if (key == OpenBveApi.Input.Key.Escape) {
				ClosePanel();
			} else {
				base.KeyDown(key);
			}
		}
	}
}
