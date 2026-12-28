namespace YanK.Yasp.Core
{
    // Works out World from OutputLocal. Anything that changes OutputLocal has to call this before the next task runs.
    internal static class Hierarchy
    {
        // Parents have to be up to date.
        public static void UpdateNode(ref SimData data, int node)
        {
            if (data.Nodes[node].Has(NodeFlags.WorldInput)) return;
            data.World[node] = data.ParentWorld(node).Child(data.OutputLocal[node]);
        }

        // The node and everything below it. Islands can do this at the same time: two tasks that write to the same branch
        // depend on each other, so they are in the same island.
        public static void UpdateBranch(ref SimData data, int node)
        {
            int end = data.Nodes[node].SubtreeEnd;
            for (int i = node; i < end; i++) UpdateNode(ref data, i);
        }

        // Only what comes after the last one in that branch. Everything before has to be up to date.
        public static void UpdateBranchAfter(ref SimData data, int node, int last)
        {
            int end = data.Nodes[node].SubtreeEnd;
            for (int i = last + 1; i < end; i++) UpdateNode(ref data, i);
        }

        // Only the nodes on the way from one that is up to date to another one below it, without those two.
        public static void UpdateWay(ref SimData data, int from, int to)
        {
            for (int node = from + 1; node < to;)
            {
                bool isOnTheWay = data.Nodes[node].SubtreeEnd > to;
                if (isOnTheWay) UpdateNode(ref data, node);
                node = isOnTheWay ? node + 1 : data.Nodes[node].SubtreeEnd;
            }
        }
    }
}
