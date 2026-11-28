using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Threading;

namespace Notifications
{
    /// <summary>
    /// Runs queued notifications one at a time, highest priority first.
    /// <para>Handlers are registered per profile type; a notification runs the handler registered for its profile's
    /// type, or for the closest base type.</para>
    /// <para>The center is driven by <see cref="Tick"/> (see <see cref="NotificationRunner"/>) and does nothing while
    /// paused (<see cref="Pause"/>), while a gate is closed (<see cref="AddGate"/>) or while a handler is running.</para>
    /// </summary>
    public sealed class NotificationCenter : IDisposable
    {
        private readonly NotificationQueue _queue = new();
        private readonly Dictionary<Type, INotificationHandler> _handlers = new();
        private readonly Dictionary<Type, INotificationHandler> _resolved = new();
        private readonly HashSet<PauseToken> _pauses = new();
        private readonly List<Func<bool>> _gates = new();
        private readonly DisplayRules _rules;
        private readonly NotificationContext _context;

        private CancellationTokenSource _activeCts;
        private bool _drainRaised;
        private bool _disposed;

        /// <summary>Raised when the queue becomes empty (once per transition, and once at startup).</summary>
        public event Action Drained;

        /// <summary>Raised after a notification finished running (any result but <see cref="HandleResult.Retry"/>).</summary>
        public event Action<Notification, HandleResult> Completed;

        public NotificationCenter(DisplayRules rules = null)
        {
            _rules = rules ?? new DisplayRules(null, null);
            _context = new NotificationContext(this);
        }

        public Notification Active { get; private set; }
        public bool IsBusy => Active != null;
        public bool IsPaused => _pauses.Count > 0;
        public bool HasDrainedOnce { get; private set; }
        public int PendingCount => _queue.Count;
        public IReadOnlyList<Notification> Pending => _queue.Items;
        public DisplayRules Rules => _rules;

        public void Register(INotificationHandler handler)
        {
            if (handler == null)
                throw new ArgumentNullException(nameof(handler));

            _handlers[handler.ProfileType] = handler;
            _resolved.Clear();
        }

        public void Register<TProfile>(Func<TProfile, Notification, HandleResult> handle) where TProfile : NotificationProfile =>
            Register(new DelegateHandler<TProfile>(handle));

        /// <summary>Queues a notification. Returns false if ignored (inactive profile, or same key already pending/running).</summary>
        public bool Post(Notification notification)
        {
            if (_disposed || notification == null)
                return false;

            if (!notification.Profile.IsActive)
                return false;

            if (IsPending(notification.Key))
                return false;

            _queue.Enqueue(notification);
            return true;
        }

        /// <summary>True if a notification with this key is queued or running.</summary>
        public bool IsPending(string key)
        {
            if (string.IsNullOrEmpty(key))
                return false;

            if (Active != null && string.Equals(Active.Key, key, StringComparison.Ordinal))
                return true;

            return _queue.ContainsKey(key);
        }

        /// <summary>Stops the queue until the returned token is disposed. Several owners can pause at once.</summary>
        public IDisposable Pause(string reason = null)
        {
            var token = new PauseToken(this, reason);
            _pauses.Add(token);
            return token;
        }

        /// <summary>Adds a condition that must be true for the queue to run. Dispose the result to remove it.</summary>
        public IDisposable AddGate(Func<bool> canRun)
        {
            if (canRun == null)
                throw new ArgumentNullException(nameof(canRun));

            _gates.Add(canRun);
            return new Disposer(() => _gates.Remove(canRun));
        }

        /// <summary>Removes pending notifications (all, or those matching). Their sources get <see cref="INotificationSource.OnDiscarded"/>.</summary>
        public int Clear(Func<Notification, bool> predicate = null)
        {
            var removed = _queue.RemoveAll(predicate);

            foreach (var item in removed)
                SafeDiscard(item);

            return removed.Count;
        }

        /// <summary>Cancels the running handler's token if the running notification matches. Handlers decide what cancellation means.</summary>
        public bool CancelActive(Func<Notification, bool> predicate = null)
        {
            if (Active == null || _activeCts == null)
                return false;

            if (predicate != null && !predicate(Active))
                return false;

            _activeCts.Cancel();
            return true;
        }

