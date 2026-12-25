using UnityEditor;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // So that data of a newer version is read-only, and parts of the whole way have sliders, as on the other components.
    [CustomEditor(typeof(YaspWind)), CanEditMultipleObjects]
    internal sealed class YaspWindEditor : YaspEditor
    {
        private protected override void AddFields(VisualElement root)
        {
            AddSlider(root, "strength");
            AddSlider(root, "turbulence");
            AddField(root, "gustSpeed");
            AddField(root, "range");
        }
    }
}
