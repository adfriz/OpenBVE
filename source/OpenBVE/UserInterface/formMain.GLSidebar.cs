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
		private NewRenderer glSidebarRenderer => glSidebarHost?.Renderer;
		private GLNavigationSidebar glSidebar;
		private Bitmap glLogoBitmap;
		private bool glSidebarReady => glSidebarHost != null && glSidebarHost.Ready;

		/// <summary>Current launcher page: 0 Start, 1 Review, 2 Controls, 3 Options, 4 Packages.</summary>
		private int glNavPage;

		/// <summary>Review page availability (mirrors the old disabled radio when no game log exists).</summary>
		private bool glNavReviewEnabled = true;

		private static float GlSidebarWidth => GLPageHost.SidebarWidth;

		private void GlSidebarOnLoad(object sender, EventArgs e) {
			SetupGLSidebar();
		}

		private void SetupGLSidebar() {
			glSidebarHost = new GLPageHost("side panel",
				"The OpenGL side panel could not be initialised, so launcher pages cannot be selected.",
				BuildGLSidebar, () => glSidebar,
				beforeDraw: SyncGLSidebar, forwardKeyboard: false, isSidebar: true);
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
			// The sidebar occupies the full window height (160px-wide strip).
			Vector2 client = GLPageHost.WindowClientSizePx;
			return client.Y > 0 ? (float)client.Y : 661f;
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
			// The single window draws sidebar + active page only, so there is
			// no erase/z-order cycle: activation swaps the composite child
			// after the populate above has run (same no-flash ordering).
			switch (page) {
				case 0: glStartHost?.Activate(); break;
				case 1: glReviewHost?.Activate(); break;
				case 2: glControlsHost?.Activate(); break;
				case 3: glOptionsHost?.Activate(); break;
				default: glPackagesHost?.Activate(); break;
			}
			glSidebarHost?.Invalidate();
		}
	}
}
