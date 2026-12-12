using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Godot MenuButton: a button that opens a popup menu below itself. Composition:
	/// a GLButton child (fills this control) plus a GLContextMenu popup drawn last and
	/// routed input first while open (the same top-level popup pattern as GLDropdown).
	/// </summary>
	public class GLMenuButton : GLContainer
	{
		/// <summary>The face button.</summary>
		public readonly GLButton Button;
		/// <summary>The popup menu (also reachable as the Popup property).</summary>
		public readonly GLContextMenu PopupMenu;

		/// <summary>Emitted with the item index when a popup item is chosen (Godot PopupMenu.id_pressed).</summary>
		public readonly GLSignal<int> IdPressed = new GLSignal<int>();
		/// <summary>Emitted when any popup item is chosen.</summary>
		public EventHandler ItemClicked;
		/// <summary>Emitted when the popup opens.</summary>
		public EventHandler PopupOpened;
		/// <summary>Emitted when the popup closes.</summary>
		public EventHandler PopupClosed;

		private bool swallowNextMouseUp;

		/// <summary>Face button text.</summary>
		public string Text
		{
			get => Button.Text;
			set => Button.Text = value;
		}

		/// <summary>Whether the popup menu is currently open.</summary>
		public bool IsPopupOpen => PopupMenu.IsVisible;

		public GLMenuButton(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Button = new GLButton(renderer);
			Button.FocusMode = GLFocusMode.All;
			Button.OnClick += OnButtonClicked;
			AddChild(Button);
			PopupMenu = new GLContextMenu(renderer);
		}

		private void OnButtonClicked(object sender, EventArgs e)
		{
			if (IsPopupOpen) HidePopup();
			else ShowPopup();
		}

		private int itemCount;

		/// <summary>Number of popup items added so far.</summary>
		public int ItemCount => itemCount;

		/// <summary>Adds a popup item; returns its index. The optional handler runs after IdPressed/ItemClicked.</summary>
		public int AddItem(string text, EventHandler onChosen = null)
		{
			int index = itemCount++;
			PopupMenu.Add(text, (sender, args) =>
			{
				HidePopup();
				IdPressed.Emit(this, index);
				ItemClicked?.Invoke(this, EventArgs.Empty);
				onChosen?.Invoke(this, EventArgs.Empty);
			});
			return index;
		}

		/// <summary>Opens the popup anchored to the face button's bottom-left corner.</summary>
		public void ShowPopup()
		{
			PopupMenu.Show((int)Button.GlobalLocation.X, (int)(Button.GlobalLocation.Y + Button.Size.Y));
			PopupOpened?.Invoke(this, EventArgs.Empty);
		}

		/// <summary>Closes the popup.</summary>
		public void HidePopup()
		{
			if (!IsPopupOpen) return;
			PopupMenu.Hide();
			PopupClosed?.Invoke(this, EventArgs.Empty);
		}

		public override Vector2 GetMinimumSize() => Button.GetCombinedMinimumSize();

		public override void PerformLayout()
		{
			if (IsLayoutSuspended) return;
			BindChildren();
			Button.LocalLocation = new Vector2(0.0, 0.0);
			Button.Size = Size;
			Button.PerformLayout();
			ClearLayoutDirty();
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			base.Draw();
			if (PopupMenu.IsVisible) PopupMenu.Draw();
		}

		public override void MouseMove(int x, int y)
		{
			if (PopupMenu.IsVisible)
			{
				PopupMenu.MouseMove(x, y);
				return;
			}
			base.MouseMove(x, y);
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			if (PopupMenu.IsVisible)
			{
				if (PopupMenu.HitTest(x, y))
				{
					PopupMenu.MouseDown(x, y);
				}
				else
				{
					HidePopup();
					// The release of this outside press must not re-open via the face button.
					swallowNextMouseUp = true;
				}
				return;
			}
			base.MouseDown(x, y);
		}

		public override void MouseUp(int x, int y)
		{
			if (swallowNextMouseUp)
			{
				swallowNextMouseUp = false;
				return;
			}
			base.MouseUp(x, y);
		}
	}
}
