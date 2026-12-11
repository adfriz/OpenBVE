using System;
using System.Drawing;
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
using OpenBveApi.Textures;
using OpenTK.Graphics.OpenGL;
using Vector2 = OpenBveApi.Math.Vector2;

namespace OpenBve {
	internal partial class formMain {
		// GLUI side panel: native implementation. The sidebar owns the
		// navigation state (glNavPage); there are no WinForms radios to
		// mirror and no WinForms fallback (the legacy left-column controls
		// were purged from the designer).
		private OpenTK.GLControl glSidebarControl;
		private NewRenderer glSidebarRenderer;
		private GLNavigationSidebar glSidebar;
		private Bitmap glLogoBitmap;
		private bool glSidebarReady;
		private bool glSidebarFailed;

		/// <summary>Current launcher page: 0 Start, 1 Review, 2 Controls, 3 Options, 4 Packages.</summary>
		private int glNavPage;

		/// <summary>Review page availability (mirrors the old disabled radio when no game log exists).</summary>
		private bool glNavReviewEnabled = true;

		private const float GlSidebarWidth = 160f;

		private void GlSidebarOnLoad(object sender, EventArgs e) {
			SetupGLSidebar();
		}

		private void SetupGLSidebar() {
			try {
				glSidebarRenderer = new NewRenderer(Program.CurrentHost, Interface.CurrentOptions, Program.FileSystem);
				glSidebarRenderer.Screen.Width = (int)GlSidebarWidth;
				glSidebarRenderer.Screen.Height = 661;

				glSidebarControl = new OpenTK.GLControl {
					Dock = DockStyle.Left,
					Width = 160,
					VSync = false,
					BackColor = Color.Gray
				};
				glSidebarControl.Load += GlSidebarControlLoad;
				glSidebarControl.Paint += GlSidebarControlPaint;
				float MouseScale() => (float)(GlSidebarWidth * glSidebarRenderer.ScaleFactor.X / Math.Max(1, glSidebarControl.ClientSize.Width));
				int ScaleX(int x) => (int)(x * MouseScale());
				int ScaleY(int y) => (int)(y * MouseScale());
				glSidebarControl.MouseDown += (s, e) => {
					if (e.Button == MouseButtons.Left && glSidebarReady) {
						glSidebar.MouseDown(ScaleX(e.X), ScaleY(e.Y));
						glSidebarControl.Invalidate();
					}
				};
				glSidebarControl.MouseMove += (s, e) => {
					if (glSidebarReady) {
						glSidebar.MouseMove(ScaleX(e.X), ScaleY(e.Y));
						glSidebarControl.Invalidate();
					}
				};
				glSidebarControl.MouseUp += (s, e) => {
					if (e.Button == MouseButtons.Left && glSidebarReady) {
						glSidebar.MouseUp(ScaleX(e.X), ScaleY(e.Y));
						glSidebarControl.Invalidate();
					}
				};
				glSidebarControl.Resize += (s, e) => glSidebarControl.Invalidate();
				Controls.Add(glSidebarControl);
				glSidebarControl.BringToFront();
				Closed += GlSidebarOnClosed;
			} catch (Exception ex) {
				FailGLSidebar(ex);
			}
		}

		private void GlSidebarControlLoad(object sender, EventArgs e) {
			try {
				glSidebarControl.MakeCurrent();
				if (Program.Renderer.TextureManager == null) {
					ConstructorInfo ctor = typeof(TextureManager).GetConstructor(
						BindingFlags.NonPublic | BindingFlags.Instance, null,
						new[] {typeof(OpenBveApi.Hosts.HostInterface), typeof(BaseRenderer)}, null);
					Program.Renderer.TextureManager = (TextureManager)ctor.Invoke(new object[] {Program.CurrentHost, Program.Renderer});
				}
				glSidebarRenderer.Initialize();
				BuildGLSidebar();
				glSidebarReady = true;
				glSidebarControl.Invalidate();
			} catch (Exception ex) {
				FailGLSidebar(ex);
			}
		}

		private static string GLNavText(string key) {
			return Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel", key});
		}

