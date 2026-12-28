using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace YanK.Yasp.Core
{
    // Finds the local values that put a child at a wanted place in the world. This is the opposite of WorldPose.Child.
    //
    // An axis that is scaled to zero has no effect in the world, so it keeps its current value and reports CollapsedScale.
    // The result is then as close to the wanted place as that parent allows. Finite input always gives finite output.
    public static class WorldToLocal
    {
        // Below this, the volume or length that is left is mostly rounding noise (about 1e-7 for each level of the hierarchy).
        private const float kFlat = 1e-5f;

        // Squares of anything shorter are no longer normal floats.
        private const float kShortest = 1e-18f;

        public static float3 Position(in WorldPose parent, float3 wanted, float3 current, ref SimErrors errors)
        {
            float3 lengths = Lengths(parent.Linear);
            bool3 visible = lengths > kShortest;
            float3x3 axes = parent.Linear;
            axes.c0 = visible.x ? axes.c0 / lengths.x : float3.zero;
            axes.c1 = visible.y ? axes.c1 / lengths.y : float3.zero;
            axes.c2 = visible.z ? axes.c2 / lengths.z : float3.zero;

            float3 offset = wanted - parent.Position;
            float volume = math.dot(axes.c0, math.cross(axes.c1, axes.c2));
            if (math.abs(volume) > kFlat)
            {
                // Solving a second time for what is left removes the rounding errors that strong skew makes much larger.
                float3 local = Solve(axes, volume, offset) / lengths;
                return local + Solve(axes, volume, offset - math.mul(parent.Linear, local)) / lengths;
            }

            errors |= SimErrors.CollapsedScale;
            return current + FlatStep(axes, lengths, offset - math.mul(parent.Linear, current));
        }

        public static quaternion Rotation(in WorldPose parent, quaternion wanted) =>
            math.normalize(parent.Mirrored(math.mul(math.conjugate(parent.Rotation), wanted)));

        // Unit vectors. This is the direction to a point, so with uneven scale it's another one than Rotation would turn to.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 Direction(in WorldPose parent, float3 wanted)
        {
            float3 lengths = Lengths(parent.Linear);
            if (math.all(lengths > kShortest))
            {
                var axes = new float3x3(parent.Linear.c0 / lengths.x, parent.Linear.c1 / lengths.y, parent.Linear.c2 / lengths.z);
                float volume = math.dot(axes.c0, math.cross(axes.c1, axes.c2));
                if (math.abs(volume) > kFlat)
                {
                    // Relative to the smallest one, as their size makes no difference here and could be too much for a float.
                    float3 local = Solve(axes, volume, wanted) * (math.cmin(lengths) / lengths);
                    return math.normalizesafe(local, wanted);
                }
            }

            // Not every direction can be reached, so this one is only about right.
            return parent.Mirror * math.rotate(math.conjugate(parent.Rotation), wanted);
        }

        // Reaches a wanted lossy scale for a child that has this local rotation.
        public static float3 Scale(in WorldPose parent, quaternion localRotation, float3 wanted, float3 current, ref SimErrors errors)
        {
            WorldPose unscaled = parent.Child(new LocalPose(float3.zero, localRotation, 1f));
            float3 lengths = Lengths(unscaled.Linear);
            float3 unit = unscaled.LossyScale;
            bool3 visible = lengths > kShortest & math.abs(unit) > kFlat * lengths;
            if (!math.all(visible)) errors |= SimErrors.CollapsedScale;
            return math.select(current, wanted / math.select(1f, unit, visible), visible);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float3 Solve(float3x3 axes, float volume, float3 offset) => new float3(
            math.dot(offset, math.cross(axes.c1, axes.c2)),
            math.dot(offset, math.cross(axes.c2, axes.c0)),
            math.dot(offset, math.cross(axes.c0, axes.c1))) / volume;

        // Moves along at most two of the axes to get rid of as much of the remaining offset as possible.
        private static float3 FlatStep(float3x3 axes, float3 lengths, float3 remaining)
        {
            int first = math.cmax(lengths) == lengths.x ? 0 : math.cmax(lengths) == lengths.y ? 1 : 2;
            if (lengths[first] <= kShortest) return float3.zero;

            int second = (first + 1) % 3;
            int third = (first + 2) % 3;
            float3 u = axes[first];
            float3 v = axes[second] - u * math.dot(u, axes[second]);
            float3 w = axes[third] - u * math.dot(u, axes[third]);
            if (math.lengthsq(w) > math.lengthsq(v))
            {
                second = third;
                v = w;
            }

            float3 step = float3.zero;
            float left = math.dot(remaining, u);
            float size = math.length(v);
            if (size > kFlat)
            {
                float along = math.dot(remaining, v) / (size * size);
                left -= along * math.dot(u, axes[second]);
                step[second] = along / lengths[second];
            }
            step[first] = left / lengths[first];
            return step;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float3 Lengths(float3x3 axes) => new float3(math.length(axes.c0), math.length(axes.c1), math.length(axes.c2));
    }
}
