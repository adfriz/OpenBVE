using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A section header which expands or collapses the rows beneath it. Unlike
	/// <see cref="GLCollapsibleGroup"/> this has no drag grip, so it is suitable for
	/// ordinary option forms rather than reorderable lists.
	/// Container composition: this panel is a VBox (header row + direct-child rows);
	/// collapsing hides the row children and the VBox minimum size shrinks to the
	/// header (Godot FoldableContainer behaviour). No custom rect layout.
	/// </summary>
	public class GLCollapsibleSection : GLVBoxContainer
	{
		private sealed class HeaderRow : GLHBoxContainer
		{
			private readonly System.Action toggle;
			/// <summary>True when a child (the inline enable switch) consumed the release.</summary>
			public System.Func<int, int, bool> ClickConsumer;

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
				bool consumed = ClickConsumer != null && ClickConsumer(x, y);
				IsPressed = false;
				base.MouseUp(x, y);
				// A release on the inline switch must not also collapse the section.
				if (clicked && !consumed) toggle();
			}
		}

		private readonly HeaderRow header;
		private readonly GLIconButton chevron;
		private readonly GLLabel titleLabel;

		/// <summary>Optional enable switch on the header, between the chevron and the title.</summary>
		public GLToggle HeaderToggle { get; private set; }

		/// <summary>Display name of the section</summary>
		public string Title { get; }

		/// <summary>Whether the detail rows are hidden</summary>
		public bool Collapsed { get; private set; }

		public GLCollapsibleSection(BaseRenderer renderer, string title) : base(renderer)
		{
			Spacing = 4f;
			Title = title;
			header = new HeaderRow(renderer, () => SetCollapsed(!Collapsed))
			{
				Spacing = 8f,
				DrawBackground = true,
				CustomMinimumSize = new Vector2(0.0, GLTheme.RowHeight),
				SizeFlagsHorizontal = GLSizeFlags.Fill
			};
			chevron = new GLIconButton(renderer, renderer.SidebarExpandTexture, renderer.PassChevronDownTexture)
			{
				Size = new Vector2(GLTheme.TargetSize, GLTheme.TargetSize),
				IconSize = GLTheme.ChevronSize,
				OpticalOffset = new Vector2(1f, 0f)
			};
			header.AddChild(chevron);
			titleLabel = new GLLabel(renderer)
			{
				Text = title,
				TextColor = GLTheme.Accent,
				CustomMinimumSize = new Vector2(0.0, GLTheme.RowHeight),
				SizeFlagsVertical = GLSizeFlags.Fill
			};
			GLUI.ExpandHorizontal(titleLabel);
			header.AddChild(titleLabel);
			header.ClickConsumer = (x, y) => HeaderToggle != null && HeaderToggle.IsVisible &&
				HeaderToggle.Enabled && HeaderToggle.HitTest(x, y);
			AddChild(header);
			SetCollapsed(true);
		}

		/// <summary>
		/// Puts an enable switch directly on the header. Repeated calls return the same switch.
		/// The title is an expanding header child, so it gives up room automatically.
		/// </summary>
		public GLToggle AddHeaderToggle(bool initial, System.EventHandler handler)
		{
			if (HeaderToggle != null)
			{
				return HeaderToggle;
			}
			HeaderToggle = new GLToggle(Renderer)
			{
				Size = new Vector2(44f, GLTheme.RowHeight),
				Checked = initial
			};
			if (handler != null)
			{
				HeaderToggle.ValueChanged += handler;
			}
			// Index 1: after the chevron, before the title.
			header.AddChild(HeaderToggle);
			header.MoveChild(HeaderToggle, 1);
			QueueSort();
			return HeaderToggle;
		}

		/// <summary>Adds a row which is hidden while the section is collapsed. Rows are direct children (hosts that add to the section directly get the same behaviour).</summary>
		public void AddRow(GLControl row)
		{
			row.IsVisible = !Collapsed;
			row.SizeFlagsHorizontal = GLSizeFlags.Fill;
			AddChild(row);
		}

		public void SetCollapsed(bool value)
		{
			Collapsed = value;
			chevron.UseAlternate = !value;
			chevron.OpticalOffset = value ? new Vector2(1f, 0f) : new Vector2(0f, 1f);
			for (int i = 1; i < Children.Count; i++) Children[i].IsVisible = !value;
			QueueSort();
		}
	}
}
