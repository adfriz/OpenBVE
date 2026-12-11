using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>A slim footer bar with a message, optional right-aligned text and progress.</summary>
	public class GLStatusBar : GLControl
	{
		public string Message = string.Empty;
		public string RightText = string.Empty;

		/// <summary>Progress from 0 to 1, or a negative value to hide the bar.</summary>
		public double Progress = -1.0;

		public GLStatusBar(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(400, 26);
			SetThemeBackground(() => GLTheme.PanelBackground);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Renderer.Rectangle.Draw(null, GlobalLocation, Size, BackgroundColor);
			Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(Size.X, 1f), GLTheme.ControlBorder);
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Message,
				new Vector2(GlobalLocation.X + 8f, GlobalLocation.Y + 5f), TextAlignment.TopLeft, GLTheme.Text);
			if (!string.IsNullOrEmpty(RightText))
			{
				float width = GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, RightText);
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, RightText,
					new Vector2(GlobalLocation.X + Size.X - width - 8f, GlobalLocation.Y + 5f), TextAlignment.TopLeft, GLTheme.DimmedText);
			}
			if (Progress >= 0.0)
			{
				float trackY = (float)(GlobalLocation.Y + Size.Y - 4);
				float trackWidth = (float)(Size.X - 16);
				Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X + 8f, trackY), new Vector2(trackWidth, 2f), GLTheme.ScrollbarTrack);
				double clamped = Progress > 1.0 ? 1.0 : Progress < 0.0 ? 0.0 : Progress;
				Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X + 8f, trackY), new Vector2((float)(trackWidth * clamped), 2f), GLTheme.ScrollbarHandle);
			}
			DrawFocusRing();
		}
	}
}
