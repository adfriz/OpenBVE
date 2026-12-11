using System;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>A modal read-only text viewer (log display) filling the window with a centred panel.</summary>
	public class GLTextViewPanel : GLContainer
	{
		private readonly GLLogView logView;
		private readonly GLButton closeButton;

		public string Title = string.Empty;

		/// <summary>Raised when the panel closes (Close button or Escape).</summary>
		public EventHandler Closed;

		private Vector2 panelLocation;
		private Vector2 panelSize;

		public GLTextViewPanel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;
			logView = new GLLogView(renderer);
			closeButton = new GLButton(renderer) { Text = "Close" };
			closeButton.OnClick += (sender, e) => ClosePanel();
			Children.Add(logView);
			Children.Add(closeButton);
		}

		public void Show(string title, string text, string closeText)
		{
			Title = title ?? string.Empty;
			closeButton.Text = closeText ?? "Close";
			logView.Lines.Clear();
			logView.LineColors.Clear();
			if (!string.IsNullOrEmpty(text)) {
				string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
				logView.AddRange(normalized.Split('\n'));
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
			double width = System.Math.Min(Size.X - 80.0, 760.0);
			double height = System.Math.Min(Size.Y - 80.0, 560.0);
			if (width < 260.0) width = 260.0;
			if (height < 200.0) height = 200.0;
			if (Size.X > 40.0 && width > Size.X - 16.0) width = System.Math.Max(200.0, Size.X - 16.0);
			if (Size.Y > 40.0 && height > Size.Y - 16.0) height = System.Math.Max(160.0, Size.Y - 16.0);
			panelSize = new Vector2((float)width, (float)height);
			panelLocation = new Vector2((float)(Location.X + (Size.X - width) / 2.0), (float)(Location.Y + (Size.Y - height) / 2.0));

			logView.Location = new Vector2(panelLocation.X + 16f, panelLocation.Y + 44f);
			logView.Size = new Vector2((float)(width - 32.0), (float)(height - 44.0 - 58.0));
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
			base.Draw();
			DrawFocusRing();
		}
	}
}
