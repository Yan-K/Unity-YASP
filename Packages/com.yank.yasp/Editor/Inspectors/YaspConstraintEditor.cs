using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // For all six constraints. They have the same settings, except for the ones that are looked up here.
    [CustomEditor(typeof(YaspConstraint), true), CanEditMultipleObjects]
    internal sealed class YaspConstraintEditor : YaspComponentEditor
    {
        private static readonly string[] kAim = { "aimAxis", "upMode", "useUpObject", "upObject", "upVector", "upAxis", "rollDegrees" };

        private static readonly string[] kPose =
        {
            "positionAxes", "rotationAxes", "scaleAxes", "restPosition", "restRotationDegrees", "restScale",
            "positionOffset", "rotationOffsetDegrees", "scaleOffset"
        };

        private static readonly string[] kRest = { "restPosition", "restRotationDegrees", "restScale" };

        private YaspConstraint[] Constraints => targets.Cast<YaspConstraint>().ToArray();

        // First what is needed every time, from the top down. The object that moves is nearly always the one that has the component, and
        // a field for objects above Sources gets the object to follow instead.
        private protected override void AddFields(VisualElement root)
        {
            AddActivation(root);
            AddField(root, "active");
            root.Add(Fields.CreateOpenSlider(serializedObject.FindProperty("weight"), 0f, 1f));

            var sources = new SourcesField(serializedObject, Constraints);
            root.Add(sources);
            KeepUpdated(sources.Update);

            Dictionary<string, VisualElement> aim = AddExisting(root, UiText.Aim, kAim);
            if (aim.ContainsKey("upMode"))
            {
                SerializedProperty up = serializedObject.FindProperty("upMode");
                DisableUnless(aim["upObject"], () => CanBe(up, AimUpMode.TowardObject, AimUpMode.ObjectRotation));
                DisableUnless(aim["upVector"], () => CanBe(up, AimUpMode.ObjectRotation, AimUpMode.Vector));
                DisableUnless(aim["upAxis"], () => CanBe(up, AimUpMode.WorldY, AimUpMode.TowardObject, AimUpMode.ObjectRotation, AimUpMode.Vector));
            }
            else if (aim.ContainsKey("useUpObject"))
            {
                SerializedProperty use = serializedObject.FindProperty("useUpObject");
                DisableUnless(aim["upObject"], () => CanBe(use, true));
            }

            Dictionary<string, VisualElement> pose = AddExisting(root, UiText.Pose, kPose);
            SerializedProperty isAnimated = serializedObject.FindProperty("objectIsAnimated");
            foreach (string rest in kRest.Where(pose.ContainsKey)) DisableUnless(pose[rest], () => CanBe(isAnimated, false));

            // In groups: what moves, animations, the space of the poses and holding still, and how fast it follows.
            Section options = AddSection(root, UiText.Options);
            KeepUpdated(() => options.Summary = FindSummary());
            AddField(options, "constrainedObject");
            AddGroupLine(options);
            AddField(options, "objectIsAnimated");
            AddGroupLine(options);
            AddField(options, "inLocalSpace");
            AddField(options, "holdInWorld");
            AddField(options, "rebakeOnRelease");
            AddGroupLine(options);
            AddField(options, "smoothingSeconds");
        }

        // Always there and as high, so no field moves when it was clicked. Blue until then, and with another text after it, as the color
        // alone doesn't say it.
        private void AddActivation(VisualElement root)
        {
            var activate = new Button(Activate) { name = "activate", tooltip = UiText.ActivateTooltip };
            var zero = new Button(ZeroOffsets) { name = "zero-offsets", text = UiText.ZeroOffsets, tooltip = UiText.ZeroOffsetsTooltip };
            root.Add(YaspUI.Box("yasp-activation", activate, zero));
            KeepUpdated(() =>
            {
                bool isActivated = Constraints.All(constraint => constraint != null && ActivationCheck.IsActivated(constraint));
                activate.text = isActivated ? UiText.ActivateAgain : UiText.Activate;
                activate.EnableInClassList("yasp-primary", !isActivated);
            });
        }

        // That another object moves than the one with the component, which nobody would see while Options is closed.
        private string FindSummary()
        {
            string[] names = Constraints.Where(constraint => constraint != null)
                .Select(constraint => constraint.Subject == constraint.transform ? "" : constraint.Subject != null ? constraint.Subject.name : UiText.Missing)
                .Distinct().ToArray();
            return names.Length > 1 ? UiText.MovedObject("—") : names.Length == 1 && names[0] != "" ? UiText.MovedObject(names[0]) : "";
        }

        internal void Activate() => Apply(UiText.Activate, ConstraintActivator.Activate);

        internal void ZeroOffsets() => Apply(UiText.ZeroOffsets, ConstraintActivator.ZeroOffsets);

        // One step for undo, also with several constraints.
        private void Apply(string name, Action<YaspConstraint> change)
        {
            Undo.IncrementCurrentGroup();
            foreach (YaspConstraint constraint in Constraints) change(constraint);
            Undo.SetCurrentGroupName(name);
            serializedObject.Update();
        }

        private Dictionary<string, VisualElement> AddExisting(VisualElement root, string title, string[] paths)
        {
            var fields = new Dictionary<string, VisualElement>();
            string[] existing = paths.Where(path => serializedObject.FindProperty(path) != null).ToArray();
            if (existing.Length == 0) return fields;
            Section section = AddSection(root, title);
            foreach (string path in existing) fields.Add(path, AddField(section, path));
            return fields;
        }
    }
}
