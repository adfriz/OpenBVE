using System;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	public enum GLDialogButtons
	{
		Ok,
		OkCancel
	}

	public enum GLDialogResult
	{
		None,
		Ok,
		Cancel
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

		public GLDialog(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;
			ok = new GLButton(renderer) { Text = "OK" };
			cancel = new GLButton(renderer) { Text = "Cancel" };
			ok.OnClick += (sender, e) => Finish(GLDialogResult.Ok);
			cancel.OnClick += (sender, e) => Finish(GLDialogResult.Cancel);
			Children.Add(ok);
			Children.Add(cancel);
		}

		public void Show(string title, string message, GLDialogButtons buttons = GLDialogButtons.Ok)
		{
			Title = title ?? string.Empty;
			Message = message ?? string.Empty;
			Buttons = buttons;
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

		public override void PerformLayout()
		{
			if (!IsVisible) return;
			double width = System.Math.Min(Size.X - 80.0, 420.0);
			double height = 170.0;
			if (width < 200.0) width = 200.0;
			panelSize = new Vector2((float)width, (float)height);
			panelLocation = new Vector2((float)((Size.X - width) / 2.0), (float)((Size.Y - height) / 2.0));

			float buttonY = (float)(panelLocation.Y + height - 46.0);
			float buttonWidth = 90f;
			if (Buttons == GLDialogButtons.OkCancel)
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
			cancel.IsVisible = Buttons == GLDialogButtons.OkCancel;
			base.PerformLayout();
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			PerformLayout();
			Renderer.Rectangle.Draw(null, Location, Size, new Color128(0f, 0f, 0f, 0.65f));
			float radius = GLTheme.PanelRadius;
			Color128 panel = GLTheme.PanelBackground;
			panel.A *= GLTheme.PanelOpacity;
			Renderer.Rectangle.DrawShadow(panelLocation, panelSize, radius, GLTheme.ShadowColor,
				GLTheme.ShadowOffsetX, GLTheme.ShadowOffsetY, GLTheme.ShadowBlur, GLTheme.ShadowAlpha);
			Renderer.Rectangle.DrawStyled(null, panelLocation, panelSize, radius, panel, GLTheme.PanelGradient,
				new Vector2(0f, GLTheme.GradientStrength), GLTheme.ControlBorder, GLTheme.PanelBorderWidth);
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Title,
				new Vector2(panelLocation.X + 16f, panelLocation.Y + 14f), TextAlignment.TopLeft, GLTheme.Accent);
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Message,
				new Vector2(panelLocation.X + 16f, panelLocation.Y + 52f), TextAlignment.TopLeft, GLTheme.Text);
			base.Draw();
			DrawFocusRing();
		}
	}
}
