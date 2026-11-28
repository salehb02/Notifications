using System;
using UnityEngine;

namespace Notifications
{
    /// <summary>Logging hooks for the module. The game can route them to its own logger.</summary>
    public static class NotificationLog
    {
        public static Action<string> Warning = Debug.LogWarning;
        public static Action<string> Error = Debug.LogError;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Warning = Debug.LogWarning;
            Error = Debug.LogError;
        }

        internal static void LogWarning(string message) => Warning?.Invoke("[Notifications] " + message);
        internal static void LogError(string message) => Error?.Invoke("[Notifications] " + message);
    }
}
