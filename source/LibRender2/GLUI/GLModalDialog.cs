using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>How a modal card's height is determined from the available size.</summary>
	public enum GLModalHeightMode
	{
		/// <summary>Card height is a target size derived from the window (clamped), content scrolls/expands inside.</summary>
		FixedTarget,
		/// <summary>Card height follows the content minimum size, clamped by the window.</summary>
		ContentDriven
	}

	/// <summary>
	/// Reusable modal-dialog prefab (library node): a dimmed full-window backdrop with a
	/// centred PanelContainer card clamped to the window, containing a Margin -> VBox
	/// column derived classes compose their content into (<see cref="Column"/>).
	/// Dialogs differ only by the virtual sizing values below and their content;
	/// override <see cref="ApplyCardSize"/> or <see cref="ClosePanel"/> for manual control.
	/// </summary>
	public class GLModalDialog : GLCenterContainer
	{
		/// <summary>The centred card panel.</summary>
		protected GLPanelContainer Card { get; }
		/// <summary>The content column inside the card margins. Derived classes add their controls here.</summary>
		protected GLVBoxContainer Column { get; }

		// --- Sizing configuration (override per dialog) ---

		/// <summary>Largest card width considered (before the inset clamp).</summary>
		protected virtual float ModalMaxWidth => 680f;
		/// <summary>Largest card height considered in FixedTarget mode.</summary>
		protected virtual float ModalMaxHeight => 560f;
		/// <summary>Smallest card width regardless of window size.</summary>
		protected virtual float ModalMinWidth => 280f;
		/// <summary>Smallest card height regardless of window size.</summary>
		protected virtual float ModalMinHeight => 220f;
		/// <summary>Floor for the window-minus-16 clamp on width.</summary>
		protected virtual float ModalFloorWidth => 220f;
		/// <summary>Floor for the window-minus-16 clamp on height.</summary>
		protected virtual float ModalFloorHeight => 180f;
		/// <summary>Window inset subtracted before clamping (Size - inset, capped by the maxima).</summary>
		protected virtual float ModalInset => 80f;
		/// <summary>Card height mode (fixed target vs content-driven).</summary>
		protected virtual GLModalHeightMode ModalHeightMode => GLModalHeightMode.FixedTarget;
		/// <summary>Explicit card height in FixedTarget mode (negative = derive from the window formula). Override for state-dependent heights.</summary>
		protected virtual float ModalCardHeight => -1f;
		/// <summary>Left/right content margin inside the card.</summary>
		protected virtual float ModalMargin => 16f;
		/// <summary>Top content margin inside the card.</summary>
		protected virtual float ModalMarginTop => 12f;
		/// <summary>Bottom content margin inside the card.</summary>
		protected virtual float ModalMarginBottom => 16f;
		/// <summary>Spacing between column children.</summary>
		protected virtual float ModalColumnSpacing => 8f;
		/// <summary>Dim backdrop colour drawn behind the card.</summary>
		protected virtual Color128 DimColor => new Color128(0f, 0f, 0f, 0.65f);

		/// <summary>Raised once when the dialog closes via ClosePanel (derived dialogs with their own result flow may ignore it).</summary>
		public EventHandler Closed;

		private bool closedRaised;

		protected GLModalDialog(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;
			Card = new GLPanelContainer(renderer) { Padding = 0f, Name = "Card" };
			AddChild(Card);
			GLMarginContainer margin = new GLMarginContainer(renderer)
			{
				MarginLeft = ModalMargin,
				MarginTop = ModalMarginTop,
				MarginRight = ModalMargin,
				MarginBottom = ModalMarginBottom,
				Name = "Margin"
			};
			Card.AddChild(margin);
			Column = GLUI.Column(renderer, ModalColumnSpacing);
			Column.Name = "Column";
			margin.AddChild(Column);
		}

		/// <summary>Shows the dialog (resets the one-shot Closed raise).</summary>
		protected void OpenModal()
		{
			closedRaised = false;
			IsVisible = true;
			QueueSort();
			PerformLayout();
		}

		/// <summary>Hides the dialog without raising Closed.</summary>
		public virtual void Hide()
		{
			IsVisible = false;
		}

		/// <summary>Closes the dialog and raises Closed once. Override for pre-close work (call base at the end).</summary>
		protected virtual void ClosePanel()
		{
			IsVisible = false;
			if (!closedRaised)
			{
				closedRaised = true;
				Closed?.Invoke(this, EventArgs.Empty);
			}
		}

		/// <summary>Clamps the card's custom minimum/maximum size to the window; CenterContainer centres it. Override for fully manual card sizing.</summary>
		protected virtual void ApplyCardSize()
		{
			double width = System.Math.Min(Size.X - ModalInset, ModalMaxWidth);
			if (width < ModalMinWidth) width = ModalMinWidth;
			if (Size.X > 40.0 && width > Size.X - 16.0) width = System.Math.Max(ModalFloorWidth, Size.X - 16.0);

			float cardHeight = ModalCardHeight;
			if (cardHeight > 0f)
			{
				double maxH = Size.Y > cardHeight + 32.0 ? Size.Y - 32.0 : -1.0;
				Card.CustomMinimumSize = new Vector2((float)width, cardHeight);
				Card.CustomMaximumSize = new Vector2((float)width, (float)maxH);
				return;
			}
			if (ModalHeightMode == GLModalHeightMode.ContentDriven)
			{
				double maxH = Size.Y > 180.0 ? Size.Y - 32.0 : -1.0;
				Card.CustomMinimumSize = new Vector2((float)width, ModalMinHeight);
				Card.CustomMaximumSize = new Vector2((float)width, (float)maxH);
				return;
			}
			double height = System.Math.Min(Size.Y - ModalInset, ModalMaxHeight);
			if (height < ModalMinHeight) height = ModalMinHeight;
			if (Size.Y > 40.0 && height > Size.Y - 16.0) height = System.Math.Max(ModalFloorHeight, Size.Y - 16.0);
			Card.CustomMinimumSize = new Vector2((float)width, (float)height);
			Card.CustomMaximumSize = new Vector2(
				(float)System.Math.Max(ModalFloorWidth, Size.X - 16.0),
				(float)System.Math.Max(ModalFloorHeight, Size.Y - 16.0));
		}

		public override void PerformLayout()
		{
			if (IsLayoutSuspended) return;
			if (!IsVisible) return;
			ApplyCardSize();
			base.PerformLayout();
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			PerformLayout();
			Renderer.Rectangle.Draw(null, GlobalLocation, Size, DimColor);
			base.Draw();
		}

		/// <summary>Adds an accent-styled title label (the standard modal heading) and returns it.</summary>
		protected GLLabel AddTitle(string text)
		{
			GLLabel title = GLUI.Heading(Renderer, text);
			title.SizeFlagsHorizontal = GLSizeFlags.Fill;
			Column.AddChild(title);
			return title;
		}

		/// <summary>Adds a right-aligned button row (expanding spacer first) with the given buttons.</summary>
		protected GLHBoxContainer AddRightButtonRow(float spacing, params GLButton[] buttons)
		{
			GLHBoxContainer row = GLUI.RightButtonRow(Renderer, spacing, buttons);
			Column.AddChild(row);
			return row;
		}

		/// <summary>Adds a centred button row with the given buttons.</summary>
		protected GLHBoxContainer AddCenteredButtonRow(float spacing, params GLButton[] buttons)
		{
			GLHBoxContainer row = GLUI.CenteredButtonRow(Renderer, spacing, buttons);
			Column.AddChild(row);
			return row;
		}
	}
}
