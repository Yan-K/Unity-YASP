using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // The base of Edit YASP, which changes settings with handles. Writes through SerializedObject, for undo and prefab overrides.
    internal abstract class YaspTool : EditorTool
    {
        internal static bool CanEdit(YaspComponent component) => EditPicks.CanEdit(component);

        internal static void Write(YaspComponent component, string path, float value)
        {
            using var serialized = new SerializedObject(component);
            serialized.FindProperty(path).floatValue = value;
            serialized.ApplyModifiedProperties();
        }

        internal static void Write(YaspComponent component, string path, Vector3 value)
        {
            using var serialized = new SerializedObject(component);
            serialized.FindProperty(path).vector3Value = value;
            serialized.ApplyModifiedProperties();
        }

        internal static void Write(YaspComponent component, string path, bool value)
        {
            using var serialized = new SerializedObject(component);
            serialized.FindProperty(path).boolValue = value;
            serialized.ApplyModifiedProperties();
        }
    }
}
