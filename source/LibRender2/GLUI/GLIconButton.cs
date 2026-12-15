using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Reusable icon-only button. The artwork is centred inside a (usually larger) pointer
	/// target and can be tinted, swapped for a second state, and nudged for optical alignment.
	/// Used for the pass grip, reset icon and collapse chevron, but usable by any GUI panel.
	/// </summary>
	public class GLIconButton : GLControl
	{
		/// <summary>Primary artwork</summary>
		public new Texture Texture;
		/// <summary>Optional artwork shown when <see cref="UseAlternate"/> is true</summary>
		public Texture AlternateTexture;
		/// <summary>Which artwork to show</summary>
		public bool UseAlternate;
		/// <summary>Colour multiplier applied to the artwork</summary>
		public Color128 Tint
		{
			get => StyleColor(GLStyleKey.IconTint, () => GLTheme.Icon);
			set => SetStyleColor(GLStyleKey.IconTint, value);
		}
		/// <summary>Whether a subtle background is drawn behind the icon on hover/press</summary>
		public bool DrawHoverBackground;
		private float? cornerRadius;
		/// <summary>Corner radius of that hover background, from the theme palette unless set explicitly</summary>
		public float CornerRadius {
			get => cornerRadius ?? GetThemeCornerRadius();
			set => cornerRadius = value;
		}
		/// <summary>Size at which the artwork is drawn; the hit target keeps its own <see cref="GLControl.Size"/></summary>
		public float IconSize = GLTheme.IconSize;
		/// <summary>Optical nudge applied after centring, e.g. toward the point of a caret</summary>
		public Vector2 OpticalOffset;
		/// <summary>Keeps the button in the layout but draws and accepts nothing.</summary>
		public bool HideIcon;

		public GLIconButton(BaseRenderer renderer, Texture texture = null, Texture alternateTexture = null) : base(renderer)
		{
			IsVisible = true;
			Texture = texture;
			AlternateTexture = alternateTexture;
		}

		public override void Draw()
		{
			if (!IsVisible || HideIcon) return;
			if (DrawHoverBackground && (CurrentlySelected || IsPressed))
			{
				Renderer.Rectangle.DrawRounded(null, GlobalLocation, Size, CornerRadius, GLTheme.IconHoverBackground);
			}
			Texture texture = UseAlternate ? AlternateTexture ?? Texture : Texture;
			if (texture != null)
			{
				Vector2 iconLocation = GLTheme.Centered(GlobalLocation, Size, IconSize, IconSize, OpticalOffset);
				Renderer.Rectangle.Draw(texture, iconLocation, new Vector2(IconSize, IconSize), Tint);
			}
			DrawFocusRing();
		}

		public override void MouseMove(int x, int y)
		{
			CurrentlySelected = !HideIcon && Enabled && HitTest(x, y);
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || HideIcon || !Enabled) return;
			if (HitTest(x, y)) IsPressed = true;
		}

		public override void MouseUp(int x, int y)
		{
			if (HideIcon)
			{
				IsPressed = false;
				return;
			}
			bool clicked = IsPressed && HitTest(x, y);
			IsPressed = false;
			if (clicked) OnClick?.Invoke(this, EventArgs.Empty);
		}
	}
}
