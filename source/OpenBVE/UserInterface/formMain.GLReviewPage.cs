using System;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Windows.Forms;
using LibRender2;
using LibRender2.Primitives;
using LibRender2.Textures;
using OpenBve.Graphics;
using OpenBveApi;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenTK.Graphics.OpenGL;
using Path = OpenBveApi.Path;
using Vector2 = OpenBveApi.Math.Vector2;

namespace OpenBve {
	internal partial class formMain {
		// GLUI review page: native GLUI implementation (no WinForms mirroring, no
		// WinForms fallback), mirroring the GLUI start page hosting pattern.
		// Conditions, rating and score-log values are read from the game log
		// state populated by Interface.LoadLogs(); exports keep the native
		// SaveFileDialog (dialogs are not page content).
		private OpenTK.GLControl glReviewControl;
		private NewRenderer glReviewRenderer;
		private GLPanelContainer glReviewRoot;
		private GLReviewPanel glReviewPanel;
		private bool glReviewReady;
		private bool glReviewFailed;

		private void GlReviewPageOnLoad(object sender, EventArgs e) {
			SetupGLReviewPage();
		}

		private void SetupGLReviewPage() {
			try {
				glReviewRenderer = new NewRenderer(Program.CurrentHost, Interface.CurrentOptions, Program.FileSystem);
				glReviewRenderer.Screen.Width = panelReview.Width;
				glReviewRenderer.Screen.Height = panelReview.Height;

				glReviewControl = new OpenTK.GLControl {
					Dock = DockStyle.Fill,
					VSync = false,
					BackColor = Color.Gray
				};
				glReviewControl.Load += GlReviewControlLoad;
				glReviewControl.Paint += GlReviewControlPaint;
				// Layout runs in units scaled by the display factor (fonts are sized by
				// the same factor); mouse coords arrive in surface pixels.
				int ScaleX(int x) => (int)(x * glReviewRenderer.ScaleFactor.X);
				int ScaleY(int y) => (int)(y * glReviewRenderer.ScaleFactor.Y);
				glReviewControl.MouseDown += (s, e) => {
					if (e.Button == MouseButtons.Left && glReviewReady) {
						glReviewControl.Focus();
						glReviewRoot.MouseDown(ScaleX(e.X), ScaleY(e.Y));
						glReviewControl.Invalidate();
					}
				};
				glReviewControl.MouseMove += (s, e) => {
					if (glReviewReady) {
						glReviewRoot.MouseMove(ScaleX(e.X), ScaleY(e.Y));
						glReviewControl.Invalidate();
					}
				};
				glReviewControl.MouseUp += (s, e) => {
					if (e.Button == MouseButtons.Left && glReviewReady) {
						glReviewRoot.MouseUp(ScaleX(e.X), ScaleY(e.Y));
						glReviewControl.Invalidate();
					}
				};
				glReviewControl.MouseWheel += (s, e) => {
					if (glReviewReady) {
						glReviewRoot.MouseWheel(e.Delta / 120);
						glReviewControl.Invalidate();
					}
				};
				// Keyboard forwarding (dropdown, table navigation): WinForms host -> GLUI focused control.
				glReviewControl.TabStop = false;
				glReviewControl.PreviewKeyDown += (s, e) => {
					if (!glReviewReady) return;
					if (e.KeyCode == Keys.Tab) {
						if (e.Shift) glReviewRoot.MoveFocusPrevious();
						else glReviewRoot.MoveFocusNext();
						e.IsInputKey = true;
						glReviewControl.Invalidate();
					}
				};
				glReviewControl.KeyDown += (s, e) => {
					if (!glReviewReady || e.KeyCode == Keys.Tab) return;
					OpenTK.Input.Key? key = WinFormsKeyToOpenTK(e.KeyCode);
					if (key != null) {
						GLControl.FocusedControl?.KeyDown(key.Value);
						glReviewControl.Invalidate();
					}
				};
				glReviewControl.Resize += (s, e) => glReviewControl.Invalidate();
				// GLUI-only review page: the legacy WinForms review controls are removed
				// from the panel outright; there is no WinForms fallback to revive.
				for (int i = panelReview.Controls.Count - 1; i >= 0; i--) {
					panelReview.Controls.RemoveAt(i);
				}
				panelReview.Controls.Add(glReviewControl);
				glReviewControl.BringToFront();
				Closed += GlReviewOnClosed;
			} catch (Exception ex) {
				FailGLReviewPage(ex);
			}
		}

