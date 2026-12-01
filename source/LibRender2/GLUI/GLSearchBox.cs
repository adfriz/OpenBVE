using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>A text field with a placeholder and a one-click clear button.</summary>
	public class GLSearchBox : GLTextField
	{
		public GLSearchBox(BaseRenderer renderer) : base(renderer)
		{
			Placeholder = "Search...";
		}

		private bool IsOnClear(int x, int y)
		{
			return !string.IsNullOrEmpty(Text) &&
			       x >= Location.X + Size.X - 22 && x <= Location.X + Size.X - 4 &&
			       y >= Location.Y + 4 && y <= Location.Y + Size.Y - 4;
		}

		public override void Draw()
		{
			base.Draw();
			if (string.IsNullOrEmpty(Text)) return;
			float x = (float)(Location.X + Size.X - 18);
			float y = (float)(Location.Y + Size.Y / 2.0);
			Renderer.Rectangle.Draw(null, new Vector2(x, y - 4f), new Vector2(8f, 1.5f), GLTheme.DimmedText);
			Renderer.Rectangle.Draw(null, new Vector2(x, y + 4f), new Vector2(8f, 1.5f), GLTheme.DimmedText);
		}

		public override void MouseDown(int x, int y)
		{
			if (IsOnClear(x, y))
			{
				Clear();
				return;
			}
			base.MouseDown(x, y);
		}
	}
}
