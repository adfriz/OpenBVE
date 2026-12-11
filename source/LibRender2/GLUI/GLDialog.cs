using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	public enum GLDialogButtons
	{
		Ok,
		OkCancel,
		YesNo
	}

	public enum GLDialogResult
	{
		None,
		Ok,
		Cancel,
		Yes,
		No
	}

	public sealed class GLDialogResultEventArgs : EventArgs
	{
		public GLDialogResult Result { get; }

		public GLDialogResultEventArgs(GLDialogResult result)
		{
			Result = result;
		}
	}

	/// <summary>
	/// A reusable modal-style message or confirmation dialog.
	/// Pure container composition: CenterContainer root -> PanelContainer card ->
	/// MarginContainer -> VBox (title, wrapped message, centred button row). The root
	/// sort only clamps the card's custom min/max size to the window.
	/// </summary>
	public class GLDialog : GLCenterContainer
	{
		private readonly GLPanelContainer card;
		private readonly GLLabel titleLabel;
		private readonly GLLabel messageLabel;
		private readonly GLButton ok;
		private readonly GLButton cancel;

		public string Title = string.Empty;
		public string Message = string.Empty;
		public GLDialogButtons Buttons = GLDialogButtons.Ok;

		/// <summary>Raised when a button is pressed. The dialog hides itself first.</summary>
		public EventHandler<GLDialogResultEventArgs> Result;

		public GLDialog(BaseRenderer renderer) : base(renderer)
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

			messageLabel = GLUI.Label(renderer, string.Empty);
			messageLabel.AutowrapMode = GLTextAutowrapMode.Word;
			messageLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(messageLabel);
			column.AddChild(messageLabel);

			GLHBoxContainer buttonRow = GLUI.Row(renderer, 8f);
			buttonRow.Alignment = GLBoxAlignment.Center;
			buttonRow.Name = "ButtonRow";
			column.AddChild(buttonRow);
			ok = new GLButton(renderer) { Text = "OK", Size = new Vector2(90f, 30f) };
			ok.OnClick += (sender, e) => Finish(PrimaryResult);
			buttonRow.AddChild(ok);
			cancel = new GLButton(renderer) { Text = "Cancel", Size = new Vector2(90f, 30f) };
			cancel.OnClick += (sender, e) => Finish(SecondaryResult);
			buttonRow.AddChild(cancel);
		}

		private GLDialogResult PrimaryResult => Buttons == GLDialogButtons.YesNo ? GLDialogResult.Yes : GLDialogResult.Ok;

		private GLDialogResult SecondaryResult => Buttons == GLDialogButtons.YesNo ? GLDialogResult.No : GLDialogResult.Cancel;

		private bool HasSecondary => Buttons != GLDialogButtons.Ok;

		public void Show(string title, string message, GLDialogButtons buttons = GLDialogButtons.Ok)
		{
			Title = title ?? string.Empty;
			Message = message ?? string.Empty;
			Buttons = buttons;
			titleLabel.Text = Title;
			messageLabel.Text = Message;
			ok.Text = Buttons == GLDialogButtons.YesNo ? "Yes" : "OK";
			cancel.Text = Buttons == GLDialogButtons.YesNo ? "No" : "Cancel";
			cancel.IsVisible = HasSecondary;
			IsVisible = true;
			QueueSort();
			PerformLayout();
		}

		public void Hide()
		{
			IsVisible = false;
		}

		private void Finish(GLDialogResult result)
		{
			IsVisible = false;
			Result?.Invoke(this, new GLDialogResultEventArgs(result));
		}

		public override void KeyDown(OpenTK.Input.Key key)
		{
			if (!IsVisible) return;
			if (key == OpenTK.Input.Key.Enter || key == OpenTK.Input.Key.KeypadEnter) {
				Finish(PrimaryResult);
			} else if (key == OpenTK.Input.Key.Escape && HasSecondary) {
				Finish(SecondaryResult);
			} else {
				base.KeyDown(key);
			}
		}

		/// <summary>Root sort: clamp the card width to the legacy modal width and the height to the window, then let CenterContainer centre it.</summary>
		public override void PerformLayout()
		{
			if (!IsVisible) return;
			double width = System.Math.Min(Size.X - 80.0, 420.0);
			if (width < 200.0) width = 200.0;
			if (Size.X > 40.0 && width > Size.X - 16.0) width = System.Math.Max(120.0, Size.X - 16.0);
			card.CustomMinimumSize = new Vector2((float)width, 140.0);
			card.CustomMaximumSize = new Vector2((float)width, Size.Y > 180.0 ? (float)(Size.Y - 32.0) : -1.0);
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
