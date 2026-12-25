using System.Collections.Generic;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Everything a simulation is built from, as plain data. All references are indices into these lists.
    // Changing it later has no effect on simulations that were already built.
    public sealed class SimDescription
    {
        public readonly List<NodeDescription> Nodes = new List<NodeDescription>();
        public readonly List<ChainDescription> Chains = new List<ChainDescription>();
        public readonly List<ConstraintDescription> Constraints = new List<ConstraintDescription>();
        public readonly List<ColliderDescription> Colliders = new List<ColliderDescription>();
    }

    // A simulation needs every node that can move and every node between those, so it can work out the world itself.
    public sealed class NodeDescription
    {
        // -1: the local pose is relative to the world.
        public int Parent = -1;

        public LocalPose Rest = LocalPose.Identity;

        // The world pose comes from outside every frame, for a parent that nothing in the simulation moves.
        // Such a node has no parent here, and no chain or constraint can write to it. In local space, a constraint uses this pose for it.
        public bool WorldInput;

        // Has no scene object. For the point at the end of a chain's last bone.
        public bool Virtual;
    }

    // One root bone with everything below it that moves along.
    public sealed class ChainDescription
    {
        // In any order. All of them are below the same one.
        public readonly List<int> Nodes = new List<int>();

        public readonly List<int> Colliders = new List<int>();

        public BranchTurn BranchTurn;

        // The node whose place tells where the whole character is, for ChainMotion.OnlyLocomotion. At or above the parent of the root.
        // -1: it stays in place.
        public int LocomotionNode = -1;

        // Null: no forces at all.
        public ChainMotion Motion;

        // Place in the Inspector, for chains that control the same object. Constraints always run before them.
        public int Order;

        public bool Active = true;
    }

    // Where the bone of a joint goes when several joints hang from it.
    public enum BranchTurn : byte
    {
        // There is none, so the joint doesn't turn.
        None,

        // The first one in ChainDescription.Nodes.
        FirstChild,

        // The middle of all of them.
        Average
    }

    public enum ConstraintKind : byte
    {
        Position,
        Rotation,
        Scale,
        Parent,
        Aim,
        LookAt
    }

    public sealed class ConstraintDescription
    {
        public ConstraintKind Kind;
        public int Target;
        public readonly List<SourceDescription> Sources = new List<SourceDescription>();

        // The list that the user sees also has places without an object. Without any source, the target then goes to its rest pose.
        // With an empty list it is left alone.
        public bool HasEmptySources;

        // Usually from 0 to 1.
        public float Weight = 1f;

        // What up is defined by, for the kinds that turn toward their sources. -1: no node.
        public int UpNode = -1;

        public ConstraintSettings Settings = ConstraintSettings.Default;

        // Place in the Inspector, for components that control the same object.
        public int Order;

        public bool Active = true;
    }

    public struct SourceDescription
    {
        public int Node;

        // 0 or more.
        public float Weight;

        // Where the target is in the space of the source, without its scale. Only for parent constraints.
        public RigidTransform Offset;

        public SourceDescription(int node, float weight = 1f) : this(node, weight, RigidTransform.identity)
        {
        }

        public SourceDescription(int node, float weight, RigidTransform offset)
        {
            Node = node;
            Weight = weight;
            Offset = offset;
        }
    }

    public sealed class ColliderDescription
    {
        public int Node;
        public ColliderSettings Settings;
        public bool Active = true;
    }
}
