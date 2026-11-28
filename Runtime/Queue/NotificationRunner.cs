using UnityEngine;

namespace Notifications
{
    /// <summary>
    /// Owns a <see cref="NotificationCenter"/> for the lifetime of its GameObject and ticks it every frame.
    /// Subclass (or call <see cref="Center"/> from an installer) to register handlers and sources.
    /// </summary>
    public class NotificationRunner : MonoBehaviour
    {
        public NotificationCenter Center { get; private set; }

        protected virtual void Awake()
        {
            Center = new NotificationCenter(CreateRules());
        }

        /// <summary>Override to plug in persistent display history or a custom clock.</summary>
        protected virtual DisplayRules CreateRules() => new(new PlayerPrefsDisplayHistory(), SystemClock.Instance);

        protected virtual void Update()
        {
            Center?.Tick();
        }

        protected virtual void OnDestroy()
        {
            Center?.Dispose();
        }
    }
}
