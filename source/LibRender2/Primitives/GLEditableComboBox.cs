using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>An editable text field paired with a drop-down list of suggested values.</summary>
	public class GLEditableComboBox : GLContainer
	{
		private const float ArrowWidth = 24f;
		private const float ItemHeight = 24f;
		private const float MaxListHeight = 200f;

		private readonly GLTextField field;
		private readonly GLButton arrow;
		private readonly List<string> items = new List<string>();
		private int selectedIndex = -1;
		private int hoveredIndex = -1;
		private bool listOpen;

		public EventHandler SelectionChanged;

		public GLTextField Field => field;
		public IList<string> Items => items;

		public string Text
		{
			get => field.Text;
			set => field.Text = value;
		}

		public int SelectedIndex
		{
			get => selectedIndex;
			set
			{
				if (value < 0 || value >= items.Count) return;
				selectedIndex = value;
				field.Text = items[value];
				SelectionChanged?.Invoke(this, EventArgs.Empty);
			}
		}

		public GLEditableComboBox(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(200, 28);
			field = new GLTextField(renderer);
			arrow = new GLButton(renderer) { Text = "v", Flat = true };
			arrow.OnClick += (sender, e) => listOpen = !listOpen;
			Children.Add(field);
			Children.Add(arrow);
		}

		private double ListTop => Location.Y + Size.Y + 2;

		private double ListHeight => System.Math.Min(items.Count * ItemHeight, MaxListHeight);

		private bool IsInList(int x, int y)
		{
			return listOpen && items.Count > 0 &&
			       x >= Location.X && x <= Location.X + Size.X &&
			       y >= ListTop && y <= ListTop + ListHeight;
		}

		private int IndexAt(int y)
		{
			if (!listOpen || items.Count == 0 || y < ListTop || y > ListTop + ListHeight) return -1;
			int index = (int)((y - ListTop) / ItemHeight);
			return index >= 0 && index < items.Count ? index : -1;
		}

		public override void PerformLayout()
		{
			field.Location = Location;
			field.Size = new Vector2((float)System.Math.Max(0.0, Size.X - ArrowWidth), (float)Size.Y);
			arrow.Location = new Vector2((float)(Location.X + Size.X - ArrowWidth), (float)Location.Y);
			arrow.Size = new Vector2(ArrowWidth, (float)Size.Y);
			base.PerformLayout();
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			PerformLayout();
			base.Draw();
			if (!listOpen || items.Count == 0) return;
			float x = (float)Location.X;
			float y = (float)ListTop;
			float width = (float)Size.X;
			float height = (float)ListHeight;
			Renderer.Rectangle.DrawRounded(null, new Vector2(x, y), new Vector2(width, height), 4f, GLTheme.ControlBackground);
			Renderer.Rectangle.Draw(null, new Vector2(x, y), new Vector2(width, 1f), GLTheme.ControlBorder);
			for (int i = 0; i < items.Count && i * ItemHeight < height; i++)
			{
				float rowY = y + i * ItemHeight;
				if (i == selectedIndex || i == hoveredIndex)
				{
					Renderer.Rectangle.Draw(null, new Vector2(x, rowY), new Vector2(width, ItemHeight - 1f),
						i == selectedIndex ? GLTheme.ControlHover : GLTheme.ControlBackground);
				}
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, items[i],
					new Vector2(x + 6f, rowY + 4f), TextAlignment.TopLeft, Color128.White);
			}
		}

		public override void MouseMove(int x, int y)
		{
			hoveredIndex = IndexAt(y);
			base.MouseMove(x, y);
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			if (IsInList(x, y))
			{
				int index = IndexAt(y);
				if (index >= 0)
				{
					SelectedIndex = index;
					listOpen = false;
				}
				return;
			}
			base.MouseDown(x, y);
			if (listOpen && (x < Location.X || x > Location.X + Size.X || y < Location.Y || y > Location.Y + Size.Y + ListHeight + 2))
			{
				listOpen = false;
			}
		}
	}
}