        public void Tick()
        {
            if (_disposed || Active != null || IsPaused || !GatesOpen())
                return;

            if (_queue.Count == 0)
            {
                if (_drainRaised)
                    return;

                _drainRaised = true;
                HasDrainedOnce = true;
                RaiseDrained();
                return;
            }

            var notification = _queue.Dequeue();
            _drainRaised = false;

            if (!_rules.CanDisplay(notification.Profile))
            {
                Complete(notification, HandleResult.Drop);
                return;
            }

            var handler = ResolveHandler(notification.Profile.GetType());

            if (handler == null)
            {
                NotificationLog.LogWarning($"No handler registered for {notification.Profile.GetType().Name} ({notification}). Dropped.");
                Complete(notification, HandleResult.Drop);
                return;
            }

            Run(notification, handler).Forget();
        }

        private async UniTaskVoid Run(Notification notification, INotificationHandler handler)
        {
            Active = notification;
            var cts = new CancellationTokenSource();
            _activeCts = cts;
            HandleResult result;

            try
            {
                result = await handler.Handle(notification, _context, cts.Token);
            }
            catch (OperationCanceledException)
            {
                result = HandleResult.Keep;
            }
            catch (Exception e)
            {
                NotificationLog.LogError($"Handler {handler.GetType().Name} failed for {notification}: {e}");
                result = HandleResult.Keep;
            }

            if (ReferenceEquals(_activeCts, cts))
                _activeCts = null;

            cts.Dispose();

            if (ReferenceEquals(Active, notification))
                Active = null;

            Complete(notification, result);
        }

        private void Complete(Notification notification, HandleResult result)
        {
            if (result == HandleResult.Retry && !_disposed)
            {
                _queue.Enqueue(notification);
                return;
            }

            if (result == HandleResult.Retry)
                result = HandleResult.Keep;

            if (result == HandleResult.Done)
                _rules.MarkDisplayed(notification.Profile);

            try
            {
                notification.Source?.OnCompleted(notification, result);
            }
            catch (Exception e)
            {
                NotificationLog.LogError($"Source failed on completion of {notification}: {e}");
            }

            try
            {
                Completed?.Invoke(notification, result);
            }
            catch (Exception e)
            {
                NotificationLog.LogError($"Completed listener failed for {notification}: {e}");
            }
        }

        private INotificationHandler ResolveHandler(Type profileType)
        {
            if (_resolved.TryGetValue(profileType, out var cached))
                return cached;

            INotificationHandler found = null;

            for (var type = profileType; type != null && type != typeof(object); type = type.BaseType)
            {
                if (_handlers.TryGetValue(type, out found))
                    break;
            }

            _resolved[profileType] = found;
            return found;
        }

        private bool GatesOpen()
        {
            for (int i = 0; i < _gates.Count; i++)
            {
                try
                {
                    if (!_gates[i]())
                        return false;
                }
                catch (Exception e)
                {
                    NotificationLog.LogError($"Gate failed: {e}");
                    return false;
                }
            }

            return true;
        }

        private void RaiseDrained()
        {
            if (Drained == null)
                return;

            foreach (Action listener in Drained.GetInvocationList())
            {
                try
                {
                    listener();
                }
                catch (Exception e)
                {
                    NotificationLog.LogError($"Drained listener failed: {e}");
                }
            }
        }

        private static void SafeDiscard(Notification notification)
        {
            try
            {
                notification.Source?.OnDiscarded(notification);
            }
            catch (Exception e)
            {
                NotificationLog.LogError($"Source failed on discard of {notification}: {e}");
            }
        }

        /// <summary>Cancels the running handler and discards everything pending. The center ignores further posts.</summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _activeCts?.Cancel();
            Clear();
            _pauses.Clear();
            _gates.Clear();
            Drained = null;
            Completed = null;
        }

        private sealed class PauseToken : IDisposable
        {
            private NotificationCenter _owner;

            public string Reason { get; }

            public PauseToken(NotificationCenter owner, string reason)
            {
                _owner = owner;
                Reason = reason;
            }

            public void Dispose()
            {
                _owner?._pauses.Remove(this);
                _owner = null;
            }
        }

        private sealed class Disposer : IDisposable
        {
            private Action _action;

            public Disposer(Action action) => _action = action;

            public void Dispose()
            {
                _action?.Invoke();
                _action = null;
            }
        }
    }
}
