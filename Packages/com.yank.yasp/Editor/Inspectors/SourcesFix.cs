using UnityEditor;

namespace YanK.Yasp.Editor
{
    // What the Move to Sources button of a hint does.
    internal static class SourcesFix
    {
        // Follows the constrained object instead of moving it, and moves the object of the component again. A source without an object
        // gets it, if there is one.
        public static void Apply(YaspConstraint constraint)
        {
            if (constraint == null || constraint.ConstrainedObject == null) return;
            using var serialized = new SerializedObject(constraint);
            SerializedProperty sources = serialized.FindProperty("sources");
            int place = 0, count = SourceEdits.Count(sources);
            while (place < count && SourceEdits.ObjectOf(sources, place).objectReferenceValue != null) place++;
            if (place == count) SourceEdits.Add(sources);
            SourceEdits.ObjectOf(sources, place).objectReferenceValue = constraint.ConstrainedObject;
            serialized.FindProperty("constrainedObject").objectReferenceValue = null;
            serialized.ApplyModifiedProperties();
        }
    }
}
