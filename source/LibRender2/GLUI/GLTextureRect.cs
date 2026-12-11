using System;
using OpenBveApi.Math;
using OpenBveApi.Colors;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	public class GLTextureRect : GLControl
	{
		public GLTextureRect(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			BackgroundColor = Color128.White;
		}

		/// <summary>Godot TextureRect minimum size: the texture size when a texture is set.</summary>
		public override Vector2 GetMinimumSize()
		{
			return Texture != null ? new Vector2(Texture.Width, Texture.Height) : new Vector2(0.0, 0.0);
		}

		public override void Draw()
		{
			if (!IsVisible || Texture == null) return;
			Renderer.Rectangle.Draw(Texture, Location, Size, BackgroundColor);
		}

		public override void MouseDown(int x, int y)
		{
			base.MouseDown(x, y);
			if (IsVisible && Enabled && HitTest(x, y)) {
				IsPressed = true;
			}
		}

		public override void MouseUp(int x, int y)
		{
			bool inside = IsPressed && HitTest(x, y);
			IsPressed = false;
			base.MouseUp(x, y);
			if (inside) {
				OnClick?.Invoke(this, EventArgs.Empty);
			}
		}
	}
}
