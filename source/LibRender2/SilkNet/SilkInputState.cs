namespace LibRender2.SilkNet
{
	/// <summary>
	/// Transitional bridge for polled mouse-button state. GLUI's synced-pointer
	/// checks (<c>GLControl.SyncPointer</c> and the drag-release polls) were written
	/// against OpenTK's global <c>Mouse.GetState()</c>. Silk.NET input is per-window
	/// and event-driven, so a Silk host reports the left button here from its
	/// <c>IMouse</c> events and those checks use the reported state. OpenTK hosts
	/// never report, <see cref="TryGetLeftButton"/> returns false, and they keep
	/// polling OpenTK exactly as before. Dies with the GLUI input retype in Phase 3.
	/// </summary>
	public static class SilkInputState
	{
		private static bool? leftButtonPressed;
		private static Silk.NET.Input.IKeyboard keyboard;
		private static Silk.NET.Input.IMouse mouse;

		/// <summary>Reports the host window's Silk mouse (hosts call this from AttachInput).</summary>
		public static void SetMouse(Silk.NET.Input.IMouse value)
		{
			mouse = value;
		}

		/// <summary>True when a Silk host is reporting a mouse; <paramref name="value"/> is then authoritative.</summary>
		public static bool TryGetMouse(out Silk.NET.Input.IMouse value)
		{
			value = mouse;
			return mouse != null;
		}

		private static CursorImage currentCursor;

		/// <summary>Applies a cursor image to the reported Silk mouse's cursor. False when no Silk mouse is reporting.</summary>
		public static bool ApplyCursor(CursorImage cursor)
		{
			Silk.NET.Input.IMouse m;
			if (!TryGetMouse(out m) || m.Cursor == null)
			{
				return false;
			}
			if (cursor == null)
			{
				cursor = CursorImage.Default;
			}
			if (object.ReferenceEquals(currentCursor, cursor))
			{
				return true;
			}
			try
			{
				Silk.NET.Input.ICursor c = m.Cursor;
				if (cursor.IsStandard || cursor.Rgba == null)
				{
					c.Type = Silk.NET.Input.CursorType.Standard;
					c.StandardCursor = cursor.Standard;
				}
				else
				{
					c.Type = Silk.NET.Input.CursorType.Custom;
					c.HotspotX = cursor.HotspotX;
					c.HotspotY = cursor.HotspotY;
					c.Image = new Silk.NET.Core.RawImage(cursor.Width, cursor.Height, new System.Memory<byte>(cursor.Rgba));
				}
				currentCursor = cursor;
				return true;
			}
			catch
			{
				return false;
			}
		}

		/// <summary>Reports the host window's Silk keyboard (hosts call this from AttachInput).</summary>
		public static void SetKeyboard(Silk.NET.Input.IKeyboard value)
		{
			keyboard = value;
		}

		/// <summary>True when a Silk keyboard is reporting; <paramref name="pressed"/> is then authoritative.</summary>
		public static bool TryGetKeyboard(out Silk.NET.Input.IKeyboard value)
		{
			value = keyboard;
			return keyboard != null;
		}

		/// <summary>Shift pressed on the Silk keyboard, falling back to OpenTK polling when no Silk keyboard is reporting (legacy hosts).</summary>
		public static bool IsShiftPressed()
		{
			Silk.NET.Input.IKeyboard kb;
			if (TryGetKeyboard(out kb))
			{
				return kb.IsKeyPressed(Silk.NET.Input.Key.ShiftLeft) || kb.IsKeyPressed(Silk.NET.Input.Key.ShiftRight);
			}
			OpenTK.Input.KeyboardState state = OpenTK.Input.Keyboard.GetState();
			return state.IsKeyDown(OpenTK.Input.Key.LShift) || state.IsKeyDown(OpenTK.Input.Key.RShift);
		}

		/// <summary>Control pressed on the Silk keyboard, falling back to OpenTK polling (see IsShiftPressed).</summary>
		public static bool IsControlPressed()
		{
			Silk.NET.Input.IKeyboard kb;
			if (TryGetKeyboard(out kb))
			{
				return kb.IsKeyPressed(Silk.NET.Input.Key.ControlLeft) || kb.IsKeyPressed(Silk.NET.Input.Key.ControlRight);
			}
			OpenTK.Input.KeyboardState state = OpenTK.Input.Keyboard.GetState();
			return state.IsKeyDown(OpenTK.Input.Key.LControl) || state.IsKeyDown(OpenTK.Input.Key.RControl);
		}

		/// <summary>Reports the current left mouse button state (Silk hosts, from IMouse events).</summary>
		public static void SetLeftButton(bool pressed)
		{
			leftButtonPressed = pressed;
		}

		/// <summary>Left button pressed: Silk-reported state when available, else OpenTK polling (legacy hosts).</summary>
		public static bool IsLeftButtonPressed()
		{
			bool pressed;
			return TryGetLeftButton(out pressed)
				? pressed
				: OpenTK.Input.Mouse.GetState().IsButtonDown(OpenTK.Input.MouseButton.Left);
		}

		/// <summary>True when a Silk host is reporting button state; <paramref name="pressed"/> is then authoritative.</summary>
		public static bool TryGetLeftButton(out bool pressed)
		{
			pressed = leftButtonPressed.HasValue && leftButtonPressed.Value;
			return leftButtonPressed.HasValue;
		}
	}
}
