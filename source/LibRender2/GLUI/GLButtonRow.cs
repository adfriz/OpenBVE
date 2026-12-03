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
		private GLSpacer leadingSpacer;
		private GLSpacer trailingSpacer;
		private GLButtonRowAlignment alignment = GLButtonRowAlignment.Right;

		public GLButtonRowAlignment Alignment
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
			ApplyAlignment();
		}

		/// <summary>Adds a themed button. A width of zero uses <see cref="ButtonWidth"/>.</summary>
		public GLButton Add(string text, EventHandler onClick, float width = 0f)
		{
			GLButton button = GLUI.Button(Renderer, text ?? string.Empty, onClick);
			button.Size = new Vector2(width > 0f ? width : ButtonWidth, ButtonHeight);
			button.SizeFlagVertical = GLSizeFlag.ShrinkCenter;
			button.Name = text ?? string.Empty;
			buttons.Add(button);
			ApplyAlignment();
			return button;
		}

		public GLButton AddOk(EventHandler onClick) => Add("OK", onClick);

		public GLButton AddCancel(EventHandler onClick) => Add("Cancel", onClick);

		public GLButton AddApply(EventHandler onClick) => Add("Apply", onClick);

		public GLButton AddClose(EventHandler onClick) => Add("Close", onClick);

		/// <summary>
		/// Rebuilds the child list so expanding spacers sit on the correct side of the buttons.
		/// Buttons keep their order; only the spacers move.
		/// </summary>
		private void ApplyAlignment()
		{
			Children.Clear();

			if (alignment != GLButtonRowAlignment.Left)
			{
				if (leadingSpacer == null) leadingSpacer = new GLSpacer(Renderer);
				leadingSpacer.Size = new Vector2(0f, ButtonHeight);
				leadingSpacer.ExpandHorizontal();
				AddChild(leadingSpacer);
			}

			for (int i = 0; i < buttons.Count; i++)
			{
				buttons[i].Size = new Vector2(buttons[i].Size.X, ButtonHeight);
				AddChild(buttons[i]);
			}

			if (alignment == GLButtonRowAlignment.Center)
			{
				if (trailingSpacer == null) trailingSpacer = new GLSpacer(Renderer);
				trailingSpacer.Size = new Vector2(0f, ButtonHeight);
				trailingSpacer.ExpandHorizontal();
				AddChild(trailingSpacer);
			}
		}
	}
}
