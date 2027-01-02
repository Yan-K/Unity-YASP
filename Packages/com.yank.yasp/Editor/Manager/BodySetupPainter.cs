using UnityEngine;

namespace YanK.Yasp.Editor
{
    // The outlines of the colliders that Body Setup would place, before there are any. Drawn like those of YaspCollider.
    internal static class BodySetupPainter
    {
        public static void AddShape(LineBuffer lines, Transform bone, in BodyShape shape, in Viewpoint view)
        {
            if (bone == null || !shape.IsValid) return;
            var frame = new PlacedFrame(YaspSceneView.Shown(bone), shape.Position, shape.RotationDegrees);
            Vector3 x = frame.Rotation * Vector3.right, y = frame.Rotation * Vector3.up, z = frame.Rotation * Vector3.forward;
            float radius = shape.Radius * frame.Scale;
            float half = shape.Shape == ColliderShape.Capsule ? Mathf.Max(0f, shape.Height / 2f - shape.Radius) * frame.Scale : 0f;
            Vector3 top = frame.Position + y * half, bottom = frame.Position - y * half;
            int segments = Marks.Segments(radius / view.PointSize(frame.Position));
            lines.AddCircle(top, x * radius, z * radius, segments);
            if (half <= 0f)
            {
                lines.AddCircle(frame.Position, x * radius, y * radius, segments);
                lines.AddCircle(frame.Position, y * radius, z * radius, segments);
                Marks.AddBall(lines, frame.Position, radius, view);
                return;
            }
            lines.AddCircle(bottom, x * radius, z * radius, segments);
            lines.AddArc(top, x * radius, y * radius, 0f, 180f, segments / 2);
            lines.AddArc(top, z * radius, y * radius, 0f, 180f, segments / 2);
            lines.AddArc(bottom, x * radius, -y * radius, 0f, 180f, segments / 2);
            lines.AddArc(bottom, z * radius, -y * radius, 0f, 180f, segments / 2);
            foreach (Vector3 side in new[] { x, -x, z, -z }) lines.AddLine(top + side * radius, bottom + side * radius);
        }
    }
}
