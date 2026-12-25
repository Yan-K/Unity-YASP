using UnityEditor;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    [CustomEditor(typeof(YaspChain)), CanEditMultipleObjects]
    internal sealed class YaspChainEditor : YaspComponentEditor
    {
        // Above the line: what belongs to this chain only. Below it: what a preset applies.
        private protected override void AddFields(VisualElement root)
        {
            // The bones are never folded away.
            AddField(root, "root");
            AddField(root, "ignored");
            AddField(root, "excludeOtherChains");
            AddField(root, "tipOffset");
            AddField(root, "branchMode");

            // Radius too, as the bones of another character have another thickness.
            Section collision = AddSection(root, UiText.Collision);
            AddField(collision, "settings.radius");
            AddField(collision, "colliders");
            AddField(collision, "useGlobalColliders");

            // In groups: hands, animations, switching off and on and pausing, and how the character moves.
            Section options = AddSection(root, UiText.Options);
            AddField(options, "canBeGrabbed");
            AddField(options, "canBePosed");
            AddGroupLine(options);
            AddField(options, "bonesAreAnimated");
            AddField(options, "settingsAreAnimated");
            AddGroupLine(options);
            AddField(options, "resetOnDisable");
            AddSlider(options, "settleSeconds", 0f, 10f);
            AddField(options, "pauseWhenInvisible");
            AddGroupLine(options);
            AddField(options, "detectTeleports");
            VisualElement speed = AddField(options, "teleportSpeed");
            SerializedProperty detect = serializedObject.FindProperty("detectTeleports");
            DisableUnless(speed, () => CanBe(detect, true));
            AddField(options, "movementBase");

            root.Add(CreateLine());
            VisualElement follow = AddChainSettings(root);
            SerializedProperty grabbed = serializedObject.FindProperty("canBeGrabbed");
            DisableUnless(follow, () => CanBe(grabbed, true));
        }

        // With the button for presets on its right, except in YASP Manager.
        private VisualElement CreateLine()
        {
            VisualElement row = YaspUI.Box(kDividerClass, YaspUI.Box("yasp-divider__line"));
            row.name = "line";
            if (IsInManager) return row;
            var presets = new Button { text = UiText.Presets };
            presets.clicked += () => ChainPresets.ShowMenu(presets.worldBound, serializedObject);
            row.Add(presets);
            return row;
        }
    }
}
