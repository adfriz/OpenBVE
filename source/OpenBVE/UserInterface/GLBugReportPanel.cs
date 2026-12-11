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
	/// Pure container composition: CenterContainer root -> PanelContainer card ->
	/// Margin -> VBox (title, wrapped description, log rows, expanding description
	/// box, button row). The root sort only clamps the card size to the window.
	/// </summary>
	internal sealed class GLBugReportPanel : GLCenterContainer {
		private readonly GLPanelContainer card;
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
		/// <summary>Raised when the panel closes.</summary>
		public EventHandler Closed;

		private bool closedRaised;
		private readonly BaseRenderer renderer;

		public GLBugReportPanel(BaseRenderer renderer) : base(renderer) {
			this.renderer = renderer;
			IsVisible = false;

			card = new GLPanelContainer(renderer) { Padding = 0f, Name = "Card" };
			AddChild(card);
			GLMarginContainer margin = new GLMarginContainer(renderer)
			{
				MarginLeft = 16f, MarginTop = 12f, MarginRight = 16f, MarginBottom = 16f, Name = "Margin"
			};
			card.AddChild(margin);
			GLVBoxContainer column = GLUI.Column(renderer, 8f);
			column.Name = "Column";
			margin.AddChild(column);

			titleLabel = GLUI.Label(renderer, BugText("bug_report", "title"));
			titleLabel.TextColor = GLTheme.Accent;
			column.AddChild(titleLabel);

			descriptionLabel = GLUI.Label(renderer, BugText("bug_report", "description"));
			descriptionLabel.AutowrapMode = GLTextAutowrapMode.Word;
			descriptionLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(descriptionLabel);

			viewLogLabel = GLUI.Label(renderer, BugText("bug_report", "view_log"));
			viewLogButton = new GLButton(renderer) { Text = BugText("bug_report", "view_log_button"), Size = new Vector2(120, 30) };
			viewLogButton.OnClick += (sender, e) => ViewLogRequested?.Invoke(this, EventArgs.Empty);
			LogRow(renderer, column, viewLogLabel, viewLogButton);

			viewCrashLabel = GLUI.Label(renderer, BugText("bug_report", "view_crash_log"));
			viewCrashButton = new GLButton(renderer) { Text = BugText("bug_report", "view_log_button"), Size = new Vector2(120, 30) };
			viewCrashButton.OnClick += (sender, e) => ViewCrashLogRequested?.Invoke(this, EventArgs.Empty);
			LogRow(renderer, column, viewCrashLabel, viewCrashButton);

			enterLabel = GLUI.Label(renderer, BugText("bug_report", "enter_description"));
			enterLabel.Size = new Vector2(400, 24);
			enterLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			column.AddChild(enterLabel);

			descriptionBox = new GLMultilineTextbox(renderer);
			descriptionBox.CustomMinimumSize = new Vector2(0.0, 80.0);
			descriptionBox.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(descriptionBox);
			column.AddChild(descriptionBox);

			GLHBoxContainer buttonRow = GLUI.Row(renderer, 8f);
			buttonRow.Name = "ButtonRow";
			column.AddChild(buttonRow);
			GLSpacer spacer = GLUI.Spacer(renderer, 1, 1);
			GLUI.ExpandHorizontal(spacer);
			buttonRow.AddChild(spacer);
			closeButton = new GLButton(renderer) { Text = BugText("packages", "button_cancel"), Size = new Vector2(90, 30) };
			closeButton.OnClick += (sender, e) => ClosePanel();
			buttonRow.AddChild(closeButton);
			saveButton = new GLButton(renderer) { Text = BugText("bug_report", "save"), Size = new Vector2(130, 30) };
			saveButton.OnClick += (sender, e) => SaveRequested?.Invoke(this, EventArgs.Empty);
			buttonRow.AddChild(saveButton);
		}

		private static void LogRow(BaseRenderer renderer, GLVBoxContainer column, GLLabel label, GLButton button)
		{
			GLHBoxContainer row = GLUI.Row(renderer, 8f);
			label.Size = new Vector2(300, 24);
			label.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			GLUI.ExpandHorizontal(label);
			row.AddChild(label);
			row.AddChild(button);
			column.AddChild(row);
		}

		private static string BugText(string section, string key) {
			return Translations.GetInterfaceString(HostApplication.OpenBve, new[] {section, key});
		}

		/// <summary>The user-entered problem description.</summary>
		public string DescriptionText => descriptionBox.Text;

		public void Show() {
			closedRaised = false;
			IsVisible = true;
			QueueSort();
			PerformLayout();
		}

		public void Hide() {
			IsVisible = false;
		}

		private void ClosePanel() {
			IsVisible = false;
			if (!closedRaised) {
				closedRaised = true;
				Closed?.Invoke(this, EventArgs.Empty);
			}
		}

		public override void KeyDown(OpenTK.Input.Key key) {
			if (!IsVisible) return;
			if (key == OpenTK.Input.Key.Escape) {
				ClosePanel();
			} else {
				base.KeyDown(key);
			}
		}

		/// <summary>Root sort: clamp the card to the legacy modal size, refresh localized texts, then let CenterContainer centre it.</summary>
		public override void PerformLayout() {
			if (!IsVisible) return;
			string description = BugText("bug_report", "description");
			if (descriptionLabel.Text != description) descriptionLabel.Text = description;
			double width = System.Math.Min(Size.X - 80.0, 680.0);
			double height = System.Math.Min(Size.Y - 80.0, 480.0);
			if (width < 300.0) width = 300.0;
			if (height < 260.0) height = 260.0;
			if (Size.X > 40.0 && width > Size.X - 16.0) width = System.Math.Max(220.0, Size.X - 16.0);
			if (Size.Y > 40.0 && height > Size.Y - 16.0) height = System.Math.Max(200.0, Size.Y - 16.0);
			card.CustomMinimumSize = new Vector2((float)width, (float)height);
			card.CustomMaximumSize = new Vector2((float)System.Math.Max(220.0, Size.X - 16.0), (float)System.Math.Max(200.0, Size.Y - 16.0));
			base.PerformLayout();
		}

		public override void Draw() {
			if (!IsVisible) return;
			PerformLayout();
			renderer.Rectangle.Draw(null, Location, Size, new OpenBveApi.Colors.Color128(0f, 0f, 0f, 0.65f));
			base.Draw();
		}
	}
}
