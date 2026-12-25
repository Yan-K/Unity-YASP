using System.Collections.Generic;
using UnityEngine;

namespace YanK.Yasp
{
    // Which characters have to be simulated together: those where a constraint of one follows something that YASP moves in the other one, or a
    // chain has it in its Colliders. In one block everything waits for what it needs, so nothing is a frame late, and nobody sees the pose
    // from before the simulation.
    //
    // Global colliders don't count, or all characters of a scene would be in one block. Something that only an Animator or a script moves
    // doesn't either, as it is already in its place when the simulation starts.
    internal static class SceneLinks
    {
        // Again whenever the members of the root, or what they use, have changed.
        public static void Find(SceneRoot root)
        {
            root.Controlled.Clear();
            root.Links.Clear();
            foreach (Member member in root.Members)
            {
                root.Controlled.Add(member.Component.Subject);
                if (member.Component is YaspChain chain)
                {
                    foreach (YaspCollider collider in chain.Colliders)
                        if (collider != null) Add(root, collider.Subject);
                }
                else if (member.Component is YaspConstraint constraint)
                {
                    for (int i = 0; i < constraint.SourceCount; i++) Add(root, constraint.ReadSource(i).Transform);
                    Add(root, constraint.UpReference);
                }
            }
        }

        // Gives all roots the right group, after Find. New groups need a new block. False if every root still has the same one.
        public static bool Group(List<SceneRoot> roots)
        {
            if (!roots.Exists(root => root.Links.Count > 0 || root.Group.Roots.Count > 1)) return false;
            Dictionary<SceneRoot, HashSet<SceneRoot>> linked = FindLinked(roots);
            var seen = new HashSet<SceneRoot>();
            bool changed = false;
            foreach (SceneRoot first in roots)
            {
                if (!seen.Add(first)) continue;
                var group = new List<SceneRoot> { first };
                for (int i = 0; i < group.Count; i++)
                {
                    if (!linked.TryGetValue(group[i], out HashSet<SceneRoot> others)) continue;
                    foreach (SceneRoot other in others)
                        if (seen.Add(other)) group.Add(other);
                }
                if (first.Group.Roots.Count == group.Count && group.TrueForAll(root => root.Group == first.Group)) continue;
                var created = new SceneGroup(group.ToArray());
                foreach (SceneRoot root in group) root.Group = created;
                changed = true;
            }
            return changed;
        }

        private static void Add(SceneRoot root, Transform obj)
        {
            if (obj != null && !ReferenceEquals(obj.root, root.Object)) root.Links.Add(obj);
        }

        // In both directions, as they need the same block either way.
        private static Dictionary<SceneRoot, HashSet<SceneRoot>> FindLinked(List<SceneRoot> roots)
        {
            var rootOf = new Dictionary<Transform, SceneRoot>();
            foreach (SceneRoot root in roots) rootOf.Add(root.Object, root);
            var linked = new Dictionary<SceneRoot, HashSet<SceneRoot>>();
            foreach (SceneRoot root in roots)
            {
                foreach (Transform obj in root.Links)
                {
                    if (obj == null || !rootOf.TryGetValue(obj.root, out SceneRoot other) || other == root || !Moves(other, obj)) continue;
                    Link(linked, root, other);
                    Link(linked, other, root);
                }
            }
            return linked;
        }

        private static void Link(Dictionary<SceneRoot, HashSet<SceneRoot>> linked, SceneRoot from, SceneRoot to)
        {
            if (!linked.TryGetValue(from, out HashSet<SceneRoot> others)) linked.Add(from, others = new HashSet<SceneRoot>());
            others.Add(to);
        }

        // Also by something that is switched off, as switching doesn't build anything again.
        private static bool Moves(SceneRoot root, Transform obj)
        {
            for (Transform t = obj; t != null; t = t.parent)
                if (root.Controlled.Contains(t)) return true;
            return false;
        }
    }
}
