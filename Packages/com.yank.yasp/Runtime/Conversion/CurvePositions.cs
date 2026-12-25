namespace YanK.Yasp
{
    // Where one joint of a chain is on the curves of the settings: 0 is the root, 1 the end of the longest branch.
    // Counted in bones, and not by their length. Tips are bones too, and so are joints that stay still because more than one bone starts
    // there (chain.md, N1 and N5).
    internal struct CurvePosition
    {
        // For the bone that starts at the joint, so the last bone is at 1. Every setting uses this one except for the radius.
        public float Bone;

        // Of the joint itself, for the radius (collision.md, C5). Its bone ends at EndOfBone.
        public float Joint;
        public float EndOfBone;
    }

    internal static class CurvePositions
    {
        // Parents are indices into the same list, and come before their children.
        public static CurvePosition[] Find(int[] parents, BranchMode branchMode)
        {
            var children = new int[parents.Length];
            for (int i = 1; i < parents.Length; i++) children[parents[i]]++;

            // How many are above each joint, and where the last one ends that turns.
            var depths = new int[parents.Length];
            int deepest = 0;
            for (int i = 0; i < parents.Length; i++)
            {
                if (i > 0) depths[i] = depths[parents[i]] + 1;
                if (HasBone(children[i], branchMode)) deepest = System.Math.Max(deepest, depths[i] + 1);
            }

            var positions = new CurvePosition[parents.Length];
            if (deepest == 0) return positions;
            for (int i = 0; i < parents.Length; i++)
            {
                // Nothing has to turn at the end of the longest branch.
                positions[i].Joint = System.Math.Min((float)depths[i] / deepest, 1f);
                if (!HasBone(children[i], branchMode)) continue;
                positions[i].EndOfBone = (float)(depths[i] + 1) / deepest;
                if (deepest > 1) positions[i].Bone = (float)depths[i] / (deepest - 1);
            }
            return positions;
        }

        // Whether a joint with this many joints below it turns (chain.md, N1).
        public static bool HasBone(int children, BranchMode branchMode) => children == 1 || (children > 1 && branchMode != BranchMode.Still);
    }
}
