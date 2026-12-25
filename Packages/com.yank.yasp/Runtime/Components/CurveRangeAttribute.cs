using System;

namespace YanK.Yasp
{
    // The values that a CurveValue field accepts, for the Inspector. RangeAttribute only works on plain numbers.
    [AttributeUsage(AttributeTargets.Field)]
    internal sealed class CurveRangeAttribute : Attribute
    {
        public readonly float Min;
        public readonly float Max;

        public CurveRangeAttribute(float min, float max = float.MaxValue)
        {
            Min = min;
            Max = max;
        }
    }
}