		private void GlReviewControlLoad(object sender, EventArgs e) {
			try {
				glReviewControl.MakeCurrent();
				if (Program.Renderer.TextureManager == null) {
					ConstructorInfo ctor = typeof(TextureManager).GetConstructor(
						BindingFlags.NonPublic | BindingFlags.Instance, null,
						new[] {typeof(OpenBveApi.Hosts.HostInterface), typeof(BaseRenderer)}, null);
					Program.Renderer.TextureManager = (TextureManager)ctor.Invoke(new object[] {Program.CurrentHost, Program.Renderer});
				}
				// Renderer.Initialize registers textures, which needs the texture plugins loaded.
				EnsureGLPlugins();
				glReviewRenderer.Initialize();
				BuildGLReviewPage();
				PopulateGLReviewPage();
				glReviewReady = true;
				glReviewControl.Invalidate();
			} catch (Exception ex) {
				FailGLReviewPage(ex);
			}
		}

		private void BuildGLReviewPage() {
			BaseRenderer renderer = glReviewRenderer;

			glReviewRoot = GLUI.PanelContainer(renderer, panelReview.Width, panelReview.Height, 0f);
			glReviewRoot.Location = new Vector2(0, 0);
			glReviewRoot.Size = new Vector2(panelReview.Width, panelReview.Height);
			glReviewRoot.CornerRadius = 0f;

			glReviewPanel = GLUI.ReviewPanel(renderer, panelReview.Width, panelReview.Height);
			glReviewPanel.PenaltiesCheck.OnCheckedChanged += (s, e) => ShowGLScoreLog(glReviewPanel.PenaltiesCheck.Checked);
			glReviewPanel.ScoreExportButton.OnClick += (s, e) => ExportGLScore();
			glReviewPanel.BlackBoxExportButton.OnClick += (s, e) => ExportGLBlackBox();
			// GLPanelContainer fills its child with the inner area (padding 0 = full size).
			glReviewRoot.Children.Add(glReviewPanel);
		}

		/// <summary>Localised review-page string straight from the translation table (no WinForms label reads).</summary>
		private static string GLReviewText(params string[] keys) {
			return Translations.GetInterfaceString(HostApplication.OpenBve, keys);
		}

