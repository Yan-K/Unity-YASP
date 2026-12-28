using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    /// <summary>Makes an object follow the rotation of others.</summary>
    [AddComponentMenu("YASP/YASP Rotation Constraint")]
    public sealed class YaspRotationConstraint : YaspConstraint
    {
        [SerializeField] private AxisMask rotationAxes = AxisMask.All;

        [SerializeField, Tooltip("Local rotation without any influence of the sources")]
        private Vector3 restRotationDegrees;

        [SerializeField, Tooltip("Added to the rotation that the sources give")]
        private Vector3 rotationOffsetDegrees;

        /// <summary>Which rotation axes are controlled. The others keep their value.</summary>
        public AxisMask RotationAxes
        {
            get => rotationAxes;
            set => Set(ref rotationAxes, value);
        }

        /// <summary>Local rotation without any influence of the sources. Angles as in the Inspector of a Transform.</summary>
        public Vector3 RestRotationDegrees
        {
            get => restRotationDegrees;
            set => Set(ref restRotationDegrees, SettingRange.Limit(value));
        }

        /// <summary>Added to the rotation that the sources give. Angles as in the Inspector of a Transform.</summary>
        public Vector3 RotationOffsetDegrees
        {
            get => rotationOffsetDegrees;
            set => Set(ref rotationOffsetDegrees, SettingRange.Limit(value));
        }

        internal override ConstraintKind Kind => ConstraintKind.Rotation;

        internal override void CopyFields(ref ConstraintFields into)
        {
            base.CopyFields(ref into);
            into.RotationAxes = rotationAxes;
            into.RestRotationDegrees = restRotationDegrees;
            into.RotationOffsetDegrees = rotationOffsetDegrees;
        }

        internal override bool HasFields(in ConstraintFields last) =>
            IsSame(rotationAxes, last.RotationAxes) && IsSame(restRotationDegrees, last.RestRotationDegrees) &&
            IsSame(rotationOffsetDegrees, last.RotationOffsetDegrees) && base.HasFields(last);

        private protected override void LimitValues()
        {
            base.LimitValues();
            restRotationDegrees = SettingRange.Limit(restRotationDegrees);
            rotationOffsetDegrees = SettingRange.Limit(rotationOffsetDegrees);
        }
    }
}
