using System;

namespace OpenBveApi.Interface
{
	/// <summary>State of a joystick button in a <see cref="JoystickDeviceSnapshot"/>.
	/// Numeric values match the legacy OpenTK values for compatibility.</summary>
	public enum JoystickButtonState
	{
		Released = 0,
		Pressed = 1
	}

	/// <summary>Direction flags for a joystick hat switch in a <see cref="JoystickDeviceSnapshot"/>.
	/// Values match the legacy OpenTK HatPosition flags.</summary>
	[Flags]
	public enum JoystickHatDirection
	{
		Centered = 0,
		Up = 1,
		Right = 2,
		Down = 4,
		Left = 8
	}

	/// <summary>
	/// An immutable point-in-time copy of one joystick's state, supplied by the
	/// host (which owns the real input devices). Input-device plugins read
	/// these instead of polling a concrete input library themselves.
	/// </summary>
	public sealed class JoystickDeviceSnapshot
	{
		/// <summary>Host-side device index (stable for the device's lifetime in the session).</summary>
		public int Index;
		/// <summary>Driver-reported device name.</summary>
		public string Name;
		/// <summary>Host-assigned device GUID (string form).</summary>
		public string Guid;
		/// <summary>Whether the device is currently connected.</summary>
		public bool IsConnected;
		/// <summary>Axis values in [-1, 1] (0 when unavailable).</summary>
		public float[] Axes;
		/// <summary>Button states.</summary>
		public JoystickButtonState[] Buttons;
		/// <summary>Hat directions (flag combinations).</summary>
		public JoystickHatDirection[] Hats;

		/// <summary>Number of axes reported by the device.</summary>
		public int AxisCount => Axes != null ? Axes.Length : 0;
		/// <summary>Number of buttons reported by the device.</summary>
		public int ButtonCount => Buttons != null ? Buttons.Length : 0;
		/// <summary>Number of hat switches reported by the device.</summary>
		public int HatCount => Hats != null ? Hats.Length : 0;

		/// <summary>Axis value, or 0 when out of range / unavailable.</summary>
		public float GetAxis(int axis)
		{
			return Axes != null && axis >= 0 && axis < Axes.Length ? Axes[axis] : 0f;
		}

		/// <summary>Button state, or Released when out of range / unavailable.</summary>
		public JoystickButtonState GetButton(int button)
		{
			return Buttons != null && button >= 0 && button < Buttons.Length ? Buttons[button] : JoystickButtonState.Released;
		}

		/// <summary>Hat direction, or Centered when out of range / unavailable.</summary>
		public JoystickHatDirection GetHat(int hat)
		{
			return Hats != null && hat >= 0 && hat < Hats.Length ? Hats[hat] : JoystickHatDirection.Centered;
		}

		/// <summary>True when the hat is pushed up (alone or diagonally).</summary>
		public bool IsHatUp(int hat)
		{
			return (GetHat(hat) & JoystickHatDirection.Up) != 0;
		}

		/// <summary>True when the hat is pushed down (alone or diagonally).</summary>
		public bool IsHatDown(int hat)
		{
			return (GetHat(hat) & JoystickHatDirection.Down) != 0;
		}

		/// <summary>True when the hat is pushed left (alone or diagonally).</summary>
		public bool IsHatLeft(int hat)
		{
			return (GetHat(hat) & JoystickHatDirection.Left) != 0;
		}

		/// <summary>True when the hat is pushed right (alone or diagonally).</summary>
		public bool IsHatRight(int hat)
		{
			return (GetHat(hat) & JoystickHatDirection.Right) != 0;
		}

		public override string ToString()
		{
			return "Index: " + Index + ", Name: " + Name + ", Guid: " + Guid + ", Connected: " + IsConnected
				+ ", Axes: " + AxisCount + ", Buttons: " + ButtonCount + ", Hats: " + HatCount;
		}
	}

	/// <summary>
	/// Registry for the host-supplied joystick snapshots. The host application
	/// registers a provider at startup (it owns the real devices); input-device
	/// plugins call <see cref="GetAll"/> from their per-frame update. When no
	/// provider is registered (e.g. in a tool host), an empty array is returned.
	/// </summary>
	public static class JoystickState
	{
		private static Func<JoystickDeviceSnapshot[]> provider;

		/// <summary>Registers the host's snapshot provider. Called once at host startup.</summary>
		public static void SetProvider(Func<JoystickDeviceSnapshot[]> value)
		{
			provider = value;
		}

		/// <summary>All currently attached joysticks, ordered by <see cref="JoystickDeviceSnapshot.Index"/>.</summary>
		public static JoystickDeviceSnapshot[] GetAll()
		{
			try
			{
				JoystickDeviceSnapshot[] result = provider != null ? provider() : null;
				return result ?? new JoystickDeviceSnapshot[0];
			}
			catch
			{
				return new JoystickDeviceSnapshot[0];
			}
		}

		/// <summary>The snapshot with the given host index, or null when absent.</summary>
		public static JoystickDeviceSnapshot GetByIndex(int index)
		{
			JoystickDeviceSnapshot[] all = GetAll();
			for (int i = 0; i < all.Length; i++)
			{
				if (all[i].Index == index)
				{
					return all[i];
				}
			}
			return null;
		}
	}
}
