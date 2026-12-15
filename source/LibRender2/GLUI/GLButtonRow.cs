using System;
using System.Collections.Generic;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>How an action row positions its buttons when the row is wider than they are.</summary>
	public enum GLButtonRowAlignment
	{
		Left,
		Center,
		Right
	}

	/// <summary>
	/// Reusable action bar with a standard button size and alignment. Use Add() for custom
	/// buttons or the OK/Cancel/Apply helpers for the common dialog footer.
	/// </summary>
	public class GLButtonRow : GLHBoxContainer
	{
		private readonly List<GLButton> buttons = new List<GLButton>();
		private readonly GLSpacer leadingSpacer;
		private readonly GLSpacer trailingSpacer;
		private GLButtonRowAlignment alignment = GLButtonRowAlignment.Right;

		public new GLButtonRowAlignment Alignment
		{
			get => alignment;
			set
			{
				if (alignment == value) return;
				alignment = value;
				ApplyAlignment();
			}
		}

		/// <summary>Default width used by buttons which do not pass an explicit width.</summary>
		public float ButtonWidth = 90f;

		/// <summary>Default height shared by every button in the row.</summary>
		public float ButtonHeight = 30f;

		public IReadOnlyList<GLButton> Buttons => buttons;

		public GLButtonRow(BaseRenderer renderer, float spacing = 8f) : base(renderer)
		{
			Spacing = spacing;
			Size = new Vector2(320f, ButtonHeight);

			leadingSpacer = NewSpacer();
			trailingSpacer = NewSpacer();
			AddChild(leadingSpacer);
			AddChild(trailingSpacer);
			ApplyAlignment();
		}

		private GLSpacer NewSpacer()
		{
			var spacer = new GLSpacer(Renderer) { Size = new Vector2(0f, ButtonHeight) };
			spacer.ExpandHorizontal();
			return spacer;
		}

		/// <summary>Adds a themed button. A width of zero uses <see cref="ButtonWidth"/>.</summary>
		public GLButton Add(string text, EventHandler onClick, float width = 0f)
		{
			GLButton button = GLUI.Button(Renderer, text ?? string.Empty, onClick);
			button.Size = new Vector2(width > 0f ? width : ButtonWidth, ButtonHeight);
			button.SizeFlagVertical = GLSizeFlag.ShrinkCenter;
			button.Name = text ?? string.Empty;
			buttons.Add(button);
			AddChild(button);
			ApplyAlignment();
			return button;
		}

		public GLButton AddOk(EventHandler onClick) => Add("OK", onClick);

		public GLButton AddCancel(EventHandler onClick) => Add("Cancel", onClick);

		public GLButton AddApply(EventHandler onClick) => Add("Apply", onClick);

		public GLButton AddClose(EventHandler onClick) => Add("Close", onClick);

		/// <summary>
		/// Moves the two reusable spacers around the buttons. Invisible spacers are skipped by
		/// GLBoxContainer, so alignment changes never rebuild the child list.
		/// </summary>
		private void ApplyAlignment()
		{
			Children.Remove(leadingSpacer);
			Children.Remove(trailingSpacer);

			leadingSpacer.Size = new Vector2(0f, ButtonHeight);
			trailingSpacer.Size = new Vector2(0f, ButtonHeight);
			leadingSpacer.IsVisible = alignment != GLButtonRowAlignment.Left;
			trailingSpacer.IsVisible = alignment == GLButtonRowAlignment.Center;

			if (alignment != GLButtonRowAlignment.Left) Children.Insert(0, leadingSpacer);
			for (int i = 0; i < buttons.Count; i++) buttons[i].Size = new Vector2(buttons[i].Size.X, ButtonHeight);
			if (alignment == GLButtonRowAlignment.Center) Children.Add(trailingSpacer);
		}
	}
}
