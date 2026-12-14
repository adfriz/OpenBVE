using System;
using OpenBveApi.Interface;

namespace SanYingInput {
	/// <summary>Provides functions for dealing with joysticks.</summary>
	internal partial class JoystickManager
	{

		/// <summary>Represents a joystick.</summary>
		internal abstract class Joystick
		{
			// --- members ---
			/// <summary>The textual representation of the joystick.</summary>
			internal string Name;
			/// <summary>The host snapshot index of the joystick.</summary>
			internal int Handle;

			internal Guid Guid;

			internal byte[] currentState = new byte[15];

			internal abstract JoystickButtonState GetButton(int button);

			internal abstract double GetAxis(int axis);

			internal abstract JoystickHatDirection GetHat(int Hat);

			internal abstract int AxisCount();

			internal abstract int ButtonCount();

			internal abstract int HatCount();

			internal abstract bool IsConnected();

			internal abstract void Poll();
		}

		internal JoystickManager()
		{
		}

		/// <summary>Holds all joysticks currently attached to the computer.</summary>
		internal static Joystick[] AttachedJoysticks = { };

		// --- functions ---

		/// <returns>Call this function to refresh the list of available joysticks and their capabilities</returns>
		internal void RefreshJoysticks()
		{
			// Load the list of joysticks from the host's joystick snapshots.
			// There is no vendor/product filtering: every connected device is
			// offered for user selection in the configuration form.
			JoystickDeviceSnapshot[] devices = JoystickState.GetAll();
			for (int i = 0; i < devices.Length; i++)
			{
				JoystickDeviceSnapshot device = devices[i];
				if (device == null || !device.IsConnected)
				{
					continue;
				}
				// A joystick with 56 buttons and zero axes is likely the RailDriver, which was bugged in the legacy input library
				if (device.AxisCount == 0 && device.ButtonCount == 56 && device.HatCount == 0)
				{
					continue;
				}
				Guid guid;
				if (!Guid.TryParse(device.Guid, out guid))
				{
					guid = Guid.Empty;
				}
				StandardJoystick newJoystick = new StandardJoystick
				{
					Name = !string.IsNullOrEmpty(device.Name) ? device.Name : "Joystick" + device.Index,
					Handle = device.Index,
					Guid = guid
				};

				bool alreadyFound = false;
				for (int j = 0; j < AttachedJoysticks.Length; j++)
				{
					if (AttachedJoysticks[j] is StandardJoystick && AttachedJoysticks[j].Handle == newJoystick.Handle)
					{
						alreadyFound = true;
					}
				}
				if (!alreadyFound)
				{
					int l = AttachedJoysticks.Length;
					Array.Resize(ref AttachedJoysticks, AttachedJoysticks.Length + 1);
					AttachedJoysticks[l] = newJoystick;
					// Populate the cached snapshot/capability counts straight away,
					// so reads before the first Poll() have valid counts.
					newJoystick.Poll();
				}
			}
		}

		internal static JoystickButtonState GetButton(int Device, int Button)
		{
			if (Device >= 0 && Device < AttachedJoysticks.Length)
			{
				return AttachedJoysticks[Device].GetButton(Button);
			}
			return JoystickButtonState.Released;
		}

		internal static double GetAxis(int Device, int Axis)
		{
			if (Device >= 0 && Device < AttachedJoysticks.Length)
			{
				return AttachedJoysticks[Device].GetAxis(Axis);
			}
			return 0.0;
		}

		internal static JoystickHatDirection GetHat(int Device, int Hat)
		{
			if (Device >= 0 && Device < AttachedJoysticks.Length)
			{
				return AttachedJoysticks[Device].GetHat(Hat);
			}
			return JoystickHatDirection.Centered;
		}
	}
}
