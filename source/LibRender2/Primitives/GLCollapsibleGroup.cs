using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Generic collapsible list row: drag grip, chevron, title and optional trailing controls.
	/// Rows added with <see cref="AddRow"/> are hidden while the group is collapsed. Drag state
	/// is intentionally kept here so any reorderable list can lift this row by its grip.
	/// </summary>
	public class GLCollapsibleGroup : GLContainer, IGLReorderableItem
	{
		/// <summary>Header which keeps the title flexible and right-aligns trailing controls</summary>
		private sealed class HeaderRow : GLHBoxContainer
		{
			public HeaderRow(BaseRenderer renderer) : base(renderer)
			{
			}

			public override void PerformLayout()
			{
				if (Children.Count < 3)
				{
					base.PerformLayout();
					return;
				}
				Children[0].Location = new Vector2(Location.X + 2f, Location.Y + (GLTheme.RowHeight - GLTheme.IconSize) * 0.5);
				Children[0].Size = new Vector2(GLTheme.IconSize, GLTheme.IconSize);
				Children[1].Location = new Vector2(Location.X + 22f, Location.Y);
				Children[1].Size = new Vector2(GLTheme.TargetSize, GLTheme.TargetSize);

				float trailingWidth = 0f;
				for (int i = 3; i < Children.Count; i++) trailingWidth += (float)Children[i].Size.X + 2f;
				if (trailingWidth > 0f) trailingWidth -= 2f;

				const float titleStart = 50f;
				Children[2].Location = new Vector2(Location.X + titleStart, Location.Y);
				Children[2].Size = new Vector2(Math.Max(20f, Size.X - titleStart - trailingWidth - 8f), GLTheme.RowHeight);

				float x = (float)(Location.X + Size.X) - trailingWidth;
				for (int i = 3; i < Children.Count; i++)
				{
					Children[i].Location = new Vector2(x, Location.Y + (GLTheme.RowHeight - Children[i].Size.Y) * 0.5);
					x += (float)Children[i].Size.X + 2f;
				}
				for (int i = 0; i < Children.Count; i++) Children[i].PerformLayout();
			}
		}

		private readonly HeaderRow header;
		private readonly GLIconButton grip;
		private readonly GLIconButton chevron;

		/// <summary>Display name of this row, also used by the drag ghost</summary>
		public string Title { get; }
		string IGLReorderableItem.DragTitle => Title;
		/// <summary>Whether the detail rows are hidden</summary>
		public bool Collapsed = true;
		/// <summary>Raised whenever the group is expanded or collapsed</summary>
		public EventHandler CollapseChanged;
		/// <summary>The grip, exposed so callers can change its appearance</summary>
		public GLIconButton Grip => grip;
		/// <summary>The chevron, exposed so callers can change its artwork or tint</summary>
		public GLIconButton Chevron => chevron;

		public GLCollapsibleGroup(BaseRenderer renderer, string title, Texture gripTexture, Texture collapsedChevron, Texture expandedChevron) : base(renderer)
		{
			IsVisible = true;
			Title = title;
			header = new HeaderRow(renderer) { Spacing = 8f, DrawBackground = true };
			header.Size = new Vector2(300f, GLTheme.RowHeight);

			grip = new GLIconButton(renderer, gripTexture) { Size = new Vector2(GLTheme.IconSize, GLTheme.IconSize) };
			header.Children.Add(grip);

			chevron = new GLIconButton(renderer, collapsedChevron, expandedChevron)
			{
				Size = new Vector2(GLTheme.TargetSize, GLTheme.TargetSize),
				IconSize = GLTheme.ChevronSize,
				DrawHoverBackground = true,
				Tint = GLTheme.Icon,
				OpticalOffset = new Vector2(1f, 0f)
			};
			chevron.OnClick += (s, e) => SetCollapsed(!Collapsed);
			header.Children.Add(chevron);

			var name = new Label(renderer, title)
			{
				BackgroundColor = new Color128(0f, 0f, 0f, 0f),
				Size = new Vector2(220f, GLTheme.RowHeight)
			};
			header.Children.Add(name);

			Children.Add(header);
		}

		/// <summary>Adds a control to the right-hand side of the header</summary>
		public void AddTrailingControl(GLControl control)
		{
			header.Children.Add(control);
		}

		/// <summary>Adds a detail row which is hidden while the group is collapsed</summary>
		public void AddRow(GLControl row)
		{
			row.IsVisible = !Collapsed;
			Children.Add(row);
		}

		public void SetCollapsed(bool value)
		{
			Collapsed = value;
			chevron.UseAlternate = !value;
			// Nudge a caret toward its point: right for collapsed, down for expanded.
			chevron.OpticalOffset = value ? new Vector2(1f, 0f) : new Vector2(0f, 1f);
			for (int i = 1; i < Children.Count; i++) Children[i].IsVisible = !value;
			PerformLayout();
			CollapseChanged?.Invoke(this, EventArgs.Empty);
		}

		public override void PerformLayout()
		{
			header.Location = Location;
			header.Size = new Vector2(Size.X, GLTheme.RowHeight);
			header.PerformLayout();
			if (Collapsed)
			{
				Size = new Vector2(Size.X, GLTheme.RowHeight);
				return;
			}
			double y = GLTheme.RowHeight + 4f;
			for (int i = 1; i < Children.Count; i++)
			{
				GLControl row = Children[i];
				row.Location = new Vector2(Location.X + 8f, Location.Y + y);
				row.Size = new Vector2(Math.Max(40f, Size.X - 8f), row.Size.Y);
				row.PerformLayout();
				y += row.Size.Y + 4f;
			}
			Size = new Vector2(Size.X, (float)(y - 4f));
		}

		/// <summary>True on the grip or the empty title area, false on any button or control</summary>
		public bool IsOnDragGrip(int x, int y)
		{
			if (x < header.Location.X || x > header.Location.X + header.Size.X ||
			    y < header.Location.Y || y > header.Location.Y + header.Size.Y) return false;
			for (int i = 1; i < header.Children.Count; i++)
			{
				// Index 2 is the title label, which stays draggable.
				if (i != 2 && header.Children[i].HitTest(x, y)) return false;
			}
			return true;
		}

		/// <summary>Claims the press so a parent list can start a drag; commit happens on release</summary>
		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			if (IsOnDragGrip(x, y))
			{
				IsPressed = true;
				CurrentlySelected = true;
				return;
			}
			base.MouseDown(x, y);
		}
	}
}
