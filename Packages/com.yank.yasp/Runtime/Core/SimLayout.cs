using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Checks a description and turns it into records: nodes sorted depth first, and every reference pointing to the new place.
    // Chains, constraints and colliders keep their index.
    internal sealed class SimLayout
    {
        // Where each node of the description ended up.
        public readonly int[] NodeIndices;

        // Where each joint of the description ended up: ChainDescription.Nodes of all chains, one after the other.
        public readonly int[] JointIndices;

        public readonly NodeRecord[] Nodes;
        public readonly LocalPose[] Rest;
        public readonly ChainRecord[] Chains;
        public readonly JointRecord[] Joints;
        public readonly ChainColliderRecord[] ChainColliders;
        public readonly ConstraintRecord[] Constraints;
        public readonly SourceRecord[] Sources;
        public readonly ColliderRecord[] Colliders;
        public readonly SimTask[] Tasks;
        public readonly Island[] Islands;
        public readonly TaskLoop[] Loops;
        public readonly SharedNode[] SharedNodes;
        private readonly TaskGraph _graph;

        public SimLayout(SimDescription description)
        {
            NodeIndices = SortNodes(description.Nodes, out Nodes);
            Rest = new LocalPose[Nodes.Length];
            for (int i = 0; i < NodeIndices.Length; i++)
            {
                LocalPose rest = description.Nodes[i].Rest;
                if (!rest.IsFinite) throw new ArgumentException($"Node {i} has a rest pose with NaN or infinity.");
                Rest[NodeIndices[i]] = rest.Normalized;
            }

            Colliders = new ColliderRecord[description.Colliders.Count];
            for (int i = 0; i < Colliders.Length; i++)
                Colliders[i] = new ColliderRecord { Node = FindNode(description.Colliders[i].Node, "Collider", i), Active = description.Colliders[i].Active, Settings = description.Colliders[i].Settings };

            Chains = new ChainRecord[description.Chains.Count];
            var joints = new List<JointRecord>();
            var jointIndices = new List<int>();
            var chainColliders = new List<ChainColliderRecord>();
            for (int i = 0; i < Chains.Length; i++)
                Chains[i] = AddChain(description.Chains[i], i, joints, jointIndices, chainColliders);
            JointIndices = jointIndices.ToArray();
            Joints = joints.ToArray();
            for (int i = 0; i < Chains.Length; i++) AddBones(Chains[i], description.Chains[i].BranchTurn);
            ChainColliders = chainColliders.ToArray();

            Constraints = new ConstraintRecord[description.Constraints.Count];
            var sources = new List<SourceRecord>();
            for (int i = 0; i < Constraints.Length; i++)
                Constraints[i] = AddConstraint(description.Constraints[i], i, sources);
            Sources = sources.ToArray();

            _graph = new TaskGraph(this, description);
            Tasks = _graph.Tasks;
            Islands = _graph.Islands;
            Loops = _graph.Loops;
            SharedNodes = _graph.SharedNodes;
            MarkLateReads();
        }

        // Only with Loops. The order of Tasks for what is active in the records now and has a weight. See TaskGraph.Sort.
        public void Sort()
        {
            _graph.Sort();
            for (int i = 0; i < Sources.Length; i++) Sources[i].Late = false;
            for (int i = 0; i < Constraints.Length; i++)
            {
                Constraints[i].UpLate = false;
                Constraints[i].FollowsItself = FollowsItself(Constraints[i]);
            }
            for (int i = 0; i < ChainColliders.Length; i++) ChainColliders[i].Late = false;
            MarkLateReads();
        }

        private void MarkLateReads()
        {
            for (int i = 0; i < _graph.LateSources.Count; i++)
            {
                Sources[_graph.LateSources[i]].Late = true;
                Sources[_graph.LateSources[i]].LateChain = _graph.LateSourceChains[i];
            }
            for (int i = 0; i < _graph.LateUpNodes.Count; i++)
            {
                Constraints[_graph.LateUpNodes[i]].UpLate = true;
                Constraints[_graph.LateUpNodes[i]].UpLateChain = _graph.LateUpNodeChains[i];
            }
            foreach (int i in _graph.LateColliders) ChainColliders[i].Late = true;
        }

        private ChainRecord AddChain(ChainDescription chain, int index, List<JointRecord> joints, List<int> jointIndices, List<ChainColliderRecord> colliders)
        {
            if (chain.Nodes.Count == 0) throw new ArgumentException($"Chain {index} has no nodes.");
            if (chain.Motion != null && chain.Motion.Joints.Length != chain.Nodes.Count)
                throw new ArgumentException($"Chain {index} has {chain.Nodes.Count} nodes and settings for {chain.Motion.Joints.Length}.");
            var nodes = new int[chain.Nodes.Count];
            for (int i = 0; i < nodes.Length; i++) nodes[i] = FindWritableNode(chain.Nodes[i], "Chain", index);
            var unsorted = (int[])nodes.Clone();
            Array.Sort(nodes);
            foreach (int node in unsorted) jointIndices.Add(joints.Count + Array.BinarySearch(nodes, node));

            var record = new ChainRecord
            {
                Index = index,
                FirstJoint = joints.Count,
                JointCount = nodes.Length,
                FirstCollider = colliders.Count,
                ColliderCount = chain.Colliders.Count,
                LocomotionNode = chain.LocomotionNode == -1 ? -1 : FindNode(chain.LocomotionNode, "Chain", index),
                Active = chain.Active
            };
            for (int i = 0; i < nodes.Length; i++)
            {
                if (i > 0 && nodes[i] == nodes[i - 1]) throw new ArgumentException($"Chain {index} has the same node twice.");
                if (nodes[i] >= Nodes[nodes[0]].SubtreeEnd) throw new ArgumentException($"Chain {index} has nodes that aren't below one root.");

                // In depth-first order, the closest one above is the last one whose range still includes this node.
                int parent = joints.Count - 1;
                while (parent >= record.FirstJoint && nodes[i] >= Nodes[joints[parent].Node].SubtreeEnd) parent = joints[parent].Parent;
                joints.Add(new JointRecord { Node = nodes[i], Parent = i == 0 ? -1 : parent, End = -1, NextEnd = -1 });
                Nodes[nodes[i]].Flags |= NodeFlags.Written;
            }

            foreach (int collider in chain.Colliders)
            {
                if (collider < 0 || collider >= Colliders.Length) throw new ArgumentException($"Chain {index} refers to collider {collider}, which doesn't exist.");
                colliders.Add(new ChainColliderRecord { Index = collider });
            }
            return record;
        }

        // Every joint has at most one bone, which turns it (chain.md, N1 and N2). Whatever else hangs from the joint just moves along.
        private void AddBones(in ChainRecord chain, BranchTurn branchTurn)
        {
            int end = chain.FirstJoint + chain.JointCount;
            var below = new int[chain.JointCount];
            for (int i = chain.FirstJoint + 1; i < end; i++) below[Joints[i].Parent - chain.FirstJoint]++;

            // Backwards, so that the first one of the description is set last.
            for (int i = end - 1; i >= chain.FirstJoint; i--)
            {
                int joint = JointIndices[i];
                int parent = Joints[joint].Parent;
                if (parent < 0) continue;
                if (below[parent - chain.FirstJoint] > 1)
                {
                    if (branchTurn == BranchTurn.None) continue;
                    if (branchTurn == BranchTurn.Average) Joints[joint].NextEnd = Joints[parent].End;
                }
                Joints[parent].End = joint;
            }
        }

        private ConstraintRecord AddConstraint(ConstraintDescription constraint, int index, List<SourceRecord> sources)
        {
            int target = FindWritableNode(constraint.Target, "Constraint", index);
            Nodes[target].Flags |= NodeFlags.Written;
            var record = new ConstraintRecord
            {
                Kind = constraint.Kind,
                Target = target,
                FirstSource = sources.Count,
                SourceCount = constraint.Sources.Count,
                UpNode = constraint.UpNode == -1 ? -1 : FindNode(constraint.UpNode, "Constraint", index),
                Weight = constraint.Weight,
                Settings = constraint.Settings.Normalized,
                HasEmptySources = constraint.HasEmptySources,
                Active = constraint.Active
            };
            if (record.Active) Nodes[target].Constrained |= record.Parts;
            if (record.Active && record.TargetIsAnimated) Nodes[target].Blended |= record.Parts;
            record.FollowsItself = IsMovedBy(target, record.UpNode);
            foreach (SourceDescription source in constraint.Sources)
            {
                int node = FindNode(source.Node, "Constraint", index);
                record.FollowsItself |= IsMovedBy(target, node);
                sources.Add(new SourceRecord
                {
                    Node = node,
                    Weight = source.Weight,
                    Offset = new RigidTransform(math.normalizesafe(source.Offset.rot, quaternion.identity), source.Offset.pos)
                });
            }
            return record;
        }

        // With the sources that have a weight now.
        private bool FollowsItself(in ConstraintRecord constraint)
        {
            bool follows = constraint.UsesUpNode && IsMovedBy(constraint.Target, constraint.UpNode);
            for (int i = constraint.FirstSource; i < constraint.FirstSource + constraint.SourceCount; i++)
                follows |= Sources[i].Weight != 0f && IsMovedBy(constraint.Target, Sources[i].Node);
            return follows;
        }

        private bool IsMovedBy(int target, int node) => node >= target && node < Nodes[target].SubtreeEnd;

        private int FindNode(int node, string user, int index)
        {
            if (node < 0 || node >= NodeIndices.Length) throw new ArgumentException($"{user} {index} refers to node {node}, which doesn't exist.");
            return NodeIndices[node];
        }

        private int FindWritableNode(int node, string user, int index)
        {
            int found = FindNode(node, user, index);
            if (Nodes[found].Has(NodeFlags.WorldInput)) throw new ArgumentException($"{user} {index} controls node {node}, whose pose comes from outside.");
            return found;
        }

        private static int[] SortNodes(List<NodeDescription> nodes, out NodeRecord[] sorted)
        {
            // Children as linked lists. Going backwards leaves every list in the order of the description.
            int count = nodes.Count;
            var firstChild = new int[count];
            var nextSibling = new int[count];
            int firstRoot = -1;
            for (int i = 0; i < count; i++) firstChild[i] = -1;
            for (int i = count - 1; i >= 0; i--)
            {
                int parent = nodes[i].Parent;
                if (parent < -1 || parent >= count) throw new ArgumentException($"Node {i} has parent {parent}, which doesn't exist.");
                if (parent >= 0 && nodes[i].WorldInput) throw new ArgumentException($"Node {i} gets its world pose from outside, so it can't have a parent.");
                ref int first = ref firstRoot;
                if (parent >= 0) first = ref firstChild[parent];
                nextSibling[i] = first;
                first = i;
            }

            var indices = new int[count];
            sorted = new NodeRecord[count];
            int placed = 0;
            for (int root = firstRoot; root >= 0; root = nextSibling[root])
            {
                int node = root;
                while (true)
                {
                    int parent = nodes[node].Parent;
                    NodeFlags flags = NodeFlags.None;
                    if (nodes[node].WorldInput) flags |= NodeFlags.WorldInput;
                    if (nodes[node].Virtual) flags |= NodeFlags.Virtual;
                    sorted[placed] = new NodeRecord { Parent = parent < 0 ? -1 : indices[parent], Flags = flags };
                    indices[node] = placed++;

                    if (firstChild[node] >= 0)
                    {
                        node = firstChild[node];
                        continue;
                    }
                    while (node != root && nextSibling[node] < 0)
                    {
                        sorted[indices[node]].SubtreeEnd = placed;
                        node = nodes[node].Parent;
                    }
                    sorted[indices[node]].SubtreeEnd = placed;
                    if (node == root) break;
                    node = nextSibling[node];
                }
            }

            // Nodes whose parents form a loop can't be reached from any root.
            if (placed < count) throw new ArgumentException("The parents of some nodes form a loop.");
            return indices;
        }
    }
}
