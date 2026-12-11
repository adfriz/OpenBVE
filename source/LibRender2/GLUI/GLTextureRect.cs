using System;
using OpenBveApi.Math;
using OpenBveApi.Colors;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>Godot TextureRect expand modes (how the rect may differ from the texture size).</summary>
	public enum GLTextureExpandMode
	{
		/// <summary>The rect keeps at least the texture size (minimum size includes the texture size).</summary>
		KeepSize = 0,
		/// <summary>The rect may be any size; the texture stretches/shrinks to it and the minimum size ignores the texture.</summary>
		IgnoreSize = 1,
		/// <summary>The rect width follows the texture width; height is free.</summary>
		FitWidth = 2,
		/// <summary>The rect height follows the texture height; width is free.</summary>
		FitHeight = 3,
		/// <summary>The rect width follows the texture width scaled to the rect height (aspect preserved).</summary>
		FitWidthProportional = 4,
		/// <summary>The rect height follows the texture height scaled to the rect width (aspect preserved).</summary>
		FitHeightProportional = 5
	}

	public class GLTextureRect : GLControl
	{
		/// <summary>Godot TextureRect.expand_mode. Default KeepSize (legacy behaviour: minimum size is the texture size).</summary>
		public GLTextureExpandMode ExpandMode = GLTextureExpandMode.KeepSize;
		public GLTextureRect(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			BackgroundColor = Color128.White;
		}

		/// <summary>Godot TextureRect minimum size: the texture size, unless ExpandMode ignores it (per-axis for the Fit modes).</summary>
		public override Vector2 GetMinimumSize()
		{
			if (Texture == null || ExpandMode == GLTextureExpandMode.IgnoreSize) return new Vector2(0.0, 0.0);
			double w = Texture.Width, h = Texture.Height;
			if (ExpandMode == GLTextureExpandMode.FitHeight || ExpandMode == GLTextureExpandMode.FitHeightProportional) w = 0.0;
			if (ExpandMode == GLTextureExpandMode.FitWidth || ExpandMode == GLTextureExpandMode.FitWidthProportional) h = 0.0;
			return new Vector2(w, h);
		}

		public override void Draw()
		{
			if (!IsVisible || Texture == null) return;
			Renderer.Rectangle.Draw(Texture, GlobalLocation, Size, BackgroundColor);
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
