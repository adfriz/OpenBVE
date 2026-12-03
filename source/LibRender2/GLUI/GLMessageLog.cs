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
		private const float ButtonRowHeight = 30f;

		private readonly GLButton saveButton;
		private readonly GLButton copyButton;
		private readonly GLLogView logView;
		private readonly List<LogMessage> messages = new List<LogMessage>();
		private GLFileDialog saveDialog;
		private string status = string.Empty;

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
			FooterHeight = ButtonRowHeight + Margin;
			// The log area must stay translucent or it paints an opaque rectangle over
			// the window's frosted backdrop.
			logView = new GLLogView(renderer)
			{
				IsVisible = true,
				ZebraStriping = true,
				BackgroundColor = new Color128(0.05f, 0.06f, 0.07f, 0.12f)
			};
			saveButton = new GLButton(renderer) { Text = "Save to file", Size = new Vector2(112f, 26f) };
			saveButton.OnClick += (sender, e) => ShowSaveDialog();
			copyButton = new GLButton(renderer) { Text = "Copy", Size = new Vector2(80f, 26f) };
			copyButton.OnClick += (sender, e) => CopyToClipboard();
			Children.Add(logView);
			Children.Add(saveButton);
			Children.Add(copyButton);
		}

		private GLFileDialog SaveDialog
		{
			get
			{
				if (saveDialog == null)
				{
					saveDialog = new GLFileDialog(Renderer);
					saveDialog.Result += OnSaveResult;
					Children.Add(saveDialog);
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
			status = string.Empty;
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

		private static Color128 ColorFor(MessageType type)
		{
			switch (type)
			{
				case MessageType.Critical: return new Color128(1f, 0.30f, 0.30f, 1f);
				case MessageType.Error: return new Color128(1f, 0.48f, 0.48f, 1f);
				case MessageType.Warning: return new Color128(1f, 0.82f, 0.35f, 1f);
				default: return new Color128(0.62f, 0.86f, 1f, 1f);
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
				status = "Clipboard unavailable on this host";
				return;
			}
			try
			{
				CopyHandler(BuildCopyText());
				status = "Copied to clipboard";
			}
			catch (Exception)
			{
				status = "Clipboard unavailable on this host";
			}
		}

		private void ShowSaveDialog()
		{
			GLFileDialog dialog = SaveDialog;
			dialog.Size = new Vector2(Renderer.Screen.Width, Renderer.Screen.Height);
			dialog.Location = new Vector2(-Location.X, -Location.Y);
			dialog.Show(Directory.GetCurrentDirectory(), "Save message log", GLFileDialogMode.SaveFile, "*.txt");
			GLControl.FocusedControl = dialog.NameField;
			status = string.Empty;
		}

		private void OnSaveResult(object sender, GLDialogResultEventArgs e)
		{
			if (e.Result != GLDialogResult.Ok) return;
			try
			{
				File.WriteAllText(saveDialog.FileName, BuildSaveText(), Encoding.UTF8);
				status = "Saved: " + Path.GetFileName(saveDialog.FileName);
			}
			catch (Exception ex)
			{
				status = "Save failed: " + ex.Message;
			}
		}

		public override void Hide()
		{
			base.Hide();
			if (saveDialog != null) saveDialog.Hide();
		}

		public override void PerformLayout()
		{
			if (!IsVisible) return;
			if (HasModalOverlay)
			{
				saveDialog.Location = new Vector2(-Location.X, -Location.Y);
				saveDialog.Size = new Vector2(Renderer.Screen.Width, Renderer.Screen.Height);
			}
			base.PerformLayout();
			float buttonY = (float)(Location.Y + Size.Y - ButtonRowHeight - Margin);
			saveButton.Location = new Vector2((float)(Location.X + Margin), buttonY);
			copyButton.Location = new Vector2((float)(Location.X + Margin + saveButton.Size.X + 6f), buttonY);
			logView.Location = ContentLocation;
			logView.Size = ContentSize;
		}

		protected override void DrawContent()
		{
			if (string.IsNullOrEmpty(status)) return;
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, status,
				new Vector2(copyButton.Location.X + copyButton.Size.X + 16f, Location.Y + Size.Y - ButtonRowHeight - Margin + 6f),
				TextAlignment.TopLeft, GLTheme.DimmedText);
		}

		protected override void OnContentMouseDown(int x, int y)
		{
			if (HasModalOverlay)
			{
				saveDialog.MouseDown(x, y);
				return;
			}
			if (saveButton.HitTest(x, y))
			{
				saveButton.MouseDown(x, y);
				return;
			}
			if (copyButton.HitTest(x, y))
			{
				copyButton.MouseDown(x, y);
				return;
			}
			if (logView.HitTest(x, y)) logView.MouseDown(x, y);
		}

		protected override void OnContentMouseMove(int x, int y)
		{
			if (HasModalOverlay)
			{
				saveDialog.MouseMove(x, y);
				return;
			}
			UpdateButtonHover(saveButton, x, y);
			UpdateButtonHover(copyButton, x, y);
			if (logView.HitTest(x, y) || logView.IsPointerCaptured) logView.MouseMove(x, y);
			else logView.ClearHover();
		}

		private static void UpdateButtonHover(GLButton button, int x, int y)
		{
			if (button.HitTest(x, y) || button.IsPressed) button.MouseMove(x, y);
			else button.ClearHover();
		}

		protected override void OnContentMouseUp(int x, int y)
		{
			if (HasModalOverlay)
			{
				saveDialog.MouseUp(x, y);
				return;
			}
			saveButton.MouseUp(x, y);
			copyButton.MouseUp(x, y);
			logView.MouseUp(x, y);
		}

		protected override void OnContentMouseWheel(int delta)
		{
			if (HasModalOverlay) saveDialog.MouseWheel(delta);
			else logView.MouseWheel(delta);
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
			logView.KeyDown(key);
		}
	}
}
