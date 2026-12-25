using System.Linq;
using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // What the buttons Activate and Zero Offsets do. Writes through SerializedObject, for undo and prefab overrides.
    internal static class ConstraintActivator
    {
        // The object stays where it is now and follows its sources from there.
        public static void Activate(YaspConstraint constraint) => Set(constraint, true);

        // The object goes exactly to its sources.
        public static void ZeroOffsets(YaspConstraint constraint) => Set(constraint, false);

        private static void Set(YaspConstraint constraint, bool staysInPlace)
        {
            if (constraint == null) return;
            // The offsets have to fit the poses of the scene, not those of the preview.
            CharacterPreview.instance.PutBack();
            ConstraintActivation found = ConstraintActivation.Find(constraint);
            if (found == null) return;

            using var serialized = new SerializedObject(constraint);
            Write(serialized.FindProperty("restPosition"), found.RestPosition);
            WriteDegrees(serialized.FindProperty("restRotationDegrees"), found.RestDegrees);
            Write(serialized.FindProperty("restScale"), found.RestScale);
            Write(serialized.FindProperty("positionOffset"), staysInPlace ? found.PositionOffset : Vector3.zero);
            WriteDegrees(serialized.FindProperty("rotationOffsetDegrees"), staysInPlace ? found.OffsetDegrees : Vector3.zero);
            Write(serialized.FindProperty("scaleOffset"), staysInPlace ? found.ScaleOffset : Vector3.one);
            if (constraint is YaspParentConstraint)
            {
                for (int i = 0; i < found.SourceOffsets.Length; i++)
                {
                    SerializedProperty source = SourceEdits.Item(serialized.FindProperty("sources"), i);
                    Write(source.FindPropertyRelative("positionOffset"), staysInPlace ? found.SourceOffsets[i].Position : Vector3.zero);
                    WriteDegrees(source.FindPropertyRelative("rotationOffsetDegrees"), staysInPlace ? found.SourceOffsets[i].Degrees : Vector3.zero);
                }
            }
            serialized.FindProperty("active").boolValue = true;
            serialized.FindProperty("locked").boolValue = true;
            Transform[] objects = ActivationCheck.SourcesOf(constraint).Prepend(constraint.Subject).ToArray();
            SerializedProperty activated = serialized.FindProperty("activatedObjects");
            activated.arraySize = objects.Length;
            for (int i = 0; i < objects.Length; i++) activated.GetArrayElementAtIndex(i).objectReferenceValue = objects[i];
            serialized.ApplyModifiedProperties();
        }

        // Not every kind of constraint has all of them.
        private static void Write(SerializedProperty property, Vector3 value)
        {
            if (property != null) property.vector3Value = value;
        }

        // Zero is written as zero, and not as the angle nearest to the old one that turns as far.
        private static void WriteDegrees(SerializedProperty property, Vector3 value)
        {
            if (property != null) property.vector3Value = value == Vector3.zero ? value : HandleMath.NearestDegrees(property.vector3Value, value);
        }
    }
}
