using System;
using LibRender2;
using LibRender2.Primitives;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;

namespace OpenBve {
	/// <summary>
	/// Modal bug-report panel (GL port of the former formBugReport): problem
	/// description entry, log viewers and save-to-desktop. File/zip work is
	/// raised as events; the formMain host owns it.
	/// </summary>
	internal sealed class GLBugReportPanel : GLContainer {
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

		private readonly BaseRenderer renderer;
		private string wrappedDescription = string.Empty;
		private string wrappedForSource;
		private float wrappedForWidth = -1f;
		private float descriptionY;
		private Vector2 panelLocation;
		private Vector2 panelSize;
		private bool closedRaised;

		public GLBugReportPanel(BaseRenderer renderer) : base(renderer) {
			this.renderer = renderer;
			IsVisible = false;
			viewLogLabel = new GLLabel(renderer) { Text = BugText("bug_report", "view_log") };
			viewLogButton = new GLButton(renderer) { Text = BugText("bug_report", "view_log_button") };
			viewCrashLabel = new GLLabel(renderer) { Text = BugText("bug_report", "view_crash_log") };
			viewCrashButton = new GLButton(renderer) { Text = BugText("bug_report", "view_log_button") };
			enterLabel = new GLLabel(renderer) { Text = BugText("bug_report", "enter_description") };
			descriptionBox = new GLMultilineTextbox(renderer);
			saveButton = new GLButton(renderer) { Text = BugText("bug_report", "save") };
			closeButton = new GLButton(renderer) { Text = BugText("packages", "button_cancel") };
			viewLogButton.OnClick += (sender, e) => ViewLogRequested?.Invoke(this, EventArgs.Empty);
			viewCrashButton.OnClick += (sender, e) => ViewCrashLogRequested?.Invoke(this, EventArgs.Empty);
			saveButton.OnClick += (sender, e) => SaveRequested?.Invoke(this, EventArgs.Empty);
			closeButton.OnClick += (sender, e) => ClosePanel();
			Children.Add(viewLogLabel);
			Children.Add(viewLogButton);
			Children.Add(viewCrashLabel);
			Children.Add(viewCrashButton);
			Children.Add(enterLabel);
			Children.Add(descriptionBox);
			Children.Add(saveButton);
			Children.Add(closeButton);
		}

		private static string BugText(string section, string key) {
			return Translations.GetInterfaceString(HostApplication.OpenBve, new[] {section, key});
		}

		/// <summary>The user-entered problem description.</summary>
		public string DescriptionText => descriptionBox.Text;

		public void Show() {
			closedRaised = false;
			IsVisible = true;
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

		public override void PerformLayout() {
			if (!IsVisible) return;
			double width = System.Math.Min(Size.X - 80.0, 680.0);
			double height = System.Math.Min(Size.Y - 80.0, 480.0);
			if (width < 300.0) width = 300.0;
			if (height < 260.0) height = 260.0;
			if (Size.X > 40.0 && width > Size.X - 16.0) width = System.Math.Max(220.0, Size.X - 16.0);
			if (Size.Y > 40.0 && height > Size.Y - 16.0) height = System.Math.Max(200.0, Size.Y - 16.0);
			panelSize = new Vector2((float)width, (float)height);
			panelLocation = new Vector2((float)(Location.X + (Size.X - width) / 2.0), (float)(Location.Y + (Size.Y - height) / 2.0));

			float x = (float)(panelLocation.X + 16f);
			float w = (float)(width - 32.0);
			float y = (float)(panelLocation.Y + 44f);
			descriptionY = y;
			string descSource = BugText("bug_report", "description");
			if (wrappedForWidth != w || wrappedForSource != descSource) {
				wrappedDescription = GLTextUtils.Wrap(renderer.Fonts.NormalFont, descSource, w);
				wrappedForSource = descSource;
				wrappedForWidth = w;
			}
			y += wrappedDescription.Split('\n').Length * (renderer.Fonts.NormalFont.FontSize + 4f) + 10f;
			viewLogLabel.Location = new Vector2(x, y + 6f);
			viewLogLabel.Size = new Vector2(w - 130f, 24f);
			viewLogButton.Location = new Vector2(panelLocation.X + (float)width - 16f - 120f, y);
			viewLogButton.Size = new Vector2(120f, 30f);
			y += 40f;
			viewCrashLabel.Location = new Vector2(x, y + 6f);
			viewCrashLabel.Size = new Vector2(w - 130f, 24f);
			viewCrashButton.Location = new Vector2(panelLocation.X + (float)width - 16f - 120f, y);
			viewCrashButton.Size = new Vector2(120f, 30f);
			y += 40f;
			enterLabel.Location = new Vector2(x, y);
			enterLabel.Size = new Vector2(w, 24f);
			y += 28f;
			descriptionBox.Location = new Vector2(x, y);
			descriptionBox.Size = new Vector2(w, (float)(panelLocation.Y + height - 58.0 - y));
			saveButton.Location = new Vector2(panelLocation.X + (float)width - 16f - 130f, (float)(panelLocation.Y + height - 46.0));
			saveButton.Size = new Vector2(130f, 30f);
			closeButton.Location = new Vector2(panelLocation.X + (float)width - 16f - 228f, (float)(panelLocation.Y + height - 46.0));
			closeButton.Size = new Vector2(90f, 30f);
			base.PerformLayout();
		}

		public override void Draw() {
			if (!IsVisible) return;
			PerformLayout();
			renderer.Rectangle.Draw(null, Location, Size, new OpenBveApi.Colors.Color128(0f, 0f, 0f, 0.65f));
			renderer.Rectangle.DrawRounded(null, panelLocation, panelSize, (float)GLTheme.PanelRadius, GLTheme.PanelBackground);
			renderer.OpenGlString.Draw(renderer.Fonts.NormalFont, BugText("bug_report", "title"),
				new Vector2(panelLocation.X + 16f, panelLocation.Y + 14f), TextAlignment.TopLeft, GLTheme.Accent);
			GLTextUtils.DrawMultiline(renderer.OpenGlString, renderer.Fonts.NormalFont, wrappedDescription,
				new Vector2(panelLocation.X + 16f, descriptionY), renderer.Fonts.NormalFont.FontSize + 4f, GLTheme.Text);
			base.Draw();
			DrawFocusRing();
		}
	}
}
