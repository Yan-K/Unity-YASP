using UnityEditor;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // Only so that data of a newer version is read-only, as on the other components.
    [CustomEditor(typeof(YaspGrabber)), CanEditMultipleObjects]
    internal sealed class YaspGrabberEditor : YaspEditor
    {
        private protected override void AddFields(VisualElement root)
        {
            AddField(root, "radius");
            AddField(root, "grabbing");
        }
    }
}
