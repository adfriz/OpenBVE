using System;
using LibRender2.Text;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>Arguments for an image-export request from <see cref="GLImageViewerPanel"/>.</summary>
	public sealed class GLImageExportEventArgs : EventArgs
	{
		public int Width { get; }
		public int Height { get; }
		public bool IsJpeg { get; }
		public bool Transparent { get; }
		public string Path { get; }

		public GLImageExportEventArgs(int width, int height, bool isJpeg, bool transparent, string path)
		{
			Width = width;
			Height = height;
			IsJpeg = isJpeg;
			Transparent = transparent;
			Path = path;
		}
	}

	/// <summary>
	/// Modal image viewer: fitted image fill, optional export band (size, format,
	/// transparency, save path). Hosts wire <see cref="ExportRequested"/>/<see cref="BrowseRequested"/>.
	/// </summary>
	public class GLImageViewerPanel : GLContainer
	{
		private readonly GLTextureRect imageRect;
		private readonly GLNumericUpDown widthNumber;
		private readonly GLNumericUpDown heightNumber;
		private readonly GLDropdown formatDropdown;
		private readonly GLCheckBox transparentCheck;
		private readonly GLTextField pathField;
		private readonly GLButton browseButton;
		private readonly GLButton exportButton;
		private readonly GLButton closeButton;

		/// <summary>Raised when the panel closes (Close button, image click in simple mode, or Escape).</summary>
		public EventHandler Closed;
		/// <summary>Raised when Export is pressed, with the current export settings.</summary>
		public EventHandler<GLImageExportEventArgs> ExportRequested;
		/// <summary>Raised when Browse is pressed; the host shows a picker and sets <see cref="PathText"/>.</summary>
		public EventHandler BrowseRequested;

		private bool closedRaised;

		public GLImageViewerPanel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;
			imageRect = new GLTextureRect(renderer);
			widthNumber = new GLNumericUpDown(renderer) { Value = 1024f, Minimum = 100f, Maximum = 10000f, IntegerOnly = true };
			heightNumber = new GLNumericUpDown(renderer) { Value = 768f, Minimum = 100f, Maximum = 10000f, IntegerOnly = true };
			formatDropdown = new GLDropdown(renderer);
			formatDropdown.Items.Add("PNG");
			formatDropdown.Items.Add("JPG");
			formatDropdown.SelectedIndex = 0;
			formatDropdown.SelectionChanged += (sender, e) => { transparentCheck.Enabled = formatDropdown.SelectedIndex == 0; };
			transparentCheck = new GLCheckBox(renderer) { Text = "Transparent background" };
			pathField = new GLTextField(renderer);
			browseButton = new GLButton(renderer) { Text = "Browse..." };
			exportButton = new GLButton(renderer) { Text = "Export" };
			closeButton = new GLButton(renderer) { Text = "Close" };
			browseButton.OnClick += (sender, e) => BrowseRequested?.Invoke(this, EventArgs.Empty);
			exportButton.OnClick += (sender, e) => ExportRequested?.Invoke(this,
				new GLImageExportEventArgs(ExportWidth, ExportHeight, IsJpegFormat, Transparent, PathText));
			closeButton.OnClick += (sender, e) => ClosePanel();
			Children.Add(imageRect);
			Children.Add(widthNumber);
			Children.Add(heightNumber);
			Children.Add(formatDropdown);
			Children.Add(transparentCheck);
			Children.Add(pathField);
			Children.Add(browseButton);
			Children.Add(exportButton);
			Children.Add(closeButton);
		}

		public Texture ImageTexture
		{
			get => imageRect.Texture;
			set => imageRect.Texture = value;
		}

		/// <summary>Whether the export band is shown (route map/gradient export variant).</summary>
		public bool ExportVisible { get; set; }

		public int ExportWidth => (int)System.Math.Round(widthNumber.Value);
		public int ExportHeight => (int)System.Math.Round(heightNumber.Value);
		public bool IsJpegFormat => formatDropdown.SelectedIndex == 1;
		public bool Transparent => transparentCheck.Checked;

		public int FormatIndex
		{
			get => formatDropdown.SelectedIndex;
			set {
				formatDropdown.SelectedIndex = value;
				transparentCheck.Enabled = value == 0;
			}
		}

		public string PathText
		{
			get => pathField.Text;
			set => pathField.Text = value ?? string.Empty;
		}

		public string CloseButtonText
		{
			get => closeButton.Text;
			set => closeButton.Text = value ?? "Close";
		}

		public string ExportButtonText
		{
			get => exportButton.Text;
			set => exportButton.Text = value ?? "Export";
		}

		public string BrowseButtonText
		{
			get => browseButton.Text;
			set => browseButton.Text = value ?? "Browse...";
		}

		public void Show(Texture texture, bool exportVisible)
		{
			ImageTexture = texture;
			ExportVisible = exportVisible;
			closedRaised = false;
			IsVisible = true;
			PerformLayout();
		}

		public void Hide()
		{
			IsVisible = false;
		}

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

		public override void MouseDown(int x, int y)
		{
			base.MouseDown(x, y);
			if (IsVisible && !ExportVisible) {
				ClosePanel();
			}
		}

		public override void PerformLayout()
		{
			if (!IsVisible) return;
			float exportHeight = ExportVisible ? 112f : 0f;
			float margin = 16f;
			float availWidth = (float)System.Math.Max(40f, Size.X - margin * 2f);
			float availHeight = (float)System.Math.Max(40f, Size.Y - exportHeight - margin * 2f - (ExportVisible ? 0f : 46f));
			Texture tex = imageRect.Texture;
			if (tex != null && tex.Width > 0 && tex.Height > 0) {
				float scale = System.Math.Min(availWidth / tex.Width, availHeight / tex.Height);
				float w = tex.Width * scale;
				float h = tex.Height * scale;
				imageRect.IsVisible = true;
				imageRect.Location = new Vector2(Location.X + (Size.X - w) / 2f, Location.Y + margin + (availHeight - h) / 2f);
				imageRect.Size = new Vector2(w, h);
			} else {
				imageRect.IsVisible = false;
			}

			bool showExport = ExportVisible;
			widthNumber.IsVisible = showExport;
			heightNumber.IsVisible = showExport;
			formatDropdown.IsVisible = showExport;
			transparentCheck.IsVisible = showExport;
			pathField.IsVisible = showExport;
			browseButton.IsVisible = showExport;
			exportButton.IsVisible = showExport;

			if (showExport) {
				float bandY = (float)(Location.Y + Size.Y - exportHeight);
				widthNumber.Location = new Vector2(Location.X + 62f, bandY + 10f);
				widthNumber.Size = new Vector2(80f, 26f);
				heightNumber.Location = new Vector2(Location.X + 210f, bandY + 10f);
				heightNumber.Size = new Vector2(80f, 26f);
				formatDropdown.Location = new Vector2(Location.X + 358f, bandY + 10f);
				formatDropdown.Size = new Vector2(70f, 26f);
				transparentCheck.Location = new Vector2(Location.X + 442f, bandY + 12f);
				transparentCheck.Size = new Vector2(190f, 24f);
				float browseX = (float)(Location.X + Size.X - 98f);
				pathField.Location = new Vector2(Location.X + 62f, bandY + 40f);
				pathField.Size = new Vector2(System.Math.Max(60f, browseX - 70f), 26f);
				browseButton.Location = new Vector2(browseX, bandY + 39f);
				browseButton.Size = new Vector2(86f, 26f);
				exportButton.Location = new Vector2(Location.X + Size.X - 12f - 90f, Location.Y + Size.Y - 34f);
				exportButton.Size = new Vector2(90f, 26f);
				closeButton.Location = new Vector2(Location.X + Size.X - 12f - 186f, Location.Y + Size.Y - 34f);
				closeButton.Size = new Vector2(90f, 26f);
			} else {
				closeButton.Location = new Vector2(Location.X + Size.X - 12f - 90f, Location.Y + Size.Y - 40f);
				closeButton.Size = new Vector2(90f, 30f);
			}
			base.PerformLayout();
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			PerformLayout();
			Renderer.Rectangle.Draw(null, Location, new Vector2(Size.X, ExportVisible ? Size.Y - 112f : Size.Y), new Color128(0f, 0f, 0f, 0.65f));
			if (ExportVisible) {
				float bandY = (float)(Location.Y + Size.Y - 112f);
				GLPanelPainter.Draw(Renderer, null, new Vector2(Location.X, bandY), new Vector2(Size.X, 112f), GLTheme.PanelBackground,
					GLTheme.ControlBorder, 0f, GLTheme.PanelBorderWidth, 1f, GLTheme.PanelOpacity);
				OpenGlFont font = Renderer.Fonts.NormalFont;
				Renderer.OpenGlString.Draw(font, "Width", new Vector2(Location.X + 12f, bandY + 14f), TextAlignment.TopLeft, GLTheme.Text);
				Renderer.OpenGlString.Draw(font, "Height", new Vector2(Location.X + 160f, bandY + 14f), TextAlignment.TopLeft, GLTheme.Text);
				Renderer.OpenGlString.Draw(font, "Format", new Vector2(Location.X + 308f, bandY + 14f), TextAlignment.TopLeft, GLTheme.Text);
				Renderer.OpenGlString.Draw(font, "Save to:", new Vector2(Location.X + 12f, bandY + 44f), TextAlignment.TopLeft, GLTheme.Text);
			}
			base.Draw();
			DrawFocusRing();
		}
	}
}
