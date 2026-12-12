using System;
using System.Collections.Generic;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenBveApi.Textures;
using OpenTK.Input;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A reusable GLUI window frame: themed panel, title bar, optional close button,
	/// drag-to-move and drag-to-resize. Derive from it and add content children.
	/// </summary>
	public class GLWindow : GLContainer
	{
		/// <summary>Header buttons available on a GL window.</summary>
		[Flags]
		public enum GLWindowHeaderButtons
		{
			None = 0,
			Minimize = 1,
			Maximize = 2,
			Close = 4,
			All = Minimize | Maximize | Close
		}

		[Flags]
		private enum ResizeEdge
		{
			None = 0,
			Left = 1,
			Right = 2,
			Top = 4,
			Bottom = 8
		}

		public const float TitleHeight = 26f;
		public const float Margin = 8f;
		protected const float GripSize = 16f;
		private const float ResizeZone = 6f;

		private readonly GLButton closeButton;
		private readonly GLButton maximizeButton;
		private readonly GLButton minimizeButton;
		private readonly GLHBoxContainer headerRow;
		private readonly GLMarginContainer contentContainer;
		private readonly GLContainer overlayRoot;
		private readonly GLDragState drag = new GLDragState();
		private GLWindowHeaderButtons headerButtons = GLWindowHeaderButtons.Close;
		private Vector2 normalLocation;
		private Vector2 normalSize;
		private bool maximized;
		private bool minimized;
		private float footerHeight;
		private ResizeEdge activeEdges = ResizeEdge.None;
		private ResizeEdge hoveredEdges = ResizeEdge.None;
		private double dragOffsetX;
		private double dragOffsetY;
		private double startLeft;
		private double startTop;
		private double startRight;
		private double startBottom;
		private bool positioned;

		/// <summary>Title bar buttons, exposed for subclasses that need them in focus navigation.</summary>
		protected GLButton CloseButton => closeButton;
		protected GLButton MaximizeButton => maximizeButton;
		protected GLButton MinimizeButton => minimizeButton;

		public string Title = string.Empty;
		/// <summary>Whether the window can be dragged by its title bar.</summary>
		public bool Movable = true;
		/// <summary>Whether the window can be resized by dragging its bottom-right corner.</summary>
		public bool Resizable = true;
		/// <summary>Which standard buttons the title bar shows.</summary>
		public GLWindowHeaderButtons HeaderButtons
		{
			get => headerButtons;
			set
			{
				headerButtons = value;
				RefreshHeaderButtons();
			}
		}
		/// <summary>Compatibility wrapper for the close-button flag.</summary>
		public bool ShowCloseButton
		{
			get => HasHeaderButton(GLWindowHeaderButtons.Close);
			set => SetHeaderButton(GLWindowHeaderButtons.Close, value);
		}
		/// <summary>Smallest allowed window size.</summary>
		public Vector2 MinimumSize = new Vector2(320f, 200f);
		/// <summary>Height reserved below the content area (e.g. a button row). The content container's bottom anchor follows it.</summary>
		public float FooterHeight
		{
			get => footerHeight;
			set
			{
				if (footerHeight == value) return;
				footerHeight = value;
				if (contentContainer != null)
				{
					contentContainer.SetAnchors(0f, 0f, 1f, 1f, Margin, TitleHeight, -Margin, -(value + Margin));
				}
				QueueSort();
			}
		}

		/// <summary>Container derived classes and hosts add their content to (anchored below the title bar, above the footer). It fills the content area; compose content with containers inside it like any Godot Control.</summary>
		public GLMarginContainer ContentContainer => contentContainer;

		/// <summary>
		/// Top-level overlay root covering the whole host screen (anchored so its rect is
		/// always (0,0,ScreenW,ScreenH) in layout coordinates, wherever the window sits).
		/// Derived classes parent fullscreen modal overlays here with a FullRect anchor
		/// preset instead of positioning them manually. Drawn last (topmost window child).
		/// </summary>
		protected GLContainer OverlayContainer => overlayRoot;
		/// <summary>Multiplier on the theme's shadow alpha; zero disables the window shadow.</summary>
		public float ShadowStrength = 1f;
		/// <summary>Raised when the window is closed via the close button or Escape.</summary>
		public EventHandler Closed;

		/// <summary>Whether the window or any child is currently dragging and needs pointer tracking.</summary>
		public bool IsDragging => drag.Active || IsPointerCaptured;

		public override void SyncPointer()
		{
			drag.SyncButton();
			if (!drag.Active) activeEdges = ResizeEdge.None;
			base.SyncPointer();
		}

		/// <summary>Whether the pointer was last seen inside the window. Used to route wheel events.</summary>
		public bool IsPointerInside => IsVisible && LastPointerX >= 0 && HitTest(LastPointerX, LastPointerY);

		public GLWindow(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = false;
			Size = new Vector2(560f, 360f);
			float buttonSize = System.Math.Max(24f, TitleHeight - 2f);
			Vector2 buttonExtent = new Vector2(buttonSize, buttonSize);
			minimizeButton = new GLButton(renderer) { Text = "-", Size = buttonExtent, CustomMaximumSize = new Vector2(buttonSize, buttonSize) };
			maximizeButton = new GLButton(renderer) { Text = "[]", Size = buttonExtent, CustomMaximumSize = new Vector2(buttonSize, buttonSize) };
			closeButton = new GLButton(renderer) { Text = "X", Size = buttonExtent, CustomMaximumSize = new Vector2(buttonSize, buttonSize) };
			minimizeButton.OnClick += (sender, e) => ToggleMinimize();
			maximizeButton.OnClick += (sender, e) => ToggleMaximize();
			closeButton.OnClick += (sender, e) => Close();
			headerRow = GLUI.Row(renderer, 2f);
			headerRow.Name = "HeaderRow";
			headerRow.AddChild(minimizeButton);
			headerRow.AddChild(maximizeButton);
			headerRow.AddChild(closeButton);
			AddChild(headerRow);
			contentContainer = new GLMarginContainer(renderer) { Name = "Content" };
			contentContainer.SetAnchors(0f, 0f, 1f, 1f, Margin, TitleHeight, -Margin, -(footerHeight + Margin));
			AddChild(contentContainer);
			overlayRoot = new GLAnchorRoot(renderer) { Name = "OverlayRoot" };
			AddChild(overlayRoot);
			RefreshHeaderButtons();
		}

		public virtual void Show()
		{
			if (!positioned)
			{
				GlobalPosition = new Vector2(
					(float)(Renderer.Screen.Width - Size.X) / 2f,
					(float)(Renderer.Screen.Height - Size.Y) / 2f);
				positioned = true;
			}
			ClampToScreen();
			IsVisible = true;
			PerformLayout();
		}

		public virtual void Hide()
		{
			IsVisible = false;
			drag.End();
			activeEdges = ResizeEdge.None;
			hoveredEdges = ResizeEdge.None;
			Renderer.SetCursor(OpenTK.MouseCursor.Default);
		}

		public void Toggle()
		{
			if (IsVisible) Hide();
			else Show();
		}

		protected void Close()
		{
			Hide();
			Closed?.Invoke(this, EventArgs.Empty);
		}

		private bool HasHeaderButton(GLWindowHeaderButtons button)
		{
			return (headerButtons & button) != 0;
		}

		private void SetHeaderButton(GLWindowHeaderButtons button, bool visible)
		{
			if (visible) headerButtons |= button;
			else headerButtons &= ~button;
			RefreshHeaderButtons();
		}

		private void RefreshHeaderButtons()
		{
			minimizeButton.IsVisible = HasHeaderButton(GLWindowHeaderButtons.Minimize);
			maximizeButton.IsVisible = HasHeaderButton(GLWindowHeaderButtons.Maximize);
			closeButton.IsVisible = HasHeaderButton(GLWindowHeaderButtons.Close);
			minimizeButton.Text = minimized ? "+" : "-";
			// Anchor the header row to the top-right corner; its width follows the visible buttons.
			float buttonSize = (float)closeButton.Size.X;
			if (buttonSize <= 0f) buttonSize = 24f;
			int visibleCount = (minimizeButton.IsVisible ? 1 : 0) + (maximizeButton.IsVisible ? 1 : 0) + (closeButton.IsVisible ? 1 : 0);
			float totalWidth = visibleCount * buttonSize + Math.Max(0, visibleCount - 1) * 2f;
			headerRow.SetAnchors(1f, 0f, 1f, 0f, -(4f + totalWidth), 2f, -4f, 2f + buttonSize);
		}

		private GLButton HeaderButtonAt(int x, int y)
		{
			if (HasHeaderButton(GLWindowHeaderButtons.Close) && closeButton.HitTest(x, y)) return closeButton;
			if (HasHeaderButton(GLWindowHeaderButtons.Maximize) && maximizeButton.HitTest(x, y)) return maximizeButton;
			if (HasHeaderButton(GLWindowHeaderButtons.Minimize) && minimizeButton.HitTest(x, y)) return minimizeButton;
			return null;
		}

		private void SaveNormalBounds()
		{
			if (maximized || minimized) return;
			normalLocation = GlobalLocation;
			normalSize = Size;
		}

		private void RestoreNormalBounds()
		{
			if (!maximized && !minimized) return;
			GlobalPosition = normalLocation;
			Size = normalSize;
			maximized = false;
			minimized = false;
			RefreshHeaderButtons();
			UpdateChildVisibility();
			ClampToScreen();
			PerformLayout();
		}

		private void ToggleMaximize()
		{
			RestoreNormalBounds();
			SaveNormalBounds();
			GlobalPosition = new Vector2(0f, 0f);
			Size = new Vector2(Renderer.Screen.Width, Renderer.Screen.Height);
			maximized = true;
			RefreshHeaderButtons();
			UpdateChildVisibility();
			PerformLayout();
		}

		private void ToggleMinimize()
		{
			RestoreNormalBounds();
			SaveNormalBounds();
			Size = new Vector2(Size.X, TitleHeight);
			minimized = true;
			RefreshHeaderButtons();
			UpdateChildVisibility();
			PerformLayout();
		}

		private void UpdateChildVisibility()
		{
			// Minimizing collapses the window to its title bar: hide content and overlays.
			contentContainer.IsVisible = !minimized;
			overlayRoot.IsVisible = !minimized;
		}

		protected void ClampToScreen()
		{
			double maxX = System.Math.Max(0.0, Renderer.Screen.Width - Size.X);
			double maxY = System.Math.Max(0.0, Renderer.Screen.Height - Size.Y);
			GlobalPosition = new Vector2(
				(float)OpenTK.MathHelper.Clamp(GlobalLocation.X, 0.0, maxX),
				(float)OpenTK.MathHelper.Clamp(GlobalLocation.Y, 0.0, maxY));
		}

		private bool IsOnTitleBar(int x, int y)
		{
			return x >= GlobalLocation.X && x <= GlobalLocation.X + Size.X &&
			       y >= GlobalLocation.Y && y <= GlobalLocation.Y + TitleHeight;
		}

		private ResizeEdge HitTestEdges(int x, int y)
		{
			if (!Resizable || !IsVisible || maximized || minimized) return ResizeEdge.None;
			double left = GlobalLocation.X;
			double top = GlobalLocation.Y;
			double right = GlobalLocation.X + Size.X;
			double bottom = GlobalLocation.Y + Size.Y;
			// Godot-style: only a narrow strip just inside each edge is a resize handle.
			// Anything outside the window (plus that strip) is never a resize handle.
			if (x < left - ResizeZone || x > right + ResizeZone ||
			    y < top - ResizeZone || y > bottom + ResizeZone) return ResizeEdge.None;
			bool withinX = x >= left && x <= right;
			bool withinY = y >= top && y <= bottom;
			ResizeEdge edges = ResizeEdge.None;
			if (withinY && x <= left + ResizeZone) edges |= ResizeEdge.Left;
			if (withinY && x >= right - ResizeZone) edges |= ResizeEdge.Right;
			if (withinX && y <= top + ResizeZone) edges |= ResizeEdge.Top;
			if (withinX && y >= bottom - ResizeZone) edges |= ResizeEdge.Bottom;
			return edges;
		}

		private void ApplyResize(int x, int y)
		{
			double left = startLeft;
			double top = startTop;
			double right = startRight;
			double bottom = startBottom;
			if ((activeEdges & ResizeEdge.Left) != 0) left = x;
			if ((activeEdges & ResizeEdge.Right) != 0) right = x;
			if ((activeEdges & ResizeEdge.Top) != 0) top = y;
			if ((activeEdges & ResizeEdge.Bottom) != 0) bottom = y;

			double minWidth = System.Math.Min(MinimumSize.X, Renderer.Screen.Width);
			double minHeight = System.Math.Min(MinimumSize.Y, Renderer.Screen.Height);
			left = OpenTK.MathHelper.Clamp(left, 0.0, Renderer.Screen.Width - minWidth);
			top = OpenTK.MathHelper.Clamp(top, 0.0, Renderer.Screen.Height - minHeight);
			right = OpenTK.MathHelper.Clamp(right, left + minWidth, Renderer.Screen.Width);
			bottom = OpenTK.MathHelper.Clamp(bottom, top + minHeight, Renderer.Screen.Height);

			GlobalPosition = new Vector2((float)left, (float)top);
			Size = new Vector2((float)(right - left), (float)(bottom - top));
			PerformLayout();
		}

		private void UpdateCursor(int x, int y)
		{
			OpenTK.MouseCursor cursor = OpenTK.MouseCursor.Default;
			hoveredEdges = HitTestEdges(x, y);
			if (HeaderButtonAt(x, y) != null)
			{
				// Header buttons sit inside the title bar; they must not inherit the move cursor.
				cursor = OpenTK.MouseCursor.Default;
				hoveredEdges = ResizeEdge.None;
			}
			else if (hoveredEdges != ResizeEdge.None)
			{
				bool horizontal = (hoveredEdges & (ResizeEdge.Left | ResizeEdge.Right)) != 0;
				bool vertical = (hoveredEdges & (ResizeEdge.Top | ResizeEdge.Bottom)) != 0;
				if (horizontal && vertical)
				{
					bool mirror = hoveredEdges == (ResizeEdge.Left | ResizeEdge.Top) ||
					              hoveredEdges == (ResizeEdge.Right | ResizeEdge.Bottom);
					cursor = AvailableCursors.GetDiagonalResizeCursor(mirror);
				}
				else if (horizontal)
				{
					cursor = AvailableCursors.GetResizeCursor();
				}
				else
				{
					cursor = AvailableCursors.GetVerticalResizeCursor();
				}
			}
			else if (Movable && IsOnTitleBar(x, y))
			{
				cursor = AvailableCursors.GetMoveCursor();
			}
			Renderer.SetCursor(cursor);
		}

		public override void PerformLayout()
		{
			if (IsLayoutSuspended) return;
			if (!IsVisible) return;
			RefreshHeaderButtons();
			UpdateChildVisibility();
			// The overlay root is a GLAnchorRoot: its own sort sizes it to the whole host
			// screen wherever the window sits. base.PerformLayout applies the anchors of
			// the header row/content container and sorts inside all three regions.
			base.PerformLayout();
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			PerformLayout();
			// Refresh from the last pointer position every frame so a resize cursor can never
			// be left behind by another input handler after the pointer has moved away.
			if (LastPointerX >= 0 && LastPointerY >= 0) UpdateCursor(LastPointerX, LastPointerY);
			float radius = GetThemeCornerRadius();
			Color128 panel = StyleColor(GLStyleKey.PanelBackground, () => GLTheme.PanelBackground);
			panel.A *= GLTheme.PanelOpacity;
			if (GLTheme.BackdropBlur > 0f && GLBackdropBlur.Available && GLBackdropBlur.TextureName != 0)
			{
				// Sample only the part of the full-screen blur texture that lies behind this
				// window. UVs are top-left origin to match the rectangle shader, and the
				// capture is flipped vertically in GLBackdropBlur.Capture.
				Vector2 screen = new Vector2(Renderer.Screen.Width, Renderer.Screen.Height);
				Vector2 offset = new Vector2(GlobalLocation.X / screen.X, GlobalLocation.Y / screen.Y);
				Vector2 scale = new Vector2(Size.X / screen.X, Size.Y / screen.Y);
				Renderer.Rectangle.DrawRaw(GLBackdropBlur.TextureName, GlobalLocation, Size, radius, Color128.White, offset, scale);
				Renderer.Rectangle.Draw(null, GlobalLocation, Size, GLTheme.FrostTint);
				panel.A *= 1f - GLTheme.BackdropBlur;
			}
			if (ShadowStrength > 0f)
			{
				Renderer.Rectangle.DrawShadow(GlobalLocation, Size, radius, StyleColor(GLStyleKey.Shadow, () => GLTheme.ShadowColor),
					GLTheme.ShadowOffsetX, GLTheme.ShadowOffsetY, GLTheme.ShadowBlur, GLTheme.ShadowAlpha * ShadowStrength);
			}
			Renderer.Rectangle.DrawStyled(null, GlobalLocation, Size, radius, panel, GLTheme.PanelGradient,
				new Vector2(0f, GLTheme.GradientStrength), StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder), GLTheme.PanelBorderWidth);
			Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, GlobalLocation.Y + TitleHeight - 1f), new Vector2(Size.X, 1f), StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder));
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Title,
				new Vector2(GlobalLocation.X + Margin, GlobalLocation.Y + 2f), TextAlignment.TopLeft, StyleColor(GLStyleKey.Accent, () => GLTheme.Accent));
			if (hoveredEdges != ResizeEdge.None)
			{
				Color128 accent = StyleColor(GLStyleKey.Accent, () => GLTheme.Accent);
				Color128 highlight = new Color128(accent.R, accent.G, accent.B, 0.55f);
				if ((hoveredEdges & ResizeEdge.Left) != 0) Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(3f, Size.Y), highlight);
				if ((hoveredEdges & ResizeEdge.Right) != 0) Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X + Size.X - 3f, GlobalLocation.Y), new Vector2(3f, Size.Y), highlight);
				if ((hoveredEdges & ResizeEdge.Top) != 0) Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(Size.X, 3f), highlight);
				if ((hoveredEdges & ResizeEdge.Bottom) != 0) Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, GlobalLocation.Y + Size.Y - 3f), new Vector2(Size.X, 3f), highlight);
			}
			if (!minimized) DrawContent();
			base.Draw();
			DrawFocusRing();
			if (Resizable)
			{
				float gx = (float)(GlobalLocation.X + Size.X - GripSize);
				float gy = (float)(GlobalLocation.Y + Size.Y - GripSize);
				Renderer.Rectangle.Draw(null, new Vector2(gx + 3f, gy + GripSize - 4f), new Vector2(GripSize - 6f, 1f), StyleColor(GLStyleKey.Accent, () => GLTheme.Accent));
				Renderer.Rectangle.Draw(null, new Vector2(gx + GripSize - 4f, gy + 3f), new Vector2(1f, GripSize - 6f), StyleColor(GLStyleKey.Accent, () => GLTheme.Accent));
			}
		}

		/// <summary>Draws derived content between the window frame and its child controls.</summary>
		protected virtual void DrawContent() { }

		/// <summary>
		/// Routes content-area input to child controls by default. Override for custom hit testing,
		/// then call the base implementation to keep normal child handling.
		/// </summary>
		protected virtual void OnContentMouseDown(int x, int y)
		{
			base.MouseDown(x, y);
		}
		protected virtual void OnContentMouseMove(int x, int y)
		{
			base.MouseMove(x, y);
		}
		protected virtual void OnContentMouseUp(int x, int y)
		{
			base.MouseUp(x, y);
		}
		protected virtual void OnContentMouseWheel(int delta)
		{
			base.MouseWheel(delta);
		}
		protected virtual void OnContentKeyDown(Key key)
		{
			GLControl focused = FocusedControl;
			if (focused != null && focused != this && focused.IsVisible) focused.KeyDown(key);
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			LastPointerX = x;
			LastPointerY = y;
			GLButton headerButton = HeaderButtonAt(x, y);
			if (headerButton != null)
			{
				headerButton.MouseDown(x, y);
				return;
			}
			ResizeEdge edges = HitTestEdges(x, y);
			if (edges != ResizeEdge.None)
			{
				drag.Begin(x, y, 0.0);
				activeEdges = edges;
				startLeft = GlobalLocation.X;
				startTop = GlobalLocation.Y;
				startRight = GlobalLocation.X + Size.X;
				startBottom = GlobalLocation.Y + Size.Y;
				UpdateCursor(x, y);
				return;
			}
			if (Movable && IsOnTitleBar(x, y))
			{
				drag.Begin(x, y, 0.0);
				dragOffsetX = x - GlobalLocation.X;
				dragOffsetY = y - GlobalLocation.Y;
				return;
			}
			if (minimized) return;
			OnContentMouseDown(x, y);
		}

		public override void MouseMove(int x, int y)
		{
			SyncPointer();
			if (!IsVisible || !Enabled) return;
			LastPointerX = x;
			LastPointerY = y;
			if (activeEdges != ResizeEdge.None)
			{
				ApplyResize(x, y);
				UpdateCursor(x, y);
				return;
			}
			if (drag.Active)
			{
				// A pure move changes no child sizes: GlobalLocation is summed dynamically
				// and the Location setter already marked the chain layout-dirty, so the
				// next Draw sorts once. A synchronous PerformLayout per mouse-move event
				// re-sorted the whole subtree at input rate and made dragging laggy.
				GlobalPosition = new Vector2((float)(x - dragOffsetX), (float)(y - dragOffsetY));
				ClampToScreen();
				return;
			}
			if (HasHeaderButton(GLWindowHeaderButtons.Close))
			{
				if (closeButton.HitTest(x, y) || closeButton.IsPressed) closeButton.MouseMove(x, y);
				else closeButton.ClearHover();
			}
			if (HasHeaderButton(GLWindowHeaderButtons.Maximize))
			{
				if (maximizeButton.HitTest(x, y) || maximizeButton.IsPressed) maximizeButton.MouseMove(x, y);
				else maximizeButton.ClearHover();
			}
			if (HasHeaderButton(GLWindowHeaderButtons.Minimize))
			{
				if (minimizeButton.HitTest(x, y) || minimizeButton.IsPressed) minimizeButton.MouseMove(x, y);
				else minimizeButton.ClearHover();
			}
			UpdateCursor(x, y);
			if (minimized) return;
			OnContentMouseMove(x, y);
		}

		public override void MouseUp(int x, int y)
		{
			if (!IsVisible) return;
			activeEdges = ResizeEdge.None;
			drag.End();
			if (HasHeaderButton(GLWindowHeaderButtons.Close) &&
			    (closeButton.HitTest(x, y) || closeButton.IsPressed)) closeButton.MouseUp(x, y);
			if (HasHeaderButton(GLWindowHeaderButtons.Maximize) &&
			    (maximizeButton.HitTest(x, y) || maximizeButton.IsPressed)) maximizeButton.MouseUp(x, y);
			if (HasHeaderButton(GLWindowHeaderButtons.Minimize) &&
			    (minimizeButton.HitTest(x, y) || minimizeButton.IsPressed)) minimizeButton.MouseUp(x, y);
			if (minimized) return;
			OnContentMouseUp(x, y);
		}

		public override void MouseWheel(int delta)
		{
			if (!IsVisible) return;
			OnContentMouseWheel(delta);
		}

		public override void KeyDown(Key key)
		{
			if (!IsVisible) return;
			if (key == Key.Escape)
			{
				Close();
				return;
			}
			OnContentKeyDown(key);
		}

		public override void ClearHover()
		{
			base.ClearHover();
			closeButton.ClearHover();
			maximizeButton.ClearHover();
			minimizeButton.ClearHover();
		}
	}
}
