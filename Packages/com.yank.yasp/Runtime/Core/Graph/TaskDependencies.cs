using System;
using System.Buffers;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Why one thing has to run before another. In a loop, the first kinds are the first to be ignored.
    internal enum DependencyKind
    {
        // It makes no difference now, such as a source without any weight. Never in what is sorted as a loop, see DropIdle.
        Idle,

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
    //
    // Find can be called again when something was switched on or off.
    internal sealed class TaskDependencies
    {
        public readonly int TaskCount;
        public readonly int VertexCount;

        private readonly SimLayout _layout;

        // Chains first, then constraints.
        private readonly int[] _taskIds;

        // The tasks in Inspector order, all over the scene, and the place of each task there.
        private readonly int[] _inspectorOrder;
        private readonly int[] _inspectorPlaces;

        // The tasks in the order in which they write to the same node.
        private readonly int[] _writeOrder;

        // Everything from here on is from Find.
        private WorkArrays _work;
        private bool _onlyUsed;

        // The closest node that something writes to, starting with the node itself. -1 if there is none.
        private int[] _writtenAbove;

        // The tasks that write to a node are next to each other in _writers, in the order they run.
        private int[] _firstWriter;
        private int[] _writers;

        // For a node that something writes to, the closest one above that isn't written by exactly the same tasks. -1 if there is
        // none. Without this, every task below a long chain would have to go through all of its joints.
        private int[] _otherWritersAbove;

        // For each joint and then each constraint, its place in _writers.
        private int[] _places;

        // The chains among the writers of a node, from the last one back.
        private int[] _lastChain;
        private int[] _previousChain;

        // Chains that the task in this array doesn't wait for, because they share a node and it goes first there.
        private int[] _ignoredBy;

        // The dependencies of a vertex are next to each other. The lowest two bits are the kind.
        private int[] _firstDependency;
        private int[] _dependencies;
        private int _dependencyCount;
        private bool _hasIdle;

        public TaskDependencies(SimLayout layout, SimDescription description)
        {
            _layout = layout;
            TaskCount = layout.Chains.Length + layout.Constraints.Length;
            VertexCount = TaskCount + layout.Nodes.Length;
            _taskIds = new int[TaskCount];
            _inspectorOrder = new int[TaskCount];
            _inspectorPlaces = new int[TaskCount];
            _writeOrder = new int[TaskCount];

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
            for (int i = 0; i < TaskCount; i++)
            {
                _writeOrder[i] = keys[i].Third;
                keys[i] = new SortKey(keys[i].Second, keys[i].Third, 0);
            }
            Array.Sort(keys, 0, TaskCount);
            for (int i = 0; i < TaskCount; i++)
            {
                _inspectorOrder[i] = keys[i].Second;
                _inspectorPlaces[keys[i].Second] = i;
            }
            ArrayPool<SortKey>.Shared.Return(keys);
        }

        // Has to be called before anything else. The result is in arrays of work, so it's gone when that is disposed.
        // OnlyUsed: as the layout is now. Tasks that are off have no dependencies, and nothing waits for one that leaves its target alone.
        // Otherwise everything counts, as if it was on and had a weight.
        public void Find(WorkArrays work, bool onlyUsed)
        {
            _work = work;
            _onlyUsed = onlyUsed;
            int nodes = _layout.Nodes.Length;
            int writes = _layout.Joints.Length + _layout.Constraints.Length;
            _writtenAbove = work.Rent(nodes, -1);
            _firstWriter = work.Rent(nodes + 1, 0);
            _writers = work.Rent(writes, 0);
            _otherWritersAbove = work.Rent(nodes, -1);
            _places = work.Rent(writes, 0);
            _lastChain = work.Rent(nodes, -1);
            _previousChain = work.Rent(writes, -1);
            _ignoredBy = work.Rent(TaskCount, -1);
            _firstDependency = work.Rent(VertexCount + 1, 0);
            _dependencies = work.Rent(2 * VertexCount + writes + _layout.Sources.Length + _layout.ChainColliders.Length, 0);
            _dependencyCount = 0;
            _hasIdle = false;
            ListWriters();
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

        // Whether the task does anything now.
        public bool IsOn(int task)
        {
            int constraint = _taskIds[task] - _layout.Chains.Length;
            return !_onlyUsed || (constraint < 0 ? _layout.Chains[_taskIds[task]].Active : _layout.Constraints[constraint].Active);
        }

        // Forgets those that make no difference now and are part of a loop. The others stay, as it costs nothing to respect them: the sources of
        // a constraint without any weight still count for its smoothing. True if there were any.
        public bool DropIdle(in Components components)
        {
            if (!_hasIdle) return false;
            int count = _dependencyCount;
            _dependencyCount = 0;
            for (int vertex = 0; vertex < VertexCount; vertex++)
            {
                int first = _firstDependency[vertex];
                _firstDependency[vertex] = _dependencyCount;
                for (int i = first; i < _firstDependency[vertex + 1]; i++)
                    if (Kind(i) != DependencyKind.Idle || components.Of[Target(i)] != components.Of[vertex]) _dependencies[_dependencyCount++] = _dependencies[i];
            }
            _firstDependency[VertexCount] = _dependencyCount;
            return _dependencyCount < count;
        }

        // When the world pose of each node is final, if the tasks run at these times. -1 for nodes that nothing moves.
        public int[] FinalTimes(int[] times)
        {
            int[] final = _work.Rent(_layout.Nodes.Length, -1);
            for (int node = 0; node < _layout.Nodes.Length; node++)
            {
                int parent = _layout.Nodes[node].Parent;
                if (parent >= 0) final[node] = final[parent];
                for (int i = _firstWriter[node]; i < _firstWriter[node + 1]; i++)
                    if (Moves(_writers[i])) final[node] = math.max(final[node], times[_writers[i]]);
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

        private void ListWriters()
        {
            for (int task = 0; task < TaskCount; task++)
            {
                if (!IsOn(task)) continue;
                FindWrites(task, out int first, out int end);
                for (int write = first; write < end; write++) _firstWriter[WrittenNode(write) + 1]++;
            }
            for (int node = 0; node < _layout.Nodes.Length; node++)
            {
                bool written = _firstWriter[node + 1] > 0;
                _writtenAbove[node] = written ? node : WrittenAboveParent(node);
                _firstWriter[node + 1] += _firstWriter[node];
            }

            int[] next = _work.Rent(_layout.Nodes.Length, 0);
            Array.Copy(_firstWriter, next, _layout.Nodes.Length);
            foreach (int task in _writeOrder)
            {
                if (!IsOn(task)) continue;
                FindWrites(task, out int first, out int end);
                for (int write = first; write < end; write++)
                {
                    int node = WrittenNode(write);
                    int place = next[node]++;
                    _writers[place] = task;
                    _places[write] = place;
                    if (write >= _layout.Joints.Length) continue;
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
            if (!IsOn(task)) return;
            DependencyKind hierarchy = Moves(task) ? DependencyKind.Hierarchy : DependencyKind.Idle;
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
            while (above >= highestIgnored) above = AddWriter(task, above, hierarchy);
            if (above >= 0) Add(TaskCount + above, hierarchy);

            // Nodes between two joints that aren't in the chain, but that something else moves.
            for (int write = first + 1; write < end; write++)
            {
                int parentJoint = WrittenNode(_layout.Joints[write].Parent);
                above = WrittenAboveParent(WrittenNode(write));
                while (above > parentJoint) above = AddWriter(task, above, hierarchy);
            }

            SimTask record = Task(task);
            if (record.Kind == TaskKind.Chain)
            {
                ChainRecord chain = _layout.Chains[record.Index];
                for (int i = 0; i < chain.ColliderCount; i++)
                {
                    ColliderRecord collider = _layout.Colliders[_layout.ChainColliders[chain.FirstCollider + i].Index];
                    AddRead(collider.Node, collider.Active);
                }
            }
            else
            {
                ConstraintRecord constraint = _layout.Constraints[record.Index];
                for (int i = 0; i < constraint.SourceCount; i++)
                {
                    SourceRecord source = _layout.Sources[constraint.FirstSource + i];
                    AddRead(source.Node, constraint.Reads && source.Weight != 0f);
                }
                if (constraint.UpNode >= 0) AddRead(constraint.UpNode, constraint.Reads && constraint.UsesUpNode);
            }
        }

        // Waits for the last task that moves this node and isn't ignored. Returns the next node to look at. After a constraint that is -1,
        // because it waits for everything above itself.
        private int AddWriter(int task, int node, DependencyKind kind)
        {
            int mover = LastMover(node, task);
            if (mover >= 0)
            {
                Add(mover, kind);
                if (_taskIds[mover] >= _layout.Chains.Length) return -1;
            }
            return _otherWritersAbove[node];
        }

        // The last task that moves this node, without those that this vertex ignores. It already waits for the ones before it. -1 if there is none.
        private int LastMover(int node, int vertex)
        {
            for (int place = _firstWriter[node + 1] - 1; place >= _firstWriter[node]; place--)
                if (_ignoredBy[_writers[place]] != vertex && Moves(_writers[place])) return _writers[place];
            return -1;
        }

        // False for a task that is off, and for one that leaves its target as it is.
        private bool Moves(int task)
        {
            int constraint = _taskIds[task] - _layout.Chains.Length;
            return !_onlyUsed || (constraint < 0 ? _layout.Chains[_taskIds[task]].Active : _layout.Constraints[constraint].Moves);
        }

        private bool HaveSameWriters(int node, int other)
        {
            int count = _firstWriter[node + 1] - _firstWriter[node];
            if (_firstWriter[other + 1] - _firstWriter[other] != count) return false;
            for (int i = 0; i < count; i++)
                if (_writers[_firstWriter[node] + i] != _writers[_firstWriter[other] + i]) return false;
            return true;
        }

        private void AddRead(int node, bool isUsed)
        {
            int written = _writtenAbove[node];
            if (written >= 0) Add(TaskCount + written, isUsed || !_onlyUsed ? DependencyKind.Read : DependencyKind.Idle);
        }

        private void AddNode(int node)
        {
            if (_writtenAbove[node] != node) return;
            int above = WrittenAboveParent(node);
            if (above >= 0) Add(TaskCount + above, DependencyKind.Hierarchy);
            int mover = LastMover(node, TaskCount + node);
            if (mover >= 0) Add(mover, DependencyKind.Hierarchy);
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
            _hasIdle |= kind == DependencyKind.Idle;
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
