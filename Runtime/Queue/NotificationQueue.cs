using System;
using System.Collections.Generic;

namespace Notifications
{
    /// <summary>Pending notifications ordered by priority (descending), FIFO among equal priorities.</summary>
    internal sealed class NotificationQueue
    {
        private readonly List<Notification> _items = new();
        private long _nextSequence;

        public int Count => _items.Count;

        public void Enqueue(Notification notification)
        {
            notification.Sequence = _nextSequence++;

            // Insert after the last item with priority >= ours (lists are short; linear is fine).
            var index = _items.Count;

            while (index > 0 && _items[index - 1].Priority < notification.Priority)
                index--;

            _items.Insert(index, notification);
        }

        public Notification Dequeue()
        {
            var item = _items[0];
            _items.RemoveAt(0);
            return item;
        }

        public bool ContainsKey(string key)
        {
            if (string.IsNullOrEmpty(key))
                return false;

            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].Key, key, StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        public List<Notification> RemoveAll(Func<Notification, bool> predicate)
        {
            var removed = new List<Notification>();

            for (int i = _items.Count - 1; i >= 0; i--)
            {
                if (predicate != null && !predicate(_items[i]))
                    continue;

                removed.Add(_items[i]);
                _items.RemoveAt(i);
            }

            removed.Reverse();
            return removed;
        }

        public IReadOnlyList<Notification> Items => _items;
    }
}
