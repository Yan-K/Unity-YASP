using UnityEngine;
using UnityEngine.Animations;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    /// <summary>What up is for a <see cref="YaspAimConstraint"/>.</summary>
    public enum AimUpMode
    {
        // Saved as numbers, so those never change.

        /// <summary>The Y axis of the world.</summary>
        WorldY = 0,

        /// <summary>The direction from the object that moves to another one.</summary>
        TowardObject = 1,

        /// <summary>A vector in the local space of an object.</summary>
        ObjectRotation = 2,

        /// <summary>A vector in the world.</summary>
        Vector = 3,

        /// <summary>Anything: the object turns as little as possible.</summary>
        None = 4
    }

    /// <summary>Turns an object so that one of its axes points at others.</summary>
    [AddComponentMenu("YASP/YASP Aim Constraint")]
    public sealed class YaspAimConstraint : YaspConstraint
    {
        [SerializeField] private AxisMask rotationAxes = AxisMask.All;

        [SerializeField, Tooltip("Local rotation without any influence of the sources")]
        private Vector3 restRotationDegrees;

        [SerializeField, Tooltip("Added to the rotation that the sources give")]
        private Vector3 rotationOffsetDegrees;

        [SerializeField, Tooltip("The local axis that points at the sources")]
        private Vector3 aimAxis = Vector3.forward;

        [SerializeField, Tooltip("The local axis that points up")]
        private Vector3 upAxis = Vector3.up;

        [SerializeField, NotKeyable, Tooltip("What up is")]
        private AimUpMode upMode;

        [SerializeField, Tooltip("In the world, or in the local space of Up Object")]
        private Vector3 upVector = Vector3.up;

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

        /// <summary>The local axis that points at the sources.</summary>
        public Vector3 AimAxis
        {
            get => aimAxis;
            set => Set(ref aimAxis, SettingRange.Limit(value));
        }

        /// <summary>The local axis that points up.</summary>
        public Vector3 UpAxis
        {
            get => upAxis;
            set => Set(ref upAxis, SettingRange.Limit(value));
        }

        /// <summary>What up is.</summary>
        public AimUpMode UpMode
        {
            get => upMode;
            set => SetReference(ref upMode, value, ComponentChanges.References);
        }

        /// <summary>
        /// Up for <see cref="AimUpMode.Vector"/>, in the world, and for <see cref="AimUpMode.ObjectRotation"/>, in the local space of
        /// <see cref="UpObject"/>.
        /// </summary>
        public Vector3 UpVector
        {
            get => upVector;
            set => Set(ref upVector, SettingRange.Limit(value));
        }

        /// <summary>The object for <see cref="AimUpMode.TowardObject"/> and <see cref="AimUpMode.ObjectRotation"/>.</summary>
        public Transform UpObject
        {
            get => upObject;
            set => SetReference(ref upObject, value, ComponentChanges.References);
        }

        internal override ConstraintKind Kind => ConstraintKind.Aim;

        internal override Transform UpReference =>
            upMode == AimUpMode.TowardObject || upMode == AimUpMode.ObjectRotation ? upObject : null;

        internal override void CopyFields(ref ConstraintFields into)
        {
            base.CopyFields(ref into);
            into.RotationAxes = rotationAxes;
            into.RestRotationDegrees = restRotationDegrees;
            into.RotationOffsetDegrees = rotationOffsetDegrees;
            into.AimAxis = aimAxis;
            into.UpAxis = upAxis;
            into.UpMode = upMode;
            into.UpVector = upVector;
        }

        internal override bool HasFields(in ConstraintFields last) =>
            IsSame(rotationAxes, last.RotationAxes) && IsSame(restRotationDegrees, last.RestRotationDegrees) &&
            IsSame(rotationOffsetDegrees, last.RotationOffsetDegrees) && IsSame(aimAxis, last.AimAxis) && IsSame(upAxis, last.UpAxis) &&
            upMode == last.UpMode && IsSame(upVector, last.UpVector) && base.HasFields(last);

        private protected override void LimitValues()
        {
            base.LimitValues();
            restRotationDegrees = SettingRange.Limit(restRotationDegrees);
            rotationOffsetDegrees = SettingRange.Limit(rotationOffsetDegrees);
            aimAxis = SettingRange.Limit(aimAxis);
            upAxis = SettingRange.Limit(upAxis);
            upVector = SettingRange.Limit(upVector);
        }
    }
}
