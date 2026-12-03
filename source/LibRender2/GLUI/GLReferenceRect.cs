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
		private Color128? borderColor;

		public Color128 BorderColor
		{
			get => borderColor ?? GLTheme.Accent;
			set => borderColor = value;
		}

		public float BorderThickness = 1f;
		public bool DrawName = false;
		public Color128 TextColor = GLTheme.Text;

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
			float x = (float)Location.X;
			float y = (float)Location.Y;
			float right = (float)(Location.X + Size.X);
			float bottom = (float)(Location.Y + Size.Y);

			Renderer.Rectangle.Draw(null, new Vector2(x, y), new Vector2(Size.X, t), BorderColor);
			Renderer.Rectangle.Draw(null, new Vector2(x, bottom - t), new Vector2(Size.X, t), BorderColor);
			Renderer.Rectangle.Draw(null, new Vector2(x, y), new Vector2(t, Size.Y), BorderColor);
			Renderer.Rectangle.Draw(null, new Vector2(right - t, y), new Vector2(t, Size.Y), BorderColor);

			if (!DrawName || string.IsNullOrEmpty(Name)) return;
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Name,
				new Vector2(x + 4f, y + 2f), TextAlignment.TopLeft, TextColor);
		}
	}
}
