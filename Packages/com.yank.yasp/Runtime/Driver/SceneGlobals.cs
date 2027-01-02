using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    // The global colliders of the scene, once for all blocks. Adding, removing or switching one doesn't change any block.
    //
    // Those that no component moves are read from the scene, so they count where they are in this frame. The others get their place from
    // the block that moves them, see LiveBlock.ShareGlobals.
    internal sealed class SceneGlobals : IDisposable
    {
        // Objects for each batch. Reading is too quick to be worth a thread for only a few.
        private const int kReadBatch = 64;

        private const int kMinChecksPerFrame = 4;
        private const int kFramesForAll = 30;

        private sealed class Entry
        {
            public YaspCollider Component;
            public Transform Subject;

            // When it was added.
            public Transform Parent;
            public Transform Top;

            public ColliderFields Fields;
            public RotationReader Rotation;
            public LastWritten<ColliderSettings> Settings;
        }

        // In the order of Colliders.
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly Dictionary<YaspCollider, int> _places = new Dictionary<YaspCollider, int>();
        private TransformAccessArray _transforms;
        private bool _hasTransforms;
        private int _next;

        public int Count => _entries.Count;

        // Null before the first one.
        public GlobalColliders Colliders { get; private set; }

        public bool Contains(YaspCollider collider) => _places.ContainsKey(collider);

        // Only one that can be used, and that isn't in here yet.
        public void Add(YaspCollider collider)
        {
            Transform subject = collider.Subject;
            Colliders ??= new GlobalColliders();
            _places.Add(collider, Colliders.Add(HashOf(subject.name)));
            _entries.Add(new Entry { Component = collider, Subject = subject, Parent = subject.parent, Top = subject.root });
            ForgetTransforms();
        }

        // Also one that was destroyed, or isn't in here.
        public void Remove(YaspCollider collider)
        {
            if (!_places.TryGetValue(collider, out int place)) return;
            Colliders.RemoveAt(place);
            Entry last = _entries[_entries.Count - 1];
            _entries[place] = last;
            _places[last.Component] = place;
            _entries.RemoveAt(_entries.Count - 1);
            _places.Remove(collider);
            ForgetTransforms();
        }

        // For SimBlock.SetChainGlobals. False if it isn't in here.
        public bool TryGetId(YaspCollider collider, out int id)
        {
            bool isKnown = _places.TryGetValue(collider, out int place);
            id = isKnown ? Colliders.IdAt(place) : 0;
            return isKnown;
        }

        // Those that move with something below an object at the top of a scene.
        public void FindIn(Transform top, List<YaspCollider> result)
        {
            foreach (Entry entry in _entries)
                if (ReferenceEquals(entry.Top, top) && entry.Subject != null) result.Add(entry.Component);
        }

        // Whether the component is on this object, or moves with it.
        public bool Uses(Transform obj) => _entries.Exists(entry => entry.Component != null && (entry.Component.transform == obj || entry.Subject == obj));

        // Components only hear it when their own object moves in the hierarchy, and not when the one that was assigned to them does. So a few
        // are checked in every frame, and it is found in half a second.
        public void FindMoved(List<YaspCollider> result)
        {
            int checks = Mathf.Min(Mathf.Max(kMinChecksPerFrame, _entries.Count / kFramesForAll + 1), _entries.Count);
            for (; checks > 0; checks--)
            {
                _next = (_next + 1) % _entries.Count;
                Entry entry = _entries[_next];
                if (entry.Subject == null || !ReferenceEquals(entry.Subject.parent, entry.Parent) || !ReferenceEquals(entry.Subject.root, entry.Top))
                    result.Add(entry.Component);
            }
        }

        // Before every frame, as nothing tells when an animation changes the shape of a collider.
        public void TakeSettings()
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry entry = _entries[i];
                if (!entry.Component.TakeFields(ref entry.Fields)) continue;
                ColliderSettings settings = SceneDescriptionBuilder.ReadCollider(entry.Component, ref entry.Rotation);
                if (entry.Settings.Changes(settings)) Colliders.SetSettings(i, settings);
            }
        }

        // Where it was at the end of the last frame, instead of where it is in the scene. Null: nobody knows, so nothing touches it.
        public void SetLastPose(YaspCollider collider, WorldPose? pose)
        {
            if (!_places.TryGetValue(collider, out int place)) return;
            if (pose is WorldPose known) Colliders.SetPose(place, known, false);
            else Colliders.Hide(place);
        }

        // After SetLastPose. Returns when the colliders are ready for the simulations. Read: when the scene can be written to again.
        public JobHandle ScheduleRead(out JobHandle read)
        {
            if (!_hasTransforms)
            {
                var transforms = new Transform[_entries.Count];
                for (int i = 0; i < transforms.Length; i++) transforms[i] = _entries[i].Subject;
                _transforms = new TransformAccessArray(transforms);
                _hasTransforms = true;
            }
            read = new ReadGlobalsJob { Inputs = Colliders.Inputs }.ScheduleReadOnly(_transforms, kReadBatch);
            return Colliders.ScheduleUpdate(read);
        }

        // Can be used again after this.
        public void Dispose()
        {
            ForgetTransforms();
            Colliders?.Dispose();
            Colliders = null;
            _entries.Clear();
            _places.Clear();
        }

        private void ForgetTransforms()
        {
            if (_hasTransforms) _transforms.Dispose();
            _hasTransforms = false;
        }

        // See GlobalColliders.Add. The same in every run, which string.GetHashCode isn't.
        internal static uint HashOf(string name)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (char letter in name) hash = (hash ^ letter) * 16777619;
                return hash;
            }
        }
    }

    [BurstCompile]
    internal struct ReadGlobalsJob : IJobParallelForTransform
    {
        [NativeDisableParallelForRestriction] public NativeArray<GlobalInput> Inputs;

        public void Execute(int index, TransformAccess transform)
        {
            // Its place comes from a block.
            if (Inputs[index].Kind != GlobalInputKind.None) return;
            if (!transform.isValid)
            {
                Inputs[index] = new GlobalInput { Kind = GlobalInputKind.Gone };
                return;
            }
            WorldPose pose = WorldPose.FromMatrix(transform.localToWorldMatrix, math.normalizesafe(transform.rotation, quaternion.identity));
            Inputs[index] = new GlobalInput { Pose = pose, Kind = GlobalInputKind.Moves };
        }
    }
}
