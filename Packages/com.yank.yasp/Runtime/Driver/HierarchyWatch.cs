using System;
using System.Collections.Generic;
using UnityEngine;

namespace YanK.Yasp
{
    // Notices when objects are added, removed or get another parent. Unity only tells that to components on the objects themselves.
    //
    // Every frame it checks the parents of the bones, because their poses would be wrong below another one, and how many objects
    // there are below each root, which is one number. Only when that changes is everything looked at. What is left is moving other
    // objects within a character, also into a chain. A few objects are checked every frame, so that is found in half a second.
    //
    // While nothing is switched on, nobody needs the poses of the bones, so they are only among those few.
    internal sealed class HierarchyWatch
    {
        private const int kMinChecksPerFrame = 4;
        private const int kFramesForAll = 30;

        private struct Root
        {
            public Transform Object;
            public int Count;
        }

        private struct Bone
        {
            public Transform Object;
            public Transform Parent;
        }

        private struct Entry
        {
            public Transform Object;
            public Transform Parent;

            // -1 if new children don't matter.
            public int ChildCount;

            public readonly bool IsSame =>
                Object != null && ReferenceEquals(Object.parent, Parent) && (ChildCount < 0 || Object.childCount == ChildCount);
        }

        private readonly Dictionary<Transform, int> _places = new Dictionary<Transform, int>();
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Root> _roots = new List<Root>();
        private readonly List<Bone> _bones = new List<Bone>();
        private int _next;

        // Also everything above it.
        public void Add(Transform obj, bool withChildren)
        {
            if (!_places.TryGetValue(obj, out int place))
            {
                for (Transform t = obj; t != null && !_places.ContainsKey(t); t = t.parent)
                {
                    Transform parent = t.parent;
                    _places.Add(t, _entries.Count);
                    _entries.Add(new Entry { Object = t, Parent = parent, ChildCount = -1 });
                    if (parent == null) _roots.Add(new Root { Object = t, Count = t.hierarchyCount });
                }
                place = _places[obj];
            }
            if (!withChildren) return;
            Entry entry = _entries[place];
            entry.ChildCount = obj.childCount;
            _entries[place] = entry;
        }

        // Once for each object whose pose comes from the one above it.
        public void AddBone(Transform obj)
        {
            Add(obj, false);
            _bones.Add(new Bone { Object = obj, Parent = obj.parent });
        }

        // Idle: nothing below the roots is switched on.
        public bool FindsChange(bool isIdle = false)
        {
            bool all = false;
            for (int i = 0; i < _roots.Count; i++)
            {
                Root root = _roots[i];
                if (root.Object == null) return true;
                int count = root.Object.hierarchyCount;
                if (count == root.Count) continue;
                root.Count = count;
                _roots[i] = root;
                all = true;
            }

            // The bones are among the entries.
            if (!all && !isIdle && FindsMovedBone()) return true;
            int few = Mathf.Min(Mathf.Max(kMinChecksPerFrame, _entries.Count / kFramesForAll + 1), _entries.Count);
            for (int checks = all ? _entries.Count : few; checks > 0; checks--)
            {
                _next = (_next + 1) % _entries.Count;
                if (!_entries[_next].IsSame) return true;
            }
            return false;
        }

        // Asking every bone whether it still exists would take nearly as long as asking for its parent. That already throws for one that was
        // destroyed: the first of these in the editor, and the second one in a build.
        private bool FindsMovedBone()
        {
            try
            {
                return HasMovedBone();
            }
            catch (MissingReferenceException)
            {
                return true;
            }
            catch (NullReferenceException)
            {
                return true;
            }
        }

        private bool HasMovedBone()
        {
            for (int i = 0; i < _bones.Count; i++)
            {
                Bone bone = _bones[i];
                if (!ReferenceEquals(bone.Object.parent, bone.Parent)) return true;
            }
            return false;
        }
    }
}
