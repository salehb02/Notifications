using Cysharp.Threading.Tasks;
using System;
using System.Threading;

namespace Notifications
{
    /// <summary>A queued notification instance: which profile to run, with what payload, and who produced it.</summary>
    public sealed class Notification
    {
        public NotificationProfile Profile { get; }
        public object Payload { get; }

        /// <summary>Optional identity. While a notification with the same key is pending or running, posts of that key are ignored.</summary>
        public string Key { get; }

        /// <summary>Receives the outcome (acknowledge, forget...). Optional.</summary>
        public INotificationSource Source { get; }

        /// <summary>Effective priority: higher runs first, FIFO among equals.</summary>
        public int Priority { get; }

        internal long Sequence { get; set; }

        public Notification(NotificationProfile profile, object payload = null, string key = null, INotificationSource source = null, int? priority = null)
        {
            Profile = profile ? profile : throw new ArgumentNullException(nameof(profile));
            Payload = payload;
            Key = key;
            Source = source;
            Priority = priority ?? profile.Priority;
        }

        public T GetPayload<T>() => Payload is T value ? value : default;

        public override string ToString() => $"{Profile.Id} (key: {Key ?? "-"}, priority: {Priority})";
    }

    public enum HandleResult
    {
        /// <summary>Handled: recorded as displayed and acknowledged by the source.</summary>
        Done,
        /// <summary>Not shown and not wanted: acknowledged, not recorded as displayed.</summary>
        Drop,
        /// <summary>Could not run now: put back at the end of its priority.</summary>
        Retry,
        /// <summary>Not handled and not acknowledged: the source keeps it (e.g. on the server for next session).</summary>
        Keep,
    }

    /// <summary>Producer of notifications. Told how each one it posted ended.</summary>
    public interface INotificationSource
    {
        /// <summary>The notification ran (or was skipped by its display rules, reported as <see cref="HandleResult.Drop"/>).</summary>
        void OnCompleted(Notification notification, HandleResult result);

        /// <summary>The notification was removed from the queue without running (see <see cref="NotificationCenter.Clear"/>).</summary>
        void OnDiscarded(Notification notification);
    }

    public interface INotificationHandler
    {
        Type ProfileType { get; }
        UniTask<HandleResult> Handle(Notification notification, NotificationContext context, CancellationToken token);
    }

    /// <summary>Typed base: runs notifications whose profile is <typeparamref name="TProfile"/> (or derived, unless a closer handler exists).</summary>
    public abstract class NotificationHandler<TProfile> : INotificationHandler where TProfile : NotificationProfile
    {
        public Type ProfileType => typeof(TProfile);

        public UniTask<HandleResult> Handle(Notification notification, NotificationContext context, CancellationToken token) =>
            Handle((TProfile)notification.Profile, notification, context, token);

        protected abstract UniTask<HandleResult> Handle(TProfile profile, Notification notification, NotificationContext context, CancellationToken token);
    }

    /// <summary>Handler built from a delegate, for small cases and tests.</summary>
    public sealed class DelegateHandler<TProfile> : NotificationHandler<TProfile> where TProfile : NotificationProfile
    {
        private readonly Func<TProfile, Notification, NotificationContext, CancellationToken, UniTask<HandleResult>> _handle;

        public DelegateHandler(Func<TProfile, Notification, NotificationContext, CancellationToken, UniTask<HandleResult>> handle)
        {
            _handle = handle ?? throw new ArgumentNullException(nameof(handle));
        }

        public DelegateHandler(Func<TProfile, Notification, HandleResult> handle)
            : this((p, n, c, t) => UniTask.FromResult(handle(p, n))) { }

        protected override UniTask<HandleResult> Handle(TProfile profile, Notification notification, NotificationContext context, CancellationToken token) =>
            _handle(profile, notification, context, token);
    }

    /// <summary>What a handler can see of the queue while it runs.</summary>
    public sealed class NotificationContext
    {
        public NotificationCenter Center { get; }

        /// <summary>True once the queue has been fully drained at least once this session (startup backlog is done).</summary>
        public bool HasDrainedOnce => Center.HasDrainedOnce;

        internal NotificationContext(NotificationCenter center)
        {
            Center = center;
        }
    }
}
