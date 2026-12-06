using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A section header which expands or collapses the rows beneath it. Unlike
	/// <see cref="GLCollapsibleGroup"/> this has no drag grip, so it is suitable for
	/// ordinary option forms rather than reorderable lists.
	/// </summary>
	public class GLCollapsibleSection : GLContainer
	{
		private sealed class HeaderRow : GLHBoxContainer
		{
			private readonly System.Action toggle;

			public HeaderRow(BaseRenderer renderer, System.Action toggle) : base(renderer)
			{
				this.toggle = toggle;
			}

			public override void MouseDown(int x, int y)
			{
				if (!IsVisible || !Enabled) return;
				if (HitTest(x, y)) IsPressed = true;
				base.MouseDown(x, y);
			}

			public override void MouseUp(int x, int y)
			{
				if (!IsVisible || !Enabled) return;
				bool clicked = IsPressed && HitTest(x, y);
				IsPressed = false;
				base.MouseUp(x, y);
				if (clicked) toggle();
			}
		}

		private readonly HeaderRow header;
		private readonly GLIconButton chevron;

		/// <summary>Display name of the section</summary>
		public string Title { get; }

		/// <summary>Whether the detail rows are hidden</summary>
		public bool Collapsed { get; private set; }

		public GLCollapsibleSection(BaseRenderer renderer, string title) : base(renderer)
		{
			IsVisible = true;
			Title = title;
			header = new HeaderRow(renderer, () => SetCollapsed(!Collapsed))
			{
				Spacing = 8f,
				DrawBackground = true,
				Size = new Vector2(300f, GLTheme.RowHeight)
			};
			chevron = new GLIconButton(renderer, renderer.SidebarExpandTexture, renderer.PassChevronDownTexture)
			{
				Size = new Vector2(GLTheme.TargetSize, GLTheme.TargetSize),
				IconSize = GLTheme.ChevronSize,
				OpticalOffset = new Vector2(1f, 0f)
			};
			header.Children.Add(chevron);
			header.AddChild(new GLLabel(renderer)
			{
				Text = title,
				TextColor = GLTheme.Accent,
				Size = new Vector2(260f, GLTheme.RowHeight)
			});
			Children.Add(header);
			SetCollapsed(true);
		}

		/// <summary>Adds a row which is hidden while the section is collapsed</summary>
		public void AddRow(GLControl row)
		{
			row.IsVisible = !Collapsed;
			AddChild(row);
		}

		public void SetCollapsed(bool value)
		{
			Collapsed = value;
			chevron.UseAlternate = !value;
			chevron.OpticalOffset = value ? new Vector2(1f, 0f) : new Vector2(0f, 1f);
			for (int i = 1; i < Children.Count; i++) Children[i].IsVisible = !value;
			PerformLayout();
		}

		public override void PerformLayout()
		{
			for (int i = 1; i < Children.Count; i++) Children[i].IsVisible = !Collapsed;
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
				if (!row.IsVisible) continue;
				row.Location = new Vector2(Location.X + 8f, Location.Y + y);
				row.Size = new Vector2(System.Math.Max(40f, Size.X - 8f), row.Size.Y);
				row.PerformLayout();
				y += row.Size.Y + 4f;
			}
			Size = new Vector2(Size.X, (float)(y - 4f));
		}
	}
}
