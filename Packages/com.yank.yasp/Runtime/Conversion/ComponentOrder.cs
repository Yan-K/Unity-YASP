using System.Collections.Generic;
using UnityEngine;

namespace YanK.Yasp
{
    // From the top of the hierarchy down, and from the top of the Inspector down for components of the same object. This way the
    // result doesn't depend on which component was enabled or loaded first.
    internal static class ComponentOrder
    {
        private struct Entry
        {
            public YaspComponent Component;

            // Sibling index of every object from the top down to the component, then the place in the Inspector.
            public List<int> Path;

            public int Added;
        }

        // Leaves out duplicates and components that don't exist any more.
        public static List<YaspComponent> Sort(IEnumerable<YaspComponent> components)
        {
            var entries = new List<Entry>();
            var seen = new HashSet<YaspComponent>();
            var onObject = new List<YaspComponent>();
            foreach (YaspComponent component in components)
            {
                if (component == null || !seen.Add(component)) continue;
                var path = new List<int>();
                for (Transform t = component.transform; t != null; t = t.parent) path.Add(t.GetSiblingIndex());
                path.Reverse();
                component.GetComponents(onObject);
                entries.Add(new Entry { Component = component, Path = path, Added = entries.Count });
                // Below every child, which has 0 or more here.
                path.Add(onObject.IndexOf(component) - onObject.Count);
            }

            // List.Sort can swap equal entries. Two scenes can have the same paths.
            entries.Sort((a, b) =>
            {
                int result = Compare(a.Path, b.Path);
                return result != 0 ? result : a.Added.CompareTo(b.Added);
            });
            var sorted = new List<YaspComponent>(entries.Count);
            foreach (Entry entry in entries) sorted.Add(entry.Component);
            return sorted;
        }

        private static int Compare(List<int> a, List<int> b)
        {
            for (int i = 0; i < a.Count && i < b.Count; i++)
                if (a[i] != b[i]) return a[i].CompareTo(b[i]);
            return a.Count.CompareTo(b.Count);
        }
    }
}
