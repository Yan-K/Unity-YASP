using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    /// <summary>Makes an object move with others as if it was their child. The offsets are in the sources.</summary>
    [AddComponentMenu("YASP/YASP Parent Constraint")]
    public sealed class YaspParentConstraint : YaspConstraint
    {
        [SerializeField] private AxisMask positionAxes = AxisMask.All;

        [SerializeField] private AxisMask rotationAxes = AxisMask.All;

        [SerializeField, Tooltip("Local position without any influence of the sources")]
        private Vector3 restPosition;

        [SerializeField, Tooltip("Local rotation without any influence of the sources")]
        private Vector3 restRotationDegrees;

        /// <summary>Which position axes are controlled. The others keep their value.</summary>
        public AxisMask PositionAxes
        {
            get => positionAxes;
            set => Set(ref positionAxes, value);
        }

        /// <summary>Which rotation axes are controlled. The others keep their value.</summary>
        public AxisMask RotationAxes
        {
            get => rotationAxes;
            set => Set(ref rotationAxes, value);
        }

        /// <summary>Local position without any influence of the sources.</summary>
        public Vector3 RestPosition
        {
            get => restPosition;
            set => Set(ref restPosition, SettingRange.Limit(value));
        }

        /// <summary>Local rotation without any influence of the sources. Angles as in the Inspector of a Transform.</summary>
        public Vector3 RestRotationDegrees
        {
            get => restRotationDegrees;
            set => Set(ref restRotationDegrees, SettingRange.Limit(value));
        }

        internal override ConstraintKind Kind => ConstraintKind.Parent;

        internal override void CopyFields(ref ConstraintFields into)
        {
            base.CopyFields(ref into);
            into.PositionAxes = positionAxes;
            into.RotationAxes = rotationAxes;
            into.RestPosition = restPosition;
            into.RestRotationDegrees = restRotationDegrees;
        }

        internal override bool HasFields(in ConstraintFields last) =>
            IsSame(positionAxes, last.PositionAxes) && IsSame(rotationAxes, last.RotationAxes) && IsSame(restPosition, last.RestPosition) &&
            IsSame(restRotationDegrees, last.RestRotationDegrees) && base.HasFields(last);

        private protected override void LimitValues()
        {
            base.LimitValues();
            restPosition = SettingRange.Limit(restPosition);
            restRotationDegrees = SettingRange.Limit(restRotationDegrees);
        }
    }
}
