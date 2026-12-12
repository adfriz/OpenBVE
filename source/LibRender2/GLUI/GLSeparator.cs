using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>Godot Separator: a dividing line, drawn from the "separator" theme stylebox when one resolves, otherwise a theme-coloured line. Never takes pointer input.</summary>
	public class GLSeparator : GLControl
	{
		/// <summary>True for a vertical separator (Godot VSeparator), false for horizontal.</summary>
		public bool Vertical;

		/// <summary>Line thickness in pixels when no stylebox is resolved.</summary>
		public float Thickness = 1f;

		/// <summary>Line colour when no stylebox is resolved.</summary>
		public Color128 Color
		{
			get => StyleColor(GLStyleKey.Divider, () => GLTheme.WithAlpha(GLTheme.Icon, 0.18f));
			set => SetStyleColor(GLStyleKey.Divider, value);
		}

		public GLSeparator(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			MouseFilter = GLMouseFilter.Ignore;
			Size = new Vector2(300f, 8f);
		}

		/// <summary>Godot Separator minimum size: the resolved stylebox minimum, else just the line thickness on the cross axis.</summary>
		public override Vector2 GetMinimumSize()
		{
			GLStyleBox stylebox = GetThemeStylebox("separator");
			if (stylebox != null) return stylebox.GetMinimumSize();
			return Vertical ? new Vector2(Thickness, 0.0) : new Vector2(0.0, Thickness);
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			GLStyleBox stylebox = GetThemeStylebox("separator");
			if (stylebox != null)
			{
				stylebox.Draw(Renderer, GlobalLocation, Size);
				return;
			}
			if (Vertical)
			{
				double x = GlobalLocation.X + (Size.X - Thickness) * 0.5;
				Renderer.Rectangle.Draw(null, new Vector2(x, GlobalLocation.Y), new Vector2(Thickness, Size.Y), Color);
			}
			else
			{
				double y = GlobalLocation.Y + (Size.Y - Thickness) * 0.5;
				Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, y), new Vector2(Size.X, Thickness), Color);
			}
		}

		public override bool HitTest(int x, int y)
		{
			return false;
		}
	}

	/// <summary>Godot HSeparator.</summary>
	public class GLHSeparator : GLSeparator
	{
		public GLHSeparator(BaseRenderer renderer) : base(renderer)
		{
			Vertical = false;
		}
	}

	/// <summary>Godot VSeparator.</summary>
	public class GLVSeparator : GLSeparator
	{
		public GLVSeparator(BaseRenderer renderer) : base(renderer)
		{
			Vertical = true;
			Size = new Vector2(8f, 300f);
		}
	}
}
