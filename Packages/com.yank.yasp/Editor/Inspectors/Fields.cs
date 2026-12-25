using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // Fields for settings. They only know their path, so whatever they are added to has to be bound. Binding also takes care of
    // undo, several selected objects, prefab overrides and recording animations.
    internal static class Fields
    {
        public static VisualElement Create(SerializedProperty property)
        {
            string label = UiText.Label(property);
            switch (property.propertyType)
            {
                // Not a PropertyField: in Unity 2022.3 it ignores the label of numbers that have a Range or Min attribute.
                case SerializedPropertyType.Float: return Connect(new FloatField(label), property);
                case SerializedPropertyType.Integer: return Connect(new IntegerField(label), property);
                default: return new PropertyField(property, label) { tooltip = UiText.Tooltip(property) };
            }
        }

        public static VisualElement CreateSlider(SerializedProperty property, float min, float max) =>
            Connect(new Slider(UiText.Label(property), min, max) { showInputField = true }, property);

        // For a number that can also be outside of the slider.
        public static VisualElement CreateOpenSlider(SerializedProperty property, float min, float max) =>
            Connect(new OpenSlider(UiText.Label(property), min, max), property);

        public static BaseField<T> Connect<T>(BaseField<T> field, SerializedProperty property)
        {
            field.bindingPath = property.propertyPath;
            field.tooltip = UiText.Tooltip(property);
            field.AddToClassList(BaseField<T>.alignedFieldUssClassName);
            return field;
        }
    }

    // Looks like a slider with a number, but shows and keeps any number. A Slider of Unity writes the nearest number in its range to what
    // it is bound to as soon as a script, an animation or undo changes that. Here the slider only writes when the user moves it.
    internal sealed class OpenSlider : BaseField<float>
    {
        private readonly Slider _slider;
        private readonly FloatField _number;

        public OpenSlider(string label, float min, float max) : this(label, new Slider(min, max), new FloatField()) { }

        private OpenSlider(string label, Slider slider, FloatField number) : base(label, YaspUI.Box("yasp-open-slider", slider, number))
        {
            _slider = slider;
            _number = number;
            foreach (BaseField<float> part in new BaseField<float>[] { slider, number })
            {
                part.RegisterValueChangedCallback(change =>
                {
                    change.StopPropagation();
                    value = change.newValue;
                });
            }
        }

        public override void SetValueWithoutNotify(float newValue)
        {
            base.SetValueWithoutNotify(newValue);
            _slider.SetValueWithoutNotify(newValue);
            // Not while the same number is being typed, which can have more zeros.
            if (!_number.value.Equals(newValue)) _number.SetValueWithoutNotify(newValue);
        }

        protected override void UpdateMixedValueContent() => _slider.showMixedValue = _number.showMixedValue = showMixedValue;
    }

    // A label with anything next to it, lined up with the fields of the Inspector.
    internal sealed class LabeledRow : BaseField<int>
    {
        public LabeledRow(string label, VisualElement content) : base(label, content) => AddToClassList(alignedFieldUssClassName);
    }
}
