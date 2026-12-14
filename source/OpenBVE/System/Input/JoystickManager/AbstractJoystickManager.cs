using System;
using System.Collections.Generic;
using OpenBveApi.Interface;

namespace OpenBve.Input
{
	internal abstract class JoystickManager
	{
		/// <summary>Holds all joysticks currently attached to the computer.</summary>
		internal Dictionary<Guid, AbstractJoystick> AttachedJoysticks = new Dictionary<Guid, AbstractJoystick>();

		/// <returns>Call this function to refresh the list of available joysticks and their capabilities</returns>
		internal abstract void RefreshJoysticks();

		internal bool RailDriverInit;

		/// <summary>Gets the number of RailDriver controllers connected</summary>
		internal virtual int RailDriverCount => 0;

		internal ButtonState GetButton(Guid Device, int Button)
		{
			if (AttachedJoysticks.ContainsKey(Device))
			{
				return AttachedJoysticks[Device].GetButton(Button);
			}
			return ButtonState.Released;
		}

		internal double GetAxis(Guid Device, int Axis)
		{
			if (AttachedJoysticks.ContainsKey(Device))
			{
				return AttachedJoysticks[Device].GetAxis(Axis);
			}
			return 0.0;
		}

		internal JoystickHatState GetHat(Guid Device, int Hat)
		{
			if (AttachedJoysticks.ContainsKey(Device))
			{
				return AttachedJoysticks[Device].GetHat(Hat);
			}
			return new JoystickHatState();
		}

		/// <summary>Builds live snapshots of all attached joysticks for input-device plugins
		/// (see OpenBveApi.Interface.JoystickState). Silk state is live, so this simply
		/// reads each device through the AbstractJoystick surface.</summary>
		internal JoystickDeviceSnapshot[] BuildSnapshots()
		{
			List<AbstractJoystick> devices = new List<AbstractJoystick>(AttachedJoysticks.Values);
			devices.Sort((a, b) => a.Handle.CompareTo(b.Handle));
			JoystickDeviceSnapshot[] snapshots = new JoystickDeviceSnapshot[devices.Count];
			for (int i = 0; i < devices.Count; i++)
			{
				AbstractJoystick device = devices[i];
				try { device.Poll(); } catch { }
				int axisCount, buttonCount, hatCount;
				try { axisCount = device.AxisCount(); } catch { axisCount = 0; }
				try { buttonCount = device.ButtonCount(); } catch { buttonCount = 0; }
				try { hatCount = device.HatCount(); } catch { hatCount = 0; }
				float[] axes = new float[Math.Max(axisCount, 0)];
				for (int a = 0; a < axes.Length; a++)
				{
					try { axes[a] = (float)device.GetAxis(a); } catch { axes[a] = 0f; }
				}
				JoystickButtonState[] buttons = new JoystickButtonState[Math.Max(buttonCount, 0)];
				for (int b = 0; b < buttons.Length; b++)
				{
					try { buttons[b] = device.GetButton(b) == ButtonState.Pressed ? JoystickButtonState.Pressed : JoystickButtonState.Released; } catch { buttons[b] = JoystickButtonState.Released; }
				}
				JoystickHatDirection[] hats = new JoystickHatDirection[Math.Max(hatCount, 0)];
				for (int h = 0; h < hats.Length; h++)
				{
					JoystickHatDirection dir = JoystickHatDirection.Centered;
					try
					{
						JoystickHatState hat = device.GetHat(h);
						if (hat.IsUp) dir |= JoystickHatDirection.Up;
						if (hat.IsDown) dir |= JoystickHatDirection.Down;
						if (hat.IsLeft) dir |= JoystickHatDirection.Left;
						if (hat.IsRight) dir |= JoystickHatDirection.Right;
					}
					catch { }
					hats[h] = dir;
				}
				bool connected;
				try { connected = device.IsConnected(); } catch { connected = false; }
				string guid = null;
				try { guid = device.GetGuid().ToString(); } catch { }
				snapshots[i] = new JoystickDeviceSnapshot
				{
					Index = device.Handle,
					Name = device.Name,
					Guid = guid,
					IsConnected = connected,
					Axes = axes,
					Buttons = buttons,
					Hats = hats
				};
			}
			return snapshots;
		}

		internal Guid GetGuidByHandleIndex(int index)
		{
			foreach (AbstractJoystick joystick in AttachedJoysticks.Values)
			{
				if (joystick.Handle == index)
				{
					return joystick.GetGuid();
				}
			}
			return Guid.Empty;
		}
	}
}
