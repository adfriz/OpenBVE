using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A modal read-only text viewer (log display) filling the window with a centred panel
	/// (library prefab, see <see cref="GLModalDialog"/>). The content tree is the editable
	/// XML premade <c>TextViewPanel</c>; this class keeps only data binding.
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
			GLControl content = GLScene.InstantiatePremade("TextViewPanel", renderer);
			Column.AddChild(content);

			titleLabel = (GLLabel)content.GetNode("%TitleLabel");
			titleLabel.TextColor = GLTheme.Accent;

			logView = (GLLogView)content.GetNode("%LogView");

			closeButton = (GLButton)content.GetNode("%CloseButton");
			closeButton.OnClick += (sender, e) => ClosePanel();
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

		public override void KeyDown(OpenBveApi.Input.Key key)
		{
			if (!IsVisible) return;
			if (key == OpenBveApi.Input.Key.Escape) {
				ClosePanel();
			} else {
				base.KeyDown(key);
			}
		}
	}
}