		private void BuildGLSidebar() {
			BaseRenderer renderer = glSidebarRenderer;
			float logicalHeight = GetGLSidebarLogicalHeight();

			glSidebar = GLUI.NavigationSidebar(renderer, GlSidebarWidth, logicalHeight);
			glSidebar.Location = new Vector2(0, 0);

			Image logo = LoadImage(Program.FileSystem.GetDataFolder("Menu"), "logo.png");
			if (logo != null) {
				glLogoBitmap = new Bitmap(logo);
				Texture logoTexture = renderer.TextureManager.RegisterTexture(glLogoBitmap);
				renderer.TextureManager.LoadTexture(ref logoTexture, OpenGlTextureWrapMode.ClampClamp, 0, Interface.CurrentOptions.Interpolation, Interface.CurrentOptions.AnisotropicFilteringLevel);
				glSidebar.LogoTexture = logoTexture;
			}

			glSidebar.SetItems(GetGLNavTexts());
			glSidebar.SetLinks(new[] {GLNavText("homepage"), GLNavText("updates"), GLNavText("reportbug"), GLNavText("about")});
			glSidebar.ItemClicked += (s, index) => SetGLNavPage(index);
			glSidebar.LinkClicked += (s, index) => {
				switch (index) {
					case 0:
						linkHomepage_LinkClicked(this, null);
						break;
					case 1:
						linkLabelCheckUpdates_Click(this, EventArgs.Empty);
						break;
					case 2:
						linkLabelReportBug_LinkClicked(this, null);
						break;
					default:
						aboutLabel_LinkClicked(this, null);
						break;
				}
			};
			glSidebar.CloseClicked += (s, e) => buttonClose_Click(this, EventArgs.Empty);
			SyncGLSidebar();
		}

		private string[] GetGLNavTexts() {
			return new[] {
				GLNavText("start"),
				GLNavText("review"),
				GLNavText("controls"),
				GLNavText("options"),
				GLNavText("packages")
			};
		}

		private float GetGLSidebarLogicalHeight() {
			int w = glSidebarControl.ClientSize.Width;
			int h = glSidebarControl.ClientSize.Height;
			if (w <= 0 || h <= 0) {
				return 661f;
			}
			return h * GlSidebarWidth / w;
		}

		private void SyncGLSidebar() {
			glSidebar.SetItemLabels(GetGLNavTexts());
			glSidebar.SelectedIndex = glNavPage;
			glSidebar.ItemEnabled = new[] {true, glNavReviewEnabled, true, true, true};
			glSidebar.VersionText = @"v" + Application.ProductVersion + Program.VersionSuffix + (IntPtr.Size != 4 ? @" 64-bit" : string.Empty);
			glSidebar.SetLinkLabels(new[] {GLNavText("homepage"), GLNavText("updates"), GLNavText("reportbug"), GLNavText("about")});
			glSidebar.CloseText = GLNavText("close");
		}

		/// <summary>Switches the visible launcher page (native successor of the radio CheckedChanged handlers).</summary>
		private void SetGLNavPage(int page) {
			if (workerThread.IsBusy && page != 4) {
				// If the worker thread is currently extracting or creating a package, don't allow the user to leave...
				page = 4;
			}
			if (page == 1 && !glNavReviewEnabled) {
				return;
			}
			glNavPage = page;
			switch (page) {
				case 0:
					panelStart.Visible = true;
					panelReview.Visible = false;
					panelControls.Visible = false;
					panelOptions.Visible = false;
					panelPackages.Visible = false;
					if (glStartReady) PopulateGLStartPage();
					break;
				case 1:
					panelReview.Visible = true;
					panelStart.Visible = false;
					panelControls.Visible = false;
					panelOptions.Visible = false;
					panelPackages.Visible = false;
					if (glReviewReady) PopulateGLReviewPage();
					glReviewControl?.Focus();
					break;
				case 2:
					panelControls.Visible = true;
					panelStart.Visible = false;
					panelReview.Visible = false;
					panelOptions.Visible = false;
					panelPackages.Visible = false;
					if (glControlsReady) PopulateGLControlsPage();
					glControlsControl?.Focus();
					break;
				case 3:
					panelOptions.Visible = true;
					panelStart.Visible = false;
					panelReview.Visible = false;
					panelControls.Visible = false;
					panelPackages.Visible = false;
					if (glOptionsReady) {
						PopulateGLSettingsPage();
						glOptionsPanel.SetPage(0);
					}
					glOptionsControl?.Focus();
					break;
				default:
					panelPackages.Visible = true;
					panelStart.Visible = false;
					panelReview.Visible = false;
					panelControls.Visible = false;
					panelOptions.Visible = false;
					if (glPackagesReady) RefreshGLPackagesAfterShow();
					glPackagesControl?.Focus();
					break;
			}
			glSidebarControl?.Invalidate();
		}

