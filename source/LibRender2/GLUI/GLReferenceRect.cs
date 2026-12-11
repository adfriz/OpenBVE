using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Godot-style ReferenceRect: a non-interactive outline used to visualise layout bounds.
	/// The optional name label mirrors the editor-only guide Godot draws in the viewport.
	/// </summary>
	public class GLReferenceRect : GLControl
	{
		public Color128 BorderColor
		{
			get => StyleColor(GLStyleKey.ReferenceBorder, () => GLTheme.Accent);
			set => SetStyleColor(GLStyleKey.ReferenceBorder, value);
		}

		public float BorderThickness = 1f;
		public bool DrawName = false;

		public Color128 TextColor
		{
			get => StyleColor(GLStyleKey.ReferenceText, () => GLTheme.Text);
			set => SetStyleColor(GLStyleKey.ReferenceText, value);
		}

		public GLReferenceRect(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			MouseFilter = GLMouseFilter.Ignore;
			Size = new Vector2(100f, 100f);
		}

		public override void Draw()
		{
			if (!IsVisible || BorderThickness <= 0f) return;
			float t = BorderThickness;
			float x = (float)GlobalLocation.X;
			float y = (float)GlobalLocation.Y;

			DrawOutline(new Vector2(x, y), Size, t, BorderColor);

			if (!DrawName || string.IsNullOrEmpty(Name)) return;
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Name,
				new Vector2(x + 4f, y + 2f), TextAlignment.TopLeft, TextColor);
		}
	}
}
