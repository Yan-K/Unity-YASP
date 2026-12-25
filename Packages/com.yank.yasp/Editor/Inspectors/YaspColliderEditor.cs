using UnityEditor;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    [CustomEditor(typeof(YaspCollider)), CanEditMultipleObjects]
    internal sealed class YaspColliderEditor : YaspComponentEditor
    {
        // The shape and who collides with it are always there. Global too, as the hint of a collider that nothing uses tells to switch it
        // on. What only some colliders need is in Options.
        private protected override void AddFields(VisualElement root)
        {
            AddField(root, "root");
            AddField(root, "shape");
            VisualElement radius = AddField(root, "radius");
            VisualElement height = AddField(root, "height");
            AddField(root, "position");
            VisualElement rotation = AddField(root, "rotationDegrees");
            AddField(root, "isGlobal");

            Section options = AddSection(root, UiText.Options);
            VisualElement keepInside = AddField(options, "keepInside");
            AddField(options, "bonesAsSpheres");

            SerializedProperty shape = serializedObject.FindProperty("shape");
            DisableUnless(radius, () => CanBe(shape, ColliderShape.Sphere, ColliderShape.Capsule));
            DisableUnless(height, () => CanBe(shape, ColliderShape.Capsule));
            DisableUnless(rotation, () => CanBe(shape, ColliderShape.Capsule, ColliderShape.Plane));
            DisableUnless(keepInside, () => CanBe(shape, ColliderShape.Sphere, ColliderShape.Capsule));
        }
    }
}
