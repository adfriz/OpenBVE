//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2020-2024, Marc Riera, The OpenBVE Project
//
//Redistribution and use in source and binary forms, with or without
//modification, are permitted provided that the following conditions are met:
//
//1. Redistributions of source code must retain the above copyright notice, this
//   list of conditions and the following disclaimer.
//2. Redistributions in binary form must reproduce the above copyright notice,
//   this list of conditions and the following disclaimer in the documentation
//   and/or other materials provided with the distribution.
//
//THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
//ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
//WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
//DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
//ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
//(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
//LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
//ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
//(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
//SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

using System;
using System.Collections.Generic;
using OpenBveApi.Interface;

namespace DenshaDeGoInput
{
	/// <summary>
	/// Class representing an Unbalance controller
	/// </summary>
	internal class UnbalanceController : Controller
	{
		/// <summary>A cached list of supported connected controllers.</summary>
		private static readonly Dictionary<Guid, Controller> cachedControllers = new Dictionary<Guid, Controller>();

		/// <summary>The host joystick snapshot index for this controller.</summary>
		private int joystickIndex;

		/// <summary>Whether the controller has a hat switch.</summary>
		private readonly bool hasHat;

		/// <summary>The min/max byte for each brake notch, from Released to Emergency. Each notch consists of two bytes.</summary>
		private readonly byte[] brakeBytes;

		/// <summary>The min/max byte for each power notch, from Released to maximum. Each notch consists of two bytes.</summary>
		private readonly byte[] powerBytes;

		/// <summary>The index for each button. Follows order in InputTranslator.</summary>
		private readonly int[] buttonIndex;

		/// <summary>
		/// Initializes an Unbalance controller.
		/// </summary>
		internal UnbalanceController(ControllerButtons buttons, int[] buttonIndices, bool hat, byte[] brake, byte[] power)
		{
			ControllerName = string.Empty;
			IsConnected = false;
			BrakeNotches = brake.Length / 2 - 2;
			PowerNotches = power.Length / 2 - 1;
			brakeBytes = brake;
			powerBytes = power;
			Buttons = buttons;
			buttonIndex = buttonIndices;
			hasHat = hat;
		}

