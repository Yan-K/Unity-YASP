using System;
using System.Collections.Generic;

namespace YanK.Yasp.Core
{
    // Tasks that wait for each other, or a single one that waits for itself. They are next to each other in SimLayout.Tasks,
    // in the order they run. Allowed, but some of them use a result from before, so the Inspector should point it out.
    public struct TaskLoop
    {
        public int FirstTask;
        public int TaskCount;
    }

    // A node that both a chain and a constraint control. Allowed, the chain starts from the result of the constraint, but the
    // Inspector should point it out.
    public struct SharedNode
    {
        public int Node;
        public int Chain;
        public int Constraint;
    }

    // Decides in which order chains and constraints run, and which of them can run at the same time.
    //
    // A task depends on everything that moves what it reads: the parents of the nodes it writes, its sources, what defines up for it
    // and its colliders, each including the nodes above. Inactive tasks and colliders count too, and so does what has no weight, because
    // turning something on doesn't build the graph again. Where that makes a loop, Sort finds the order for what is on.
    internal sealed class TaskGraph
    {
        // Sort changes the order, but not in which island a task is.
        public readonly SimTask[] Tasks;

        // In the order of their highest task. Tasks of different islands never touch the same nodes, except to read ones that
        // nothing writes.
        public readonly Island[] Islands;

        // With everything on. After Sort, their tasks can be anywhere in the island.
        public readonly TaskLoop[] Loops;
        public readonly SharedNode[] SharedNodes;

        // Places in SimLayout.Sources and SimLayout.ChainColliders, and constraints with an UpNode, whose node is moved by the same
        // task or one that runs later. Only loops have these.
        public readonly List<int> LateSources = new List<int>();
        public readonly List<int> LateUpNodes = new List<int>();
        public readonly List<int> LateColliders = new List<int>();

        // For each of LateSources and LateUpNodes: the root of the highest chain among those tasks, or -1 if they are all constraints.
        public readonly List<int> LateSourceChains = new List<int>();
        public readonly List<int> LateUpNodeChains = new List<int>();

        private readonly SimLayout _layout;
        private readonly TaskDependencies _dependencies;
        private readonly WorkArrays _work = new WorkArrays();

        // For each task of _dependencies: its island, or -1 if there is no loop in that. Only with loops.
        private readonly int[] _loopIslands;

        public TaskGraph(SimLayout layout, SimDescription description)
        {
            using WorkArrays work = _work;
            var dependencies = new TaskDependencies(layout, description);
            dependencies.Find(work, false);
            var sorter = new TaskSorter(dependencies, work);
            _layout = layout;
            _dependencies = dependencies;

            // Vertices that are connected in any direction get the same island.
            int[] connected = work.Rent(dependencies.VertexCount, 0);
            for (int vertex = 0; vertex < dependencies.VertexCount; vertex++) connected[vertex] = vertex;
            for (int vertex = 0; vertex < dependencies.VertexCount; vertex++)
                for (int i = dependencies.First(vertex); i < dependencies.First(vertex + 1); i++)
                    Connect(connected, vertex, dependencies.Target(i));

            // The lowest number in an island is its highest task, so this numbers them from the top of the hierarchy down.
            int[] islandOf = work.Rent(dependencies.TaskCount, 0);
            int[] sizes = work.Rent(dependencies.TaskCount, 0);
            int islandCount = 0;
            for (int task = 0; task < dependencies.TaskCount; task++)
            {
                int first = FindFirst(connected, task);
                islandOf[task] = first == task ? islandCount++ : islandOf[first];
                sizes[islandOf[task]]++;
            }
            Islands = new Island[islandCount];
            int[] next = work.Rent(islandCount, 0);
            for (int i = 0, start = 0; i < islandCount; start += sizes[i++])
            {
                Islands[i] = new Island { FirstTask = start, TaskCount = sizes[i] };
                next[i] = start;
            }

            Tasks = new SimTask[dependencies.TaskCount];
            Loops = sorter.LoopCount == 0 ? Array.Empty<TaskLoop>() : new TaskLoop[sorter.LoopCount];
            int[] places = work.Rent(dependencies.TaskCount, 0);
            int[] hasLoop = work.Rent(islandCount, 0);
            for (int i = 0, loop = 0; i < Tasks.Length; i++)
            {
                int task = sorter.Order[i];
                int place = next[islandOf[task]]++;
                Tasks[place] = dependencies.Task(task);
                places[task] = place;
                if (sorter.LoopLengths[i] == 0) continue;
                Loops[loop++] = new TaskLoop { FirstTask = place, TaskCount = sorter.LoopLengths[i] };
                hasLoop[islandOf[task]] = 1;
            }

            SharedNodes = FindSharedNodes(layout, dependencies);
            if (Loops.Length == 0) return;
            _loopIslands = new int[dependencies.TaskCount];
            for (int task = 0; task < _loopIslands.Length; task++) _loopIslands[task] = hasLoop[islandOf[task]] != 0 ? islandOf[task] : -1;
            FindLateReads(places);
        }

