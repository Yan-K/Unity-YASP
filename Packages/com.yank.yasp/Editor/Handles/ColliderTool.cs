using UnityEngine;

namespace YanK.Yasp.Editor
{
    // The handles of a collider in Edit YASP.
    internal sealed class ColliderTool : YaspHandles
    {
        public override bool Draw(YaspComponent component, in Viewpoint view)
        {
            var collider = (YaspCollider)component;
            PlacedFrame frame = ColliderPainter.FrameOf(collider);
            if (!frame.IsUsable) return false;

            if (collider.Shape == ColliderShape.Sphere)
            {
                Vector3 position = collider.Position;
                if (DragPosition(frame, ref position)) Write(collider, "position", position);
            }
            else DragPositionAndRotation(collider, frame, "position", "rotationDegrees", collider.Position, collider.RotationDegrees);

            Vector3 up = frame.Rotation * Vector3.up;
            switch (collider.Shape)
            {
                case ColliderShape.Sphere:
                    DragRadius(collider, frame, view.Right);
                    DragRadius(collider, frame, view.Up);
                    break;
                case ColliderShape.Capsule:
                    DragRadius(collider, frame, Marks.AcrossView(up, frame.Position, view));
                    DragHeight(collider, frame, up);
                    DragHeight(collider, frame, -up);
                    break;
            }
            return false;
        }

        // On both sides.
        private static void DragRadius(YaspCollider collider, in PlacedFrame frame, Vector3 direction)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float radius = collider.Radius * frame.Scale;
                if (DragLength(frame.Position, direction * side, Palette.Collider, ref radius))
                    Write(collider, "radius", HandleMath.Tidy(radius / frame.Scale, Precision(frame.Position) / frame.Scale));
            }
        }

        private static void DragHeight(YaspCollider collider, in PlacedFrame frame, Vector3 direction)
        {
            float half = Mathf.Max(collider.Height / 2f, collider.Radius) * frame.Scale;
            if (DragLength(frame.Position, direction, Palette.Collider, ref half))
                Write(collider, "height", HandleMath.Tidy(half * 2f / frame.Scale, Precision(frame.Position) / frame.Scale));
        }
    }
}
