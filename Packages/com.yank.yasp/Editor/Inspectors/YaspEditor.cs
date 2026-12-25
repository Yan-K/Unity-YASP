using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // What all Inspectors of YASP have in common.
    internal abstract class YaspEditor : UnityEditor.Editor
    {
        // Of a line across the whole Inspector, which stays between the cards.
        private protected const string kDividerClass = "yasp-divider";

        private Action _update;

        // Set by YASP Manager before it shows this Inspector below a list. Its action row has Presets, its foot Preview and its list
        // the problems, so this Inspector leaves them out.
        internal bool IsInManager { get; set; }

        // Set by AddFields to the section whose title row has the hints, for an Inspector without buttons for a top row. Null: the
        // hints have a top row.
        private protected Section HintsSection { get; set; }

        public sealed override VisualElement CreateInspectorGUI()
        {
            _update = null;
            HintsSection = null;
            // YASP Mouse Grabber has no version of its data.
            bool isReadOnly = targets.OfType<IVersionedData>().Any(data => data.DataVersion > data.CurrentDataVersion);

            var root = new VisualElement();
            YaspUI.StyleInspector(root);
            var always = new List<SetupHint>();
            if (isReadOnly) always.Add(new SetupHint(UiText.NewerVersion, UiText.NewerVersionShort));
            // In YASP Manager, ⚠ on the rows of its list shows the problems, and the window says how many there are. A row here that
            // stays for them would mostly be empty, so there is only one for data of a newer version, which doesn't come and go.
            Func<List<SetupHint>> find = IsInManager ? null : FindHints();
            VisualElement[] buttons = HeadButtons().ToArray();
            // Where problems can come and go, the row is there from the start.
            SetupHints hints = find != null || buttons.Length > 0 || always.Count > 0 ? new SetupHints(always, find, buttons) : null;

            var fields = new VisualElement();
            AddFields(fields);
            PutOnCards(fields);
            if (hints != null && HintsSection != null && buttons.Length == 0) hints.PutIn(HintsSection);
            else if (hints != null) root.Add(hints);
            root.Add(fields);
            if (isReadOnly)
            {
                // Sections can still be opened.
                foreach (VisualElement field in fields.Children())
                    (field is Foldout section ? section.contentContainer : field).SetEnabled(false);
            }

            // Also comes after undo, and when something else changes the same object.
            root.TrackSerializedObjectValue(serializedObject, _ => _update?.Invoke());
            return root;
        }

        // What finds the problems that the top row shows, after every change. Null: there are none to find.
        private protected virtual Func<List<SetupHint>> FindHints() => null;

        // What stands at the end of the top row.
        private protected virtual IEnumerable<VisualElement> HeadButtons() => Enumerable.Empty<VisualElement>();

        private protected abstract void AddFields(VisualElement root);

        // Fields that aren't in a section stand together on a card, as those in a section do. Other foldouts, like the sources of
        // constraints, are cards themselves. Lines between them stay where they are.
        private static void PutOnCards(VisualElement fields)
        {
            VisualElement card = null;
            foreach (VisualElement child in fields.Children().ToList())
            {
                if (child is Foldout || child.ClassListContains(kDividerClass))
                {
                    if (child is Foldout) child.AddToClassList(Section.ClassName);
                    card = null;
                    continue;
                }
                if (card == null)
                {
                    card = YaspUI.Box("yasp-card");
                    fields.Insert(fields.IndexOf(child), card);
                }
                card.Add(child);
            }
        }

        // A thin line between groups of settings in a section.
        private protected static void AddGroupLine(VisualElement parent) => parent.Add(YaspUI.Box("yasp-group-line"));

        private protected VisualElement AddField(VisualElement parent, string path)
        {
            VisualElement field = Fields.Create(serializedObject.FindProperty(path));
            parent.Add(field);
            return field;
        }

        // For numbers that their setters keep in a range, from 0 to 1 unless it says otherwise. AddField gives numbers a box, also those
        // with a Range attribute.
        private protected VisualElement AddSlider(VisualElement parent, string path, float min = 0f, float max = 1f)
        {
            VisualElement field = Fields.CreateSlider(serializedObject.FindProperty(path), min, max);
            parent.Add(field);
            return field;
        }

        private protected static Section AddSection(VisualElement parent, string title)
        {
            var section = new Section(title);
            parent.Add(section);
            return section;
        }

        // What a preset saves and applies, which chains and presets both have in "settings". Only chains have Radius there. Returns
        // Grab Follow, which chains only use when they can be grabbed.
        private protected VisualElement AddChainSettings(VisualElement root)
        {
            // BehaviourModel isn't here, as it has only one value.
            Section motion = AddSection(root, UiText.Motion);
            AddField(motion, "settings.motionMode");
            AddField(motion, "settings.returnStrength");
            VisualElement sway = AddField(motion, "settings.sway");
            VisualElement inertia = AddField(motion, "settings.inertia");
            VisualElement stiffness = AddField(motion, "settings.stiffness");
            AddField(motion, "settings.steadiness");
            AddField(motion, "settings.steadyMode");
            AddField(motion, "settings.gravity");
            AddField(motion, "settings.gravityFalloff");
            AddField(motion, "settings.wind");
            SerializedProperty mode = serializedObject.FindProperty("settings.motionMode");
            DisableUnless(sway, () => CanBe(mode, MotionMode.Simple));
            DisableUnless(inertia, () => CanBe(mode, MotionMode.Advanced));
            DisableUnless(stiffness, () => CanBe(mode, MotionMode.Advanced));

            Section limits = AddSection(root, UiText.Limits);
            AddField(limits, "settings.limitMode");
            var angles = new VisualElement();
            limits.Add(angles);
            AddField(angles, "settings.angleLimitDegrees");
            VisualElement side = AddField(angles, "settings.sideAngleLimitDegrees");
            AddField(angles, "settings.limitPitchDegrees");
            AddField(angles, "settings.limitYawDegrees");
            AddField(angles, "settings.limitRollDegrees");
            SerializedProperty limit = serializedObject.FindProperty("settings.limitMode");
            HideUnless(angles, () => CanBe(limit, LimitMode.Cone, LimitMode.Hinge, LimitMode.Polar));
            DisableUnless(side, () => CanBe(limit, LimitMode.Polar));

            Section stretch = AddSection(root, UiText.Stretch);
            AddField(stretch, "settings.stretchLimit");
            AddField(stretch, "settings.squashLimit");
            AddField(stretch, "settings.stretchResponse");

            Section grab = AddSection(root, UiText.Grab);
            return AddSlider(grab, "settings.grabFollow");
        }

        // Runs now, and after every change of the object.
        private protected void KeepUpdated(Action update)
        {
            _update += update;
            update();
        }

        // Keeps its place, so nothing else moves.
        private protected void DisableUnless(VisualElement field, Func<bool> isUsed) => KeepUpdated(() => field.SetEnabled(isUsed()));

        // Only for whole groups at the end of a section.
        private protected void HideUnless(VisualElement field, Func<bool> isUsed) =>
            KeepUpdated(() => field.style.display = isUsed() ? DisplayStyle.Flex : DisplayStyle.None);

        // With different values in the selected objects, these are true for any value that some of them can have.
        private protected static bool CanBe<T>(SerializedProperty property, params T[] values) where T : Enum =>
            property.hasMultipleDifferentValues || values.Any(value => Convert.ToInt32(value) == property.intValue);

        private protected static bool CanBe(SerializedProperty property, bool value) =>
            property.hasMultipleDifferentValues || property.boolValue == value;
    }
}
