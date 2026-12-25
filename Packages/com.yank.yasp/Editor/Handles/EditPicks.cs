using System;
using System.Collections.Generic;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // The kinds of components that Edit YASP shows.
    [Flags]
    internal enum EditKinds
    {
        None = 0,
        Chains = 1,
        Colliders = 2,
        Constraints = 4,
        All = Chains | Colliders | Constraints
    }

    // What Edit YASP works on: the components of one character. The one that was clicked last shows its handles, and the others have
    // dots to click. Before anything is clicked, and after the selection was changed somewhere else, the selected ones show their
    // handles. The character is the one of the selection, and stays while nothing is selected.
    internal sealed class EditPicks
    {
        private readonly List<YaspComponent> _found = new List<YaspComponent>();

        public Transform Character { get; private set; }

        // Clicked in the Scene view. Null: the selection says which ones show their handles.
        public YaspComponent Picked { get; private set; }

        // Those that show their handles.
        public List<YaspComponent> Current { get; } = new List<YaspComponent>();

        // Those that show dots to click. Not the current ones, which have their handles there.
        public List<YaspComponent> Others { get; } = new List<YaspComponent>();

        // Whether the character has anything to edit, also while that kind isn't shown.
        public bool HasAny { get; private set; }

        // Whether the component has anything that its handles can change.
        public static bool CanEdit(YaspComponent component) =>
            component != null && !component.IsFromNewerVersion && component.Subject != null &&
            ((component.hideFlags | component.gameObject.hideFlags) & HideFlags.NotEditable) == 0;

        public static bool IsShown(YaspComponent component, EditKinds kinds) => component switch
        {
            YaspChain _ => (kinds & EditKinds.Chains) != 0,
            YaspCollider _ => (kinds & EditKinds.Colliders) != 0,
            YaspConstraint _ => (kinds & EditKinds.Constraints) != 0,
            _ => false
        };

        // For a character that was chosen in another way than by selecting it. Null keeps the one that it has.
        public void SetCharacter(Transform character)
        {
            if (character == null || character == Character) return;
            Character = character;
            Picked = null;
        }

        // Character: the one of the selection, null when nothing is selected. With Sync Selection, clicking a component selects it, so a
        // selection without the clicked one was made somewhere else, and gets the handles again.
        public void SelectionChanged(Transform character, IReadOnlyList<GameObject> selected, bool syncSelection)
        {
            SetCharacter(character);
            if (syncSelection && Picked != null && !Contains(selected, Picked.gameObject)) Picked = null;
        }

        public void Pick(YaspComponent component) => Picked = component;

        // Finds them again, as anything in the scene can change from one event to the next.
        public void Find(IReadOnlyList<GameObject> selected, EditKinds kinds)
        {
            Current.Clear();
            Others.Clear();
            HasAny = false;
            if (Character == null) return;
            if (Picked == null || !Picked.transform.IsChildOf(Character)) Picked = null;
            bool isPicked = Picked != null && Picked.gameObject.activeInHierarchy && IsShown(Picked, kinds) && CanEdit(Picked);
            Character.GetComponentsInChildren(true, _found);
            foreach (YaspComponent component in _found)
            {
                // Only those of objects that are shown in the scene.
                if (!component.gameObject.activeInHierarchy || !IsShown(component, EditKinds.All) || !CanEdit(component)) continue;
                HasAny = true;
                if (!IsShown(component, kinds)) continue;
                bool isCurrent = isPicked ? ReferenceEquals(component, Picked) : Contains(selected, component.gameObject);
                (isCurrent ? Current : Others).Add(component);
            }
            _found.Clear();
        }

        private static bool Contains(IReadOnlyList<GameObject> objects, GameObject obj)
        {
            for (int i = 0; i < objects.Count; i++)
                if (ReferenceEquals(objects[i], obj)) return true;
            return false;
        }
    }
}
