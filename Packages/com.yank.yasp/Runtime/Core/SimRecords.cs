using System;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // The same information as SimDescription, in the form that jobs read.
    // No bool fields: an array of structs with one can't be copied to native memory in every .NET version.

    [Flags]
    public enum NodeFlags : byte
    {
        None = 0,

        // The world pose comes from outside. See NodeDescription.
        WorldInput = 1,

        // Has no scene object.
        Virtual = 2,

        // A chain or constraint controls it, so its local pose has to go back to the scene.
        Written = 4
    }

    // Nodes are sorted depth first: a parent comes before its children, and everything below a node is the range from the
    // node itself to SubtreeEnd.
    public struct NodeRecord
    {
        public int Parent;
        public int SubtreeEnd;

        public NodeFlags Flags;

        // By a constraint that is active.
        public PoseParts Constrained;

        // Those of them that go back to the animated pose in every frame: by a constraint with ConstraintOptions.TargetIsAnimated.
        public PoseParts Blended;

        public readonly bool Has(NodeFlags flag) => (Flags & flag) != 0;
    }

    public struct ChainRecord
    {
        // Its own place in SimData.Chains, for what there is one of for each chain, like GlobalData.Reach.
        internal int Index;

        public int FirstJoint;
        public int JointCount;
        public int FirstCollider;
        public int ColliderCount;

        // See ChainDescription. -1 if there is none.
        public int LocomotionNode;

        private byte _active;
        private byte _advanced;
        private byte _bonesAreAnimated;
        private byte _onlyLocomotion;
        private byte _ignoresJumps;
        private byte _isGrabbed;
        private byte _paused;
        private byte _hasBase;
        private byte _rootMoves;

        // See ChainMotion.
        public float GrabFollow;

        // See SimBlock.SetWind.
        public ChainWind Wind;

        public bool Active
        {
            readonly get => _active != 0;
            set => _active = value ? (byte)1 : (byte)0;
        }

        // See ChainMotion for these.
        public bool Advanced
        {
            readonly get => _advanced != 0;
            set => _advanced = value ? (byte)1 : (byte)0;
        }

        public bool BonesAreAnimated
        {
            readonly get => _bonesAreAnimated != 0;
            set => _bonesAreAnimated = value ? (byte)1 : (byte)0;
        }

        public bool OnlyLocomotion
        {
            readonly get => _onlyLocomotion != 0;
            set => _onlyLocomotion = value ? (byte)1 : (byte)0;
        }

        // See SimBlock.SetChainIgnoresJumps.
        public bool IgnoresJumps
        {
            readonly get => _ignoresJumps != 0;
            set => _ignoresJumps = value ? (byte)1 : (byte)0;
        }

        // See SimBlock.SetMovementBase. Base is relative to the origin of the block, and BaseNode is the node that was given there.
        public WorldPose Base;
        public int BaseNode;

        // The highest node that rides on the base: the base, or the top of the character. Everything below it rides along.
        public int CarriedFrom;

        public bool HasBase
        {
            readonly get => _hasBase != 0;
            set => _hasBase = value ? (byte)1 : (byte)0;
        }

        // See SimBlock.SetChainPaused.
        public bool Paused
        {
            readonly get => _paused != 0;
            set => _paused = value ? (byte)1 : (byte)0;
        }

        // See SimBlock.SetRootMoves.
        public bool RootMoves
        {
            readonly get => _rootMoves != 0;
            set => _rootMoves = value ? (byte)1 : (byte)0;
        }

        // Any of its joints: see SimData.Grabs.
        public bool IsGrabbed
        {
            readonly get => _isGrabbed != 0;
            set => _isGrabbed = value ? (byte)1 : (byte)0;
        }
    }

    // One point of a chain. The joints of a chain are next to each other, in the order of their nodes.
    public struct JointRecord
    {
        public int Node;

        // Index of the joint it hangs from, or -1 for the first one.
        public int Parent;

        // Index of the joint that its bone goes to. -1: it has no bone, so it doesn't turn.
        public int End;

        // Index of another joint that the bone of the parent goes to. The bone ends in the middle of all of them. -1: no more.
        public int NextEnd;
    }

    public struct ConstraintRecord
    {
        public ConstraintKind Kind;
        public int Target;
        public int FirstSource;
        public int SourceCount;

        // -1 if there is none.
        public int UpNode;

        // Only with UpLate, see SourceRecord.
        public int UpLateChain;

        public float Weight;
        public ConstraintSettings Settings;
        private byte _active;
        private byte _upLate;
        private byte _hasEmptySources;
        private byte _followsItself;

        public bool Active
        {
            readonly get => _active != 0;
            set => _active = value ? (byte)1 : (byte)0;
        }

        // The same as Late of a source, for UpNode.
        public bool UpLate
        {
            readonly get => _upLate != 0;
            set => _upLate = value ? (byte)1 : (byte)0;
        }

        // It moves one of its sources or its up node, as that is the target or below it. Only one that counts, see SimLayout.Sort.
        public bool FollowsItself
        {
            readonly get => _followsItself != 0;
            set => _followsItself = value ? (byte)1 : (byte)0;
        }

        // What it changes.
        public readonly PoseParts Parts
        {
            get
            {
                switch (Kind)
                {
                    case ConstraintKind.Position: return PoseParts.Position;
                    case ConstraintKind.Scale: return PoseParts.Scale;
                    case ConstraintKind.Parent: return PoseParts.Position | PoseParts.Rotation;
                    default: return PoseParts.Rotation;
                }
            }
        }

        public readonly bool TargetIsAnimated => Settings.Has(ConstraintOptions.TargetIsAnimated);

        // Whether it does anything to its target. Without any weight, the animation stays as it is.
        internal readonly bool Moves => Active && !(Weight == 0f && TargetIsAnimated && !Settings.Has(ConstraintOptions.HoldInWorld));

        // Whether it makes a difference to the target where the sources are, as far as they have a weight themselves.
        internal readonly bool Reads => Active && Weight != 0f && !Settings.Has(ConstraintOptions.HoldInWorld);

        internal readonly bool UsesUpNode =>
            (Kind == ConstraintKind.Aim || Kind == ConstraintKind.LookAt) && (Settings.UpMode == UpMode.NodeRotation || Settings.UpMode == UpMode.TowardNode);

        // Whether it makes no difference to the order of tasks which of the two it is.
        internal readonly bool IsOrderedLike(in ConstraintRecord other) =>
            Active == other.Active && Moves == other.Moves && Reads == other.Reads && UsesUpNode == other.UsesUpNode;

        // See ConstraintDescription.
        public bool HasEmptySources
        {
            readonly get => _hasEmptySources != 0;
            set => _hasEmptySources = value ? (byte)1 : (byte)0;
        }
    }

    public struct SourceRecord
    {
        public int Node;
        public float Weight;

        // As in the description. SimData.SourceOffsets has the one to use.
        public RigidTransform Offset;

        // Only with Late: the root of the highest chain that moves the node afterwards. -1 if only constraints do.
        public int LateChain;
        private byte _late;

        // The constraint itself or a task that runs later moves the node, so World isn't final yet. See ConstraintRules.ReadPose.
        // Only in loops.
        public bool Late
        {
            readonly get => _late != 0;
            set => _late = value ? (byte)1 : (byte)0;
        }
    }

    // A collider in the list of a chain. Index is its place in Colliders.
    public struct ChainColliderRecord
    {
        public int Index;
        private byte _late;

        // The chain itself or a task that runs later moves the collider, so World isn't final yet. See ChainStep.ColliderWorld.
        // Only in loops.
        public bool Late
        {
            readonly get => _late != 0;
            set => _late = value ? (byte)1 : (byte)0;
        }
    }

    public struct ColliderRecord
    {
        public int Node;
        public ColliderSettings Settings;
        private byte _active;

        // Chains skip it otherwise.
        public bool Active
        {
            readonly get => _active != 0;
            set => _active = value ? (byte)1 : (byte)0;
        }
    }

    public enum TaskKind : byte
    {
        Chain,
        Constraint
    }

    // One chain or constraint to run. Index is its place in Chains or Constraints.
    public struct SimTask
    {
        public TaskKind Kind;
        public int Index;
    }

    // Tasks that run one after the other. Different islands can run at the same time.
    public struct Island
    {
        public int FirstTask;
        public int TaskCount;
    }
}
