using System;
using OpenBveApi.Colors;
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
	/// Pure container composition: this panel is a VBox of an AspectRatioContainer image
	/// area, an export-band PanelContainer (Margin -> VBox of HBox rows) and a simple-mode
	/// close row. The image ratio is data set when the texture changes, not layout code.
	/// </summary>
	public class GLImageViewerPanel : GLVBoxContainer
	{
		private readonly GLAspectRatioContainer imageArea;
		private readonly GLTextureRect imageRect;
		private readonly GLPanelContainer exportBand;
		private readonly GLNumericUpDown widthNumber;
		private readonly GLNumericUpDown heightNumber;
		private readonly GLDropdown formatDropdown;
		private readonly GLCheckBox transparentCheck;
		private readonly GLTextField pathField;
		private readonly GLButton browseButton;
		private readonly GLButton exportButton;
		private readonly GLButton closeButton;
		private readonly GLHBoxContainer simpleCloseRow;

		/// <summary>Raised when the panel closes (Close button, image click in simple mode, or Escape).</summary>
		public EventHandler Closed;
		/// <summary>Raised when Export is pressed, with the current export settings.</summary>
		public EventHandler<GLImageExportEventArgs> ExportRequested;
		/// <summary>Raised when Browse is pressed; the host shows a picker and sets <see cref="PathText"/>.</summary>
		public EventHandler BrowseRequested;

		private bool closedRaised;
		private bool exportVisible;

		public GLImageViewerPanel(BaseRenderer renderer) : base(renderer)
		{
			Spacing = 0f;
			IsVisible = false;

			imageArea = new GLAspectRatioContainer(renderer) { Mode = GLAspectMode.Fill, Name = "ImageArea" };
			imageArea.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(imageArea);
			imageRect = new GLTextureRect(renderer) { ExpandMode = GLTextureExpandMode.IgnoreSize };
			imageArea.AddChild(imageRect);
			AddChild(imageArea);

			exportBand = new GLPanelContainer(renderer)
			{
				Padding = 0f,
				CornerRadius = 0f,
				BorderThickness = GLTheme.PanelBorderWidth,
				CustomMinimumSize = new Vector2(0.0, 112.0),
				SizeFlagsHorizontal = GLSizeFlags.Fill,
				Name = "ExportBand"
			};
			GLMarginContainer margin = new GLMarginContainer(renderer)
			{
				MarginLeft = 12f, MarginTop = 10f, MarginRight = 12f, MarginBottom = 8f, Name = "Margin"
			};
			exportBand.AddChild(margin);
			GLVBoxContainer bandColumn = GLUI.Column(renderer, 4f);
			bandColumn.Name = "BandColumn";
			margin.AddChild(bandColumn);

			GLHBoxContainer sizeRow = GLUI.Row(renderer, 8f);
			sizeRow.Name = "SizeRow";
			bandColumn.AddChild(sizeRow);
			sizeRow.AddChild(BandLabel(renderer, "Width"));
			widthNumber = new GLNumericUpDown(renderer) { Value = 1024f, Minimum = 100f, Maximum = 10000f, IntegerOnly = true, Size = new Vector2(80f, 26f) };
			sizeRow.AddChild(widthNumber);
			sizeRow.AddChild(GLUI.Spacer(renderer, 10f, 20f));
			sizeRow.AddChild(BandLabel(renderer, "Height"));
			heightNumber = new GLNumericUpDown(renderer) { Value = 768f, Minimum = 100f, Maximum = 10000f, IntegerOnly = true, Size = new Vector2(80f, 26f) };
			sizeRow.AddChild(heightNumber);
			sizeRow.AddChild(GLUI.Spacer(renderer, 10f, 20f));
			sizeRow.AddChild(BandLabel(renderer, "Format"));
			formatDropdown = new GLDropdown(renderer) { Size = new Vector2(70f, 26f) };
			formatDropdown.Items.Add("PNG");
			formatDropdown.Items.Add("JPG");
			formatDropdown.SelectedIndex = 0;
			sizeRow.AddChild(formatDropdown);
			sizeRow.AddChild(GLUI.Spacer(renderer, 6f, 20f));
			transparentCheck = new GLCheckBox(renderer) { Text = "Transparent background", Size = new Vector2(190f, 24f) };
			transparentCheck.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			sizeRow.AddChild(transparentCheck);
			formatDropdown.SelectionChanged += (sender, e) => { transparentCheck.Enabled = formatDropdown.SelectedIndex == 0; };

			GLHBoxContainer pathRow = GLUI.Row(renderer, 8f);
			pathRow.Name = "PathRow";
			bandColumn.AddChild(pathRow);
			pathRow.AddChild(BandLabel(renderer, "Save to:"));
			pathField = new GLTextField(renderer) { Size = new Vector2(200f, 26f) };
			GLUI.ExpandHorizontal(pathField);
			pathRow.AddChild(pathField);
			browseButton = new GLButton(renderer) { Text = "Browse...", Size = new Vector2(86f, 26f) };
			browseButton.OnClick += (sender, e) => BrowseRequested?.Invoke(this, EventArgs.Empty);
			pathRow.AddChild(browseButton);

			GLHBoxContainer buttonRow = GLUI.Row(renderer, 6f);
			buttonRow.Name = "ButtonRow";
			bandColumn.AddChild(buttonRow);
			GLSpacer buttonSpacer = GLUI.Spacer(renderer, 1f, 1f);
			GLUI.ExpandHorizontal(buttonSpacer);
			buttonRow.AddChild(buttonSpacer);
			closeButton = new GLButton(renderer) { Text = "Close", Size = new Vector2(90f, 26f) };
			closeButton.OnClick += (sender, e) => ClosePanel();
			buttonRow.AddChild(closeButton);
			exportButton = new GLButton(renderer) { Text = "Export", Size = new Vector2(90f, 26f) };
			exportButton.OnClick += (sender, e) => ExportRequested?.Invoke(this,
				new GLImageExportEventArgs(ExportWidth, ExportHeight, IsJpegFormat, Transparent, PathText));
			buttonRow.AddChild(exportButton);
			AddChild(exportBand);

			simpleCloseRow = GLUI.Row(renderer, 0f);
			simpleCloseRow.Name = "SimpleCloseRow";
			GLSpacer simpleSpacer = GLUI.Spacer(renderer, 1f, 1f);
			GLUI.ExpandHorizontal(simpleSpacer);
			simpleCloseRow.AddChild(simpleSpacer);
			GLButton simpleCloseButton = new GLButton(renderer) { Text = "Close", Size = new Vector2(90f, 30f) };
			simpleCloseButton.OnClick += (sender, e) => ClosePanel();
			// The simple-mode button is the same logical Close action; keep its text in sync via CloseButtonText.
			simpleCloseRow.AddChild(simpleCloseButton);
			simpleCloseButton.Name = "SimpleCloseButton";
			AddChild(simpleCloseRow);
			this.simpleCloseButton = simpleCloseButton;
		}

		private readonly GLButton simpleCloseButton;

		private static GLLabel BandLabel(BaseRenderer renderer, string text)
		{
			GLLabel label = GLUI.Label(renderer, text);
			label.Size = new Vector2(50f, 20f);
			label.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			return label;
		}

		public Texture ImageTexture
		{
			get => imageRect.Texture;
			set
			{
				imageRect.Texture = value;
				imageArea.Ratio = value != null && value.Width > 0 && value.Height > 0 ? (float)value.Width / value.Height : 0f;
				QueueSort();
			}
		}

		/// <summary>Whether the export band is shown (route map/gradient export variant).</summary>
		public bool ExportVisible
		{
			get => exportVisible;
			set
			{
				if (exportVisible == value) return;
				exportVisible = value;
				exportBand.IsVisible = value;
				simpleCloseRow.IsVisible = !value;
				QueueSort();
			}
		}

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
			set
			{
				closeButton.Text = value ?? "Close";
				simpleCloseButton.Text = value ?? "Close";
			}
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
			QueueSort();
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

		public override void KeyDown(OpenBveApi.Input.Key key)
		{
			if (!IsVisible) return;
			if (key == OpenBveApi.Input.Key.Escape) {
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

		public override void Draw()
		{
			if (!IsVisible) return;
			PerformLayout();
			Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(Size.X, ExportVisible ? Size.Y - 112f : Size.Y), new Color128(0f, 0f, 0f, 0.65f));
			base.Draw();
		}
	}
}
