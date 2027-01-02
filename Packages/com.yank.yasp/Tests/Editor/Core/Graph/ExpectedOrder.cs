using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor.Tests
{
    // The rules for the order of tasks, written down as directly as possible: every pair of tasks is compared. Far too slow for
    // real use, but easy to check by reading, and it shares no code with TaskGraph.
    //
    // After SimLayout.Sort, only what makes a difference with the records as they are now counts. What a task reads besides that may not be in
    // the way, but where it isn't part of a loop the task still goes after it.
    internal sealed class ExpectedOrder
    {
        // Chains first, then constraints, as in the description.
        public readonly int Count;

        private readonly SimLayout _layout;
        private readonly SimDescription _description;
        private readonly int[][] _writes;
        private readonly int[][] _reads;

        // For each of _reads, whether it makes a difference.
        private readonly bool[][] _counts;

        // What the same tasks would need with everything on. Null if that is this one.
        private readonly ExpectedOrder _everything;

        // [a, b]: b depends on a. Must is for the hierarchy and shared nodes, Any also has sources and colliders.
        private readonly bool[,] _must;
        private readonly bool[,] _any;

        // The same, but also through other tasks.
        private readonly bool[,] _reaches;

        // Also with what a task reads although it makes no difference: all of it, and only where it isn't part of a loop.
        private readonly bool[,] _mayWait;
        private readonly bool[,] _waits;

        public ExpectedOrder(SimLayout layout, SimDescription description, bool onlyUsed = false)
        {
            _layout = layout;
            _description = description;
            _everything = onlyUsed ? new ExpectedOrder(layout, description) : null;
            Count = layout.Chains.Length + layout.Constraints.Length;
            _writes = new int[Count][];
            _reads = new int[Count][];
            _counts = new bool[Count][];
            for (int i = 0; i < Count; i++)
            {
                int c = i - layout.Chains.Length;
                if (c < 0)
                {
                    ChainRecord chain = layout.Chains[i];
                    _writes[i] = layout.Joints.Skip(chain.FirstJoint).Take(chain.JointCount).Select(j => j.Node).ToArray();
                    _reads[i] = layout.ChainColliders.Skip(chain.FirstCollider).Take(chain.ColliderCount).Select(k => layout.Colliders[k.Index].Node).ToArray();
                    _counts[i] = layout.ChainColliders.Skip(chain.FirstCollider).Take(chain.ColliderCount).Select(k => layout.Colliders[k.Index].Active).ToArray();
                }
                else
                {
                    ConstraintRecord constraint = layout.Constraints[c];
                    _writes[i] = new[] { constraint.Target };
                    _reads[i] = layout.Sources.Skip(constraint.FirstSource).Take(constraint.SourceCount).Select(s => s.Node)
                        .Concat(constraint.UpNode < 0 ? new int[0] : new[] { constraint.UpNode }).ToArray();
                    bool follows = constraint.Weight != 0f && !constraint.Settings.Has(ConstraintOptions.HoldInWorld);
                    bool usesUp = constraint.Kind >= ConstraintKind.Aim && (constraint.Settings.UpMode == UpMode.TowardNode || constraint.Settings.UpMode == UpMode.NodeRotation);
                    _counts[i] = layout.Sources.Skip(constraint.FirstSource).Take(constraint.SourceCount).Select(s => follows && s.Weight != 0f)
                        .Concat(constraint.UpNode < 0 ? new bool[0] : new[] { follows && usesUp }).ToArray();
                }
                if (IsOn(i)) continue;
                _writes[i] = new int[0];
                _reads[i] = new int[0];
                _counts[i] = new bool[0];
            }

            _must = new bool[Count, Count];
            _any = new bool[Count, Count];
            for (int a = 0; a < Count; a++)
                for (int b = 0; b < Count; b++)
                {
                    if (a != b) _must[a, b] = SameNode(a, b) ? GoesFirst(a, b) : !LeavesAlone(b) && MovesParentOf(a, b);
                    _any[a, b] = _must[a, b] || _reads[b].Where((_, i) => !onlyUsed || _counts[b][i]).Any(node => Moves(a, node));
                }
            _reaches = ThroughOthers(_any);
            _mayWait = _waits = _reaches;
            if (!onlyUsed) return;
            var idle = Enumerable.Range(0, Count).Select(FindIdle).ToArray();
            bool[,] With(Func<int, int[], bool> counts)
            {
                var needs = (bool[,])_any.Clone();
                for (int b = 0; b < Count; b++)
                    foreach (int[] movers in idle[b].Where(movers => counts(b, movers)))
                        foreach (int a in movers) needs[a, b] = true;
                return ThroughOthers(needs);
            }
            _mayWait = With((_, movers) => true);
            _waits = With((b, movers) => !movers.Any(a => _mayWait[b, a]));
        }

        // For each thing that makes no difference to the task, all those that move it. Its parents don't either when it leaves its target alone.
        private IEnumerable<int[]> FindIdle(int task)
        {
            for (int i = 0; i < _reads[task].Length; i++)
                if (!_counts[task][i]) yield return Enumerable.Range(0, Count).Where(a => Moves(a, _reads[task][i])).ToArray();
            if (LeavesAlone(task)) yield return Enumerable.Range(0, Count).Where(a => a != task && !SameNode(a, task) && MovesParentOf(a, task)).ToArray();
        }

        private bool[,] ThroughOthers(bool[,] needs)
        {
            var reaches = (bool[,])needs.Clone();
            for (int via = 0; via < Count; via++)
                for (int a = 0; a < Count; a++)
                    for (int b = 0; b < Count; b++)
                        reaches[a, b] |= reaches[a, via] && reaches[via, b];
            return reaches;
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
                {
                    if (_any[a, b] && !InLoop(a, b) && place[a] >= place[b]) Assert.Fail($"Task {b} at {place[b]} needs {a}, which is at {place[a]}");
                    if (_waits[a, b] && !_waits[b, a] && place[a] >= place[b]) Assert.Fail($"Task {b} at {place[b]} could be after {a}, which is at {place[a]}");
                }

            // mixed.md, M7. Within an island, as nothing else can tell the difference.
            foreach (Island island in graph.Islands)
            {
                // Sort only changes those with loops.
                if (_everything != null && !graph.Loops.Any(loop => loop.FirstTask >= island.FirstTask && loop.FirstTask < island.FirstTask + island.TaskCount)) continue;
                int chains = 0;
                for (int i = island.FirstTask; i < island.FirstTask + island.TaskCount; i++)
                {
                    if (order[i] < _layout.Chains.Length) chains++;
                    else if (chains > 0 && !Enumerable.Range(0, _layout.Chains.Length).Any(chain => _mayWait[chain, order[i]]))
                        Assert.Fail($"Task {order[i]} needs no chain, so it has to run before all of them");
                }
            }

            (_everything ?? this).CheckIslands(graph, place);
            CheckLoops(graph, place, contradicts);
            CheckLateReads(graph, place);
            (_everything ?? this).CheckSharedNodes(graph);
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
                if (_everything == null) Assert.AreEqual(InLoop(a, a), found[place[a]] >= 0, $"Task {a} in a loop");
                bool hierarchyCounts = !Enumerable.Range(0, Count).Any(i => contradicts[i] && InLoop(a, i));
                for (int b = 0; b < Count; b++)
                {
                    if (!InLoop(a, b)) continue;
                    if (_everything == null && found[place[a]] != found[place[b]]) Assert.Fail($"Tasks {a} and {b} have to be in the same loop");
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
                if (!IsOn(chains + c)) continue;
                for (int i = 0; i < _layout.Constraints[c].SourceCount; i++)
                    if (Late(chains + c, _reads[chains + c][i])) sources.Add(_layout.Constraints[c].FirstSource + i);
                if (_layout.Constraints[c].UpNode >= 0 && Late(chains + c, _layout.Constraints[c].UpNode)) upNodes.Add(c);
            }
            var colliders = new List<int>();
            for (int c = 0; c < chains; c++)
                for (int i = 0; i < _reads[c].Length; i++)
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

        private bool IsOn(int task)
        {
            if (_everything == null) return true;
            return IsChain(task) ? _layout.Chains[task].Active : _layout.Constraints[task - _layout.Chains.Length].Active;
        }

        // It runs, but without any weight the animation stays as it is.
        private bool LeavesAlone(int task)
        {
            if (_everything == null || IsChain(task)) return false;
            ConstraintRecord constraint = _layout.Constraints[task - _layout.Chains.Length];
            return constraint.TargetIsAnimated && constraint.Weight == 0f && !constraint.Settings.Has(ConstraintOptions.HoldInWorld);
        }

        private bool MovesParentOf(int a, int b) => _writes[b].Any(node => _layout.Nodes[node].Parent >= 0 && Moves(a, _layout.Nodes[node].Parent));

        private bool Moves(int task, int node) => !LeavesAlone(task) && _writes[task].Any(written => written <= node && node < _layout.Nodes[written].SubtreeEnd);

        private int Id(SimTask task) => task.Kind == TaskKind.Chain ? task.Index : _layout.Chains.Length + task.Index;
    }
}
