using System.Reflection;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // A number with a button at the end that shows the curve.
    [CustomPropertyDrawer(typeof(CurveValue))]
    internal sealed class CurveValueDrawer : PropertyDrawer
    {
        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            SerializedProperty useCurve = property.FindPropertyRelative("useCurve");

            var range = fieldInfo.GetCustomAttribute<CurveRangeAttribute>();
            BaseField<float> number = range != null && range.Max < float.MaxValue
                ? new Slider(preferredLabel, range.Min, range.Max) { showInputField = true }
                : (BaseField<float>)new FloatField(preferredLabel);
            Fields.Connect(number, property.FindPropertyRelative("value"));
            number.tooltip = UiText.Tooltip(property);
            number.style.flexGrow = 1f;
            number.style.flexShrink = 1f;

            var toggle = new CurveToggle { bindingPath = useCurve.propertyPath, tooltip = UiText.UseCurve };

            // The label is empty but there, so that the curve is below the number.
            BaseField<AnimationCurve> curve = Fields.Connect(new CurveField(" "), property.FindPropertyRelative("curve"));
            curve.tooltip = UiText.Curve;

            var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            row.Add(number);
            row.Add(toggle);
            var root = new VisualElement();
            root.Add(row);
            root.Add(curve);

            void Update(SerializedProperty use) =>
                curve.style.display = use.hasMultipleDifferentValues || use.boolValue ? DisplayStyle.Flex : DisplayStyle.None;
            Update(useCurve);
            root.TrackPropertyValue(useCurve, Update);
            return root;
        }

        // Looks pressed while it is on.
        private sealed class CurveToggle : ToolbarToggle
        {
            public CurveToggle()
            {
                style.width = 24f;
                style.height = 18f;
                style.flexShrink = 0f;
                style.marginTop = style.marginBottom = 1f;
                style.borderTopWidth = style.borderBottomWidth = style.borderLeftWidth = style.borderRightWidth = 1f;
                style.borderTopLeftRadius = style.borderTopRightRadius = style.borderBottomLeftRadius = style.borderBottomRightRadius = 3f;

                // Drawn here because the names of Unity's own icons change between versions.
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.StretchToParentSize();
                icon.generateVisualContent += Draw;
                Add(icon);
            }

            private static void Draw(MeshGenerationContext context)
            {
                Vector2 center = context.visualElement.contentRect.center;
                Painter2D painter = context.painter2D;
                painter.strokeColor = context.visualElement.resolvedStyle.color;
                painter.lineWidth = 1.5f;
                painter.BeginPath();
                painter.MoveTo(center + new Vector2(-6f, 4f));
                painter.BezierCurveTo(center + new Vector2(0f, 4f), center + new Vector2(0f, -4f), center + new Vector2(6f, -4f));
                painter.Stroke();
            }
        }
    }
}