		/// <summary>
		/// Reads the input from the controller.
		/// </summary>
		internal override void ReadInput()
		{
			JoystickDeviceSnapshot joystick = JoystickState.GetByIndex(joystickIndex);
			if (joystick == null)
			{
				// Disconnected (snapshot absent): leave state untouched here;
				// InputTranslator.Update releases all buttons for inactive controllers.
				return;
			}
			double brakeAxis = Math.Round(joystick.GetAxis(0),4);
			double powerAxis = Math.Round(joystick.GetAxis(1),4);
			for (int i = 0; i < brakeBytes.Length; i+=2)
			{
				// Each notch uses two bytes, minimum value and maximum value
				if (brakeAxis >= GetAxisValue(brakeBytes[i]) && brakeAxis <= GetAxisValue(brakeBytes[i + 1]))
				{
					if (brakeBytes.Length == i + 2)
					{
						// Last notch should be Emergency
						InputTranslator.BrakeNotch = InputTranslator.BrakeNotches.Emergency;
					}
					else
					{
						// Regular brake notch
						InputTranslator.BrakeNotch = (InputTranslator.BrakeNotches)(i / 2);
					}
					break;
				}
			}
			for (int i = 0; i < powerBytes.Length; i+=2)
			{
				// Each notch uses two bytes, minimum value and maximum value
				if (powerAxis >= GetAxisValue(powerBytes[i]) && powerAxis <= GetAxisValue(powerBytes[i + 1]))
				{
					InputTranslator.PowerNotch = (InputTranslator.PowerNotches)(i / 2);
					break;
				}
			}

			InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.Select] = joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.Select]);
			InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.Start] = joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.Start]);
			InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.A] = joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.A]);
			InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.B] = joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.B]);
			InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.C] = joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.C]);
			InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.D] = joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.D]);
			InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.LDoor] = joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.LDoor]);
			InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.RDoor] = joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.RDoor]);

			if (hasHat)
			{
				// Read the first hat
				InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.Up] = joystick.IsHatUp(0) ? JoystickButtonState.Pressed : JoystickButtonState.Released;
				InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.Down] = joystick.IsHatDown(0) ? JoystickButtonState.Pressed : JoystickButtonState.Released;
				InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.Left] = joystick.IsHatLeft(0) ? JoystickButtonState.Pressed : JoystickButtonState.Released;
				InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.Right] = joystick.IsHatRight(0) ? JoystickButtonState.Pressed : JoystickButtonState.Released;
			}
			else
			{
				// Check for Select+A/B/C/D combo
				bool dPadUp = joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.Select]) == JoystickButtonState.Pressed && joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.D]) == JoystickButtonState.Pressed;
				bool dPadDown = joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.Select]) == JoystickButtonState.Pressed && joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.B]) == JoystickButtonState.Pressed;
				bool dPadLeft = joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.Select]) == JoystickButtonState.Pressed && joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.A]) == JoystickButtonState.Pressed;
				bool dPadRight = joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.Select]) == JoystickButtonState.Pressed && joystick.GetButton(buttonIndex[(int)InputTranslator.ControllerButton.C]) == JoystickButtonState.Pressed;
				bool dPadAny = dPadUp || dPadDown || dPadLeft || dPadRight;
				InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.Up] = dPadUp ? JoystickButtonState.Pressed : JoystickButtonState.Released;
				InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.Down] = dPadDown ? JoystickButtonState.Pressed : JoystickButtonState.Released;
				InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.Left] = dPadLeft ? JoystickButtonState.Pressed : JoystickButtonState.Released;
				InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.Right] = dPadRight ? JoystickButtonState.Pressed : JoystickButtonState.Released;
				// Disable original buttons if necessary
				InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.Select] ^= dPadAny ? JoystickButtonState.Pressed : JoystickButtonState.Released;
				InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.A] ^= dPadLeft ? JoystickButtonState.Pressed : JoystickButtonState.Released;
				InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.B] ^= dPadDown ? JoystickButtonState.Pressed : JoystickButtonState.Released;
				InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.C] ^= dPadRight ? JoystickButtonState.Pressed : JoystickButtonState.Released;
				InputTranslator.ControllerButtons[(int)InputTranslator.ControllerButton.D] ^= dPadUp ? JoystickButtonState.Pressed : JoystickButtonState.Released;
			}
		}

		/// <summary>
		/// Gets the list of connected controllers
		/// </summary>
		/// <returns>The list of controllers handled by this class.</returns>
		internal static Dictionary<Guid, Controller> GetControllers()
		{
			// Matching heuristic: host snapshots carry no vendor/product ID (previously
			// Taito 0x0AE4:0x0003 = PCTwoHandle, 0x0AE4:0x0008 = PCRyojouhen), so match by
			// the driver-reported name plus the original capability gates. An Unbalance
			// device is recognised by a Densha de GO!/Unbalance/Taito-flavoured name
			// ("densha", "unbalance", "taito", or a model token such as
			// "dgoc"/"dgc-255"/"44u"/"two handle" for the Two-Handle, or
			// "ryojouhen"/"drc"/"dyc" for the Ryojouhen). Within that set, the Ryojouhen
			// uses its name tokens or, failing those, its larger button count (>= 7,
			// vs >= 6 for the Two-Handle); an explicit two-handle name wins over the
			// button-count fallback. Devices with entirely generic names cannot be
			// told apart from other gamepads without a VID/PID and are left to
			// ClassicController's capability gate.
			HashSet<Guid> seenThisPass = new HashSet<Guid>();
			foreach (JoystickDeviceSnapshot device in JoystickState.GetAll())
			{
				Guid guid;
				if (!Guid.TryParse(device.Guid, out guid))
				{
					continue;
				}
				string name = device.Name ?? string.Empty;
				bool hasHat = device.HatCount > 0;
				bool isUnbalance = name.IndexOf("densha", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("unbalance", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("taito", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("dgoc", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("dgc-255", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("dgc255", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("44u", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("two handle", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("two-handle", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("ryojouhen", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("drc", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("dyc", StringComparison.InvariantCultureIgnoreCase) >= 0;
				bool isRyojouhenName = name.IndexOf("ryojouhen", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("drc", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("dyc", StringComparison.InvariantCultureIgnoreCase) >= 0;
				bool isTwoHandleName = name.IndexOf("two handle", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("two-handle", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("dgoc", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("dgc-255", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("dgc255", StringComparison.InvariantCultureIgnoreCase) >= 0
					|| name.IndexOf("44u", StringComparison.InvariantCultureIgnoreCase) >= 0;

				if (!cachedControllers.ContainsKey(guid))
				{
					if (!isUnbalance)
					{
						continue;
					}
					// DRC-184/DYC-288 (Ryojouhen for PC)
					if ((isRyojouhenName || (!isTwoHandleName && device.ButtonCount >= 7)) && device.ButtonCount >= 7 && device.AxisCount >= 2)
					{
						ControllerButtons buttons = ControllerButtons.Select | ControllerButtons.Start | ControllerButtons.A | ControllerButtons.B | ControllerButtons.C | ControllerButtons.D | ControllerButtons.LDoor | ControllerButtons.RDoor | ControllerButtons.DPad;
						int[] buttonIndices = { 5, 6, 2, 1, 0, -1, 4, 3 };
						byte[] brakeBytes = { 0x23, 0x2C, 0x2D, 0x3E, 0x3F, 0x4E, 0x4F, 0x63, 0x64, 0x8A, 0x8B, 0xB0, 0xB1, 0xD4, 0xD5, 0xDF };
						byte[] powerBytes = { 0x0, 0x2, 0x3B, 0x3D, 0x77, 0x79, 0xB3, 0xB5, 0xEF, 0xF1 };
						UnbalanceController newcontroller = new UnbalanceController(buttons, buttonIndices, hasHat, brakeBytes, powerBytes)
						{
							Guid = guid,
							joystickIndex = device.Index,
							ControllerName = name,
							IsConnected = device.IsConnected
						};
						cachedControllers.Add(guid, newcontroller);
					}
					// DGC-255/DGOC-44U/P&P (PC Two-Handle)
					else if (device.ButtonCount >= 6 && device.AxisCount >= 2)
					{
						ControllerButtons buttons = ControllerButtons.Select | ControllerButtons.Start | ControllerButtons.A | ControllerButtons.B | ControllerButtons.C | ControllerButtons.D | ControllerButtons.DPad;
						int[] buttonIndices = { 4, 5, 1, 0, 2, 3, -1, -1 };
						byte[] brakeBytes = { 0x78, 0x7A, 0x89, 0x8B, 0x93, 0x95, 0x99, 0x9B, 0xA1, 0xA3, 0xA7, 0xA9, 0xAE, 0xB0, 0xB1, 0xB3, 0xB4, 0xB6, 0xB8, 0xBA };
						byte[] powerBytes = { 0x80, 0x82, 0x6C, 0x6E, 0x53, 0x55, 0x3E, 0x40, 0x20, 0x22, 0x0, 0x2 };
						UnbalanceController newcontroller = new UnbalanceController(buttons, buttonIndices, hasHat, brakeBytes, powerBytes)
						{
							Guid = guid,
							joystickIndex = device.Index,
							ControllerName = name,
							IsConnected = device.IsConnected
						};
						cachedControllers.Add(guid, newcontroller);
					}
				}
				else
				{
					// Cached controller, update it
					((UnbalanceController)cachedControllers[guid]).joystickIndex = device.Index;
					cachedControllers[guid].IsConnected = device.IsConnected && device.ButtonCount > 0;
				}
				if (cachedControllers.ContainsKey(guid))
				{
					seenThisPass.Add(guid);
				}
			}
			// Cached controllers absent from this pass have been disconnected
			// (the snapshot list no longer contains them).
			foreach (KeyValuePair<Guid, Controller> cached in cachedControllers)
			{
				if (!seenThisPass.Contains(cached.Key))
				{
					cached.Value.IsConnected = false;
				}
			}

			return cachedControllers;
		}

		/// <summary>Gets the equivalent axis value for a notch byte.</summary>
		/// <param name="notch">A notch byte.</param>
		/// <returns>The axis value for a notch byte.</returns>
		private static double GetAxisValue(byte notch)
		{
			double value = Math.Round(notch * (2.0 / 255) - 1, 4);
			return value;
		}
	}
}
