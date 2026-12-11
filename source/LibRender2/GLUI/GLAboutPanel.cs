using System;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>Modal About panel: product title, logo, description, scrollable open-source licences and a Close button.</summary>
	public class GLAboutPanel : GLContainer
	{
		private readonly GLTextureRect logo;
		private readonly GLLogView licensesView;
		private readonly GLButton closeButton;

		public string Title = string.Empty;
		public string Description = string.Empty;
		public string LicensesHeader = string.Empty;

		/// <summary>Raised when the panel closes (Close button or Escape).</summary>
		public EventHandler Closed;

		private Vector2 panelLocation;
		private Vector2 panelSize;
		private string wrappedDescription = string.Empty;
		private string wrappedForSource;
		private float wrappedForWidth = -1f;
		private int descriptionLines = 1;
		private string wrappedHeader = string.Empty;
		private string wrappedHeaderForSource;
		private float wrappedHeaderForWidth = -1f;
		private int headerLines = 1;
		private float licensesHeaderY;

		public GLAboutPanel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;
			logo = new GLTextureRect(renderer);
			licensesView = new GLLogView(renderer);
			closeButton = new GLButton(renderer) { Text = "Close" };
			closeButton.OnClick += (sender, e) => ClosePanel();
			Children.Add(logo);
			Children.Add(licensesView);
			Children.Add(closeButton);
		}

		public Texture LogoTexture
		{
			get => logo.Texture;
			set => logo.Texture = value;
		}

		public void Show(string title, string description, string licensesHeader, string licensesText, string closeText)
		{
			Title = title ?? string.Empty;
			Description = description ?? string.Empty;
			LicensesHeader = licensesHeader ?? string.Empty;
			closeButton.Text = closeText ?? "Close";
			wrappedForWidth = -1f;
			licensesView.Lines.Clear();
			licensesView.LineColors.Clear();
			if (!string.IsNullOrEmpty(licensesText)) {
				string normalized = licensesText.Replace("\r\n", "\n").Replace('\r', '\n');
				licensesView.AddRange(normalized.Split('\n'));
			}
			closedRaised = false;
			IsVisible = true;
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

		public override void PerformLayout()
		{
			if (!IsVisible) return;
			double width = System.Math.Min(Size.X - 80.0, 680.0);
			double height = System.Math.Min(Size.Y - 80.0, 560.0);
			if (width < 280.0) width = 280.0;
			if (height < 220.0) height = 220.0;
			if (Size.X > 40.0 && width > Size.X - 16.0) width = System.Math.Max(220.0, Size.X - 16.0);
			if (Size.Y > 40.0 && height > Size.Y - 16.0) height = System.Math.Max(180.0, Size.Y - 16.0);
			panelSize = new Vector2((float)width, (float)height);
			panelLocation = new Vector2((float)(Location.X + (Size.X - width) / 2.0), (float)(Location.Y + (Size.Y - height) / 2.0));

			float innerWidth = (float)(width - 32.0);

			if (wrappedForWidth != innerWidth || wrappedForSource != Description) {
				wrappedDescription = GLTextUtils.Wrap(Renderer.Fonts.NormalFont, Description, innerWidth);
				wrappedForSource = Description;
				wrappedForWidth = innerWidth;
				descriptionLines = wrappedDescription.Split('\n').Length;

			}
			float lineHeight = Renderer.Fonts.NormalFont.FontSize + 4f;
			licensesHeaderY = (float)(panelLocation.Y + 44f + descriptionLines * lineHeight + 10f);
			if (wrappedHeaderForWidth != innerWidth || wrappedHeaderForSource != LicensesHeader) {
				wrappedHeader = GLTextUtils.Wrap(Renderer.Fonts.NormalFont, LicensesHeader, innerWidth);
				wrappedHeaderForSource = LicensesHeader;
				wrappedHeaderForWidth = innerWidth;
				headerLines = wrappedHeader.Split('\n').Length;
			}

			Texture tex = logo.Texture;
			if (tex != null && tex.Width > 0 && tex.Height > 0) {
				float logoHeight = 44f;
				float logoWidth = logoHeight * tex.Width / tex.Height;
				if (logoWidth > 180f) {
					logoWidth = 180f;
					logoHeight = logoWidth * tex.Height / tex.Width;
				}
				logo.IsVisible = true;
				logo.Location = new Vector2(panelLocation.X + (float)width - 16f - logoWidth, panelLocation.Y + 12f);
				logo.Size = new Vector2(logoWidth, logoHeight);
			} else {
				logo.IsVisible = false;
			}

			float licensesTop = licensesHeaderY + headerLines * lineHeight + 8f;
			licensesView.Location = new Vector2(panelLocation.X + 16f, licensesTop);
			licensesView.Size = new Vector2((float)(width - 32.0), (float)(panelLocation.Y + height - 58.0 - licensesTop));
			closeButton.Location = new Vector2((float)(panelLocation.X + width - 16.0 - 90.0), (float)(panelLocation.Y + height - 46.0));
			closeButton.Size = new Vector2(90f, 30f);
			base.PerformLayout();
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			PerformLayout();
			Renderer.Rectangle.Draw(null, Location, Size, new Color128(0f, 0f, 0f, 0.65f));
			GLPanelPainter.Draw(Renderer, null, panelLocation, panelSize, GLTheme.PanelBackground,
				GLTheme.ControlBorder, GLTheme.PanelRadius, GLTheme.PanelBorderWidth, 1f, GLTheme.PanelOpacity);
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Title,
				new Vector2(panelLocation.X + 16f, panelLocation.Y + 14f), TextAlignment.TopLeft, GLTheme.Accent);
			float aboutLineHeight = Renderer.Fonts.NormalFont.FontSize + 4f;
			GLTextUtils.DrawMultiline(Renderer.OpenGlString, Renderer.Fonts.NormalFont, wrappedDescription,
				new Vector2(panelLocation.X + 16f, panelLocation.Y + 44f), aboutLineHeight, GLTheme.Text);
			GLTextUtils.DrawMultiline(Renderer.OpenGlString, Renderer.Fonts.NormalFont, wrappedHeader,
				new Vector2(panelLocation.X + 16f, licensesHeaderY), aboutLineHeight, GLTheme.Accent);
			base.Draw();
			DrawFocusRing();
		}
	}
}
