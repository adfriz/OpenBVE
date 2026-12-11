using System;
using System.Collections.Generic;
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

namespace OpenBve {
	/// <summary>
	/// Shared hosting scaffold for the GLUI launcher pages: owns the embedded
	/// GLControl, its renderer/context, mouse/keyboard forwarding (WinForms
	/// host coords are scaled by the renderer ScaleFactor), the paint loop
	/// (viewport/clear/orthographic/root draw) and disposal. Page hosts only
	/// supply a build callback (construct controls on the renderer), a root
	/// provider and optional hooks; failure is surfaced, never ignored.
	/// </summary>
	internal sealed class GLPageHost {
		private readonly Control parent;
		private readonly string logName;
		private readonly string failMessage;
		private readonly Action<BaseRenderer> build;
		private readonly Func<GLControl> rootProvider;
		private readonly Action ensurePlugins;
		private readonly Action beforeDraw;
		private readonly bool clearParent;
		private readonly bool forwardKeyboard;
		private readonly int? dockWidth;
		private readonly Func<float> mouseScaleOverride;
		private readonly Func<int, int, Vector2> layoutSizeOverride;
		private readonly Action<int, int> mouseDownHook;

		internal OpenTK.GLControl Control { get; private set; }
		internal NewRenderer Renderer { get; private set; }
		internal bool Ready { get; private set; }
		internal bool Failed { get; private set; }

		/// <param name="parent">WinForms panel (or form for the sidebar) hosting the GLControl.</param>
		/// <param name="logName">Page name used in log/failure text, e.g. "review page".</param>
		/// <param name="failMessage">User-facing failure text (without the exception message).</param>
		/// <param name="build">Constructs the page controls on the supplied renderer.</param>
		/// <param name="rootProvider">Returns the root control to size/draw each frame.</param>
		/// <param name="ensurePlugins">Optional plugin-loading callback run before renderer init.</param>
		/// <param name="beforeDraw">Optional per-frame state application before Draw.</param>
		/// <param name="clearParent">Remove existing children from the parent panel first (page hosts).</param>
		/// <param name="forwardKeyboard">Forward WinForms keys/Tab to the GLUI focused control.</param>
		/// <param name="dockWidth">Fixed dock-left width in pixels (sidebar), or null for dock-fill.</param>
		/// <param name="mouseScaleOverride">Custom mouse scale (sidebar aspect mapping), or null for ScaleFactor.</param>
		/// <param name="layoutSizeOverride">Custom layout size from client pixels (sidebar), or null for ScaleFactor.</param>
		/// <param name="mouseDownHook">Optional scaled-coord hook run before forwarding left clicks.</param>
		internal GLPageHost(
			Control parent,
			string logName,
			string failMessage,
			Action<BaseRenderer> build,
			Func<GLControl> rootProvider,
			Action ensurePlugins = null,
			Action beforeDraw = null,
			bool clearParent = true,
			bool forwardKeyboard = true,
			int? dockWidth = null,
			Func<float> mouseScaleOverride = null,
			Func<int, int, Vector2> layoutSizeOverride = null,
			Action<int, int> mouseDownHook = null) {
			this.parent = parent;
			this.logName = logName;
			this.failMessage = failMessage;
			this.build = build;
			this.rootProvider = rootProvider;
			this.ensurePlugins = ensurePlugins;
			this.beforeDraw = beforeDraw;
			this.clearParent = clearParent;
			this.forwardKeyboard = forwardKeyboard;
			this.dockWidth = dockWidth;
			this.mouseScaleOverride = mouseScaleOverride;
			this.layoutSizeOverride = layoutSizeOverride;
			this.mouseDownHook = mouseDownHook;
		}

		private readonly Dictionary<Image, Texture> textureCache = new Dictionary<Image, Texture>();
		private readonly List<Bitmap> textureBitmaps = new List<Bitmap>();

		// Modal overlays (message/input/about/image-viewer dialogs) drawn and
		// hit-tested above the page root; the page receives no input while any
		// overlay is active. Focus is saved/restored around the stack.
		private readonly List<GLControl> overlayStack = new List<GLControl>();
		private readonly List<GLControl> overlayFocusStack = new List<GLControl>();
		private Vector2 lastLayoutSize;

		internal bool HasOverlay => overlayStack.Count > 0;

		internal GLControl TopOverlay => overlayStack.Count > 0 ? overlayStack[overlayStack.Count - 1] : null;

		internal void ShowOverlay(GLControl overlay) {
			if (overlay == null || Renderer == null) {
				return;
			}
			overlayFocusStack.Add(GLControl.FocusedControl);
			GLControl.FocusedControl = null;
			overlayStack.Add(overlay);
			Vector2 size = lastLayoutSize;
			if (size.X <= 0f || size.Y <= 0f) {
				int cw = Control != null ? Math.Max(1, Control.ClientSize.Width) : 1;
				int ch = Control != null ? Math.Max(1, Control.ClientSize.Height) : 1;
				size = new Vector2((int)(cw * (float)Renderer.ScaleFactor.X), (int)(ch * (float)Renderer.ScaleFactor.Y));
			}
			overlay.Location = new Vector2(0f, 0f);
			overlay.Size = size;
			overlay.PerformLayout();
			Invalidate();
		}