		private void PopulateGLReviewPage() {
			if (glReviewPanel == null) {
				return;
			}
			CultureInfo culture = CultureInfo.InvariantCulture;
			GLReviewPanel panel = glReviewPanel;

			panel.Title.Text = GLReviewText("review", "title");
			panel.ConditionsHeader.Text = GLReviewText("review", "conditions");
			panel.RouteTitle.Text = GLReviewText("review", "conditions_route");
			panel.RouteCaption.Text = GLReviewText("review", "conditions_route_file");
			panel.RouteValue.Text = Game.LogRouteName;
			panel.TrainTitle.Text = GLReviewText("review", "conditions_train");
			panel.TrainCaption.Text = GLReviewText("review", "conditions_train_folder");
			panel.TrainValue.Text = Game.LogTrainName;
			panel.DateTimeTitle.Text = GLReviewText("review", "conditions_datetime");
			panel.DateCaption.Text = GLReviewText("review", "conditions_datetime_date");
			panel.DateValue.Text = Game.LogDateTime.ToString("yyyy-MM-dd", culture);
			panel.TimeCaption.Text = GLReviewText("review", "conditions_datetime_time");
			panel.TimeValue.Text = Game.LogDateTime.ToString("HH:mm:ss", culture);

			panel.ScoreHeader.Text = GLReviewText("review", "score");
			panel.ModeCaption.Text = GLReviewText("review", "score_rating_mode");
			switch (Interface.CurrentOptions.PreviousGameMode) {
				case GameMode.Arcade: panel.ModeValue.Text = GLReviewText("mode", "arcade"); break;
				case GameMode.Normal: panel.ModeValue.Text = GLReviewText("mode", "normal"); break;
				case GameMode.Expert: panel.ModeValue.Text = GLReviewText("mode", "expert"); break;
				default: panel.ModeValue.Text = GLReviewText("mode", "unknown"); break;
			}
			panel.AchievedCaption.Text = GLReviewText("review", "score_rating_achieved");
			panel.AchievedValue.Text = Game.CurrentScore.CurrentValue.ToString(culture);
			panel.MaximumCaption.Text = GLReviewText("review", "score_rating_maximum");
			panel.MaximumValue.Text = Game.CurrentScore.Maximum.ToString(culture);
			panel.RatioCaption.Text = GLReviewText("review", "score_rating_ratio");

			double ratio = Game.CurrentScore.Maximum == 0 ? 0.0 : Game.CurrentScore.CurrentValue / (double)Game.CurrentScore.Maximum;
			if (ratio < 0.0) ratio = 0.0;
			if (ratio > 1.0) ratio = 1.0;
			panel.RatioValue.Text = (100.0 * ratio).ToString("0.00", culture) + @"%";
			int index = (int)Math.Floor(ratio * Translations.RatingsCount);
			if (index >= Translations.RatingsCount) index = Translations.RatingsCount - 1;
			if (Game.CurrentScore.Maximum == 0) {
				panel.RatingColor.Color = ToGLColor(Color.Gray);
				panel.RatingDescription.Text = GLReviewText("rating", "unknown");
			} else {
				Color[] Colors = { Color.PaleVioletRed, Color.IndianRed, Color.Peru, Color.Goldenrod, Color.DarkKhaki, Color.YellowGreen, Color.MediumSeaGreen, Color.MediumAquamarine, Color.SkyBlue, Color.CornflowerBlue };
				panel.RatingColor.Color = ToGLColor(index >= 0 && index < Colors.Length ? Colors[index] : Color.Gray);
				panel.RatingDescription.Text = GLReviewText("rating", index.ToString(culture));
			}

			panel.ScoreLogTitle.Text = GLReviewText("review", "score_log");
			panel.ScoreTable.Clear();
			panel.ScoreTable.AddColumn(GLReviewText("review", "score_log_list_time"), 90f);
			panel.ScoreTable.AddColumn(GLReviewText("review", "score_log_list_position"), 100f);
			panel.ScoreTable.AddColumn(GLReviewText("review", "score_log_list_value"), 100f);
			panel.ScoreTable.AddColumn(GLReviewText("review", "score_log_list_cumulative"), 120f);
			panel.ScoreTable.AddColumn(GLReviewText("review", "score_log_list_reason"), 260f);
			panel.PenaltiesCheck.Text = GLReviewText("review", "score_log_penalties");
			panel.ScoreExportButton.Text = GLReviewText("review", "score_log_export");
			ShowGLScoreLog(panel.PenaltiesCheck.Checked);

			panel.BlackBoxHeader.Text = GLReviewText("review", "blackbox");
			panel.BlackBoxFormatLabel.Text = GLReviewText("review", "blackbox_format");
			panel.BlackBoxFormatDropdown.Items.Clear();
			panel.BlackBoxFormatDropdown.Items.Add(GLReviewText("review", "blackbox_format_csv"));
			panel.BlackBoxFormatDropdown.Items.Add(GLReviewText("review", "blackbox_format_text"));
			panel.BlackBoxFormatDropdown.SelectedIndex = 1;
			panel.BlackBoxExportButton.Text = GLReviewText("review", "blackbox_export");
			bool blackBoxEnabled = Game.BlackBoxEntries.Count > 0;
			panel.BlackBoxHeader.Enabled = blackBoxEnabled;
			panel.BlackBoxFormatLabel.Enabled = blackBoxEnabled;
			panel.BlackBoxFormatDropdown.Enabled = blackBoxEnabled;
			panel.BlackBoxExportButton.Enabled = blackBoxEnabled;
			glReviewControl?.Invalidate();
		}

		private static Color128 ToGLColor(Color color) {
			return new Color128(color.R / 255f, color.G / 255f, color.B / 255f, 1f);
		}

		private void ShowGLScoreLog(bool penaltiesOnly) {
			if (glReviewPanel == null) {
				return;
			}
			CultureInfo culture = CultureInfo.InvariantCulture;
			glReviewPanel.ScoreTable.Rows.Clear();
			int sum = 0;
			for (int i = 0; i < Game.ScoreLogs.Count; i++) {
				sum += Game.ScoreLogs[i].Value;
				if (!penaltiesOnly || Game.ScoreLogs[i].Value < 0) {
					double x = Game.ScoreLogs[i].Time;
					int h = (int)Math.Floor(x / 3600.0);
					x -= 3600.0 * h;
					int m = (int)Math.Floor(x / 60.0);
					x -= 60.0 * m;
					int s = (int)Math.Floor(x);
					string time = h.ToString("00", culture) + ":" + m.ToString("00", culture) + ":" + s.ToString("00", culture);
					glReviewPanel.ScoreTable.AddRow(time,
						Game.ScoreLogs[i].Position.ToString("0", culture),
						Game.ScoreLogs[i].Value.ToString(culture),
						sum.ToString(culture),
						Interface.GetScoreText(Game.ScoreLogs[i].TextToken));
				}
			}
			glReviewControl?.Invalidate();
		}

