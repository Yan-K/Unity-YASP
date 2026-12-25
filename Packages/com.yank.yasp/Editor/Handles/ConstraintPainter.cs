using UnityEngine;

namespace YanK.Yasp.Editor
{
    internal static class ConstraintPainter
    {
        private const float kTargetPoints = 6f;
        private const float kSourcePoints = 4f;
        private const float kHeadPoints = 10f;
        private const float kDashPoints = 4f;
        private const float kAimPoints = 60f;
        private const float kUpPoints = 40f;

        // An arrow from every source to the target. Its solid part is as long as the share that the source has in the result.
        public static void AddSources(LineBuffer lines, YaspConstraint constraint, in Viewpoint view)
        {
            Vector3 target = constraint.Subject.position;
            Marks.AddDiamond(lines, target, kTargetPoints, view);
            for (int i = 0; i < constraint.SourceCount; i++)
            {
                Transform source = constraint.ReadSource(i).Transform;
                if (source == null) continue;
                Vector3 from = source.position;
                Marks.AddDot(lines, from, kSourcePoints, view);
                float share = ConstraintOffsets.Share(constraint, i);
                Vector3 solidEnd = Vector3.LerpUnclamped(from, target, share);
                if (share > 0f) Marks.AddArrow(lines, from, solidEnd, kHeadPoints, view);
                if (share < 1f) lines.AddDashes(solidEnd, target, kDashPoints * view.PointSize((solidEnd + target) / 2f));
            }
        }

        // The axis of the target that points at the sources.
        public static void AddAim(LineBuffer lines, YaspConstraint constraint, in Viewpoint view)
        {
            if (constraint is YaspAimConstraint aim) AddAxis(lines, constraint, aim.AimAxis, kAimPoints, view);
            else if (constraint is YaspLookAtConstraint) AddAxis(lines, constraint, Vector3.forward, kAimPoints, view);
        }

        // Solid: the axis of the target that points up. Dashed: where up is.
        public static void AddUp(LineBuffer lines, YaspConstraint constraint, in Viewpoint view)
        {
            Vector3 target = constraint.Subject.position;
            Vector3 up;
            switch (constraint)
            {
                case YaspAimConstraint aim:
                    if (aim.UpMode == AimUpMode.None) return;
                    AddAxis(lines, constraint, aim.UpAxis, kUpPoints, view);
                    switch (aim.UpMode)
                    {
                        case AimUpMode.WorldY:
                            up = Vector3.up;
                            break;
                        case AimUpMode.Vector:
                            up = aim.UpVector;
                            break;
                        case AimUpMode.ObjectRotation:
                            if (aim.UpObject == null) return;
                            up = aim.UpObject.rotation * aim.UpVector;
                            break;
                        default:
                            AddUpObject(lines, target, aim.UpObject, view);
                            return;
                    }
                    break;
                case YaspLookAtConstraint lookAt:
                    AddAxis(lines, constraint, Vector3.up, kUpPoints, view);
                    if (lookAt.UseUpObject) AddUpObject(lines, target, lookAt.UpObject, view);
                    return;
                default:
                    return;
            }
            if (up == Vector3.zero) return;
            lines.AddDashes(target, target + up.normalized * (kUpPoints * 1.5f * view.PointSize(target)), kDashPoints * view.PointSize(target));
        }

        private static void AddUpObject(LineBuffer lines, Vector3 target, Transform upObject, in Viewpoint view)
        {
            if (upObject == null) return;
            Vector3 position = upObject.position;
            lines.AddDashes(target, position, kDashPoints * view.PointSize((target + position) / 2f));
            Marks.AddDot(lines, position, kSourcePoints, view);
        }

        private static void AddAxis(LineBuffer lines, YaspConstraint constraint, Vector3 axis, float points, in Viewpoint view)
        {
            if (axis == Vector3.zero) return;
            Transform target = constraint.Subject;
            Vector3 from = target.position;
            Marks.AddArrow(lines, from, from + target.rotation * axis.normalized * (points * view.PointSize(from)), kHeadPoints, view);
        }
    }
}