		internal void HideOverlay(GLControl overlay) {
			int index = overlayStack.IndexOf(overlay);
			if (index < 0) {
				return;
			}
			overlayStack.RemoveAt(index);
			if (overlayFocusStack.Count > index) {
				GLControl previousFocus = overlayFocusStack[index];
				overlayFocusStack.RemoveAt(index);
				if (overlayStack.Count == 0) {
					GLControl.FocusedControl = previousFocus;
				}
			}
			overlay.IsVisible = false;
			Invalidate();
		}

		internal void HideTopOverlay() {
			if (TopOverlay != null) {
				HideOverlay(TopOverlay);
			}
		}

		/// <summary>Creates (or returns the cached) GL texture for an image on this host's renderer.</summary>
		internal Texture GetTexture(Image image) {
			if (image == null) {
				return null;
			}
			if (textureCache.TryGetValue(image, out Texture cached)) {
				return cached;
			}
			try {
				Bitmap bmp = new Bitmap(image);
				textureBitmaps.Add(bmp);
				Texture tex = Renderer.TextureManager.RegisterTexture(bmp);
				Renderer.TextureManager.LoadTexture(ref tex, OpenGlTextureWrapMode.ClampClamp, 0, Interface.CurrentOptions.Interpolation, Interface.CurrentOptions.AnisotropicFilteringLevel);
				textureCache[image] = tex;
				return tex;
			} catch {
				return null;
			}
		}

		internal void Invalidate() {
			Control?.Invalidate();
		}

		internal void Focus() {
			Control?.Focus();
		}

		internal void Setup() {
			try {
				Renderer = new NewRenderer(Program.CurrentHost, Interface.CurrentOptions, Program.FileSystem);
				Renderer.Screen.Width = Math.Max(1, parent.Width);
				Renderer.Screen.Height = Math.Max(1, parent.Height);

				Control = new OpenTK.GLControl {
					Dock = dockWidth.HasValue ? DockStyle.Left : DockStyle.Fill,
					VSync = false,
					BackColor = Color.Gray
				};
				if (dockWidth.HasValue) {
					Control.Width = dockWidth.Value;
				}
				Control.Load += OnControlLoad;
				Control.Paint += OnControlPaint;
				// Layout runs in units scaled by the display factor (fonts are sized by
				// the same factor); mouse coords arrive in surface pixels.
				float MouseScale() => mouseScaleOverride != null ? mouseScaleOverride() : (float)Renderer.ScaleFactor.X;
				int ScaleX(int x) => (int)(x * MouseScale());
				int ScaleY(int y) => (int)(y * MouseScale());
				Control.MouseDown += (s, e) => {
					if (e.Button == MouseButtons.Left && Ready) {
						Control.Focus();
						int mx = ScaleX(e.X);
						int my = ScaleY(e.Y);
						if (HasOverlay) {
							TopOverlay.MouseDown(mx, my);
						} else {
							mouseDownHook?.Invoke(mx, my);
							Root?.MouseDown(mx, my);
						}
						Control.Invalidate();
					}
				};
				Control.MouseMove += (s, e) => {
					if (Ready) {
						GLControl target = HasOverlay ? TopOverlay : Root;
						target?.MouseMove(ScaleX(e.X), ScaleY(e.Y));
						Control.Invalidate();
					}
				};
				Control.MouseUp += (s, e) => {
					if (e.Button == MouseButtons.Left && Ready) {
						GLControl target = HasOverlay ? TopOverlay : Root;
						target?.MouseUp(ScaleX(e.X), ScaleY(e.Y));
						Control.Invalidate();
					}
				};
				Control.MouseWheel += (s, e) => {
					if (Ready) {
						GLControl target = HasOverlay ? TopOverlay : Root;
						target?.MouseWheel(e.Delta / 120);
						Control.Invalidate();
					}
				};
				if (forwardKeyboard) {
					Control.TabStop = false;
					Control.PreviewKeyDown += (s, e) => {
						if (!Ready) return;
						if (e.KeyCode == Keys.Tab) {
							GLContainer container = (HasOverlay ? TopOverlay : Root) as GLContainer;
							if (e.Shift) container?.MoveFocusPrevious();
							else container?.MoveFocusNext();
							e.IsInputKey = true;
							Control.Invalidate();
						}
					};
					Control.KeyDown += (s, e) => {
						if (!Ready || e.KeyCode == Keys.Tab) return;
						OpenTK.Input.Key? key = formMain.WinFormsKeyToOpenTK(e.KeyCode);
						if (key != null) {
							if (HasOverlay) {
								// Overlay first (Enter/Escape semantics), then the focused
								// control inside it (text entry); skip the latter if the
								// overlay dismissed itself during handling.
								TopOverlay.KeyDown(key.Value);
								if (HasOverlay) {
									GLControl.FocusedControl?.KeyDown(key.Value);
								}
							} else {
								GLControl.FocusedControl?.KeyDown(key.Value);
							}
							Control.Invalidate();
						}
					};
				}
				Control.Resize += (s, e) => Control.Invalidate();
				if (clearParent) {
					for (int i = parent.Controls.Count - 1; i >= 0; i--) {
						parent.Controls.RemoveAt(i);
					}
				}
				parent.Controls.Add(Control);
				Control.BringToFront();
				if (parent.FindForm() is Form ownerForm) {
					ownerForm.Closed += OnClosed;
				}
			} catch (Exception ex) {
				Fail(ex);
			}
		}

