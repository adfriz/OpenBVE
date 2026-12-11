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
	/// Container composition: this panel is a VBox (header HBox + direct-child rows);
	/// collapsing hides the rows and the VBox minimum size shrinks to the header.
	/// The header is a plain HBox row: grip, chevron, expanding title, trailing controls.
	/// </summary>
	public class GLCollapsibleGroup : GLVBoxContainer, IGLReorderableItem
	{
		private readonly GLHBoxContainer header;
		private readonly GLIconButton grip;
		private readonly GLIconButton chevron;
		private bool collapsed = true;

		/// <summary>Display name of this row, also used by the drag ghost</summary>
		public string Title { get; }
		string IGLReorderableItem.DragTitle => Title;
		/// <summary>Whether the detail rows are hidden. Setting it updates the chevron and row visibility (without raising CollapseChanged, like SetCollapsed does).</summary>
		public bool Collapsed
		{
			get => collapsed;
			set
			{
				if (collapsed == value) return;
				collapsed = value;
				ApplyCollapsedState();
			}
		}
		/// <summary>Raised whenever the group is expanded or collapsed via SetCollapsed.</summary>
		public EventHandler CollapseChanged;
		/// <summary>The grip, exposed so callers can change its appearance</summary>
		public GLIconButton Grip => grip;
		/// <summary>The chevron, exposed so callers can change its artwork or tint</summary>
		public GLIconButton Chevron => chevron;

		public GLCollapsibleGroup(BaseRenderer renderer, string title, Texture gripTexture, Texture collapsedChevron, Texture expandedChevron) : base(renderer)
		{
			Spacing = 4f;
			Title = title;
			header = GLUI.Row(renderer, 0f);
			header.DrawBackground = true;
			header.CustomMinimumSize = new Vector2(0.0, GLTheme.RowHeight);
			header.SizeFlagsHorizontal = GLSizeFlags.Fill;

			header.AddChild(GLUI.Spacer(renderer, 2f, 1f));
			grip = new GLIconButton(renderer, gripTexture) { Size = new Vector2(GLTheme.IconSize, GLTheme.IconSize) };
			grip.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			header.AddChild(grip);
			header.AddChild(GLUI.Spacer(renderer, 4f, 1f));

			chevron = new GLIconButton(renderer, collapsedChevron, expandedChevron)
			{
				Size = new Vector2(GLTheme.TargetSize, GLTheme.TargetSize),
				IconSize = GLTheme.ChevronSize,
				DrawHoverBackground = true,
				OpticalOffset = new Vector2(1f, 0f)
			};
			chevron.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			chevron.OnClick += (s, e) => SetCollapsed(!Collapsed);
			header.AddChild(chevron);
			header.AddChild(GLUI.Spacer(renderer, 4f, 1f));

			var name = new GLLabel(renderer)
			{
				Text = title,
				BackgroundColor = new Color128(0f, 0f, 0f, 0f),
				CustomMinimumSize = new Vector2(0.0, GLTheme.RowHeight),
				SizeFlagsVertical = GLSizeFlags.Fill
			};
			GLUI.ExpandHorizontal(name);
			header.AddChild(name);

			AddChild(header);
			ApplyCollapsedState();
		}

		/// <summary>Adds a control to the right-hand side of the header (after the expanding title).</summary>
		public void AddTrailingControl(GLControl control)
		{
			control.SizeFlagsVertical = GLSizeFlags.ShrinkCenter;
			header.AddChild(control);
		}

		/// <summary>Adds a detail row which is hidden while the group is collapsed</summary>
		public void AddRow(GLControl row)
		{
			row.IsVisible = !Collapsed;
			row.SizeFlagsHorizontal = GLSizeFlags.Fill;
			AddChild(row);
		}

		private void ApplyCollapsedState()
		{
			chevron.UseAlternate = !collapsed;
			// Nudge a caret toward its point: right for collapsed, down for expanded.
			chevron.OpticalOffset = collapsed ? new Vector2(1f, 0f) : new Vector2(0f, 1f);
			for (int i = 1; i < Children.Count; i++) Children[i].IsVisible = !collapsed;
			QueueSort();
		}

		public void SetCollapsed(bool value)
		{
			if (collapsed != value)
			{
				collapsed = value;
				ApplyCollapsedState();
			}
			CollapseChanged?.Invoke(this, EventArgs.Empty);
		}

		/// <summary>True only while the pointer is on the grip icon; the title and empty header space are not drag handles</summary>
		public bool IsOnDragGrip(int x, int y)
		{
			return IsVisible && Enabled && grip.IsVisible && grip.HitTest(x, y);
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
