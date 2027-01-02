namespace YanK.Yasp.Core
{
    // Puts tasks in an order where everything a task depends on comes before it, as far as loops allow. Constraints that don't
    // depend on any chain go first, so that all chains can start together from where those put them (mixed.md, M7). Apart from that,
    // tasks that don't depend on each other go from the top of the hierarchy down, except that a task brings along what it depends on.
    // In a loop only what makes a difference now counts, so most of them aren't one any more.
    internal readonly struct TaskSorter
    {
        // The vertices of TaskDependencies that are tasks, in the order to run them.
        public readonly int[] Order;

        // For the place in Order where a loop starts, how many tasks it has. 0 everywhere else.
        public readonly int[] LoopLengths;

        public readonly int LoopCount;

        public TaskSorter(TaskDependencies graph, WorkArrays work)
        {
            Order = work.Rent(graph.TaskCount, 0);
            LoopLengths = work.Rent(graph.TaskCount, 0);
            LoopCount = 0;
            var components = new Components(graph, work);
            if (graph.DropIdle(components)) components = new Components(graph, work);
            int[] needsChain = FindNeedsChain(graph, components, work);
            var loopSorter = default(LoopSorter);
            int placed = 0;
            for (int k = 0; k < 2 * components.Count; k++)
            {
                int i = k % components.Count;
                if (needsChain[i] != k / components.Count) continue;
                int first = components.First[i];
                if (components.First[i + 1] - first == 1)
                {
                    int vertex = components.Vertices[first];
                    if (vertex < graph.TaskCount) Order[placed++] = vertex;
                    continue;
                }

                // Nodes never wait for each other in a loop, so there is at least one task in it.
                if (LoopCount == 0) loopSorter = new LoopSorter(graph, components, work);
                int count = loopSorter.Sort(i, Order, placed);
                LoopLengths[placed] = count;
                LoopCount++;
                placed += count;
            }
        }

        // For each component: 1 if there is a chain in it or in anything that it depends on, otherwise 0.
        private static int[] FindNeedsChain(TaskDependencies graph, Components components, WorkArrays work)
        {
            int[] needsChain = work.Rent(components.Count, 0);
            for (int i = 0; i < components.Count; i++)
            {
                for (int k = components.First[i]; k < components.First[i + 1]; k++)
                {
                    int vertex = components.Vertices[k];
                    if (vertex < graph.TaskCount && graph.Task(vertex).Kind == TaskKind.Chain) needsChain[i] = 1;
                    for (int d = graph.First(vertex); d < graph.First(vertex + 1); d++) needsChain[i] |= needsChain[components.Of[graph.Target(d)]];
                }
            }
            return needsChain;
        }
    }
}
