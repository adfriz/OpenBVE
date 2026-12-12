using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// An editable text field paired with a drop-down list of suggested values.
	/// Composite leaf: an HBox of the expanding text field and the fixed-width
	/// arrow button; the suggestion list is a popup drawn/routed like a dropdown.
	/// </summary>
	public class GLEditableComboBox : GLHBoxContainer
	{
		private float arrowWidth = 24f;
		/// <summary>Width of the arrow button.</summary>
		public float ArrowWidth
		{
			get => arrowWidth;
			set
			{
				if (arrowWidth == value) return;
				arrowWidth = value;
				arrow.CustomMinimumSize = new Vector2(value, 0.0);
				arrow.Size = new Vector2(value, arrow.Size.Y);
				QueueSort();
			}
		}
		public float ItemHeight = 24f;
		public float MaxListHeight = 200f;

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
			Spacing = 0f;
			Size = new Vector2(200, 28);
			field = new GLTextField(renderer);
			field.SizeFlagsVertical = GLSizeFlags.Fill;
			GLUI.ExpandHorizontal(field);
			field.MinSize = new Vector2(0.0, 0.0);
			AddChild(field);
			arrow = new GLButton(renderer) { Text = "v", Flat = true, Size = new Vector2(arrowWidth, 28), CustomMinimumSize = new Vector2(arrowWidth, 0.0) };
			arrow.OnClick += (sender, e) => listOpen = !listOpen;
			AddChild(arrow);
		}

		private double ListTop => GlobalLocation.Y + Size.Y + 2;

		private double ListHeight => System.Math.Min(items.Count * ItemHeight, MaxListHeight);

		private bool IsInList(int x, int y)
		{
			return listOpen && items.Count > 0 &&
			       x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X &&
			       y >= ListTop && y <= ListTop + ListHeight;
		}

		private int IndexAt(int y)
		{
			if (!listOpen || items.Count == 0 || y < ListTop || y > ListTop + ListHeight) return -1;
			int index = (int)((y - ListTop) / ItemHeight);
			return index >= 0 && index < items.Count ? index : -1;
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			base.Draw();
			if (!listOpen || items.Count == 0) return;
			float x = (float)GlobalLocation.X;
			float y = (float)ListTop;
			float width = (float)Size.X;
			float height = (float)ListHeight;
			Renderer.Rectangle.DrawRounded(null, new Vector2(x, y), new Vector2(width, height), 4f, StyleColor(GLStyleKey.ControlBackground, () => GLTheme.ControlBackground));
			Renderer.Rectangle.Draw(null, new Vector2(x, y), new Vector2(width, 1f), StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder));
			for (int i = 0; i < items.Count && i * ItemHeight < height; i++)
			{
				float rowY = y + i * ItemHeight;
				if (i == selectedIndex || i == hoveredIndex)
				{
					Renderer.Rectangle.Draw(null, new Vector2(x, rowY), new Vector2(width, ItemHeight - 1f),
						i == selectedIndex ? StyleColor(GLStyleKey.ControlHover, () => GLTheme.ControlHover) : StyleColor(GLStyleKey.ControlBackground, () => GLTheme.ControlBackground));
				}
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, items[i],
					new Vector2(x + 6f, rowY + 4f), TextAlignment.TopLeft, StyleColor(GLStyleKey.Text, () => GLTheme.Text));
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
			if (listOpen && (x < GlobalLocation.X || x > GlobalLocation.X + Size.X || y < GlobalLocation.Y || y > GlobalLocation.Y + Size.Y + ListHeight + 2))
			{
				listOpen = false;
			}
		}
	}
}
