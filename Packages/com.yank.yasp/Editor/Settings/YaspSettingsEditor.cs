using UnityEditor;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // For the file itself and for the page in the Project Settings.
    [CustomEditor(typeof(YaspSettings))]
    internal sealed class YaspSettingsEditor : YaspEditor
    {
        private protected override void AddFields(VisualElement root)
        {
            AddField(root, "timing");
            VisualElement clock = AddField(root, "clock");
            AddField(root, "maxStepsPerFrame");

            // Whoever calls Simulate says how much time has passed.
            SerializedProperty timing = serializedObject.FindProperty("timing");
            DisableUnless(clock, () => CanBe(timing, SimulationTiming.AfterLateUpdate, SimulationTiming.BeforeLateUpdate));
        }
    }
}
