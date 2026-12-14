using System;
using LibRender2;
using LibRender2.Primitives;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;

namespace OpenBve {
	/// <summary>
	/// Modal bug-report panel (GL port of the former formBugReport): problem
	/// description entry, log viewers and save-to-desktop. File/zip work is
	/// raised as events; the formMain host owns it.
	/// Library prefab based on <see cref="GLModalDialog"/>: only the content
	/// column is dialog-specific.
	/// </summary>
	internal sealed class GLBugReportPanel : GLModalDialog {
		private readonly GLLabel titleLabel;
		private readonly GLLabel descriptionLabel;
		private readonly GLLabel viewLogLabel;
		private readonly GLButton viewLogButton;
		private readonly GLLabel viewCrashLabel;
		private readonly GLButton viewCrashButton;
		private readonly GLLabel enterLabel;
		private readonly GLMultilineTextbox descriptionBox;
		private readonly GLButton saveButton;
		private readonly GLButton closeButton;

		/// <summary>Raised when the log viewer is requested.</summary>
		public EventHandler ViewLogRequested;
		/// <summary>Raised when the crash-log viewer is requested.</summary>
		public EventHandler ViewCrashLogRequested;
		/// <summary>Raised when Save is pressed; the host writes the report zip.</summary>
		public EventHandler SaveRequested;

		protected override float ModalMaxHeight => 480f;
		protected override float ModalMinWidth => 300f;
		protected override float ModalMinHeight => 260f;
		protected override float ModalFloorHeight => 200f;

		public GLBugReportPanel(BaseRenderer renderer) : base(renderer) {
			titleLabel = AddTitle(BugText("bug_report", "title"));

			descriptionLabel = GLUI.Label(renderer, BugText("bug_report", "description"));
			descriptionLabel.AutowrapMode = GLTextAutowrapMode.Word;
			descriptionLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			Column.AddChild(descriptionLabel);

			viewLogLabel = GLUI.Label(renderer, BugText("bug_report", "view_log"));
			viewLogButton = new GLButton(renderer) { Text = BugText("bug_report", "view_log_button"), Size = new Vector2(120, 30) };
			viewLogButton.OnClick += (sender, e) => ViewLogRequested?.Invoke(this, EventArgs.Empty);
			LogRow(renderer, viewLogLabel, viewLogButton);

			viewCrashLabel = GLUI.Label(renderer, BugText("bug_report", "view_crash_log"));
			viewCrashButton = new GLButton(renderer) { Text = BugText("bug_report", "view_log_button"), Size = new Vector2(120, 30) };
			viewCrashButton.OnClick += (sender, e) => ViewCrashLogRequested?.Invoke(this, EventArgs.Empty);
			LogRow(renderer, viewCrashLabel, viewCrashButton);

			enterLabel = GLUI.Label(renderer, BugText("bug_report", "enter_description"));
			enterLabel.Size = new Vector2(400, 24);
			enterLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			Column.AddChild(enterLabel);

			descriptionBox = new GLMultilineTextbox(renderer);
			descriptionBox.CustomMinimumSize = new Vector2(0.0, 80.0);
			descriptionBox.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(descriptionBox);
			Column.AddChild(descriptionBox);

			closeButton = new GLButton(renderer) { Text = BugText("packages", "button_cancel"), Size = new Vector2(90, 30) };
			closeButton.OnClick += (sender, e) => ClosePanel();
			saveButton = new GLButton(renderer) { Text = BugText("bug_report", "save"), Size = new Vector2(130, 30) };
			saveButton.OnClick += (sender, e) => SaveRequested?.Invoke(this, EventArgs.Empty);
			AddRightButtonRow(8f, closeButton, saveButton);
		}

		private void LogRow(BaseRenderer renderer, GLLabel label, GLButton button)
		{
			GLHBoxContainer row = GLUI.Row(renderer, 8f);
			label.Size = new Vector2(300, 24);
			label.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			GLUI.ExpandHorizontal(label);
			row.AddChild(label);
			row.AddChild(button);
			Column.AddChild(row);
		}

		private static string BugText(string section, string key) {
			return Translations.GetInterfaceString(HostApplication.OpenBve, new[] {section, key});
		}

		/// <summary>The user-entered problem description.</summary>
		public string DescriptionText => descriptionBox.Text;

		public void Show() {
			OpenModal();
		}

		public override void KeyDown(OpenBveApi.Input.Key key) {
			if (!IsVisible) return;
			if (key == OpenBveApi.Input.Key.Escape) {
				ClosePanel();
			} else {
				base.KeyDown(key);
			}
		}

		/// <summary>Refreshes localized title/description texts, then applies the standard card clamp.</summary>
		protected override void ApplyCardSize()
		{
			string title = BugText("bug_report", "title");
			if (titleLabel.Text != title) titleLabel.Text = title;
			string description = BugText("bug_report", "description");
			if (descriptionLabel.Text != description) descriptionLabel.Text = description;
			base.ApplyCardSize();
		}
	}
}
