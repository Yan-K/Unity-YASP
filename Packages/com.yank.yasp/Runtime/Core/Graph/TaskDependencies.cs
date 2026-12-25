using System;
using System.Buffers;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Why one thing has to run before another. In a loop, the first kinds are the first to be ignored.
    internal enum DependencyKind
    {
        // Moves a source, collider or what defines up. Reading one too early only makes the result late.
        Read,

        // Moves the parent of something that is written. Doing that too late also moves what was already written.
        Hierarchy,

        // Writes to the same node and goes first there.
        SameNode
    }

    // What has to be done before each task can run, as a graph.
    //
    // There is a vertex for every task, numbered from the top of the hierarchy down and then in Inspector order. After those
    // comes one for every node: the moment its world pose is final, because everything that writes to it or above it has run.
    // Reading a node means waiting for that one vertex, however many tasks are behind it. This keeps the graph small.
    //
    // If both write to the same node, constraints run before chains. A tail that is bound to the hips by a constraint can only swing
    // when its physics starts from there. Two constraints or two chains run in Inspector order.
    // This also holds where the hierarchy asks for the opposite: a constraint on a bone in the middle of a chain doesn't wait for the
    // chain, although that moves its parent.
    internal sealed class TaskDependencies
    {
        public readonly int TaskCount;
        public readonly int VertexCount;

        private readonly SimLayout _layout;
        private readonly WorkArrays _work;

        // Chains first, then constraints.
        private readonly int[] _taskIds;

        // The tasks in Inspector order, all over the scene, and the place of each task there.
        private readonly int[] _inspectorOrder;
        private readonly int[] _inspectorPlaces;

        // The closest node that something writes to, starting with the node itself. -1 if there is none.
        private readonly int[] _writtenAbove;

        // The tasks that write to a node are next to each other in _writers, in the order they run.
        private readonly int[] _firstWriter;
        private readonly int[] _writers;

        // For a node that something writes to, the closest one above that isn't written by exactly the same tasks. -1 if there is
        // none. Without this, every task below a long chain would have to go through all of its joints.
        private readonly int[] _otherWritersAbove;

        // For each joint and then each constraint, its place in _writers.
        private readonly int[] _places;

        // The chains among the writers of a node, from the last one back.
        private readonly int[] _lastChain;
        private readonly int[] _previousChain;

        // Chains that the task in this array doesn't wait for, because they share a node and it goes first there.
        private readonly int[] _ignoredBy;

        // The dependencies of a vertex are next to each other. The lowest two bits are the kind.
        private readonly int[] _firstDependency;
        private int[] _dependencies;
        private int _dependencyCount;

        public TaskDependencies(SimLayout layout, SimDescription description, WorkArrays work)
        {
            _layout = layout;
            _work = work;
            int nodes = layout.Nodes.Length;
            int writes = layout.Joints.Length + layout.Constraints.Length;
            TaskCount = layout.Chains.Length + layout.Constraints.Length;
            VertexCount = TaskCount + nodes;

            _taskIds = work.Rent(TaskCount, 0);
            _inspectorOrder = work.Rent(TaskCount, 0);
            _inspectorPlaces = work.Rent(TaskCount, 0);
            _writtenAbove = work.Rent(nodes, -1);
            _firstWriter = work.Rent(nodes + 1, 0);
            _writers = work.Rent(writes, 0);
            _otherWritersAbove = work.Rent(nodes, -1);
            _places = work.Rent(writes, 0);
            _lastChain = work.Rent(nodes, -1);
            _previousChain = work.Rent(writes, -1);
            _ignoredBy = work.Rent(TaskCount, -1);
            _firstDependency = work.Rent(VertexCount + 1, 0);
            _dependencies = work.Rent(2 * VertexCount + writes + layout.Sources.Length + layout.ChainColliders.Length, 0);

            SortKey[] keys = ArrayPool<SortKey>.Shared.Rent(TaskCount);
            for (int id = 0; id < TaskCount; id++)
            {
                int constraint = id - layout.Chains.Length;
                keys[id] = constraint < 0
                    ? new SortKey(layout.Joints[layout.Chains[id].FirstJoint].Node, description.Chains[id].Order, id)
                    : new SortKey(layout.Constraints[constraint].Target, description.Constraints[constraint].Order, id);
            }
            Array.Sort(keys, 0, TaskCount);
            for (int task = 0; task < TaskCount; task++)
            {
                _taskIds[task] = keys[task].Third;
                bool isChain = keys[task].Third < layout.Chains.Length;
                keys[task] = new SortKey(isChain ? 1 : 0, keys[task].Second, task);
            }
            Array.Sort(keys, 0, TaskCount);
            ListWriters(keys);
            for (int i = 0; i < TaskCount; i++) keys[i] = new SortKey(keys[i].Second, keys[i].Third, 0);
            Array.Sort(keys, 0, TaskCount);
            for (int i = 0; i < TaskCount; i++)
            {
                _inspectorOrder[i] = keys[i].Second;
                _inspectorPlaces[keys[i].Second] = i;
            }
            ArrayPool<SortKey>.Shared.Return(keys);

            for (int vertex = 0; vertex < VertexCount; vertex++)
            {
                _firstDependency[vertex] = _dependencyCount;
                if (vertex < TaskCount) AddTask(vertex);
                else AddNode(vertex - TaskCount);
            }
            _firstDependency[VertexCount] = _dependencyCount;
        }

        public SimTask Task(int task)
        {
            int id = _taskIds[task];
            int chains = _layout.Chains.Length;
            return id < chains
                ? new SimTask { Kind = TaskKind.Chain, Index = id }
                : new SimTask { Kind = TaskKind.Constraint, Index = id - chains };
        }

        public int InspectorPlace(int task) => _inspectorPlaces[task];
        public int TaskAtInspectorPlace(int place) => _inspectorOrder[place];

        // The dependencies of a vertex go from this one to the first one of the next vertex. VertexCount is allowed too.
        public int First(int vertex) => _firstDependency[vertex];

        // The vertex that has to come first.
        public int Target(int dependency) => _dependencies[dependency] >> 2;

        public DependencyKind Kind(int dependency) => (DependencyKind)(_dependencies[dependency] & 3);

        // When the world pose of each node is final, if the tasks run at these times. -1 for nodes that nothing moves.
        public int[] FinalTimes(int[] times)
        {
            int[] final = _work.Rent(_layout.Nodes.Length, -1);
            for (int node = 0; node < _layout.Nodes.Length; node++)
            {
                int parent = _layout.Nodes[node].Parent;
                if (parent >= 0) final[node] = final[parent];
                for (int i = _firstWriter[node]; i < _firstWriter[node + 1]; i++)
                    final[node] = math.max(final[node], times[_writers[i]]);
            }
            return final;
        }

        // Among the chains that move a node at this time or later, the root of the highest one. -1 if there is none.
        public int HighestChainRoot(int node, int[] times, int from)
        {
            int root = -1;
            for (; node >= 0; node = _layout.Nodes[node].Parent)
                for (int place = _lastChain[node]; place >= 0; place = _previousChain[place])
                    if (times[_writers[place]] >= from) root = node;
            return root;
        }

        // The last chain that writes to this node and, with the second method, the ones before it. -1 when there are no more.
        public int LastChainAt(int node) => _lastChain[node];
        public int ChainBefore(int place) => _previousChain[place];
        public int ChainIndex(int place) => _taskIds[_writers[place]];

        private void ListWriters(SortKey[] order)
        {
            int joints = _layout.Joints.Length;
            int writes = joints + _layout.Constraints.Length;
            for (int write = 0; write < writes; write++) _firstWriter[WrittenNode(write) + 1]++;
            for (int node = 0; node < _layout.Nodes.Length; node++)
            {
                bool written = _firstWriter[node + 1] > 0;
                _writtenAbove[node] = written ? node : WrittenAboveParent(node);
                _firstWriter[node + 1] += _firstWriter[node];
            }

            int[] next = _work.Rent(_layout.Nodes.Length, 0);
            Array.Copy(_firstWriter, next, _layout.Nodes.Length);
            for (int i = 0; i < TaskCount; i++)
            {
                int task = order[i].Third;
                FindWrites(task, out int first, out int end);
                for (int write = first; write < end; write++)
                {
                    int node = WrittenNode(write);
                    int place = next[node]++;
                    _writers[place] = task;
                    _places[write] = place;
                    if (write >= joints) continue;
                    _previousChain[place] = _lastChain[node];
                    _lastChain[node] = place;
                }
            }

            for (int node = 0; node < _layout.Nodes.Length; node++)
            {
                int above = WrittenAboveParent(node);
                if (_writtenAbove[node] != node || above < 0) continue;
                _otherWritersAbove[node] = HaveSameWriters(node, above) ? _otherWritersAbove[above] : above;
            }
        }

        private void AddTask(int task)
        {
            FindWrites(task, out int first, out int end);
            int root = WrittenNode(first);

            int highestIgnored = root;
            for (int write = first; write < end; write++)
            {
                int node = WrittenNode(write);
                int place = _places[write];
                if (place > _firstWriter[node]) Add(_writers[place - 1], DependencyKind.SameNode);
                for (int later = _lastChain[node]; later > place; later = _previousChain[later])
                {
                    int chain = _writers[later];
                    _ignoredBy[chain] = task;
                    highestIgnored = math.min(highestIgnored, WrittenNode(_layout.Chains[_taskIds[chain]].FirstJoint));
                }
            }

            // Where the parent of the root is. Up to the top of the chains to ignore, every node has to be looked at by itself.
            int above = WrittenAboveParent(root);
            while (above >= highestIgnored) above = AddWriter(task, above);
            if (above >= 0) Add(TaskCount + above, DependencyKind.Hierarchy);

            // Nodes between two joints that aren't in the chain, but that something else moves.
            for (int write = first + 1; write < end; write++)
            {
                int parentJoint = WrittenNode(_layout.Joints[write].Parent);
                above = WrittenAboveParent(WrittenNode(write));
                while (above > parentJoint) above = AddWriter(task, above);
            }

            SimTask record = Task(task);
            if (record.Kind == TaskKind.Chain)
            {
                ChainRecord chain = _layout.Chains[record.Index];
                for (int i = 0; i < chain.ColliderCount; i++)
                    AddRead(_layout.Colliders[_layout.ChainColliders[chain.FirstCollider + i].Index].Node);
            }
            else
            {
                ConstraintRecord constraint = _layout.Constraints[record.Index];
                for (int i = 0; i < constraint.SourceCount; i++) AddRead(_layout.Sources[constraint.FirstSource + i].Node);
                if (constraint.UpNode >= 0) AddRead(constraint.UpNode);
            }
        }

        // Waits for the last task that writes to this node and isn't ignored. That one already waits for the ones before it.
        // Returns the next node to look at. After a constraint that is -1, because it waits for everything above itself.
        private int AddWriter(int task, int node)
        {
            int place = _firstWriter[node + 1] - 1;
            while (place >= _firstWriter[node] && _ignoredBy[_writers[place]] == task) place--;
            if (place >= _firstWriter[node])
            {
                Add(_writers[place], DependencyKind.Hierarchy);
                if (_taskIds[_writers[place]] >= _layout.Chains.Length) return -1;
            }
            return _otherWritersAbove[node];
        }

        private bool HaveSameWriters(int node, int other)
        {
            int count = _firstWriter[node + 1] - _firstWriter[node];
            if (_firstWriter[other + 1] - _firstWriter[other] != count) return false;
            for (int i = 0; i < count; i++)
                if (_writers[_firstWriter[node] + i] != _writers[_firstWriter[other] + i]) return false;
            return true;
        }

        private void AddRead(int node)
        {
            int written = _writtenAbove[node];
            if (written >= 0) Add(TaskCount + written, DependencyKind.Read);
        }

        private void AddNode(int node)
        {
            if (_writtenAbove[node] != node) return;
            int above = WrittenAboveParent(node);
            if (above >= 0) Add(TaskCount + above, DependencyKind.Hierarchy);
            Add(_writers[_firstWriter[node + 1] - 1], DependencyKind.Hierarchy);
        }

        private void Add(int target, DependencyKind kind)
        {
            if (_dependencyCount == _dependencies.Length)
            {
                int[] larger = _work.Rent(2 * _dependencyCount, 0);
                Array.Copy(_dependencies, larger, _dependencyCount);
                _dependencies = larger;
            }
            _dependencies[_dependencyCount++] = target << 2 | (int)kind;
        }

        // What a task writes, as numbers for WrittenNode. The first one is the highest in the hierarchy.
        private void FindWrites(int task, out int first, out int end)
        {
            SimTask record = Task(task);
            if (record.Kind == TaskKind.Chain)
            {
                first = _layout.Chains[record.Index].FirstJoint;
                end = first + _layout.Chains[record.Index].JointCount;
            }
            else
            {
                first = _layout.Joints.Length + record.Index;
                end = first + 1;
            }
        }

        private int WrittenNode(int write)
        {
            int constraint = write - _layout.Joints.Length;
            return constraint < 0 ? _layout.Joints[write].Node : _layout.Constraints[constraint].Target;
        }

        private int WrittenAboveParent(int node)
        {
            int parent = _layout.Nodes[node].Parent;
            return parent < 0 ? -1 : _writtenAbove[parent];
        }

        private readonly struct SortKey : IComparable<SortKey>
        {
            public readonly int First, Second, Third;

            public SortKey(int first, int second, int third)
            {
                First = first;
                Second = second;
                Third = third;
            }

            public int CompareTo(SortKey other) =>
                First != other.First ? First.CompareTo(other.First) :
                Second != other.Second ? Second.CompareTo(other.Second) :
                Third.CompareTo(other.Third);
        }
    }
}
