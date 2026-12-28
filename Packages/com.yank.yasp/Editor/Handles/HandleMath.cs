using System;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Turns what was dragged into values that are nice to read in the Inspector.
    internal static class HandleMath
    {
        // As many digits as can be seen on the screen.
        public static float Tidy(float value, float precision)
        {
            if (!(precision > 0f)) return value;
            int digits = Mathf.Clamp(Mathf.CeilToInt(-Mathf.Log10(precision)), 0, 6);
            return (float)Math.Round(value, digits);
        }

        // The setting that is this long in the world, where something multiplies it with scale. The precision is in the world too.
        public static float LengthFor(float length, float scale, float precision) => Tidy(length / scale, precision / scale);

        // How large one meter of the object is in the world, along its longest axis. 1 without an object or without any size, so that something
        // can always be divided by it.
        public static float SizeOf(Transform space)
        {
            if (space == null) return 1f;
            Vector3 scale = space.lossyScale;
            float size = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            return size > 0f ? size : 1f;
        }

        // Axes that weren't dragged keep exactly what they had, instead of the noise of turning them into the world and back.
        public static Vector3 Tidy(Vector3 old, Vector3 value, float precision) =>
            new Vector3(TidyAxis(old.x, value.x, precision), TidyAxis(old.y, value.y, precision), TidyAxis(old.z, value.z, precision));

        // The same rotation as these angles, but as close as possible to the old ones: 190 degrees don't turn into -170.
        public static Vector3 NearestDegrees(Vector3 old, Vector3 degrees)
        {
            Vector3 a = NearestTurn(old, degrees);
            Vector3 b = NearestTurn(old, new Vector3(180f - degrees.x, degrees.y + 180f, degrees.z + 180f));
            return (a - old).sqrMagnitude <= (b - old).sqrMagnitude ? a : b;
        }

        // For the angle of a limit, which can't go below 0 or above 180. Dragged is negative on the other side, where it stays at
        // the end that it was closer to.
        public static float LimitAngle(float old, float dragged)
        {
            if (dragged >= 0f) return Mathf.Min(dragged, 180f);
            return old > 90f ? 180f : 0f;
        }

        // In degrees, where the middle is 0 and the side is 90. They don't have to be at a right angle, or equally long.
        public static float AngleBetween(Vector3 middle, Vector3 side, Vector3 direction)
        {
            float between = Vector3.Dot(middle, side), alongMiddle = Vector3.Dot(direction, middle), alongSide = Vector3.Dot(direction, side);
            float x = alongMiddle * side.sqrMagnitude - alongSide * between, y = alongSide * middle.sqrMagnitude - alongMiddle * between;
            return Mathf.Atan2(y, x) * Mathf.Rad2Deg;
        }

        // The setting that gives a bone this tilt, when the curve multiplies it. The setting can't go further than half a turn.
        public static float LimitTilt(float degrees, float curve) =>
            Mathf.Clamp((degrees - 360f * Mathf.Round(degrees / 360f)) / curve, -180f, 180f);

        private static float TidyAxis(float old, float value, float precision) =>
            Mathf.Abs(value - old) < precision * 0.01f ? old : Tidy(value, precision);

        private static Vector3 NearestTurn(Vector3 old, Vector3 degrees) =>
            new Vector3(NearestTurn(old.x, degrees.x), NearestTurn(old.y, degrees.y), NearestTurn(old.z, degrees.z));

        private static float NearestTurn(float old, float degrees) => degrees + 360f * Mathf.Round((old - degrees) / 360f);
    }
}
