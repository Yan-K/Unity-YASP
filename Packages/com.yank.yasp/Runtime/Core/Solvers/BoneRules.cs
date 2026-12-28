using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // The formulas of the behaviour spec for a single bone, and all of its numbers. F is forces.md and L is length.md. Everything is
    // per step. The order that they are used in is in ChainSolver.
    internal static class BoneRules
    {
        // F2.
        private const float kKept = 0.99f;

        // For Settle. Up to this, a swing is gone in a few seconds anyway. The measured cases all stay below it.
        private const float kSlowGrowth = 0.9f;

        // As the square of a part of the length. Less than this is only rounding errors.
        private const float kNotHeld = 1e-10f;

        // For SwaysForLong. Below it, almost nothing is left of a swing when it is back.
        private const float kLongSway = 0.8f;

        // F7. About 0.08 degrees.
        private const float kSnap = 1f - 0.999999f;

        // F4.
        private const float kCancelled = 1e-5f;

        // Closer to the opposite direction than this, rounding errors would pick the axis.
        private const float kOpposite = 1e-6f;

        // F2. The movement of this step is also the new velocity, before the length or anything else changes it.
        public static float3 SimpleMove(float3 velocity, float3 toTarget, in JointSettings settings)
        {
            float kept = kKept * settings.Bounce;
            return kept * velocity + (1f - kept) * settings.ReturnStrength * toTarget;
        }

        // Not measured. Something can hold a bone back from where it is pulled to for good: its limit, or uneven scale, which can make it longer
        // than in its rest pose wherever it points (chain.md, N9). The velocity of the simple rules doesn't know that. It goes on pointing
        // there, and brings the end of the bone closer to what it turns around, so that the way back makes every swing larger.
        // Together with what Sway keeps, that is by Growth in a step. Near 1 the bone would hardly stop or never. There, only the velocity
        // counts that nothing holds back.
        //
        // Only for settings that CanSwingOn is true for.
        //
        // left: how far from what it turns around this pull leaves the end of the bone, as a part of where it is held. See ChainLimits.Left.
        // held: where the limit has just moved the direction of the bone. Any length, zero without a limit.
        public static float3 Settle(float3 velocity, float3 bone, float3 held, float left, in JointSettings settings)
        {
            // Without anything that holds it back, Growth is kept, and then nothing may change.
            float kept = kKept * settings.Bounce;
            float growth = kept / left;
            float slow = math.max(kSlowGrowth, 0.5f + 0.5f * kept);
            float part = math.saturate((growth - slow) / (1f - slow));
            if (!(part > 0f)) return velocity;
            float3 stopped = math.project(velocity, bone);
            held -= math.project(held, bone);
            if (math.lengthsq(held) > kNotHeld) stopped += math.project(velocity, held);
            return velocity - part * stopped;
        }

        // Whether Growth can be large at all. A pull leaves at least 1 - ReturnStrength, unless it goes to the opposite side.
        public static bool CanSwingOn(in JointSettings settings) => kKept * settings.Bounce > kSlowGrowth * (1f - settings.ReturnStrength);

        // Whether a bone that nothing holds back swings many times.
        public static bool SwaysForLong(in JointSettings settings) => kKept * settings.Bounce > kLongSway;

        // F3. ToLast goes to where the bone would be in the world if it hadn't turned since the last step.
        public static float3 AdvancedMove(float3 velocity, float3 toTarget, float3 toLast, in JointSettings settings)
        {
            float3 move = (1f - settings.ReturnStrength) * settings.Bounce * velocity + settings.ReturnStrength * toTarget;
            return math.lerp(move, toLast, settings.Stiffness);
        }

        // F4. Gravity isn't a force. It changes the direction that the bone is pulled to.
        // StartDown has turned along with the joint: from the last pose that it was given, but below its parent as it is now. It can have any
        // length. Negative gravity pulls up.
        public static float3 Aim(float3 restDirection, float3 startDown, in JointSettings settings)
        {
            if (settings.Gravity == 0f) return restDirection;
            float3 down = math.down();
            float facing = math.max(0f, math.dot(math.normalizesafe(startDown), down));
            float gravity = math.abs(settings.Gravity) * (1f - settings.GravityFalloff * facing);
            float3 aim = (1f - gravity) * restDirection + gravity * math.sign(settings.Gravity) * down;

            // The two can cancel out. Whatever is left then is only rounding errors.
            float length = math.length(aim);
            return length > kCancelled ? aim / length : restDirection;
        }

        // L1 to L3. All lengths are multiples of the one in the rest pose.
        public static float Stretch(float wanted, float previous, in JointSettings settings) => Stretch(wanted, previous, 1f, settings);

        // Goal: the length that the bone should have. It isn't 1 when it has to be longer or shorter to reach a hand that holds the chain.
        public static float Stretch(float wanted, float previous, float goal, in JointSettings settings)
        {
            float longest = math.max(goal, previous);
            float shortest = math.min(goal, previous);
            if (wanted > longest) wanted = longest + (wanted - longest) * settings.StretchResponse;
            else if (wanted < shortest) wanted = shortest + (wanted - shortest) * settings.StretchResponse;
            return math.clamp(wanted, 1f - settings.SquashLimit, 1f + settings.StretchLimit);
        }

        // F7. The rest direction is the one without gravity. Both are in the space of the parent (chain.md, N9).
        // For unit vectors, 1 - dot is half of the squared distance. The dot product itself has only a few bits left there, and then
        // rounding errors decide in which frame a slow bone snaps.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 Snap(float3 direction, float3 restDirection) =>
            0.5f * math.distancesq(direction, restDirection) < kSnap ? restDirection : direction;

        // F8. The shortest rotation from one direction to another. Between opposite ones it's half a turn around any axis across.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion Turn(float3 from, float3 to)
        {
            float w = 1f + math.dot(from, to);
            if (w > kOpposite) return math.normalize(new quaternion(new float4(math.cross(from, to), w)));
            float3 other = math.abs(from.x) < 0.7f ? math.right() : math.up();
            return new quaternion(new float4(math.normalize(math.cross(from, other)), 0f));
        }
    }
}
