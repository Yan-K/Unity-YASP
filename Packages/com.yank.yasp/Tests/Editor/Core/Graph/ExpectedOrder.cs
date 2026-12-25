using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // The rules for the order of tasks, written down as directly as possible: every pair of tasks is compared. Far too slow for
    // real use, but easy to check by reading, and it shares no code with TaskGraph.
    internal sealed class ExpectedOrder
    {
        // Chains first, then constraints, as in the description.
        public readonly int Count;

        private readonly SimLayout _layout;
        private readonly SimDescription _description;
        private readonly int[][] _writes;
        private readonly int[][] _reads;

        // [a, b]: b depends on a. Must is for the hierarchy and shared nodes, Any also has sources and colliders.
        private readonly bool[,] _must;
        private readonly bool[,] _any;

        // The same, but also through other tasks.
        private readonly bool[,] _reaches;

        public ExpectedOrder(SimLayout layout, SimDescription description)
        {
            _layout = layout;
            _description = description;
            Count = layout.Chains.Length + layout.Constraints.Length;
            _writes = new int[Count][];
            _reads = new int[Count][];
            for (int i = 0; i < Count; i++)
            {
                int c = i - layout.Chains.Length;
                if (c < 0)
                {
                    ChainRecord chain = layout.Chains[i];
                    _writes[i] = layout.Joints.Skip(chain.FirstJoint).Take(chain.JointCount).Select(j => j.Node).ToArray();
                    _reads[i] = layout.ChainColliders.Skip(chain.FirstCollider).Take(chain.ColliderCount).Select(k => layout.Colliders[k.Index].Node).ToArray();
                }
                else
                {
                    ConstraintRecord constraint = layout.Constraints[c];
                    _writes[i] = new[] { constraint.Target };
                    _reads[i] = layout.Sources.Skip(constraint.FirstSource).Take(constraint.SourceCount).Select(s => s.Node)
                        .Concat(constraint.UpNode < 0 ? new int[0] : new[] { constraint.UpNode }).ToArray();
                }
            }

            _must = new bool[Count, Count];
            _any = new bool[Count, Count];
            for (int a = 0; a < Count; a++)
                for (int b = 0; b < Count; b++)
                {
                    if (a != b) _must[a, b] = SameNode(a, b) ? GoesFirst(a, b) : MovesParentOf(a, b);
                    _any[a, b] = _must[a, b] || _reads[b].Any(node => Moves(a, node));
                }

            _reaches = (bool[,])_any.Clone();
            for (int via = 0; via < Count; via++)
                for (int a = 0; a < Count; a++)
                    for (int b = 0; b < Count; b++)
                        _reaches[a, b] |= _reaches[a, via] && _reaches[via, b];
        }

        public void Check(TaskGraph graph)
        {
            // Whether the hierarchy and the order on shared nodes already contradict each other, without any sources or colliders.
            bool[] contradicts = Enumerable.Range(0, Count).Select(MustLoop).ToArray();

            int[] order = graph.Tasks.Select(Id).ToArray();
            CollectionAssert.AreEquivalent(Enumerable.Range(0, Count), order);
            var place = new int[Count];
            for (int i = 0; i < Count; i++) place[order[i]] = i;

            for (int a = 0; a < Count; a++)
                for (int b = 0; b < Count; b++)
                    if (_any[a, b] && !InLoop(a, b) && place[a] >= place[b]) Assert.Fail($"Task {b} at {place[b]} needs {a}, which is at {place[a]}");

            // mixed.md, M7. Within an island, as nothing else can tell the difference.
            foreach (Island island in graph.Islands)
            {
                int chains = 0;
                for (int i = island.FirstTask; i < island.FirstTask + island.TaskCount; i++)
                {
                    if (order[i] < _layout.Chains.Length) chains++;
                    else if (chains > 0 && !Enumerable.Range(0, _layout.Chains.Length).Any(chain => _reaches[chain, order[i]]))
                        Assert.Fail($"Task {order[i]} needs no chain, so it has to run before all of them");
                }
            }

            CheckIslands(graph, place);
            CheckLoops(graph, place, contradicts);
            CheckLateReads(graph, place);
            CheckSharedNodes(graph);
        }

        private void CheckIslands(TaskGraph graph, int[] place)
        {
            int[] island = Enumerable.Range(0, Count).ToArray();
            for (int a = 0; a < Count; a++)
                for (int b = 0; b < Count; b++)
                {
                    if (!_any[a, b] || island[a] == island[b]) continue;
                    int from = island[b], to = island[a];
                    for (int i = 0; i < Count; i++) if (island[i] == from) island[i] = to;
                }

            var found = new int[Count];
            int next = 0;
            for (int i = 0; i < graph.Islands.Length; i++)
            {
                Assert.AreEqual(next, graph.Islands[i].FirstTask);
                Assert.Greater(graph.Islands[i].TaskCount, 0);
                for (int end = next + graph.Islands[i].TaskCount; next < end; next++) found[next] = i;
            }
            Assert.AreEqual(Count, next);
            for (int a = 0; a < Count; a++)
                for (int b = 0; b < a; b++)
                {
                    bool expected = island[a] == island[b];
                    if (expected != (found[place[a]] == found[place[b]])) Assert.Fail($"Tasks {a} and {b} {(expected ? "have" : "don't have")} to be in the same island");
                }
        }

        private void CheckLoops(TaskGraph graph, int[] place, bool[] contradicts)
        {
            var found = Enumerable.Repeat(-1, Count).ToArray();
            for (int i = 0; i < graph.Loops.Length; i++)
                for (int k = 0; k < graph.Loops[i].TaskCount; k++)
                {
                    Assert.AreEqual(-1, found[graph.Loops[i].FirstTask + k]);
                    found[graph.Loops[i].FirstTask + k] = i;
                }

            for (int a = 0; a < Count; a++)
            {
                Assert.AreEqual(InLoop(a, a), found[place[a]] >= 0, $"Task {a} in a loop");
                bool hierarchyCounts = !Enumerable.Range(0, Count).Any(i => contradicts[i] && InLoop(a, i));
                for (int b = 0; b < Count; b++)
                {
                    if (!InLoop(a, b)) continue;
                    if (found[place[a]] != found[place[b]]) Assert.Fail($"Tasks {a} and {b} have to be in the same loop");
                    if (_must[a, b] && (hierarchyCounts || SameNode(a, b)) && place[a] >= place[b])
                        Assert.Fail($"Task {b} has to be after {a}, also in a loop");
                }
            }
        }

        private void CheckLateReads(TaskGraph graph, int[] place)
        {
            bool Late(int reader, int node) => Enumerable.Range(0, Count).Any(a => Moves(a, node) && place[a] >= place[reader]);
            int chains = _layout.Chains.Length;
            var sources = new List<int>();
            var upNodes = new List<int>();
            for (int c = 0; c < _layout.Constraints.Length; c++)
            {
                for (int i = 0; i < _layout.Constraints[c].SourceCount; i++)
                    if (Late(chains + c, _reads[chains + c][i])) sources.Add(_layout.Constraints[c].FirstSource + i);
                if (_layout.Constraints[c].UpNode >= 0 && Late(chains + c, _layout.Constraints[c].UpNode)) upNodes.Add(c);
            }
            var colliders = new List<int>();
            for (int c = 0; c < chains; c++)
                for (int i = 0; i < _layout.Chains[c].ColliderCount; i++)
                    if (Late(c, _reads[c][i])) colliders.Add(_layout.Chains[c].FirstCollider + i);
            CollectionAssert.AreEquivalent(sources, graph.LateSources);
            CollectionAssert.AreEquivalent(upNodes, graph.LateUpNodes);
            CollectionAssert.AreEquivalent(colliders, graph.LateColliders);

            // Also where the jobs read it.
            CollectionAssert.AreEquivalent(sources, Enumerable.Range(0, _layout.Sources.Length).Where(i => _layout.Sources[i].Late));
            CollectionAssert.AreEquivalent(upNodes, Enumerable.Range(0, _layout.Constraints.Length).Where(i => _layout.Constraints[i].UpLate));
            CollectionAssert.AreEquivalent(colliders, Enumerable.Range(0, _layout.ChainColliders.Length).Where(i => _layout.ChainColliders[i].Late));

            // The highest chain among those that run too late.
            int LateChain(int reader, int node)
            {
                int root = -1;
                for (; node >= 0; node = _layout.Nodes[node].Parent)
                    if (Enumerable.Range(0, chains).Any(a => place[a] >= place[reader] && _writes[a].Contains(node))) root = node;
                return root;
            }
            for (int c = 0; c < _layout.Constraints.Length; c++)
            {
                ConstraintRecord constraint = _layout.Constraints[c];
                for (int i = constraint.FirstSource; i < constraint.FirstSource + constraint.SourceCount; i++)
                    if (_layout.Sources[i].Late) Assert.AreEqual(LateChain(chains + c, _layout.Sources[i].Node), _layout.Sources[i].LateChain);
                if (constraint.UpLate) Assert.AreEqual(LateChain(chains + c, constraint.UpNode), constraint.UpLateChain);
            }
        }

        private void CheckSharedNodes(TaskGraph graph)
        {
            int chains = _layout.Chains.Length;
            var expected = new List<(int, int, int)>();
            for (int chain = 0; chain < chains; chain++)
                for (int c = 0; c < _layout.Constraints.Length; c++)
                    if (_writes[chain].Contains(_layout.Constraints[c].Target)) expected.Add((_layout.Constraints[c].Target, chain, c));
            CollectionAssert.AreEquivalent(expected, graph.SharedNodes.Select(s => (s.Node, s.Chain, s.Constraint)));
        }

        private bool InLoop(int a, int b) => _reaches[a, b] && _reaches[b, a];

        // Whether a task has to be before itself, going by the hierarchy and shared nodes alone.
        private bool MustLoop(int task)
        {
            var reached = new HashSet<int>();
            var open = new Stack<int>(new[] { task });
            while (open.Count > 0)
            {
                int from = open.Pop();
                for (int to = 0; to < Count; to++)
                    if (_must[from, to] && reached.Add(to)) open.Push(to);
            }
            return reached.Contains(task);
        }

        private bool SameNode(int a, int b) => _writes[a].Intersect(_writes[b]).Any();

        // For two tasks that write to the same node.
        private bool GoesFirst(int a, int b)
        {
            if (IsChain(a) != IsChain(b)) return IsChain(b);
            return (Order(a), _writes[a][0], a).CompareTo((Order(b), _writes[b][0], b)) < 0;
        }

        private bool IsChain(int task) => task < _layout.Chains.Length;

        private int Order(int task)
        {
            int constraint = task - _layout.Chains.Length;
            return constraint < 0 ? _description.Chains[task].Order : _description.Constraints[constraint].Order;
        }

        private bool MovesParentOf(int a, int b) => _writes[b].Any(node => _layout.Nodes[node].Parent >= 0 && Moves(a, _layout.Nodes[node].Parent));

        private bool Moves(int task, int node) => _writes[task].Any(written => written <= node && node < _layout.Nodes[written].SubtreeEnd);

        private int Id(SimTask task) => task.Kind == TaskKind.Chain ? task.Index : _layout.Chains.Length + task.Index;
    }
}
