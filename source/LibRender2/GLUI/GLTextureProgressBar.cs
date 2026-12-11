using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>Direction in which a texture progress bar reveals its texture.</summary>
	public enum GLTextureProgressFillMode
	{
		LeftToRight,
		TopToBottom
	}

	/// <summary>
	/// Godot-style TextureProgressBar. Draws a solid track, then reveals the assigned texture
	/// from its top-left corner according to the current value.
	/// </summary>
	public class GLTextureProgressBar : GLRangeControl
	{
		public GLTextureProgressFillMode FillMode = GLTextureProgressFillMode.LeftToRight;

		public Color128 TrackColor
		{
			get => StyleColor(GLStyleKey.ProgressTrack, () => GLTheme.ControlBackground);
			set => SetStyleColor(GLStyleKey.ProgressTrack, value);
		}

		public GLTextureProgressBar(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			MouseFilter = GLMouseFilter.Ignore;
			BackgroundColor = Color128.White;
			Size = new Vector2(120f, 16f);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Renderer.Rectangle.Draw(null, GlobalLocation, Size, TrackColor);

			if (Range <= 0.0 || Texture == null) return;
			double ratio = Ratio;
			if (ratio <= 0.0) return;

			Vector2 uvScale = FillMode == GLTextureProgressFillMode.TopToBottom
				? new Vector2(1f, (float)ratio)
				: new Vector2((float)ratio, 1f);
			Renderer.Rectangle.Draw(Texture, GlobalLocation, Size, BackgroundColor, uvScale);
		}
	}
}
