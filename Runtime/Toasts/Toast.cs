using System;
using UnityEngine;

namespace Notifications
{
    /// <summary>Displays toasts. Implemented by a view in the game.</summary>
    public interface IToastPresenter
    {
        void Present(string text, ToastProfile profile);
    }

    /// <summary>Applies toast profiles (activity, conditions, merging) and forwards to the presenter.</summary>
    public sealed class ToastChannel
    {
        private readonly IClock _clock;
        private IToastPresenter _presenter;
        private string _lastText;
        private DateTime _lastTime;

        public ToastChannel(IClock clock = null)
        {
            _clock = clock ?? SystemClock.Instance;
        }

        public ToastProfile DefaultProfile { get; set; }

        public IToastPresenter Presenter => _presenter;

        public void SetPresenter(IToastPresenter presenter) => _presenter = presenter;

        public void ClearPresenter(IToastPresenter presenter)
        {
            if (ReferenceEquals(_presenter, presenter))
                _presenter = null;
        }

        /// <summary>Returns true if the toast was handed to the presenter.</summary>
        public bool Show(string text, ToastProfile profile = null)
        {
            profile = profile ? profile : DefaultProfile;

            if (string.IsNullOrEmpty(text))
                return false;

            if (profile != null)
            {
                if (!profile.IsActive)
                    return false;

                foreach (var condition in profile.Conditions)
                {
                    if (condition != null && !condition.IsMet())
                        return false;
                }

                var now = _clock.Now;

                if (profile.MergeWindowMs > 0 && string.Equals(text, _lastText, StringComparison.Ordinal) && now < _lastTime.AddMilliseconds(profile.MergeWindowMs))
                    return false;

                _lastTime = now;
            }

            _lastText = text;

            if (_presenter == null)
            {
                NotificationLog.LogWarning($"Toast without presenter: {text}");
                return false;
            }

            _presenter.Present(text, profile);
            return true;
        }
    }

    /// <summary>Global entry point for toasts: <c>Toast.Show("Copied")</c>.</summary>
    public static class Toast
    {
        public static ToastChannel Channel { get; private set; } = new();

        public static bool Show(string text, ToastProfile profile = null) => Channel.Show(text, profile);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Channel = new ToastChannel();
        }
    }
}
