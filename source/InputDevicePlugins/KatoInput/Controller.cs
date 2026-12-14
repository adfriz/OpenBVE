//Copyright (c) 2026, Marc Riera, The OpenBVE Project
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

namespace KatoInput
{
	/// <summary>Class representing a generic controller.</summary>
	public class Controller
	{
		/// <summary>Class representing controller capabilities.</summary>
		protected internal class ControllerCapabilities
		{
			/// <summary>The amount of brake notches (excluding N and EMG).</summary>
			internal readonly int BrakeNotches;

			/// <summary>The amount of power notches (excluding N).</summary>
			internal readonly int PowerNotches;

			/// <summary>Whether the controller has a reverser.</summary>
			internal readonly bool HasReverser;

			/// <summary>Creates a set of controller capabilities.</summary>
			/// <param name="brakeNotches">The amount of brake notches (excluding N and EMG).</param>
			/// <param name="powerNotches">The amount of power notches (excluding N).</param>
			/// <param name="hasReverser">Whether the controller has a reverser.</param>
			internal ControllerCapabilities(int brakeNotches, int powerNotches, bool hasReverser)
			{
				BrakeNotches = brakeNotches;
				PowerNotches = powerNotches;
				HasReverser = hasReverser;
			}
		}


		/// <summary>The GUID of the controller.</summary>
		protected internal Guid Guid
		{
			get; protected set;
		}

		/// <summary>The name of the controller</summary>
		protected internal string Name
		{
			get; protected set;
		}

		/// <summary>The capabilities of the controller.</summary>
		protected internal ControllerCapabilities Capabilities
		{
			get; protected set;
		}

		/// <summary>The current state of the controller.</summary>
		internal ControllerState State = new ControllerState();

		/// <summary>The previous state of the controller.</summary>
		internal ControllerState PreviousState = new ControllerState();


		/// <summary>Updates the state of the controller.</summary>
		internal virtual void Update()
		{
		}

		/// <summary>Updates the previous state of the controller.</summary>
		protected void UpdatePreviousState()
		{
			PreviousState.IsConnected = State.IsConnected;
			PreviousState.BrakeNotch = State.BrakeNotch;
			PreviousState.PowerNotch = State.PowerNotch;
			PreviousState.ReverserPosition = State.ReverserPosition;
		}
	}
}
