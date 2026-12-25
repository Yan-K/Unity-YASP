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
    // and its colliders, each including the nodes above. Inactive tasks and colliders count too, because turning one on doesn't
    // build the graph again.
    internal sealed class TaskGraph
    {
        public readonly SimTask[] Tasks;

        // In the order of their highest task. Tasks of different islands never touch the same nodes, except to read ones that
        // nothing writes.
        public readonly Island[] Islands;

        public readonly TaskLoop[] Loops;
        public readonly SharedNode[] SharedNodes;

        // Places in SimLayout.Sources and SimLayout.ChainColliders, and constraints with an UpNode, whose node is moved by the same
        // task or one that runs later. Only loops have these.
        public readonly int[] LateSources = Array.Empty<int>();
        public readonly int[] LateUpNodes = Array.Empty<int>();
        public readonly int[] LateColliders = Array.Empty<int>();

        // For each of LateSources and LateUpNodes: the root of the highest chain among those tasks, or -1 if they are all constraints.
        public readonly int[] LateSourceChains = Array.Empty<int>();
        public readonly int[] LateUpNodeChains = Array.Empty<int>();

        public TaskGraph(SimLayout layout, SimDescription description)
        {
            using var work = new WorkArrays();
            var dependencies = new TaskDependencies(layout, description, work);
            var sorter = new TaskSorter(dependencies, work);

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
            for (int i = 0, loop = 0; i < Tasks.Length; i++)
            {
                int task = sorter.Order[i];
                int place = next[islandOf[task]]++;
                Tasks[place] = dependencies.Task(task);
                places[task] = place;
                if (sorter.LoopLengths[i] > 0) Loops[loop++] = new TaskLoop { FirstTask = place, TaskCount = sorter.LoopLengths[i] };
            }

            SharedNodes = FindSharedNodes(layout, dependencies);
            if (Loops.Length > 0)
                FindLateReads(layout, dependencies, places, out LateSources, out LateSourceChains, out LateUpNodes, out LateUpNodeChains, out LateColliders);
        }

        // Times are places in Tasks, so a node is late when its time isn't before the task that reads it.
        private void FindLateReads(
            SimLayout layout, TaskDependencies dependencies, int[] places, out int[] lateSources, out int[] lateSourceChains, out int[] lateUpNodes,
            out int[] lateUpNodeChains, out int[] lateColliders)
        {
            int[] finalTimes = dependencies.FinalTimes(places);
            var sources = new List<int>();
            var sourceChains = new List<int>();
            var upNodes = new List<int>();
            var upNodeChains = new List<int>();
            var colliders = new List<int>();
            foreach (TaskLoop loop in Loops)
            {
                for (int place = loop.FirstTask; place < loop.FirstTask + loop.TaskCount; place++)
                {
                    int index = Tasks[place].Index;
                    if (Tasks[place].Kind == TaskKind.Chain)
                    {
                        ChainRecord chain = layout.Chains[index];
                        for (int i = chain.FirstCollider; i < chain.FirstCollider + chain.ColliderCount; i++)
                            if (finalTimes[layout.Colliders[layout.ChainColliders[i].Index].Node] >= place) colliders.Add(i);
                    }
                    else
                    {
                        ConstraintRecord constraint = layout.Constraints[index];
                        for (int i = constraint.FirstSource; i < constraint.FirstSource + constraint.SourceCount; i++)
                        {
                            if (finalTimes[layout.Sources[i].Node] < place) continue;
                            sources.Add(i);
                            sourceChains.Add(dependencies.HighestChainRoot(layout.Sources[i].Node, places, place));
                        }
                        if (constraint.UpNode < 0 || finalTimes[constraint.UpNode] < place) continue;
                        upNodes.Add(index);
                        upNodeChains.Add(dependencies.HighestChainRoot(constraint.UpNode, places, place));
                    }
                }
            }
            lateSources = sources.ToArray();
            lateSourceChains = sourceChains.ToArray();
            lateUpNodes = upNodes.ToArray();
            lateUpNodeChains = upNodeChains.ToArray();
            lateColliders = colliders.ToArray();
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
