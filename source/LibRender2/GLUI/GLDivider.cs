using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>A thin separator for grouping options. Never takes pointer input.</summary>
	public class GLDivider : GLControl
	{
		/// <summary>Line colour. Defaults to a faint tint of the shared icon colour.</summary>
		public Color128 Color
		{
			get => StyleColor(GLStyleKey.Divider, () => GLTheme.WithAlpha(GLTheme.Icon, 0.18f));
			set => SetStyleColor(GLStyleKey.Divider, value);
		}
		/// <summary>Thickness of the line in pixels.</summary>
		public float Thickness = 1f;

		public GLDivider(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(300f, 8f);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			double y = GlobalLocation.Y + (Size.Y - Thickness) * 0.5;
			Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, y), new Vector2(Size.X, Thickness), Color);
		}

		public override bool HitTest(int x, int y)
		{
			return false;
		}
	}
}
