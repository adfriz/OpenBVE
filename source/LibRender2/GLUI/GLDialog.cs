using System;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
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

	/// <summary>A reusable modal-style message or confirmation dialog.</summary>
	public class GLDialog : GLContainer
	{
		private readonly GLButton ok;
		private readonly GLButton cancel;

		public string Title = string.Empty;
		public string Message = string.Empty;
		public GLDialogButtons Buttons = GLDialogButtons.Ok;

		/// <summary>Raised when a button is pressed. The dialog hides itself first.</summary>
		public EventHandler<GLDialogResultEventArgs> Result;

		private Vector2 panelLocation;
		private Vector2 panelSize;
		private string wrappedMessage = string.Empty;
		private string wrappedForSource;
		private float wrappedForWidth = -1f;
		private int messageLines = 1;

		public GLDialog(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;
			ok = new GLButton(renderer) { Text = "OK" };
			cancel = new GLButton(renderer) { Text = "Cancel" };
			ok.OnClick += (sender, e) => Finish(PrimaryResult);
			cancel.OnClick += (sender, e) => Finish(SecondaryResult);
			Children.Add(ok);
			Children.Add(cancel);
		}

		private GLDialogResult PrimaryResult => Buttons == GLDialogButtons.YesNo ? GLDialogResult.Yes : GLDialogResult.Ok;

		private GLDialogResult SecondaryResult => Buttons == GLDialogButtons.YesNo ? GLDialogResult.No : GLDialogResult.Cancel;

		private bool HasSecondary => Buttons != GLDialogButtons.Ok;

		public void Show(string title, string message, GLDialogButtons buttons = GLDialogButtons.Ok)
		{
			Title = title ?? string.Empty;
			Message = message ?? string.Empty;
			Buttons = buttons;
			ok.Text = Buttons == GLDialogButtons.YesNo ? "Yes" : "OK";
			cancel.Text = Buttons == GLDialogButtons.YesNo ? "No" : "Cancel";
			wrappedForWidth = -1f;
			IsVisible = true;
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

		public override void PerformLayout()
		{
			if (!IsVisible) return;
			double width = System.Math.Min(Size.X - 80.0, 420.0);
			if (width < 200.0) width = 200.0;
			if (Size.X > 40.0 && width > Size.X - 16.0) width = System.Math.Max(120.0, Size.X - 16.0);
			float innerWidth = (float)(width - 32.0);
			if (wrappedForWidth != innerWidth || wrappedForSource != Message) {
				wrappedMessage = GLTextUtils.Wrap(Renderer.Fonts.NormalFont, Message, innerWidth);
				wrappedForSource = Message;
				wrappedForWidth = innerWidth;
				messageLines = wrappedMessage.Split('\n').Length;
			}
			float lineHeight = Renderer.Fonts.NormalFont.FontSize + 4f;
			double height = 52.0 + messageLines * lineHeight + 46.0;
			if (height < 140.0) height = 140.0;
			if (Size.Y > 180.0 && height > Size.Y - 32.0) height = Size.Y - 32.0;
			panelSize = new Vector2((float)width, (float)height);
			panelLocation = new Vector2((float)(Location.X + (Size.X - width) / 2.0), (float)(Location.Y + (Size.Y - height) / 2.0));

			float buttonY = (float)(panelLocation.Y + height - 46.0);
			float buttonWidth = 90f;
			if (HasSecondary)
			{
				ok.Location = new Vector2((float)(panelLocation.X + width / 2.0 - buttonWidth - 8.0), buttonY);
				cancel.Location = new Vector2((float)(panelLocation.X + width / 2.0 + 8.0), buttonY);
			}
			else
			{
				ok.Location = new Vector2((float)(panelLocation.X + width / 2.0 - buttonWidth / 2.0), buttonY);
				cancel.Location = new Vector2(-1000f, -1000f);
			}
			ok.Size = new Vector2(buttonWidth, 30f);
			cancel.Size = new Vector2(buttonWidth, 30f);
			cancel.IsVisible = HasSecondary;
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
			GLTextUtils.DrawMultiline(Renderer.OpenGlString, Renderer.Fonts.NormalFont, wrappedMessage,
				new Vector2(panelLocation.X + 16f, panelLocation.Y + 52f), Renderer.Fonts.NormalFont.FontSize + 4f, GLTheme.Text);
			base.Draw();
			DrawFocusRing();
		}
	}
}
