using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;

namespace YanK.Yasp
{
    /// <summary>Base of all YASP components. They only hold settings: <see cref="YaspSimulation"/> does the work.</summary>
    public abstract class YaspComponent : MonoBehaviour, IVersionedData
    {
        // Set in the constructor, so that only saved data can have an older version.
        // Not private: Unity 7 ignores NotKeyable on private fields of base classes.
        [SerializeField, HideInInspector, NotKeyable] private protected int dataVersion;

        // What the component referred to when OnValidate last ran. Null before that.
        private List<object> _references;

        private ComponentChanges _changes;

        private protected YaspComponent() => dataVersion = CurrentDataVersion;

        /// <summary>
        /// Whether a newer version of YASP saved this component. It isn't simulated then, and its settings can't be changed, so that
        /// nothing in it gets lost.
        /// </summary>
        public bool IsFromNewerVersion => dataVersion > CurrentDataVersion;

        internal abstract int CurrentDataVersion { get; }

        // As set by the user: the root of a chain, the constrained object of a constraint, the object a collider moves with.
        internal abstract Transform AssignedSubject { get; }

        // Falls back to the own object only if nothing was assigned. If the assigned one is gone this is null: simulating the
        // wrong bones would be worse than none.
        internal Transform Subject
        {
            get
            {
                Transform assigned = AssignedSubject;
                if (assigned != null) return assigned;
                return Compat.IsMissing(assigned) ? null : transform;
            }
        }

        // isActiveAndEnabled depends on whether the scene is playing.
        internal virtual bool IsRunning => enabled && gameObject.activeInHierarchy;

        int IVersionedData.DataVersion
        {
            get => dataVersion;
            set => dataVersion = value;
        }

        int IVersionedData.CurrentDataVersion => CurrentDataVersion;

        // Settings that can be animated count as changed every time, as nothing tells when an animation writes to them.
        private protected virtual ComponentChanges AlwaysChanged => ComponentChanges.Settings;

        internal ComponentChanges TakeChanges()
        {
            ComponentChanges changes = _changes | AlwaysChanged;
            _changes = ComponentChanges.None;
            return changes;
        }

        // Brings values into range that didn't come through a property.
        private protected abstract void LimitValues();

        // Everything that needs a new block when it changes.
        private protected abstract void ListReferences(List<object> references);

        // For every property that changes a setting. Throws if that isn't possible.
        private protected void Change(ComponentChanges changes = ComponentChanges.Settings)
        {
            if (IsFromNewerVersion) throw new InvalidOperationException($"{name} was saved by a newer version of YASP, so it can't be changed.");
            _changes |= changes;
        }

        private protected void Set<T>(ref T field, T value)
        {
            Change();
            field = value;
        }

        // Doesn't start anything again when a script keeps setting the same value.
        private protected void SetReference<T>(ref T field, T value, ComponentChanges changes)
        {
            // Unity says that a destroyed object equals null, but clearing a lost reference is a change.
            if (typeof(T).IsValueType ? EqualityComparer<T>.Default.Equals(field, value) : ReferenceEquals(field, value)) return;
            Change(changes);
            field = value;
        }

        // Keeps its own copy of the list.
        private protected void SetReferences<T>(List<T> field, IReadOnlyList<T> value, ComponentChanges changes)
        {
            Change(changes);
            var copy = value == null ? new List<T>() : new List<T>(value);
            field.Clear();
            field.AddRange(copy);
        }

        private protected void Request(ComponentChanges changes) => _changes |= changes;

        private void OnEnable() => YaspSimulation.StartDriver().Enabled(this);

        private void OnDisable() => YaspSimulation.Driver?.Disabled(this);

        private void OnDestroy() => YaspSimulation.Driver?.Destroyed(this);

        private void OnTransformParentChanged() => _changes |= ComponentChanges.References;

        // Only in the editor: after loading, and after any edit, undo or prefab update. It doesn't say what changed.
        private void OnValidate()
        {
            if (IsFromNewerVersion) return;
            LimitValues();

            var references = new List<object>();
            ListReferences(references);
            _changes |= ComponentChanges.Settings;
            // The first time nobody knows whether they are new.
            if (_references == null) _changes |= ComponentChanges.References | ComponentChanges.Reset;
            else if (!IsSame(_references, references)) _changes |= ComponentChanges.References;
            _references = references;
        }

        private static bool IsSame(List<object> a, List<object> b)
        {
            if (a == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!Equals(a[i], b[i])) return false;
            return true;
        }
    }
}
