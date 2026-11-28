using System;
using System.Collections.Generic;
using UnityEngine;

namespace Notifications
{
    /// <summary>Source of the current time. The game can plug in a server-synced clock.</summary>
    public interface IClock
    {
        DateTime Now { get; }
    }

    public sealed class SystemClock : IClock
    {
        public static readonly SystemClock Instance = new();
        public DateTime Now => DateTime.Now;
    }

    /// <summary>Persists when a profile was last displayed (for cooldowns and single-display rules).</summary>
    public interface IDisplayHistory
    {
        bool TryGetLastDisplay(string key, out DateTime time);
        void SetDisplayed(string key, DateTime time);
    }

    public sealed class MemoryDisplayHistory : IDisplayHistory
    {
        private readonly Dictionary<string, DateTime> _times = new();

        public bool TryGetLastDisplay(string key, out DateTime time) => _times.TryGetValue(key, out time);
        public void SetDisplayed(string key, DateTime time) => _times[key] = time;
    }

    public sealed class PlayerPrefsDisplayHistory : IDisplayHistory
    {
        public bool TryGetLastDisplay(string key, out DateTime time)
        {
            time = default;

            if (!PlayerPrefs.HasKey(key))
                return false;

            return long.TryParse(PlayerPrefs.GetString(key), out var ticks) && (time = new DateTime(ticks)) != default;
        }

        public void SetDisplayed(string key, DateTime time)
        {
            PlayerPrefs.SetString(key, time.Ticks.ToString());
        }
    }

    /// <summary>Evaluates a profile's activity flag, conditions and display rules.</summary>
    public sealed class DisplayRules
    {
        private readonly IDisplayHistory _history;
        private readonly IClock _clock;
        private readonly Dictionary<string, int> _sessionCounts = new();

        public DisplayRules(IDisplayHistory history, IClock clock)
        {
            _history = history ?? new MemoryDisplayHistory();
            _clock = clock ?? SystemClock.Instance;
        }

        public bool CanDisplay(NotificationProfile profile)
        {
            if (profile == null || !profile.IsActive)
                return false;

            if (profile.MaxPerSession > 0 && _sessionCounts.TryGetValue(profile.Id, out var count) && count >= profile.MaxPerSession)
                return false;

            if (profile.TracksHistory && _history.TryGetLastDisplay(profile.HistoryKey, out var last))
            {
                if (profile.SingleDisplay)
                    return false;

                if (_clock.Now < last.AddMilliseconds(profile.CooldownMs))
                    return false;
            }

            var conditions = profile.Conditions;

            for (int i = 0; i < conditions.Count; i++)
            {
                if (conditions[i] != null && !conditions[i].IsMet())
                    return false;
            }

            return true;
        }

        public void MarkDisplayed(NotificationProfile profile)
        {
            if (profile == null)
                return;

            _sessionCounts.TryGetValue(profile.Id, out var count);
            _sessionCounts[profile.Id] = count + 1;

            if (profile.TracksHistory)
                _history.SetDisplayed(profile.HistoryKey, _clock.Now);
        }
    }
}
