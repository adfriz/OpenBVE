using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>Godot-style ColorRect: a solid coloured rectangle with no child layout.</summary>
	public class GLColorRect : GLControl
	{
		/// <summary>Alias for the inherited background colour, matching Godot's color property.</summary>
		public Color128 Color
		{
			get => BackgroundColor;
			set => BackgroundColor = value;
		}

		public GLColorRect(BaseRenderer renderer) : this(renderer, Color128.White)
		{
		}

		public GLColorRect(BaseRenderer renderer, Color128 color) : base(renderer)
		{
			IsVisible = true;
			MouseFilter = GLMouseFilter.Ignore;
			Color = color;
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Renderer.Rectangle.Draw(null, GlobalLocation, Size, Color);
		}
	}
}
