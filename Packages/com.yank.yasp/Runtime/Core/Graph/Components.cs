using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Groups the vertices that depend on each other, directly or through others (Tarjan's algorithm for strongly connected
    // components). A vertex that isn't in a loop gets a group of its own. The time it takes grows with the number of
    // dependencies, not with its square. A struct like the sorters, so that sorting again leaves nothing for the garbage collector.
    internal readonly struct Components
    {
        public readonly int Count;

        // The group of each vertex. Groups come after the ones they depend on. -1 for nodes that no task needs.
        public readonly int[] Of;

        // The vertices of group i are the ones from First[i] to First[i + 1], lowest number first.
        public readonly int[] Vertices;
        public readonly int[] First;

        private const int kNone = -1;

        public Components(TaskDependencies graph, WorkArrays work)
        {
            // When each vertex was first reached, and the earliest one it leads back to that has no group yet.
            int[] reached = work.Rent(graph.VertexCount, kNone);
            int[] earliest = work.Rent(graph.VertexCount, 0);
            int reachedCount = 0;

            // Vertices without a group.
            int[] open = work.Rent(graph.VertexCount, 0);
            int openCount = 0;

            // From the task it started with to the current vertex. Not recursive, as this can be thousands of levels deep.
            int[] path = work.Rent(graph.VertexCount, 0);
            int[] next = work.Rent(graph.VertexCount, 0);

            Of = work.Rent(graph.VertexCount, kNone);
            Count = 0;
            for (int start = 0; start < graph.TaskCount; start++)
            {
                int entered = reached[start] == kNone ? start : kNone;
                int depth = 0;
                while (entered != kNone || depth > 0)
                {
                    if (entered != kNone)
                    {
                        reached[entered] = earliest[entered] = reachedCount++;
                        next[entered] = graph.First(entered);
                        open[openCount++] = entered;
                        path[depth++] = entered;
                        entered = kNone;
                    }

                    int vertex = path[depth - 1];
                    if (next[vertex] < graph.First(vertex + 1))
                    {
                        int target = graph.Target(next[vertex]++);
                        if (reached[target] == kNone) entered = target;
                        else if (Of[target] == kNone) earliest[vertex] = math.min(earliest[vertex], reached[target]);
                        continue;
                    }

                    if (earliest[vertex] == reached[vertex])
                    {
                        do Of[open[--openCount]] = Count; while (open[openCount] != vertex);
                        Count++;
                    }
                    if (--depth > 0) earliest[path[depth - 1]] = math.min(earliest[path[depth - 1]], earliest[vertex]);
                }
            }

            First = work.Rent(Count + 1, 0);
            Vertices = work.Rent(reachedCount, 0);
            for (int vertex = 0; vertex < graph.VertexCount; vertex++)
                if (Of[vertex] != kNone) First[Of[vertex] + 1]++;
            for (int i = 0; i < Count; i++)
            {
                next[i] = First[i];
                First[i + 1] += First[i];
            }
            for (int vertex = 0; vertex < graph.VertexCount; vertex++)
                if (Of[vertex] != kNone) Vertices[next[Of[vertex]]++] = vertex;
        }
    }
}
