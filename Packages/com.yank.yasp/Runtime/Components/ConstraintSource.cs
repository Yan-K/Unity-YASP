using System;
using UnityEngine;
using UnityEngine.Animations;

namespace YanK.Yasp
{
    /// <summary>Something that a constraint follows.</summary>
    [Serializable]
    public struct ConstraintSource : IEquatable<ConstraintSource>
    {
        [SerializeField, NotKeyable] private Transform transform;
        [SerializeField, Min(0f)] private float weight;

        [SerializeField, Tooltip("From the source to the object that moves, in the local space of the source. Parent constraints only")]
        private Vector3 positionOffset;

        [SerializeField, Tooltip("From the source to the object that moves, in the local space of the source. Parent constraints only")]
        private Vector3 rotationOffsetDegrees;

        /// <param name="transform">The object to follow.</param>
        /// <param name="weight">How much it counts compared to the other sources.</param>
        public ConstraintSource(Transform transform, float weight = 1f) : this()
        {
            this.transform = transform;
            Weight = weight;
        }

        /// <summary>The object to follow. A source without one is skipped.</summary>
        public Transform Transform
        {
            readonly get => transform;
            set => transform = value;
        }

        /// <summary>How much this source counts compared to the others. 0 or more.</summary>
        public float Weight
        {
            readonly get => weight;
            set => weight = SettingRange.Limit(value, 0f);
        }

        /// <summary>
        /// Where the object that moves is, in the local space of the source. Only for <see cref="YaspParentConstraint"/>.
        /// </summary>
        public Vector3 PositionOffset
        {
            readonly get => positionOffset;
            set => positionOffset = SettingRange.Limit(value);
        }

        /// <summary>
        /// How the object that moves is turned, in the local space of the source. Angles as in the Inspector of a Transform. Only for
        /// <see cref="YaspParentConstraint"/>.
        /// </summary>
        public Vector3 RotationOffsetDegrees
        {
            readonly get => rotationOffsetDegrees;
            set => rotationOffsetDegrees = SettingRange.Limit(value);
        }

        /// <summary>Whether all values are the same. A source that lost its object isn't the same as one that never had one.</summary>
        public readonly bool Equals(ConstraintSource other) =>
            IsSameObject(transform, other.transform) && weight.Equals(other.weight) && positionOffset.Equals(other.positionOffset) &&
            rotationOffsetDegrees.Equals(other.rotationOffsetDegrees);

        /// <inheritdoc/>
        public readonly override bool Equals(object obj) => obj is ConstraintSource other && Equals(other);

        /// <inheritdoc/>
        public readonly override int GetHashCode() =>
            HashCode.Combine(transform == null ? 0 : transform.GetHashCode(), weight, positionOffset, rotationOffsetDegrees);

        // The same as Equals, but quicker, and NaN is never the same.
        internal readonly bool IsSame(in ConstraintSource other) =>
            weight == other.weight && positionOffset.x == other.positionOffset.x && positionOffset.y == other.positionOffset.y &&
            positionOffset.z == other.positionOffset.z && rotationOffsetDegrees.x == other.rotationOffsetDegrees.x &&
            rotationOffsetDegrees.y == other.rotationOffsetDegrees.y && rotationOffsetDegrees.z == other.rotationOffsetDegrees.z &&
            IsSameObject(transform, other.transform);

        // In the editor, a field without an object can hold one that equals null. That is the same as null.
        internal static bool IsSameObject(Transform a, Transform b) =>
            ReferenceEquals(a, b) || (a == b && Compat.IsMissing(a) == Compat.IsMissing(b));

        internal void LimitValues()
        {
            Weight = weight;
            PositionOffset = positionOffset;
            RotationOffsetDegrees = rotationOffsetDegrees;
        }
    }
}
