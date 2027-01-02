using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    internal static class ColliderPainter
    {
        // A plane has no end, so it looks equally large at any distance.
        public const float PlanePoints = 60f;

        private const float kArrowPoints = 35f;
        private const float kHeadPoints = 10f;
        private const float kTickPoints = 8f;

        public static PlacedFrame FrameOf(YaspCollider collider) =>
            new PlacedFrame(YaspSceneView.Shown(collider.Subject), collider.Position, collider.RotationDegrees);

        public static void AddOutline(LineBuffer lines, YaspCollider collider, in Viewpoint view)
        {
            PlacedFrame frame = FrameOf(collider);
            Vector3 x = frame.Rotation * Vector3.right, y = frame.Rotation * Vector3.up, z = frame.Rotation * Vector3.forward;
            PlacedCollider placed = ChainCollision.Place(SceneDescriptionBuilder.ReadCollider(collider), PlacedFrame.Pose(YaspSceneView.Shown(collider.Subject)));
            float radius = placed.Radius;
            switch (collider.Shape)
            {
                case ColliderShape.Sphere:
                    AddSphere(lines, frame.Position, x * radius, y * radius, z * radius, view);
                    if (collider.KeepInside) AddTicks(lines, frame.Position, x, y, radius, 8, view);
                    break;
                case ColliderShape.Capsule:
                    float half = placed.HalfHeight;
                    AddCapsule(lines, frame.Position, x * radius, y, z * radius, radius, half, view);
                    if (!collider.KeepInside) break;
                    AddTicks(lines, frame.Position + y * half, x, z, radius, 4, view);
                    AddTicks(lines, frame.Position - y * half, x, z, radius, 4, view);
                    break;
                case ColliderShape.Plane:
                    AddPlane(lines, frame.Position, x, y, z, view);
                    break;
            }
        }

        private static void AddSphere(LineBuffer lines, Vector3 center, Vector3 x, Vector3 y, Vector3 z, in Viewpoint view)
        {
            float radius = x.magnitude;
            int segments = Marks.Segments(radius / view.PointSize(center));
            lines.AddCircle(center, x, y, segments);
            lines.AddCircle(center, y, z, segments);
            lines.AddCircle(center, z, x, segments);
            Marks.AddBall(lines, center, radius, view);
        }

        private static void AddCapsule(LineBuffer lines, Vector3 center, Vector3 x, Vector3 up, Vector3 z, float radius, float half, in Viewpoint view)
        {
            Vector3 top = center + up * half, bottom = center - up * half;
            if (half <= 0f)
            {
                AddSphere(lines, center, x, up * radius, z, view);
                return;
            }
            int segments = Marks.Segments(radius / view.PointSize(center));
            lines.AddCircle(top, x, z, segments);
            lines.AddCircle(bottom, x, z, segments);
            lines.AddArc(top, x, up * radius, 0f, 180f, segments / 2);
            lines.AddArc(top, z, up * radius, 0f, 180f, segments / 2);
            lines.AddArc(bottom, x, -up * radius, 0f, 180f, segments / 2);
            lines.AddArc(bottom, z, -up * radius, 0f, 180f, segments / 2);
            lines.AddLine(top + x, bottom + x);
            lines.AddLine(top - x, bottom - x);
            lines.AddLine(top + z, bottom + z);
            lines.AddLine(top - z, bottom - z);
        }

        // The arrow points to the side where bones can be. That is always the same one (collision.md, C7).
        private static void AddPlane(LineBuffer lines, Vector3 center, Vector3 x, Vector3 y, Vector3 z, in Viewpoint view)
        {
            float point = view.PointSize(center);
            x *= PlanePoints * point;
            z *= PlanePoints * point;
            for (int i = -2; i <= 2; i++)
            {
                lines.AddLine(center + x * (i / 2f) - z, center + x * (i / 2f) + z);
                lines.AddLine(center + z * (i / 2f) - x, center + z * (i / 2f) + x);
            }
            Marks.AddArrow(lines, center, center + y * (kArrowPoints * point), kHeadPoints, view);
        }

        // Short arrows from the surface to the inside, where bones are kept.
        private static void AddTicks(LineBuffer lines, Vector3 center, Vector3 a, Vector3 b, float radius, int count, in Viewpoint view)
        {
            float length = Mathf.Min(kTickPoints * 2f * view.PointSize(center), radius * 0.6f);
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                Vector3 direction = a * Mathf.Cos(angle) + b * Mathf.Sin(angle);
                Marks.AddArrow(lines, center + direction * radius, center + direction * (radius - length), kTickPoints, view);
            }
        }
    }
}
