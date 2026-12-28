using System;
using System.Collections.Generic;
using UnityEngine;

namespace YanK.Yasp
{
    // Notices when objects are added, removed or get another parent. Unity only tells that to components on the objects themselves.
    //
    // Every frame it checks how many objects there are below each root, which is one number. Only when that changes is everything looked
    // at. So an object that moves within a character isn't found until something is added or removed there. Asking each of them for its parent
    // in every frame takes too long, and characters hardly ever do that while they are simulated. Known limits says so.
    internal sealed class HierarchyWatch
    {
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
            bool hasOtherCount = false;
            for (int i = 0; i < _roots.Count; i++)
            {
                Root root = _roots[i];
                if (root.Object == null) return true;
                int count = root.Object.hierarchyCount;
                if (count == root.Count) continue;
                root.Count = count;
                _roots[i] = root;
                hasOtherCount = true;
            }
            if (!hasOtherCount) return false;
            foreach (Entry entry in _entries)
                if (!entry.IsSame) return true;
            return false;
        }
    }
}
