using UnityEngine;
using UnityEngine.Animations;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    /// <summary>Turns an object so that its Z axis points at others.</summary>
    [AddComponentMenu("YASP/YASP Look At Constraint")]
    public sealed class YaspLookAtConstraint : YaspConstraint
    {
        [SerializeField] private AxisMask rotationAxes = AxisMask.All;

        [SerializeField, Tooltip("Local rotation without any influence of the sources")]
        private Vector3 restRotationDegrees;

        [SerializeField, Tooltip("Added to the rotation that the sources give")]
        private Vector3 rotationOffsetDegrees;

        [SerializeField, Tooltip("Turns the object around its Z axis")]
        private float rollDegrees;

        [SerializeField, Tooltip("Point the Y axis toward Up Object")]
        private bool useUpObject;

        [SerializeField, NotKeyable] private Transform upObject;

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

        /// <summary>Turns the object around its Z axis, also with <see cref="UseUpObject"/>.</summary>
        public float RollDegrees
        {
            get => rollDegrees;
            set => Set(ref rollDegrees, SettingRange.Limit(value));
        }

        /// <summary>Whether the Y axis points toward <see cref="UpObject"/>.</summary>
        public bool UseUpObject
        {
            get => useUpObject;
            set => SetReference(ref useUpObject, value, ComponentChanges.References);
        }

        /// <summary>The object for <see cref="UseUpObject"/>.</summary>
        public Transform UpObject
        {
            get => upObject;
            set => SetReference(ref upObject, value, ComponentChanges.References);
        }

        internal override ConstraintKind Kind => ConstraintKind.LookAt;

        internal override Transform UpReference => useUpObject ? upObject : null;

        internal override void CopyFields(ref ConstraintFields into)
        {
            base.CopyFields(ref into);
            into.RotationAxes = rotationAxes;
            into.RestRotationDegrees = restRotationDegrees;
            into.RotationOffsetDegrees = rotationOffsetDegrees;
            into.RollDegrees = rollDegrees;
            into.UseUpObject = useUpObject;
        }

        internal override bool HasFields(in ConstraintFields last) =>
            IsSame(rotationAxes, last.RotationAxes) && IsSame(restRotationDegrees, last.RestRotationDegrees) &&
            IsSame(rotationOffsetDegrees, last.RotationOffsetDegrees) && rollDegrees == last.RollDegrees && useUpObject == last.UseUpObject &&
            base.HasFields(last);

        private protected override void LimitValues()
        {
            base.LimitValues();
            restRotationDegrees = SettingRange.Limit(restRotationDegrees);
            rotationOffsetDegrees = SettingRange.Limit(rotationOffsetDegrees);
            rollDegrees = SettingRange.Limit(rollDegrees);
        }
    }
}