		private void ExportGLScore() {
			SaveFileDialog saveDialog = new SaveFileDialog {
				OverwritePrompt = true,
				Filter =
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"dialog", "textfiles"}) + @"|*.txt|" +
					Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"dialog", "allfiles"}) + @"|*"
			};
			if (saveDialog.ShowDialog() == DialogResult.OK) {
				try {
					Interface.ExportScore(saveDialog.FileName);
				} catch (Exception ex) {
					MessageBox.Show(ex.Message, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Hand);
				}
			}
		}

		private void ExportGLBlackBox() {
			SaveFileDialog saveDialog = new SaveFileDialog { OverwritePrompt = true };
			if (glReviewPanel.BlackBoxFormatDropdown.SelectedIndex == 0) {
				saveDialog.Filter = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"dialog", "csvfiles"}) + @"|*.csv|" + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"dialog", "allfiles"}) + @"|*";
			} else {
				saveDialog.Filter = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"dialog", "textfiles"}) + @"|*.txt|" + Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"dialog", "allfiles"}) + @"|*";
			}
			if (saveDialog.ShowDialog() == DialogResult.OK) {
				try {
					Interface.ExportBlackBox(saveDialog.FileName, (Interface.BlackBoxFormat)glReviewPanel.BlackBoxFormatDropdown.SelectedIndex);
				} catch (Exception ex) {
					MessageBox.Show(ex.Message, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Hand);
				}
			}
		}

		private void GlReviewControlPaint(object sender, PaintEventArgs e) {
			if (!glReviewReady || glReviewFailed) {
				return;
			}
			try {
				glReviewControl.MakeCurrent();
				int pw = glReviewControl.ClientSize.Width;
				int ph = glReviewControl.ClientSize.Height;
				if (pw <= 0 || ph <= 0) {
					return;
				}
				float scale = (float)glReviewRenderer.ScaleFactor.X;
				int layoutWidth = (int)(pw * scale);
				int layoutHeight = (int)(ph * scale);
				if (glReviewRenderer.Screen.Width != layoutWidth || glReviewRenderer.Screen.Height != layoutHeight) {
					glReviewRenderer.Screen.Width = layoutWidth;
					glReviewRenderer.Screen.Height = layoutHeight;
					glReviewRenderer.Rectangle.Update();
					glReviewRenderer.OpenGlString.Update();
				}
				GL.Viewport(0, 0, pw, ph);
				Color128 bg = GLTheme.PanelBackground;
				GL.ClearColor(bg.R, bg.G, bg.B, bg.A);
				GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

				BaseRenderer renderer = glReviewRenderer;
				renderer.PushMatrix(MatrixMode.Projection);
				Matrix4D.CreateOrthographicOffCenter(0.0f, layoutWidth, layoutHeight, 0.0f, -1.0f, 1.0f, out renderer.CurrentProjectionMatrix);
				renderer.PushMatrix(MatrixMode.Modelview);
				renderer.CurrentViewMatrix = Matrix4D.Identity;

				glReviewRoot.Size = new Vector2(layoutWidth, layoutHeight);
				// Layout is fully container/prefab-driven: Draw runs PerformLayout down the tree.
				glReviewRoot.Draw();

				renderer.PopMatrix(MatrixMode.Modelview);
				renderer.PopMatrix(MatrixMode.Projection);
				glReviewControl.SwapBuffers();
			} catch (Exception ex) {
				FailGLReviewPage(ex);
			}
		}

		private void FailGLReviewPage(Exception ex) {
			if (glReviewFailed) {
				return;
			}
			glReviewFailed = true;
			glReviewReady = false;
			try {
				Program.FileSystem.AppendToLogFile("GLUI review page failed: " + ex);
			} catch {
				// ignored
			}
			if (glReviewControl != null) {
				glReviewControl.Visible = false;
			}
			// No WinForms fallback: the review page is GLUI-only, so surface the failure
			// instead of silently reviving the removed legacy controls.
			try {
				MessageBox.Show("The OpenGL review page could not be initialised, so the last game cannot be reviewed.\n\n" + ex.Message,
					"OpenBVE", MessageBoxButtons.OK, MessageBoxIcon.Error);
			} catch {
				// ignored
			}
		}

		private void GlReviewOnClosed(object sender, EventArgs e) {
			try {
				if (glReviewRenderer != null && glReviewControl != null && !glReviewControl.IsDisposed) {
					glReviewControl.MakeCurrent();
					glReviewRenderer.VisibilityThreadShouldRun = false;
					glReviewRenderer.DeInitialize();
				}
			} catch {
				// The GL context may already be gone; nothing useful to do.
			}
		}
	}
}
