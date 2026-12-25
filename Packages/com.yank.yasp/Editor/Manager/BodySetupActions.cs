using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace YanK.Yasp.Editor
{
    // What the buttons of Body Setup change in the scene. Each is one step for undo.
    internal static class BodySetupActions
    {
        // Adds the colliders of the checked parts that have none, and removes those of the unchecked ones.
        public static void Apply(IReadOnlyList<PartRow> rows)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            foreach (PartRow row in rows.Where(row => row.IsToRemove)) Undo.DestroyObjectImmediate(row.Collider);
            foreach (PartRow row in rows.Where(row => row.IsToPlace))
            {
                YaspCollider collider = Undo.AddComponent<YaspCollider>(row.Bone.gameObject);
                // Otherwise redo would bring it back with the default values.
                Undo.RecordObject(collider, UiText.PlaceUndo);
                row.Fill(collider);
                Recorded(collider);
            }
            Undo.SetCurrentGroupName(UiText.PlaceUndo);
            Undo.CollapseUndoOperations(group);
        }

        public static void Reset(IEnumerable<PartRow> rows)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            foreach (PartRow row in rows.Where(row => row.CanReset))
            {
                Undo.RecordObject(row.Collider, UiText.ResetUndo);
                row.Shape.WriteTo(row.Collider);
                Recorded(row.Collider);
            }
            Undo.SetCurrentGroupName(UiText.ResetUndo);
            Undo.CollapseUndoOperations(group);
        }

        public static void SetGlobal(PartRow row, bool isGlobal)
        {
            if (!PartRow.CanChange(row.Collider)) return;
            Undo.RecordObject(row.Collider, UiText.Global);
            row.Collider.IsGlobal = isGlobal;
            Recorded(row.Collider);
        }

        private static void Recorded(YaspCollider collider)
        {
            if (PrefabUtility.IsPartOfPrefabInstance(collider)) PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
        }
    }
}
