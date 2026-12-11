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
		private GLPageHost glSidebarHost;
		private OpenTK.GLControl glSidebarControl => glSidebarHost?.Control;
		private NewRenderer glSidebarRenderer => glSidebarHost?.Renderer;
		private GLNavigationSidebar glSidebar;
		private Bitmap glLogoBitmap;
		private bool glSidebarReady => glSidebarHost != null && glSidebarHost.Ready;

		/// <summary>Current launcher page: 0 Start, 1 Review, 2 Controls, 3 Options, 4 Packages.</summary>
		private int glNavPage;

		/// <summary>Review page availability (mirrors the old disabled radio when no game log exists).</summary>
		private bool glNavReviewEnabled = true;

		private const float GlSidebarWidth = 160f;

		private void GlSidebarOnLoad(object sender, EventArgs e) {
			SetupGLSidebar();
		}

		private void SetupGLSidebar() {
			glSidebarHost = new GLPageHost(this, "side panel",
				"The OpenGL side panel could not be initialised, so launcher pages cannot be selected.",
				BuildGLSidebar, () => glSidebar,
				beforeDraw: SyncGLSidebar, clearParent: false, forwardKeyboard: false, dockWidth: 160,
				mouseScaleOverride: () => (float)(GlSidebarWidth * glSidebarRenderer.ScaleFactor.X / Math.Max(1, glSidebarControl.ClientSize.Width)),
				layoutSizeOverride: (pw, ph) => {
					float scale = (float)glSidebarRenderer.ScaleFactor.X;
					float logicalHeight = ph * GlSidebarWidth / pw;
					return new Vector2(GlSidebarWidth * scale, logicalHeight * scale);
				});
			glSidebarHost.Setup();
		}



		private static string GLNavText(string key) {
			return Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"panel", key});
		}

		private void BuildGLSidebar(BaseRenderer renderer) {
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
			glSidebar.VersionText = $@"v{Application.ProductVersion}{Program.VersionSuffix}{(IntPtr.Size != 4 ? " 64-bit" : string.Empty)}";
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
			// Populate/refresh BEFORE flipping visibility: populating while the
			// page is already shown leaves the blank WinForms panel exposed
			// until the UI thread pumps its first GL paint (visible flash).
			switch (page) {
				case 0:
					if (glStartReady) PopulateGLStartPage();
					break;
				case 1:
					if (glReviewReady) PopulateGLReviewPage();
					break;
				case 2:
					if (glControlsReady) PopulateGLControlsPage();
					break;
				case 3:
					if (glOptionsReady) {
						PopulateGLSettingsPage();
						glOptionsPanel.SetPage(0);
					}
					break;
				default:
					if (glPackagesReady) RefreshGLPackagesAfterShow();
					break;
			}
			// Switch by z-order instead of hide/show: hiding a GLControl forces
			// an erase + first-paint cycle on return (visible white blink).
			// All panels stay visible (stacked at X=160, covered ones simply
			// do not receive input); the target panel is brought to front.
			panelStart.Visible = true;
			panelReview.Visible = true;
			panelControls.Visible = true;
			panelOptions.Visible = true;
			panelPackages.Visible = true;
			switch (page) {
				case 0: panelStart.BringToFront(); break;
				case 1: panelReview.BringToFront(); break;
				case 2: panelControls.BringToFront(); break;
				case 3: panelOptions.BringToFront(); break;
				default: panelPackages.BringToFront(); break;
			}
			switch (page) {
				case 1: glReviewControl?.Focus(); break;
				case 2: glControlsControl?.Focus(); break;
				case 3: glOptionsControl?.Focus(); break;
				case 4: glPackagesControl?.Focus(); break;
			}
			glSidebarControl?.Invalidate();
		}
	}
}
