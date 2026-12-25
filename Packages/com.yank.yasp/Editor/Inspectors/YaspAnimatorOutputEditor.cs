using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    [CustomEditor(typeof(YaspAnimatorOutput)), CanEditMultipleObjects]
    internal sealed class YaspAnimatorOutputEditor : YaspEditor
    {
        private protected override Func<List<SetupHint>> FindHints()
        {
            YaspAnimatorOutput[] outputs = targets.Cast<YaspAnimatorOutput>().ToArray();
            return () => AnimatorOutputCheck.Run(outputs);
        }

        private protected override void AddFields(VisualElement root)
        {
            AddField(root, "chain");
            AddField(root, "animator");
            // It has no Preview, so a top row would be empty without hints. They are in the title row of Parameters instead.
            Section parameters = AddSection(root, UiText.Parameters);
            HintsSection = parameters;
            AddParameter(parameters, "angleParameter", AnimatorControllerParameterType.Float);
            AddParameter(parameters, "stretchParameter", AnimatorControllerParameterType.Float);
            AddParameter(parameters, "squashParameter", AnimatorControllerParameterType.Float);
            AddParameter(parameters, "grabbedParameter", AnimatorControllerParameterType.Bool);
            AddParameter(parameters, "posedParameter", AnimatorControllerParameterType.Bool);
        }

        // Changes all selected objects. Can be undone, and counts as an override in a prefab.
        internal static void Choose(SerializedProperty property, string parameter)
        {
            property.serializedObject.Update();
            property.stringValue = parameter;
            property.serializedObject.ApplyModifiedProperties();
        }

        // A name to type in, with a button at the end that lists those of the Animator.
        private void AddParameter(VisualElement parent, string path, AnimatorControllerParameterType type)
        {
            SerializedProperty property = serializedObject.FindProperty(path);

            // Delayed, so that a name that is only half typed in isn't looked for.
            BaseField<string> text = Fields.Connect(new TextField(UiText.Label(property)) { isDelayed = true }, property);
            text.style.flexGrow = 1f;
            text.style.flexShrink = 1f;

            string tooltip = type == AnimatorControllerParameterType.Bool ? UiText.ChooseBoolParameter : UiText.ChooseParameter;
            var choose = new Button { name = "choose", text = "▾", tooltip = tooltip, style = { width = 24f, flexShrink = 0f } };
            choose.clicked += () => ShowMenu(choose.worldBound, property, type);

            var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            row.Add(text);
            row.Add(choose);
            parent.Add(row);
        }

        private void ShowMenu(Rect button, SerializedProperty property, AnimatorControllerParameterType type)
        {
            var menu = new GenericMenu();
            string chosen = property.hasMultipleDifferentValues ? null : property.stringValue;
            void Add(string label, string parameter) => menu.AddItem(new GUIContent(label), parameter == chosen, () => Choose(property, parameter));

            Add(UiText.NoParameter, "");
            menu.AddSeparator("");
            List<string> names = AnimatorParameters.FindAll(targets.Cast<YaspAnimatorOutput>().Select(output => output.Animator), type);
            if (names.Count == 0) menu.AddDisabledItem(new GUIContent(type == AnimatorControllerParameterType.Bool ? UiText.NoBoolParameters : UiText.NoFloatParameters));
            // A slash in a name makes a submenu.
            foreach (string name in names) Add(name, name);
            menu.DropDown(button);
        }
    }
}
