using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Rotations and powers for constraints. See "符號和工具" in constraints.md.
    public static class ConstraintMath
    {
        // Sine of the angle between two directions that count as the same line. Closer than that, up would only come from rounding errors, and
        // the target would turn to any side (C24).
        private const float kParallel = 1e-6f;

        // Length of the rotation between opposite directions, before it is normalized.
        private const float kOpposite = 1e-8f;

        // Below this angle, the arc and the straight line between two rotations are the same.
        private const float kStraight = 1e-4f;

        // Cosine of the pitch where yaw and roll can't be told apart any more.
        private const float kUpright = 1e-6f;

        // The short way around, at an even speed. It goes on in the same direction for t outside of 0 to 1.
        // math.slerp turns into a straight line for small angles, which is too far off there.
        public static quaternion Slerp(quaternion from, quaternion to, float t)
        {
            if (t == 0f) return from;
            float4 a = from.value;
            float4 b = math.dot(a, to.value) < 0f ? -to.value : to.value;
            if (t == 1f) return new quaternion(b);

            // More precise than the arc cosine of the dot product, which is flat near 1.
            float angle = 2f * math.atan2(math.length(b - a), math.length(b + a));
            if (angle < kStraight) return math.normalize(new quaternion(a + (b - a) * t));
            return math.normalize(new quaternion(a * math.sin((1f - t) * angle) + b * math.sin(t * angle)));
        }

        // Z points forward and Y as far up as possible. False if the directions are on one line or have no length.
        public static bool TryLook(float3 forward, float3 up, out quaternion rotation)
        {
            rotation = quaternion.identity;
            if (!TryDirection(forward, out float3 z) || !TryDirection(up, out float3 y)) return false;
            if (!TryDirection(math.cross(y, z), out float3 x, kParallel)) return false;
            rotation = math.normalize(new quaternion(new float3x3(x, math.cross(z, x), z)));
            return true;
        }

        // Both have length 1. Between opposite directions it is half a turn around any axis across them.
        public static quaternion Shortest(float3 from, float3 to) => Shortest(from, to, float3.zero);

        // The half turn is around this axis, or what is left of it across the others.
        public static quaternion Shortest(float3 from, float3 to, float3 halfTurnAxis)
        {
            // Near opposite directions the axis is so short that its rounding errors would count. One that isn't quite across turns
            // the direction to a wrong place.
            float3 axis = math.cross(from, to);
            axis -= from * math.dot(axis, from);

            // Half the squared length of the sum is 1 + dot, but more precise there.
            var rotation = new float4(axis, math.lengthsq(from + to) / 2f);
            if (math.lengthsq(rotation) > kOpposite * kOpposite) return math.normalize(new quaternion(rotation));
            if (!TryDirection(halfTurnAxis, out float3 half) || !TryDirection(half - from * math.dot(half, from), out half, kParallel)) half = Across(from);
            return new quaternion(new float4(half, 0f));
        }

        // Any direction at a right angle to this one, which has length 1.
        public static float3 Across(float3 direction) =>
            math.normalize(math.cross(direction, math.abs(direction.x) < 0.7f ? math.right() : math.up()));

        // False if there is no direction, which also goes for NaN and infinity. Very short and long vectors are fine.
        public static bool TryDirection(float3 vector, out float3 direction, float shortest = 0f)
        {
            direction = float3.zero;
            float size = math.cmax(math.abs(vector));
            if (!(size > shortest && size < float.PositiveInfinity) || math.any(math.isnan(vector))) return false;
            direction = math.normalize(vector / size);
            return true;
        }

        // The same angles as in the Inspector of a scene object: around Z first, then X, then Y.
        public static quaternion FromEuler(float3 radians) => quaternion.EulerZXY(radians);

        public static float3 ToEuler(quaternion rotation)
        {
            float4 q = rotation.value;
            float sinX = 2f * (q.w * q.x - q.y * q.z);
            float2 ahead = new float2(2f * (q.x * q.z + q.w * q.y), 1f - 2f * (q.x * q.x + q.y * q.y));
            float cosX = math.length(ahead);
            float3 angles = float3.zero;
            angles.x = math.atan2(sinX, cosX);
            if (cosX < kUpright)
            {
                // Straight up or down, all of the turn can go into Y.
                angles.y = math.atan2(2f * (q.w * q.y - q.x * q.z), 1f - 2f * (q.y * q.y + q.z * q.z));
                return angles;
            }
            angles.y = math.atan2(ahead.x, ahead.y);

            // From what is left after the other two, so that their rounding errors don't add up when the target looks almost straight
            // up or down.
            float4 left = math.mul(math.conjugate(FromEuler(angles)), rotation).value;
            angles.z = 2f * math.atan2(left.z, left.w);
            if (angles.z > math.PI) angles.z -= 2f * math.PI;
            else if (angles.z < -math.PI) angles.z += 2f * math.PI;
            return angles;
        }

        // Negative numbers keep their sign, as their powers don't exist otherwise.
        public static float3 SignedPower(float3 value, float exponent) =>
            math.select(new float3(1f), new float3(-1f), value < 0f) * math.pow(math.abs(value), exponent);
    }
}
