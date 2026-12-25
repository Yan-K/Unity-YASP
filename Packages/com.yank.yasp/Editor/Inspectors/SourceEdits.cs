using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Adds, removes and moves the sources of a constraint through SerializedProperty. Gives the same as ConstraintSources, which
    // explains why the first ones are fields.
    internal static class SourceEdits
    {
        public static int Count(SerializedProperty sources) => FieldsInUse(sources) + More(sources).arraySize;

        public static SerializedProperty Item(SerializedProperty sources, int index)
        {
            int fields = FieldsInUse(sources);
            return index < fields ? sources.FindPropertyRelative("item" + index) : More(sources).GetArrayElementAtIndex(index - fields);
        }

        // The field with what the source follows.
        public static SerializedProperty ObjectOf(SerializedProperty sources, int index) => Item(sources, index).FindPropertyRelative("transform");

        public static void Add(SerializedProperty sources)
        {
            SerializedProperty more = More(sources);
            int count = Count(sources);
            if (more.arraySize == 0 && count < ConstraintSources.FieldCount) sources.FindPropertyRelative("count").intValue = count + 1;
            else more.arraySize++;
            // A new item of a list starts as a copy of the last one.
            Clear(Item(sources, count), 1f);
        }

        public static void RemoveAt(SerializedProperty sources, int index)
        {
            int last = Count(sources) - 1;
            Move(sources, index, last);
            SerializedProperty more = More(sources);
            if (more.arraySize > 0)
            {
                more.arraySize--;
                return;
            }
            Clear(Item(sources, last), 0f);
            sources.FindPropertyRelative("count").intValue = last;
        }

        // Everything between the two places moves up or down by one.
        public static void Move(SerializedProperty sources, int from, int to)
        {
            var moved = new SavedSource(Item(sources, from));
            int step = to < from ? -1 : 1;
            for (int i = from; i != to; i += step) new SavedSource(Item(sources, i + step)).WriteTo(Item(sources, i));
            moved.WriteTo(Item(sources, to));
        }

        private static int FieldsInUse(SerializedProperty sources) =>
            Mathf.Clamp(sources.FindPropertyRelative("count").intValue, 0, ConstraintSources.FieldCount);

        private static SerializedProperty More(SerializedProperty sources) => sources.FindPropertyRelative("more");

        private static void Clear(SerializedProperty source, float weight)
        {
            source.FindPropertyRelative("transform").objectReferenceValue = null;
            source.FindPropertyRelative("weight").floatValue = weight;
            source.FindPropertyRelative("positionOffset").vector3Value = Vector3.zero;
            source.FindPropertyRelative("rotationOffsetDegrees").vector3Value = Vector3.zero;
        }

        // Everything that a source has, exactly as it is. The whole source as one value, because that keeps an object that was deleted, as
        // something that is missing. Unity 2022.3 makes it the same as no object if only the field is written, with objectReferenceValue
        // and also with objectReferenceInstanceIDValue.
        private readonly struct SavedSource
        {
            private readonly object _value;

            public SavedSource(SerializedProperty source) => _value = source.boxedValue;

            public void WriteTo(SerializedProperty source) => source.boxedValue = _value;
        }
    }
}
