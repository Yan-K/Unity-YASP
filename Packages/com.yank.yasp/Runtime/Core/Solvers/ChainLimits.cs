using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    public enum LimitKind : byte
    {
        None,
        Cone,
        Hinge,
        Polar
    }

    // How far the bone of one joint can turn. The numbers of the settings, ready to calculate with.
    public struct LimitSettings
    {
        public LimitKind Kind;

        // In radians. SideAngleLimit is only for Polar.
        public float AngleLimit;
        public float SideAngleLimit;

        // Turns the limit away from the rest direction (limits.md A2, T).
        public quaternion Tilt;

        // Tilt is pitch, yaw and roll, as in the settings. They turn around X, then Y, then Z.
        public static LimitSettings FromDegrees(LimitKind kind, float angleLimit, float sideAngleLimit, float3 tilt) => new LimitSettings
        {
            Kind = kind,
            AngleLimit = math.radians(angleLimit),
            SideAngleLimit = math.radians(sideAngleLimit),
            Tilt = quaternion.EulerXYZ(math.radians(tilt))
        };
    }

    // Angle limits, limits.md A1 to A7, for a single bone. Nothing here knows about chains or steps.
    internal static class ChainLimits
    {
        // A7, as the sine of an angle: about 0.006 degrees. This close to a place where all directions meet, rounding errors decide
        // which one it is, and a bone that is pulled there would jump from one to another while it moves. The spec suggests 1e-6 and
        // 1e-12, but that is less than the rounding errors of a bone of 2 cm, one meter from the origin.
        private const float kNoSide = 1e-4f;

        // The closest direction that the limit allows. Only called with a limit that isn't None.
        //
        // Everything is in the space of the parent, so a limit is skewed and mirrored together with the bones.
        //
        // direction: where the bone points. Length 1, like the result.
        // restRotation: r, the local rotation of the joint in its rest pose.
        // restAxis: a, where the bone points in the rest pose, in the space of the joint and including its scale. Length 1.
        public static float3 Apply(float3 direction, quaternion restRotation, float3 restAxis, in LimitSettings limit)
        {
            quaternion space = Space(restRotation, restAxis, limit.Tilt);
            float3 d = math.rotate(math.conjugate(space), direction);
            switch (limit.Kind)
            {
                case LimitKind.Cone:
                {
                    // A3. Back on the shortest way. Exactly opposite of the middle that could be any, so it is the one over X (A7).
                    float side = math.length(d.xz);
                    if (!(math.atan2(side, d.y) > limit.AngleLimit)) return direction;
                    float2 way = side < kNoSide ? new float2(1f, 0f) : d.xz / side;
                    math.sincos(limit.AngleLimit, out float sin, out float cos);
                    return math.rotate(space, new float3(way.x * sin, cos, way.y * sin));
                }
                case LimitKind.Hinge:
                    // A4. Always into the plane, also within the angle.
                    return math.rotate(space, Direction(LimitBend(d, limit.AngleLimit), 0f));
                case LimitKind.Polar:
                    // A5.
                    return math.rotate(space, Direction(LimitBend(d, limit.AngleLimit), LimitSideBend(d, limit.SideAngleLimit)));
                default:
                    return direction;
            }
        }

        // For BoneRules.Settle. A bone that rests turns around its start, around the middle of its cone, or around the axis of its hinge.
        // This is how far from there a steady pull brings its end, before the limit puts it back, as a part of how far away it rests.
        //
        // target: where the bone is pulled to, in the space of the parent and as a multiple of its length.
        // strength: how much of the way there the pull goes in a step.
        public static float Left(float3 target, float strength, quaternion restRotation, float3 restAxis, in LimitSettings limit)
        {
            float free = math.lerp(1f, math.length(target), strength);
            if (limit.Kind == LimitKind.None) return free;
            float3 d = math.rotate(math.conjugate(Space(restRotation, restAxis, limit.Tilt)), target);
            if (limit.Kind == LimitKind.Cone)
            {
                float side = math.length(d.xz);
                if (!(math.atan2(side, d.y) > limit.AngleLimit)) return free;
                return math.lerp(1f, side / math.max(kNoSide, math.sin(limit.AngleLimit)), strength);
            }
            float sideBend = limit.Kind == LimitKind.Polar ? LimitSideBend(math.normalizesafe(d), limit.SideAngleLimit) : 0f;
            float2 held = Direction(LimitBend(d, limit.AngleLimit), sideBend).yz;

            // Past the angle of a Polar the straight way goes by the axis, and is closest to it somewhere on the way.
            float2 way = d.yz - held;
            float closest = math.clamp(-math.dot(held, way) / math.max(kNoSide * kNoSide, math.lengthsq(way)), 0f, strength);
            return math.length(held + closest * way) / math.max(kNoSide, math.length(held));
        }

        // A2, F. What a limit is measured in: Y is its middle, and a hinge turns around X. Without a tilt, the middle is restAxis.
        public static quaternion Space(quaternion restRotation, float3 restAxis, quaternion tilt)
        {
            // The shortest turn from Y to the bone. If that is half a turn, it goes around X.
            bool opposite = restAxis.y < 0f && math.length(restAxis.xz) < kNoSide;
            float4 turn = opposite ? new float4(1f, 0f, 0f, 0f) : new float4(restAxis.z, 0f, -restAxis.x, 1f + restAxis.y);
            return math.normalize(math.mul(math.mul(restRotation, math.normalize(new quaternion(turn))), tilt));
        }

        // A4 and A5. Where a bone points in that space after turning by these angles, in radians.
        public static float3 Direction(float bend, float sideBend)
        {
            math.sincos(bend, out float sinBend, out float cosBend);
            math.sincos(sideBend, out float sinSide, out float cosSide);
            return new float3(sinSide, cosSide * cosBend, cosSide * sinBend);
        }

        // Around X, for Hinge and Polar.
        private static float LimitBend(float3 d, float max)
        {
            // A7. Along X it goes to the middle, and exactly opposite of the middle to the positive side.
            if (math.length(d.yz) < kNoSide) return 0f;
            if (d.y < 0f && math.abs(d.z) < kNoSide) return max;
            return math.clamp(math.atan2(d.z, d.y), -max, max);
        }

        // Out of that plane, for Polar.
        private static float LimitSideBend(float3 d, float max) => math.clamp(math.asin(math.clamp(d.x, -1f, 1f)), -max, max);
    }
}
