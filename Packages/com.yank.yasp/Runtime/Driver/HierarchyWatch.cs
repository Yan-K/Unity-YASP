using System;
using System.Collections.Generic;
using UnityEngine;

namespace YanK.Yasp
{
    // Notices when objects are added, removed or get another parent. Unity only tells that to components on the objects themselves.
    //
    // Every frame it checks how many objects there are below each root, which is one number. Only when that changes is everything looked
    // at. What is left is moving objects within a character, also bones: asking each of them for its parent takes too long with many
    // characters. A few objects are checked every frame, so that is found in half a second.
    internal sealed class HierarchyWatch
    {
        // After this many calls of FindsChange, every object was looked at.
        public const int kFramesForAll = 30;
        private const int kMinChecksPerFrame = 4;

        private struct Root
        {
            public Transform Object;
            public int Count;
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

        public bool FindsChange()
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

            int few = Mathf.Min(Mathf.Max(kMinChecksPerFrame, _entries.Count / kFramesForAll + 1), _entries.Count);
            for (int checks = all ? _entries.Count : few; checks > 0; checks--)
            {
                _next = (_next + 1) % _entries.Count;
                if (!_entries[_next].IsSame) return true;
            }
            return false;
        }
    }
}
