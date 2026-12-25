using System;
using UnityEngine;
using UnityEngine.Animations;

namespace YanK.Yasp
{
    /// <summary>
    /// A number that can change along a chain. A plain number converts to a value that is the same everywhere:
    /// <c>chain.Stiffness = 0.4f</c>.
    /// </summary>
    [Serializable]
    public struct CurveValue
    {
        [SerializeField] private float value;
        [SerializeField, NotKeyable] private bool useCurve;
        [SerializeField] private AnimationCurve curve;

        /// <param name="value">The number.</param>
        /// <param name="curve">
        /// Multiplies the number, from the root of the chain (0) to its end (1). Null: the same number everywhere.
        /// </param>
        public CurveValue(float value, AnimationCurve curve = null)
        {
            this.value = value;
            useCurve = curve != null;
            this.curve = Copy(curve);
        }

        /// <summary>The number, before the curve.</summary>
        public readonly float Value => value;

        /// <summary>Whether the number changes along the chain.</summary>
        public readonly bool UseCurve => useCurve;

        /// <summary>A copy of the curve. Null if there isn't one. It can exist without being used.</summary>
        public readonly AnimationCurve Curve => Copy(curve);

        /// <summary>Another number with the same curve.</summary>
        public readonly CurveValue WithValue(float newValue)
        {
            CurveValue changed = this;
            changed.value = newValue;
            return changed;
        }

        /// <summary>The same number everywhere.</summary>
        public static implicit operator CurveValue(float value) => new CurveValue(value);

        // For new components, so that switching the curve on changes nothing until it is edited.
        internal static CurveValue WithFlatCurve(float value) =>
            new CurveValue(value, AnimationCurve.Constant(0f, 1f, 1f)) { useCurve = false };

        // Without a curve the old one stays, switched off. Otherwise this gets its own copy: AnimationCurve is a class, and editing
        // one component must not change another.
        internal void Assign(in CurveValue other, float min, float max = float.MaxValue)
        {
            value = SettingRange.Limit(other.value, min, max);
            useCurve = other.useCurve;
            if (other.curve != null && !ReferenceEquals(other.curve, curve)) curve = Copy(other.curve);
        }

        // At a place along the chain: 0 is the root, 1 the end. Can be outside of the range of the setting, as the curve can be
        // above 1. Multiplying is an assumption until there is a behaviour spec.
        internal readonly float Evaluate(float position) =>
            SettingRange.Limit(useCurve && curve != null && curve.length > 0 ? value * curve.Evaluate(position) : value);

        private static AnimationCurve Copy(AnimationCurve curve) =>
            curve == null ? null : new AnimationCurve(curve.keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };
    }
}
