using UnityEngine;

namespace YanK.Yasp.Editor
{
    // A YASP Wind: an arrow where it blows, and the sphere of its range.
    internal static class WindPainter
    {
        // HandleUtility.GetHandleSize: the Move tool's arrows are this long, and the rings of the Rotate tool a bit larger.
        private const float kHandlePoints = 80f;

        // In sizes of a handle, from the center. The head is outside of the handles of the Move and Rotate tools, unless it points
        // almost at the camera.
        private const float kArrowLength = 2.5f;

        // In points on the screen, whichever way it points. A bright line on a dark one, so that it can be seen in front of anything.
        public const float kLinePoints = 3.5f;
        public const float kOutlinePoints = 7f;
        private const float kHeadPoints = 18f;
        private const float kHeadWidthPoints = 16f;

        // Seen along the wind: a ring, with a dot when it blows toward the camera and with a cross when it blows away from it.
        private const float kRingPoints = 22f;
        private const float kDotPoints = 5f;
        private const float kCrossPoints = 13f;

        // The sine of the angle to the line of sight. Closer to it, the arrow would be too short on the screen to see where it points.
        public const float kLeastSideways = 0.3f;

        // How much larger the dark shapes are than the bright ones on every side, in points.
        private const float kMargin = (kOutlinePoints - kLinePoints) * 0.5f;

        // Winds and grabbers have no handles, so None shows nothing.
        public static bool IsShown(SceneDisplay display, bool isSelected) =>
            display == SceneDisplay.All || (display == SceneDisplay.Selected && isSelected);

        public static WindSign FindSign(YaspWind wind, in Viewpoint view)
        {
            Transform transform = YaspSceneView.Shown(wind.transform);
            Vector3 center = transform.position;
            Vector3 forward = transform.rotation * Vector3.forward;
            Vector3 toward = view.TowardCamera(center);
            float point = view.PointSize(center);
            var sign = new WindSign { Center = center, TowardCamera = toward };
            sign.Outline.Width = kOutlinePoints;
            sign.Fill.Width = kLinePoints;

            float sideways = Vector3.Cross(forward, toward).magnitude;
            if (sideways < kLeastSideways)
            {
                sign.Outline.Ring = sign.Fill.Ring = kRingPoints * point;
                if (Vector3.Dot(forward, toward) > 0f)
                {
                    sign.Shape = WindShape.Toward;
                    sign.Fill.Dot = kDotPoints * point;
                    sign.Outline.Dot = (kDotPoints + kMargin) * point;
                    return sign;
                }
                sign.Shape = WindShape.Away;
                // Across the screen at 45 degrees.
                Vector3 x = Vector3.Cross(view.Up, toward).normalized, y = Vector3.Cross(toward, x);
                Vector3 a = (x + y) * (0.70710678f * point), b = (x - y) * (0.70710678f * point);
                AddCross(ref sign.Fill, center, a, b, kCrossPoints);
                AddCross(ref sign.Outline, center, a, b, kCrossPoints + kMargin);
                return sign;
            }

            sign.Shape = WindShape.Arrow;
            Vector3 tip = center + forward * (kArrowLength * kHandlePoints * point);
            // One point on the screen near the tip, along the arrow and across it.
            float tipPoint = view.PointSize(tip);
            Vector3 along = forward * (tipPoint / sideways), across = Marks.AcrossView(forward, tip, view) * tipPoint;

            // On the screen, in points from the tip. The outline is the head made larger around the middle of its inner circle, which
            // moves every side out by the margin.
            float length = kHeadPoints, half = kHeadWidthPoints * 0.5f, side = Mathf.Sqrt(length * length + half * half);
            float middle = -length * side / (half + side), inner = length * half / (half + side), grow = (inner + kMargin) / inner;
            float outlineBack = middle + (-length - middle) * grow;
            SetHead(ref sign.Fill, tip, along, across, 0f, -length, half);
            SetHead(ref sign.Outline, tip, along, across, middle * (1f - grow), outlineBack, half * grow);
            sign.Fill.From = center;
            sign.Fill.To = tip - along * length;
            sign.Outline.From = center - forward * (point / sideways * kMargin);
            sign.Outline.To = tip + along * outlineBack;
            return sign;
        }

        public static void AddRange(LineBuffer lines, YaspWind wind, in Viewpoint view)
        {
            Transform transform = YaspSceneView.Shown(wind.transform);
            AddSphere(lines, transform.position, transform.rotation, wind.Range, view);
        }

        // Nothing when the radius is 0: a wind that blows everywhere, or a grabber that reaches only as far as the surface of a bone.
        public static void AddSphere(LineBuffer lines, Vector3 center, Quaternion rotation, float radius, in Viewpoint view)
        {
            if (!(radius > 0f)) return;
            Vector3 x = rotation * Vector3.right * radius, y = rotation * Vector3.up * radius, z = rotation * Vector3.forward * radius;
            int segments = Marks.Segments(radius / view.PointSize(center));
            lines.AddCircle(center, x, y, segments);
            lines.AddCircle(center, y, z, segments);
            lines.AddCircle(center, z, x, segments);
            Marks.AddBall(lines, center, radius, view);
        }

        private static void SetHead(ref WindLayer layer, Vector3 tip, Vector3 along, Vector3 across, float front, float back, float half)
        {
            layer.Tip = tip + along * front;
            layer.Left = tip + along * back + across * half;
            layer.Right = tip + along * back - across * half;
        }

        private static void AddCross(ref WindLayer layer, Vector3 center, Vector3 a, Vector3 b, float points)
        {
            layer.From = center - a * points;
            layer.To = center + a * points;
            layer.From2 = center - b * points;
            layer.To2 = center + b * points;
        }
    }

    internal enum WindShape
    {
        Arrow,
        Toward,
        Away
    }

    // What a wind draws with Handles, whose lines can be thick: the sign in its colour on top of a larger dark one.
    internal struct WindSign
    {
        public WindShape Shape;
        public Vector3 Center;

        // Unit vector. The ring and the dot face the camera.
        public Vector3 TowardCamera;

        public WindLayer Outline;
        public WindLayer Fill;
    }

    internal struct WindLayer
    {
        // Of the lines and of the ring, in points.
        public float Width;

        // Arrow: the line, which ends where the head starts. Away: the two lines of the cross.
        public Vector3 From, To, From2, To2;

        // Arrow: the head, a solid triangle.
        public Vector3 Tip, Left, Right;

        // In meters. Toward and Away: the ring around the center. Toward: the dot in it.
        public float Ring, Dot;
    }
}
