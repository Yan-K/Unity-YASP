using UnityEngine;

namespace YanK.Yasp
{
    // Values also come from animations, other tools and damaged files, so they can be NaN or infinite. Those become 0, which has
    // to be within the range.
    internal static class SettingRange
    {
        public static float Limit(float value, float min = float.MinValue, float max = float.MaxValue) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 0f : Mathf.Clamp(value, min, max);

        public static Vector3 Limit(Vector3 value) => new Vector3(Limit(value.x), Limit(value.y), Limit(value.z));
    }
}
