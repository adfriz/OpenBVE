using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Modal About panel: product title, logo, description, scrollable open-source licences and a Close button.
	/// Pure container composition (Godot prefab style): CenterContainer root -> PanelContainer card ->
	/// MarginContainer -> VBox (header HBox with logo, wrapped description/header labels, expanding
	/// licences view, button row). The only custom layout code sets the card's custom minimum size
	/// from the available window size during the root sort; all child rects come from the containers.
	/// </summary>
	public class GLAboutPanel : GLCenterContainer
	{
		private readonly GLPanelContainer card;
		private readonly GLTextureRect logo;
		private readonly GLAspectRatioContainer logoAspect;
		private readonly GLLabel titleLabel;
		private readonly GLLabel descriptionLabel;
		private readonly GLLabel licensesHeaderLabel;
		private readonly GLLogView licensesView;
		private readonly GLButton closeButton;

		public string Title = string.Empty;
		public string Description = string.Empty;
		public string LicensesHeader = string.Empty;

		/// <summary>Raised when the panel closes (Close button or Escape).</summary>
		public EventHandler Closed;

		public GLAboutPanel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;

			card = new GLPanelContainer(renderer) { Padding = 0f, Name = "Card" };
			AddChild(card);

			GLMarginContainer margin = new GLMarginContainer(renderer)
			{
				MarginLeft = 16f,
				MarginTop = 12f,
				MarginRight = 16f,
				MarginBottom = 16f,
				Name = "Margin"
			};
			card.AddChild(margin);

			GLVBoxContainer column = GLUI.Column(renderer, 8f);
			column.Name = "Column";
			margin.AddChild(column);

			GLHBoxContainer headerRow = GLUI.Row(renderer, 8f);
			headerRow.Name = "HeaderRow";
			column.AddChild(headerRow);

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
			column.AddChild(descriptionLabel);

			licensesHeaderLabel = GLUI.Label(renderer, string.Empty);
			licensesHeaderLabel.TextColor = GLTheme.Accent;
			licensesHeaderLabel.AutowrapMode = GLTextAutowrapMode.Word;
			licensesHeaderLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(licensesHeaderLabel);

			licensesView = new GLLogView(renderer);
			licensesView.CustomMinimumSize = new Vector2(0.0, 80.0);
			licensesView.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(licensesView);
			column.AddChild(licensesView);

			GLHBoxContainer buttonRow = GLUI.Row(renderer, 0f);
			buttonRow.Name = "ButtonRow";
			column.AddChild(buttonRow);
			GLSpacer spacer = GLUI.Spacer(renderer, 1f, 1f);
			GLUI.ExpandHorizontal(spacer);
			buttonRow.AddChild(spacer);
			closeButton = new GLButton(renderer) { Text = "Close", Size = new Vector2(90f, 30f) };
			closeButton.OnClick += (sender, e) => ClosePanel();
			buttonRow.AddChild(closeButton);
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
				UpdateLogoSize(logoWidth, logoHeight);
				QueueSort();
			}
		}

		private void UpdateLogoSize(float width, float height)
		{
			logoAspect.Size = new Vector2(width, height);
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
			closedRaised = false;
			IsVisible = true;
			QueueSort();
			PerformLayout();
		}

		public void Hide()
		{
			IsVisible = false;
		}

		private bool closedRaised;

		private void ClosePanel()
		{
			IsVisible = false;
			if (!closedRaised) {
				closedRaised = true;
				Closed?.Invoke(this, EventArgs.Empty);
			}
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

		/// <summary>Root sort: clamp the card's custom minimum/maximum size to the window (legacy modal sizing), then let CenterContainer centre it.</summary>
		public override void PerformLayout()
		{
			if (!IsVisible) return;
			double width = System.Math.Min(Size.X - 80.0, 680.0);
			double height = System.Math.Min(Size.Y - 80.0, 560.0);
			if (width < 280.0) width = 280.0;
			if (height < 220.0) height = 220.0;
			if (Size.X > 40.0 && width > Size.X - 16.0) width = System.Math.Max(220.0, Size.X - 16.0);
			if (Size.Y > 40.0 && height > Size.Y - 16.0) height = System.Math.Max(180.0, Size.Y - 16.0);
			card.CustomMinimumSize = new Vector2((float)width, (float)height);
			card.CustomMaximumSize = new Vector2((float)System.Math.Max(220.0, Size.X - 16.0), (float)System.Math.Max(180.0, Size.Y - 16.0));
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
