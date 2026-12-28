using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    /// <summary>Makes an object follow the scale of others.</summary>
    [AddComponentMenu("YASP/YASP Scale Constraint")]
    public sealed class YaspScaleConstraint : YaspConstraint
    {
        [SerializeField] private AxisMask scaleAxes = AxisMask.All;

        [SerializeField, Tooltip("Local scale without any influence of the sources")]
        private Vector3 restScale = Vector3.one;

        [SerializeField, Tooltip("Multiplies the scale that the sources give")]
        private Vector3 scaleOffset = Vector3.one;

        /// <summary>Which scale axes are controlled. The others keep their value.</summary>
        public AxisMask ScaleAxes
        {
            get => scaleAxes;
            set => Set(ref scaleAxes, value);
        }

        /// <summary>Local scale without any influence of the sources.</summary>
        public Vector3 RestScale
        {
            get => restScale;
            set => Set(ref restScale, SettingRange.Limit(value));
        }

        /// <summary>Multiplies the scale that the sources give.</summary>
        public Vector3 ScaleOffset
        {
            get => scaleOffset;
            set => Set(ref scaleOffset, SettingRange.Limit(value));
        }

        internal override ConstraintKind Kind => ConstraintKind.Scale;

        internal override void CopyFields(ref ConstraintFields into)
        {
            base.CopyFields(ref into);
            into.ScaleAxes = scaleAxes;
            into.RestScale = restScale;
            into.ScaleOffset = scaleOffset;
        }

        internal override bool HasFields(in ConstraintFields last) =>
            IsSame(scaleAxes, last.ScaleAxes) && IsSame(restScale, last.RestScale) && IsSame(scaleOffset, last.ScaleOffset) &&
            base.HasFields(last);

        private protected override void LimitValues()
        {
            base.LimitValues();
            restScale = SettingRange.Limit(restScale);
            scaleOffset = SettingRange.Limit(scaleOffset);
        }
    }
}
