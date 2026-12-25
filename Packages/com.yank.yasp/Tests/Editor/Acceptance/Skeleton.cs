using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // What the metrics need to know about the bones of a case. "Bone" is an index into ObservedNodes, "node" into Nodes.
    // Everything is measured at rest, before any event. The members called Fixed tell what a change of parent makes meaningless.
    internal sealed class Skeleton
    {
        internal struct Chain
        {
            public ComponentData Component;
            public int Root;
            // The observed bone farthest from the root along the bones, or -1.
            public int Tip;
            // From the root to the farthest end, in world space at rest.
            public float Length;
            // An extra bone at every end, in the space of the last node. Often zero.
            public float3 TipOffset;
        }

        public readonly Chain[] Chains;
        // Index into Chains, or -1.
        public readonly int[] ChainOf;
        // What a position error is divided by: the length of the chain, or the world scale for a bone outside of chains.
        // The smallest one, when a bone changes between them.
        public readonly float[] Unit;
        // Direction of the bone in its own space. Twist is the rotation around it.
        public readonly float3[] Axis;
        // False when a bone loses, gets or moves the node that its axis points to.
        public readonly bool HasFixedAxes;
        // Whether every bone of a chain keeps the parent that it bends against.
        public readonly bool HasFixedBends;

        private readonly CaseInput _input;
        private readonly int[] _drivenOf;
        private readonly int[] _boneOf;
        private readonly CaseEvent[] _moves;
        // The nearest chain at or above each node, or -1.
        private readonly int[] _chainOfNode;
        // From the root of the chain along the bones.
        private readonly float[] _distance;
        private readonly bool[] _ignored;

        public Skeleton(CaseInput input)
        {
            _input = input;
            NodeData[] nodes = input.Nodes;
            _drivenOf = nodes.Select((_, node) => Array.IndexOf(input.DrivenNodes, node)).ToArray();
            _boneOf = nodes.Select((_, node) => Array.IndexOf(input.ObservedNodes, node)).ToArray();
            _moves = input.Events.Where(change => change.Kind == CaseEventKind.Parent).ToArray();

            var rest = new float4x4[nodes.Length];
            for (int i = 0; i < nodes.Length; i++)
                rest[i] = nodes[i].Parent < 0 ? Matrix(nodes[i].Rest) : math.mul(rest[nodes[i].Parent], Matrix(nodes[i].Rest));

            Chains = input.Components.Where(component => component.Type == "chain").Select(component => new Chain
            {
                Component = component, Root = component.Root, Tip = -1, TipOffset = component.Params.Optional("tipOffset")?.Float3 ?? float3.zero
            }).ToArray();
            _chainOfNode = new int[nodes.Length];
            _distance = new float[nodes.Length];
            _ignored = new bool[nodes.Length];
            foreach (Chain chain in Chains)
                foreach (Json node in chain.Component.Params.Optional("ignored")?.Items ?? new List<Json>()) _ignored[node.Index(nodes.Length, "nodes")] = true;
            MeasureChains(rest);

            ChainOf = input.ObservedNodes.Select(node => _chainOfNode[node]).ToArray();
            Unit = input.ObservedNodes.Select((node, bone) => ChainOf[bone] >= 0 && Chains[ChainOf[bone]].Length > 0 ? Chains[ChainOf[bone]].Length : Scale(rest[node])).ToArray();

            int[] parents = nodes.Select(node => node.Parent).ToArray();
            int[] axisNodes = input.ObservedNodes.Select(node => AxisNode(node, parents)).ToArray();
            Axis = input.ObservedNodes.Select((node, bone) => AxisOf(node, axisNodes[bone])).ToArray();
            HasFixedAxes = !axisNodes.Any(Moves);
            foreach (CaseEvent move in _moves)
            {
                parents[move.Node] = move.Parent;
                HasFixedAxes &= input.ObservedNodes.Select(node => AxisNode(node, parents)).SequenceEqual(axisNodes);
                for (int bone = 0; bone < Unit.Length; bone++)
                {
                    int chain = ChainAt(input.ObservedNodes[bone], parents);
                    if (chain >= 0 && Chains[chain].Length > 0) Unit[bone] = math.min(Unit[bone], Chains[chain].Length);
                }
            }
            HasFixedBends = HasFixedAxes && input.ObservedNodes.Where((_, bone) => ChainOf[bone] >= 0).All(node => !Moves(node) && HasFixedParents(nodes[node].Parent));
        }

        public int Parent(int node, int frame) => _moves.Where(move => move.Node == node && move.Frame <= frame).Select(move => move.Parent).DefaultIfEmpty(_input.Nodes[node].Parent).Last();

        // Whether Position and Rotation know where a node is: it's observed, or nothing between it and an observed one moves to another parent.
        public bool HasFixedParents(int node)
        {
            for (; node >= 0 && _boneOf[node] < 0; node = _input.Nodes[node].Parent)
                if (Moves(node)) return false;
            return true;
        }

        // Whether the same bones connect the root with an observed tip all the time, so that the direction between them is the swing.
        public bool HasFixedTip(Chain chain)
        {
            if (chain.Tip < 0 || !HasFixedParents(chain.Root)) return false;
            for (int node = _input.ObservedNodes[chain.Tip]; node != chain.Root; node = _input.Nodes[node].Parent)
                if (Moves(node)) return false;
            return true;
        }

        // The nodes of a chain, without ignored ones and those of another chain below it.
        public IEnumerable<int> BonesOf(int chain) => Enumerable.Range(0, _chainOfNode.Length).Where(node => _chainOfNode[node] == chain && !_ignored[node]);

        public IEnumerable<int> ChildrenOf(int node) => Enumerable.Range(0, _ignored.Length).Where(child => _input.Nodes[child].Parent == node && !_ignored[child]);

        // 0 at the root of the chain, 1 at the farthest end.
        public float PlaceInChain(int node)
        {
            float length = Chains[_chainOfNode[node]].Length;
            return length > 0 ? _distance[node] / length : 0;
        }

        private bool Moves(int node) => _moves.Any(move => move.Node == node);

        // The nearest chain at or above a node, or -1.
        private int ChainAt(int node, int[] parents)
        {
            for (; node >= 0; node = parents[node])
            {
                int chain = Array.FindIndex(Chains, c => c.Root == node);
                if (chain >= 0) return chain;
            }
            return -1;
        }

        // Of any node: from the poses when it's observed, otherwise from the input.
        public float3 Position(Trajectory poses, int frame, int node) => World(poses, frame, node).c3.xyz;

        public quaternion Rotation(Trajectory poses, int frame, int node)
        {
            if (node < 0) return quaternion.identity;
            if (_boneOf[node] >= 0) return poses[frame, _boneOf[node]].rot;
            return math.mul(Rotation(poses, frame, _input.Nodes[node].Parent), Local(frame, node).Rotation);
        }

        public float4x4 World(Trajectory poses, int frame, int node)
        {
            if (node < 0) return float4x4.identity;
            // The poses have no scale.
            if (_boneOf[node] >= 0) return float4x4.TRS(poses[frame, _boneOf[node]].pos, poses[frame, _boneOf[node]].rot, LossyScale(frame, node));
            return math.mul(World(poses, frame, _input.Nodes[node].Parent), Matrix(Local(frame, node)));
        }

        // From the input, as nothing but a constraint changes the scale of a node.
        public float3 LossyScale(int frame, int node) => node < 0 ? 1 : LossyScale(frame, _input.Nodes[node].Parent) * Local(frame, node).Scale;

        private LocalPose Local(int frame, int node) => _drivenOf[node] >= 0 ? _input.Driven[frame, _drivenOf[node]] : _input.Nodes[node].Rest;

        private static float4x4 Matrix(LocalPose pose) => float4x4.TRS(pose.Position, pose.Rotation, pose.Scale);

        // Fills in _chainOfNode, _distance and what Chains has from the rest pose.
        private void MeasureChains(float4x4[] rest)
        {
            NodeData[] nodes = _input.Nodes;
            for (int i = 0; i < nodes.Length; i++)
            {
                int parent = nodes[i].Parent;
                int chain = Array.FindIndex(Chains, c => c.Root == i);
                if (chain < 0 && parent >= 0)
                {
                    chain = _chainOfNode[parent];
                    _distance[i] = _distance[parent] + math.distance(rest[i].c3.xyz, rest[parent].c3.xyz);
                    _ignored[i] |= _ignored[parent];
                }
                _chainOfNode[i] = chain;
            }
            for (int chain = 0; chain < Chains.Length; chain++)
            {
                foreach (int node in BonesOf(chain))
                {
                    float end = _distance[node] + (ChildrenOf(node).Any() ? 0 : math.length(math.rotate(rest[node], Chains[chain].TipOffset)));
                    Chains[chain].Length = math.max(Chains[chain].Length, end);
                    int tip = Chains[chain].Tip;
                    if (_boneOf[node] >= 0 && (tip < 0 || _distance[node] > _distance[_input.ObservedNodes[tip]])) Chains[chain].Tip = _boneOf[node];
                }
            }
        }

        // Any direction at a right angle to this one.
        public static float3 Across(float3 direction) => math.normalize(math.cross(direction, math.abs(direction.z) < 0.9f ? new float3(0, 0, 1) : math.up()));

        private static float Scale(float4x4 world)
        {
            float scale = math.max(math.length(world.c0.xyz), math.max(math.length(world.c1.xyz), math.length(world.c2.xyz)));
            return scale > 0 ? scale : 1;
        }

        // The first child, or the node itself at the end of a chain.
        private static int AxisNode(int node, int[] parents)
        {
            int child = Array.IndexOf(parents, node);
            return child >= 0 ? child : node;
        }

        // Towards the first child. At the end of a chain along the extra bone, or away from the parent.
        private float3 AxisOf(int node, int axisNode)
        {
            LocalPose rest = _input.Nodes[axisNode].Rest;
            float3 direction = rest.Position;
            if (axisNode == node)
            {
                direction = _chainOfNode[node] >= 0 ? Chains[_chainOfNode[node]].TipOffset : 0;
                if (math.all(direction == 0)) direction = math.rotate(math.inverse(rest.Rotation), rest.Position);
            }
            return math.normalizesafe(direction, math.up());
        }
    }
}
