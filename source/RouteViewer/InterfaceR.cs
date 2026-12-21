// ╔═════════════════════════════════════════════════════════════╗
// ║ Interface.cs for the Route Viewer                           ║
// ╠═════════════════════════════════════════════════════════════╣
// ║ This file cannot be used in the openBVE main program.       ║
// ║ The file from the openBVE main program cannot be used here. ║
// ╚═════════════════════════════════════════════════════════════╝

using System.Collections.Generic;
using OpenBveApi.Interface;

namespace RouteViewer {
	// --- Interface.cs ---
	internal static class Interface {
		
		/// <summary>The current options in use</summary>
		internal static Options CurrentOptions;

		internal static readonly List<LogMessage> LogMessages = new List<LogMessage>();
		internal static readonly object LogLock = new object();
		internal static void AddMessage(MessageType type, bool fileNotFound, string text) {
			lock (LogLock)
			{
				LogMessages.Add(new LogMessage(type, fileNotFound, text));
			}
		}

		internal static List<LogMessage> GetLogSnapshot()
		{
			lock (LogLock)
			{
				return new List<LogMessage>(LogMessages);
			}
		}

		/// <summary>Gets the number of messages currently in the log without copying the list.</summary>
		internal static int GetLogCount()
		{
			lock (LogLock)
			{
				return LogMessages.Count;
			}
		}

		/// <summary>Gets the message count, whether any message is an error, and the first message type,
		/// in one lock acquisition and without allocating a snapshot list. Used by the per-frame HUD.</summary>
		internal static void GetLogSummary(out int count, out bool hasError, out MessageType firstType)
		{
			lock (LogLock)
			{
				count = LogMessages.Count;
				hasError = false;
				firstType = MessageType.Information;
				for (int i = 0; i < count; i++)
				{
					MessageType type = LogMessages[i].Type;
					if (i == 0)
					{
						firstType = type;
					}
					if (type != MessageType.Information)
					{
						hasError = true;
					}
				}
			}
		}

		internal static void ClearLog()
		{
			lock (LogLock)
			{
				LogMessages.Clear();
			}
		}
	}
}
