using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A reusable modal text-input dialog (one field, or two with labels).
	/// Pure container composition: CenterContainer root -> PanelContainer card ->
	/// MarginContainer -> VBox (title, label+field rows, centred button row).
	/// </summary>
	public class GLInputDialog : GLCenterContainer
	{
		private readonly GLPanelContainer card;
		private readonly GLLabel titleLabel;
		private readonly GLLabel labelLabel;
		private readonly GLLabel secondLabelLabel;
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

		private bool hasSecond;

		public GLInputDialog(BaseRenderer renderer) : base(renderer)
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

			labelLabel = GLUI.Label(renderer, string.Empty);
			column.AddChild(labelLabel);

			input = new GLTextField(renderer);
			input.Size = new Vector2(200f, 30f);
			input.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(input);

			secondLabelLabel = GLUI.Label(renderer, string.Empty);
			secondLabelLabel.IsVisible = false;
			column.AddChild(secondLabelLabel);

			secondInput = new GLTextField(renderer);
			secondInput.Size = new Vector2(200f, 30f);
			secondInput.SizeFlagsHorizontal = GLSizeFlags.Fill;
			secondInput.IsVisible = false;
			column.AddChild(secondInput);

			GLSpacer filler = GLUI.Spacer(renderer, 1f, 1f);
			GLUI.ExpandVertical(filler);
			column.AddChild(filler);

			GLHBoxContainer buttonRow = GLUI.Row(renderer, 8f);
			buttonRow.Alignment = GLBoxAlignment.Center;
			buttonRow.Name = "ButtonRow";
			column.AddChild(buttonRow);
			ok = new GLButton(renderer) { Text = "OK", Size = new Vector2(90f, 30f) };
			ok.OnClick += (sender, e) => Finish(GLDialogResult.Ok);
			buttonRow.AddChild(ok);
			cancel = new GLButton(renderer) { Text = "Cancel", Size = new Vector2(90f, 30f) };
			cancel.OnClick += (sender, e) => Finish(GLDialogResult.Cancel);
			buttonRow.AddChild(cancel);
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
			titleLabel.Text = Title;
			labelLabel.Text = Label;
			secondLabelLabel.Text = SecondLabel;
			InputText = initial;
			SecondInputText = secondInitial;
			ok.Text = OkText;
			cancel.Text = CancelText;
			secondLabelLabel.IsVisible = hasSecond;
			secondInput.IsVisible = hasSecond;
			IsVisible = true;
			QueueSort();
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

		/// <summary>Root sort: clamp the card to the legacy modal size, then let CenterContainer centre it.</summary>
		public override void PerformLayout()
		{
			if (!IsVisible) return;
			double width = System.Math.Min(Size.X - 80.0, 420.0);
			if (width < 220.0) width = 220.0;
			if (Size.X > 40.0 && width > Size.X - 16.0) width = System.Math.Max(160.0, Size.X - 16.0);
			double height = hasSecond ? 208.0 : 168.0;
			double maxHeight = Size.Y > height + 32.0 ? Size.Y - 32.0 : -1.0;
			card.CustomMinimumSize = new Vector2((float)width, (float)height);
			card.CustomMaximumSize = new Vector2((float)width, (float)maxHeight);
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
