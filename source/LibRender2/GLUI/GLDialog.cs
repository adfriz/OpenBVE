using System;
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
	/// A reusable modal-style message or confirmation dialog (library prefab:
	/// see <see cref="GLModalDialog"/>). Content-driven card height, centred buttons.
	/// The content tree is the editable XML premade <c>MessageDialog</c> (which composes
	/// the <c>CenteredButtons</c> premade); this class keeps only behaviour/result flow.
	/// </summary>
	public class GLDialog : GLModalDialog
	{
		private readonly GLLabel titleLabel;
		private readonly GLLabel messageLabel;
		private readonly GLButton ok;
		private readonly GLButton cancel;

		public string Title = string.Empty;
		public string Message = string.Empty;
		public GLDialogButtons Buttons = GLDialogButtons.Ok;

		/// <summary>Raised when a button is pressed. The dialog hides itself first.</summary>
		public EventHandler<GLDialogResultEventArgs> Result;

		protected override float ModalMaxWidth => 420f;
		protected override float ModalMinWidth => 200f;
		protected override float ModalFloorWidth => 120f;
		protected override float ModalMinHeight => 140f;
		protected override GLModalHeightMode ModalHeightMode => GLModalHeightMode.ContentDriven;
		protected override float ModalColumnSpacing => 10f;

		public GLDialog(BaseRenderer renderer) : base(renderer)
		{
			GLControl content = GLScene.InstantiatePremade("MessageDialog", renderer);
			Column.AddChild(content);

			titleLabel = (GLLabel)content.GetNode("%TitleLabel");
			titleLabel.TextColor = GLTheme.Accent;

			messageLabel = (GLLabel)content.GetNode("%MessageLabel");

			ok = (GLButton)content.GetNode("%OkButton");
			ok.OnClick += (sender, e) => Finish(PrimaryResult);
			cancel = (GLButton)content.GetNode("%CancelButton");
			cancel.OnClick += (sender, e) => Finish(SecondaryResult);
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
			OpenModal();
		}

		private void Finish(GLDialogResult result)
		{
			IsVisible = false;
			Result?.Invoke(this, new GLDialogResultEventArgs(result));
		}

		public override void KeyDown(OpenBveApi.Input.Key key)
		{
			if (!IsVisible) return;
			if (key == OpenBveApi.Input.Key.Enter || key == OpenBveApi.Input.Key.KeypadEnter) {
				Finish(PrimaryResult);
			} else if (key == OpenBveApi.Input.Key.Escape && HasSecondary) {
				Finish(SecondaryResult);
			} else {
				base.KeyDown(key);
			}
		}
	}
}
