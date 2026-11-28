using UnityEngine;

namespace Notifications
{
    /// <summary>Look and behaviour of a toast (short non-blocking on-screen message).</summary>
    [CreateAssetMenu(menuName = "Project/Notifications/Toast Profile")]
    public class ToastProfile : NotificationProfile
    {
        [Tooltip("An identical text shown again within this window is ignored. 0 = always show (restarts the toast).")]
        [SerializeField] private int mergeWindowMs;

        [Tooltip("Free-form style the presenter may use (e.g. info, error). Empty = default.")]
        [SerializeField] private string style;

        public int MergeWindowMs => mergeWindowMs;
        public string Style => style;

        internal void ConfigureToast(int mergeWindowMs, string style = null)
        {
            this.mergeWindowMs = mergeWindowMs;
            this.style = style;
        }
    }
}
