using UnityEditor;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    [CustomEditor(typeof(YaspPreset)), CanEditMultipleObjects]
    internal sealed class YaspPresetEditor : YaspEditor
    {
        // The same as below the line in the Inspector of a chain.
        private protected override void AddFields(VisualElement root) => AddChainSettings(root);
    }
}
