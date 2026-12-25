using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // What the jobs of one block need of GlobalColliders.
    public struct GlobalData
    {
        // Shared by all blocks. One for each collider.
        [ReadOnly] public NativeArray<ColliderSettings> Settings;
        [ReadOnly] public NativeArray<GlobalPose> Poses;

        // Their places, in the order in which they push.
        [ReadOnly] public NativeArray<int> Sorted;

        // See UpdateGlobalsJob.FindBounds. In the order of Sorted, because all of them are looked at one after the other.
        [ReadOnly] public NativeArray<float4> Bounds;
        public int Count;

        // The IDs of those that a chain leaves out, one chain after the other.
        [ReadOnly] public NativeArray<int> Ignored;

        // One for each chain, at ChainRecord.Index. The last one is for the whole block.
        [NativeDisableParallelForRestriction] public NativeArray<GlobalReach> Reach;

        // The colliders that can be touched in this frame, as bits in the order of Sorted. First those of the whole block, then those of one
        // chain after the other. Nothing of this is needed after the frame.
        [NativeDisableParallelForRestriction] public NativeArray<uint> Near;

        // Empty outside of IslandJob.Execute. See GlobalPlaces.
        internal GlobalPlaces Places;
    }

    // Which global colliders a chain looks at, or the whole block.
    public struct GlobalReach
    {
        // Set between frames. Places in GlobalData.Ignored.
        public int FirstIgnored;
        public int IgnoredCount;

        // Place in GlobalData.Near.
        public int FirstNear;

        // For this frame. All colliders that reach into this sphere are in its part of Near. In the world, not relative to the origin.
        public float3 Center;
        public float Radius;

        // Of the current step. See ChainStep.
        public float Moment;

        private byte _isOn;
        private byte _isStill;

        public bool IsOn
        {
            readonly get => _isOn != 0;
            set => _isOn = value ? (byte)1 : (byte)0;
        }

        // Only for the whole block: colliders are already where they go when the frame starts. See SimBlock.IgnoreMovement.
        public bool IsStill
        {
            readonly get => _isStill != 0;
            set => _isStill = value ? (byte)1 : (byte)0;
        }
    }

    // The part of a block that has to do with global colliders.
    internal sealed class BlockGlobals : IDisposable
    {
        private const int kBits = 32;

        // Jobs need arrays that exist, also if nobody uses them.
        private readonly GlobalColliders _none = new GlobalColliders(0);
        private GlobalPlaces _noPlaces = new GlobalPlaces
        {
            Colliders = new NativeArray<PlacedCollider>(0, Allocator.Persistent),
            Known = new NativeArray<uint2>(0, Allocator.Persistent)
        };

        private readonly int _chains;
        private readonly int[][] _ignored;
        private NativeArray<int> _allIgnored = new NativeArray<int>(0, Allocator.Persistent);
        private NativeArray<uint> _near = new NativeArray<uint>(0, Allocator.Persistent);
        private NativeArray<GlobalReach> _reach;
        private bool _ignoredChanged;

        public BlockGlobals(int chains)
        {
            _chains = chains;
            _ignored = new int[chains][];
            _reach = new NativeArray<GlobalReach>(chains + 1, Allocator.Persistent);
        }

        // Null: none.
        public GlobalColliders Shared { get; set; }

        public void SetChain(int chain, bool isOn, IEnumerable<int> ignored)
        {
            GlobalReach reach = _reach[chain];
            reach.IsOn = isOn;
            _reach[chain] = reach;
            _ignored[chain] = ignored == null ? Array.Empty<int>() : new List<int>(ignored).ToArray();
            _ignoredChanged = true;
        }

        // For the next frame.
        public GlobalData Prepare()
        {
            if (_ignoredChanged) JoinIgnored();
            GlobalColliders shared = Shared ?? _none;
            int words = (shared.Capacity + kBits - 1) / kBits;
            if (words * (_chains + 1) > _near.Length) MakeRoom(words);
            var data = new GlobalData { Ignored = _allIgnored, Reach = _reach, Near = _near, Places = _noPlaces };
            shared.Share(ref data);
            return data;
        }

        public void Dispose()
        {
            _none.Dispose();
            GlobalCollision.EndPlaces(_noPlaces);
            _allIgnored.Dispose();
            _near.Dispose();
            _reach.Dispose();
        }

        private void MakeRoom(int words)
        {
            _near.Dispose();
            _near = new NativeArray<uint>(words * (_chains + 1), Allocator.Persistent);
            for (int i = 0; i < _chains; i++)
            {
                GlobalReach reach = _reach[i];
                reach.FirstNear = (i + 1) * words;
                _reach[i] = reach;
            }
        }

        private void JoinIgnored()
        {
            _ignoredChanged = false;
            var all = new List<int>();
            for (int i = 0; i < _chains; i++)
            {
                GlobalReach reach = _reach[i];
                reach.FirstIgnored = all.Count;
                reach.IgnoredCount = _ignored[i]?.Length ?? 0;
                if (_ignored[i] != null) all.AddRange(_ignored[i]);
                _reach[i] = reach;
            }
            _allIgnored.Dispose();
            _allIgnored = new NativeArray<int>(all.ToArray(), Allocator.Persistent);
        }
    }

    public sealed partial class SimBlock
    {
        private readonly BlockGlobals _globals;

        // The global colliders around this block, from its next frame on. Null: none. Whoever made them also disposes them.
        public GlobalColliders Globals
        {
            get => _globals.Shared;
            set
            {
                Complete();
                _globals.Shared = value;
            }
        }

        // Whether the chain collides with global colliders. It doesn't until this is called. Ignored: the IDs of those that it leaves out,
        // such as those that are in its list anyway, and those that hang from its own bones.
        public void SetChainGlobals(int chain, bool isOn, IEnumerable<int> ignored = null)
        {
            Complete();
            _globals.SetChain(chain, isOn, ignored);
        }
    }
}
