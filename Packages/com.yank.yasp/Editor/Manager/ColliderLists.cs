using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Changes the Colliders of several chains at once, in one Undo step and with prefab overrides, as the Inspector of each chain
    // would. The other entries stay as they are, also those whose collider was deleted.
    internal static class ColliderLists
    {
        private const string kColliders = "colliders";

        // Adds the colliders that each chain doesn't have yet, at the end.
        public static void Add(IEnumerable<YaspChain> chains, IReadOnlyList<YaspCollider> colliders)
        {
            Change(UiText.AddCollider, chains, (chain, list) =>
            {
                foreach (YaspCollider collider in colliders)
                {
                    if (collider == null || chain.Colliders.Contains(collider)) continue;
                    int index = list.arraySize;
                    list.arraySize = index + 1;
                    list.GetArrayElementAtIndex(index).objectReferenceValue = collider;
                }
            });
        }

        // Takes out every entry that removes says, read from the list of the chain itself.
        public static void Remove(IEnumerable<YaspChain> chains, Func<YaspCollider, bool> removes)
        {
            Change(UiText.RemoveCollider, chains, (chain, list) =>
            {
                for (int i = chain.Colliders.Count - 1; i >= 0; i--)
                {
                    if (!removes(chain.Colliders[i]) || i >= list.arraySize) continue;
                    int size = list.arraySize;
                    list.DeleteArrayElementAtIndex(i);
                    // Older versions only clear an entry that has an object the first time.
                    if (list.arraySize == size) list.DeleteArrayElementAtIndex(i);
                }
            });
        }

        // What Add to Chains offers for these colliders: All Chains, then each chain of their characters and of the root object of the
        // window. Ticked: it has every one of them already. changed: called after one was chosen.
        public static List<MenuChoice> ChainChoices(IReadOnlyList<YaspCollider> colliders, Transform rootObject, Action changed)
        {
            bool HasAll(YaspChain chain) => colliders.All(chain.Colliders.Contains);
            Action AddTo(params YaspChain[] chains) => () =>
            {
                Add(chains, colliders);
                changed();
            };
            List<YaspChain> offered = ListScope.Around<YaspChain>(colliders, rootObject, out Transform root);
            List<string> names = ListRules.MenuNames(offered, root);
            YaspChain[] lacking = offered.Where(chain => !HasAll(chain)).ToArray();
            var choices = new List<MenuChoice> { new MenuChoice(UiText.AllChains, offered.Count > 0 && lacking.Length == 0, lacking.Length > 0 ? AddTo(lacking) : null) };
            if (offered.Count > 0) choices.Add(MenuChoice.Line);
            for (int i = 0; i < offered.Count; i++)
            {
                bool hasAll = HasAll(offered[i]);
                choices.Add(new MenuChoice(names[i], hasAll, hasAll ? null : AddTo(offered[i])));
            }
            return choices;
        }

        private static void Change(string name, IEnumerable<YaspChain> chains, Action<YaspChain, SerializedProperty> change)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            foreach (YaspChain chain in ListRules.Changeable(chains))
            {
                using var serialized = new SerializedObject(chain);
                change(chain, serialized.FindProperty(kColliders));
                serialized.ApplyModifiedProperties();
            }
            Undo.SetCurrentGroupName(name);
            Undo.CollapseUndoOperations(group);
        }
    }
}
