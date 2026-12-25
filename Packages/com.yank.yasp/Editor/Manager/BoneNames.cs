using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Finds the bones of a character that isn't a Humanoid by their names, like "LeftUpLeg", "upper_arm.L" or "Bip001 L Thigh". Only
    // fills in what is still missing. When several names fit, the one closest to the root wins.
    internal static class BoneNames
    {
        // Bones that only go along with another one, or aren't a part of the body.
        private static readonly string[] kSkipped =
        {
            "twist", "roll", "end", "nub", "top", "tip", "ik", "pole", "target", "helper", "ctrl", "control", "skirt", "hair", "sleeve",
            "breast", "bust", "tail", "socket", "dummy", "adjust", "thumb", "index", "middle", "ring", "pinky", "little", "finger",
            "shoulder", "clavicle", "collar"
        };

        private static readonly string[] kLeft = { "l", "left", "lft", "lt" };
        private static readonly string[] kRight = { "r", "right", "rgt", "rt" };

        private sealed class Candidate
        {
            public Transform Bone;
            public HashSet<string> Words;
            public Side Side;
            public int Depth;

            public bool Has(params string[] words) => words.Any(Words.Contains);
        }

        public static void Fill(BodyBones bones, Transform root)
        {
            var all = new List<Candidate>();
            Collect(root, 0, all);
            // Shallow first, so that the first one that fits is the one closest to the root.
            all = all.OrderBy(c => c.Depth).ToList();

            Set(bones, BodyPart.Head, First(all, Side.Middle, c => c.Has("head")));
            Transform neck = First(all, Side.Middle, c => c.Has("neck"));
            if (bones[Landmark.Neck] == null) bones[Landmark.Neck] = neck;
            foreach (Side side in new[] { Side.Left, Side.Right })
            {
                Transform upper = Set(bones, BodyParts.Of(PartKind.UpperArm, side), First(all, side, IsUpperArm));
                Transform forearm = Set(bones, BodyParts.Of(PartKind.Forearm, side), First(all, side, IsForearm, upper));
                Set(bones, BodyParts.Of(PartKind.Hand, side), First(all, side, c => c.Has("hand", "wrist"), forearm));

                Transform thigh = First(all, side, c => c.Has("thigh", "upleg", "upperleg") || c.Has("leg") && c.Has("up", "upper"));
                // "Leg" alone is the thigh when something of the leg comes after it, and the calf otherwise.
                thigh ??= First(all, side, c => IsLegAlone(c) && HasBelow(all, c, other => IsLegAlone(other) || IsCalf(other) || IsFoot(other)));
                thigh = Set(bones, BodyParts.Of(PartKind.Thigh, side), thigh);
                Transform calf = First(all, side, IsCalf, thigh) ?? (thigh != null ? First(all, side, IsLegAlone, thigh) : null);
                calf = Set(bones, BodyParts.Of(PartKind.Calf, side), calf);
                Landmark foot = side == Side.Left ? Landmark.LeftFoot : Landmark.RightFoot;
                if (bones[foot] == null) bones[foot] = First(all, side, IsFoot, calf);
            }

            // Where the arms and the legs meet, if the names don't say it.
            Transform chest = First(all, Side.Middle, c => c.Has("chest") && !c.Has("upper")) ?? First(all, Side.Middle, c => c.Has("chest"));
            if (chest == null)
            {
                chest = Meeting(bones[BodyPart.LeftUpperArm], bones[BodyPart.RightUpperArm]);
                // Some put the shoulders below the neck.
                if (chest != null && (chest == neck || Words(chest.name).Contains("neck"))) chest = chest.parent;
            }
            Set(bones, BodyPart.Chest, chest != root ? chest : null);
            Transform hips = First(all, Side.Middle, c => c.Has("hips", "hip", "pelvis")) ?? Meeting(bones[BodyPart.LeftThigh], bones[BodyPart.RightThigh]);
            Set(bones, BodyPart.Hips, hips != root ? hips : null);
        }

        // Lower case, split where a name changes from small to capital letters, from letters to digits, and at anything else. Numbers
        // alone are left out.
        public static string[] Words(string name)
        {
            var words = new List<string>();
            var word = new StringBuilder();
            char last = '\0';
            foreach (char c in name)
            {
                if (!char.IsLetterOrDigit(c))
                {
                    Add();
                    last = c;
                    continue;
                }
                if (word.Length > 0)
                {
                    if (char.IsUpper(c) && char.IsLower(last) || char.IsDigit(c) != char.IsDigit(last)) Add();
                    // "LUpperArm": the last capital starts the next word.
                    else if (char.IsLower(c) && char.IsUpper(last) && word.Length > 1)
                    {
                        word.Length--;
                        Add();
                        word.Append(last);
                    }
                }
                word.Append(c);
                last = c;
            }
            Add();
            return words.ToArray();

            void Add()
            {
                string text = word.ToString().ToLowerInvariant();
                word.Clear();
                if (text.Length > 0 && !char.IsDigit(text[0])) words.Add(text);
            }
        }

        private static void Collect(Transform parent, int depth, List<Candidate> all)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                Collect(child, depth + 1, all);
                // A mesh can be called Head too.
                if (child.TryGetComponent(out Renderer _)) continue;
                var words = new HashSet<string>(Words(child.name));
                if (words.Overlaps(kSkipped)) continue;
                bool left = words.Overlaps(kLeft), right = words.Overlaps(kRight);
                all.Add(new Candidate { Bone = child, Words = words, Depth = depth, Side = left == right ? Side.Middle : left ? Side.Left : Side.Right });
            }
        }

        private static bool IsUpperArm(Candidate c) =>
            c.Has("upperarm") || c.Has("arm") && c.Has("upper") || c.Has("arm") && !c.Has("fore", "lower", "low");

        private static bool IsForearm(Candidate c) => c.Has("forearm", "lowerarm", "elbow") || c.Has("arm") && c.Has("fore", "lower", "low");

        private static bool IsCalf(Candidate c) => c.Has("calf", "shin", "knee", "lowerleg") || c.Has("leg") && c.Has("lower", "low");

        private static bool IsLegAlone(Candidate c) => c.Has("leg") && !c.Has("up", "upper", "lower", "low");

        private static bool IsFoot(Candidate c) => c.Has("foot", "ankle");

        private static bool HasBelow(List<Candidate> all, Candidate above, System.Func<Candidate, bool> fits) =>
            all.Any(c => c != above && c.Bone.IsChildOf(above.Bone) && fits(c));

        // The shallowest one on this side, below the other bone when there is one.
        private static Transform First(List<Candidate> all, Side side, System.Func<Candidate, bool> fits, Transform below = null)
        {
            foreach (Candidate c in all)
                if (c.Side == side && (below == null || c.Bone != below && c.Bone.IsChildOf(below)) && fits(c)) return c.Bone;
            return null;
        }

        // Keeps what the Avatar already said.
        private static Transform Set(BodyBones bones, BodyPart part, Transform bone)
        {
            if (bones[part] == null) bones[part] = bone;
            return bones[part];
        }

        private static Transform Meeting(Transform a, Transform b)
        {
            if (a == null || b == null) return null;
            for (Transform t = a.parent; t != null; t = t.parent)
                if (b.IsChildOf(t)) return t;
            return null;
        }
    }
}
