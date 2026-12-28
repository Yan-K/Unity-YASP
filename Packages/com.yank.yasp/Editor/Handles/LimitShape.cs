using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    // Where a bone can turn. Measured in the space of its parent, as in the simulation, so this shows what ChainLimits does: below a
    // parent with uneven scale it's skewed. Directions are in the world, and as long as the rest direction is 1 long. The others are
    // too, except for uneven scale.
    internal readonly struct LimitShape
    {
        private const float kSizeOfBone = 0.5f;
        private const int kSegments = 24;

        // Closer to 90 degrees of yaw than this, pitch and roll turn around the same axis.
        private const float kSameAxis = 1e-4f;

        public readonly LimitMode Mode;
        public readonly Vector3 Position;

        // In the world. Y is the middle of the limit, and a hinge turns around X.
        public readonly Quaternion Rotation;

        // Pitch, yaw and roll of the limit, as the settings have them at this bone.
        public readonly Vector3 TiltDegrees;

        public readonly float AngleLimit;
        public readonly float SideAngleLimit;
        public readonly float Size;

        private readonly WorldPose _parent;

        // From the space of the parent to the world.
        private readonly float3x3 _toWorld;

        // In the space of the parent, with and without the tilt.
        private readonly Quaternion _tilted;
        private readonly Quaternion _untilted;

        private LimitShape(
            LimitMode mode, in WorldPose parent, Vector3 position, Quaternion untilted, Vector3 tiltDegrees, float angleLimit, float sideAngleLimit, float size)
        {
            Mode = mode;
            Position = position;
            _parent = parent;
            _untilted = untilted;
            TiltDegrees = tiltDegrees;
            AngleLimit = angleLimit;
            SideAngleLimit = sideAngleLimit;
            Size = size;
            _tilted = math.mul(untilted, LimitSettings.FromDegrees(LimitKind.None, 0f, 0f, tiltDegrees).Tilt);
            _toWorld = parent.Linear / math.length(math.mul(parent.Linear, _untilted * Vector3.up));
            Rotation = math.mul(parent.Rotation, parent.Mirrored(_tilted));
        }

        public Vector3 Middle => math.mul(_toWorld, _tilted * Vector3.up);

        // The middle without the tilt.
        public Vector3 RestDirection => math.mul(_toWorld, _untilted * Vector3.up);

        public Vector3 Axis => math.mul(_toWorld, _tilted * Vector3.right);

        // Where the bone goes when it turns around the axis.
        public Vector3 Bend => math.mul(_toWorld, _tilted * Vector3.forward);

        // False if this bone has no limit.
        public static bool TryGet(ChainShape shape, int index, out LimitShape limit)
        {
            limit = default;
            YaspChain chain = shape.Chain;
            if (chain.LimitMode == LimitMode.None || shape.IsTip(index) || !shape.Turns(index)) return false;

            LocalPose rest = shape.RestPose(index, out WorldPose parent);
            float3 bone = math.rotate(rest.Rotation, rest.Scale * EndOf(shape, index));
            float length = math.length(math.mul(parent.Linear, bone));
            if (!(length > 0f)) return false;

            float place = shape.CurvePositions[index].Bone;
            // With a curve they can be larger. The simulation stops there too.
            var tilt = new float3(chain.LimitPitchDegrees.Evaluate(place), chain.LimitYawDegrees.Evaluate(place), chain.LimitRollDegrees.Evaluate(place));
            limit = Create(chain.LimitMode, parent, parent.TransformPoint(rest.Position), math.normalize(bone), rest.Rotation, math.clamp(tilt, -180f, 180f),
                chain.AngleLimitDegrees.Evaluate(place), chain.SideAngleLimitDegrees.Evaluate(place), length * kSizeOfBone);
            return true;
        }

        // Position: in the world. Direction: where the bone points in its rest pose, and like boneRotation in the space of the parent.
        public static LimitShape Create(
            LimitMode mode, in WorldPose parent, Vector3 position, Vector3 direction, Quaternion boneRotation, Vector3 tiltDegrees, float angleLimit,
            float sideAngleLimit, float size)
        {
            Quaternion untilted = ChainLimits.Space(boneRotation, math.rotate(math.conjugate(boneRotation), direction), quaternion.identity);
            return new LimitShape(mode, parent, position, untilted, tiltDegrees, Mathf.Clamp(angleLimit, 0f, 180f), Mathf.Clamp(sideAngleLimit, 0f, 180f), size);
        }

        public Vector3 Direction(float bend, float sideBend) =>
            math.mul(_toWorld, math.rotate(_tilted, ChainLimits.Direction(math.radians(bend), math.radians(sideBend))));

        // The direction across the middle that is the closest to this one. Both are in the world.
        public Vector3 Across(Vector3 direction)
        {
            float3 local = WorldToLocal.Direction(_parent, direction), middle = _tilted * Vector3.up;
            local -= math.dot(local, middle) * middle;
            return math.lengthsq(local) > 1e-6f ? (Vector3)math.mul(_toWorld, math.normalize(local)) : Bend;
        }

        // The tilt that brings the limit to this rotation. Of the angles that do, those closest to the old ones.
        public Vector3 TiltFor(Quaternion rotation)
        {
            quaternion local = _parent.Mirrored(math.mul(math.conjugate(_parent.Rotation), rotation));
            var turn = new float3x3(math.normalize(math.mul(math.conjugate(_untilted), local)));
            float yaw = math.atan2(-turn.c0.z, math.length(turn.c0.xy));
            float pitch, roll;
            if (math.length(turn.c0.xy) > kSameAxis)
            {
                pitch = math.atan2(turn.c1.z, turn.c2.z);
                roll = math.atan2(turn.c0.y, turn.c0.x);
            }
            else
            {
                pitch = math.radians(TiltDegrees.x);
                float3 y = math.mul(turn, math.rotate(quaternion.RotateX(-pitch), math.up()));
                roll = math.atan2(-y.x, y.y);
            }
            // NearestDegrees is for the angles of Unity, where X is the one in the middle. Here it's Y.
            Vector3 nearest = HandleMath.NearestDegrees(new Vector3(TiltDegrees.y, TiltDegrees.x, TiltDegrees.z), math.degrees(new float3(yaw, pitch, roll)));
            return new Vector3(nearest.y, nearest.x, nearest.z);
        }

        // Where the bone ends, in the space of its joint.
        private static Vector3 EndOf(ChainShape shape, int index)
        {
            int first = shape.FirstChild[index];
            if (shape.IsTip(first)) return shape.Chain.TipOffset;
            if (shape.Chain.BranchMode != BranchMode.Average) return shape.Bone(first).localPosition;

            // Children come after their parent.
            Vector3 sum = Vector3.zero;
            int count = 0;
            for (int i = first; i < shape.Count; i++)
            {
                if (shape.Parent(i) != index) continue;
                sum += shape.Bone(i).localPosition;
                count++;
            }
            return sum / count;
        }

        public void AddTo(LineBuffer lines)
        {
            switch (Mode)
            {
                case LimitMode.Cone:
                    if (AngleLimit >= 180f) return;
                    float radius = Size * Mathf.Sin(AngleLimit * Mathf.Deg2Rad);
                    lines.AddCircle(Position + Middle * (Size * Mathf.Cos(AngleLimit * Mathf.Deg2Rad)), Bend * radius, Axis * radius, kSegments);
                    AddSpoke(lines, Direction(AngleLimit, 0f));
                    AddSpoke(lines, Direction(-AngleLimit, 0f));
                    AddSpoke(lines, Direction(0f, AngleLimit));
                    AddSpoke(lines, Direction(0f, -AngleLimit));
                    break;
                case LimitMode.Hinge:
                    if (AngleLimit < 180f)
                    {
                        AddSpoke(lines, Direction(AngleLimit, 0f));
                        AddSpoke(lines, Direction(-AngleLimit, 0f));
                    }
                    lines.AddArc(Position, Middle * Size, Bend * Size, -AngleLimit, AngleLimit, kSegments);
                    break;
                case LimitMode.Polar:
                    if (AngleLimit >= 180f && SideAngleLimit >= 90f) return;
                    // At 90 degrees to the side all directions meet, so larger angles don't leave anything out.
                    float side = Mathf.Min(SideAngleLimit, 90f);
                    AddBendLine(lines, side);
                    AddBendLine(lines, -side);
                    if (AngleLimit >= 180f) break;
                    AddSideLine(lines, AngleLimit, side);
                    AddSideLine(lines, -AngleLimit, side);
                    AddSpoke(lines, Direction(AngleLimit, side));
                    AddSpoke(lines, Direction(AngleLimit, -side));
                    AddSpoke(lines, Direction(-AngleLimit, side));
                    AddSpoke(lines, Direction(-AngleLimit, -side));
                    break;
            }
            AddSpoke(lines, Middle);
        }

        private void AddSpoke(LineBuffer lines, Vector3 direction) => lines.AddLine(Position, Position + direction * Size);

        private void AddBendLine(LineBuffer lines, float side)
        {
            float radius = Size * Mathf.Cos(side * Mathf.Deg2Rad);
            lines.AddArc(Position + Axis * (Size * Mathf.Sin(side * Mathf.Deg2Rad)), Middle * radius, Bend * radius, -AngleLimit, AngleLimit, kSegments);
        }

        private void AddSideLine(LineBuffer lines, float bend, float side) =>
            lines.AddArc(Position, Direction(bend, 0f) * Size, Axis * Size, -side, side, kSegments / 2);
    }
}