		private GLControl Root => rootProvider?.Invoke();

		private void OnControlLoad(object sender, EventArgs e) {
			try {
				Control.MakeCurrent();
				if (Program.Renderer.TextureManager == null) {
					ConstructorInfo ctor = typeof(TextureManager).GetConstructor(
						BindingFlags.NonPublic | BindingFlags.Instance, null,
						new[] {typeof(OpenBveApi.Hosts.HostInterface), typeof(BaseRenderer)}, null);
					Program.Renderer.TextureManager = (TextureManager)ctor.Invoke(new object[] {Program.CurrentHost, Program.Renderer});
				}
				// Renderer.Initialize registers textures, which needs the texture plugins loaded.
				ensurePlugins?.Invoke();
				Renderer.Initialize();
				build?.Invoke(Renderer);
				Ready = true;
				Control.Invalidate();
			} catch (Exception ex) {
				Fail(ex);
			}
		}

		private void OnControlPaint(object sender, PaintEventArgs e) {
			if (!Ready || Failed) {
				return;
			}
			try {
				Control.MakeCurrent();
				int pw = Control.ClientSize.Width;
				int ph = Control.ClientSize.Height;
				if (pw <= 0 || ph <= 0) {
					return;
				}
				Vector2 layoutSize = layoutSizeOverride != null
					? layoutSizeOverride(pw, ph)
					: new Vector2((int)(pw * (float)Renderer.ScaleFactor.X), (int)(ph * (float)Renderer.ScaleFactor.Y));
				int layoutWidth = (int)layoutSize.X;
				int layoutHeight = (int)layoutSize.Y;
				lastLayoutSize = layoutSize;
				if (Renderer.Screen.Width != layoutWidth || Renderer.Screen.Height != layoutHeight) {
					Renderer.Screen.Width = layoutWidth;
					Renderer.Screen.Height = layoutHeight;
					Renderer.Rectangle.Update();
					Renderer.OpenGlString.Update();
				}
				GL.Viewport(0, 0, pw, ph);
				Color128 bg = GLTheme.PanelBackground;
				GL.ClearColor(bg.R, bg.G, bg.B, bg.A);
				GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

				Renderer.PushMatrix(MatrixMode.Projection);
				Matrix4D.CreateOrthographicOffCenter(0.0f, layoutWidth, layoutHeight, 0.0f, -1.0f, 1.0f, out Renderer.CurrentProjectionMatrix);
				Renderer.PushMatrix(MatrixMode.Modelview);
				Renderer.CurrentViewMatrix = Matrix4D.Identity;

				GLControl root = Root;
				if (root != null) {
					root.Size = layoutSize;
					beforeDraw?.Invoke();
					root.Draw();
				}
				if (overlayStack.Count > 0) {
					GLControl top = TopOverlay;
					top.Location = new Vector2(0f, 0f);
					top.Size = layoutSize;
					top.Draw();
				}

				Renderer.PopMatrix(MatrixMode.Modelview);
				Renderer.PopMatrix(MatrixMode.Projection);
				Control.SwapBuffers();
			} catch (Exception ex) {
				Fail(ex);
			}
		}

		private void Fail(Exception ex) {
			if (Failed) {
				return;
			}
			Failed = true;
			Ready = false;
			try {
				Program.FileSystem.AppendToLogFile($"GLUI {logName} failed: {ex}");
			} catch {
				// ignored
			}
			if (Control != null) {
				Control.Visible = false;
			}
			// No WinForms fallback: pages are GLUI-only, so surface the failure.
			try {
				MessageBox.Show($"{failMessage}\n\n{ex.Message}", "OpenBVE", MessageBoxButtons.OK, MessageBoxIcon.Error);
			} catch {
				// ignored
			}
		}

		private void OnClosed(object sender, EventArgs e) {
			// Never MakeCurrent on a control whose context was never created
			// (page never shown/initialised): OpenTK throws internally there.
			if (!Ready || Renderer == null || Control == null || Control.IsDisposed) {
				return;
			}
			try {
				Control.MakeCurrent();
				Renderer.VisibilityThreadShouldRun = false;
				Renderer.DeInitialize();
			} catch {
				// The GL context may already be gone; nothing useful to do.
			}
		}
	}
}
