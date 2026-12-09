using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using LibRender2;
using LibRender2.Primitives;
using LibRender2.Textures;
using OpenBve.Graphics;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenBveApi.Textures;
using OpenTK.Graphics.OpenGL;
using Vector2 = OpenBveApi.Math.Vector2;

namespace OpenBve {
	internal partial class formMain {
		// GLUI side panel: first step of replacing the WinForms launcher with GLUI.
		// The panel itself is the reusable GLUI.NavigationSidebar prefab; this file
		// only hosts it in an embedded GL control on its own renderer and forwards
		// input/events to the existing WinForms logic. If GL fails, the WinForms
		// side panel is restored.
		private OpenTK.GLControl glSidebarControl;
		private NewRenderer glSidebarRenderer;
		private GLNavigationSidebar glSidebar;
		private RadioButton[] glNavRadios;
		private Bitmap glLogoBitmap;
		private Texture glLogoTexture;
		private Control[] glWinFormsSideControls;
		private bool glSidebarReady;
		private bool glSidebarFailed;

		private const float GlSidebarWidth = 160f;

		private void GlSidebarOnLoad(object sender, EventArgs e) {
			SetupGLSidebar();
		}

		private void SetupGLSidebar() {
			try {
				glWinFormsSideControls = new Control[] {labelFillerOne, pictureboxLogo, panelPanels, labelFillerTwo, panelInfo, buttonClose};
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
				// Layout runs in units scaled by the display factor (fonts are sized by
				// the same factor); mouse coords arrive in surface pixels.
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
				// The GL panel covers the whole left column from now on.
				foreach (Control c in glWinFormsSideControls) {
					c.Visible = false;
				}
				Closed += GlSidebarOnClosed;
			} catch (Exception ex) {
				FailGLSidebar(ex);
			}
		}

		private void GlSidebarControlLoad(object sender, EventArgs e) {
			try {
				glSidebarControl.MakeCurrent();
				// Host.RegisterTexture (used by renderer Initialize) delegates to the main
				// renderer's texture manager, which does not exist until the game starts.
				// Create it (managed only, no GL objects) so the sidebar renderer can init.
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

		private void BuildGLSidebar() {
			BaseRenderer renderer = glSidebarRenderer;
			float logicalHeight = GetGLSidebarLogicalHeight();

			glNavRadios = new[] {radiobuttonStart, radiobuttonReview, radiobuttonControls, radiobuttonOptions, radioButtonPackages};
			glSidebar = GLUI.NavigationSidebar(renderer, GlSidebarWidth, logicalHeight);
			glSidebar.Location = new Vector2(0, 0);

			if (pictureboxLogo.Image != null) {
				glLogoBitmap = new Bitmap(pictureboxLogo.Image);
				glLogoTexture = renderer.TextureManager.RegisterTexture(glLogoBitmap);
				renderer.TextureManager.LoadTexture(ref glLogoTexture, OpenGlTextureWrapMode.ClampClamp, 0, Interface.CurrentOptions.Interpolation, Interface.CurrentOptions.AnisotropicFilteringLevel);
				glSidebar.LogoTexture = glLogoTexture;
			}

			glSidebar.SetItems(GetRadioTexts());
			glSidebar.SetLinks(new[] {linkHomepage.Text, linkLabelCheckUpdates.Text, linkLabelReportBug.Text, aboutLabel.Text});
			glSidebar.ItemClicked += (s, index) => {glNavRadios[index].Checked = true; };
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

		private string[] GetRadioTexts() {
			string[] texts = new string[glNavRadios.Length];
			for (int i = 0; i < glNavRadios.Length; i++) {
				texts[i] = glNavRadios[i].Text;
			}
			return texts;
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
			glSidebar.SetItemLabels(GetRadioTexts());
			for (int i = 0; i < glNavRadios.Length; i++) {
				if (glNavRadios[i].Checked) {
					glSidebar.SelectedIndex = i;
					break;
				}
			}
			glSidebar.VersionText = labelVersion.Text;
			glSidebar.SetLinkLabels(new[] {linkHomepage.Text, linkLabelCheckUpdates.Text, linkLabelReportBug.Text, aboutLabel.Text});
			glSidebar.CloseText = buttonClose.Text;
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
				// Rectangle/text shaders bake their projection from the renderer screen
				// size at creation; keep it matching the (scaled) layout size.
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
				Program.FileSystem.AppendToLogFile("GL side panel failed, using WinForms side panel instead: " + ex);
			} catch {
				// ignored
			}
			if (glSidebarControl != null) {
				glSidebarControl.Visible = false;
			}
			if (glWinFormsSideControls != null) {
				foreach (Control c in glWinFormsSideControls) {
					c.Visible = true;
				}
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
