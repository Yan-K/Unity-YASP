using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Which rows of a list are selected: a click selects one, Ctrl or Cmd adds or takes away one, Shift all from the one clicked before.
    // The arrow keys go on from the one clicked last.
    // Selected rows that a search or a filter hides stay selected.
    internal sealed class RowPicks<T> where T : class
    {
        private readonly List<T> _picked = new List<T>();
        // Where a range begins, and the row that was clicked last or that the arrow keys went to.
        private T _anchor, _last;

        // In the order they were picked.
        public IReadOnlyList<T> Picked => _picked;

        public int Count => _picked.Count;

        public T Last => _last;

        public bool Contains(T item) => _picked.Contains(item);

        // What a change of one row is for: a selected one takes the other selected ones along, also those that a search hides.
        public IReadOnlyList<T> With(T item) => Contains(item) ? _picked.ToArray() : new[] { item };

        // shown: the rows in the order the list shows them. toggle: Ctrl or Cmd was held. range: Shift.
        public void Click(IReadOnlyList<T> shown, T clicked, bool toggle, bool range)
        {
            _last = clicked;
            int from = range && _anchor != null ? IndexOf(shown, _anchor) : -1, to = IndexOf(shown, clicked);
            if (from >= 0 && to >= 0)
            {
                if (!toggle) _picked.Clear();
                for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++)
                    if (!_picked.Contains(shown[i])) _picked.Add(shown[i]);
                return;
            }
            if (toggle)
            {
                if (!_picked.Remove(clicked)) _picked.Add(clicked);
            }
            else
            {
                _picked.Clear();
                _picked.Add(clicked);
            }
            _anchor = clicked;
        }

        // What the arrow keys do: a click on the row below the last one, or above it with -1 as step, and with Shift held for range. At
        // the ends it stays there. Without a last row that shows, it starts at the first row, or at the last one upward.
        public void Move(IReadOnlyList<T> shown, int step, bool range)
        {
            if (shown.Count == 0) return;
            int from = _last != null ? IndexOf(shown, _last) : -1;
            int to = from < 0 ? step > 0 ? 0 : shown.Count - 1 : Math.Max(0, Math.Min(shown.Count - 1, from + step));
            Click(shown, shown[to], false, range);
        }

        // Every row that shows, and no other one. The last one stays where it is.
        public void SelectAll(IReadOnlyList<T> shown)
        {
            if (shown.Count == 0) return;
            _picked.Clear();
            _picked.AddRange(shown);
            if (_anchor == null || IndexOf(shown, _anchor) < 0) _anchor = shown[0];
            if (_last == null || IndexOf(shown, _last) < 0) _last = _anchor;
        }

        // Picked in another way, for example in the Hierarchy.
        public void Set(IEnumerable<T> items)
        {
            _picked.Clear();
            foreach (T item in items)
                if (item != null && !_picked.Contains(item)) _picked.Add(item);
            _anchor = _picked.Count > 0 ? _picked[0] : null;
            _last = _picked.Count > 0 ? _picked[_picked.Count - 1] : null;
        }

        // Only those that are still there. Whether anything changed.
        public bool Keep(Func<T, bool> isThere)
        {
            int removed = _picked.RemoveAll(item => !isThere(item));
            if (_anchor != null && !isThere(_anchor)) _anchor = null;
            if (_last != null && !isThere(_last)) _last = null;
            return removed > 0;
        }

        private static int IndexOf(IReadOnlyList<T> items, T item)
        {
            for (int i = 0; i < items.Count; i++)
                if (ReferenceEquals(items[i], item)) return i;
            return -1;
        }
    }

    // One item of a menu of the lists. Do: null when it can't be chosen. A line between items has no name.
    internal readonly struct MenuChoice
    {
        public readonly string Name;
        public readonly bool IsOn;
        public readonly Action Do;

        public MenuChoice(string name, bool isOn, Action go)
        {
            Name = name;
            IsOn = isOn;
            Do = go;
        }

        public static MenuChoice Line => default;

        public bool IsLine => Name == null;

        public override string ToString() => IsLine ? "---" : $"{Name}{(IsOn ? " ✓" : "")}{(Do == null ? " (off)" : "")}";
    }

    // Whether what a row of a list shows does anything now. The others: it is switched off, or it isn't, but its object or one above
    // is, or Active of a constraint, or a newer version of YASP saved it.
    internal enum RowState { On, Off, ObjectOff, ActiveOff, NewerVersion }

    // Where the lists of YASP Manager put the list: on the left of the Inspector in a wide window and on top of it in a narrow one, or
    // always on top, or always on the left.
    internal enum ListPlace { Auto, Top, Left }

    // What the lists of YASP Manager show and offer, without showing anything.
    internal static class ListRules
    {
        // From this width of the window, Auto puts the list on the left: the list at its first width, the line beside it, and 455 px for
        // the Inspector, as wide as the narrow window of the look tests, which has room for every field.
        public const float WideWindow = 720f;

        // The list on the left is this wide at first, and at least LeastWidth. The Inspector beside it keeps at least InspectorLeast,
        // as long as the window has room for both.
        public const float StartWidth = 260f, LeastWidth = 160f, InspectorLeast = 300f;

        // width: of the page, NaN when it isn't known yet.
        public static bool IsOnLeft(ListPlace place, float width) => place == ListPlace.Left || place == ListPlace.Auto && width >= WideWindow;

        // How wide the list on the left is when the user wants it this wide. page: the width of the page, NaN when it isn't known yet.
        // line: the width of the line between the list and the Inspector.
        public static float WidthOnLeft(float wanted, float page, float line)
        {
            float most = float.IsNaN(page) ? wanted : Math.Min(wanted, page - line - InspectorLeast);
            return Math.Max(LeastWidth, most);
        }

        // The objects between root and the object of the component, without both: "Armature/Hips/Spine". All the way to the top of the
        // scene when it isn't below root.
        public static string PathOf(Transform transform, Transform root)
        {
            if (transform == null || transform == root) return string.Empty;
            bool isBelow = root != null && transform.IsChildOf(root);
            var names = new List<string>();
            for (Transform t = transform.parent; t != null && !(isBelow && t == root); t = t.parent) names.Add(t.name);
            names.Reverse();
            return string.Join("/", names);
        }

        public static RowState StateOf(Component component)
        {
            if (component is Behaviour { enabled: false }) return RowState.Off;
            if (component is IVersionedData data && data.DataVersion > data.CurrentDataVersion) return RowState.NewerVersion;
            // Unity says that nothing in a prefab file is active.
            for (Transform t = component.transform; t != null; t = t.parent)
                if (!t.gameObject.activeSelf) return RowState.ObjectOff;
            return component is YaspConstraint { Active: false } ? RowState.ActiveOff : RowState.On;
        }

        // Every word of the search is in one of the texts, whatever the case of its letters.
        public static bool Matches(string search, params string[] texts)
        {
            if (string.IsNullOrWhiteSpace(search)) return true;
            foreach (string word in search.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
                if (!texts.Any(text => text != null && text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)) return false;
            return true;
        }

        // The texts of menu items for components: the name of each object. Those with the same name also say what tells them apart: where
        // they are, then the shape of colliders, then the object that they are for. Those that still look the same are numbered in the order
        // of the Hierarchy and the Inspector.
        public static List<string> MenuNames<T>(IReadOnlyList<T> items, Transform root) where T : YaspComponent
        {
            var details = new string[items.Count];
            string NameOf(int i) => UiText.WithPath(items[i].name, details[i]);
            void Add(int i, string detail) => details[i] = string.IsNullOrEmpty(details[i]) ? detail : $"{details[i]}, {detail}";
            List<int[]> Same() => Enumerable.Range(0, items.Count).GroupBy(NameOf).Select(same => same.ToArray()).Where(same => same.Length > 1).ToList();

            foreach (Func<T, string> detailOf in new Func<T, string>[] { item => PathOf(item.transform, root), ShapeOf, SubjectOf })
                foreach (int[] same in Same())
                {
                    string[] texts = same.Select(i => detailOf(items[i])).ToArray();
                    if (texts.Distinct().Count() == 1) continue;
                    for (int k = 0; k < same.Length; k++)
                        if (texts[k].Length > 0) Add(same[k], texts[k]);
                }
            foreach (int[] same in Same())
            {
                List<T> order = same.Select(i => items[i].transform.root).Distinct().OrderBy(top => top.GetSiblingIndex())
                    .SelectMany(top => top.GetComponentsInChildren<T>(true)).ToList();
                int number = 0;
                foreach (int i in same.OrderBy(i => order.IndexOf(items[i])).ToArray()) Add(i, UiText.OneOf(++number, same.Length));
            }
            return Enumerable.Range(0, items.Count).Select(NameOf).ToList();
        }

        private static string ShapeOf(YaspComponent component) => component is YaspCollider collider ? UiText.Name(collider.Shape) : string.Empty;

        // Empty when it is for its own object.
        private static string SubjectOf(YaspComponent component)
        {
            Transform subject = component.Subject;
            return subject == null || subject == component.transform ? string.Empty : subject.name;
        }

        // The chains that a button for several of them changes. Those that a newer version of YASP saved and locked ones stay as they are.
        public static IEnumerable<YaspChain> Changeable(IEnumerable<YaspChain> chains) => chains.Where(chain => PartRow.CanChange(chain)).Distinct();

        // Whether every chain has the collider in its Colliders.
        public static bool AllHave(IEnumerable<YaspChain> chains, YaspCollider collider) => chains.All(chain => chain.Colliders.Contains(collider));

        // The colliders that one of the chains has, without the missing and empty ones, in the order of the first chain that has them.
        public static List<YaspCollider> Listed(IEnumerable<YaspChain> chains)
        {
            var listed = new List<YaspCollider>();
            foreach (YaspChain chain in chains)
                foreach (YaspCollider collider in chain.Colliders)
                    if (collider != null && !listed.Contains(collider)) listed.Add(collider);
            return listed;
        }

        // Whether one of the chains has an entry in its Colliders whose collider was deleted.
        public static bool HasMissing(IEnumerable<YaspChain> chains) => chains.Any(chain => chain.Colliders.Any(YanK.Yasp.Compat.IsMissing));

        // Whether one of the chains has an entry that was never filled in. In the editor that can be an object that only says it is null.
        public static bool HasEmpty(IEnumerable<YaspChain> chains) => chains.Any(chain => chain.Colliders.Any(IsEmpty));

        public static bool IsEmpty(YaspCollider collider) => collider == null && !YanK.Yasp.Compat.IsMissing(collider);

        // What a text says about the problems of a row.
        public static string Describe(IReadOnlyList<string> problems)
        {
            if (problems == null || problems.Count == 0) return null;
            var text = new StringBuilder();
            foreach (string problem in problems)
            {
                if (text.Length > 0) text.Append('\n');
                text.Append(problem);
            }
            return text.ToString();
        }
    }
}
