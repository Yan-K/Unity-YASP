using UnityEngine;

namespace YanK.Yasp.Editor
{
    internal static class ChainPainter
    {
        private const float kJointPoints = 3.5f;
        private const float kTipPoints = 3.5f;
        private const float kExcludedPoints = 4f;
        private const float kDashPoints = 4f;

        // Uses ChainShape.Positions, like everything here.
        public static void AddBones(LineBuffer lines, ChainShape shape, in Viewpoint view)
        {
            Vector3[] positions = shape.Positions;
            for (int i = 0; i < shape.Count; i++)
            {
                if (shape.Parent(i) >= 0) lines.AddLine(positions[shape.Parent(i)], positions[i]);
                if (shape.IsTip(i)) Marks.AddDot(lines, positions[i], kTipPoints, view);
                else Marks.AddDiamond(lines, positions[i], kJointPoints, view);
            }
        }

        public static void AddExcluded(LineBuffer lines, ChainShape shape, in Viewpoint view)
        {
            foreach (Transform excluded in shape.Excluded)
            {
                Vector3 position = YaspSceneView.Shown(excluded).position;
                lines.AddDashes(YaspSceneView.Shown(excluded.parent).position, position, kDashPoints * view.PointSize(position));
                Marks.AddCross(lines, position, kExcludedPoints, view);
            }
        }

        // The outline of the whole chain: a ball at every joint, and the sides in between.
        public static void AddRadius(LineBuffer lines, ChainShape shape, in Viewpoint view)
        {
            CurveValue radius = shape.Chain.Radius;
            if (radius.Value <= 0f) return;
            for (int i = 0; i < shape.Count; i++)
            {
                float here = RadiusAt(radius, shape, i);
                Marks.AddBall(lines, shape.Positions[i], here, view);
                int parent = shape.Parent(i);
                if (parent >= 0) AddSides(lines, shape.Positions[parent], RadiusAt(radius, shape, parent, parent), shape.Positions[i], here, view);
            }
        }

        public static void AddLimits(LineBuffer lines, ChainShape shape, in Viewpoint view)
        {
            if (shape.Chain.LimitMode == LimitMode.None) return;
            for (int i = 0; i < shape.Count; i++)
            {
                if (LimitShape.TryGet(shape, i, out LimitShape limit) && limit.Size > 4f * view.PointSize(limit.Position)) limit.AddTo(lines);
            }
        }

        // In meters in the world, at the end of the bone that leads there. The root has none, so there it's the start of its own.
        public static float RadiusAt(in CurveValue radius, ChainShape shape, int index) => RadiusAt(radius, shape, index, shape.BoneTo(index));

        // A bone has one scale for both of its ends (collision.md, C4).
        private static float RadiusAt(in CurveValue radius, ChainShape shape, int index, int bone) =>
            Mathf.Max(radius.Evaluate(shape.CurvePositions[index].Joint), 0f) * shape.Scale(bone);

        // The two lines that touch both balls.
        private static void AddSides(LineBuffer lines, Vector3 from, float fromRadius, Vector3 to, float toRadius, in Viewpoint view)
        {
            Vector3 way = to - from;
            float length = way.magnitude;
            // One ball is inside the other.
            if (!(length > Mathf.Abs(fromRadius - toRadius))) return;
            if (Mathf.Max(fromRadius, toRadius) < view.PointSize(to)) return;
            way /= length;
            float lean = (fromRadius - toRadius) / length;
            Vector3 across = Marks.AcrossView(way, (from + to) / 2f, view) * Mathf.Sqrt(1f - lean * lean);
            Vector3 along = way * lean;
            lines.AddLine(from + (along + across) * fromRadius, to + (along + across) * toRadius);
            lines.AddLine(from + (along - across) * fromRadius, to + (along - across) * toRadius);
        }
    }
}
