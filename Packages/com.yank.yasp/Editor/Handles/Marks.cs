using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Small signs and outlines that face the camera. Sizes in points look the same at any distance.
    internal static class Marks
    {
        public static void AddDiamond(LineBuffer lines, Vector3 center, float points, in Viewpoint view)
        {
            float size = points * view.PointSize(center);
            Vector3 x = view.Right * size, y = view.Up * size;
            lines.AddLine(center + x, center + y);
            lines.AddLine(center + y, center - x);
            lines.AddLine(center - x, center - y);
            lines.AddLine(center - y, center + x);
        }

        public static void AddCross(LineBuffer lines, Vector3 center, float points, in Viewpoint view)
        {
            float size = points * view.PointSize(center);
            Vector3 a = (view.Right + view.Up) * size, b = (view.Right - view.Up) * size;
            lines.AddLine(center - a, center + a);
            lines.AddLine(center - b, center + b);
        }

        public static void AddDot(LineBuffer lines, Vector3 center, float points, in Viewpoint view)
        {
            float size = points * view.PointSize(center);
            lines.AddCircle(center, view.Right * size, view.Up * size, 8);
        }

        // From, to and the two lines of the head.
        public static void AddArrow(LineBuffer lines, Vector3 from, Vector3 to, float headPoints, in Viewpoint view)
        {
            lines.AddLine(from, to);
            Vector3 way = to - from;
            float length = way.magnitude;
            if (!(length > 0f)) return;
            way /= length;
            float head = Mathf.Min(headPoints * view.PointSize(to), length);
            Vector3 side = AcrossView(way, to, view) * (head * 0.5f);
            lines.AddLine(to, to - way * head + side);
            lines.AddLine(to, to - way * head - side);
        }

        // The outline of a ball as the camera sees it: closer and smaller than the widest circle.
        public static void AddBall(LineBuffer lines, Vector3 center, float radius, in Viewpoint view)
        {
            float points = radius / view.PointSize(center);
            if (!(points > 1f)) return;
            GetOutline(center, radius, view, out Vector3 middle, out Vector3 x, out Vector3 y);
            lines.AddCircle(middle, x, y, Segments(points));
        }

        // Fewer for small circles, which are many.
        public static int Segments(float radiusInPoints) => radiusInPoints < 6f ? 8 : radiusInPoints < 24f ? 16 : radiusInPoints < 120f ? 32 : 64;

        // Unit vector that is at a right angle to the direction and to the line of sight.
        public static Vector3 AcrossView(Vector3 direction, Vector3 place, in Viewpoint view)
        {
            Vector3 across = Vector3.Cross(direction, view.TowardCamera(place));
            float length = across.magnitude;
            return length > 0.001f ? across / length : view.Right;
        }

        private static void GetOutline(Vector3 center, float radius, in Viewpoint view, out Vector3 middle, out Vector3 x, out Vector3 y)
        {
            Vector3 toward = view.TowardCamera(center);
            float distance = (view.Position - center).magnitude;
            // From far away, or from inside of the ball, it is the widest circle.
            float part = view.IsOrthographic || distance <= radius ? 0f : radius / distance;
            middle = center + toward * (radius * part);
            float seen = radius * Mathf.Sqrt(1f - part * part);
            x = Vector3.Cross(view.Up, toward).normalized * seen;
            y = Vector3.Cross(toward, x);
        }
    }
}
