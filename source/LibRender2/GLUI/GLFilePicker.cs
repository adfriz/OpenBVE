using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Standalone full-screen host for <see cref="GLFileDialog"/>, for windows that are not
	/// hosted inside a GLUI page or a GLWindow overlay (RouteViewer / ObjectViewer): the
	/// dialog covers the whole screen, draws on top of everything and consumes all input
	/// while visible. Hosts forward Mouse*/KeyDown to it and call Draw in their overlay pass.
	/// </summary>
	public class GLFilePicker : GLFileDialog
	{
		public GLFilePicker(BaseRenderer renderer) : base(renderer)
		{
		}

		/// <summary>Shows the dialog full-screen on the current renderer screen.</summary>
		public void ShowFullScreen(string initialPath, string title, GLFileDialogMode mode, string filter = null)
		{
			SyncToScreen();
			Show(initialPath, title, mode, filter);
		}

		private void SyncToScreen()
		{
			Location = new Vector2(0f, 0f);
			Size = new Vector2(Renderer.Screen.Width, Renderer.Screen.Height);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			SyncToScreen();
			base.Draw();
		}
	}
}
