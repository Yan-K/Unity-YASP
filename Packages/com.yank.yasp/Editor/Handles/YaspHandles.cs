using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // The handles of one kind of component, which Edit YASP shows for the components that were clicked or selected. They write through
    // SerializedObject, for undo and prefab overrides.
    internal abstract class YaspHandles
    {
        // In degrees.
        private protected const float kAnglePrecision = 0.1f;

        private const float kDotSize = 0.045f;
        private const float kGapSize = 0.12f;

        // The dots that pick a component are smaller than those that are dragged, until the mouse is above them.
        private const float kPickScale = 0.75f;

        // Returns whether one of its dots was clicked, which picks it.
        public abstract bool Draw(YaspComponent component, in Viewpoint view);

        // A dot that can be clicked. Returns whether it was.
        public static bool PickDot(Vector3 place, Color color)
        {
            float size = HandleUtility.GetHandleSize(place) * kDotSize;
            using (new Handles.DrawingScope(color)) return Handles.Button(place, Quaternion.identity, size, size * 1.5f, DrawPickDot);
        }

        private protected static void Write(YaspComponent component, string path, float value) => YaspTool.Write(component, path, value);

        private protected static void Write(YaspComponent component, string path, Vector3 value) => YaspTool.Write(component, path, value);

        // About one pixel, in meters.
        private protected static float Precision(Vector3 place) => HandleUtility.GetHandleSize(place) / 80f;

        // A dot that changes a length. It is a bit further out than the length itself, so that it can be reached when that is 0.
        private protected static bool DragLength(Vector3 from, Vector3 direction, Color color, ref float length)
        {
            float gap = HandleUtility.GetHandleSize(from) * kGapSize;
            Vector3 place = from + direction * (length + gap);
            EditorGUI.BeginChangeCheck();
            using (new Handles.DrawingScope(color))
                place = Handles.Slider(place, direction, HandleUtility.GetHandleSize(place) * kDotSize, DrawDot, EditorSnapSettings.move.x);
            if (!EditorGUI.EndChangeCheck()) return false;
            length = Mathf.Max(Vector3.Dot(place - from, direction) - gap, 0f);
            return true;
        }

        // A dot that moves on an arc. The middle is 0 degrees, the side 90.
        private protected static bool DragAngle(Vector3 center, Vector3 middle, Vector3 side, float size, Color color, ref float degrees)
        {
            float angle = degrees * Mathf.Deg2Rad;
            Vector3 place = center + (middle * Mathf.Cos(angle) + side * Mathf.Sin(angle)) * size;
            Vector3 normal = Vector3.Cross(middle, side).normalized, x = middle.normalized;
            EditorGUI.BeginChangeCheck();
            using (new Handles.DrawingScope(color))
                place = Handles.Slider2D(place, normal, x, Vector3.Cross(normal, x), HandleUtility.GetHandleSize(place) * kDotSize, DrawDot, 0f);
            if (!EditorGUI.EndChangeCheck()) return false;
            float dragged = HandleMath.AngleBetween(middle, side, place - center);
            degrees = Handles.SnapValue(HandleMath.LimitAngle(degrees, dragged), EditorSnapSettings.rotate);
            return true;
        }

        private protected static bool DragPosition(in PlacedFrame frame, ref Vector3 local)
        {
            EditorGUI.BeginChangeCheck();
            Vector3 world = Handles.PositionHandle(frame.Position, Tools.pivotRotation == PivotRotation.Local ? frame.Rotation : Quaternion.identity);
            if (!EditorGUI.EndChangeCheck()) return false;
            local = LocalPosition(frame, world, local);
            return true;
        }

        private protected static void DragPositionAndRotation(
            YaspComponent component, in PlacedFrame frame, string positionPath, string rotationPath, Vector3 position, Vector3 degrees)
        {
            Vector3 world = frame.Position;
            Quaternion rotation = frame.Rotation;
            EditorGUI.BeginChangeCheck();
            Handles.TransformHandle(ref world, ref rotation);
            if (!EditorGUI.EndChangeCheck()) return;
            if (world != frame.Position) Write(component, positionPath, LocalPosition(frame, world, position));
            if (rotation != frame.Rotation)
            {
                Vector3 turned = HandleMath.NearestDegrees(degrees, frame.ToLocalRotation(rotation).eulerAngles);
                Write(component, rotationPath, HandleMath.Tidy(degrees, turned, kAnglePrecision));
            }
        }

        private static Vector3 LocalPosition(in PlacedFrame frame, Vector3 world, Vector3 old) =>
            HandleMath.Tidy(old, frame.ToLocalPosition(world), Precision(frame.Position) / frame.Scale);

        private static void DrawDot(int id, Vector3 position, Quaternion rotation, float size, EventType type)
        {
            if (type == EventType.Repaint)
            {
                using (new Handles.DrawingScope(Color.black)) Handles.DotHandleCap(id, position, rotation, size * 1.4f, type);
            }
            Handles.DotHandleCap(id, position, rotation, size, type);
        }

        private static void DrawPickDot(int id, Vector3 position, Quaternion rotation, float size, EventType type) =>
            DrawDot(id, position, rotation, type == EventType.Repaint && HandleUtility.nearestControl != id ? size * kPickScale : size, type);
    }
}
