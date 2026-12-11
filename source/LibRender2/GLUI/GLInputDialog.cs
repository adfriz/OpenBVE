using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A reusable modal text-input dialog (one field, or two with labels).
	/// Library prefab based on <see cref="GLModalDialog"/> with a fixed card
	/// height per field count.
	/// </summary>
	public class GLInputDialog : GLModalDialog
	{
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

		protected override float ModalMaxWidth => 420f;
		protected override float ModalMinWidth => 220f;
		protected override float ModalFloorWidth => 160f;
		protected override float ModalCardHeight => hasSecond ? 208f : 168f;
		protected override float ModalColumnSpacing => 10f;

		public GLInputDialog(BaseRenderer renderer) : base(renderer)
		{
			titleLabel = AddTitle(string.Empty);

			labelLabel = GLUI.Label(renderer, string.Empty);
			Column.AddChild(labelLabel);

			input = new GLTextField(renderer);
			input.Size = new Vector2(200f, 30f);
			input.SizeFlagsHorizontal = GLSizeFlags.Fill;
			Column.AddChild(input);

			secondLabelLabel = GLUI.Label(renderer, string.Empty);
			secondLabelLabel.IsVisible = false;
			Column.AddChild(secondLabelLabel);

			secondInput = new GLTextField(renderer);
			secondInput.Size = new Vector2(200f, 30f);
			secondInput.SizeFlagsHorizontal = GLSizeFlags.Fill;
			secondInput.IsVisible = false;
			Column.AddChild(secondInput);

			GLSpacer filler = GLUI.Spacer(renderer, 1f, 1f);
			GLUI.ExpandVertical(filler);
			Column.AddChild(filler);

			ok = new GLButton(renderer) { Text = "OK", Size = new Vector2(90f, 30f) };
			ok.OnClick += (sender, e) => Finish(GLDialogResult.Ok);
			cancel = new GLButton(renderer) { Text = "Cancel", Size = new Vector2(90f, 30f) };
			cancel.OnClick += (sender, e) => Finish(GLDialogResult.Cancel);
			AddCenteredButtonRow(8f, ok, cancel);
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
			OpenModal();
			GLControl.FocusedControl = input;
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
	}
}
