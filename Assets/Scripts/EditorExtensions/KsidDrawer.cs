#if UNITY_EDITOR
using Assets.Scripts.Core;
using UnityEditor;
using UnityEngine;

namespace Assets.Scripts.EditorExtensions
{
    // Vsechny Ksid fieldy v inspectoru vybiraji pres KsidDropdown.
    [CustomPropertyDrawer(typeof(Ksid))]
    public class KsidDrawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
            => EditorGUIUtility.singleLineHeight;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            label = EditorGUI.BeginProperty(position, label, property);
            var rect = EditorGUI.PrefixLabel(position, label);

            // property se po skonceni OnGUI meni, do callbacku jen cile a cesta
            var targets = property.serializedObject.targetObjects;
            var path = property.propertyPath;
            KsidDropdown.Button(rect, (Ksid)property.intValue, property.hasMultipleDifferentValues, k => Apply(targets, path, k));

            EditorGUI.EndProperty();
        }

        private static void Apply(Object[] targets, string path, Ksid ksid)
        {
            using var so = new SerializedObject(targets);
            var property = so.FindProperty(path);
            if (property == null)
                return;
            property.intValue = (int)ksid;
            so.ApplyModifiedProperties();
        }
    }
}
#endif
