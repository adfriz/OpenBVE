using OpenBveApi.Interface;

namespace SanYingInput
{
	internal partial class JoystickManager
	{
		/// <summary>Represents a standard joystick, backed by a host joystick snapshot</summary>
		internal class StandardJoystick : Joystick
		{
			private JoystickDeviceSnapshot state;
			private int axisCount;
			private int buttonCount;
			private int hatCount;

			internal override JoystickButtonState GetButton(int button)
			{
				return state != null ? state.GetButton(button) : JoystickButtonState.Released;
			}

			internal override double GetAxis(int axis)
			{
				return state != null ? state.GetAxis(axis) : 0.0;
			}

			internal override JoystickHatDirection GetHat(int Hat)
			{
				return state != null ? state.GetHat(Hat) : JoystickHatDirection.Centered;
			}

			internal override int AxisCount()
			{
				return axisCount;
			}

			internal override int ButtonCount()
			{
				return buttonCount;
			}

			internal override int HatCount()
			{
				return hatCount;
			}

			internal override bool IsConnected()
			{
				return state != null && state.IsConnected;
			}

			internal override void Poll()
			{
				// Handle is the host snapshot index; refreshed from the host-owned snapshot registry.
				state = JoystickState.GetByIndex(Handle);
				axisCount = state != null ? state.AxisCount : 0;
				buttonCount = state != null ? state.ButtonCount : 0;
				hatCount = state != null ? state.HatCount : 0;
			}
		}
	}
}
