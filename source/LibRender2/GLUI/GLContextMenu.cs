using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>A reusable right-click style menu popup.</summary>
	public class GLContextMenu : GLContainer
	{
		private sealed class Entry
		{
			internal string Text;
			internal EventHandler Click;
		}

		private readonly List<Entry> entries = new List<Entry>();
		public float ItemHeight = 26f;
		private float itemWidth = 140f;

		public GLContextMenu(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;
		}

		/// <summary>Removes all entries so the same popup can be rebuilt for a new context.</summary>
		public void Clear()
		{
			entries.Clear();
			itemWidth = 140f;
		}

		public void Add(string text, EventHandler onClick)
		{
			entries.Add(new Entry { Text = text ?? string.Empty, Click = onClick });
			float width = GLTextUtils.MeasureWidth(Renderer == null ? null : Renderer.Fonts.NormalFont, text ?? string.Empty) + 24f;
			if (width > itemWidth) itemWidth = width;
		}

		public void Show(int x, int y)
		{
			GlobalPosition = new Vector2(x, y);
			Size = new Vector2(itemWidth, entries.Count * ItemHeight);
			IsVisible = true;
		}

		public void Hide()
		{
			IsVisible = false;
		}

		/// <summary>Call from the parent when a click lands outside the popup.</summary>
		public bool HandleOutsideClick(int x, int y)
		{
			if (!IsVisible) return false;
			if (x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y) return false;
			Hide();
			return true;
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Renderer.Rectangle.DrawRounded(null, GlobalLocation, Size, 4f, StyleColor(GLStyleKey.PanelBackground, () => GLTheme.PanelBackground));
			Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(Size.X, 1f), StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder));
			for (int i = 0; i < entries.Count; i++)
			{
				float y = (float)(GlobalLocation.Y + i * ItemHeight);
				if (CurrentlySelected && y <= LastPointerY && y + ItemHeight >= LastPointerY)
				{
					Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, y), new Vector2(Size.X, ItemHeight), StyleColor(GLStyleKey.ControlHover, () => GLTheme.ControlHover));
				}
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, entries[i].Text,
					new Vector2(GlobalLocation.X + 8f, y + 4f), TextAlignment.TopLeft, StyleColor(GLStyleKey.Text, () => GLTheme.Text));
			}
		}

		public override void MouseMove(int x, int y)
		{
			CurrentlySelected = x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X && y >= GlobalLocation.Y && y <= GlobalLocation.Y + Size.Y;
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible) return;
			int index = (int)((y - GlobalLocation.Y) / ItemHeight);
			Hide();
			if (index < 0 || index >= entries.Count) return;
			entries[index].Click?.Invoke(this, EventArgs.Empty);
		}
	}
}
