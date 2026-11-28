using System;
using System.Collections.Generic;

namespace Notifications
{
    /// <summary>An OS notification to deliver at <see cref="FireTime"/>, already localized.</summary>
    public readonly struct ScheduledNotification
    {
        public readonly int Id;
        public readonly string Title;
        public readonly string Body;
        public readonly DateTime FireTime;
        public readonly string ChannelId;
        public readonly string LargeIcon;

        public ScheduledNotification(int id, string title, string body, DateTime fireTime, string channelId = null, string largeIcon = null)
        {
            Id = id;
            Title = title;
            Body = body;
            FireTime = fireTime;
            ChannelId = channelId;
            LargeIcon = largeIcon;
        }
    }

    /// <summary>Platform layer that actually schedules OS notifications.</summary>
    public interface IScheduledBackend
    {
        void Schedule(ScheduledNotification notification);
        void Cancel(int id);
        void CancelAll();
    }

    public sealed class NullScheduledBackend : IScheduledBackend
    {
        public static readonly NullScheduledBackend Instance = new();
        public void Schedule(ScheduledNotification notification) { }
        public void Cancel(int id) { }
        public void CancelAll() { }
    }

    /// <summary>Schedules OS notifications through a backend and remembers what is pending (e.g. to reschedule on language change).</summary>
    public sealed class ScheduledChannel
    {
        private readonly IScheduledBackend _backend;
        private readonly IClock _clock;
        private readonly Dictionary<int, ScheduledNotification> _pending = new();

        public ScheduledChannel(IScheduledBackend backend, IClock clock = null)
        {
            _backend = backend ?? NullScheduledBackend.Instance;
            _clock = clock ?? SystemClock.Instance;
        }

        /// <summary>Replaces any notification with the same id.</summary>
        public void Schedule(ScheduledNotification notification)
        {
            _backend.Cancel(notification.Id);
            _backend.Schedule(notification);
            _pending[notification.Id] = notification;
        }

        public void Cancel(int id)
        {
            _backend.Cancel(id);
            _pending.Remove(id);
        }

        public void CancelAll()
        {
            _backend.CancelAll();
            _pending.Clear();
        }

        /// <summary>Notifications scheduled through this channel whose fire time is still ahead.</summary>
        public List<ScheduledNotification> GetPending()
        {
            var now = _clock.Now;
            var list = new List<ScheduledNotification>();
            var expired = new List<int>();

            foreach (var pair in _pending)
            {
                if (pair.Value.FireTime > now)
                    list.Add(pair.Value);
                else
                    expired.Add(pair.Key);
            }

            foreach (var id in expired)
                _pending.Remove(id);

            return list;
        }
    }
}
