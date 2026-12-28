using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    internal enum PartState
    {
        // No collider yet.
        None,

        // The collider has the size and place that Body Setup would give it.
        Placed,

        // The collider is there, but somebody changed it, or made it.
        Adjusted
    }

    // What the user chose, for each part. Unset means what Body Setup suggests.
    internal enum Choice : byte
    {
        Unset = 0,
        On = 1,
        Off = 2
    }

    // One line of the list of parts.
    internal sealed class PartRow
    {
        public BodyPart Part;
        public Transform Bone;
        public BodyShape Shape;

        // The collider on the bone that belongs to this part, null when there is none.
        public YaspCollider Collider;

        public PartState State;
        public bool IsWanted;
        public bool IsGlobal;

        public bool IsMissingBone => Bone == null;

        // Has no size, although it has a bone, because nothing comes after it.
        public bool HasNoLength => Bone != null && !Shape.IsValid;

        public bool IsToPlace => IsWanted && Collider == null && Bone != null && Shape.IsValid;

        public bool IsToRemove => !IsWanted && Collider != null && CanChange(Collider);

        public bool CanReset => State == PartState.Adjusted && Shape.IsValid && CanChange(Collider);

        // What Place does with the collider it adds.
        public void Fill(YaspCollider collider)
        {
            Shape.WriteTo(collider);
            collider.IsGlobal = IsGlobal;
        }

        // Not when a newer version of YASP saved it, or when it is locked.
        public static bool CanChange(YaspComponent component) =>
            component != null && !component.IsFromNewerVersion && ((component.hideFlags | component.gameObject.hideFlags) & HideFlags.NotEditable) == 0;
    }

    internal static class PartRows
    {
        // The colliders that are there now and stay there with Place.
        public static List<YaspCollider> Staying(IEnumerable<PartRow> rows) =>
            rows.Where(row => row.Collider != null && !row.IsToRemove).Select(row => row.Collider).ToList();

        // colliders: all of the character. wanted and global: one choice for each part.
        public static List<PartRow> Build(BodyBones bones, IReadOnlyList<BodyShape> shapes, IEnumerable<YaspCollider> colliders,
            IReadOnlyList<Choice> wanted, IReadOnlyList<Choice> global)
        {
            var rows = BodyParts.All.Select(part => new PartRow { Part = part, Bone = bones[part], Shape = shapes[(int)part] }).ToList();
            var free = new List<YaspCollider>(colliders.Where(c => c != null).Distinct());

            // The ones that are exactly what Body Setup would place come first, so that two parts on the same bone each find their own.
            foreach (PartRow row in rows)
            {
                if (row.Bone == null) continue;
                YaspCollider exact = free.FirstOrDefault(c => c.Subject == row.Bone && row.Shape.Matches(c));
                if (exact == null) continue;
                row.Collider = exact;
                row.State = PartState.Placed;
                free.Remove(exact);
            }
            // Then any other one on the bone, preferring one on the bone itself with the same shape.
            foreach (PartRow row in rows)
            {
                if (row.Bone == null || row.Collider != null) continue;
                YaspCollider other = free.Where(c => c.Subject == row.Bone)
                    .OrderBy(c => c.gameObject == row.Bone.gameObject ? 0 : 1).ThenBy(c => row.Shape.IsValid && c.Shape == row.Shape.Shape ? 0 : 1)
                    .FirstOrDefault();
                if (other == null) continue;
                row.Collider = other;
                row.State = PartState.Adjusted;
                free.Remove(other);
            }

            Choice WantOf(PartRow row) => (int)row.Part < wanted.Count ? wanted[(int)row.Part] : Choice.Unset;
            // An adjusted one doesn't say which part it is for. So a part that isn't wanted leaves it to one on the same bone that has none,
            // instead of removing it.
            foreach (PartRow row in rows)
            {
                if (row.State != PartState.Adjusted || WantOf(row) != Choice.Off) continue;
                PartRow other = rows.FirstOrDefault(r => r.Bone == row.Bone && r.Collider == null && WantOf(r) != Choice.Off);
                if (other == null) continue;
                (other.Collider, other.State) = (row.Collider, row.State);
                (row.Collider, row.State) = (null, PartState.None);
            }

            // A list that Body Setup placed in before starts with only what is there. A new one with every part.
            bool hasPlaced = rows.Any(row => row.State == PartState.Placed);
            foreach (PartRow row in rows)
            {
                int i = (int)row.Part;
                Choice want = WantOf(row), globally = i < global.Count ? global[i] : Choice.Unset;
                row.IsWanted = want == Choice.Unset ? row.Collider != null || !hasPlaced : want == Choice.On;
                row.IsGlobal = row.Collider != null ? row.Collider.IsGlobal : globally == Choice.Unset ? BodyParts.IsGlobalByDefault(row.Part) : globally == Choice.On;
            }
            return rows;
        }
    }
}
