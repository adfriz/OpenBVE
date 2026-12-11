using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenTK.Input;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A movable, resizable, modeless GLUI window showing the current log snapshot.
	/// Unlike the old WinForms dialog it uses no platform UI toolkit, so it works
	/// identically on every host. The window frame comes from <see cref="GLWindow"/>.
	/// </summary>
	public class GLMessageLog : GLWindow
	{
		private enum StatusSeverity
		{
			Success,
			Error
		}

		private const float ButtonRowHeight = 30f;

		private readonly GLButton saveButton;
		private readonly GLButton copyButton;
		private readonly GLLogView logView;
		private readonly List<LogMessage> messages = new List<LogMessage>();
		private GLFileDialog saveDialog;
		private string status = string.Empty;
		private StatusSeverity statusSeverity = StatusSeverity.Success;
		private GLContainer previousFocusRoot;

		/// <summary>
		/// Host-provided clipboard action. The GLUI window itself is toolkit-independent;
		/// the host supplies whichever clipboard call is appropriate for its platform.
		/// </summary>
		public Action<string> CopyHandler;

		/// <summary>True while the Save dialog is open and needs exclusive input.</summary>
		public bool HasModalOverlay => saveDialog != null && saveDialog.IsVisible;

		public override bool HandlesMouseWheel => IsVisible && (HasModalOverlay || logView.HandlesMouseWheel);

		public GLMessageLog(BaseRenderer renderer) : base(renderer)
		{
			Title = "Message Log";
			ShadowStrength = 0f;
			Size = new Vector2(560f, 360f);
			// No FooterHeight reservation: the footer button row lives inside the content
			// container (bottom row of its VBox), matching the old footer geometry.
			// The log area must stay translucent or it paints an opaque rectangle over
			// the window's frosted backdrop.
			logView = new GLLogView(renderer)
			{
				IsVisible = true,
				ZebraStriping = true
			};
			logView.SetThemeBackground(() => StyleColor(GLStyleKey.LogSurface, () => GLTheme.LogSurface));
			// Resolve row colours on every draw so switching palettes restyles existing messages
			logView.LineColorResolver = i => i >= 0 && i < messages.Count
				? ColorFor(messages[i].Type)
				: StyleColor(GLStyleKey.Text, () => GLTheme.Text);
			saveButton = new GLButton(renderer) { Text = "Save to file", Size = new Vector2(112f, 26f) };
			saveButton.OnClick += (sender, e) => ShowSaveDialog();
			copyButton = new GLButton(renderer) { Text = "Copy", Size = new Vector2(80f, 26f) };
			copyButton.OnClick += (sender, e) => CopyToClipboard();
			GLVBoxContainer contentColumn = GLUI.Column(renderer, 6f);
			contentColumn.Name = "ContentColumn";
			ContentContainer.AddChild(contentColumn);
			logView.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(logView);
			contentColumn.AddChild(logView);
			GLHBoxContainer footerRow = GLUI.Row(renderer, 6f);
			footerRow.CustomMinimumSize = new Vector2(0.0, ButtonRowHeight);
			footerRow.SizeFlagsHorizontal = GLSizeFlags.Fill;
			contentColumn.AddChild(footerRow);
			footerRow.AddChild(saveButton);
			footerRow.AddChild(copyButton);
			GLSpacer footerSpacer = GLUI.Spacer(renderer, 1, 1);
			GLUI.ExpandHorizontal(footerSpacer);
			footerRow.AddChild(footerSpacer);
			CloseButton.FocusMode = GLFocusMode.All;
			logView.FocusMode = GLFocusMode.All;
			saveButton.FocusMode = GLFocusMode.All;
			copyButton.FocusMode = GLFocusMode.All;
			UpdateActions();
		}

		/// <summary>Disables actions which have nothing to act on.</summary>
		private void UpdateActions()
		{
			bool hasMessages = messages.Count > 0;
			saveButton.Enabled = hasMessages;
			copyButton.Enabled = hasMessages;
			if (FocusedControl != null && !FocusedControl.CanFocus) FocusedControl = null;
			UpdateFocusVisuals();
		}

		/// <summary>
		/// Drops the log's keyboard focus when a mouse-down lands outside the focused control.
		/// Hosts must call this before routing a click, since clicks outside the window never
		/// reach the log itself.
		/// </summary>
		public void ClearFocusOutside(int x, int y)
		{
			if (!IsVisible) return;
			GLControl focused = FocusedControl;
			if (focused == null || !ReferenceEquals(focused.Root, this) || focused.HitTest(x, y)) return;
			FocusedControl = null;
			UpdateFocusVisuals();
		}

		/// <summary>Sets the persistent footer feedback and its severity token.</summary>
		private void SetStatus(string message, StatusSeverity severity)
		{
			status = message ?? string.Empty;
			statusSeverity = severity;
		}

		/// <summary>Keeps the keyboard focus ring in sync with the shared focus target.</summary>
		private void UpdateFocusVisuals()
		{
			List<GLControl> focusable = FocusableControls();
			for (int i = 0; i < focusable.Count; i++)
			{
				focusable[i].KeyboardFocused = ReferenceEquals(focusable[i], FocusedControl);
			}
		}

		private GLFileDialog SaveDialog
		{
			get
			{
				if (saveDialog == null)
				{
					saveDialog = new GLFileDialog(Renderer);
					saveDialog.Result += OnSaveResult;
					AddChild(saveDialog);
				}
				return saveDialog;
			}
		}

		/// <summary>Replaces the displayed entries with the supplied log snapshot.</summary>
		public void SetMessages(IEnumerable<LogMessage> newMessages)
		{
			messages.Clear();
			logView.Clear();
			if (newMessages != null)
			{
				foreach (LogMessage message in newMessages)
				{
					if (message == null) continue;
					messages.Add(message);
					string text = "[" + TagFor(message.Type) + "] " + (message.Text ?? string.Empty);
					if (message.FileNotFound)
					{
						text = "[MISSING] " + text;
					}
					logView.Add(text, ColorFor(message.Type));
				}
			}
			SetStatus(string.Empty, StatusSeverity.Success);
			UpdateActions();
		}

		private static string TagFor(MessageType type)
		{
			switch (type)
			{
				case MessageType.Critical: return "CRITICAL";
				case MessageType.Error: return "ERROR";
				case MessageType.Warning: return "WARNING";
				default: return "INFO";
			}
		}

		/// <summary>Resolves a severity colour through this window's style, then the active palette.</summary>
		private Color128 ColorFor(MessageType type)
		{
			switch (type)
			{
				case MessageType.Critical: return StyleColor(GLStyleKey.LogCritical, () => GLTheme.LogCritical);
				case MessageType.Error: return StyleColor(GLStyleKey.LogError, () => GLTheme.LogError);
				case MessageType.Warning: return StyleColor(GLStyleKey.LogWarning, () => GLTheme.LogWarning);
				default: return StyleColor(GLStyleKey.LogInfo, () => GLTheme.LogInfo);
			}
		}

		/// <summary>Plain text matching the old dialog's Save-to-file output.</summary>
		private string BuildSaveText()
		{
			StringBuilder builder = new StringBuilder();
			foreach (LogMessage message in messages) builder.AppendLine(message.Text ?? string.Empty);
			return builder.ToString();
		}

		/// <summary>Tab-separated text matching the old dialog's Copy-to-clipboard output.</summary>
		private string BuildCopyText()
		{
			StringBuilder builder = new StringBuilder();
			foreach (LogMessage message in messages)
			{
				builder.Append('[').Append(TagFor(message.Type)).Append("]\t\t").Append(message.Text ?? string.Empty).AppendLine();
			}
			return builder.ToString();
		}

		private void CopyToClipboard()
		{
			if (CopyHandler == null)
			{
				SetStatus("Clipboard unavailable on this host", StatusSeverity.Error);
				return;
			}
			try
			{
				CopyHandler(BuildCopyText());
				SetStatus("Copied to clipboard", StatusSeverity.Success);
			}
			catch (Exception)
			{
				SetStatus("Clipboard unavailable on this host", StatusSeverity.Error);
			}
		}

		private void ShowSaveDialog()
		{
			GLFileDialog dialog = SaveDialog;
			dialog.Size = new Vector2(Renderer.Screen.Width, Renderer.Screen.Height);
			dialog.Location = new Vector2(-Location.X, -Location.Y);
			dialog.Show(Directory.GetCurrentDirectory(), "Save message log", GLFileDialogMode.SaveFile, "*.txt");
			dialog.NameField.GrabFocus();
			SetStatus(string.Empty, StatusSeverity.Success);
		}

		private void OnSaveResult(object sender, GLDialogResultEventArgs e)
		{
			if (e.Result != GLDialogResult.Ok) return;
			try
			{
				File.WriteAllText(saveDialog.FileName, BuildSaveText(), Encoding.UTF8);
				SetStatus("Saved: " + Path.GetFileName(saveDialog.FileName), StatusSeverity.Success);
			}
			catch (Exception ex)
			{
				SetStatus("Save failed: " + ex.Message, StatusSeverity.Error);
			}
		}

		public override void Show()
		{
			if (!IsVisible) previousFocusRoot = FocusRoot;
			base.Show();
			UseAsFocusRoot();
			UpdateFocusVisuals();
		}

		public override void Hide()
		{
			List<GLControl> focusable = FocusableControls();
			base.Hide();
			for (int i = 0; i < focusable.Count; i++) focusable[i].KeyboardFocused = false;
			if (FocusedControl != null && ReferenceEquals(FocusedControl.Root, this)) FocusedControl = null;
			if (ReferenceEquals(FocusRoot, this)) FocusRoot = previousFocusRoot;
			previousFocusRoot = null;
			if (saveDialog != null) saveDialog.Hide();
		}

		public override void PerformLayout()
		{
			if (!IsVisible) return;
			// The save overlay is a fullscreen modal that must escape the window bounds,
			// so its rect is positioned directly (popup positioning, not sibling layout).
			// All window content rects come from the containers in the base class.
			if (HasModalOverlay)
			{
				saveDialog.Location = new Vector2(-Location.X, -Location.Y);
				saveDialog.Size = new Vector2(Renderer.Screen.Width, Renderer.Screen.Height);
			}
			base.PerformLayout();
			UpdateFocusVisuals();
		}

		protected override void DrawContent()
		{
			if (string.IsNullOrEmpty(status)) return;
			float x = (float)(copyButton.Location.X + copyButton.Size.X + 16f);
			float maxWidth = (float)(Location.X + Size.X - Margin - x);
			if (maxWidth <= 0f) return;
			var font = Renderer.Fonts.NormalFont;
			string glyph = statusSeverity == StatusSeverity.Success ? "[OK] " : "[!] ";
			Color128 color = statusSeverity == StatusSeverity.Success
				? StyleColor(GLStyleKey.LogSuccess, () => GLTheme.LogSuccess)
				: StyleColor(GLStyleKey.LogError, () => GLTheme.LogError);
			string text = GLTextUtils.Truncate(font, glyph + status, maxWidth);
			Renderer.OpenGlString.Draw(font, text,
				new Vector2(x, Location.Y + Size.Y - ButtonRowHeight - Margin + 6f),
				TextAlignment.TopLeft, color);
		}

		protected override void OnContentMouseDown(int x, int y)
		{
			if (HasModalOverlay)
			{
				saveDialog.MouseDown(x, y);
				return;
			}
			base.OnContentMouseDown(x, y);
		}

		protected override void OnContentMouseMove(int x, int y)
		{
			if (HasModalOverlay)
			{
				saveDialog.MouseMove(x, y);
				return;
			}
			base.OnContentMouseMove(x, y);
		}

		protected override void OnContentMouseUp(int x, int y)
		{
			if (HasModalOverlay)
			{
				saveDialog.MouseUp(x, y);
				return;
			}
			base.OnContentMouseUp(x, y);
		}

		protected override void OnContentMouseWheel(int delta)
		{
			if (HasModalOverlay)
			{
				saveDialog.MouseWheel(delta);
				return;
			}
			base.OnContentMouseWheel(delta);
		}

		public override void KeyDown(Key key)
		{
			if (!IsVisible) return;
			if (HasModalOverlay)
			{
				if (key == Key.Escape)
				{
					saveDialog.Cancel();
					return;
				}
				if (GLControl.FocusedControl != null && GLControl.FocusedControl.IsVisible)
				{
					GLControl.FocusedControl.KeyDown(key);
				}
				return;
			}
			if (key == Key.Escape)
			{
				Hide();
				return;
			}
			if (key == Key.Tab)
			{
				KeyboardState keyboard = Keyboard.GetState();
				bool backwards = keyboard.IsKeyDown(Key.LShift) || keyboard.IsKeyDown(Key.RShift);
				if (backwards) GLControl.FocusPrevious();
				else GLControl.FocusNext();
				UpdateFocusVisuals();
				return;
			}
			if (key == Key.Enter || key == Key.KeypadEnter || key == Key.Space)
			{
				if (FocusedControl != null && FocusedControl.IsVisible) FocusedControl.OnActivate();
				return;
			}
			logView.KeyDown(key);
		}
	}
}
