using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    /// <summary>Base of the six constraints, which make an object follow others.</summary>
    public abstract class YaspConstraint : YaspComponent
    {
        private const int kDataVersion = 1;

        // Fields with NotKeyable, also inside, are not private: Unity 7 ignores it on private fields of base classes.
        [SerializeField, NotKeyable, Tooltip("The object that moves. None: this object")]
        private protected Transform constrainedObject;

        [SerializeField] private bool active = true;

        [SerializeField] private float weight = 1f;

        [SerializeField] private protected ConstraintSources sources;

        // Hidden because nothing reads it: moving an object never changes its rest pose or offsets. Saved anyway, so that converted
        // setups keep it until something does.
        [SerializeField, NotKeyable, HideInInspector]
        private protected bool locked = true;

        // The object that moved when Activate or Zero Offsets was clicked last, and then its sources. With others than these, one of them
        // has to be clicked again, which the Inspector shows. Nothing else reads it.
        [SerializeField, NotKeyable, HideInInspector]
        private List<Transform> activatedObjects = new List<Transform>();

        [SerializeField, NotKeyable, Tooltip("Blend with the animated pose instead of the rest pose")]
        private protected bool objectIsAnimated;

        [SerializeField, Tooltip("Compare the local poses of the sources and the object instead of their poses in the world")]
        private bool inLocalSpace;

        [SerializeField, Tooltip("Ignore the sources and stay where it is in the world")]
        private bool holdInWorld;

        [SerializeField, Tooltip("When Hold In World is switched off, change the offsets so that the object stays there")]
        private bool rebakeOnRelease;

        [SerializeField, Min(0f), Tooltip("Higher: follows more slowly. After this time it is about two thirds of the way there. 0: at once")]
        private float smoothingSeconds;

        private SourceList _sourceList;

        /// <summary>The object that moves. Null: the object of this component.</summary>
        public Transform ConstrainedObject
        {
            get => constrainedObject;
            set => SetReference(ref constrainedObject, value, ComponentChanges.References | ComponentChanges.Reset);
        }

        /// <summary>Whether the constraint does anything. Switching the component off does the same.</summary>
        public bool Active
        {
            get => active;
            set => Set(ref active, value);
        }

        /// <summary>
        /// How much of the result is used, usually from 0 to 1. The rest is the rest pose, or the animated pose with
        /// <see cref="ObjectIsAnimated"/>. Beyond 1 and below 0 it goes on in the same direction.
        /// </summary>
        public float Weight
        {
            get => weight;
            set => Set(ref weight, SettingRange.Limit(value));
        }

        /// <summary>What to follow. Changes to this list take effect. Animations can only change the first 16.</summary>
        public IList<ConstraintSource> Sources => _sourceList ??= new SourceList(this);

        /// <summary>
        /// Meant for whether the rest pose and the offsets are fixed. Nothing uses it yet: they never change when the object is moved.
        /// </summary>
        public bool Locked
        {
            get => locked;
            set => Set(ref locked, value);
        }

        /// <summary>
        /// Whether the object blends with its animated pose instead of its rest pose. Needed when anything else moves it and
        /// <see cref="Weight"/> isn't always 1.
        /// </summary>
        public bool ObjectIsAnimated
        {
            get => objectIsAnimated;
            set => Set(ref objectIsAnimated, value);
        }

        /// <summary>Whether the local poses of the sources and the object are used instead of their poses in the world.</summary>
        public bool InLocalSpace
        {
            get => inLocalSpace;
            set => Set(ref inLocalSpace, value);
        }

        /// <summary>Whether the object ignores its sources and stays where it is in the world.</summary>
        public bool HoldInWorld
        {
            get => holdInWorld;
            set => Set(ref holdInWorld, value);
        }

        /// <summary>Whether the offsets change when <see cref="HoldInWorld"/> is switched off, so that the object stays there.</summary>
        public bool RebakeOnRelease
        {
            get => rebakeOnRelease;
            set => Set(ref rebakeOnRelease, value);
        }

        /// <summary>
        /// How slowly the object follows the sources, in seconds. After this time it has gone about 63% of the way. 0: at once.
        /// </summary>
        public float SmoothingSeconds
        {
            get => smoothingSeconds;
            set => Set(ref smoothingSeconds, SettingRange.Limit(value, 0f));
        }

        internal abstract ConstraintKind Kind { get; }

        internal IReadOnlyList<Transform> ActivatedObjects => activatedObjects;

        // Something besides the sources whose pose is needed. Null if there is nothing.
        internal virtual Transform UpReference => null;

        internal override int CurrentDataVersion => kDataVersion;

        internal override Transform AssignedSubject => constrainedObject;

        internal override bool IsRunning => active && base.IsRunning;

        // For the simulation, every frame and without creating garbage. Never NaN or infinite, even if an animation wrote that.
        internal float ReadWeight() => SettingRange.Limit(weight);

        // Everything that ConstraintSettingsReader reads. As it is, so an animation can have written anything to it.
        internal virtual void CopyFields(ref ConstraintFields into)
        {
            into.Kind = Kind;
            into.InLocalSpace = inLocalSpace;
            into.HoldInWorld = holdInWorld;
            into.RebakeOnRelease = rebakeOnRelease;
            into.ObjectIsAnimated = objectIsAnimated;
            into.SmoothingSeconds = smoothingSeconds;
        }

        // Whether CopyFields would write the same again. For every frame: comparing single fields is by far the quickest way. NaN is never the
        // same, and -0 is the same as 0. Every field of CopyFields has to be in here, which SettingChangeTests checks.
        internal virtual bool HasFields(in ConstraintFields last) =>
            inLocalSpace == last.InLocalSpace && holdInWorld == last.HoldInWorld && rebakeOnRelease == last.RebakeOnRelease &&
            objectIsAnimated == last.ObjectIsAnimated && smoothingSeconds == last.SmoothingSeconds;

        private protected static bool IsSame(in Vector3 a, in Vector3 b) => a.x == b.x && a.y == b.y && a.z == b.z;

        private protected static bool IsSame(in AxisMask a, in AxisMask b) => a.X == b.X && a.Y == b.Y && a.Z == b.Z;

        internal int SourceCount => sources.Count;

        internal ConstraintSource ReadSource(int index)
        {
            ConstraintSource source = GetSource(index);
            source.LimitValues();
            return source;
        }

        // As it is, so an animation can have written anything to it.
        internal ConstraintSource GetSource(int index) => ConstraintSources.Get(ref sources, index);

        // Whether GetSource would return the same again, without copying it. NaN is never the same.
        internal bool HasSource(int index, in ConstraintSource last) => ConstraintSources.IsSame(ref sources, index, last);

        private protected override void LimitValues()
        {
            weight = SettingRange.Limit(weight);
            smoothingSeconds = SettingRange.Limit(smoothingSeconds, 0f);
            ConstraintSources.LimitValues(ref sources);
        }

        private protected override void ListReferences(List<object> references)
        {
            references.Add(Subject);
            references.Add(UpReference);
            for (int i = 0; i < sources.Count; i++) references.Add(ConstraintSources.Get(ref sources, i).Transform);
        }

        // The sources live in the fields of the component. This makes them look like any other list.
        private sealed class SourceList : IList<ConstraintSource>, IReadOnlyList<ConstraintSource>
        {
            private readonly YaspConstraint _owner;

            public SourceList(YaspConstraint owner) => _owner = owner;

            public int Count => _owner.sources.Count;

            public bool IsReadOnly => _owner.IsFromNewerVersion;

            public ConstraintSource this[int index]
            {
                get => ConstraintSources.Get(ref _owner.sources, index);
                set
                {
                    bool same = ConstraintSource.IsSameObject(this[index].Transform, value.Transform);
                    _owner.Change(same ? ComponentChanges.Settings : ComponentChanges.References);
                    ConstraintSources.Set(ref _owner.sources, index, value);
                }
            }

            public void Add(ConstraintSource item) => Insert(Count, item);

            public void Insert(int index, ConstraintSource item) => Edit(list => list.Insert(index, item));

            public void RemoveAt(int index) => Edit(list => list.RemoveAt(index));

            public bool Remove(ConstraintSource item)
            {
                int index = IndexOf(item);
                if (index >= 0) RemoveAt(index);
                return index >= 0;
            }

            public void Clear() => Edit(list => list.Clear());

            public int IndexOf(ConstraintSource item) => ToList().IndexOf(item);

            public bool Contains(ConstraintSource item) => IndexOf(item) >= 0;

            public void CopyTo(ConstraintSource[] array, int arrayIndex) => ToList().CopyTo(array, arrayIndex);

            public IEnumerator<ConstraintSource> GetEnumerator()
            {
                for (int i = 0; i < Count; i++) yield return this[i];
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            private void Edit(Action<List<ConstraintSource>> edit)
            {
                List<ConstraintSource> list = ToList();
                edit(list);
                _owner.Change(ComponentChanges.References);
                ConstraintSources.SetAll(ref _owner.sources, list);
            }

            // The constructor of List would call CopyTo, which comes back here.
            private List<ConstraintSource> ToList()
            {
                var list = new List<ConstraintSource>(Count + 1);
                for (int i = 0; i < Count; i++) list.Add(this[i]);
                return list;
            }
        }
    }
}
