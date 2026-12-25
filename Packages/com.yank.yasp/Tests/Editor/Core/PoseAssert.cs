using NUnit.Framework;
using Unity.Mathematics;

namespace YanK.Yasp.Editor.Tests
{
    public static class PoseAssert
    {
        // Near passes exactly when these are true. NaN is never near.
        public static bool IsNear(float3 expected, float3 actual, float tolerance) => math.length(actual - expected) <= tolerance;

        // A rotation and its negative are the same rotation.
        public static bool IsNear(quaternion expected, quaternion actual, float tolerance) => Distance(expected, actual) <= tolerance;

        public static bool IsNear(float3x3 expected, float3x3 actual, float tolerance) =>
            IsNear(expected.c0, actual.c0, tolerance) && IsNear(expected.c1, actual.c1, tolerance) && IsNear(expected.c2, actual.c2, tolerance);

        public static void Near(float3 expected, float3 actual, float tolerance, string what)
        {
            if (!IsNear(expected, actual, tolerance))
                Assert.Fail($"{what}: {actual} instead of {expected}, off by {math.length(actual - expected)}, allowed {tolerance}");
        }

        public static void Near(quaternion expected, quaternion actual, float tolerance, string what)
        {
            if (!IsNear(expected, actual, tolerance))
                Assert.Fail($"{what}: {actual} instead of {expected}, off by {Distance(expected, actual)}, allowed {tolerance}");
        }

        public static void Near(float3x3 expected, float3x3 actual, float tolerance, string what)
        {
            Near(expected.c0, actual.c0, tolerance, what + " x axis");
            Near(expected.c1, actual.c1, tolerance, what + " y axis");
            Near(expected.c2, actual.c2, tolerance, what + " z axis");
        }

        private static float Distance(quaternion expected, quaternion actual) =>
            math.min(math.length(actual.value - expected.value), math.length(actual.value + expected.value));
    }
}