        // Only with loops: puts the tasks in the order for what is on in the layout now and has a weight, as if there was nothing else. Islands
        // without a loop stay as they are, because their order is right for everything. Nothing is left for the garbage collector.
        public void Sort()
        {
            using WorkArrays work = _work;
            _dependencies.Find(work, true);
            var sorter = new TaskSorter(_dependencies, work);
            int[] next = work.Rent(Islands.Length, 0);
            for (int i = 0; i < Islands.Length; i++) next[i] = Islands[i].FirstTask;
            int[] places = work.Rent(_dependencies.TaskCount, 0);
            for (int i = 0; i < Tasks.Length; i++)
            {
                int task = sorter.Order[i];
                int island = _loopIslands[task];
                if (island < 0) continue;
                places[task] = next[island]++;
                Tasks[places[task]] = _dependencies.Task(task);
            }
            FindLateReads(places);
        }

        // Places are those in Tasks, and only of tasks in _loopIslands. A node is late when the last task that moves it isn't before the one that
        // reads it.
        private void FindLateReads(int[] places)
        {
            LateSources.Clear();
            LateSourceChains.Clear();
            LateUpNodes.Clear();
            LateUpNodeChains.Clear();
            LateColliders.Clear();
            int[] finalTimes = _dependencies.FinalTimes(places);
            for (int task = 0; task < _loopIslands.Length; task++)
            {
                if (_loopIslands[task] < 0 || !_dependencies.IsOn(task)) continue;
                int place = places[task];
                int index = _dependencies.Task(task).Index;
                if (_dependencies.Task(task).Kind == TaskKind.Chain)
                {
                    ChainRecord chain = _layout.Chains[index];
                    for (int i = chain.FirstCollider; i < chain.FirstCollider + chain.ColliderCount; i++)
                        if (finalTimes[_layout.Colliders[_layout.ChainColliders[i].Index].Node] >= place) LateColliders.Add(i);
                    continue;
                }
                ConstraintRecord constraint = _layout.Constraints[index];
                for (int i = constraint.FirstSource; i < constraint.FirstSource + constraint.SourceCount; i++)
                {
                    if (finalTimes[_layout.Sources[i].Node] < place) continue;
                    LateSources.Add(i);
                    LateSourceChains.Add(_dependencies.HighestChainRoot(_layout.Sources[i].Node, places, place));
                }
                if (constraint.UpNode < 0 || finalTimes[constraint.UpNode] < place) continue;
                LateUpNodes.Add(index);
                LateUpNodeChains.Add(_dependencies.HighestChainRoot(constraint.UpNode, places, place));
            }
        }

        private static SharedNode[] FindSharedNodes(SimLayout layout, TaskDependencies dependencies)
        {
            int count = 0;
            foreach (ConstraintRecord constraint in layout.Constraints)
                for (int place = dependencies.LastChainAt(constraint.Target); place >= 0; place = dependencies.ChainBefore(place)) count++;
            if (count == 0) return Array.Empty<SharedNode>();

            var shared = new SharedNode[count];
            for (int i = 0, next = 0; i < layout.Constraints.Length; i++)
            {
                int node = layout.Constraints[i].Target;
                for (int place = dependencies.LastChainAt(node); place >= 0; place = dependencies.ChainBefore(place))
                    shared[next++] = new SharedNode { Node = node, Chain = dependencies.ChainIndex(place), Constraint = i };
            }
            return shared;
        }

        private static int FindFirst(int[] connected, int vertex)
        {
            while (connected[vertex] != vertex)
            {
                connected[vertex] = connected[connected[vertex]];
                vertex = connected[vertex];
            }
            return vertex;
        }

        private static void Connect(int[] connected, int a, int b)
        {
            a = FindFirst(connected, a);
            b = FindFirst(connected, b);
            if (a < b) connected[b] = a;
            else connected[a] = b;
        }
    }
}
