using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A modal read-only text viewer (log display) filling the window with a centred panel.
	/// Pure container composition: CenterContainer root -> PanelContainer card ->
	/// MarginContainer -> VBox (title, expanding log view, button row).
	/// </summary>
	public class GLTextViewPanel : GLCenterContainer
	{
		private readonly GLPanelContainer card;
		private readonly GLLabel titleLabel;
		private readonly GLLogView logView;
		private readonly GLButton closeButton;

		public string Title = string.Empty;

		/// <summary>Raised when the panel closes (Close button or Escape).</summary>
		public EventHandler Closed;

		public GLTextViewPanel(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;

			card = new GLPanelContainer(renderer) { Padding = 0f, Name = "Card" };
			AddChild(card);
			GLMarginContainer margin = new GLMarginContainer(renderer)
			{
				MarginLeft = 16f, MarginTop = 12f, MarginRight = 16f, MarginBottom = 16f, Name = "Margin"
			};
			card.AddChild(margin);
			GLVBoxContainer column = GLUI.Column(renderer, 10f);
			column.Name = "Column";
			margin.AddChild(column);

			titleLabel = GLUI.Label(renderer, string.Empty);
			titleLabel.TextColor = GLTheme.Accent;
			column.AddChild(titleLabel);

			logView = new GLLogView(renderer);
			logView.CustomMinimumSize = new Vector2(0.0, 80.0);
			logView.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(logView);
			column.AddChild(logView);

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

		public void Show(string title, string text, string closeText)
		{
			Title = title ?? string.Empty;
			titleLabel.Text = Title;
			closeButton.Text = closeText ?? "Close";
			logView.Lines.Clear();
			logView.LineColors.Clear();
			if (!string.IsNullOrEmpty(text)) {
				string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
				logView.AddRange(normalized.Split('\n'));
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

		/// <summary>Root sort: clamp the card's custom min/max size to the window, then let CenterContainer centre it.</summary>
		public override void PerformLayout()
		{
			if (!IsVisible) return;
			double width = System.Math.Min(Size.X - 80.0, 760.0);
			double height = System.Math.Min(Size.Y - 80.0, 560.0);
			if (width < 260.0) width = 260.0;
			if (height < 200.0) height = 200.0;
			if (Size.X > 40.0 && width > Size.X - 16.0) width = System.Math.Max(200.0, Size.X - 16.0);
			if (Size.Y > 40.0 && height > Size.Y - 16.0) height = System.Math.Max(160.0, Size.Y - 16.0);
			card.CustomMinimumSize = new Vector2((float)width, (float)height);
			card.CustomMaximumSize = new Vector2((float)System.Math.Max(200.0, Size.X - 16.0), (float)System.Math.Max(160.0, Size.Y - 16.0));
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
