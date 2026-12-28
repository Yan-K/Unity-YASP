using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    /// <summary>Makes an object follow the position of others.</summary>
    [AddComponentMenu("YASP/YASP Position Constraint")]
    public sealed class YaspPositionConstraint : YaspConstraint
    {
        [SerializeField] private AxisMask positionAxes = AxisMask.All;

        [SerializeField, Tooltip("Local position without any influence of the sources")]
        private Vector3 restPosition;

        [SerializeField, Tooltip("Added to the position that the sources give")]
        private Vector3 positionOffset;

        /// <summary>Which position axes are controlled. The others keep their value.</summary>
        public AxisMask PositionAxes
        {
            get => positionAxes;
            set => Set(ref positionAxes, value);
        }

        /// <summary>Local position without any influence of the sources.</summary>
        public Vector3 RestPosition
        {
            get => restPosition;
            set => Set(ref restPosition, SettingRange.Limit(value));
        }

        /// <summary>Added to the position that the sources give.</summary>
        public Vector3 PositionOffset
        {
            get => positionOffset;
            set => Set(ref positionOffset, SettingRange.Limit(value));
        }

        internal override ConstraintKind Kind => ConstraintKind.Position;

        internal override void CopyFields(ref ConstraintFields into)
        {
            base.CopyFields(ref into);
            into.PositionAxes = positionAxes;
            into.RestPosition = restPosition;
            into.PositionOffset = positionOffset;
        }

        internal override bool HasFields(in ConstraintFields last) =>
            IsSame(positionAxes, last.PositionAxes) && IsSame(restPosition, last.RestPosition) &&
            IsSame(positionOffset, last.PositionOffset) && base.HasFields(last);

        private protected override void LimitValues()
        {
            base.LimitValues();
            restPosition = SettingRange.Limit(restPosition);
            positionOffset = SettingRange.Limit(positionOffset);
        }
    }
}
