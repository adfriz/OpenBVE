using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Textures;
using GLSpriteTexture = OpenBveApi.Textures.Texture;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Godot-style NinePatchRect. Four corner patches keep their size, edge patches stretch
	/// along one axis and the centre fills the remaining area.
	/// </summary>
	public class GLNinePatchRect : GLControl
	{
		public float PatchLeft = 8f;
		public float PatchTop = 8f;
		public float PatchRight = 8f;
		public float PatchBottom = 8f;

		public GLNinePatchRect(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			MouseFilter = GLMouseFilter.Ignore;
			BackgroundColor = Color128.White;
		}

		public override void Draw()
		{
			if (!IsVisible || Texture == null) return;

			GLSpriteTexture source = Texture;
			if (!Renderer.currentHost.LoadTexture(ref source, OpenGlTextureWrapMode.ClampClamp)) return;
			int textureName = source.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp].Name;
			if (textureName == 0) return;

			float textureWidth = Math.Max(1f, source.Width);
			float textureHeight = Math.Max(1f, source.Height);
			float left = Clamp(PatchLeft, 0f, textureWidth * 0.5f);
			float right = Clamp(PatchRight, 0f, textureWidth * 0.5f);
			float top = Clamp(PatchTop, 0f, textureHeight * 0.5f);
			float bottom = Clamp(PatchBottom, 0f, textureHeight * 0.5f);

			float u0 = 0f;
			float u1 = left / textureWidth;
			float u2 = (textureWidth - right) / textureWidth;
			float u3 = 1f;
			float v0 = 0f;
			float v1 = top / textureHeight;
			float v2 = (textureHeight - bottom) / textureHeight;
			float v3 = 1f;

			float x0 = (float)GlobalLocation.X;
			float x1 = x0 + left;
			float x2 = (float)(GlobalLocation.X + Size.X) - right;
			float x3 = (float)(GlobalLocation.X + Size.X);
			float y0 = (float)GlobalLocation.Y;
			float y1 = y0 + top;
			float y2 = (float)(GlobalLocation.Y + Size.Y) - bottom;
			float y3 = (float)(GlobalLocation.Y + Size.Y);

			DrawPatch(textureName, x0, y0, x1 - x0, y1 - y0, u0, v0, u1, v1);
			DrawPatch(textureName, x1, y0, x2 - x1, y1 - y0, u1, v0, u2, v1);
			DrawPatch(textureName, x2, y0, x3 - x2, y1 - y0, u2, v0, u3, v1);
			DrawPatch(textureName, x0, y1, x1 - x0, y2 - y1, u0, v1, u1, v2);
			DrawPatch(textureName, x1, y1, x2 - x1, y2 - y1, u1, v1, u2, v2);
			DrawPatch(textureName, x2, y1, x3 - x2, y2 - y1, u2, v1, u3, v2);
			DrawPatch(textureName, x0, y2, x1 - x0, y3 - y2, u0, v2, u1, v3);
			DrawPatch(textureName, x1, y2, x2 - x1, y3 - y2, u1, v2, u2, v3);
			DrawPatch(textureName, x2, y2, x3 - x2, y3 - y2, u2, v2, u3, v3);
		}

		private void DrawPatch(int textureName, float x, float y, float width, float height,
			float u0, float v0, float u1, float v1)
		{
			if (width <= 0f || height <= 0f) return;
			Renderer.Rectangle.DrawRaw(textureName, new Vector2(x, y), new Vector2(width, height), 0f,
				BackgroundColor, new Vector2(u0, v0), new Vector2(u1 - u0, v1 - v0));
		}

		private static float Clamp(float value, float minimum, float maximum)
		{
			if (value < minimum) return minimum;
			if (value > maximum) return maximum;
			return value;
		}
	}
}
