using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>Shared themed panel drawing used by panels, popups and dialogs.</summary>
	internal static class GLPanelPainter
	{
		public static void Draw(BaseRenderer renderer, Texture texture, Vector2 location, Vector2 size,
			Color128 background, Color128 border, float radius, float borderWidth,
			float shadowStrength = 1f, float opacity = 1f)
		{
			Color128 panel = background;
			if (opacity < 1f) panel.A *= opacity;

			if (shadowStrength > 0f)
			{
				renderer.Rectangle.DrawShadow(location, size, radius, GLTheme.ShadowColor,
					GLTheme.ShadowOffsetX, GLTheme.ShadowOffsetY, GLTheme.ShadowBlur,
					GLTheme.ShadowAlpha * shadowStrength);
			}

			if (radius > 0.5f || borderWidth > 0f)
			{
				renderer.Rectangle.DrawStyled(texture, location, size, radius, panel,
					GLTheme.PanelGradient, new Vector2(0f, GLTheme.GradientStrength), border, borderWidth);
			}
			else
			{
				renderer.Rectangle.Draw(texture, location, size, panel);
			}
		}
	}
}
