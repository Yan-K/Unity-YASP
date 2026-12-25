using UnityEditor;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // Three toggles next to each other.
    [CustomPropertyDrawer(typeof(AxisMask))]
    internal sealed class AxisMaskDrawer : PropertyDrawer
    {
        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var axes = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            foreach (string axis in new[] { "x", "y", "z" })
            {
                axes.Add(new Toggle
                {
                    text = axis.ToUpperInvariant(),
                    bindingPath = property.FindPropertyRelative(axis).propertyPath,
                    style = { marginLeft = 0f, marginRight = 12f }
                });
            }
            return new LabeledRow(preferredLabel, axes) { tooltip = UiText.Tooltip(property) };
        }
    }
}
