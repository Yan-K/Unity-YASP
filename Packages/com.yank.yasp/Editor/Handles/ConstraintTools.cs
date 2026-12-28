using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // The handles of constraints in Edit YASP: their offsets. Those of a Parent constraint are in the sources. Shows the one of a single
    // source, as they usually all lead to the same place. Click another source for its offset.
    internal sealed class ParentOffsetTool : YaspHandles
    {
        private readonly Dictionary<YaspComponent, int> _items = new Dictionary<YaspComponent, int>();

        public override bool Draw(YaspComponent component, in Viewpoint view)
        {
            var constraint = (YaspParentConstraint)component;
            _items.TryGetValue(constraint, out int picked);
            int item = -1;
            bool isPicked = false;
            for (int i = 0; i < constraint.SourceCount; i++)
            {
                Transform source = constraint.ReadSource(i).Transform;
                if (source == null) continue;
                if (item < 0 || i == picked) item = i;
                if (!PickDot(source.position, Palette.Constraint)) continue;
                _items[constraint] = i;
                isPicked = true;
            }
            if (item < 0) return isPicked;

            ConstraintSource shown = constraint.ReadSource(item);
            PlacedFrame frame = ConstraintOffsets.FrameOf(constraint, shown);
            if (!frame.IsUsable) return isPicked;
            using (new Handles.DrawingScope(Palette.Constraint)) Handles.DrawDottedLine(shown.Transform.position, frame.Position, 4f);
            string path = PathOf(constraint, item);
            DragPositionAndRotation(
                constraint, frame, path + ".positionOffset", path + ".rotationOffsetDegrees", shown.PositionOffset, shown.RotationOffsetDegrees);
            return isPicked;
        }

        internal static string PathOf(YaspConstraint constraint, int item)
        {
            using var serialized = new SerializedObject(constraint);
            return SourceEdits.Item(serialized.FindProperty("sources"), item).propertyPath;
        }
    }

    internal sealed class PositionOffsetTool : YaspHandles
    {
        public override bool Draw(YaspComponent component, in Viewpoint view)
        {
            var constraint = (YaspPositionConstraint)component;
            if (!ConstraintOffsets.TryGetPosition(constraint, out Vector3 position)) return false;
            EditorGUI.BeginChangeCheck();
            Vector3 dragged = Handles.PositionHandle(position, Tools.pivotRotation == PivotRotation.Local ? constraint.Subject.rotation : Quaternion.identity);
            if (!EditorGUI.EndChangeCheck()) return false;
            Vector3 old = constraint.PositionOffset;
            // The offset is in the space of the parent.
            float precision = Precision(position) / HandleMath.SizeOf(constraint.Subject.parent);
            Write(constraint, "positionOffset", HandleMath.Tidy(old, ConstraintOffsets.OffsetFor(constraint, dragged), precision));
            return false;
        }
    }

    // Shows how the target would be turned with all of the weight of the constraint.
    internal abstract class TurnOffsetTool : YaspHandles
    {
        public override bool Draw(YaspComponent component, in Viewpoint view)
        {
            var constraint = (YaspConstraint)component;
            if (!ConstraintOffsets.TryGetRotation(constraint, out PlacedFrame frame)) return false;
            EditorGUI.BeginChangeCheck();
            Quaternion dragged = Handles.RotationHandle(frame.Rotation, frame.Position);
            if (!EditorGUI.EndChangeCheck()) return false;
            Vector3 degrees = ConstraintOffsets.OffsetFor(constraint, frame, dragged);
            Write(constraint, "rotationOffsetDegrees", HandleMath.Tidy(ConstraintOffsets.RotationOffset(constraint), degrees, kAnglePrecision));
            return false;
        }
    }

    internal sealed class RotationOffsetTool : TurnOffsetTool
    {
    }

    internal sealed class AimOffsetTool : TurnOffsetTool
    {
    }

    internal sealed class LookAtOffsetTool : TurnOffsetTool
    {
    }

    // Along the axes of the target, like its scale.
    internal sealed class ScaleOffsetTool : YaspHandles
    {
        public override bool Draw(YaspComponent component, in Viewpoint view)
        {
            var constraint = (YaspScaleConstraint)component;
            if (!ConstraintOffsets.TryGetScale(constraint, out Vector3 factor)) return false;
            Vector3 position = constraint.Subject.position;
            EditorGUI.BeginChangeCheck();
            Vector3 dragged = Handles.ScaleHandle(factor, position, constraint.Subject.rotation, HandleUtility.GetHandleSize(position));
            if (EditorGUI.EndChangeCheck()) Write(constraint, "scaleOffset", ConstraintOffsets.OffsetFor(constraint, dragged));
            return false;
        }
    }
}
