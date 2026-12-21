using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Modal colour picker dialog wrapping <see cref="GLColorPicker"/> (GL replacement for
	/// the WinForms ColorDialog). The picker's wheel/stepper popup is drawn by the host
	/// after this dialog via <see cref="GLColorPicker.ActivePicker"/>.DrawOverlay().
	/// </summary>
	public class GLColorDialog : GLModalDialog
	{
		private readonly GLLabel titleLabel;
		private readonly GLColorPicker picker;
		private readonly GLButton ok;
		private readonly GLButton cancel;

		public string Title = string.Empty;

		/// <summary>Raised when a button is pressed. The dialog hides itself first; read
		/// <see cref="SelectedColor"/> on OK.</summary>
		public EventHandler<GLDialogResultEventArgs> Result;

		public Color24 SelectedColor
		{
			get => picker.SelectedColor;
			set => picker.SetColor(value);
		}

		protected override float ModalMaxWidth => 300f;
		protected override float ModalMinWidth => 220f;
		protected override float ModalFloorWidth => 160f;
		protected override float ModalCardHeight => 156f;
		protected override float ModalColumnSpacing => 10f;

		public GLColorDialog(BaseRenderer renderer) : base(renderer)
		{
			titleLabel = GLUI.Heading(renderer, string.Empty);
			titleLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			Column.AddChild(titleLabel);

			GLHBoxContainer pickerRow = GLUI.Row(renderer, 8f);
			pickerRow.SizeFlagsHorizontal = GLSizeFlags.Fill;
			picker = new GLColorPicker(renderer) { Size = new Vector2(140f, 24f) };
			pickerRow.AddChild(picker);
			Column.AddChild(pickerRow);

			ok = new GLButton(renderer) { Text = "OK", Size = new Vector2(84f, 26f) };
			ok.OnClick += (sender, e) => Finish(GLDialogResult.Ok);
			cancel = new GLButton(renderer) { Text = "Cancel", Size = new Vector2(84f, 26f) };
			cancel.OnClick += (sender, e) => Finish(GLDialogResult.Cancel);
			Column.AddChild(GLUI.RightButtonRow(renderer, 8f, ok, cancel));
		}

		/// <summary>Shows the dialog with the given title and initial colour.</summary>
		public void Show(string title, Color24 initial)
		{
			Title = title ?? string.Empty;
			titleLabel.Text = Title;
			picker.SetColor(initial);
			CollapsePicker();
			OpenModal();
		}

		/// <summary>Closes the dialog with a Cancel result.</summary>
		public void Cancel()
		{
			if (IsVisible) Finish(GLDialogResult.Cancel);
		}

		private void CollapsePicker()
		{
			picker.Expanded = false;
			if (GLColorPicker.ActivePicker == picker)
			{
				GLColorPicker.ActivePicker = null;
			}
		}

		private void Finish(GLDialogResult result)
		{
			CollapsePicker();
			IsVisible = false;
			Result?.Invoke(this, new GLDialogResultEventArgs(result));
		}

		public override void Hide()
		{
			CollapsePicker();
			base.Hide();
		}

		public override void KeyDown(OpenBveApi.Input.Key key)
		{
			if (!IsVisible) return;
			if (key == OpenBveApi.Input.Key.Enter || key == OpenBveApi.Input.Key.KeypadEnter)
			{
				Finish(GLDialogResult.Ok);
			}
			else if (key == OpenBveApi.Input.Key.Escape)
			{
				Finish(GLDialogResult.Cancel);
			}
			else
			{
				base.KeyDown(key);
			}
		}

		protected override void ApplyCardSize()
		{
			if (titleLabel.Text != Title) titleLabel.Text = Title;
			base.ApplyCardSize();
		}
	}
}
