using System;
using System.Collections.Generic;
using UnityEngine;

namespace Notifications
{
    /// <summary>A named event published when a notification only needs to tell other features something happened.</summary>
    public readonly struct NotificationSignal
    {
        public readonly string Name;
        public readonly string SenderId;
        public readonly string Content;

        public NotificationSignal(string name, string senderId = null, string content = null)
        {
            Name = name;
            SenderId = senderId;
            Content = content;
        }
    }

    /// <summary>
    /// Name-keyed signal bus. Features subscribe to the signals they care about instead of the notification code
    /// calling into them. Publish on the main thread. Each listener is isolated: one throwing doesn't skip the others.
    /// </summary>
    public static class NotificationSignals
    {
        private static readonly Dictionary<string, List<Action<NotificationSignal>>> Listeners = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Listeners.Clear();

        public static void Subscribe(string name, Action<NotificationSignal> listener)
        {
            if (string.IsNullOrEmpty(name) || listener == null)
                return;

            if (!Listeners.TryGetValue(name, out var list))
                Listeners[name] = list = new List<Action<NotificationSignal>>();

            if (!list.Contains(listener))
                list.Add(listener);
        }

        public static void Unsubscribe(string name, Action<NotificationSignal> listener)
        {
            if (string.IsNullOrEmpty(name) || listener == null)
                return;

            if (Listeners.TryGetValue(name, out var list))
                list.Remove(listener);
        }

        /// <summary>Returns the number of listeners invoked.</summary>
        public static int Publish(NotificationSignal signal)
        {
            if (string.IsNullOrEmpty(signal.Name) || !Listeners.TryGetValue(signal.Name, out var list) || list.Count == 0)
                return 0;

            var snapshot = list.ToArray();

            foreach (var listener in snapshot)
            {
                try
                {
                    listener(signal);
                }
                catch (Exception e)
                {
                    NotificationLog.LogError($"Signal '{signal.Name}' listener failed: {e}");
                }
            }

            return snapshot.Length;
        }
    }
}
