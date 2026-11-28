using UnityEngine;

namespace Notifications
{
    /// <summary>
    /// Shows a type dropdown for a <c>[SerializeReference]</c> field (or list element) so implementations of its
    /// declared type, such as <see cref="INotificationCondition"/>, can be picked in the Inspector.
    /// </summary>
    public sealed class TypePickerAttribute : PropertyAttribute { }
}
