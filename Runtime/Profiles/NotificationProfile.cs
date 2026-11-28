using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace Notifications
{
    /// <summary>
    /// Data that drives one kind of notification. Subclasses add the fields their handler needs to execute
    /// (prefabs, server codes, texts...). Profiles hold no behaviour: a handler registered for the profile type
    /// in <see cref="NotificationCenter"/> runs it.
    /// </summary>
    public abstract class NotificationProfile : ScriptableObject
    {
        [Tooltip("Stable identifier. Falls back to the asset name when empty.")]
        [SerializeField] private string id;

        [FormerlySerializedAs("IsActive")]
        [SerializeField] private bool isActive = true;

        [Tooltip("Higher runs first. Sources may add their own band on top (see NotificationPriorities in the game).")]
        [FormerlySerializedAs("Priority")]
        [SerializeField] private int priority;

        [Header("Display rules")]
        [Tooltip("Minimum time between two displays of this profile. 0 = no cooldown.")]
        [FormerlySerializedAs("DisplayIntervalMs")]
        [SerializeField] private long cooldownMs;

        [Tooltip("Display at most once, ever (persisted through IDisplayHistory).")]
        [FormerlySerializedAs("SingleDisplay")]
        [SerializeField] private bool singleDisplay;

        [Tooltip("Max displays per app session. 0 = unlimited.")]
        [SerializeField] private int maxPerSession;

        [Tooltip("Extra conditions; all must be met for the notification to run.")]
        [SerializeReference, TypePicker] private List<INotificationCondition> conditions = new();

        public string Id => string.IsNullOrEmpty(id) ? name : id;
        public bool IsActive => isActive;
        public int Priority => priority;
        public long CooldownMs => cooldownMs;
        public bool SingleDisplay => singleDisplay;
        public int MaxPerSession => maxPerSession;
        public IReadOnlyList<INotificationCondition> Conditions => conditions;

        /// <summary>Key under which display history is stored. Override to keep keys from older save formats.</summary>
        public virtual string HistoryKey => "notification_history_" + Id;

        /// <summary>True when display rules use <see cref="IDisplayHistory"/>.</summary>
        public bool TracksHistory => singleDisplay || cooldownMs > 0;

        /// <summary>Test/editor hook: configures the base fields without going through serialization.</summary>
        internal void Configure(string id = null, bool isActive = true, int priority = 0, long cooldownMs = 0, bool singleDisplay = false, int maxPerSession = 0)
        {
            this.id = id;
            this.isActive = isActive;
            this.priority = priority;
            this.cooldownMs = cooldownMs;
            this.singleDisplay = singleDisplay;
            this.maxPerSession = maxPerSession;
        }

        internal void AddCondition(INotificationCondition condition) => conditions.Add(condition);
    }

    /// <summary>A serializable (SerializeReference) condition a profile can require before running.</summary>
    public interface INotificationCondition
    {
        bool IsMet();
    }
}
