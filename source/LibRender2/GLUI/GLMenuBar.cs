using System.Collections.Generic;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>A reusable menu bar whose entries open <see cref="GLContextMenu"/> popups.</summary>
	public class GLMenuBar : GLContainer
	{
		private sealed class Entry
		{
			internal string Title;
			internal GLContextMenu Popup;
		}

		private readonly List<Entry> entries = new List<Entry>();
		private int openIndex = -1;
		private int hoverIndex = -1;

		/// <summary>Width of each top-level menu title.</summary>
		public float ItemWidth = 84f;

		public GLMenuBar(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(400, 28);
		}

		/// <summary>Adds a top-level menu and returns its popup for item registration.</summary>
		public GLContextMenu AddMenu(string title)
		{
			Entry entry = new Entry { Title = title ?? string.Empty, Popup = new GLContextMenu(Renderer) };
			entries.Add(entry);
			Children.Add(entry.Popup);
			return entry.Popup;
		}

		private int IndexAt(int x, int y)
		{
			if (y < GlobalLocation.Y || y > GlobalLocation.Y + Size.Y) return -1;
			if (x < GlobalLocation.X || x >= GlobalLocation.X + ItemWidth * entries.Count) return -1;
			return (int)((x - GlobalLocation.X) / ItemWidth);
		}

		private void Close()
		{
			if (openIndex >= 0 && openIndex < entries.Count) entries[openIndex].Popup.Hide();
			openIndex = -1;
		}

		private void Open(int index)
		{
			Close();
			openIndex = index;
			entries[index].Popup.Show((int)(GlobalLocation.X + index * ItemWidth), (int)(GlobalLocation.Y + Size.Y));
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Renderer.Rectangle.Draw(null, GlobalLocation, Size, StyleColor(GLStyleKey.PanelBackground, () => GLTheme.PanelBackground));
			Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(Size.X, 1f), StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder));
			for (int i = 0; i < entries.Count; i++)
			{
				if (i == openIndex || i == hoverIndex)
				{
					Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X + i * ItemWidth, GlobalLocation.Y),
						new Vector2(ItemWidth, (float)Size.Y), StyleColor(GLStyleKey.ControlHover, () => GLTheme.ControlHover));
				}
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, entries[i].Title,
					new Vector2(GlobalLocation.X + i * ItemWidth + 8f, GlobalLocation.Y + 5f),
					TextAlignment.TopLeft, StyleColor(GLStyleKey.Text, () => GLTheme.Text));
			}
			base.Draw();
			DrawFocusRing();
		}

		public override void MouseMove(int x, int y)
		{
			hoverIndex = IndexAt(x, y);
			base.MouseMove(x, y);
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			int index = IndexAt(x, y);
			if (index >= 0)
			{
				if (openIndex == index) Close();
				else Open(index);
				return;
			}
			if (openIndex >= 0 && !entries[openIndex].Popup.HitTest(x, y)) Close();
			base.MouseDown(x, y);
		}
	}
}
