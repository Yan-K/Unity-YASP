using UnityEditor;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // Only so that it has no Script row, as the other components.
    [CustomEditor(typeof(YaspMouseGrabber)), CanEditMultipleObjects]
    internal sealed class YaspMouseGrabberEditor : YaspEditor
    {
        private protected override void AddFields(VisualElement root) => AddField(root, "ignoreUI");
    }
}