		private void GlSidebarControlPaint(object sender, PaintEventArgs e) {
			if (!glSidebarReady || glSidebarFailed) {
				return;
			}
			try {
				glSidebarControl.MakeCurrent();
				int pw = glSidebarControl.ClientSize.Width;
				int ph = glSidebarControl.ClientSize.Height;
				if (pw <= 0 || ph <= 0) {
					return;
				}
				float logicalHeight = ph * GlSidebarWidth / pw;
				float scale = (float)glSidebarRenderer.ScaleFactor.X;
				float layoutWidth = GlSidebarWidth * scale;
				float layoutHeight = logicalHeight * scale;
				if (glSidebarRenderer.Screen.Width != (int)layoutWidth || glSidebarRenderer.Screen.Height != (int)layoutHeight) {
					glSidebarRenderer.Screen.Width = (int)layoutWidth;
					glSidebarRenderer.Screen.Height = (int)layoutHeight;
					glSidebarRenderer.Rectangle.Update();
					glSidebarRenderer.OpenGlString.Update();
				}
				GL.Viewport(0, 0, pw, ph);
				Color128 bg = GLTheme.PanelBackground;
				GL.ClearColor(bg.R, bg.G, bg.B, bg.A);
				GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

				BaseRenderer renderer = glSidebarRenderer;
				renderer.PushMatrix(MatrixMode.Projection);
				Matrix4D.CreateOrthographicOffCenter(0.0f, layoutWidth, layoutHeight, 0.0f, -1.0f, 1.0f, out renderer.CurrentProjectionMatrix);
				renderer.PushMatrix(MatrixMode.Modelview);
				renderer.CurrentViewMatrix = Matrix4D.Identity;

				glSidebar.Size = new Vector2(layoutWidth, layoutHeight);
				SyncGLSidebar();
				glSidebar.PerformLayout();
				glSidebar.Draw();

				renderer.PopMatrix(MatrixMode.Modelview);
				renderer.PopMatrix(MatrixMode.Projection);
				glSidebarControl.SwapBuffers();
			} catch (Exception ex) {
				FailGLSidebar(ex);
			}
		}

		private void FailGLSidebar(Exception ex) {
			if (glSidebarFailed) {
				return;
			}
			glSidebarFailed = true;
			glSidebarReady = false;
			try {
				Program.FileSystem.AppendToLogFile("GL side panel failed: " + ex);
			} catch {
				// ignored
			}
			if (glSidebarControl != null) {
				glSidebarControl.Visible = false;
			}
			// No WinForms fallback: the side panel is GLUI-only, so surface the failure.
			try {
				MessageBox.Show("The OpenGL side panel could not be initialised, so launcher pages cannot be selected.\n\n" + ex.Message,
					"OpenBVE", MessageBoxButtons.OK, MessageBoxIcon.Error);
			} catch {
				// ignored
			}
		}

		private void GlSidebarOnClosed(object sender, EventArgs e) {
			try {
				if (glSidebarRenderer != null && glSidebarControl != null && !glSidebarControl.IsDisposed) {
					glSidebarControl.MakeCurrent();
					glSidebarRenderer.VisibilityThreadShouldRun = false;
					glSidebarRenderer.DeInitialize();
				}
			} catch {
				// The GL context may already be gone; nothing useful to do.
			}
		}
	}
}
