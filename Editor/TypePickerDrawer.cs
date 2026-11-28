using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Notifications.Editor
{
    /// <summary>Draws a <c>[SerializeReference, TypePicker]</c> field with a dropdown of the concrete types it can hold.</summary>
    [CustomPropertyDrawer(typeof(TypePickerAttribute))]
    public sealed class TypePickerDrawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            EditorGUI.GetPropertyHeight(property, label, true);

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (property.propertyType != SerializedPropertyType.ManagedReference)
            {
                EditorGUI.PropertyField(position, property, label, true);
                return;
            }

            EditorGUI.BeginProperty(position, label, property);

            var header = new Rect(position.x + EditorGUIUtility.labelWidth + 2, position.y,
                position.width - EditorGUIUtility.labelWidth - 2, EditorGUIUtility.singleLineHeight);

            var current = property.managedReferenceValue;
            var buttonLabel = new GUIContent(current == null ? "(None) - pick a type" : ObjectNames.NicifyVariableName(current.GetType().Name));

            if (EditorGUI.DropdownButton(header, buttonLabel, FocusType.Keyboard))
                ShowMenu(property);

            EditorGUI.PropertyField(position, property, label, true);
            EditorGUI.EndProperty();
        }

        private static void ShowMenu(SerializedProperty property)
        {
            var baseType = GetFieldType(property);
            var menu = new GenericMenu();
            var target = property.serializedObject;
            var path = property.propertyPath;

            menu.AddItem(new GUIContent("(None)"), property.managedReferenceValue == null, () => Assign(target, path, null));

            if (baseType != null)
            {
                var types = TypeCache.GetTypesDerivedFrom(baseType)
                    .Where(t => !t.IsAbstract && !t.IsGenericTypeDefinition && !typeof(UnityEngine.Object).IsAssignableFrom(t)
                                && t.GetConstructor(Type.EmptyTypes) != null)
                    .OrderBy(t => t.Name);

                foreach (var type in types)
                {
                    var selected = property.managedReferenceValue?.GetType() == type;
                    menu.AddItem(new GUIContent(ObjectNames.NicifyVariableName(type.Name)), selected, () => Assign(target, path, type));
                }
            }

            menu.ShowAsContext();
        }

        private static void Assign(SerializedObject target, string path, Type type)
        {
            target.Update();
            var property = target.FindProperty(path);
            property.managedReferenceValue = type == null ? null : Activator.CreateInstance(type);
            target.ApplyModifiedProperties();
        }

        // managedReferenceFieldTypename is "<assembly> <full type name>".
        private static Type GetFieldType(SerializedProperty property)
        {
            var parts = property.managedReferenceFieldTypename.Split(' ');
            return parts.Length == 2 ? Type.GetType($"{parts[1]}, {parts[0]}") : null;
        }
    }
}
