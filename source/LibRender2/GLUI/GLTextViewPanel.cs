using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A modal read-only text viewer (log display) filling the window with a centred panel
	/// (library prefab, see <see cref="GLModalDialog"/>).
	/// </summary>
	public class GLTextViewPanel : GLModalDialog
	{
		private readonly GLLabel titleLabel;
		private readonly GLLogView logView;
		private readonly GLButton closeButton;

		public string Title = string.Empty;

		protected override float ModalMaxWidth => 760f;
		protected override float ModalMinWidth => 260f;
		protected override float ModalFloorWidth => 200f;
		protected override float ModalMinHeight => 200f;
		protected override float ModalFloorHeight => 160f;
		protected override float ModalColumnSpacing => 10f;

		public GLTextViewPanel(BaseRenderer renderer) : base(renderer)
		{
			titleLabel = AddTitle(string.Empty);

			logView = new GLLogView(renderer);
			logView.CustomMinimumSize = new Vector2(0.0, 80.0);
			logView.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(logView);
			Column.AddChild(logView);

			closeButton = new GLButton(renderer) { Text = "Close", Size = new Vector2(90f, 30f) };
			closeButton.OnClick += (sender, e) => ClosePanel();
			AddRightButtonRow(0f, closeButton);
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
			OpenModal();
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
	}
}
