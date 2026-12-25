namespace YanK.Yasp.Core
{
    // Orders the tasks of a loop. A task runs once it isn't waiting for anything. When all of them are waiting, the first one in
    // Inspector order goes first, out of those that only wait for a source or collider (constraints.md, C21). It reads a result from
    // before. WAITING FOR DATA: only loops of two constraints were measured.
    //
    // If even those don't exist, the hierarchy contradicts the order on shared nodes, and the hierarchy has to give way. The highest
    // one goes first then. The order on shared nodes can't contradict itself, so there is always a task to run.
    internal sealed class LoopSorter
    {
        private const int kNone = -1;

        private readonly TaskDependencies _graph;
        private readonly Components _components;

        // For each kind of dependency, how many of them every vertex still waits for.
        private readonly int[][] _waiting = new int[3][];

        // The dependencies on each vertex, as linked lists.
        private readonly int[] _firstUse;
        private readonly int[] _nextUse;
        private readonly int[] _user;

        private readonly int[] _done;

        // A binary heap with the lowest number on top. A vertex is added again every time it gets closer to being ready.
        private readonly int[] _heap;
        private int _heapCount;

        public LoopSorter(TaskDependencies graph, Components components, WorkArrays work)
        {
            _graph = graph;
            _components = components;
            int vertices = graph.VertexCount;
            int dependencies = graph.First(vertices);
            for (int i = 0; i < _waiting.Length; i++) _waiting[i] = work.Rent(vertices, 0);
            _firstUse = work.Rent(vertices, kNone);
            _nextUse = work.Rent(dependencies, kNone);
            _user = work.Rent(dependencies, 0);
            _done = work.Rent(vertices, 0);
            _heap = work.Rent((1 + _waiting.Length) * vertices, 0);
        }

        // Writes the tasks of one component to order, starting at place. Returns how many there are.
        public int Sort(int component, int[] order, int place)
        {
            int first = _components.First[component];
            int end = _components.First[component + 1];
            int taskCount = 0;
            for (int i = first; i < end; i++)
            {
                int vertex = _components.Vertices[i];
                if (vertex < _graph.TaskCount) taskCount++;
                for (int dependency = _graph.First(vertex); dependency < _graph.First(vertex + 1); dependency++)
                {
                    int target = _graph.Target(dependency);
                    if (_components.Of[target] != component) continue;
                    _waiting[(int)_graph.Kind(dependency)][vertex]++;
                    _user[dependency] = vertex;
                    _nextUse[dependency] = _firstUse[target];
                    _firstUse[target] = dependency;
                }
            }

            _heapCount = 0;
            for (int i = first; i < end; i++) AddIfPossible(_components.Vertices[i]);
            int last = place + taskCount;
            while (place < last)
            {
                int vertex = TakeLowest();
                if (_done[vertex] != 0) continue;
                _done[vertex] = 1;
                if (vertex < _graph.TaskCount) order[place++] = vertex;
                for (int use = _firstUse[vertex]; use != kNone; use = _nextUse[use])
                {
                    int user = _user[use];
                    if (--_waiting[(int)_graph.Kind(use)][user] == 0 && _done[user] == 0) AddIfPossible(user);
                }
            }
            return taskCount;
        }

        // The number in the heap decides what goes first: nodes, then tasks that wait for nothing, then those that wait for reads,
        // and last those that also wait for the hierarchy.
        private void AddIfPossible(int vertex)
        {
            int vertices = _graph.VertexCount;
            bool reads = _waiting[(int)DependencyKind.Read][vertex] > 0;
            bool hierarchy = _waiting[(int)DependencyKind.Hierarchy][vertex] > 0;
            if (vertex >= _graph.TaskCount)
            {
                if (!hierarchy) Push(vertex - vertices);
            }
            else if (_waiting[(int)DependencyKind.SameNode][vertex] == 0)
            {
                Push(hierarchy ? 2 * vertices + vertex : reads ? vertices + _graph.InspectorPlace(vertex) : vertex);
            }
        }

        private int TakeLowest()
        {
            int vertices = _graph.VertexCount;
            int number = Pop();
            return number >= vertices && number < 2 * vertices ? _graph.TaskAtInspectorPlace(number - vertices) : (number + vertices) % vertices;
        }

        private void Push(int number)
        {
            int at = _heapCount++;
            while (at > 0)
            {
                int parent = (at - 1) / 2;
                if (_heap[parent] <= number) break;
                _heap[at] = _heap[parent];
                at = parent;
            }
            _heap[at] = number;
        }

        private int Pop()
        {
            int lowest = _heap[0];
            int moved = _heap[--_heapCount];
            int at = 0;
            while (2 * at + 1 < _heapCount)
            {
                int child = 2 * at + 1;
                if (child + 1 < _heapCount && _heap[child + 1] < _heap[child]) child++;
                if (_heap[child] >= moved) break;
                _heap[at] = _heap[child];
                at = child;
            }
            _heap[at] = moved;
            return lowest;
        }
    }
}
