using System;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>A reusable modal text-input dialog (one field, or two with labels).</summary>
	public class GLInputDialog : GLContainer
	{
		private readonly GLTextField input;
		private readonly GLTextField secondInput;
		private readonly GLButton ok;
		private readonly GLButton cancel;

		public string Title = string.Empty;
		public string Label = string.Empty;
		public string SecondLabel = string.Empty;
		public string OkText = "OK";
		public string CancelText = "Cancel";

		/// <summary>Raised when a button is pressed. The dialog hides itself first; read <see cref="InputText"/> on OK.</summary>
		public EventHandler<GLDialogResultEventArgs> Result;

		private Vector2 panelLocation;
		private Vector2 panelSize;
		private bool hasSecond;

		public GLInputDialog(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;
			input = new GLTextField(renderer);
			secondInput = new GLTextField(renderer);
			ok = new GLButton(renderer) { Text = "OK" };
			cancel = new GLButton(renderer) { Text = "Cancel" };
			ok.OnClick += (sender, e) => Finish(GLDialogResult.Ok);
			cancel.OnClick += (sender, e) => Finish(GLDialogResult.Cancel);
			Children.Add(input);
			Children.Add(secondInput);
			Children.Add(ok);
			Children.Add(cancel);
		}

		public string InputText
		{
			get => input.Text;
			set => input.Text = value ?? string.Empty;
		}

		public string SecondInputText
		{
			get => secondInput.Text;
			set => secondInput.Text = value ?? string.Empty;
		}

		public void Show(string title, string label, string initial, string secondLabel = null, string secondInitial = null)
		{
			Title = title ?? string.Empty;
			Label = label ?? string.Empty;
			SecondLabel = secondLabel ?? string.Empty;
			hasSecond = secondLabel != null;
			InputText = initial;
			SecondInputText = secondInitial;
			ok.Text = OkText;
			cancel.Text = CancelText;
			secondInput.IsVisible = hasSecond;
			IsVisible = true;
			PerformLayout();
			GLControl.FocusedControl = input;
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
				Finish(GLDialogResult.Ok);
			} else if (key == OpenTK.Input.Key.Escape) {
				Finish(GLDialogResult.Cancel);
			} else {
				base.KeyDown(key);
			}
		}

		public override void PerformLayout()
		{
			if (!IsVisible) return;
			double width = System.Math.Min(Size.X - 80.0, 420.0);
			if (width < 220.0) width = 220.0;
			if (Size.X > 40.0 && width > Size.X - 16.0) width = System.Math.Max(160.0, Size.X - 16.0);
			double height = hasSecond ? 208.0 : 168.0;
			if (Size.Y > height + 32.0 && height > Size.Y - 32.0) height = Size.Y - 32.0;
			panelSize = new Vector2((float)width, (float)height);
			panelLocation = new Vector2((float)(Location.X + (Size.X - width) / 2.0), (float)(Location.Y + (Size.Y - height) / 2.0));

			float fieldX = (float)(panelLocation.X + 16f);
			float fieldWidth = (float)(width - 32.0);
			float y = (float)(panelLocation.Y + 52f);
			input.Location = new Vector2(fieldX, y);
			input.Size = new Vector2(fieldWidth, 30f);
			if (hasSecond) {
				secondInput.Location = new Vector2(fieldX, y + 62f);
				secondInput.Size = new Vector2(fieldWidth, 30f);
			}
			float buttonY = (float)(panelLocation.Y + height - 46.0);
			float buttonWidth = 90f;
			ok.Location = new Vector2((float)(panelLocation.X + width / 2.0 - buttonWidth - 8.0), buttonY);
			cancel.Location = new Vector2((float)(panelLocation.X + width / 2.0 + 8.0), buttonY);
			ok.Size = new Vector2(buttonWidth, 30f);
			cancel.Size = new Vector2(buttonWidth, 30f);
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
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Label,
				new Vector2(panelLocation.X + 16f, panelLocation.Y + 36f), TextAlignment.TopLeft, GLTheme.Text);
			if (hasSecond) {
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, SecondLabel,
					new Vector2(panelLocation.X + 16f, panelLocation.Y + 98f), TextAlignment.TopLeft, GLTheme.Text);
			}
			base.Draw();
			DrawFocusRing();
		}
	}
}
